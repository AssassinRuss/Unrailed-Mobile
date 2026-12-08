#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Android.Util;
using x;

namespace UnrailedAndroidHost
{
    public sealed class EpicOnlineAuth
    {
        private const string Tag = "UnrailedEpicAuth";

        // Read Epic EOS client metadata at runtime from the user's own legally owned game assembly (x.xH)
        // so no third-party client credentials are hardcoded in this open-source wrapper.
        private static readonly string ClientId = ReadGameConst("CvV");
        private static readonly string ClientSecret = ReadGameConst("Cvv");
        private static readonly string DeploymentId = ReadGameConst("CvU");
        private static readonly string SandboxId = ReadGameConst("CvR");
        private static readonly string CatalogItemId = ReadGameConst("Cvp");

        private static string ReadGameConst(string fieldName)
        {
            try
            {
                var f = typeof(xH).GetField(fieldName, BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Static);
                return f?.GetRawConstantValue() as string ?? string.Empty;
            }
            catch
            {
                return string.Empty;
            }
        }

        private const string TokenUrl = "https://api.epicgames.dev/epic/oauth/v2/token";
        private const string DeviceAuthUrl = "https://api.epicgames.dev/epic/oauth/v2/deviceAuthorization";

        private sealed class PersistedAuth
        {
            public string? AccountId { get; set; }
            public string? DisplayName { get; set; }
            public string? RefreshToken { get; set; }
            public string? AccessToken { get; set; }
            public string? IdToken { get; set; }
            public DateTime AccessExpiresAtUtc { get; set; }
        }

        private readonly string _authFilePath;
        private volatile HttpClient _http;
        private readonly object _httpSwapLock = new();
        private readonly object _lock = new();
        private readonly SemaphoreSlim _refreshLock = new(1, 1);
        private readonly SemaphoreSlim _ownershipLock = new(1, 1);
        private readonly string _basicAuthHeader;

        private PersistedAuth? _state;
        private string? _cachedOwnershipToken;
        private DateTime _ownershipFetchedAtUtc;
        private DateTime _ownershipExpiresAtUtc;
        private CancellationTokenSource? _pollCts;
        private readonly SemaphoreSlim _pollWakeSignal = new(0);
        private bool _loginPending;
        private bool _isSessionExpired;
        private volatile bool _tokensInvalidated;
        private string _lastError = string.Empty;

        public event Action? AuthStateChanged;

        public EpicOnlineAuth(string saveRoot)
        {
            _authFilePath = Path.Combine(saveRoot, "epic_auth.json");
            _http = CreateHttpClient();
            _basicAuthHeader = Convert.ToBase64String(Encoding.ASCII.GetBytes($"{ClientId}:{ClientSecret}"));
            LoadFromDisk();
        }

        private static HttpClient CreateHttpClient()
        {
            var handler = new Xamarin.Android.Net.AndroidMessageHandler
            {
                ConnectTimeout = TimeSpan.FromSeconds(8),
                ReadTimeout = TimeSpan.FromSeconds(12),
            };
            return new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(12) };
        }

        private void ResetHttpClient()
        {
            lock (_httpSwapLock)
            {
                _http = CreateHttpClient();
            }
        }

        private async Task<HttpResponseMessage> SendWithNetworkRetryAsync(Func<HttpRequestMessage> buildRequest, CancellationToken ct = default)
        {
            for (int attempt = 0; attempt < 2; attempt++)
            {
                using var req = buildRequest();
                try
                {
                    return await _http.SendAsync(req, ct).ConfigureAwait(false);
                }
                catch (Exception ex) when (attempt == 0 && !ct.IsCancellationRequested &&
                    (ex is HttpRequestException || ex is IOException || ex is TaskCanceledException))
                {
                    Log.Warn(Tag, $"HTTP transport error ({ex.GetType().Name}: {ex.Message}); resetting HttpClient and retrying once...");
                    ResetHttpClient();
                    await Task.Delay(300, ct).ConfigureAwait(false);
                }
            }
            throw new InvalidOperationException("Unreachable");
        }

