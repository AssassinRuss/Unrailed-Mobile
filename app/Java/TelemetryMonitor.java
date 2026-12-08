package com.mobileports.unrailed;

import android.app.Activity;
import android.app.ActivityManager;
import android.content.ClipData;
import android.content.Context;
import android.content.Intent;
import android.content.IntentFilter;
import android.net.Uri;
import android.os.BatteryManager;
import android.os.Build;
import android.os.Debug;
import android.os.Handler;
import android.os.Looper;
import android.os.PowerManager;
import android.os.SystemClock;
import android.system.Os;
import android.system.OsConstants;
import android.util.DisplayMetrics;
import android.util.Log;
import android.view.Display;
import android.widget.Toast;

import java.io.BufferedReader;
import java.io.File;
import java.io.FileInputStream;
import java.io.FileOutputStream;
import java.io.InputStreamReader;
import java.nio.charset.StandardCharsets;
import java.text.SimpleDateFormat;
import java.util.ArrayList;
import java.util.Collections;
import java.util.Comparator;
import java.util.Date;
import java.util.HashMap;
import java.util.List;
import java.util.Locale;
import java.util.Map;

public class TelemetryMonitor {
    private static final String TAG = "UnrailedTelemetry";
    private static final int MAX_SAMPLES = 300; // <= 5 minutes @ 1 Hz

    public static native void nativeInitHook();
    public static native String nativeGetGlInfo();
    public static native String nativeGetFrameStats(int windowMs);
    public static native String nativeGetManagedTelemetry();

    public static final class Sample {
        long wallMs;
        long uptimeMs;
        double fps;
        double avgMs;
        double p99Ms;
        double maxMs;
        double fps1Pct;
        double workMs;
        double swapMs;
        boolean gpuTimerOk;
        double gpuMs;
        double gpuBudgetPct;
        int jank20;
        int jank33;
        double procCpuPct;       // 100% = 1 full core
        double procCpuDevicePct; // normalized across all cores
        double sysCpuPct;        // -1 if blocked by SELinux
        int threadCount;
        int onlineCores;
        int avgCoreMhz;
        int maxCoreMhz;
        int gpuLoadPct;          // -1 if unavailable
        int gpuFreqMhz;          // -1 if unavailable
        double powerMw;          // -1 if unavailable
        double currentMa;        // signed normalized mA
        long rawCurrent;
        int voltageMv;
        boolean isCharging;
        double battTempC;
        int battLevelPct;
        int thermalStatus;       // -1 if API < 29
        float thermalHeadroom;   // NaN if unavailable
        String zonesSummary = "";
        int rssMb;
        int totalPssMb;
        int gfxPssMb;
        int nativePssMb;
        int dalvikPssMb;
        int availRamMb;
        int totalRamMb;
        double gcLiveMb;
        double gcHeapMb;
        double allocMbS;
        int gen0;
        int gen1;
        int gen2;
        int tpThreads;
        String gameRes = "";
        String netMode = "";
    }

    private static final class ThermalZoneProbe {
        String label;
        File tempFile;
        ThermalZoneProbe(String label, File tempFile) {
            this.label = label;
            this.tempFile = tempFile;
        }
    }

    private static final class ThreadAccum {
        int tid;
        String name;
        long firstWallMs;
        long lastWallMs;
        long totalTicks;
        double lastPct;
    }

    private final Context appCtx;
    private final BatteryManager batteryMgr;
    private final PowerManager powerMgr;
    private final ActivityManager actMgr;
    private final Handler uiHandler = new Handler(Looper.getMainLooper());

    private final Sample[] ring = new Sample[MAX_SAMPLES];
    private int head = 0;
    private int count = 0;

    private volatile boolean running = false;
    private Thread workerThread;

    private final int cpuCount;
    private final long clkTck;
    private final int[] coreMaxMhz;
    private final List<ThermalZoneProbe> thermalZones = new ArrayList<>();
    private String gpuLoadPath = null;
    private String gpuFreqPath = null;
    private boolean sysCpuReadable = true;

    private long prevProcTicks = -1;
    private long prevProcWallMs = -1;
    private long prevSysTotal = -1;
    private long prevSysIdle = -1;

    private final Map<Integer, Long> prevThreadTicks = new HashMap<>();
    private long prevThreadScanWallMs = -1;
    private final Map<Integer, ThreadAccum> threadAccumMap = new HashMap<>();
    private List<ThreadAccum> latestTopThreads = new ArrayList<>();

    private int tickCounter = 0;
    private int cachedTotalPss = 0;
    private int cachedGfxPss = 0;
    private int cachedNativePss = 0;
    private int cachedDalvikPss = 0;
    private float cachedThermalHeadroom = Float.NaN;

    private volatile Sample latestSample = null;

    public TelemetryMonitor(Context context) {
        this.appCtx = context.getApplicationContext();
        this.batteryMgr = (BatteryManager) appCtx.getSystemService(Context.BATTERY_SERVICE);
        this.powerMgr = (PowerManager) appCtx.getSystemService(Context.POWER_SERVICE);
        this.actMgr = (ActivityManager) appCtx.getSystemService(Context.ACTIVITY_SERVICE);
        this.cpuCount = Math.max(1, Runtime.getRuntime().availableProcessors());
        long hz = 100L;
        try {
            long c = Os.sysconf(OsConstants._SC_CLK_TCK);
            if (c > 0) hz = c;
        } catch (Throwable ignored) {}
        this.clkTck = hz;
        this.coreMaxMhz = new int[cpuCount];
        probeHardwareNodesOnce();
    }

