using System;
using System.Collections.Generic;
using System.Linq;
using Posht.Audio;
using Posht.Core;
using Posht.Gameplay.NPC;
using Posht.Graphics;
using UnityEngine;
using UnityEngine.AI;

namespace Posht.App
{
    /// <summary>
    /// Люди праздника в самой игре — такими же, как в фильме: танец руками по позам с шёлковыми платками, хоровод вокруг солистки,
    /// жених и невеста с букетом. В сцене на их местах стоят прохожие с пакетами и корзинами, и руки у них висят: при запуске их
    /// заменяет праздничный состав (<see cref="FestivalProps"/>). Имена групп прежние — на них рассчитаны генератор и съёмка.
    /// Шаги — в такт музыке площади. Позы костей меняются после анимации, поэтому порядок — в самом конце LateUpdate.
    /// </summary>
    [DefaultExecutionOrder(10000)]
    public sealed class FestivalCast : StageKit
    {
        const float PeopleFar = 80f, SilkFar = 38f, RingR = 2.2f, RingTurn = 13f;
        static readonly Vector3 DanceAt = new(0.35f, 0f, -1.1f);
        static readonly string[] Ring = { "Raqqosa2", "Raqqosa3", "Yigit1", "Raqqosa3", "Raqqosa2", "Yigit1" };

        /// <summary>Группа праздника. Кости есть только у включённых людей, поэтому Dress зовётся при первом показе.</summary>
        sealed class Group { public Transform Root; public readonly List<Dancer> People = new(); public Action<Group> Dress; public bool Shown; }

        readonly List<Group> _groups = new();
        readonly Collider[] _near = new Collider[4];
        RuntimeAnimatorController _moves;
        float _beat = 0.51f, _sec, _heard; int _loops, _hit;
        /// <summary>Музыка праздника: танцоры слушают, где она сейчас.</summary>
        public SoundLoop Music { get; set; }
        float _walk, _pace = 1f;

        private protected override float Sec => _sec;
        /// <summary>Сколько мс занял последний шаг танца (позы, лица, ткань).</summary>
        public float StepMs { get; private set; }
        readonly System.Diagnostics.Stopwatch _watch = new();
        public int Dancing => _groups.Where(g => g.Shown).Sum(g => g.People.Count);

        public static FestivalCast Install(GameObject festival, Camera cam, Atmosphere atm)
        {
            var f = festival.AddComponent<FestivalCast>();
            f._cam = cam; f._atm = atm; f._day = atm ? atm.GetComponent<DayCycle>() : null;
            f._moves = festival.GetComponentsInChildren<Animator>(true).Select(a => a.runtimeAnimatorController).FirstOrDefault(c => c);
            if (!f.CastModel("Raqqosa1") || !f._moves) { Debug.LogWarning("[Festival] нет праздничного состава (Tools/Posht/Festival/Ensure Cast): танцуют прохожие"); f.enabled = false; return f; }
            f.BuildWedding(); f.BuildNavruz();
            return f;
        }

        /// <summary>Сменился праздник: beat — доля его музыки, с.</summary>
        public void Follow(float beat) { _beat = beat; _sec = _heard = 0f; _loops = 0; }

        // ------------------------------------------------------------------ состав
        Group Take(string path, Action<Group> dress)
        {
            var root = transform.Find(path); if (!root) return null;
            var g = new Group { Root = root, Dress = dress }; _groups.Add(g);
            return g;
        }

        static void Hide(Group g, Func<Transform, bool> which) { foreach (Transform c in g.Root) if (which(c)) c.gameObject.SetActive(false); }

        /// <summary>Поставить артиста в группу: место — в осях площадки. Капсула — чтобы мимо людей ходили, а не сквозь них.</summary>
        Transform Put(Group g, string model, Vector3 at, float yaw)
        {
            var root = new GameObject(model).transform;
            root.SetParent(g.Root, false);
            root.SetPositionAndRotation(transform.TransformPoint(at), Quaternion.Euler(0f, transform.eulerAngles.y + yaw, 0f));
            var vis = Instantiate(CastModel(model), root); vis.transform.localPosition = Vector3.zero; vis.transform.localRotation = Quaternion.identity;
            var an = vis.GetComponentInChildren<Animator>(true);
            an.runtimeAnimatorController = _moves; an.applyRootMotion = false; an.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            var c = root.gameObject.AddComponent<CapsuleCollider>(); c.radius = 0.28f; c.height = 1.7f; c.center = Vector3.up * 0.85f;
            root.gameObject.AddComponent<Rigidbody>().isKinematic = true;
            SetLayer(root.gameObject, ProjectLayers.NPC);
            return root;
        }

