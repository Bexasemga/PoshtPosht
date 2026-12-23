using Posht.Core.Events;
using Posht.Riding;
using UnityEngine;

namespace Posht.App
{
    /// <summary>
    /// Станция метро «Чорсу» под павильоном: свет люстр, поезд то на одном пути, то на другом, гул и сигнал дверей, пассажиры.
    /// Всё живёт, только пока камера рядом с лестницей или внизу. Под землёй нет солнца и неба: рассеянный свет приглушается,
    /// солнце выключается (своды односторонние и тени не дают). Сцена — «[Metro]» из ChorsuMetroBuilder.
    /// </summary>
    [DefaultExecutionOrder(200)]
    public sealed class MetroStation : MonoBehaviour
    {
        const float Floor = -6.12f, TrackX = 6.35f, Mid = 29f, Far = 44f;
        const float Arrive = 7f, Stay = 14f, Leave = 7f, Pause = 10f;
        static readonly Color Sky = new(0.42f, 0.39f, 0.34f), Side = new(0.56f, 0.52f, 0.45f), Low = new(0.50f, 0.45f, 0.38f);

        Camera _cam; EventBus _events; Transform _player;
        Transform _train, _people;
        Light[] _lamps;
        AudioSource _rumble, _bell, _air;
        float _t; int _side = 1; bool _rung, _hinted, _sunOff;

        public static MetroStation Current { get; private set; }
        /// <summary>0 — на улице, 1 — внизу.</summary>
        public float Depth { get; private set; }
        public bool TrainHere => _train && _train.gameObject.activeSelf;

        public static MetroStation Install(Camera cam, EventBus events, Transform player)
        {
            var g = GameObject.Find("[Metro]");
            if (!g) return null;
            var m = g.AddComponent<MetroStation>();
            m._cam = cam; m._events = events; m._player = player;
            m._train = g.transform.Find("Train"); m._people = g.transform.Find("People");
            m.Build();
            Current = m;
            return m;
        }

        void OnDestroy() { if (Current == this) Current = null; if (_sunOff && RenderSettings.sun) RenderSettings.sun.enabled = true; }

        void Build()
        {
            var warm = new Color(1f, 0.90f, 0.74f);
            var spots = new (Vector3 at, float range, float power)[]
            {
                (new(0, -1.3f, 2.2f), 7f, 2.2f), (new(0, -3.0f, 5.4f), 7f, 2.4f), (new(0, -2.5f, 8.4f), 8f, 3f),
                (new(0, -2.5f, 15.5f), 16f, 11f), (new(0, -2.5f, 24.5f), 16f, 11f), (new(0, -2.5f, 33.5f), 16f, 11f), (new(0, -2.5f, 42.5f), 16f, 11f),
            };
            _lamps = new Light[spots.Length];
            for (int i = 0; i < spots.Length; i++)
            {
                var go = new GameObject("MetroLamp" + i);
                go.transform.SetParent(transform, false);
                go.transform.localPosition = spots[i].at;
                var l = _lamps[i] = go.AddComponent<Light>();
                l.type = LightType.Point; l.color = warm; l.range = spots[i].range; l.intensity = spots[i].power; l.shadows = LightShadows.None; l.enabled = false;
            }
            AudioSource Src(Transform at, AudioClip clip, bool loop, float max)
            {
                var a = at.gameObject.AddComponent<AudioSource>();
                a.clip = clip; a.loop = loop; a.playOnAwake = false; a.spatialBlend = 1f; a.dopplerLevel = 0f;
                a.rolloffMode = AudioRolloffMode.Linear; a.minDistance = 5f; a.maxDistance = max; a.volume = 0f;
                return a;
            }
            var hall = new GameObject("Air").transform;
            hall.SetParent(transform, false); hall.localPosition = new Vector3(0, Floor + 2f, 22f);
            _air = Src(hall, ProcAudio.Wind, true, 34f); _air.pitch = 0.55f;
            _bell = Src(hall, ProcAudio.Ding, false, 40f); _bell.volume = 0.5f; _bell.pitch = 0.8f;
            _rumble = Src(_train ? _train : hall, ProcAudio.Tires, true, 42f); _rumble.pitch = 0.42f;
            if (_train) _train.gameObject.SetActive(false);
            if (_people) _people.gameObject.SetActive(false);
        }

