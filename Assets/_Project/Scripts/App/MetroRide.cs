using System.Collections;
using System.Linq;
using Posht.Core.Events;
using Posht.Gameplay.Cart;
using Posht.UI;
using UnityEngine;

namespace Posht.App
{
    /// <summary>
    /// Поездка на метро (2026-12-24): подойти к открытой двери — «В ПОЕЗД», сесть у окна и ехать. Поезд по-настоящему уходит в портал вместе
    /// с камерой; дальше вагон стоит, а мимо бегут звенья тоннеля с лампами («[MetroTunnel]»), и он так же по-настоящему въезжает на вторую станцию.
    /// Не вышел — поезд повезёт обратно. С тачкой и товаром в руках не пускают.
    /// </summary>
    [DefaultExecutionOrder(100)]
    public sealed class MetroRide : MonoBehaviour
    {
        const float Leave = 7f, Arrive = 7f, Wait = 14f, Cruise = 15f, Seg = 12f, VPortal = 2f * MetroStation.Far / Leave, VMax = 21f;
        static readonly Vector3 Eye = new(-0.80f, MetroStation.CarFloor + 1.16f, 8.5f);

        MetroStation _metro; SeatView _seat; EventBus _events; Transform _player; PlayerCartController _cart; ParkLife _park;
        Transform _tunnel; Transform[] _segs; Light[] _lights;
        MetroStation.Stop _at; bool _skip, _exit, _canExit, _told; float _warned;

        public bool Riding { get; private set; }
        public bool Tunnel => _metro && _metro.InTunnel;
        public int Trips { get; private set; }

        public static MetroRide Install(MetroStation metro, SeatView seat, FootContext foot, EventBus events, Transform player, PlayerCartController cart, ParkLife park)
        {
            if (!metro || !metro.Train || metro.Stops.Count < 2 || !park) return null;
            var r = metro.gameObject.AddComponent<MetroRide>();
            r._metro = metro; r._seat = seat; r._events = events; r._player = player; r._cart = cart; r._park = park;
            r._tunnel = GameObject.Find("[MetroTunnel]")?.transform;
            if (r._tunnel)
            {
                r._segs = r._tunnel.Cast<Transform>().ToArray();
                r._lights = r._segs.Select(s =>
                {
                    var l = new GameObject("Lamp").AddComponent<Light>(); l.transform.SetParent(s, false); l.transform.localPosition = new Vector3(1.9f, 2.5f, 3f);
                    l.type = LightType.Point; l.color = new Color(1f, 0.83f, 0.58f); l.range = 7f; l.intensity = 5f; l.shadows = LightShadows.None; return l;
                }).ToArray();
                r._tunnel.gameObject.SetActive(false);
            }
            foot.Uses.Add(r.Use);
            return r;
        }

        FootUse? Use()
        {
            if (Riding)
            {
                if (_canExit) return new FootUse("ВЫЙТИ", GameIcon.Exit, () => _exit = true, true);
                return new FootUse("ДАЛЬШЕ", GameIcon.ArrowRight, () => _skip = true, true, !Tunnel);
            }
            if (!_metro.Boarding || _seat.Busy || _metro.DoorDistance(_player.position, out _) > 1.9f) return null;
            if (_cart && (_cart.IsHarnessed || _cart.Carried)) return Warn();
            return new FootUse("В ПОЕЗД", GameIcon.Mount, () => StartCoroutine(Go()));
        }

        FootUse? Warn()
        {
            if (Time.time > _warned && !AutoRun.On) { _warned = Time.time + 20f; _events.Publish(new HintMessage("С тачкой и товаром в метро не пускают. Оставь их наверху")); }
            return null;
        }

        /// <summary>Сесть без кнопки (автопрогон и съёмка).</summary>
        public void Board() { if (!Riding) StartCoroutine(Go()); }
        public void Skip() => _skip = true;
        public void Exit() => _exit = true;

