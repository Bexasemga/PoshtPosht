using Posht.Core;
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
        /// <summary>
        /// Микровэн — на улице между оптовкой (север) и рядами тканей (юг), носом на восток, к площади купола.
        /// Это желаемая точка: при старте <see cref="FindFreeSpot"/> ищет рядом свободное место (раньше машина вставала
        /// между столиками кафе и не могла тронуться).
        /// </summary>
        public static readonly Vector3 VanPos = new(-62f, 0.05f, 38f);
        public const float VanYaw = 90f;
        /// <summary>Микровэн «Карвон» временно убран из игры (20.12): на улицах только «Шаҳар»/«Ипак» (Матиз/Кобальт) из StreetTraffic. true — вернуть (модель и лавка на месте).</summary>
        public const bool VanEnabled = false;
        /// <summary>Сколько свободной дороги нужно перед машиной на старте, м.</summary>
        public const float VanFreePath = 45f;
        /// <summary>Где в итоге встал микровэн и сколько свободного пути перед ним (для smoke-отчёта).</summary>
        public Vector3 VanSpot { get; private set; }
        public float VanSpotPath { get; private set; }

        /// <summary>Чем может мешать машине: всё, кроме игрока, тачки и транспорта, груза, людей и триггеров.</summary>
        public static readonly int ObstacleMask = ~((1 << ProjectLayers.Player) | (1 << ProjectLayers.Cart) | (1 << ProjectLayers.Cargo)
                                                    | (1 << ProjectLayers.NPC) | (1 << ProjectLayers.Triggers) | (1 << 2));

        /// <summary>
        /// Ищет ближайшее к <paramref name="preferred"/> место на уровне улицы, где кузов (габариты + запас) ни с чем
        /// не пересекается и перед носом свободно <paramref name="needPath"/> м. Кольца по 2 м до 40 м, 4 направления
        /// (сначала желаемое). Ничего не нашлось — вернёт false и желаемую точку.
        /// </summary>
        public static bool FindFreeSpot(Vector3 preferred, float preferredYaw, float needPath, out Vector3 pos, out float yaw, out float freePath)
        {
            var half = new Vector3(0.95f, 0.75f, 2.4f);      // 1.6 × 1.9 × 4.2 м + запас по 15–30 см
            var castHalf = new Vector3(0.95f, 0.7f, 0.3f);
            float[] yaws = { preferredYaw, preferredYaw + 180f, preferredYaw + 90f, preferredYaw - 90f };
            for (float r = 0f; r <= 40f; r += 2f)
            {
                int steps = r < 0.1f ? 1 : Mathf.CeilToInt(2f * Mathf.PI * r / 2f);
                for (int i = 0; i < steps; i++)
                {
                    float a = i * Mathf.PI * 2f / steps;
                    var p = preferred + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * r;
                    if (!StreetLevel(p, out float y)) continue;
                    p.y = y;
                    foreach (var yw in yaws)
                    {
                        var rot = Quaternion.Euler(0f, yw, 0f);
                        if (Physics.CheckBox(p + Vector3.up * 1.05f, half, rot, ObstacleMask, QueryTriggerInteraction.Ignore)) continue;
                        var fwd = rot * Vector3.forward;
                        float free = Physics.BoxCast(p + Vector3.up * 1.0f + fwd * 2.1f, castHalf, fwd, out var hit, rot, needPath, ObstacleMask,
                                                     QueryTriggerInteraction.Ignore) ? hit.distance : needPath;
                        if (free < needPath || !StreetLevel(p + fwd * needPath, out _)) continue;
                        pos = p + Vector3.up * 0.05f; yaw = yw; freePath = free;
                        return true;
                    }
                }
            }
            pos = preferred; yaw = preferredYaw; freePath = 0f;
            return false;

            static bool StreetLevel(Vector3 at, out float y)
            {
                y = 0f;
                if (!Physics.Raycast(at + Vector3.up * 6f, Vector3.down, out var h, 8f, ObstacleMask, QueryTriggerInteraction.Ignore)) return false;
                y = h.point.y;
                return h.normal.y > 0.98f && h.point.y > -0.1f && h.point.y < 0.08f; // асфальт, не тротуар рядов (+0.15) и не платформа
            }
        }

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
        /// <summary>Тележка-арава за ишаком (куплена в лавке транспорта) — видна ли сейчас.</summary>
        public bool AravaAttached => _arava && _arava.activeSelf;
        GameObject _arava;

        /// <summary>
        /// Прицепить/убрать араву за ишаком. Только визуал (без своих коллайдеров и колёс): оглобли у плеч ишака,
        /// кузов позади. Физика ишака не меняется — упрощение Ф9, записано в отчёте.
        /// </summary>
        public void SetArava(bool on)
        {
            if (!Donkey) return;
            if (on && !_arava)
            {
                var assets = RideAssets.Load();
                if (!assets || !assets.ArbaModel) { Debug.LogWarning("[ChorsuRiding] нет модели аравы в RideAssets"); return; }
                _arava = Instantiate(assets.ArbaModel, Donkey.transform);
                _arava.name = "Arava";
                foreach (var c in _arava.GetComponentsInChildren<Collider>()) Destroy(c);
                // концы оглобель модели — z ≈ +2.05 м от оси колёс; ставим их к плечам ишака (z ≈ +0.35)
                _arava.transform.localPosition = new Vector3(0f, 0.1f, -1.7f);
                _arava.transform.localRotation = Quaternion.identity;
            }
            if (_arava) _arava.SetActive(on);
        }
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
            r._ride.MountByButton = false; // садятся контекстной ГЛАВНОЙ (FootContext)
            r._ride.Init(motor.transform, r._rideCam, r._ui);
            r._ride.CanMountNow = () => cart == null || cart.Carried == null; // с товаром в руках не садимся
            r._ride.Mounted += r.OnMounted;
            r._ride.Dismounted += r.OnDismounted;

            r.Donkey = DonkeyFactory.Spawn(assets.DonkeyModel, DonkeyPos, DonkeyYaw, r._rideCam, r._ui, go.transform);
            r._ride.AddVehicle(r.Donkey);
            if (VanEnabled && assets.MinivanModel)
            {
                r.Van = CarFactory.Spawn(assets.MinivanModel, assets.CarGlass, VanPos, VanYaw, r._rideCam, r._ui, assets.MinivanRig);
                r.Van.transform.SetParent(go.transform, true);
                r._ride.AddVehicle(r.Van);
            }
            RideEvents.Honk += r.OnHonk;
            return r;
        }

        void Awake() => Current = this;

        /// <summary>Коллайдеры сцены к этому моменту точно на месте — переставляем микровэн на свободное место.</summary>
        void Start()
        {
            if (!Van) return;
            bool found = FindFreeSpot(VanPos, VanYaw, VanFreePath, out var p, out float yaw, out float free);
            Van.GetComponent<ArcadeCar>().ResetTo(p, Quaternion.Euler(0f, yaw, 0f));
            Physics.SyncTransforms();
            VanSpot = p;
            VanSpotPath = free;
            if (!found) Debug.LogWarning($"[ChorsuRiding] не нашли свободного места для микровэна рядом с {VanPos} — стоит как есть");
        }

        void OnDestroy()
        {
            RideEvents.Honk -= OnHonk;
            if (_blendHooked) CinemachineCore.CameraUpdatedEvent.RemoveListener(OnBrainUpdated);
            if (Current == this) Current = null;
        }

        /// <summary>«Иа!»/гудок — для толпы базара это то же «Пошт!»: люди оборачиваются и уступают дорогу.</summary>
        void OnHonk(Vector3 pos, float radius, Transform source) =>
            _events?.Publish(new PoshtShouted(pos, source ? source.forward : Vector3.forward, radius));

        void OnMounted(IMountable v)
        {
            _blendT = -1f;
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
            if (_vcam) _vcam.ForceCameraPosition(pos, rot); // орбита Cinemachine поворачивается туда, где была камера езды
            if (_brain) _brain.enabled = true;
            // Орбита пешком (радиус ~4–5 м) не дотягивается до точки камеры езды — без перехода кадр прыгал на ~5 м.
            // Поэтому первые BlendSeconds камера плавно едет от позы камеры езды к позе Cinemachine.
            _blendFromPos = pos;
            _blendFromRot = rot;
            _blendT = 0f;
            if (!_blendHooked) { CinemachineCore.CameraUpdatedEvent.AddListener(OnBrainUpdated); _blendHooked = true; }
        }

        const float BlendSeconds = 0.8f;
        Vector3 _blendFromPos;
        Quaternion _blendFromRot;
        float _blendT = -1f;
        bool _blendHooked;

        /// <summary>После того как Cinemachine поставил камеру — смешать с позой камеры езды (переход после высадки).</summary>
        void OnBrainUpdated(CinemachineBrain brain)
        {
            if (_blendT < 0f || brain != _brain) return;
            // Кадр высадки бывает долгим (включается Cinemachine, ввод, HUD): с честным deltaTime за 2 кадра переход
            // проскакивал четверть пути (~1.5 м). Шаг ограничен 1/30 с — переход всегда идёт плавно, без скачка.
            _blendT += Mathf.Min(Time.unscaledDeltaTime, 1f / 30f) / BlendSeconds;
            if (_blendT >= 1f) { _blendT = -1f; return; }
            float k = Mathf.SmoothStep(0f, 1f, _blendT);
            var t = brain.transform;
            t.SetPositionAndRotation(Vector3.Lerp(_blendFromPos, t.position, k), Quaternion.Slerp(_blendFromRot, t.rotation, k));
        }
    }
}
