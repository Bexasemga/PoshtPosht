using Posht.Core.Events;
using Posht.Gameplay.Cart;
using Posht.Gameplay.Player;
using Posht.Riding;
using Posht.UI;
using Unity.Cinemachine;
using UnityEngine;

namespace Posht.App
{
    /// <summary>
    /// Транспорт на базаре (Фаза 7): ездовой ишак у входа во фруктовые ряды и микровэн на улице у оптовки.
    /// Пешком всё как раньше — Cinemachine-камера, ввод базара, тачка, HUD. Сел — тачка отпущена, ввод базара и
    /// CinemachineBrain выключены, работает RideCamera и кнопки езды; слез — всё обратно, Cinemachine-камера
    /// подхватывает вид с того места, где была камера езды (без рывка).
    /// Ставится кодом из ChorsuSceneInstaller (модели — Resources/Riding/RideAssets), сцену не трогает.
    /// </summary>
    public sealed class ChorsuRiding : MonoBehaviour
    {
        /// <summary>Ишак — у западного пандуса фруктовых рядов, мордой к улице на юг.</summary>
        public static readonly Vector3 DonkeyPos = new(40.5f, 0f, 60f);
        public const float DonkeyYaw = 180f;
        /// <summary>Микровэн — на улице между оптовкой и куполом, носом на юг (ряды тканей — справа впереди).</summary>
        public static readonly Vector3 VanPos = new(-38f, 0.05f, 78f);
        public const float VanYaw = 180f;

        public static ChorsuRiding Current { get; private set; }

        RideController _ride;
        RideCamera _rideCam;
        RideTouchControls _ui;
        PlayerInputReader _input;
        PlayerCartController _cart;
        CinemachineBrain _brain;
        CinemachineCamera _vcam;
        CanvasGroup _hudGroup;
        EventBus _events;
        Transform _player;

        public RideController Ride => _ride;
        public DonkeyMount Donkey { get; private set; }
        public CarMount Van { get; private set; }

        public static ChorsuRiding Install(EventBus events, Camera mainCamera, PlayerInputReader input, PlayerMotor motor,
                                           PlayerCartController cart, PlayerCameraController playerCamera, MobileHud hud)
        {
            var assets = RideAssets.Load();
            if (!assets) { Debug.LogWarning("[ChorsuRiding] нет Resources/Riding/RideAssets — транспорта на базаре не будет"); return null; }
            Feel.RegisterAll();
            ProcAudio.Warm();
            var go = new GameObject("[ChorsuRiding]");
            var r = go.AddComponent<ChorsuRiding>();
            r._events = events;
            r._input = input;
            r._cart = cart;
            r._player = motor.transform;
            r._brain = mainCamera.GetComponent<CinemachineBrain>();
            r._vcam = playerCamera ? playerCamera.GetComponent<CinemachineCamera>() : null;
            if (hud) r._hudGroup = hud.GetComponent<CanvasGroup>() ? hud.GetComponent<CanvasGroup>() : hud.gameObject.AddComponent<CanvasGroup>();

            r._rideCam = mainCamera.gameObject.AddComponent<RideCamera>();
            r._rideCam.enabled = false; // пешком камерой правит Cinemachine
            r._ui = RideTouchControls.Create(go.transform);
            r._ui.SetMinimal(true);

            r._ride = go.AddComponent<RideController>();
            r._ride.FootOnRideCamera = false;
            r._ride.Init(motor.transform, r._rideCam, r._ui);
            r._ride.CanMountNow = () => cart == null || cart.Carried == null; // с товаром в руках не садимся
            r._ride.Mounted += r.OnMounted;
            r._ride.Dismounted += r.OnDismounted;

            r.Donkey = DonkeyFactory.Spawn(assets.DonkeyModel, DonkeyPos, DonkeyYaw, r._rideCam, r._ui, go.transform);
            r._ride.AddVehicle(r.Donkey);
            if (assets.MinivanModel)
            {
                r.Van = CarFactory.Spawn(assets.MinivanModel, assets.CarGlass, VanPos, VanYaw, r._rideCam, r._ui);
                r.Van.transform.SetParent(go.transform, true);
                r._ride.AddVehicle(r.Van);
            }
            RideEvents.Honk += r.OnHonk;
            return r;
        }

        void Awake() => Current = this;

        void OnDestroy()
        {
            RideEvents.Honk -= OnHonk;
            if (Current == this) Current = null;
        }

        /// <summary>«Иа!»/гудок — для толпы базара это то же «Пошт!»: люди оборачиваются и уступают дорогу.</summary>
        void OnHonk(Vector3 pos, float radius, Transform source) =>
            _events?.Publish(new PoshtShouted(pos, source ? source.forward : Vector3.forward, radius));

        void OnMounted(IMountable v)
        {
            if (_cart && _cart.IsHarnessed) _cart.ToggleHarness(); // тачку отпускаем — она остаётся на месте
            if (_input) _input.enabled = false;
            if (_cart) _cart.enabled = false;
            if (_brain) _brain.enabled = false;
            if (_hudGroup) { _hudGroup.alpha = 0f; _hudGroup.blocksRaycasts = false; _hudGroup.interactable = false; }
            _ui.SetMinimal(false);
        }

        void OnDismounted(IMountable v)
        {
            var camT = _rideCam.transform;
            var pos = camT.position;
            var rot = camT.rotation;
            _rideCam.SetTarget(null);
            _rideCam.enabled = false;
            _ui.SetMinimal(true);
            if (_input) _input.enabled = true;
            if (_cart) _cart.enabled = true;
            if (_hudGroup) { _hudGroup.alpha = 1f; _hudGroup.blocksRaycasts = true; _hudGroup.interactable = true; }
            if (_vcam) _vcam.ForceCameraPosition(pos, rot); // Cinemachine продолжает с места камеры езды
            if (_brain) _brain.enabled = true;
        }
    }
}
