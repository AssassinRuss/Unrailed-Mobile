#nullable enable
using System;
using System.Collections;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Android.Util;
using Java.Net;
using a;
using Y;

namespace UnrailedAndroidHost
{
    public sealed class OfficialPhotonClient
    {
        private const string Tag = "UnrailedPhoton";

        // Photon al enum values (a/al.cs)
        public const int STATE_UNINIT = 0;
        public const int STATE_CONNECTING_NS = 1;
        public const int STATE_CONNECTED_NS = 2;
        public const int STATE_CONNECTING_MASTER = 3;
        public const int STATE_CONNECTED_MASTER = 4;
        public const int STATE_JOINING = 5;
        public const int STATE_JOINED = 6;
        public const int STATE_LEAVING = 7;
        public const int STATE_LEFT = 8;
        public const int STATE_DISCONNECTING = 9;
        public const int STATE_DISCONNECTED = 10;

        // Photon OpCodes
        private const byte OP_GET_REGIONS = 220;
        private const byte OP_AUTHENTICATE = 230;
        private const byte OP_JOIN_RANDOM = 225;
        private const byte OP_JOIN_GAME = 226;
        private const byte OP_SET_PROPERTIES = 252;
        private const byte OP_RAISE_EVENT = 253;
        private const byte OP_LEAVE = 254;

        private sealed class ActorState
        {
            public int ActorNr;
            public string NickName = string.Empty;
            public string UserId = string.Empty;
            public byte[] CustomData = new byte[84];
            public bool IsInactive;
        }

        private sealed class QueuedEvent
        {
            public int SenderActor;
            public byte Code;
            public byte[] Data = Array.Empty<byte>();
        }

        private sealed class PhotonConnection : IDisposable
        {
            public readonly Java.Net.Socket Sock;
            public readonly Stream Input;
            public readonly Stream Output;
            public readonly CancellationTokenSource Cts = new();
            private readonly ConcurrentQueue<byte[]> _sendQueue = new();
            private readonly SemaphoreSlim _sendSignal = new(0);
            private readonly Action<PhotonConnection> _onFault;
            private long _lastServerActivityTicks;
            private int _disposed;

            public CancellationToken Token => Cts.Token;

            public long LastServerActivityTicks => Volatile.Read(ref _lastServerActivityTicks);

            public PhotonConnection(Java.Net.Socket sock, Stream input, Stream output, Action<PhotonConnection> onFault)
            {
                Sock = sock;
                Input = input;
                Output = output;
                _onFault = onFault;
                _lastServerActivityTicks = Environment.TickCount64;
                var writerThread = new Thread(WriterLoop) { IsBackground = true, Name = "PhotonWriter" };
                writerThread.Start();
            }

            public void TouchActivity()
            {
                Volatile.Write(ref _lastServerActivityTicks, Environment.TickCount64);
            }

            public bool EnqueueFrame(byte[] frame)
            {
                if (Volatile.Read(ref _disposed) != 0 || Cts.IsCancellationRequested)
                    return false;
                _sendQueue.Enqueue(frame);
                try { _sendSignal.Release(); }
                catch { return false; }
                return true;
            }

            private void WriterLoop()
            {
                try
                {
                    var ct = Cts.Token;
                    while (!ct.IsCancellationRequested)
                    {
                        _sendSignal.Wait(ct);
                        while (!ct.IsCancellationRequested && _sendQueue.TryDequeue(out var frame))
                        {
                            Output.Write(frame, 0, frame.Length);
                        }
                        if (!ct.IsCancellationRequested)
                        {
                            Output.Flush();
                        }
                    }
                }
                catch (OperationCanceledException) { }
                catch (System.Exception ex)
                {
                    if (Volatile.Read(ref _disposed) == 0 && !Cts.IsCancellationRequested)
                    {
                        Log.Warn(Tag, $"TCP writer exited: {ex.Message}");
                        _onFault(this);
                    }
                }
            }

            public void Dispose()
            {
                if (Interlocked.Exchange(ref _disposed, 1) != 0)
                    return;
                try { Cts.Cancel(); } catch { }
                try { Input.Close(); } catch { }
                try { Output.Close(); } catch { }
                try { Sock.Close(); } catch { }
                try { Sock.Dispose(); } catch { }
                try { _sendSignal.Dispose(); } catch { }
                try { Cts.Dispose(); } catch { }
            }
        }

        private readonly object _connSwitchLock = new();
        private readonly object _dataLock = new();
        private readonly object _serviceLock = new();

        public event Action? AuthTokenRejected;
        public Func<string?>? RefreshAuthParamsProvider;

        private volatile int _state = STATE_DISCONNECTED;
        private volatile int _lastJoinError;
        private volatile bool _initialized;
        private volatile string _statusText = "Idle";

        private string _appId = string.Empty;
        private string _appVersion = "2.1-Cross";
        private string _nameServerHost = "ns.exitgames.com";
        private string _region = string.Empty;
        private string _masterAddr = string.Empty;
        private string _nickName = string.Empty;
        private string _userId = string.Empty;
        private int _authMode = 3;
        private string _authParams = string.Empty;
        private string _secret = string.Empty;

        private volatile PhotonConnection? _conn;
        private readonly ConcurrentDictionary<byte, TaskCompletionSource<PhotonGpBinary.IncomingMessage>> _pendingOps = new();

        // Queues drained synchronously on Service() thread
        private readonly ConcurrentQueue<List<an>> _pendingRegions = new();
        private readonly ConcurrentQueue<(string host, int ping)> _pendingPings = new();
        private readonly ConcurrentQueue<QueuedEvent> _pendingEvents = new();

        // Room & Actors state
        private int _localActorNr = -1;
        private int _masterActorNr = -1;
        private bool _playersPolledForRoom;
        private int _heldSelfJoinActor = -1;
        private volatile int _serviceThreadId;
        private string _roomName = string.Empty;
        private bool _roomIsOpen = true;
        private bool _roomIsVisible = true;
        private int _roomMaxPlayers = 4;
        private int _roomC0 = 1;
        private int _roomC1;
        private int _roomC3;
        private int _roomC4;
        private int _roomC5;
        private int _roomC6 = 14;
        private byte[] _localCustomData = new byte[84];
        private readonly Dictionary<int, ActorState> _actors = new();
        private readonly HashSet<int> _joinEmittedActors = new();

        public int CurrentState => _state;
        public bool IsInitialized => _initialized;
        public string StatusSummary => _statusText;

