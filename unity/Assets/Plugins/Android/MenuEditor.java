package com.zhuiyun.zhulu.ui;

import android.app.Activity;
import android.content.Context;
import android.graphics.Color;
import android.os.Build;
import android.text.InputFilter;
import android.text.InputType;
import android.text.method.DigitsKeyListener;
import android.util.TypedValue;
import android.view.Gravity;
import android.view.KeyEvent;
import android.view.SurfaceView;
import android.view.View;
import android.view.ViewGroup;
import android.view.WindowInsets;
import android.view.inputmethod.EditorInfo;
import android.view.inputmethod.InputMethodManager;
import android.widget.EditText;
import android.widget.FrameLayout;

// One native text field inside the game's input strip. GameActivity can report
// the Unity keyboard as Visible after Android has consumed the Done action.
// An editor action commits, a keyboard dismissal alone never does.
public final class MenuEditor {
    public volatile int state; // 0 editing, 1 done, 2 cancelled, 3 unavailable
    public volatile String value;
    private final Activity owner;
    private Entry entry;
    private View previous;

    public MenuEditor(Activity owner, String text, String label, int kind, int limit,
                      float left, float top, float width, float height) {
        this.owner = owner;
        value = text;
        owner.runOnUiThread(() -> {
            try {
                if (owner.isFinishing() || owner.isDestroyed()) { state = 2; return; }
                View root = owner.getWindow().getDecorView();
                FrameLayout host = owner.findViewById(android.R.id.content);
                int[] origin = new int[2];
                host.getLocationInWindow(origin);
                int w = root.getWidth(), h = root.getHeight();
                if (w <= 0 || h <= 0) { state = 3; return; }
                previous = owner.getCurrentFocus();
                // With a hardware keyboard Android can tint the entire game
                // when focus returns from the IME. Only the game's drawing
                // surface has its own focus visuals. Keep the editor's intact.
                if (Build.VERSION.SDK_INT >= 26 && previous instanceof SurfaceView) {
                    previous.setDefaultFocusHighlightEnabled(false);
                }
                entry = new Entry(owner);
                entry.setContentDescription(label);
                entry.setSingleLine(true);
                entry.setBackgroundColor(Color.TRANSPARENT);
                entry.setTextColor(0xff492e24);
                entry.setHighlightColor(0x50219380);
                entry.setTextSize(TypedValue.COMPLEX_UNIT_PX, height * h * .43f);
                entry.setPadding(0, 0, 0, 0);
                entry.setGravity(Gravity.START | Gravity.CENTER_VERTICAL);
                if (kind == 0) entry.setInputType(InputType.TYPE_CLASS_TEXT);
                else {
                    boolean address = kind == 2;
                    entry.setKeyListener(DigitsKeyListener.getInstance(address ? "0123456789." : "0123456789"));
                    entry.setRawInputType(InputType.TYPE_CLASS_NUMBER | (address ? InputType.TYPE_NUMBER_FLAG_DECIMAL : 0));
                }
                entry.setFilters(new InputFilter[]{new InputFilter.LengthFilter(limit)});
                entry.setImeOptions(EditorInfo.IME_ACTION_DONE | EditorInfo.IME_FLAG_NO_FULLSCREEN |
                                    EditorInfo.IME_FLAG_NO_EXTRACT_UI);
                entry.setText(text);
                entry.setSelection(entry.length());
                entry.setOnEditorActionListener((v, action, key) -> {
                    if (action == EditorInfo.IME_ACTION_DONE || (key != null &&
                            (key.getKeyCode() == KeyEvent.KEYCODE_ENTER || key.getKeyCode() == KeyEvent.KEYCODE_NUMPAD_ENTER))) {
                        finish(1);
                        return true;
                    }
                    return false;
                });
                FrameLayout.LayoutParams box = new FrameLayout.LayoutParams(Math.round(width*w), Math.round(height*h));
                box.gravity = Gravity.TOP | Gravity.LEFT;
                box.leftMargin = Math.round(left*w) - origin[0];
                box.topMargin = Math.round(top*h) - origin[1];
                host.addView(entry, box);
                if (!entry.requestFocus()) { finish(3); return; }
                entry.post(() -> {
                    if (entry == null) return;
                    keyboard().showSoftInput(entry, InputMethodManager.SHOW_IMPLICIT);
                });
            } catch (RuntimeException unavailable) {
                finish(3);
            }
        });
    }

    private InputMethodManager keyboard() {
        return (InputMethodManager)owner.getSystemService(Context.INPUT_METHOD_SERVICE);
    }

    public void clear() {
        owner.runOnUiThread(() -> { if (entry != null) entry.setText(""); });
    }

    public void close() {
        owner.runOnUiThread(() -> finish(2));
    }

    private void finish(int result) {
        if (state != 0) return;
        Entry field = entry;
        entry = null;
        if (field != null) value = field.getText().toString();
        state = result;
        if (field != null && field.getParent() instanceof ViewGroup) {
            keyboard().hideSoftInputFromWindow(field.getWindowToken(), 0);
            ((ViewGroup)field.getParent()).removeView(field);
            if (previous != null && previous.isAttachedToWindow()) previous.requestFocus();
        }
        previous = null;
    }

    private final class Entry extends EditText {
        private boolean shown;

        Entry(Context context) { super(context); }

        @Override protected void onTextChanged(CharSequence s, int start, int before, int count) {
            super.onTextChanged(s, start, before, count);
            if (entry == this) value = s.toString();
        }

        @Override public void onWindowFocusChanged(boolean focused) {
            super.onWindowFocusChanged(focused);
            if (!focused && entry == this) post(() -> {
                if (entry == this && !hasWindowFocus()) finish(2);
            });
        }

        @Override public boolean onKeyPreIme(int code, KeyEvent event) {
            if (code != KeyEvent.KEYCODE_BACK) return super.onKeyPreIme(code, event);
            if (event.getAction() == KeyEvent.ACTION_UP && !event.isCanceled()) finish(2);
            return true;
        }

        @Override public WindowInsets onApplyWindowInsets(WindowInsets insets) {
            if (Build.VERSION.SDK_INT >= 30) {
                if (insets.isVisible(WindowInsets.Type.ime())) shown = true;
                else if (shown) postDelayed(() -> {
                    WindowInsets current = getRootWindowInsets();
                    if (entry == this && current != null && !current.isVisible(WindowInsets.Type.ime())) finish(2);
                }, 180);
            }
            return super.onApplyWindowInsets(insets);
        }
    }
}
