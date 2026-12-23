using System;
using System.Collections.Generic;
using System.Linq;
using Posht.Core;
using Posht.Gameplay.NPC;
using Posht.Graphics;
using UnityEngine;
using UnityEngine.LowLevel;
using UnityEngine.Rendering;

namespace Posht.App
{
    /// <summary>
    /// Фильм: постановка. Живые лица (взгляд в камеру, улыбка, моргание), танец с руками по позам, рой бумажных фонариков,
    /// пылинки в лучах, прохожие для кадра. Позы костей меняются в своём шаге цикла Unity — после всех LateUpdate и до скиннинга.
    /// </summary>
    public sealed partial class Trailer
    {
        // ------------------------------------------------------------------ шаг после анимации
        struct FilmLateStep { }
        readonly List<Action> _late = new();

        void HookLate()
        {
            var root = UnityEngine.LowLevel.PlayerLoop.GetCurrentPlayerLoop();
            for (int i = 0; i < root.subSystemList.Length; i++)
            {
                if (root.subSystemList[i].type != typeof(UnityEngine.PlayerLoop.PreLateUpdate)) continue;
                var l = root.subSystemList[i].subSystemList.ToList();
                l.Add(new PlayerLoopSystem { type = typeof(FilmLateStep), updateDelegate = () => { if (this) for (int k = 0; k < _late.Count; k++) _late[k](); } });
                root.subSystemList[i].subSystemList = l.ToArray();
            }
            UnityEngine.LowLevel.PlayerLoop.SetPlayerLoop(root);
        }

        float Sec => _frame / (float)Fps;
        static float Hash(int i, int s) { unchecked { uint h = (uint)(i * 374761393 + s * 668265263 + 7); h = (h ^ (h >> 13)) * 1274126177; h ^= h >> 16; return h / 4294967296f; } }
        static float Hash(int i, int s, float a, float b) => Mathf.Lerp(a, b, Hash(i, s));

        /// <summary>Поза покоя кости в осях тела — из позы привязки кожи: анимация, в которой модель застали, на неё не влияет.</summary>
        static bool RestOf(Animator an, Transform bone, out Vector3 pos, out Quaternion rot)
        {
            pos = default; rot = Quaternion.identity; if (!bone) return false;
            foreach (var r in an.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (!r.sharedMesh) continue;
                int k = Array.IndexOf(r.bones, bone); var bp = r.sharedMesh.bindposes;
                if (k < 0 || k >= bp.Length) continue;
                var m = an.transform.worldToLocalMatrix * r.transform.localToWorldMatrix * bp[k].inverse;
                pos = m.GetColumn(3); rot = m.rotation; return true;
            }
            return false;
        }

        // ------------------------------------------------------------------ живое лицо
        /// <summary>Человек в кадре: голова и шея поворачиваются к цели, губы и брови — по секундам плана. Игровая мимика на это время выключена.</summary>
        sealed class Live
        {
            public readonly Transform Body, Head, Neck, Chest;
            public readonly Animator An;
            readonly List<(SkinnedMeshRenderer r, int[] s)> _f = new();
            readonly FaceAnimator _game;
            public Func<Vector3?> Look; public Func<float, float> Smile = _ => 0.5f, Brow = _ => 0f, Weight = _ => 1f;
            public Func<float, float> Nod = _ => 0f;
            /// <summary>Hold — насколько голова слушается нас, а не анимацию; Open — насколько веки открыты шире обычного.</summary>
            public float Tilt, MaxYaw = 64f, MaxPitch = 26f, Rate = 7f, Seed, Hold = 0.6f, Open = 0.30f;
            float _yaw, _pitch; bool _set, _abs; Quaternion _rest;
            static readonly string[] Names = { "Blink", "Smile", "Surprise" };

            public Live(Transform root)
            {
                An = root ? root.GetComponentInChildren<Animator>() : null;
                if (!An) return;
                Body = An.transform; _game = An.GetComponent<FaceAnimator>();
                if (_game) _game.enabled = false;
                if (An.isHuman) { Head = An.GetBoneTransform(HumanBodyBones.Head); Neck = An.GetBoneTransform(HumanBodyBones.Neck); Chest = An.GetBoneTransform(HumanBodyBones.Chest) ?? An.GetBoneTransform(HumanBodyBones.Spine); }
                _abs = Head && RestOf(An, Head, out _, out _rest);
                foreach (var r in An.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                {
                    if (!r.sharedMesh || r.sharedMesh.blendShapeCount == 0) continue;
                    var s = new int[Names.Length];
                    for (int i = 0; i < s.Length; i++)
                    {
                        s[i] = -1;
                        for (int k = 0; k < r.sharedMesh.blendShapeCount; k++) if (r.sharedMesh.GetBlendShapeName(k).EndsWith(Names[i])) { s[i] = k; break; }
                    }
                    // прежняя эмоция осталась на лице — убираем все формы
                    for (int k = 0; k < r.sharedMesh.blendShapeCount; k++) r.SetBlendShapeWeight(k, 0f);
                    _f.Add((r, s));
                }
            }

            public void Restore() { if (_game) _game.enabled = true; }

            public void Step(float sec, float dt)
            {
                if (!Head) return;
                var p = Look?.Invoke();
                float wy = 0f, wp = 0f, w = Weight(sec);
                if (p.HasValue)
                {
                    var d = p.Value - (Head.position + Vector3.up * 0.06f); var flat = new Vector3(d.x, 0f, d.z);
                    wy = Mathf.Clamp(Vector3.SignedAngle(Body.forward, flat, Vector3.up), -MaxYaw, MaxYaw);
                    wp = Mathf.Clamp(Mathf.Atan2(d.y, flat.magnitude) * Mathf.Rad2Deg, -MaxPitch, MaxPitch);
                }
                float k = _set ? 1f - Mathf.Exp(-Rate * dt) : 1f, nod = Nod(sec); _set = true;
                _yaw = Mathf.Lerp(_yaw, wy * w, k); _pitch = Mathf.Lerp(_pitch, wp * w, k);
                Quaternion Turn(float a) => Quaternion.AngleAxis(_yaw * a, Vector3.up) * Quaternion.AngleAxis((nod - _pitch) * a, Body.right) * Quaternion.AngleAxis(Tilt * a, Body.forward);
                var h = Head.rotation;
                if (Neck) Neck.rotation = Turn(0.42f) * Neck.rotation;
                // куда голову уже повернула анимация, почти не важно: считаем от позы покоя, иначе повороты складываются и лицо уходит мимо камеры
                Head.rotation = _abs ? Quaternion.Slerp(Turn(1f) * h, Turn(1f) * Body.rotation * _rest, Hold) : Turn(1f) * h;

                // моргание: раз в 2–3.5 с, 0.15 с; в первые полсекунды плана глаза открыты
                float period = 2.4f + 1.1f * Hash((int)(Seed * 10f), 3), ph = Mathf.Repeat(sec - 0.9f - Seed, period) / 0.15f;
                float blink = ph < 1f ? Mathf.Sin(ph * Mathf.PI) : 0f, sm = Smile(sec), br = Brow(sec);
                foreach (var f in _f)
                {
                    if (f.s[0] >= 0) f.r.SetBlendShapeWeight(f.s[0], (blink - Open * (1f - blink)) * 100f);
                    if (f.s[1] >= 0) f.r.SetBlendShapeWeight(f.s[1], sm * 100f);
                    if (f.s[2] >= 0) f.r.SetBlendShapeWeight(f.s[2], br * 100f);
                }
            }
        }

