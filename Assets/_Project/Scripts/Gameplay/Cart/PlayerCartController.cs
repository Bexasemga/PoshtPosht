using Posht.Core;
using Posht.Core.Events;
using Posht.Gameplay.Items;
using Posht.Gameplay.Player;
using UnityEngine;

namespace Posht.Gameplay.Cart
{
    /// <summary>
    /// Действия игрока с тачкой и товаром: впрячься/отпустить (кнопка «Тачка»), взять/положить товар («Действие»).
    /// Пока игрок впряжён: медленнее поворачивает и бежит тем медленнее, чем тяжелее груз.
    /// </summary>
    [RequireComponent(typeof(PlayerMotor))]
    public sealed class PlayerCartController : MonoBehaviour
    {
        [Tooltip("Точка рук относительно игрока: здесь держит ручки и носит товар")]
        public Vector3 handsLocal = new(0f, 0.85f, 0.45f);
        public float harnessedTurnMultiplier = 0.2f;
        [Tooltip("Гружёная тачка трогается не рывком: разгон игрока ×k. Тачка 30 кг + 9 дынь: меньше ~0.8 — с полной загрузкой не хватает тяги закатить колесо R0.25 на бордюр 0.15 «в лоб»")]
        public float harnessedAccelerationMultiplier = 1f;
        [Tooltip("Потеря скорости на кг груза")]
        public float slowdownPerKg = 0.006f;
        public float minSpeedMultiplier = 0.55f;
        public float pickRadius = 1.5f;
        public float placeRange = 2.2f;

        PlayerMotor _motor;
        Rigidbody _rb;
        Transform _hands;
        EventBus _events;
        CartHarness _cart;
        CartCargoZone _cargoZone;
        CartPhysics _cartPhysics;

        public CargoItem Carried { get; private set; }
        public bool IsHarnessed => _cart && _cart.IsHarnessed && _cart.Player == _rb;

        public void Init(EventBus events, CartHarness cart)
        {
            _events = events;
            _cart = cart;
            _cargoZone = cart.GetComponent<CartCargoZone>();
            _cartPhysics = cart.GetComponent<CartPhysics>();
            _cart.Released += OnCartReleased;
        }

        void Awake()
        {
            _motor = GetComponent<PlayerMotor>();
            _rb = GetComponent<Rigidbody>();
            _hands = new GameObject("Hands").transform;
            _hands.SetParent(transform, false);
            _hands.localPosition = handsLocal + Vector3.up * 0.15f;
        }

        float _nextWobbleHint;

        void OnDestroy()
        {
            if (_cart) _cart.Released -= OnCartReleased;
        }

        void FixedUpdate()
        {
            if (IsHarnessed)
            {
                _cargoZone.Count(out float mass, out _);
                _motor.speedMultiplier = Mathf.Max(minSpeedMultiplier, 1f - mass * slowdownPerKg);
                _motor.turnSpeedMultiplier = harnessedTurnMultiplier;
                _motor.accelerationMultiplier = harnessedAccelerationMultiplier;
                // предупреждение до падения: груз уже качается
                if (_cargoZone.Wobble > 0.8f && Time.time > _nextWobbleHint)
                {
                    _nextWobbleHint = Time.time + 6f;
                    Hint("Груз качается — тише на поворотах!");
                }
            }
            else
            {
                _motor.speedMultiplier = Carried ? 0.85f : 1f;
                _motor.turnSpeedMultiplier = 1f;
                _motor.accelerationMultiplier = 1f;
            }
        }

        /// <summary>Кнопка «Тачка».</summary>
        public void ToggleHarness()
        {
            if (!_cart) return;
            if (IsHarnessed) { _cart.Detach(false); return; }
            if (Carried) { Hint("Сначала положи товар"); return; }
            if (!_cart.CanGrab(_rb.position)) { Hint("Подойди к ручкам тачки"); return; }

            // Ставим игрока ровно к ручкам, чтобы пружина не дёрнула тачку
            var stand = _cart.PlayerStandPoint(handsLocal);
            if (Mathf.Abs(stand.y - _rb.position.y) < 0.3f) { stand.y = _rb.position.y; _rb.position = stand; transform.position = stand; }
            _rb.linearVelocity = Vector3.zero;
            _cart.Attach(_rb, handsLocal);
            _events?.Publish(new CartHarnessChanged(true, false));
        }

        void OnCartReleased(bool brokeAway)
        {
            _motor.speedMultiplier = 1f;
            _motor.turnSpeedMultiplier = 1f;
            _motor.accelerationMultiplier = 1f;
            _events?.Publish(new CartHarnessChanged(false, brokeAway));
            if (brokeAway) Hint("Тачка вырвалась!");
        }

