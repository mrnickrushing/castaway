using System.Collections.Generic;
using UnityEngine;

namespace LastTide.Game
{
    /// <summary>
    /// The follow camera: high over the castaway's shoulder looking north, easing after them. Pinch (or the mouse wheel)
    /// zooms from the wide view down to a close one, the camera tilting toward the horizon as it comes in.
    /// </summary>
    public sealed class CameraRig : MonoBehaviour
    {
        public static CameraRig Instance { get; private set; }
        public Camera Cam { get; private set; }
        Transform _target;
        Vector3 _focus;
        /// <summary>The usual view: 11 m on a phone, 13 on a tablet (from 14 up the castaway is a speck on a phone).</summary>
        public static float DefaultDistance { get { return UIKit.Phone ? 11f : 13f; } }
        public float Distance = DefaultDistance;
        /// <summary>Looking down at the usual distance and further out; flatter close in, nearly over the shoulder.</summary>
        public float Pitch { get { return Mathf.Lerp(CloseUpPitch, 50f, Mathf.InverseLerp(MinDist, 18f, Distance)); } }
        /// <summary>When set, the camera looks here instead of at the castaway (build mode follows the ghost).</summary>
        public Vector3? Focus;
        const float MinDist = 6f, MaxDist = 32f, CloseUpPitch = 30f;
        readonly SeeThrough _seeThrough = new SeeThrough();

        public static CameraRig Create(Transform target)
        {
            var go = new GameObject("Camera");
            var rig = go.AddComponent<CameraRig>();
            Instance = rig;
            rig._target = target;
            rig.Cam = go.AddComponent<Camera>();
            rig.Cam.fieldOfView = 38;
            rig.Cam.nearClipPlane = 0.5f;
            rig.Cam.farClipPlane = 900;
            rig.Cam.clearFlags = CameraClearFlags.Skybox; // only seen on the opening view and close in on a ridge
            RenderSettings.skybox = Materials.Sky;
            rig.Cam.backgroundColor = new Color(0.62f, 0.8f, 0.86f);
            go.tag = "MainCamera";
            var restart = GameObject.Find("Restart"); // a game started over: its stand-in listener goes as this one comes
            if (restart != null && restart.GetComponent<AudioListener>() != null) DestroyImmediate(restart.GetComponent<AudioListener>());
            go.AddComponent<AudioListener>();
#if LASTTIDE_URP
            var data = go.AddComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>();
            data.renderPostProcessing = true;
            data.antialiasing = UnityEngine.Rendering.Universal.AntialiasingMode.SubpixelMorphologicalAntiAliasing;
#endif
            rig._focus = target.position;
            rig.Snap();
            return rig;
        }

        float _shake, _panRate = 5f;
        Coroutine _flyover;

        /// <summary>Landfall: open on <paramref name="at"/> (the island's landmark), a little wider, then ease down to the
        /// castaway at the raft once the loading screen has gone. Moving the stick cuts it short.</summary>
        public void Flyover(Vector3 at)
        {
            if (_flyover != null) StopCoroutine(_flyover);
            _flyover = StartCoroutine(FlyoverRun(Island.Ground(at + new Vector3(0, 0, 4f))));   // aimed a little past it: towers lean up the screen
        }

        System.Collections.IEnumerator FlyoverRun(Vector3 at)
        {
            float was = Distance;
            Focus = at; _focus = at; Distance = Mathf.Max(was, 27f); Snap();
            while (LoadingScreen.Active) { _focus = at; Snap(); yield return null; }
            for (float t = 0; t < 2f; t += Time.unscaledDeltaTime)
            {
                if (Player.Instance != null && Player.Instance.Velocity.sqrMagnitude > 0.5f) break;
                yield return null;
            }
            Focus = null; _panRate = 1.4f;
            for (float t = 0; t < 2.4f; t += Time.unscaledDeltaTime)
            {
                Distance = Mathf.Lerp(Distance, was, 1 - Mathf.Exp(-Time.unscaledDeltaTime * 1.6f));
                yield return null;
            }
            Distance = was; _panRate = 5f; _flyover = null;
        }

