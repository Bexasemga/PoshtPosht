using System.Collections.Generic;
using Posht.Core.Events;
using Posht.Gameplay.NPC;
using Posht.Gameplay.World;
using Posht.UI;
using UnityEngine;

namespace Posht.App
{
    /// <summary>
    /// Жизнь зала Чорсу (21.12): звуки у мясных и шашлычных столов, зазывалы по типу стола и три мини-события —
    /// воришка, потерявшийся турист, привоз товара. Ссылки на людей и точки проставляет генератор (<c>Setup</c>).
    /// События идут только пока игрок в зале и вне <see cref="RespectZone"/>; результат — через <see cref="EventBus"/>.
    /// </summary>
    public sealed class HallLife : MonoBehaviour
    {
        public const float HallRadius = 34f;

        /// <summary>Характер продавца по типу стола: реплики и «уступчивость» (доля скидки, на которую он готов) — задел под торг M5.</summary>
        public readonly struct Persona
        {
            public readonly string Uz, Ru; public readonly float Discount;
            public Persona(string uz, string ru, float discount) { Uz = uz; Ru = ru; Discount = discount; }
        }

        static readonly Dictionary<string, Persona[]> Personas = new()
        {
            { "Meat", new[] { new Persona("Yangi qo'y go'shti!", "Свежая баранина!", 0.05f), new Persona("Ko'p gapirma, ol!", "Не болтай, бери!", 0.03f) } },
            { "Butcher", new[] { new Persona("Suyagi yo'q, toza go'sht!", "Без костей, чистое мясо!", 0.05f) } },
            { "Sausage", new[] { new Persona("Kazi, qarta, kolbasa!", "Казы, карта, колбаса!", 0.08f) } },
            { "Poultry", new[] { new Persona("Tovuq, jo'ja, bedana!", "Курица, цыплята, перепёлки!", 0.1f) } },
            { "Fish", new[] { new Persona("Baliq! Tirik baliq!", "Рыба! Живая рыба!", 0.07f) } },
            { "Kebab", new[] { new Persona("Issiq kabob, aka!", "Горячий кебаб, ака!", 0.04f) } },
            { "MilkFridge", new[] { new Persona("Qatiq, suzma, qaymoq!", "Катык, сузьма, сливки!", 0.12f), new Persona("Sovuq, yangi!", "Холодное, свежее!", 0.1f) } },
            { "DairyChest", new[] { new Persona("Muzqaymoq, muzqaymoq!", "Мороженое, мороженое!", 0.12f) } },
            { "Churns", new[] { new Persona("Sut! Yangi sog'ilgan!", "Молоко! Только что надоено!", 0.1f) } },
            { "Cheese", new[] { new Persona("Pishloq, tatib ko'ring!", "Сыр, попробуйте!", 0.15f) } },
            { "Eggs", new[] { new Persona("Uy tuxumi, toza!", "Домашние яйца, чистые!", 0.1f) } },
            { "Honey", new[] { new Persona("Tog' asali, shifo!", "Горный мёд — лекарство!", 0.18f) } },
            { "NonRack", new[] { new Persona("Issiq non, tandirdan!", "Горячая лепёшка из тандыра!", 0.06f) } },
            { "Freezer", new[] { new Persona("Muzlatilgan, arzon!", "Замороженное, дёшево!", 0.1f) } },
            { "Island", new[] { new Persona("Hammasi bor, keling!", "Всё есть, подходите!", 0.1f) } },
            { "Tubs", new[] { new Persona("Tuzlama, achchiq!", "Соленья, острые!", 0.09f) } },
        };

        public static bool TryPersona(string kind, out Persona[] list) => Personas.TryGetValue(kind, out list);

        [SerializeField] PorterWalker[] shoppers, porters;
        [SerializeField] Transform[] chopSpots, sizzleSpots, lostSpots;
        [SerializeField] Transform[] sellerTransforms;
        [SerializeField] string[] sellerKinds;
        [SerializeField] GameObject lostPerson;

