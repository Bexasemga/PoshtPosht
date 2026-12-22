using System.Collections;
using System.Collections.Generic;
using Posht.Core;
using Posht.Core.Events;
using Posht.Gameplay.World;
using Posht.Riding;
using UnityEngine;

namespace Posht.App
{
    /// <summary>
    /// Ночь Ф9, п.4: хэтч «Шаҳар» и седан «Ипак» ездят по улицам вокруг базара — препятствия для тачки, ишака и микровэна.
    /// Полосы не заданы руками: при старте прямые линии по X и Z (шаг 3 м) режутся на отрезки, где кузов нигде
    /// не задевает декор/дома/транспорт и под колёсами асфальт (как <see cref="ChorsuRiding.FindFreeSpot"/>); берутся
    /// две самых длинных полосы (≥ 40 м, не ближе 6 м друг к другу), по каждой машины едут в одну сторону, в конце
    /// «сворачивают в проулок» (пропадают) и через несколько секунд появляются в начале, если там свободно.
    /// Машины кинематические, перед людьми, тачкой, транспортом и друг другом тормозят до остановки;
    /// стоят дольше 1.5 с из-за игрока — сигналят (вне <see cref="RespectZone"/>). Ставится из ChorsuSceneInstaller.
    /// (Первая версия — замкнутое кольцо по краю карты — на этой сцене кольца не нашла: края заняты декором.)
    /// </summary>
    public sealed class StreetTraffic : MonoBehaviour
    {
        public sealed class Lane
        {
            public Vector3 Start, Dir;
            public float Length;
            public Vector3 At(float s) => Start + Dir * s;
        }

        public readonly List<Lane> Lanes = new();
        public readonly List<TrafficCar> Cars = new();
        public string RouteInfo { get; private set; } = "нет";
        /// <summary>Сколько раз машины сигналили (для smoke).</summary>
        public int Honks { get; private set; }
        /// <summary>Полосы найдены и машины расставлены.</summary>
        public bool Ready { get; private set; }

        /// <summary>Сколько машин заказано установщиком (0 — поток отключён намеренно).</summary>
        public int Configured => _spawn?.Count ?? 0;

        EventBus _events;
        List<(GameObject model, TextAsset rig)> _spawn;
        Material _glass;

        public static StreetTraffic Install(EventBus events, int hatches = 2, int sedans = 2)
        {
            var assets = RideAssets.Load();
            if (!assets || (!assets.HatchModel && !assets.SedanModel)) { Debug.LogWarning("[StreetTraffic] нет моделей машин в RideAssets"); return null; }
            var t = new GameObject("[StreetTraffic]").AddComponent<StreetTraffic>();
            t._events = events;
            t._spawn = new List<(GameObject, TextAsset)>();
            for (int i = 0; i < Mathf.Max(hatches, sedans); i++)
            {
                if (i < hatches && assets.HatchModel) t._spawn.Add((assets.HatchModel, assets.HatchRig));
                if (i < sedans && assets.SedanModel) t._spawn.Add((assets.SedanModel, assets.SedanRig));
            }
            t._glass = assets.CarGlass;
            return t;
        }

        /// <summary>Через кадр (микровэн уже встал на своё место в ChorsuRiding.Start) ищем полосы и расставляем машины.</summary>
        IEnumerator Start()
        {
            yield return null;
            yield return new WaitForFixedUpdate();
            float t0 = Time.realtimeSinceStartup;
            FindLanes();
            if (Lanes.Count == 0) { RouteInfo = "свободных полос ≥ 40 м не нашли — машин нет"; Debug.LogWarning("[StreetTraffic] " + RouteInfo); yield break; }
            for (int i = 0; i < _spawn.Count; i++)
            {
                var lane = Lanes[i % Lanes.Count];
                int onLane = i / Lanes.Count, perLane = (_spawn.Count + Lanes.Count - 1) / Lanes.Count;
                float s = lane.Length * (onLane + 0.3f) / (perLane + 0.3f) * 0.85f;
                var car = TrafficCar.Create(this, lane, _spawn[i].model, _spawn[i].rig, _glass, s, i);
                car.transform.SetParent(transform, true);
                Cars.Add(car);
            }
            RouteInfo = string.Join("; ", Lanes.ConvertAll(l => $"полоса {l.Length:0} м от ({l.Start.x:0}, {l.Start.z:0}) на {Compass(l.Dir)}"));
            Ready = true;
            Debug.Log($"[StreetTraffic] {RouteInfo}; машин {Cars.Count}; поиск {(Time.realtimeSinceStartup - t0) * 1000f:0} мс");
        }

