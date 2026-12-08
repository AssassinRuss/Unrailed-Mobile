#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Android.App;
using Android.OS;
using Android.Runtime;
using Android.Util;
using a;
using x;

namespace UnrailedAndroidHost
{
    [Application]
    public class UnrailedApplication : Application
    {
        private const string Tag = "UnrailedPort";

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate void ManagedMainDelegate();

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate void ManagedActionDelegate();

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate void ManagedSetIntDelegate(int val);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate void ManagedGetStrDelegate(IntPtr buf, int bufLen);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate void ManagedTextInputResultDelegate(int accepted, IntPtr utf8Text);

        private static ManagedMainDelegate? _keepAliveDelegate;
        private static ManagedGetStrDelegate? _cbStartLogin;
        private static ManagedActionDelegate? _cbLogout;
        private static ManagedActionDelegate? _cbTriggerPoll;
        private static ManagedSetIntDelegate? _cbSetOnline;
        private static ManagedGetStrDelegate? _cbGetStatus;
        private static ManagedGetStrDelegate? _cbGetManagedTelemetry;
        private static ManagedTextInputResultDelegate? _cbTextInputResult;
        private static ManagedActionDelegate? _cbClearPings;
        private static readonly object _textInputLock = new();
        private static Action<bool, string>? _pendingTextInputCallback;
        private static int _clearPingsRequested;
        private static long _prevAllocBytes;
        private static long _prevAllocTickMs;

        private static string _nativeLibDir = string.Empty;
        private static string _contentRoot = string.Empty;
        private static string _saveRoot = string.Empty;
        private static string _modeFilePath = string.Empty;
        private static readonly object _crashLogLock = new();
        private static string _lastAppId = string.Empty;
        private static string _lastAppVer = string.Empty;
        private static UnrailedApplication? _instance;
        private static EpicOnlineAuth? _epicAuth;
        private static OfficialPhotonClient? _officialPhoton;

        [DllImport("unrailed_main", CallingConvention = CallingConvention.Cdecl)]
        private static extern void unrailed_set_managed_main(ManagedMainDelegate fn);

        [DllImport("unrailed_main", CallingConvention = CallingConvention.Cdecl)]
        private static extern void unrailed_set_online_callbacks(
            ManagedGetStrDelegate startLogin,
            ManagedActionDelegate logout,
            ManagedActionDelegate triggerPoll,
            ManagedSetIntDelegate setOnlineMode,
            ManagedGetStrDelegate getOnlineStatus);

        [DllImport("unrailed_main", CallingConvention = CallingConvention.Cdecl)]
        private static extern void unrailed_set_managed_telemetry_callback(ManagedGetStrDelegate fn);

        [DllImport("unrailed_main", CallingConvention = CallingConvention.Cdecl)]
        private static extern void unrailed_set_text_input_result_callback(ManagedTextInputResultDelegate fn);

        [DllImport("unrailed_main", CallingConvention = CallingConvention.Cdecl)]
        private static extern void unrailed_set_clear_pings_callback(ManagedActionDelegate fn);

        [DllImport("unrailed_main", CallingConvention = CallingConvention.Cdecl)]
        private static extern int unrailed_request_text_input(
            [MarshalAs(UnmanagedType.LPUTF8Str)] string title,
            [MarshalAs(UnmanagedType.LPUTF8Str)] string initial,
            int maxLen);

        [DllImport("unrailed_main", CallingConvention = CallingConvention.Cdecl)]
        private static extern int unrailed_photon_get_status(IntPtr buf, int bufLen);

        public UnrailedApplication(IntPtr javaReference, JniHandleOwnership transfer)
            : base(javaReference, transfer)
        {
        }