    public void start() {
        if (running) return;
        try { nativeInitHook(); } catch (Throwable ignored) {}
        running = true;
        workerThread = new Thread(new Runnable() {
            @Override
            public void run() {
                while (running) {
                    long t0 = SystemClock.elapsedRealtime();
                    try {
                        collectOneSample();
                    } catch (Throwable t) {
                        Log.w(TAG, "Sample collection warning: " + t.getMessage());
                    }
                    long dt = SystemClock.elapsedRealtime() - t0;
                    long sleepMs = Math.max(200L, 1000L - dt);
                    try {
                        Thread.sleep(sleepMs);
                    } catch (InterruptedException ignored) {
                        if (!running) break;
                    }
                }
            }
        }, "unrailed-telemetry");
        workerThread.setDaemon(true);
        workerThread.setPriority(Thread.MIN_PRIORITY + 1);
        workerThread.start();
        Log.i(TAG, "Real-time telemetry service started (cpus=" + cpuCount + ", clkTck=" + clkTck +
              ", zones=" + thermalZones.size() + ", gpuLoad=" + gpuLoadPath + ", gpuFreq=" + gpuFreqPath + ")");
    }

    public void stop() {
        running = false;
        if (workerThread != null) {
            workerThread.interrupt();
        }
    }

    public String formatCompactHud() {
        Sample s = latestSample;
        if (s == null) return "STAT: warming up...";
        String powerStr = (s.powerMw >= 0)
            ? String.format(Locale.US, "%.2fW(%s)", s.powerMw / 1000.0, s.isCharging ? "CHG" : "BAT")
            : (s.isCharging ? "CHG" : "BAT");
        String thStr = Float.isNaN(s.thermalHeadroom)
            ? thermalStatusName(s.thermalStatus)
            : String.format(Locale.US, "%s:%.2f", thermalStatusName(s.thermalStatus), s.thermalHeadroom);
        String gpuStr = (s.gpuLoadPct >= 0)
            ? (s.gpuFreqMhz > 0 ? String.format(Locale.US, "%d%% %dM", s.gpuLoadPct, s.gpuFreqMhz) : (s.gpuLoadPct + "%"))
            : (s.gpuTimerOk && s.gpuMs > 0
                ? String.format(Locale.US, "%.0f%% %.1fms (Gfx %dM)", s.gpuBudgetPct, s.gpuMs, s.gfxPssMb)
                : String.format(Locale.US, "Gfx %dM", s.gfxPssMb));
        return String.format(Locale.US,
            "FPS %.1f (1%% %.1f) | %.1fms (w:%.1f s:%.1f)\n" +
            "TEMP %.1fC [%s] | PWR %s | CPU %.0f%% (%dM) | GPU %s | RAM %dM",
            s.fps, s.fps1Pct, s.avgMs, s.workMs, s.swapMs,
            s.battTempC, thStr, powerStr, s.procCpuDevicePct, s.avgCoreMhz, gpuStr,
            s.totalPssMb > 0 ? s.totalPssMb : s.rssMb);
    }

    private void probeHardwareNodesOnce() {
        for (int i = 0; i < cpuCount; i++) {
            long khz = readLongFile("/sys/devices/system/cpu/cpu" + i + "/cpufreq/cpuinfo_max_freq", -1);
            coreMaxMhz[i] = (khz > 0) ? (int) (khz / 1000L) : 0;
        }

        File tzDir = new File("/sys/class/thermal");
        File[] zones = tzDir.listFiles();
        if (zones != null) {
            for (File z : zones) {
                if (!z.getName().startsWith("thermal_zone")) continue;
                File typeF = new File(z, "type");
                File tempF = new File(z, "temp");
                String t = readFirstLine(typeF);
                if (t == null || t.isEmpty()) continue;
                String low = t.toLowerCase(Locale.US);
                if (low.contains("cpu") || low.contains("gpu") || low.contains("soc") ||
                    low.contains("skin") || low.contains("mtktscpu") || low.contains("mtktsap") ||
                    low.contains("tsens") || low.contains("battery") || low.contains("bms") ||
                    low.contains("ap")) {
                    long val = readLongFile(tempF.getAbsolutePath(), Long.MIN_VALUE);
                    if (val != Long.MIN_VALUE) {
                        thermalZones.add(new ThermalZoneProbe(t.trim(), tempF));
                        if (thermalZones.size() >= 8) break;
                    }
                }
            }
        }

        String[] loadCandidates = {
            "/sys/module/ged/parameters/gpu_loading",
            "/sys/class/misc/mali0/device/utilisation",
            "/proc/mali/utilization",
            "/sys/class/kgsl/kgsl-3d0/gpubusy",
            "/sys/kernel/gpu/gpu_busy"
        };
        for (String p : loadCandidates) {
            if (readFirstLine(new File(p)) != null) {
                gpuLoadPath = p;
                break;
            }
        }

        String[] freqCandidates = {
            "/sys/class/kgsl/kgsl-3d0/gpuclk",
            "/sys/kernel/gpu/gpu_clock"
        };
        for (String p : freqCandidates) {
            if (readFirstLine(new File(p)) != null) {
                gpuFreqPath = p;
                break;
            }
        }
        if (gpuFreqPath == null) {
            File devfreq = new File("/sys/class/devfreq");
            File[] entries = devfreq.listFiles();
            if (entries != null) {
                for (File e : entries) {
                    String n = e.getName().toLowerCase(Locale.US);
                    if (n.contains("mali") || n.contains("gpu") || n.contains("kgsl")) {
                        File cf = new File(e, "cur_freq");
                        if (readFirstLine(cf) != null) {
                            gpuFreqPath = cf.getAbsolutePath();
                            break;
                        }
                    }
                }
            }
        }
    }

