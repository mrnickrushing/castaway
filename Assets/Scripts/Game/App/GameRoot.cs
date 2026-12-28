using System.Collections;
using System.Collections.Generic;
using System;
using System.IO;
using LastTide.Core;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Rendering;
#if LASTTIDE_URP
using UnityEngine.Rendering.Universal;
#endif

namespace LastTide.Game
{
    /// <summary>Global access to the running game.</summary>
    public static class G
    {
        public static Session Session;
    }

    /// <summary>JSON save in the app's data folder, written through a temp file with the previous save kept as .bak.</summary>
    public static class SaveSystem
    {
        public static string Folder;
        static string Main { get { return Path.Combine(Folder ?? Application.persistentDataPath, "lasttide_save.json"); } }

        public static GameState Load()
        {
            foreach (var path in new[] { Main, Main + ".tmp", Main + ".bak" })
            {
                try
                {
                    if (!File.Exists(path)) continue;
                    var s = JsonUtility.FromJson<GameState>(File.ReadAllText(path));
                    if (s != null && s.backpack != null && s.backpack.Count > 0) return s;
                }
                catch (Exception e) { Debug.LogWarning("Save load failed for " + path + ": " + e.Message); }
            }
            return null;
        }

        public static bool Save(GameState s)
        {
            string tmp = Main + ".tmp";
            try
            {
                s.savedAt = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() / 1000.0; // the iCloud copy compares these
                File.WriteAllText(tmp, JsonUtility.ToJson(s));
                var check = JsonUtility.FromJson<GameState>(File.ReadAllText(tmp));
                if (check == null || check.backpack == null || check.backpack.Count != s.backpack.Count) throw new IOException("save did not read back");
                if (File.Exists(Main)) File.Copy(Main, Main + ".bak", true);
                if (File.Exists(Main)) File.Delete(Main);
                File.Move(tmp, Main);
                return true;
            }
            catch (Exception e)
            {
                Debug.LogWarning("Save failed: " + e.Message);
                try { if (File.Exists(tmp)) File.Delete(tmp); } catch (Exception) { }
                return false;
            }
        }

        public static void Delete()
        {
            foreach (var p in new[] { Main, Main + ".bak", Main + ".tmp" })
                if (File.Exists(p)) File.Delete(p);
        }
    }

    /// <summary>
    /// Builds the whole game at runtime in an empty scene: light, camera, the island and everything on it, the
    /// castaway, the boars and the HUD. Ticks the survival rules and autosaves.
    /// </summary>
    public sealed class GameRoot : MonoBehaviour
    {
        public static GameRoot Instance { get; private set; }
        float _autosave;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (Instance != null) return;
            new GameObject("Last Tide").AddComponent<GameRoot>();
        }

