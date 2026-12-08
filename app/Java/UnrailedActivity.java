package com.mobileports.unrailed;

import android.app.AlertDialog;
import android.content.ClipData;
import android.content.ClipboardManager;
import android.content.Context;
import android.content.DialogInterface;
import android.content.Intent;
import android.content.SharedPreferences;
import android.graphics.Color;
import android.graphics.Typeface;
import android.graphics.drawable.GradientDrawable;
import android.hardware.input.InputManager;
import android.net.Uri;
import android.os.Bundle;
import android.os.Handler;
import android.os.Looper;
import android.text.InputFilter;
import android.text.InputType;
import android.util.TypedValue;
import android.view.Gravity;
import android.view.InputDevice;
import android.view.InputEvent;
import android.view.KeyEvent;
import android.view.MotionEvent;
import android.view.View;
import android.view.WindowManager;
import android.view.inputmethod.EditorInfo;
import android.view.inputmethod.InputMethodManager;
import android.widget.Button;
import android.widget.EditText;
import android.widget.LinearLayout;
import android.widget.RadioButton;
import android.widget.RadioGroup;
import android.widget.RelativeLayout;
import android.widget.ScrollView;
import android.widget.SeekBar;
import android.widget.TextView;
import android.widget.Toast;
import org.libsdl.app.SDLActivity;
import org.libsdl.app.SDLControllerManager;

import java.net.Inet4Address;
import java.net.InetAddress;
import java.net.NetworkInterface;
import java.util.Collections;
import java.util.concurrent.atomic.AtomicBoolean;

public class UnrailedActivity extends SDLActivity {
    private static final String PREFS = "unrailed_lan_prefs";
    private static final String KEY_HOST_IP = "target_host_ip";

    private TouchOverlayView touchOverlay;
    private LinearLayout utilityBar;
    private LinearLayout padEditorBar;
    private Button btnPad;
    private TelemetryMonitor telemetryMonitor;
    private TextView hudView;
    private AlertDialog activeTextInputDialog;
    private boolean hudVisible = false;
    private boolean syncingSliders = false;
    private InputManager inputManager;
    private boolean knownGamepadConnected = false;
    private final AtomicBoolean autoGamepadMode = new AtomicBoolean(false);
    private final Handler uiHandler = new Handler(Looper.getMainLooper());
    private final InputManager.InputDeviceListener inputDeviceListener = new InputManager.InputDeviceListener() {
        @Override
        public void onInputDeviceAdded(int deviceId) {
            try { SDLControllerManager.pollInputDevices(); } catch (Throwable ignored) {}
            if (isPhysicalGamepadDevice(deviceId)) {
                knownGamepadConnected = true;
                setAutoGamepadMode(true);
                try { nativeNotifyGamepadInput(); } catch (Throwable ignored) {}
            }
        }

        @Override
        public void onInputDeviceChanged(int deviceId) {
            try { SDLControllerManager.pollInputDevices(); } catch (Throwable ignored) {}
            syncGamepadConnectionTransition();
        }

        @Override
        public void onInputDeviceRemoved(int deviceId) {
            try { SDLControllerManager.pollInputDevices(); } catch (Throwable ignored) {}
            if (!hasConnectedGamepad()) {
                knownGamepadConnected = false;
                setAutoGamepadMode(false);
                try { nativeNotifyTouchInput(); } catch (Throwable ignored) {}
            }
        }
    };
    private final Runnable hudTicker = new Runnable() {
        @Override
        public void run() {
            if (!hudVisible || telemetryMonitor == null || hudView == null) return;
            hudView.setText(telemetryMonitor.formatCompactHud());
            uiHandler.postDelayed(this, 1000);
        }
    };

    public static native void nativeInjectKey(int scancode, int keycode, boolean down);
    public native void nativeBindActivity();
    public native void nativeUnbindActivity();
    public static native void nativeOnTextInputResult(boolean accepted, String text);
    public static native void nativeClearPings();
    public static native void nativeSetTargetHostIp(String ip);
    public static native String nativeGetPhotonStatus();
    public static native String nativeStartEpicLogin();
    public static native void nativeLogoutEpic();
    public static native void nativeTriggerEpicPoll();
    public static native void nativeSetOnlineMode(boolean online);
    public static native String nativeGetOnlineStatus();
    public static native void nativeSetAppPaused(boolean paused);
    public static native void nativeNotifyTouchInput();
    public static native void nativeNotifyGamepadInput();

    @Override
    protected String[] getLibraries() {
        return new String[] { "SDL2", "unrailed_main" };
    }