        public override void OnCreate()
        {
            base.OnCreate();
            _instance = this;

            string contentRoot = Path.Combine(FilesDir!.AbsolutePath, "game_data");
            string saveRoot = Path.Combine(FilesDir!.AbsolutePath, "save");
            _contentRoot = contentRoot;
            _saveRoot = saveRoot;
            Directory.CreateDirectory(contentRoot);
            Directory.CreateDirectory(saveRoot);

            AndroidEnvironment.UnhandledExceptionRaiser += (_, e) =>
            {
                LogCrashToDisk("AndroidEnvironment.UnhandledException", e.Exception);
            };
            AppDomain.CurrentDomain.UnhandledException += (_, e) =>
            {
                LogCrashToDisk("AppDomain.UnhandledException", e.ExceptionObject as Exception, e.ExceptionObject?.ToString());
            };
            TaskScheduler.UnobservedTaskException += (_, e) =>
            {
                LogCrashToDisk("TaskScheduler.UnobservedTaskException", e.Exception);
                e.SetObserved();
            };

            string profilePath = Path.Combine(saveRoot, "profile.txt");
            string playerName;
            string userId;
            if (File.Exists(profilePath))
            {
                string[] lines = File.ReadAllLines(profilePath);
                playerName = lines.Length > 0 && !string.IsNullOrWhiteSpace(lines[0]) ? lines[0].Trim() : SanitizeModel();
                userId = lines.Length > 1 && !string.IsNullOrWhiteSpace(lines[1]) ? lines[1].Trim() : "ANDROID_" + Guid.NewGuid().ToString("N")[..8];
            }
            else
            {
                playerName = SanitizeModel();
                userId = "ANDROID_" + Guid.NewGuid().ToString("N")[..8];
                File.WriteAllLines(profilePath, new[] { playerName, userId });
            }

            System.Environment.SetEnvironmentVariable("UNRAILED_PLAYER_NAME", playerName);
            System.Environment.SetEnvironmentVariable("UNRAILED_USER_ID", userId);
            System.Environment.SetEnvironmentVariable("UNRAILED_CONTENT_ROOT", contentRoot);
            System.Environment.SetEnvironmentVariable("UNRAILED_SAVE_ROOT", saveRoot);

            // Mali / OpenGL ES 3.0+ optimal configuration
            System.Environment.SetEnvironmentVariable("FNA_OPENGL_FORCE_ES3", "1");
            System.Environment.SetEnvironmentVariable("SDL_OPENGL_ES_DRIVER", "1");
            System.Environment.SetEnvironmentVariable("FNA_OPENGL_DISABLE_LATESWAPTEAR", "1");
            System.Environment.SetEnvironmentVariable("FNA_GRAPHICS_ENABLE_HIGHDPI", "1");
            System.Environment.SetEnvironmentVariable("SDL_HINT_ORIENTATIONS", "LandscapeLeft LandscapeRight");
            System.Environment.SetEnvironmentVariable("SDL_HINT_TOUCH_MOUSE_EVENTS", "1");
            System.Environment.SetEnvironmentVariable("SDL_HINT_ANDROID_TRAP_BACK_BUTTON", "1");
            System.Environment.SetEnvironmentVariable("SDL_HINT_JOYSTICK_HIDAPI", "0");
            System.Environment.SetEnvironmentVariable("SDL_HINT_ACCELEROMETER_AS_JOYSTICK", "0");

            try
            {
                Directory.SetCurrentDirectory(contentRoot);
            }
            catch (Exception ex)
            {
                Log.Warn(Tag, $"SetCurrentDirectory({contentRoot}) failed: {ex.Message}");
            }

            RegisterDllResolvers();

            Microsoft.Xna.Framework.FNALoggerEXT.LogInfo = msg => Log.Info("FNA", msg);
            Microsoft.Xna.Framework.FNALoggerEXT.LogWarn = msg => Log.Warn("FNA", msg);
            Microsoft.Xna.Framework.FNALoggerEXT.LogError = msg => Log.Error("FNA", msg);

            _keepAliveDelegate = OnSdlMain;
            unrailed_set_managed_main(_keepAliveDelegate);

            AndroidGraphicsSettings.InstallHooks();
            InstallAndroidUxHooks();
            InitializeOnlineMultiplayer(saveRoot);
            RegisterManagedTelemetryCallback();

            Log.Info(Tag, $"Initialized UnrailedApplication: player={playerName} uid={userId} content={contentRoot} save={saveRoot} native={_nativeLibDir}");
        }

