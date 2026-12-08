using System.Collections.Generic;
using UnityEngine;

namespace LastTide.Game
{
    /// <summary>What the player controller needs from a body: hold a tool, take a pose.</summary>
    public interface IRig
    {
        void Hold(string id);
        void Pose(float walk, float move, Act act, float actPhase, float swing);
    }

    /// <summary>
    /// The castaway: the realistic cast member (Resources/Models/Cast/castaway, moved by the shared humanoid clips:
    /// walk, jog, sprint, crouch-walk when sneaking, kneel to build) or else the AI-made one
    /// (Resources/Models/People/survivor, Walk and Idle). The work poses (chop, mine, gather, drink, rest, strike) are
    /// laid over the clips by aiming the arm, spine and leg bones in LateUpdate; aiming by direction works whatever
    /// axes the rig's bones use.
    /// </summary>
    public sealed class SurvivorArt : MonoBehaviour, IRig
    {
        HumanMotion _human;
        Transform _model, _hips, _spine, _spineLow, _neck, _armL, _foreL, _handL, _armR, _foreR, _handR, _legL, _shinL, _footL, _legR, _shinR, _footR, _head;
        Animation _anim;
        GameObject _held;
        string _heldId;
        float _walk, _move, _phase, _swing = -1;
        Act _act;
        Vector3 _hipsRest;
        /// <summary>Crouched, sneaking.</summary>
        public bool Sneak;

        public static SurvivorArt TryCreate(Transform parent)
        {
            if (ModelRegistry.Prefab(ModelRegistry.Cast, "castaway") != null)
            {
                var cast = ModelRegistry.Spawn(ModelRegistry.Cast, "castaway", parent);
                var h = HumanMotion.Attach(cast, true);
                if (h != null)
                {
                    var c = cast.AddComponent<SurvivorArt>();
                    c._human = h;
                    c._model = cast.transform;
                    var an = h.Animator;
                    c._hips = an.GetBoneTransform(HumanBodyBones.Hips);
                    c._spine = an.GetBoneTransform(HumanBodyBones.Chest) ?? an.GetBoneTransform(HumanBodyBones.Spine);
                    c._head = an.GetBoneTransform(HumanBodyBones.Head);
                    c._neck = an.GetBoneTransform(HumanBodyBones.Neck);
                    c._spineLow = an.GetBoneTransform(HumanBodyBones.Spine);
                    c._armL = an.GetBoneTransform(HumanBodyBones.LeftUpperArm); c._foreL = an.GetBoneTransform(HumanBodyBones.LeftLowerArm); c._handL = an.GetBoneTransform(HumanBodyBones.LeftHand);
                    c._armR = an.GetBoneTransform(HumanBodyBones.RightUpperArm); c._foreR = an.GetBoneTransform(HumanBodyBones.RightLowerArm); c._handR = an.GetBoneTransform(HumanBodyBones.RightHand);
                    c._legL = an.GetBoneTransform(HumanBodyBones.LeftUpperLeg); c._shinL = an.GetBoneTransform(HumanBodyBones.LeftLowerLeg); c._footL = an.GetBoneTransform(HumanBodyBones.LeftFoot);
                    c._legR = an.GetBoneTransform(HumanBodyBones.RightUpperLeg); c._shinR = an.GetBoneTransform(HumanBodyBones.RightLowerLeg); c._footR = an.GetBoneTransform(HumanBodyBones.RightFoot);
                    foreach (var r in cast.GetComponentsInChildren<SkinnedMeshRenderer>()) { r.updateWhenOffscreen = true; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On; }
                    h.Loop("Idle_Loop");
                    return c;
                }
                Destroy(cast);
            }
            var go = ModelRegistry.Spawn(ModelRegistry.People, "survivor", parent);
            if (go == null) return null;
            var a = go.AddComponent<SurvivorArt>();
            a._model = go.transform;
            a._anim = go.GetComponent<Animation>();
            a._hips = Find(go, "Hips"); a._spine = Find(go, "Spine02"); a._head = Find(go, "Head");
            a._armL = Find(go, "LeftArm"); a._foreL = Find(go, "LeftForeArm"); a._handL = Find(go, "LeftHand");
            a._armR = Find(go, "RightArm"); a._foreR = Find(go, "RightForeArm"); a._handR = Find(go, "RightHand");
            a._legL = Find(go, "LeftUpLeg"); a._shinL = Find(go, "LeftLeg"); a._footL = Find(go, "LeftFoot");
            a._legR = Find(go, "RightUpLeg"); a._shinR = Find(go, "RightLeg"); a._footR = Find(go, "RightFoot");
            if (a._hips == null || a._armR == null || a._anim == null) { Destroy(go); return null; }
            a._hipsRest = a._hips.localPosition;
            foreach (AnimationState s in a._anim) s.wrapMode = WrapMode.Loop;
            a._anim.Play("Idle");
            foreach (var r in go.GetComponentsInChildren<SkinnedMeshRenderer>()) { r.updateWhenOffscreen = true; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On; }
            return a;
        }