        public bool IsSignedIn
        {
            get { lock (_lock) return _state != null && !string.IsNullOrEmpty(_state.AccountId) && !string.IsNullOrEmpty(_state.RefreshToken); }
        }

        public bool IsSessionExpired
        {
            get { lock (_lock) return _isSessionExpired; }
        }

        public bool IsLoginPending
        {
            get { lock (_lock) return _loginPending; }
        }

        public string DisplayName
        {
            get { lock (_lock) return _state?.DisplayName ?? string.Empty; }
        }

        public string AccountId
        {
            get { lock (_lock) return _state?.AccountId ?? string.Empty; }
        }

        public string LastError
        {
            get { lock (_lock) return _lastError; }
        }

        public void InvalidateTokensForReauth()
        {
            lock (_lock)
            {
                _tokensInvalidated = true;
                if (_state != null)
                {
                    _state.AccessExpiresAtUtc = DateTime.MinValue;
                }
                _ownershipExpiresAtUtc = DateTime.MinValue;
                _cachedOwnershipToken = null;
            }
            Log.Warn(Tag, "Invalidated cached Epic access & ownership tokens after Photon auth rejection");
        }

        public string GetStatusSummary()
        {
            lock (_lock)
            {
                if (_loginPending)
                    return "Waiting for Epic login approval...";
                if (_isSessionExpired)
                    return string.IsNullOrEmpty(_state?.DisplayName)
                        ? "Session expired — sign in again"
                        : $"{_state!.DisplayName} (Session expired — sign in again)";
                if (_state == null || string.IsNullOrEmpty(_state.AccountId) || string.IsNullOrEmpty(_state.RefreshToken))
                    return string.IsNullOrEmpty(_lastError) ? "Not signed in" : $"Signed out ({_lastError})";
                string own = !string.IsNullOrEmpty(_cachedOwnershipToken) ? "Verified" : "Unverified";
                if (!string.IsNullOrEmpty(_lastError))
                    return $"{_state.DisplayName} ({_lastError})";
                return $"{_state.DisplayName} [{own}]";
            }
        }

        public string? GetNickOrNull()
        {
            lock (_lock) return string.IsNullOrEmpty(_state?.DisplayName) ? null : _state!.DisplayName;
        }

        public string? GetUserIdOrNull()
        {
            lock (_lock) return string.IsNullOrEmpty(_state?.AccountId) ? null : "EPIC_" + _state!.AccountId;
        }

        public async Task TryStartupRefreshAsync()
        {
            if (!IsSignedIn) return;
            try
            {
                bool ok = await EnsureAccessTokenAsync(forceRefresh: false).ConfigureAwait(false);
                if (ok)
                {
                    await FetchOwnershipTokenAsync(forceRefresh: false).ConfigureAwait(false);
                }
            }
            catch (Exception ex)
            {
                Log.Warn(Tag, $"Startup refresh failed: {ex.Message}");
            }
        }

