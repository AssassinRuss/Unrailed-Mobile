package com.mobileports.unrailed;

import android.content.Context;
import android.content.SharedPreferences;
import android.graphics.Canvas;
import android.graphics.Color;
import android.graphics.DashPathEffect;
import android.graphics.Paint;
import android.graphics.RectF;
import android.view.MotionEvent;
import android.view.View;

public class TouchOverlayView extends View {
    public interface KeyListener {
        void onVirtualKey(int scancode, int keycode, boolean down);
    }

    public interface EditSelectionListener {
        void onSelectionChanged(String controlId, String controlLabel, float scale, float opacity);
    }

    private static final String PREFS_NAME = "unrailed_touch_prefs";
    private static final String KEY_VISIBLE = "controls_visible";
    private static final String KEY_OPACITY = "global_opacity";

    public static final float MIN_SCALE = 0.55f;
    public static final float MAX_SCALE = 1.75f;
    public static final float MIN_OPACITY = 0.15f;
    public static final float MAX_OPACITY = 1.0f;

    private static final int SC_W = 26, KC_W = 119;
    private static final int SC_A = 4,  KC_A = 97;
    private static final int SC_S = 22, KC_S = 115;
    private static final int SC_D = 7,  KC_D = 100;
    private static final int SC_SPACE = 44, KC_SPACE = 32;
    private static final int SC_LSHIFT = 225, KC_LSHIFT = 1073742049;
    private static final int SC_E = 8,  KC_E = 101;
    private static final int SC_RETURN = 40, KC_RETURN = 13;
    private static final int SC_ESC = 41, KC_ESC = 27;
    private static final int SC_G = 10, KC_G = 103;
    public static final int SC_CLEAR_PING = -100, KC_CLEAR_PING = 0;

    private final KeyListener listener;
    private EditSelectionListener editSelectionListener;
    private final SharedPreferences prefs;

    private final Paint circlePaint = new Paint(Paint.ANTI_ALIAS_FLAG);
    private final Paint strokePaint = new Paint(Paint.ANTI_ALIAS_FLAG);
    private final Paint textPaint = new Paint(Paint.ANTI_ALIAS_FLAG);
    private final Paint gridPaint = new Paint(Paint.ANTI_ALIAS_FLAG);
    private final Paint selectPaint = new Paint(Paint.ANTI_ALIAS_FLAG);
    private final DashPathEffect dashEffect = new DashPathEffect(new float[] { 12f, 8f }, 0f);

    private boolean controlsVisible = true;
    private boolean autoHiddenByGamepad = false;
    private boolean editMode = false;
    private float globalOpacity = 1.0f;
    private int viewW = 0, viewH = 0;

    private int selectedIndex = -1; // -1 = ALL
    private int dragPointerId = -1;
    private float dragOffsetX, dragOffsetY;

    // Virtual stick state
    private int stickPointerId = -1;
    private float stickCx, stickCy, stickRadius;
    private float knobX, knobY;
    private boolean dirW, dirA, dirS, dirD;

    private static class ControlSlot {
        final String id;
        final String label;
        final boolean isStick;
        final int scancode, keycode;
        final RectF rect = new RectF();
        float normX = -1f;
        float normY = -1f;
        float scale = 1.0f;
        float cx, cy, baseRadius, radius;
        int pointerId = -1;

        ControlSlot(String id, String label, boolean isStick, int sc, int kc) {
            this.id = id;
            this.label = label;
            this.isStick = isStick;
            this.scancode = sc;
            this.keycode = kc;
        }
    }