    private void collectOneSample() {
        tickCounter++;
        Sample s = new Sample();
        s.wallMs = System.currentTimeMillis();
        s.uptimeMs = SystemClock.elapsedRealtime();

        // 1. Frame stats over last 1000 ms
        Map<String, String> fs = parseKv(nativeGetFrameStats(1000));
        s.fps = parseDouble(fs.get("fps"), 0.0);
        s.avgMs = parseDouble(fs.get("avg_ms"), 0.0);
        s.p99Ms = parseDouble(fs.get("p99_ms"), 0.0);
        s.maxMs = parseDouble(fs.get("max_ms"), 0.0);
        s.fps1Pct = parseDouble(fs.get("fps_1pct"), 0.0);
        s.workMs = parseDouble(fs.get("work_avg_ms"), 0.0);
        s.swapMs = parseDouble(fs.get("swap_avg_ms"), 0.0);
        s.gpuTimerOk = "1".equals(fs.get("gpu_ok"));
        s.gpuMs = parseDouble(fs.get("gpu_avg_ms"), 0.0);
        s.gpuBudgetPct = parseDouble(fs.get("gpu_pct"), 0.0);
        s.jank20 = parseInt(fs.get("j20"), 0);
        s.jank33 = parseInt(fs.get("j33"), 0);

        // 2. Battery & power
        Intent batt = appCtx.registerReceiver(null, new IntentFilter(Intent.ACTION_BATTERY_CHANGED));
        int voltageMv = (batt != null) ? batt.getIntExtra(BatteryManager.EXTRA_VOLTAGE, 0) : 0;
        int tempTenths = (batt != null) ? batt.getIntExtra(BatteryManager.EXTRA_TEMPERATURE, 0) : 0;
        int level = (batt != null) ? batt.getIntExtra(BatteryManager.EXTRA_LEVEL, -1) : -1;
        int scale = (batt != null) ? batt.getIntExtra(BatteryManager.EXTRA_SCALE, 100) : 100;
        int bStatus = (batt != null) ? batt.getIntExtra(BatteryManager.EXTRA_STATUS, -1) : -1;
        s.voltageMv = voltageMv;
        s.isCharging = (bStatus == BatteryManager.BATTERY_STATUS_CHARGING || bStatus == BatteryManager.BATTERY_STATUS_FULL);
        s.battTempC = tempTenths / 10.0;
        s.battLevelPct = (level >= 0 && scale > 0) ? (level * 100 / scale) : -1;

        long curNow = Long.MIN_VALUE;
        if (batteryMgr != null) {
            curNow = batteryMgr.getLongProperty(BatteryManager.BATTERY_PROPERTY_CURRENT_NOW);
            if (curNow == Long.MIN_VALUE || curNow == 0L) {
                curNow = batteryMgr.getLongProperty(BatteryManager.BATTERY_PROPERTY_CURRENT_AVERAGE);
            }
        }
        s.rawCurrent = curNow;
        if (curNow != Long.MIN_VALUE && Math.abs(curNow) < 50_000_000L) {
            double ma = (Math.abs(curNow) > 20000L) ? (curNow / 1000.0) : (double) curNow;
            s.currentMa = ma;
            if (voltageMv > 0) {
                s.powerMw = Math.abs(ma) * voltageMv / 1000.0;
            } else {
                s.powerMw = -1.0;
            }
        } else {
            s.powerMw = -1.0;
        }

        // 3. Thermal status / headroom / sysfs zones
        if (Build.VERSION.SDK_INT >= 29 && powerMgr != null) {
            try { s.thermalStatus = powerMgr.getCurrentThermalStatus(); } catch (Throwable ignored) { s.thermalStatus = -1; }
        } else {
            s.thermalStatus = -1;
        }
        if (Build.VERSION.SDK_INT >= 30 && powerMgr != null && tickCounter % 10 == 1) {
            try {
                float hr = powerMgr.getThermalHeadroom(10);
                if (!Float.isNaN(hr) && hr >= 0f) {
                    cachedThermalHeadroom = hr;
                }
            } catch (Throwable ignored) {}
        }
        s.thermalHeadroom = cachedThermalHeadroom;
        if (!thermalZones.isEmpty()) {
            StringBuilder zb = new StringBuilder();
            for (ThermalZoneProbe z : thermalZones) {
                long raw = readLongFile(z.tempFile.getAbsolutePath(), Long.MIN_VALUE);
                if (raw == Long.MIN_VALUE) continue;
                double deg = (raw > 1000 || raw < -1000) ? (raw / 1000.0) : (raw > 200 ? raw / 10.0 : raw);
                if (zb.length() > 0) zb.append(", ");
                zb.append(z.label).append('=').append(String.format(Locale.US, "%.1fC", deg));
            }
            s.zonesSummary = zb.toString();
        }

        // 4. Process CPU% & threads
        long nowWall = s.wallMs;
        long procTicks = readProcTotalTicks("/proc/self/stat");
        if (procTicks >= 0 && prevProcTicks >= 0 && nowWall > prevProcWallMs) {
            double dtSec = (nowWall - prevProcWallMs) / 1000.0;
            double cpuSec = (procTicks - prevProcTicks) / (double) clkTck;
            s.procCpuPct = Math.max(0.0, (cpuSec / dtSec) * 100.0);
            s.procCpuDevicePct = Math.min(100.0, s.procCpuPct / cpuCount);
        }
        prevProcTicks = procTicks;
        prevProcWallMs = nowWall;

        if (sysCpuReadable) {
            long[] st = readSystemCpuStat();
            if (st == null) {
                sysCpuReadable = false;
                s.sysCpuPct = -1.0;
            } else {
                if (prevSysTotal >= 0 && st[0] > prevSysTotal) {
                    long dTotal = st[0] - prevSysTotal;
                    long dIdle = Math.max(0L, st[1] - prevSysIdle);
                    s.sysCpuPct = Math.max(0.0, Math.min(100.0, ((dTotal - dIdle) * 100.0) / dTotal));
                } else {
                    s.sysCpuPct = -1.0;
                }
                prevSysTotal = st[0];
                prevSysIdle = st[1];
            }
        } else {
            s.sysCpuPct = -1.0;
        }

        // 5. Core frequencies & online cores
        int online = 0;
        long sumMhz = 0;
        int maxMhz = 0;
        for (int i = 0; i < cpuCount; i++) {
            long khz = readLongFile("/sys/devices/system/cpu/cpu" + i + "/cpufreq/scaling_cur_freq", -1);
            if (khz > 0) {
                int mhz = (int) (khz / 1000L);
                online++;
                sumMhz += mhz;
                if (mhz > maxMhz) maxMhz = mhz;
            }
        }
        s.onlineCores = online > 0 ? online : cpuCount;
        s.avgCoreMhz = (online > 0) ? (int) (sumMhz / online) : 0;
        s.maxCoreMhz = maxMhz;

        // 6. GPU load / freq sysfs (if readable)
        s.gpuLoadPct = readGpuLoadPct();
        s.gpuFreqMhz = readGpuFreqMhz();

        // 7. Process RAM / /proc/self/status
        Map<String, String> procStatus = readProcStatus();
        s.threadCount = parseInt(procStatus.get("Threads"), 0);
        s.rssMb = (int) (parseLong(procStatus.get("VmRSS"), 0L) / 1024L);

        if (actMgr != null) {
            ActivityManager.MemoryInfo mi = new ActivityManager.MemoryInfo();
            actMgr.getMemoryInfo(mi);
            s.availRamMb = (int) (mi.availMem / (1024L * 1024L));
            s.totalRamMb = (int) (mi.totalMem / (1024L * 1024L));
        }

        if (tickCounter % 5 == 1) {
            try {
                Debug.MemoryInfo dmi = new Debug.MemoryInfo();
                Debug.getMemoryInfo(dmi);
                cachedTotalPss = dmi.getTotalPss() / 1024;
                cachedNativePss = dmi.nativePss / 1024;
                cachedDalvikPss = dmi.dalvikPss / 1024;
                String gfxKb = dmi.getMemoryStat("summary.graphics");
                cachedGfxPss = parseInt(gfxKb, 0) / 1024;
            } catch (Throwable ignored) {}
            scanThreads(nowWall);
        }
        s.totalPssMb = cachedTotalPss;
        s.gfxPssMb = cachedGfxPss;
        s.nativePssMb = cachedNativePss;
        s.dalvikPssMb = cachedDalvikPss;

        // 8. Managed .NET 9 metrics
        Map<String, String> mg = parseKv(nativeGetManagedTelemetry());
        s.gcLiveMb = parseDouble(mg.get("gc_live_mb"), 0.0);
        s.gcHeapMb = parseDouble(mg.get("gc_heap_mb"), 0.0);
        s.allocMbS = parseDouble(mg.get("alloc_mb_s"), 0.0);
        s.gen0 = parseInt(mg.get("gen0"), 0);
        s.gen1 = parseInt(mg.get("gen1"), 0);
        s.gen2 = parseInt(mg.get("gen2"), 0);
        s.tpThreads = parseInt(mg.get("tp_threads"), 0);
        s.gameRes = mg.getOrDefault("game_res", "");
        s.netMode = mg.getOrDefault("net_mode", "");

        synchronized (this) {
            ring[head] = s;
            head = (head + 1) % MAX_SAMPLES;
            if (count < MAX_SAMPLES) count++;
            latestSample = s;
        }
    }