        /// <summary>A new game opens on the wreck, the beach and the hills seen from the water, then glides in to the castaway.
        /// The usual camera only ever looks inland, so without this the sea never shows. Moving the stick hurries it.</summary>
        public void Opening() { if (!Opened) StartCoroutine(OpeningRun()); }
        public bool Opened { get; private set; }
        public bool Opening_ { get { return _open > 0; } }
        float _open; // 1 on the opening view .. 0 on the castaway

        System.Collections.IEnumerator OpeningRun()
        {
            Opened = true;
            _open = 1;
            for (float t = 0; t < 2.6f; t += Time.unscaledDeltaTime) { _drift = t; if (Hurry()) break; yield return null; }
            float from = _drift;
            for (float t = 0; t < 1; t += Time.unscaledDeltaTime / (Hurry() ? 0.7f : 2.6f)) { _drift = from + t; _open = 1 - Mathf.SmoothStep(0, 1, t); yield return null; }
            _open = 0;
        }

        float _drift;
        static bool Hurry() { return Player.Instance != null && Player.Instance.Velocity.sqrMagnitude > 0.5f; }

        void Open()
        {
            if (_open <= 0) return;
            var at = Island.Wreck + new Vector3(-30f + _drift * 1.2f, 9f, -30f + _drift * 0.8f);
            var look = Quaternion.LookRotation(Island.Wreck + new Vector3(-9f, 7f, 14f) - at);
            transform.position = Vector3.Lerp(transform.position, at, _open);
            transform.rotation = Quaternion.Slerp(transform.rotation, look, _open);
        }

        /// <summary>A jolt that dies away in about a third of a second (the castaway taking a blow). Bigger calls win.</summary>
        public static void Shake(float amount) { if (Instance != null) Instance._shake = Mathf.Max(Instance._shake, amount); }

        float _pitchNow = 52f, _fightW;
        Vector3 _fightOff;
        const float FightPitch = 46f;

        Vector3 Behind(float pitch) { return _focus + Vector3.up * 1.2f - Quaternion.Euler(pitch, 0, 0) * Vector3.forward * Distance; }

        /// <summary>Is the line from the castaway's chest to the camera above the ground all the way (a crest between
        /// them would hide the castaway even with the camera itself in the clear)?</summary>
        bool Clear(float pitch)
        {
            var from = _focus + Vector3.up * 1.2f;
            var to = Behind(pitch);
            for (int i = 1; i <= 5; i++)
            {
                float t = i / 5f;
                var q = Vector3.Lerp(from, to, t);
                if (q.y < Island.Height(q.x, q.z) + (i == 5 ? 1.2f : 0.4f)) return false;
            }
            return true;
        }

        void Snap()
        {
            // Close in, the camera sits low behind the castaway. Where a hill or a crest rises behind them it swings up over
            // it (same distance, still looking at them) rather than into it: quickly up, slowly back down.
            float want = Mathf.Lerp(Pitch, Mathf.Max(Pitch, FightPitch), _fightW);
            if (GameRoot.Instance != null && !GameRoot.Instance.OnMap)
                for (; want < 80f; want += 3f) if (Clear(want)) break;
            _pitchNow = Mathf.Lerp(_pitchNow, want, 1 - Mathf.Exp(-Time.unscaledDeltaTime * (want > _pitchNow ? 12f : 3f)));
            if (Time.unscaledDeltaTime <= 0 || Mathf.Abs(_pitchNow - want) > 40f) _pitchNow = want;   // first frame, or a jump (landing)
            transform.rotation = Quaternion.Euler(_pitchNow, 0, 0);
            var p = Behind(_pitchNow);
            if (GameRoot.Instance != null && !GameRoot.Instance.OnMap) p.y = Mathf.Max(p.y, Island.Height(p.x, p.z) + 0.6f);  // never under ground mid-swing
            transform.position = p;
            if (_shake > 0.001f)
            {
                float t = Time.unscaledTime * 60f;
                transform.position += (transform.right * (Mathf.PerlinNoise(t, 0.37f) - 0.5f) + transform.up * (Mathf.PerlinNoise(0.71f, t) - 0.5f)) * _shake * 2f;
                _shake = Mathf.MoveTowards(_shake, 0, Time.unscaledDeltaTime * 1.2f);
            }
        }