    @Override
    protected void onCreate(Bundle savedInstanceState) {
        super.onCreate(savedInstanceState);
        getWindow().addFlags(WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON);
        applyImmersiveMode();
        nativeBindActivity();

        SharedPreferences prefs = getSharedPreferences(PREFS, MODE_PRIVATE);
        String savedIp = prefs.getString(KEY_HOST_IP, "");
        nativeSetTargetHostIp(savedIp);

        if (mLayout != null) {
            touchOverlay = new TouchOverlayView(this, new TouchOverlayView.KeyListener() {
                @Override
                public void onVirtualKey(int scancode, int keycode, boolean down) {
                    if (scancode == TouchOverlayView.SC_CLEAR_PING) {
                        if (down) {
                            nativeClearPings();
                        }
                        return;
                    }
                    nativeInjectKey(scancode, keycode, down);
                }
            });
            RelativeLayout.LayoutParams ovLp = new RelativeLayout.LayoutParams(
                RelativeLayout.LayoutParams.MATCH_PARENT,
                RelativeLayout.LayoutParams.MATCH_PARENT
            );
            mLayout.addView(touchOverlay, ovLp);

            LinearLayout bar = new LinearLayout(this);
            utilityBar = bar;
            bar.setOrientation(LinearLayout.HORIZONTAL);
            bar.setGravity(Gravity.END | Gravity.TOP);
            bar.setFocusable(false);
            bar.setFocusableInTouchMode(false);

            btnPad = new Button(this);
            btnPad.setText("PAD");
            btnPad.setTextSize(12f);
            btnPad.setBackgroundColor(Color.argb(140, 30, 30, 30));
            btnPad.setTextColor(Color.WHITE);
            btnPad.setFocusable(false);
            btnPad.setFocusableInTouchMode(false);
            btnPad.setAlpha(touchOverlay.isControlsVisible() ? 1.0f : 0.55f);

            Button btnNet = new Button(this);
            btnNet.setText("NET");
            btnNet.setTextSize(12f);
            btnNet.setBackgroundColor(Color.argb(165, 20, 95, 175));
            btnNet.setTextColor(Color.WHITE);
            btnNet.setFocusable(false);
            btnNet.setFocusableInTouchMode(false);
            btnNet.setOnClickListener(new View.OnClickListener() {
                @Override
                public void onClick(View v) {
                    if (touchOverlay != null && touchOverlay.isEditMode()) {
                        closePadEditor();
                    }
                    showNetworkDialog();
                }
            });

            Button btnStat = new Button(this);
            btnStat.setText("STAT");
            btnStat.setTextSize(12f);
            btnStat.setBackgroundColor(Color.argb(155, 32, 120, 78));
            btnStat.setTextColor(Color.WHITE);
            btnStat.setFocusable(false);
            btnStat.setFocusableInTouchMode(false);
            btnStat.setOnClickListener(new View.OnClickListener() {
                @Override
                public void onClick(View v) {
                    if (touchOverlay != null && touchOverlay.isEditMode()) {
                        closePadEditor();
                    }
                    if (telemetryMonitor != null) {
                        telemetryMonitor.exportAndShare(UnrailedActivity.this);
                    }
                }
            });
            btnStat.setOnLongClickListener(new View.OnLongClickListener() {
                @Override
                public boolean onLongClick(View v) {
                    toggleHudOverlay();
                    return true;
                }
            });

            bar.addView(btnStat);
            LinearLayout.LayoutParams gapPad = new LinearLayout.LayoutParams(
                LinearLayout.LayoutParams.WRAP_CONTENT,
                LinearLayout.LayoutParams.WRAP_CONTENT
            );
            gapPad.setMargins(dp(6), 0, 0, 0);
            bar.addView(btnPad, gapPad);
            LinearLayout.LayoutParams gapNet = new LinearLayout.LayoutParams(
                LinearLayout.LayoutParams.WRAP_CONTENT,
                LinearLayout.LayoutParams.WRAP_CONTENT
            );
            gapNet.setMargins(dp(6), 0, 0, 0);
            bar.addView(btnNet, gapNet);

            hudView = new TextView(this);
            hudView.setTextSize(10f);
            hudView.setTypeface(Typeface.MONOSPACE);
            hudView.setTextColor(Color.rgb(215, 255, 225));
            hudView.setBackgroundColor(Color.argb(150, 10, 14, 20));
            hudView.setPadding(dp(8), dp(4), dp(8), dp(4));
            hudView.setVisibility(View.GONE);
            hudView.setFocusable(false);
            hudView.setFocusableInTouchMode(false);
            hudView.setClickable(false);
            RelativeLayout.LayoutParams hudLp = new RelativeLayout.LayoutParams(
                RelativeLayout.LayoutParams.WRAP_CONTENT,
                RelativeLayout.LayoutParams.WRAP_CONTENT
            );
            hudLp.addRule(RelativeLayout.ALIGN_PARENT_TOP);
            hudLp.addRule(RelativeLayout.ALIGN_PARENT_LEFT);
            hudLp.setMargins(dp(12), dp(78), 0, 0);
            mLayout.addView(hudView, hudLp);

            telemetryMonitor = new TelemetryMonitor(this);
            telemetryMonitor.start();

            RelativeLayout.LayoutParams barLp = new RelativeLayout.LayoutParams(
                RelativeLayout.LayoutParams.WRAP_CONTENT,
                RelativeLayout.LayoutParams.WRAP_CONTENT
            );
            barLp.addRule(RelativeLayout.ALIGN_PARENT_TOP);
            barLp.addRule(RelativeLayout.ALIGN_PARENT_RIGHT);
            barLp.setMargins(0, dp(8), dp(8), 0);

            setupPadEditorBar();
            mLayout.addView(bar, barLp);
            refocusSurface();
        }

        inputManager = (InputManager) getSystemService(Context.INPUT_SERVICE);
        if (inputManager != null) {
            inputManager.registerInputDeviceListener(inputDeviceListener, uiHandler);
        }
        try { SDLControllerManager.pollInputDevices(); } catch (Throwable ignored) {}
        knownGamepadConnected = hasConnectedGamepad();
        if (knownGamepadConnected) {
            setAutoGamepadMode(true);
            try { nativeNotifyGamepadInput(); } catch (Throwable ignored) {}
        }
    }

    private int dp(int v) {
        return Math.round(TypedValue.applyDimension(
            TypedValue.COMPLEX_UNIT_DIP, v, getResources().getDisplayMetrics()));
    }

    private void refocusSurface() {
        if (mSurface != null) {
            mSurface.setFocusable(true);
            mSurface.setFocusableInTouchMode(true);
            mSurface.requestFocus();
        }
    }

    private void closePadEditor() {
        if (touchOverlay != null) {
            touchOverlay.setEditMode(false);
            btnPad.setBackgroundColor(Color.argb(140, 30, 30, 30));
            btnPad.setAlpha(touchOverlay.isControlsVisible() ? 1.0f : 0.55f);
        }
        if (padEditorBar != null) {
            padEditorBar.setVisibility(View.GONE);
        }
        refocusSurface();
    }

    private Button makeEditorChip(String text, int bgColor) {
        Button b = new Button(this);
        b.setText(text);
        b.setTextSize(11f);
        b.setTextColor(Color.WHITE);
        b.setAllCaps(false);
        b.setMinHeight(0);
        b.setMinimumHeight(0);
        b.setMinWidth(0);
        b.setMinimumWidth(0);
        b.setPadding(dp(10), dp(4), dp(10), dp(4));
        b.setFocusable(false);
        b.setFocusableInTouchMode(false);
        GradientDrawable bg = new GradientDrawable();
        bg.setColor(bgColor);
        bg.setCornerRadius(dp(6));
        b.setBackground(bg);
        return b;
    }

