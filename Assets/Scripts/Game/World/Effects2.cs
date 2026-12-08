using UnityEngine;

namespace LastTide.Game
{
    /// <summary>A campfire's flames: additive licks rising and shrinking, with a few embers.</summary>
    public static class Flames
    {
        static Material _mat;

        public static ParticleSystem Create(Transform parent, Vector3 localPos)
        {
            if (_mat == null) { _mat = new Material(Shader.Find("LastTide/Additive")) { mainTexture = Materials.SoftCircle }; _mat.SetFloat("_Boost", 2.6f); }
            var go = new GameObject("Flames");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.rotation = Quaternion.Euler(-90, 0, 0);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.loop = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.35f, 0.65f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(1.4f, 2.6f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.5f, 0.85f);
            main.maxParticles = 120;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            var em = ps.emission;
            em.rateOverTime = 60;
            var shape = ps.shape;
            // A narrow cone up from the bed of the fire (a Circle shape emits outward in its own plane, which spread
            // the flames flat across the ground where the fire ring hid them).
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 9;
            shape.radius = 0.3f;
            main.gravityModifier = -0.15f;
            var size = ps.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1, AnimationCurve.Linear(0, 1, 1, 0.15f));
            var col = ps.colorOverLifetime;
            col.enabled = true;
            var g = new Gradient();
            // HDR colours (above 1) so the fire blooms and still reads as fire at night.
            g.SetKeys(new[] { new GradientColorKey(new Color(1f, 0.9f, 0.55f), 0), new GradientColorKey(new Color(1f, 0.5f, 0.08f), 0.4f), new GradientColorKey(new Color(0.75f, 0.16f, 0.02f), 1) },
                new[] { new GradientAlphaKey(0.0f, 0), new GradientAlphaKey(1f, 0.15f), new GradientAlphaKey(0.6f, 0.6f), new GradientAlphaKey(0, 1) });
            main.startColor = new Color(2.2f, 1.9f, 1.6f, 1);
            col.color = g;
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = _mat;
            // Stretched along their rise, the soft dots become licks of flame instead of a haze.
            r.renderMode = ParticleSystemRenderMode.Stretch;
            r.lengthScale = 1.6f;
            r.velocityScale = 0.12f;
            ps.Play();
            return ps;
        }
    }

    /// <summary>One-shot effects: a puff of dust and sparkles when something is built, hit sparks on animals.</summary>
    public static class Burst
    {
        static ParticleSystem _dust, _hit;

        public static void Play(Vector3 pos)
        {
            if (_dust == null) _dust = Fx.Quiet(FxKind.Dust);
            var p = new ParticleSystem.EmitParams();
            for (int i = 0; i < 26; i++)
            {
                var d = Quaternion.Euler(0, i * 360f / 26, 0) * Vector3.forward;
                p.position = pos + d * 1.2f;
                p.velocity = d * Random.Range(2f, 4f) + Vector3.up * Random.Range(0.5f, 1.5f);
                p.startSize = Random.Range(1f, 1.8f);
                p.startLifetime = Random.Range(0.8f, 1.4f);
                _dust.Emit(p, 1);
            }
            Fx.Burst(pos + Vector3.up, 30);
        }

        public static void Hit(Vector3 pos, Color c)
        {
            if (_hit == null)
            {
                _hit = Fx.Quiet(FxKind.Dust);
                var main = _hit.main;
                main.gravityModifier = 1.2f;
            }
            var p = new ParticleSystem.EmitParams { startColor = c };
            for (int i = 0; i < 10; i++)
            {
                p.position = pos;
                p.velocity = Random.insideUnitSphere * 3f + Vector3.up * 2.5f;
                p.startSize = Random.Range(0.15f, 0.35f);
                p.startLifetime = Random.Range(0.4f, 0.7f);
                _hit.Emit(p, 1);
            }
        }
    }

    /// <summary>A flame's light: wavers in brightness and shifts a few centimetres, never in step with its neighbours.</summary>
    public sealed class Flicker : MonoBehaviour
    {
        Light _l; float _base, _seed; Vector3 _home;
        public static void On(Light l) { if (l != null && l.GetComponent<Flicker>() == null) l.gameObject.AddComponent<Flicker>(); }
        void Awake() { _l = GetComponent<Light>(); _base = _l.intensity; _seed = Random.value * 100f; _home = transform.localPosition; }
        void Update()
        {
            float t = Time.time * 7f + _seed;
            _l.intensity = _base * (0.82f + 0.3f * Mathf.PerlinNoise(t, 0.37f) + 0.06f * Mathf.Sin(t * 3.1f));
            transform.localPosition = _home + new Vector3(Mathf.PerlinNoise(t * 0.6f, 5.3f) - 0.5f, 0, Mathf.PerlinNoise(9.1f, t * 0.6f) - 0.5f) * 0.08f;
        }
    }
}
