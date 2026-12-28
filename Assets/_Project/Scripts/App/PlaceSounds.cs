using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Posht.Gameplay.Economy;
using Posht.Gameplay.NPC;
using Posht.Gameplay.World;
using Posht.Graphics;
using UnityEngine;

namespace Posht.App
{
    /// <summary>
    /// У каждого места свой голос (2026-12-24): выкрики продавцов по товару, нож у мясников и поваров, шипение шашлыка, гул тандыров, шумовка в казане,
    /// голуби под куполом, чай в чайхане, вода, утром воробьи, летним вечером сверчки. Звуки считает <see cref="BazaarVoices"/> в фоновом потоке.
    /// Точек сотни, а источников двадцать: петли получают ближайшие, разовые звуки — случайная точка рядом, когда подошёл её срок.
    /// У мечети и медресе (<see cref="RespectZone"/>) — ни выкриков, ни стука.
    /// </summary>
    public sealed class PlaceSounds : MonoBehaviour
    {
        enum When { Always, Trade, Morning, SummerEvening, SummerDay }

        sealed class Kind
        {
            public string Name; public float Vol, Range, Gap; public int Burst = 1; public float Beat; public bool Loop; public When Time = When.Trade; public float Spread = 0.05f;
            public string[] Clips;
        }

        // Gap — средняя пауза одной точки, с; Burst/Beat — серия ударов
        static readonly Dictionary<string, Kind> Kinds = new()
        {
            ["knife"] = new() { Vol = 0.34f, Range = 15f, Gap = 7f, Burst = 11, Beat = 0.15f, Clips = new[] { "knife" } },
            ["cleaver"] = new() { Vol = 0.5f, Range = 22f, Gap = 8f, Burst = 4, Beat = 0.62f, Clips = new[] { "cleaver" } },
            ["sizzle"] = new() { Vol = 0.42f, Range = 14f, Loop = true, Clips = new[] { "sizzle" } },
            ["fire"] = new() { Vol = 0.45f, Range = 13f, Loop = true, Clips = new[] { "fire" } },
            ["ladle"] = new() { Vol = 0.34f, Range = 16f, Gap = 6f, Burst = 3, Beat = 0.75f, Clips = new[] { "ladle" } },
            ["tea"] = new() { Vol = 0.35f, Range = 9f, Gap = 11f, Clips = new[] { "tea" } },
            ["coo"] = new() { Vol = 0.30f, Range = 46f, Gap = 6f, Burst = 2, Beat = 1.5f, Time = When.Always, Clips = new[] { "coo0", "coo1", "coo2" } },
            ["dove"] = new() { Vol = 0.34f, Range = 34f, Gap = 16f, Time = When.Morning, Clips = new[] { "dove0", "dove1", "dove2" } },
            ["wings"] = new() { Vol = 0.4f, Range = 40f, Gap = 34f, Time = When.Always, Clips = new[] { "wings" } },
            ["sparrows"] = new() { Vol = 0.24f, Range = 26f, Loop = true, Time = When.Morning, Clips = new[] { "sparrows" } },
            ["crickets"] = new() { Vol = 0.16f, Range = 24f, Loop = true, Time = When.SummerEvening, Clips = new[] { "crickets" } },
            ["cicadas"] = new() { Vol = 0.2f, Range = 30f, Loop = true, Time = When.SummerDay, Clips = new[] { "cicadas" } },
            ["water"] = new() { Vol = 0.42f, Range = 17f, Loop = true, Time = When.Always, Clips = new[] { "water" } },
        };