    private void setupPadEditorBar() {
        padEditorBar = new LinearLayout(this);
        padEditorBar.setOrientation(LinearLayout.VERTICAL);
        padEditorBar.setVisibility(View.GONE);
        padEditorBar.setFocusable(false);
        padEditorBar.setFocusableInTouchMode(false);
        padEditorBar.setPadding(dp(10), dp(6), dp(10), dp(6));

        GradientDrawable cardBg = new GradientDrawable();
        cardBg.setColor(Color.argb(225, 22, 27, 36));
        cardBg.setCornerRadius(dp(10));
        cardBg.setStroke(dp(1), Color.argb(95, 255, 255, 255));
        padEditorBar.setBackground(cardBg);

        LinearLayout row1 = new LinearLayout(this);
        row1.setOrientation(LinearLayout.HORIZONTAL);
        row1.setGravity(Gravity.CENTER_VERTICAL);

        final Button btnTarget = makeEditorChip("Цель: Все", Color.rgb(48, 63, 92));
        final Button btnVis = makeEditorChip(
            touchOverlay.isControlsVisible() ? "Показано" : "Скрыто",
            touchOverlay.isControlsVisible() ? Color.rgb(38, 118, 168) : Color.rgb(120, 62, 62));
        Button btnReset = makeEditorChip("Сброс", Color.rgb(92, 68, 45));
        Button btnDone = makeEditorChip("Готово", Color.rgb(46, 125, 50));

        LinearLayout.LayoutParams chipLp = new LinearLayout.LayoutParams(
            LinearLayout.LayoutParams.WRAP_CONTENT, LinearLayout.LayoutParams.WRAP_CONTENT);
        chipLp.setMargins(dp(4), 0, dp(4), 0);

        row1.addView(btnTarget, chipLp);
        row1.addView(btnVis, chipLp);
        row1.addView(btnReset, chipLp);
        row1.addView(btnDone, chipLp);
        padEditorBar.addView(row1);

        LinearLayout row2 = new LinearLayout(this);
        row2.setOrientation(LinearLayout.HORIZONTAL);
        row2.setGravity(Gravity.CENTER_VERTICAL);
        LinearLayout.LayoutParams row2Lp = new LinearLayout.LayoutParams(
            LinearLayout.LayoutParams.MATCH_PARENT, LinearLayout.LayoutParams.WRAP_CONTENT);
        row2Lp.setMargins(0, dp(6), 0, 0);

        final TextView tvScale = new TextView(this);
        tvScale.setTextColor(Color.WHITE);
        tvScale.setTextSize(11f);
        tvScale.setText("Размер: 100%");

        final SeekBar sbScale = new SeekBar(this);
        sbScale.setMax(120); // 55%..175%
        sbScale.setFocusable(false);

        final TextView tvAlpha = new TextView(this);
        tvAlpha.setTextColor(Color.WHITE);
        tvAlpha.setTextSize(11f);
        tvAlpha.setText("Прозр.: 100%");

        final SeekBar sbAlpha = new SeekBar(this);
        sbAlpha.setMax(85); // 15%..100%
        sbAlpha.setFocusable(false);

        LinearLayout.LayoutParams sbLp = new LinearLayout.LayoutParams(dp(115), LinearLayout.LayoutParams.WRAP_CONTENT);
        sbLp.setMargins(dp(4), 0, dp(10), 0);
        LinearLayout.LayoutParams sbAlphaLp = new LinearLayout.LayoutParams(dp(115), LinearLayout.LayoutParams.WRAP_CONTENT);
        sbAlphaLp.setMargins(dp(4), 0, 0, 0);

        row2.addView(tvScale);
        row2.addView(sbScale, sbLp);
        row2.addView(tvAlpha);
        row2.addView(sbAlpha, sbAlphaLp);
        padEditorBar.addView(row2, row2Lp);

        final Runnable refreshVisBtn = new Runnable() {
            @Override
            public void run() {
                boolean vis = touchOverlay.isControlsVisible();
                btnVis.setText(vis ? "Показано" : "Скрыто");
                GradientDrawable d = new GradientDrawable();
                d.setColor(vis ? Color.rgb(38, 118, 168) : Color.rgb(120, 62, 62));
                d.setCornerRadius(dp(6));
                btnVis.setBackground(d);
                btnPad.setAlpha(vis ? 1.0f : 0.55f);
            }
        };

        touchOverlay.setEditSelectionListener(new TouchOverlayView.EditSelectionListener() {
            @Override
            public void onSelectionChanged(String controlId, String controlLabel, float scale, float opacity) {
                syncingSliders = true;
                btnTarget.setText("Цель: " + controlLabel);
                int pctScale = Math.round(scale * 100f);
                int pctAlpha = Math.round(opacity * 100f);
                tvScale.setText("Размер: " + pctScale + "%");
                tvAlpha.setText("Прозр.: " + pctAlpha + "%");
                sbScale.setProgress(Math.max(0, Math.min(120, pctScale - 55)));
                sbAlpha.setProgress(Math.max(0, Math.min(85, pctAlpha - 15)));
                refreshVisBtn.run();
                syncingSliders = false;
            }
        });

        btnTarget.setOnClickListener(new View.OnClickListener() {
            @Override
            public void onClick(View v) {
                touchOverlay.cycleSelectedControl();
            }
        });

        btnVis.setOnClickListener(new View.OnClickListener() {
            @Override
            public void onClick(View v) {
                touchOverlay.setControlsVisible(!touchOverlay.isControlsVisible());
                refreshVisBtn.run();
            }
        });

        btnReset.setOnClickListener(new View.OnClickListener() {
            @Override
            public void onClick(View v) {
                touchOverlay.resetToDefaults();
                refreshVisBtn.run();
                Toast.makeText(UnrailedActivity.this, "Раскладка сброшена", Toast.LENGTH_SHORT).show();
            }
        });

        btnDone.setOnClickListener(new View.OnClickListener() {
            @Override
            public void onClick(View v) {
                closePadEditor();
            }
        });

        sbScale.setOnSeekBarChangeListener(new SeekBar.OnSeekBarChangeListener() {
            @Override
            public void onProgressChanged(SeekBar seekBar, int progress, boolean fromUser) {
                if (!fromUser || syncingSliders) return;
                int pct = progress + 55;
                tvScale.setText("Размер: " + pct + "%");
                touchOverlay.setActiveScale(pct / 100f);
            }
            @Override public void onStartTrackingTouch(SeekBar seekBar) {}
            @Override public void onStopTrackingTouch(SeekBar seekBar) { touchOverlay.savePrefs(); }
        });

        sbAlpha.setOnSeekBarChangeListener(new SeekBar.OnSeekBarChangeListener() {
            @Override
            public void onProgressChanged(SeekBar seekBar, int progress, boolean fromUser) {
                if (!fromUser || syncingSliders) return;
                int pct = progress + 15;
                tvAlpha.setText("Прозр.: " + pct + "%");
                touchOverlay.setGlobalOpacity(pct / 100f);
            }
            @Override public void onStartTrackingTouch(SeekBar seekBar) {}
            @Override public void onStopTrackingTouch(SeekBar seekBar) { touchOverlay.savePrefs(); }
        });

        btnPad.setOnClickListener(new View.OnClickListener() {
            @Override
            public void onClick(View v) {
                if (touchOverlay.isEditMode()) {
                    closePadEditor();
                } else {
                    touchOverlay.selectAllControls();
                    touchOverlay.setEditMode(true);
                    padEditorBar.setVisibility(View.VISIBLE);
                    btnPad.setBackgroundColor(Color.argb(210, 46, 125, 50));
                    btnPad.setAlpha(1.0f);
                }
            }
        });

        RelativeLayout.LayoutParams edLp = new RelativeLayout.LayoutParams(
            RelativeLayout.LayoutParams.WRAP_CONTENT,
            RelativeLayout.LayoutParams.WRAP_CONTENT
        );
        edLp.addRule(RelativeLayout.ALIGN_PARENT_TOP);
        edLp.addRule(RelativeLayout.CENTER_HORIZONTAL);
        edLp.setMargins(dp(8), dp(8), dp(8), 0);
        mLayout.addView(padEditorBar, edLp);
    }