    private void scanThreads(long nowWall) {
        File taskDir = new File("/proc/self/task");
        File[] dirs = taskDir.listFiles();
        if (dirs == null) return;
        double dtSec = (prevThreadScanWallMs > 0 && nowWall > prevThreadScanWallMs)
            ? ((nowWall - prevThreadScanWallMs) / 1000.0)
            : 0.0;

        List<ThreadAccum> liveList = new ArrayList<>();
        synchronized (this) {
            for (File td : dirs) {
                int tid = parseInt(td.getName(), -1);
                if (tid <= 0) continue;
                long ticks = readProcTotalTicks(new File(td, "stat").getAbsolutePath());
                if (ticks < 0) continue;
                String name = readFirstLine(new File(td, "comm"));
                if (name == null || name.isEmpty()) name = "tid-" + tid;
                name = name.trim();

                Long prev = prevThreadTicks.get(tid);
                double pct = 0.0;
                long delta = 0;
                if (prev != null && ticks >= prev && dtSec > 0.1) {
                    delta = ticks - prev;
                    pct = ((delta / (double) clkTck) / dtSec) * 100.0;
                }
                prevThreadTicks.put(tid, ticks);

                ThreadAccum acc = threadAccumMap.get(tid);
                if (acc == null) {
                    acc = new ThreadAccum();
                    acc.tid = tid;
                    acc.firstWallMs = nowWall;
                    threadAccumMap.put(tid, acc);
                }
                acc.name = name;
                acc.lastWallMs = nowWall;
                acc.totalTicks += delta;
                acc.lastPct = pct;
                liveList.add(acc);
            }
            Collections.sort(liveList, new Comparator<ThreadAccum>() {
                @Override
                public int compare(ThreadAccum a, ThreadAccum b) {
                    return Double.compare(b.lastPct, a.lastPct);
                }
            });
            latestTopThreads = liveList.subList(0, Math.min(8, liveList.size()));
            prevThreadScanWallMs = nowWall;
        }
    }

