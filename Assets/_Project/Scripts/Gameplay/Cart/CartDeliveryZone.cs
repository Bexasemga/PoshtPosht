using Posht.Core.Events;
using UnityEngine;

namespace Posht.Gameplay.Cart
{
    /// <summary>
    /// Зона доставки (прилавок Саид-аки на обучении). Когда тачка остановилась внутри — событие CartDelivered
    /// с числом товаров на тачке. Повторно срабатывает после выезда из зоны.
    /// </summary>
    public sealed class CartDeliveryZone : MonoBehaviour
    {
        public Vector3 size = new(4f, 3f, 4f);
        public float stopSpeed = 0.4f;
        public int expected = 6;

        EventBus _events;
        CartPhysics _cart;
        CartCargoZone _cargo;
        bool _reported;

        public void Init(EventBus events, CartPhysics cart)
        {
            _events = events;
            _cart = cart;
            _cargo = cart.GetComponent<CartCargoZone>();
        }

        public bool ContainsCart => _cart && new Bounds(transform.position + Vector3.up * size.y / 2, size).Contains(_cart.transform.position);

        void Update()
        {
            if (!_cart) return;
            bool inside = ContainsCart;
            if (!inside) { _reported = false; return; }
            if (_reported || _cart.Body.linearVelocity.magnitude > stopSpeed) return;
            _reported = true;
            int n = _cargo.Count(out _, out int damaged);
            _events?.Publish(new CartDelivered(n, damaged));
            _events?.Publish(new HintMessage(n >= expected ? $"Доставлено {n} из {expected}. Молодец, ука!" : $"Доставлено {n} из {expected}"));
        }

        void OnDrawGizmos()
        {
            Gizmos.color = new Color(0.2f, 1f, 0.4f, 0.25f);
            Gizmos.DrawCube(transform.position + Vector3.up * size.y / 2, size);
        }
    }
}