        readonly List<Live> _live = new();

        Live MakeLive(Transform root, Func<Vector3?> look, Func<float, float> smile = null)
        {
            if (!root) return null;
            var l = new Live(root) { Look = look, Seed = Hash(_live.Count, 11) * 1.6f };
            if (!l.Head) return null;
            if (smile != null) l.Smile = smile;
            if (l.An) l.An.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            _live.Add(l);
            return l;
        }

        Vector3? Lens() => _cam.transform.position;

        // ------------------------------------------------------------------ руки
        sealed class Arm
        {
            public Transform Up, Lo, Hand; public float Side, Len; Quaternion _k;
            /// <summary>Модель только что поставлена и стоит в позе покоя: запоминаем, где у кисти пальцы и ладонь.</summary>
            public Arm(Animator an, bool right)
            {
                Side = right ? 1f : -1f;
                Up = an.GetBoneTransform(right ? HumanBodyBones.RightUpperArm : HumanBodyBones.LeftUpperArm);
                Lo = an.GetBoneTransform(right ? HumanBodyBones.RightLowerArm : HumanBodyBones.LeftLowerArm);
                Hand = an.GetBoneTransform(right ? HumanBodyBones.RightHand : HumanBodyBones.LeftHand);
                if (!Up || !Lo || !Hand) return;
                Len = Vector3.Distance(Up.position, Lo.position) + Vector3.Distance(Lo.position, Hand.position);
                var f = (Hand.position - Lo.position).normalized; var palm = -an.transform.right * Side;
                // прохожего застали посреди движения — оси кисти берём из позы привязки
                if (RestOf(an, Hand, out var hp, out var hr) && RestOf(an, Lo, out var lp, out _)) _k = Quaternion.Inverse(Quaternion.LookRotation((hp - lp).normalized, Vector3.left * Side)) * hr;
                else _k = Quaternion.Inverse(Quaternion.LookRotation(f, palm)) * Hand.rotation;
            }
            public bool Ok => Up && Lo && Hand;

            public void Reach(Vector3 target, Vector3 pole)
            {
                Vector3 a = Up.position; float l1 = Vector3.Distance(a, Lo.position), l2 = Vector3.Distance(Lo.position, Hand.position);
                var d = target - a; float dist = Mathf.Clamp(d.magnitude, Mathf.Abs(l1 - l2) + 0.02f, (l1 + l2) * 0.992f); d = d.normalized;
                float cos = Mathf.Clamp((l1 * l1 + dist * dist - l2 * l2) / (2f * l1 * dist), -1f, 1f), sin = Mathf.Sqrt(1f - cos * cos);
                var side = Vector3.ProjectOnPlane(pole, d); if (side.sqrMagnitude < 1e-6f) side = Vector3.ProjectOnPlane(Vector3.down, d); side.Normalize();
                var elbow = a + d * (l1 * cos) + side * (l1 * sin); var hand = a + d * dist;
                Up.rotation = Quaternion.FromToRotation(Lo.position - a, elbow - a) * Up.rotation;
                Lo.rotation = Quaternion.FromToRotation(Hand.position - Lo.position, hand - Lo.position) * Lo.rotation;
            }
            public void Palm(Vector3 fingers, Vector3 palm) => Hand.rotation = Quaternion.LookRotation(fingers, palm) * _k;
        }

        /// <summary>Поза правой руки: кисть, пальцы, ладонь, локоть — в осях тела, длина руки = 1, высота от плеч. Левая — зеркально.</summary>
        readonly struct HandKey
        {
            public readonly Vector3 P, F, N, E;
            public HandKey(Vector3 p, Vector3 f, Vector3 n, Vector3 e) { P = p; F = f; N = n; E = e; }
            public static HandKey Mix(HandKey a, HandKey b, float t) => new(Vector3.Lerp(a.P, b.P, t), Vector3.Lerp(a.F, b.F, t), Vector3.Lerp(a.N, b.N, t), Vector3.Lerp(a.E, b.E, t));
        }

        static readonly HandKey
            KTop = new(new(0.10f, 0.95f, 0.18f), new(-0.75f, 0.50f, 0.10f), new(0.35f, 0.80f, 0.30f), new(1f, 0.1f, -0.25f)),
            KSide = new(new(1.20f, 0.12f, 0.22f), new(0.42f, 0.88f, 0.10f), new(0.90f, -0.35f, 0.20f), new(0.1f, -1f, -0.5f)),
            KTemple = new(new(0.60f, 0.46f, 0.38f), new(-0.20f, 0.95f, 0.10f), new(0.30f, 0.05f, 0.95f), new(1f, -0.35f, -0.2f)),
            KOpen = new(new(0.98f, 0.62f, 0.20f), new(0.55f, 0.78f, 0.15f), new(-0.25f, 0.45f, 0.75f), new(0.7f, -0.7f, -0.5f)),
            KGive = new(new(0.56f, 0.00f, 0.84f), new(0.20f, 0.35f, 0.90f), new(0.00f, 0.92f, -0.25f), new(0.8f, -0.9f, -0.1f)),
            KHeart = new(new(0.00f, -0.12f, 0.44f), new(-0.92f, 0.22f, 0.12f), new(0.00f, -0.10f, -1.00f), new(1f, -0.35f, 0.1f)),
            KProud = new(new(0.86f, 0.46f, 0.30f), new(-0.10f, 0.98f, 0.05f), new(-0.55f, 0.10f, 0.80f), new(1f, -0.45f, -0.35f)),
            KHold = new(new(0.10f, -0.52f, 0.46f), new(-0.72f, 0.36f, 0.50f), new(-0.10f, 0.35f, -0.92f), new(1f, -0.7f, -0.4f)),
            KRest = new(new(0.34f, -0.92f, 0.10f), new(0.02f, -1f, 0.14f), new(-1f, 0.02f, 0.1f), new(0.6f, -0.3f, -1f)),
            KWave = new(new(0.80f, 0.40f, 0.34f), new(0.12f, 1.00f, 0.05f), new(0.05f, 0.05f, 1.00f), new(0.9f, -1f, -0.15f)),
            KClap = new(new(0.05f, 0.02f, 0.66f), new(-0.10f, 0.62f, 0.75f), new(-1.00f, 0.05f, 0.05f), new(1f, -0.6f, -0.1f));

