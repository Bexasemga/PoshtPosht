# POSHT-POSHT! Chorsu — заметки для разработки

Мобильная 3D-игра (Unity, URP) про торговлю на базаре Чорсу, Ташкент. Полный дизайн-бриф — у продюсера;
этапы M0–M8, после каждого — стоп и отчёт. История этапов — в `DEVLOG.md`.

## Окружение
- Unity **6000.6.12f1** (Mac: `~/Downloads/6000.6.12f1/Unity.app/Contents/MacOS/Unity`), URP 17.6, Input System 1.20 (только новый ввод).
- Пакеты (ставятся `Tools/Posht/Setup/Install Packages`, не правкой manifest.json руками):
  Cinemachine 6.6 (наследник CM3, namespace `Unity.Cinemachine`), ProBuilder 6.1, AI Navigation 2.0, Localization 1.5, Test Framework 1.8.
  TextMeshPro входит в `com.unity.ugui` 2.x. Unity Version Control (collab-proxy) удалён — используем git.
- Git + Git LFS, ветка `main`, remote GitHub `Bexasemga/PoshtPosht` (private). Коммит+пуш после каждого объёмного шага. LFS-маски в `.gitattributes`.

## Команды (batchmode, редактор должен быть ЗАКРЫТ)
```zsh
u=~/Downloads/6000.6.12f1/Unity.app/Contents/MacOS/Unity
# Тесты (PlayMode — только с графикой, без -nographics)
$u -batchmode -projectPath . -runTests -testPlatform EditMode -testResults results.xml -logFile test.log
$u -batchmode -projectPath . -runTests -testPlatform PlayMode -testResults results_pm.xml -logFile test_pm.log
# Генерация сцен Boot и Chorsu
$u -batchmode -nographics -quit -projectPath . -executeMethod Posht.EditorTools.Generators.ChorsuSceneGenerator.GenerateAll -logFile gen.log
# Отражения (нужна графика): Posht.EditorTools.Generators.ChorsuLightingSetup.BakeReflectionsInScene
# Полигон езды отдельно: Posht.EditorTools.Generators.RidingLabGenerator.Generate (входит в GenerateAll)
# Автопрогон полигона: собранная игра с аргументом -ridesmoke → ~/Library/Application Support/com.posht.chorsu/ride_smoke.md + ride_smoke/*.png
# Скриншоты: Posht.EditorTools.Tools.SceneCapture.Capture
# Сборки: Posht.EditorTools.Tools.DesktopBuilder.BuildMacBatch / -buildTarget Android ... AndroidBuilder.BuildBatch
```
Аудит производительности (Фаза 0) — `Docs/AUDIT_F0.md`; текущий план работ — `Docs/PROMPT_v2_Riding_FPV_Performance.txt`.

## Структура
```
Assets/_Project/
  Scripts/Core          Posht.Core          — без игровой логики: EventBus, GameBootstrap (composition root), ProjectLayers, SceneNames
  Scripts/Gameplay/<M>  Posht.Gameplay.<M>  — по модулю на папку (Player, Cart, Items, Stall, Haggle, Economy, NPC, Reputation, Mentor, PhotoMode, World)
  Scripts/UI            Posht.UI            — HUD (uGUI), экранные контролы
  Scripts/App           Posht.App           — SceneInstaller'ы: composition root сцен, знает все модули
  Scripts/DevTools      Posht.DevTools      — отладочные штуки (DebugFlyCamera), не игровая логика
  Scripts/Editor        Posht.Editor        — Setup/ (пакеты, настройки), Generators/ (сцены), Tools/
  Tests/EditMode        Posht.Tests.EditMode
  Tests/PlayMode        Posht.Tests.PlayMode — мотор в настоящей физике + smoke-тест сцены Chorsu
  Data, Art/{Models,Materials,Textures,VFX}, Audio, Prefabs, Scenes
Assets/Settings         — URP-ассеты из шаблона (PC_/Mobile_RPAsset). Не переносить: на них ссылаются Graphics/Quality.
```
- **asmdef создаётся вместе с первым скриптом модуля** (пустой asmdef даёт предупреждение при каждой компиляции). Пустые папки держит файл `.keep`.
- Gameplay-модули зависят от `Posht.Core`; друг от друга — только по необходимости и без циклов. Экономика/торг/репутация — чистый C# (`noEngineReferences` где возможно), MonoBehaviour — тонкий слой.

## Соглашения
- 1 unit = 1 м, +Z = вперёд/север, pivot у основания. Именование ассетов: `SM_ M_ T_ P_ VFX_`, greybox-материалы `M_GB_*`.
- **Сцены генерируются кодом.** `Chorsu.unity` и `Boot.unity` — производные: ручные правки теряются при `Tools/Posht/Generate Chorsu Scene`. Меняем `ChorsuGreyboxBuilder` (вся раскладка и коллайдеры — константы в начале файла) и `ChorsuArtDresser` (арт поверх greybox). Персонажи: `generate_characters.py` (ROSTER) + `generate_anims.py` → `export_assets.py -- characters anims`, затем `Tools/Posht/Art/Validate Characters + Showcase` (собирает `AC_Character.controller`). YAML сцен/префабов руками не редактируем.
- Генерация детерминирована (`System.Random(42)`), ассеты (материалы, меш купола) перезаписываются с сохранением GUID.
  Исключение — светильники палаток и брезент: их раздают в порядке `FindObjectsByType`, и каждая полная пересборка их тасует. Сцену, `Scenes/Chorsu/*`, `P_Cart`, `P_MobileHud`, `PoshtInput.inputactions` и `StallChunks/*` коммитить вместе: они связаны номерами объектов.
- Слои: Player 8, Cart 9, Cargo 10, NPC 11, Environment 12, Triggers 13 (`ProjectLayers`). Вся статика — Environment; NavMesh печётся по коллайдерам Environment.
- Физика: fixed step 1/60 (в 6.x хранится рационально — см. `ProjectSetup`), solver 10/3. Матрица: Triggers↔{Triggers, Environment} и NPC↔{NPC, Environment} выключены.
- Религиозные здания окружены `RespectZone` (триггер). Любая система комедии/аварий/сплетен обязана проверять `RespectZone.Contains(pos)`.
- События — через `EventBus` (экземпляр из `GameBootstrap`), не через синглтоны.
- Документация и комментарии — по-русски, идентификаторы — по-английски.

## Решения и почему
- **Шаблон urp-blank через `-createProject -cloneFromTemplate`** — проект воспроизводимо создан из CLI, со штатными Mobile/PC URP-ассетами.
- **Пакеты через `Client.AddAndRemove`** — Unity сама выбирает версии, совместимые с редактором 6000.6.
- **Greybox из примитивов + процедурный купол** (эллипсоидная полусфера, двусторонняя). ProBuilder пока не нужен; пригодится для ручной доводки модулей.
- **Цилиндры с выпуклым MeshCollider** — у примитива капсульный коллайдер, неверный для платформ.
- **NavMesh**: `NavMeshSurface` на корне `Chorsu_Greybox`, Children + PhysicsColliders, агент Humanoid. Данные — `Scenes/Chorsu/NavMesh-Chorsu.asset`.