        public void InstallHooks()
        {
            aO.HookIsInitialized = () => _initialized;
            aO.HookInit = Init;
            aO.HookPingRegion = PingRegion;
            aO.HookDispose = Dispose;
            aO.HookDisconnect = Disconnect;
            aO.HookConnectToNameServer = ConnectToNameServer;
            aO.HookConnectToRegionMaster = ConnectToRegionMaster;
            aO.HookGetState = () => _state;
            aO.HookGetLastJoinError = () => _lastJoinError;
            aO.HookService = Service;
            aO.HookOpJoinOrCreateRoom = OpJoinOrCreateRoom;
            aO.HookOpJoinRoom = OpJoinRoom;
            aO.HookOpJoinRandomRoom = OpJoinRandomRoom;
            aO.HookOpLeaveRoom = OpLeaveRoom;
            aO.HookSetRoomSettings = SetRoomSettings;
            aO.HookSetRoomPlayerCountAndScore = SetRoomPlayerCountAndScore;
            aO.HookGetIdInRoom = () => _localActorNr;
            aO.HookOpRaiseEvent = OpRaiseEvent;
            aO.HookSetLocalPlayerData = SetLocalPlayerData;
            aO.HookGetLocalPlayer = GetLocalPlayer;
            aO.HookGetPlayersInRoom = GetPlayersInRoom;
            aO.HookGetCurrentRoom = GetCurrentRoom;
        }

        public bool Init(string appId, string appVersion)
        {
            _appId = appId ?? string.Empty;
            _appVersion = string.IsNullOrEmpty(appVersion) ? "2.1-Cross" : appVersion;
            _initialized = true;
            _state = STATE_DISCONNECTED;
            _lastJoinError = 0;
            _statusText = "Initialized";
            Log.Info(Tag, $"Init appId={_appId} ver={_appVersion}");
            return true;
        }

        public void Dispose()
        {
            Disconnect();
            _initialized = false;
        }

        public void Disconnect()
        {
            int prevState = _state;
            string prevStatus = _statusText;
            if (prevState != STATE_DISCONNECTED && prevState != STATE_UNINIT)
            {
                string st = Environment.StackTrace;
                string[] lines = st.Split('\n');
                string brief = string.Join(" <- ", lines.Length > 5 ? lines[1..5] : lines).Replace("\r", "").Trim();
                Log.Info(Tag, $"Disconnect() from state={prevState} ({prevStatus}) | {brief}");
            }
            CloseConnection();
            lock (_dataLock)
            {
                _localActorNr = -1;
                _masterActorNr = -1;
                _playersPolledForRoom = false;
                _heldSelfJoinActor = -1;
                _actors.Clear();
                _joinEmittedActors.Clear();
            }
            while (_pendingRegions.TryDequeue(out _)) { }
            while (_pendingEvents.TryDequeue(out _)) { }
            _state = STATE_DISCONNECTED;
            _statusText = "Disconnected";
        }

        public bool ConnectToNameServer(string appId, string nsAddr, string nick, int authMode, string userId, string authParams)
        {
            CloseConnection();
            _appId = appId ?? _appId;
            _nameServerHost = string.IsNullOrEmpty(nsAddr) ? "ns.exitgames.com" : nsAddr.Split(':')[0];
            _nickName = nick ?? string.Empty;
            _authMode = authMode;
            _userId = userId ?? string.Empty;
            _authParams = authParams ?? string.Empty;
            _lastJoinError = 0;

            if (string.IsNullOrEmpty(_authParams) ||
                _authParams.Contains("token=&", StringComparison.Ordinal) ||
                _authParams.EndsWith("ownershipToken=", StringComparison.Ordinal) ||
                _authParams.Contains("android_local_token", StringComparison.Ordinal))
            {
                _statusText = "Sign in to Epic Games in NET menu first";
                _lastJoinError = 32755;
                _state = STATE_DISCONNECTED;
                Log.Warn(Tag, "ConnectToNameServer aborted: missing Epic OAuth / Ownership tokens");
                return false;
            }

            _state = STATE_CONNECTING_NS;
            _statusText = "Connecting to NameServer...";

            Log.Info(Tag, $"ConnectToNameServer ns={_nameServerHost} nick={_nickName} uid={_userId}");
            if (Thread.CurrentThread.IsThreadPoolThread)
            {
                return ConnectNameServerAsync().GetAwaiter().GetResult();
            }
            _ = Task.Run(ConnectNameServerAsync);
            return true;
        }

        private async Task<bool> ConnectNameServerAsync()
        {
            try
            {
                if (!await OpenAndInitTcpAsync(_nameServerHost, 4533).ConfigureAwait(false))
                {
                    _statusText = "NameServer connect failed";
                    _state = STATE_DISCONNECTED;
                    return false;
                }

                var req = new Dictionary<byte, object?> { { 224, _appId } };
                var resp = await SendOpAndWaitAsync(OP_GET_REGIONS, req, 7000).ConfigureAwait(false);
                if (resp == null || resp.ReturnCode != 0)
                {
                    _statusText = $"GetRegions failed: {resp?.ReturnCode}";
                    _state = STATE_DISCONNECTED;
                    CloseConnection();
                    return false;
                }

                string[] names = resp.Parameters.TryGetValue(210, out var nObj) && nObj is string[] na ? na : Array.Empty<string>();
                string[] addrs = resp.Parameters.TryGetValue(230, out var aObj) && aObj is string[] aa ? aa : Array.Empty<string>();
                int cnt = Math.Min(names.Length, addrs.Length);
                var list = new List<an>(cnt);
                for (int i = 0; i < cnt; i++)
                {
                    list.Add(new an { Eu = names[i], EV = addrs[i] });
                }

                _pendingRegions.Enqueue(list);
                _state = STATE_CONNECTED_NS;
                _statusText = $"Connected NS ({cnt} regions)";
                Log.Info(Tag, $"GetRegions OK: {cnt} regions received");
                return true;
            }
            catch (Exception ex)
            {
                Log.Error(Tag, $"ConnectNameServerAsync err: {ex.Message}");
                _statusText = $"NS error: {ex.Message}";
                _state = STATE_DISCONNECTED;
                CloseConnection();
                return false;
            }
        }

        public void PingRegion(string host)
        {
            if (string.IsNullOrWhiteSpace(host)) return;
            _ = Task.Run(() =>
            {
                int rtt = 9999;
                try
                {
                    using var sock = ConnectTcpDualStackSync(host, 4530, 1500);
                    if (sock != null)
                    {
                        sock.SoTimeout = 1500;
                        var input = sock.InputStream;
                        var output = sock.OutputStream;
                        if (input != null && output != null)
                        {
                            byte[] initFrame = PhotonGpBinary.WrapTcpFrame(PhotonGpBinary.BuildInitRequest(_appId));
                            var sw = Stopwatch.StartNew();
                            output.Write(initFrame, 0, initFrame.Length);
                            output.Flush();
                            var msg = PhotonGpBinary.ReadNextTcpMessage(input);
                            sw.Stop();
                            if (msg != null)
                            {
                                rtt = Math.Max(1, (int)sw.ElapsedMilliseconds);
                            }
                        }
                    }
                }
                catch
                {
                    rtt = 9999;
                }
                Log.Info(Tag, $"PingRegion {host} -> {rtt}ms");
                _pendingPings.Enqueue((host, rtt));
            });
        }

