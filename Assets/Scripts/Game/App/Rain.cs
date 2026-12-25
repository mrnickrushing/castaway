using UnityEngine;

namespace LastTide.Game
{
    /// <summary>
    /// Rain over wherever the camera is looking: pale streaks falling on a slant from a sheet above the view, heavier
    /// and more slanted in a storm. One particle system, made the first time it rains; <see cref="DayNight"/> sets how
    /// hard it falls (0 none, 0.5 rain, 1 storm).
    /// </summary>
    public static class Rain
    {
        static ParticleSystem _ps;
        static float _amount = -1;

        public static void Set(float amount)
        {
            var rig = CameraRig.Instance;
            if (rig == null || (amount <= 0.01f && _ps == null)) return;
            if (_ps == null)
            {
                var go = new GameObject("Rain");
                _ps = go.AddComponent<ParticleSystem>();
                var main = _ps.main;
                main.loop = true; main.playOnAwake = true; main.maxParticles = 2600;
                main.startLifetime = 0.9f; main.startSpeed = 22f; main.startSize = new ParticleSystem.MinMaxCurve(0.03f, 0.06f);
                main.startColor = new Color(0.75f, 0.82f, 0.9f, 0.5f);
                main.simulationSpace = ParticleSystemSimulationSpace.World;
                var shape = _ps.shape; shape.shapeType = ParticleSystemShapeType.Box; shape.scale = new Vector3(38, 0.1f, 38);
                var r = go.GetComponent<ParticleSystemRenderer>();
                r.renderMode = ParticleSystemRenderMode.Stretch; r.lengthScale = 14f; r.velocityScale = 0f;
                r.sharedMaterial = Materials.Additive;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = false;
            }
            // Over the patch of ground the camera looks at, falling on the wind.
            var cam = rig.Cam.transform;
            var look = cam.position + cam.forward * 14f;
            _ps.transform.position = new Vector3(look.x - 4f * amount, look.y + 16f, look.z);
            _ps.transform.rotation = Quaternion.Euler(90 - 14 * amount, 90, 0);       // the emitter's forward points down, leaning downwind
            if (Mathf.Abs(amount - _amount) < 0.01f) return;
            _amount = amount;
            var em = _ps.emission; em.rateOverTime = amount * 2400f;
        }
    }
}