## Зависимости (вариант A, решено на M1)
- `GameBootstrap` (Boot, DontDestroyOnLoad) держит глобальные сервисы. `GameBootstrap.Current` читают ТОЛЬКО SceneInstaller'ы.
- `ChorsuSceneInstaller` (`[DefaultExecutionOrder(-1000)]`) в `Awake` раздаёт зависимости через `Init(...)`. Ссылки на объекты сцены проставляет генератор.
- Запуск Chorsu без Boot работает: `GameBootstrap.EnsureExists()` создаёт bootstrap на лету.
- Компоненты не ищут друг друга (`Find*`) и не используют статические синглтоны.
- Сборка объектов из кода — фабрики (`PlayerRigFactory`, `CartRigFactory`, `CargoFactory`): ими пользуются и генератор префабов, и PlayMode-тесты.
  Компоненты, которые фабрика настраивает после `AddComponent`, не должны полагаться на `Awake` (он срабатывает сразу при `AddComponent`) — см. `CartPhysics.EnsureBuffers`.

## Ввод и игрок (M1)
- `Data/Input/PoshtInput.inputactions` генерируется кодом (`InputActionsSetup`) и назначен project-wide. Карта Player: Move, Walk, LookDelta+LookHold (мышь с ПКМ), LookStick, Zoom, Grab (G), Posht (Q), Action (E/Пробел/F), Photo (P).
- **Одна раскладка на все режимы (2026-12-13)**: места и пути виртуального геймпада — `UI/ControlSlots` (ГЛАВНАЯ=South, КРИК=West, ВИД=North, ВЫЙТИ=East, ГАЗ/ТОРМОЗ=курки, стрелки=крестовина). Пешком ГЛАВНАЯ контекстная — `App/FootContext` + `FootContextLogic` (ОТПУСТИТЬ > ПОЛОЖИТЬ > СЕСТЬ > ТАЧКА > ВЗЯТЬ); на базаре садятся только ею (`RideController.MountByButton=false`). Стик — `UI/FloatingStick` (под пальцем). Варианты — вкладка «Управление» (`ControlFeel`). Дизайн — `Docs/superpowers/specs/2026-12-13-controls-design.md`.
- Вид кнопок — «стекло и глазурь» (2026-12-25), `UI/GameButton`: обычные — тёмное стекло с ободком и значком цвета роли, главная — глазурь с золотым ободком; без дела (`SetIdle`) она маленькая и бледная. Стик — `UI/GameStickSkin`. Спрайты процедурные (`GameButtonArt`), визуал строится при запуске; цвета ролей — `ControlSlots.Col*`.
- Плашки игрового экрана (дата, лавка, транспорт, «ЗАКАЗ», полоса заказа, скорость) — `UiSkin.DressChip` / `OrderUi.MakeChip`, родитель — `OrderUi.Safe`: та же безопасная зона, что у HUD, иначе на телефоне с вырезом они налезают на панели. Лаковая рамка с золотом (`UiSkin.Panel`) — только для карточек и меню.
- Правка панелей HUD — `MobileHudBuilder`, потом `Tools/Posht/Build Mobile HUD` (сцену пересобирать не нужно). Снимки экрана во всех режимах: `PlayShots.Run -touchui -tutorial -v4shots hud` → `v4_hud_*.png`.
- Экранный стик и кнопки — `FloatingStick`/`OnScreenButton`, они эмулируют `<Gamepad>`. Новую экранную кнопку = новый слот в `ControlSlots` + gamepad-привязка в `InputActionsSetup`/`RideInput`.
- Обзор: мышь, стик и свайп (`TouchLookArea`, `ILookDeltaSource`) сводятся к градусам в `PlayerInputReader.ConsumeLookDegrees`; камера крутит оси `CinemachineOrbitalFollow` сама (`CinemachineInputAxisController` не используем).
- Игрок — **динамический Rigidbody** (70 кг, капсула 1.75×0.3, без трения), скорость задаётся в `FixedUpdate`. Почему не CharacterController: тачка на джойнте должна физически тянуть игрока назад и отрываться при рывке. Свои гравитация, прилипание к земле, подъём на ступеньки ≤ 0.32 м. Модификаторы `speedMultiplier` / `turnSpeedMultiplier` / `accelerationMultiplier` выставляет `PlayerCartController`.
- Камера: `CinemachineCamera` + `OrbitalFollow` (Sphere, R 5.5, WorldSpace) + `RotationComposer` + `Deoccluder` (слой Environment, тег Player игнорируется). Автодоводка за спину только на ходу.
- HUD на uGUI с legacy Text (шрифт LegacyRuntime, кириллица через системный fallback). Переход на TextMeshPro и локализацию — на M5/M7. EventSystem создаётся в рантайме (`MobileHud.Awake`), без назначенных действий модуль UI берёт `DefaultInputActions`.
- Отладка: F1 — скрыть экранные кнопки, F2 — свободная камера (`DebugHotkeys`), F3 — физический оверлей (`PhysicsDebugOverlay`), F5 — перезапуск учебной трассы (`ChorsuDebugCourse`).
- Префабы `Prefabs/P_Player`, `Prefabs/UI/P_MobileHud` тоже генерируются (визуал игрока — дочерний Visual).

## Тачка, груз, «Пошт!» (M2)
- **Тачка** (`Gameplay/Cart`): 2 колеса на raycast-подвеске — точнее, **SphereCast** радиусом 0.9×R колеса: колесо «нащупывает» край бордюра и вкатывается, а не прыгает на всю высоту. WheelCollider не используем (запрет брифа).
  Сила подвески — вдоль **нормали контакта** (иначе стоящая на ножках наклонённая тачка уползает), скорость сжатия для демпфера ограничена (`maxCompressionSpeed`). Боковое трение ≤ μN, сопротивление качению.
  Ножки сзади (низ 0.2 м, скользкие): держат отпущенную тачку, на склоне она уезжает. Длиннее делать нельзя — цепляются за бордюр 0.15, когда колёса уже съехали.
- **Связь** игрок↔тачка (`CartHarness`): `ConfigurableJoint` на тачке, линейные пружинные приводы с лимитом силы + мягкий привод рыскания; тангаж/крен свободны. Отрыв: растяжение > 0.7 м дольше 0.25 с или > 1.2 м мгновенно.
  Подхват мягкий (`engageTime` 0.5 с) — иначе рывок с ножек сбрасывает задние дыни. В упряжке разгон игрока ×0.4: меньше ~0.35 не хватает тяги закатить колесо R0.25 на бордюр 0.15.
- **Груз** (`Gameplay/Items`): каждый товар — свой Rigidbody (дыня — капсула 0.32×0.12, 4 кг). Первый удар о Environment, если товар не положен рукой, = `CargoSpilled` + повреждение. На тачке товар считается по OBB-зоне `CartCargoZone` (6 слотов).
- **«Пошт!»** (`PoshtShouter`, R 6 м, кулдаун 2.5 с) публикует `PoshtShouted`; `NpcStub` (NavMeshAgent) в радиусе оборачивается и отходит вбок с линии движения. Касание тачки/игрока → «отшатнулся» (наклон визуала). Ragdoll не используем.
- Голос «Пошт!» — `v_player_posht`, играет `App/PeopleSound` (см. «Звук»).
- Критерий M2 закреплён тестом `CartTests.Careful_DeliversMelonsOverTwoCurbs` (3 угла бордюров, ≥5 из 6) и `Careless_ZigzagRun_SpillsMelons`. Любая правка параметров тачки/игрока — прогнать PlayMode.
## Mac (основная машина с 2026-12-08)
- Проект: `~/Projects/PoshtPosht`. Unity: `~/Downloads/6000.6.12f1/Unity.app/Contents/MacOS/Unity`. Blender: `/Applications/Blender.app/Contents/MacOS/Blender` (5.3).
```bash
U="$HOME/Downloads/6000.6.12f1/Unity.app/Contents/MacOS/Unity"; P="$HOME/Projects/PoshtPosht"
"$U" -batchmode -projectPath "$P" -runTests -testPlatform EditMode -testResults "$P/results_EditMode.xml" -logFile test_EditMode.log
"$U" -batchmode -projectPath "$P" -executeMethod Posht.EditorTools.Art.ArtImportCheck.RunBatch -logFile artcheck.log
B=/Applications/Blender.app/Contents/MacOS/Blender
cd "$P/BlenderScripts" && $B -b -P export_assets.py          # все модели -> FBX + palette.json
cd "$P/BlenderScripts" && $B -b -P render_previews.py -- scene  # превью (products|cart|stall|character|scene)
```

