# POSHT-POSHT! Chorsu — заметки для разработки

Мобильная 3D-игра (Unity, URP) про торговлю на базаре Чорсу, Ташкент. Полный дизайн-бриф — у продюсера;
этапы M0–M8, после каждого — стоп и отчёт. История этапов — в `DEVLOG.md`.

## Окружение
- Unity **6000.6.12f1** (`C:\Program Files\Unity\Hub\Editor\6000.6.12f1\Editor\Unity.exe`), URP 17.6, Input System 1.20 (только новый ввод).
- Пакеты (ставятся `Tools/Posht/Setup/Install Packages`, не правкой manifest.json руками):
  Cinemachine 6.6 (наследник CM3, namespace `Unity.Cinemachine`), ProBuilder 6.1, AI Navigation 2.0, Localization 1.5, Test Framework 1.8.
  TextMeshPro входит в `com.unity.ugui` 2.x. Unity Version Control (collab-proxy) удалён — используем git.
- Git + Git LFS, ветка `main`, только локально. LFS-маски в `.gitattributes`.

## Команды (batchmode, редактор должен быть ЗАКРЫТ)
```powershell
$u = "C:\Program Files\Unity\Hub\Editor\6000.6.12f1\Editor\Unity.exe"
# Тесты EditMode
& $u -batchmode -projectPath "C:\Posht posht" -runTests -testPlatform EditMode -testResults results.xml -logFile test.log
# Настройки проекта + генерация сцен Boot и Chorsu
& $u -batchmode -quit -projectPath "C:\Posht posht" -executeMethod Posht.EditorTools.Generators.ChorsuSceneGenerator.GenerateAll -logFile gen.log
# Контрольные скриншоты в Screenshots/ (не в git)
& $u -batchmode -quit -projectPath "C:\Posht posht" -executeMethod Posht.EditorTools.Tools.SceneCapture.Capture -logFile cap.log
```
(`Start-Process ... -Wait`, иначе PowerShell не ждёт Unity.)

## Структура
```
Assets/_Project/
  Scripts/Core          Posht.Core          — без игровой логики: EventBus, GameBootstrap (composition root), ProjectLayers, SceneNames
  Scripts/Gameplay/<M>  Posht.Gameplay.<M>  — по модулю на папку (Player, Cart, Items, Stall, Haggle, Economy, NPC, Reputation, Mentor, PhotoMode, World)
  Scripts/UI            Posht.UI
  Scripts/DevTools      Posht.DevTools      — отладочные штуки (DebugFlyCamera), не игровая логика
  Scripts/Editor        Posht.Editor        — Setup/ (пакеты, настройки), Generators/ (сцены), Tools/
  Tests/EditMode        Posht.Tests.EditMode
  Tests/PlayMode        (asmdef появится с первым PlayMode-тестом)
  Data, Art/{Models,Materials,Textures,VFX}, Audio, Prefabs, Scenes
Assets/Settings         — URP-ассеты из шаблона (PC_/Mobile_RPAsset). Не переносить: на них ссылаются Graphics/Quality.
```
- **asmdef создаётся вместе с первым скриптом модуля** (пустой asmdef даёт предупреждение при каждой компиляции). Пустые папки держит файл `.keep`.
- Gameplay-модули зависят от `Posht.Core`; друг от друга — только по необходимости и без циклов. Экономика/торг/репутация — чистый C# (`noEngineReferences` где возможно), MonoBehaviour — тонкий слой.

## Соглашения
- 1 unit = 1 м, +Z = вперёд/север, pivot у основания. Именование ассетов: `SM_ M_ T_ P_ VFX_`, greybox-материалы `M_GB_*`.
- **Сцены генерируются кодом.** `Chorsu.unity` и `Boot.unity` — производные: ручные правки теряются при `Generate Chorsu Greybox`. Меняем `ChorsuGreyboxBuilder` (вся раскладка — константы в начале файла). YAML сцен/префабов руками не редактируем.
- Генерация детерминирована (`System.Random(42)`), ассеты (материалы, меш купола) перезаписываются с сохранением GUID.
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
