using System;
using System.Collections.Generic;
using Posht.Audio;
using Posht.Core;
using Posht.Core.Events;
using Posht.Gameplay.Cart;
using Posht.Gameplay.Items;
using Posht.Gameplay.NPC;
using Posht.Gameplay.World;
using Posht.Graphics;
using UnityEngine;
using Random = UnityEngine.Random;

namespace Posht.App
{
    /// <summary>
    /// Голос тачки (2026-12-29): обод катится по плитке, асфальту, земле и снегу разными записями, на стыках плит стучит каждое колесо, доски скрипят в такт хода, подвеска бьёт на бордюре,
    /// товар в кузове отзывается своим голосом — дыня, ящик, мешок, корзина, глина, шёлк. Тачка соперника, ишачьи повозки и грузчики с ящиками звучат тем же набором (<see cref="Ghost"/>).
    /// </summary>
    public sealed class CartSound : MonoBehaviour
    {
        static readonly string[] Loops = { "cart_tile", "cart_asphalt", "cart_dirt", "cart_snow" };

        /// <summary>Два колеса на одной оси: качение, стыки, скрип.</summary>
        sealed class Rolling
        {
            public Transform Body; public Vector3 At; public float Half = 0.5f, Weight = 1f, Load; public bool Real; public Func<float> Speed;
            readonly SoundLoop[] _loops = new SoundLoop[4]; readonly float[] _left = { 0.3f, 0.36f }; float _creak, _askAt, _v; int _kind; Soundscape.Floor _floor; Vector3 _was; bool _has;
            public Action<float, Vector3> Bump;

            public void Tick(float dt, bool ground)
            {
                var p = Body.TransformPoint(At); if (!_has) { _has = true; _was = p; return; }
                float raw = Speed != null ? Mathf.Abs(Speed()) : (p - _was).magnitude / dt; _was = p; if (raw > 14f) raw = 0f; _v = Mathf.Lerp(_v, raw, 1f - Mathf.Exp(-dt * 12f));
                if (Time.time > _askAt && Soundscape.Current)
                {
                    _askAt = Time.time + 0.12f; _floor = Soundscape.Current.FloorAt(p); bool snow = Seasons.State.Snow > 0.2f && Soundscape.Current.Open(p);
                    _kind = snow ? 3 : _floor switch { Soundscape.Floor.Asphalt => 1, Soundscape.Floor.Dirt or Soundscape.Floor.Grass or Soundscape.Floor.Gravel or Soundscape.Floor.Carpet => 2, _ => 0 };
                }
                float go = ground ? Mathf.Pow(Mathf.Clamp01(_v / 2.4f), 0.7f) : 0f, vol = go * (0.72f + 0.28f * Load) * Weight;
                for (int i = 0; i < 4; i++)
                {
                    float want = i == _kind ? vol : 0f; if (_loops[i] == null) { if (want <= 0.01f) continue; _loops[i] = Sound.Loop(Loops[i], Body, At + Vector3.down * 0.05f, 0f); _loops[i].Fade = 0.12f; }
                    _loops[i].Volume = want; _loops[i].Pitch = Mathf.Lerp(0.74f, 1.26f, Mathf.InverseLerp(0.3f, 5f, _v)) * (_floor == Soundscape.Floor.Stone ? 0.94f : _floor == Soundscape.Floor.Wood ? 0.86f : 1f) * (1f - 0.05f * Load);
                }
                if (!ground || _v < 0.15f) return;
                for (int w = 0; w < 2; w++)
                {
                    _left[w] -= _v * dt; if (_left[w] > 0f) continue;
                    var (step, jitter, hard) = _kind == 3 ? (1.9f, 0.9f, 0.18f) : _floor switch                                                  // метров между стыками, разброс, сила
                    {
                        Soundscape.Floor.Tile => (0.6f, 0.02f, 0.62f), Soundscape.Floor.Stone => (0.8f, 0.03f, 1f), Soundscape.Floor.Asphalt => (3.2f, 1.7f, 0.7f), Soundscape.Floor.Wood => (0.24f, 0.01f, 0.8f),
                        Soundscape.Floor.Metal => (1.2f, 0.1f, 0.9f), Soundscape.Floor.Gravel => (0.3f, 0.2f, 0.4f), _ => (1.3f, 0.8f, 0.4f),
                    };
                    _left[w] = step + jitter * Random.Range(-1f, 1f);
                    var at = Body.TransformPoint(At + Vector3.right * (w == 0 ? -Half : Half)); float k = hard * Mathf.Lerp(0.3f, 1f, Mathf.InverseLerp(0.3f, 3.6f, _v)) * (0.75f + 0.25f * Load) * Weight;
                    Sound.Play("cart_joint", at, k, Mathf.Lerp(0.93f, 1.07f, Mathf.InverseLerp(0.5f, 4f, _v)) * (_kind == 2 ? 0.82f : 1f)); Bump?.Invoke(k, at);
                }
                _creak -= dt * Mathf.Lerp(0.5f, 1.5f, Mathf.Clamp01(_v / 3f)) * (0.7f + 0.6f * Load);
                if (_creak <= 0f) { _creak = Random.Range(0.9f, 2.6f); Sound.Play("cart_creak", Body.TransformPoint(At + Vector3.up * 0.4f), Weight * (0.5f + 0.5f * Load), Random.Range(0.92f, 1.08f)); }
            }