## Арт-пайплайн (визуальный бриф)
- Модели — только из `BlenderScripts/*.py` (bpy, headless). Руками в `.blend` не правим: правка = правка скрипта + `export_assets.py`.
- Координаты в скриптах — Unity-метры через `posht_lib.U(x, y, z)` (Blender = (-x, -z, y)); FBX: -Z forward, Y up, bake space transform. Проверено `SM_AxisTest`.
- Цвета — только `posht_lib.PALETTE` → материалы `M_PAL_*` (Unity подменяет `PAL_*` при импорте). Новый цвет = ключ в палитре + `Build Palette Materials`.
- Визуал не меняет физику: размеры тачки/дыни/игрока задают фабрики (`CartRigFactory`, `CargoFactory`, `PlayerRigFactory`), модели подгоняются под них.

## Езда, камеры, ползунки (промпт v2, Фаза 3+)
- Код — `Scripts/Riding` (asmdef `Posht.Riding`). Сцена `Scenes/RidingLab.unity` — только `[RidingLab]` со ссылками; трасса собирается при запуске (`RidingLab.BuildTrack`).
- Ощущения — ScriptableObject-пресеты `DonkeyFeel`, `CarFeel`, `CameraComfort`, `WalkFeel` в `Resources/Feel` (генератор создаёт только отсутствующие — настройки не затираются). Доступ — `Feel.Donkey` и т.д.
- Панель ползунков `DevTools/TuningPanel` (F1 или кнопка «⚙ Настройки» из `DevMenu` сверху): значения в PlayerPrefs `tune.<пресет>.<поле>`, «Экспорт» кладёт JSON в буфер. Новое поле пресета появляется в панели само ([Tooltip] — подпись, [Range] — пределы, [Header] — группа).
- Ввод езды — `RideInput` (свой InputActionMap в коде: WASD/стик/крестовина, Space/Юг — подгонять/дрифт, курки — ГАЗ/ТОРМОЗ, Q — «Иа!»/гудок, C — вид, E — сесть/слезть, R/ЛКМ — взять). `ScriptMove` — подмена стика для автопрогона, `Suppress()` — гасит нажатия на кадры посадки/высадки. Дрифт в машине по умолчанию — ТОРМОЗ на повороте при ГАЗЕ (`ArcadeCar._pedalDrift`), `DriftCharge` не трогали.
- Камера езды — `RideCamera` (не Cinemachine): 3-е/1-е лицо на каждый контекст (`RideContext`), запоминается в PlayerPrefs. Цели — `IRideCameraTarget` (ишак, машина, пешком). В 1-м лице нет крена, качание слабее, FOV-эффект ×0.5.
- Ишак: `DonkeyBrain` (чистая логика: аллюры, рывок/оценка такта, морковки, обида, доверие) + `DonkeyRide` (Rigidbody, движение, звуки, пыль) + `DonkeyAnimator` (процедурные ноги, событие `Footfall`, уши/голова). Такт = постановка левой задней ноги.
- Звуки езды — `Riding/RideSound` и `Car/VanSound` через общий `Posht.Audio` (см. «Звук»), вибрация — `Haptics.Pulse`.
- Посадка — `IMountable` (`DonkeyMount`, машина из Ф5), поза верхом — `RiderPose`.
- Машина (Ф5) — `Riding/Car`: `DriftCharge`/`FakeGearbox` (чистая логика, тесты `CarLogicTests`) + `ArcadeCar` (Rigidbody 1100 кг, 4 SphereCast-подвески, руль = скорость рыскания, дрифт кнопкой «ДРИФТ», сброс при перевороте/застревании) + `CarMount` (выход налево). На полигон её ставит `CarLabSpawner` (кладёт генератор сцены, модель `SM_Minivan.fbx`, стекло `Art/Materials/M_CarGlass.mat`). Шаги автопрогона — `CarSmoke` через `RideSmoke.ExtraSteps`.
- Пешком от 1-го лица (Ф6) — `Riding/Foot`: `GrabLogic` (чистая логика: выбор цели конусом, точка «положить», `HandsMachine`; тесты `FpvGrabTests`) + `FootGrab` (кнопка ВЗЯТЬ/ПОЛОЖИТЬ, на ногах кнопка рывка = ОСМОТР; при осмотре свайп крутит предмет, взгляд стоит) + `Grabbable` (слой Cargo) + `FpvHands` (руки — дети камеры, видны только в 1-м лице). Столик с предметами — `LabItems`, ставит `FootGrab.Install` из `RidingLab`. Ползунки — группа «Руки и предметы» в `WalkFeel`. Шаги автопрогона — `FpvSmokeSteps`.
- Зелень и вода v2: `ChorsuPropsDresser.Greenery()` — последний декоратор, ставит только на свободное место (лог «зелень v2: пропущено…»). Фонтан `SM_Fountain_Big` — зеркала воды в `ChorsuAtmosphereDresser.BuildWater`, струя `AtmosEmitter.Kind.Fountain`. Виды без HUD в смоуке — `SmokeRunner.ScenicShots`.
- Транспорт на базаре (Ф7): общий `RideController` (посадка/высадка, события Mounted/Dismounted), фабрики `DonkeyFactory`/`CarFactory`, модели — `Resources/Riding/RideAssets`. На базаре `App/ChorsuRiding` (ставит `ChorsuSceneInstaller`): в транспорте Cinemachine и ввод базара выключены, работает RideCamera. `SsaoGuard` гасит SSAO от 1-го лица в транспорте. Автопрогон езды на базаре — в `SmokeRunner` (`-smoketest`).
- Окружение v3 (2026-12-13): улицы по краю базара — `ChorsuAtmosphereDresser.Streets.cs` (асфальт с разметкой, «зебры», люки, тротуар; плоские накладки без коллайдеров, мокнут в дождь), трава — `ChorsuAtmosphereDresser.Grass.cs` + шейдер `Posht/Grass` (ветер в вершинах), городская мебель — `ChorsuPropsDresser.CityProps()` (модели группы `city` в `generate_props.py`, провода — генерируемый меш). Лужи с SSR (High/Ultra). Быстрые снимки видов: собранная игра с `-scenic`.
- Фонари (2026-12-17): у каждой палатки свой светильник — `ChorsuPropsDresser.Lamps.cs` (`StallLamps`: луч вверх по меше навеса; без навеса — прожектор на стойке), уличные hi-tech/консольные/классические/«ромашки» (`StreetLamps`). Модели — группа `lamps` в `generate_props.py`, палитра `BulbAmber`/`LedGlow`/`LedBlue`. Свет — таблица `LampSpecs` в `ChorsuAtmosphereDresser.Night.cs` (цвет по кельвинам); `NightLights` включает ближайшие по бюджету {6,12,32,56}, тени у ближайших уличных прожекторов (High/Ultra), дальним — пятна `Posht/LightPool` (граница `_PoshtPoolNear`).
- Интерьер купола как в настоящем Чорсу (2026-12-17): свод изнутри — треугольная бетонная решётка (`generate_chorsu.lattice`), галерея второго этажа по кругу вдоль стены (`build_gallery` → `SM_ChorsuGallery.fbx`: плита на высоте 4.5 м, r 31.4–35.4, колонны с капителями-«чашами», парапет, 4 лестницы вдоль стены по 25 ступеней 0.18 м). В Unity — `ChorsuArtDresser.DressGallery`: MeshCollider по LOD0, лавки сухофруктов/специй наверху. Размеры галереи заданы и в Python (`GAL_*`), и в C# (`Gallery*`) — менять вместе.
- Зал днём, дождь, жизнь зала (2026-12-22) — всё ставится при запуске, сцена не менялась:
  - Свет зала: `HallLighting` (сцена) создаёт `HallSun` (солнце через круглое окно и 16 окон купола — прожекторы с масками; диск едет по залу за солнцем),
    `HallLamps` (тёплая лампа над каждым прилавком, ближайшие по бюджету {0,6,16,26}) и зовёт `HallFloor.Tune` (тени прилавков, лужи, вода в чаше). Сила — поля
    `[NonSerialized] public` в `HallLighting`; камера в зале — `Atmosphere.Indoor`, глобал `_PoshtIndoor`. Конус прожектора держать шире 8°, круг рисовать маской: уже 5° на чипах Apple свет пропадает (точность half).
  - Дождь: `RoofMap` (карта высот крыш, 2–3 с после запуска) → `RainField` (капли, брызги, капель только под открытым небом), столб из окна купола — `OculusRain`.
  - Жизнь: `App/HallDressing` — цены на ценниках, дым мангалов, покупатели (`NpcDirector.Boost/Zone/Hidden/Beyond/AddPoints/Rebalance`). Те же функции использует трейлер.
    Места улицы и зала — раздельные списки (`Side`): в общем списке точки зала меняли пропорции выбора, и площадь пустела. Продавцы зала не входят в `poiSellers` — по нему выдают поручения.
    У портала часть толпы живёт по другую сторону стены (`HallDressing.Share`), чтобы за порогом не было пусто. Если цены напечатаны в самой модели, свои не пишет (проверяет вершины таблички).
  - Пол: `HallFloor` (тени прилавков, лужи, чаша) зовёт `GroundStains` — непрозрачные бурые круги из атласа грязи заменены мягкими кляксами по всей карте.
  - Лестница в подвал: `App/HallStairs` (зовёт `HallDressing.Install`) — вырез в `Backdrop_Ground`, пандусы `Center_Ramp_0/180` убраны, каменные ступени и бортик. Размеры проёма продублированы из `ChorsuGreyboxBuilder`/`generate_hall.py` — менять вместе.
  - Снимки без HUD: собранная игра с `-hallshots [папка] [вид,вид…]` → `hall_shots/<папка>/*.png` + `log.txt` (мс на кадр, сколько прохожих всего, за стеной и в кадре; `walk_out`/`walk_in` — проход через портал); подбор чисел без пересборки — `variants.txt` там же: `имя: HallSun.disc=5; HallLighting.probes=0.4`.
  - Подмена DLL в копии .app (без сборки Unity): новые сериализуемые поля в компонентах из сцены ломают чтение `level1` — делать `[NonSerialized]`, свойства или static.