        // Fingers that came down on the open view (not on a button or panel), and when.
        readonly Dictionary<int, float> _free = new Dictionary<int, float>();
        readonly List<Touch> _pair = new List<Touch>(2);

        bool Blocked { get { return (GameRoot.Instance != null && GameRoot.Instance.OnMap) || (Hud.Instance != null && Hud.Instance.Blocking); } }

        /// <summary>
        /// Two fingers on the open view zoom. A finger on a button never counts, so walking with the stick while tapping
        /// attack doesn't drift the camera; two fingers landing together pinch even if the first one took the stick.
        /// </summary>
        void Pinch()
        {
            _pair.Clear();
            for (int i = 0; i < Input.touchCount; i++)
            {
                var t = Input.GetTouch(i);
                if (t.phase == TouchPhase.Began && !Hud.OverUI(t.fingerId)) _free[t.fingerId] = Time.unscaledTime;
                if (t.phase == TouchPhase.Ended || t.phase == TouchPhase.Canceled) { _free.Remove(t.fingerId); continue; }
                if (_free.ContainsKey(t.fingerId)) _pair.Add(t);
            }
            if (_pair.Count != 2 || Blocked) return;
            var a = _pair[0]; var b = _pair[1];
            int stick = Hud.Instance != null ? Hud.Instance.StickFinger : -2;
            if (a.fingerId == stick || b.fingerId == stick)
            {
                if (Mathf.Abs(_free[a.fingerId] - _free[b.fingerId]) > 0.25f) return;   // walking, and a second finger elsewhere
                Hud.Instance.ReleaseStick();                                              // both came down together: a pinch
            }
            float now = Vector2.Distance(a.position, b.position), before = Vector2.Distance(a.position - a.deltaPosition, b.position - b.deltaPosition);
            Distance = Mathf.Clamp(Distance * (before / Mathf.Max(1, now)), MinDist, MaxDist);
        }

        void LateUpdate()
        {
            if (_target == null) return;
            // Lead the castaway a little in the direction they're walking.
            var lead = Player.Instance != null ? Player.Instance.Velocity * 0.25f : Vector3.zero;
            // Zoomed in with a foe close, the castaway would stand right between the camera and it: aim between the two
            // and look down a little more, so the foe and its wind-up show over the castaway's shoulder.
            Enemy foe = null;
            if (Focus == null && Distance < 13f && Player.Instance != null)
                foe = Player.Instance.Locked ?? Enemy.Nearest(_target.position, 7f);
            _fightW = Mathf.MoveTowards(_fightW, foe != null ? 1f : 0f, Time.deltaTime * 2.5f);
            if (foe != null) { var off = foe.transform.position - _target.position; off.y = 0; _fightOff = off; }
            var goal = Focus ?? (_target.position + lead + _fightOff * 0.4f * _fightW);
            _focus = Vector3.Lerp(_focus, goal, 1 - Mathf.Exp(-Time.deltaTime * _panRate));
            Pinch();
            if (!Hud.OverUI(-1) && !Blocked) Distance = Mathf.Clamp(Distance - Input.mouseScrollDelta.y, MinDist, MaxDist);
            Snap();
            Open();
            // Trees and roofs between the camera and the castaway (or the build ghost) step aside.
            if ((GameRoot.Instance != null && GameRoot.Instance.OnMap) || _flyover != null || _open > 0) _seeThrough.ShowAll();   // the landmark is the point of a flyover
            else
            {
                var p = Player.Instance;
                var fought = Focus == null && p != null ? (p.Locked ?? Enemy.Nearest(_target.position, 7f)) : null;
                _seeThrough.Tick(Cam, Focus ?? _target.position, fought != null ? fought.transform.position : (Vector3?)null,
                    Focus == null && p != null && p.Current != null ? p.Current.Pos : (Vector3?)null);
            }
        }
    }
}