        public async Task<(bool ok, string userCode, string url, string error)> StartDeviceLoginAsync()
        {
            CancelPendingPoll();

            try
            {
                // 1. Client credentials token
                using var ccResp = await SendWithNetworkRetryAsync(() =>
                {
                    var req = new HttpRequestMessage(HttpMethod.Post, TokenUrl);
                    req.Headers.Authorization = new AuthenticationHeaderValue("Basic", _basicAuthHeader);
                    req.Content = new FormUrlEncodedContent(new[]
                    {
                        new KeyValuePair<string, string>("grant_type", "client_credentials"),
                        new KeyValuePair<string, string>("deployment_id", DeploymentId)
                    });
                    return req;
                }).ConfigureAwait(false);
                string ccBody = await ccResp.Content.ReadAsStringAsync().ConfigureAwait(false);
                if (!ccResp.IsSuccessStatusCode)
                {
                    string err = $"client_credentials HTTP {(int)ccResp.StatusCode}: {ccBody}";
                    SetError(err);
                    return (false, string.Empty, string.Empty, err);
                }

                string? clientAccessToken;
                using (var doc = JsonDocument.Parse(ccBody))
                {
                    clientAccessToken = doc.RootElement.TryGetProperty("access_token", out var p) ? p.GetString() : null;
                }
                if (string.IsNullOrEmpty(clientAccessToken))
                {
                    SetError("Missing client access_token");
                    return (false, string.Empty, string.Empty, "Missing client access_token");
                }

                // 2. Device authorization
                using var devResp = await SendWithNetworkRetryAsync(() =>
                {
                    var req = new HttpRequestMessage(HttpMethod.Post, DeviceAuthUrl);
                    req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", clientAccessToken);
                    req.Content = new FormUrlEncodedContent(new[]
                    {
                        new KeyValuePair<string, string>("prompt", "login")
                    });
                    return req;
                }).ConfigureAwait(false);
                string devBody = await devResp.Content.ReadAsStringAsync().ConfigureAwait(false);
                if (!devResp.IsSuccessStatusCode)
                {
                    string err = $"deviceAuthorization HTTP {(int)devResp.StatusCode}: {devBody}";
                    SetError(err);
                    return (false, string.Empty, string.Empty, err);
                }

                string userCode;
                string deviceCode;
                string uriComplete;
                int intervalSec = 10;
                int expiresInSec = 600;
                using (var doc = JsonDocument.Parse(devBody))
                {
                    var root = doc.RootElement;
                    userCode = root.GetProperty("user_code").GetString() ?? string.Empty;
                    deviceCode = root.GetProperty("device_code").GetString() ?? string.Empty;
                    uriComplete = root.TryGetProperty("verification_uri_complete", out var vc) && !string.IsNullOrEmpty(vc.GetString())
                        ? vc.GetString()!
                        : (root.GetProperty("verification_uri").GetString() + "?userCode=" + userCode);
                    if (root.TryGetProperty("interval", out var iv)) intervalSec = Math.Max(5, iv.GetInt32());
                    if (root.TryGetProperty("expires_in", out var ex)) expiresInSec = ex.GetInt32();
                }

                while (_pollWakeSignal.Wait(0)) { }
                var cts = new CancellationTokenSource();
                lock (_lock)
                {
                    _pollCts = cts;
                    _loginPending = true;
                    _lastError = string.Empty;
                }
                AuthStateChanged?.Invoke();

                Log.Info(Tag, $"Started Epic device auth: userCode={userCode} interval={intervalSec}s expires={expiresInSec}s");
                _ = Task.Run(() => PollDeviceTokenLoopAsync(deviceCode, intervalSec, expiresInSec, cts.Token));

                return (true, userCode, uriComplete, string.Empty);
            }
            catch (Exception ex)
            {
                string err = ex.Message;
                SetError(err);
                return (false, string.Empty, string.Empty, err);
            }
        }

        public void TriggerPollNow()
        {
            if (IsLoginPending && _pollWakeSignal.CurrentCount == 0)
            {
                try { _pollWakeSignal.Release(); } catch { }
            }
        }

