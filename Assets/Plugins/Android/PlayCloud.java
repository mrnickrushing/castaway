package com.rushingtech.playcloud;

import android.app.Activity;
import android.util.Base64;
import android.util.Log;

import com.google.android.gms.games.PlayGames;
import com.google.android.gms.games.PlayGamesSdk;
import com.google.android.gms.games.SnapshotsClient;
import com.google.android.gms.games.snapshot.Snapshot;
import com.google.android.gms.games.snapshot.SnapshotMetadataChange;
import com.unity3d.player.UnityPlayer;

/**
 * Google Play Games for the C# side (PlayCloud.cs): sign-in and one saved game ("snapshot") that holds the save.
 * Nothing here returns a value: every answer goes back to Unity's main thread through UnitySendMessage, to the game
 * object named in begin(). Saved-game bytes travel as base64 strings.
 *
 * Every answer but OnPosted starts with the ticket its request was sent with, then a newline.
 *
 *   OnSignedIn("playerId\nname")   signed in (at launch Play Games does it by itself; signIn() asks)
 *   OnSignedOut("why")             not signed in
 *   OnLoaded("base64")             the saved game as it is now ("" = empty or new)
 *   OnLoadFailed("why")
 *   OnSaved("base64")              written
 *   OnChanged("base64")            NOT written: the saved game is no longer what the caller last saw (another device)
 *   OnSaveFailed("why")
 */
public final class PlayCloud {
    private static final String TAG = "PlayCloud";
    private static final int POLICY = SnapshotsClient.RESOLUTION_POLICY_MOST_RECENTLY_MODIFIED;
    private static String sReceiver = "PlayCloud";
    private static boolean sInit;

    private PlayCloud() {}

    private static void send(String method, String arg) {
        try {
            UnityPlayer.UnitySendMessage(sReceiver, method, arg == null ? "" : arg);
        } catch (Throwable t) {
            Log.w(TAG, method + " not delivered", t);
        }
    }

    private static String why(Throwable t) {
        if (t == null) return "unknown";
        String m = t.getMessage();
        return m == null || m.isEmpty() ? t.getClass().getSimpleName() : m;
    }

    private static Activity activity() {
        return UnityPlayer.currentActivity;
    }

    /** Starts Play Games and reports whether the player is signed in (Play Games signs in by itself at launch). */
    public static void begin(String receiver, final String ticket) {
        sReceiver = receiver;
        final Activity a = activity();
        if (a == null) { send("OnSignedOut", ticket + "\n" + "no activity"); return; }
        a.runOnUiThread(() -> {
            try {
                if (!sInit) { PlayGamesSdk.initialize(a.getApplicationContext()); sInit = true; }
                PlayGames.getGamesSignInClient(a).isAuthenticated().addOnCompleteListener(task -> {
                    boolean in = task.isSuccessful() && task.getResult() != null && task.getResult().isAuthenticated();
                    if (in) player(a, ticket); else send("OnSignedOut", ticket + "\n" + (task.isSuccessful() ? "" : why(task.getException())));
                });
            } catch (Throwable t) {
                send("OnSignedOut", ticket + "\n" + why(t));
            }
        });
    }

    /** Asks the player to sign in (the button in Settings). */
    public static void signIn(final String ticket) {
        final Activity a = activity();
        if (a == null) { send("OnSignedOut", ticket + "\n" + "no activity"); return; }
        a.runOnUiThread(() -> {
            try {
                if (!sInit) { PlayGamesSdk.initialize(a.getApplicationContext()); sInit = true; }
                PlayGames.getGamesSignInClient(a).signIn().addOnCompleteListener(task -> {
                    boolean in = task.isSuccessful() && task.getResult() != null && task.getResult().isAuthenticated();
                    if (in) player(a, ticket); else send("OnSignedOut", ticket + "\n" + (task.isSuccessful() ? "cancelled" : why(task.getException())));
                });
            } catch (Throwable t) {
                send("OnSignedOut", ticket + "\n" + why(t));
            }
        });
    }

    private static void player(Activity a, final String ticket) {
        try {
            PlayGames.getPlayersClient(a).getCurrentPlayer().addOnCompleteListener(task -> {
                if (task.isSuccessful() && task.getResult() != null)
                    send("OnSignedIn", ticket + "\n" + task.getResult().getPlayerId() + "\n" + task.getResult().getDisplayName());
                else send("OnSignedOut", ticket + "\n" + "player not read");
            });
        } catch (Throwable t) {
            send("OnSignedOut", ticket + "\n" + why(t));
        }
    }