        private static void InstallAndroidUxHooks()
        {
            _cbTextInputResult = (accepted, utf8Ptr) =>
            {
                string text = utf8Ptr != IntPtr.Zero ? (Marshal.PtrToStringUTF8(utf8Ptr) ?? string.Empty) : string.Empty;
                Action<bool, string>? cb;
                lock (_textInputLock)
                {
                    cb = _pendingTextInputCallback;
                    _pendingTextInputCallback = null;
                }
                if (cb != null)
                {
                    try
                    {
                        cb(accepted != 0, text);
                    }
                    catch (Exception ex)
                    {
                        Log.Warn(Tag, $"TextInput callback error: {ex.Message}");
                    }
                }
            };
            unrailed_set_text_input_result_callback(_cbTextInputResult);

            xH.AndroidShowTextInput = (title, initial, _flag, maxLen, callback) =>
            {
                Action<bool, string>? prevCb;
                lock (_textInputLock)
                {
                    prevCb = _pendingTextInputCallback;
                    _pendingTextInputCallback = callback;
                }
                if (prevCb != null)
                {
                    try { prevCb(false, string.Empty); } catch { }
                }

                int ok = 0;
                try
                {
                    ok = unrailed_request_text_input(title ?? string.Empty, initial ?? string.Empty, maxLen);
                }
                catch (Exception ex)
                {
                    Log.Warn(Tag, $"unrailed_request_text_input failed: {ex.Message}");
                }

                if (ok == 0)
                {
                    lock (_textInputLock)
                    {
                        if (ReferenceEquals(_pendingTextInputCallback, callback))
                        {
                            _pendingTextInputCallback = null;
                        }
                    }
                    return false;
                }
                return true;
            };

            _cbClearPings = () =>
            {
                Interlocked.Exchange(ref _clearPingsRequested, 1);
            };
            unrailed_set_clear_pings_callback(_cbClearPings);

            a.A.aAy.AndroidTickDgs = dgsObj =>
            {
                if (Interlocked.Exchange(ref _clearPingsRequested, 0) != 0 && dgsObj is Z.Zn dgs)
                {
                    try
                    {
                        dgs.aU(); // cancel active yellow ping preview cursor
                        dgs.aS(); // remove any already-placed ping marker on the map
                    }
                    catch (Exception ex)
                    {
                        Log.Warn(Tag, $"ClearPings error: {ex.Message}");
                    }
                }
            };
        }

        private static void RegisterManagedTelemetryCallback()
        {
            _prevAllocBytes = GC.GetTotalAllocatedBytes(false);
            _prevAllocTickMs = System.Environment.TickCount64;
            _cbGetManagedTelemetry = (buf, len) =>
            {
                try
                {
                    long nowMs = System.Environment.TickCount64;
                    long totalAlloc = GC.GetTotalAllocatedBytes(false);
                    long dBytes = totalAlloc - _prevAllocBytes;
                    long dMs = nowMs - _prevAllocTickMs;
                    double allocMbS = (dMs > 50 && dBytes >= 0) ? (dBytes / (1024.0 * 1024.0)) / (dMs / 1000.0) : 0.0;
                    _prevAllocBytes = totalAlloc;
                    _prevAllocTickMs = nowMs;

                    double liveMb = GC.GetTotalMemory(false) / (1024.0 * 1024.0);
                    GCMemoryInfo gcInfo = GC.GetGCMemoryInfo();
                    double heapMb = gcInfo.HeapSizeBytes / (1024.0 * 1024.0);
                    double fragMb = gcInfo.FragmentedBytes / (1024.0 * 1024.0);
                    double pausePct = gcInfo.PauseTimePercentage;
                    int gen0 = GC.CollectionCount(0);
                    int gen1 = GC.CollectionCount(1);
                    int gen2 = GC.CollectionCount(2);
                    int tpThreads = ThreadPool.ThreadCount;
                    long tpPending = ThreadPool.PendingWorkItemCount;

                    int rw = E.ER.ZJ.ahD;
                    int rh = E.ER.ZJ.ahd;
                    string netMode = aO.AndroidUseOfficialCloud ? "Official" : "LAN";
                    string epicState = (_epicAuth == null) ? "none"
                        : (_epicAuth.IsSignedIn ? "signed_in" : (_epicAuth.IsSessionExpired ? "expired" : "signed_out"));
                    string rawNet = aO.AndroidUseOfficialCloud
                        ? (_officialPhoton?.StatusSummary ?? "Idle")
                        : GetLanStatus();
                    string photonSafe = SanitizeLine(rawNet).Replace(';', ',').Replace('=', ':');

                    string payload = string.Create(
                        CultureInfo.InvariantCulture,
                        $"gc_live_mb={liveMb:F2};gc_heap_mb={heapMb:F2};gc_frag_mb={fragMb:F2};gc_pause_pct={pausePct:F2};" +
                        $"alloc_mb_s={allocMbS:F2};gen0={gen0};gen1={gen1};gen2={gen2};tp_threads={tpThreads};tp_pending={tpPending};" +
                        $"game_res={rw}x{rh};net_mode={netMode};epic={epicState};photon={photonSafe}");
                    WriteNativeUtf8(buf, len, payload);
                }
                catch
                {
                    WriteNativeUtf8(buf, len, "");
                }
            };
            unrailed_set_managed_telemetry_callback(_cbGetManagedTelemetry);
        }

