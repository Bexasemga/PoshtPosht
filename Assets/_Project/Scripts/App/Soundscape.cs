using System;
using System.Collections.Generic;
using Posht.Audio;
using Posht.Gameplay.Economy;
using Posht.Gameplay.NPC;
using Posht.Gameplay.Player;
using Posht.Gameplay.World;
using Posht.Graphics;
using UnityEngine;

namespace Posht.App
{
    /// <summary>
    /// Звуковой мир базара (2026-12-29): какие бывают помещения, где между ними двери и как каждое звучит; общий гул вокруг — толпа, зал, город, ветер,
    /// сверчки — по часу, погоде и числу людей рядом; гомон в тех местах, где люди действительно стоят. Из чего пол и как по нему ступают — в .Ground.
    /// Отдельные места озвучивает <see cref="PlaceSounds"/>, людей — <see cref="PeopleSound"/>, тачку — <see cref="CartSound"/>.
    /// </summary>
    public sealed partial class Soundscape : MonoBehaviour
    {
        /// <summary>Помещения: звук ходит между ними через двери или глухо сквозь стену.</summary>
        public const int Outside = 0, Hall = 1, Metro = 2, Cellar = 3, Van = 4, Wagon = 5;
        const float HallR = ChorsuGroundPlan.Dome, Tunnel = -60f, Full = 28f;

        struct Due { public float T, Vol, Pitch; public string Cue; public Vector3 At; public Transform Follow; }
        sealed class Talk { public Vector3 At; public bool In; public SoundLoop Loop; public float Goal; }

        Camera _cam; Atmosphere _atm; Transform _player, _van; PlayerMotor _motor; Func<float> _minutes; Func<bool> _riding;
        SoundLoop _street, _quiet, _dome, _city, _wind, _crickets;
        readonly List<Talk> _talks = new(); static readonly List<Due> Queue = new();
        float _slow, _count, _calm = 1f, _cover, _nextGust; int _wagonDoor = -1;

        public static Soundscape Current { get; private set; }
        /// <summary>Сколько людей рядом с ухом, 0…1.</summary>
        public float Crowd { get; private set; }
        /// <summary>То же без потолка: сумма людей, каждый с весом по близости.</summary>
        public float People { get; private set; }
        public float Minutes => _minutes != null ? _minutes() : 600f;
        public float Rain => _atm ? _atm.Weather.Rain : 0f;
        public float Wet => _atm ? _atm.Weather.Wet : 0f;
        public float Gust => _atm ? Mathf.Clamp01(Mathf.Max(_atm.Weather.Gust, 0.6f * _atm.Weather.WindGain)) : 0f;
        /// <summary>Насколько базар торгует: 0 ночью, 1 в полдень.</summary>
        public float Trade { get; private set; } = 1f;
        public bool Night { get { float m = Minutes; return m > 20.25f * 60f || m < 5f * 60f; } }
        public static bool Warm => Seasons.State.Weights.y + 0.6f * Seasons.State.Weights.x + 0.35f * Seasons.State.Weights.z > 0.45f && Seasons.State.Snow < 0.05f;

        public static Soundscape Install(Camera cam, Atmosphere atm, Transform player, PlayerMotor motor, Transform van, Func<float> minutes, Func<bool> riding)
        {
            if (!cam || !Sound.On) return null;
            var s = new GameObject("[Soundscape]").AddComponent<Soundscape>(); Current = s;
            s._cam = cam; s._atm = atm; s._player = player; s._motor = motor; s._van = van; s._minutes = minutes; s._riding = riding;
            s.BuildSpaces(); s.BuildGround(); s.BuildTalks();
            s._street = Sound.Bed("bed_street"); s._quiet = Sound.Bed("bed_quiet"); s._dome = Sound.Bed("bed_dome"); s._city = Sound.Bed("bed_city"); s._wind = Sound.Bed("bed_wind"); s._crickets = Sound.Bed("bed_crickets");
            return s;
        }

        void OnDestroy() { if (Current == this) { Current = null; SoundSpace.Reset(); } Queue.Clear(); }