        // пары поз: правая, левая; по две доли на каждую
        static readonly (HandKey r, HandKey l)[] WomanSteps =
        {
            (KTop, KSide), (KSide, KTop), (KTemple, KTemple), (KOpen, KOpen), (KTop, KTop), (KTop, KSide), (KGive, KHeart), (KHeart, KGive),
        };
        static readonly (HandKey r, HandKey l)[] ManSteps =
        {
            (KProud, KProud), (KTop, KSide), (KSide, KTop), (KProud, KSide), (KOpen, KOpen), (KSide, KProud), (KTop, KTop), (KProud, KProud),
        };

        // ------------------------------------------------------------------ танцоры
        sealed class Dancer
        {
            public Transform T; public Animator An; public Live Face; public Arm L, R; public bool Man; public int Shift; public float Lag;
            public Func<float, (Vector3 p, float yaw)> Way; public Transform Chest; public readonly List<Cloth> Scarves = new(); public bool Clap; public float Beat = 0.6f;
            public bool Spin = true; public float SpinAt = -1f; public (HandKey r, HandKey l)? Still;
        }
        readonly List<Dancer> _dancers = new();
        TrailerProps _props;

        GameObject CastModel(string name) => (_props ??= TrailerProps.Load())?.cast?.FirstOrDefault(m => m && m.name.EndsWith(name));

        /// <summary>Артист праздничного состава (модель без покупок в руках). Контроллер анимаций берём у любого прохожего.</summary>
        Dancer Artist(string model, Vector3 pos, float yaw, string flag)
        {
            var src = CastModel(model);
            if (!src) { _log.AppendLine($"  нет модели {model}: собирать через TrailerBuild"); return null; }
            var root = new GameObject("Film_" + model).transform;
            _spawned.Add(root.gameObject);
            root.SetPositionAndRotation(pos, Quaternion.Euler(0f, yaw, 0f));
            var vis = Instantiate(src, root); vis.transform.localPosition = Vector3.zero; vis.transform.localRotation = Quaternion.identity;
            var an = vis.GetComponentInChildren<Animator>();
            if (!an) return null;
            var d = new Dancer { T = root, An = an, R = new Arm(an, true), L = new Arm(an, false), Man = model.StartsWith("Yigit") || model == "Kuyov" };
            d.Chest = an.GetBoneTransform(HumanBodyBones.Chest) ?? an.GetBoneTransform(HumanBodyBones.Spine);
            an.runtimeAnimatorController = FindObjectsByType<Animator>(FindObjectsInactive.Include, FindObjectsSortMode.None).Select(a => a.runtimeAnimatorController).FirstOrDefault(c => c && c.name == "AC_Character");
            an.applyRootMotion = false; an.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            if (!string.IsNullOrEmpty(flag)) an.SetBool(flag, true);
            SetLayer(root.gameObject, ProjectLayers.NPC);
            foreach (var lg in vis.GetComponentsInChildren<LODGroup>()) lg.ForceLOD(0);
            d.Face = MakeLive(root, null, _ => 0.9f); if (d.Face != null) d.Face.Hold = 0.35f;
            _dancers.Add(d);
            return d;
        }

        /// <summary>Жест одной рукой: за dur секунд с секунды at кисть приходит в позу to; wave — машет, градусы.</summary>
        void Gesture(Transform root, bool right, HandKey to, float at, float dur, float wave = 0f)
        {
            var an = root ? root.GetComponentInChildren<Animator>() : null; if (!an || !an.isHuman) return;
            var arm = new Arm(an, right); if (!arm.Ok) return;
            var other = an.GetBoneTransform(right ? HumanBodyBones.LeftUpperArm : HumanBodyBones.RightUpperArm);
            _late.Add(() =>
            {
                float w = Ease((Sec - at) / dur); if (w <= 0f || !an) return;
                Vector3 M(Vector3 v) => an.transform.rotation * new Vector3(v.x * arm.Side, v.y, v.z);
                var mid = (arm.Up.position + other.position) * 0.5f; var h0 = arm.Hand.position;
                var pole0 = (arm.Lo.position - (arm.Up.position + h0) * 0.5f).normalized; var q0 = Quaternion.Inverse(arm.Lo.rotation) * arm.Hand.rotation;
                // рука идёт дугой перед телом, а не сквозь него
                var goal = Vector3.Lerp(h0, mid + M(to.P) * arm.Len, w) + M(new Vector3(0.22f, 0f, 0.36f)) * (arm.Len * Mathf.Sin(w * Mathf.PI) * 0.6f);
                arm.Reach(goal, Vector3.Lerp(pole0, M(to.E).normalized, w));
                var keep = arm.Lo.rotation * q0; var f = M(to.F).normalized; var n = M(to.N).normalized;
                if (wave > 0f) f = Quaternion.AngleAxis(Mathf.Sin((Sec - at) * Mathf.PI * 2f * 1.8f) * wave * w, n) * f;
                arm.Palm(f, n); arm.Hand.rotation = Quaternion.Slerp(keep, arm.Hand.rotation, w);
            });
        }

        /// <summary>Приветливое лицо у того, кто поставлен для кадра: лёгкая улыбка, глаза открыты.</summary>
        static void Friendly(Transform root, float smile)
        {
            foreach (var r in root.GetComponentsInChildren<SkinnedMeshRenderer>())
            {
                if (!r.sharedMesh) continue;
                for (int k = 0; k < r.sharedMesh.blendShapeCount; k++)
                {
                    string n = r.sharedMesh.GetBlendShapeName(k);
                    r.SetBlendShapeWeight(k, n.EndsWith("Smile") ? smile * 100f : n.EndsWith("Blink") ? -18f : 0f);
                }
            }
        }

