using UnityEngine;

namespace LastTide.Game
{
    /// <summary>Starts the platform services once the island is up and drives them through the app's lifecycle:
    /// Sign in with Apple and the iCloud save (iPhone and iPad), Google Play Games and its saved game (Android),
    /// reminder notifications (iPhone, iPad and Android), Game Center (iPhone and iPad).</summary>
    public sealed class PlatformServices : MonoBehaviour
    {
        void Start()
        {
            Reminders.Clear();
            Reminders.NoteOpened();
            AppleAccount.Start();
            GoogleSignIn.Start();
            Lookout.Start();
            // Signed in to neither: a log-out still owed when the game last closed is carried out now.
            if (!AppleAccount.SignedIn && !GoogleSignIn.Active) Store.Current.Identify(null);
        }

        void Update() { AppleAccount.Update(); GoogleSignIn.Update(); Lookout.Update(); }

        void OnApplicationPause(bool paused)
        {
            if (paused) { Reminders.Schedule(); Lookout.Post(); }
            else { Reminders.Clear(); Reminders.NoteOpened(); PlayCloud.Resume(); }
        }

        void OnApplicationQuit() { Reminders.Schedule(); }
    }
}