- Трейлер под куполом (2026-12-21): собранная игра с `-trailer dome` (или `-trailer dome preview` — 3 кадра на план) пишет кадры, `edl.json` и `trailer.wav` в `<persistentDataPath>/trailer_dome[_preview]`. Планы — `App/Trailer.cs` (`BuildDomeShots`, выбор объектов пишется в `log.txt`), макс. графика — `Graphics/TrailerLook` (renderScale 2, Bokeh DOF), звук — `App/TrailerAudio`. Монтаж — `swift Tools/trailer_edit.swift <папка> <out.mp4>`, контакт-лист — `Tools/trailer_sheet.swift`, сжатие — `Tools/video_compress.swift in out [МБ]`. Полный прогон ≈ 7 мин. Motion blur в трейлере не включаем.
  Трейлерную игру собирать `-executeMethod Posht.EditorTools.Tools.TrailerBuild.BuildMacBatch` (на время сборки кладёт медовый прилавок в `Resources/Trailer`). Доводка зала при съёмке — `App/Trailer.Hall.cs`: мёд, цены на ценниках (world-Canvas «TrailerTags»), дым мангалов, толпа у прилавков (`NpcDirector.Rebind`), люди зала — группы `AmbientLife` (дальше radius от камеры выключены; искать с `FindObjectsInactive.Include`), прохожих из кадра убирает `NpcDirector.DespawnNear`. Короткая версия из уже снятых кадров — `swift Tools/trailer_cut.swift <папка> <новая папка> план[@от-до][/переход] …`, затем trailer_edit. Кусок под лимит мессенджера — `video_compress.swift in out МБ от до`.
  Чистота кадра — поле плана `Clear` (`App/Trailer.People.cs`; в `log.txt` ищи «на глазах 0»), `DespawnNear` видит только толпу NpcDirector. Дождь — `App/Trailer.Rain.cs`. Съёмка пишет стемы `trailer_{fx,music,sting}.wav` — `trailer_cut` держит по ним музыку непрерывной. Числа планов без пересборки — `tune` в `trailer_dome_overrides.json` (вызовы `T("ключ", …)`). Переснимая план отдельно, снимай и следующий: от него зависит длина хвоста.
- Фильм-трейлер (2026-12-22, `-trailer film`): собранная игра снимает каждый план в свою папку (60 к/с) в `<persistentDataPath>/trailer_film`, монтаж — отдельно, поэтому ритм, переходы и цвет меняются без пересъёмки.
  `-trailer film only a,b` — переснять отдельные планы, `preview` — каждый 12-й кадр, `scout`/`objects` — разведка точек и список предметов сцены. Числа без пересборки — `film_overrides.json` там же (вызовы `T("ключ", …)`).
  Код — `App/Trailer.Film*.cs`: `Film` (съёмка), `FilmShots` (все планы), `FilmArt` (артисты, жесты, живые лица), `FilmFx` (частицы, вода, салют), `FilmSilk`+`FilmIkat` (шёлк по физике, хан-атлас), `FilmBloom` (ветка урюка, горы на горизонте, гладкие гирлянды). Поля плана `Ev/Sat/Bloom` — экспозиция на съёмке: кадр пишется в 8 бит, пересвет монтаж не вернёт.
  Монтаж — `Tools/film_cut.json` (доли такта, переходы, цвет, слова, удары) → `film_edit` (Metal, собирать `swiftc -O`) и `film_sound` (музыка и звук целиком синтезированы, −14 LUFS). Состав праздника — `export_assets.py -- cast`, в сборку его кладёт `TrailerBuild`.
  Размытие фона живёт в сборке только благодаря `Data/Graphics/VP_KeepDepthOfField.asset` (`TrailerBuild.EnsureDepthOfField`): без профиля URP вырезает оба шейдера DOF. На съёмке `TalkFocus` убирается — иначе всё дальше 11 м мылится.
  Кадры готового монтажа — `film_edit --still <съёмка> <cut.json> <папка> --at 1.5,20`. В `film_cut.json` у плана: `dy` — сдвиг кадра под поля 2.39:1 (голову не срезало), `gradeTo`+`gradeSpan` — цвет, меняющийся по ходу плана. Ключи `Rig` ставить равномерно: длинный шаг после короткого отбрасывает камеру назад.