    private final ControlSlot stickSlot = new ControlSlot("STICK", "STICK", true, 0, 0);
    private final ControlSlot[] buttons = new ControlSlot[] {
        new ControlSlot("ACT",    "ACT",   false, SC_SPACE,      KC_SPACE),
        new ControlSlot("DASH",   "DASH",  false, SC_LSHIFT,     KC_LSHIFT),
        new ControlSlot("OK",     "OK",    false, SC_RETURN,     KC_RETURN),
        new ControlSlot("EMOTE",  "EMOTE", false, SC_E,          KC_E),
        new ControlSlot("ESC",    "ESC",   false, SC_ESC,        KC_ESC),
        new ControlSlot("HERO",   "HERO",  false, SC_G,          KC_G),
        new ControlSlot("UNPING", "PIN\u2715", false, SC_CLEAR_PING, KC_CLEAR_PING)
    };
    private final ControlSlot[] allControls = new ControlSlot[] {
        stickSlot, buttons[0], buttons[1], buttons[2], buttons[3], buttons[4], buttons[5], buttons[6]
    };

    public TouchOverlayView(Context ctx, KeyListener listener) {
        super(ctx);
        this.listener = listener;
        this.prefs = ctx.getApplicationContext().getSharedPreferences(PREFS_NAME, Context.MODE_PRIVATE);

        setFocusable(false);
        setFocusableInTouchMode(false);

        strokePaint.setStyle(Paint.Style.STROKE);
        strokePaint.setStrokeWidth(3f);

        textPaint.setTextAlign(Paint.Align.CENTER);
        textPaint.setFakeBoldText(true);

        gridPaint.setStyle(Paint.Style.STROKE);
        gridPaint.setStrokeWidth(1.5f);
        gridPaint.setColor(Color.argb(45, 255, 255, 255));

        selectPaint.setStyle(Paint.Style.STROKE);
        selectPaint.setStrokeWidth(5f);

        loadPrefs();
    }

    public void setEditSelectionListener(EditSelectionListener l) {
        this.editSelectionListener = l;
    }

    public boolean isControlsVisible() {
        return controlsVisible;
    }

    public boolean isAutoHiddenByGamepad() {
        return autoHiddenByGamepad;
    }

    public void setAutoHiddenByGamepad(boolean hidden) {
        if (this.autoHiddenByGamepad == hidden) return;
        this.autoHiddenByGamepad = hidden;
        if (hidden) {
            releaseAllInputs();
        }
        invalidate();
    }

    private boolean isEffectivelyVisible() {
        return controlsVisible && !autoHiddenByGamepad;
    }

    public void setControlsVisible(boolean visible) {
        this.controlsVisible = visible;
        if (!visible) {
            releaseAllInputs();
        }
        savePrefs();
        invalidate();
    }

    public boolean isEditMode() {
        return editMode;
    }

    public void setEditMode(boolean enabled) {
        if (this.editMode == enabled) return;
        this.editMode = enabled;
        dragPointerId = -1;
        releaseAllInputs();
        if (!enabled) {
            savePrefs();
        } else {
            notifySelectionChanged();
        }
        invalidate();
    }

    public float getGlobalOpacity() {
        return globalOpacity;
    }

    public void setGlobalOpacity(float opacity) {
        this.globalOpacity = clamp(opacity, MIN_OPACITY, MAX_OPACITY);
        savePrefs();
        invalidate();
    }

    public String getSelectedId() {
        return (selectedIndex >= 0 && selectedIndex < allControls.length)
            ? allControls[selectedIndex].id : "ALL";
    }

    public String getSelectedLabel() {
        return (selectedIndex >= 0 && selectedIndex < allControls.length)
            ? allControls[selectedIndex].label : "Все";
    }

    public float getActiveScale() {
        if (selectedIndex >= 0 && selectedIndex < allControls.length) {
            return allControls[selectedIndex].scale;
        }
        float sum = 0f;
        for (ControlSlot slot : allControls) {
            sum += slot.scale;
        }
        return sum / allControls.length;
    }

    public void setActiveScale(float scale) {
        float clamped = clamp(scale, MIN_SCALE, MAX_SCALE);
        if (selectedIndex >= 0 && selectedIndex < allControls.length) {
            allControls[selectedIndex].scale = clamped;
        } else {
            for (ControlSlot slot : allControls) {
                slot.scale = clamped;
            }
        }
        applyLayout(viewW, viewH);
        savePrefs();
        invalidate();
    }

