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

        Rigidbody _rb;
        Collider[] _colliders;
        EventBus _events;
        bool _intentionalDrop;

        /// <summary>0 — целый, 1 — испорчен.</summary>
        public float Damage { get; private set; }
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
            _rb.linearVelocity = Vector3.zero;
            _rb.angularVelocity = Vector3.zero;
            IsCarried = false;
            _intentionalDrop = placedByPlayer;
        }

        void OnCollisionEnter(Collision c)
        {
            if (c.gameObject.layer != ProjectLayers.Environment) return;
            if (c.relativeVelocity.magnitude > bruiseSpeed) Damage = Mathf.Min(1f, Damage + spillDamage * 0.5f);
            if (_intentionalDrop || IsSpilled) return;
            IsSpilled = true;
            Damage = Mathf.Min(1f, Damage + spillDamage);
            _events?.Publish(new CargoSpilled(itemId, transform.position));
        }

        void OnCollisionExit(Collision c)
        {
            // Положили на землю, потом снова подняли/погрузили — следующий удар о землю снова считается
            if (c.gameObject.layer == ProjectLayers.Cart) _intentionalDrop = false;
        }
    }
}