    /** Reads the saved game (creating an empty one the first time). */
    public static void load(final String name, final String ticket) {
        final Activity a = activity();
        if (a == null) { send("OnLoadFailed", ticket + "\n" + "no activity"); return; }
        a.runOnUiThread(() -> {
            try {
                final SnapshotsClient client = PlayGames.getSnapshotsClient(a);
                client.open(name, true, POLICY).addOnCompleteListener(task -> {
                    try {
                        if (!task.isSuccessful()) { send("OnLoadFailed", ticket + "\n" + why(task.getException())); return; }
                        SnapshotsClient.DataOrConflict<Snapshot> r = task.getResult();
                        if (r == null || r.isConflict() || r.getData() == null) { send("OnLoadFailed", ticket + "\n" + "conflict"); return; }
                        Snapshot s = r.getData();
                        byte[] now = s.getSnapshotContents().readFully();
                        client.discardAndClose(s);
                        send("OnLoaded", ticket + "\n" + encode(now));
                    } catch (Throwable t) {
                        send("OnLoadFailed", ticket + "\n" + why(t));
                    }
                });
            } catch (Throwable t) {
                send("OnLoadFailed", ticket + "\n" + why(t));
            }
        });
    }

    /**
     * Writes the saved game, unless it is no longer what the caller last saw ({@code expect}, base64): then another
     * device has written it since, nothing is written and OnChanged carries what is there. {@code force} skips that check.
     */
    public static void save(final String name, final String data, final String expect, final boolean force, final String description, final String ticket) {
        final Activity a = activity();
        if (a == null) { send("OnSaveFailed", ticket + "\n" + "no activity"); return; }
        a.runOnUiThread(() -> {
            try {
                final SnapshotsClient client = PlayGames.getSnapshotsClient(a);
                client.open(name, true, POLICY).addOnCompleteListener(task -> {
                    try {
                        if (!task.isSuccessful()) { send("OnSaveFailed", ticket + "\n" + why(task.getException())); return; }
                        SnapshotsClient.DataOrConflict<Snapshot> r = task.getResult();
                        if (r == null || r.isConflict() || r.getData() == null) { send("OnSaveFailed", ticket + "\n" + "conflict"); return; }
                        Snapshot s = r.getData();
                        String now = encode(s.getSnapshotContents().readFully());
                        if (!force && !now.equals(expect == null ? "" : expect)) {
                            client.discardAndClose(s);
                            send("OnChanged", ticket + "\n" + now);
                            return;
                        }
                        if (!s.getSnapshotContents().writeBytes(Base64.decode(data, Base64.NO_WRAP))) {
                            client.discardAndClose(s);
                            send("OnSaveFailed", ticket + "\n" + "write refused");
                            return;
                        }
                        SnapshotMetadataChange change = new SnapshotMetadataChange.Builder()
                                .setDescription(description == null ? "" : description).build();
                        client.commitAndClose(s, change).addOnCompleteListener(done -> {
                            if (done.isSuccessful()) send("OnSaved", ticket + "\n" + data);
                            else send("OnSaveFailed", ticket + "\n" + why(done.getException()));
                        });
                    } catch (Throwable t) {
                        send("OnSaveFailed", ticket + "\n" + why(t));
                    }
                });
            } catch (Throwable t) {
                send("OnSaveFailed", ticket + "\n" + why(t));
            }
        });
    }

    private static String encode(byte[] b) {
        return b == null || b.length == 0 ? "" : Base64.encodeToString(b, Base64.NO_WRAP);
    }

    // ---- boards and feats (Lookout.cs): each request carries the caller's ticket, echoed as OnPosted("ticket\n1|0") ----

    /** Posts a score to a Play Games leaderboard (Play keeps the best). */
    public static void score(final String board, final long value, final String ticket) {
        final Activity a = activity();
        if (a == null) { send("OnPosted", ticket + "\n0"); return; }
        a.runOnUiThread(() -> {
            try {
                PlayGames.getLeaderboardsClient(a).submitScoreImmediate(board, value)
                    .addOnCompleteListener(task -> send("OnPosted", ticket + "\n" + (task.isSuccessful() ? "1" : "0")));
            } catch (Throwable t) {
                send("OnPosted", ticket + "\n0");
            }
        });
    }

    /** Unlocks a Play Games achievement (unlocking one twice is harmless). */
    public static void unlock(final String feat, final String ticket) {
        final Activity a = activity();
        if (a == null) { send("OnPosted", ticket + "\n0"); return; }
        a.runOnUiThread(() -> {
            try {
                PlayGames.getAchievementsClient(a).unlockImmediate(feat)
                    .addOnCompleteListener(task -> send("OnPosted", ticket + "\n" + (task.isSuccessful() ? "1" : "0")));
            } catch (Throwable t) {
                send("OnPosted", ticket + "\n0");
            }
        });
    }

    /** Opens Play Games' own achievements screen (Settings > Google Play Games). */
    public static void showFeats() {
        final Activity a = activity();
        if (a == null) return;
        a.runOnUiThread(() -> {
            try {
                PlayGames.getAchievementsClient(a).getAchievementsIntent()
                    .addOnSuccessListener(intent -> a.startActivityForResult(intent, 4417))
                    .addOnFailureListener(t -> Log.w(TAG, "achievements screen", t));
            } catch (Throwable t) {
                Log.w(TAG, "achievements screen", t);
            }
        });
    }
}