        EventBus _bus;
        Transform _player;
        WorldSpeech _speech;
        readonly System.Random _rng = new(2112);
        AudioSource[] _pool;
        int _poolIdx;
        float _nextChop, _nextShout, _nextEvent;
        int _eventIdx;
        enum Phase { Idle, Thief, Lost, Delivery }
        Phase _phase;
        float _phaseEnd;
        PorterWalker _thief;
        AudioClip _chop, _sizzle;

        public void Setup(PorterWalker[] shop, PorterWalker[] port, Transform[] chops, Transform[] sizzles, Transform[] lost, GameObject lostGo,
                          Transform[] sellers, string[] kinds)
        {
            shoppers = shop; porters = port; chopSpots = chops; sizzleSpots = sizzles; lostSpots = lost; lostPerson = lostGo;
            sellerTransforms = sellers; sellerKinds = kinds;
        }

        public static HallLife Install(EventBus events, MobileHud hud, Camera cam, Transform player)
        {
            var h = FindFirstObjectByType<HallLife>(FindObjectsInactive.Include);   // корень композиции: генератор положил его в сцену
            if (!h || !hud || !cam) return null;
            h._bus = events; h._player = player;
            h._speech = WorldSpeech.Create(hud, cam);
            h.MakeAudio();
            h._nextEvent = Time.time + 35f;
            h._nextShout = Time.time + 6f;
            if (h.lostPerson) h.lostPerson.SetActive(false);
            return h;
        }

        bool InHall
        {
            get
            {
                if (!_player) return false;
                var p = _player.position;
                return new Vector2(p.x, p.z).magnitude < HallRadius && p.y < 3f && !RespectZone.Contains(p);
            }
        }

        void Update()
        {
            if (!_player) return;
            bool hall = InHall;
            if (hall) { Sounds(); Shouts(); }
            if (_phase == Phase.Idle)
            {
                if (hall && Time.time >= _nextEvent) StartEvent();
            }
            else TickEvent(hall);
        }

        // ---------------------------------------------------------------- звуки и зазывалы
        void Sounds()
        {
            if (Time.time < _nextChop || chopSpots == null || chopSpots.Length == 0) return;
            _nextChop = Time.time + 0.55f + (float)_rng.NextDouble() * 1.5f;
            var t = chopSpots[_rng.Next(chopSpots.Length)];
            if (!t || (t.position - _player.position).sqrMagnitude > 26f * 26f) return;
            Play(_chop, t.position, 0.9f, 0.85f + (float)_rng.NextDouble() * 0.3f);
            if (_rng.NextDouble() < 0.4) StartCoroutine(Double(t.position));
        }

        System.Collections.IEnumerator Double(Vector3 p)
        {
            yield return new WaitForSeconds(0.17f);
            Play(_chop, p, 0.7f, 1.05f);
        }

        void Shouts()
        {
            if (Time.time < _nextShout || sellerTransforms == null || _speech == null) return;
            _nextShout = Time.time + 3.5f + (float)_rng.NextDouble() * 4f;
            int best = -1; float bd = 15f * 15f;
            for (int i = 0; i < sellerTransforms.Length; i++)
            {
                var s = sellerTransforms[i];
                if (!s || !s.gameObject.activeInHierarchy || _speech.IsSaying(s)) continue;
                float d = (s.position - _player.position).sqrMagnitude;
                if (d < bd && d > 5f && _rng.NextDouble() < 0.5) { bd = d; best = i; }
            }
            if (best < 0 || !Personas.TryGetValue(sellerKinds[best], out var lines)) return;
            var l = lines[_rng.Next(lines.Length)];
            _speech.Say(sellerTransforms[best], l.Uz, l.Ru, 3f);
        }