        public bool ConnectToRegionMaster(string appId, string region, string masterAddr, string nick, int authMode, string userId, string authParams)
        {
            _appId = appId ?? _appId;
            _region = region ?? string.Empty;
            _masterAddr = masterAddr ?? string.Empty;
            _nickName = nick ?? _nickName;
            _authMode = authMode;
            _userId = userId ?? _userId;
            _authParams = authParams ?? _authParams;
            _lastJoinError = 0;
            _state = STATE_CONNECTING_MASTER;
            _statusText = $"Authenticating [{_region}]...";

            Log.Info(Tag, $"ConnectToRegionMaster region={_region} master={_masterAddr} uid={_userId}");
            _ = Task.Run(ConnectRegionMasterAsync);
            return true;
        }

        private async Task<bool> ConnectRegionMasterAsync()
        {
            try
            {
                var currentConn = _conn;
                if (currentConn == null || currentConn.Token.IsCancellationRequested || !currentConn.Sock.IsConnected || currentConn.Sock.IsClosed)
                {
                    if (!await OpenAndInitTcpAsync(_nameServerHost, 4533).ConfigureAwait(false))
                    {
                        _statusText = "NS reconnect failed";
                        _state = STATE_DISCONNECTED;
                        return false;
                    }
                }

                var authReq = new Dictionary<byte, object?>
                {
                    { 220, _appVersion },
                    { 224, _appId },
                    { 225, _userId },
                    { 210, _region }
                };
                if (_authMode == 3)
                {
                    authReq[217] = (byte)13; // CustomAuthenticationType.Epic
                }
                if (!string.IsNullOrEmpty(_authParams))
                {
                    authReq[216] = _authParams;
                }

                var nsResp = await SendOpAndWaitAsync(OP_AUTHENTICATE, authReq, 8000).ConfigureAwait(false);
                if (nsResp == null)
                {
                    Log.Warn(Tag, "NS Op 230 timed out or socket closed; reopening NameServer TCP and retrying once...");
                    if (await OpenAndInitTcpAsync(_nameServerHost, 4533).ConfigureAwait(false))
                    {
                        nsResp = await SendOpAndWaitAsync(OP_AUTHENTICATE, authReq, 8000).ConfigureAwait(false);
                    }
                }

                if (nsResp == null || nsResp.ReturnCode != 0)
                {
                    short code = nsResp?.ReturnCode ?? -1;
                    string dbg = nsResp?.DebugMessage ?? "Auth failed";
                    Log.Error(Tag, $"Photon NS Auth failed rc={code} dbg={dbg}");
                    if (code == 32755)
                    {
                        AuthTokenRejected?.Invoke();
                    }
                    _lastJoinError = code;
                    _statusText = $"Auth err {code}: {dbg}";
                    _state = STATE_DISCONNECTED;
                    CloseConnection();
                    return false;
                }

                _secret = nsResp.Parameters.TryGetValue(221, out var sObj) ? (sObj as string ?? string.Empty) : string.Empty;
                string addr = nsResp.Parameters.TryGetValue(230, out var mObj) && mObj is string ms && !string.IsNullOrEmpty(ms) ? ms : _masterAddr;
                if (!string.IsNullOrEmpty(addr)) _masterAddr = addr;

                Log.Info(Tag, $"NS Auth OK -> Master={_masterAddr} secretLen={_secret.Length}");

                return await ConnectAndAuthMasterAsync().ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                Log.Error(Tag, $"ConnectRegionMasterAsync err: {ex}");
                _statusText = $"Master err: {ex.Message}";
                _state = STATE_DISCONNECTED;
                CloseConnection();
                return false;
            }
        }

        private async Task<bool> ConnectAndAuthMasterAsync()
        {
            if (!TrySplitHostPort(_masterAddr, 4530, out string host, out int port))
            {
                _statusText = $"Invalid master addr: {_masterAddr}";
                _state = STATE_DISCONNECTED;
                return false;
            }

            if (!await OpenAndInitTcpAsync(host, port).ConfigureAwait(false))
            {
                _statusText = $"Master connect failed ({_masterAddr})";
                _state = STATE_DISCONNECTED;
                return false;
            }

            var req = new Dictionary<byte, object?> { { 221, _secret } };
            var resp = await SendOpAndWaitAsync(OP_AUTHENTICATE, req, 7000).ConfigureAwait(false);
            if (resp == null || resp.ReturnCode != 0)
            {
                short code = resp?.ReturnCode ?? -1;
                string dbg = resp?.DebugMessage ?? "Master auth failed";
                Log.Error(Tag, $"Master Auth failed rc={code} dbg={dbg}");
                if (code == 32755)
                {
                    AuthTokenRejected?.Invoke();
                }
                _lastJoinError = code;
                _statusText = $"Master auth err {code}: {dbg}";
                _state = STATE_DISCONNECTED;
                CloseConnection();
                return false;
            }

            _state = STATE_CONNECTED_MASTER;
            _statusText = $"Online [{_region}]";
            Log.Info(Tag, $"Connected to Master [{_region}]");
            return true;
        }

        private async Task<bool> ReconnectMasterOrReauthAsync()
        {
            if (await ConnectAndAuthMasterAsync().ConfigureAwait(false))
                return true;
            if (!string.IsNullOrEmpty(_region))
            {
                Log.Warn(Tag, "Master reconnect failed (expired secret?); re-authenticating via NameServer...");
                string? freshParams = RefreshAuthParamsProvider?.Invoke();
                if (!string.IsNullOrEmpty(freshParams))
                {
                    _authParams = freshParams;
                }
                return await ConnectRegionMasterAsync().ConfigureAwait(false);
            }
            return false;
        }

        public bool OpJoinOrCreateRoom(string roomName, bool isVisible, int playerCount, int gameMode, int lobbyStatus, int platform)
        {
            if (_state != STATE_CONNECTED_MASTER) return false;
            _lastJoinError = 0;
            _state = STATE_JOINING;
            _statusText = $"Creating/joining {roomName}...";

            lock (_dataLock)
            {
                _roomName = roomName ?? string.Empty;
                _roomIsOpen = true;
                _roomIsVisible = isVisible;
                _roomMaxPlayers = 4;
                _roomC0 = playerCount;
                _roomC1 = lobbyStatus;
                _roomC3 = platform;
                _roomC4 = gameMode;
                _roomC5 = 0;
                _roomC6 = 1;
            }

            var gameProps = new Hashtable
            {
                { "C0", playerCount },
                { "C1", lobbyStatus },
                { "C2", _roomName },
                { "C3", platform },
                { "C4", gameMode },
                { "C5", 0 },
                { "C6", 1 },
                { "maxPlayers", 4 },
                { (byte)255, (byte)4 },
                { (byte)253, true },
                { (byte)254, isVisible },
                { (byte)250, new[] { "C0", "C1", "C2", "C3", "C4", "C5", "C6" } }
            };

            _ = Task.Run(() => ExecuteJoinFlowAsync(OP_JOIN_GAME, _roomName, joinMode: 1, sqlFilter: null, gameProps));
            return true;
        }

