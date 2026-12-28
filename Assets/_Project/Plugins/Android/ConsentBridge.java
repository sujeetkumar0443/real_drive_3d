package com.realdrive.ads;

import android.app.Activity;
import android.util.Log;
import com.google.android.ump.ConsentInformation;
import com.google.android.ump.ConsentRequestParameters;
import com.google.android.ump.UserMessagingPlatform;

/** Small bridge to Google's consent form (UMP). C# calls the methods and polls the public fields. */
public final class ConsentBridge {
    private static final String TAG = "RealDriveAds";

    /** 0 = no answer yet, 1 = done, 2 = failed. */
    public static volatile int requestResult, formResult;
    public static volatile boolean canRequestAds, formRequired, privacyRequired;

    private ConsentBridge() { }

    private static void read(Activity activity) {
        ConsentInformation info = UserMessagingPlatform.getConsentInformation(activity);
        canRequestAds = info.canRequestAds();
        formRequired = info.getConsentStatus() == ConsentInformation.ConsentStatus.REQUIRED;
        privacyRequired = info.getPrivacyOptionsRequirementStatus() == ConsentInformation.PrivacyOptionsRequirementStatus.REQUIRED;
    }

    /** The answer saved by an earlier start. */
    public static void readStored(Activity activity) {
        requestResult = 0;
        try { read(activity); } catch (RuntimeException e) { Log.w(TAG, "consent state", e); }
    }

    public static void request(final Activity activity) {
        requestResult = 0;
        activity.runOnUiThread(() -> {
            try {
                ConsentInformation info = UserMessagingPlatform.getConsentInformation(activity);
                info.requestConsentInfoUpdate(activity, new ConsentRequestParameters.Builder().build(),
                    () -> { read(activity); requestResult = 1; },
                    error -> { Log.i(TAG, "consent update failed: " + error.getMessage()); read(activity); requestResult = 2; });
            } catch (RuntimeException e) { Log.w(TAG, "consent update", e); requestResult = 2; }
        });
    }

    public static void showForm(final Activity activity) {
        formResult = 0;
        activity.runOnUiThread(() -> {
            try {
                UserMessagingPlatform.loadAndShowConsentFormIfRequired(activity, error -> {
                    if (error != null) Log.i(TAG, "consent form: " + error.getMessage());
                    read(activity); formResult = error == null ? 1 : 2;
                });
            } catch (RuntimeException e) { Log.w(TAG, "consent form", e); formResult = 2; }
        });
    }

    public static void showPrivacyOptions(final Activity activity) {
        formResult = 0;
        activity.runOnUiThread(() -> {
            try {
                UserMessagingPlatform.showPrivacyOptionsForm(activity, error -> {
                    if (error != null) Log.i(TAG, "privacy options: " + error.getMessage());
                    read(activity); formResult = error == null ? 1 : 2;
                });
            } catch (RuntimeException e) { Log.w(TAG, "privacy options", e); formResult = 2; }
        });
    }
}
