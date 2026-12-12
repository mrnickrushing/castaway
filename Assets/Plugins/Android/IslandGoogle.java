package com.rushingtech.lasttide;

import android.app.Activity;
import android.os.CancellationSignal;

import androidx.core.content.ContextCompat;
import androidx.credentials.ClearCredentialStateRequest;
import androidx.credentials.Credential;
import androidx.credentials.CredentialManager;
import androidx.credentials.CredentialManagerCallback;
import androidx.credentials.GetCredentialRequest;
import androidx.credentials.GetCredentialResponse;
import androidx.credentials.exceptions.ClearCredentialException;
import androidx.credentials.exceptions.GetCredentialCancellationException;
import androidx.credentials.exceptions.GetCredentialException;

import com.google.android.libraries.identity.googleid.GetSignInWithGoogleOption;
import com.google.android.libraries.identity.googleid.GoogleIdTokenCredential;

/** Last Tide: asks Android's Credential Manager for a Google ID token (Game/Platform/GoogleSignIn.cs). */
public final class IslandGoogle {
    /** One answer per request. status: 0 signed in (token set), 1 the player closed the sheet, 2 anything else. */
    public interface Answer {
        void arrived(int status, String token);
    }

    public static final int SIGNED_IN = 0, CLOSED = 1, UNAVAILABLE = 2;

    private IslandGoogle() { }

    public static void request(final Activity screen, final String serverClientId, final Answer answer) {
        screen.runOnUiThread(new Runnable() {
            @Override public void run() {
                CredentialManager manager;
                GetCredentialRequest request;
                try {
                    manager = CredentialManager.create(screen);
                    request = new GetCredentialRequest.Builder()
                        .addCredentialOption(new GetSignInWithGoogleOption.Builder(serverClientId).build())
                        .build();
                } catch (Throwable notHere) {
                    answer.arrived(UNAVAILABLE, null);
                    return;
                }
                try {
                    manager.getCredentialAsync(screen, request, new CancellationSignal(), ContextCompat.getMainExecutor(screen),
                        new CredentialManagerCallback<GetCredentialResponse, GetCredentialException>() {
                            @Override public void onResult(GetCredentialResponse result) {
                                String token = tokenOf(result.getCredential());
                                answer.arrived(token == null ? UNAVAILABLE : SIGNED_IN, token);
                            }

                            @Override public void onError(GetCredentialException why) {
                                answer.arrived(why instanceof GetCredentialCancellationException ? CLOSED : UNAVAILABLE, null);
                            }
                        });
                } catch (Throwable refused) {
                    answer.arrived(UNAVAILABLE, null);
                }
            }
        });
    }

    public static void forget(final Activity screen) {
        screen.runOnUiThread(new Runnable() {
            @Override public void run() {
                try {
                    CredentialManager.create(screen).clearCredentialStateAsync(new ClearCredentialStateRequest(),
                        new CancellationSignal(), ContextCompat.getMainExecutor(screen),
                        new CredentialManagerCallback<Void, ClearCredentialException>() {
                            @Override public void onResult(Void done) { }
                            @Override public void onError(ClearCredentialException why) { }
                        });
                } catch (Throwable notHere) { }
            }
        });
    }

    private static String tokenOf(Credential credential) {
        if (!GoogleIdTokenCredential.TYPE_GOOGLE_ID_TOKEN_CREDENTIAL.equals(credential.getType())) return null;
        try {
            String token = GoogleIdTokenCredential.createFrom(credential.getData()).getIdToken();
            return token == null || token.length() == 0 ? null : token;
        } catch (Exception malformed) {
            return null;
        }
    }
}
