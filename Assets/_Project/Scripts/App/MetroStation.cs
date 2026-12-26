using System.Collections.Generic;
using Posht.Core.Events;
using Posht.Riding;
using UnityEngine;

namespace Posht.App
{
    /// <summary>
    /// Метро: станции «Чорсу» (корень «[Metro]») и «Анхор» («[Metro2]») одинакового плана, общий поезд. Здесь свет люстр, поезд то на одном
    /// пути, то на другом, двери, гул и сигнал, пассажиры. Всё живёт, только пока камера рядом с лестницей или внизу. Под землёй нет солнца и неба:
    /// рассеянный свет приглушается, солнце выключается (своды односторонние и тени не дают). Поездку ведёт <see cref="MetroRide"/>: на это время
    /// расписание стоит (<see cref="Held"/>), поезд ставит она.
    /// </summary>
    [DefaultExecutionOrder(200)]
    public sealed class MetroStation : MonoBehaviour
    {
        public const float Floor = -6.12f, TrackX = 6.35f, Mid = 29f, Far = 44f, Rail = Floor - 1.15f + 0.19f, CarFloor = 0.98f;
        const float Arrive = 7f, Stay = 16f, Leave = 7f, Pause = 10f, DoorTime = 1.1f, DoorSlide = 0.61f;
        static readonly Color Sky = new(0.42f, 0.39f, 0.34f), Side = new(0.56f, 0.52f, 0.45f), Low = new(0.50f, 0.45f, 0.38f);

        /// <summary>Станция: корень с осями павильона, люди, свет, звук.</summary>
        public sealed class Stop { public Transform Root, People, Art; public Light[] Lamps; public AudioSource Air, Bell; public string Hint; public bool Hinted; }

        Camera _cam; EventBus _events; Transform _player, _train;
        readonly List<Stop> _stops = new();
        readonly List<(Transform t, float z0, int way)> _doors = new();
        Light[] _salon;
        AudioSource _rumble;
        Stop _here; float _t, _open; int _side = 1; bool _rung, _sunOff;

        public static MetroStation Current { get; private set; }
        /// <summary>0 — на улице, 1 — внизу.</summary>
        public float Depth { get; private set; }
        /// <summary>Сколько уличной музыки доходит до слушателя: 1 — наверху, 0 — на станции и в тоннеле.</summary>
        public static float StreetHeard => Current ? 1f - Current.Depth : 1f;
        public bool TrainHere => _train && _train.gameObject.activeSelf;
        public IReadOnlyList<Stop> Stops => _stops;
        public Transform Train => _train;
        public AudioSource Rumble => _rumble;
        public Stop Here => _here;
        public int TrackSide => _side;
        /// <summary>Поезд ведёт поездка, а не расписание.</summary>
        public bool Held { get; set; }
        /// <summary>Едем в тоннеле: станции рядом нет, но мы под землёй.</summary>
        public bool InTunnel { get; set; }
        /// <summary>Поезд стоит с открытыми дверями и ещё успеешь войти.</summary>
        public bool Boarding => !Held && TrainHere && _here != null && _t > Arrive + DoorTime * 0.6f && _t < Arrive + Stay - 2.6f;

        public static MetroStation Install(Camera cam, EventBus events, Transform player)
        {
            var g = GameObject.Find("[Metro]");
            if (!g) return null;
            var m = g.AddComponent<MetroStation>();
            m._cam = cam; m._events = events; m._player = player;
            m._train = g.transform.Find("Train");
            m.AddStop(g.transform, "Станция «Чорсу». Подожди поезд — он приходит каждые полминуты. Одна остановка до парка «Анхор»");
            if (GameObject.Find("[Metro2]") is { } second) m.AddStop(second.transform, null);
            m.BuildTrain();
            Current = m;
            return m;
        }

        void OnDestroy() { if (Current == this) Current = null; if (_sunOff && RenderSettings.sun) RenderSettings.sun.enabled = true; }

        static AudioSource Src(Transform at, AudioClip clip, bool loop, float max)
        {
            var a = at.gameObject.AddComponent<AudioSource>();
            a.clip = clip; a.loop = loop; a.playOnAwake = false; a.spatialBlend = 1f; a.dopplerLevel = 0f;
            a.rolloffMode = AudioRolloffMode.Linear; a.minDistance = 5f; a.maxDistance = max; a.volume = 0f;
            return a;
        }

