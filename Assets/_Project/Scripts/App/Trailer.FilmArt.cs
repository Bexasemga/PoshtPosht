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
        private protected override float Sec => _frame / (float)Fps;
        private protected override int IkatSize => _preview ? 512 : 1024;
        private protected override bool Background => false;

        Vector3? Lens() => _cam.transform.position;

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

        void DanceHook() => _late.Add(() => { for (int i = 0; i < _dancers.Count; i++) DanceLate(_dancers[i], Sec, 1f / Fps); SilkLate(_dancers, 1f / Fps); });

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

        // ------------------------------------------------------------------ тачка переезжает вместе с грузом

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
