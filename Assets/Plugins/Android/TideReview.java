package com.rushingtech.lasttide;

import android.app.Activity;

import com.google.android.play.core.review.ReviewManager;
import com.google.android.play.core.review.ReviewManagerFactory;

/** Google Play's in-app review card for Last Tide (Game/UI/Hud.Rate.cs). Play decides whether it shows; failures are quiet. */
public final class TideReview {
    private TideReview() {}

    public static void ask(final Activity activity) {
        activity.runOnUiThread(new Runnable() {
            @Override public void run() {
                try {
                    final ReviewManager manager = ReviewManagerFactory.create(activity);
                    manager.requestReviewFlow().addOnSuccessListener(info -> {
                        if (!activity.isFinishing() && !activity.isDestroyed()) manager.launchReviewFlow(activity, info);
                    });
                } catch (Throwable ignored) {
                }
            }
        });
    }
}