        static Light Lamp(Transform parent, string name, Vector3 at, float range, float power)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = at;
            var l = go.AddComponent<Light>();
            l.type = LightType.Point; l.color = new Color(1f, 0.90f, 0.74f); l.range = range; l.intensity = power; l.shadows = LightShadows.None; l.enabled = false;
            return l;
        }

        void AddStop(Transform root, string hint)
        {
            var s = new Stop { Root = root, People = root.Find("People"), Art = root.Find("Art"), Hint = hint };
            var spots = new (Vector3 at, float range, float power)[]
            {
                (new(0, -1.3f, 2.2f), 7f, 2.2f), (new(0, -3.0f, 5.4f), 7f, 2.4f), (new(0, -2.5f, 8.4f), 8f, 3f),
                (new(0, -2.5f, 15.5f), 16f, 11f), (new(0, -2.5f, 24.5f), 16f, 11f), (new(0, -2.5f, 33.5f), 16f, 11f), (new(0, -2.5f, 42.5f), 16f, 11f),
            };
            s.Lamps = new Light[spots.Length];
            for (int i = 0; i < spots.Length; i++) s.Lamps[i] = Lamp(root, "MetroLamp" + i, spots[i].at, spots[i].range, spots[i].power);
            var hall = new GameObject("Air").transform;
            hall.SetParent(root, false); hall.localPosition = new Vector3(0, Floor + 2f, 22f);
            s.Air = Src(hall, ProcAudio.Wind, true, 34f); s.Air.pitch = 0.55f;
            s.Bell = Src(hall, ProcAudio.Ding, false, 40f); s.Bell.volume = 0.5f; s.Bell.pitch = 0.8f;
            if (s.People) s.People.gameObject.SetActive(false);
            if (s.Art) s.Art.gameObject.SetActive(false);
            _stops.Add(s);
        }

        void BuildTrain()
        {
            if (!_train) return;
            _rumble = Src(_train, ProcAudio.Tires, true, 42f); _rumble.pitch = 0.42f;
            _salon = new[] { Lamp(_train, "Salon0", new(0, 2.9f, 4.6f), 9f, 3.2f), Lamp(_train, "Salon1", new(0, 2.9f, 12.4f), 9f, 3.2f), Lamp(_train, "Salon2", new(0, 2.9f, -8.5f), 11f, 3.2f) };
            foreach (Transform t in _train)
                if (t.name.StartsWith("Door")) _doors.Add((t, t.localPosition.z, t.name.EndsWith("a") ? 1 : -1));
            _train.gameObject.SetActive(false);
        }

        /// <summary>Кадр для съёмки в редакторе: поезд — в заданной секунде круга.</summary>
        public void Preview(float second) { _t = second; LateUpdate(); }

        /// <summary>Начать круг у станции заново с этой секунды (высадились — поезд ещё стоит).</summary>
        public void Resume(Stop at, float second, int side) { _here = at; _t = second; _side = side; _rung = false; Held = false; InTunnel = false; }
        public static float DoorsShut => Arrive + Stay - 1f;

