using System.Collections.Generic;
using Posht.Audio;
using Posht.Gameplay.World;
using Posht.Graphics;
using UnityEngine;

namespace Posht.App
{
    /// <summary>
    /// Что под ногами и как оно звучит: плитка с орнаментом, плиты, асфальт, грунт, газон, доски мостика, ковёр тапчана. Основа — план земли
    /// <see cref="ChorsuGroundPlan"/> (тот же, по которому земля нарисована), поверх — предметы сцены по именам, сверху — снег, листва и лужи.
    /// Шаги приходят от <see cref="SeasonWorld"/>: она видит, как встала стопа каждого человека рядом.
    /// </summary>
    public sealed partial class Soundscape
    {
        public enum Floor : byte { None, Tile, Stone, Asphalt, Dirt, Gravel, Grass, Wood, Metal, Carpet }
        struct Pad { public float X0, X1, Z0, Z1, Y, Area; public Floor F; }

        const float Cell = 0.5f, Bin = 8f; const int N = 640;
        readonly byte[] _plan = new byte[N * N]; readonly List<Pad> _pads = new(); readonly Dictionary<int, List<int>> _bins = new();
        float _walked, _sinceStep, _run, _nextBreath, _fall; bool _air; int _foot; Rigidbody _body;

        /// <summary>Сколько шагов героя прозвучало и сколько из них подставлено по пройденному пути, а не по стопе (проверка).</summary>
        public int Steps1 { get; private set; }
        public int Guessed { get; private set; }
        public int Pads => _pads.Count;

        // Имя предмета → пол. Берётся самый маленький предмет под ногой: ковёр на тапчане важнее тапчана.
        static readonly (string head, Floor f)[] Things =
        {
            ("Lawn", Floor.Grass), ("GrassPatch", Floor.Grass), ("Road_North", Floor.Asphalt), ("Road_East", Floor.Asphalt), ("Road_Corner", Floor.Asphalt), ("Sidewalk_North", Floor.Stone), ("Sidewalk_East", Floor.Stone),
            ("ParkYards", Floor.Tile), ("ParkWalk", Floor.Stone), ("ParkRoad", Floor.Asphalt), ("ParkFar", Floor.Asphalt), ("SM_Park_Bridge", Floor.Wood), ("SM_Yard_Bridge", Floor.Wood), ("SM_Park_Rotunda", Floor.Tile),
            ("SM_Tapchan", Floor.Carpet), ("SM_Dastarkhan", Floor.Carpet), ("SM_Flea_Carpet", Floor.Carpet), ("SM_Wholesale_DockRamp", Floor.Metal), ("SM_Wholesale_Dock", Floor.Wood), ("SM_Bakery", Floor.Stone), ("SM_Craft_", Floor.Wood),
        };

        void BuildGround()
        {
            _body = _player ? _player.GetComponent<Rigidbody>() : null;
            foreach (var r in FindObjectsByType<MeshRenderer>(FindObjectsInactive.Include))
            {
                var t = r.transform; string n = t.name; if (n.EndsWith("LOD1") || n.EndsWith("LOD2") || n.EndsWith("LOD3")) continue;
                foreach (var (head, f) in Things)
                {
                    if (!n.StartsWith(head)) continue;
                    var b = r.bounds; var p = new Pad { X0 = b.min.x, X1 = b.max.x, Z0 = b.min.z, Z1 = b.max.z, Y = f is Floor.Wood or Floor.Carpet ? b.center.y : b.min.y, Area = b.size.x * b.size.z, F = f };
                    int id = _pads.Count; _pads.Add(p); if (p.Area > 6000f) { Put(0x7fffffff, id); break; }
                    for (int x = Mathf.FloorToInt(p.X0 / Bin); x <= Mathf.FloorToInt(p.X1 / Bin); x++) for (int z = Mathf.FloorToInt(p.Z0 / Bin); z <= Mathf.FloorToInt(p.Z1 / Bin); z++) Put(Key(x, z), id);
                    break;
                }
            }
            void Put(int key, int id) { if (!_bins.TryGetValue(key, out var l)) _bins[key] = l = new List<int>(); l.Add(id); }
        }
        static int Key(int x, int z) => (x + 512) * 4096 + z + 2048;

        /// <summary>Пол в точке (без снега и луж).</summary>
        public Floor FloorAt(Vector3 p)
        {
            if (p.y < -2.4f) return p.y < Tunnel ? Floor.Metal : Floor.Tile;                                    // станции и подвал выложены плиткой, вагон — железный
            float r2 = p.x * p.x + p.z * p.z; if (r2 < HallR * HallR && p.y > -0.4f) return Mathf.Abs(p.x) < 8f && Mathf.Abs(p.z) < 8f ? Floor.Stone : Floor.Tile;
            Floor best = Floor.None; float area = float.MaxValue;
            void Look(int key) { if (!_bins.TryGetValue(key, out var l)) return; foreach (int i in l) { var q = _pads[i]; if (q.Area < area && p.x > q.X0 && p.x < q.X1 && p.z > q.Z0 && p.z < q.Z1 && Mathf.Abs(p.y - q.Y) < 0.75f) { area = q.Area; best = q.F; } } }
            Look(Key(Mathf.FloorToInt(p.x / Bin), Mathf.FloorToInt(p.z / Bin))); if (best == Floor.None) Look(0x7fffffff);
            if (best != Floor.None) return best;
            int ix = Mathf.FloorToInt((p.x + N * Cell * 0.5f) / Cell), iz = Mathf.FloorToInt((p.z + N * Cell * 0.5f) / Cell); if (ix < 0 || iz < 0 || ix >= N || iz >= N) return Floor.Stone;
            ref byte c = ref _plan[iz * N + ix]; if (c == 0) c = (byte)Plan(p.x, p.z); return (Floor)c;
        }

