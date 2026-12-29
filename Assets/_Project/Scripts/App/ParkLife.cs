using System.Collections.Generic;
using System.Linq;
using Posht.Audio;
using Posht.Core.Events;
using Posht.UI;
using UnityEngine;

namespace Posht.App
{
    /// <summary>
    /// Парк «Анхор» у второй станции (корень «[Park]», ChorsuParkBuilder): включается, только когда туда едет или там стоит игрок. Крутит колесо
    /// обозрения — на нём можно прокатиться, — водит лодки-лебеди по каналу, показывает подсказку.
    /// </summary>
    [DefaultExecutionOrder(150)]
    public sealed class ParkLife : MonoBehaviour
    {
        /// <summary>Середина парка в мире. Далеко на юг: дома базара оттуда за дальней плоскостью камеры.</summary>
        public static readonly Vector3 Origin = new(0f, 0f, -1200f);
        const float Turn = 6f, Radius = 13f;                                      // градусов в секунду: круг — минута

        Transform _player, _wheel; Transform[] _cabins; float[] _phase; (Transform t, float x0, float speed, float z)[] _swans;
        SeatView _seat; EventBus _events; MobileHud _hud;
        bool _expect, _told, _hudHidden; float _angle; int _riding = -1; Vector3 _gate;

        public static ParkLife Current { get; private set; }
        public bool Here { get; private set; }
        public bool OnWheel => _riding >= 0;
        public Vector3 WheelGate => _gate;

        public static ParkLife Install(Transform player, SeatView seat, FootContext foot, EventBus events, MobileHud hud)
        {
            var g = GameObject.Find("[Park]");
            if (!g) return null;
            var p = new GameObject("[ParkLife]").AddComponent<ParkLife>();
            p._player = player; p._seat = seat; p._events = events; p._hud = hud; p._root = g;
            p._wheel = g.transform.Find("Wheel/Rim");
            if (p._wheel)
            {
                p._cabins = g.transform.Find("Wheel/Cabins").Cast<Transform>().ToArray();
                p._phase = p._cabins.Select((_, i) => 360f * i / p._cabins.Length).ToArray();
                p._gate = g.transform.Find("Wheel/Gate").position;
                foreach (var r in p._wheel.GetComponentsInChildren<Renderer>(true))
                {
                    var ms = r.sharedMaterials;
                    for (int i = 0; i < ms.Length; i++)
                    {
                        int k = !ms[i] ? -1 : ms[i].name.Contains("LedBlue") ? 0 : ms[i].name.Contains("LedRose") ? 1 : ms[i].name.Contains("BulbGlow") ? 2 : -1;
                        if (k < 0) continue;
                        if (!p._neon[k]) { p._neon[k] = new Material(ms[i]) { name = ms[i].name + "_Wheel" }; p._neon[k].EnableKeyword("_EMISSION"); }
                        ms[i] = p._neon[k];
                    }
                    r.sharedMaterials = ms;
                }
            }
            p._swans = g.GetComponentsInChildren<Transform>(true).Where(t => t.name.StartsWith("Boat")).Select((t, i) => (t, t.position.x, 0.42f + 0.13f * i, t.position.z)).ToArray();
            foreach (var w in g.GetComponentsInChildren<ParkWalker>(true)) w.Player = player;
            foot.Uses.Add(p.Use);
            Current = p;
            return p;
        }

        GameObject _root;
        // огни колеса: синий, розовый и золотой круги переливаются по очереди
        readonly Material[] _neon = new Material[3];
        static readonly Color[] Neon = { new(0.25f, 0.9f, 2.6f), new(2.4f, 0.35f, 1.0f), new(2.6f, 1.25f, 0.32f) };
        static readonly int EmissionId = Shader.PropertyToID("_EmissionColor"), NightId = Shader.PropertyToID("_PoshtNight");

        void Lights()
        {
            float night = Mathf.SmoothStep(0f, 1f, Shader.GetGlobalFloat(NightId) * 1.6f), t = Time.time;
            for (int i = 0; i < 3; i++)
            {
                if (!_neon[i]) continue;
                float slow = 0.62f + 0.38f * Mathf.Sin(t * 0.9f + i * 2.1f), blink = Mathf.Repeat(t, 24f) > 20f ? 0.5f + 0.5f * Mathf.Sign(Mathf.Sin(t * 9f + i * 2.1f)) : 1f;
                _neon[i].SetColor(EmissionId, Neon[i] * (Mathf.Lerp(0.10f, 3.4f, night) * slow * Mathf.Lerp(1f, blink, 0.7f)));
            }
        }
        void OnDestroy() { if (Current == this) Current = null; }

