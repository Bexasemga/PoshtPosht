using System;
using System.Collections.Generic;
using Posht.Core;
using Posht.Gameplay.Economy;
using Posht.Gameplay.NPC;
using Posht.Graphics;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering;

namespace Posht.App
{
    /// <summary>
    /// Смена базара (2026-12-24). На рассвете у рядов стоят машины с товаром: грузчики носят ящики, лотки лепёшек и мешки к прилавкам, которые в это время
    /// раскрываются. Вечером и рано утром дворники метут проходы: мусор, накопившийся за день, перед метлой сдвигается и пропадает, поднимается пыль.
    /// Людей, машины и модели ставит генератор (<c>ChorsuShiftBuilder</c>), маршруты ищутся по сетке путей при запуске.
    /// </summary>
    public sealed class DayShift : MonoBehaviour
    {
        public Transform morning, evening;
        public GameObject broom;
        public Material[] litter;

        const float MorningEnd = 8 * 60 + 20, SweepFrom = 18 * 60 + 20, SweepTo = 22 * 60, DawnSweep = 7 * 60 + 10;
        static readonly int SweepId = Animator.StringToHash("Sweeping"), SpeedId = Animator.StringToHash("Speed");

        sealed class Sweeper { public Transform T, Broom, HandR, HandL; public Animator Anim; public Vector3[] Path; public int At = 1, Dir = 1; public float NextPuff, Pause; }
        struct Bit { public Vector3 P; public Quaternion Q; public float S; public int Kind; public bool Gone; public float Slide; public Vector3 To; }

        [NonSerialized] readonly List<Sweeper> _sweepers = new();
        [NonSerialized] readonly List<PorterWalker> _porters = new();
        [NonSerialized] Bit[] _bits = Array.Empty<Bit>();
        [NonSerialized] Mesh[] _bitMesh; [NonSerialized] Matrix4x4[][] _mat; [NonSerialized] int[] _count;
        [NonSerialized] ParticleSystem _dust;
        [NonSerialized] Camera _cam; [NonSerialized] Func<float> _minutes; [NonSerialized] StallCovers _covers;
        [NonSerialized] float _next; [NonSerialized] bool _ready;
        [NonSerialized] int _litterDay = -1;

        public static DayShift Current { get; private set; }
        public int Porters => _porters.Count;
        public int Sweepers => _sweepers.Count;
        public int Swept { get; private set; }
        public bool Unloading => morning && morning.gameObject.activeSelf;
        public bool Sweeping => evening && evening.gameObject.activeSelf;

        public static DayShift Install(Camera cam, Func<float> minutes, NpcDirector npc, BlobShadows blobs)
        {
            var d = FindAnyObjectByType<DayShift>(FindObjectsInactive.Include);
            if (!d || !cam) return null;
            d._cam = cam; d._minutes = minutes; Current = d;
            d._covers = FindAnyObjectByType<StallCovers>(FindObjectsInactive.Include);
            if (d._covers)
            {
                var keep = new List<Vector3>();
                if (npc && npc.poiSellers != null) foreach (var s in npc.poiSellers) if (s) keep.Add(s.transform.position);
                d._covers.KeepOpen(keep);
                d._covers.SetShare(BazaarClock.Covered(minutes()), true);
                d._covers.Moved += d.OnCover;
            }
            return d;
        }

        void OnDestroy() { if (_covers) _covers.Moved -= OnCover; if (Current == this) Current = null; }

        void OnCover(Vector3 at, bool on)
        {
            if (_cam && (at - _cam.transform.position).sqrMagnitude < 26f * 26f) PlaceSounds.Current?.Play("tarp", at + Vector3.up, on ? 0.5f : 0.4f, on ? 1f : 1.12f, 22f);
        }

        System.Collections.IEnumerator Start()
        {
            yield return null; yield return null; yield return null;               // сетка путей и чужие места
            var stalls = HallLamps.Counters("SM_Stall_");
            if (morning)
            {
                var used = new HashSet<Transform>();
                foreach (var w in morning.GetComponentsInChildren<PorterWalker>(true))
                {
                    var from = w.transform.position;
                    if (Route(from, stalls, used, 9f, 46f) is { } path) { w.Configure(path, 1.05f + 0.12f * (_porters.Count % 3)); w.gameObject.SetActive(true); _porters.Add(w); }
                    else w.gameObject.SetActive(false);
                    yield return null;
                }
            }
            if (evening)
                foreach (var a in evening.GetComponentsInChildren<Animator>(true))
                {
                    var t = a.transform; while (t.parent && t.parent != evening && !t.name.StartsWith("Sweeper")) t = t.parent;
                    var s = new Sweeper { T = t, Anim = a };
                    if (a.isHuman) { s.HandR = a.GetBoneTransform(HumanBodyBones.RightHand); s.HandL = a.GetBoneTransform(HumanBodyBones.LeftHand); }
                    s.Path = Aisle(t.position, t.forward);
                    if (s.Path == null || !s.HandR) { t.gameObject.SetActive(false); continue; }
                    if (broom) { s.Broom = Instantiate(broom, evening).transform; s.Broom.name = "Broom"; }
                    foreach (var o in t.GetComponentsInChildren<NavMeshObstacle>()) o.enabled = false;   // идёт медленно и сам: не режет сетку на ходу
                    _sweepers.Add(s);
                }
            MakeLitter(stalls);
            _dust = Dust();
            _ready = true;
            Show(true);
            Debug.Log($"[DayShift] грузчиков {_porters.Count}, дворников {_sweepers.Count}, сора {_bits.Length}");
        }