        static string Compass(Vector3 d) => Mathf.Abs(d.x) > Mathf.Abs(d.z) ? (d.x > 0 ? "восток" : "запад") : (d.z > 0 ? "север" : "юг");

        // ------------------------------------------------------------ полосы

        const float Half = 147f, LineStep = 3f, SampleStep = 2f, MinLane = 40f;

        void FindLanes()
        {
            var runs = new List<(float len, int axis, float c, float a, float b)>();
            var rotX = Quaternion.LookRotation(Vector3.right);
            var rotZ = Quaternion.identity;
            for (int axis = 0; axis < 2; axis++)
            for (float c = -Half + 6f; c <= Half - 6f; c += LineStep)
            {
                float runStart = float.NaN;
                for (float u = -Half; u <= Half + 0.01f; u += SampleStep)
                {
                    var p = axis == 0 ? new Vector3(u, 0f, c) : new Vector3(c, 0f, u);
                    bool ok = Clear(p, axis == 0 ? rotX : rotZ);
                    if (ok && float.IsNaN(runStart)) runStart = u;
                    if ((!ok || u + SampleStep > Half + 0.01f) && !float.IsNaN(runStart))
                    {
                        float runEnd = ok ? u : u - SampleStep;
                        // запас на полкорпуса с каждой стороны
                        float a = runStart + 2.5f, b = runEnd - 2.5f;
                        if (b - a >= MinLane) runs.Add((b - a, axis, c, a, b));
                        runStart = float.NaN;
                    }
                }
            }
            runs.Sort((x, y) => y.len.CompareTo(x.len));
            foreach (var r in runs)
            {
                bool near = false;
                foreach (var l in Lanes)
                {
                    bool sameAxis = (r.axis == 0) == (Mathf.Abs(l.Dir.x) > 0.5f);
                    float lc = r.axis == 0 ? l.Start.z : l.Start.x;
                    if (sameAxis && Mathf.Abs(lc - r.c) < 6f) near = true;
                }
                if (near) continue;
                // вторая полоса — встречная: едет в обратную сторону
                bool reverse = Lanes.Count % 2 == 1;
                Vector3 pa = r.axis == 0 ? new Vector3(r.a, 0f, r.c) : new Vector3(r.c, 0f, r.a);
                Vector3 pb = r.axis == 0 ? new Vector3(r.b, 0f, r.c) : new Vector3(r.c, 0f, r.b);
                if (reverse) (pa, pb) = (pb, pa);
                Lanes.Add(new Lane { Start = pa, Dir = (pb - pa).normalized, Length = Vector3.Distance(pa, pb) });
                if (Lanes.Count == 2) break;
            }
        }

        /// <summary>Кузов (с запасом) стоит в точке: ни с чем не пересекается, под ним асфальт (не тротуар +0.15).</summary>
        static bool Clear(Vector3 p, Quaternion rot)
        {
            if (!Physics.Raycast(p + Vector3.up * 6f, Vector3.down, out var h, 8f, ChorsuRiding.ObstacleMask, QueryTriggerInteraction.Ignore)) return false;
            if (h.point.y > 0.08f || h.point.y < -0.1f || h.normal.y < 0.98f) return false;
            // + слой Cart: на полосе не должно стоять ни микровэна, ни ишака, ни тачки — иначе поток встанет за ними
            return !Physics.CheckBox(new Vector3(p.x, h.point.y + 1.0f, p.z), new Vector3(1.2f, 0.75f, 1.3f), rot,
                ChorsuRiding.ObstacleMask | (1 << ProjectLayers.Cart), QueryTriggerInteraction.Ignore);
        }