        /// <summary>Выкрики по товару: запись звуков для <see cref="BazaarVoices.Call"/>. m/f — мужской и женский голос.</summary>
        static readonly (string goods, string say)[] Calls =
        {
            ("Bread", "isi^q no::n _no::n"), ("Bread", "no^:n ke^li:N"), ("Fruit", "O^lma: anO^:r"), ("Fruit", "uzu^:m Siri^:n uzu:m"), ("Melon", "qO^vu::n asalde^:k"), ("Vegetable", "pOmi^dO:r ya^:Ni"),
            ("Spice", "zirO^:: murC _zirO:"), ("DriedFruit", "mayi^:z tursa^:k"), ("Textile", "a^dra::s atla^:s"), ("Honey", "asa^::l tOza asa:l"), ("Meat", "go^:St ya^:Ni go:St"), ("Dairy", "qati^::q _qaymO:q"),
            ("Kebab", "SaSli^::k ke^li:N"), ("Samsa", "somsa^:: isi^q sOmsa:"), ("Plov", "o^S tayyO^::r"), ("Tea", "ko^k CO::y"), ("Flowers", "gu^l OliN gu:l"),
            ("", "ke^li:N ke^li_:N"), ("", "arzO^::n arzO:n"), ("", "ma^rhama::t"),
        };
        static readonly (string part, string goods)[] Goods =
        {
            ("Non", "Bread"), ("Bread", "Bread"), ("Melon", "Melon"), ("Fruit", "Fruit"), ("Vegetable", "Vegetable"), ("Tubs", "Vegetable"), ("Spice", "Spice"), ("Dried", "DriedFruit"), ("Textile", "Textile"), ("Fabric", "Textile"),
            ("Adras", "Textile"), ("Suzani", "Textile"), ("Honey", "Honey"), ("Meat", "Meat"), ("Butcher", "Meat"), ("Sausage", "Meat"), ("Dairy", "Dairy"), ("Cheese", "Dairy"), ("Churns", "Dairy"), ("Kebab", "Kebab"),
            ("Shashlik", "Kebab"), ("Samsa", "Samsa"), ("Somsa", "Samsa"), ("Plov", "Plov"), ("Tea", "Tea"), ("Chaikhana", "Tea"), ("Flowers", "Flowers"),
        };

        sealed class Spot { public Vector3 At; public Kind K; public string Call; public bool Woman; public float Next; public AudioSource Loop; public int Slot; public bool Quiet; }
        sealed class Burst { public Spot S; public string Clip; public int Left; public float Next, Pitch; }

        readonly List<Spot> _spots = new();
        readonly List<Burst> _bursts = new();
        readonly Dictionary<string, AudioClip> _clips = new();
        readonly List<Spot> _near = new();
        AudioSource[] _one, _loops; float[] _goal;
        Camera _cam; Func<float> _minutes; Func<bool> _summer, _rain; System.Random _rng = new(24);
        Task<Dictionary<string, float[]>> _work;
        float _next, _nextCall;
        static readonly Kind Voice = new() { Name = "call", Vol = 0.62f, Range = 30f, Gap = 20f, Spread = 0.07f };

        public static PlaceSounds Current { get; private set; }
        public int Spots => _spots.Count;
        public int Played { get; private set; }
        public int CallsMade { get; private set; }
        public int LoopsOn { get; private set; }

        public static PlaceSounds Install(Camera cam, Func<float> minutes, Func<bool> summer, Func<bool> rain)
        {
            var p = new GameObject("[PlaceSounds]").AddComponent<PlaceSounds>();
            p._cam = cam; p._minutes = minutes; p._summer = summer; p._rain = rain;
            Current = p;
            return p;
        }

        void OnDestroy() { if (Current == this) Current = null; }

        /// <summary>Готовый звук по имени (null, пока считается).</summary>
        public AudioClip Clip(string name) => _clips.TryGetValue(name, out var c) ? c : null;

        /// <summary>Разовый звук в точке — для других систем (метла, ящик, полог).</summary>
        public void Play(string name, Vector3 at, float vol = 0.5f, float pitch = 1f, float range = 16f)
        {
            var c = Clip(name); if (!c) return;
            Shoot(c, at, vol, pitch, range);
        }

        void Start()
        {
            foreach (var (n, k) in Kinds) k.Name = n;
            AudioSource[] Pool(int n, bool loop)
            {
                var a = new AudioSource[n];
                for (int i = 0; i < n; i++)
                {
                    var s = a[i] = new GameObject(loop ? "Loop" : "One").AddComponent<AudioSource>();
                    s.transform.SetParent(transform, false); s.loop = loop; s.playOnAwake = false; s.spatialBlend = 1f; s.dopplerLevel = 0f; s.spread = 40f;
                    s.rolloffMode = AudioRolloffMode.Linear; s.minDistance = 1.5f; s.volume = loop ? 0f : 1f;
                }
                return a;
            }
            _one = Pool(14, false); _loops = Pool(6, true); _goal = new float[_loops.Length];
            foreach (var n in new[] { "dove0", "dove1", "dove2" }) { var c = Resources.Load<AudioClip>("Audio/" + n); if (c) _clips[n] = c; }   // живая горлица
            Collect();
            _work = Task.Run(Make);
        }

