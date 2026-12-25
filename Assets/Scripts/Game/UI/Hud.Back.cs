using UnityEngine;

namespace LastTide.Game
{
    /// <summary>
    /// Android's back button (and gesture; Escape on a keyboard): closes what's on top, one thing per press, the way its
    /// own close button would: a question (its NO / NOT NOW), the name box, a reward or trip card, then the open panel,
    /// build mode, the map's island card and the map itself. Story scenes, movies, the loading screen and the tutorial's
    /// held steps have their own buttons and stay. Nothing open: nothing happens. Only in Android builds (and the Editor
    /// with the Android target), so the iPhone game is unchanged.
    /// </summary>
    public sealed partial class Hud
    {
        void UpdateBack()
        {
#if UNITY_ANDROID
            if (Input.GetKeyDown(KeyCode.Escape) && !Back()) AskRowAway();
#endif
        }

        /// <summary>Closes the topmost card, panel or mode (see the class summary). True if something closed.</summary>
        public bool Back()
        {
            if (LoadingScreen.Active || Cinema.Playing || StoryPlaying || _passOut > 0 || TutorialHolding) return false;
            if (_confirm != null && _confirmBackCancels) { DismissConfirm(); return Closed(); }
            if (_confirm != null)
            {
                // NO / NOT NOW / KEEP IT; an information box (one OK button) just goes away.
                var no = _confirm.Find("Box/No");
                var b = no != null ? no.GetComponent<UnityEngine.UI.Button>() : null;
                if (b != null) b.onClick.Invoke();
                else DismissConfirm();
                return Closed();
            }
            if (_nameDlg != null) { Destroy(_nameDlg.gameObject); _nameDlg = null; return Closed(); }
            if (_rewardCard != null && _rewardCard.gameObject.activeSelf) { CloseRewards(); return Closed(); }
            if (_plan != null) { ClosePlan(); return true; }
            if (_trip != null) { CloseTrip(); return true; }
            if (_helpOpen) { _helpOpen = false; _dirty = true; return Closed(); }
            if (_shopOpen) { _shopOpen = false; _dirty = true; return Closed(); }
            if (_offersOpen) { _offersOpen = false; _dirty = true; return Closed(); }
            if (_radioOpen) { _radioOpen = false; _dirty = true; return Closed(); }
            if (_pathOpen) { _pathOpen = false; _dirty = true; return Closed(); }
            if (_journalOpen) { _journalOpen = false; _dirty = true; return Closed(); }
            if (_seasonOpen) { CloseSeason(); return Closed(); }
            if (_bpOpen) { _bpOpen = false; _dirty = true; return Closed(); }
            if (InvOpen) { CloseAll(); return Closed(); }
            if (_building) { ExitBuild(); return Closed(); }
            if (MapOpen)
            {
                if (_selected != null) Select(null);
                else CloseMap();
                return true;
            }
            return false;
        }

        bool Closed() { Sfx.Play("click"); return true; }

        /// <summary>Back on the open island: leaving is asked, never assumed. LEAVE saves and puts the game behind the
        /// home screen; a second back answers NOT NOW.</summary>
        RectTransform _leavePrompt;   // the world holds still while this question is up (Blocking)

        void AskRowAway()
        {
            if (LoadingScreen.Active || Cinema.Playing || StoryPlaying || _passOut > 0 || TutorialHolding) return;
            Confirm("LEAVE THE ISLAND?", "Your camp, your crafting and everything you carry are saved. The tide will wait.", "LEAVE", () =>
            {
                GameRoot.Instance.Save();
#if UNITY_ANDROID && !UNITY_EDITOR
                try
                {
                    using (var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                    using (var activity = player.GetStatic<AndroidJavaObject>("currentActivity"))
                        if (activity.Call<bool>("moveTaskToBack", true)) return;
                }
                catch (System.Exception e) { Debug.LogWarning("row away: " + e.Message); }
#endif
                Application.Quit();
            });
            _leavePrompt = _confirm;
        }
    }
}