        private async Task PollDeviceTokenLoopAsync(string deviceCode, int intervalSec, int expiresInSec, CancellationToken ct)
        {
            DateTime deadline = DateTime.UtcNow.AddSeconds(Math.Max(60, expiresInSec));
            int delaySec = Math.Max(5, intervalSec);

            try
            {
                while (!ct.IsCancellationRequested && DateTime.UtcNow < deadline)
                {
                    try
                    {
                        await _pollWakeSignal.WaitAsync(TimeSpan.FromSeconds(delaySec), ct).ConfigureAwait(false);
                    }
                    catch (OperationCanceledException)
                    {
                        break;
                    }
                    if (ct.IsCancellationRequested) break;

                    string body;
                    System.Net.HttpStatusCode statusCode;
                    try
                    {
                        var req = new HttpRequestMessage(HttpMethod.Post, TokenUrl);
                        req.Headers.Authorization = new AuthenticationHeaderValue("Basic", _basicAuthHeader);
                        req.Content = new FormUrlEncodedContent(new[]
                        {
                            new KeyValuePair<string, string>("grant_type", "device_code"),
                            new KeyValuePair<string, string>("device_code", deviceCode),
                            new KeyValuePair<string, string>("deployment_id", DeploymentId)
                        });

                        using var resp = await _http.SendAsync(req, ct).ConfigureAwait(false);
                        statusCode = resp.StatusCode;
                        body = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
                    }
                    catch (OperationCanceledException) when (ct.IsCancellationRequested)
                    {
                        break;
                    }
                    catch (Exception netEx)
                    {
                        // HyperOS/Android blocks DNS/network while browser is in foreground; keep polling until app resumes!
                        Log.Warn(Tag, $"Transient Epic poll network error (retrying): {netEx.Message}");
                        ResetHttpClient();
                        continue;
                    }

                    if ((int)statusCode >= 200 && (int)statusCode < 300)
                    {
                        ApplyTokenResponse(body);
                        lock (_lock)
                        {
                            _loginPending = false;
                            _isSessionExpired = false;
                            _tokensInvalidated = false;
                            _lastError = string.Empty;
                        }
                        await FetchOwnershipTokenAsync(forceRefresh: true).ConfigureAwait(false);
                        AuthStateChanged?.Invoke();
                        return;
                    }

                    string? errCode = null;
                    try
                    {
                        using var doc = JsonDocument.Parse(body);
                        if (doc.RootElement.TryGetProperty("errorCode", out var ec)) errCode = ec.GetString();
                        else if (doc.RootElement.TryGetProperty("error", out var e)) errCode = e.GetString();
                    }
                    catch { }

                    if (errCode != null && (errCode.Contains("authorization_pending", StringComparison.OrdinalIgnoreCase) || errCode.EndsWith(".pending", StringComparison.OrdinalIgnoreCase)))
                    {
                        continue;
                    }
                    if (errCode != null && errCode.Contains("slow_down", StringComparison.OrdinalIgnoreCase))
                    {
                        delaySec += 5;
                        continue;
                    }

                    Log.Warn(Tag, $"Device poll stopped HTTP {(int)statusCode}: {body}");
                    lock (_lock)
                    {
                        _loginPending = false;
                        _lastError = errCode ?? $"HTTP {(int)statusCode}";
                    }
                    AuthStateChanged?.Invoke();
                    return;
                }

                lock (_lock)
                {
                    if (_loginPending)
                    {
                        _loginPending = false;
                        _lastError = "Login timed out";
                    }
                }
                AuthStateChanged?.Invoke();
            }
            catch (OperationCanceledException)
            {
                lock (_lock) { _loginPending = false; }
            }
            catch (Exception ex)
            {
                Log.Error(Tag, $"Device poll fatal error: {ex}");
                lock (_lock)
                {
                    _loginPending = false;
                    _lastError = ex.Message;
                }
                AuthStateChanged?.Invoke();
            }
        }

        public void Logout()
        {
            CancelPendingPoll();
            lock (_lock)
            {
                _state = null;
                _cachedOwnershipToken = null;
                _ownershipFetchedAtUtc = DateTime.MinValue;
                _ownershipExpiresAtUtc = DateTime.MinValue;
                _isSessionExpired = false;
                _tokensInvalidated = false;
                _lastError = string.Empty;
                try { if (File.Exists(_authFilePath)) File.Delete(_authFilePath); } catch { }
            }
            AuthStateChanged?.Invoke();
        }

        public string? GetIdTokenSync(bool forceRefresh)
        {
            try
            {
                if (!IsSignedIn) return null;
                bool ok = EnsureAccessTokenAsync(forceRefresh).GetAwaiter().GetResult();
                if (!ok) return null;
                lock (_lock)
                {
                    if (!string.IsNullOrEmpty(_state?.IdToken)) return _state!.IdToken;
                    return _state?.AccessToken;
                }
            }
            catch (Exception ex)
            {
                Log.Warn(Tag, $"GetIdTokenSync error: {ex.Message}");
                return null;
            }
        }