        static Dictionary<string, float[]> Make()
        {
            var d = new Dictionary<string, float[]>
            {
                ["knife"] = BazaarVoices.Knife(), ["cleaver"] = BazaarVoices.Cleaver(), ["sizzle"] = BazaarVoices.Sizzle(), ["fire"] = BazaarVoices.Fire(), ["ladle"] = BazaarVoices.Ladle(), ["tea"] = BazaarVoices.Tea(),
                ["coo0"] = BazaarVoices.Coo(0), ["coo1"] = BazaarVoices.Coo(1), ["coo2"] = BazaarVoices.Coo(2), ["wings"] = BazaarVoices.Wings(), ["sparrows"] = BazaarVoices.Sparrows(), ["crickets"] = BazaarVoices.Crickets(),
                ["water"] = BazaarVoices.Water(), ["broom"] = BazaarVoices.Broom(), ["crate"] = BazaarVoices.Crate(), ["tarp"] = BazaarVoices.Tarp(),
                ["crunch0"] = BazaarVoices.Crunch(0, false), ["crunch1"] = BazaarVoices.Crunch(1, false), ["slush0"] = BazaarVoices.Crunch(2, true), ["slush1"] = BazaarVoices.Crunch(3, true),
                ["rustle0"] = BazaarVoices.Rustle(0), ["rustle1"] = BazaarVoices.Rustle(1), ["drip"] = BazaarVoices.Drip(), ["splash0"] = BazaarVoices.Splash(0), ["splash1"] = BazaarVoices.Splash(1), ["cicadas"] = BazaarVoices.Cicadas(), ["boom"] = BazaarVoices.Boom(),
            };
            for (int i = 0; i < Calls.Length; i++)
            {
                d["m" + i] = BazaarVoices.Call(Calls[i].say, 150f + 13f * (i % 5), 0.97f + 0.02f * (i % 3), 0.25f + 0.12f * (i % 4), i);
                d["f" + i] = BazaarVoices.Call(Calls[i].say, 245f + 17f * (i % 4), 1.15f + 0.02f * (i % 3), 0.08f + 0.06f * (i % 3), i + 50);
            }
            return d;
        }

        // ------------------------------------------------------------------ точки

        void Put(string kind, Vector3 at) => _spots.Add(new Spot { At = at, K = Kinds[kind], Next = Time.time + 2f + (float)_rng.NextDouble() * Kinds[kind].Gap, Quiet = RespectZone.Contains(at) });

        void Seller(string model, Vector3 at)
        {
            string goods = "";
            foreach (var (part, g) in Goods) if (model.Contains(part)) { goods = g; break; }
            _spots.Add(new Spot { At = at + Vector3.up * 1.5f, K = Voice, Call = goods, Woman = ((Mathf.RoundToInt(at.x * 3f) + Mathf.RoundToInt(at.z * 5f)) & 3) == 0, Next = Time.time + 3f + (float)_rng.NextDouble() * Voice.Gap, Quiet = RespectZone.Contains(at) });
        }

