using System;
using System.Collections.Generic;
using Posht.Core.Events;
using Posht.Gameplay.Cart;
using Posht.Gameplay.Economy;
using Posht.Gameplay.World;
using UnityEngine;

namespace Posht.App
{
    /// <summary>
    /// Живые записи (CC0, список — Audio/LICENSES.md): гул улицы и купола, утренние птицы, колёса тачки, глухой стук дыни, керамика, доски, мешковина.
    /// Нарезка лежит в Resources/Audio. Синтезированные голоса мест (<see cref="PlaceSounds"/>) остаются поверх.
    /// У мечети и медресе толпа почти стихает.
    /// </summary>
    public sealed class RealSounds : MonoBehaviour
    {
        static readonly Vector3 Dome = Vector3.zero; const float DomeRadius = 36f;

        readonly Dictionary<string, AudioClip[]> _sets = new();
        readonly List<IDisposable> _subs = new();
        AudioSource _street, _hall, _birds, _wheels; AudioSource[] _one; int _k; float _nextHit;
        Transform _player; CartPhysics _cart; Func<float> _minutes; Func<bool> _rain;

        public static RealSounds Current { get; private set; }
        public int Hits { get; private set; }
        public int Loaded { get; private set; }

        public static RealSounds Install(EventBus events, Transform player, CartPhysics cart, Func<float> minutes, Func<bool> rain)
        {
            var r = new GameObject("[RealSounds]").AddComponent<RealSounds>();
            r._player = player; r._cart = cart; r._minutes = minutes; r._rain = rain;
            r.Load("knock", "splat", "clay", "wood", "sack", "dove");
            r._street = r.Loop("amb_street", 0f); r._hall = r.Loop("amb_dome", 0f); r._birds = r.Loop("amb_birds", 0f); r._wheels = r.Loop("cart_roll", 1f);
            r._one = new AudioSource[6]; for (int i = 0; i < r._one.Length; i++) r._one[i] = r.Source("Hit", 1f);
            r._subs.Add(events.Subscribe<CargoBruised>(e => r.Hit(e.ItemId, e.Position, 0.5f)));
            r._subs.Add(events.Subscribe<CargoSpilled>(e => r.Hit(e.ItemId, e.Position, 0.9f)));
            Debug.Log($"[RealSounds] записей {r.Loaded}");
            return Current = r;
        }

        void OnDestroy() { foreach (var s in _subs) s.Dispose(); if (Current == this) Current = null; }

        void Load(params string[] names)
        {
            foreach (var n in names)
            {
                var l = new List<AudioClip>(); var one = Resources.Load<AudioClip>("Audio/" + n); if (one) l.Add(one);
                for (int i = 0; i < 6; i++) { var c = Resources.Load<AudioClip>("Audio/" + n + i); if (!c) break; l.Add(c); }
                _sets[n] = l.ToArray(); Loaded += l.Count;
            }
        }

        AudioSource Source(string n, float space)
        {
            var s = new GameObject(n).AddComponent<AudioSource>(); s.transform.SetParent(transform, false); s.playOnAwake = false; s.spatialBlend = space; s.dopplerLevel = 0f;
            s.rolloffMode = AudioRolloffMode.Linear; s.minDistance = 1.5f; s.maxDistance = 22f; return s;
        }

        AudioSource Loop(string n, float space)
        {
            var s = Source(n, space); s.clip = Resources.Load<AudioClip>("Audio/" + n); s.loop = true; s.volume = 0f; if (s.clip) Loaded++; return s;
        }

        /// <summary>Случайный вариант записи (null — записи нет).</summary>
        public AudioClip Pick(string set) => _sets.TryGetValue(set, out var a) && a.Length > 0 ? a[UnityEngine.Random.Range(0, a.Length)] : null;

        /// <summary>Чем звучит груз: дыня — глухо, посуда — керамикой, ящик — досками, мешок и корзина — мешковиной, шёлк — почти никак.</summary>
        public static string SetOf(string item) => item switch { "pottery" => "clay", "crate" => "wood", "sack" or "basket" or "silk" => "sack", _ => "knock" };

        void Hit(string item, Vector3 at, float vol)
        {
            if (Time.time < _nextHit) return;                                       // девять ящиков разом — не пулемёт
            var c = Pick(SetOf(item)); if (!c) return;
            _nextHit = Time.time + 0.07f; Hits++;
            var s = _one[_k++ % _one.Length]; s.transform.position = at; s.pitch = UnityEngine.Random.Range(0.92f, 1.08f); s.PlayOneShot(c, item == "silk" ? vol * 0.4f : vol);
        }

        void Fade(AudioSource s, float to)
        {
            if (!s.clip) return;
            s.volume = Mathf.MoveTowards(s.volume, to, Time.deltaTime * 0.4f);
            if (s.volume > 0.002f) { if (!s.isPlaying) s.Play(); } else if (s.isPlaying && to <= 0f) s.Pause();
        }

        void Update()
        {
            if (!_player) return;
            var p = _player.position; float m = _minutes?.Invoke() ?? 600f;
            float inside = Mathf.Clamp01(1f - (Vector2.Distance(new Vector2(p.x, p.z), new Vector2(Dome.x, Dome.z)) - DomeRadius) / 14f);
            float crowd = BazaarClock.CrowdFactor(m) * (BazaarClock.RowsOpen(m) ? 1f : 0.3f);
            float calm = RespectZone.Contains(p) ? 0.15f : 1f, up = p.y > -3f ? 1f : 0f;          // в метро базара не слышно
            bool birds = m > 5 * 60 && m < 19 * 60 && Posht.Graphics.Seasons.Now != Posht.Graphics.Season.Winter && !(_rain?.Invoke() ?? false);
            Fade(_street, 0.34f * crowd * (1f - 0.8f * inside) * calm * up);
            Fade(_hall, 0.46f * crowd * inside * calm * up);
            Fade(_birds, birds ? (m < 10 * 60 ? 0.30f : 0.12f) * (1f - inside) * up : 0f);

            if (!_cart || !_wheels.clip) return;
            float v = Mathf.Abs(_cart.ForwardSpeed); _wheels.transform.position = _cart.transform.position;
            float want = _cart.isActiveAndEnabled && _cart.GroundedWheels > 0 && v > 0.12f ? Mathf.Clamp01(v / 2.6f) * 0.7f : 0f;
            _wheels.pitch = 0.82f + 0.13f * Mathf.Min(v, 3.5f);
            _wheels.volume = Mathf.MoveTowards(_wheels.volume, want, Time.deltaTime * 2.5f);
            if (_wheels.volume > 0.002f) { if (!_wheels.isPlaying) _wheels.Play(); } else if (_wheels.isPlaying) _wheels.Pause();
        }
    }
}