        private static void LogCrashToDisk(string source, Exception? ex, string? fallbackText = null)
        {
            string details = ex != null ? ex.ToString() : (fallbackText ?? "(no exception)");
            Log.Error(Tag, $"[{source}] {details}");
            try
            {
                if (string.IsNullOrEmpty(_saveRoot)) return;
                Directory.CreateDirectory(_saveRoot);
                string path = Path.Combine(_saveRoot, "last_crash.txt");
                string entry = $"=== {DateTime.UtcNow:O} [{source}] ===\n{details}\n\n";
                lock (_crashLogLock)
                {
                    File.WriteAllText(path, entry);
                }
            }
            catch { }
        }

        private static void InitializeOnlineMultiplayer(string saveRoot)
        {
            _modeFilePath = Path.Combine(saveRoot, "network_mode.txt");
            _epicAuth = new EpicOnlineAuth(saveRoot);
            _officialPhoton = new OfficialPhotonClient();
            _officialPhoton.AuthTokenRejected += () => _epicAuth?.InvalidateTokensForReauth();
            _officialPhoton.RefreshAuthParamsProvider = () =>
            {
                string? id = _epicAuth?.GetIdTokenSync(false);
                string? own = _epicAuth?.GetOwnershipTokenSync(true);
                return (!string.IsNullOrEmpty(id) && !string.IsNullOrEmpty(own))
                    ? $"token={id}&ownershipToken={own}"
                    : null;
            };
            _officialPhoton.InstallHooks();

            // Wrap HookInit so starting in Official mode ALSO initializes the native LAN bridge
            // (and vice-versa), preventing IntPtr.Zero / uninitialized backend when toggling NET mode.
            var officialInit = aO.HookInit;
            aO.HookInit = (appId, appVer) =>
            {
                if (!string.IsNullOrEmpty(appId)) _lastAppId = appId;
                if (!string.IsNullOrEmpty(appVer)) _lastAppVer = appVer;
                bool okOfficial = officialInit != null && officialInit(appId, appVer);
                bool prevMode = aO.AndroidUseOfficialCloud;
                try
                {
                    aO.AndroidUseOfficialCloud = false;
                    if (!aO.EW.B())
                    {
                        aO.EW.A(appId, appVer);
                    }
                }
                catch (Exception ex)
                {
                    Log.Warn(Tag, $"Native LAN secondary init error: {ex.Message}");
                }
                finally
                {
                    aO.AndroidUseOfficialCloud = prevMode;
                }
                return okOfficial;
            };

            bool initialOnline = _epicAuth.IsSignedIn;
            try
            {
                if (File.Exists(_modeFilePath))
                {
                    string modeText = File.ReadAllText(_modeFilePath).Trim();
                    if (string.Equals(modeText, "online", StringComparison.OrdinalIgnoreCase))
                        initialOnline = true;
                    else if (string.Equals(modeText, "lan", StringComparison.OrdinalIgnoreCase))
                        initialOnline = false;
                }
            }
            catch { }

            aO.AndroidUseOfficialCloud = initialOnline;

            _epicAuth.AuthStateChanged += () =>
            {
                if (_epicAuth.IsSignedIn)
                {
                    SetOnlineMode(true);
                }
            };

            xH.AndroidGetNick = _ => aO.AndroidUseOfficialCloud ? _epicAuth.GetNickOrNull() : null;
            xH.AndroidGetUserId = _ => aO.AndroidUseOfficialCloud ? _epicAuth.GetUserIdOrNull() : null;
            xH.AndroidGetIdToken = force =>
            {
                if (!aO.AndroidUseOfficialCloud) return null;
                return _epicAuth.GetIdTokenSync(force) ?? string.Empty;
            };
            xH.AndroidGetOwnershipToken = force =>
            {
                if (!aO.AndroidUseOfficialCloud) return null;
                return _epicAuth.GetOwnershipTokenSync(force) ?? string.Empty;
            };

            _cbStartLogin = (buf, len) =>
            {
                try
                {
                    var (ok, userCode, url, err) = _epicAuth.StartDeviceLoginAsync().GetAwaiter().GetResult();
                    string res = ok ? $"OK|{userCode}|{url}" : $"ERR|{err}";
                    WriteNativeUtf8(buf, len, res);
                }
                catch (Exception ex)
                {
                    WriteNativeUtf8(buf, len, $"ERR|{ex.Message}");
                }
            };

            _cbLogout = () =>
            {
                _officialPhoton.Disconnect();
                _epicAuth.Logout();
                SetOnlineMode(false);
            };

            _cbTriggerPoll = () =>
            {
                _epicAuth.TriggerPollNow();
            };

            _cbSetOnline = onlineInt =>
            {
                SetOnlineMode(onlineInt != 0);
            };

            _cbGetStatus = (buf, len) =>
            {
                bool isOnline = aO.AndroidUseOfficialCloud;
                bool signedIn = _epicAuth.IsSignedIn;
                bool pending = _epicAuth.IsLoginPending;
                bool expired = _epicAuth.IsSessionExpired;
                string epicSummary = SanitizeLine(_epicAuth.GetStatusSummary());
                string netStatus = isOnline
                    ? SanitizeLine(_officialPhoton.StatusSummary)
                    : SanitizeLine(GetLanStatus());
                string payload = $"{(isOnline ? 1 : 0)}\n{(signedIn ? 1 : 0)}\n{(pending ? 1 : 0)}\n{epicSummary}\n{netStatus}\n{(expired ? 1 : 0)}";
                WriteNativeUtf8(buf, len, payload);
            };

            unrailed_set_online_callbacks(_cbStartLogin, _cbLogout, _cbTriggerPoll, _cbSetOnline, _cbGetStatus);
            _ = _epicAuth.TryStartupRefreshAsync();
            Log.Info(Tag, $"Online multiplayer initialized: mode={(aO.AndroidUseOfficialCloud ? "Official" : "LAN")} signedIn={_epicAuth.IsSignedIn}");
        }