            public void Hush() { foreach (var l in _loops) if (l != null) l.Volume = 0f; _has = false; }
            public void Drop() { foreach (var l in _loops) l?.Stop(0.3f); }
        }

        sealed class Loose { public CargoItem Item; public SoundLoop Loop; public float Until; }

        CartPhysics _cart; CartHarness _harness; CartCargoZone _zone; Rolling _main; readonly List<Rolling> _ghosts = new(); readonly List<Loose> _loose = new(); readonly List<(PorterWalker who, bool carried)> _porters = new(); readonly List<IDisposable> _subs = new();
        readonly float[] _press = new float[2], _air = new float[2]; float _knockAt, _rattleAt, _countAt; bool _tipped; readonly Collider[] _near = new Collider[12];

        public static CartSound Current { get; private set; }

        public static CartSound Install(EventBus events, CartHarness cart, Transform player)
        {
            if (!cart || !Sound.On) return null;
            var s = new GameObject("[CartSound]").AddComponent<CartSound>(); Current = s; s._harness = cart; s._cart = cart.GetComponent<CartPhysics>(); s._zone = cart.GetComponent<CartCargoZone>();
            s._main = new Rolling { Body = cart.transform, At = Vector3.zero, Real = true, Speed = () => s._cart.ForwardSpeed, Bump = (k, _) => s.Rattle(k) };
            s._subs.Add(events.Subscribe<CartHarnessChanged>(e =>
            {
                var grip = cart.GripWorld;
                if (e.Harnessed) { Sound.Play("cart_grab", grip); Sound.Play("hand", grip, 0.8f); PeopleSound.Effort(player, 0.6f); }
                else if (e.BrokeAway) { Sound.Play("cart_break", grip); s.Rattle(1f); }
                else { Sound.Play("cart_down", cart.transform.TransformPoint(0f, 0.1f, -0.8f)); s.Rattle(0.6f); }
            }));
            s._subs.Add(events.Subscribe<CargoKnocked>(e => Knock(e.ItemId, e.Position, e.Speed, e.OnCart)));
            s._subs.Add(events.Subscribe<CargoHandled>(e => { Sound.Play(Cue(e.ItemId, e.Taken ? 1 : 2), e.Position); Sound.Play("hand", e.Position, 0.6f); if (e.Taken) PeopleSound.Effort(player, 0.5f); }));
            s._subs.Add(events.Subscribe<CargoSpilled>(e => s.Spill(e)));
            s._subs.Add(events.Subscribe<CargoSmashed>(e => { Sound.Play(Kind(e.ItemId) == "pottery" ? "dish_break" : "melon_splat", e.Position, Mathf.Lerp(0.7f, 1f, Mathf.InverseLerp(3f, 8f, e.Speed))); PeopleSound.Gasp(e.Position); }));
            foreach (var d in FindObjectsByType<DonkeyCartRoute>(FindObjectsInactive.Include)) s.Donkey(d);
            foreach (var w in FindObjectsByType<PorterWalker>(FindObjectsInactive.Include)) if (w.transform.Find("Load")) s._porters.Add((w, w.Carrying));
            return s;
        }

        void OnDestroy() { foreach (var x in _subs) x.Dispose(); if (Current == this) Current = null; }