        public string? GetOwnershipTokenSync(bool forceRefresh)
        {
            try
            {
                if (!IsSignedIn) return null;
                return FetchOwnershipTokenAsync(forceRefresh).GetAwaiter().GetResult();
            }
            catch (Exception ex)
            {
                Log.Warn(Tag, $"GetOwnershipTokenSync error: {ex.Message}");
                return null;
            }
        }

        private async Task<bool> EnsureAccessTokenAsync(bool forceRefresh)
        {
            if (HasValidAccessTokenLocked())
                return true;

            await _refreshLock.WaitAsync().ConfigureAwait(false);
            try
            {
                if (HasValidAccessTokenLocked())
                    return true;

                string? refreshToken;
                lock (_lock)
                {
                    if (_state == null || string.IsNullOrEmpty(_state.RefreshToken))
                    {
                        _isSessionExpired = _state != null && !string.IsNullOrEmpty(_state.AccountId);
                        if (_isSessionExpired)
                            _lastError = "Session expired — sign in again";
                        return false;
                    }
                    refreshToken = _state.RefreshToken;
                }

                try
                {
                    using var resp = await SendWithNetworkRetryAsync(() =>
                    {
                        var req = new HttpRequestMessage(HttpMethod.Post, TokenUrl);
                        req.Headers.Authorization = new AuthenticationHeaderValue("Basic", _basicAuthHeader);
                        req.Content = new FormUrlEncodedContent(new[]
                        {
                            new KeyValuePair<string, string>("grant_type", "refresh_token"),
                            new KeyValuePair<string, string>("refresh_token", refreshToken!),
                            new KeyValuePair<string, string>("deployment_id", DeploymentId)
                        });
                        return req;
                    }).ConfigureAwait(false);

                    string body = await resp.Content.ReadAsStringAsync().ConfigureAwait(false);
                    if (!resp.IsSuccessStatusCode)
                    {
                        Log.Warn(Tag, $"Token refresh failed HTTP {(int)resp.StatusCode}: {body}");
                        if ((int)resp.StatusCode == 400 || (int)resp.StatusCode == 401)
                        {
                            lock (_lock)
                            {
                                _isSessionExpired = true;
                                _tokensInvalidated = false;
                                _lastError = "Session expired — sign in again";
                                _cachedOwnershipToken = null;
                                _ownershipExpiresAtUtc = DateTime.MinValue;
                                _ownershipFetchedAtUtc = DateTime.MinValue;
                                if (_state != null)
                                {
                                    _state.AccessToken = null;
                                    _state.RefreshToken = null;
                                    _state.IdToken = null;
                                    _state.AccessExpiresAtUtc = DateTime.MinValue;
                                    SaveToDiskLocked();
                                }
                            }
                            AuthStateChanged?.Invoke();
                            return false;
                        }

                        SetError($"Auth HTTP {(int)resp.StatusCode}");
                        return HasNonExpiredFallbackAccessTokenLocked();
                    }

                    ApplyTokenResponse(body);
                    return true;
                }
                catch (Exception ex)
                {
                    Log.Warn(Tag, $"Token refresh network error: {ex.Message}");
                    SetError(ex.Message);
                    return HasNonExpiredFallbackAccessTokenLocked();
                }
            }
            finally
            {
                _refreshLock.Release();
            }
        }

        private bool HasValidAccessTokenLocked()
        {
            lock (_lock)
            {
                return !_tokensInvalidated &&
                       _state != null &&
                       !string.IsNullOrEmpty(_state.AccessToken) &&
                       DateTime.UtcNow.AddSeconds(300) < _state.AccessExpiresAtUtc;
            }
        }

        private bool HasNonExpiredFallbackAccessTokenLocked()
        {
            lock (_lock)
            {
                return !_tokensInvalidated &&
                       _state != null &&
                       !string.IsNullOrEmpty(_state.AccessToken) &&
                       DateTime.UtcNow < _state.AccessExpiresAtUtc;
            }
        }