- **Общий код фильма и игры — `App/StageKit*.cs`** (2026-12-24): `StageKit` (текстуры, материалы, частицы), `.People` (живое лицо, руки, танец, платки, букет), `.Cloth` (ткань), `.Food` (плов, сумаляк, колёса, крылья), `.Craft` (ляганы). Наследники: `Trailer` (время — номер кадра), `FestivalCast` (люди праздников в игре), `FineProps` (мелочи сцены: крылья стай, казаны, лампочки, тарелки, колёса). Улучшил вещь для ролика — клади в StageKit, чтобы она была и в игре.
  В игре: шаг поз пропускать при `deltaTime == 0` (иначе повороты костей копятся на паузе), текстуры рисуются в фоне (`Background`), ткань — `SilkLate` по ядрам: кости читать только в `Prepare`.
  Праздничный состав — `Resources/Festival/FestivalProps.asset`; его и `AC_Character` проверяет `FestivalAssets.Ensure` перед каждой сборкой. Прохожих на местах танцоров и пары (`Wedding/Dance`, `Wedding/Couple`, `Navruz/Dance`) `FestivalCast` заменяет при запуске — имена групп не менять.
  Проверка: `-v4shots people` (≈2 мин, кадры `v4_22…31`, мс на шаг танца — в `v4_log.txt`).

## v4 (22.12.2026, ветка `world-v4`)
- **Живые формы**: `BlenderScripts/posht_organic.py` (`skin` — эллипсоиды и капсулы → воксельный ремеш → одна гладкая кожа; `tuft`, `ear`, `eye`) — ишак, лошадь, тюки, хурджуны. Всё, что собирает `MB.finish` (generate_chorsu), сглаживается до 46° — круглое гладкое, коробки с рёбрами. `posht_foliage.attach` сохраняет сглаживание ствола.
- **Надписи** — `posht_text.put` (меш, Inter); хвост «Q» рисуется отдельно (в шрифте пропадает в заливке). Палитровые ключи с рисунком поверхности для букв не годятся.
- **Окна и стекло**: шейдер `Posht/Window` (комната, шторы, отражение), ключ `GlassClear` — прозрачное.
- **App**: `GameMenu` (главное меню и пауза — см. ниже), `PhotoMode` (6 заданий), `MyStall` + `Economy/StallBusiness` (опт, наценка, порча, 3 уровня), `CartUpgrades`, `Orders/OrderHaggle` + `Economy/HaggleSession` (терпение, потолок), `Rival` (Ойбек, каждый третий заказ на тачке), `Festival` (по часам: до 8:30 Навруз, 11–16 музыка, до 18:30 плов, до 22 свадьба), `Performer` (IK рук музыкантов, играет в такт записи), `SpeakerPortrait`, `RewardFx`, `UI/Loc` + `Resources/Loc/strings.txt` (`ru | uz | en`; `{0}` — любой текст, `{#0}` — число). Общий вид экранов — `UI/UiSkin` + `App/Ui`.
- **Сцена**: площадка праздников и участок лавки — `ChorsuFeastBuilder` («[Festival]», «[MyStall]»; дети выключены, включает игра).
- **`AutoRun.On`** — запуск не человеком: меню и подсказки молчат. Прогон новых экранов в собранной игре — `-v4shots` (кадры `v4_*.png`, `v4_log.txt`, сохранение `posht.smoke.`).
- `SceneCapture` в `POSHT_VIEWS` понимает «имя@[Festival]/Wedding|[MyStall]/Level2:x,y,z>x,y,z» — включает группы на кадр.
- Порядок после смены моделей с палитрой: `export_assets.py -- palette_json` → `PaletteMaterials.BuildAndFixModels` → экспорт → `GenerateAll` (с графикой) → `ChorsuProbeVolumes.BakeInScene` **без `-quit`** (с `-quit` пробы молча не запекаются).
- После `export_assets.py -- market` обязательно вернуть модели пробы: `generate_probe.export_probe(export)` (иначе палатка «Сюзане», ящики и дыни — старые).
- `TalkFocus` — размытие фона, пока открыта карточка заказа и игрок стоит (High/Ultra). Земля с проёмом лестницы — меш `Backdrop_Ground_Cut` (имя ждёт `HallStairs`, не переименовывать).
- Грузчики `PorterWalker` — кинематические: машине уступают сами (`Yield`), иначе она упирается в них как в столб. Новый твёрдый пешеход на дороге должен делать то же.
- Упряжки `DonkeyCartRoute` ждут игрока и всё, что на слое Cart (`FreeAhead`: ход проигрывается вперёд тем же `Step`, в каждой позе проверяется весь корпус). Предмет слоя Cart, оставленный на их маршруте, остановит их насовсем.
  Правишь ход — правь `Step`: прогноз и настоящее движение считает он один.
- Круг конной аравы (`ChorsuPropsDresser.Horses`) зажат между учебным бордюром, фонарём и сезонными вещами. Сезоны в сцене выключены, и место кажется свободным: новое рядом проверяет тест `DonkeyTests.HorseCart_LapIsClear_InAnySeason`.
- Дневные лампы зала гаснут, когда камера дальше 55–75 м от купола (`HallLighting`).
- Цена частей картинки — собранная игра с `-perfab` → `perfab.md` (каждая часть выключается, рядом «как есть»; сравнивать соседние строки, фон должен быть свободен).

## Места на улице (22.12.2026, ветка `street-places`)
- Корень `[Places]` ставит `ChorsuPlacesBuilder` (часть `ChorsuAmbientLifeBuilder`, после праздников): `Dorvoz` — канатоходцы, `Crafts` — ряд мастеров,
  `Flea` — блошиный рынок, `Yard` — двор махалли. Дети места: `Decor` стоит всегда, `People…` включаются ближе 62 м, `Show…` — ближе 150 м.
  Свободный участок искать `Editor/Tools/FreeSpaceMap`; строка «[Places] … чужое на месте» в логе генерации должна быть «нет»
  (столбики `Bollards_Rows_Non` за мастерами — так и задумано: пешком, с тачкой и на ишаке проход есть).
- Оживление — `App/StreetPlaces` (группы, дойра, подсказки, 10 находок `<SavePrefix>find.<i>`), `RopeWalker`, `Craftsman` (кузнец, гончар, резчик, бешикчи; руки — IK,
  корпус — `SetBoneLocalRotation`), `BallGame`, `Watcher`, `PlaceGlow` (горн и прожектор на канатоходца), искры — `CraftSynth`.
- Модели — `BlenderScripts/generate_places.py -- export [Имя…]`, превью `-- render [dor|stage|craft1|craft2|potter|flea1|flea2|bridge|light|yard]`. Высота, длина и провис каната есть и там,
  и в `RopeWalker` — менять вместе. Один персонаж из ростера: `POSHT_ONLY=Smith … export_assets.py -- characters`.
- Поверхности мест — текстурные: сборщик `DT` в `generate_places.py`. Обычный ключ палитры превращается в слой по таблице `TEX` (глина, орех, жжёный кирпич), ключи с `~`
  (`~majol`, `~carve`, `~awnRed`, `~q0`…) — по таблице `SOFT` (слой + запасной цвет для дальних LOD); `d.tgrid` — сетка со своими UV (ковры, полог), `d.poly` — один многоугольник. Новые слои массивов —
  `Adobe`, `AdobeWhite`, `BrickPave`, `Rishtan` (Arch; в последнем четыре расписных лягана 2×2, см. `lyagan_up`), `Walnut`, `Planks` (Wood): добавлять **только в конец** `posht_tex.GROUPS`, иначе у готовых моделей съедут номера. Средний цвет слоя = цвет палитры.