        void Awake()
        {
            Instance = this;
            // Real time, whatever the project settings carry (the editor play bot runs the game at 3x).
            Time.timeScale = 1f;
            gameObject.AddComponent<Telemetry>();   // anonymous play statistics (off in the Editor)
            gameObject.AddComponent<FrameBudget>(); // 60 fps (30 in battery saver), and the 3D view's resolution on a device
            // LOD switch points are tuned for a bias of 1 (ModelRegistry.AddFarLod): trees near the castaway stay full detail.
            QualitySettings.lodBias = 1f;
            QualitySettings.vSyncCount = 0;
            Input.multiTouchEnabled = true;
            Screen.sleepTimeout = SleepTimeout.NeverSleep;
            foreach (var cam in FindObjectsByType<Camera>(FindObjectsSortMode.None)) Destroy(cam.gameObject);
            foreach (var l in FindObjectsByType<Light>(FindObjectsSortMode.None)) Destroy(l.gameObject);

            PlayCloud.Begin();   // Android: Google Play Games sign-in and the saved game (read while the island loads)
            var state = SaveSystem.Load();
            // The island in iCloud: a new phone (nothing saved here) continues from it at once; a newer one from
            // another device is offered once the island is up (see CloudRules).
            var meta = CloudSave.Meta();
            bool startOver = CloudSave.TakeStartOver();   // START OVER: a new island, not the iCloud one again
            var step = startOver ? CloudStep.Upload : CloudRules.Decide(state != null, meta, CloudSave.Me, CloudSave.Seen, false, CloudSave.SeenSeq, CloudSave.KnownCopies);
            if (step != CloudStep.Upload)
            {
                var cloud = CloudSave.Fetch();
                if (cloud != null && step == CloudStep.Adopt) { state = cloud; CloudSave.MarkSeen(meta); Telemetry.Record("Cloud.adopted", ("Cloud.level", cloud.level.ToString(System.Globalization.CultureInfo.InvariantCulture))); Debug.Log("[LastTide] continued from the iCloud save"); }
                else if (cloud != null) _offer = new KeyValuePair<CloudMeta, GameState>(meta, cloud);
            }
            // Android reads its cloud copy (Google Play Games) after launch, and iCloud's first sync on a new or reinstalled
            // iPhone can land after the game has started: a new island begun before the cloud copy has been seen must not
            // overwrite it (CloudSave.Fresh; the player is asked when it turns up).
            if (state == null) { state = GameState.New(); if (!startOver && (PlayCloud.Supported || CloudSave.Available)) CloudSave.Fresh = true; }
            Session.UtcOffsetSeconds = (int)System.TimeZoneInfo.Local.GetUtcOffset(System.DateTime.Now).TotalSeconds;
            G.Session = new Session(state);
            G.Session.PetChanged += OnPetChanged;
            G.Session.UpdateEnergy();
            if (startOver && SaveSystem.Save(state)) CloudSave.Push(state, true);

            _loading = LoadingScreen.Show("Washing ashore...");
        }

        LoadingScreen _loading;
        bool _ready;

        /// <summary>Builds the island a step at a time behind the loading screen, so its bar moves.</summary>
        IEnumerator Start()
        {
            var state = G.Session.State;
            yield return null; // let the loading screen draw first
            Lighting();
            _loading.SetProgress(0.15f, "Raising the island...");
            yield return null;
            BuildWorld();
            _loading.SetProgress(0.7f, "Lighting the campfire...");
            yield return null;
            var player = Player.Create(transform);
            if (!state.placed)
            {
                state.placed = true;
                player.Place(Island.Start, 20);
            }
            else player.Place(new Vector3(state.px, 0, state.pz), state.facing);
            CameraRig.Create(player.transform);
            // Saved standing in the raft's ring (the map was open when the app closed): start just up the beach.
            if (state.travel == null) Guard("raft", StepOffRaft);
            // Each step is guarded: one that throws on a device (a shader missing from the build, say) is logged and
            // the rest still run, so the loading screen always gets out of the way instead of hanging here.
            Guard("pet", () => { if (G.Session.HasPet) SpawnPet(player.transform.position - player.transform.forward * 2); });
            Guard("input", () =>
            {
                if (FindFirstObjectByType<EventSystem>() == null)
                    new GameObject("EventSystem", typeof(EventSystem), typeof(StandaloneInputModule));
                // Ten pixels are half a millimetre on a phone: taps in the scrolling lists counted as drags and did nothing.
                if (EventSystem.current != null) EventSystem.current.pixelDragThreshold = Mathf.Max(10, (int)(Screen.dpi * 0.08f));
            });
            Guard("map", () => MapView.Create());
            Guard("hud", () => Hud.Create());
            Guard("arrow", () => GuideArrow.Create(transform));
            Guard("sound", () => { Sfx.Init(transform); Sfx.Muted = state.muted; });
            Guard("store", Store.Reconcile);
            if (state.sceneStep == 0) state.sceneStep = state.quest + 1;   // before the guide moves on: scenes from here are owed
            Guard("quests", G.Session.CheckQuests);
            // Closed the app mid-journey: open on the map to finish it.
            Guard("journey", () => { if (state.travel != null && Hud.Instance != null) Hud.Instance.OpenMap(); });
            Guard("platform", () => gameObject.AddComponent<PlatformServices>());
            CloudSave.NewerElsewhere += OfferCloud;
            _ready = true;
            yield return _loading.Finish();
            if (_offer.Value != null) OfferCloud(_offer.Key, _offer.Value);
            else CloudSave.Recheck();   // Android: the saved game may have been read while the island was loading
        }