        private async Task<string?> FetchOwnershipTokenAsync(bool forceRefresh)
        {
            if (TryGetCachedOwnershipLocked(forceRefresh, out var cached))
                return cached;

            await _ownershipLock.WaitAsync().ConfigureAwait(false);
            try
            {
                if (TryGetCachedOwnershipLocked(forceRefresh, out cached))
                    return cached;

                string? accountId;
                lock (_lock) accountId = _state?.AccountId;
                if (string.IsNullOrEmpty(accountId)) return null;

                if (!await EnsureAccessTokenAsync(forceRefresh: false).ConfigureAwait(false))
                {
                    lock (_lock)
                    {
                        if (!_tokensInvalidated && !string.IsNullOrEmpty(_cachedOwnershipToken) && DateTime.UtcNow < _ownershipExpiresAtUtc)
                            return _cachedOwnershipToken;
                    }
                    return null;
                }

                string? accessToken;
                lock (_lock) accessToken = _state?.AccessToken;
                if (string.IsNullOrEmpty(accessToken)) return null;

                try
                {
                    string url = $"https://api.epicgames.dev/epic/ecom/v1/platforms/EPIC/identities/{Uri.EscapeDataString(accountId)}/ownershipToken";
                    using var resp = await SendWithNetworkRetryAsync(() =>
                    {
                        var req = new HttpRequestMessage(HttpMethod.Post, url);
                        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
                        req.Content = new FormUrlEncodedContent(new[]
                        {
                            new KeyValuePair<string, string>("nsCatalogItemId", $"{SandboxId}:{CatalogItemId}")
                        });
                        return req;
                    }).ConfigureAwait(false);

                    string body = await resp.Content.ReadAsStringAsync().ConfigureAwait(false);
                    if (!resp.IsSuccessStatusCode)
                    {
                        Log.Warn(Tag, $"ownershipToken HTTP {(int)resp.StatusCode}: {body}");
                        SetError($"Ownership check HTTP {(int)resp.StatusCode}");
                        return GetOwnershipStaleFallbackLocked();
                    }

                    using var doc = JsonDocument.Parse(body);
                    string? token = doc.RootElement.TryGetProperty("token", out var tokProp) ? tokProp.GetString() : null;
                    if (string.IsNullOrEmpty(token))
                    {
                        SetError("Empty ownership token");
                        return GetOwnershipStaleFallbackLocked();
                    }

                    lock (_lock)
                    {
                        _cachedOwnershipToken = token;
                        _ownershipFetchedAtUtc = DateTime.UtcNow;
                        _ownershipExpiresAtUtc = DateTime.UtcNow.AddMinutes(3.5);
                        _lastError = string.Empty;
                    }
                    Log.Info(Tag, $"Obtained Epic ownershipToken len={token.Length}");
                    return token;
                }
                catch (Exception ex)
                {
                    Log.Warn(Tag, $"ownershipToken network error: {ex.Message}");
                    SetError(ex.Message);
                    return GetOwnershipStaleFallbackLocked();
                }
            }
            finally
            {
                _ownershipLock.Release();
            }
        }

        private bool TryGetCachedOwnershipLocked(bool forceRefresh, out string? token)
        {
            lock (_lock)
            {
                if (!_tokensInvalidated &&
                    !string.IsNullOrEmpty(_cachedOwnershipToken) &&
                    DateTime.UtcNow < _ownershipExpiresAtUtc &&
                    (!forceRefresh || (DateTime.UtcNow - _ownershipFetchedAtUtc).TotalSeconds < 60.0))
                {
                    token = _cachedOwnershipToken;
                    return true;
                }
            }
            token = null;
            return false;
        }

        private string? GetOwnershipStaleFallbackLocked()
        {
            lock (_lock)
            {
                if (!_tokensInvalidated &&
                    !string.IsNullOrEmpty(_cachedOwnershipToken) &&
                    (DateTime.UtcNow - _ownershipFetchedAtUtc).TotalMinutes < 8.0)
                {
                    return _cachedOwnershipToken;
                }
            }
            return null;
        }