        // ---------------------------------------------------------------- события
        void StartEvent()
        {
            _eventIdx++;
            switch ((_eventIdx - 1) % 3)
            {
                case 0: StartThief(); break;
                case 1: StartLost(); break;
                default: StartDelivery(); break;
            }
            if (_phase == Phase.Idle) _nextEvent = Time.time + 20f;     // не получилось — повторить скоро
        }

        void StartThief()
        {
            _thief = null; float bd = 26f * 26f;
            if (shoppers == null) return;
            foreach (var s in shoppers)
            {
                if (!s || !s.gameObject.activeInHierarchy) continue;
                float d = (s.transform.position - _player.position).sqrMagnitude;
                if (d < bd && d > 25f && !RespectZone.Contains(s.transform.position)) { bd = d; _thief = s; }
            }
            if (!_thief) return;
            _thief.SpeedScale = 2.6f;
            _phase = Phase.Thief; _phaseEnd = Time.time + 14f;
            _bus?.Publish(new HallEventStarted(HallEventKind.Thief, _thief.transform.position));
            _bus?.Publish(new HintMessage("Вор! Схватил сумку — догони его в зале!"));
            Play(Posht.Riding.ProcAudio.Horn, _thief.transform.position, 0.5f, 1.6f);
        }

        void StartLost()
        {
            if (!lostPerson || lostSpots == null) return;
            Transform spot = null; float bd = float.MaxValue;
            foreach (var s in lostSpots)
            {
                if (!s || RespectZone.Contains(s.position)) continue;
                float d = (s.position - _player.position).sqrMagnitude;
                if (d > 100f && d < bd) { bd = d; spot = s; }       // ближайшая, но не под боком (≥ 10 м)
            }
            if (!spot) return;
            lostPerson.transform.position = spot.position;
            lostPerson.transform.rotation = spot.rotation;
            lostPerson.SetActive(true);
            _phase = Phase.Lost; _phaseEnd = Time.time + 75f;
            _bus?.Publish(new HallEventStarted(HallEventKind.LostTourist, spot.position));
            _bus?.Publish(new HintMessage("Растерянный турист ищет выход — подойди к нему"));
        }

        void StartDelivery()
        {
            if (porters == null || porters.Length == 0) return;
            foreach (var p in porters) if (p) p.SpeedScale = 1.9f;
            _phase = Phase.Delivery; _phaseEnd = Time.time + 14f;
            var pos = porters[0] ? porters[0].transform.position : _player.position;
            _bus?.Publish(new HallEventStarted(HallEventKind.Delivery, pos));
            _bus?.Publish(new HintMessage("Привоз товара: грузчики спешат — уступи дорогу или крикни «Пошт!»"));
            Play(Posht.Riding.ProcAudio.Ding, pos, 0.8f, 0.8f);
        }

        void TickEvent(bool hall)
        {
            switch (_phase)
            {
                case Phase.Thief:
                    if (_thief && hall && (_thief.transform.position - _player.position).sqrMagnitude < 1.8f * 1.8f)
                    { EndThief(true); return; }
                    if (Time.time >= _phaseEnd || !hall) EndThief(false);
                    break;
                case Phase.Lost:
                    if (lostPerson && hall && (lostPerson.transform.position - _player.position).sqrMagnitude < 2.2f * 2.2f)
                    {
                        _bus?.Publish(new HintMessage("Показал туристу выход — он благодарит: «Rahmat!»"));
                        Play(Posht.Riding.ProcAudio.Ding, lostPerson.transform.position, 0.8f, 1.2f);
                        EndLost(true);
                    }
                    else if (Time.time >= _phaseEnd) EndLost(false);
                    break;
                case Phase.Delivery:
                    if (Time.time >= _phaseEnd)
                    {
                        foreach (var p in porters) if (p) p.SpeedScale = 1f;
                        Finish(HallEventKind.Delivery, true);
                    }
                    break;
            }
        }

