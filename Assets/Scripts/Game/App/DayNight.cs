using UnityEngine;

namespace LastTide.Game
{
    /// <summary>
    /// Light through the day: warm morning, bright noon, a long golden hour, then a deep blue moonlit night where fires,
    /// torches and the furnace glow; dawn breaks pink. Drives the sun (the moon at night), ambient light, fog, the
    /// clear colour and the world shader's night glow from <see cref="LastTide.Core.Session.DayPhase"/>. Each island
    /// has its own day grade and haze (<see cref="Looks"/>), so no two landings look alike.
    /// </summary>
    public sealed class DayNight : MonoBehaviour
    {
        public static DayNight Instance { get; private set; }
        float _gloom;       // 0 fair, 0.5 rain, 1 storm
        Light _sun, _halo;
        public float Night { get; private set; }   // 0 day .. 1 full night

        static readonly Color SunDay = new Color(1f, 0.95f, 0.84f), SunGold = new Color(1f, 0.64f, 0.34f), SunDawn = new Color(1f, 0.72f, 0.66f), Moon = new Color(0.55f, 0.65f, 1f);
        internal static readonly Color SkyDay = new Color(0.72f, 0.86f, 1.02f), SkyNight = new Color(0.2f, 0.28f, 0.55f);
        internal static readonly Color EqDay = new Color(0.7f, 0.74f, 0.64f), EqNight = new Color(0.12f, 0.17f, 0.34f);
        internal static readonly Color GroundDay = new Color(0.54f, 0.48f, 0.38f), GroundNight = new Color(0.04f, 0.05f, 0.1f);
        static readonly Color SkyTopDay = new Color(0.07f, 0.3f, 0.72f), SkyTopDusk = new Color(0.2f, 0.2f, 0.42f), SkyTopNight = new Color(0.006f, 0.012f, 0.04f);
        static readonly Color FogDay = new Color(0.62f, 0.8f, 0.86f), FogDusk = new Color(0.86f, 0.6f, 0.5f), FogNight = new Color(0.05f, 0.08f, 0.16f);

        UnityEngine.Rendering.Volume _grade, _day, _gold;
#if LASTTIDE_URP
        UnityEngine.Rendering.Universal.ColorAdjustments _dayCa;
        UnityEngine.Rendering.Universal.WhiteBalance _dayWb;
#endif
        string _lookFor;
        Look _look;

        /// <summary>An island's day grade: exposure, saturation, a colour filter, white balance and its haze.</summary>
        struct Look
        {
            public float Exposure, Saturation, Temperature, Tint;
            public Color Filter, Fog;
            public Look(float exposure, float saturation, float temperature, float tint, Color filter, Color fog)
            { Exposure = exposure; Saturation = saturation; Temperature = temperature; Tint = tint; Filter = filter; Fog = fog; }
        }

        static Look Looks(string location)
        {
            switch (location)
            {
                case "grove": return new Look(0.24f, 18, 2, -6, new Color(0.96f, 1.02f, 0.93f), new Color(0.6f, 0.82f, 0.74f));     // lush green
                case "shore": return new Look(0.3f, 12, -2, 0, new Color(1f, 1f, 0.98f), new Color(0.7f, 0.84f, 0.9f));             // wide and bright
                case "ridge": return new Look(0.26f, -4, -4, 0, new Color(1f, 1f, 1.02f), new Color(0.82f, 0.86f, 0.9f));          // pale limestone glare
                case "pier": return new Look(0.24f, 12, -6, 0, new Color(0.97f, 1f, 1.03f), new Color(0.62f, 0.78f, 0.88f));        // fresh sea air
                case "lighthouse": return new Look(0.18f, 6, -10, 2, new Color(0.95f, 0.99f, 1.05f), new Color(0.66f, 0.76f, 0.86f)); // cool and windswept
                case "cave": return new Look(-0.02f, -6, -14, -4, new Color(0.9f, 1f, 1.02f), new Color(0.44f, 0.64f, 0.66f));     // cold teal
                case "pirates": return new Look(0.06f, 4, 14, 4, new Color(1.04f, 0.95f, 0.86f), new Color(0.8f, 0.66f, 0.52f));   // smoky orange
                default: return new Look(0.3f, 14, 4, 0, new Color(1.01f, 0.99f, 0.95f), new Color(0.72f, 0.89f, 0.97f));           // Wreck Cove: warm tropical
            }
        }

