using System;
using System.Collections.Generic;
using System.Linq;
using Posht.Core;
using Posht.Gameplay.NPC;
using UnityEngine;

namespace Posht.App
{
    /// <summary>
    /// Люди крупно: живое лицо (взгляд, улыбка, моргание), руки по позам, танец с платками, букет. Общее для съёмки и праздника в игре.
    /// Позы костей меняются после анимации; на паузе (dt = 0) шаг пропускать — иначе повороты копятся.
    /// </summary>
    public abstract partial class StageKit
    {
        /// <summary>Поза покоя кости в осях тела — из позы привязки кожи: анимация, в которой модель застали, на неё не влияет.</summary>
        private protected static bool RestOf(Animator an, Transform bone, out Vector3 pos, out Quaternion rot)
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
        private protected sealed class Live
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

        private protected readonly List<Live> _live = new();

        private protected Live MakeLive(Transform root, Func<Vector3?> look, Func<float, float> smile = null)
        {
            if (!root) return null;
            var l = new Live(root) { Look = look, Seed = Hash(_live.Count, 11) * 1.6f };
            if (!l.Head) return null;
            if (smile != null) l.Smile = smile;
            if (l.An) l.An.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            _live.Add(l);
            return l;
        }


        // ------------------------------------------------------------------ руки
        private protected sealed class Arm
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
        private protected readonly struct HandKey
        {
            public readonly Vector3 P, F, N, E;
            public HandKey(Vector3 p, Vector3 f, Vector3 n, Vector3 e) { P = p; F = f; N = n; E = e; }
            public static HandKey Mix(HandKey a, HandKey b, float t) => new(Vector3.Lerp(a.P, b.P, t), Vector3.Lerp(a.F, b.F, t), Vector3.Lerp(a.N, b.N, t), Vector3.Lerp(a.E, b.E, t));
        }

        private protected static readonly HandKey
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
        private protected static readonly (HandKey r, HandKey l)[] WomanSteps =
        {
            (KTop, KSide), (KSide, KTop), (KTemple, KTemple), (KOpen, KOpen), (KTop, KTop), (KTop, KSide), (KGive, KHeart), (KHeart, KGive),
        };
        private protected static readonly (HandKey r, HandKey l)[] ManSteps =
        {
            (KProud, KProud), (KTop, KSide), (KSide, KTop), (KProud, KSide), (KOpen, KOpen), (KSide, KProud), (KTop, KTop), (KProud, KProud),
        };

        // ------------------------------------------------------------------ танцоры
        private protected sealed class Dancer
        {
            public Transform T; public Animator An; public Live Face; public Arm L, R; public bool Man; public int Shift; public float Lag;
            public Func<float, (Vector3 p, float yaw)> Way; public Transform Chest; public readonly List<Cloth> Scarves = new(); public bool Clap; public float Beat = 0.6f;
            public bool Spin = true; public float SpinAt = -1f; public (HandKey r, HandKey l)? Still;
        }
        private protected readonly List<Dancer> _dancers = new();
        private protected FestivalProps _castProps;

        private protected GameObject CastModel(string name) => (_castProps ??= FestivalProps.Load())?.cast?.FirstOrDefault(m => m && m.name.EndsWith(name));

        /// <summary>Артист праздничного состава (модель без покупок в руках). Контроллер анимаций берём у любого прохожего.</summary>
        private protected Dancer Artist(string model, Vector3 pos, float yaw, string flag)
        {
            var src = CastModel(model);
            if (!src) { _log.AppendLine($"  нет модели {model}: Tools/Posht/Festival/Ensure Cast"); return null; }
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

        /// <summary>Люди сцены, у которых руки свободны: хлопают в такт.</summary>
        private protected void Clappers(Transform group, float beat)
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
        private protected void DanceLate(Dancer d, float sec, float dt)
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
        }

        readonly List<Cloth> _scarfNow = new(); Vector3 _silkSun;
        /// <summary>Платки всех танцоров — после того как все встали в позы. Полотна независимы и считаются по ядрам.</summary>
        private protected void SilkLate(List<Dancer> people, float dt)
        {
            _scarfNow.Clear(); _silkSun = _sunDir; var eye = _cam.transform.position;
            foreach (var d in people) foreach (var c in d.Scarves) if (c.Go.activeSelf) { c.Prepare(); _scarfNow.Add(c); }
            System.Threading.Tasks.Parallel.ForEach(_scarfNow, c => { c.Step(dt); c.Fill(eye); });
            foreach (var c in _scarfNow) c.Push();
        }

        private protected void Hands(Dancer d, HandKey r, HandKey? left, float play, float tt)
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
        private protected void Scarf(Dancer d, bool right, int tex, float size = 0.85f)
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
            c.Through = (p, n) => { float b = 0.10f + 0.55f * Mathf.Pow(Mathf.Clamp01(Vector3.Dot(n, _silkSun)), 0.8f); return new Color(b, b * 0.80f, b * 0.60f, 1f); };
            d.Scarves.Add(c);
        }

        /// <summary>Куда светит солнце наоборот — от сцены к нему: просвет платков.</summary>
        private protected Vector3 _sunDir => _day && _day.Sun ? -_day.Sun.transform.forward : Vector3.up;

        /// <summary>Букет: тугая полусфера бутонов и зелень.</summary>
        private protected Transform Bouquet()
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
    }
}