        /// <summary>Поезд идёт сюда (или отсюда): парк включается ещё в тоннеле.</summary>
        public void Expect(bool coming) => _expect = coming;

        FootUse? Use()
        {
            if (OnWheel) return new FootUse("ВЫЙТИ", GameIcon.Exit, StepOff, true);
            if (!Here || _wheel == null || _seat.Busy || _seat.Seated || (_player.position - _gate).sqrMagnitude > 9f) return null;
            return new FootUse("ПРОКАТИТЬСЯ", GameIcon.Mount, Ride);
        }

        /// <summary>В нижнюю кабинку, лицом к парку.</summary>
        public void Ride()
        {
            if (_seat.Busy || _cabins == null) return;
            int best = 0;
            for (int i = 1; i < _cabins.Length; i++) if (_cabins[i].position.y < _cabins[best].position.y) best = i;
            _seat.Sit(_cabins[best], new Vector3(0.36f, -1.22f, 0f), 90f, 7f, 360f, 70f, () => _riding = best); Creak(_cabins[best]);
        }

        /// <summary>Съёмка: пассажира пересадили без выхода.</summary>
        public void Abort() => _riding = -1;

        /// <summary>Кабинка качнулась под ногой, щёлкнула цепочка.</summary>
        static void Creak(Transform cabin) { if (!cabin) return; Sound.Play("wheel_creak", cabin.position); Soundscape.Later(0.35f, "metal_put", cabin.position + Vector3.down, 0.7f, 1.2f); }

        void StepOff() { if (_seat.Busy) return; if (_riding >= 0) Creak(_cabins[_riding]); _seat.Stand(_gate, _root.transform.Find("Wheel/Gate").eulerAngles.y, () => _riding = -1); }

        void Update()
        {
            bool here = _expect || _player.position.z < Origin.z + 420f;
            if (here && _player.position.z < Origin.z + 420f) _expect = false;
            if (here != Here || (_root.activeSelf != here && Time.timeSinceLevelLoad > 0.2f))
            {
                Here = here; _root.SetActive(here);
                if (_hud) _hud.ShowMap(!here);                                     // карта нарисована только для базара
            }
            if (!here) return;
            float dt = Time.deltaTime;
            if (_wheel)
            {
                Lights();
                _angle = Mathf.Repeat(_angle + Turn * dt, 360f);
                _wheel.localRotation = Quaternion.Euler(_angle, 0f, 0f);
                for (int i = 0; i < _cabins.Length; i++)
                {
                    float a = (_phase[i] + _angle) * Mathf.Deg2Rad;
                    _cabins[i].localPosition = _wheel.localPosition + new Vector3(0f, Mathf.Cos(a) * Radius, Mathf.Sin(a) * Radius);
                    _cabins[i].localRotation = Quaternion.Euler(1.6f * Mathf.Sin(Time.time * 0.9f + i * 1.7f), 0f, 0f);
                }
            }
            for (int i = 0; i < _swans.Length; i++)
            {
                var (t, x0, sp, z) = _swans[i];
                const float A = 19f; float k = Time.time * sp / A + i * 2.1f;
                var pos = new Vector3(x0 + Mathf.Sin(k) * A, Origin.y - 0.5f + 0.02f * Mathf.Sin(Time.time * 1.3f + i), z + Mathf.Cos(k) * 1.3f);
                var ahead = new Vector3(Mathf.Cos(k) * A, 0f, -Mathf.Sin(k) * 1.3f);
                t.SetPositionAndRotation(pos, Quaternion.RotateTowards(t.rotation, Quaternion.LookRotation(ahead) * Quaternion.Euler(0f, 0f, 1.2f * Mathf.Sin(Time.time * 1.1f + i)), 25f * dt));
            }
            if (!_told && !AutoRun.On && !_seat.Seated && _player.position.y > -1f) { _told = true; _events.Publish(new HintMessage("Парк «Анхор»: канал, лебеди, чайхана и колесо обозрения. Обратно — на метро")); }
        }
    }
}