        private static void SetOnlineMode(bool online)
        {
            if (aO.AndroidUseOfficialCloud != online)
            {
                try { _officialPhoton?.Disconnect(); } catch { }
                aO.AndroidUseOfficialCloud = online;
            }
            if (online)
            {
                if (_officialPhoton != null && !_officialPhoton.IsInitialized)
                {
                    _officialPhoton.Init(_lastAppId, _lastAppVer);
                }
            }
            else
            {
                try
                {
                    if (!aO.EW.B())
                    {
                        aO.EW.A(_lastAppId, _lastAppVer);
                    }
                }
                catch (Exception ex)
                {
                    Log.Warn(Tag, $"Lazy LAN init error: {ex.Message}");
                }
            }
            try { File.WriteAllText(_modeFilePath, online ? "online" : "lan"); } catch { }
            Log.Info(Tag, $"Switched network mode to {(online ? "Official Cloud" : "LAN / Direct IP")}");
        }

        private static string GetLanStatus()
        {
            IntPtr tmp = Marshal.AllocHGlobal(256);
            try
            {
                unrailed_photon_get_status(tmp, 256);
                return Marshal.PtrToStringUTF8(tmp) ?? "LAN Idle";
            }
            finally
            {
                Marshal.FreeHGlobal(tmp);
            }
        }

        private static string SanitizeLine(string? s)
        {
            return string.IsNullOrEmpty(s) ? "-" : s.Replace('\r', ' ').Replace('\n', ' ');
        }

        private static void WriteNativeUtf8(IntPtr buf, int bufLen, string s)
        {
            if (buf == IntPtr.Zero || bufLen <= 0) return;
            byte[] bytes = Encoding.UTF8.GetBytes(s ?? string.Empty);
            int copyLen = Math.Min(bytes.Length, bufLen - 1);
            if (copyLen > 0) Marshal.Copy(bytes, 0, buf, copyLen);
            Marshal.WriteByte(buf, copyLen, 0);
        }

        private static string SanitizeModel()
        {
            string raw = (Build.Model ?? "Android").Replace(" ", "");
            return raw.Length > 16 ? raw[..16] : raw;
        }

        private static void OnSdlMain()
        {
            Log.Info(Tag, "OnSdlMain started! Launching Unrailed entry point n.nU.A...");
            try
            {
                EnsureContentExtracted();

                string contentDir = Path.Combine(_contentRoot, "Content");
                if (!Directory.Exists(contentDir))
                {
                    Log.Error(Tag, $"MISSING CONTENT DIR: {contentDir}");
                }
                else
                {
                    Log.Info(Tag, $"Found Content dir: {contentDir}");
                }

                n.nU.A(Array.Empty<string>());
            }
            catch (Exception ex)
            {
                LogCrashToDisk("OnSdlMain", ex);
                Thread.Sleep(500);
            }
        }