        internal void Honk(TrafficCar car)
        {
            if (RespectZone.Contains(car.transform.position)) return;
            car.PlayHorn();
            Honks++;
            _events?.Publish(new PoshtShouted(car.transform.position, car.transform.forward, 8f));
        }
    }

    /// <summary>Машина потока: едет по кольцу <see cref="StreetTraffic"/>, тормозит перед препятствием по BoxCast вперёд.</summary>
    public sealed class TrafficCar : MonoBehaviour
    {
        public const float Cruise = 7f;      // ~25 км/ч: базарная улица
        const float Accel = 2.5f, Brake = 6f, Gap = 1.6f;
        static readonly int StopMask = (1 << ProjectLayers.Player) | (1 << ProjectLayers.Cart) | (1 << ProjectLayers.Cargo) | (1 << ProjectLayers.NPC);

        StreetTraffic _owner;
        StreetTraffic.Lane _lane;
        Transform _visual;
        Collider _box;
        float _hiddenUntil = -1f;
        int _index;
        Rigidbody _rb;
        CarRig _rig;
        Transform[] _wheels = System.Array.Empty<Transform>();
        AudioSource _horn, _engine;
        float _s, _blockedByPlayer, _hornCooldown, _halfLen;

        public float Speed { get; private set; }
        public float S => _s;
        public StreetTraffic.Lane Lane => _lane;
        /// <summary>Всего проехано, м (для smoke).</summary>
        public float Odometer { get; private set; }
        /// <summary>Сейчас «в проулке» (доехал до конца полосы, ждёт появления в начале).</summary>
        public bool Hidden => _hiddenUntil >= 0f;
        /// <summary>Сколько раз останавливалась перед препятствием (для smoke).</summary>
        public int Stops { get; private set; }
        public float LastGap { get; private set; } = float.MaxValue;
        public string Title => _rig != null ? _rig.title : name;

        public static TrafficCar Create(StreetTraffic owner, StreetTraffic.Lane lane, GameObject model, TextAsset rigJson, Material glass, float s, int index)
        {
            var rig = CarRig.Parse(rigJson);
            var root = new GameObject($"Traffic_{rig.name}_{index}") { layer = ProjectLayers.Cart };
            var visual = Instantiate(model, root.transform).transform;
            visual.name = "Visual";
            visual.localPosition = Vector3.zero; visual.localRotation = Quaternion.identity;
            foreach (var c in visual.GetComponentsInChildren<Collider>()) Destroy(c);
            if (glass)
                foreach (var r in visual.GetComponentsInChildren<Renderer>(true))
                    if (r.name.StartsWith("glass")) r.sharedMaterials = System.Array.ConvertAll(r.sharedMaterials, _ => glass);
            var box = root.AddComponent<BoxCollider>();
            box.center = new Vector3(0f, rig.height * 0.5f + 0.05f, 0f);
            box.size = new Vector3(rig.width, rig.height - 0.1f, rig.length);
            var rb = root.AddComponent<Rigidbody>();
            rb.isKinematic = true;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            var car = root.AddComponent<TrafficCar>();
            car._owner = owner; car._lane = lane; car._visual = visual; car._box = box; car._rb = rb; car._rig = rig; car._s = s; car._halfLen = rig.length * 0.5f; car._index = index;
            var wheels = new List<Transform>();
            foreach (var t in visual.GetComponentsInChildren<Transform>(true)) if (t.name.StartsWith("wheel_")) wheels.Add(t);
            car._wheels = wheels.ToArray();
            car._engine = car.Src(ProcAudio.Engine, true, 0.12f);
            car._horn = car.Src(ProcAudio.Horn, false, 0.7f);
            root.transform.SetPositionAndRotation(car.Ground(lane.At(s)), Quaternion.LookRotation(lane.Dir));
            car.Speed = Cruise * 0.5f;
            return car;
        }

        AudioSource Src(AudioClip clip, bool loop, float vol)
        {
            var a = gameObject.AddComponent<AudioSource>();
            a.clip = clip; a.loop = loop; a.volume = vol; a.spatialBlend = 1f; a.minDistance = 4f; a.maxDistance = 45f;
            a.rolloffMode = AudioRolloffMode.Linear; a.dopplerLevel = 0f;
            if (loop && clip) a.Play();
            return a;
        }