    @Override
    public boolean dispatchTouchEvent(MotionEvent ev) {
        if (ev != null) {
            int action = ev.getActionMasked();
            if ((action == MotionEvent.ACTION_DOWN || action == MotionEvent.ACTION_POINTER_DOWN) &&
                (ev.getSource() & InputDevice.SOURCE_TOUCHSCREEN) == InputDevice.SOURCE_TOUCHSCREEN) {
                boolean inEdit = (touchOverlay != null && touchOverlay.isEditMode());
                float rx = ev.getRawX();
                float ry = ev.getRawY();
                boolean overUiBar = isPointInsideView(rx, ry, utilityBar)
                    || isPointInsideView(rx, ry, padEditorBar)
                    || isPointInsideView(rx, ry, hudView);
                if (!inEdit && !overUiBar) {
                    setAutoGamepadMode(false);
                    try { nativeNotifyTouchInput(); } catch (Throwable ignored) {}
                }
            }
        }
        return super.dispatchTouchEvent(ev);
    }

    @Override
    public boolean dispatchGenericMotionEvent(MotionEvent ev) {
        if (ev != null) {
            int src = ev.getSource();
            if ((src & InputDevice.SOURCE_CLASS_JOYSTICK) != 0 ||
                (src & InputDevice.SOURCE_JOYSTICK) == InputDevice.SOURCE_JOYSTICK) {
                if (hasMeaningfulJoystickMotion(ev)) {
                    setAutoGamepadMode(true);
                    try { nativeNotifyGamepadInput(); } catch (Throwable ignored) {}
                }
                if (SDLControllerManager.handleJoystickMotionEvent(ev)) {
                    return true;
                }
            }
        }
        return super.dispatchGenericMotionEvent(ev);
    }

    @Override
    public boolean dispatchKeyEvent(KeyEvent ev) {
        if (ev != null && isPhysicalGamepadEvent(ev)) {
            int kc = ev.getKeyCode();
            if (kc != KeyEvent.KEYCODE_VOLUME_UP &&
                kc != KeyEvent.KEYCODE_VOLUME_DOWN &&
                kc != KeyEvent.KEYCODE_VOLUME_MUTE &&
                kc != KeyEvent.KEYCODE_BACK) {
                if (ev.getAction() == KeyEvent.ACTION_DOWN) {
                    setAutoGamepadMode(true);
                    try { nativeNotifyGamepadInput(); } catch (Throwable ignored) {}
                }
                if (mSurface != null) {
                    if (!mSurface.hasFocus()) {
                        refocusSurface();
                    }
                    if (mSurface.dispatchKeyEvent(ev)) {
                        return true;
                    }
                }
            }
        }
        return super.dispatchKeyEvent(ev);
    }

    private static boolean isPhysicalGamepadDevice(int deviceId) {
        if (deviceId <= 0) return false;
        if (SDLControllerManager.isDeviceSDLJoystick(deviceId)) return true;
        InputDevice dev = InputDevice.getDevice(deviceId);
        if (dev == null || dev.isVirtual()) return false;
        int src = dev.getSources();
        return ((src & InputDevice.SOURCE_GAMEPAD) == InputDevice.SOURCE_GAMEPAD)
            || ((src & InputDevice.SOURCE_JOYSTICK) == InputDevice.SOURCE_JOYSTICK);
    }