        private void ApplyTokenResponse(string jsonBody)
        {
            using var doc = JsonDocument.Parse(jsonBody);
            var root = doc.RootElement;

            var keys = new List<string>();
            foreach (var p in root.EnumerateObject()) keys.Add(p.Name);

            string? accountId = root.TryGetProperty("account_id", out var aid) ? aid.GetString() : null;
            string? displayName = root.TryGetProperty("displayName", out var dn) ? dn.GetString() : null;
            string? refreshToken = root.TryGetProperty("refresh_token", out var rt) ? rt.GetString() : null;
            string? accessToken = root.TryGetProperty("access_token", out var at) ? at.GetString() : null;
            string? idToken = root.TryGetProperty("id_token", out var it) ? it.GetString() : null;
            int expiresIn = root.TryGetProperty("expires_in", out var ei) ? ei.GetInt32() : 3600;

            lock (_lock)
            {
                _state = new PersistedAuth
                {
                    AccountId = accountId ?? _state?.AccountId,
                    DisplayName = !string.IsNullOrEmpty(displayName) ? displayName : (_state?.DisplayName ?? "EpicPlayer"),
                    RefreshToken = !string.IsNullOrEmpty(refreshToken) ? refreshToken : _state?.RefreshToken,
                    AccessToken = accessToken,
                    IdToken = !string.IsNullOrEmpty(idToken) ? idToken : _state?.IdToken,
                    AccessExpiresAtUtc = DateTime.UtcNow.AddSeconds(Math.Max(120, expiresIn))
                };
                _isSessionExpired = false;
                _tokensInvalidated = false;
                _lastError = string.Empty;
                SaveToDiskLocked();
            }

            Log.Info(Tag, $"Epic OAuth token updated: user={_state.DisplayName} id={_state.AccountId} hasIdToken={!string.IsNullOrEmpty(idToken)} keys=[{string.Join(",", keys)}]");
            if (string.IsNullOrEmpty(displayName) && !string.IsNullOrEmpty(accessToken) && !string.IsNullOrEmpty(_state.AccountId))
            {
                string tok = accessToken;
                string aidStr = _state.AccountId;
                _ = Task.Run(() => TryResolveDisplayNameAsync(tok, aidStr));
            }
        }