        // ------------------------------------------------------------------ помещения
        void BuildSpaces()
        {
            SoundSpace.Of = SpaceOf; SoundSpace.RoomAt = RoomOf; SoundSpace.Through = Wall; var d = SoundSpace.Doors; d.Clear();
            foreach (var at in new[] { new Vector3(0f, 2.4f, HallR), new Vector3(HallR, 2.4f, 0f), new Vector3(0f, 2.4f, -HallR), new Vector3(-HallR, 2.4f, 0f) }) d.Add(new SoundSpace.Door { A = Outside, B = Hall, At = at, Loss = 0.72f });
            foreach (float z in new[] { -10.4f, 10.4f }) d.Add(new SoundSpace.Door { A = Hall, B = Cellar, At = new Vector3(0f, -0.7f, z), Loss = 0.6f });
            if (MetroStation.Current)
            {
                foreach (var stop in MetroStation.Current.Stops) d.Add(new SoundSpace.Door { A = Outside, B = Metro, At = stop.Root.TransformPoint(0f, -1.9f, 0.4f), Loss = 0.6f });
                if (MetroStation.Current.Train) { _wagonDoor = d.Count; d.Add(new SoundSpace.Door { A = Metro, B = Wagon, At = Vector3.down * 999f, Loss = 0.2f }); }
            }
        }

        int SpaceOf(Vector3 p)
        {
            var m = MetroStation.Current;
            if (m && p.y < 2f)
            {
                if (m.TrainHere) { var q = m.Train.InverseTransformPoint(p); if (Mathf.Abs(q.x) < 1.4f && q.y > 0.7f && q.y < 3.6f && Mathf.Abs(q.z) < 17.2f) return Wagon; }
                if (p.y < Tunnel) return Metro;
                foreach (var s in m.Stops)
                {
                    var q = s.Root.InverseTransformPoint(p);
                    if (q.y < 0.6f && Mathf.Abs(q.x) < 9f && q.z > -28f && q.z < 86f && (q.y < -2.5f || q.z > -4f && q.z < 49f && q.y < -0.4f)) return Metro;
                }
            }
            float r2 = p.x * p.x + p.z * p.z;
            if (r2 < HallR * HallR && p.y < 40f) return p.y > -0.4f ? Hall : Cellar;
            if (InVan(p)) return Van;
            return Outside;
        }

        bool InVan(Vector3 p)
        {
            if (!_van || (p - _van.position).sqrMagnitude > 9f) return false;
            var q = _van.InverseTransformPoint(p); return Mathf.Abs(q.x) < 0.95f && Mathf.Abs(q.z) < 2.2f && q.y > 0.4f && q.y < 2.3f;
        }

        static (float gain, float cut) Wall(int a, int b)
        {
            int lo = Mathf.Min(a, b), hi = Mathf.Max(a, b);
            return (lo, hi) switch
            {
                (Outside, Van) => (0.38f, 1900f),                      // стёкла подняты: мир рядом, но глуше
                (Metro, Wagon) => (0.24f, 900f), (Outside, Wagon) => (0.24f, 900f),
                (Outside, Hall) => (0.03f, 340f), (Hall, Cellar) => (0.07f, 480f), _ => (0.02f, 300f),
            };
        }

        /// <summary>Как звучит место: под куполом — четыре секунды отзвука, под навесом — короткий близкий, на снегу — почти ничего.</summary>
        Room RoomOf(Vector3 p, int space)
        {
            switch (space)
            {
                case Hall: return new Vector2(p.x, p.z).magnitude > 30.5f && p.y < 4.4f ? new Room(0.20f, 0.55f, 0.30f, 3.4f, 2500f) : new Room(0.10f, 0.8f, 0.38f, 3.8f, 2500f);
                case Metro:
                    if (p.y < Tunnel) return new Room(0.30f, 0.6f, 0.28f, 2.2f, 1900f);
                    return p.y > -4.6f ? new Room(0.32f, 0.9f, 0.14f, 1.8f, 3000f) : new Room(0.16f, 0.7f, 0.36f, 3.2f, 2900f);
                case Cellar: return new Room(0.30f, 0.9f, 0.05f, 1.2f, 2400f);
                case Van: return new Room(0.22f, 0.12f, 0f, 0.3f, 3600f);
                case Wagon: return new Room(0.26f, 0.22f, 0.02f, 0.6f, 3400f);
            }
            var open = SoundSpace.Street;
            if (p.x > -51f && p.x < -31f && p.z > 103f && p.z < 112f) open = new Room(0.20f, 0.7f, 0.07f, 1.2f, 3000f);          // двор махалли: глухие стены вокруг
            var room = Room.Lerp(open, new Room(0.20f, 0.32f, 0.05f, 1.0f, 3000f), _cover);
            float snow = Mathf.Clamp01(Seasons.State.Snow * 1.4f - 0.2f); if (snow <= 0f) return room;                                    // свежий снег съедает отзвук
            room.Near *= 1f - 0.6f * snow; room.Hall *= 1f - 0.65f * snow; return room;
        }