    private static boolean isPhysicalGamepadEvent(InputEvent ev) {
        if (ev == null) return false;
        int src = ev.getSource();
        if ((src & InputDevice.SOURCE_GAMEPAD) == InputDevice.SOURCE_GAMEPAD ||
            (src & InputDevice.SOURCE_CLASS_JOYSTICK) != 0) {
            return ev.getDeviceId() > 0;
        }
        return SDLControllerManager.isDeviceSDLJoystick(ev.getDeviceId());
    }

    private static boolean hasMeaningfulJoystickMotion(MotionEvent ev) {
        return Math.abs(ev.getAxisValue(MotionEvent.AXIS_X)) > 0.25f
            || Math.abs(ev.getAxisValue(MotionEvent.AXIS_Y)) > 0.25f
            || Math.abs(ev.getAxisValue(MotionEvent.AXIS_Z)) > 0.25f
            || Math.abs(ev.getAxisValue(MotionEvent.AXIS_RZ)) > 0.25f
            || Math.abs(ev.getAxisValue(MotionEvent.AXIS_HAT_X)) > 0.5f
            || Math.abs(ev.getAxisValue(MotionEvent.AXIS_HAT_Y)) > 0.5f
            || ev.getAxisValue(MotionEvent.AXIS_LTRIGGER) > 0.20f
            || ev.getAxisValue(MotionEvent.AXIS_RTRIGGER) > 0.20f
            || ev.getAxisValue(MotionEvent.AXIS_BRAKE) > 0.20f
            || ev.getAxisValue(MotionEvent.AXIS_GAS) > 0.20f;
    }

    private boolean hasConnectedGamepad() {
        int[] ids = InputDevice.getDeviceIds();
        if (ids == null) return false;
        for (int id : ids) {
            if (isPhysicalGamepadDevice(id)) {
                return true;
            }
        }
        return false;
    }

    private void syncGamepadConnectionTransition() {
        boolean connected = hasConnectedGamepad();
        if (connected != knownGamepadConnected) {
            knownGamepadConnected = connected;
            setAutoGamepadMode(connected);
            try {
                if (connected) {
                    nativeNotifyGamepadInput();
                } else {
                    nativeNotifyTouchInput();
                }
            } catch (Throwable ignored) {}
        }
    }

    private static boolean isPointInsideView(float rawX, float rawY, View v) {
        if (v == null || v.getVisibility() != View.VISIBLE) return false;
        int[] loc = new int[2];
        v.getLocationOnScreen(loc);
        return rawX >= loc[0] && rawX <= loc[0] + v.getWidth()
            && rawY >= loc[1] && rawY <= loc[1] + v.getHeight();
    }

    public void setAutoGamepadMode(final boolean enabled) {
        autoGamepadMode.set(enabled);
        Runnable apply = new Runnable() {
            @Override
            public void run() {
                if (touchOverlay != null && !touchOverlay.isEditMode()) {
                    touchOverlay.setAutoHiddenByGamepad(enabled);
                }
            }
        };
        if (Looper.myLooper() == Looper.getMainLooper()) {
            apply.run();
        } else {
            uiHandler.post(apply);
        }
    }

    private void toggleHudOverlay() {
        hudVisible = !hudVisible;
        if (hudView != null) {
            hudView.setVisibility(hudVisible ? View.VISIBLE : View.GONE);
            if (hudVisible && telemetryMonitor != null) {
                hudView.setText(telemetryMonitor.formatCompactHud());
                uiHandler.removeCallbacks(hudTicker);
                uiHandler.postDelayed(hudTicker, 1000);
            } else {
                uiHandler.removeCallbacks(hudTicker);
            }
        }
        Toast.makeText(this, hudVisible ? "HUD включён (долгий тап STAT выключает)" : "HUD скрыт", Toast.LENGTH_SHORT).show();
    }