        /// <summary>Прохожие обходят: помеха на навигации (у людей сцены она была своя).</summary>
        void Obstacle(Transform parent, Vector3 at, float radius, bool carve = false)
        {
            var o = new GameObject("Obstacle").AddComponent<NavMeshObstacle>(); o.transform.SetParent(parent, false); o.transform.position = at;
            o.shape = NavMeshObstacleShape.Capsule; o.radius = radius; o.height = 2f; o.center = Vector3.up; o.carving = carve; o.carveOnlyStationary = true;
        }

        Dancer Wake(Group g, Transform root)
        {
            var an = root ? root.GetComponentInChildren<Animator>() : null; if (!an || !an.isHuman) return null;
            var d = new Dancer { T = root, An = an, R = new Arm(an, true), L = new Arm(an, false), Man = root.name is "Yigit1" or "Kuyov", Beat = _beat };
            d.Chest = an.GetBoneTransform(HumanBodyBones.Chest); if (!d.Chest) d.Chest = an.GetBoneTransform(HumanBodyBones.Spine);
            d.Face = MakeLive(root, null, _ => 0.9f); if (d.Face != null) d.Face.Hold = 0.35f;
            g.People.Add(d);
            return d;
        }

        void Silk(Group g, Dancer d, bool right, int tex, float size)
        {
            if (d?.Face == null) return;
            int n = d.Scarves.Count; Scarf(d, right, tex, size); if (d.Scarves.Count == n) return;
            var c = d.Scarves[n]; c.Iter = 6; c.Go.transform.SetParent(g.Root, true); c.Go.SetActive(false);
        }

        /// <summary>Подошёл игрок — смотрит на него, иначе — куда велено.</summary>
        Func<Vector3?> Notice(Dancer d, Func<Vector3> otherwise, float near) => () =>
        {
            var eye = _cam.transform.position; var to = eye - d.T.position; to.y = 0f;
            return to.magnitude < near && Vector3.Angle(d.T.forward, to) < 75f ? eye : otherwise();
        };