        public bool OpJoinRoom(string roomName)
        {
            if (_state != STATE_CONNECTED_MASTER) return false;
            _lastJoinError = 0;
            _state = STATE_JOINING;
            _statusText = $"Joining {roomName}...";
            _ = Task.Run(() => ExecuteJoinFlowAsync(OP_JOIN_GAME, roomName ?? string.Empty, joinMode: 0, sqlFilter: null, gameProps: null));
            return true;
        }

        public bool OpJoinRandomRoom(string sqlFilter)
        {
            if (_state != STATE_CONNECTED_MASTER) return false;
            _lastJoinError = 0;
            _state = STATE_JOINING;
            _statusText = "Searching random match...";
            _ = Task.Run(() => ExecuteJoinFlowAsync(OP_JOIN_RANDOM, string.Empty, joinMode: 0, sqlFilter: sqlFilter ?? string.Empty, gameProps: null));
            return true;
        }

        private async Task ExecuteJoinFlowAsync(byte masterOp, string roomName, byte joinMode, string? sqlFilter, Hashtable? gameProps)
        {
            try
            {
                var masterReq = new Dictionary<byte, object?>
                {
                    { 213, "myLobby" },
                    { 212, (byte)2 } // SQL_LOBBY
                };

                if (masterOp == OP_JOIN_RANDOM)
                {
                    masterReq[223] = (byte)0; // FillRoom
                    if (!string.IsNullOrEmpty(sqlFilter))
                        masterReq[245] = sqlFilter;
                }
                else
                {
                    masterReq[255] = roomName;
                    masterReq[215] = joinMode;
                    masterReq[250] = true;
                    masterReq[239] = true;
                    masterReq[232] = true;
                    if (gameProps != null)
                        masterReq[248] = gameProps;
                }

                var mResp = await SendOpAndWaitAsync(masterOp, masterReq, 8000).ConfigureAwait(false);
                if (mResp == null || mResp.ReturnCode != 0)
                {
                    short code = mResp?.ReturnCode ?? 32758;
                    Log.Warn(Tag, $"Master join op={masterOp} failed rc={code} dbg={mResp?.DebugMessage}");
                    _lastJoinError = code;
                    _statusText = $"Join failed ({code})";
                    _state = STATE_CONNECTED_MASTER;
                    return;
                }

                string gsAddr = mResp.Parameters.TryGetValue(230, out var aObj) ? (aObj as string ?? string.Empty) : string.Empty;
                string actualRoom = mResp.Parameters.TryGetValue(255, out var rObj) && rObj is string rs && !string.IsNullOrEmpty(rs) ? rs : roomName;
                if (mResp.Parameters.TryGetValue(221, out var secObj) && secObj is string newSec && !string.IsNullOrEmpty(newSec))
                {
                    _secret = newSec;
                }

                if (!TrySplitHostPort(gsAddr, 4531, out string gsHost, out int gsPort))
                {
                    _lastJoinError = -1;
                    _statusText = $"Invalid GameServer addr: {gsAddr}";
                    await ReconnectMasterOrReauthAsync().ConfigureAwait(false);
                    return;
                }

                Log.Info(Tag, $"Master join OK -> room={actualRoom} GS={gsAddr}");

                if (!await OpenAndInitTcpAsync(gsHost, gsPort).ConfigureAwait(false))
                {
                    _lastJoinError = -1;
                    _statusText = "GameServer connect failed";
                    await ReconnectMasterOrReauthAsync().ConfigureAwait(false);
                    return;
                }

                var gsAuthResp = await SendOpAndWaitAsync(OP_AUTHENTICATE, new Dictionary<byte, object?> { { 221, _secret } }, 7000).ConfigureAwait(false);
                if (gsAuthResp == null || gsAuthResp.ReturnCode != 0)
                {
                    _lastJoinError = gsAuthResp?.ReturnCode ?? -1;
                    _statusText = $"GS Auth failed ({_lastJoinError})";
                    await ReconnectMasterOrReauthAsync().ConfigureAwait(false);
                    return;
                }

                byte[] customCopy;
                lock (_dataLock)
                {
                    _localActorNr = -1;
                    _masterActorNr = -1;
                    _playersPolledForRoom = false;
                    _heldSelfJoinActor = -1;
                    _actors.Clear();
                    _joinEmittedActors.Clear();
                    _roomName = actualRoom;
                    customCopy = (byte[])_localCustomData.Clone();
                }

                var actorProps = new Hashtable
                {
                    { (byte)255, _nickName },
                    { "Players", customCopy },
                    { "GAS", new byte[] { 0xDE } }
                };

                var gsJoinReq = new Dictionary<byte, object?>
                {
                    { 255, actualRoom },
                    { 215, joinMode },
                    { 249, actorProps },
                    { 250, true },
                    { 239, true },
                    { 232, true }
                };
                if (joinMode == 1 && gameProps != null)
                {
                    gsJoinReq[248] = gameProps;
                    gsJoinReq[213] = "myLobby";
                    gsJoinReq[212] = (byte)2;
                }

                var gsResp = await SendOpAndWaitAsync(OP_JOIN_GAME, gsJoinReq, 8000).ConfigureAwait(false);
                if (gsResp == null || gsResp.ReturnCode != 0)
                {
                    _lastJoinError = gsResp?.ReturnCode ?? 32758;
                    Log.Warn(Tag, $"GS join failed rc={_lastJoinError} dbg={gsResp?.DebugMessage}");
                    _statusText = $"Room join err ({_lastJoinError})";
                    await ReconnectMasterOrReauthAsync().ConfigureAwait(false);
                    return;
                }

                int myActor = gsResp.Parameters.TryGetValue(254, out var actObj) ? ToInt(actObj, 1) : 1;
                lock (_dataLock)
                {
                    _localActorNr = myActor;
                    _playersPolledForRoom = false;
                    if (gsResp.Parameters.TryGetValue(252, out var listObj))
                    {
                        if (listObj is int[] actorIds)
                        {
                            foreach (int aNr in actorIds)
                            {
                                if (aNr > 0 && !_actors.ContainsKey(aNr))
                                    _actors[aNr] = new ActorState { ActorNr = aNr };
                            }
                        }
                        else if (listObj is object?[] objArr)
                        {
                            foreach (var ao in objArr)
                            {
                                int aNr = ToInt(ao, -1);
                                if (aNr > 0 && !_actors.ContainsKey(aNr))
                                    _actors[aNr] = new ActorState { ActorNr = aNr };
                            }
                        }
                    }
                    if (gsResp.Parameters.TryGetValue(248, out var gpObj) && gpObj is Dictionary<object, object?> gpDict)
                    {
                        ApplyGamePropertiesLocked(gpDict);
                    }
                    if (gsResp.Parameters.TryGetValue(249, out var apObj) && apObj is Dictionary<object, object?> apDict)
                    {
                        foreach (var kv in apDict)
                        {
                            int aNr = ToInt(kv.Key, -1);
                            if (aNr > 0 && kv.Value is Dictionary<object, object?> props)
                            {
                                UpsertActorPropsLocked(aNr, props);
                            }
                        }
                    }
                    if (!_actors.TryGetValue(myActor, out var selfState))
                    {
                        selfState = new ActorState { ActorNr = myActor };
                        _actors[myActor] = selfState;
                    }
                    if (string.IsNullOrEmpty(selfState.NickName)) selfState.NickName = _nickName;
                    if (string.IsNullOrEmpty(selfState.UserId)) selfState.UserId = _userId;
                    selfState.CustomData = (byte[])_localCustomData.Clone();

                    if (_masterActorNr <= 0)
                    {
                        _masterActorNr = ComputeLowestActorLocked();
                    }
                    // Hold self join event 255 until n.nz polls GetPlayersInRoom() on its Service thread,
                    // preventing instant disconnect on second/random room join when BaA is temporarily empty.
                    _heldSelfJoinActor = myActor;
                    _state = STATE_JOINED;
                }

                _statusText = $"In room {actualRoom} (#{myActor})";
                Log.Info(Tag, $"Joined room '{actualRoom}' as actorNr={myActor} master={_masterActorNr}");
            }
            catch (Exception ex)
            {
                Log.Error(Tag, $"ExecuteJoinFlowAsync err: {ex}");
                _lastJoinError = -1;
                _statusText = $"Join err: {ex.Message}";
                await ReconnectMasterOrReauthAsync().ConfigureAwait(false);
            }
        }

