using UnityEngine;

namespace LastTide.Game
{
    /// <summary>
    /// Little shore crabs on the wet sand (the giant crab's scan, palm-sized): they sit, shuffle a step now and then,
    /// and scuttle off down the beach when the castaway comes within a few metres, settling again further on.
    /// Pure scenery like the gulls: no rings, no obstacles, no rules. Placed from their own dice.
    /// </summary>
    public sealed class BeachCrabs : MonoBehaviour
    {
        sealed class Crab
        {
            public Transform T;
            public CreatureArt Art;
            public Vector3 Goal;
            public float Gait, Speed, Wait, Yaw;
        }

        Crab[] _crabs;
        System.Random _rng;

        public static BeachCrabs Create(Transform world, int count, int seed)
        {
            if (count <= 0 || ModelRegistry.Prefab(ModelRegistry.Creatures, "crab") == null) return null;
            var go = new GameObject("Beach crabs");
            go.transform.SetParent(world, false);
            var c = go.AddComponent<BeachCrabs>();
            c._rng = new System.Random(seed);
            var list = new System.Collections.Generic.List<Crab>();
            for (int i = 0; i < count; i++)
            {
                Vector3 at;
                if (!c.Sand(out at)) continue;
                var holder = new GameObject("Crab " + i).transform;
                holder.SetParent(go.transform, false);
                var art = CreatureArt.TryCreate("crab", holder);
                if (art == null) { Destroy(holder.gameObject); break; }
                var b = ModelRegistry.RendererBounds(art.gameObject);
                float across = Mathf.Max(0.01f, Mathf.Max(b.size.x, b.size.z));
                holder.localScale = Vector3.one * ((0.46f + c.R() * 0.18f) / across);
                foreach (var r in art.GetComponentsInChildren<Renderer>()) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                holder.position = at;
                var crab = new Crab { T = holder, Art = art, Goal = at, Wait = c.R() * 4, Yaw = c.R() * 360 };
                holder.rotation = Quaternion.Euler(0, crab.Yaw, 0);
                list.Add(crab);
            }
            c._crabs = list.ToArray();
            return c;
        }

        float R() { return (float)_rng.NextDouble(); }

        /// <summary>A point on the damp sand just above the waterline, found by walking out along a random spoke.</summary>
        bool Sand(out Vector3 at)
        {
            for (int tries = 0; tries < 12; tries++)
            {
                float a = R() * Mathf.PI * 2;
                var d = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                float reach = Island.Shore(d.x, d.z);
                for (float k = 0.6f; k < 1.15f; k += 0.02f)
                {
                    var p = Island.Ground(d * reach * k);
                    if (p.y > 0.12f && p.y < 0.7f) { at = p; return true; }
                }
            }
            at = Vector3.zero;
            return false;
        }

        void Update()
        {
            if (_crabs == null) return;
            float dt = Time.deltaTime;
            var player = Player.Instance != null ? Player.Instance.transform.position : new Vector3(9999, 0, 9999);
            foreach (var c in _crabs)
            {
                if (c.T == null) continue;
                var pos = c.T.position;
                var away = pos - player; away.y = 0;
                // Startled: dash off along the sand, away from the castaway.
                if (away.sqrMagnitude < 16f && (c.Goal - pos).sqrMagnitude < 0.25f)
                {
                    var dir = away.sqrMagnitude > 0.001f ? away.normalized : Vector3.forward;
                    dir = Quaternion.Euler(0, (R() - 0.5f) * 70, 0) * dir;
                    c.Goal = Shoreward(pos + dir * (3 + R() * 3));
                    c.Wait = 0;
                }
                else if ((c.Goal - pos).sqrMagnitude < 0.01f)
                {
                    c.Wait -= dt;
                    if (c.Wait <= 0) { c.Wait = 2 + R() * 6; c.Goal = Shoreward(pos + Quaternion.Euler(0, R() * 360, 0) * Vector3.forward * (0.4f + R() * 0.8f)); }
                }
                var to = c.Goal - pos; to.y = 0;
                float dist = to.magnitude;
                bool fleeing = away.sqrMagnitude < 36f;
                float want = dist < 0.02f ? 0 : fleeing ? 2.6f : 0.6f;
                c.Speed = Mathf.MoveTowards(c.Speed, want, dt * 8);
                if (dist > 0.02f)
                {
                    float step = Mathf.Min(dist, c.Speed * dt);
                    pos += to / dist * step;
                    pos.y = Island.Ground(pos).y;
                    c.T.position = pos;
                    float yaw = Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg;
                    c.Yaw = Mathf.MoveTowardsAngle(c.Yaw, yaw, dt * 540);
                    c.T.rotation = Quaternion.Euler(0, c.Yaw, 0);
                    c.Gait += step * 6;
                }
                c.Art.Pose(c.Gait, c.Speed, -1, 0);
            }
        }

        /// <summary>Keeps a goal on the damp sand: pulled back up the beach if it's in the sea, down if it's inland.</summary>
        static Vector3 Shoreward(Vector3 p)
        {
            var g = Island.Ground(p);
            if (g.y >= 0.1f && g.y <= 0.9f) return g;
            var flat = new Vector3(p.x, 0, p.z);
            if (flat.sqrMagnitude < 0.01f) return g;
            var d = flat.normalized;
            float step = g.y < 0.1f ? -0.3f : 0.3f;
            for (int i = 0; i < 30; i++)
            {
                flat += d * step;
                g = Island.Ground(flat);
                if (g.y >= 0.1f && g.y <= 0.9f) return g;
            }
            return Island.Ground(p);
        }
    }
}