    public void cycleSelectedControl() {
        selectedIndex++;
        if (selectedIndex >= allControls.length) {
            selectedIndex = -1;
        }
        notifySelectionChanged();
        invalidate();
    }

    public void selectAllControls() {
        selectedIndex = -1;
        notifySelectionChanged();
        invalidate();
    }

    public void resetToDefaults() {
        for (ControlSlot slot : allControls) {
            slot.normX = -1f;
            slot.normY = -1f;
            slot.scale = 1.0f;
        }
        globalOpacity = 1.0f;
        controlsVisible = true;
        selectedIndex = -1;
        prefs.edit().clear().apply();
        applyLayout(viewW, viewH);
        notifySelectionChanged();
        invalidate();
    }

    private void loadPrefs() {
        controlsVisible = prefs.getBoolean(KEY_VISIBLE, true);
        globalOpacity = clamp(prefs.getFloat(KEY_OPACITY, 1.0f), MIN_OPACITY, MAX_OPACITY);
        for (ControlSlot slot : allControls) {
            slot.normX = prefs.getFloat("ctrl_" + slot.id + "_nx", -1f);
            slot.normY = prefs.getFloat("ctrl_" + slot.id + "_ny", -1f);
            slot.scale = clamp(prefs.getFloat("ctrl_" + slot.id + "_scale", 1.0f), MIN_SCALE, MAX_SCALE);
        }
    }

    public void savePrefs() {
        SharedPreferences.Editor ed = prefs.edit();
        ed.putBoolean(KEY_VISIBLE, controlsVisible);
        ed.putFloat(KEY_OPACITY, globalOpacity);
        for (ControlSlot slot : allControls) {
            ed.putFloat("ctrl_" + slot.id + "_nx", slot.normX);
            ed.putFloat("ctrl_" + slot.id + "_ny", slot.normY);
            ed.putFloat("ctrl_" + slot.id + "_scale", slot.scale);
        }
        ed.apply();
    }

    private void notifySelectionChanged() {
        if (editSelectionListener != null) {
            editSelectionListener.onSelectionChanged(
                getSelectedId(), getSelectedLabel(), getActiveScale(), globalOpacity);
        }
    }

    public void releaseAllInputs() {
        stickPointerId = -1;
        knobX = stickCx;
        knobY = stickCy;
        updateStickDirs(false, false, false, false);
        for (ControlSlot b : buttons) {
            if (b.pointerId != -1) {
                b.pointerId = -1;
                listener.onVirtualKey(b.scancode, b.keycode, false);
            }
        }
    }

    @Override
    protected void onSizeChanged(int w, int h, int oldw, int oldh) {
        super.onSizeChanged(w, h, oldw, oldh);
        viewW = w;
        viewH = h;
        applyLayout(w, h);
    }