        public bool OpLeaveRoom()
        {
            if (_state != STATE_JOINED && _state != STATE_JOINING) return false;
            _state = STATE_LEAVING;
            _statusText = "Leaving room...";
            _ = Task.Run(async () =>
            {
                try
                {
                    await SendOpNoWaitAsync(OP_LEAVE, new Dictionary<byte, object?>()).ConfigureAwait(false);
                }
                catch { }
                lock (_dataLock)
                {
                    _localActorNr = -1;
                    _masterActorNr = -1;
                    _playersPolledForRoom = false;
                    _heldSelfJoinActor = -1;
                    _actors.Clear();
                    _joinEmittedActors.Clear();
                }
                while (_pendingEvents.TryDequeue(out _)) { }
                await ReconnectMasterOrReauthAsync().ConfigureAwait(false);
            });
            return true;
        }

        public bool SetRoomSettings(string name, bool isOpen, bool isVisible, int playerCount, int gameMode, int lobbyStatus, int platform, int aaJ)
        {
            if (_state != STATE_JOINED) return false;
            lock (_dataLock)
            {
                if (!string.IsNullOrEmpty(name)) _roomName = name;
                _roomIsOpen = isOpen;
                _roomIsVisible = isVisible;
                _roomC0 = playerCount;
                _roomC1 = lobbyStatus;
                _roomC3 = platform;
                _roomC4 = gameMode;
                _roomC6 = aaJ;
            }

            var props = new Hashtable
            {
                { (byte)253, isOpen },
                { (byte)254, isVisible },
                { "C0", playerCount },
                { "C1", lobbyStatus },
                { "C2", name ?? _roomName },
                { "C3", platform },
                { "C4", gameMode },
                { "C6", aaJ }
            };
            SendFireAndForgetOp(OP_SET_PROPERTIES, new Dictionary<byte, object?>
            {
                { 251, props },
                { 250, true }
            });
            return true;
        }

        public bool SetRoomPlayerCountAndScore(int playerCount, int score)
        {
            if (_state != STATE_JOINED) return false;
            lock (_dataLock)
            {
                _roomC0 = playerCount;
                _roomC5 = score;
            }
            var props = new Hashtable
            {
                { "C0", playerCount },
                { "C5", score }
            };
            SendFireAndForgetOp(OP_SET_PROPERTIES, new Dictionary<byte, object?>
            {
                { 251, props },
                { 250, true }
            });
            return true;
        }

        public void SetLocalPlayerData(byte[] data)
        {
            byte[] copy = new byte[84];
            if (data != null)
            {
                Buffer.BlockCopy(data, 0, copy, 0, Math.Min(84, data.Length));
            }
            int actorNr;
            lock (_dataLock)
            {
                _localCustomData = copy;
                actorNr = _localActorNr;
                if (actorNr > 0 && _actors.TryGetValue(actorNr, out var st))
                {
                    st.CustomData = (byte[])copy.Clone();
                }
            }
            if (_state == STATE_JOINED && actorNr > 0)
            {
                var props = new Hashtable
                {
                    { "Players", copy },
                    { "GAS", new byte[] { 0xDE } }
                };
                SendFireAndForgetOp(OP_SET_PROPERTIES, new Dictionary<byte, object?>
                {
                    { 254, actorNr },
                    { 251, props },
                    { 250, true }
                });
            }
        }

        public bool OpRaiseEvent(byte eventCode, byte[] data, int len, bool reliable, int targetActor)
        {
            if (_state != STATE_JOINED) return false;
            byte[] slice = Array.Empty<byte>();
            if (data != null && len > 0)
            {
                int actualLen = Math.Min(len, data.Length);
                slice = new byte[actualLen];
                Buffer.BlockCopy(data, 0, slice, 0, actualLen);
            }

            var req = new Dictionary<byte, object?>
            {
                { 244, eventCode },
                { 245, slice }
            };
            if (targetActor > 0)
            {
                req[252] = new[] { targetActor };
            }
            else
            {
                req[246] = (byte)0; // ReceiverGroup.Others
            }

            SendFireAndForgetOp(OP_RAISE_EVENT, req);
            return true;
        }

        public am GetLocalPlayer()
        {
            lock (_dataLock)
            {
                if (_localActorNr > 0 && _actors.TryGetValue(_localActorNr, out var st))
                {
                    return ToAm(st);
                }
                return ToAm(new ActorState
                {
                    ActorNr = _localActorNr,
                    NickName = _nickName,
                    UserId = _userId,
                    CustomData = _localCustomData
                });
            }
        }