        IEnumerator Go()
        {
            Riding = true; _exit = _skip = false;
            _metro.Held = true;
            int side = _metro.TrackSide;
            _at = _metro.Here ?? _metro.Stops[0];
            var train = _metro.Train;
            _seat.Sit(train, Eye, 90f, 3f, 170f);
            while (_seat.Busy) yield return null;
            _canExit = true;
            for (float t = 0f; t < 2.2f && !_exit; t += Time.deltaTime) yield return null;
            while (true)
            {
                if (_exit) { yield return StepOut(side); yield break; }
                // --- отправление
                _canExit = false;
                _metro.Announce("metro_doors"); for (float t = 0f; t < 1.6f; t += Time.deltaTime) yield return null;
                for (float t = 1f; t > 0f; t -= Time.deltaTime / 1.1f) { _metro.Put(_at, side, 0f, 0f, t); yield return null; }
                for (float t = 0f; t < Leave; t += Time.deltaTime) { float k = t / Leave; _metro.Put(_at, side, MetroStation.Far * k * k, k, 0f); yield return null; }
                // --- тоннель
                var next = _metro.Stops[_metro.Stops[0] == _at ? 1 : 0];
                _park.Expect(next == _metro.Stops[1]); _metro.Announce(next == _metro.Stops[1] ? "metro_next_anhor" : "metro_next_chorsu");
                yield return Cross(side);
                _at = next;
                // --- прибытие
                for (float t = 0f; t < Arrive; t += Time.deltaTime) { float k = 1f - t / Arrive; _metro.Put(_at, side, -MetroStation.Far * k * k, k, 0f); yield return null; }
                for (float t = 0f; t < 1f; t += Time.deltaTime / 1.1f) { _metro.Put(_at, side, 0f, 0f, t); yield return null; }
                Trips++;
                if (!_told && !AutoRun.On && _at == _metro.Stops[1]) { _told = true; _events.Publish(new HintMessage("Станция «Анхор». Наверху парк, канал и колесо обозрения")); }
                _canExit = true;
                for (float t = 0f; t < Wait && !_exit; t += Time.deltaTime) yield return null;
            }
        }

        /// <summary>Вагон стоит в «[MetroTunnel]», звенья бегут назад и переставляются вперёд. Скорость на концах та же, что у порталов.</summary>
        IEnumerator Cross(int side)
        {
            _skip = false; _metro.InTunnel = true;
            if (_tunnel)
            {
                _tunnel.gameObject.SetActive(true);
                var train = _metro.Train; train.SetPositionAndRotation(_tunnel.position, _tunnel.rotation);
                float run = 0f; int n = _segs.Length;
                for (float t = 0f; t < Cruise; t += Time.deltaTime)
                {
                    float ends = Mathf.Min(t, Cruise - t) / 4f;
                    if (_skip && Cruise - t > 1f) { t = Cruise - 1f; ends = 0.25f; }
                    float v = Mathf.Lerp(VPortal, VMax, Mathf.SmoothStep(0f, 1f, ends));
                    run += v * Time.deltaTime;
                    for (int i = 0; i < n; i++) _segs[i].localPosition = new Vector3(0f, 0f, Mathf.Repeat(i * Seg - run, n * Seg) - n * Seg * 0.5f + Seg * 0.5f);
                    // вагон покачивает на стыках
                    train.localRotation = _tunnel.rotation * Quaternion.Euler(0.10f * Mathf.Sin(run * 1.05f), 0f, 0.35f * Mathf.Sin(run * 0.21f) + 0.12f * Mathf.Sin(run * 0.93f));
                    _metro.Speed = v;
                    yield return null;
                }
                _tunnel.gameObject.SetActive(false);
            }
            _metro.InTunnel = false;
        }

        IEnumerator StepOut(int side)
        {
            _canExit = false;
            var root = _at.Root;
            var car = _metro.Train.TransformPoint(new Vector3(1.4f, 0f, 10.5f));                 // дверь рядом с местом
            var door = root.InverseTransformPoint(car);
            var at = root.TransformPoint(new Vector3(side * 3.35f, MetroStation.Floor, door.z));
            float yaw = root.eulerAngles.y + (side > 0 ? 215f : 145f);                             // к выходу
            _seat.Stand(at, yaw);
            while (_seat.Busy) { yield return null; }
            Riding = false; _exit = false;
            _metro.Resume(_at, MetroStation.DoorsShut - 5f, side);
        }
    }
}
