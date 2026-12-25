using Posht.Graphics;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Posht.App
{
    /// <summary>
    /// Разговор о заказе: пока карточка открыта и игрок стоит, дальний план мягко уходит в расфокус. Пошёл — резкость
    /// вернулась, чтобы не мешать смотреть под ноги. Только High/Ultra; в фоторежиме главнее его собственный фокус.
    /// </summary>
    public sealed class TalkFocus : MonoBehaviour
    {
        const float StillFor = 0.7f, StillSpeed = 0.25f;

        ChorsuOrders _orders;
        Transform _player;
        Volume _vol;
        Vector3 _last;
        float _still;

        public float Weight => _vol ? _vol.weight : 0f;

        public static TalkFocus Install(ChorsuOrders orders, Transform player)
        {
            var f = new GameObject("[TalkFocus]").AddComponent<TalkFocus>();
            f._orders = orders; f._player = player;
            var v = f._vol = f.gameObject.AddComponent<Volume>();
            v.isGlobal = true; v.priority = 60; v.weight = 0f;
            var prof = ScriptableObject.CreateInstance<VolumeProfile>();
            var d = prof.Add<DepthOfField>(true);
            d.mode.Override(DepthOfFieldMode.Gaussian);
            d.gaussianStart.Override(11f); d.gaussianEnd.Override(42f); d.gaussianMaxRadius.Override(1f); d.highQualitySampling.Override(true);
            v.profile = prof; v.enabled = false;
            return f;
        }

        void LateUpdate()
        {
            if (!_player || !_orders) return;
            float dt = Time.unscaledDeltaTime;
            var p = _player.position;
            float speed = dt > 1e-5f ? (p - _last).magnitude / dt : 0f;
            _last = p;
            _still = speed < StillSpeed ? _still + dt : 0f;
            var prof = GraphicsProfileService.Current;
            bool on = prof && prof.tier >= Posht.Graphics.GraphicsTier.High && (_orders.Ui && _orders.Ui.OfferVisible || Personas.Current && Personas.Current.Talking || TalkCard.Current && TalkCard.Current.Talking) && _still > StillFor
                      && !(GameMenu.Current && GameMenu.Current.TitleVisible);
            _vol.weight = Mathf.MoveTowards(_vol.weight, on ? 1f : 0f, dt * (on ? 1.6f : 3.5f));
            _vol.enabled = _vol.weight > 0.001f;
        }
    }
}
