using Posht.Gameplay.Cart;
using Posht.Gameplay.Player;
using Posht.Riding;
using Posht.UI;
using UnityEngine;

namespace Posht.App
{
    /// <summary>
    /// Действие места: «В ПОЕЗД», «ПРОКАТИТЬСЯ», «ЛЕПИТЬ». Место само решает, предлагать ли его сейчас (см. <see cref="FootContext.Uses"/>).
    /// Modal — игрок сидит или занят: кнопка принадлежит только этому месту.
    /// </summary>
    public readonly struct FootUse
    {
        public readonly string Label; public readonly GameIcon Icon; public readonly System.Action Do; public readonly bool Modal, Blocked;
        public FootUse(string label, GameIcon icon, System.Action act, bool modal = false, bool blocked = false) { Label = label; Icon = icon; Do = act; Modal = modal; Blocked = blocked; }
    }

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
        /// <summary>Места, которые могут занять кнопку: первое, вернувшее действие, и показывается.</summary>
        public readonly System.Collections.Generic.List<System.Func<FootUse?>> Uses = new();
        FootUse _use;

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
            if (_hud) _hud.SetAction(Current == FootAction.Use ? _use.Label : FootContextLogic.Label(Current, _mountText), Current == FootAction.Use ? _use.Icon : IconOf(Current),
                                     Current == FootAction.MountBlocked || (Current == FootAction.Use && _use.Blocked));
        }

        FootAction Evaluate()
        {
            _mountText = null;
            FootUse? use = null;
            foreach (var u in Uses) if ((use = u()) != null) break;
            if (use is { Modal: true }) { _use = use.Value; return FootAction.Use; }
            var a = Usual();
            if (use == null || a is not (FootAction.None or FootAction.Take or FootAction.Harness)) return a;   // руки заняты или рядом транспорт
            _use = use.Value;
            return FootAction.Use;
        }

        FootAction Usual()
        {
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
                case FootAction.Use:
                    if (!_use.Blocked) _use.Do();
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