        /// <summary>Доля неба над головой, закрытая навесом.</summary>
        float CoverAt(Vector3 p)
        {
            var r = _atm ? _atm.Roofs : null; if (r == null || !r.Ready) return 0f; float s = 0f;
            for (int i = 0; i < 5; i++)
            {
                float a = i * 1.57f, k = i == 0 ? 0f : 1.4f, x = p.x + Mathf.Cos(a) * k, z = p.z + Mathf.Sin(a) * k, h = r.Height(x, z);
                if (h > p.y + 0.4f && h < p.y + 7f && r.Trees(x, z) < 0.12f) s += 0.2f;
            }
            return s;
        }

        // ------------------------------------------------------------------ гомон там, где стоят люди
        void BuildTalks()
        {
            void Add(float x, float z, float y = 1.5f, bool hall = false) => _talks.Add(new Talk { At = new Vector3(x, y, z), In = hall });
            foreach (var b in ChorsuGroundPlan.Blocks) for (float x = b.xMin + 8f; x < b.xMax; x += 15f) for (float z = b.yMin + 8f; z < b.yMax; z += 14f) Add(x, z);
            foreach (var (x, z) in new (float, float)[]
            {
                (0, 45), (0, -45), (45, 0), (-45, 0), (10, 62), (0, 80), (-24, 72), (-34, 70), (-34, 84), (-34, 95), (25, 96), (62, -32), (85, -31), (97, -31), (92, -13), (92, 0), (-64, 54), (-78, 37), (-86, 58), (-82, 80),
                (-90, -110), (-74, -110), (0, -74), (0, 57), (0, -1172), (-26, -1244), (8, -1236), (26, -1228), (-40, -1190), (0, -1194),
            }) Add(x, z);
            for (int i = 0; i < 8; i++) { float a = i * 0.7854f + 0.39f; Add(Mathf.Sin(a) * 23f, Mathf.Cos(a) * 23f, 1.6f, true); }
            for (int i = 0; i < 4; i++) { float a = i * 1.5708f + 0.2f; Add(Mathf.Sin(a) * 12f, Mathf.Cos(a) * 12f, 1.6f, true); Add(Mathf.Sin(a + 0.5f) * 33f, Mathf.Cos(a + 0.5f) * 33f, 6f, true); }
        }

        /// <summary>Гомон у точки — по людям вокруг неё. Дальше 60 м от уха точку не считаем.</summary>
        void CountPeople()
        {
            Vector3 ear = Sound.EarPos; float n = 0f; var all = FaceAnimator.All;
            foreach (var t in _talks) t.Goal = (t.At - ear).sqrMagnitude < 60f * 60f ? 0f : -1f;
            foreach (var f in all)
            {
                if (!f || !f.isActiveAndEnabled) continue;
                var p = f.transform.position; float d = (p - ear).magnitude; if (d < 24f) n += 1f - d / 24f; if (d > 75f) continue;
                foreach (var t in _talks) { if (t.Goal < 0f) continue; float dx = p.x - t.At.x, dz = p.z - t.At.z, r2 = dx * dx + dz * dz; if (r2 < 81f && Mathf.Abs(p.y - t.At.y) < 3f) t.Goal += 1f - Mathf.Sqrt(r2) / 9f; }
            }
            People = n; _count = Mathf.Clamp01(n / Full);
            foreach (var t in _talks)
            {
                float want = t.Goal <= 0.8f ? 0f : Mathf.Clamp01(t.Goal / 5f);
                if (want <= 0f) { if (t.Loop != null) { t.Loop.Stop(1.5f); t.Loop = null; } continue; }
                t.Loop ??= Sound.Loop(t.In ? "walla_hall" : "walla", null, t.At, 0f, 0.96f + 0.08f * Mathf.Repeat(t.At.x * 0.37f + t.At.z * 0.21f, 1f)); t.Loop.Fade = 1.5f; t.Loop.Volume = want;
            }
        }