        // ---------------------------------------------------------------- маршруты

        static Vector3[] Corners(Vector3 a, Vector3 b, float max)
        {
            if (!NavMesh.SamplePosition(a, out var ha, 1.6f, NavMesh.AllAreas) || !NavMesh.SamplePosition(b, out var hb, 1.2f, NavMesh.AllAreas)) return null;
            var p = new NavMeshPath();
            if (!NavMesh.CalculatePath(ha.position, hb.position, NavMesh.AllAreas, p) || p.status != NavMeshPathStatus.PathComplete) return null;
            float len = 0f; for (int i = 1; i < p.corners.Length; i++) len += Vector3.Distance(p.corners[i - 1], p.corners[i]);
            return len > 3f && len < max ? p.corners : null;
        }

        static Vector3[] Route(Vector3 from, List<Transform> stalls, HashSet<Transform> used, float min, float max)
        {
            stalls.Sort((a, b) => (a.position - from).sqrMagnitude.CompareTo((b.position - from).sqrMagnitude));
            int tries = 0;
            foreach (var s in stalls)
            {
                float d = (s.position - from).magnitude;
                if (d < min || used.Contains(s)) continue;
                if (d > max || ++tries > 14) break;
                if (Corners(from, s.TransformPoint(-0.5f, 0f, 1.35f), max * 1.5f) is not { } path) continue;
                used.Add(s);
                foreach (var o in stalls) if ((o.position - s.position).sqrMagnitude < 9f) used.Add(o);   // не толпиться у одного прилавка
                return path;
            }
            return null;
        }

        /// <summary>Проход дворника: вперёд по взгляду, сколько позволяет сетка, до 26 м.</summary>
        static Vector3[] Aisle(Vector3 at, Vector3 dir)
        {
            for (float len = 26f; len > 6f; len -= 4f)
                if (Corners(at, at + dir * len, len * 1.4f) is { } p) return p;
            return null;
        }

        // ---------------------------------------------------------------- время

        bool Seen(Vector3 p, float r)
        {
            var v = _cam.WorldToViewportPoint(p + Vector3.up);
            float d = (p - _cam.transform.position).magnitude;
            return d < r && v.z > 0f && v.x > -0.1f && v.x < 1.1f;
        }

        void Show(bool force)
        {
            float m = _minutes();
            Set(morning, m >= 5 * 60 && m < MorningEnd, force);
            Set(evening, m >= SweepFrom && m < SweepTo || m >= 5 * 60 && m < DawnSweep, force);
            int day = m >= SweepFrom ? 1 : m < DawnSweep ? 1 : 0;
            if (day != _litterDay) { _litterDay = day; for (int i = 0; i < _bits.Length; i++) { _bits[i].Gone = false; _bits[i].Slide = 0f; } }
        }

        void Set(Transform g, bool on, bool force)
        {
            if (!g || g.gameObject.activeSelf == on) return;
            if (!force)                                                            // на глазах не появляются и не пропадают
                foreach (Transform c in g) if (c.gameObject.activeSelf && Seen(c.position, 48f)) return;
            g.gameObject.SetActive(on);
        }

        void Update()
        {
            if (!_ready || Time.deltaTime <= 0f) return;
            if (Time.unscaledTime >= _next) { _next = Time.unscaledTime + 0.5f; Show(false); }
            if (Sweeping) foreach (var s in _sweepers) Step(s, Time.deltaTime);
            Draw();
        }