- Слои `Suzani*` вытянуты 1:1.85: длинная сторона полотна — по v, иначе медальоны сплющивает.
- **Мостики и арыки** — `ChorsuPropsDresser` (до запекания NavMesh): `Bridge(pos, yaw)`, ход вдоль локальной X, размеры продублированы из `generate_places.BR_*`. По воде толпа не ходит
  (`DryFeet` — объём Not Walkable на каждом `Aryq_4m`: шаг агента 0.75 м выше бортика). Арык двора махалли тоже там, а не в `ChorsuPlacesBuilder`.
- Вечерний свет мест — модели `Sign_Lamp`, `Show_Flood`, `Gate_Lamp`, `Yard_Tandir`, `Kerosene_Lamp`, `Foot_Light` (рампа у задника арены) в таблице `LampSpecs`; `pool: 0` — без пятна на земле. Прожектор на канатоходца стоит с юга, откуда
  подходят зрители (с севера артист виден чёрным силуэтом); яркость и луч — поля `PlaceGlow.power/beam`, подбор через `variants.txt`.
- **Компонент, который генератор кладёт в сцену, обязан лежать в файле со своим именем.** Иначе Unity вшивает скрипт в сцену: в редакторе всё работает, а собранная
  игра падает при загрузке («level1 is corrupted», код 133). Ловит тест `SceneScriptsTests`.
- Контактные тени кладутся по следу предмета (`FootprintTracer`: где касается земли или низко нависает), а не по габариту. Тест `FootprintTests`.
- Снимки мест: собранная игра с `-batchmode -hallshots places place`; вид с `Track` следит за движущимся героем.
- Дома востока (`generate_east.py`) без повторных моделей: 94 → 24 МБ; `FacadeCombiner` и `Art/Generated/Facades` удалены (79 МБ), дома собраны в самих FBX.
- `AC_Character.controller` в git старый (не коммитим): сборщики зовут `CharacterAnimatorBuilder.EnsureFresh()`, иначе в сборке из чистой копии люди не садятся и не танцуют.
- Дома востока — `generate_east.py`; тонированные варианты текстур (`TEX_ArchOchre`, `TEX_ArchRose`) описаны дважды: `posht_tex.VARIANTS` и `TexturedMaterials.Variants` — менять вместе. Новый вариант: сначала `TexturedMaterials.Build` со старыми FBX, потом класть новые — материал нужен в момент импорта.
- `posht_foliage.attach` пересобирает меш: всё, что лежит в UV до него, он обязан перенести (24.12 терялась развёртка фактур).

## Главное меню (24.12.2026)
- `App/GameMenu.cs` — состояние, ввод, переходы; `GameMenu.View.cs` — вид (вкладки, список, карточки, полоса подсказок); `GameMenu.Pages.cs` — пункты и строки настроек. Пауза — тот же экран. Новый пункт = `Add(...)` в `Fill`, новая настройка = `Choice/Toggle/Pick/Effect/Volume` на странице.
- Живой фон — `App/TitleScene.cs`: настоящий зал, 4 сцены по кругу (лучи, ливень, золото, ночь), числа — таблица `Shots`. Лучи и дождь вместе не бывают (`brightDay` гаснет в ливень), поэтому это разные сцены через затемнение. На выходе часы, погода, лучи и заказы возвращаются (`TitleMenuTests`). Небо меню — `GameMenu.SkyMinutes`, часы базара стоят.
- Музыка меню — петля `mus_title` (`Sound.Score`: без места, слышна на паузе), ведёт её `TitleScene`.
- Поправки графики — `Graphics/GraphicsTweaks.cs` (`posht.gfx.*`): поверх профиля, URP-ассет правится только в копии. Выбор готового качества их стирает. В автопрогонах выключены. Новый пункт = значение в `GraphicsTweak` + чтение там, где профиль применяется.
- Подписи меню переводит само меню (`Loc.T`) и пересобирается по `Loc.Changed`; полноту `strings.txt` проверяет `MenuTests`.
- Прогон меню в собранной игре — `-menushots` → `menu_shots/*.png` + `log.txt` (сцены, настройки, языки, возврат в игру).

## Город, еда, метро (24.12.2026)
- Новые места: `ChorsuFoodBuilder` (часть `ChorsuAmbientLifeBuilder`, корни «Bakery», «Food», «Domes», «Madrasa» в `[Places]`), модели — `generate_food.py`. Двор Кукельдаша — только спокойный фон: внутри `RespectZone`.
- Метро: `generate_metro.py` (константы `M_*`) и `ChorsuMetroBuilder` (коллайдеры, модели, люди, поезд) описывают одни размеры — менять вместе. Проём режут трое: `ChorsuGreyboxBuilder.StairHoles`, `GroundWithHole` и парапет в модели; прямоугольник один — `ChorsuMetroBuilder.Hole`.
  Свет, поезд, звук — `App/MetroStation` (`[NonSerialized]`-состояние, ставит `ChorsuSceneInstaller`). Под землёй проб нет, поэтому рассеянный свет задаёт он же по глубине камеры. Край платформы держит стенка слоя NPC: камеру не задевает.
  Лампы и окна поезда — ключи `MetroGlow`/`TrainGlow`: `LedGlow` и `WindowLit` днём гаснут вместе с улицей.
- Ночь: `CityNight` (подсветка купола, порталов, Кукельдаша), луна — `SkyClouds`, окна по комнатам — `Posht/Window` (`mono` — здания, где синих «телевизоров» не бывает).
- Продавцы рядов — `App/RowLife`. Небо под навесами считают пробы; смешивать сценарии с первого кадра нельзя — теряется sky occlusion.
- Съёмка в редакторе: `POSHT_VIEWS="имя:x,y,z>x,y,z;…"` понимают и `SceneCapture.Capture`, и `NightCapture` (`POSHT_NIGHTTAG`, `POSHT_NIGHTMINUTES` — любое время суток). Первый кадр запуска бывает с красной листвой — шейдер ещё собирается. В собранной игре — `-hallshots папка new_*,night_*,row_*`.
- Сплошной `cyl_y` под куполом закрывает роспись плоским потолком: пояс строить кольцом.
- Звук: запускать можно со звуком, он так же важен, как картинка (26.12.2026; прежнее «без звука» снято). `-mute` глушит запуск, когда нужна тишина.

## Девять пунктов (24.12.2026, ветка `bazaar-nine`)
- **Времена года** — `Graphics/Atmosphere/Seasons` (+ `FallField`: лепестки, листья, снег; `SeasonCoverFeature`: снег и листва на поверхностях; `PoshtSeason.hlsl` — общие глобалы для шейдеров листвы, травы и земли). Предметы сезона ставит `ChorsuSeasonBuilder`. Выбор — в меню, для съёмки — `AutoRun.FixedSeason`.
- **Лица** — `FaceAnimator` + `FaceDirector` (кто рядом, тот и живой), шейдер `Posht/Skin`. **Погода между солнцем и ливнем** — туман у земли `GroundMistFeature`, пыль, радуга, порывы ветра `WindField`; вручную — `Weather.Air`.
- **Поездка** — `SeatView` (камера от первого лица, привязанная к сиденью; ею пользуются вагон, колесо и мини-игры), `MetroRide`, `ParkLife`. Парк «Анхор» — `generate_park.py` + `ChorsuParkBuilder`, начало координат (0, 0, −1200). Струи фонтанов — `Posht/WaterJet`.
  Столбики у входов в метро держат тачку и фургон (просвет 0.72 м), пешком проход есть.