        public List<KeyValuePair<int, am>> GetPlayersInRoom()
        {
            var list = new List<KeyValuePair<int, am>>(4);
            int curTid = Thread.CurrentThread.ManagedThreadId;
            int svcTid = _serviceThreadId;
            lock (_dataLock)
            {
                if (_state == STATE_JOINED && _localActorNr > 0 && (svcTid == 0 || curTid == svcTid))
                {
                    _playersPolledForRoom = true;
                }
                foreach (var kv in _actors)
                {
                    list.Add(new KeyValuePair<int, am>(kv.Key, ToAm(kv.Value)));
                }
            }
            list.Sort((a, b) => a.Key - b.Key);
            return list;
        }

        public unsafe aN GetCurrentRoom()
        {
            var r = default(aN);
            lock (_dataLock)
            {
                string safeName = _roomName ?? string.Empty;
                if (safeName.Length > 0 && safeName.Length < 4)
                    safeName = safeName.PadRight(4, '0');
                else if (safeName.Length == 0 && _state == STATE_JOINED)
                    safeName = "room0000";
                WriteFixedUtf8(r.EP, 60, safeName);
                r.Ep = _masterActorNr;
                r.EQ = _actors.Count;
                r.Eq = _roomC0;
                r.ER = _roomC4;
                r.Er = _roomC1;
                r.ES = _roomMaxPlayers;
                r.Es = _roomC3;
                r.ET = _roomC6;
                r.A(_roomIsOpen);
                r.a(_roomIsVisible);
            }
            return r;
        }

        public void Service()
        {
            lock (_serviceLock)
            {
                _serviceThreadId = Thread.CurrentThread.ManagedThreadId;
                while (_pendingRegions.TryDequeue(out var regions))
                {
                    aO.EW.Ey?.Invoke(regions);
                }

                while (_pendingPings.TryDequeue(out var ping))
                {
                    string host = ping.host;
                    int ms = ping.ping == 0 ? 9999 : ping.ping;
                    var item = new YL<string, int>(host, ms);
                    lock (aO.EW.EX)
                    {
                        bool found = false;
                        for (int i = 0; i < aO.EW.EX.Count; i++)
                        {
                            if (aO.EW.EX[i].cEA == host)
                            {
                                if (ms != 9999) aO.EW.EX[i] = item;
                                found = true;
                                break;
                            }
                        }
                        if (!found) aO.EW.EX.Add(item);
                    }
                }

                int heldSelf = -1;
                List<int>? deferredOthers = null;
                lock (_dataLock)
                {
                    if (_playersPolledForRoom &&
                        _heldSelfJoinActor > 0 &&
                        _state == STATE_JOINED &&
                        _joinEmittedActors.Add(_heldSelfJoinActor))
                    {
                        heldSelf = _heldSelfJoinActor;
                        _heldSelfJoinActor = -1;
                    }
                    if (_playersPolledForRoom && _state == STATE_JOINED && _localActorNr > 0)
                    {
                        foreach (var aNr in _actors.Keys)
                        {
                            if (aNr > 0 && aNr != _heldSelfJoinActor && _joinEmittedActors.Add(aNr))
                            {
                                (deferredOthers ??= new List<int>()).Add(aNr);
                            }
                        }
                    }
                }
                if (heldSelf > 0)
                {
                    int localCnt = _localCustomData.Length >= 4 ? BitConverter.ToInt32(_localCustomData, 0) : -1;
                    Log.Info(Tag, $"Service emitting self join 255 actor={heldSelf} localPlayerCount={localCnt}");
                    aO.EW.EY?.Invoke(heldSelf, 255, Array.Empty<byte>(), 0);
                }
                if (deferredOthers != null)
                {
                    deferredOthers.Sort();
                    foreach (int otherActor in deferredOthers)
                    {
                        Log.Info(Tag, $"Service emitting join 255 actor={otherActor}");
                        aO.EW.EY?.Invoke(otherActor, 255, Array.Empty<byte>(), 0);
                    }
                }

                while (_pendingEvents.TryDequeue(out var ev))
                {
                    aO.EW.EY?.Invoke(ev.SenderActor, ev.Code, ev.Data, ev.Data.Length);
                }
            }
        }

        private unsafe am ToAm(ActorState st)
        {
            var p = default(am);
            WriteFixedUtf8(p.EL, 160, st.NickName);
            WriteFixedUtf8(p.El, 80, st.UserId);
            p.A(st.CustomData);
            p.EN = st.ActorNr;
            p.A(st.ActorNr > 0 && st.ActorNr == _masterActorNr);
            p.a(st.ActorNr > 0 && st.ActorNr == _localActorNr);
            p.B(st.IsInactive);
            return p;
        }

        private static unsafe void WriteFixedUtf8(byte* dst, int capacity, string? text)
        {
            for (int i = 0; i < capacity; i++) dst[i] = 0;
            if (string.IsNullOrEmpty(text)) return;
            byte[] utf8 = Encoding.UTF8.GetBytes(text);
            int copyLen = Math.Min(utf8.Length, capacity - 1);
            Marshal.Copy(utf8, 0, new IntPtr(dst), copyLen);
        }

        private void HandleIncomingMessage(PhotonGpBinary.IncomingMessage msg)
        {
            if (msg.IsPing) return;

            if (msg.MsgType == 0x01) // InitResponse
            {
                if (_pendingOps.TryRemove(0, out var initTcs))
                    initTcs.TrySetResult(msg);
                return;
            }

            if (msg.MsgType == 0x03 || msg.MsgType == 0x07) // OperationResponse
            {
                if (_pendingOps.TryRemove(msg.Code, out var opTcs))
                    opTcs.TrySetResult(msg);
                return;
            }

            if (msg.MsgType == 0x04) // EventData
            {
                HandleIncomingEvent(msg);
            }
        }

