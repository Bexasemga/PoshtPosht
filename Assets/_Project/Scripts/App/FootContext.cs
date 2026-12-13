using Posht.Gameplay.Cart;
using Posht.Gameplay.Player;
using Posht.Riding;
using Posht.UI;
using UnityEngine;

namespace Posht.App
{
    /// <summary>
    /// Контекстная ГЛАВНАЯ кнопка пешком на базаре (E / Пробел / экранная «ДЕЙСТВИЕ»): одна кнопка вместо
    /// «Действие», «Тачка» и «Сесть». Каждый кадр выбирает действие (<see cref="FootContextLogic"/>) и пишет его на кнопку;
    /// по нажатию — делает. Ставит ChorsuSceneInstaller.
    /// </summary>
    public sealed class FootContext : MonoBehaviour
    {
        /// <summary>После высадки нажатия ГЛАВНОЙ игнорируются столько секунд (то же нажатие не берёт тачку/товар).</summary>
        public const float AfterDismountPause = 0.3f;

        PlayerCartController _cart;
        MobileHud _hud;
        RideController _ride;
        float _pauseUntil;

        public FootAction Current { get; private set; }
        string _mountText;

        public void Init(PlayerCartController cart, MobileHud hud, RideController ride)
        {
            _cart = cart;
            _hud = hud;
            if (_ride) _ride.Dismounted -= OnDismounted;
            _ride = ride;
            if (_ride) _ride.Dismounted += OnDismounted;
        }

        void OnDestroy()
        {
            if (_ride) _ride.Dismounted -= OnDismounted;
        }

        void OnDismounted(IMountable _) => _pauseUntil = Time.unscaledTime + AfterDismountPause;

        void Update()
        {
            Current = Evaluate();
            if (_hud) _hud.SetAction(FootContextLogic.Label(Current, _mountText), IconOf(Current), Current == FootAction.MountBlocked);
        }

        FootAction Evaluate()
        {
            _mountText = null;
            if (!_cart) return FootAction.None;
            bool vehicleNear = false, canMount = false;
            if (_ride && _ride.Riding == null && _ride.MountCandidate(out canMount, out _mountText) != null) vehicleNear = true;
            return FootContextLogic.Choose(_cart.IsHarnessed, _cart.Carried, vehicleNear, canMount, _cart.AtCartHandles,
                                           !_cart.IsHarnessed && !_cart.Carried && !vehicleNear && _cart.CargoNearby());
        }

        /// <summary>Нажата ГЛАВНАЯ пешком.</summary>
        static Posht.UI.GameIcon IconOf(FootAction a) => a switch
        {
            FootAction.Release => Posht.UI.GameIcon.Release,
            FootAction.Place => Posht.UI.GameIcon.Place,
            FootAction.Mount or FootAction.MountBlocked => Posht.UI.GameIcon.Mount,
            FootAction.Harness => Posht.UI.GameIcon.Cart,
            FootAction.Take => Posht.UI.GameIcon.Take,
            _ => Posht.UI.GameIcon.Action,
        };

        public void Press()
        {
            if (Time.unscaledTime < _pauseUntil || (_ride && _ride.Riding != null)) return;
            var action = Evaluate();
            switch (action)
            {
                case FootAction.Release:
                case FootAction.Harness:
                    _cart.ToggleHarness();
                    break;
                case FootAction.Mount:
                    _ride.TryMountNearest();
                    break;
                case FootAction.MountBlocked:
                    break; // причина уже написана на кнопке
                default:
                    _cart.Interact(); // взять / положить; «рядом нет товара» — подсказка
                    break;
            }
        }
    }
}