        /// <summary>Люди сцены, у которых руки свободны: хлопают в такт.</summary>
        void Clappers(Transform group, float beat)
        {
            if (!group) return;
            foreach (var an in group.GetComponentsInChildren<Animator>())
            {
                if (!an.isHuman) continue;
                var d = new Dancer { T = an.transform, An = an, R = new Arm(an, true), L = new Arm(an, false), Clap = true, Beat = beat };
                d.Face = MakeLive(an.transform, null, _ => 0.8f);
                _dancers.Add(d);
            }
        }

        /// <summary>Один шаг танца: место, корпус, руки, лицо. Звать из шага после анимации.</summary>
        void DanceLate(Dancer d, float sec, float dt)
        {
            if (!d.T || !d.An) return;
            float beat = d.Beat, tt = sec / beat + 64f - d.Lag;
            if (d.Clap)
            {
                if (!d.R.Ok || !d.L.Ok) return;
                float c = Mathf.Abs(Mathf.Sin(tt * Mathf.PI)); c = Mathf.Pow(c, 0.7f);
                Hands(d, HandKey.Mix(KClap, new HandKey(KClap.P + new Vector3(0.30f, 0.02f, -0.04f), KClap.F, new Vector3(-1f, 0.1f, 0.25f), KClap.E), c), null, 0f, tt);
                d.Face?.Step(sec, dt);
                return;
            }
            if (d.Still.HasValue)
            {
                Hands(d, d.Still.Value.r, d.Still.Value.l, 0.10f, tt * 0.4f);
                d.Face?.Step(sec, dt);
                return;
            }
            int step = Mathf.FloorToInt(tt / 2f); float u = tt / 2f - step;
            var tab = d.Man ? ManSteps : WomanSteps;
            var a = tab[(step + d.Shift) % tab.Length]; var b = tab[(step + d.Shift + 1) % tab.Length];
            float e = Ease(Mathf.Clamp01((u - 0.30f) / 0.70f));
            if (d.Way != null)
            {
                var w = d.Way(sec);
                // раз в восемь долей — оборот на двух долях
                float spin = 0f;
                if (d.Spin && !d.Man) { float s8 = Mathf.Repeat(tt + (d.SpinAt >= 0f ? d.SpinAt : d.Shift * 2f), 8f); spin = s8 > 5.6f ? 360f * Ease((s8 - 5.6f) / 2.4f) : 0f; }
                d.T.SetPositionAndRotation(w.p, Quaternion.Euler(0f, w.yaw + spin, 0f));
            }
            var r = HandKey.Mix(a.r, b.r, e); var l = HandKey.Mix(a.l, b.l, e);
            if (d.Chest)
            {
                // корпус тянется за нижней рукой, грудь чуть качается на долю
                float lean = Mathf.Clamp((r.P.y - l.P.y) * 9f, -9f, 9f), sway = Mathf.Sin(tt * Mathf.PI) * 3f;
                d.Chest.rotation = Quaternion.AngleAxis(lean, d.T.forward) * Quaternion.AngleAxis(sway + (r.P.z - l.P.z) * -14f, d.T.up) * d.Chest.rotation;
                if (d.Face != null) d.Face.Tilt = -lean * 0.65f;
            }
            Hands(d, r, l, 1f, tt);
            d.Face?.Step(sec, dt);
            foreach (var c in d.Scarves) { c.Step(dt); c.Upload(_cam.transform.position); }
        }

        void Hands(Dancer d, HandKey r, HandKey? left, float play, float tt)
        {
            if (!d.R.Ok || !d.L.Ok) return;
            var l = left ?? r;
            var mid = (d.R.Up.position + d.L.Up.position) * 0.5f; var q = d.T.rotation; float len = d.R.Len;
            Quaternion bodyRot = d.An.transform.rotation;
            void One(Arm arm, HandKey k, float ph)
            {
                Vector3 M(Vector3 v) => bodyRot * new Vector3(v.x * arm.Side, v.y, v.z);
                arm.Reach(mid + M(k.P) * len, M(k.E));
                // кисть играет: веером на каждую долю и медленным кругом
                var f = M(k.F).normalized; var n = M(k.N).normalized; var ax = Vector3.Cross(f, n);
                float wave = Mathf.Sin((tt + ph) * Mathf.PI * 2f) * 17f * play, roll = Mathf.Sin((tt + ph) * Mathf.PI * 0.5f) * 26f * play;
                var tw = Quaternion.AngleAxis(roll, f) * Quaternion.AngleAxis(wave, ax);
                arm.Palm(tw * f, tw * n);
            }
            One(d.R, r, 0f); One(d.L, l, 0.25f);
        }

        /// <summary>Шёлковый платок в поднятой руке: углы держит кисть, остальное — ткань на ветру от движения.</summary>
        void Scarf(Dancer d, bool right, int tex, float size = 0.85f)
        {
            var arm = right ? d.R : d.L; if (!arm.Ok) return;
            const int G = 17;
            var o = arm.Hand.position;
            var c = new Cloth("Scarf", G, G, size, size, (u, v) => o + new Vector3((u - 0.5f) * size * 0.25f, -v * size * 0.9f, Mathf.Sin(u * 9f) * 0.03f), SilkMat(tex), SilkGlow(tex), new Vector2(0.9f, 0.6f))
            { Air = 6f, Gravity = 5f, Damp = 0.5f, Iter = 10 };
            // держит пальцами середину кромки: она собрана в складку
            for (int i = G / 2 - 1; i <= G / 2 + 1; i++) { int k = i; c.Pin(c.At(k, 0), () => arm.Hand.position + (arm.Hand.position - arm.Lo.position).normalized * 0.09f + d.T.right * ((k - G / 2) * 0.012f)); }
            c.Wind = p => new Vector3(Mathf.PerlinNoise(p.x + Sec, p.y) - 0.5f, Mathf.PerlinNoise(p.y + 5f, Sec) - 0.35f, Mathf.PerlinNoise(p.z - Sec, p.y) - 0.5f) * 2.2f;
            c.Balls.Add((() => d.Chest ? d.Chest.position : d.T.position + Vector3.up * 1.2f, 0.20f));
            c.Balls.Add((() => d.Face.Head.position + Vector3.up * 0.10f, 0.16f));
            _spawned.Add(c.Go);
            c.Through = (p, n) => { float b = 0.10f + 0.55f * Mathf.Pow(Mathf.Clamp01(Vector3.Dot(n, _sunDir)), 0.8f); return new Color(b, b * 0.80f, b * 0.60f, 1f); };
            d.Scarves.Add(c);
        }

        /// <summary>Куда светит солнце наоборот — от сцены к нему: просвет платков.</summary>
        Vector3 _sunDir => _day && _day.Sun ? -_day.Sun.transform.forward : Vector3.up;