        private void HandleIncomingEvent(PhotonGpBinary.IncomingMessage ev)
        {
            int sender = ev.Parameters.TryGetValue(254, out var sObj) ? ToInt(sObj, -1) : -1;

            if (ev.Code == 255) // Join
            {
                bool emitJoin = false;
                lock (_dataLock)
                {
                    if (ev.Parameters.TryGetValue(249, out var pObj) && pObj is Dictionary<object, object?> props && sender > 0)
                    {
                        UpsertActorPropsLocked(sender, props);
                    }
                    else if (sender > 0 && !_actors.ContainsKey(sender))
                    {
                        _actors[sender] = new ActorState { ActorNr = sender };
                    }
                    if (_masterActorNr <= 0) _masterActorNr = ComputeLowestActorLocked();
                    if (sender > 0)
                    {
                        if (_state != STATE_JOINED || _localActorNr <= 0 || !_playersPolledForRoom)
                        {
                            if (sender == _localActorNr && _localActorNr > 0)
                            {
                                _heldSelfJoinActor = sender;
                            }
                        }
                        else if (_joinEmittedActors.Add(sender))
                        {
                            emitJoin = true;
                        }
                    }
                }
                if (emitJoin)
                {
                    _pendingEvents.Enqueue(new QueuedEvent { SenderActor = sender, Code = 255, Data = Array.Empty<byte>() });
                }
                return;
            }

            if (ev.Code == 254) // Leave
            {
                bool isInactive = ev.Parameters.TryGetValue(233, out var inactObj) && inactObj is bool b && b;
                lock (_dataLock)
                {
                    if (sender > 0)
                    {
                        if (isInactive && _actors.TryGetValue(sender, out var st))
                        {
                            st.IsInactive = true;
                        }
                        else
                        {
                            _actors.Remove(sender);
                            _joinEmittedActors.Remove(sender);
                        }
                    }
                    if (ev.Parameters.TryGetValue(203, out var mcObj))
                    {
                        _masterActorNr = ToInt(mcObj, _masterActorNr);
                    }
                    else if (sender == _masterActorNr)
                    {
                        _masterActorNr = ComputeLowestActorLocked();
                    }
                }
                _pendingEvents.Enqueue(new QueuedEvent { SenderActor = sender, Code = 254, Data = Array.Empty<byte>() });
                return;
            }

            if (ev.Code == 253) // PropertiesChanged
            {
                int targetActor = ev.Parameters.TryGetValue(253, out var tObj) ? ToInt(tObj, 0) : 0;
                if (ev.Parameters.TryGetValue(251, out var pObj) && pObj is Dictionary<object, object?> props)
                {
                    lock (_dataLock)
                    {
                        if (targetActor <= 0)
                            ApplyGamePropertiesLocked(props);
                        else
                            UpsertActorPropsLocked(targetActor, props);
                    }
                }
                return;
            }

            if (ev.Code < 210)
            {
                byte[] payload = ev.Parameters.TryGetValue(245, out var dObj) && dObj is byte[] bytes ? bytes : Array.Empty<byte>();
                _pendingEvents.Enqueue(new QueuedEvent { SenderActor = sender, Code = ev.Code, Data = payload });
            }
        }

        private void ApplyGamePropertiesLocked(Dictionary<object, object?> props)
        {
            foreach (var kv in props)
            {
                if (kv.Key is byte bk)
                {
                    switch (bk)
                    {
                        case 253: _roomIsOpen = kv.Value is bool bo ? bo : _roomIsOpen; break;
                        case 254: _roomIsVisible = kv.Value is bool bv ? bv : _roomIsVisible; break;
                        case 255: _roomMaxPlayers = ToInt(kv.Value, _roomMaxPlayers); break;
                        case 248: _masterActorNr = ToInt(kv.Value, _masterActorNr); break;
                    }
                }
                else if (kv.Key is string sk)
                {
                    switch (sk)
                    {
                        case "C0": _roomC0 = ToInt(kv.Value, _roomC0); break;
                        case "C1": _roomC1 = ToInt(kv.Value, _roomC1); break;
                        case "C2": if (kv.Value is string rn && !string.IsNullOrEmpty(rn)) _roomName = rn; break;
                        case "C3": _roomC3 = ToInt(kv.Value, _roomC3); break;
                        case "C4": _roomC4 = ToInt(kv.Value, _roomC4); break;
                        case "C5": _roomC5 = ToInt(kv.Value, _roomC5); break;
                        case "C6": _roomC6 = ToInt(kv.Value, _roomC6); break;
                        case "maxPlayers": _roomMaxPlayers = ToInt(kv.Value, _roomMaxPlayers); break;
                    }
                }
            }
        }

        private void UpsertActorPropsLocked(int actorNr, Dictionary<object, object?> props)
        {
            if (!_actors.TryGetValue(actorNr, out var st))
            {
                st = new ActorState { ActorNr = actorNr };
                _actors[actorNr] = st;
            }
            foreach (var kv in props)
            {
                if (kv.Key is byte bk)
                {
                    if (bk == 255 && kv.Value is string nick) st.NickName = nick;
                    else if (bk == 253 && kv.Value is string uid) st.UserId = uid;
                    else if (bk == 254 && kv.Value is bool inact) st.IsInactive = inact;
                }
                else if (kv.Key is string sk && sk == "Players" && kv.Value is byte[] bytes)
                {
                    st.CustomData = new byte[84];
                    Buffer.BlockCopy(bytes, 0, st.CustomData, 0, Math.Min(84, bytes.Length));
                }
            }
        }

        private int ComputeLowestActorLocked()
        {
            int best = int.MaxValue;
            foreach (var k in _actors.Keys)
            {
                if (k > 0 && k < best) best = k;
            }
            return best == int.MaxValue ? -1 : best;
        }

        private static Java.Net.Socket? ConnectTcpDualStackSync(string host, int port, int timeoutMs)
        {
            if (string.IsNullOrWhiteSpace(host)) return null;

            InetAddress[]? resolved;
            try
            {
                resolved = InetAddress.GetAllByName(host);
            }
            catch (System.Exception ex)
            {
                Log.Warn(Tag, $"DNS resolve '{host}' failed: {ex.GetType().Name}: {ex.Message}");
                return null;
            }

            if (resolved == null || resolved.Length == 0)
            {
                Log.Warn(Tag, $"DNS resolve '{host}' returned 0 addresses");
                return null;
            }

            var v4 = new List<InetAddress>(resolved.Length);
            var v6 = new List<InetAddress>(resolved.Length);
            foreach (var a in resolved)
            {
                if (a is Inet4Address) v4.Add(a);
                else v6.Add(a);
            }
            v4.AddRange(v6);

            foreach (var addr in v4)
            {
                var sock = new Java.Net.Socket();
                try
                {
                    sock.TcpNoDelay = true;
                    sock.Connect(new InetSocketAddress(addr, port), timeoutMs);
                    return sock;
                }
                catch (System.Exception ex)
                {
                    Log.Warn(Tag, $"TCP connect {host} ({addr.HostAddress}):{port} failed: {ex.GetType().Name}: {ex.Message}");
                    try { sock.Close(); } catch { }
                    try { sock.Dispose(); } catch { }
                }
            }
            return null;
        }