        private static void EnsureContentExtracted()
        {
            string contentDir = Path.Combine(_contentRoot, "Content");
            string marker = Path.Combine(contentDir, ".extracted_v1");
            if (File.Exists(marker) && File.Exists(Path.Combine(contentDir, "files.xnb")))
            {
                AndroidGraphicsSettings.EnsureGraphicsUiTemplate(contentDir);
                return;
            }

            Log.Info(Tag, $"Extracting embedded unrailed_content.zip -> {contentDir}...");
            var sw = System.Diagnostics.Stopwatch.StartNew();
            Directory.CreateDirectory(contentDir);

            using Stream assetStream = _instance!.Assets!.Open("unrailed_content.zip");
            using var archive = new ZipArchive(assetStream, ZipArchiveMode.Read);
            byte[] buffer = new byte[128 * 1024];
            foreach (ZipArchiveEntry entry in archive.Entries)
            {
                if (string.IsNullOrEmpty(entry.Name))
                    continue;

                string rel = entry.FullName.Replace('\\', Path.DirectorySeparatorChar).Replace('/', Path.DirectorySeparatorChar);
                string dstPath = Path.Combine(contentDir, rel);
                string? dir = Path.GetDirectoryName(dstPath);
                if (!string.IsNullOrEmpty(dir))
                    Directory.CreateDirectory(dir);

                using Stream src = entry.Open();
                using var dst = new FileStream(dstPath, FileMode.Create, FileAccess.Write, FileShare.None, buffer.Length);
                int read;
                while ((read = src.Read(buffer, 0, buffer.Length)) > 0)
                {
                    dst.Write(buffer, 0, read);
                }
            }

            File.WriteAllText(marker, "ok");
            AndroidGraphicsSettings.EnsureGraphicsUiTemplate(contentDir);
            sw.Stop();
            Log.Info(Tag, $"Content extracted in {sw.ElapsedMilliseconds} ms");
        }

        private static void RegisterDllResolvers()
        {
            var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["SDL2"] = "libSDL2.so",
                ["SDL2.dll"] = "libSDL2.so",
                ["SDL2_image"] = "libSDL2_image.so",
                ["SDL2_image.dll"] = "libSDL2_image.so",
                ["FAudio"] = "libFAudio.so",
                ["FAudio.dll"] = "libFAudio.so",
                ["mojoshader"] = "libmojoshader.so",
                ["MojoShader"] = "libmojoshader.so",
                ["MojoShader.dll"] = "libmojoshader.so",
                ["libtheorafile"] = "libtheorafile.so",
                ["libtheorafile.dll"] = "libtheorafile.so",
                ["theorafile"] = "libtheorafile.so",
                ["freetype6"] = "libfreetype.so",
                ["freetype6.dll"] = "libfreetype.so",
                ["libfmod"] = "libfmod.so",
                ["fmod.dll"] = "libfmod.so",
                ["libfmodstudio"] = "libfmodstudio.so",
                ["libfmodstudio.dll"] = "libfmodstudio.so",
                ["PhotonBridge"] = "libPhotonBridge.so",
                ["PhotonBridge.dll"] = "libPhotonBridge.so",
                ["unrailed_main"] = "libunrailed_main.so",
                ["msvcrt"] = "libc.so",
                ["msvcrt.dll"] = "libc.so"
            };

            IntPtr Resolve(string libraryName, Assembly assembly, DllImportSearchPath? searchPath)
            {
                if (map.TryGetValue(libraryName, out string? mapped))
                {
                    string full = Path.Combine(_nativeLibDir, mapped);
                    if (NativeLibrary.TryLoad(full, out IntPtr h))
                        return h;
                    if (NativeLibrary.TryLoad(mapped, assembly, searchPath, out h))
                        return h;
                    if (mapped == "libc.so" && NativeLibrary.TryLoad("/system/lib64/libc.so", out h))
                        return h;
                }
                if (NativeLibrary.TryLoad(libraryName, assembly, searchPath, out IntPtr defHandle))
                    return defHandle;
                Log.Warn(Tag, $"DllImportResolver could not load '{libraryName}'");
                return IntPtr.Zero;
            }

            NativeLibrary.SetDllImportResolver(typeof(UnrailedApplication).Assembly, Resolve);
            NativeLibrary.SetDllImportResolver(typeof(n.nU).Assembly, Resolve);
            NativeLibrary.SetDllImportResolver(typeof(Microsoft.Xna.Framework.Game).Assembly, Resolve);
        }
    }
}