        // ------------------------------------------------------------------ каждый кадр
        void Update()
        {
            float dt = Time.deltaTime, now = Time.time;
            for (int i = Queue.Count - 1; i >= 0; i--) { var q = Queue[i]; if (now < q.T) continue; Queue.RemoveAt(i); Sound.Play(q.Cue, q.At, q.Vol, q.Pitch, q.Follow); }
            if (!_cam) return;
            Steps(dt); Eaves(now, Sound.EarPos);
            if (_wagonDoor >= 0 && MetroStation.Current is { } m)
            {
                var d = SoundSpace.Doors[_wagonDoor]; d.At = m.TrainHere ? m.DoorAt(Sound.EarPos) : Vector3.down * 999f; d.Loss = Mathf.Lerp(0.2f, 0.85f, m.DoorsOpen); SoundSpace.Doors[_wagonDoor] = d;
            }
            if (now >= _slow) { _slow = now + 0.6f; CountPeople(); }
            Vector3 ear = Sound.EarPos; float ease = 1f - Mathf.Exp(-dt * 1.4f), mm = Minutes; Crowd = Mathf.Lerp(Crowd, _count, ease);
            _cover = Mathf.Lerp(_cover, Sound.EarSpace == Outside ? CoverAt(ear) : 0f, 1f - Mathf.Exp(-dt * 5f)); _calm = Mathf.Lerp(_calm, RespectZone.Contains(ear) ? 0.12f : 1f, ease);
            Trade = Mathf.Lerp(Trade, BazaarClock.CrowdFactor(mm) * (BazaarClock.RowsOpen(mm) ? 1f : 0.3f), ease);
            bool park = ear.z < -900f; float up = ear.y > -3f ? 1f : 0f, r = new Vector2(ear.x, ear.z).magnitude, inside = up * Mathf.Clamp01((40f - r) / 8f), open = Mathf.Sqrt(1f - inside) * up, van = Sound.EarSpace == Van ? 0.42f : 1f;
            float road = park ? 0.3f : Mathf.Clamp01((Mathf.Max(ear.x, ear.z) - 60f) / 65f), rain = Mathf.Clamp01(Rain), wind = _atm ? Mathf.Clamp01(0.45f * _atm.Weather.Gust + 0.3f * _atm.Weather.WindGain) : 0.1f;
            float busy = Trade * (0.3f + 0.7f * Crowd) * (park ? 0.7f : 1f);
            _street.Volume = open * van * _calm * busy * (1f - 0.35f * rain); _dome.Volume = Mathf.Sqrt(inside) * Trade * (0.6f + 0.4f * Crowd);                  // зал гудит весь, даже когда рядом никого: на галерее слышно, что внизу
            _quiet.Volume = open * van * (1f - 0.75f * Mathf.Min(1f, busy * 1.5f)); _city.Volume = open * van * (0.4f + 1.3f * road) * (Night ? 0.6f : 1f);
            _wind.Volume = open * van * wind * (1f - 0.6f * rain) * (1f - 0.4f * _cover) * 0.8f; float green = park ? 1f : Mathf.Clamp01(1f + ChorsuGroundPlan.Lawn(ear.x, ear.z) / 14f);
            _crickets.Volume = open * van * (Night && Warm ? 1f : 0f) * (1f - rain) * (0.35f + 0.65f * green);
            _street.Cutoff = _quiet.Cutoff = _city.Cutoff = _wind.Cutoff = Sound.EarSpace == Van ? 1100f : 22000f;
            if (now >= _nextGust) { _nextGust = now + UnityEngine.Random.Range(3f, 9f); if (open > 0.5f && wind > 0.28f) { var q = UnityEngine.Random.insideUnitCircle.normalized * UnityEngine.Random.Range(6f, 13f); Sound.Play("gust", ear + new Vector3(q.x, 2.5f, q.y), wind, UnityEngine.Random.Range(0.85f, 1.1f)); } }
            // разговор важнее фона: пока открыта карточка, базар и музыка отступают
            bool card = OrderUi.AnyOffer; Sound.Duck("карточка", Bus.Ambience, card ? -4f : 0f); Sound.Duck("карточка", Bus.Music, card ? -6f : 0f); Sound.Duck("карточка", Bus.Fx, card ? -3f : 0f);
        }

        /// <summary>Сыграть чуть позже: звон груза после удара, второй крик, отбой крышки.</summary>
        public static void Later(float delay, string cue, Vector3 at, float vol = 1f, float pitch = 1f, Transform follow = null)
        {
            if (Current && Queue.Count < 64) Queue.Add(new Due { T = Time.time + delay, Cue = cue, At = at, Vol = vol, Pitch = pitch, Follow = follow });
        }
    }
}