        private async Task<bool> OpenAndInitTcpAsync(string host, int port)
        {
            CloseConnection();

            var sock = await Task.Run(() => ConnectTcpDualStackSync(host, port, 6000)).ConfigureAwait(false);
            if (sock == null)
            {
                Log.Warn(Tag, $"OpenAndInitTcpAsync: failed to open TCP {host}:{port}");
                return false;
            }

            Stream? input = sock.InputStream;
            Stream? output = sock.OutputStream;
            if (input == null || output == null)
            {
                Log.Warn(Tag, $"OpenAndInitTcpAsync: null socket streams for {host}:{port}");
                try { sock.Close(); } catch { }
                try { sock.Dispose(); } catch { }
                return false;
            }

            PhotonConnection conn = null!;
            conn = new PhotonConnection(sock, input, output, faulty => CloseConnection(faulty));

            lock (_connSwitchLock)
            {
                _conn?.Dispose();
                _conn = conn;
            }

            var initTcs = new TaskCompletionSource<PhotonGpBinary.IncomingMessage>(TaskCreationOptions.RunContinuationsAsynchronously);
            _pendingOps[0] = initTcs;

            var readerThread = new Thread(() => ReaderLoop(conn)) { IsBackground = true, Name = "PhotonReader" };
            readerThread.Start();
            _ = Task.Run(() => PingLoopAsync(conn));

            byte[] frame = PhotonGpBinary.WrapTcpFrame(PhotonGpBinary.BuildInitRequest(_appId));
            if (!conn.EnqueueFrame(frame))
            {
                _pendingOps.TryRemove(0, out _);
                Log.Warn(Tag, $"OpenAndInitTcpAsync: failed to enqueue init for {host}:{port}");
                return false;
            }

            var done = await Task.WhenAny(initTcs.Task, Task.Delay(5000, conn.Token)).ConfigureAwait(false);
            if (done != initTcs.Task)
            {
                _pendingOps.TryRemove(0, out _);
                Log.Warn(Tag, $"OpenAndInitTcpAsync: init timeout waiting for {host}:{port}");
                return false;
            }

            var initResp = await initTcs.Task.ConfigureAwait(false);
            if (initResp.ReturnCode != 0)
            {
                Log.Warn(Tag, $"OpenAndInitTcpAsync: init rc={initResp.ReturnCode} for {host}:{port}");
            }
            return initResp.ReturnCode == 0;
        }

        private async Task<PhotonGpBinary.IncomingMessage?> SendOpAndWaitAsync(byte opCode, Dictionary<byte, object?> args, int timeoutMs)
        {
            var conn = _conn;
            if (conn == null || conn.Token.IsCancellationRequested) return null;

            var tcs = new TaskCompletionSource<PhotonGpBinary.IncomingMessage>(TaskCreationOptions.RunContinuationsAsynchronously);
            _pendingOps[opCode] = tcs;

            byte[] frame = PhotonGpBinary.WrapTcpFrame(PhotonGpBinary.BuildOperationRequest(opCode, args));
            if (!conn.EnqueueFrame(frame))
            {
                _pendingOps.TryRemove(opCode, out _);
                return null;
            }

            try
            {
                var done = await Task.WhenAny(tcs.Task, Task.Delay(timeoutMs, conn.Token)).ConfigureAwait(false);
                if (done != tcs.Task || tcs.Task.IsCanceled)
                {
                    _pendingOps.TryRemove(opCode, out _);
                    return null;
                }
                return await tcs.Task.ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                _pendingOps.TryRemove(opCode, out _);
                return null;
            }
        }

        private Task SendOpNoWaitAsync(byte opCode, Dictionary<byte, object?> args)
        {
            SendFireAndForgetOp(opCode, args);
            return Task.CompletedTask;
        }

        private void SendFireAndForgetOp(byte opCode, Dictionary<byte, object?> args)
        {
            var conn = _conn;
            if (conn == null) return;
            byte[] frame = PhotonGpBinary.WrapTcpFrame(PhotonGpBinary.BuildOperationRequest(opCode, args));
            conn.EnqueueFrame(frame);
        }

        private void ReaderLoop(PhotonConnection conn)
        {
            var ct = conn.Token;
            try
            {
                while (!ct.IsCancellationRequested)
                {
                    var msg = PhotonGpBinary.ReadNextTcpMessage(conn.Input);
                    if (msg == null)
                    {
                        if (!ct.IsCancellationRequested)
                            Log.Warn(Tag, $"TCP reader got EOF (state={_state}, status={_statusText})");
                        break;
                    }
                    conn.TouchActivity();
                    HandleIncomingMessage(msg);
                }
            }
            catch (OperationCanceledException) { }
            catch (System.Exception ex)
            {
                if (!ct.IsCancellationRequested)
                    Log.Warn(Tag, $"TCP reader exited: {ex.Message}");
            }
            finally
            {
                bool closedCurrent = false;
                lock (_connSwitchLock)
                {
                    if (ReferenceEquals(_conn, conn))
                    {
                        closedCurrent = true;
                    }
                }
                CloseConnection(conn);
                if (closedCurrent && !ct.IsCancellationRequested && (_state == STATE_CONNECTED_MASTER || _state == STATE_JOINED))
                {
                    _statusText = "Connection lost";
                    _state = STATE_DISCONNECTED;
                }
            }
        }

        private async Task PingLoopAsync(PhotonConnection conn)
        {
            var ct = conn.Token;
            try
            {
                while (!ct.IsCancellationRequested)
                {
                    await Task.Delay(1500, ct).ConfigureAwait(false);
                    if (ct.IsCancellationRequested) break;
                    if (Environment.TickCount64 - conn.LastServerActivityTicks > 10000)
                    {
                        Log.Warn(Tag, "Ping watchdog timeout (>10s silent) — closing dead socket");
                        CloseConnection(conn);
                        if (_state == STATE_CONNECTED_MASTER || _state == STATE_JOINED)
                        {
                            _statusText = "Connection lost";
                            _state = STATE_DISCONNECTED;
                        }
                        break;
                    }
                    byte[] ping = PhotonGpBinary.BuildTcpPing(Environment.TickCount);
                    conn.EnqueueFrame(ping);
                }
            }
            catch { }
        }

        private void CloseConnection(PhotonConnection? onlyIfCurrent = null)
        {
            PhotonConnection? old = null;
            lock (_connSwitchLock)
            {
                if (onlyIfCurrent == null || ReferenceEquals(_conn, onlyIfCurrent))
                {
                    old = _conn;
                    _conn = null;
                }
            }
            if (old != null || onlyIfCurrent == null)
            {
                foreach (var kv in _pendingOps)
                {
                    kv.Value.TrySetCanceled();
                }
                _pendingOps.Clear();
            }
            (old ?? onlyIfCurrent)?.Dispose();
        }

        private static bool TrySplitHostPort(string addr, int defaultPort, out string host, out int port)
        {
            host = string.Empty;
            port = defaultPort;
            if (string.IsNullOrWhiteSpace(addr)) return false;
            int idx = addr.LastIndexOf(':');
            if (idx > 0 && int.TryParse(addr.AsSpan(idx + 1), out int parsedPort))
            {
                host = addr[..idx];
                port = parsedPort;
                return !string.IsNullOrWhiteSpace(host);
            }
            host = addr.Trim();
            return true;
        }

        private static int ToInt(object? val, int fallback)
        {
            return val switch
            {
                int i => i,
                byte b => b,
                short s => s,
                long l => (int)l,
                _ => fallback
            };
        }
    }
}