        // ------------------------------------------------------------------ чужие повозки
        /// <summary>Тачка без физики: звучит, пока движется её хозяин.</summary>
        public static void Ghost(Transform body, Vector3 axle, float half = 0.5f, float load = 0.6f, float weight = 0.8f) { if (Current && body) Current._ghosts.Add(new Rolling { Body = body, At = axle, Half = half, Load = load, Weight = weight }); }

        void Donkey(DonkeyCartRoute route)
        {
            var t = route.transform; var a = route.GetComponent<DonkeyAnimator>(); Ghost(t, new Vector3(0f, 0f, -1.9f), 0.62f, 0.8f, 1f);
            if (a) a.Footfall += leg =>
            {
                if ((t.position - Sound.EarPos).sqrMagnitude > 45f * 45f) return;
                var hoof = t.TransformPoint(new Vector3(leg < 2 ? -0.14f : 0.14f, 0f, leg % 2 == 0 ? -0.4f : 0.42f)); string road = Soundscape.Current ? Soundscape.Current.Road(hoof) : "stone";
                Sound.Play("hoof_" + road, hoof, leg == 0 ? 0.62f : 0.5f, leg % 2 == 0 ? 0.95f : 1.01f); if (leg == 3) Sound.Play("bell", new Vector3(0f, 1f, 0.6f), 0.6f, 0.95f, t);
            };
        }

        // ------------------------------------------------------------------ товар
        static string Kind(string id) => id switch { "crate" => "crate", "sack" => "sack", "basket" => "basket", "pottery" => "pottery", "silk" => "silk", _ => "melon" };

        /// <summary>Звук вида: 0 — удар, 1 — взяли, 2 — поставили, 3 — потряхивает на ходу, 4 — слабо качнуло.</summary>
        static string Cue(string id, int what) => (Kind(id), what) switch
        {
            ("crate", 0) => "crate_hit", ("crate", 1) => "crate_take", ("crate", 2) => "crate_put", ("crate", _) => "crate_rattle",
            ("sack", 0) => "sack_hit", ("sack", 1) => "sack_take", ("sack", _) => "sack_put",
            ("basket", 0) => "basket", ("basket", 3) => "fruit_roll", ("basket", _) => "basket",
            ("pottery", 0) => "dish_put", ("pottery", 1) => "dish_take", ("pottery", 2) => "dish_put", ("pottery", _) => "dish_clink",
            ("silk", 1) => "cloth_take", ("silk", _) => "cloth_put",
            (_, 0) => "melon_hit", (_, 1) => "melon_take", _ => "melon_soft",
        };

        static void Knock(string id, Vector3 at, float speed, bool onCart)
        {
            float k = Mathf.InverseLerp(0.3f, onCart ? 3.2f : 5f, speed); if (onCart && k < 0.12f && Kind(id) is "sack" or "silk") return;
            Sound.Play(Cue(id, onCart && k < 0.45f ? 4 : 0), at, Mathf.Lerp(0.2f, 1f, Mathf.Sqrt(k)), Mathf.Lerp(1.06f, 0.96f, k));
        }

        /// <summary>Кузов тряхнуло: отзывается один из товаров.</summary>
        void Rattle(float k)
        {
            if (Time.time < _rattleAt || !_zone || Random.value > 0.25f + 0.6f * k || _main.Load <= 0.02f) return;
            _rattleAt = Time.time + Random.Range(0.12f, 0.34f); var list = _zone.Tracked; if (list.Count == 0) return;
            var it = list[Random.Range(0, list.Count)]; if (!it || !it.isActiveAndEnabled || !_zone.Contains(it.transform.position) || Kind(it.itemId) is "sack" or "silk") return;
            Sound.Play(Cue(it.itemId, 3), it.transform.position, (Kind(it.itemId) == "melon" ? 0.35f : 0.7f) * Mathf.Clamp01(k));
        }