        KeyValuePair<CloudMeta, GameState> _offer;
        bool _offering;

        /// <summary>Asks whether to switch to a newer island from iCloud (saved on another device). On Android the
        /// copy is in Google Play Games and may also be this phone's own from before a reinstall.</summary>
        void OfferCloud(CloudMeta meta) { var cloud = CloudSave.Fetch(); if (cloud != null) OfferCloud(meta, cloud); }

        void OfferCloud(CloudMeta meta, GameState cloud)
        {
            if (_offering || Hud.Instance == null) return;
            _offering = true;
            Telemetry.Record("Cloud.offered", ("Cloud.level", cloud.level.ToString(System.Globalization.CultureInfo.InvariantCulture)));
            var when = DateTimeOffset.FromUnixTimeMilliseconds((long)(meta.SavedAt * 1000)).ToLocalTime();
            bool play = PlayCloud.Supported, fresh = CloudSave.Fresh;
            int here = G.Session.State.level;
            Hud.Instance.Confirm(play || fresh ? "Saved island found" : "Newer save in iCloud",
                (play ? "Your Google Play Games account has an island saved at level " : fresh ? "Your iCloud has an island saved at level " : "Another device saved your island at level ")
                + cloud.level + " on " + when.ToString("MMM d, h:mm tt") + ". Continue from it? This device's island (level " + here + ") will be replaced.",
                play ? "USE SAVED ISLAND" : "USE ICLOUD SAVE", () =>
                {
                    Telemetry.Record("Cloud.choice", ("Cloud.kept", "cloud"));
                    // What was paid for on this device comes along; and only once that island is on the disk is this one let go.
                    var taken = new Session(cloud);
                    taken.CarryPurchases(G.Session.State, false);
                    if (!SaveSystem.Save(cloud)) { _offering = false; Hud.Instance.Toast("Couldn't save it just now. Free some space on your phone and try again"); return; }
                    CloudSave.MarkSeen(meta);
                    Restart();
                },
                // Keeping this island throws the saved one away for good: ask again when that one is further along.
                () =>
                {
                    if (cloud.level > here || CloudSave.Fresh) ConfirmReplace(meta, cloud, here);
                    else KeepThisIsland(meta, cloud);
                }, "KEEP THIS ONE",
                // Closed some other way (Back, or another question on top): nothing is decided, it is asked again later.
                () => _offering = false, true);
        }

        void ConfirmReplace(CloudMeta meta, GameState cloud, int here)
        {
            Hud.Instance.Confirm("Replace the saved island?",
                "The island saved in " + CloudSave.Name + " is level " + cloud.level + ". Keeping this one (level " + here + ") erases it for good.",
                "REPLACE IT", () => KeepThisIsland(meta, cloud),
                () => { _offering = false; OfferCloud(meta, cloud); }, "GO BACK",
                () => _offering = false, true);
        }

        void KeepThisIsland(CloudMeta meta, GameState cloud)
        {
            G.Session.CarryPurchases(cloud, false);   // what was paid for on the other device isn't thrown away with its island
            Telemetry.Record("Cloud.choice", ("Cloud.kept", "local"));
            CloudSave.MarkSeen(meta);
            _offering = false;
            Save();
            CloudSave.Push(G.Session.State, true);
        }

        void OnDestroy() { CloudSave.NewerElsewhere -= OfferCloud; }

        /// <summary>Runs one start-up step, logging (not rethrowing) what it throws.</summary>
        static void Guard(string step, System.Action act)
        {
            try { act(); }
            catch (System.Exception e) { Debug.LogError("[Start] " + step + " failed: " + e); }
        }

        Transform _world;

        /// <summary>Builds the island the castaway is on (home or a location), replacing the one before.</summary>
        void BuildWorld()
        {
            if (_world != null) { _world.gameObject.SetActive(false); Destroy(_world.gameObject); }
            Spot.All.Clear();
            Enemy.All.Clear();
            Obstacles.Clear();
            Island.Configure(G.Session.Here);
            _world = new GameObject("World " + G.Session.Here.Id).transform;
            Island.BuildTerrain(_world);
            Island.BuildSea(_world);
            // Each island's grass has its own tone: ground and blades alike.
            Shader.SetGlobalVector("_GrassHue", (Vector4)Island.GrassHue);
            WorldBuilder.Populate(_world);
        }