        // Legacy animation stops when the castaway is hidden behind the map; start it again on return.
        void OnEnable()
        {
            if (_anim == null) return;
            _anim.Stop();
            _anim.Play("Idle");
        }

        static Transform Find(GameObject go, string name)
        {
            foreach (var t in go.GetComponentsInChildren<Transform>()) if (t.name == name) return t;
            return null;
        }

        public void Hold(string id)
        {
            if (id == _heldId) return;
            _heldId = id;
            if (_held != null) Destroy(_held);
            _held = null;
            if (string.IsNullOrEmpty(id)) return;
            _held = HeldScan(id, transform.parent);   // scanned tools and weapons first
            if (_held != null) { Trail(id); return; }
            string kit = id == "hatchet" ? "tool_axe" : id == "pickaxe" ? "tool_pickaxe" : id == "hammer" ? "tool_hammer" : null;
            if (kit != null && ModelRegistry.Has(ModelRegistry.Free, kit))
            {
                // Kit tools lie along their length; stand them on end so the handle runs up +Y from the grip.
                _held = new GameObject("Held " + id);
                _held.transform.SetParent(transform.parent, false);
                var t = ModelRegistry.Spawn(ModelRegistry.Free, kit, _held.transform);
                var b = ModelRegistry.RendererBounds(t);
                t.transform.localRotation = Quaternion.Euler(0, 0, 0) * t.transform.localRotation;
                return;
            }
            var mb = Models.Held(id);
            if (mb.VertexCount == 0) return;
            _held = mb.ToObject("Held " + id, transform.parent);
        }

        TrailRenderer _trail;