        public static DayNight Create(Light sun)
        {
            var d = sun.gameObject.AddComponent<DayNight>();
            d._sun = sun;
            // A pool of moonlight that keeps the castaway and the ground round them readable on a phone at night.
            d._halo = new GameObject("Night halo").AddComponent<Light>();
            d._halo.transform.SetParent(d.transform, false);
            d._halo.type = LightType.Point;
            d._halo.range = 12;
            d._halo.color = new Color(0.78f, 0.86f, 1f);
            d._halo.shadows = LightShadows.None;
            d._halo.enabled = false;
#if LASTTIDE_URP
            // Night grading: darker, bluer, a little desaturated, blended in by the night's weight.
            var go = new GameObject("Night grading");
            go.transform.SetParent(sun.transform.parent, false);
            d._grade = go.AddComponent<UnityEngine.Rendering.Volume>();
            d._grade.isGlobal = true;
            d._grade.priority = 1;
            var prof = ScriptableObject.CreateInstance<UnityEngine.Rendering.VolumeProfile>();
            var ca = prof.Add<UnityEngine.Rendering.Universal.ColorAdjustments>(true);
            // A light touch: the moon and sky already make the night blue. A strong blue filter here would turn the
            // campfire and torches grey, and firelight against the dark is the look we want.
            ca.postExposure.Override(-0.1f);
            ca.saturation.Override(-8f);
            ca.colorFilter.Override(new Color(0.86f, 0.9f, 1f));
            d._grade.profile = prof;
            d._grade.weight = 0;

            // The island's day grade (weighted by daylight) and the golden hour's (weighted by dusk and dawn).
            var dgo = new GameObject("Day grading");
            dgo.transform.SetParent(sun.transform.parent, false);
            d._day = dgo.AddComponent<UnityEngine.Rendering.Volume>();
            d._day.isGlobal = true; d._day.priority = 1;
            var dprof = ScriptableObject.CreateInstance<UnityEngine.Rendering.VolumeProfile>();
            d._dayCa = dprof.Add<UnityEngine.Rendering.Universal.ColorAdjustments>(true);
            d._dayWb = dprof.Add<UnityEngine.Rendering.Universal.WhiteBalance>(true);
            d._day.profile = dprof;
            var ggo = new GameObject("Golden hour");
            ggo.transform.SetParent(sun.transform.parent, false);
            d._gold = ggo.AddComponent<UnityEngine.Rendering.Volume>();
            d._gold.isGlobal = true; d._gold.priority = 2;
            var gprof = ScriptableObject.CreateInstance<UnityEngine.Rendering.VolumeProfile>();
            var gca = gprof.Add<UnityEngine.Rendering.Universal.ColorAdjustments>(true);
            gca.saturation.Override(12f);
            gca.postExposure.Override(0.32f);
            gca.colorFilter.Override(new Color(1f, 0.93f, 0.84f));
            var gwb = gprof.Add<UnityEngine.Rendering.Universal.WhiteBalance>(true);
            gwb.temperature.Override(16f);
            gwb.tint.Override(6f);
            d._gold.profile = gprof;
            d._gold.weight = 0;
#endif
            Instance = d;
            return d;
        }