        public void SpawnPet(Vector3 at)
        {
            var want = G.Session.ActivePet;
            if (Pet.Instance != null)
            {
                if (want != null && Pet.Instance.Model == want.Model) return;
                at = Pet.Instance.transform.position;
                Destroy(Pet.Instance.gameObject);
            }
            if (want == null) return;
            Pet.Create(transform, want.Model).Place(at);
        }

        /// <summary>A new companion (season reward, or picked in settings): swap the one at heel.</summary>
        void OnPetChanged()
        {
            if (OnMap || Player.Instance == null) return;
            var p = Player.Instance.transform;
            SpawnPet(p.position - p.forward * 2);
        }

        /// <summary>True while the map is up (the island is hidden and survival pauses).</summary>
        public bool OnMap { get; private set; }

        public void ShowMap(bool on)
        {
            OnMap = on;
            if (on && G.Session.AtHome) { G.Session.State.homeX = Player.Instance.transform.position.x; G.Session.State.homeZ = Player.Instance.transform.position.z; }
            if (_world != null) _world.gameObject.SetActive(!on);
            Player.Instance.gameObject.SetActive(!on);
            if (Pet.Instance != null) Pet.Instance.gameObject.SetActive(!on);
            CameraRig.Instance.gameObject.SetActive(!on);
            RenderSettings.fog = !on;
            if (on) MapView.Instance.Show(G.Session.State.travel != null ? LastTide.Core.World.Location(G.Session.State.travel.to) : G.Session.Here);
            else MapView.Instance.Hide();
            if (!on) { StepOffRaft(); OnPetChanged(); }   // a companion changed from the map
            Save();
        }

        /// <summary>
        /// Back from the map (or launched) standing in the raft's ring: step up the beach out of it, so the ring
        /// doesn't open the map again at once (it opens again when they walk back in).
        /// </summary>
        void StepOffRaft()
        {
            var p = Player.Instance;
            if (p == null) return;
            var raft = ExitSpot.Around(p.transform.position);
            if (raft == null) return;
            var to = raft.Ashore();
            var d = to - raft.Pos;
            p.Place(to, Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg);
            G.Session.State.px = to.x; G.Session.State.pz = to.z;
            if (Pet.Instance != null) Pet.Instance.Place(to + new Vector3(1.5f, 0, -1.5f));
        }

        /// <summary>Steps ashore at the end of a journey: builds that island and puts the castaway on its landing.</summary>
        public void EnterArrived()
        {
            if (G.Session.State.travel == null || _arriving) return;
            StartCoroutine(Arriving());
        }

        bool _arriving;

        IEnumerator Arriving()
        {
            _arriving = true;
            var ls = LoadingScreen.Show("Making landfall...", 1.8f);
            yield return null;
            // Guarded like the start-up: an error in one step mustn't leave the player on the loading screen for good.
            LocationDef to = null;
            Guard("arrive", () => to = G.Session.Arrive());
            if (to == null && G.Session.State.travel == null) to = G.Session.Here;
            if (to == null) { _arriving = false; yield return ls.Finish(); yield break; }
            // Closed between here and the landing, the game opens on the new island's beach, not at the old one's coordinates.
            G.Session.State.placed = false;
            ls.SetProgress(0.3f, "Making landfall at " + to.Name + "...");
            yield return null;
            Guard("world", BuildWorld);
            Guard("map", () => ShowMap(false));
            var p = to.Home ? Island.Start + new Vector3(-9, 0, 0) : Island.Start;
            Player.Instance.Place(p, 0);
            G.Session.State.px = p.x; G.Session.State.pz = p.z; G.Session.State.placed = true;
            if (Pet.Instance != null) Pet.Instance.Place(p + new Vector3(1.5f, 0, -1.5f));
            if (to.Home) Hud.Instance.Toast(to.Name);
            else Guard("landfall", CameraRig.Instance.Landfall);   // its name stands over the arrival shot
            Save();
            // Destroying the old island leaves the meshes and materials it made at runtime (rings, stumps, terrain)
            // alive: once it is gone at the end of this frame, unload them behind the loading screen (~80 MB a lap
            // of the archipelago otherwise).
            yield return null;
            yield return Resources.UnloadUnusedAssets();
            _arriving = false;
            yield return ls.Finish(to.Name);
        }