        internal void PlayHorn() { if (_horn && _horn.clip) _horn.PlayOneShot(_horn.clip); }

        void FixedUpdate()
        {
            if (_owner == null || _lane == null) return;
            float dt = Time.fixedDeltaTime;
            if (Hidden)
            {
                // появиться в начале полосы, когда там никого нет (8 м от начала)
                if (Time.time < _hiddenUntil) return;
                var a = Ground(_lane.At(0f));
                if (Physics.CheckBox(a + Vector3.up * 0.9f + _lane.Dir * 2f, new Vector3(1.3f, 0.8f, 4.5f), Quaternion.LookRotation(_lane.Dir), StopMask,
                        QueryTriggerInteraction.Ignore)) { _hiddenUntil = Time.time + 1f; return; }
                _s = 0f; Speed = Cruise * 0.6f; _hiddenUntil = -1f;
                _rb.position = a; transform.SetPositionAndRotation(a, Quaternion.LookRotation(_lane.Dir));
                _visual.gameObject.SetActive(true); _box.enabled = true;
                if (_engine) _engine.mute = false;
                return;
            }
            var fwd = transform.forward;
            // смотрим вперёд на тормозной путь + запас; коробка шириной с машину, от переднего бампера
            float look = Speed * Speed / (2f * Brake) + Gap + 4f;
            var from = transform.position + Vector3.up * 0.9f + fwd * (_halfLen + 0.3f);
            float free = look;
            bool player = false;
            if (Physics.BoxCast(from, new Vector3(_rig.width * 0.5f, 0.6f, 0.25f), fwd, out var hit, transform.rotation, look, StopMask, QueryTriggerInteraction.Ignore))
            {
                free = hit.distance;
                int l = hit.collider.gameObject.layer;
                player = l == ProjectLayers.Player || (l == ProjectLayers.Cart && !hit.collider.GetComponentInParent<TrafficCar>());
            }
            LastGap = free;
            float target = free <= Gap ? 0f : Mathf.Min(Cruise, Mathf.Sqrt(2f * Brake * Mathf.Max(0f, free - Gap)));
            bool wasMoving = Speed > 0.3f;
            Speed = Speed > target ? Mathf.Max(target, Speed - Brake * 1.5f * dt) : Mathf.Min(target, Speed + Accel * dt);
            if (wasMoving && Speed <= 0.3f) Stops++;

            if (Speed < 0.3f && player) _blockedByPlayer += dt; else _blockedByPlayer = 0f;
            _hornCooldown -= dt;
            if (_blockedByPlayer > 1.5f && _hornCooldown <= 0f) { _owner.Honk(this); _hornCooldown = 4f; }

            _s += Speed * dt;
            Odometer += Speed * dt;
            if (_s > _lane.Length)
            {
                // «свернул в проулок»: пропал, появится в начале полосы через 3–6 с
                _hiddenUntil = Time.time + 3f + _index % 4;
                _visual.gameObject.SetActive(false); _box.enabled = false;
                if (_engine) _engine.mute = true;
                Speed = 0f;
                return;
            }
            _rb.MovePosition(Ground(_lane.At(_s)));
            _rb.MoveRotation(Quaternion.LookRotation(_lane.Dir));
        }

        /// <summary>Точка на асфальте под p.</summary>
        Vector3 Ground(Vector3 p)
        {
            if (Physics.Raycast(p + Vector3.up * 6f, Vector3.down, out var h, 8f, ChorsuRiding.ObstacleMask, QueryTriggerInteraction.Ignore)) p.y = h.point.y;
            return p;
        }

        void Update()
        {
            if (Hidden) return;
            float spin = Speed / Mathf.Max(0.1f, _rig.wheelRadius) * Mathf.Rad2Deg * Time.deltaTime;
            foreach (var w in _wheels) if (w) w.Rotate(Vector3.right, spin, Space.Self);
            if (_engine) _engine.pitch = 0.7f + Speed / Cruise * 0.5f;
        }
    }
}
