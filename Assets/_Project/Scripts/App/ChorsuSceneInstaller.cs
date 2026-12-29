using Posht.Audio;
using Posht.Core;
using Posht.Core.Boot;
using Posht.Core.Events;
using Posht.DevTools;
using Posht.Gameplay.Cart;
using Posht.Gameplay.Items;
using Posht.Gameplay.NPC;
using Posht.Gameplay.Player;
using Posht.Graphics;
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
        [SerializeField] CharacterAnimatorDriver playerAnimator;
        [SerializeField] PoshtShouter posht;
        [SerializeField] PlayerCartController cartController;
        [SerializeField] Transform playerHead;
        [SerializeField] Camera mainCamera;
        [Header("Тачка и товар")]
        [SerializeField] CartPhysics cart;
        [SerializeField] CargoItem[] initialCargo;
        [SerializeField] Posht.Gameplay.World.PigeonFlock[] pigeonFlocks;
        [SerializeField] CartDeliveryZone deliveryZone;
        [Header("Мир")]
        [SerializeField] NpcDirector npcDirector;
        [Header("UI и отладка")]
        [SerializeField] MobileHud hud;
        [SerializeField] TouchLookArea touchLook;
        [SerializeField] PhysicsDebugOverlay debugOverlay;
        [Tooltip("Небо, время суток, пар/дым, пятна-тени (ставит ChorsuAtmosphereDresser)")]
        [SerializeField] Atmosphere atmosphere;

        /// <summary>Кисти на ручке тачки: ± от центра хвата (ширина плеч).</summary>
        const float GripHalfWidth = 0.24f;

        public PlayerCartController CartController => cartController;
        public MobileHud Hud => hud;
        public BazaarLife Life { get; private set; }
        public CartPhysics Cart => cart;
        public CargoItem[] InitialCargo => initialCargo;
        /// <summary>Транспорт на базаре (Фаза 7): ишак и микровэн.</summary>
        public ChorsuRiding Riding { get; private set; }
        FootContext _footContext;
        public FootContext FootContext => _footContext;
        /// <summary>Заказы (Ф9): продавец → доставка → оплата → итог.</summary>
        public ChorsuOrders Orders { get; private set; }
        /// <summary>Машины на улицах вокруг базара (ночь Ф9, п.4).</summary>
        public StreetTraffic Traffic { get; private set; }
        /// <summary>Ночь Ф9, п.5: торг за заказ, реплики толпы, бьющиеся дыни.</summary>
        public OrderHaggle Haggle { get; private set; }
        public CrowdLines Crowd { get; private set; }
        public MelonSmash Smash { get; private set; }
        public Atmosphere Atmosphere => atmosphere;
        /// <summary>v4: меню, фото, своя лавка, соперник, праздники, портрет говорящего, награда.</summary>
        public GameMenu Menu { get; private set; }
        public PhotoMode Photo { get; private set; }
        public MyStall Stall { get; private set; }
        public StallBuyers Buyers { get; private set; }
        public CareerMode Career { get; private set; }
        public Rival Rival { get; private set; }
        public Festival Festival { get; private set; }
        public StreetPlaces Places { get; private set; }
        public RewardFx Reward { get; private set; }
        /// <summary>Поездка на метро и парк «Анхор» у второй станции.</summary>
        public SeatView Seat { get; private set; }
        public MetroRide Metro { get; private set; }
        public ParkLife Park { get; private set; }
        /// <summary>Мини-игры у огня и постоянные знакомые с поручениями.</summary>
        public Cooking Cook { get; private set; }
        public Personas Friends { get; private set; }
        /// <summary>Год на Чорсу: календарь, дела сезона, следы и скользкие дороги.</summary>
        public YearMode Year { get; private set; }
        public SeasonWorld Ground { get; private set; }
        public SeasonWear Wear { get; private set; }

        EventBus _events;
        System.IDisposable _pigeonSub;

        void OnDestroy() => _pigeonSub?.Dispose(); // шина глобальная (Boot), сцена — нет

        void Awake()
        {
            PerfOverlay.TierName ??= () => GraphicsProfileService.Current ? GraphicsProfileService.Current.tier.ToString() : "—";
            var boot = GameBootstrap.EnsureExists();
            EventBus events = boot.Events;
            _events = events;

            // Звук — первым: петли и голоса заводятся уже при сборке мест. Слышим головой героя, пока камера рядом с ним; в съёмке и на заставке — самой камерой
            Sound.Install(mainCamera, () => playerHead && playerHead.gameObject.activeInHierarchy && (playerHead.position - mainCamera.transform.position).sqrMagnitude < 100f ? playerHead.position : null);

            // Графический профиль (этап 10): до запуска толпы — от него зависит размер пула NPC
            GraphicsTweaks.Enabled = !AutoRun.On;
            var gfx = GraphicsProfileService.ApplyStart();
            ApplyCrowdBudget(gfx);
            Posht.Riding.SsaoGuard.SetUserOff(!GraphicsTweaks.On(GraphicsTweak.Ssao, true));

            // Игрок
            playerInput.AddLookSource(touchLook);
            playerMotor.Init(playerInput, mainCamera.transform);
            playerCamera.Init(playerInput, playerMotor);
            posht.Init(events);
            // голуби в радиусе крика взлетают (стайки проставляет генератор)
            if (pigeonFlocks != null && pigeonFlocks.Length > 0)
                _pigeonSub = events.Subscribe<PoshtShouted>(e =>
                {
                    foreach (var f in pigeonFlocks)
                        if (f && (f.transform.position - e.Position).sqrMagnitude < (e.Radius * 2f) * (e.Radius * 2f)) f.Scare(e.Position);
                });

            // Тачка и товар
            var harness = cart.GetComponent<CartHarness>();
            var cargoZone = cart.GetComponent<CartCargoZone>();
            cartController.Init(events, harness);
            playerCamera.SetWideFraming(() => cartController.IsHarnessed);
            if (playerAnimator)
            {
                var cartT = cart.transform;
                playerAnimator.Init(playerMotor, () => cartController.IsHarnessed, () => cartController.Carried != null,
                    () => cartController.IsHarnessed
                        ? (cartT.TransformPoint(new Vector3(-GripHalfWidth, harness.gripLocal.y, harness.gripLocal.z)),
                           cartT.TransformPoint(new Vector3(GripHalfWidth, harness.gripLocal.y, harness.gripLocal.z)))
                        : null);
            }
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
                    case PlayerButton.Action: if (_footContext) _footContext.Press(); else cartController.Interact(); break;
                    case PlayerButton.Posht: posht.TryShout(); break;
                    case PlayerButton.Photo: if (Photo) Photo.Open(); break;
                }
            };

            // Мир, UI, отладка
            npcDirector.Init(events, playerMotor.transform);
            hud.Init(events, playerHead, mainCamera, playerMotor.transform, () => cargoZone.Count());
            hud.GraphicsTapped -= CycleGraphics;
            hud.GraphicsTapped += CycleGraphics;
            debugOverlay.Register(cart);

            // Транспорт (Фаза 7): ишак у фруктовых рядов, микровэн у оптовки
            Riding = ChorsuRiding.Install(events, mainCamera, playerInput, playerMotor, cartController, playerCamera, hud);

            // Управление (2026-12-13): одна контекстная ГЛАВНАЯ пешком, стик под пальцем — по настройке «Управление»
            _footContext = gameObject.AddComponent<FootContext>();
            _footContext.Init(cartController, hud, Riding ? Riding.Ride : null);
            Posht.Riding.Feel.RegisterAll();
            hud.SetFloatingStick(Posht.Riding.Feel.Controls.floatingStick);

            // Заказы (Ф9): старая зона доставки у Саид-аки больше не нужна — сдачу считает ChorsuOrders
            deliveryZone.enabled = false;
            Traffic = StreetTraffic.Install(events, 0, 0, 3); // по дорогам ездят маршрутки «Карвон», вечером с фарами; Матиз и Кобальт убраны (20.12)
            CargoSkins.Install();   // груз на тачке: ящики, мешки, посуда, шёлк
            Orders = ChorsuOrders.Install(events, cart, initialCargo, cartController, Riding, npcDirector, hud);
            if (Orders) Haggle = OrderHaggle.Install(Orders);
            FirstMinuteTutorial.Install(events, hud, playerMotor.transform, Orders);
            Life = BazaarLife.Install(events, hud, mainCamera, npcDirector, playerMotor.transform, cartController, Orders);
            HallDressing.Install(mainCamera, playerMotor.transform, npcDirector, atmosphere ? atmosphere.smokeMat : null);
            RowLife.Install(mainCamera, npcDirector, () => hud.GameMinutes, atmosphere ? atmosphere.blobs : null);
            LodFadeFix.Apply();
            HallLife.Install(events, hud, mainCamera, playerMotor.transform);
            FaceDirector.Install(mainCamera, playerMotor.transform, playerHead, events);
            Crowd = CrowdLines.Install(events, hud);
            Smash = MelonSmash.Install(events, hud);
            foreach (var item in initialCargo) if (item && item.itemId == "melon") item.smashSpeed = 4.5f;
            // П2: транспорт за деньги — садиться можно только на свой (ишак ещё и на время учебного заказа)
            if (Riding && Orders) Riding.Ride.MountBlock = Orders.MountBlock;

            if (Orders)
            {
                SpeakerPortrait.Install(Orders);
                Reward = RewardFx.Install(Orders, hud);
                Stall = MyStall.Install(Orders, hud, events, playerMotor.transform, cart, cartController);
                Rival = Rival.Install(Orders, events, npcDirector, cart, Life);
                TalkFocus.Install(Orders, playerMotor.transform);
            }
            Photo = PhotoMode.Install(this, events, mainCamera, playerMotor.transform);
            Menu = GameMenu.Install(this, playerInput, mainCamera);
            Festival = Festival.Install(hud, events, playerMotor.transform, mainCamera, atmosphere);
            Places = StreetPlaces.Install(hud, events, playerMotor.transform, mainCamera, Orders, atmosphere ? atmosphere.smokeMat : null);
            if (hud) DayShift.Install(mainCamera, () => hud.GameMinutes, npcDirector, atmosphere ? atmosphere.blobs : null);
            Seat = SeatView.Install(mainCamera, playerInput, playerMotor, playerCamera);
            Park = ParkLife.Install(playerMotor.transform, Seat, _footContext, events, hud);
            Metro = MetroRide.Install(MetroStation.Install(mainCamera, events, playerMotor.transform), Seat, _footContext, events, playerMotor.transform, cartController, Park);
            FineProps.Install(mainCamera, atmosphere);
            Cook = Cooking.Install(mainCamera, atmosphere, playerMotor.transform, Seat, _footContext, events, Orders);
            Friends = Personas.Install(mainCamera, atmosphere, playerMotor.transform, Seat, _footContext, events, Orders, cartController, hud, Cook);
            if (Stall) Buyers = StallBuyers.Install(Stall, Orders, events, playerMotor.transform, cartController, hud, Seat, _footContext);
            if (Orders) Career = CareerMode.Install(Orders, Stall, Buyers, Rival, Friends, events, hud, playerMotor.transform, cartController, cart, npcDirector, Seat, _footContext, TalkCard.Install(Orders));
            LiveReflections.Install(mainCamera);
            HeatHaze.Install(mainCamera);

            // Графика: время суток по часам HUD, пятна-тени под людьми, тачкой, товаром и ишаком
            if (atmosphere)
            {
                Atmosphere.FixedSeason = AutoRun.FixedSeason;
                atmosphere.Init(mainCamera, () => Menu && Menu.SkyMinutes is { } sky ? sky : hud.GameMinutes);   // у заставки меню своё время суток
                FrostBreath.Install(mainCamera, playerHead, atmosphere);
                StormSound.Install(mainCamera, atmosphere, Riding && Riding.Van ? Riding.Van.transform : null);
                Ground = SeasonWorld.Install(mainCamera, atmosphere, playerMotor.transform, playerMotor, cart, Riding);
                Wear = SeasonWear.Install(mainCamera, atmosphere);
                Year = YearMode.Install(hud, events, Orders, Stall, playerMotor.transform, atmosphere);
                CityNight.Install(atmosphere.day, mainCamera);   // подсветка купола, порталов и Кукельдаша ночью
                Voice(events, harness);
                var blobs = atmosphere.blobs;
                if (blobs)
                {
                    blobs.Add(playerMotor.transform, 0.34f);
                    blobs.Add(cart.transform, 0.62f, 0.25f);
                    foreach (var item in initialCargo) if (item) blobs.Add(item.transform, 0.17f);
                    foreach (var npc in npcDirector.GetComponentsInChildren<MarketNpc>(true)) blobs.Add(npc.transform, 0.32f);
                    foreach (var a in FindObjectsByType<Animator>(FindObjectsInactive.Exclude))
                        if (a.transform != playerMotor.transform && !a.transform.IsChildOf(playerMotor.transform)) blobs.Add(a.transform, 0.32f);
                    if (Riding && Riding.Donkey) blobs.Add(Riding.Donkey.transform, 0.55f);
                }
            }
        }

        /// <summary>Озвучка (29.12): мир и пол, тачка и товар, люди, места, события игры. После метро, праздников и погоды — на них она опирается.</summary>
        void Voice(EventBus events, CartHarness harness)
        {
            if (!Sound.On || !hud) return;
            var world = Soundscape.Install(mainCamera, atmosphere, playerMotor.transform, playerMotor, Riding && Riding.Van ? Riding.Van.transform : null, () => hud.GameMinutes, () => Riding && Riding.Ride && Riding.Ride.Riding != null);
            CartSound.Install(events, harness, playerMotor.transform);
            PeopleSound.Install(events, npcDirector, playerHead);
            PlaceSounds.Install(() => OrderUi.AnyOffer);
            GameSound.Install(events, Orders, atmosphere);
            if (!world) return;
            Posht.Riding.RideSound.Road = world.Road;
            Posht.Riding.RideSound.Wet = () => world.Wet;
        }

        void ApplyCrowdBudget(GraphicsProfile p)
        {
            if (!p || !npcDirector) return;
            float k = GraphicsTweaks.Value(GraphicsTweak.Crowd, 1f);
            npcDirector.ApplyBudget(Mathf.RoundToInt(p.npcPoolSize * Mathf.Max(1f, k)), Mathf.RoundToInt(p.npcMaxActive * k), p.npcActiveRadius, p.npcNearLogicRadius, p.npcFarLogicHz, p.npcAnimatorDistance);
        }

        /// <summary>F6 или касание инфо-строки HUD — следующий графический профиль (LOW → MEDIUM → HIGH → ULTRA на ПК), выбор запоминается.</summary>
        public void CycleGraphics()
        {
            var config = GraphicsConfig.Load();
            if (!config) return;
            var tier = GraphicsProfileService.Current ? GraphicsProfileService.Current.tier : GraphicsTier.High;
            var next = (GraphicsTier)(((int)tier + 1) % GraphicsConfig.TierCount(Application.isMobilePlatform));
            SetGraphics(next);
            _events?.Publish(new HintMessage($"Графика: {next.ToString().ToUpperInvariant()}"));
        }

        /// <summary>Готовое качество целиком: свои поправки игрока сбрасываются.</summary>
        public void SetGraphics(GraphicsTier tier)
        {
            GraphicsTweaks.Clear();
            var config = GraphicsConfig.Load();
            if (config) ApplyGraphics(config.Get(tier), true);
        }

        /// <summary>Поправили один пункт — тот же профиль заново, уже с поправкой.</summary>
        public void ReapplyGraphics()
        {
            if (GraphicsProfileService.Current) ApplyGraphics(GraphicsProfileService.Current, false);
            GamePrefs.Save();
        }

        void ApplyGraphics(GraphicsProfile p, bool remember)
        {
            ApplyCrowdBudget(GraphicsProfileService.Apply(p, remember));
            if (npcDirector) npcDirector.GrowPool(Mathf.RoundToInt(p.npcMaxActive * GraphicsTweaks.Value(GraphicsTweak.Crowd, 1f)));
            ApplyCrowdBudget(p);                                                     // лимит — ещё раз, уже по новому пулу
            Posht.Riding.SsaoGuard.SetUserOff(!GraphicsTweaks.On(GraphicsTweak.Ssao, true));
        }

        void Update()
        {
            var kb = UnityEngine.InputSystem.Keyboard.current;
            if (kb != null && kb.f6Key.wasPressedThisFrame) CycleGraphics();
            // F9 — время суток по кругу: утро → полдень → закат → ночь (отладка ночного освещения)
            if (kb != null && kb.f9Key.wasPressedThisFrame && hud)
            {
                float now = hud.GameMinutes;
                float next = now < 11 * 60 ? 13 * 60 : now < 18 * 60 ? 19 * 60 + 20 : now < 20 * 60 ? 21 * 60 + 15 : 7 * 60 + 30;
                hud.SetGameMinutes(next);
                _events?.Publish(new HintMessage($"Время: {(int)next / 60:00}:{(int)next % 60:00}"));
            }
            // F7 — ливень вкл/выкл (отладка погоды), повторно — снова по расписанию (тучи уходят, земля сохнет)
            if (kb != null && kb.f7Key.wasPressedThisFrame && atmosphere)
            {
                var w = atmosphere.Weather;
                w.Forced = w.Forced == true ? (bool?)null : true;
                _events?.Publish(new HintMessage(w.Forced == true ? "Погода: ливень" : "Погода: по расписанию"));
            }
        }
    }
}