    public void showNativeTextInput(final String title, final String initialText, final int maxLen) {
        uiHandler.post(new Runnable() {
            @Override
            public void run() {
                if (isFinishing() || isDestroyed()) {
                    nativeOnTextInputResult(false, "");
                    return;
                }
                if (activeTextInputDialog != null && activeTextInputDialog.isShowing()) {
                    try { activeTextInputDialog.dismiss(); } catch (Throwable ignored) {}
                    activeTextInputDialog = null;
                }
                if (touchOverlay != null && touchOverlay.isEditMode()) {
                    closePadEditor();
                }

                final AtomicBoolean delivered = new AtomicBoolean(false);
                final EditText edit = new EditText(UnrailedActivity.this);
                edit.setSingleLine(true);
                edit.setInputType(InputType.TYPE_CLASS_TEXT
                    | InputType.TYPE_TEXT_FLAG_NO_SUGGESTIONS
                    | InputType.TYPE_TEXT_VARIATION_VISIBLE_PASSWORD);
                edit.setImeOptions(EditorInfo.IME_ACTION_DONE | EditorInfo.IME_FLAG_NO_EXTRACT_UI);
                if (maxLen > 0) {
                    edit.setFilters(new InputFilter[] { new InputFilter.LengthFilter(maxLen) });
                }
                String safeInit = initialText != null ? initialText : "";
                edit.setText(safeInit);
                edit.setSelection(safeInit.length());
                edit.setHint(maxLen > 0 ? ("До " + maxLen + " символов") : "Введите текст");

                LinearLayout box = new LinearLayout(UnrailedActivity.this);
                box.setOrientation(LinearLayout.VERTICAL);
                box.setPadding(dp(20), dp(12), dp(20), dp(4));
                box.addView(edit);

                final Runnable submitResult = new Runnable() {
                    @Override
                    public void run() {
                        if (delivered.compareAndSet(false, true)) {
                            String val = edit.getText() != null ? edit.getText().toString().trim() : "";
                            nativeOnTextInputResult(true, val);
                        }
                    }
                };
                final Runnable cancelResult = new Runnable() {
                    @Override
                    public void run() {
                        if (delivered.compareAndSet(false, true)) {
                            nativeOnTextInputResult(false, "");
                        }
                    }
                };

                String dlgTitle = (title != null && !title.trim().isEmpty()) ? title.trim() : "Ввод текста";
                final AlertDialog dlg = new AlertDialog.Builder(UnrailedActivity.this)
                    .setTitle(dlgTitle)
                    .setView(box)
                    .setPositiveButton("OK", new DialogInterface.OnClickListener() {
                        @Override
                        public void onClick(DialogInterface d, int which) {
                            submitResult.run();
                        }
                    })
                    .setNegativeButton("Отмена", new DialogInterface.OnClickListener() {
                        @Override
                        public void onClick(DialogInterface d, int which) {
                            cancelResult.run();
                        }
                    })
                    .setNeutralButton("Вставить", null)
                    .setOnCancelListener(new DialogInterface.OnCancelListener() {
                        @Override
                        public void onCancel(DialogInterface d) {
                            cancelResult.run();
                        }
                    })
                    .create();

                dlg.setOnDismissListener(new DialogInterface.OnDismissListener() {
                    @Override
                    public void onDismiss(DialogInterface d) {
                        cancelResult.run();
                        if (activeTextInputDialog == dlg) {
                            activeTextInputDialog = null;
                        }
                        try {
                            InputMethodManager imm = (InputMethodManager) getSystemService(Context.INPUT_METHOD_SERVICE);
                            if (imm != null && edit.getWindowToken() != null) {
                                imm.hideSoftInputFromWindow(edit.getWindowToken(), 0);
                            }
                        } catch (Throwable ignored) {}
                        applyImmersiveMode();
                        refocusSurface();
                    }
                });

                edit.setOnEditorActionListener(new TextView.OnEditorActionListener() {
                    @Override
                    public boolean onEditorAction(TextView v, int actionId, KeyEvent event) {
                        if (actionId == EditorInfo.IME_ACTION_DONE ||
                            actionId == EditorInfo.IME_ACTION_GO ||
                            (event != null && event.getKeyCode() == KeyEvent.KEYCODE_ENTER && event.getAction() == KeyEvent.ACTION_DOWN)) {
                            submitResult.run();
                            dlg.dismiss();
                            return true;
                        }
                        return false;
                    }
                });

                if (dlg.getWindow() != null) {
                    dlg.getWindow().setSoftInputMode(WindowManager.LayoutParams.SOFT_INPUT_STATE_ALWAYS_VISIBLE);
                }
                activeTextInputDialog = dlg;
                dlg.show();

                Button pasteBtn = dlg.getButton(AlertDialog.BUTTON_NEUTRAL);
                if (pasteBtn != null) {
                    pasteBtn.setOnClickListener(new View.OnClickListener() {
                        @Override
                        public void onClick(View v) {
                            try {
                                ClipboardManager cm = (ClipboardManager) getSystemService(Context.CLIPBOARD_SERVICE);
                                if (cm != null && cm.hasPrimaryClip()) {
                                    ClipData clip = cm.getPrimaryClip();
                                    if (clip != null && clip.getItemCount() > 0) {
                                        CharSequence cs = clip.getItemAt(0).coerceToText(UnrailedActivity.this);
                                        if (cs != null) {
                                            String pasted = cs.toString().trim();
                                            if (maxLen > 0 && pasted.length() > maxLen) {
                                                pasted = pasted.substring(0, maxLen);
                                            }
                                            edit.setText(pasted);
                                            edit.setSelection(pasted.length());
                                            return;
                                        }
                                    }
                                }
                                Toast.makeText(UnrailedActivity.this, "Буфер обмена пуст", Toast.LENGTH_SHORT).show();
                            } catch (Throwable ignored) {}
                        }
                    });
                }

                edit.requestFocus();
                edit.postDelayed(new Runnable() {
                    @Override
                    public void run() {
                        try {
                            InputMethodManager imm = (InputMethodManager) getSystemService(Context.INPUT_METHOD_SERVICE);
                            if (imm != null) {
                                imm.showSoftInput(edit, InputMethodManager.SHOW_IMPLICIT);
                            }
                        } catch (Throwable ignored) {}
                    }
                }, 80);
            }
        });
    }

    @Override
    protected void onDestroy() {
        uiHandler.removeCallbacks(hudTicker);
        if (activeTextInputDialog != null && activeTextInputDialog.isShowing()) {
            try { activeTextInputDialog.dismiss(); } catch (Throwable ignored) {}
            activeTextInputDialog = null;
        }
        if (inputManager != null) {
            try { inputManager.unregisterInputDeviceListener(inputDeviceListener); } catch (Throwable ignored) {}
        }
        OnlineKeepAliveService.stopIfRunning(this);
        try { nativeUnbindActivity(); } catch (Throwable ignored) {}
        if (telemetryMonitor != null) {
            telemetryMonitor.stop();
        }
        super.onDestroy();
    }

    @Override
    protected void onPause() {
        if (touchOverlay != null) {
            touchOverlay.releaseAllInputs();
        }
        if (!isFinishing()) {
            OnlineKeepAliveService.startForBackground(this);
        }
        try { nativeSetAppPaused(true); } catch (Throwable ignored) {}
        super.onPause();
    }

    @Override
    protected void onResume() {
        OnlineKeepAliveService.stopIfRunning(this);
        try { nativeSetAppPaused(false); } catch (Throwable ignored) {}
        super.onResume();
        refocusSurface();
        try { SDLControllerManager.pollInputDevices(); } catch (Throwable ignored) {}
        syncGamepadConnectionTransition();
        try {
            nativeTriggerEpicPoll();
        } catch (Throwable ignored) {}
    }

    @Override
    public void onWindowFocusChanged(boolean hasFocus) {
        super.onWindowFocusChanged(hasFocus);
        if (hasFocus) {
            try { nativeSetAppPaused(false); } catch (Throwable ignored) {}
            applyImmersiveMode();
            refocusSurface();
            try { SDLControllerManager.pollInputDevices(); } catch (Throwable ignored) {}
            syncGamepadConnectionTransition();
            try { nativeTriggerEpicPoll(); } catch (Throwable ignored) {}
        }
    }