        void Step(Sweeper s, float dt)
        {
            if ((s.T.position - _cam.transform.position).sqrMagnitude > 90f * 90f) return;
            s.Anim.SetBool(SweepId, true); s.Anim.SetFloat(SpeedId, 0f);
            var to = s.Path[s.At] - s.T.position; to.y = 0f;
            if (to.magnitude < 0.2f) { if (s.At + s.Dir < 0 || s.At + s.Dir >= s.Path.Length) s.Dir = -s.Dir; s.At += s.Dir; return; }
            var dir = to.normalized;
            s.T.rotation = Quaternion.RotateTowards(s.T.rotation, Quaternion.LookRotation(dir), 70f * dt);
            var p = s.T.position + s.T.forward * (0.30f * dt); p.y = Mathf.MoveTowards(p.y, s.Path[s.At].y, 0.2f * dt); s.T.position = p;
            if (Time.time < s.NextPuff) return;
            s.NextPuff = Time.time + 0.95f + UnityEngine.Random.value * 0.15f;
            var front = p + s.T.forward * 0.95f;
            if (_dust) for (int i = 0; i < 5; i++) _dust.Emit(new ParticleSystem.EmitParams { position = front + UnityEngine.Random.insideUnitSphere * 0.25f, velocity = s.T.forward * UnityEngine.Random.Range(0.25f, 0.7f) + Vector3.up * 0.18f + s.T.right * UnityEngine.Random.Range(-0.3f, 0.3f) }, 1);
            PlaceSounds.Current?.Play("broom", front, 0.38f, UnityEngine.Random.Range(0.93f, 1.08f), 15f);
            for (int i = 0; i < _bits.Length; i++)
            {
                ref var b = ref _bits[i];
                if (b.Gone || b.Slide > 0f || (b.P - front).sqrMagnitude > 1.1f * 1.1f) continue;
                b.Slide = 0.001f; b.To = b.P + (s.T.forward + s.T.right * UnityEngine.Random.Range(-0.4f, 0.4f)) * UnityEngine.Random.Range(0.6f, 1.2f);
                Swept++;
            }
        }

        void LateUpdate()
        {
            if (!_ready || !Sweeping) return;
            foreach (var s in _sweepers)
            {
                if (!s.Broom) continue;
                bool on = s.T.gameObject.activeInHierarchy; if (s.Broom.gameObject.activeSelf != on) s.Broom.gameObject.SetActive(on);
                var hr = s.HandR.position; var hl = s.HandL ? s.HandL.position : hr;
                var grip = Vector3.Lerp(hr, hl, 0.35f);
                float side = Vector3.Dot(grip - s.T.position, s.T.right);
                var low = s.T.position + s.T.forward * 0.85f + s.T.right * side * 2.2f; low.y = s.T.position.y + 0.01f;
                s.Broom.SetPositionAndRotation(low, Quaternion.FromToRotation(Vector3.up, (grip - low).normalized) * Quaternion.Euler(0f, s.T.eulerAngles.y, 0f));
            }
        }

        // ---------------------------------------------------------------- сор в проходах

        /// <summary>Капустные листья, луковая шелуха и обрывки бумаги у прилавков: одна пачка на вид, без объектов.</summary>
        void MakeLitter(List<Transform> stalls)
        {
            if (litter == null || litter.Length == 0) return;
            var rng = new System.Random(19); float R(float a, float b) => a + (b - a) * (float)rng.NextDouble();
            var list = new List<Bit>();
            for (int i = 0; i < stalls.Count && list.Count < 900; i++)
            {
                if (rng.NextDouble() < 0.45) continue;
                int n = rng.Next(1, 4);
                for (int k = 0; k < n; k++)
                {
                    var p = stalls[i].TransformPoint(R(-1.1f, 1.1f), 0f, R(0.9f, 2.4f));
                    if (!NavMesh.SamplePosition(p, out var h, 0.3f, NavMesh.AllAreas)) continue;
                    if (!Physics.Raycast(h.position + Vector3.up * 0.4f, Vector3.down, out var g, 0.8f, 1 << ProjectLayers.Environment, QueryTriggerInteraction.Ignore)) continue;
                    list.Add(new Bit { P = g.point + Vector3.up * 0.012f, Q = Quaternion.Euler(R(-9f, 9f), R(0f, 360f), R(-9f, 9f)), S = R(0.07f, 0.16f), Kind = rng.Next(litter.Length) });
                }
            }
            _bits = list.ToArray();
            _bitMesh = new Mesh[litter.Length]; _mat = new Matrix4x4[litter.Length][]; _count = new int[litter.Length];
            for (int i = 0; i < litter.Length; i++) { _bitMesh[i] = Leaf(i); _mat[i] = new Matrix4x4[_bits.Length]; }
        }

