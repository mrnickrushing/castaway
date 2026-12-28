using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace LastTide.Game
{
    /// <summary>uGUI helpers: rounded panels, labels, buttons and painted icons, all made from code.</summary>
    public static class UIKit
    {
        static Font _bold, _body;
        static Sprite _round, _circle, _ring;
        static readonly Dictionary<string, Sprite> _icons = new Dictionary<string, Sprite>();

        public static Font Bold { get { return _bold ?? (_bold = Resources.Load<Font>("Fonts/BarlowCondensed-Bold")); } }
        public static Font Body { get { return _body ?? (_body = Resources.Load<Font>("Fonts/BarlowSemiCondensed-SemiBold")); } }

        public static readonly Color Ink = new Color(0.08f, 0.1f, 0.1f, 0.82f);
        public static readonly Color Panel = new Color(0.1f, 0.14f, 0.15f, 0.92f);
        public static readonly Color Cream = new Color(0.98f, 0.95f, 0.86f);
        public static readonly Color Green = new Color(0.36f, 0.86f, 0.32f);
        public static readonly Color Amber = new Color(1f, 0.74f, 0.25f);
        public static readonly Color Red = new Color(0.9f, 0.25f, 0.22f);
        public static readonly Color Sand = new Color(0.93f, 0.82f, 0.6f);

        /// <summary>White rounded rectangle, 9-sliced.</summary>
        public static Sprite Round
        {
            get
            {
                if (_round != null) return _round;
                const int n = 64, r = 20;
                var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
                var px = new Color32[n * n];
                for (int y = 0; y < n; y++)
                    for (int x = 0; x < n; x++)
                    {
                        float dx = Mathf.Max(0, Mathf.Max(r - x - 0.5f, x + 0.5f - (n - r))), dy = Mathf.Max(0, Mathf.Max(r - y - 0.5f, y + 0.5f - (n - r)));
                        float d = Mathf.Sqrt(dx * dx + dy * dy);
                        float a = Mathf.Clamp01(r - d + 0.5f);
                        px[y * n + x] = new Color32(255, 255, 255, (byte)(a * 255));
                    }
                tex.SetPixels32(px); tex.Apply();
                _round = Sprite.Create(tex, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f), 100, 0, SpriteMeshType.FullRect, new Vector4(r + 2, r + 2, r + 2, r + 2));
                return _round;
            }
        }

        public static Sprite Circle { get { return _circle ?? (_circle = Paint("circle", 128, (u, v) => Disc(u, v, 0.5f, 0.5f, 0.48f))); } }
        public static Sprite RingSprite { get { return _ring ?? (_ring = Paint("ring", 128, (u, v) => Mathf.Min(Disc(u, v, 0.5f, 0.5f, 0.48f), 1 - Disc(u, v, 0.5f, 0.5f, 0.4f)))); } }

        static float Disc(float u, float v, float cx, float cy, float r)
        {
            float d = Mathf.Sqrt((u - cx) * (u - cx) + (v - cy) * (v - cy));
            return Mathf.Clamp01((r - d) * 128 + 0.5f);
        }

        /// <summary>A white icon painted from a coverage function over the unit square.</summary>
        static Sprite Paint(string name, int n, System.Func<float, float, float> cover)
        {
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = name };
            var px = new Color32[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                    px[y * n + x] = new Color32(255, 255, 255, (byte)(Mathf.Clamp01(cover((x + 0.5f) / n, (y + 0.5f) / n)) * 255));
            tex.SetPixels32(px); tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f), 100);
        }

        /// <summary>HUD symbols: heart, drumstick, drop, backpack, hammer.</summary>
        public static Sprite Symbol(string id)
        {
            Sprite s;
            if (_icons.TryGetValue("sym_" + id, out s)) return s;
            var art = Resources.Load<Sprite>("UI/Icons/" + id);
            if (art != null) return _icons["sym_" + id] = art;
            System.Func<float, float, float> f;
            switch (id)
            {
                case "heart":
                    f = (u, v) =>
                    {
                        float x = (u - 0.5f) * 2.4f, y = (v - 0.45f) * 2.4f;
                        float a = x * x + y * y - 1;
                        return Mathf.Clamp01(-(a * a * a - x * x * y * y * y) * 40);
                    };
                    break;
                case "food":
                    f = (u, v) => Mathf.Max(Disc(u, v, 0.6f, 0.6f, 0.3f), Mathf.Max(Capsule(u, v, 0.45f, 0.45f, 0.2f, 0.2f, 0.07f), Mathf.Max(Disc(u, v, 0.17f, 0.24f, 0.08f), Disc(u, v, 0.24f, 0.17f, 0.08f))));
                    break;
                case "water":
                    f = (u, v) =>
                    {
                        float d = Disc(u, v, 0.5f, 0.38f, 0.28f);
                        float tri = v > 0.38f && Mathf.Abs(u - 0.5f) < (0.92f - v) * 0.52f ? 1 : 0;
                        return Mathf.Max(d, tri);
                    };
                    break;
                case "pack":
                    f = (u, v) => Mathf.Max(Box(u, v, 0.2f, 0.12f, 0.8f, 0.78f, 0.12f), 1 - Disc(u, v, 0.5f, 0.82f, 0.13f) < 0.5f && v > 0.7f ? Box(u, v, 0.35f, 0.7f, 0.65f, 0.95f, 0.08f) : 0);
                    break;
                case "bolt":
                    f = (u, v) => Poly(u, v, new[] { new Vector2(0.62f, 0.98f), new Vector2(0.18f, 0.45f), new Vector2(0.46f, 0.45f), new Vector2(0.36f, 0.02f), new Vector2(0.82f, 0.58f), new Vector2(0.54f, 0.58f) });
                    break;
                case "coin":
                    f = (u, v) => Mathf.Max(Disc(u, v, 0.5f, 0.5f, 0.45f) * (1 - Disc(u, v, 0.5f, 0.5f, 0.34f) * 0.35f), 0);
                    break;
                case "pin":
                    f = (u, v) => Mathf.Max(Disc(u, v, 0.5f, 0.64f, 0.34f), Poly(u, v, new[] { new Vector2(0.2f, 0.56f), new Vector2(0.5f, 0.02f), new Vector2(0.8f, 0.56f) })) * (1 - Disc(u, v, 0.5f, 0.66f, 0.13f));
                    break;
                case "home":
                    f = (u, v) =>
                    {
                        float hex = Poly(u, v, new[] { new Vector2(0.5f, 0.98f), new Vector2(0.94f, 0.74f), new Vector2(0.94f, 0.26f), new Vector2(0.5f, 0.02f), new Vector2(0.06f, 0.26f), new Vector2(0.06f, 0.74f) });
                        float house = Mathf.Max(Poly(u, v, new[] { new Vector2(0.24f, 0.52f), new Vector2(0.5f, 0.76f), new Vector2(0.76f, 0.52f) }), Box(u, v, 0.32f, 0.26f, 0.68f, 0.54f, 0.01f));
                        return hex * (1 - house * 0.85f);
                    };
                    break;
                case "person":
                    f = (u, v) => Mathf.Max(Disc(u, v, 0.5f, 0.7f, 0.17f), Box(u, v, 0.25f, 0.12f, 0.75f, 0.5f, 0.2f));
                    break;
                case "gift":
                    f = (u, v) => Mathf.Max(Box(u, v, 0.12f, 0.08f, 0.88f, 0.62f, 0.04f), Box(u, v, 0.06f, 0.6f, 0.94f, 0.76f, 0.04f)) * (1 - Box(u, v, 0.45f, 0f, 0.55f, 0.8f, 0.0f) * 0.6f);
                    break;
                case "radio":
                    f = (u, v) => Mathf.Max(Mathf.Max(Box(u, v, 0.08f, 0.08f, 0.92f, 0.6f, 0.08f) * (1 - Disc(u, v, 0.32f, 0.34f, 0.14f) * 0.7f), Capsule(u, v, 0.7f, 0.6f, 0.86f, 0.95f, 0.03f)), 0);
                    break;
                case "map":
                    f = (u, v) => Poly(u, v, new[] { new Vector2(0.08f, 0.18f), new Vector2(0.36f, 0.08f), new Vector2(0.64f, 0.2f), new Vector2(0.92f, 0.1f), new Vector2(0.92f, 0.82f), new Vector2(0.64f, 0.92f), new Vector2(0.36f, 0.8f), new Vector2(0.08f, 0.9f) }) * (1 - Capsule(u, v, 0.36f, 0.12f, 0.36f, 0.8f, 0.02f) * 0.5f) * (1 - Capsule(u, v, 0.64f, 0.2f, 0.64f, 0.9f, 0.02f) * 0.5f);
                    break;
                case "run":
                    f = (u, v) => Mathf.Max(Mathf.Max(Disc(u, v, 0.62f, 0.82f, 0.1f), Capsule(u, v, 0.55f, 0.66f, 0.42f, 0.4f, 0.07f)), Mathf.Max(Mathf.Max(Capsule(u, v, 0.42f, 0.4f, 0.62f, 0.18f, 0.06f), Capsule(u, v, 0.42f, 0.4f, 0.2f, 0.25f, 0.06f)), Mathf.Max(Capsule(u, v, 0.54f, 0.62f, 0.78f, 0.52f, 0.05f), Capsule(u, v, 0.54f, 0.62f, 0.32f, 0.6f, 0.05f))));
                    break;
                case "sail": // a boat under a sail
                    f = (u, v) => Mathf.Max(Mathf.Max(Poly(u, v, new[] { new Vector2(0.06f, 0.3f), new Vector2(0.94f, 0.3f), new Vector2(0.76f, 0.1f), new Vector2(0.24f, 0.1f) }),
                        Capsule(u, v, 0.48f, 0.32f, 0.48f, 0.94f, 0.03f)),
                        Mathf.Max(Poly(u, v, new[] { new Vector2(0.53f, 0.92f), new Vector2(0.53f, 0.38f), new Vector2(0.88f, 0.38f) }), Poly(u, v, new[] { new Vector2(0.43f, 0.82f), new Vector2(0.43f, 0.38f), new Vector2(0.16f, 0.38f) })));
                    break;
                case "paddle": // an oar, blade down
                    f = (u, v) => Mathf.Max(Mathf.Max(Capsule(u, v, 0.8f, 0.94f, 0.42f, 0.4f, 0.04f), Capsule(u, v, 0.4f, 0.37f, 0.25f, 0.13f, 0.11f)), Capsule(u, v, 0.76f, 0.9f, 0.84f, 0.98f, 0.055f));
                    break;
                case "walk":
                    f = (u, v) => Mathf.Max(Mathf.Max(Disc(u, v, 0.52f, 0.84f, 0.1f), Capsule(u, v, 0.5f, 0.68f, 0.48f, 0.4f, 0.075f)), Mathf.Max(Mathf.Max(Capsule(u, v, 0.48f, 0.4f, 0.58f, 0.06f, 0.06f), Capsule(u, v, 0.48f, 0.4f, 0.4f, 0.06f, 0.06f)), Mathf.Max(Capsule(u, v, 0.5f, 0.64f, 0.62f, 0.44f, 0.05f), Capsule(u, v, 0.5f, 0.64f, 0.38f, 0.46f, 0.05f))));
                    break;
                case "craft": // a rolled blueprint with a pencil
                    f = (u, v) => Mathf.Max(Box(u, v, 0.12f, 0.22f, 0.78f, 0.82f, 0.04f) * (1 - (Mathf.Abs(Mathf.Repeat(v * 6, 1) - 0.5f) < 0.08f && u > 0.2f && u < 0.7f && v > 0.32f && v < 0.72f ? 0.6f : 0)), Capsule(u, v, 0.55f, 0.18f, 0.9f, 0.62f, 0.05f));
                    break;
                case "build": // a little house
                    f = (u, v) => Mathf.Max(Poly(u, v, new[] { new Vector2(0.1f, 0.52f), new Vector2(0.5f, 0.9f), new Vector2(0.9f, 0.52f) }), Box(u, v, 0.2f, 0.1f, 0.8f, 0.55f, 0.02f) * (1 - Box(u, v, 0.42f, 0.1f, 0.58f, 0.36f, 0.01f)));
                    break;
                case "path": // a flag on a pole
                    f = (u, v) => Mathf.Max(Capsule(u, v, 0.25f, 0.08f, 0.25f, 0.92f, 0.045f), Poly(u, v, new[] { new Vector2(0.27f, 0.9f), new Vector2(0.88f, 0.76f), new Vector2(0.27f, 0.56f) }));
                    break;
                case "rotate":
                    f = (u, v) => { float d = Vector2.Distance(new Vector2(u, v), new Vector2(0.5f, 0.5f)); float a = Mathf.Atan2(v - 0.5f, u - 0.5f); bool arc = d > 0.26f && d < 0.38f && a > -2.4f; return Mathf.Max(arc ? 1 : 0, Poly(u, v, new[] { new Vector2(0.06f, 0.42f), new Vector2(0.34f, 0.42f), new Vector2(0.2f, 0.66f) })); };
                    break;
                case "check":
                    f = (u, v) => Mathf.Max(Capsule(u, v, 0.18f, 0.5f, 0.42f, 0.26f, 0.08f), Capsule(u, v, 0.42f, 0.26f, 0.84f, 0.74f, 0.08f));
                    break;
                case "x":
                    f = (u, v) => Mathf.Max(Capsule(u, v, 0.22f, 0.22f, 0.78f, 0.78f, 0.08f), Capsule(u, v, 0.22f, 0.78f, 0.78f, 0.22f, 0.08f));
                    break;
                case "upgrade":
                    f = (u, v) => Mathf.Max(Poly(u, v, new[] { new Vector2(0.15f, 0.5f), new Vector2(0.5f, 0.88f), new Vector2(0.85f, 0.5f) }), Mathf.Max(Box(u, v, 0.36f, 0.24f, 0.64f, 0.52f, 0.01f), Box(u, v, 0.28f, 0.08f, 0.72f, 0.16f, 0.01f)));
                    break;
                case "hand": // an open palm
                    f = (u, v) => Mathf.Max(Box(u, v, 0.28f, 0.1f, 0.74f, 0.55f, 0.12f), Mathf.Max(Mathf.Max(Capsule(u, v, 0.33f, 0.5f, 0.3f, 0.82f, 0.055f), Capsule(u, v, 0.45f, 0.52f, 0.45f, 0.9f, 0.055f)), Mathf.Max(Mathf.Max(Capsule(u, v, 0.57f, 0.52f, 0.59f, 0.86f, 0.055f), Capsule(u, v, 0.68f, 0.48f, 0.72f, 0.74f, 0.05f)), Capsule(u, v, 0.3f, 0.3f, 0.14f, 0.5f, 0.06f))));
                    break;
                case "target":
                    f = (u, v) => { float d = Vector2.Distance(new Vector2(u, v), new Vector2(0.5f, 0.5f)); float ring = d > 0.24f && d < 0.31f ? 1 : 0; float cross = (Mathf.Abs(u - 0.5f) < 0.03f || Mathf.Abs(v - 0.5f) < 0.03f) && (d > 0.12f && d < 0.44f) ? 1 : 0; return Mathf.Max(Mathf.Max(ring, cross), Disc(u, v, 0.5f, 0.5f, 0.05f)); };
                    break;
                case "sneak": // a crouched figure
                    f = (u, v) => Mathf.Max(Mathf.Max(Disc(u, v, 0.55f, 0.72f, 0.1f), Capsule(u, v, 0.48f, 0.6f, 0.36f, 0.4f, 0.075f)), Mathf.Max(Capsule(u, v, 0.36f, 0.4f, 0.58f, 0.28f, 0.065f), Mathf.Max(Capsule(u, v, 0.58f, 0.28f, 0.6f, 0.1f, 0.06f), Capsule(u, v, 0.36f, 0.4f, 0.24f, 0.12f, 0.06f))));
                    break;
                case "auto":
                    f = (u, v) => { float d = Vector2.Distance(new Vector2(u, v), new Vector2(0.5f, 0.62f)); float a = Mathf.Atan2(v - 0.62f, u - 0.5f); bool arc = d > 0.16f && d < 0.23f && Mathf.Abs(a) > 0.5f; return Mathf.Max(arc ? 1 : 0, Poly(u, v, new[] { new Vector2(0.62f, 0.66f), new Vector2(0.8f, 0.66f), new Vector2(0.71f, 0.5f) })); };
                    break;
                case "gear":
                    f = (u, v) => { float d = Vector2.Distance(new Vector2(u, v), new Vector2(0.5f, 0.5f)); float a = Mathf.Atan2(v - 0.5f, u - 0.5f); float r = 0.32f + (Mathf.Cos(a * 8) > 0.2f ? 0.1f : 0); return d < r && d > 0.13f ? 1 : 0; };
                    break;
                case "arrow":
                    f = (u, v) => Poly(u, v, new[] { new Vector2(0.5f, 0.95f), new Vector2(0.85f, 0.1f), new Vector2(0.5f, 0.3f), new Vector2(0.15f, 0.1f) });
                    break;
                case "season": // a shield with a star
                    f = (u, v) => Poly(u, v, new[] { new Vector2(0.14f, 0.86f), new Vector2(0.5f, 0.95f), new Vector2(0.86f, 0.86f), new Vector2(0.82f, 0.4f), new Vector2(0.5f, 0.05f), new Vector2(0.18f, 0.4f) }) * (1 - Star(u, v, 0.5f, 0.52f, 0.24f, 0.1f) * 0.85f);
                    break;
                case "calendar":
                    f = (u, v) => Mathf.Max(Box(u, v, 0.1f, 0.08f, 0.9f, 0.82f, 0.05f) * (1 - Box(u, v, 0.18f, 0.16f, 0.82f, 0.62f, 0.01f) * 0.85f) + Box(u, v, 0.28f, 0.44f, 0.72f, 0.5f, 0.0f) * 0.85f + Box(u, v, 0.28f, 0.28f, 0.6f, 0.34f, 0.0f) * 0.85f, Mathf.Max(Capsule(u, v, 0.3f, 0.76f, 0.3f, 0.94f, 0.05f), Capsule(u, v, 0.7f, 0.76f, 0.7f, 0.94f, 0.05f)));
                    break;
                case "lock":
                    f = (u, v) => Mathf.Max(Box(u, v, 0.2f, 0.08f, 0.8f, 0.55f, 0.06f), Mathf.Min(Disc(u, v, 0.5f, 0.6f, 0.26f), 1 - Disc(u, v, 0.5f, 0.6f, 0.16f)) * (v > 0.55f ? 1 : 0));
                    break;
                default:
                    f = (u, v) => Disc(u, v, 0.5f, 0.5f, 0.45f);
                    break;
            }
            return _icons["sym_" + id] = Paint(id, 128, f);
        }

        /// <summary>Coverage of a convex or simple polygon (even-odd rule) with a soft edge.</summary>
        /// <summary>A five-pointed star (outer and inner radius).</summary>
        static float Star(float u, float v, float cx, float cy, float ro, float ri)
        {
            var pts = new Vector2[10];
            for (int i = 0; i < 10; i++) { float a = Mathf.PI / 2 + i * Mathf.PI / 5, r = i % 2 == 0 ? ro : ri; pts[i] = new Vector2(cx + Mathf.Cos(a) * r, cy + Mathf.Sin(a) * r); }
            return Poly(u, v, pts);
        }

        static float Poly(float u, float v, Vector2[] pts)
        {
            bool inside = false;
            float best = 1e9f;
            for (int i = 0, j = pts.Length - 1; i < pts.Length; j = i++)
            {
                var a = pts[i]; var b = pts[j];
                if ((a.y > v) != (b.y > v) && u < (b.x - a.x) * (v - a.y) / (b.y - a.y) + a.x) inside = !inside;
                var p = new Vector2(u, v);
                float t = Mathf.Clamp01(Vector2.Dot(p - a, b - a) / (b - a).sqrMagnitude);
                best = Mathf.Min(best, Vector2.Distance(p, a + (b - a) * t));
            }
            float edge = Mathf.Clamp01(best * 128);
            return inside ? Mathf.Lerp(0.5f, 1f, edge) : Mathf.Lerp(0.5f, 0f, edge);
        }

        /// <summary>A location's postcard (Resources/UI/Places/{id}), or null. <paramref name="band"/> crops a wide strip
        /// through the middle for the location panel's header.</summary>
        public static Sprite Place(string id, float band = 0)
        {
            Sprite s;
            string key = "place_" + id + band;
            if (_icons.TryGetValue(key, out s)) return s;
            var tex = Resources.Load<Texture2D>("UI/Places/" + id);
            if (tex != null)
            {
                float h = band > 0 ? tex.width / band : tex.height;
                s = Sprite.Create(tex, new Rect(0, (tex.height - h) * 0.45f, tex.width, h), new Vector2(0.5f, 0.5f), 100);
            }
            _icons[key] = s;
            return s;
        }

        static float Capsule(float u, float v, float ax, float ay, float bx, float by, float r)
        {
            var p = new Vector2(u, v); var a = new Vector2(ax, ay); var b = new Vector2(bx, by);
            float t = Mathf.Clamp01(Vector2.Dot(p - a, b - a) / (b - a).sqrMagnitude);
            float d = Vector2.Distance(p, a + (b - a) * t);
            return Mathf.Clamp01((r - d) * 128 + 0.5f);
        }

        static float Box(float u, float v, float x0, float y0, float x1, float y1, float r)
        {
            float dx = Mathf.Max(Mathf.Max(x0 + r - u, u - (x1 - r)), 0), dy = Mathf.Max(Mathf.Max(y0 + r - v, v - (y1 - r)), 0);
            return Mathf.Clamp01((r - Mathf.Sqrt(dx * dx + dy * dy)) * 128 + 0.5f);
        }

        /// <summary>Item art from Resources/UI/Items/{id}, or null.</summary>
        public static Sprite ItemArt(string id)
        {
            Sprite s;
            if (_icons.TryGetValue(id, out s)) return s;
            s = Resources.Load<Sprite>("UI/Items/" + id);
            if (s == null)
            {
                var tex = Resources.Load<Texture2D>("UI/Items/" + id);
                if (tex != null) s = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100);
            }
            _icons[id] = s;
            return s;
        }

        /// <summary>Fallback colour for an item without art.</summary>
        public static Color ItemColor(string id)
        {
            switch (id)
            {
                case "wood": return Palette.Wood;
                case "stone": return Tropic.Rock;
                case "fiber": return Tropic.Fern;
                case "scrap": return Palette.Steel;
                case "cloth": return Tropic.Sail;
                case "hide": return Tropic.Boar;
                case "rope": return Tropic.Rope;
                case "coconut": return Tropic.Coconut;
                case "berries": return Tropic.Berry;
                case "raw_meat": return new Color(0.8f, 0.3f, 0.3f);
                case "meat": return new Color(0.6f, 0.32f, 0.16f);
                case "crab": return new Color(0.85f, 0.35f, 0.2f);
                case "crab_cooked": return new Color(0.9f, 0.5f, 0.25f);
                case "water": return new Color(0.35f, 0.7f, 0.95f);
                case "bandage": return Color.white;
                default: return new Color(0.6f, 0.6f, 0.62f);
            }
        }

        // ------------------------------------------------------------------ widgets

        public static RectTransform Rect(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            return (RectTransform)go.transform;
        }

        public static RectTransform Place(this RectTransform rt, Vector2 anchor, Vector2 pivot, Vector2 pos, Vector2 size)
        {
            rt.anchorMin = rt.anchorMax = anchor;
            rt.pivot = pivot;
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
            return rt;
        }

        public static RectTransform Fill(this RectTransform rt, float inset = 0)
        {
            rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(inset, inset); rt.offsetMax = new Vector2(-inset, -inset);
            return rt;
        }

        public static Image Img(string name, Transform parent, Sprite sprite, Color color)
        {
            var rt = Rect(name, parent);
            var img = rt.gameObject.AddComponent<Image>();
            img.sprite = sprite;
            img.color = color;
            if (sprite == Round || (sprite != null && sprite.border.sqrMagnitude > 0)) img.type = Image.Type.Sliced;
            img.raycastTarget = false;
            return img;
        }

        /// <summary>
        /// A phone shows the 1080-unit-tall canvas on a screen ~7 cm tall, where the HUD's small type came out at 7-11 pt.
        /// There every label grows toward ~17 pt (44 units) as far as its box allows: best fit between the size asked for
        /// and the boosted one, so a tight box keeps today's size and nothing spills. iPads already read large. The Editor
        /// counts a wide Game view (a phone's shape) as a phone so captures match the device.
        /// </summary>
        public static bool Phone
        {
            get
            {
                if (_phone < 0)
                {
                    if (Application.isEditor) _phone = (float)Screen.width / Mathf.Max(1, Screen.height) > 1.9f ? 1 : 0;
                    else _phone = Screen.dpi > 0 && Mathf.Min(Screen.width, Screen.height) / Screen.dpi < 4f ? 1 : 0;
                }
                return _phone > 0;
            }
        }
        static int _phone = -1;

        public static int Boosted(int size) { return !Phone || size >= 44 ? size : Mathf.RoundToInt(size + (44 - size) * 0.55f); }

        /// <summary>Sets a label's size the way <see cref="Label"/> does (grown on phones as far as its box allows).</summary>
        public static void SetSize(Text t, int size)
        {
            int want = Boosted(size);
            t.fontSize = want;
            t.resizeTextForBestFit = want > size;
            t.resizeTextMinSize = size;
            t.resizeTextMaxSize = want;
        }

        /// <summary>
        /// Turns <paramref name="view"/> into a vertical scroll view (masked, dragged by any child) and returns a fresh
        /// content rect laid out like the view itself: children placed from its top-left corner land where they would
        /// in the view. Call <see cref="ScrollHeight"/> once they're all in.
        /// </summary>
        public static RectTransform Scroller(RectTransform view)
        {
            var sr = view.GetComponent<ScrollRect>();
            if (sr == null)
            {
                view.gameObject.AddComponent<RectMask2D>();
                // Something under the finger to drag by between the cards.
                var hit = view.gameObject.AddComponent<Image>();
                hit.color = new Color(0, 0, 0, 0);
                sr = view.gameObject.AddComponent<ScrollRect>();
                sr.horizontal = false; sr.vertical = true; sr.movementType = ScrollRect.MovementType.Elastic;
                sr.inertia = true; sr.scrollSensitivity = 30; sr.viewport = view;
            }
            var content = Rect("Content", view);
            content.anchorMin = new Vector2(0, 1); content.anchorMax = new Vector2(1, 1); content.pivot = new Vector2(0.5f, 1);
            content.anchoredPosition = Vector2.zero; content.sizeDelta = new Vector2(0, view.rect.height);
            sr.content = content;
            sr.velocity = Vector2.zero;
            return content;
        }

        /// <summary>Sets how far a <see cref="Scroller"/> content runs (never shorter than its view).</summary>
        public static void ScrollHeight(RectTransform content, float height)
        {
            var view = (RectTransform)content.parent;
            content.sizeDelta = new Vector2(0, Mathf.Max(height, view.rect.height));
        }

        public static Text Label(string name, Transform parent, string text, int size, Color color, TextAnchor align = TextAnchor.MiddleLeft, bool bold = true)
        {
            var rt = Rect(name, parent);
            var t = rt.gameObject.AddComponent<Text>();
            t.font = bold ? Bold : Body;
            t.fontStyle = FontStyle.Normal;
            SetSize(t, size);
            t.color = color;
            t.alignment = align;
            t.text = text;
            t.raycastTarget = false;
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            return t;
        }

        /// <summary>Text with a dark outline so it reads over the bright beach.</summary>
        public static Text Outlined(Text t, float px = 2.5f)
        {
            var o = t.gameObject.AddComponent<Outline>();
            o.effectColor = new Color(0, 0, 0, 0.75f);
            o.effectDistance = new Vector2(px, -px);
            return t;
        }

        // ------------------------------------------------------------------ Last Tide's own kit (Tools/art/ui_kit.py)

        static readonly System.Collections.Generic.Dictionary<string, Sprite> _kit = new System.Collections.Generic.Dictionary<string, Sprite>();

        /// <summary>A sprite of the interface kit (canvas, frame, button, close, card), or null if it isn't there.</summary>
        public static Sprite Kit(string id)
        {
            if (!_kit.TryGetValue(id, out var sp)) _kit[id] = sp = Resources.Load<Sprite>("UI/Kit/" + id);
            return sp;
        }

        /// <summary>Dresses a full-screen panel: tarred sailcloth inside a driftwood frame with brass corners. The
        /// panel keeps its own transparency (a dimmed overlay stays see-through).</summary>
        public static void Sheet(RectTransform panel)
        {
            var img = panel.GetComponent<Image>();
            var canvas = Kit("canvas");
            if (img != null && canvas != null)
            {
                float a = img.color.a;
                img.sprite = canvas; img.type = Image.Type.Tiled; img.pixelsPerUnitMultiplier = 1.4f;
                img.color = new Color(1, 1, 1, a);
            }
            var frame = Kit("frame");
            if (frame != null)
            {
                var f = Img("Frame", panel, frame, Color.white);
                f.type = Image.Type.Sliced; f.fillCenter = false; f.raycastTarget = false;
                f.rectTransform.Fill();
                f.transform.SetAsFirstSibling();
            }
        }

        /// <summary>An inner card (a tile, a row): darker canvas with a thin brass edge, tinted by <paramref name="tint"/>.</summary>
        public static Image Card(string name, Transform parent, Color tint)
        {
            var sp = Kit("card");
            var img = Img(name, parent, sp ?? Round, tint);
            return img;
        }

        /// <summary>A sand tile in a wooden rim: what every item picture lies on. Tint it for picked, in hand, locked.</summary>
        public static Image Slot(string name, Transform parent) { return Slot(name, parent, Color.white); }
        public static Image Slot(string name, Transform parent, Color tint) { return Img(name, parent, Kit("slot") ?? Round, tint); }
        public static readonly Color Picked = new Color(1f, 0.8f, 0.36f), InHand = new Color(0.68f, 1f, 0.6f), Faded = new Color(0.5f, 0.56f, 0.56f);

        /// <summary>The wooden sign with a screen's name, at its top left.</summary>
        public static Image Title(RectTransform panel, string text, float x = 60, float width = 560)
        {
            var sign = Img("Title", panel, Kit("plank") ?? Round, Color.white);
            sign.rectTransform.Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(x, -14), new Vector2(width, 92));
            var t = Outlined(Label("T", sign.transform, text, 46, new Color(1f, 0.93f, 0.78f), TextAnchor.MiddleCenter), 2f);
            t.rectTransform.Fill(); t.rectTransform.offsetMin = new Vector2(44, 6); t.rectTransform.offsetMax = new Vector2(-44, 0);
            return sign;
        }

        public static Button Button(string name, Transform parent, string text, Color color, System.Action onClick, int size = 34)
        {
            // Every panel's close is the same round brass X (it was an "X" here, an "X" and a sideways CLOSE there).
            if (name == "Close" && text == "X" && Kit("close") != null)
            {
                var ci = Img(name, parent, Kit("close"), Color.white);
                ci.raycastTarget = true; ci.preserveAspect = true;
                var cb = ci.gameObject.AddComponent<Button>();
                var cc = cb.colors; cc.pressedColor = new Color(0.8f, 0.8f, 0.8f); cb.colors = cc;
                cb.onClick.AddListener(() => { Sfx.Play("click"); onClick(); });
                return cb;
            }
            var kitButton = color.a > 0.01f ? Kit("button") : null;
            var img = Img(name, parent, kitButton ?? Round, color);
            img.raycastTarget = true;
            var b = img.gameObject.AddComponent<Button>();
            var colors = b.colors;
            colors.pressedColor = new Color(0.8f, 0.8f, 0.8f);
            colors.disabledColor = new Color(0.38f, 0.38f, 0.38f, 0.5f);   // clearly off (it read as nearly on)
            b.colors = colors;
            b.onClick.AddListener(() => { Sfx.Play("click"); onClick(); });
            if (!string.IsNullOrEmpty(text))
            {
                var t = Label("Text", img.transform, text, size, Color.white, TextAnchor.MiddleCenter);
                t.rectTransform.Fill(6);
                Outlined(t, 1.5f);
            }
            return b;
        }

        /// <summary>An item picture: the art if there is some, else a coloured disc with the initial. Unless it is part of a
        /// button (or tip is false), tapping it shows the item's description.</summary>
        public static void ItemIcon(Transform parent, string id, float size, bool tip = true)
        {
            var art = ItemArt(id) ?? ModelIcons.Item(id);
            if (art != null)
            {
                var img = Img("Icon", parent, art, Color.white);
                img.preserveAspect = true;
                img.rectTransform.Place(new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(size, size));
                if (tip) Tappable(img, id);
                return;
            }
            var disc = Img("Icon", parent, Circle, ItemColor(id));
            disc.rectTransform.Place(new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(size * 0.8f, size * 0.8f));
            var name = Content(id);
            var t = Label("Initial", disc.transform, name.Substring(0, 1), Mathf.RoundToInt(size * 0.42f), Color.white, TextAnchor.MiddleCenter);
            t.rectTransform.Fill();
            Outlined(t, 1.5f);
            if (tip) Tappable(disc, id);
        }

        /// <summary>A picture that isn't part of a button shows the item's description when tapped.</summary>
        static void Tappable(Image img, string id)
        {
            if (id == "doubloon" || img.GetComponentInParent<Button>() != null) return;
            img.raycastTarget = true;
            img.gameObject.AddComponent<ItemTipTarget>().Id = id;
        }

        static string Content(string id) { return LastTide.Core.Content.NameOf(id); }
    }
}
