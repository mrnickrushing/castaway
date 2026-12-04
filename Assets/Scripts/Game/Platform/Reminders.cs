using System;
using LastTide.Core;
using UnityEngine;
#if UNITY_IOS
using Unity.Notifications.iOS;
#endif
#if UNITY_ANDROID
using Unity.Notifications.Android;
#endif

namespace LastTide.Game
{
    /// <summary>
    /// Local reminder notifications (<see cref="Session.ReminderPlan"/>), scheduled when the game goes to the
    /// background and cleared when it comes back. iOS (and Android 13+, POST_NOTIFICATIONS) is asked for permission the
    /// first time the castaway sets off on a voyage, when a "Land ho!" makes sense, not at launch.
    /// </summary>
    public static class Reminders
    {
        const string AskedKey = "notif.asked";

        public static void AskOnce()
        {
#if (UNITY_IOS || UNITY_ANDROID) && !UNITY_EDITOR
            if (PlayerPrefs.GetInt(AskedKey, 0) == 1) return;
            PlayerPrefs.SetInt(AskedKey, 1);
            PlayerPrefs.Save();
            GameRoot.Instance.StartCoroutine(Ask());
#endif
        }

#if UNITY_ANDROID && !UNITY_EDITOR
        const string Channel = "reminders";
        static bool _channel;

        /// <summary>The one notification channel (Android 8+ lists it in the app's notification settings).</summary>
        static void EnsureChannel()
        {
            if (_channel) return;
            _channel = true;
            AndroidNotificationCenter.RegisterNotificationChannel(new AndroidNotificationChannel(Channel, "Island reminders",
                "Your raft has landed, your energy is full.", Importance.Default));
        }

        static System.Collections.IEnumerator Ask()
        {
            EnsureChannel();
            var req = new PermissionRequest(); // Android 13+ shows the system prompt; older versions are allowed already
            while (req.Status == PermissionStatus.RequestPending) yield return null;
        }
#endif

#if UNITY_IOS && !UNITY_EDITOR
        static System.Collections.IEnumerator Ask()
        {
            using (var req = new AuthorizationRequest(AuthorizationOption.Alert | AuthorizationOption.Badge | AuthorizationOption.Sound, false))
                while (!req.IsFinished) yield return null;
        }
#endif

        /// <summary>Clears pending and delivered reminders and the badge (launch and resume).</summary>
        public static void Clear()
        {
#if UNITY_IOS && !UNITY_EDITOR
            iOSNotificationCenter.RemoveAllScheduledNotifications();
            iOSNotificationCenter.RemoveAllDeliveredNotifications();
            iOSNotificationCenter.ApplicationBadge = 0;
#elif UNITY_ANDROID && !UNITY_EDITOR
            AndroidNotificationCenter.CancelAllNotifications(); // scheduled and shown
#endif
        }

        /// <summary>Schedules the plan (going to the background).</summary>
        public static void Schedule()
        {
#if UNITY_IOS && !UNITY_EDITOR
            Clear();
            if (G.Session == null) return;
            if (iOSNotificationCenter.GetNotificationSettings().AuthorizationStatus != AuthorizationStatus.Authorized) return;
            int i = 0;
            foreach (var r in G.Session.ReminderPlan())
            {
                iOSNotificationCenter.ScheduleNotification(new iOSNotification
                {
                    Identifier = "lasttide." + (i++),
                    Title = r.Title,
                    Body = r.Body,
                    ShowInForeground = false,
                    ForegroundPresentationOption = PresentationOption.Alert | PresentationOption.Sound,
                    Trigger = new iOSNotificationTimeIntervalTrigger { TimeInterval = TimeSpan.FromSeconds(Math.Max(1, r.In)), Repeats = false },
                });
            }
#elif UNITY_ANDROID && !UNITY_EDITOR
            Clear();
            if (G.Session == null) return;
            if (AndroidNotificationCenter.UserPermissionToPost != PermissionStatus.Allowed) return;
            EnsureChannel();
            foreach (var r in G.Session.ReminderPlan())
            {
                AndroidNotificationCenter.SendNotification(new AndroidNotification
                {
                    Title = r.Title,
                    Text = r.Body,
                    SmallIcon = "icon_0", // the white palm-island silhouette (Project Settings > Mobile Notifications)
                    FireTime = DateTime.Now.AddSeconds(Math.Max(1, r.In)),
                }, Channel);
            }
#endif
        }
    }
}
