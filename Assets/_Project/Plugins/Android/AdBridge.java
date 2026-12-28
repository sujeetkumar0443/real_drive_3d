package com.realdrive.ads;

import android.annotation.SuppressLint;
import android.app.Activity;
import android.content.Context;
import android.provider.Settings;
import android.util.Log;
import android.view.Gravity;
import android.view.View;
import android.view.ViewGroup;
import android.widget.FrameLayout;
import com.google.android.libraries.ads.mobile.sdk.MobileAds;
import com.google.android.libraries.ads.mobile.sdk.common.RequestConfiguration;
import com.google.android.libraries.ads.mobile.sdk.initialization.InitializationConfig;
import java.math.BigInteger;
import java.nio.charset.StandardCharsets;
import java.security.MessageDigest;
import java.util.Arrays;
import java.util.Locale;

/** Moves the square ad / banner of LevelPlay to a place on the screen. LevelPlay fixes the position when the ad object is created; one object is used for all screens. */
public final class AdBridge {
    private static final String TAG = "RealDriveAds";
    private static final int TRIES = 20, WAIT_MS = 50;

    /** The ID that Google's SDK gives every emulator. */
    private static final String EMULATOR = "B3EEABB8EE11C2BE770B684D95219ECB";

    /** 0 = not ready yet, 1 = this phone gets Google's test ads, 2 = failed. */
    public static volatile int testDevice;

    private AdBridge() { }

    /** Test APK only: starts AdMob with this phone registered as a test device, before LevelPlay starts it. Google's SDK accepts request settings only from its own start on. */
    public static void startAsTestDevice(final Activity activity, final String appId) {
        testDevice = 0;
        final Context context = activity.getApplicationContext();
        new Thread(() -> {   // Google asks for a background thread
            try {
                MobileAds.initialize(context, new InitializationConfig.Builder(appId).disableMediationAdapterInitialization().setRequestConfiguration(withThisPhone(context)).build());
                testDevice = keepTestDevice(activity) ? 1 : 2;
            } catch (Exception | LinkageError e) { Log.w(TAG, "test device", e); testDevice = 2; }
        }, "RealDriveAdsStart").start();
    }

    /** True when the next AdMob request comes from a test device. Registers the phone again if another part of the SDK replaced the settings. */
    public static boolean keepTestDevice(Activity activity) {
        try {
            Context context = activity.getApplicationContext();
            if (!MobileAds.getRequestConfiguration().isTestDevice(context)) MobileAds.setRequestConfiguration(withThisPhone(context));
            return MobileAds.getRequestConfiguration().isTestDevice(context);
        } catch (Exception | LinkageError e) { Log.w(TAG, "test device", e); return false; }
    }

    /** The ID of the phone as Google's SDK builds it (MD5 of the Android ID). It is not stored and not written to the log. */
    @SuppressLint("HardwareIds")
    private static RequestConfiguration withThisPhone(Context context) throws Exception {
        String id = Settings.Secure.getString(context.getContentResolver(), Settings.Secure.ANDROID_ID);
        byte[] md5 = MessageDigest.getInstance("MD5").digest((id == null ? "" : id).getBytes(StandardCharsets.UTF_8));
        return new RequestConfiguration.Builder().setTestDeviceIds(Arrays.asList(String.format(Locale.ROOT, "%032X", new BigInteger(1, md5)), EMULATOR)).build();
    }

    /** Centres the view of this ad at (x, y), both 0..1 of the window, y from the top. */
    public static void place(final Activity activity, final String adId, final float x, final float y) {
        activity.runOnUiThread(() -> tryPlace(activity, adId, x, y, TRIES));
    }

    private static void tryPlace(final Activity activity, final String adId, final float x, final float y, final int left) {
        try {
            final ViewGroup content = activity.findViewById(android.R.id.content);
            if (content == null) return;
            final View ad = find(content, adId);
            if (ad == null || content.getWidth() == 0) {   // the view is created a moment after the ad was asked to show
                if (left > 0) content.postDelayed(() -> tryPlace(activity, adId, x, y, left - 1), WAIT_MS);
                return;
            }
            move(content, ad, x, y);
            if (ad.getWidth() == 0) ad.addOnLayoutChangeListener(new View.OnLayoutChangeListener() {   // its size is known after the first layout
                @Override public void onLayoutChange(View v, int l, int t, int r, int b, int ol, int ot, int or, int ob) {
                    if (r - l == 0) return;
                    v.removeOnLayoutChangeListener(this);
                    v.post(() -> move(content, v, x, y));
                }
            });
        } catch (RuntimeException e) { Log.w(TAG, "place", e); }
    }

    private static void move(ViewGroup content, View ad, float x, float y) {
        ViewGroup.LayoutParams lp = ad.getLayoutParams();
        if (!(lp instanceof FrameLayout.LayoutParams)) { Log.w(TAG, "unexpected parent of the ad view"); return; }
        int w = ad.getWidth() > 0 ? ad.getWidth() : Math.max(0, lp.width), h = ad.getHeight() > 0 ? ad.getHeight() : Math.max(0, lp.height);
        FrameLayout.LayoutParams p = (FrameLayout.LayoutParams) lp;
        p.gravity = Gravity.TOP | Gravity.LEFT;
        p.leftMargin = Math.round(x * content.getWidth() - w / 2f);
        p.topMargin = Math.round(y * content.getHeight() - h / 2f);
        p.rightMargin = 0; p.bottomMargin = 0;
        ad.setLayoutParams(p);
    }

    /** The view of LevelPlay with this ad id (LevelPlayBannerAdView.getAdId). */
    private static View find(View v, String adId) {
        if (v.getClass().getName().contains("LevelPlayBannerAdView")) {
            try { if (adId.equals(v.getClass().getMethod("getAdId").invoke(v))) return v; } catch (ReflectiveOperationException e) { Log.w(TAG, "ad id", e); }
        }
        if (v instanceof ViewGroup) {
            ViewGroup g = (ViewGroup) v;
            for (int i = 0; i < g.getChildCount(); i++) { View r = find(g.getChildAt(i), adId); if (r != null) return r; }
        }
        return null;
    }
}