        void Spill(CargoSpilled e)
        {
            string kind = Kind(e.ItemId); if (kind == "basket" || kind == "crate") Soundscape.Later(0.08f, "fruit_roll", e.Position, 1f);
            if (kind == "pottery") Sound.Play("dish_break", e.Position, Random.Range(0.6f, 0.9f));                                             // ящик с посудой упал на землю: внутри что-то треснуло
            PeopleSound.Gasp(e.Position); if (kind != "melon") return;
            int n = Physics.OverlapSphereNonAlloc(e.Position, 0.35f, _near, 1 << ProjectLayers.Cargo, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                var it = _near[i].GetComponentInParent<CargoItem>(); if (!it || _loose.Exists(l => l.Item == it)) continue;
                _loose.Add(new Loose { Item = it, Until = Time.time + 9f, Loop = Sound.Loop("melon_roll", it.transform, Vector3.zero, 0f) }); break;      // покатилась по земле
            }
        }

        // ------------------------------------------------------------------ подвеска
        void FixedUpdate()
        {
            if (!_cart || !_cart.isActiveAndEnabled) return;
            float dt = Time.fixedDeltaTime; if (dt <= 0f) return;
            for (int i = 0; i < 2 && i < _cart.wheels.Length; i++)
            {
                var (on, c, at) = _cart.WheelState(i); float v = (c - _press[i]) / dt; _press[i] = c;
                if (!on) { _air[i] += dt; continue; }
                bool fell = _air[i] > 0.08f; _air[i] = 0f;
                if ((v > 0.75f || fell) && Time.time > _knockAt) { _knockAt = Time.time + 0.11f; float k = Mathf.Clamp01(Mathf.InverseLerp(0.5f, 2.6f, v) + (fell ? 0.35f : 0f)); Sound.Play("cart_knock", at, Mathf.Lerp(0.35f, 1f, k), 1.05f - 0.1f * _main.Load); Rattle(0.5f + k); }
            }
        }

        void Update()
        {
            float dt = Time.deltaTime; if (dt <= 0f || !_cart) return;
            if (Time.time > _countAt && _zone) { _countAt = Time.time + 0.5f; _zone.Count(out float mass, out _); _main.Load = Mathf.Clamp01(mass / 36f); }
            if (_cart.isActiveAndEnabled) _main.Tick(dt, _cart.GroundedWheels > 0); else _main.Hush();
            bool over = Mathf.Abs(_cart.RollDeg) > 55f; if (over && !_tipped) { Sound.Play("cart_tip", _cart.transform.position + Vector3.up * 0.3f); PeopleSound.Gasp(_cart.transform.position); } _tipped = over;
            Vector3 ear = Sound.EarPos;
            for (int i = 0; i < _porters.Count; i++)
            {
                var (w, had) = _porters[i]; if (!w || w.Carrying == had) continue; _porters[i] = (w, w.Carrying); if (!w.isActiveAndEnabled) continue;
                var at = w.transform.position + w.transform.forward * 0.4f; bool sack = i % 3 == 0;                                              // присел, взял или поставил, выдохнул
                if (w.Carrying) { Soundscape.Later(0.55f, sack ? "sack_take" : "crate_take", at + Vector3.up * 0.3f); Soundscape.Later(0.75f, "effort", at + Vector3.up * 1.4f, 0.8f, Random.Range(0.94f, 1.05f)); }
                else { Soundscape.Later(0.6f, sack ? "sack_put" : "crate_put", at + Vector3.up * 0.2f, 0.8f); if (Random.value < 0.4f) Soundscape.Later(1.1f, "sigh", at + Vector3.up * 1.5f, 0.8f, 0.96f); }
            }
            for (int i = _ghosts.Count - 1; i >= 0; i--)
            {
                var g = _ghosts[i]; if (!g.Body) { g.Drop(); _ghosts.RemoveAt(i); continue; }
                if (g.Body.gameObject.activeInHierarchy && (g.Body.position - ear).sqrMagnitude < 45f * 45f) g.Tick(dt, true); else g.Hush();
            }
            for (int i = _loose.Count - 1; i >= 0; i--)
            {
                var l = _loose[i]; if (!l.Item || !l.Item.isActiveAndEnabled || Time.time > l.Until || _zone && _zone.Contains(l.Item.transform.position)) { l.Loop.Stop(0.2f); _loose.RemoveAt(i); continue; }
                float v = l.Item.Body.isKinematic ? 0f : l.Item.Body.linearVelocity.magnitude; l.Loop.Volume = Mathf.InverseLerp(0.15f, 2.2f, v); l.Loop.Pitch = Mathf.Lerp(0.8f, 1.2f, v / 3f);
            }
        }
    }
}