        /// <summary>Стоит ли игрок у ручек тачки (можно впрячься) — для контекстной ГЛАВНОЙ.</summary>
        public bool AtCartHandles => _cart && !IsHarnessed && _cart.CanGrab(_rb.position);

        /// <summary>Есть ли рядом товар, который можно взять, — для контекстной ГЛАВНОЙ.</summary>
        public bool CargoNearby() => FindNearestCargo() != null;

        /// <summary>Кнопка «Действие»: положить несомое (на тачку, если рядом) или взять ближайший товар.</summary>
        public void Interact()
        {
            if (IsHarnessed) { Hint("Руки заняты тачкой"); return; }
            if (Carried) { PlaceCarried(); return; }

            var near = FindNearestCargo();
            if (near == null) { Hint("Рядом нет товара"); return; }
            // у тачки — сразу в кузов: одно нажатие на дыню, а не «взял, повернулся, положил»
            if (_cart && Vector3.Distance(transform.position, _cart.transform.position) <= placeRange)
            {
                var slot = _cargoZone.FreeSlot();
                if (slot.HasValue)
                {
                    near.Release(slot.Value, _cart.transform.rotation, placedByPlayer: true);
                    _cargoZone.Track(near);
                    Handled(near, false);
                    Hint(near.itemId == "melon" ? $"Дыня в тачке ({_cargoZone.Count()})" : $"Груз в тачке ({_cargoZone.Count()})");
                    return;
                }
            }
            Handled(near, true);
            near.PickUp(_hands);
            Carried = near;
        }

        /// <summary>Товар в руках забрали (мелкий заказ сдан): положить к ногам и забыть.</summary>
        public void DropCarried()
        {
            if (!Carried) { Carried = null; return; }
            Carried.Release(transform.position + transform.forward * 0.6f + Vector3.up * 0.3f, transform.rotation, placedByPlayer: true);
            Carried = null;
        }

        void PlaceCarried()
        {
            var item = Carried;
            if (_cart && Vector3.Distance(transform.position, _cart.transform.position) <= placeRange)
            {
                var slot = _cargoZone.FreeSlot();
                if (slot.HasValue)
                {
                    item.Release(slot.Value, _cart.transform.rotation, placedByPlayer: true);
                    _cargoZone.Track(item);
                    Handled(item, false);
                    Carried = null;
                    return;
                }
                Hint("На тачке нет места");
                return;
            }
            // Положить перед собой
            var p = transform.position + transform.forward * 0.6f + Vector3.up * 0.3f;
            item.Release(p, transform.rotation * Quaternion.Euler(0, 90, 0), placedByPlayer: true);
            Handled(item, false);
            Carried = null;
        }

        CargoItem FindNearestCargo()
        {
            // Вокруг игрока, от земли до пояса; впереди — предпочтительнее. Товар в кузове не берём:
            // раньше кнопка снимала дыню с тачки, и следующее нажатие клало её обратно («F скорее кладёт»).
            var center = transform.position + transform.forward * 0.3f + Vector3.up * 0.35f;
            var hits = Physics.OverlapSphere(center, pickRadius, 1 << ProjectLayers.Cargo, QueryTriggerInteraction.Ignore);
            CargoItem best = null;
            float bestD = float.MaxValue;
            foreach (var h in hits)
            {
                var item = h.GetComponentInParent<CargoItem>();
                if (!item || item.IsCarried || !item.gameObject.activeInHierarchy) continue;
                if (_cargoZone && _cargoZone.Contains(item.transform.position)) continue;
                var to = item.transform.position - transform.position; to.y = 0f;
                float d = to.sqrMagnitude * (Vector3.Dot(to.normalized, transform.forward) > 0.3f ? 0.6f : 1f);
                if (d < bestD) { bestD = d; best = item; }
            }
            return best;
        }

        void Hint(string text) => _events?.Publish(new HintMessage(text));
        void Handled(CargoItem item, bool taken) => _events?.Publish(new CargoHandled(item.itemId, item.transform.position, taken));

        /// <summary>Сбросить состояние (debug-перезапуск).</summary>
        public void ForceReset()
        {
            if (IsHarnessed) _cart.Detach(false);
            if (Carried) { Carried.Release(transform.position + Vector3.up, Quaternion.identity, true); Carried = null; }
        }

        public float CartSpeed => _cartPhysics ? _cartPhysics.ForwardSpeed : 0f;
    }
}