        void Collect()
        {
            foreach (var prefix in new[] { "SM_HallCounter_", "SM_GalleryCounter_", "SM_Stall_" })
            {
                int i = 0;
                foreach (var c in HallLamps.Counters(prefix))
                {
                    var at = c.TransformPoint(0f, 1f, 0f); string n = c.name;
                    if (n.Contains("Butcher") || n.Contains("Meat")) Put("cleaver", at);
                    else if (n.Contains("Kebab") || n.Contains("Shashlik")) { Put("sizzle", at); Put("knife", at); }
                    else if (n.Contains("Poultry") || n.Contains("Fish") || n.Contains("Sausage")) Put("knife", at);
                    else if (n.Contains("Plov")) Put("ladle", at);
                    else if (n.Contains("Samsa")) Put("fire", at);
                    else if (n.Contains("Chaikhana")) Put("tea", at);
                    if (i++ % 3 == 0) Seller(n, at);                               // кричит каждый третий: остальные торгуются
                }
            }
            for (int i = 0; i < 9; i++)                                            // голуби: карнизы под куполом и галерея
            {
                float a = i * 0.698f + 0.3f, r = i % 2 == 0 ? 30f : 20f;
                var at = new Vector3(Mathf.Sin(a) * r, i % 2 == 0 ? 8.5f : 13f, Mathf.Cos(a) * r);
                Put("coo", at); if (i % 3 == 0) Put("wings", at);
            }
            foreach (var root in new[] { "[Places]", "[Park]", "Chorsu_Greybox" })
            {
                var g = GameObject.Find(root); if (!g) continue;
                int tree = 0;
                foreach (var t in g.GetComponentsInChildren<Transform>(true))
                {
                    var n = t.name; if (!n.StartsWith("SM_") || n.EndsWith("LOD0") || n.EndsWith("LOD1") || n.EndsWith("LOD2")) continue;
                    var at = t.position + Vector3.up;
                    if (n.StartsWith("SM_Food_Shashlik") || n.StartsWith("SM_Cafe_Shashlik")) { Put("sizzle", at); Put("knife", at); Seller("Shashlik", at); }
                    else if (n.StartsWith("SM_Food_Plov") || n.StartsWith("SM_Kazan_Plov")) { Put("ladle", at); Put("fire", at); }
                    else if (n.StartsWith("SM_Food_Lagmon")) { Put("knife", at); Put("ladle", at); }
                    else if (n.StartsWith("SM_Bakery_Oven") || n.StartsWith("SM_Food_Somsa") || n.StartsWith("SM_Yard_Tandir")) Put("fire", at);
                    else if (n.StartsWith("SM_Cafe_Chaikhana") || n.StartsWith("SM_Tapchan")) Put("tea", at);
                    else if (n.StartsWith("SM_Bakery")) Seller("Bread", at + t.forward * 2f);
                    else if (n.StartsWith("SM_Fountain")) Put("water", at);
                    else if ((n.StartsWith("SM_Flora_Chinar") || n.StartsWith("SM_Flora_Mulberry") || n.StartsWith("SM_Flora_Willow") || n.StartsWith("SM_Flora_Apricot")) && tree++ % 2 == 0)
                    {
                        Put(tree % 4 == 1 ? "sparrows" : "crickets", at + Vector3.up * (tree % 4 == 1 ? 4f : 0f));
                        Put("cicadas", at + Vector3.up * 5f);
                        if (tree % 6 == 1 && Clip("dove0")) Put("dove", at + Vector3.up * 5f);
                    }
                }
            }
            Debug.Log($"[PlaceSounds] точек {_spots.Count}");
        }

        // ------------------------------------------------------------------ работа

        bool Open(Spot s, float m) => s.K.Time switch
        {
            When.Always => true,
            When.SummerDay => m > 10 * 60 && m < 19 * 60 && (_summer?.Invoke() ?? false) && !(_rain?.Invoke() ?? false),
            When.Morning => m > 5 * 60 && m < 11 * 60 && !(_rain?.Invoke() ?? false),
            When.SummerEvening => (m > 20 * 60 + 15 || m < 4 * 60) && (_summer?.Invoke() ?? true),
            _ => BazaarClock.RowsOpen(m) || (s.K != Voice && m < 21 * 60 && m > 6 * 60),
        };

        void Update()
        {
            if (_work != null)
            {
                if (!_work.IsCompleted) return;
                if (_work.IsFaulted) { Debug.LogException(_work.Exception); enabled = false; return; }
                foreach (var (n, d) in _work.Result) { var c = AudioClip.Create("place_" + n, d.Length, 1, BazaarVoices.Rate, false); c.SetData(d, 0); _clips[n] = c; }
                _work = null;
            }
            float now = Time.time;
            for (int i = _bursts.Count - 1; i >= 0; i--)
            {
                var b = _bursts[i]; if (now < b.Next) continue;
                Shoot(_clips[b.Clip], b.S.At, b.S.K.Vol * (0.75f + 0.25f * (float)_rng.NextDouble()), b.Pitch * (1f + b.S.K.Spread * ((float)_rng.NextDouble() - 0.5f)), b.S.K.Range);
                b.Next = now + b.S.K.Beat * (0.9f + 0.2f * (float)_rng.NextDouble());
                if (--b.Left <= 0) _bursts.RemoveAt(i);
            }
            for (int i = 0; i < _loops.Length; i++)
            {
                var l = _loops[i]; if (!l.isPlaying) continue;
                l.volume = Mathf.MoveTowards(l.volume, _goal[i], Time.deltaTime * 0.5f);
                if (l.volume <= 0.001f && _goal[i] <= 0f) l.Stop();                    // затихла — свободна для другой точки
            }
            if (now < _next || !_cam) return;
            _next = now + 0.2f;
            Tick(now);
        }

