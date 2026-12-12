using UnityEngine;

namespace LastTide.Game
{
    /// <summary>Starts the platform services once the island is up and drives them through the app's lifecycle:
    /// Sign in with Apple and the iCloud save (iPhone and iPad), Google Play Games and its saved game (Android),
    /// reminder notifications (iPhone, iPad and Android).</summary>
    public sealed class PlatformServices : MonoBehaviour
    {
        void Start()
        {
            Reminders.Clear();
            AppleAccount.Start();
            GoogleSignIn.Start();
        }

        void Update() { AppleAccount.Update(); }

        void OnApplicationPause(bool paused)
        {
            if (paused) Reminders.Schedule();
            else { Reminders.Clear(); PlayCloud.Resume(); }
        }

        void OnApplicationQuit() { Reminders.Schedule(); }
    }
}
