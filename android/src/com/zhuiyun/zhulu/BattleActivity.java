package com.zhuiyun.zhulu;

import android.app.Activity;
import android.os.Build;
import android.os.Bundle;
import android.view.DisplayCutout;
import android.view.View;
import android.view.WindowInsets;
import android.view.WindowInsetsController;
import android.view.WindowManager;
import android.webkit.WebResourceRequest;
import android.webkit.WebResourceResponse;
import android.webkit.WebSettings;
import android.webkit.WebView;
import android.webkit.WebViewClient;
import android.widget.FrameLayout;

import java.io.ByteArrayInputStream;
import java.io.IOException;
import java.nio.charset.StandardCharsets;
import java.util.Collections;

/** Only the bundled document can access the LAN bridge. Web networking remains disabled. */
public final class BattleActivity extends Activity {
    private static final String GAME_URL = "https://zhulu.invalid/battle.html";
    private static final String POLICY = "default-src 'none'; script-src 'unsafe-inline'; "
            + "style-src 'unsafe-inline'; img-src data: blob:; media-src data: blob:; "
            + "frame-src 'none'; base-uri 'none'; form-action 'none'";
    private WebView game;
    private LanBridge lan;

    @Override protected void onCreate(Bundle state) {
        super.onCreate(state);
        FrameLayout root = new FrameLayout(this);
        if (Build.VERSION.SDK_INT >= 28) {
            WindowManager.LayoutParams layout = getWindow().getAttributes();
            layout.layoutInDisplayCutoutMode = WindowManager.LayoutParams.LAYOUT_IN_DISPLAY_CUTOUT_MODE_SHORT_EDGES;
            getWindow().setAttributes(layout);
            root.setOnApplyWindowInsetsListener(new View.OnApplyWindowInsetsListener() {
                @Override public WindowInsets onApplyWindowInsets(View view, WindowInsets insets) {
                    DisplayCutout cutout = insets.getDisplayCutout();
                    if (cutout == null) view.setPadding(0, 0, 0, 0);
                    else view.setPadding(cutout.getSafeInsetLeft(), cutout.getSafeInsetTop(),
                            cutout.getSafeInsetRight(), cutout.getSafeInsetBottom());
                    return insets;
                }
            });
        }
        game = new WebView(this);
        game.setBackgroundColor(getColor(R.color.lagoon));
        game.setOverScrollMode(View.OVER_SCROLL_NEVER);
        game.setVerticalScrollBarEnabled(false);
        game.setHorizontalScrollBarEnabled(false);
        game.setKeepScreenOn(true);
        WebSettings settings = game.getSettings();
        settings.setAllowContentAccess(false);
        settings.setAllowFileAccess(false);
        settings.setBlockNetworkLoads(true);
        settings.setMixedContentMode(WebSettings.MIXED_CONTENT_NEVER_ALLOW);
        settings.setJavaScriptEnabled(true);
        settings.setDomStorageEnabled(true);
        settings.setSupportZoom(false); // The canvas handles pinch and pan.
        settings.setUseWideViewPort(true);
        game.setWebViewClient(new WebViewClient() {
            // Keep the previous save origin. Hand the asset stream to WebView
            // on the I/O thread, without building a second copy as a Java String.
            @Override public WebResourceResponse shouldInterceptRequest(WebView view,
                    WebResourceRequest request) {
                if (!request.isForMainFrame() || !"GET".equals(request.getMethod())
                        || !GAME_URL.equals(request.getUrl().toString())) {
                    return new WebResourceResponse("text/plain", "UTF-8", 403, "Forbidden",
                            Collections.emptyMap(), new ByteArrayInputStream(new byte[0]));
                }
                try {
                    return new WebResourceResponse("text/html", "UTF-8", 200, "OK",
                            Collections.singletonMap("Content-Security-Policy", POLICY),
                            getAssets().open("battle.html"));
                } catch (IOException error) {
                    return new WebResourceResponse("text/html", "UTF-8", 500, "Asset unavailable",
                            Collections.emptyMap(), new ByteArrayInputStream(
                            ("<body style='background:#0d6065;color:#ffd581;font:18px sans-serif;padding:6%'>"+ android.text.TextUtils.htmlEncode(getString(R.string.load_failure))).getBytes(StandardCharsets.UTF_8)));
                }
            }

            @Override public boolean shouldOverrideUrlLoading(WebView v, WebResourceRequest request) {
                return true;
            }
            // Some vendor WebViews still dispatch the old callback.
            @SuppressWarnings("deprecation")
            @Override public boolean shouldOverrideUrlLoading(WebView v, String url) {
                return true;
            }
        });
        lan = new LanBridge(game);
        game.addJavascriptInterface(lan, "ZhuLan");
        root.addView(game);
        setContentView(root);
        hideBars();
        game.loadUrl(GAME_URL);
    }

    @Override public void onWindowFocusChanged(boolean focused) {
        super.onWindowFocusChanged(focused);
        if (focused) hideBars();
    }

    @Override protected void onStart() {
        super.onStart();
        if (lan != null) lan.foreground();
    }

    @Override protected void onStop() {
        if (lan != null) lan.background();
        super.onStop();
    }

    @SuppressWarnings("deprecation")
    private void hideBars() {
        if (Build.VERSION.SDK_INT >= 30) {
            WindowInsetsController bars = getWindow().getInsetsController();
            if (bars != null) {
                bars.setSystemBarsBehavior(WindowInsetsController.BEHAVIOR_SHOW_TRANSIENT_BARS_BY_SWIPE);
                bars.hide(WindowInsets.Type.systemBars());
            }
        } else {
            getWindow().getDecorView().setSystemUiVisibility(
                    View.SYSTEM_UI_FLAG_LAYOUT_STABLE | View.SYSTEM_UI_FLAG_LAYOUT_FULLSCREEN |
                    View.SYSTEM_UI_FLAG_LAYOUT_HIDE_NAVIGATION | View.SYSTEM_UI_FLAG_FULLSCREEN |
                    View.SYSTEM_UI_FLAG_HIDE_NAVIGATION | View.SYSTEM_UI_FLAG_IMMERSIVE_STICKY);
        }
    }

    @Override protected void onDestroy() {
        if (game != null) {
            lan.destroy();
            game.removeJavascriptInterface("ZhuLan");
            ((FrameLayout) game.getParent()).removeView(game);
            game.destroy();
            game = null;
        }
        super.onDestroy();
    }
}