        // ------------------------------------------------------------------ свадебная площадка
        readonly List<GameObject> _offNow = new();
        void Off(string festPath) { var g = Fest(festPath); if (g && g.gameObject.activeSelf) { g.gameObject.SetActive(false); _offNow.Add(g.gameObject); } }

        static readonly string[] RingCast = { "Raqqosa2", "Raqqosa3", "Yigit1", "Raqqosa2", "Raqqosa3", "Yigit1", "Raqqosa3" };

        /// <summary>
        /// Танец: солистка в точке c, вокруг хоровод из ring человек, по азимутам guests — гости, они хлопают в долю.
        /// Танцоры праздника из сцены (с покупками в руках) на это время уходят. Доля 0.6 с — темп фильма.
        /// </summary>
        void Stage(Vector3 c, int ring, float[] guests, float guestRad, bool couple = false)
        {
            Off("Wedding/Dance"); Off("Wedding/Couple");
            var solo = Artist("Raqqosa1", c, 90f, "Dancing");
            if (solo != null)
            {
                solo.SpinAt = 3.4f;
                solo.Way = t => (c + V(Mathf.Sin(t * 0.8f) * 0.14f, 0f, Mathf.Cos(t * 1.1f) * 0.10f), 90f + 24f * Mathf.Sin(t * 0.75f + 2.4f));
                if (solo.Face != null) { solo.Face.Look = Lens; solo.Face.Weight = t => 0.85f; solo.Face.Smile = t => 1.05f; solo.Face.Rate = 9f; }
                Scarf(solo, true, 5, 0.95f); Scarf(solo, false, 0, 0.95f);
            }
            const float R = 2.9f, Turn = 15f;
            for (int i = 0; i < ring; i++)
            {
                float a0 = i * 360f / ring + 12f;
                Vector3 On(float t) { float a = (a0 + Turn * t) * Mathf.Deg2Rad; return c + V(Mathf.Sin(a) * R, 0f, Mathf.Cos(a) * R); }
                var d = Artist(RingCast[i % RingCast.Length], On(0f), a0 + 125f, "Dancing");
                if (d == null) break;
                d.Shift = i % 2 == 0 ? 1 : 5; d.Lag = 0.05f * (i % 3);
                d.Way = t => (On(t), a0 + Turn * t + 126f + 14f * Mathf.Sin(t * 2.6f + i));
                if (d.Face != null) { var fc = d.Face; fc.Look = () => c + Vector3.up * 1.5f; fc.Weight = _ => 0.6f; fc.Smile = _ => 1f; }
                if (!d.Man) Scarf(d, i % 2 == 0, 1 + i, 0.85f);
            }
            var vis = Visuals(true);
            for (int i = 0; i < guests.Length && vis.Count > 0; i++)
            {
                float a = guests[i] * Mathf.Deg2Rad; var p = c + V(Mathf.Sin(a), 0f, Mathf.Cos(a)) * (guestRad + Hash(i, 9, -0.25f, 0.45f));
                var g = MakeActor(vis[(i * 5 + 1) % vis.Count], p, c + V(Hash(i, 10, -0.8f, 0.8f), 0f, Hash(i, 12, -0.8f, 0.8f)), "guest" + i);
                Clappers(g.T, 0.6f);
            }
            if (couple) Couple(F(0f, 0f, 3.45f), V(0f, 0f, -1f), V(1f, 0f, 0f), false);
            DanceHook();
            _log.AppendLine($"  на площадке: {_dancers.Count} (гостей {guests.Length})");
        }

        void DanceHook() => _late.Add(() => { for (int i = 0; i < _dancers.Count; i++) DanceLate(_dancers[i], Sec, 1f / Fps); });

        /// <summary>Жених и невеста: смотрят на forward; portrait — сначала друг на друга, потом в камеру, она с букетом.</summary>
        void Couple(Vector3 at, Vector3 forward, Vector3 side, bool portrait)
        {
            Off("Wedding/Couple");
            float yaw = Mathf.Atan2(forward.x, forward.z) * Mathf.Rad2Deg;
            // side — вправо для того, кто смотрит вдоль forward от камеры: жених по одну сторону, невеста по другую, чуть развёрнуты друг к другу
            float turn = Vector3.Dot(side, Quaternion.Euler(0f, yaw, 0f) * Vector3.right) > 0f ? -1f : 1f;
            var groom = Artist("Kuyov", at + side * 0.33f, yaw + 15f * turn, null);
            var bride = Artist("KelinOq", at - side * 0.33f, yaw - 15f * turn, null);
            if (groom != null) groom.Still = (KHeart, KRest);
            if (bride != null) bride.Still = (KHold, KHold);
            if (bride != null && bride.L.Ok) { var b = Bouquet(); _late.Add(() => { if (b && bride.T) b.SetPositionAndRotation((bride.L.Hand.position + bride.R.Hand.position) * 0.5f + bride.T.forward * 0.07f + Vector3.up * 0.09f, bride.T.rotation * Quaternion.Euler(24f, 0f, 0f)); }); }
            if (groom?.Face != null && bride?.Face != null)
            {
                var g = groom.Face; var b = bride.Face;
                Vector3 Eyes(Live l) => l.Head.position + Vector3.up * 0.06f;
                float To(float t) => portrait ? Lerp01(0.55f, 1.15f, t) : 0f;
                g.Look = () => Vector3.Lerp(Eyes(b), _cam.transform.position, To(Sec)); b.Look = () => Vector3.Lerp(Eyes(g), _cam.transform.position, To(Sec - 0.12f));
                g.Smile = t => Mathf.Lerp(0.55f, 1.15f, Lerp01(0.3f, 1.3f, t)); b.Smile = t => Mathf.Lerp(0.6f, 1.2f, Lerp01(0.4f, 1.4f, t));
                g.Weight = b.Weight = _ => 0.9f; g.MaxYaw = b.MaxYaw = 58f; b.Tilt = 4f * turn;
            }
            if (portrait) DanceHook();
        }