        void Tick(float now)
        {
            var ear = _cam.transform.position; float m = _minutes();
            _near.Clear();
            foreach (var s in _spots)
            {
                float d2 = (s.At - ear).sqrMagnitude;
                bool on = !s.Quiet && d2 < s.K.Range * s.K.Range && Open(s, m);
                if (s.K.Loop) { if (on) _near.Add(s); else if (s.Loop) { Free(s); } continue; }
                if (now < s.Next) continue;
                s.Next = now + s.K.Gap * (0.5f + (float)_rng.NextDouble());
                if (!on) continue;
                if (s.K == Voice) { if (now >= _nextCall) Shout(s, now); continue; }
                if (_bursts.Count > 5) continue;
                _bursts.Add(new Burst { S = s, Clip = s.K.Clips[_rng.Next(s.K.Clips.Length)], Left = Mathf.Max(1, s.K.Burst - _rng.Next(Mathf.Max(1, s.K.Burst / 2))), Next = now, Pitch = 0.94f + 0.12f * (float)_rng.NextDouble() });
            }
            // петли — ближайшим; одинаковых рядом не больше двух
            _near.Sort((a, b) => ((a.At - ear).sqrMagnitude * (a.Loop ? 0.7f : 1f)).CompareTo((b.At - ear).sqrMagnitude * (b.Loop ? 0.7f : 1f)));
            LoopsOn = 0;
            for (int i = 0; i < _near.Count; i++)
            {
                var s = _near[i]; int same = 0;
                for (int k = 0; k < i; k++) if (_near[k].K == s.K && _near[k].Loop) same++;
                if (same >= 2 || LoopsOn >= _loops.Length) { if (s.Loop) { Free(s); } continue; }
                if (!s.Loop)
                {
                    for (int l = 0; l < _loops.Length; l++) if (!_loops[l].isPlaying) { s.Loop = _loops[l]; s.Slot = l; break; }
                    if (!s.Loop) continue;
                    s.Loop.clip = _clips[s.K.Clips[0]]; s.Loop.transform.position = s.At; s.Loop.maxDistance = s.K.Range; s.Loop.volume = 0.002f; s.Loop.pitch = 0.95f + 0.1f * (float)_rng.NextDouble();
                    s.Loop.time = (float)_rng.NextDouble() * s.Loop.clip.length * 0.9f; s.Loop.Play();
                }
                _goal[s.Slot] = s.K.Vol;
                LoopsOn++;
            }
        }

        void Free(Spot s) { _goal[s.Slot] = 0f; s.Loop = null; }

        void Shout(Spot s, float now)
        {
            int pick = -1, n = 0;
            for (int i = 0; i < Calls.Length; i++) if (Calls[i].goods == s.Call || (Calls[i].goods == "" && _rng.NextDouble() < 0.5)) if (_rng.Next(++n) == 0) pick = i;
            if (pick < 0) return;
            Shoot(_clips[(s.Woman ? "f" : "m") + pick], s.At, s.K.Vol, 0.95f + 0.1f * (float)_rng.NextDouble(), s.K.Range);
            CallsMade++;
            _nextCall = now + 1.6f + 3.2f * (float)_rng.NextDouble();                // не хором
        }

        void Shoot(AudioClip c, Vector3 at, float vol, float pitch, float range)
        {
            foreach (var a in _one)
            {
                if (a.isPlaying) continue;
                a.transform.position = at; a.clip = c; a.volume = vol; a.pitch = pitch; a.maxDistance = range; a.Play();
                Played++;
                return;
            }
        }
    }
}