    private void applyLayout(int w, int h) {
        if (w <= 0 || h <= 0) return;
        float minDim = Math.min(w, h);
        float stickBase = minDim * 0.16f;
        float r = minDim * 0.085f;

        stickSlot.baseRadius = stickBase;
        buttons[0].baseRadius = r * 1.18f; // ACT
        buttons[1].baseRadius = r * 0.95f; // DASH
        buttons[2].baseRadius = r * 0.85f; // OK
        buttons[3].baseRadius = r * 0.80f; // EMOTE
        buttons[4].baseRadius = r * 0.72f; // ESC
        buttons[5].baseRadius = r * 0.72f; // HERO
        buttons[6].baseRadius = r * 0.72f; // PIN✕

        float[] defCx = new float[] {
            stickBase * 1.35f,
            w - r * 2.0f,
            w - r * 4.5f,
            w - r * 1.7f,
            w - r * 4.1f,
            r * 1.9f,
            r * 3.7f,
            r * 5.5f
        };
        float[] defCy = new float[] {
            h - stickBase * 1.35f,
            h - r * 1.8f,
            h - r * 1.5f,
            h - r * 4.2f,
            h - r * 3.8f,
            r * 1.25f,
            r * 1.25f,
            r * 1.25f
        };

        for (int i = 0; i < allControls.length; i++) {
            ControlSlot slot = allControls[i];
            slot.radius = slot.baseRadius * slot.scale;
            float cx = (slot.normX >= 0f && slot.normY >= 0f) ? (slot.normX * w) : defCx[i];
            float cy = (slot.normX >= 0f && slot.normY >= 0f) ? (slot.normY * h) : defCy[i];
            float pad = Math.min(w, h) * 0.01f;
            float maxX = Math.max(slot.radius + pad, w - slot.radius - pad);
            float maxY = Math.max(slot.radius + pad, h - slot.radius - pad);
            slot.cx = clamp(cx, Math.min(slot.radius + pad, w * 0.5f), maxX);
            slot.cy = clamp(cy, Math.min(slot.radius + pad, h * 0.5f), maxY);
            if (slot.isStick) {
                stickCx = slot.cx;
                stickCy = slot.cy;
                stickRadius = slot.radius;
                if (stickPointerId == -1) {
                    knobX = stickCx;
                    knobY = stickCy;
                }
            } else {
                slot.rect.set(slot.cx - slot.radius, slot.cy - slot.radius,
                              slot.cx + slot.radius, slot.cy + slot.radius);
            }
        }
    }

    @Override
    protected void onDraw(Canvas canvas) {
        if (!isEffectivelyVisible() && !editMode) return;

        if (editMode) {
            canvas.drawColor(Color.argb(68, 0, 0, 0));
            float stepX = viewW / 8f;
            float stepY = viewH / 6f;
            for (int i = 1; i < 8; i++) {
                canvas.drawLine(stepX * i, 0, stepX * i, viewH, gridPaint);
            }
            for (int j = 1; j < 6; j++) {
                canvas.drawLine(0, stepY * j, viewW, stepY * j, gridPaint);
            }
        }

        float effectiveOpacity = globalOpacity;
        if (editMode && !controlsVisible) {
            effectiveOpacity = Math.min(effectiveOpacity, 0.35f);
        }

        // Draw virtual stick
        circlePaint.setStyle(Paint.Style.FILL);
        circlePaint.setColor(Color.argb(scaleAlpha(45, effectiveOpacity), 255, 255, 255));
        canvas.drawCircle(stickCx, stickCy, stickRadius, circlePaint);

        strokePaint.setPathEffect(editMode && !controlsVisible ? dashEffect : null);
        strokePaint.setColor(Color.argb(scaleAlpha(130, effectiveOpacity), 255, 255, 255));
        canvas.drawCircle(stickCx, stickCy, stickRadius, strokePaint);

        float knobR = stickRadius * 0.42f;
        int knobAlpha = (stickPointerId != -1) ? 185 : 120;
        circlePaint.setColor(Color.argb(scaleAlpha(knobAlpha, effectiveOpacity), 255, 255, 255));
        canvas.drawCircle(knobX, knobY, knobR, circlePaint);

        if (editMode) {
            textPaint.setTextSize(stickRadius * 0.24f);
            textPaint.setColor(Color.argb(scaleAlpha(210, effectiveOpacity), 255, 255, 255));
            canvas.drawText(stickSlot.label, stickCx, stickCy - stickRadius * 0.62f, textPaint);
            drawSelectionRing(canvas, stickSlot, 0);
        }

        // Draw buttons
        for (int i = 0; i < buttons.length; i++) {
            ControlSlot b = buttons[i];
            boolean pressed = (b.pointerId != -1);

            int fillBase = pressed ? 175 : 65;
            if (b.scancode == SC_SPACE) {
                circlePaint.setColor(Color.argb(scaleAlpha(fillBase, effectiveOpacity), 70, 200, 110));
            } else if (b.scancode == SC_LSHIFT) {
                circlePaint.setColor(Color.argb(scaleAlpha(fillBase, effectiveOpacity), 70, 160, 240));
            } else if (b.scancode == SC_G) {
                circlePaint.setColor(Color.argb(scaleAlpha(fillBase, effectiveOpacity), 235, 180, 65));
            } else if (b.scancode == SC_CLEAR_PING) {
                circlePaint.setColor(Color.argb(scaleAlpha(fillBase, effectiveOpacity), 225, 85, 85));
            } else {
                circlePaint.setColor(Color.argb(scaleAlpha(fillBase, effectiveOpacity), 255, 255, 255));
            }
            canvas.drawCircle(b.cx, b.cy, b.radius, circlePaint);

            strokePaint.setColor(Color.argb(scaleAlpha(pressed ? 235 : 145, effectiveOpacity), 255, 255, 255));
            canvas.drawCircle(b.cx, b.cy, b.radius, strokePaint);

            textPaint.setTextSize(b.radius * (b.label.length() >= 4 ? 0.38f : 0.44f));
            textPaint.setColor(Color.argb(scaleAlpha(235, effectiveOpacity), 255, 255, 255));
            float textY = b.cy - (textPaint.descent() + textPaint.ascent()) * 0.5f;
            canvas.drawText(b.label, b.cx, textY, textPaint);

            if (editMode) {
                drawSelectionRing(canvas, b, i + 1);
            }
        }
        strokePaint.setPathEffect(null);
    }