        /// <summary>Кадр для съёмки в редакторе: поезд — в заданной секунде круга.</summary>
        public void Preview(float second) { _t = second; LateUpdate(); }

        void LateUpdate()
        {
            if (!_cam) return;
            var p = transform.InverseTransformPoint(_cam.transform.position);
            bool inside = p.y < 0.6f && Mathf.Abs(p.x) < 9f && p.z > -5f && p.z < 49f;
            Depth = inside ? Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-0.8f, -3.6f, p.y)) : 0f;
            // с улицы сквозь вход видно лестницу: лампы и люди включаются заранее
            bool near = inside || (Mathf.Abs(p.x) < 16f && p.z > -26f && p.z < 6f);
            // с улицы видна только лестница и касса — лампы платформы ждут, пока спустишься; спиной к входу не нужна ни одна
            bool faces = inside || (near && _cam.transform.forward.z > -0.1f);
            for (int i = 0; i < _lamps.Length; i++)
            {
                bool lit = faces && (i < 4 || inside);
                if (_lamps[i].enabled != lit) _lamps[i].enabled = lit;
            }
            if (_people && _people.gameObject.activeSelf != near) _people.gameObject.SetActive(near);
            Sound(_air, near ? 0.12f + 0.2f * Depth : 0f);
            Run(near);

            if (Depth > 0f)
            {
                RenderSettings.ambientSkyColor = Color.Lerp(RenderSettings.ambientSkyColor, Sky, Depth);
                RenderSettings.ambientEquatorColor = Color.Lerp(RenderSettings.ambientEquatorColor, Side, Depth);
                RenderSettings.ambientGroundColor = Color.Lerp(RenderSettings.ambientGroundColor, Low, Depth);
            }
            bool off = Depth > 0.9f;
            if (off != _sunOff && RenderSettings.sun) { RenderSettings.sun.enabled = !off; _sunOff = off; }

            if (!_hinted && !AutoRun.On && _player && transform.InverseTransformPoint(_player.position).y < -4f && inside)
            {
                _hinted = true;
                _events.Publish(new HintMessage("Станция «Чорсу». Подожди поезд — он приходит каждые полминуты"));
            }
        }

        static void Sound(AudioSource a, float vol)
        {
            a.volume = vol;
            if (vol > 0.01f && !a.isPlaying) a.Play(); else if (vol <= 0.01f && a.isPlaying) a.Stop();
        }

        /// <summary>Круг поезда: выезжает из портала, стоит, уходит в другой портал; следующий — по соседнему пути навстречу.</summary>
        void Run(bool near)
        {
            if (!_train) return;
            if (!near) { if (_train.gameObject.activeSelf) _train.gameObject.SetActive(false); Sound(_rumble, 0f); _t = 0f; return; }
            _t += Time.deltaTime;
            float total = Arrive + Stay + Leave, off, speed;
            if (_t > total + Pause) { _t = 0f; _side = -_side; _rung = false; }
            bool on = _t < total;
            if (_train.gameObject.activeSelf != on) _train.gameObject.SetActive(on);
            if (!on) return;
            if (_t < Arrive) { float k = 1f - _t / Arrive; off = -Far * k * k; speed = k; }
            else if (_t < Arrive + Stay)
            {
                off = 0f; speed = 0f;
                if (!_rung && _t > Arrive + Stay - 3f) { _rung = true; _bell.Play(); }
            }
            else { float k = (_t - Arrive - Stay) / Leave; off = Far * k * k; speed = k; }
            // правый путь — на юг, левый — на север
            float dir = _side > 0 ? -1f : 1f;
            _train.localPosition = new Vector3(_side * TrackX, Floor - 1.15f + 0.19f, Mid + dir * off);
            _train.localRotation = Quaternion.Euler(0, dir > 0 ? 0f : 180f, 0);
            Sound(_rumble, speed * 0.75f);
        }
    }
}