    private void applyImmersiveMode() {
        getWindow().getDecorView().setSystemUiVisibility(
            View.SYSTEM_UI_FLAG_LAYOUT_STABLE
            | View.SYSTEM_UI_FLAG_LAYOUT_HIDE_NAVIGATION
            | View.SYSTEM_UI_FLAG_LAYOUT_FULLSCREEN
            | View.SYSTEM_UI_FLAG_HIDE_NAVIGATION
            | View.SYSTEM_UI_FLAG_FULLSCREEN
            | View.SYSTEM_UI_FLAG_IMMERSIVE_STICKY
        );
    }

    private static class ParsedStatus {
        boolean isOnline;
        boolean signedIn;
        boolean pending;
        boolean sessionExpired;
        String epicSummary = "Not signed in";
        String netStatus = "Idle";
    }

    private ParsedStatus readOnlineStatus() {
        ParsedStatus ps = new ParsedStatus();
        try {
            String raw = nativeGetOnlineStatus();
            if (raw != null) {
                String[] lines = raw.split("\n", -1);
                if (lines.length >= 5) {
                    ps.isOnline = "1".equals(lines[0]);
                    ps.signedIn = "1".equals(lines[1]);
                    ps.pending = "1".equals(lines[2]);
                    ps.epicSummary = lines[3];
                    ps.netStatus = lines[4];
                    if (lines.length >= 6) {
                        ps.sessionExpired = "1".equals(lines[5]);
                    }
                }
            }
        } catch (Throwable ignored) {}
        return ps;
    }

    private void showNetworkDialog() {
        final SharedPreferences prefs = getSharedPreferences(PREFS, MODE_PRIVATE);
        String currentIp = prefs.getString(KEY_HOST_IP, "");
        String myIps = collectLocalIps();
        final ParsedStatus ps = readOnlineStatus();

        LinearLayout box = new LinearLayout(this);
        box.setOrientation(LinearLayout.VERTICAL);
        box.setPadding(36, 24, 36, 16);

        final TextView statusView = new TextView(this);
        statusView.setTextSize(14f);
        String epicDisplay = ps.sessionExpired
            ? "Epic session expired — sign in again (saves are kept)"
            : ps.epicSummary;
        statusView.setText(
            "Epic Account: " + epicDisplay + "\n" +
            "Network Status: " + ps.netStatus + "\n" +
            "Mode: " + (ps.isOnline ? "Official Online (Crossplay PC/Epic)" : "LAN / Direct IP")
        );
        box.addView(statusView);

        // Mode switcher
        TextView modeLabel = new TextView(this);
        modeLabel.setText("Multiplayer Mode:");
        modeLabel.setTypeface(null, Typeface.BOLD);
        modeLabel.setPadding(0, 20, 0, 6);
        box.addView(modeLabel);

        RadioGroup modeGroup = new RadioGroup(this);
        modeGroup.setOrientation(RadioGroup.VERTICAL);
        final RadioButton rbOnline = new RadioButton(this);
        rbOnline.setId(1001);
        rbOnline.setText("Official Online (Epic + Photon Crossplay)");
        final RadioButton rbLan = new RadioButton(this);
        rbLan.setId(1002);
        rbLan.setText("LAN / Direct IP (Local Wi-Fi / VPN)");
        modeGroup.addView(rbOnline);
        modeGroup.addView(rbLan);
        modeGroup.check(ps.isOnline ? 1001 : 1002);
        box.addView(modeGroup);

        modeGroup.setOnCheckedChangeListener(new RadioGroup.OnCheckedChangeListener() {
            @Override
            public void onCheckedChanged(RadioGroup group, int checkedId) {
                boolean online = (checkedId == 1001);
                nativeSetOnlineMode(online);
                ParsedStatus updated = readOnlineStatus();
                String updEpicDisplay = updated.sessionExpired
                    ? "Epic session expired — sign in again (saves are kept)"
                    : updated.epicSummary;
                statusView.setText(
                    "Epic Account: " + updEpicDisplay + "\n" +
                    "Network Status: " + updated.netStatus + "\n" +
                    "Mode: " + (updated.isOnline ? "Official Online (Crossplay PC/Epic)" : "LAN / Direct IP")
                );
            }
        });

        // Epic Login / Logout / Re-auth button
        final Button btnEpic = new Button(this);
        LinearLayout.LayoutParams epicLp = new LinearLayout.LayoutParams(
            LinearLayout.LayoutParams.MATCH_PARENT,
            LinearLayout.LayoutParams.WRAP_CONTENT
        );
        epicLp.setMargins(0, 16, 0, 8);
        if (ps.signedIn) {
            btnEpic.setText("Sign Out from Epic Games");
        } else if (ps.sessionExpired) {
            btnEpic.setText("Re-sign in with Epic Games");
        } else {
            btnEpic.setText("Sign in with Epic Games");
        }
        box.addView(btnEpic, epicLp);

        // LAN settings section
        TextView lanInfo = new TextView(this);
        lanInfo.setTextSize(13f);
        lanInfo.setPadding(0, 18, 0, 0);
        lanInfo.setText("LAN Device IPs:\n" + myIps +
            "\n\nLAN Host IP (leave empty for Auto Wi-Fi discovery):");
        box.addView(lanInfo);

        final EditText input = new EditText(this);
        input.setHint("Auto Wi-Fi (or enter Host IP)");
        input.setSingleLine(true);
        input.setTextColor(Color.BLACK);
        input.setHintTextColor(Color.GRAY);
        input.setBackgroundColor(Color.rgb(240, 240, 240));
        input.setPadding(24, 18, 24, 18);
        LinearLayout.LayoutParams inLp = new LinearLayout.LayoutParams(
            LinearLayout.LayoutParams.MATCH_PARENT,
            LinearLayout.LayoutParams.WRAP_CONTENT
        );
        inLp.setMargins(0, 10, 0, 0);
        input.setInputType(InputType.TYPE_CLASS_TEXT | InputType.TYPE_TEXT_VARIATION_URI);
        input.setText(currentIp);
        box.addView(input, inLp);

        ScrollView scroll = new ScrollView(this);
        scroll.addView(box);

        AlertDialog.Builder builder = new AlertDialog.Builder(this)
            .setTitle("Multiplayer Network")
            .setView(scroll)
            .setPositiveButton("Save & Close", new DialogInterface.OnClickListener() {
                @Override
                public void onClick(DialogInterface d, int w) {
                    String ip = input.getText().toString().trim();
                    prefs.edit().putString(KEY_HOST_IP, ip).apply();
                    nativeSetTargetHostIp(ip);
                    applyImmersiveMode();
                }
            })
            .setNeutralButton("Auto Wi-Fi", new DialogInterface.OnClickListener() {
                @Override
                public void onClick(DialogInterface d, int w) {
                    prefs.edit().putString(KEY_HOST_IP, "").apply();
                    nativeSetTargetHostIp("");
                    applyImmersiveMode();
                }
            });

        final AlertDialog dlg = builder.create();
        btnEpic.setOnClickListener(new View.OnClickListener() {
            @Override
            public void onClick(View v) {
                dlg.dismiss();
                if (ps.signedIn) {
                    nativeLogoutEpic();
                    Toast.makeText(UnrailedActivity.this, "Signed out from Epic Games", Toast.LENGTH_SHORT).show();
                    applyImmersiveMode();
                } else {
                    startEpicLoginFlow(null);
                }
            }
        });
        dlg.show();
    }