        private async Task TryResolveDisplayNameAsync(string accessToken, string accountId)
        {
            try
            {
                // 1. OIDC userInfo endpoint
                var uReq = new HttpRequestMessage(HttpMethod.Get, "https://api.epicgames.dev/epic/oauth/v2/userInfo");
                uReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
                using var uResp = await _http.SendAsync(uReq).ConfigureAwait(false);
                if (uResp.IsSuccessStatusCode)
                {
                    string uJson = await uResp.Content.ReadAsStringAsync().ConfigureAwait(false);
                    using var doc = JsonDocument.Parse(uJson);
                    var r = doc.RootElement;
                    string? found = (r.TryGetProperty("preferred_username", out var pu) ? pu.GetString() : null)
                        ?? (r.TryGetProperty("displayName", out var dn) ? dn.GetString() : null)
                        ?? (r.TryGetProperty("name", out var nm) ? nm.GetString() : null);
                    if (!string.IsNullOrEmpty(found))
                    {
                        lock (_lock)
                        {
                            if (_state != null && _state.AccountId == accountId)
                            {
                                _state.DisplayName = found;
                                SaveToDiskLocked();
                            }
                        }
                        Log.Info(Tag, $"Resolved Epic displayName from userInfo: {found}");
                        return;
                    }
                }

                // 2. EOS Accounts endpoint fallback
                var aReq = new HttpRequestMessage(HttpMethod.Get, $"https://api.epicgames.dev/epic/id/api/v2/accounts?accountId={Uri.EscapeDataString(accountId)}");
                aReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
                using var aResp = await _http.SendAsync(aReq).ConfigureAwait(false);
                if (aResp.IsSuccessStatusCode)
                {
                    string aJson = await aResp.Content.ReadAsStringAsync().ConfigureAwait(false);
                    using var doc = JsonDocument.Parse(aJson);
                    if (doc.RootElement.ValueKind == JsonValueKind.Array && doc.RootElement.GetArrayLength() > 0)
                    {
                        var first = doc.RootElement[0];
                        string? found = first.TryGetProperty("displayName", out var dn) ? dn.GetString() : null;
                        if (!string.IsNullOrEmpty(found))
                        {
                            lock (_lock)
                            {
                                if (_state != null && _state.AccountId == accountId)
                                {
                                    _state.DisplayName = found;
                                    SaveToDiskLocked();
                                }
                            }
                            Log.Info(Tag, $"Resolved Epic displayName from accounts API: {found}");
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Log.Warn(Tag, $"DisplayName lookup error: {ex.Message}");
            }
        }

        private void CancelPendingPoll()
        {
            CancellationTokenSource? old;
            lock (_lock)
            {
                old = _pollCts;
                _pollCts = null;
                _loginPending = false;
            }
            if (old != null)
            {
                try { old.Cancel(); } catch { }
                try { old.Dispose(); } catch { }
            }
        }

        private void SetError(string err)
        {
            lock (_lock) { _lastError = err; }
        }

        private void LoadFromDisk()
        {
            try
            {
                if (!File.Exists(_authFilePath)) return;
                string json = File.ReadAllText(_authFilePath);
                using var doc = JsonDocument.Parse(json);
                var root = doc.RootElement;
                if (root.ValueKind != JsonValueKind.Object) return;

                string? ReadStr(string name)
                    => root.TryGetProperty(name, out var prop) && prop.ValueKind == JsonValueKind.String
                        ? prop.GetString()
                        : null;

                DateTime expiresAt = DateTime.MinValue;
                if (root.TryGetProperty("AccessExpiresAtUtc", out var expProp) && expProp.ValueKind == JsonValueKind.String)
                {
                    if (!expProp.TryGetDateTime(out expiresAt))
                    {
                        DateTime.TryParse(expProp.GetString(), null, System.Globalization.DateTimeStyles.RoundtripKind, out expiresAt);
                    }
                }

                var loaded = new PersistedAuth
                {
                    AccountId = ReadStr("AccountId"),
                    DisplayName = ReadStr("DisplayName"),
                    RefreshToken = ReadStr("RefreshToken"),
                    AccessToken = ReadStr("AccessToken"),
                    IdToken = ReadStr("IdToken"),
                    AccessExpiresAtUtc = expiresAt
                };

                if (!string.IsNullOrEmpty(loaded.AccountId))
                {
                    _state = loaded;
                    if (string.IsNullOrEmpty(loaded.RefreshToken))
                    {
                        _isSessionExpired = true;
                        _lastError = "Session expired — sign in again";
                    }
                    Log.Info(Tag, $"Loaded saved Epic session for {loaded.DisplayName} ({loaded.AccountId}) expired={_isSessionExpired}");
                }
            }
            catch (Exception ex)
            {
                Log.Warn(Tag, $"Failed to load epic_auth.json: {ex.Message}");
            }
        }

        private void SaveToDiskLocked()
        {
            try
            {
                if (_state == null) return;
                using var ms = new MemoryStream();
                using (var writer = new Utf8JsonWriter(ms, new JsonWriterOptions { Indented = true }))
                {
                    writer.WriteStartObject();
                    if (_state.AccountId != null) writer.WriteString("AccountId", _state.AccountId); else writer.WriteNull("AccountId");
                    if (_state.DisplayName != null) writer.WriteString("DisplayName", _state.DisplayName); else writer.WriteNull("DisplayName");
                    if (_state.RefreshToken != null) writer.WriteString("RefreshToken", _state.RefreshToken); else writer.WriteNull("RefreshToken");
                    if (_state.AccessToken != null) writer.WriteString("AccessToken", _state.AccessToken); else writer.WriteNull("AccessToken");
                    if (_state.IdToken != null) writer.WriteString("IdToken", _state.IdToken); else writer.WriteNull("IdToken");
                    writer.WriteString("AccessExpiresAtUtc", _state.AccessExpiresAtUtc.ToString("O"));
                    writer.WriteEndObject();
                }
                File.WriteAllBytes(_authFilePath, ms.ToArray());
            }
            catch (Exception ex)
            {
                Log.Warn(Tag, $"Failed to save epic_auth.json: {ex.Message}");
            }
        }
    }
}
