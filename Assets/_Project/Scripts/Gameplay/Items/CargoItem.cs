using Posht.Core;
using Posht.Core.Events;
using UnityEngine;

namespace Posht.Gameplay.Items
{
    /// <summary>
    /// Физический товар (дыня, ящик, мешок): отдельный Rigidbody, который лежит на тачке и реально падает.
    /// Удар о землю после падения = «пролил» (событие CargoSpilled) и повреждение (−свежесть/−цена, используется с M3).
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    public sealed class CargoItem : MonoBehaviour
    {
        public string itemId = "melon";
        [Tooltip("Повреждение при падении на землю (0..1)")]
        public float spillDamage = 0.25f;
        [Tooltip("Скорость удара, после которой товар повреждается, м/с")]
        public float bruiseSpeed = 3.5f;
        [Header("Тряска в кузове")]
        [Tooltip("Удар о тачку/соседний товар сильнее этой скорости мнёт товар, м/с. Шагом через бордюр — ниже порога")]
        public float jostleSpeed = 1.6f;
        [Tooltip("Повреждение за 1 м/с сверх порога")]
        public float jostleDamagePerMs = 0.06f;
        [Tooltip("Не чаще одного «синяка» за столько секунд (один удар даёт несколько контактов)")]
        public float jostleCooldown = 0.3f;
        float _lastJostle = -10f, _lastKnock = -10f;

        Rigidbody _rb;
        Collider[] _colliders;
        EventBus _events;
        bool _intentionalDrop;

        /// <summary>0 — целый, 1 — испорчен.</summary>
        public float Damage { get; private set; }
        /// <summary>Удар о землю с такой скоростью (м/с) — разбился (ночь Ф9). 0 — не бьётся; дыням ставит App/MelonSmash.</summary>
        public float smashSpeed;
        public bool IsSmashed { get; private set; }
        public bool IsCarried { get; private set; }
        /// <summary>Лежит на земле после падения (не положен игроком).</summary>
        public bool IsSpilled { get; private set; }
        public Rigidbody Body => _rb;
        public float Mass => _rb.mass;

        public void Init(EventBus events) => _events = events;

        void Awake()
        {
            _rb = GetComponent<Rigidbody>();
            _colliders = GetComponentsInChildren<Collider>();
        }

        /// <summary>Сброс состояния (debug-перезапуск трассы).</summary>
        public void ResetState()
        {
            Damage = 0f;
            IsSpilled = false;
            IsSmashed = false;
            _intentionalDrop = false;
        }

        public void PickUp(Transform hands)
        {
            IsCarried = true;
            IsSpilled = false;
            _rb.isKinematic = true;
            foreach (var c in _colliders) c.enabled = false;
            transform.SetParent(hands, false);
            transform.localPosition = Vector3.zero;
            transform.localRotation = Quaternion.identity;
        }

        /// <summary>Отпустить в точке. placedByPlayer = true: касание земли не считается «пролил».</summary>
        public void Release(Vector3 position, Quaternion rotation, bool placedByPlayer)
        {
            transform.SetParent(null, true);
            transform.SetPositionAndRotation(position, rotation);
            foreach (var c in _colliders) c.enabled = true;
            _rb.isKinematic = false;
            // и позу тела тоже: иначе интерполяция Rigidbody в ближайшем кадре вернёт предмет туда, где он был до PickUp
            _rb.position = position;
            _rb.rotation = rotation;
            _rb.linearVelocity = Vector3.zero;
            _rb.angularVelocity = Vector3.zero;
            IsCarried = false;
            _intentionalDrop = placedByPlayer;
        }

        void OnCollisionEnter(Collision c)
        {
            int layer = c.gameObject.layer;
            float v = c.relativeVelocity.magnitude;
            bool cart = layer == ProjectLayers.Cart || layer == ProjectLayers.Cargo;
            if (v > 0.3f && !IsCarried && Time.time - _lastKnock > 0.09f)
            {
                _lastKnock = Time.time;
                _events?.Publish(new CargoKnocked(itemId, transform.position, v, cart));
            }
            if (cart) { Jostle(c); return; }
            if (layer != ProjectLayers.Environment) return;
            if (v > bruiseSpeed) Damage = Mathf.Min(1f, Damage + spillDamage * 0.5f);
            if (_intentionalDrop) return;
            if (!IsSpilled)
            {
                IsSpilled = true;
                Damage = Mathf.Min(1f, Damage + spillDamage);
                _events?.Publish(new CargoSpilled(itemId, transform.position));
            }
            if (smashSpeed > 0f && !IsSmashed && !IsCarried && v >= smashSpeed)
            {
                IsSmashed = true;
                Damage = 1f;
                _events?.Publish(new CargoSmashed(itemId, transform.position, v));
                gameObject.SetActive(false); // вернёт новый заказ (ChorsuOrders.Accept)
            }
        }

        /// <summary>Удар в кузове: товар не выпал, но помялся (вариант «В»: высокие борта + цена за тряску).</summary>
        void Jostle(Collision c)
        {
            if (IsCarried) return;
            float v = c.relativeVelocity.magnitude;
            if (v <= jostleSpeed || Time.time - _lastJostle < jostleCooldown) return;
            _lastJostle = Time.time;
            Damage = Mathf.Min(1f, Damage + (v - jostleSpeed) * jostleDamagePerMs);
            _events?.Publish(new CargoBruised(itemId, transform.position, Damage));
        }

        void OnCollisionExit(Collision c)
        {
            // Положили на землю, потом снова подняли/погрузили — следующий удар о землю снова считается
            if (c.gameObject.layer == ProjectLayers.Cart) _intentionalDrop = false;
        }
    }
}
