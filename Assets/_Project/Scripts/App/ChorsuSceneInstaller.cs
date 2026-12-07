using Posht.Core.Boot;
using Posht.Core.Events;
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
        [SerializeField] PlayerInputReader playerInput;
        [SerializeField] PlayerMotor playerMotor;
        [SerializeField] PlayerCameraController playerCamera;
        [SerializeField] Camera mainCamera;
        [SerializeField] MobileHud hud;
        [SerializeField] TouchLookArea touchLook;

        void Awake()
        {
            var boot = GameBootstrap.EnsureExists();
            EventBus events = boot.Events;

            playerInput.AddLookSource(touchLook);
            playerInput.ButtonPressed += b => events.Publish(new PlayerButtonPressed(b));
            playerMotor.Init(playerInput, mainCamera.transform);
            playerCamera.Init(playerInput, playerMotor);
            hud.Init(events);
        }
    }
}