        /// <summary>Букет: тугая полусфера бутонов и зелень.</summary>
        Transform Bouquet()
        {
            var root = new GameObject("Film_Bouquet").transform; _spawned.Add(root.gameObject);
            void Ball(Vector3 p, Vector3 sc, Material m)
            {
                var g = GameObject.CreatePrimitive(PrimitiveType.Sphere); Destroy(g.GetComponent<Collider>());
                g.transform.SetParent(root, false); g.transform.localPosition = p; g.transform.localScale = sc; g.transform.localRotation = Quaternion.LookRotation(p.sqrMagnitude > 1e-6f ? p : Vector3.up);
                g.GetComponent<MeshRenderer>().sharedMaterial = m;
            }
            var white = LitMat("rose0", null, new Color(0.96f, 0.93f, 0.88f), 0.22f); var blush = LitMat("rose1", null, new Color(0.95f, 0.62f, 0.62f), 0.22f); var deep = LitMat("rose2", null, new Color(0.72f, 0.10f, 0.20f), 0.25f); var leaf = LitMat("roseleaf", null, new Color(0.16f, 0.34f, 0.15f), 0.2f);
            for (int i = 0; i < 34; i++)
            {
                float y = 1f - 1.05f * (i + 0.5f) / 34f, a = i * 2.39996f, q = Mathf.Sqrt(Mathf.Max(0f, 1f - y * y)); var d = new Vector3(Mathf.Cos(a) * q, y, Mathf.Sin(a) * q);
                float s = Hash(i, 41, 0.042f, 0.058f);
                Ball(d * 0.095f, new Vector3(s, s, s * 0.8f), i % 7 == 3 ? deep : i % 3 == 1 ? blush : white);
            }
            for (int i = 0; i < 12; i++) { float a = i * 30f * Mathf.Deg2Rad; Ball(new Vector3(Mathf.Cos(a) * 0.115f, -0.015f + 0.02f * (i % 2), Mathf.Sin(a) * 0.115f), new Vector3(0.045f, 0.012f, 0.085f), leaf); }
            Ball(new Vector3(0f, -0.09f, 0f), new Vector3(0.045f, 0.045f, 0.16f), leaf);
            return root;
        }

        // ------------------------------------------------------------------ тачка переезжает вместе с грузом
        static float Ground(Vector3 p) => Physics.Raycast(p + Vector3.up * 3f, Vector3.down, out var h, 8f, 1 << ProjectLayers.Environment) ? h.point.y : p.y;

        /// <summary>Герой, тачка и всё, что на ней, переезжают одним жёстким целым: физика не замечает. Возвращает, где кто стоял.</summary>
        List<(Rigidbody rb, Vector3 p, Quaternion q)> MoveRig(Vector3 to, float yaw)
        {
            var l = new List<(Rigidbody rb, Vector3 p, Quaternion q)>();
            if (!_playerRb) return l;
            var cart = _installer.Cart ? _installer.Cart.GetComponent<Rigidbody>() : null;
            void Take(Rigidbody rb) { if (rb) l.Add((rb, rb.position, rb.rotation)); }
            Take(_playerRb); Take(cart);
            foreach (var c in _installer.InitialCargo) if (c && c.gameObject.activeSelf && c.TryGetComponent<Rigidbody>(out var rb)) Take(rb);
            var o = _playerRb.position; var fwd = cart ? cart.rotation * Vector3.forward : _motor.transform.forward;
            if (cart && Vector3.Dot(fwd, cart.position - o) < 0f) fwd = -fwd;
            var turn = Quaternion.Euler(0f, yaw - Mathf.Atan2(fwd.x, fwd.z) * Mathf.Rad2Deg, 0f); float dy = Ground(to) - Ground(o);
            foreach (var b in l)
            {
                var p = new Vector3(to.x, b.p.y + dy, to.z) + turn * new Vector3(b.p.x - o.x, 0f, b.p.z - o.z);
                Put(b.rb, p, turn * b.q);
            }
            Physics.SyncTransforms();
            return l;
        }

        static void Put(Rigidbody rb, Vector3 p, Quaternion q)
        {
            rb.transform.SetPositionAndRotation(p, q); rb.position = p; rb.rotation = q;
            if (!rb.isKinematic) { rb.linearVelocity = Vector3.zero; rb.angularVelocity = Vector3.zero; }
        }

        void BackHome(List<(Rigidbody rb, Vector3 p, Quaternion q)> l) { if (l == null) return; foreach (var b in l) if (b.rb) Put(b.rb, b.p, b.q); Physics.SyncTransforms(); }

        // ------------------------------------------------------------------ прохожие для кадра
        readonly List<(Actor a, Vector3 from, Vector3 to, float v)> _extras = new();
        static readonly string[] NoBag = { "SaidAka", "Girl", "Student", "Tourist", "Businessman", "Youth", "ElderWhite", "Worker", "Hipster", "Porter", "Vendor2", "Restaurateur", "SpiceSeller", "FruitSeller" };

        List<GameObject> Visuals(bool noBag)
        {
            var l = FindObjectsByType<MarketNpc>(FindObjectsInactive.Include, FindObjectsSortMode.None).Where(n => n.visual).Select(n => n.visual.GetComponentInChildren<Animator>(true)).Where(a => a).Select(a => a.gameObject)
                .GroupBy(g => g.name.Replace("(Clone)", "").Trim()).Select(g => g.First()).OrderBy(g => g.name).ToList();
            if (noBag) { var f = l.Where(g => NoBag.Any(n => g.name.EndsWith(n))).ToList(); if (f.Count > 0) l = f; }
            return l;
        }

        /// <summary>Прохожие, которые идут по прямым и поворачивают обратно: кадр не бывает пустым.</summary>
        void Extras(int n, Func<int, (Vector3 from, Vector3 to, float speed)> way, bool noBag = false)
        {
            var vis = Visuals(noBag);
            if (vis.Count == 0) { _log.AppendLine("  прохожих взять не у кого"); return; }
            for (int i = 0; i < n; i++)
            {
                var w = way(i); var start = Vector3.Lerp(w.from, w.to, Hash(i, 5));
                var a = MakeActor(vis[(i * 7 + 3) % vis.Count], start, w.to, "ex" + i);
                a.WalkTo(w.to, w.speed); Friendly(a.T, Hash(i, 6, 0.35f, 0.95f));
                _extras.Add((a, w.from, w.to, w.speed));
            }
            _log.AppendLine($"  прохожих для кадра: {n} (видов {vis.Count})");
        }

        void ExtrasTick(float dt)
        {
            for (int i = 0; i < _extras.Count; i++)
            {
                var x = _extras[i]; if (!x.a.T) continue;
                x.a.Step(dt);
                if (x.a.Arrived) { x = (x.a, x.to, x.from, x.v); x.a.WalkTo(x.to, x.v); _extras[i] = x; }
            }
        }