    public void exportAndShare(final Activity activity) {
        Toast.makeText(activity, "Собираю отчёт телеметрии (<=5 мин)...", Toast.LENGTH_SHORT).show();
        new Thread(new Runnable() {
            @Override
            public void run() {
                try {
                    final ReportResult res = buildAndSaveReport();
                    uiHandler.post(new Runnable() {
                        @Override
                        public void run() {
                            try {
                                Uri uri = Uri.parse("content://" + TelemetryFileProvider.AUTHORITY + "/" + res.file.getName());
                                Intent send = new Intent(Intent.ACTION_SEND);
                                send.setType("text/plain");
                                send.putExtra(Intent.EXTRA_SUBJECT, res.subject);
                                send.putExtra(Intent.EXTRA_TEXT, res.shortSummary);
                                send.putExtra(Intent.EXTRA_STREAM, uri);
                                send.setClipData(ClipData.newRawUri("telemetry", uri));
                                send.addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION);

                                Intent chooser = Intent.createChooser(send, "Поделиться телеметрией Unrailed! (<= 5 мин)");
                                chooser.addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION);
                                activity.startActivity(chooser);
                            } catch (Throwable ex) {
                                Toast.makeText(activity, "Ошибка Share: " + ex.getMessage(), Toast.LENGTH_LONG).show();
                            }
                        }
                    });
                } catch (final Throwable ex) {
                    uiHandler.post(new Runnable() {
                        @Override
                        public void run() {
                            Toast.makeText(activity, "Ошибка отчёта: " + ex.getMessage(), Toast.LENGTH_LONG).show();
                        }
                    });
                }
            }
        }, "unrailed-telemetry-export").start();
    }

    private static final class ReportResult {
        File file;
        String subject;
        String shortSummary;
    }

    private ReportResult buildAndSaveReport() throws Exception {
        List<Sample> snap = new ArrayList<>();
        List<ThreadAccum> topThreads = new ArrayList<>();
        synchronized (this) {
            int start = (count < MAX_SAMPLES) ? 0 : head;
            for (int i = 0; i < count; i++) {
                Sample s = ring[(start + i) % MAX_SAMPLES];
                if (s != null) snap.add(s);
            }
            topThreads.addAll(threadAccumMap.values());
        }

        String fs5mRaw = nativeGetFrameStats(300_000);
        Map<String, String> fs5m = parseKv(fs5mRaw);
        String glRaw = nativeGetGlInfo();
        String[] glParts = (glRaw != null) ? glRaw.split("\\|", -1) : new String[0];
        String glRenderer = glParts.length > 0 ? glParts[0] : "unknown";
        String glVendor = glParts.length > 1 ? glParts[1] : "unknown";
        String glVersion = glParts.length > 2 ? glParts[2] : "unknown";
        String drawableRes = (glParts.length > 4) ? (glParts[3] + "x" + glParts[4]) : "?";
        String viewportRes = (glParts.length > 6) ? (glParts[5] + "x" + glParts[6]) : "?";

        Map<String, String> mgNow = parseKv(nativeGetManagedTelemetry());

        StringBuilder sb = new StringBuilder(16384);
        String tsStr = new SimpleDateFormat("yyyy-MM-dd HH:mm:ss", Locale.US).format(new Date());
        String socModel = (Build.VERSION.SDK_INT >= 31) ? Build.SOC_MODEL : Build.HARDWARE;

        DisplayMetrics dm = appCtx.getResources().getDisplayMetrics();
        float refreshHz = 60f;
        try {
            android.view.WindowManager wm = (android.view.WindowManager) appCtx.getSystemService(Context.WINDOW_SERVICE);
            if (wm != null) {
                Display disp = wm.getDefaultDisplay();
                if (disp != null) refreshHz = disp.getRefreshRate();
            }
        } catch (Throwable ignored) {}

        sb.append("============================================================\n");
        sb.append("UNRAILED! ANDROID TELEMETRY REPORT (window <= 5 min)\n");
        sb.append("Timestamp: ").append(tsStr).append('\n');
        sb.append("============================================================\n\n");

        sb.append("[1. DEVICE & GRAPHICS]\n");
        sb.append("Device      : ").append(Build.MANUFACTURER).append(' ').append(Build.MODEL)
          .append(" (").append(Build.DEVICE).append(" / ").append(Build.BOARD).append(")\n");
        sb.append("SoC / ABI   : ").append(socModel).append(" | ")
          .append(Build.SUPPORTED_ABIS != null && Build.SUPPORTED_ABIS.length > 0 ? Build.SUPPORTED_ABIS[0] : "arm64-v8a")
          .append(" | Cores=").append(cpuCount).append('\n');
        sb.append("Android     : ").append(Build.VERSION.RELEASE).append(" (API ").append(Build.VERSION.SDK_INT).append(")\n");
        sb.append("Display     : ").append(dm.widthPixels).append('x').append(dm.heightPixels)
          .append(" @ ").append(String.format(Locale.US, "%.1f", refreshHz)).append(" Hz\n");
        sb.append("GL Renderer : ").append(glRenderer).append(" (").append(glVendor).append(")\n");
        sb.append("GL Version  : ").append(glVersion).append('\n');
        sb.append("Buffers     : GameRes=").append(mgNow.getOrDefault("game_res", "?"))
          .append(" | Drawable=").append(drawableRes).append(" | GLViewport=").append(viewportRes).append('\n');
        sb.append("Online      : mode=").append(mgNow.getOrDefault("net_mode", "?"))
          .append(" | epic=").append(mgNow.getOrDefault("epic", "?"))
          .append(" | photon=").append(mgNow.getOrDefault("photon", "?")).append("\n\n");

        sb.append("[2. FRAME TIMING & FPS (exact GL swap ring, <= 5 min)]\n");
        sb.append("Frames / Span : ").append(fs5m.getOrDefault("n", "0")).append(" frames in ")
          .append(String.format(Locale.US, "%.1fs", parseDouble(fs5m.get("span_ms"), 0) / 1000.0))
          .append(" (bg_pauses=").append(fs5m.getOrDefault("pauses", "0")).append(")\n");
        sb.append("FPS           : avg=").append(fs5m.getOrDefault("fps", "0"))
          .append(" | 1% low=").append(fs5m.getOrDefault("fps_1pct", "0"))
          .append(" | 0.1% low=").append(fs5m.getOrDefault("fps_01pct", "0")).append('\n');
        sb.append("FrameTime ms  : avg=").append(fs5m.getOrDefault("avg_ms", "0"))
          .append(" | min=").append(fs5m.getOrDefault("min_ms", "0"))
          .append(" | p50=").append(fs5m.getOrDefault("p50_ms", "0"))
          .append(" | p95=").append(fs5m.getOrDefault("p95_ms", "0"))
          .append(" | p99=").append(fs5m.getOrDefault("p99_ms", "0"))
          .append(" | p99.9=").append(fs5m.getOrDefault("p999_ms", "0"))
          .append(" | max=").append(fs5m.getOrDefault("max_ms", "0")).append('\n');
        sb.append("CPU vs Swap   : work_avg=").append(fs5m.getOrDefault("work_avg_ms", "0"))
          .append("ms (p95=").append(fs5m.getOrDefault("work_p95_ms", "0")).append("ms)")
          .append(" | eglSwap_avg=").append(fs5m.getOrDefault("swap_avg_ms", "0"))
          .append("ms (p95=").append(fs5m.getOrDefault("swap_p95_ms", "0")).append("ms)\n");
        sb.append("GPU GL Timer  : supported=").append(fs5m.getOrDefault("gpu_ok", "0"))
          .append(" | gpu_avg=").append(fs5m.getOrDefault("gpu_avg_ms", "0"))
          .append("ms (p95=").append(fs5m.getOrDefault("gpu_p95_ms", "0"))
          .append("ms, budget=").append(fs5m.getOrDefault("gpu_pct", "0")).append("%)\n");
        sb.append("Jank frames   : >20ms=").append(fs5m.getOrDefault("j20", "0"))
          .append(" | >33.3ms=").append(fs5m.getOrDefault("j33", "0"))
          .append(" | >50ms=").append(fs5m.getOrDefault("j50", "0")).append("\n\n");

        // Aggregates over 1Hz samples
        double pwrSum = 0, pwrMax = 0; int pwrN = 0;
        double maSum = 0, maMax = 0; int maN = 0;
        double tempMin = 999, tempMax = -999, tempSum = 0; int tempN = 0;
        int voltSum = 0, voltN = 0;
        int battStart = -1, battEnd = -1;
        int maxThermStatus = -1;
        double procCpuSum = 0, procCpuMax = 0, devCpuSum = 0, devCpuMax = 0;
        double sysCpuSum = 0, sysCpuMax = 0; int sysCpuN = 0;
        long mhzSum = 0; int mhzMax = 0, mhzN = 0;
        double gpuSum = 0; int gpuMax = 0, gpuN = 0;
        long gFreqSum = 0; int gFreqMax = 0, gFreqN = 0;
        int rssSum = 0, rssMax = 0, pssSum = 0, pssMax = 0, gfxPssMax = 0;
        double allocSum = 0, allocMax = 0;

        for (Sample s : snap) {
            if (s.powerMw >= 0) { pwrSum += s.powerMw; if (s.powerMw > pwrMax) pwrMax = s.powerMw; pwrN++; }
            if (s.powerMw >= 0 || s.currentMa != 0.0) {
                double ama = Math.abs(s.currentMa);
                maSum += ama; if (ama > maMax) maMax = ama; maN++;
            }
            if (s.battTempC > 0) {
                if (s.battTempC < tempMin) tempMin = s.battTempC;
                if (s.battTempC > tempMax) tempMax = s.battTempC;
                tempSum += s.battTempC; tempN++;
            }
            if (s.voltageMv > 0) { voltSum += s.voltageMv; voltN++; }
            if (s.battLevelPct >= 0) { if (battStart < 0) battStart = s.battLevelPct; battEnd = s.battLevelPct; }
            if (s.thermalStatus > maxThermStatus) maxThermStatus = s.thermalStatus;

            procCpuSum += s.procCpuPct; if (s.procCpuPct > procCpuMax) procCpuMax = s.procCpuPct;
            devCpuSum += s.procCpuDevicePct; if (s.procCpuDevicePct > devCpuMax) devCpuMax = s.procCpuDevicePct;
            if (s.sysCpuPct >= 0) { sysCpuSum += s.sysCpuPct; if (s.sysCpuPct > sysCpuMax) sysCpuMax = s.sysCpuPct; sysCpuN++; }
            if (s.avgCoreMhz > 0) { mhzSum += s.avgCoreMhz; if (s.maxCoreMhz > mhzMax) mhzMax = s.maxCoreMhz; mhzN++; }
            if (s.gpuLoadPct >= 0) { gpuSum += s.gpuLoadPct; if (s.gpuLoadPct > gpuMax) gpuMax = s.gpuLoadPct; gpuN++; }
            if (s.gpuFreqMhz > 0) { gFreqSum += s.gpuFreqMhz; if (s.gpuFreqMhz > gFreqMax) gFreqMax = s.gpuFreqMhz; gFreqN++; }
            rssSum += s.rssMb; if (s.rssMb > rssMax) rssMax = s.rssMb;
            pssSum += s.totalPssMb; if (s.totalPssMb > pssMax) pssMax = s.totalPssMb;
            if (s.gfxPssMb > gfxPssMax) gfxPssMax = s.gfxPssMb;
            allocSum += s.allocMbS; if (s.allocMbS > allocMax) allocMax = s.allocMbS;
        }
        int sn = Math.max(1, snap.size());
        Sample firstS = snap.isEmpty() ? new Sample() : snap.get(0);
        Sample lastS = snap.isEmpty() ? new Sample() : snap.get(snap.size() - 1);

        sb.append("[3. POWER & THERMALS (samples=").append(snap.size()).append("s)]\n");
        if (pwrN > 0) {
            sb.append(String.format(Locale.US, "Power         : avg=%.0f mW (%.2f W) | peak=%.0f mW (%.2f W)\n",
                pwrSum / pwrN, (pwrSum / pwrN) / 1000.0, pwrMax, pwrMax / 1000.0));
            sb.append(String.format(Locale.US, "Current/Volt  : avg=%.0f mA | peak=%.0f mA | volt=%.0f mV (raw_last=%d)\n",
                maSum / Math.max(1, maN), maMax, voltN > 0 ? (voltSum / (double) voltN) : 0.0, lastS.rawCurrent));
        } else {
            sb.append("Power         : unavailable (current_now=").append(lastS.rawCurrent).append(")\n");
        }
        if (tempN > 0) {
            sb.append(String.format(Locale.US, "Battery Temp  : min=%.1f C | avg=%.1f C | max=%.1f C | Level=%d%%->%d%%\n",
                tempMin, tempSum / tempN, tempMax, battStart, battEnd));
        }
        sb.append("ThermalStatus : peak=").append(thermalStatusName(maxThermStatus))
          .append(" | zones_now=[").append(lastS.zonesSummary).append("]\n\n");

        sb.append("[4. CPU, GPU, CORES & THREADS]\n");
        sb.append(String.format(Locale.US, "Process CPU   : avg=%.1f%% (%.1f%% of device) | peak=%.1f%% (%.1f%% of device)\n",
            procCpuSum / sn, devCpuSum / sn, procCpuMax, devCpuMax));
        sb.append("System CPU    : ").append(sysCpuN > 0
            ? String.format(Locale.US, "avg=%.1f%% | peak=%.1f%%", sysCpuSum / sysCpuN, sysCpuMax)
            : "blocked by SELinux").append('\n');
        sb.append("Core Clocks   : ").append(mhzN > 0
            ? String.format(Locale.US, "avg=%d MHz | peak=%d MHz | online=%d/%d", mhzSum / mhzN, mhzMax, lastS.onlineCores, cpuCount)
            : "blocked by SELinux").append('\n');
        sb.append("GPU Telemetry : ").append(gpuN > 0
            ? String.format(Locale.US, "load_avg=%.1f%% load_peak=%d%%", gpuSum / gpuN, gpuMax)
            : "load=sysfs restricted")
          .append(gFreqN > 0 ? String.format(Locale.US, " | freq_avg=%dMHz freq_peak=%dMHz", gFreqSum / gFreqN, gFreqMax) : "")
          .append('\n');
        sb.append("Threads now   : ").append(lastS.threadCount).append(" OS threads (ThreadPool=")
          .append(mgNow.getOrDefault("tp_threads", "?")).append(", pending=")
          .append(mgNow.getOrDefault("tp_pending", "?")).append(")\n");

        Collections.sort(topThreads, new Comparator<ThreadAccum>() {
            @Override
            public int compare(ThreadAccum a, ThreadAccum b) {
                return Long.compare(b.totalTicks, a.totalTicks);
            }
        });
        sb.append("Top Threads (by cumulative CPU ticks over window):\n");
        int topK = Math.min(10, topThreads.size());
        for (int i = 0; i < topK; i++) {
            ThreadAccum t = topThreads.get(i);
            double cpuSec = t.totalTicks / (double) clkTck;
            sb.append(String.format(Locale.US, "  #%02d %-18s tid=%-6d cpu=%.2fs (now=%.1f%%)\n",
                i + 1, t.name, t.tid, cpuSec, t.lastPct));
        }
        sb.append('\n');

        sb.append("[5. RAM & .NET 9 RUNTIME]\n");
        sb.append(String.format(Locale.US, "System RAM    : avail=%d MB / total=%d MB\n", lastS.availRamMb, lastS.totalRamMb));
        sb.append(String.format(Locale.US, "Process Mem   : RSS avg=%d MB peak=%d MB | TotalPSS avg=%d MB peak=%d MB (GfxPeak=%d, Nat=%d, Dal=%d)\n",
            rssSum / sn, rssMax, pssSum / sn, pssMax, gfxPssMax, lastS.nativePssMb, lastS.dalvikPssMb));
        int dGen0 = Math.max(0, lastS.gen0 - firstS.gen0);
        int dGen1 = Math.max(0, lastS.gen1 - firstS.gen1);
        int dGen2 = Math.max(0, lastS.gen2 - firstS.gen2);
        sb.append(String.format(Locale.US, ".NET 9 GC     : live=%.1f MB | heap=%.1f MB | frag=%s MB | pause=%s%% | alloc avg=%.2f MB/s peak=%.2f MB/s\n",
            lastS.gcLiveMb, lastS.gcHeapMb, mgNow.getOrDefault("gc_frag_mb", "0"),
            mgNow.getOrDefault("gc_pause_pct", "0"), allocSum / sn, allocMax));
        sb.append(String.format(Locale.US, "GC delta      : +%d Gen0 / +%d Gen1 / +%d Gen2 (totals: %d/%d/%d)\n\n",
            dGen0, dGen1, dGen2, lastS.gen0, lastS.gen1, lastS.gen2));

        sb.append("[6. TIMELINE CSV (1 Hz, ").append(snap.size()).append("s)]\n");
        sb.append("sec,fps,1pct_fps,avg_ms,p99_ms,work_ms,swap_ms,gpu_ms,gpu_budget_pct,j20,j33,pwr_mW,chg,temp_C,proc_cpu_pct,dev_cpu_pct,avg_MHz,gpu_sys_pct,threads,rss_MB,pss_MB,gfx_MB,alloc_MBs,gen0\n");
        long tStart = snap.isEmpty() ? 0 : snap.get(0).wallMs;
        for (Sample s : snap) {
            long sec = (s.wallMs - tStart) / 1000L;
            sb.append(String.format(Locale.US,
                "%d,%.1f,%.1f,%.2f,%.2f,%.2f,%.2f,%.2f,%.1f,%d,%d,%.0f,%d,%.1f,%.1f,%.1f,%d,%d,%d,%d,%d,%d,%.2f,%d\n",
                sec, s.fps, s.fps1Pct, s.avgMs, s.p99Ms, s.workMs, s.swapMs, s.gpuMs, s.gpuBudgetPct, s.jank20, s.jank33,
                s.powerMw, s.isCharging ? 1 : 0, s.battTempC, s.procCpuPct, s.procCpuDevicePct, s.avgCoreMhz, s.gpuLoadPct,
                s.threadCount, s.rssMb, s.totalPssMb, s.gfxPssMb, s.allocMbS, s.gen0));
        }

        File outDir = new File(appCtx.getCacheDir(), "telemetry");
        outDir.mkdirs();
        pruneOldFiles(outDir, 4);
        String cleanModel = (Build.MODEL != null ? Build.MODEL : "Android").replaceAll("[^a-zA-Z0-9_-]", "_");
        String fileTs = new SimpleDateFormat("yyyyMMdd_HHmmss", Locale.US).format(new Date());
        File outFile = new File(outDir, "unrailed_telemetry_" + cleanModel + "_" + fileTs + ".txt");
        try (FileOutputStream fos = new FileOutputStream(outFile)) {
            fos.write(sb.toString().getBytes(StandardCharsets.UTF_8));
        }

        ReportResult r = new ReportResult();
        r.file = outFile;
        r.subject = "Unrailed! Telemetry - " + Build.MODEL + " (" + fileTs + ")";
        r.shortSummary = String.format(Locale.US,
            "Unrailed! Telemetry (%s, %ds): FPS avg=%s (1%%=%s, 0.1%%=%s), Frame=%.2fms (work=%.2f, swap=%.2f), " +
            "Power=%s, Temp=%.1fC, CPU=%.1f%%, PSS=%dMB",
            Build.MODEL,
            snap.size(),
            fs5m.getOrDefault("fps", "0"),
            fs5m.getOrDefault("fps_1pct", "0"),
            fs5m.getOrDefault("fps_01pct", "0"),
            parseDouble(fs5m.get("avg_ms"), 0),
            parseDouble(fs5m.get("work_avg_ms"), 0),
            parseDouble(fs5m.get("swap_avg_ms"), 0),
            (pwrN > 0) ? String.format(Locale.US, "%.2fW (peak %.2fW)", (pwrSum / pwrN) / 1000.0, pwrMax / 1000.0) : "n/a",
            tempN > 0 ? tempMax : 0.0,
            devCpuSum / sn,
            lastS.totalPssMb > 0 ? lastS.totalPssMb : lastS.rssMb);
        return r;
    }

    private void pruneOldFiles(File dir, int keep) {
        File[] files = dir.listFiles();
        if (files == null || files.length <= keep) return;
        java.util.Arrays.sort(files, new Comparator<File>() {
            @Override
            public int compare(File a, File b) {
                return Long.compare(b.lastModified(), a.lastModified());
            }
        });
        for (int i = keep; i < files.length; i++) {
            files[i].delete();
        }
    }

    private int readGpuLoadPct() {
        if (gpuLoadPath == null) return -1;
        String line = readFirstLine(new File(gpuLoadPath));
        if (line == null) return -1;
        line = line.trim();
        String[] parts = line.split("\\s+");
        if (parts.length == 2) {
            long busy = parseLong(parts[0], -1);
            long total = parseLong(parts[1], -1);
            if (busy >= 0 && total > 0) {
                return (int) Math.min(100L, Math.round((busy * 100.0) / total));
            }
        }
        String digits = line.replace("%", "").trim();
        int v = parseInt(digits, -1);
        return (v >= 0 && v <= 100) ? v : -1;
    }

    private int readGpuFreqMhz() {
        if (gpuFreqPath == null) return -1;
        long raw = readLongFile(gpuFreqPath, -1);
        if (raw <= 0) return -1;
        if (raw > 10_000_000L) return (int) (raw / 1_000_000L); // Hz -> MHz
        if (raw > 10_000L) return (int) (raw / 1000L); // KHz -> MHz
        return (int) raw;
    }

    private static long readProcTotalTicks(String path) {
        String line = readFirstLine(new File(path));
        if (line == null) return -1;
        int rparen = line.lastIndexOf(')');
        if (rparen < 0 || rparen + 2 >= line.length()) return -1;
        String[] parts = line.substring(rparen + 2).trim().split("\\s+");
        if (parts.length <= 12) return -1;
        long utime = parseLong(parts[11], -1);
        long stime = parseLong(parts[12], -1);
        if (utime < 0 || stime < 0) return -1;
        return utime + stime;
    }

    private static long[] readSystemCpuStat() {
        String line = readFirstLine(new File("/proc/stat"));
        if (line == null || !line.startsWith("cpu ")) return null;
        String[] p = line.trim().split("\\s+");
        if (p.length < 5) return null;
        long total = 0;
        for (int i = 1; i < p.length; i++) {
            total += parseLong(p[i], 0);
        }
        long idle = parseLong(p[4], 0) + (p.length > 5 ? parseLong(p[5], 0) : 0);
        return new long[] { total, idle };
    }

    private static Map<String, String> readProcStatus() {
        Map<String, String> map = new HashMap<>();
        File f = new File("/proc/self/status");
        try (BufferedReader br = new BufferedReader(new InputStreamReader(new FileInputStream(f), StandardCharsets.UTF_8))) {
            String line;
            while ((line = br.readLine()) != null) {
                int idx = line.indexOf(':');
                if (idx <= 0) continue;
                String k = line.substring(0, idx).trim();
                if ("Threads".equals(k) || "VmRSS".equals(k) || "VmSize".equals(k)) {
                    String v = line.substring(idx + 1).trim();
                    int sp = v.indexOf(' ');
                    if (sp > 0) v = v.substring(0, sp);
                    map.put(k, v);
                }
            }
        } catch (Throwable ignored) {}
        return map;
    }

    private static String readFirstLine(File f) {
        if (f == null || !f.exists()) return null;
        try (BufferedReader br = new BufferedReader(new InputStreamReader(new FileInputStream(f), StandardCharsets.UTF_8))) {
            return br.readLine();
        } catch (Throwable ignored) {
            return null;
        }
    }

    private static long readLongFile(String path, long def) {
        String s = readFirstLine(new File(path));
        if (s == null) return def;
        return parseLong(s.trim(), def);
    }

    private static Map<String, String> parseKv(String raw) {
        Map<String, String> m = new HashMap<>();
        if (raw == null || raw.isEmpty()) return m;
        for (String part : raw.split(";")) {
            int eq = part.indexOf('=');
            if (eq > 0) {
                m.put(part.substring(0, eq), part.substring(eq + 1));
            }
        }
        return m;
    }

    private static int parseInt(String s, int def) {
        if (s == null || s.isEmpty()) return def;
        try { return Integer.parseInt(s.trim()); } catch (Throwable t) { return def; }
    }

    private static long parseLong(String s, long def) {
        if (s == null || s.isEmpty()) return def;
        try { return Long.parseLong(s.trim()); } catch (Throwable t) { return def; }
    }

    private static double parseDouble(String s, double def) {
        if (s == null || s.isEmpty()) return def;
        try { return Double.parseDouble(s.trim()); } catch (Throwable t) { return def; }
    }

    private static String thermalStatusName(int st) {
        switch (st) {
            case 0: return "NONE";
            case 1: return "LIGHT";
            case 2: return "MODERATE";
            case 3: return "SEVERE";
            case 4: return "CRITICAL";
            case 5: return "EMERGENCY";
            case 6: return "SHUTDOWN";
            default: return "N/A";
        }
    }
}