    private void drawSelectionRing(Canvas canvas, ControlSlot slot, int indexInAll) {
        boolean isSelected = (selectedIndex == indexInAll);
        if (!isSelected && selectedIndex != -1) return;
        selectPaint.setColor(isSelected ? Color.rgb(255, 213, 79) : Color.argb(170, 79, 195, 247));
        canvas.drawCircle(slot.cx, slot.cy, slot.radius + 6f, selectPaint);
    }

    @Override
    public boolean onTouchEvent(MotionEvent ev) {
        if (editMode) {
            return handleEditTouch(ev);
        }
        if (!isEffectivelyVisible()) return false;

        int action = ev.getActionMasked();
        int idx = ev.getActionIndex();
        int pid = ev.getPointerId(idx);
        float x = ev.getX(idx);
        float y = ev.getY(idx);

        boolean handled = false;

        switch (action) {
            case MotionEvent.ACTION_DOWN:
            case MotionEvent.ACTION_POINTER_DOWN:
                float dxS = x - stickCx, dyS = y - stickCy;
                if (stickPointerId == -1 && (dxS * dxS + dyS * dyS) <= (stickRadius * 1.45f) * (stickRadius * 1.45f)) {
                    stickPointerId = pid;
                    updateKnob(x, y);
                    handled = true;
                } else {
                    for (ControlSlot b : buttons) {
                        float dx = x - b.cx, dy = y - b.cy;
                        float hitR = b.radius * 1.25f;
                        if (b.pointerId == -1 && (dx * dx + dy * dy) <= hitR * hitR) {
                            b.pointerId = pid;
                            listener.onVirtualKey(b.scancode, b.keycode, true);
                            handled = true;
                            break;
                        }
                    }
                }
                break;

            case MotionEvent.ACTION_MOVE:
                for (int i = 0; i < ev.getPointerCount(); i++) {
                    int mpid = ev.getPointerId(i);
                    if (mpid == stickPointerId) {
                        updateKnob(ev.getX(i), ev.getY(i));
                        handled = true;
                    }
                }
                break;

            case MotionEvent.ACTION_UP:
            case MotionEvent.ACTION_POINTER_UP:
            case MotionEvent.ACTION_CANCEL:
                if (pid == stickPointerId) {
                    stickPointerId = -1;
                    knobX = stickCx;
                    knobY = stickCy;
                    updateStickDirs(false, false, false, false);
                    handled = true;
                } else {
                    for (ControlSlot b : buttons) {
                        if (b.pointerId == pid) {
                            b.pointerId = -1;
                            listener.onVirtualKey(b.scancode, b.keycode, false);
                            handled = true;
                        }
                    }
                }
                break;
        }

        if (handled) invalidate();
        return handled;
    }

