package com.mobileports.unrailed;

import android.app.Notification;
import android.app.NotificationChannel;
import android.app.NotificationManager;
import android.app.PendingIntent;
import android.app.Service;
import android.content.Context;
import android.content.Intent;
import android.content.pm.ServiceInfo;
import android.os.Build;
import android.os.Handler;
import android.os.IBinder;
import android.os.Looper;
import android.util.Log;

public class OnlineKeepAliveService extends Service {
    private static final String TAG = "UnrailedKeepAlive";
    private static final String CHANNEL_ID = "unrailed_online_keepalive";
    private static final int NOTIF_ID = 4201;
    private static final long MAX_BACKGROUND_MS = 5 * 60 * 1000L;

    private static volatile boolean activeRequest = false;
    private static volatile boolean inForeground = false;
    private static volatile boolean stopRequested = false;

    private final Handler handler = new Handler(Looper.getMainLooper());
    private final Runnable autoStopTask = new Runnable() {
        @Override
        public void run() {
            Log.i(TAG, "Auto-stopping background keepalive after timeout");
            stopSelfSafely();
        }
    };

    public static void startForBackground(Context ctx) {
        if (ctx == null) return;
        stopRequested = false;
        activeRequest = true;
        Intent intent = new Intent(ctx, OnlineKeepAliveService.class);
        try {
            if (Build.VERSION.SDK_INT >= 26) {
                ctx.startForegroundService(intent);
            } else {
                ctx.startService(intent);
            }
        } catch (Throwable ex) {
            activeRequest = false;
            Log.w(TAG, "startForegroundService failed: " + ex.getMessage());
        }
    }

    public static void stopIfRunning(Context ctx) {
        if (ctx == null) return;
        stopRequested = true;
        if (!activeRequest && !inForeground) return;
        if (inForeground) {
            activeRequest = false;
            try {
                ctx.stopService(new Intent(ctx, OnlineKeepAliveService.class));
            } catch (Throwable ex) {
                Log.w(TAG, "stopService failed: " + ex.getMessage());
            }
        }
    }

    @Override
    public int onStartCommand(Intent intent, int flags, int startId) {
        ensureForeground();
        if (stopRequested) {
            stopSelfSafely();
            return START_NOT_STICKY;
        }
        handler.removeCallbacks(autoStopTask);
        handler.postDelayed(autoStopTask, MAX_BACKGROUND_MS);
        return START_NOT_STICKY;
    }

    private void ensureForeground() {
        Notification notif = buildNotification();
        if (Build.VERSION.SDK_INT >= 34) {
            startForeground(NOTIF_ID, notif, ServiceInfo.FOREGROUND_SERVICE_TYPE_SPECIAL_USE);
        } else {
            startForeground(NOTIF_ID, notif);
        }
        inForeground = true;
    }

    private void stopSelfSafely() {
        handler.removeCallbacks(autoStopTask);
        activeRequest = false;
        inForeground = false;
        try {
            if (Build.VERSION.SDK_INT >= 24) {
                stopForeground(STOP_FOREGROUND_REMOVE);
            } else {
                stopForeground(true);
            }
        } catch (Throwable ignored) {}
        stopSelf();
    }

    private Notification buildNotification() {
        if (Build.VERSION.SDK_INT >= 26) {
            NotificationManager nm = (NotificationManager) getSystemService(Context.NOTIFICATION_SERVICE);
            if (nm != null && nm.getNotificationChannel(CHANNEL_ID) == null) {
                NotificationChannel ch = new NotificationChannel(
                    CHANNEL_ID,
                    "Unrailed! Online Keepalive",
                    NotificationManager.IMPORTANCE_LOW
                );
                ch.setDescription("Keeps multiplayer connection alive briefly while switching apps");
                ch.setShowBadge(false);
                ch.enableLights(false);
                ch.enableVibration(false);
                ch.setSound(null, null);
                nm.createNotificationChannel(ch);
            }
        }

        Intent openIntent = new Intent(this, UnrailedActivity.class);
        openIntent.setFlags(Intent.FLAG_ACTIVITY_SINGLE_TOP | Intent.FLAG_ACTIVITY_CLEAR_TOP);
        int piFlags = PendingIntent.FLAG_UPDATE_CURRENT;
        if (Build.VERSION.SDK_INT >= 23) {
            piFlags |= PendingIntent.FLAG_IMMUTABLE;
        }
        PendingIntent pi = PendingIntent.getActivity(this, 0, openIntent, piFlags);

        int iconRes = getApplicationInfo().icon;
        if (iconRes == 0) {
            iconRes = android.R.drawable.stat_notify_sync;
        }

        Notification.Builder b = (Build.VERSION.SDK_INT >= 26)
            ? new Notification.Builder(this, CHANNEL_ID)
            : new Notification.Builder(this);
        b.setContentTitle("Unrailed! Mobile")
         .setContentText("Поддержание сети пока игра свёрнута")
         .setSmallIcon(iconRes)
         .setOngoing(true)
         .setContentIntent(pi);
        if (Build.VERSION.SDK_INT >= 31) {
            b.setForegroundServiceBehavior(Notification.FOREGROUND_SERVICE_IMMEDIATE);
        }
        return b.build();
    }

    @Override
    public void onTaskRemoved(Intent rootIntent) {
        stopSelfSafely();
        super.onTaskRemoved(rootIntent);
    }

    @Override
    public void onDestroy() {
        handler.removeCallbacks(autoStopTask);
        activeRequest = false;
        inForeground = false;
        super.onDestroy();
    }

    @Override
    public IBinder onBind(Intent intent) {
        return null;
    }
}