        // ------------------------------------------------------------------ пылинки и пыль
        /// <summary>Золотые пылинки в лучах: висят, медленно плывут, вспыхивают.</summary>
        ParticleSystem Motes(Vector3 c, Vector3 size, float rate, Color col, float gain = 3.2f, float s = 0.022f, float drift = 0.10f, float life = 9f)
        {
            var ps = Fx("Motes", FxMat("mote", _txDot, true, gain, 0f), 6000);
            ps.GetComponent<ParticleSystemRenderer>().maxParticleSize = 0.011f;      // пылинка у самого объектива — не белый шар на лице
            ps.transform.position = c;
            var main = ps.main; main.startLifetime = Rnd(life * 0.6f, life); main.startSpeed = 0f; main.startSize = Rnd(s * 0.4f, s * 1.5f); main.startColor = col;
            var sh = ps.shape; sh.enabled = true; sh.shapeType = ParticleSystemShapeType.Box; sh.scale = size;
            var v = ps.velocityOverLifetime; v.enabled = true; v.space = ParticleSystemSimulationSpace.World; v.x = Rnd(-drift, drift); v.y = Rnd(-drift * 0.5f, drift); v.z = Rnd(-drift, drift);
            var ns = ps.noise; ns.enabled = true; ns.strength = drift * 1.6f; ns.frequency = 0.35f; ns.scrollSpeed = 0.2f;
            var cl = ps.colorOverLifetime; cl.enabled = true; cl.color = Grad((0f, new Color(1, 1, 1, 0)), (0.2f, Color.white), (0.42f, new Color(1, 1, 1, 0.25f)), (0.6f, Color.white), (0.82f, new Color(1, 1, 1, 0.3f)), (1f, new Color(1, 1, 1, 0)));
            var em = ps.emission; em.rateOverTime = rate; main.prewarm = true; ps.Play();
            return ps;
        }