        void LateUpdate()
        {
            if (!_cam) return;
            Stop near = null; float depth = InTunnel ? 1f : 0f;
            foreach (var s in _stops)
            {
                var p = s.Root.InverseTransformPoint(_cam.transform.position);
                bool inside = p.y < 0.6f && Mathf.Abs(p.x) < 9f && p.z > -28f && p.z < 86f && (p.y < -2.5f || (p.z > -5f && p.z < 49f));
                if (inside) depth = Mathf.Max(depth, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-0.8f, -3.6f, p.y)));
                // с улицы сквозь вход видно лестницу: лампы и люди включаются заранее
                bool close = inside || (Mathf.Abs(p.x) < 16f && p.z > -26f && p.z < 6f && p.y < 40f && p.y > -20f);
                // с улицы видна только лестница и касса — лампы платформы ждут, пока спустишься; спиной к входу не нужна ни одна
                bool faces = inside || (close && _cam.transform.forward.z > -0.1f);
                for (int i = 0; i < s.Lamps.Length; i++)
                {
                    bool lit = faces && (i < 4 || inside);
                    if (s.Lamps[i].enabled != lit) s.Lamps[i].enabled = lit;
                }
                if (s.People && s.People.gameObject.activeSelf != close) s.People.gameObject.SetActive(close);
                if (s.Art && s.Art.gameObject.activeSelf != close) s.Art.gameObject.SetActive(close);
                Sound(s.Air, close ? 0.12f + 0.2f * depth : 0f);
                if (close) near = s;
                if (s.Hint != null && !s.Hinted && !AutoRun.On && _player && inside && s.Root.InverseTransformPoint(_player.position).y < -4f)
                {
                    s.Hinted = true;
                    _events.Publish(new HintMessage(s.Hint));
                }
            }
            Depth = depth;
            if (!Held) Run(near);
            if (_salon != null) foreach (var l in _salon) { bool lit = TrainHere && depth > 0.3f; if (l.enabled != lit) l.enabled = lit; }

            if (Depth > 0f)
            {
                RenderSettings.ambientSkyColor = Color.Lerp(RenderSettings.ambientSkyColor, Sky * (InTunnel ? 0.45f : 1f), Depth);
                RenderSettings.ambientEquatorColor = Color.Lerp(RenderSettings.ambientEquatorColor, Side * (InTunnel ? 0.45f : 1f), Depth);
                RenderSettings.ambientGroundColor = Color.Lerp(RenderSettings.ambientGroundColor, Low * (InTunnel ? 0.45f : 1f), Depth);
            }
            bool off = Depth > 0.9f;
            if (off != _sunOff && RenderSettings.sun) { RenderSettings.sun.enabled = !off; _sunOff = off; }
        }

        public static void Sound(AudioSource a, float vol)
        {
            a.volume = vol;
            if (vol > 0.01f && !a.isPlaying) a.Play(); else if (vol <= 0.01f && a.isPlaying) a.Stop();
        }

        /// <summary>Круг поезда: выезжает из портала, стоит, уходит в другой портал; следующий — по соседнему пути навстречу.</summary>
        void Run(Stop near)
        {
            if (!_train) return;
            if (near != _here) { _here = near; _t = 0f; }
            if (near == null) { if (_train.gameObject.activeSelf) _train.gameObject.SetActive(false); Sound(_rumble, 0f); return; }
            _t += Time.deltaTime;
            float total = Arrive + Stay + Leave;
            if (_t > total + Pause) { _t = 0f; _side = -_side; _rung = false; }
            bool on = _t < total;
            if (_train.gameObject.activeSelf != on) _train.gameObject.SetActive(on);
            if (!on) return;
            if (_t < Arrive) { float k = 1f - _t / Arrive; Put(near, _side, -Far * k * k, k, 0f); }
            else if (_t < Arrive + Stay)
            {
                Put(near, _side, 0f, 0f, Mathf.Min(_t - Arrive, Arrive + Stay - 0.6f - _t) / DoorTime);
                if (!_rung && _t > Arrive + Stay - 3f) { _rung = true; near.Bell.Play(); }
            }
            else { float k = (_t - Arrive - Stay) / Leave; Put(near, _side, Far * k * k, k, 0f); }
        }

        /// <summary>Поезд у станции: off — метров от места остановки по ходу, speed 0..1 — для гула, open 0..1 — двери со стороны платформы.</summary>
        public void Put(Stop at, int side, float off, float speed, float open)
        {
            _here = at; _side = side;
            if (!_train.gameObject.activeSelf) _train.gameObject.SetActive(true);
            // правый путь — на юг, левый — на север; платформа всегда справа по ходу (+X поезда)
            float dir = side > 0 ? -1f : 1f;
            _train.SetPositionAndRotation(at.Root.TransformPoint(new Vector3(side * TrackX, Rail, Mid + dir * off)), at.Root.rotation * Quaternion.Euler(0, dir > 0 ? 0f : 180f, 0));
            Doors(open);
            Sound(_rumble, speed * 0.75f);
        }

        public void Doors(float open)
        {
            open = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(open));
            if (Mathf.Approximately(open, _open)) return;
            _open = open;
            foreach (var (t, z, way) in _doors) { var p = t.localPosition; p.z = z + way * DoorSlide * open; t.localPosition = p; }
        }

        /// <summary>Ближайшая дверь стоящего поезда к точке: расстояние вдоль платформы и до её края.</summary>
        public float DoorDistance(Vector3 world, out Vector3 door)
        {
            door = default; float best = 99f;
            if (!TrainHere) return best;
            var p = _train.InverseTransformPoint(world);
            foreach (float c in new[] { -8.5f, 8.5f })
                foreach (float z in new[] { -6f, -2f, 2f, 6f })
                {
                    var d = new Vector3(1.375f, CarFloor, c + z);
                    float dist = Vector3.Distance(p, d);
                    if (dist < best) { best = dist; door = _train.TransformPoint(d); }
                }
            return best;
        }
    }
}