- **Звуки мест** — `PlaceSounds`: источники находит сам по именам моделей (новая модель с именем вроде `SM_Food_Plov…` зазвучит), что где звучит — таблица `Rows` в начале файла.
- **Утро и закрытие** — доля накрытых прилавков `BazaarClock.Covered` → `StallCovers.SetShare`, рулон брезента — `Posht/Tarp`; машины, грузчики и дворники — `DayShift` + `ChorsuShiftBuilder`, модели — `generate_shift.py`.
- **Действие места на ГЛАВНОЙ кнопке** — `FootContext.Uses`: место само возвращает `FootUse` или null. Порядок важен: первое вернувшее побеждает.
- **Мини-игры** — `App/Cooking*.cs` (общая часть, `.Bread`, `.Kebab`, `.Plov`), правила — `Economy/CookLogic` (тесты `CookLogicTests`), шейдеры `Posht/Bake` и `Posht/Coals` лежат в `Resources/Shaders`: их ищут по имени, иначе сборка их вырежет.
  Начинка печи и мангала — отдельные модели `CookFill_*` (`…_Play` прячется на время игры); казан в модели пустой, плов кладёт `FineProps`. Размеры печи — и в `generate_food.b_bakery_oven`, и в `Cooking.Bread`.
- **Знакомые** — `App/Personas*.cs`, поручения и тексты — `PersonaTable` (русский текст — ключ для `strings.txt`), скамья старика — `ChorsuPersonaBuilder`. Прогресс `<SavePrefix>persona.<id>`.
- Проверка: `-hallshots папка cook_,friend_,shift_,…` (повар играет сам), `-v4shots friends` — карточки и надписи в собранной игре; в `-smoketest` проходятся все 12 поручений.

## Год на Чорсу (24.12.2026)
- **Календарь** — `Graphics/Atmosphere/YearCycle` (чистая логика, тесты `YearCycleTests`): место в году `u` = 0..4, `At(u)` — природа без скачков (цвет, листопад, снег, таяние, солнце, температура), `Peak(сезон)` — «открыточные» числа для
  ручного выбора, съёмки и тестов. Длина сезона — настройка меню, 3 дня по умолчанию. Погода дня зависит только от номера дня. Предметы сезонов меняются на границе дня. `Seasons.GoToDay`, `ShowAt(u)` — для прогонов.
- **Следы** — `TrackField` (текстура вокруг камеры) + `App/SeasonWorld` (ноги, копыта, колёса, шаги, капель, гром; сцепление `surfaceGrip`/`SurfaceGrip` у игрока, тачки, ишака, фургона). Рисует их `SeasonCover.shader`.
- **Карта крыш для снега**: `RoofMap` снимается без людей (иначе снег ложится на лица) и без тонких столбов (`WithoutThin`, иначе у фонарей бурые пятна). Рассеянный свет на снегу сводится к цвету неба: пробы запечены над тёплой плиткой.
- **Режим** — `App/YearMode` (дата и градусы под картой, панель года, итоги), `Economy/SeasonMarket` (что в сезоне, цены, порча) и `SeasonGoals` (3 дела на сезон), салют — `App/Fireworks`. Праздники по сезону — `Festival.OfSeason`.
- **Одежда** — `generate_wear.py -- export` → `Art/Models/Wear/WN_<Кто>.fbx` (те же кольца и веса `Figure`, что у тела), `WearAssets.Ensure` собирает `Resources/Wear/SeasonWearSet`, надевает `App/SeasonWear` (кости — по именам). Новый человек в ростере = строка в `generate_wear.py`.
- **Кожа людей**: тело — один материал `M_PAL_Atlas_People` (шейдер `Posht/Skin`, ключ `_PEOPLE_ATLAS`, маска кожи `T_PAL_Atlas_Skin`), назначает `ArtImportPostprocessor` моделям `Characters/SK_*`. До 24.12 `palettize` сводил кожу в общий атлас, и шейдер кожи на людях не работал.
- **Проверка без сборки**: `Unity -batchmode -projectPath . -executeMethod Posht.EditorTools.Tools.PlayShots.Run -mute -hallshots папка year_,wear_`; снимки с интерфейсом и общий прогон — то же без `-batchmode`: `-v4shots year`, `-smoketest`. Все БЕЗ `-quit`. Прогон закрывает редактор сам (`AutoRun.Quit`).

## Объёмные облака (25.12.2026, ветка `sky-clouds`)
- `Graphics/Atmosphere/CloudSky` (ведёт `DayCycle`) рисует облака не на экран, а в карту всего неба, 1/16 за кадр; цвет, ореол и снос ветром добавляет `Posht/SkyClouds`. Плотность одна — `Art/Shaders/PoshtClouds.hlsl`: её берут и небо, и тень, менять только там.
  Шум 128³ и карты считает `Resources/Shaders/CloudMap.shader`, в проекте их нет. Не умеет видеокарта или `-nographics` — остаются прежние плоские облака.