        void BuildWedding()
        {
            var g = Take("Wedding/Dance", gr =>
            {
                Vector3 c = transform.TransformPoint(DanceAt); float yaw0 = transform.eulerAngles.y; int i = 0;
                foreach (var root in gr.Root.Cast<Transform>().Where(x => x.gameObject.activeSelf).ToList())
                {
                    var d = Wake(gr, root); if (d == null) continue;
                    if (root.name == "Raqqosa1")
                    {
                        d.SpinAt = 3.4f;
                        d.Way = t => (c + transform.rotation * V(Mathf.Sin(_walk * 0.8f) * 0.14f, 0f, Mathf.Cos(_walk * 1.1f) * 0.10f), yaw0 + 180f + 38f * Mathf.Sin(_walk * 0.45f));
                        if (d.Face != null) { d.Face.Look = Notice(d, () => d.T.position + d.T.forward * 5f + Vector3.up * 1.6f, 9f); d.Face.Weight = _ => 0.85f; d.Face.Smile = _ => 1.05f; }
                        Silk(gr, d, true, 5, 0.70f); Silk(gr, d, false, 0, 0.70f);
                        continue;
                    }
                    int k = i++; float a0 = yaw0 + k * 360f / Ring.Length + 12f;
                    d.Shift = k % 2 == 0 ? 1 : 5; d.Lag = 0.05f * (k % 3);
                    d.Way = t => { float a = a0 + RingTurn * _walk, r = a * Mathf.Deg2Rad; return (c + V(Mathf.Sin(r), 0f, Mathf.Cos(r)) * RingR, a + 126f + 14f * Mathf.Sin(_walk * 2.6f + k)); };
                    if (d.Face != null) { d.Face.Look = Notice(d, () => c + Vector3.up * 1.5f, 5f); d.Face.Weight = _ => 0.6f; d.Face.Smile = _ => 1f; }
                    if (!d.Man) Silk(gr, d, k % 2 == 0, 1 + k, 0.85f);
                }
            });
            if (g != null)
            {
                Hide(g, _ => true);
                Put(g, "Raqqosa1", DanceAt, 180f);
                Obstacle(g.Root, transform.TransformPoint(DanceAt), RingR + 0.4f, true);
                for (int i = 0; i < Ring.Length; i++) { float a = i * 360f / Ring.Length + 12f, r = a * Mathf.Deg2Rad; Put(g, Ring[i], DanceAt + V(Mathf.Sin(r), 0f, Mathf.Cos(r)) * RingR, a + 126f); }
            }

            g = Take("Wedding/Couple", gr =>
            {
                Dancer Find(string n) => Wake(gr, gr.Root.Cast<Transform>().FirstOrDefault(x => x.name == n));
                var groom = Find("Kuyov"); var bride = Find("KelinOq"); if (groom?.Face == null || bride?.Face == null) return;
                groom.Still = (KHeart, KRest); bride.Still = (KHold, KHold);
                Vector3 Eyes(Dancer d) => d.Face.Head.position + Vector3.up * 0.06f;
                // то друг на друга, то на танец; подошёл гость — оба на него
                Vector3 Glance(Dancer other, float shift) => Mathf.Repeat(_sec + shift, 11f) < 5f ? Eyes(other) : transform.TransformPoint(DanceAt) + Vector3.up * 1.4f;
                groom.Face.Look = Notice(groom, () => Glance(bride, 0f), 6f); bride.Face.Look = Notice(bride, () => Glance(groom, 1.2f), 6f);
                foreach (var d in new[] { groom, bride }) { d.Face.Weight = _ => 0.9f; d.Face.MaxYaw = 58f; d.Face.Rate = 4f; }
                var b = Bouquet(); b.SetParent(gr.Root, true); SetLayer(b.gameObject, ProjectLayers.NPC);
                _late.Add(() => { if (gr.Shown) b.SetPositionAndRotation((bride.L.Hand.position + bride.R.Hand.position) * 0.5f + bride.T.forward * 0.07f + Vector3.up * 0.09f, bride.T.rotation * Quaternion.Euler(24f, 0f, 0f)); });
            });
            if (g != null)
            {
                Hide(g, _ => true);
                if (g.Root.TryGetComponent<MarketScene>(out var talk)) talk.enabled = false;          // «беседа» разворачивала бы их и махала руками
                Put(g, "Kuyov", V(-0.36f, 0f, 3.45f), 168f); Put(g, "KelinOq", V(0.36f, 0f, 3.45f), 192f);
                foreach (var n in new[] { "Kuyov", "KelinOq" }) if (g.Root.Find(n) is { } t) Obstacle(t, t.position, 0.35f);
            }

            // у мальчика руки свободны — хлопает в такт; у старших в руках гостинцы
            Take("Wedding/Guests", gr =>
            {
                var d = Wake(gr, gr.Root.Cast<Transform>().FirstOrDefault(x => x.name == "Boy"));
                if (d != null) { d.Clap = true; if (d.Face != null) d.Face.Look = () => transform.TransformPoint(DanceAt) + Vector3.up * 1.4f; }
            });
        }

