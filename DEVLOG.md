# DEVLOG

## M0 — Фундамент (2026-12-08)

**Сделано**
- Установлены Git 2.56 и Git LFS 3.8 (winget). Репозиторий `main`, локальный; `.gitignore` для Unity, LFS для fbx/png/wav/psd и др.
- Проект создан из шаблона URP Blank (Unity 6000.6.12f1, URP 17.6). Удалены туториал-ассеты и SampleScene шаблона.
- Пакеты: Cinemachine 6.6, ProBuilder 6.1, AI Navigation 2.0.17, Localization 1.5.14, Test Framework 1.8. Удалён collab-proxy.
- Структура `Assets/_Project`, asmdef: Posht.Core, Posht.Gameplay.World, Posht.DevTools, Posht.Editor, Posht.Tests.EditMode.
- Core: `EventBus`, `GameBootstrap` (composition root в Boot-сцене, грузит Chorsu), `ProjectLayers`, `SceneNames`.
- Настройки (`Tools/Posht/Setup/Apply Project Settings`): слои, fixed timestep 1/60, solver 10/3, матрица столкновений, имя продукта.
- Генератор `Tools/Posht/Generate Chorsu Greybox`: квартал 300×300 м — купол Чорсу (барабан Ø72 м, 4 портала, бирюзовый купол, 4 кольца прилавков, центральная платформа с пандусами), открытые ряды (фрукты/овощи, нон, посуда, ткани) на приподнятых площадках с бордюрами 0.15 м и съездами, оптовка (Damas, грузовики, паллеты, погрузочная платформа 1.2 м с пандусом), павильон метро + точка спауна, медресе Кукельдаш и мечеть Ходжа Ахрор Вали с зонами уважения, 2 учебных бордюра на пути метро→купол, узкий проход 1.6 м, лужи, застройка по периметру, ростомер (человек 1.75, куб 1 м, тачка 1.4, прилавок 0.9, дыня 0.25).
- Свет «рассвет», туман, `DebugFlyCamera` (ПКМ+WASD, Q/E, Shift, колесо). NavMesh запекается при генерации.
- Boot-сцена, Build Settings: Boot, Chorsu.
- `Tools/Posht/Capture Chorsu Screenshots` — контрольные кадры с 6 точек.

**Тесты**: 19/19 EditMode (EventBus, настройки физики/слоёв, болванка: размеры, ориентиры, ростомер, зоны уважения, NavMesh-пути от метро до купола, колец, оптовки, платформы, рядов, через узкий проход).

**Открытые вопросы на M1**: выбор DI-подхода (ручной composition root vs VContainer); схема Cinemachine-камеры.