    private void startEpicLoginFlow(final Button btnOpt) {
        final AlertDialog waitDlg = new AlertDialog.Builder(this)
            .setTitle("Epic Games Login")
            .setMessage("Contacting Epic Games...")
            .setCancelable(false)
            .show();

        new Thread(new Runnable() {
            @Override
            public void run() {
                final String res = nativeStartEpicLogin();
                uiHandler.post(new Runnable() {
                    @Override
                    public void run() {
                        waitDlg.dismiss();
                        if (btnOpt != null) {
                            btnOpt.setEnabled(true);
                            btnOpt.setText("Sign in with Epic Games");
                        }
                        if (res == null || !res.startsWith("OK|")) {
                            String err = (res != null && res.startsWith("ERR|")) ? res.substring(4) : String.valueOf(res);
                            new AlertDialog.Builder(UnrailedActivity.this)
                                .setTitle("Epic Login Error")
                                .setMessage(err)
                                .setPositiveButton("OK", new DialogInterface.OnClickListener() {
                                    @Override
                                    public void onClick(DialogInterface d, int w) { applyImmersiveMode(); }
                                })
                                .show();
                            return;
                        }

                        String[] parts = res.split("\\|", 3);
                        final String userCode = parts.length > 1 ? parts[1] : "";
                        final String loginUrl = parts.length > 2 ? parts[2] : "https://www.epicgames.com/activate";

                        openEpicBrowser(loginUrl);
                        showEpicWaitingDialog(userCode, loginUrl);
                    }
                });
            }
        }).start();
    }

    private void openEpicBrowser(String url) {
        try {
            Intent intent = new Intent(Intent.ACTION_VIEW, Uri.parse(url));
            intent.addFlags(Intent.FLAG_ACTIVITY_NEW_TASK);
            startActivity(intent);
        } catch (Throwable ex) {
            Toast.makeText(this, "Could not open browser: " + ex.getMessage(), Toast.LENGTH_LONG).show();
        }
    }

    private void showEpicWaitingDialog(final String userCode, final String loginUrl) {
        final TextView msg = new TextView(this);
        msg.setPadding(36, 24, 36, 16);
        msg.setTextSize(15f);
        msg.setText(
            "1. Sign in and confirm in your browser.\n" +
            "2. Activation code: " + userCode + "\n" +
            "3. Status: Waiting for approval..."
        );

        final AlertDialog dlg = new AlertDialog.Builder(this)
            .setTitle("Confirm Epic Login")
            .setView(msg)
            .setPositiveButton("Open Browser Again", null)
            .setNeutralButton("Check Now", null)
            .setNegativeButton("Close", new DialogInterface.OnClickListener() {
                @Override
                public void onClick(DialogInterface d, int w) {
                    applyImmersiveMode();
                }
            })
            .create();
        dlg.show();

        dlg.getButton(AlertDialog.BUTTON_POSITIVE).setOnClickListener(new View.OnClickListener() {
            @Override
            public void onClick(View v) {
                openEpicBrowser(loginUrl);
            }
        });
        dlg.getButton(AlertDialog.BUTTON_NEUTRAL).setOnClickListener(new View.OnClickListener() {
            @Override
            public void onClick(View v) {
                nativeTriggerEpicPoll();
            }
        });

        final Runnable pollTask = new Runnable() {
            @Override
            public void run() {
                if (!dlg.isShowing() || isFinishing()) return;
                ParsedStatus ps = readOnlineStatus();
                if (ps.signedIn) {
                    dlg.dismiss();
                    Toast.makeText(UnrailedActivity.this, "Epic signed in: " + ps.epicSummary, Toast.LENGTH_LONG).show();
                    applyImmersiveMode();
                    return;
                }
                if (!ps.pending) {
                    msg.setText("Epic login did not complete:\n" + ps.epicSummary);
                    return;
                }
                uiHandler.postDelayed(this, 1500);
            }
        };
        uiHandler.postDelayed(pollTask, 1500);
    }

    private static String collectLocalIps() {
        StringBuilder sb = new StringBuilder();
        try {
            for (NetworkInterface nif : Collections.list(NetworkInterface.getNetworkInterfaces())) {
                if (!nif.isUp() || nif.isLoopback()) continue;
                for (InetAddress addr : Collections.list(nif.getInetAddresses())) {
                    if (addr instanceof Inet4Address) {
                        sb.append(nif.getName()).append(": ").append(addr.getHostAddress()).append("\n");
                    }
                }
            }
        } catch (Exception ignored) {}
        return sb.length() == 0 ? "(none)" : sb.toString().trim();
    }
}