        void Lighting()
        {
            var sun = new GameObject("Sun").AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.color = new Color(1f, 0.95f, 0.84f);
            sun.intensity = 1.6f;
            sun.shadows = LightShadows.Soft;
            sun.shadowStrength = 0.75f;
            sun.transform.rotation = Quaternion.Euler(52, -35, 0);
            sun.transform.SetParent(transform, false);
            RenderSettings.sun = sun;
            DayNight.Create(sun);
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.62f, 0.74f, 0.86f);
            RenderSettings.ambientEquatorColor = new Color(0.58f, 0.62f, 0.55f);
            RenderSettings.ambientGroundColor = new Color(0.36f, 0.32f, 0.26f);
            // Reflections of a real sky (Poly Haven HDRI) on the sea, wet rock, glass and metal.
            var sky = Resources.Load<Cubemap>("Sky/sky_day");
            if (sky != null)
            {
                RenderSettings.defaultReflectionMode = DefaultReflectionMode.Custom;
                RenderSettings.customReflectionTexture = sky;
                RenderSettings.reflectionIntensity = 0.85f;
            }
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = new Color(0.62f, 0.8f, 0.86f);
            RenderSettings.fogStartDistance = 60;
            RenderSettings.fogEndDistance = 220;
            Shader.SetGlobalFloat("_NightGlow", 0);
#if LASTTIDE_URP
            // A touch of filmic grading: tonemapping, a little bloom on the sea glints, warmer and richer colour.
            var vol = new GameObject("Grading").AddComponent<Volume>();
            vol.transform.SetParent(transform, false);
            vol.isGlobal = true;
            var profile = ScriptableObject.CreateInstance<VolumeProfile>();
            var tone = profile.Add<Tonemapping>(true);
            tone.mode.Override(TonemappingMode.ACES);
            var bloom = profile.Add<Bloom>(true);
            bloom.intensity.Override(0.45f);
            bloom.threshold.Override(1.0f);
            bloom.scatter.Override(0.65f);
            var color = profile.Add<ColorAdjustments>(true);
            color.saturation.Override(18f);
            color.contrast.Override(8f);
            color.postExposure.Override(0.45f);
            color.colorFilter.Override(new Color(1f, 0.98f, 0.95f));
            var wb = profile.Add<WhiteBalance>(true);
            wb.temperature.Override(2f);
            var lgg = profile.Add<LiftGammaGain>(true);
            lgg.lift.Override(new Vector4(0.98f, 1f, 1.03f, 0f));       // cooler shadows (no darkening: it would crush the night)
            lgg.gain.Override(new Vector4(1.02f, 1f, 0.98f, 0.02f));    // a little warmth in the highlights
            var vig = profile.Add<Vignette>(true);
            vig.intensity.Override(0.24f);
            vig.smoothness.Override(0.45f);
            vol.profile = profile;
#endif
        }

        void Update()
        {
            if (!_ready) return;
            float dt = Mathf.Min(Time.deltaTime, 0.1f);
            if ((!Hud.Instance || !Hud.Instance.Blocking) && !OnMap) G.Session.Tick(dt);
            else G.Session.UpdateEnergy();
            if (Player.Instance != null) Sfx.Ambience(Player.Instance.transform.position);   // here, not in Player: the map has sound settings too
            // No advert SDK in the first minutes of a new game, and its consent question (Europe) not in the middle of a fight.
            if (G.Session.Settled && Hud.Instance != null && (OnMap || Hud.Instance.Calm)) Ads.Start();
            Ads.Tick();
            _autosave -= Time.unscaledDeltaTime;
            if (_autosave <= 0) { _autosave = 15f; Save(); }
#if UNITY_EDITOR
            if (Input.GetKeyDown(KeyCode.F9)) { SaveSystem.Delete(); Debug.Log("[LastTide] save deleted"); }
#endif
        }

        public void Save() { if (SaveSystem.Save(G.Session.State)) CloudSave.Push(G.Session.State); }
        /// <summary>Saves and says whether it reached the disk (a purchase must not start on a save that didn't).</summary>
        public bool SaveSurely() { if (!SaveSystem.Save(G.Session.State)) return false; CloudSave.Push(G.Session.State); return true; }

        /// <summary>After passing out: wake at the shelter if there is one, else back on the beach.</summary>
        public void Respawn()
        {
            var shelter = G.Session.AtHome && G.Session.IsBuilt("shelter");
            var p = shelter ? WorldBuilder.SitePosition("shelter") + new Vector3(0, 0, -2.6f) : Island.Start;
            var bed = G.Session.AtHome ? G.Session.Bed : null;
            if (bed != null)
            {
                // Beside the bed, the nearest place with room to stand (between it and a wall he was wedged in for good); a bed
                // walled in on every side leaves the shelter or the beach.
                Quaternion r; Vector3 at; CampGrid.Pose(bed, out at, out r);
                bool found = false;
                foreach (float far in new[] { 1.15f, 2.4f, 3.2f, 4.5f })
                    for (int q = 0; q < 4 && !found; q++)
                    {
                        var side = at + Quaternion.Euler(0, q * 90, 0) * r * new Vector3(far, 0, 0);
                        var free = Obstacles.Resolve(side, 0.4f); free.y = side.y;
                        if (Island.CanStep(side.x, side.z) && (free - side).sqrMagnitude < 0.0004f) { p = side; found = true; }
                    }
            }
            Player.Instance.Place(p, 0);
            G.Session.State.px = p.x; G.Session.State.pz = p.z; G.Session.State.placed = true;
            Save();
            if (G.Session.LastFallLeftBag && G.Session.NewestBag != null)
                Hud.Instance.ConfirmOrWatch("Recover your backpack?", "Your backpack lies where you fell (the pockets stayed with you). Get it back right now for " + Session.RecoverBagCost + " doubloons, or walk back for it.", "RECOVER " + Session.RecoverBagCost,
                    () => { if (G.Session.RecoverBag()) Sfx.Play("coin"); }, AdReward.Bag, "WATCH TO RECOVER IT");
        }

        /// <summary>Starts again from a fresh save: tears the game down and boots it anew next frame.</summary>
        public void Restart()
        {
            _ready = false;   // this frame's autosave must not write the old island back over the new one
            var boot = new GameObject("Restart").AddComponent<Restarter>();
            boot.gameObject.AddComponent<AudioListener>(); // something to hear with until the new island has its camera
            if (Hud.Instance != null) Destroy(Hud.Instance.gameObject);
            if (MapView.Instance != null) Destroy(MapView.Instance.gameObject);
            if (CameraRig.Instance != null) Destroy(CameraRig.Instance.gameObject);
            if (_world != null) Destroy(_world.gameObject);
            Instance = null;
            Destroy(gameObject);
        }

        sealed class Restarter : MonoBehaviour
        {
            int _frames;
            bool _booted;
            void Update()
            {
                if (++_frames < 2) return;
                if (!_booted) { _booted = true; new GameObject("Last Tide").AddComponent<GameRoot>(); return; }
                if (CameraRig.Instance != null || _frames > 600) Destroy(gameObject); // its listener hands over to the new camera's
            }
        }

        void OnApplicationPause(bool paused)
        {
            if (paused) Shorewatch.Post(G.Session);     // the home-screen widget's news; before the save, since reading the trading post can turn its stock over
            if (paused && G.Session != null && SaveSystem.Save(G.Session.State)) CloudSave.Push(G.Session.State, true);
            // Back after a while: the clocks may have gone forward or back, or the phone crossed a time zone.
            if (!paused) { System.TimeZoneInfo.ClearCachedData(); Session.UtcOffsetSeconds = (int)System.TimeZoneInfo.Local.GetUtcOffset(System.DateTime.Now).TotalSeconds; }
        }
        void OnApplicationQuit() { if (G.Session != null && SaveSystem.Save(G.Session.State)) CloudSave.Push(G.Session.State, true); }
    }
}