        static Floor Plan(float x, float z) => ChorsuGroundPlan.Girih(x, z) > 0f ? Floor.Tile : ChorsuGroundPlan.Paving(x, z) > 0f ? Floor.Stone : ChorsuGroundPlan.Lawn(x, z) > 0f ? Floor.Grass : Floor.Dirt;

        /// <summary>Под открытым небом: здесь лежат снег и листва.</summary>
        public bool Open(Vector3 p)
        {
            if (p.y < -0.6f || p.x * p.x + p.z * p.z < HallR * HallR) return false;
            var r = _atm ? _atm.Roofs : null; return r == null || !r.Ready || r.Height(p.x, p.z) < p.y + 0.9f;
        }

        /// <summary>Чем отзывается дорога под копытом и колесом: tile, stone, dirt или snow.</summary>
        public string Road(Vector3 p) => Seasons.State.Snow > 0.25f && Open(p) ? "snow" : FloorAt(p) switch { Floor.Tile => "tile", Floor.Stone or Floor.Asphalt or Floor.Wood or Floor.Metal => "stone", _ => "dirt" };

        static readonly string[] Soles = { "step_stone", "step_tile", "step_stone", "step_stone", "step_dirt", "step_gravel", "step_grass", "step_wood", "step_metal", "step_carpet" };

        /// <summary>Встала стопа. water — в лужу.</summary>
        public void Step(Transform who, Vector3 at, bool player, bool water)
        {
            float v, pitch;
            if (player)
            {
                _walked = _sinceStep = 0f; if (_riding != null && _riding()) return;
                float s = Mathf.InverseLerp(0.8f, 4.2f, _motor.HorizontalSpeed); v = Mathf.Lerp(0.5f, 1f, s); pitch = Mathf.Lerp(0.97f, 1.05f, s); Steps1++;
                if ((++_foot & 1) == 0) Sound.Play("cloth", at + Vector3.up, 0.25f + 0.75f * s);
            }
            else
            {
                if ((at - Sound.EarPos).sqrMagnitude > 17f * 17f) return;
                (v, pitch) = PeopleSound.Shoe(who);
            }
            if (water) { Sound.Play("step_water", at, v, pitch); v *= 0.3f; }
            var f = FloorAt(at); bool open = Open(at); var y = Seasons.State;
            if (open && y.Snow > 0.12f) { float deep = Mathf.Clamp01(y.Snow * 1.6f); Sound.Play(y.Melt > 0.4f ? "step_slush" : "step_snow", at, v * (0.55f + 0.45f * deep), pitch); v *= 1f - 0.9f * deep; }
            else if (open && !water)
            {
                if (y.Litter > 0.15f && _atm.Roofs is { } r && r.Trees(at.x, at.z) > 0.12f) { Sound.Play("step_leaves", at, v * y.Litter, pitch); v *= 0.7f; }
                float wet = _atm.Weather.Wet; if (wet > 0.3f && f is not Floor.Grass) Sound.Play("step_water", at, v * 0.2f * wet, pitch * 1.12f);
            }
            if (v < 0.05f) return; if (f == Floor.Dirt && UnityEngine.Random.value < 0.4f) Sound.Play("step_gravel", at, v * UnityEngine.Random.Range(0.25f, 0.5f), pitch);      // в утоптанной земле попадается щебень
            if (f == Floor.Stone && at.y > -0.4f)                                                                   // в рядах плиты засыпаны пылью и соломой — под подошвой скрипит
            {
                float dust = ChorsuGroundPlan.Wear(at.x, at.z); if (dust > 0.35f) { Sound.Play("step_dirt", at, v * 0.55f * dust, pitch); v *= 1f - 0.35f * dust; }
            }
            Sound.Play(Soles[(int)f], at, v, pitch);
        }

        /// <summary>Шаги героя, которых не увидела анимация, прыжок с бордюра и дыхание бегущего.</summary>
        void Steps(float dt)
        {
            if (!_motor || !_player || dt <= 0f) return;
            bool riding = _riding != null && _riding() || !_motor.isActiveAndEnabled; float s = riding ? 0f : _motor.HorizontalSpeed;
            if (!riding && _motor.IsGrounded && s > 0.5f)
            {
                _walked += s * dt; _sinceStep += dt;
                if (_walked > Mathf.Lerp(1.05f, 1.95f, Mathf.InverseLerp(1.2f, 4.2f, s)) && _sinceStep > 0.22f) { Guessed++; Step(_player, _player.position, true, false); }
            }
            if (riding) { _air = false; _fall = 0f; }
            else if (!_motor.IsGrounded) { _air = true; if (_body) _fall = Mathf.Min(_fall, _body.linearVelocity.y); }
            else if (_air) { _air = false; if (_fall < -2.4f) Sound.Play("land", _player.position, Mathf.InverseLerp(-1.8f, -6.5f, _fall)); _fall = 0f; }
            _run = s > 3.2f ? Mathf.Min(24f, _run + dt) : Mathf.Max(0f, _run - dt * 1.6f);
            if (_run > 7f && Time.time > _nextBreath)
            {
                float k = Mathf.InverseLerp(6f, 18f, _run); _nextBreath = Time.time + Mathf.Lerp(1.7f, 1.05f, k); Sound.From(_player, "breath_run", 0.3f + 0.7f * k, 1f, 1.55f);
            }
        }
    }
}