        void EndThief(bool caught)
        {
            if (_thief) _thief.SpeedScale = 1f;
            _bus?.Publish(new HintMessage(caught ? "Поймал вора! Сумка вернулась к хозяйке" : "Вор скрылся в толпе…"));
            if (caught) Play(Posht.Riding.ProcAudio.Ding, _player.position, 0.7f, 1.4f);
            Finish(HallEventKind.Thief, caught);
        }

        void EndLost(bool ok)
        {
            if (lostPerson) lostPerson.SetActive(false);
            Finish(HallEventKind.LostTourist, ok);
        }

        void Finish(HallEventKind kind, bool ok)
        {
            _phase = Phase.Idle;
            _nextEvent = Time.time + 70f + (float)_rng.NextDouble() * 60f;
            _bus?.Publish(new HallEventEnded(kind, ok));
        }

        // ---------------------------------------------------------------- звук
        void MakeAudio()
        {
            _chop = MakeChop();
            _sizzle = MakeSizzle();
            _pool = new AudioSource[6];
            for (int i = 0; i < _pool.Length; i++)
            {
                var go = new GameObject("HallSfx_" + i);
                go.transform.SetParent(transform, false);
                _pool[i] = go.AddComponent<AudioSource>();
                _pool[i].spatialBlend = 1f; _pool[i].rolloffMode = AudioRolloffMode.Linear;
                _pool[i].minDistance = 2f; _pool[i].maxDistance = 22f;
            }
            if (sizzleSpots != null)                                    // шипение шашлыка — на постоянных источниках у столов
                foreach (var t in sizzleSpots)
                {
                    if (!t) continue;
                    var src = t.gameObject.AddComponent<AudioSource>();
                    src.clip = _sizzle; src.loop = true; src.spatialBlend = 1f; src.volume = 0.35f;
                    src.rolloffMode = AudioRolloffMode.Linear; src.minDistance = 1.5f; src.maxDistance = 12f;
                    src.time = (float)_rng.NextDouble() * _sizzle.length;
                    src.Play();
                }
        }

        void Play(AudioClip c, Vector3 at, float vol, float pitch)
        {
            if (!c || _pool == null) return;
            var s = _pool[_poolIdx++ % _pool.Length];
            s.transform.position = at;
            s.pitch = pitch;
            s.PlayOneShot(c, vol);
        }

        const int Rate = 24000;

        static AudioClip MakeChop()
        {
            int n = (int)(0.16f * Rate);
            var d = new float[n];
            var r = new System.Random(5);
            float lp = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate;
                lp += (((float)r.NextDouble() * 2f - 1f) - lp) * 0.5f;
                float knock = Mathf.Sin(2f * Mathf.PI * (150f - t * 300f) * t) * Mathf.Exp(-t * 45f);   // удар по колоде
                float edge = lp * Mathf.Exp(-t * 120f);                                                // лезвие
                d[i] = (knock * 0.8f + edge * 0.6f) * 0.9f;
            }
            var c = AudioClip.Create("hall_chop", n, 1, Rate, false);
            c.SetData(d, 0);
            return c;
        }

        static AudioClip MakeSizzle()
        {
            int n = Rate * 2;
            var d = new float[n];
            var r = new System.Random(6);
            float lp = 0f;
            for (int i = 0; i < n; i++)
            {
                float x = (float)r.NextDouble() * 2f - 1f;
                lp += (x - lp) * 0.15f;
                float crackle = r.NextDouble() < 0.0015 ? 1.5f : 0f;
                d[i] = (x - lp) * 0.18f + crackle * ((float)r.NextDouble() - 0.5f);
            }
            int fade = Rate / 10;                                       // бесшовная петля
            for (int i = 0; i < fade; i++) { float a = i / (float)fade; d[i] = d[i] * a + d[n - fade + i] * (1f - a); }
            System.Array.Resize(ref d, n - fade);
            var c = AudioClip.Create("hall_sizzle", d.Length, 1, Rate, false);
            c.SetData(d, 0);
            return c;
        }
    }
}