        void Update()
        {
            var s = G.Session;
            if (s == null) return;
            // The map is always drawn by day.
            float p = GameRoot.Instance != null && GameRoot.Instance.OnMap ? 0.3f : s.DayPhase;
            // night: 0 through the day, ramps up after the golden hour (0.63-0.7), 1 at night, back to 0 over dawn
            // (0.95-1.0). The golden hour builds from 0.5 to its peak at 0.61, a good minute and a half of a 12-minute day.
            float night = p < 0.63f ? 0 : p < 0.7f ? (p - 0.63f) / 0.07f : p < 0.95f ? 1 : 1 - (p - 0.95f) / 0.05f;
            night = night * night * (3 - 2 * night);
            float eve = p < 0.5f ? 0 : p < 0.61f ? (p - 0.5f) / 0.11f : Mathf.Clamp01(1 - (p - 0.61f) / 0.08f);
            float dawn = Mathf.Clamp01(1 - Mathf.Abs(p - 0.02f) / 0.06f) + Mathf.Clamp01(1 - Mathf.Abs(p - 1.02f) / 0.06f);
            eve = eve * eve * (3 - 2 * eve);
            float dusk = Mathf.Max(eve, dawn * 0.85f);
            Night = night;
            string here = Island.Location != null ? Island.Location.Id : "home";
            if (here != _lookFor) { _lookFor = here; _look = Looks(here); }

            // The sun crosses the sky by day; the moon rides high and cold at night.
            float dayT = Mathf.Clamp01(p / 0.66f);
            float elev = Mathf.Lerp(Mathf.Max(Mathf.Sin(dayT * Mathf.PI) * 45 + 24, 22), 50, night);   // never so low the island is all shadow
            float yaw = Mathf.Lerp(-80 + dayT * 160, 30, night);
            _sun.transform.rotation = Quaternion.Euler(elev, yaw, 0);
            var dayCol = Color.Lerp(SunDay, eve >= dawn ? SunGold : SunDawn, Mathf.Clamp01(dusk));
            _sun.color = Color.Lerp(dayCol, Moon, night);
            // Weather: rain greys the day, a storm darkens it (eased, so the sky never snaps over on the hour).
            var sky = G.Session != null ? G.Session.Sky : LastTide.Core.Sky.Fair;
            _gloom = Mathf.MoveTowards(_gloom, GameRoot.Instance != null && GameRoot.Instance.OnMap ? 0 : sky == LastTide.Core.Sky.Storm ? 1f : sky == LastTide.Core.Sky.Rain ? 0.5f : 0f, Time.deltaTime * 0.25f);
            _sun.intensity = Mathf.Lerp(2.35f + dusk * 0.1f, 0.85f, night) * Mathf.Lerp(1f, 0.4f, _gloom * (1 - night));
            _sun.shadowStrength = Mathf.Lerp(0.72f - dusk * 0.12f, 0.45f, night);   // long evening shadows stay soft

            RenderSettings.ambientSkyColor = Color.Lerp(Color.Lerp(SkyDay, new Color(0.78f, 0.6f, 0.62f), dusk * 0.55f), SkyNight, night);
            RenderSettings.ambientEquatorColor = Color.Lerp(Color.Lerp(EqDay, new Color(0.74f, 0.6f, 0.52f), dusk * 0.6f), EqNight, night);
            RenderSettings.ambientGroundColor = Color.Lerp(GroundDay, GroundNight, night);
            float dull = Mathf.Lerp(1f, 0.6f, _gloom * (1 - night));       // an overcast day: less light from the sky too
            RenderSettings.ambientSkyColor *= dull; RenderSettings.ambientEquatorColor *= dull; RenderSettings.ambientGroundColor *= dull;
            var dayFog = GameRoot.Instance != null && GameRoot.Instance.OnMap ? FogDay : _look.Fog;
            var fog = Color.Lerp(Color.Lerp(dayFog, FogDusk, dusk * 0.7f), FogNight, night);
            fog = Color.Lerp(fog, new Color(0.42f, 0.46f, 0.5f) * Mathf.Lerp(1f, 0.35f, night), _gloom * 0.6f);
            RenderSettings.fogColor = fog;
            Rain.Set(_gloom);
            RenderSettings.fogStartDistance = Mathf.Lerp(60, 25, _gloom); RenderSettings.fogEndDistance = Mathf.Lerp(220, 120, _gloom);      // GameRoot's fair-weather distances, drawn in by the weather
            if (CameraRig.Instance != null) CameraRig.Instance.Cam.backgroundColor = fog;
            // The sky (Sky.shader): the haze's colour at the horizon, so distant hills melt into it.
            Shader.SetGlobalColor("_SkyHorizon", fog.linear * 1.15f);
            Shader.SetGlobalColor("_SkyGround", fog.linear);
            Shader.SetGlobalColor("_SkyTop", Color.Lerp(Color.Lerp(Color.Lerp(SkyTopDay, SkyTopDusk, dusk), SkyTopNight, night), fog.linear * 0.8f, _gloom));
            Shader.SetGlobalColor("_SunColor", _sun.color.linear * (night > 0.5f ? 0.12f : 0.8f) * (1 - _gloom));
            Shader.SetGlobalVector("_SunDir", -_sun.transform.forward);
            Shader.SetGlobalFloat("_StarAmount", night * (1 - _gloom) * 0.8f);
            var pl = Player.Instance;
            bool halo = night > 0.01f && pl != null && pl.gameObject.activeInHierarchy;
            _halo.enabled = halo;
            if (halo)
            {
                _halo.transform.position = pl.transform.position + Vector3.up * 4f;
                _halo.intensity = 16f * night; // 4 m up: point lights fall off with the square of distance
            }
            Shader.SetGlobalFloat("_NightGlow", night);
            if (_grade != null) _grade.weight = night;
#if LASTTIDE_URP
            if (_day != null)
            {
                bool map = GameRoot.Instance != null && GameRoot.Instance.OnMap;
                var lk = map ? Looks("home") : _look;
                _dayCa.postExposure.Override(lk.Exposure);
                _dayCa.saturation.Override(lk.Saturation);
                _dayCa.colorFilter.Override(lk.Filter);
                _dayWb.temperature.Override(lk.Temperature);
                _dayWb.tint.Override(lk.Tint);
                _day.weight = (1 - night) * (1 - dusk * 0.5f);
                _gold.weight = map ? 0 : dusk * (1 - night) * (eve >= dawn ? 1f : 0.7f);
            }
#endif
            Shader.SetGlobalColor("_GlowColor", new Color(1f, 0.75f, 0.4f));
        }
    }
}