- Какое небо — `Weather.Sky` (`SkyLook`: облачность, тип, перистые) по `DayWeather`; `Overcast` по-прежнему только про осадки.
- Тень — «печенье» солнца вокруг камеры (только в игре; в редакторе вне игры солнце не трогаем). Свой шейдер с `UniversalFragmentPBR` обязан иметь `_LIGHT_COOKIES`; с голым `GetMainLight(shadowCoord)` — умножить на `PoshtCloudShadow(posWS)`.
- Подбор без пересборки — `variants.txt`: `DayCycle.cloudCover/cloudType/cloudThick/cloudSize/cloudSpeed/cloudShade/cloudAhead`. Снимки — `-hallshots папка sky_`; из редактора они ложатся в `~/Library/Application Support/Posht/POSHT-POSHT! Chorsu/hall_shots`.
- Цвет неба — одна функция `PoshtSky` (`PoshtSky.hlsl`): её зовут и небо, и вода с лужами. Отражение — `PoshtReflect.hlsl`: сначала экран, потом небо; где луч упирается в крышу (`RoofMap`), остаётся проба. Шейдер задаёт `POSHT_SKY_NOISE` до подключения.
- Молния: `Weather.Lightning` → `Atmosphere.Strike` → `CloudSky.Strike` (свет в тучах считается один раз на удар, дальше только мигает). Числа — `DayCycle.boltGlow/boltRadius/stormDark`. Для съёмки — поля вида `Bolt` (застывший миг) и `After` (полные лужи).
- Звук непогоды — `App/StormSound` (громкости, укрытие, гром по расстоянию) и `App/StormSynth` (синтез, чистый C#). Громкости подбираются через `variants.txt`: `StormSound.rainVol/roofVol/domeVol/windVol/thunderVol`.
- Видео со звуком: `PlayShots.Run -hallshots film film_` **без `-batchmode`** — в batchmode звук записывается пустым. Каждый вид — папка `fNNNN.jpg` и `sound.wav` (пишет `AudioRenderer`, звук совпадает с кадрами).
- Сезон, выбранный в меню: погода по дням внутри сезона (`YearCycle.DayWithin`); у `AutoRun.FixedSeason` — всегда короткий ливень.

## Микровэн (25.12.2026)
- Вся модель — `BlenderScripts/car_van.py` (кузов, свет, салон, колёса); остальные машины — по-прежнему `car_kit.py`. Имена частей, точки вращения и `SM_Car_Van.rig.json` общие: по ним работают `CarCabin`, `CarRig`, `ArcadeCar`. Физику задаёт `CarFactory`, модель её не меняет.
- Кузов — скруглённая коробка по таблицам профиля; `skin(наружу, внутрь)` даёт слои той же формы: стекло, уплотнители, молдинги, бамперы. Проёмы и щели дверей — булевы (`M`: `-`, `&`, `+`). Нормали не пересчитывать `recalc_face_normals`: полые слои становятся сплошными.
- `Posht/CarPaint` — лак (отражение, блик солнца, пыль внизу), `Posht/CarGlass` — стекло (снаружи отражает, изнутри почти невидимо). Ключи палитры `CarPaint`, `CarGlass`; материалы ставит `PaletteMaterials`. Общее `M_CarGlass` на микровэн не кладётся (имя рига `Minivan`).
- Экспорт одной модели: `generate_transport.py -- export Car_Van`; после новых ключей палитры — `export_assets.py -- palette_json`, потом `PaletteMaterials.BuildBatch`.
- Снимки: `-hallshots van van_` (снаружи, салон, ночь с фарами; `CarCabin.ForShot` показывает салон без водителя). Езда — `-ridesmoke`.

## Большая цель и своя лавка (26.12.2026, ветка `game-loop`)
- **Партия для лавки** — `Economy/StockRun` (сбор, оплата, бой, возврат) + `ChorsuOrders.StartHaul`: это обычный заказ с `OrderDef.OwnStall` (без срока, гонки и записи в счёт заказов). Ящик = 4 единицы товара.
- **Вид груза** — `OrderDef.Look` → `App/CargoSkins`: девять тел прежние, меняются облик, масса и хрупкость; `CargoItem.itemId` = имя вида, по нему `App/CartSound` выбирает звук удара. Бьются с осколками только дыни.
- **Торг у прилавка** — `BuyerSession` (логика) и `App/StallBuyers`. **Карточка разговора** для сюжета — `App/TalkCard` (одна на всех: Саид-ака, Ойбек, ученик).
- **Большая цель** — `Economy/Career.Steps`: порядок шагов не менять, сохраняется номер. Награды: `LevelPerks` (2–20) и `RespectPerks`, применяет их `App/CareerMode.Apply`. Новая награда — строка в таблице и число там же.
- **Заказы на тачку** — `OrderTable.CartGoods`: строка = заказ; `level` — с какого уровня, `vip` — только уважаемым. Гонку с Ойбеком выбирает `Rival.IsRace` по номеру заказа.
- **Новые знакомые** — `PersonaTable` (добавлять только в конец), место у края прохода находит `Personas.Install.Stand`. Порог уважения проверяет разговор, `Take` автопрогона его обходит.

## Вода под ногами, дальние дома, ганч (29.12.2026, ветка `dec24`)
- **Лужи для кода** — `PuddleMap` (все диски с шейдером `Posht/Puddle`; порог формы повторяет шейдер — менять вместе). Следы, брызги, пыль — `App/SeasonWorld.Ground.cs`, меш следов — `WetPrints`.
- **Дальние дома** — `generate_farcity.py` (атлас + `SM_Far_*`), `ChorsuBackdropDresser.FarCity`. UV2 у них — номер комнаты, поэтому импортёр не строит для `SM_Far_*` свою развёртку, а `palettize` хранит слой `Cell`.
- **Группа `Cloth2`** и слой `Arch/GanchCarve` рисует `posht_tex_craft.py`; какая ткань на каком прилавке — `SKIRTS` в `generate_market.py`.

## Звук (29.12.2026, ветка `sound`)
Замысел и устройство — `Docs/superpowers/specs/2026-12-29-sound-design.md`. Зовут звук из любого модуля одной строкой: `Sound.Play("crate_put", точка)`, `Sound.From(кто, "v_ey_man")`, `Sound.Ui("ui_click")`,
петля — `Sound.Loop("sizzle", предмет)`. `AudioSource` руками не создаём, громкость и расстояние в вызове не задаём. Исключение — `StormSound`: играет мимо таблицы и потому делит громкость на `MasterBus.Lift` (общий подъём игры).
- **Движок** — `Scripts/Audio` (`Posht.Audio`): `SoundTable.Rows` — единственное место, где сводится громкость (шина, дБ, дальность, сколько разом); `SoundHost` раздаёт голоса (88, из них петель 34) и усыпляет неслышные; `SoundVoice` — направление, стена, расстояние;
  `SoundSpace` — помещения и двери (звук из зала приходит из портала); `MasterBus` на ухе — эхо, сжатие, предел, LUFS. `AudioReverbZone` и `AudioMixer` не используем: зона не слышна в записи, микшер не собрать кодом.
- **Знаки шины в таблице**: `!` — не звучит в `RespectZone`; `~` — петля бродит по записи, чтобы толпа, вода и огонь не ходили по кругу (мотору и музыке не ставить). Число голосов — на всю строку со звёздочкой, пауза — между одинаковыми именами;
  из звуков `ui_*`, пришедших в один миг, играет главный (`SoundTable.Light` — от лёгких к важным).
- **Библиотека** — `Resources/Audio/<группа>/<имя>_<N>`: 681 звук. Файлы руками не правим, их печёт `SoundScripts` из записей CC0 (`Audio/_Raw~`) и синтеза: рецепт в `cues_<группа>.py` → `bake.py <имя>` → `install.py` (команды — в начале файлов). Музыка — `music.swift`.
- **Новый звук**: рецепт → запечь → `install.py` → строка в `SoundTable` → вызов. Забытое ловит `SoundTests` (нет файла, нет строки, имя с опечаткой, звук никто не зовёт).
- **Новая модель на базаре** — `python3 SoundScripts/silent.py` покажет, какие модели сцены молчат: либо так и надо (скамья), либо нужна строка в `PlaceSounds.Rows`; последней строкой — записи таблицы, под которые моделей не осталось.
- **Живая запись вместо синтеза**: положить `Resources/Audio/rec/<имя>_0.wav` (можно несколько) — она заменит звук библиотеки сама; громкость игра меряет и выравнивает (`SoundLibrary.Trim`). Список реплик для записи людьми — `Docs/VOICE_SHEET.md` (собирает `sheet_voice.py` из `lines.py`).
- **Кто что ведёт**: `Soundscape` — фон, помещения, шаги всех людей, время суток и погода; `PeopleSound` — голоса; `CartSound` — тачка и груз; `PlaceSounds` — прилавки, ремёсла, еда, деревья; `TrafficVoice` — машины; `MetroStation.Voice` — метро;
  `StormSound` — ливень и гроза; `GameSound` — награды, монеты, интерфейс (`GameSound.Sting`).
- **`PoshtShouted`** — «расступитесь»: его шлют и крик игрока, и гудок, и ишак. Голос и надпись — только при `Voice`; новому гудку или колокольчику `voice` не ставить.
- **Проверка**: `PlayShots.Run -soundshots папка место,место…` **без `-batchmode`** (48 мест; `sound_shots/папка/*.wav` + `log.txt`), разбор — `SoundScripts/listen.py папка лист.png` питоном Blender: громкость, перегрузка, тембр, кто сколько вложил. Ориентир: людное место −21…−24 LUFS,
  ровный фон на 6–8 дБ тише суммы. Строка «петли уснули и тут же проснулись» должна быть пустой или с единичными пусками (`SoundLoopTests`). `-smoketest` пишет в отчёт, какие звуки за прогон не прозвучали ни разу; после любого другого автопрогона тот же список — в `sound_tally.txt` рядом с отчётом.
- **Прослушать ушами** — `Docs/SOUND_WALK.md`: где встать, когда и что должно быть слышно.