        /// <summary>A pale streak from the head of a weapon or tool while it swings (none for the hammer).</summary>
        void Trail(string id)
        {
            _trail = null;
            if (id == "hammer" || Materials.Additive == null) return;
            var b = ModelRegistry.RendererBounds(_held);
            var tip = new GameObject("Trail").transform;
            tip.SetParent(_held.transform, false);
            float top = _held.transform.InverseTransformPoint(b.center).y + b.extents.y * 0.75f;
            tip.localPosition = new Vector3(0, top, 0);
            _trail = tip.gameObject.AddComponent<TrailRenderer>();
            _trail.sharedMaterial = Materials.Additive;
            _trail.time = 0.14f;
            _trail.minVertexDistance = 0.04f;
            _trail.widthCurve = new AnimationCurve(new Keyframe(0, 0.16f), new Keyframe(1, 0));
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(new Color(1f, 0.97f, 0.88f), 0), new GradientColorKey(new Color(0.8f, 0.85f, 0.9f), 1) },
                      new[] { new GradientAlphaKey(0.55f, 0), new GradientAlphaKey(0, 1) });
            _trail.colorGradient = g;
            _trail.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _trail.receiveShadows = false;
            _trail.emitting = false;
        }

        /// <summary>
        /// A scanned tool or weapon made ready for the hand: stood along +Y by its own shape (its longest side is the
        /// handle, the wider end is the head and goes up), the head's weight turned toward +Z (an axe's bit, a blade's
        /// edge), scaled to length, and set so the grip is at the origin. Null when there's no scan for it.
        /// </summary>
        static GameObject HeldScan(string id, Transform parent)
        {
            // scan, length (m), how far up from the butt the hand closes
            string scan; float length, grip;
            switch (id)
            {
                case "hatchet": case "iron_hatchet": scan = "wooden_axe"; length = 0.72f; grip = 0.12f; break;
                case "pickaxe": case "iron_pickaxe": scan = "held_pickaxe"; length = 0.8f; grip = 0.12f; break;
                case "hammer": scan = "wooden_hammer_01"; length = 0.42f; grip = 0.08f; break;
                case "spear": scan = "held_spear"; length = 1.85f; grip = 0.45f; break;
                case "harpoon": scan = "held_harpoon"; length = 1.9f; grip = 0.45f; break;
                case "cutlass": scan = "wooden_handle_saber"; length = 0.95f; grip = 0.09f; break;
                case "club": scan = "held_club"; length = 0.85f; grip = 0.12f; break;
                default: return null;
            }
            if (ModelRegistry.Prefab(ModelRegistry.Scan, scan) == null) return null;
            var held = new GameObject("Held " + id);
            var model = ModelRegistry.Spawn(ModelRegistry.Scan, scan, held.transform);
            // Its points, in the holder's space.
            var pts = new List<Vector3>();
            foreach (var mf in model.GetComponentsInChildren<MeshFilter>())
            {
                if (mf.sharedMesh == null) continue;
                var vs = mf.sharedMesh.vertices;
                int step = Mathf.Max(1, vs.Length / 600);
                for (int i = 0; i < vs.Length; i += step) pts.Add(mf.transform.TransformPoint(vs[i]));
            }
            if (pts.Count < 4) { Destroy(held); return null; }
            Vector3 lo = pts[0], hi = pts[0];
            foreach (var p in pts) { lo = Vector3.Min(lo, p); hi = Vector3.Max(hi, p); }
            var ext = hi - lo;
            int k = ext.x >= ext.y && ext.x >= ext.z ? 0 : ext.y >= ext.z ? 1 : 2;      // the handle's axis
            float mid = (lo[k] + hi[k]) / 2;
            // Which end is the head: the half that spreads wider across the handle.
            var c = (lo + hi) / 2;
            float spreadLo = 0, spreadHi = 0;
            foreach (var p in pts)
            {
                var d = p - c; d[k] = 0;
                if (p[k] < mid) spreadLo = Mathf.Max(spreadLo, d.magnitude); else spreadHi = Mathf.Max(spreadHi, d.magnitude);
            }
            var axis = Vector3.zero; axis[k] = spreadHi >= spreadLo ? 1 : -1;
            // A spear's point is slimmer than its butt binding, and the cutlass's knuckle guard is wider than its blade,
            // so the wider-end rule picks the wrong end for those (he held the cutlass by its tip).
            if (id == "spear" || id == "harpoon" || id == "cutlass") axis = -axis;
            // Where the head leans (the bit, the edge): the mean offset of the head half from the handle's line.
            var lean = Vector3.zero; int n = 0;
            foreach (var p in pts)
                if ((p[k] - mid) * axis[k] > (hi[k] - lo[k]) * 0.2f) { var d = p - c; d[k] = 0; lean += d; n++; }
            if (n > 0) lean /= n;
            if (lean.magnitude < ext[k] * 0.01f) { lean = Vector3.zero; lean[(k + 1) % 3] = 1; }   // symmetric (a spear): any side
            // The axe scan's heavy poll outweighs its thin bit, so the mean points the bit the wrong way (it stood up).
            if (scan == "wooden_axe") lean = -lean;
            var turn = Quaternion.Inverse(Quaternion.LookRotation(lean.normalized, axis));
            model.transform.rotation = turn * model.transform.rotation;
            model.transform.position = turn * (model.transform.position - c);
            float s = length / Mathf.Max(0.01f, ext[k]);
            model.transform.localScale *= s;
            model.transform.position *= s;
            model.transform.position += Vector3.up * (length / 2 - grip + 0.14f);   // PlaceHeld puts the fist 0.14 above the origin
            held.transform.SetParent(parent, false);
            return held;
        }

        public void Pose(float walk, float move, Act act, float actPhase, float swing)
        {
            _walk = walk; _move = move; _act = act; _phase = actPhase; _swing = swing;
            if (_human != null) { PoseHuman(); return; }
            // Clips: walk while moving (stride speed follows the stick), idle otherwise; work poses override on top.
            bool walking = move > 0.08f && act == Act.None;
            var clip = walking ? "Walk" : "Idle";
            if (!_anim.IsPlaying(clip)) _anim.CrossFade(clip, 0.18f);
            if (walking) _anim["Walk"].speed = Mathf.Lerp(0.6f, 1.35f, move);
        }

        /// <summary>Clip by gait: walk, jog or sprint by ground speed (crouch-walk when sneaking), kneel to build.</summary>
        void PoseHuman()
        {
            float v = _move * Player.Speed * (Sneak ? 0.55f : 1f);
            if (_act == Act.Build) { _human.Loop("Fixing_Kneeling", 1.1f, 0.25f); return; }
            if (_act == Act.Gather || _act == Act.Drink) { _human.Loop("Crouch_Idle_Loop", 1, 0.25f); return; }
            if (_act != Act.None) { _human.Loop("Idle_Loop", 1, 0.2f); return; }
            if (_move <= 0.08f) { _human.Loop(Sneak ? "Crouch_Idle_Loop" : "Idle_Loop", 1, 0.2f); return; }
            // Each clip played at the rate its planted foot keeps pace with the ground (measured stride speeds:
            // crouch 0.8, walk 1.0, jog 2.3, sprint 3.2 m/s), so the feet stay put instead of skating.
            if (Sneak) _human.Loop("Crouch_Fwd_Loop", Mathf.Clamp(v / 0.8f, 0.6f, 2.2f), 0.18f);
            else if (v < 1.5f) _human.Loop("Walk_Loop", Mathf.Clamp(v / 1.0f, 0.55f, 1.5f), 0.18f);
            else if (v < 3.4f) _human.Loop("Jog_Fwd_Loop", Mathf.Clamp(v / 2.3f, 0.65f, 1.5f), 0.18f);
            else _human.Loop("Sprint_Loop", Mathf.Clamp(v / 3.2f, 1.0f, 1.75f), 0.18f);
        }

        void LateUpdate()
        {
            var root = transform.parent;
            if (_human == null) _hips.localPosition = _hipsRest;
            if (Sneak && _human == null)
            {
                _hips.position += Vector3.down * 0.28f;
                Twist(_spine, 0, 28);
                Aim(_armR, _foreR, new Vector3(0.25f, -0.6f, 0.7f));
                Aim(_armL, _foreL, new Vector3(-0.25f, -0.6f, 0.7f));
            }
            // Head up. The shared clips nod this rig's neck 60-90° forward (retargeted from a skeleton whose neck
            // sits differently), so he walked and stood staring at his chest, hunched. Stand the neck up, leaning
            // a little forward, more when crouched over work or sneaking. On the move the clips also bend his back
            // 20-30° over: straighten it to a walker's lean (a runner's a little more).
            if (_human != null)
            {
                if (_spineLow != null && !Sneak && _act == Act.None)
                {
                    var body = transform.parent;
                    var d = _neck.position - _spineLow.position;
                    float now = Mathf.Atan2(Vector3.Dot(d, body.forward), Vector3.Dot(d, body.up)) * Mathf.Rad2Deg;
                    float want = Mathf.Lerp(4, 13, Mathf.InverseLerp(1.5f, 5.4f, _move * Player.Speed));
                    float w = Mathf.Clamp01(_move * 5);
                    if (now > want) _spineLow.rotation = Quaternion.AngleAxis((want - now) * w, body.right) * _spineLow.rotation;
                }
                bool low = Sneak || _act == Act.Gather || _act == Act.Drink || _act == Act.Build;
                Aim(_neck, _head, new Vector3(0, 1, low ? 0.55f : 0.18f));
            }
            float p = _phase;
            _uncock = 0.35f;   // at rest the tool hangs forward and a little down from the fist
            switch (_act)
            {
                case Act.Chop:
                {
                    float t = Mathf.Repeat(p, 1f);
                    float up = t < 0.6f ? Mathf.SmoothStep(0, 1, t / 0.6f) : 1 - Mathf.SmoothStep(0, 1, (t - 0.6f) / 0.25f);
                    _uncock = 1 - up;
                    Twist(_spine, Mathf.Lerp(30, -25, up), 8);
                    Aim(_armR, _foreR, Vector3.Lerp(new Vector3(-0.2f, -0.3f, 1f), new Vector3(0.6f, 0.9f, -0.3f), up));
                    Aim(_foreR, _handR, Vector3.Lerp(new Vector3(-0.4f, -0.2f, 1f), new Vector3(0.2f, 1f, -0.5f), up));
                    Aim(_armL, _foreL, Vector3.Lerp(new Vector3(0.1f, -0.3f, 1f), new Vector3(0.4f, 0.6f, 0.2f), up));
                    Aim(_foreL, _handL, Vector3.Lerp(new Vector3(0.5f, -0.2f, 1f), new Vector3(0.6f, 0.8f, -0.2f), up));
                    break;
                }
                case Act.Mine:
                {
                    float t = Mathf.Repeat(p, 1f);
                    float up = t < 0.55f ? Mathf.SmoothStep(0, 1, t / 0.55f) : 1 - Mathf.SmoothStep(0, 1, (t - 0.55f) / 0.2f);
                    _uncock = 1 - up;
                    Twist(_spine, 0, Mathf.Lerp(28, -6, up));
                    var a = Vector3.Lerp(new Vector3(0, -0.5f, 1f), new Vector3(0, 1f, -0.25f), up);
                    Aim(_armR, _foreR, a + Vector3.right * 0.12f); Aim(_foreR, _handR, a);
                    Aim(_armL, _foreL, a - Vector3.right * 0.12f); Aim(_foreL, _handL, a + Vector3.right * 0.2f);
                    break;
                }
                case Act.Gather:
                case Act.Build:
                case Act.Drink:
                {
                    if (_human != null && _act == Act.Build) break; // kneels and works in the clip
                    if (_human == null) Crouch(0.42f);
                    float w = Mathf.Sin(p * Mathf.PI * 2 * (_act == Act.Build ? 2f : 1f));
                    Twist(_spine, 0, 35);
                    if (_act == Act.Drink)
                    {
                        float t = Mathf.PingPong(p * 2, 1);
                        var d = Vector3.Lerp(new Vector3(0, -0.6f, 1f), new Vector3(0, 0.3f, 1f), t);
                        Aim(_armR, _foreR, d + Vector3.right * 0.3f); Aim(_foreR, _handR, new Vector3(-0.4f, 1, 0.5f));
                        Aim(_armL, _foreL, d - Vector3.right * 0.3f); Aim(_foreL, _handL, new Vector3(0.4f, 1, 0.5f));
                    }
                    else
                    {
                        Aim(_armR, _foreR, new Vector3(0.25f, -0.8f + w * 0.3f, 0.8f)); Aim(_foreR, _handR, new Vector3(0, -0.9f + w * 0.4f, 0.6f));
                        Aim(_armL, _foreL, new Vector3(-0.25f, -0.8f - w * 0.25f, 0.8f)); Aim(_foreL, _handL, new Vector3(0, -0.9f - w * 0.3f, 0.6f));
                    }
                    break;
                }
                case Act.Rest:
                {
                    // Sitting with the knees up, arms resting on them.
                    _hips.position += Vector3.down * 0.55f;
                    Aim(_legL, _shinL, new Vector3(-0.15f, 0.25f, 1f)); Aim(_shinL, _footL, new Vector3(0, -1f, 0.15f));
                    Aim(_legR, _shinR, new Vector3(0.15f, 0.25f, 1f)); Aim(_shinR, _footR, new Vector3(0, -1f, 0.15f));
                    Twist(_spine, 0, -8 + Mathf.Sin(Time.time) * 2);
                    Aim(_armL, _foreL, new Vector3(-0.2f, -0.5f, 0.8f)); Aim(_armR, _foreR, new Vector3(0.2f, -0.5f, 0.8f));
                    break;
                }
            }
            if (_swing >= 0)
            {
                // Overhead strike with the right arm.
                float up = _swing < 0.4f ? _swing / 0.4f : _swing < 0.6f ? 1 - (_swing - 0.4f) / 0.2f : 0;
                float down = _swing >= 0.4f && _swing < 0.75f ? Mathf.Sin((_swing - 0.4f) / 0.35f * Mathf.PI) : 0;
                _uncock = 1 - up;
                Twist(_spine, 20 * up - 15 * down, 18 * down);
                var a = Vector3.Lerp(new Vector3(0.1f, -0.2f, 1f), new Vector3(0.5f, 1f, -0.3f), up);
                Aim(_armR, _foreR, a); Aim(_foreR, _handR, a + Vector3.up * 0.3f * up);
            }
            PlaceHeld();
        }

        /// <summary>Lowers the hips and bends the legs into a squat.</summary>
        void Crouch(float drop)
        {
            _hips.position += Vector3.down * drop;
            Aim(_legL, _shinL, new Vector3(-0.2f, -0.35f, 1f)); Aim(_shinL, _footL, new Vector3(-0.05f, -1f, -0.35f));
            Aim(_legR, _shinR, new Vector3(0.25f, -0.9f, 0.45f)); Aim(_shinR, _footR, new Vector3(0.05f, -0.55f, -1f));
        }

        /// <summary>Turns a bone about the character's up axis (yaw) and right axis (lean forward).</summary>
        void Twist(Transform bone, float yaw, float lean)
        {
            if (bone == null) return;
            var root = transform.parent;
            bone.rotation = Quaternion.AngleAxis(yaw, root.up) * Quaternion.AngleAxis(lean, root.right) * bone.rotation;
        }

        /// <summary>Rotates <paramref name="bone"/> so it points from itself toward <paramref name="child"/> along a
        /// direction given in the character's space (+Z forward, +Y up, +X right).</summary>
        void Aim(Transform bone, Transform child, Vector3 dir)
        {
            if (bone == null || child == null) return;
            var cur = child.position - bone.position;
            var want = transform.parent.TransformDirection(dir.normalized);
            if (cur.sqrMagnitude < 1e-6f) return;
            bone.rotation = Quaternion.FromToRotation(cur, want) * bone.rotation;
        }

        /// <summary>
        /// The tool sits in the right fist. With the wrist cocked (raised to strike) the handle runs square to the
        /// forearm, back over the shoulder; as the blow lands the wrist straightens and the handle swings out along the
        /// forearm, so the axe's bit or the pick's point meets the tree or rock instead of standing up in the fists.
        /// </summary>
        void PlaceHeld()
        {
            if (_held == null || _handR == null) return;
            var fore = (_handR.position - _foreR.position).normalized;
            var right = transform.parent.right;
            var square = Vector3.Cross(fore, right);
            if (square.sqrMagnitude < 1e-4f) square = transform.parent.forward;
            square.Normalize();
            float a = Mathf.Lerp(0, 78, _uncock) * Mathf.Deg2Rad;
            var shaft = (square * Mathf.Cos(a) + fore * Mathf.Sin(a)).normalized;
            var bit = Vector3.Cross(right, shaft);
            if (bit.sqrMagnitude < 1e-4f) bit = fore;
            // Tools are built with the handle along +Y from the grip and the head (bit, edge) toward +Z.
            var rot = Quaternion.LookRotation(bit.normalized, shaft);
            // On the move with nothing to do, carry it upright beside the body, leaning back a little: held square to
            // the forearm, the jog's arm swing swept a cutlass through the legs at every stride.
            bool carry = _move > 0.08f && _act == Act.None && _swing < 0;
            _carry = Mathf.MoveTowards(_carry, carry ? 1 : 0, Time.deltaTime * 5f);
            if (_carry > 0)
            {
                var body = transform.parent;
                var flat = Vector3.ProjectOnPlane(body.forward, Vector3.up).normalized;
                var lean = (Vector3.up - flat * 0.5f).normalized;                  // tip back over the shoulder
                var upright = Quaternion.LookRotation(Vector3.Cross(Vector3.Cross(Vector3.up, flat), lean), lean);
                rot = Quaternion.Slerp(rot, upright, Mathf.SmoothStep(0, 1, _carry));
            }
            _held.transform.rotation = rot;
            _held.transform.position = _handR.position + fore * 0.04f - (rot * Vector3.up) * 0.14f;
            if (_trail != null) _trail.emitting = _swing >= 0.12f && _swing <= 0.62f;   // the fast part of the blow
        }

        float _carry, _uncock;
    }

    /// <summary>The AI-made boar (Resources/Models/Animals/boar) with its Walk clip; strikes and falls by tilting the model.</summary>
    public sealed class BoarArt
    {
        public Transform Model;
        Animation _anim;
        public const float Scale = 1.35f;

        public static BoarArt TryCreate(Transform parent)
        {
            var go = ModelRegistry.Spawn(ModelRegistry.Animals, "boar", parent);
            if (go == null) return null;
            var a = new BoarArt { Model = go.transform, _anim = go.GetComponent<Animation>() };
            go.transform.localScale *= Scale;
            if (a._anim != null) { foreach (AnimationState s in a._anim) s.wrapMode = WrapMode.Loop; a._anim.Play("Walk"); }
            foreach (var r in go.GetComponentsInChildren<SkinnedMeshRenderer>()) r.updateWhenOffscreen = true;
            return a;
        }

        public void Pose(float move, float attack, float dead)
        {
            if (_anim != null && _anim["Walk"] != null) _anim["Walk"].speed = dead > 0 ? 0 : Mathf.Clamp(move * 1.4f, 0.05f, 2.4f);
            // Head-down lunge and toss when it strikes; rolls onto its side when it dies.
            float lunge = attack >= 0 ? Mathf.Sin(attack * Mathf.PI) : 0;
            Model.localRotation = Quaternion.Euler(lunge * 14, 0, dead * 88);
            Model.localPosition = new Vector3(0, dead * 0.25f, lunge * 0.35f);
        }
    }
}