        /// <summary>Пыль из-под копыт и колёс: следует за точкой.</summary>
        ParticleSystem Dust(float rate, float size, Color tint, float dens = 0.20f, float life = 1.6f)
        {
            var ps = Fx("Dust", FxMat("puffwarm", _txPuff, false, 1.15f, 0.85f), 700);
            var main = ps.main; main.startLifetime = Rnd(life * 0.6f, life * 1.3f); main.startSpeed = 0f; main.startSize = Rnd(size * 0.5f, size); main.startRotation = Rnd(0f, 6.28f);
            tint.a = dens; main.startColor = tint;
            var sh = ps.shape; sh.enabled = true; sh.shapeType = ParticleSystemShapeType.Box; sh.scale = new Vector3(0.7f, 0.05f, 0.7f);
            var v = ps.velocityOverLifetime; v.enabled = true; v.space = ParticleSystemSimulationSpace.World; v.x = Rnd(-0.35f, 0.35f); v.y = Rnd(0.05f, 0.35f); v.z = Rnd(-0.35f, 0.35f);
            var s = ps.sizeOverLifetime; s.enabled = true; s.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0, 0.35f), new Keyframe(1, 1.9f)));
            var c = ps.colorOverLifetime; c.enabled = true; c.color = Grad((0f, new Color(1, 1, 1, 0)), (0.15f, Color.white), (1f, new Color(1, 1, 1, 0)));
            var em = ps.emission; em.rateOverTime = rate; ps.Play();
            return ps;
        }

        // ------------------------------------------------------------------ фонарики
        Mesh _lanternMesh;
        readonly List<Transform> _lanterns = new(); readonly List<float> _lanternSize = new();
        readonly List<Light> _lanternLights = new();
        ParticleSystem _halo; ParticleSystem.Particle[] _haloP;

        /// <summary>Бумажный небесный фонарик: гранёный купол с горлышком внизу. Высота 1, радиус до 0.36; UV — по кругу и по высоте.</summary>
        Mesh LanternMesh()
        {
            if (_lanternMesh) return _lanternMesh;
            const int S = 14;
            var prof = new (float y, float r)[] { (0f, 0.215f), (0.05f, 0.225f), (0.22f, 0.285f), (0.45f, 0.345f), (0.64f, 0.360f), (0.80f, 0.325f), (0.91f, 0.225f), (0.975f, 0.105f), (1f, 0f) };
            var v = new List<Vector3>(); var uv = new List<Vector2>(); var t = new List<int>();
            for (int j = 0; j < prof.Length; j++)
                for (int i = 0; i <= S; i++)
                {
                    float a = i * Mathf.PI * 2f / S;
                    v.Add(new Vector3(Mathf.Cos(a) * prof[j].r, prof[j].y, Mathf.Sin(a) * prof[j].r)); uv.Add(new Vector2(i / (float)S * 2f, prof[j].y));
                }
            for (int j = 0; j < prof.Length - 1; j++)
                for (int i = 0; i < S; i++)
                {
                    int a = j * (S + 1) + i, b = a + 1, c = a + S + 1, d = c + 1;
                    t.AddRange(new[] { a, c, b, b, c, d });
                }
            // донышко: пламя видно снизу
            int k0 = v.Count; v.Add(new Vector3(0f, 0.03f, 0f)); uv.Add(new Vector2(0f, 0.02f));
            for (int i = 0; i <= S; i++) { float a = i * Mathf.PI * 2f / S; v.Add(new Vector3(Mathf.Cos(a) * 0.2f, 0.03f, Mathf.Sin(a) * 0.2f)); uv.Add(new Vector2(0f, 0.06f)); }
            for (int i = 0; i < S; i++) t.AddRange(new[] { k0, k0 + 1 + i, k0 + 2 + i });
            _lanternMesh = new Mesh { name = "Film_Lantern" };
            _lanternMesh.SetVertices(v); _lanternMesh.SetUVs(0, uv); _lanternMesh.SetTriangles(t, 0); _lanternMesh.RecalculateNormals(); _lanternMesh.RecalculateBounds();
            return _lanternMesh;
        }

        Material[] _lanternMats;
        Material LanternMat(int k)
        {
            if (_lanternMats == null)
            {
                // бумага светлее у пламени, темнеет к макушке; рёбра каркаса и поясок звёзд
                var tx = Tex(256, (x, y) =>
                {
                    float u = (x + 1f) * 0.5f, v = (y + 1f) * 0.5f;
                    float glow = Mathf.Lerp(1.0f, 0.34f, Mathf.Pow(v, 0.72f)) + 0.35f * Mathf.Exp(-v * v / 0.02f);
                    float rib = Mathf.Abs(Mathf.Repeat(u * 7f, 1f) - 0.5f) * 2f; glow *= 1f - 0.38f * Mathf.Clamp01((rib - 0.93f) * 16f);
                    float sx = (Mathf.Repeat(u * 7f, 1f) - 0.5f) * 1.6f, sy = (v - 0.55f) * 6.5f;
                    float sq = Mathf.Max(Mathf.Abs(sx), Mathf.Abs(sy)), di = (Mathf.Abs(sx) + Mathf.Abs(sy)) * 0.7071f, star = Mathf.Min(sq, di);
                    if (Mathf.Abs(star - 0.42f) < 0.045f) glow *= 0.45f;
                    if (Mathf.Abs(v - 0.20f) < 0.012f || Mathf.Abs(v - 0.87f) < 0.010f) glow *= 0.5f;
                    float fib = 0.94f + 0.12f * Mathf.PerlinNoise(u * 60f, v * 14f);
                    var c = Color.Lerp(new Color(1f, 0.80f, 0.46f), new Color(1f, 0.40f, 0.13f), Mathf.Pow(v, 0.8f)) * (glow * fib); c.a = 1f;
                    return c;
                });
                tx.wrapMode = TextureWrapMode.Repeat;
                float g = T("lantern.gain", 2.3f);
                _lanternMats = new[] { LitMat("lantern0", tx, new Color(0.5f, 0.42f, 0.36f), 0.1f, new Color(g, g * 0.92f, g * 0.80f)), LitMat("lantern1", tx, new Color(0.5f, 0.40f, 0.32f), 0.1f, new Color(g * 1.25f, g * 1.0f, g * 0.72f)), LitMat("lantern2", tx, new Color(0.5f, 0.36f, 0.28f), 0.1f, new Color(g * 1.05f, g * 0.74f, g * 0.62f)) };
            }
            return _lanternMats[k % 3];
        }

        /// <summary>Рой: n фонариков, у каждого path(i, сек) → место; size — высота, lights — сколько из них светят на всё вокруг.</summary>
        void Lanterns(int n, float size, int lights, float power, float range)
        {
            _lanterns.Clear(); _lanternLights.Clear(); _lanternSize.Clear();
            var root = new GameObject("Film_Lanterns").transform; _spawned.Add(root.gameObject);
            var mesh = LanternMesh();
            for (int i = 0; i < n; i++)
            {
                var g = new GameObject("L", typeof(MeshFilter), typeof(MeshRenderer)); g.transform.SetParent(root, false);
                g.GetComponent<MeshFilter>().sharedMesh = mesh; var r = g.GetComponent<MeshRenderer>(); r.sharedMaterial = LanternMat(i); r.shadowCastingMode = ShadowCastingMode.Off;
                float s = size * Hash(i, 21, 0.82f, 1.22f); g.transform.localScale = new Vector3(s, s, s);
                _lanterns.Add(g.transform); _lanternSize.Add(s);
            }
            for (int i = 0; i < lights; i++)
            {
                var l = Lamp(Vector3.zero, Vector3.zero, new Color(1f, 0.60f, 0.28f), power, range);
                l.transform.SetParent(root, false); _lanternLights.Add(l);
            }
            _halo = Fx("Halo", FxMat("halo", _txHalo, true, T("lantern.halo", 0.9f), 0f), n + 8);
            var main = _halo.main; main.startLifetime = 1000f; main.startSpeed = 0f; main.loop = false;
            _haloP = new ParticleSystem.Particle[n];
        }

        Texture2D _txHalo;

        /// <summary>Поставить рой на секунду t. keep — ближе этого к камере фонарики не подходят: расступаются.</summary>
        void LanternsTick(float t, Func<int, float, Vector3> path, float halo, float keep = 1.3f, Func<int, float> alpha = null)
        {
            var cam = _cam.transform.position; int nl = _lanternLights.Count;
            for (int i = 0; i < _lanterns.Count; i++)
            {
                var p = path(i, t); var d = p - cam; float m = d.magnitude;
                if (m < keep) p = cam + (m > 1e-3f ? d / m : Vector3.right) * keep;
                var tr = _lanterns[i]; float a = alpha != null ? alpha(i) : 1f; bool on = a > 0.02f;
                if (tr.gameObject.activeSelf != on) tr.gameObject.SetActive(on);
                float size = _lanternSize[i] * Mathf.Max(0.02f, a); tr.localScale = new Vector3(size, size, size);
                float sw = t * 0.9f + i;
                tr.SetPositionAndRotation(p, Quaternion.Euler(Mathf.Sin(sw) * 6f, i * 47f + t * 9f, Mathf.Cos(sw * 0.8f) * 6f));
                float flick = 0.86f + 0.14f * Mathf.Sin(t * 7f + i * 2.1f) * Mathf.Sin(t * 4.3f + i);
                _haloP[i].position = p + Vector3.up * size * 0.35f; _haloP[i].startSize = on ? halo * size * flick : 0f;
                _haloP[i].startColor = new Color(1f, 0.56f, 0.24f, 0.40f * a * flick); _haloP[i].startLifetime = 1000f; _haloP[i].remainingLifetime = 900f;
                if (i < nl) { _lanternLights[i].transform.position = p + Vector3.down * 0.05f; _lanternLights[i].enabled = on; }
            }
            _halo.SetParticles(_haloP, _haloP.Length);
        }

        // ------------------------------------------------------------------ порядок в мире
        /// <summary>Ряды открыты: укрытия сняты сразу, без волны. Часы плана (Hud) должны быть рабочими — иначе базар закроет их снова.</summary>
        void RowsOpenNow()
        {
            foreach (var c in FindObjectsByType<StallCovers>(FindObjectsSortMode.None)) c.SetClosed(false, true);
        }

        /// <summary>Спрятать предметы на время плана: рендеры по условию. Возвращает — что вернуть потом.</summary>
        List<Renderer> HideWhere(Func<Renderer, bool> what)
        {
            var l = new List<Renderer>();
            foreach (var r in FindObjectsByType<Renderer>(FindObjectsSortMode.None)) if (r.enabled && what(r)) { r.enabled = false; l.Add(r); }
            return l;
        }
        static void Show(List<Renderer> l) { if (l == null) return; foreach (var r in l) if (r) r.enabled = true; l.Clear(); }

        /// <summary>Конец плана: лица и руки возвращаются игре.</summary>
        void ArtEnd()
        {
            _late.Clear();
            foreach (var l in _live) l.Restore();
            _live.Clear(); _dancers.Clear(); _extras.Clear(); _drapes.Clear(); _lanterns.Clear(); _lanternLights.Clear(); _lanternSize.Clear(); _halo = null;
            foreach (var g in _offNow) if (g) g.SetActive(true);
            _offNow.Clear();
            foreach (var r in _foldedOff) if (r) r.enabled = true;
            _foldedOff.Clear();
        }
    }
}