        /// <summary>Мятый лист: круглая сетка с волнистым краем, вид зависит от номера.</summary>
        static Mesh Leaf(int kind)
        {
            const int N = 18, M = 4; var v = new List<Vector3> { new(0f, 0.10f, 0f) }; var t = new List<int>();
            for (int r = 1; r <= M; r++) for (int i = 0; i < N; i++)
            {
                float a = i * Mathf.PI * 2f / N, k = r / (float)M;
                float rim = kind == 2 ? 1f / Mathf.Max(Mathf.Abs(Mathf.Cos(a)), Mathf.Abs(Mathf.Sin(a))) * 0.8f : 1f + 0.16f * Mathf.Sin(a * (5 + kind * 2)) + 0.08f * Mathf.Sin(a * 11f);
                float y = kind == 2 ? 0.10f * Mathf.Sin(a * 3f + k * 4f) * k : 0.32f * k * k * (0.6f + 0.4f * Mathf.Sin(a * 4f)) * (kind == 1 ? 1.3f : 0.8f);
                v.Add(new Vector3(Mathf.Cos(a) * k * rim * (kind == 1 ? 0.6f : 0.8f), y + 0.02f, Mathf.Sin(a) * k * rim));
            }
            for (int i = 0; i < N; i++) t.AddRange(new[] { 0, 1 + (i + 1) % N, 1 + i });
            for (int r = 0; r < M - 1; r++) for (int i = 0; i < N; i++) { int a = 1 + r * N + i, b = 1 + r * N + (i + 1) % N; t.AddRange(new[] { a, b, a + N, b, b + N, a + N }); }
            var m = new Mesh { name = "Litter" + kind }; m.SetVertices(v); m.SetTriangles(t, 0); m.RecalculateNormals(); m.RecalculateBounds();
            return m;
        }

        void Draw()
        {
            if (_bits.Length == 0) return;
            float m = _minutes();
            float amount = m < DawnSweep ? 0.8f : m < 10 * 60 ? 0f : Mathf.Lerp(0f, 1f, Mathf.InverseLerp(10 * 60, 19 * 60, m));   // копится за день
            if (amount <= 0.01f) return;
            var eye = _cam.transform.position; var f = _cam.transform.forward;
            Array.Clear(_count, 0, _count.Length);
            for (int i = 0; i < _bits.Length; i++)
            {
                ref var b = ref _bits[i];
                if (b.Gone || (i * 0.618034f) % 1f > amount) continue;
                if (b.Slide > 0f) { b.Slide += Time.deltaTime * 1.6f; if (b.Slide >= 1f) { b.Gone = true; continue; } }
                var to = b.P - eye;
                if (to.sqrMagnitude > 38f * 38f || Vector3.Dot(to, f) < -1f) continue;
                float e = b.Slide > 0f ? 1f - (1f - b.Slide) * (1f - b.Slide) : 0f, s = b.S * (1f - e * e);
                _mat[b.Kind][_count[b.Kind]++] = Matrix4x4.TRS(Vector3.Lerp(b.P, b.To, e) + Vector3.up * (0.08f * Mathf.Sin(e * Mathf.PI)), b.Q * Quaternion.Euler(0f, e * 260f, e * 140f), Vector3.one * s);
            }
            for (int k = 0; k < litter.Length; k++)
                if (_count[k] > 0)
                    UnityEngine.Graphics.RenderMeshInstanced(new RenderParams(litter[k]) { worldBounds = new Bounds(eye, Vector3.one * 90f), shadowCastingMode = ShadowCastingMode.Off, receiveShadows = true, lightProbeUsage = LightProbeUsage.BlendProbes }, _bitMesh[k], 0, _mat[k], _count[k]);
        }

        ParticleSystem Dust()
        {
            var go = new GameObject("BroomDust"); go.transform.SetParent(transform, false);
            var ps = go.AddComponent<ParticleSystem>(); ps.Stop();
            var main = ps.main; main.loop = false; main.playOnAwake = false; main.maxParticles = 220; main.simulationSpace = ParticleSystemSimulationSpace.World; main.gravityModifier = -0.01f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(1.1f, 2.2f); main.startSize = new ParticleSystem.MinMaxCurve(0.35f, 0.8f); main.startRotation = new ParticleSystem.MinMaxCurve(0f, 6.28f);
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(0.76f, 0.66f, 0.52f, 0.16f), new Color(0.66f, 0.57f, 0.45f, 0.26f));
            var em = ps.emission; em.enabled = false; var sh = ps.shape; sh.enabled = false;
            var size = ps.sizeOverLifetime; size.enabled = true; size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 0.45f, 1f, 1.7f));
            var col = ps.colorOverLifetime; col.enabled = true; var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) }, new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.15f), new GradientAlphaKey(0f, 1f) }); col.color = g;
            var a = FindAnyObjectByType<Atmosphere>(); var r = go.GetComponent<ParticleSystemRenderer>(); if (a && a.smokeMat) r.sharedMaterial = a.smokeMat; else r.enabled = false;
            r.shadowCastingMode = ShadowCastingMode.Off;
            return ps;
        }
    }
}
