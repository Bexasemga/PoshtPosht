using Posht.Core.Boot;
using Posht.Core.Events;
using Posht.DevTools;
using Posht.Gameplay.Cart;
using Posht.Gameplay.Items;
using Posht.Gameplay.NPC;
using Posht.Gameplay.Player;
using Posht.UI;
using UnityEngine;

namespace Posht.App
{
    /// <summary>
    /// Composition root сцены Chorsu (вариант A): берёт глобальные сервисы у GameBootstrap
    /// и явно раздаёт зависимости объектам сцены через Init(...). Ссылки проставляет генератор сцены.
    /// </summary>
    [DefaultExecutionOrder(-1000)]
    public sealed class ChorsuSceneInstaller : MonoBehaviour
    {
        [Header("Игрок")]
        [SerializeField] PlayerInputReader playerInput;
        [SerializeField] PlayerMotor playerMotor;
        [SerializeField] PlayerCameraController playerCamera;
        [SerializeField] PoshtShouter posht;
        [SerializeField] PlayerCartController cartController;
        [SerializeField] Transform playerHead;
        [SerializeField] Camera mainCamera;
        [Header("Тачка и товар")]
        [SerializeField] CartPhysics cart;
        [SerializeField] CargoItem[] initialCargo;
        [SerializeField] CartDeliveryZone deliveryZone;
        [Header("Мир")]
        [SerializeField] NpcStubSpawner npcSpawner;
        [Header("UI и отладка")]
        [SerializeField] MobileHud hud;
        [SerializeField] TouchLookArea touchLook;
        [SerializeField] PhysicsDebugOverlay debugOverlay;

        public PlayerCartController CartController => cartController;
        public CartPhysics Cart => cart;
        public CargoItem[] InitialCargo => initialCargo;

        void Awake()
        {
            var boot = GameBootstrap.EnsureExists();
            EventBus events = boot.Events;

            // Игрок
            playerInput.AddLookSource(touchLook);
            playerMotor.Init(playerInput, mainCamera.transform);
            playerCamera.Init(playerInput, playerMotor);
            posht.Init(events);

            // Тачка и товар
            var harness = cart.GetComponent<CartHarness>();
            var cargoZone = cart.GetComponent<CartCargoZone>();
            cartController.Init(events, harness);
            foreach (var item in initialCargo)
            {
                item.Init(events);
                cargoZone.Track(item);
            }
            deliveryZone.Init(events, cart);

            // Кнопки → действия
            playerInput.ButtonPressed += b =>
            {
                events.Publish(new PlayerButtonPressed(b));
                switch (b)
                {
                    case PlayerButton.Grab: cartController.ToggleHarness(); break;
                    case PlayerButton.Action: cartController.Interact(); break;
                    case PlayerButton.Posht: posht.TryShout(); break;
                }
            };

            // Мир, UI, отладка
            npcSpawner.Init(events);
            hud.Init(events, playerHead, mainCamera);
            debugOverlay.Register(cart);
        }
    }
}