        void BuildNavruz()
        {
            var g = Take("Navruz/Dance", gr =>
            {
                int i = 0;
                foreach (var root in gr.Root.Cast<Transform>().Where(x => x.gameObject.activeSelf).ToList())
                {
                    var d = Wake(gr, root); if (d == null) continue;
                    int k = i++; var p = root.position; float yaw = root.eulerAngles.y;
                    d.Shift = k * 3; d.Lag = 0.04f * k; d.SpinAt = k * 2.7f;
                    d.Way = t => (p + V(Mathf.Sin(_walk * 0.7f + k) * 0.12f, 0f, Mathf.Cos(_walk * 0.9f + k) * 0.10f), yaw + 26f * Mathf.Sin(_walk * 0.6f + k * 1.7f));
                    if (d.Face != null) { d.Face.Look = Notice(d, () => d.T.position + d.T.forward * 5f + Vector3.up * 1.5f, 7f); d.Face.Weight = _ => 0.8f; d.Face.Smile = _ => 1f; }
                    if (root.name != "Girl") Silk(gr, d, k % 2 == 0, root.name == "Raqqosa1" ? 0 : 2, 0.85f);
                }
            });
            if (g == null) return;
            Hide(g, c => c.name != "Girl");
            Put(g, "Raqqosa3", V(-3.3f, 0f, -2.2f), 150f); Put(g, "Raqqosa1", V(-1.5f, 0f, -2.8f), 200f);
            foreach (var n in new[] { "Raqqosa3", "Raqqosa1" }) if (g.Root.Find(n) is { } t) Obstacle(t, t.position, 0.45f);
            var girl = g.Root.Find("Girl"); if (girl) girl.position = transform.TransformPoint(V(0.2f, girl.localPosition.y, -2.7f));
        }

        // ------------------------------------------------------------------ каждый кадр
        void LateUpdate()
        {
            PumpTextures();
            float dt = Time.deltaTime; if (dt <= 0f) return;                                          // пауза: аниматор кости не переписывает, повороты бы копились
            _watch.Restart(); Listen(dt);
            float far = (_cam.transform.position - transform.position).magnitude; bool busy = false; Transform clap = null;
            foreach (var g in _groups)
            {
                bool on = g.Root.gameObject.activeInHierarchy;
                if (!on) { if (g.Shown) foreach (var d in g.People) foreach (var c in d.Scarves) c.Go.SetActive(false); g.Shown = false; continue; }
                if (g.Dress != null) { g.Dress(g); g.Dress = null; }
                g.Shown = true;
                if (far > PeopleFar) { foreach (var d in g.People) foreach (var c in d.Scarves) c.Go.SetActive(false); continue; }
                foreach (var d in g.People)
                {
                    d.Beat = _beat;
                    DanceLate(d, _sec, Mathf.Min(dt, 1f / 30f)); if (d.Clap) clap = d.T;
                    foreach (var c in d.Scarves)
                        if (c.Go.activeSelf != far < SilkFar) { if (far < SilkFar) { c.Rejoin(); c.Upload(_cam.transform.position); } c.Go.SetActive(far < SilkFar); }
                    if (d.Way != null && !busy) busy = Blocked(d.T.position);
                }
                SilkLate(g.People, Mathf.Min(dt, 1f / 30f));
            }
            int hit = Mathf.FloorToInt(_sec / _beat); if (hit != _hit) { _hit = hit; if (clap && far < 40f && Music != null) Posht.Audio.Sound.Play("clap_beat", clap.position + Vector3.up, 0.5f); }   // ладони сходятся на целой доле
            for (int i = 0; i < _late.Count; i++) _late[i]();
            // человек или тачка на пути — хоровод танцует на месте, никого не толкая
            _pace = Mathf.MoveTowards(_pace, busy ? 0f : 1f, dt * (busy ? 6f : 1.2f)); _walk += dt * _pace;
            StepMs = (float)_watch.Elapsed.TotalMilliseconds;
        }

        bool Blocked(Vector3 p) => Physics.OverlapSphereNonAlloc(p + Vector3.up * 0.8f, 0.8f, _near, 1 << ProjectLayers.Player | 1 << ProjectLayers.Cart, QueryTriggerInteraction.Ignore) > 0;

        /// <summary>Секунды музыки без швов: петля не сбрасывает танец, ступеньки звукового буфера сглажены.</summary>
        void Listen(float dt)
        {
            _sec += dt;
            float len = Music?.Length ?? 0f; if (len <= 0f) return;
            float t = Music.Position; if (t < _heard - 1f) _loops++; _heard = t;
            float gap = _loops * len + t - _sec;
            _sec += Mathf.Abs(gap) > 1f ? gap : gap * Mathf.Min(1f, dt * 2f);
        }
    }
}