    private boolean handleEditTouch(MotionEvent ev) {
        int action = ev.getActionMasked();
        int idx = ev.getActionIndex();
        int pid = ev.getPointerId(idx);
        float x = ev.getX(idx);
        float y = ev.getY(idx);

        switch (action) {
            case MotionEvent.ACTION_DOWN:
                int best = -1;
                float bestDistSq = Float.MAX_VALUE;
                float extra = Math.min(viewW, viewH) * 0.03f;
                for (int i = 0; i < allControls.length; i++) {
                    ControlSlot slot = allControls[i];
                    float dx = x - slot.cx;
                    float dy = y - slot.cy;
                    float d2 = dx * dx + dy * dy;
                    float hitR = slot.radius + extra;
                    if (d2 <= hitR * hitR && d2 < bestDistSq) {
                        bestDistSq = d2;
                        best = i;
                    }
                }
                selectedIndex = best;
                if (best != -1) {
                    dragPointerId = pid;
                    dragOffsetX = x - allControls[best].cx;
                    dragOffsetY = y - allControls[best].cy;
                } else {
                    dragPointerId = -1;
                }
                notifySelectionChanged();
                invalidate();
                return true;

            case MotionEvent.ACTION_MOVE:
                if (dragPointerId != -1 && selectedIndex >= 0 && selectedIndex < allControls.length && viewW > 0 && viewH > 0) {
                    int pIdx = ev.findPointerIndex(dragPointerId);
                    if (pIdx >= 0) {
                        ControlSlot slot = allControls[selectedIndex];
                        float targetX = ev.getX(pIdx) - dragOffsetX;
                        float targetY = ev.getY(pIdx) - dragOffsetY;
                        float pad = Math.min(viewW, viewH) * 0.01f;
                        float cx = clamp(targetX, slot.radius + pad, Math.max(slot.radius + pad, viewW - slot.radius - pad));
                        float cy = clamp(targetY, slot.radius + pad, Math.max(slot.radius + pad, viewH - slot.radius - pad));
                        slot.normX = cx / (float) viewW;
                        slot.normY = cy / (float) viewH;
                        applyLayout(viewW, viewH);
                        invalidate();
                    }
                }
                return true;

            case MotionEvent.ACTION_UP:
            case MotionEvent.ACTION_POINTER_UP:
            case MotionEvent.ACTION_CANCEL:
                if (pid == dragPointerId) {
                    dragPointerId = -1;
                    savePrefs();
                }
                return true;
        }
        return true;
    }

    private void updateKnob(float x, float y) {
        float dx = x - stickCx;
        float dy = y - stickCy;
        float dist = (float) Math.hypot(dx, dy);
        if (dist > stickRadius) {
            dx = dx / dist * stickRadius;
            dy = dy / dist * stickRadius;
        }
        knobX = stickCx + dx;
        knobY = stickCy + dy;

        float dead = stickRadius * 0.25f;
        boolean w = dy < -dead;
        boolean s = dy > dead;
        boolean a = dx < -dead;
        boolean d = dx > dead;
        updateStickDirs(w, a, s, d);
    }

    private void updateStickDirs(boolean w, boolean a, boolean s, boolean d) {
        if (w != dirW) { dirW = w; listener.onVirtualKey(SC_W, KC_W, w); }
        if (a != dirA) { dirA = a; listener.onVirtualKey(SC_A, KC_A, a); }
        if (s != dirS) { dirS = s; listener.onVirtualKey(SC_S, KC_S, s); }
        if (d != dirD) { dirD = d; listener.onVirtualKey(SC_D, KC_D, d); }
    }

    private static int scaleAlpha(int baseAlpha, float opacity) {
        return Math.max(0, Math.min(255, Math.round(baseAlpha * opacity)));
    }

    private static float clamp(float val, float min, float max) {
        return Math.max(min, Math.min(max, val));
    }
}
