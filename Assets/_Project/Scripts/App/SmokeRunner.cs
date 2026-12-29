using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Posht.Core;
using Posht.Core.Boot;
using Posht.Core.Events;
using Posht.DevTools;
using Posht.Gameplay.Cart;
using Posht.Gameplay.Player;
using Posht.Graphics;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Posht.App
{
    /// <summary>
    /// Автопрогон собранной игры на любой платформе (этап 11+). Включается аргументом командной строки <c>-smoketest</c>:
    /// macOS — <c>Game.app/Contents/MacOS/... -smoketest</c>; Windows — <c>Game.exe -smoketest</c>;
    /// Android — <c>adb shell am start -n com.posht.chorsu/com.unity3d.player.UnityPlayerGameActivity -e unity -smoketest</c>.
    /// Что делает: ждёт сцену Chorsu, берёт тачку с дынями и везёт её к куполу; для LOW/MEDIUM/HIGH по очереди меряет
    /// кадр (без ограничения FPS — запас производительности) и снимает скриншот; ищет «розовые» шейдеры и ошибки в логе.
    /// Итог — строка <c>[SMOKE] RESULT …</c> в логе и <c>smoke_report.md</c> + PNG в Application.persistentDataPath; потом выход.
    /// В обычной игре ничего не делает.
    /// </summary>
    public sealed class SmokeRunner : MonoBehaviour
    {
        sealed class ScriptedInput : IMoveInput
        {
            public Vector2 Move { get; set; }
            public bool WalkHeld { get; set; }
        }

        const float SecondsPerTier = 6f;
        readonly List<string> _errors = new(), _editorErrors = new();
        readonly StringBuilder _report = new();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            var args = System.Environment.GetCommandLineArgs().Select(a => a.Trim().ToLowerInvariant()).ToArray();
            _scenicOnly = args.Contains("-scenic") && !args.Contains("-smoketest");
            _cargoProbe = args.Contains("-cargoprobe"); _haulProbe = args.Contains("-haulprobe");
            _hudShot = args.Contains("-hudshot");
            if (!args.Contains("-smoketest") && !_scenicOnly && !_cargoProbe && !_haulProbe && !_hudShot) return;
            Application.runInBackground = true; // запуск из терминала/adb: окно может быть не в фокусе
            var go = new GameObject("[SmokeRunner]");
            DontDestroyOnLoad(go);
            go.AddComponent<SmokeRunner>();
        }

        void OnEnable() => Application.logMessageReceived += OnLog;
        void OnDisable() => Application.logMessageReceived -= OnLog;

        void OnLog(string msg, string stack, LogType type)
        {
            if (type is LogType.Error or LogType.Exception or LogType.Assert && !msg.StartsWith("[SMOKE]"))
                (EditorOnly(stack) ? _editorErrors : _errors).Add(msg.Split('\n')[0] + (type == LogType.Exception ? " ← " + stack.Split('\n')[0].Trim() : ""));
        }

        /// <summary>Сбой самого редактора (его окна и панели): в стеке есть UnityEditor и нет ни строчки игры. В отчёт идёт отдельно, итог не портит.</summary>
        internal static bool EditorOnly(string stack) => !string.IsNullOrEmpty(stack) && stack.Contains("UnityEditor.") && !stack.Contains("Posht.");

        /// <summary>Только снимки видов (<c>-scenic</c>): быстрая проверка графики без полного автопрогона.</summary>
        static bool _scenicOnly;
        /// <summary><c>-cargoprobe</c>: тачка с дынями бегом от метро — где и когда падает груз (лог [SMOKE]).</summary>
        static bool _cargoProbe;
        /// <summary><c>-haulprobe</c>: только своя партия с оптовки, лавка и финал (≈2 мин; лог [SMOKE]).</summary>
        static bool _haulProbe;
        /// <summary><c>-hudshot</c>: два снимка HUD как его видит игрок (обучение, подсказка клавиш, мини-карта).</summary>
        static bool _hudShot;

        IEnumerator Start()
        {
            string dir = Application.persistentDataPath;
            if (_hudShot)
            {
                yield return new WaitForSeconds(8f);
                ScreenCapture.CaptureScreenshot(Path.Combine(dir, "hud_1.png"));
                yield return new WaitForSeconds(14f);
                ScreenCapture.CaptureScreenshot(Path.Combine(dir, "hud_2.png"));
                yield return new WaitForSeconds(1f);
                // ряды под куполом в полдень: реплики, «Пошт!», гул
                var hi = FindAnyObjectByType<ChorsuSceneInstaller>();
                if (hi && hi.Life)
                {
                    hi.Hud.SetGameMinutes(12 * 60 + 30);
                    var prb = hi.CartController.GetComponent<Rigidbody>();
                    var pos = new Vector3(4f, 0.1f, 27.5f);
                    prb.position = pos; prb.transform.position = pos;
                    prb.transform.rotation = prb.rotation = Quaternion.Euler(0, 180, 0);
                    Physics.SyncTransforms();
                    yield return new WaitForSeconds(9f);
                    GameBootstrap.Current.Events.Publish(new PoshtShouted(pos, Vector3.back, 6f));
                    hi.Life.Speech.Say(prb.transform, "Yo'l bering!", "Дорогу!", 3f);
                    yield return new WaitForSeconds(0.7f);
                    ScreenCapture.CaptureScreenshot(Path.Combine(dir, "hud_3.png"));
                    yield return new WaitForSeconds(0.5f);
                    Debug.Log($"[SMOKE] life: реплик {hi.Life.Lines}, уронили {hi.Life.Drops}, ряды открыты {hi.Life.RowsOpen}");
                    hi.Hud.SetGameMinutes(19 * 60 + 40);
                    yield return new WaitForSeconds(2.5f);
                    Debug.Log($"[SMOKE] life 19:40: ряды открыты {hi.Life.RowsOpen}, реплик {hi.Life.Lines}");
                }
                AutoRun.Quit(0);
                yield break;
            }
            if (_haulProbe)
            {
                ChorsuSceneInstaller inst = null; bool good = true; var log = new StringBuilder();
                for (float w = 0; (inst = FindAnyObjectByType<ChorsuSceneInstaller>()) == null && w < 60f; w += Time.unscaledDeltaTime) yield return null;
                if (inst) { yield return new WaitForSeconds(2f); yield return CareerSteps(inst, log, ok => good &= ok); }
                AutoRun.Quit(inst && good ? 0 : 1);
                yield break;
            }
            if (_cargoProbe)
            {
                ChorsuSceneInstaller inst = null;
                for (float w = 0; (inst = FindAnyObjectByType<ChorsuSceneInstaller>()) == null && w < 60f; w += Time.unscaledDeltaTime) yield return null;
                if (inst) { yield return new WaitForSeconds(1.5f); yield return CargoProbe(inst); }
                AutoRun.Quit(inst ? 0 : 1);
                yield break;
            }
            if (_scenicOnly)
            {
                ChorsuSceneInstaller inst = null;
                for (float w = 0; (inst = FindAnyObjectByType<ChorsuSceneInstaller>()) == null && w < 60f; w += Time.unscaledDeltaTime) yield return null;
                if (inst) { yield return new WaitForSeconds(2f); yield return ScenicShots(inst); }
                AutoRun.Quit(inst ? 0 : 1);
                yield break;
            }
            Log($"start: {Application.platform}, {SystemInfo.deviceModel}, {SystemInfo.graphicsDeviceName} ({SystemInfo.graphicsDeviceType}), " +
                $"RAM {SystemInfo.systemMemorySize} MB, экран {Screen.width}×{Screen.height}, данные: {dir}");

            // Ждём Chorsu (Boot загружает её сам; если стартовали прямо с Chorsu — уже загружена)
            float wait = 0;
            ChorsuSceneInstaller installer = null;
            while ((installer = FindAnyObjectByType<ChorsuSceneInstaller>()) == null && wait < 60f) { wait += Time.unscaledDeltaTime; yield return null; }
            if (!installer) { Finish(false, "сцена Chorsu не загрузилась за 60 с"); yield break; }
            float loadSeconds = Time.realtimeSinceStartup;
            yield return new WaitForSeconds(1.5f);

            var startTier = GraphicsProfileService.Current ? GraphicsProfileService.Current.tier.ToString() : "нет";
            int pink = CountBrokenMaterials(out string pinkList);

            // Ввод «по сценарию»: берём тачку и идём к куполу
            var motor = FindAnyObjectByType<PlayerMotor>();
            var input = new ScriptedInput();
            motor.Init(input, null);
            int melonsStart = installer.Cart.GetComponent<CartCargoZone>().Count();
            installer.CartController.ToggleHarness();
            yield return new WaitForSeconds(0.5f);
            bool harnessed = installer.CartController.IsHarnessed;
            var startPos = motor.transform.position;
            var toDome = -startPos; toDome.y = 0; toDome.Normalize();
            input.WalkHeld = true; // аккуратно, шагом: бегом через учебные бордюры дыни вылетают (так задумано)
            input.Move = new Vector2(toDome.x, toDome.z);

            // Без ограничения кадров — меряем запас, а не vsync
            var config = GraphicsConfig.Load();
            var rows = new List<string>();
            var perfRows = new List<string>();
            using var stats = new PerfStats();
            var tiers = Application.isMobilePlatform ? new[] { GraphicsTier.Low, GraphicsTier.Medium, GraphicsTier.High }
                : new[] { GraphicsTier.Low, GraphicsTier.Medium, GraphicsTier.High, GraphicsTier.Ultra };
            foreach (var tier in tiers)
            {
                var p = config ? config.Get(tier) : null;
                if (p) GraphicsProfileService.Apply(p);
                QualitySettings.vSyncCount = 0;
                Application.targetFrameRate = 1000;
                yield return new WaitForSeconds(1f); // прогрев (шейдеры, LOD)
                var frames = new List<float>();
                long dcSum = 0, trisSum = 0, shadowSum = 0, gcSum = 0, gcMax = 0; double cpuSum = 0, rtSum = 0, gpuSum = 0; int n = 0;
                int gcCollect0 = System.GC.CollectionCount(0);
                for (float t = 0; t < SecondsPerTier; t += Time.unscaledDeltaTime)
                {
                    yield return null;
                    frames.Add(Time.unscaledDeltaTime * 1000f);
                    stats.Tick(Time.unscaledDeltaTime);
                    dcSum += stats.DrawCalls; trisSum += stats.Triangles; shadowSum += stats.ShadowCasters;
                    gcSum += stats.GcBytesThisFrame; gcMax = System.Math.Max(gcMax, stats.GcBytesThisFrame); cpuSum += stats.CpuMainMs; rtSum += stats.CpuRenderMs; gpuSum += stats.GpuMs; n++;
                    // Маршрут: ~30 м от метро к куполу и стоп (дальше — стена купола, тачка бы упёрлась)
                    if (Vector3.Distance(Flat(startPos), Flat(motor.transform.position)) > 30f) input.Move = Vector2.zero;
                }
                frames.Sort();
                float avg = frames.Average(), p95 = frames[(int)(frames.Count * 0.95f)];
                string shot = $"smoke_{Application.platform}_{tier}.png";
                ScreenCapture.CaptureScreenshot(Path.Combine(dir, shot));
                yield return null;
                rows.Add($"| {tier} | {avg:0.0} | {1000f / avg:0} | {p95:0.0} | {(p ? p.targetFrameRate : 0)} | {shot} |");
                n = System.Math.Max(n, 1);
                string gc = PerfStats.DevCountersAvailable ? $"{gcSum / n / 1024f:0.0} / {gcMax / 1024f:0.0}" : "н/д (не Development)";
                perfRows.Add($"| {tier} | {cpuSum / n:0.0} | {rtSum / n:0.0} | {gpuSum / n:0.0} | {dcSum / n} | {trisSum / n / 1000}k | {shadowSum / n} | {(System.GC.CollectionCount(0) - gcCollect0) / SecondsPerTier:0.0} | {gc} |");
                Log($"{tier}: средний кадр {avg:0.0} мс ({1000f / avg:0} FPS без ограничения), p95 {p95:0.0} мс");
                if (tier == GraphicsTier.Medium) _breakdown = Breakdown();
            }
            input.Move = Vector2.zero;
            float travelled = Vector3.Distance(Flat(startPos), Flat(motor.transform.position));
            int melonsEnd = installer.Cart.GetComponent<CartCargoZone>().Count();

            // Вернуть профиль запуска (не оставлять принудительный выбор)
            GraphicsProfileService.ApplyStart();

            // Графика по ТЗ: погода — ливень принудительно (на старте всегда ясно), кадр и замер, затем снова сухо
            var weather = new StringBuilder("\n## Погода (дождь)\n\n");
            bool weatherOk = true;
            yield return WeatherSteps(installer, weather, ok => weatherOk &= ok);
            yield return ScenicShots(installer);

            // Фаза 7: транспорт на базаре — ишак вдоль фруктовых рядов, микровэн по улице у оптовки
            var ride = new StringBuilder();
            bool rideOk = true;
            yield return RideSteps(installer, ride, stats, ok => rideOk &= ok);

            // Ф9: заказы — формула оплаты, три учебных уровня, итог, сохранение
            var orders = new StringBuilder();
            bool ordersOk = true;
            yield return OrdersSteps(installer, orders, ok => ordersOk &= ok);

            // ночь Ф9, п.4: машины на улицах
            var traffic = new StringBuilder();
            bool trafficOk = true;
            yield return TrafficSteps(installer, traffic, ok => trafficOk &= ok);

            // ночь Ф9, п.5: торг, реплики толпы, дыни бьются
            var lively = new StringBuilder();
            bool livelyOk = true;
            yield return LivelySteps(installer, lively, ok => livelyOk &= ok);

            // места на пустых участках: канатоходцы, мастера, блошиный рынок, двор махалли
            var places = new StringBuilder();
            bool placesOk = true;
            yield return PlacesSteps(installer, places, ok => placesOk &= ok);
            yield return FriendSteps(installer, places, ok => placesOk &= ok);
            yield return CareerSteps(installer, places, ok => placesOk &= ok);

            _report.AppendLine($"# Smoke test — {Application.platform}");
            _report.AppendLine();
            _report.AppendLine($"- Устройство: {SystemInfo.deviceModel}; GPU: {SystemInfo.graphicsDeviceName} ({SystemInfo.graphicsDeviceType}); RAM {SystemInfo.systemMemorySize} МБ; экран {Screen.width}×{Screen.height}");
            _report.AppendLine($"- Загрузка до сцены Chorsu: {loadSeconds:0.0} с; стартовый профиль (Auto): {startTier}");
            _report.AppendLine($"- Тачка взята: {(harnessed ? "да" : "НЕТ")}; пройдено с тачкой: {travelled:0} м; дынь в тачке: {melonsStart} → {melonsEnd}");
            _report.AppendLine($"- Сломанные (розовые) материалы: {pink}{(pink > 0 ? " — " + pinkList : "")}");
            _report.AppendLine($"- Ошибок в логе: {_errors.Count}");
            foreach (var e in _errors.Distinct().Take(10)) _report.AppendLine($"  - {e}");
            if (_editorErrors.Count > 0) _report.AppendLine($"- Сбои самого редактора Unity (не игры): {_editorErrors.Count}");
            foreach (var e in _editorErrors.Distinct().Take(5)) _report.AppendLine($"  - {e}");
            _report.AppendLine();
            _report.AppendLine("| Профиль | Кадр, мс | FPS без ограничения | p95, мс | Цель FPS в игре | Скриншот |");
            _report.AppendLine("|---|---|---|---|---|---|");
            foreach (var r in rows) _report.AppendLine(r);
            _report.AppendLine();
            _report.AppendLine("| Профиль | CPU, мс | CPU рендер, мс | GPU, мс | Draw calls | Треуг. | Тени (объектов) | Сборок GC в сек | GC КБ/кадр сред./пик |");
            _report.AppendLine("|---|---|---|---|---|---|---|---|---|");
            foreach (var r in perfRows) _report.AppendLine(r);

            _report.AppendLine();
            _report.Append(_breakdown);
            _report.AppendLine();
            _report.AppendLine("## Транспорт на базаре (Фаза 7)");
            _report.AppendLine();
            _report.Append(ride);
            _report.AppendLine();
            _report.AppendLine("## Заказы и прогресс (Ф9)");
            _report.AppendLine();
            _report.Append(orders);
            _report.AppendLine();
            _report.AppendLine("## Машины на улицах (ночь Ф9)");
            _report.AppendLine();
            _report.Append(traffic);
            _report.AppendLine();
            _report.AppendLine("## Торг, толпа, дыни (ночь Ф9)");
            _report.AppendLine();
            _report.Append(lively);
            _report.AppendLine();
            _report.AppendLine("## Новые места на улице");
            _report.AppendLine();
            _report.Append(places);
            _report.Append(weather);

            bool ok = pink == 0 && _errors.Count == 0 && harnessed && travelled > 5f && melonsEnd >= melonsStart - 2 && rideOk && ordersOk && trafficOk && livelyOk && placesOk && weatherOk;
            Finish(ok, ok ? "всё в порядке" : "есть проблемы — см. отчёт");
        }

        // ------------------------------------------------------------ зелень и вода v2: виды без HUD
        /// <summary>Снимки красивых мест главной камерой без HUD.</summary>
        IEnumerator ScenicShots(ChorsuSceneInstaller installer)
        {
            // Ведём главную камеру напрямую (Cinemachine на время выключен): клон камеры с её компонентами
            // ломал следующие шаги. HUD прячем, после — всё возвращаем.
            var cam = Camera.main;
            if (!cam) yield break;
            var brain = cam.GetComponent<Unity.Cinemachine.CinemachineBrain>();
            var pos0 = cam.transform.position; var rot0 = cam.transform.rotation;
            var atm = installer.Atmosphere;
            float radius0 = atm ? atm.emitterRadius : 0f;
            var hidden = FindObjectsByType<Canvas>(FindObjectsInactive.Exclude, FindObjectsSortMode.None).Where(c => c.enabled && c.isRootCanvas).ToList();
            foreach (var c in hidden) c.enabled = false;
            if (brain) brain.enabled = false;
            var shots = new (string file, Vector3 pos, Vector3 look)[]
            {
                // интерьер Чорсу 17.12: решётка свода и галерея второго этажа, вид с галереи вниз
                ("smoke_scene_gallery.png", new Vector3(0f, 1.7f, -17.8f), new Vector3(6f, 7.5f, 30f)),
                ("smoke_scene_gallery_top.png", new Vector3(-2.5f, 6.2f, 32.6f), new Vector3(0f, 0.5f, 0f)),
                ("smoke_scene_gallery_stair.png", new Vector3(15.2f, 1.7f, 26.4f), new Vector3(24.5f, 2.4f, 24.5f)),
                // земля крупно (глубина плитки/асфальта, ямы, заплатки): низко и под острым углом
                ("smoke_scene_ground_tiles.png", new Vector3(3f, 1.1f, 45f), new Vector3(8f, 0f, 39.5f)),
                ("smoke_scene_ground_road.png", new Vector3(40f, 1.3f, 131.5f), new Vector3(47f, 0f, 135f)),
                ("smoke_scene_ground_road2.png", new Vector3(131.5f, 1.3f, -20f), new Vector3(135f, 0f, -12f)),
                ("smoke_scene_ground_yard.png", new Vector3(-55f, 1.4f, 60f), new Vector3(-50f, 0f, 54f)),
                ("smoke_scene_fountain.png", new Vector3(-17.5f, 2.3f, 64.5f), new Vector3(-24f, 1.0f, 72f)),
                ("smoke_scene_aryk.png", new Vector3(-12f, 1.7f, 112.5f), new Vector3(-40f, 0.3f, 117f)),
                ("smoke_scene_metro.png", new Vector3(25f, 2.0f, 86f), new Vector3(25f, 2.6f, 106f)),
                ("smoke_scene_puddle.png", new Vector3(2.0f, 0.9f, 59.6f), new Vector3(0.5f, 1.4f, 36f)),
                ("smoke_scene_lilac.png", new Vector3(50f, 2.0f, 30f), new Vector3(41f, 1.2f, 41f)),
                ("smoke_scene_road.png", new Vector3(19f, 1.7f, 128.6f), new Vector3(31f, 0.2f, 136f)),
                ("smoke_scene_lawn.png", new Vector3(-8f, 1.5f, 126.5f), new Vector3(-36f, 0.4f, 119f)),
                ("smoke_scene_corner.png", new Vector3(122f, 2.2f, 122f), new Vector3(136f, 0.5f, 100f)),
                ("smoke_scene_busstop.png", new Vector3(-4f, 1.8f, 124.5f), new Vector3(-13f, 1.6f, 131f)),
                ("smoke_scene_zebra.png", new Vector3(-30f, 4.5f, 125f), new Vector3(-30f, 0f, 135f)),
                // купол и ряды: фасад, основание стены, вид изнутри
                ("smoke_scene_dome.png", new Vector3(10f, 1.8f, 62f), new Vector3(0f, 9f, 0f)),
                ("smoke_scene_domewall.png", new Vector3(-12f, 1.6f, 46f), new Vector3(-18f, 2.5f, 31f)),
                ("smoke_scene_inside.png", new Vector3(0f, 1.7f, 24f), new Vector3(0f, 2.5f, 0f)),
                ("smoke_scene_domeclose.png", new Vector3(13f, 1.7f, 47f), new Vector3(3f, 15f, 28f)),
                ("smoke_scene_insideup.png", new Vector3(6f, 1.7f, 18f), new Vector3(0f, 14f, 0f)),
                ("smoke_scene_rows.png", new Vector3(75f, 2.1f, 23.5f), new Vector3(75f, 1.5f, 48f)),
            };
            foreach (var (file, pos, look) in shots)
            {
                // время И кадры: первый кадр на новом месте бывает долгим (компиляция шейдеров) и «съедает» ожидание
                float ms = 0; int mn = 0;
                for (float t = 0, f = 0; t < 2.4f || f < 60; t += Mathf.Min(Time.unscaledDeltaTime, 0.1f), f++)
                {
                    cam.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(look - pos));
                    yield return null;
                    if (f >= 30) { ms += Time.unscaledDeltaTime * 1000f; mn++; }
                }
                ScreenCapture.CaptureScreenshot(Path.Combine(Application.persistentDataPath, file));
                yield return null; yield return null;
                Log($"вид: {file}, кадр {(mn > 0 ? ms / mn : 0):0.0} мс");
            }
            // текстуры (этап 6): палатка «Сюзане» и дыня крупно — ищем ближайшие к старту, ракурс в их осях (фасад +z)
            var tex = new List<(string file, Vector3 pos, Vector3 look)>();
            var stall = FindObjectsByType<LODGroup>(FindObjectsSortMode.None)
                .Where(g => g.name.StartsWith("SM_Stall_Suzani"))
                .OrderBy(g => (g.transform.position - pos0).sqrMagnitude).FirstOrDefault();
            if (stall)
            {
                var t = stall.transform;
                tex.Add(("smoke_scene_tex_suzani.png", t.TransformPoint(new Vector3(0.9f, 1.65f, 3.4f)), t.TransformPoint(new Vector3(0f, 1.3f, -0.4f))));
                tex.Add(("smoke_scene_tex_suzani_close.png", t.TransformPoint(new Vector3(0.5f, 1.35f, 1.5f)), t.TransformPoint(new Vector3(-0.2f, 1.1f, -0.9f))));
            }
            else Log("вид текстур: палатка «Сюзане» не найдена");
            var melon = FindObjectsByType<MeshFilter>(FindObjectsSortMode.None)
                .Where(m => m.sharedMesh && m.sharedMesh.name.StartsWith("SM_Melon_V"))
                .OrderBy(m => (m.transform.position - pos0).sqrMagnitude).FirstOrDefault();
            if (melon)
            {
                var p = melon.GetComponent<Renderer>().bounds.center;
                tex.Add(("smoke_scene_tex_melon.png", p + new Vector3(0.35f, 0.25f, 0.35f), p));
            }
            // товары (этап 6, раскатка): ящики с горками-«россыпями» крупно и один прилавок издалека
            foreach (var (prefix, tag) in new[] { ("SM_Stall_Fruit", "fruit"), ("SM_Stall_Vegetable", "veg"),
                                                  ("SM_Stall_DriedFruit", "dried"), ("SM_Stall_Bread", "bread") })
            {
                var sg = FindObjectsByType<LODGroup>(FindObjectsSortMode.None)
                    .Where(g => g.name.StartsWith(prefix))
                    .OrderBy(g => (g.transform.position - pos0).sqrMagnitude).FirstOrDefault();
                if (!sg) { Log($"вид текстур: {prefix} не найден"); continue; }
                var tr = sg.transform;
                tex.Add(($"smoke_scene_tex_{tag}.png", tr.TransformPoint(new Vector3(0.35f, 1.55f, 1.6f)), tr.TransformPoint(new Vector3(0f, 0.95f, -0.4f))));
                if (tag == "fruit")
                    tex.Add(("smoke_scene_tex_fruit_far.png", tr.TransformPoint(new Vector3(1.2f, 1.9f, 6.5f)), tr.TransformPoint(new Vector3(0f, 1.0f, -0.4f))));
            }
            // палатки (этап 6, раскатка): навес-икат, подзор-сюзане, дерево — общий план от покупателя
            foreach (var (prefix, tag) in new[] { ("SM_Stall_Textile", "textile"), ("SM_Stall_Sweets", "sweets"),
                                                  ("SM_Stall_Adras", "adras"), ("SM_Stall_Copper", "copper") })
            {
                var sg = FindObjectsByType<LODGroup>(FindObjectsSortMode.None)
                    .Where(g => g.name.StartsWith(prefix))
                    .OrderBy(g => (g.transform.position - pos0).sqrMagnitude).FirstOrDefault();
                if (!sg) { Log($"вид текстур: {prefix} не найден"); continue; }
                var tr = sg.transform;
                tex.Add(($"smoke_scene_stall_{tag}.png", tr.TransformPoint(new Vector3(0.7f, 1.6f, 4.0f)), tr.TransformPoint(new Vector3(0f, 1.5f, -0.4f))));
            }
            // здания и интерьер (этап 6, группа Arch): стол зала (плитка, мрамор, майолика), лавка галереи (резьба), фасад (икат маркиз)
            foreach (var (prefix, tag) in new[] { ("SM_HallCounter_W30", "hall"), ("SM_GalleryCounter_W22", "gallery") })
            {
                var sg = FindObjectsByType<LODGroup>(FindObjectsSortMode.None)
                    .Where(g => g.name.StartsWith(prefix))
                    .OrderBy(g => (g.transform.position - pos0).sqrMagnitude).FirstOrDefault();
                if (!sg) { Log($"вид Arch: {prefix} не найден"); continue; }
                var tr = sg.transform;
                tex.Add(($"smoke_scene_arch_{tag}.png", tr.TransformPoint(new Vector3(0.4f, 1.6f, 3.4f)), tr.TransformPoint(new Vector3(0f, 1.0f, -0.6f))));
            }
            {
                var house = FindObjectsByType<LODGroup>(FindObjectsSortMode.None)
                    .Where(g => g.transform.parent && g.transform.parent.name.StartsWith("House_"))
                    .OrderBy(g => (g.transform.position - pos0).sqrMagnitude).FirstOrDefault();
                if (house)
                {
                    var hp = house.transform.position;
                    var dir = pos0 - hp; dir.y = 0f; dir = dir.sqrMagnitude > 1e-4f ? dir.normalized : Vector3.back;
                    tex.Add(("smoke_scene_arch_facade.png", hp + dir * 13f + Vector3.up * 2.2f, hp + Vector3.up * 2.2f));
                }
                else Log("вид Arch: House_* не найден");
            }
            // порталы купола (этап 6, Arch): ганчевые панели на пилонах снаружи и резные стенки проезда изнутри (портал a=0: +Z от центра купола)
            {
                var dg = FindObjectsByType<LODGroup>(FindObjectsSortMode.None).FirstOrDefault(g => g.name.StartsWith("SM_ChorsuDome"));
                if (dg)
                {
                    var tr = dg.transform;
                    tex.Add(("smoke_scene_arch_portal.png", tr.TransformPoint(new Vector3(1f, 5.5f, 55f)), tr.TransformPoint(new Vector3(0f, 6.2f, 37f))));
                    tex.Add(("smoke_scene_arch_passage.png", tr.TransformPoint(new Vector3(0f, 1.7f, 46f)), tr.TransformPoint(new Vector3(0f, 2.4f, 36f))));
                }
                else Log("вид Arch: SM_ChorsuDome не найден");
            }
            // люди (этап 6, одежда): адрас-чапан/платье, тюбетейка, деним, хлопок — кадры спереди с 2.4 м
            foreach (var who in new[] { "SaidAka", "Opa", "Elder", "FruitSeller", "Hero", "Kelin" })
            {
                var smr = FindObjectsByType<SkinnedMeshRenderer>(FindObjectsSortMode.None)
                    .Where(r => r.name == $"SM_{who}_Body")
                    .OrderBy(r => (r.bounds.center - pos0).sqrMagnitude).FirstOrDefault();
                if (!smr) { Log($"вид людей: {who} не найден"); continue; }
                var c = smr.bounds.center; var fwd = smr.transform.root.forward; fwd.y = 0f; fwd = fwd.normalized;
                tex.Add(($"smoke_scene_people_{who}.png", c + fwd * 2.4f + Vector3.up * 0.25f, c + Vector3.up * 0.1f));
            }
            // транспорт (этап 7): припаркованная арба с дыней (дерево/мешки в Wood) и тележка героя сбоку
            foreach (var (nm, file, dist) in new[] { ("SM_DonkeyCart_Melons", "smoke_scene_cart_arava.png", 3.6f), ("Art_Body", "smoke_scene_cart_hero.png", 2.3f),
                ("SM_Donkey_Khurjun", "smoke_scene_cart_donkey.png", 3.0f), ("SM_Horse_Saddled", "smoke_scene_cart_horse.png", 3.6f) })
            {
                var mr = FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None)
                    .Where(r => r.name.StartsWith(nm) && !r.name.Contains("LOD1") && !r.name.Contains("LOD2"))
                    .OrderBy(r => (r.bounds.center - pos0).sqrMagnitude).FirstOrDefault();
                if (!mr) { Log($"вид транспорта: {nm} не найден"); continue; }
                var c = mr.bounds.center; var side = mr.transform.right; side.y = 0f; side = side.normalized;
                tex.Add((file, c + side * dist + Vector3.up * 0.9f, c));
            }
            // машины (этап 7в): салон сквозь боковое окно у каждого трафик-автомобиля (их 4; имя Traffic_<модель>_N берём как есть);
            // машину замораживаем — иначе уедет из кадра
            var traffic = FindFirstObjectByType<StreetTraffic>();
            if (!traffic) Log("вид машин: StreetTraffic не найден");
            else
                for (int ci = 0; ci < traffic.transform.childCount; ci++)
                {
                    var car = traffic.transform.GetChild(ci);
                    if (!car.name.StartsWith("Traffic_")) continue;
                    foreach (var mb in car.GetComponents<MonoBehaviour>()) mb.enabled = false;
                    var c = car.position + Vector3.up * 0.8f;
                    Log($"вид машин: {car.name} @ {car.position}");
                    tex.Add(($"smoke_scene_car_{car.name}.png", c + car.right * 1.45f + Vector3.up * 0.65f - car.forward * 0.25f, c + Vector3.up * 0.05f - car.forward * 0.2f));
                }
            foreach (var (file, pos, look) in tex)
            {
                for (int f = 0; f < 45; f++) { cam.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(look - pos)); yield return null; }
                ScreenCapture.CaptureScreenshot(Path.Combine(Application.persistentDataPath, file));
                yield return null; yield return null;
                Log($"вид: {file}");
            }
            // снимки сделаны — поток снова едет (иначе проверка машин ниже видит стоящие)
            if (traffic) foreach (var tc in traffic.Cars) if (tc) tc.enabled = true;
            // закат: те же места в 19:25 (низкое тёплое солнце, длинные тени)
            var day = atm ? atm.GetComponent<DayCycle>() : null;
            if (day)
            {
                var minutes0 = day.Minutes;
                day.Minutes = () => 19 * 60 + 25;
                foreach (var (file, pos, look) in new[] {
                    ("smoke_scene_sunset_fountain.png", new Vector3(-15.5f, 2.0f, 63.5f), new Vector3(-24f, 1.6f, 72f)),
                    ("smoke_scene_sunset_road.png", new Vector3(-4f, 1.8f, 124.5f), new Vector3(-40f, 1.2f, 134f)),
                    ("smoke_scene_sunset_inside.png", new Vector3(0f, 1.7f, 24f), new Vector3(0f, 2.5f, 0f)),
                    ("smoke_scene_sunset_dome.png", new Vector3(10f, 1.8f, 62f), new Vector3(0f, 9f, 0f)),
                    // ночь 21:30: фонари, уличные светильники, окна домов, луна и звёзды
                    ("smoke_scene_night_fountain.png", new Vector3(-15.5f, 2.0f, 63.5f), new Vector3(-24f, 1.6f, 72f)),
                    ("smoke_scene_night_road.png", new Vector3(-4f, 1.8f, 124.5f), new Vector3(-40f, 1.2f, 134f)),
                    ("smoke_scene_night_rows.png", new Vector3(75f, 2.1f, 23.5f), new Vector3(75f, 1.5f, 48f)),
                    ("smoke_scene_night_inside.png", new Vector3(0f, 1.7f, 24f), new Vector3(0f, 2.5f, 0f)),
                    // фонари 17.12: прилавки рядов вблизи, тротуар с hi-tech и консольными
                    ("smoke_scene_night_stalls.png", new Vector3(62f, 1.7f, 28f), new Vector3(75f, 1.4f, 40f)),
                    ("smoke_scene_night_street.png", new Vector3(100f, 1.8f, 126f), new Vector3(60f, 2.5f, 134f)),
                    ("smoke_scene_night_garland.png", new Vector3(50f, 1.6f, 32.55f), new Vector3(70f, 2.2f, 32.55f)),
                    ("smoke_scene_night_sky.png", new Vector3(10f, 1.6f, 70f), new Vector3(-20f, 30f, 20f)) })
                {
                    if (file.Contains("_night_")) day.Minutes = () => 21 * 60 + 30;
                    for (float t = 0, f = 0; t < 2.4f || f < 60; t += Mathf.Min(Time.unscaledDeltaTime, 0.1f), f++)
                    {
                        cam.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(look - pos));
                        yield return null;
                    }
                    ScreenCapture.CaptureScreenshot(Path.Combine(Application.persistentDataPath, file));
                    yield return null; yield return null;
                    Log($"вид: {file} (ночь {day.Night:0.00}, огней {(atm && atm.night ? atm.night.Lit : -1)})");
                }
                day.Minutes = minutes0;
            }
            foreach (var c in hidden) if (c) c.enabled = true;
            cam.transform.SetPositionAndRotation(pos0, rot0);
            if (brain) brain.enabled = true;
            if (atm) atm.emitterRadius = radius0;
        }

        // ------------------------------------------------------------ графика по ТЗ: погода
        IEnumerator WeatherSteps(ChorsuSceneInstaller installer, StringBuilder r, System.Action<bool> result)
        {
            void Check(bool ok, string what) { r.AppendLine($"- {(ok ? "✅" : "❌")} {what}"); if (!ok) result(false); Log($"weather {(ok ? "OK" : "FAIL")} {what}"); }
            var atm = installer.Atmosphere;
            Check(atm, "атмосфера на месте");
            if (!atm) yield break;
            var w = atm.Weather;
            Check(w.Rain == 0f && w.Wet == 0f, $"старт ясный и сухой (дождь {w.Rain:0.00}, мокро {w.Wet:0.00})");
            w.Snap(true);
            yield return new WaitForSeconds(1.5f);
            var frames = new List<float>();
            for (float t = 0; t < 2f; t += Time.unscaledDeltaTime) { yield return null; frames.Add(Time.unscaledDeltaTime * 1000f); }
            int drops = atm.RainFx ? atm.RainFx.particleCount : 0;
            Check(drops > 50, $"ливень: капель {drops}, мокро {w.Wet:0.00}, кадр {frames.Average():0.0} мс ({GraphicsProfileService.Current?.tier})");
            ScreenCapture.CaptureScreenshot(Path.Combine(Application.persistentDataPath, "smoke_rain.png"));
            yield return null;
            w.Snap(false);
            w.Forced = null;
            yield return new WaitForSeconds(0.3f);
            Check(atm.RainFx == null || !atm.RainFx.gameObject.activeSelf, "дождь выключился");
            r.AppendLine("\nСкриншот: smoke_rain.png");
        }

        // ------------------------------------------------------------ ночь Ф9: машины на улицах

        IEnumerator TrafficSteps(ChorsuSceneInstaller installer, StringBuilder r, System.Action<bool> result)
        {
            void Check(bool ok, string what) { r.AppendLine($"- {(ok ? "✅" : "❌")} {what}"); if (!ok) result(false); Log($"traffic {(ok ? "OK" : "FAIL")} {what}"); }
            var tr = installer.Traffic;
            Check(tr, "поток машин поставлен (StreetTraffic)");
            if (!tr) yield break;
            for (float t = 0; t < 3f && !tr.Ready; t += Time.deltaTime) yield return null;
            if (tr.Ready && tr.Configured == 0) { Check(true, "машины на улицах отключены решением от 20.12 — поток не проверяем"); yield break; }
            Check(tr.Ready && tr.Cars.Count >= 2, $"{tr.RouteInfo}; машин {tr.Cars.Count} ({string.Join(", ", tr.Cars.Select(c => c.Title))})");
            if (!tr.Ready || tr.Cars.Count == 0) yield break;

            // едут: за 4 с каждая прошла заметный путь
            var s0 = tr.Cars.Select(c => c.Odometer).ToArray();
            yield return new WaitForSeconds(4f);
            var moved = tr.Cars.Select((c, i) => c.Odometer - s0[i]).ToArray();
            Check(moved.Count(m => m > 8f) >= tr.Cars.Count - 1, "машины едут: за 4 с " + string.Join(", ", moved.Select(m => $"{m:0} м")));

            // «пешеход» (кинематическая коробка на слое Player) в 14 м перед первой машиной: тормозит, не наезжает, сигналит
            TrafficCar car = null;
            for (float t = 0; t < 10f && car == null; t += 0.25f)
            {
                car = tr.Cars.FirstOrDefault(c => !c.Hidden && c.Speed > 3f && c.Lane.Length - c.S > 30f);
                if (car == null) yield return new WaitForSeconds(0.25f);
            }
            Check(car != null, "нашлась машина на ходу с запасом полосы ≥ 30 м");
            if (car == null) yield break;
            var bp = car.Lane.At(car.S + 16f); var bf = car.Lane.Dir;
            var block = GameObject.CreatePrimitive(PrimitiveType.Cube);
            block.name = "SmokeTrafficBlock";
            block.layer = Posht.Core.ProjectLayers.Player;
            block.transform.SetPositionAndRotation(bp + Vector3.up * 0.9f, Quaternion.LookRotation(bf));
            block.transform.localScale = new Vector3(0.6f, 1.8f, 0.4f);
            var brb = block.AddComponent<Rigidbody>(); brb.isKinematic = true;
            int stops0 = car.Stops, honks0 = tr.Honks;
            yield return new WaitForSeconds(5f);
            bool respect = Posht.Gameplay.World.RespectZone.Contains(car.transform.position);
            float gap = car.LastGap;
            Check(car.Speed < 0.3f && car.Stops > stops0, $"{car.Title} остановился перед «пешеходом»: скорость {car.Speed * 3.6f:0} км/ч, зазор {gap:0.0} м");
            Check(gap > 0.3f && gap < 3.5f, $"зазор до препятствия {gap:0.00} м (0.3…3.5)");
            Check(respect ? tr.Honks == honks0 : tr.Honks > honks0, respect ? "в зоне уважения — не сигналит" : $"постоял — посигналил ({tr.Honks - honks0} раз)");

            // снимок: временная камера сбоку от машины
            var camGo = new GameObject("SmokeTrafficCam");
            var cam = camGo.AddComponent<Camera>();
            cam.depth = 100f; cam.fieldOfView = 50f;
            var side = Vector3.Cross(Vector3.up, car.transform.forward);
            camGo.transform.position = car.transform.position + side * 7f - car.transform.forward * 4f + Vector3.up * 2.5f;
            camGo.transform.LookAt(car.transform.position + car.transform.forward * 3f + Vector3.up * 0.8f);
            yield return null; yield return new WaitForEndOfFrame();
            ScreenCapture.CaptureScreenshot(Path.Combine(Application.persistentDataPath, "smoke_traffic.png"));
            yield return null; yield return null;
            Destroy(camGo);

            // убрали — поехал дальше
            float sBefore = car.S;
            Destroy(block);
            yield return new WaitForSeconds(3f);
            Check(car.S - sBefore > 5f, $"препятствие ушло — поехал дальше ({car.S - sBefore:0} м за 3 с)");
            r.AppendLine();
            r.AppendLine("Скриншот: smoke_traffic.png");
        }

        // ------------------------------------------------------------ ночь Ф9, п.5: торг, толпа, дыни

        /// <summary>Места на улице: канатоходец идёт по канату, кузнец достаёт до наковальни и клещей, мяч летает, находка
        /// засчитывается один раз, к новым точкам заказов есть пешая дорога.</summary>
        IEnumerator PlacesSteps(ChorsuSceneInstaller installer, StringBuilder r, System.Action<bool> result)
        {
            void Check(bool ok, string what) { r.AppendLine($"- {(ok ? "✅" : "❌")} {what}"); if (!ok) result(false); Log($"places {(ok ? "OK" : "FAIL")} {what}"); }
            var p = StreetPlaces.Current;
            Check(p && p.ClothCount == 16, $"места поставлены, подстилок на блошином рынке {(p ? p.ClothCount : 0)}");
            if (!p) yield break;
            var body = installer.CartController.GetComponent<Rigidbody>();
            IEnumerator Go(Vector3 at)
            {
                body.position = at; body.transform.position = at; body.linearVelocity = Vector3.zero;
                Physics.SyncTransforms();
                yield return new WaitForSeconds(3f);                              // камера догоняет, люди включаются
            }

            yield return Go(new Vector3(-64f, 0.2f, 44f));
            Check(installer.Hud.MapPlacesShown >= 1, $"на мини-карте виден значок места: {installer.Hud.MapPlacesShown}");
            ScreenCapture.CaptureScreenshot(Path.Combine(Application.persistentDataPath, "smoke_places_hud.png"));
            yield return null; yield return null;
            var rope = FindAnyObjectByType<RopeWalker>();
            Check(rope, "канатоходец на канате");
            if (rope)
            {
                float x0 = rope.X, moved = 0f, off = 0f;
                for (float t = 0; t < 7f; t += Time.deltaTime)
                {
                    yield return null;
                    moved = Mathf.Max(moved, Mathf.Abs(rope.X - x0));
                    var at = rope.rig.InverseTransformPoint(rope.body.position);
                    off = Mathf.Max(off, Mathf.Abs(at.y - RopeWalker.HeightAt(at.x)) + Mathf.Abs(at.z));
                }
                Check(moved > 1f && off < 0.02f, $"идёт: за 7 с {moved:0.0} м, от каната отклонился на {off * 100f:0.0} см");
            }

            yield return Go(new Vector3(89f, 0.2f, -6f));
            var smith = FindObjectsByType<Craftsman>(FindObjectsSortMode.None).FirstOrDefault(c => c.work == Craftsman.Work.Hammer);
            Check(smith, "кузнец у наковальни");
            if (smith)
            {
                var a = smith.GetComponent<Animator>();
                var left = a.GetBoneTransform(HumanBodyBones.LeftHand);
                var cull = a.cullingMode; a.cullingMode = AnimatorCullingMode.AlwaysAnimate;      // люди за кадром замирают: без этого проверка мерит застывшую позу
                int hits0 = smith.Hits;
                float reach = 0f, strike = 9f;
                for (float t = 0; t < 6f; t += Time.deltaTime)
                {
                    yield return new WaitForEndOfFrame();
                    reach = Mathf.Max(reach, Vector3.Distance(left.position, smith.HoldPoint));
                    strike = Mathf.Min(strike, Vector3.Distance(smith.tool.TransformPoint(0f, -0.1f, 0.32f), smith.target.position));
                }
                a.cullingMode = cull;
                Check(smith.Hits - hits0 >= 3, $"бьёт: ударов за 6 с — {smith.Hits - hits0}");
                Check(reach < 0.14f && strike < 0.14f, $"левая рука у клещей (промах {reach * 100f:0} см), молот достаёт до железа (промах {strike * 100f:0} см)");
            }

            yield return Go(new Vector3(-41f, 0.2f, 99f));
            var game = FindAnyObjectByType<BallGame>();
            int kicks0 = game ? game.Kicks : 0;
            yield return new WaitForSeconds(5f);
            Check(game && game.Kicks - kicks0 >= 3, $"во дворе играют в мяч: ударов за 5 с — {(game ? game.Kicks - kicks0 : 0)}");
            if (game)
            {
                var mid = Vector3.zero;
                foreach (var k in game.kids) mid += k.transform.position / game.kids.Length;
                yield return Go(mid + Vector3.up * 0.2f);
                float wait = 0f;
                while (game.PlayerKicks == 0 && wait < 10f) { wait += Time.deltaTime; yield return null; }
                Check(game.PlayerKicks > 0, $"игрок в кругу отбил мяч (ждал ещё {wait:0.0} с)");
            }

            var money = installer.Orders ? installer.Orders.Progress : null;
            if (p.NextFind is { } cloth && money != null)
            {
                int m0 = money.Money, f0 = p.Found;
                var street = p.transform.Find("Flea").position;
                yield return Go(cloth + Vector3.ProjectOnPlane(street - cloth, Vector3.up).normalized * 2f + Vector3.up * 0.2f);
                Check(p.Found == f0 + 1 && money.Money > m0, $"постоял у подстилки — находка {p.Found}/{StreetPlaces.Finds.Length}, +{money.Money - m0} сум");
                Check(!p.TakeFind(0) || p.Found == f0 + 2, "вторая такая же не выдаётся");
            }
            else Check(false, "находки не разложены по подстилкам");

            // мостики: пешая дорога идёт по настилу, а не по воде рядом
            foreach (var (name, a, b) in new[] { ("двор махалли", new Vector3(-41f, 0f, 98.4f), new Vector3(-41f, 0f, 103.4f)), ("ряды тканей", new Vector3(-42.9f, 0f, -16f), new Vector3(-48.2f, 0f, -16f)), ("аллея", new Vector3(-27f, 0f, 113.2f), new Vector3(-27f, 0f, 118.4f)) })
            {
                var path = new UnityEngine.AI.NavMeshPath();
                float len = 0f, top = 0f;
                if (UnityEngine.AI.NavMesh.SamplePosition(a, out var ha, 1.2f, -1) && UnityEngine.AI.NavMesh.SamplePosition(b, out var hb, 1.2f, -1)) UnityEngine.AI.NavMesh.CalculatePath(ha.position, hb.position, -1, path);
                for (int i = 1; i < path.corners.Length; i++) len += Vector3.Distance(path.corners[i - 1], path.corners[i]);
                if (UnityEngine.AI.NavMesh.SamplePosition((a + b) / 2f + Vector3.up * 0.46f, out var mid, 0.35f, -1)) top = mid.position.y;
                Check(path.status == UnityEngine.AI.NavMeshPathStatus.PathComplete && len is > 1f and < 8f && top > 0.3f, $"мостик «{name}»: путь {len:0.0} м, настил на высоте {top:0.00} м");
            }

            foreach (var spot in new[] { Posht.Gameplay.Economy.OrderTable.Spots.Crafts, Posht.Gameplay.Economy.OrderTable.Spots.Mahalla })
            {
                var from = OrderSpots.Get(Posht.Gameplay.Economy.OrderTable.Spots.FruitRows, Vector3.zero);
                var path = new UnityEngine.AI.NavMeshPath();
                bool ok = UnityEngine.AI.NavMesh.CalculatePath(from, OrderSpots.Get(spot, Vector3.zero), UnityEngine.AI.NavMesh.AllAreas, path) && path.status == UnityEngine.AI.NavMeshPathStatus.PathComplete;
                Check(ok, $"к точке «{spot}» есть пешая дорога от фруктовых рядов");
            }
        }

        /// <summary>Постоянные знакомые: все двенадцать поручений подряд, мини-игры проходит сам повар.</summary>
        IEnumerator FriendSteps(ChorsuSceneInstaller installer, StringBuilder r, System.Action<bool> result)
        {
            void Check(bool ok, string what) { r.AppendLine($"- {(ok ? "✅" : "❌")} {what}"); if (!ok) result(false); Log($"friends {(ok ? "OK" : "FAIL")} {what}"); }
            var f = installer.Friends; var cook = installer.Cook; var cart = installer.CartController; var body = cart.GetComponent<Rigidbody>();
            Check(f && f.Count == PersonaTable.All.Length, $"знакомых на местах {(f ? f.Count : 0)} из {PersonaTable.All.Length}");
            Check(cook && cook.Place(Dish.Bread) != null && cook.Place(Dish.Kebab) != null && cook.Place(Dish.Plov) != null, "печь, мангал и казан готовы к игре");
            if (!f || !cook) yield break;
            cart.ForceReset();
            IEnumerator Go(Vector3 at) { body.position = at + Vector3.up * 0.15f; body.transform.position = body.position; body.linearVelocity = Vector3.zero; Physics.SyncTransforms(); for (float t = 0; t < 0.8f; t += Time.deltaTime) yield return null; }
            foreach (var p in PersonaTable.All)
                for (int k = 0; k < p.Steps.Length; k++)
                {
                    var s = p.Steps[k];
                    yield return Go(f.Where(p.Id));
                    f.Take(p.Id); yield return null;
                    if (f.Active != s) { Check(false, $"{p.Name}: «{s.Title}» не началось"); break; }
                    if (s.Kind == PersonaTable.Kind.Carry)
                    {
                        for (int n = 0; n < 3 && !cart.Carried; n++) { yield return Go(f.Item.transform.position + new Vector3(0f, 0f, 0.7f)); cart.Interact(); yield return null; }
                        if (!cart.Carried) { Check(false, $"{p.Name}: «{s.Title}» — вещь не берётся в руки"); break; }
                        yield return Go(f.Where(s.To));
                    }
                    else
                    {
                        cook.Robot = true; yield return Go(cook.Place(s.Dish).Value);
                        if (!cook.Begin(s.Dish, null)) { Check(false, $"{p.Name}: «{s.Title}» — к огню не встать"); break; }
                        Time.timeScale = 3f; for (float t = 0; cook.Playing && t < 160f; t += Time.deltaTime) yield return null; Time.timeScale = 1f;
                        cook.Robot = false; Check(!cook.Playing && cook.Stars >= 2, $"{s.Dish}: звёзд {cook.Stars}, среднее {cook.Average:0.00}");
                        yield return Go(f.Where(p.Id)); f.Talk(p.Id);
                    }
                    for (float t = 0; f.Active != null && t < 3f; t += Time.deltaTime) yield return null;
                    Check(f.DoneOf(p.Id) == k + 1, $"{p.Name}: «{s.Title}»");
                    f.CloseCard(); yield return null;
                    if (f.DoneOf(p.Id) != k + 1) break;
                }
            Check(f.Finished == PersonaTable.All.Length, $"цепочки пройдены: {f.Finished} из {PersonaTable.All.Length}");
        }

        /// <summary>
        /// Дорога для тачки (полуширина с запасом 0.75 м) по сетке 1 м: дорожки толпы у́же — столбики между рядами тачку не пускают.
        /// null — проезда нет вовсе, и это уже ошибка базара, а не автопрогона.
        /// </summary>
        static List<Vector3> CartRoad(Vector3 from, Vector3 to)
        {
            const int Env = 1 << ProjectLayers.Environment;
            var free = new Dictionary<Vector2Int, bool>();
            bool Free(Vector2Int c)
            {
                if (free.TryGetValue(c, out var f)) return f;
                var p = new Vector3(c.x, 0f, c.y);
                f = !Physics.CheckBox(p + Vector3.up * 0.75f, new Vector3(0.75f, 0.4f, 0.75f), Quaternion.identity, Env, QueryTriggerInteraction.Ignore)
                    && Physics.Raycast(p + Vector3.up * 1.2f, Vector3.down, out var h, 2f, Env, QueryTriggerInteraction.Ignore) && h.point.y > -0.12f;      // не в арык
                return free[c] = f;
            }
            Vector2Int Cell(Vector3 p) => new(Mathf.RoundToInt(p.x), Mathf.RoundToInt(p.z));
            Vector2Int a = Cell(from), b = Cell(to), end = a; bool found = false;
            var prev = new Dictionary<Vector2Int, Vector2Int> { [a] = a }; var cost = new Dictionary<Vector2Int, float> { [a] = 0f };
            var open = new SortedSet<(float f, int x, int y)> { (0f, a.x, a.y) };
            while (open.Count > 0 && cost.Count < 60000)
            {
                var top = open.Min; open.Remove(top); var c = new Vector2Int(top.x, top.y);
                if ((c - b).sqrMagnitude <= 2) { end = c; found = true; break; }
                for (int i = 0; i < 9; i++)
                {
                    var n = c + new Vector2Int(i % 3 - 1, i / 3 - 1); if (n == c) continue;
                    if (!Free(n) || !Free(new Vector2Int(n.x, c.y)) || !Free(new Vector2Int(c.x, n.y))) continue;
                    float g = cost[c] + Vector2.Distance(n, c); if (cost.TryGetValue(n, out var was) && was <= g) continue;
                    cost[n] = g; prev[n] = c; open.Add((g + Vector2.Distance(n, b), n.x, n.y));
                }
            }
            if (!found) return null;
            var road = new List<Vector3>();
            for (var c = end; ; c = prev[c]) { road.Add(new Vector3(c.x, 0f, c.y)); if (c == a) break; }
            road.Reverse(); road.Add(to);
            return road;
        }

        /// <summary>Партия своим ходом: тачка стоит ровно, герой впрягается и шагом везёт её по дорожкам до лавки.</summary>
        IEnumerator HaulOnFoot(ChorsuSceneInstaller installer, int crates, System.Action<bool, string> check)
        {
            var o = installer.Orders; var cart = installer.Cart; var ctl = installer.CartController;
            var zone = cart.GetComponent<CartCargoZone>(); var motor = FindAnyObjectByType<PlayerMotor>();
            float nose = Mathf.DeltaAngle(0f, cart.transform.eulerAngles.x);                    // плюс — нос вниз
            var at = zone.Tracked.Where(m => m && m.gameObject.activeInHierarchy).Select(m => cart.transform.InverseTransformPoint(m.transform.position).z);
            check(nose < 6f && zone.Count() == crates, $"неполная партия: тачка не клюёт носом (наклон носа {nose:0.0}°, минус — на ножках), ящиков в кузове {zone.Count()} из {crates}, вдоль кузова [{string.Join("; ", at.Select(z => z.ToString("0.00")))}]");
            var input = new ScriptedInput { WalkHeld = true };
            motor.Init(input, null);
            ctl.ToggleHarness(); yield return new WaitForSeconds(1f);
            var road = CartRoad(motor.transform.position, o.Target);
            check(road != null, $"от оптовки до лавки есть проезд для тачки{(road != null ? $": {road.Count} м" : "")}");
            if (road == null) yield break;
            float limit = road.Count / 0.9f + 25f, t = 0f, tick = 0f; int torn = 0, corner = 1;
            var goal = o.Target; Vector3 last = cart.transform.position; float still = 0f;
            for (; t < limit && still < 12f && o.State == ChorsuOrders.Phase.Active; t += Time.deltaTime)
            {
                yield return null;
                if (!ctl.IsHarnessed) { input.Move = Vector2.zero; torn++; if (torn > 6) break; ctl.ToggleHarness(); yield return new WaitForSeconds(1f); t += 1f; continue; }
                Vector3 me = motor.transform.position, box = cart.transform.position;
                if (Vector3.Distance(Flat(box), Flat(goal)) < 1.5f) { input.Move = Vector2.zero; continue; }        // стоим: заказ засчитывается на остановке
                if ((tick -= Time.deltaTime) <= 0f)
                {
                    tick = 1f;
                    still = Vector3.Distance(Flat(box), Flat(last)) < 0.15f ? still + 1f : 0f; last = box;
                }
                while (corner < road.Count - 1 && Vector3.Distance(Flat(me), Flat(road[corner])) < 1.2f) corner++;
                var to = road[corner];
                if (Vector3.Distance(Flat(me), Flat(goal)) < 0.8f) to = me + (goal - box);                          // герой уже у лавки — подтянуть тачку
                var d = to - me; d.y = 0f; d.Normalize();
                input.Move = new Vector2(d.x, d.z);
            }
            input.Move = Vector2.zero;
            check(o.State == ChorsuOrders.Phase.Result, $"партия своим ходом: {o.Distance:0} м за {t:0} с, тачка срывалась {torn} раз, ящиков в кузове {zone.Count()} из {crates}" +
                (o.State == ChorsuOrders.Phase.Result ? "" : $", застряла у {cart.transform.position:F1}, цель {goal:F1}"));
        }

        /// <summary>Своя лавка от оптовки до покупателя и финал с местом под куполом.</summary>
        IEnumerator CareerSteps(ChorsuSceneInstaller installer, StringBuilder r, System.Action<bool> result)
        {
            void Check(bool ok, string what) { r.AppendLine($"- {(ok ? "✅" : "❌")} {what}"); if (!ok) result(false); Log($"career {(ok ? "OK" : "FAIL")} {what}"); }
            string dir = Application.persistentDataPath;
            var o = installer.Orders; var stall = installer.Stall; var career = installer.Career; var buyers = installer.Buyers;
            Check(career && stall && buyers, "большая цель, лавка и покупатели подключены");
            Check(Posht.Audio.Sound.On && Posht.Audio.Sound.Missing.Count == 0 && Posht.Audio.Sound.Played.Count >= 60, $"звук: прозвучало разных {Posht.Audio.Sound.Played.Count}, не нашлось {Posht.Audio.Sound.Missing.Count} {string.Join(", ", Posht.Audio.Sound.Missing)}");
            if (!career || !stall || !buyers) yield break;
            if (o.State == ChorsuOrders.Phase.Result) o.Next();
            installer.Hud.SetGameMinutes(10f * 60f); o.Progress.AddMoney(2_000_000);
            if (stall.Biz.Level == 0) stall.Biz.Upgrade(o.Progress);
            int hauls = stall.Run.Hauls, was = stall.Biz.Used, good = 0;
            while (good < Posht.Gameplay.Economy.StallBusiness.Goods.Length - 1 && !stall.Biz.CanStock(o.Progress, good)) good++;      // товар по сезону: весной дынь нет
            int put = stall.Load(good, 3);
            stall.Haul(); yield return new WaitForSeconds(1.5f);
            Check(put > 0 && o.State == ChorsuOrders.Phase.Active && o.Order.OwnStall, $"партия куплена: ящиков {put}, везём «{o.Order?.Title}», путь {o.Distance:0} м");
            ScreenCapture.CaptureScreenshot(Path.Combine(dir, "smoke_haul.png")); yield return null; yield return null;
            yield return HaulOnFoot(installer, put, Check);
            if (o.State == ChorsuOrders.Phase.Active) o.TeleportCarrierToTarget();      // не доехал (уже записано ❌) — остальные шаги всё равно проверяем
            for (float t = 0; t < 6f && o.State == ChorsuOrders.Phase.Active; t += Time.deltaTime) yield return null;
            Check(o.State == ChorsuOrders.Phase.Result && stall.Run.Hauls == hauls + 1 && stall.Biz.Used > was, $"партия в лавке: на прилавке {stall.Biz.Used}, звёзд {o.LastStars}");
            if (o.State == ChorsuOrders.Phase.Result) o.Next();
            int money = o.Progress.Money, deals = buyers.Deals;
            bool came = buyers.Invite(5); buyers.Open(); yield return null; buyers.Play(Posht.Gameplay.Economy.SellMove.Praise); yield return null;
            ScreenCapture.CaptureScreenshot(Path.Combine(dir, "smoke_buyer.png")); yield return null; yield return null;
            buyers.Deal(); Check(came && buyers.Deals == deals + 1 && o.Progress.Money > money, $"покупатель у прилавка: +{o.Progress.Money - money} сум");
            career.Talk(); yield return null; ScreenCapture.CaptureScreenshot(Path.Combine(dir, "smoke_said_goal.png")); yield return null; yield return null; TalkCard.Current.Close();
            career.Path.SkipToPlace(); o.Progress.AddMoney(Posht.Gameplay.Economy.Career.PlacePrice); money = o.Progress.Money;
            Check(career.Finale() && o.Progress.Money == money - Posht.Gameplay.Economy.Career.PlacePrice, "место под куполом выкуплено, финал пошёл");
            bool talked = false, end = false;
            for (float t = 0; career.FinalePlaying && t < 60f; t += Time.unscaledDeltaTime)
            {
                if (!talked && TalkCard.Current.Talking) { talked = true; yield return new WaitForSeconds(0.5f); ScreenCapture.CaptureScreenshot(Path.Combine(dir, "smoke_finale.png")); }
                if (!end && career.EndVisible) { end = true; yield return null; ScreenCapture.CaptureScreenshot(Path.Combine(dir, "smoke_finale_end.png")); }
                yield return null;
            }
            career.CloseEnd();
            Check(talked && end && !career.FinalePlaying && career.Path.Finished && career.Pupil, "финал доигран: разговор, итоги, ученик с тачкой");
        }

        IEnumerator LivelySteps(ChorsuSceneInstaller installer, StringBuilder r, System.Action<bool> result)
        {
            void Check(bool ok, string what) { r.AppendLine($"- {(ok ? "✅" : "❌")} {what}"); if (!ok) result(false); Log($"lively {(ok ? "OK" : "FAIL")} {what}"); }
            string dir = Application.persistentDataPath;

            // --- торг
            var o = installer.Orders; var h = installer.Haggle;
            Check(o && h != null, "торг подключён к заказам (OrderHaggle)");
            if (o && h != null)
            {
                int idx = Mathf.Max(o.Progress.Completed, Posht.Gameplay.Economy.OrderTable.TutorialCount);
                o.ShowOffer(idx);
                h.Roll = () => 0.0;
                h.Ask(Posht.Gameplay.Economy.HaggleAsk.Little);
                Check(Mathf.Abs(o.PriceMultiplier - 1.15f) < 0.001f && !string.IsNullOrEmpty(h.LastLine),
                    $"«+15%», продавец согласен: цена ×{o.PriceMultiplier:0.00}, «{h.LastLine}»");
                yield return null;
                ScreenCapture.CaptureScreenshot(Path.Combine(dir, "smoke_haggle.png"));
                yield return null; yield return null;
                o.ShowOffer(idx);
                Check(Mathf.Abs(o.PriceMultiplier - 1f) < 0.001f, "новая карточка — цена снова ×1.00");
                h.Roll = () => 0.99;
                h.Ask(Posht.Gameplay.Economy.HaggleAsk.Lot);
                Check(Mathf.Abs(o.PriceMultiplier - 0.9f) < 0.001f, $"«+30%», продавец обиделся: цена ×{o.PriceMultiplier:0.00}, «{h.LastLine}»");
                int before = o.Order.Index;
                o.Skip();
                Check(o.Order.Index == before + 1 && Mathf.Abs(o.PriceMultiplier - 1f) < 0.001f, $"«ДРУГОЙ ЗАКАЗ» — №{o.Order.Index + 1}, цена ×1.00");
                h.Roll = null;
                Check(Mathf.Abs(Posht.Gameplay.Economy.Haggle.Chance(Posht.Gameplay.Economy.HaggleAsk.Little, 1) - 0.7f) < 0.001f
                      && Posht.Gameplay.Economy.Haggle.Chance(Posht.Gameplay.Economy.HaggleAsk.Lot, 8) > Posht.Gameplay.Economy.Haggle.Chance(Posht.Gameplay.Economy.HaggleAsk.Lot, 1),
                    "шанс торга: +15% на ур.1 — 70%, с уровнем растёт");
                o.Ui.CollapseOffer();
                bool collapsed = !o.Ui.OfferVisible && o.Ui.OfferCollapsed && o.State == ChorsuOrders.Phase.Offer;
                yield return null;
                ScreenCapture.CaptureScreenshot(Path.Combine(dir, "smoke_offer_collapsed.png"));
                yield return null; yield return null;
                o.Ui.ExpandOffer();
                Check(collapsed && o.Ui.OfferVisible && !o.Ui.OfferCollapsed, "крестик сворачивает карточку в «ЗАКАЗ», нажатие раскрывает обратно");
                o.Ui.HideOffer();
            }

            // --- толпа
            var crowd = installer.Crowd;
            var motor = FindAnyObjectByType<PlayerMotor>();
            // после телепорта с заказом прохожие подходят по одному (раз в 0.5 с) — ждём первого до 10 с
            Posht.Gameplay.NPC.MarketNpc npc = null;
            for (float t = 0; t < 10f && !npc; t += 0.5f)
            {
                npc = FindObjectsByType<Posht.Gameplay.NPC.MarketNpc>(FindObjectsInactive.Exclude)
                    .FirstOrDefault(n => !Posht.Gameplay.World.RespectZone.Contains(n.transform.position) && n.Current != Posht.Gameplay.NPC.MarketNpc.State.Stagger);
                if (!npc) yield return new WaitForSecondsRealtime(0.5f);
            }
            Check(crowd && npc && motor, "реплики толпы подключены, прохожий найден");
            if (crowd && npc && motor)
            {
                yield return new WaitForSecondsRealtime(2.6f);
                int said = crowd.Said;
                npc.SendMessage("OnTriggerEnter", motor.GetComponent<Collider>(), SendMessageOptions.DontRequireReceiver);
                yield return null;
                Check(crowd.Said == said + 1, $"задел прохожего — ворчит: «{crowd.LastLine}»");
                ScreenCapture.CaptureScreenshot(Path.Combine(dir, "smoke_crowd_line.png"));
                yield return null; yield return null;
                var mosque = new Vector3(70f, 1f, -122f);
                if (Posht.Gameplay.World.RespectZone.Contains(mosque))
                {
                    yield return new WaitForSecondsRealtime(2.6f);
                    int sil = crowd.Silenced; said = crowd.Said;
                    crowd.Hear(new Posht.Core.Events.CrowdBumped(mosque, true));
                    Check(crowd.Silenced == sil + 1 && crowd.Said == said, "у мечети (зона уважения) — молчат");
                }
                else Check(false, "точка у мечети не в зоне уважения — проверка пропущена");
            }

            // --- дыни бьются
            var smash = installer.Smash;
            var melons = installer.InitialCargo.Where(m => m && m.itemId == "melon").ToArray();
            Check(smash && melons.Length >= 4 && melons.All(m => m.smashSpeed > 0f), $"дыни бьются (порог {(melons.Length > 0 ? melons[0].smashSpeed : 0):0.0} м/с)");
            if (smash && melons.Length >= 4)
            {
                // открытая площадка у метро: 3 м над асфальтом, вниз 8 м/с
                var at = motor ? motor.transform.position + new Vector3(4f, 0f, -4f) : new Vector3(29f, 0f, 87f);
                if (Physics.Raycast(at + Vector3.up * 10f, Vector3.down, out var gh, 20f, 1 << Posht.Core.ProjectLayers.Environment)) at = gh.point;
                Drop(melons[0], at + Vector3.up * 3f);
                int smashed0 = smash.Smashed;
                yield return new WaitForSeconds(1f);
                Check(smash.Smashed == smashed0 + 1 && !melons[0].gameObject.activeSelf && smash.ActivePieces > 0,
                    $"дыня упала с 3 м — разбилась: кусков {smash.ActivePieces}, лужиц {smash.ActiveSplats}, предмет выключен");
                var camGo = new GameObject("SmokeMelonCam");
                var cam = camGo.AddComponent<Camera>(); cam.depth = 100f; cam.fieldOfView = 45f;
                camGo.transform.position = at + new Vector3(2.2f, 1.6f, -2.2f);
                camGo.transform.LookAt(at);
                yield return null; yield return new WaitForEndOfFrame();
                ScreenCapture.CaptureScreenshot(Path.Combine(dir, "smoke_melon_smash.png"));
                yield return null; yield return null;
                Destroy(camGo);
                // четыре разом — кусков не больше предела
                for (int i = 1; i < 4; i++) Drop(melons[i], at + new Vector3(i * 0.7f, 3f, 0f));
                yield return new WaitForSeconds(1f);
                Check(smash.ActivePieces <= MelonSmash.MaxPieces, $"ещё три разом — кусков {smash.ActivePieces} (не больше {MelonSmash.MaxPieces})");
                yield return new WaitForSeconds(5.5f);
                Check(smash.ActivePieces == 0, $"через 6 с куски убраны (осталось {smash.ActivePieces})");
                foreach (var m in melons.Take(4)) { m.gameObject.SetActive(true); m.ResetState(); }
                Check(melons.Take(4).All(m => m.gameObject.activeSelf && !m.IsSmashed), "дыни вернулись (как при новом заказе)");
            }
            r.AppendLine();
            r.AppendLine("Скриншоты: smoke_haggle.png, smoke_crowd_line.png, smoke_melon_smash.png");

            static void Drop(Posht.Gameplay.Items.CargoItem m, Vector3 p)
            {
                m.gameObject.SetActive(true);
                m.ResetState();
                m.transform.SetParent(null, true);
                var rb = m.GetComponent<Rigidbody>();
                rb.isKinematic = false;
                rb.position = p; m.transform.position = p;
                rb.linearVelocity = Vector3.down * 8f; rb.angularVelocity = Vector3.zero;
            }
        }

        // ------------------------------------------------------------ Ф9: заказы

        IEnumerator OrdersSteps(ChorsuSceneInstaller installer, StringBuilder r, System.Action<bool> result)
        {
            void Check(bool ok, string what) { r.AppendLine($"- {(ok ? "✅" : "❌")} {what}"); if (!ok) result(false); Log($"orders {(ok ? "OK" : "FAIL")} {what}"); }
            var o = installer.Orders;
            Check(o, "система заказов поставлена (ChorsuOrders)");
            if (!o) yield break;
            if (Posht.Riding.RideInput.Instance != null) Posht.Riding.RideInput.Instance.ScriptMove = Vector2.zero;

            // формула GDD 2.5: d=110, n=6, тачка, ровно в срок, состояние 0.8 → 27 000
            var lim = Posht.Gameplay.Economy.DeliveryPay.TimeLimit(110f, 6, Posht.Gameplay.Economy.TransportRef.Cart);
            var pay = Posht.Gameplay.Economy.DeliveryPay.Compute(110f, 6, Posht.Gameplay.Economy.TransportRef.Cart, Posht.Gameplay.Economy.OrderKind.Normal, lim, 0.8f, 0, 8000);
            Check(pay.Total == 27000, $"формула оплаты по примеру GDD: {pay.Total} (ждём 27 000)");

            var prog = o.Progress;
            int money0 = prog.Money;
            Check(GamePrefs.Separate && prog.Completed == 0 && money0 == 20000, $"автопрогон начинает с чистого листа, память отдельная — {GamePrefs.Separate}: заказов {prog.Completed}, кошелёк {money0}");

            for (int level = 0; level < Posht.Gameplay.Economy.OrderTable.TutorialCount; level++)
            {
                if (o.State == ChorsuOrders.Phase.Result) o.Next();
                yield return null;
                Check(o.State == ChorsuOrders.Phase.Offer && o.Order != null && o.Order.Index == level && o.Ui.OfferVisible,
                    $"уровень {level + 1}: карточка заказа «{o.Order?.Title}» ({o.Order?.Amount}, {o.Order?.Transport})");
                if (level == 0) { ScreenCapture.CaptureScreenshot(Path.Combine(Application.persistentDataPath, "smoke_order_offer.png")); yield return null; }
                int moneyBefore = prog.Money;
                o.Accept();
                yield return new WaitForSeconds(1.2f); // дыни улеглись в тачке, ишак встал
                Check(o.State == ChorsuOrders.Phase.Active && o.Limit > 0f && o.Distance > 5f,
                    $"уровень {level + 1}: заказ взят, путь {o.Distance:0} м, срок {ChorsuOrders.Clock(o.Limit)}");
                if (level == 0) { ScreenCapture.CaptureScreenshot(Path.Combine(Application.persistentDataPath, "smoke_order_active.png")); yield return null; }
                o.TeleportCarrierToTarget();
                for (float t = 0; t < 6f && o.State == ChorsuOrders.Phase.Active; t += Time.deltaTime) yield return null;
                Check(o.State == ChorsuOrders.Phase.Result && o.LastStars > 0 && prog.Money > moneyBefore && prog.Completed == level + 1,
                    $"уровень {level + 1}: сдано {o.LastDelivered}/{o.Order.Units}, звёзд {o.LastStars}, оплата {o.LastPay}, кошелёк {prog.Money}, пройдено {prog.Completed}");
                if (level == 0) { ScreenCapture.CaptureScreenshot(Path.Combine(Application.persistentDataPath, "smoke_order_result.png")); yield return null; }
            }

            // сохранение: новый объект прогресса читает то же из памяти игры
            var again = new Posht.Gameplay.Economy.PlayerProgress(new GamePrefsStore(), o.SavePrefix);
            Check(again.Money == prog.Money && again.Completed == prog.Completed && again.Xp == prog.Xp,
                $"прогресс сохраняется: кошелёк {again.Money}, опыт {again.Xp}, ур. {again.Level}, заказов {again.Completed}");
            o.Next();
            yield return null;
            Check(o.State == ChorsuOrders.Phase.Offer && o.Order.Index == 3 && !o.Order.Tutorial, $"после обучения — обычный заказ: «{o.Order.Title}»");
            var rideCtl = installer.Riding ? installer.Riding.Ride : null;
            if (rideCtl != null && rideCtl.Riding != null) rideCtl.Dismount();
            yield return null;

            // П2: лавка транспорта — ишак → арава → «Карвон», чужой транспорт не берём
            var cr = installer.Riding;
            if (!cr || rideCtl == null) { Check(false, "нет транспорта на базаре — лавку не проверить"); yield break; }
            string blockDonkey = o.MountBlock(cr.Donkey), blockVan = o.MountBlock(cr.Van);
            Check(blockDonkey != null && blockVan != null, $"некупленный транспорт закрыт: ишак — «{blockDonkey}», микровэн — «{blockVan}»");
            var donkeyEntry = Posht.Gameplay.Economy.TransportShop.Get(Posht.Gameplay.Economy.OwnedTransport.Donkey);
            string early = Posht.Gameplay.Economy.TransportShop.Block(prog, donkeyEntry);
            bool earlyBuy = o.Buy(Posht.Gameplay.Economy.OwnedTransport.Donkey);
            Check(!earlyBuy && early != null, $"на ур. {prog.Level} с {prog.Money} сум ишака не продают: «{early}»");
            prog.AddMoney(3_000_000);
            prog.AddXp(8_000);
            int before = prog.Money;
            o.ToggleShop();
            yield return null;
            ScreenCapture.CaptureScreenshot(Path.Combine(Application.persistentDataPath, "smoke_shop.png"));
            yield return null;
            bool vanFirst = o.Buy(Posht.Gameplay.Economy.OwnedTransport.Arava);
            Check(!vanFirst, "араву без ишака не продают");
            bool b1 = o.Buy(Posht.Gameplay.Economy.OwnedTransport.Donkey);
            bool b2 = o.Buy(Posht.Gameplay.Economy.OwnedTransport.Arava);
            bool b3 = o.Buy(Posht.Gameplay.Economy.OwnedTransport.Van);
            int spent = before - prog.Money;
            Check(b1 && b2 && b3 && spent == 2_950_000 && cr.AravaAttached && o.MountBlock(cr.Donkey) == null && o.MountBlock(cr.Van) == null,
                $"купили ишака, араву и «Карвон» (ур. {prog.Level}): списано {spent} сум, арава прицеплена — {(cr.AravaAttached ? "да" : "НЕТ")}, сесть можно");
            yield return null;
            ScreenCapture.CaptureScreenshot(Path.Combine(Application.persistentDataPath, "smoke_shop_bought.png"));
            yield return null;
            o.ToggleShop();
            var saved = new Posht.Gameplay.Economy.PlayerProgress(new GamePrefsStore(), o.SavePrefix);
            Check(saved.Owns(Posht.Gameplay.Economy.OwnedTransport.Donkey) && saved.Owns(Posht.Gameplay.Economy.OwnedTransport.Arava) && saved.Owns(Posht.Gameplay.Economy.OwnedTransport.Van),
                "покупки сохраняются между запусками");
            int aravaOrder = -1, vanOrder = -1;
            for (int i = 3; i < 12; i++)
            {
                var d = Posht.Gameplay.Economy.OrderTable.Get(i, true, true, true);
                if (aravaOrder < 0 && d.Transport == Posht.Gameplay.Economy.TransportRef.Donkey && d.Units == 12) aravaOrder = i;
                if (vanOrder < 0 && d.Transport == Posht.Gameplay.Economy.TransportRef.Van) vanOrder = i;
            }
            Check(aravaOrder > 0 && vanOrder > 0, $"с покупками появились заказы на араве (12 мест, №{aravaOrder + 1}) и на «Карвоне» (№{vanOrder + 1})");
            if (aravaOrder > 0)
            {
                o.ShowOffer(aravaOrder);
                yield return null;
                o.Accept();
                yield return new WaitForSeconds(0.5f);
                rideCtl.Mount(cr.Donkey);
                if (rideCtl.Cam.FirstPerson) rideCtl.Cam.ToggleView();
                yield return new WaitForSeconds(1.2f);
                ScreenCapture.CaptureScreenshot(Path.Combine(Application.persistentDataPath, "smoke_arava.png"));
                yield return null;
                o.TeleportCarrierToTarget();
                for (float t = 0; t < 6f && o.State == ChorsuOrders.Phase.Active; t += Time.deltaTime) yield return null;
                Check(o.State == ChorsuOrders.Phase.Result && o.LastStars > 0, $"заказ на араве сдан: {o.Order.Amount}, звёзд {o.LastStars}, оплата {o.LastPay}");
                for (float t = 0; t < 4f && rideCtl.Riding != null && !rideCtl.Riding.CanDismount; t += Time.deltaTime) yield return null;
                if (rideCtl.Riding != null) rideCtl.Dismount();
            }
        }

        // ------------------------------------------------------------ Фаза 7: езда на базаре

        IEnumerator RideSteps(ChorsuSceneInstaller installer, StringBuilder r, PerfStats stats, System.Action<bool> result)
        {
            void Check(bool ok, string what) { r.AppendLine($"- {(ok ? "✅" : "❌")} {what}"); if (!ok) result(false); Log($"ride {(ok ? "OK" : "FAIL")} {what}"); }
            var cr = installer.Riding;
            Check(cr, "транспорт на базаре поставлен (ChorsuRiding)");
            if (!cr) yield break;
            var ctl = cr.Ride;
            var cam = Camera.main;
            var brain = cam.GetComponent<Unity.Cinemachine.CinemachineBrain>();
            var rideCam = ctl.Cam;
            var playerRb = ctl.Player.GetComponent<Rigidbody>();
            var input = Posht.Riding.RideInput.Instance;
            string tier = GraphicsProfileService.Current ? GraphicsProfileService.Current.tier.ToString() : "—";
            r.AppendLine($"Профиль при замере езды: {tier}. Замеры — без ограничения FPS, до скриншота.");
            r.AppendLine();
            var perf = new List<string>();

            if (installer.CartController.IsHarnessed) installer.CartController.ToggleHarness();
            yield return new WaitForSeconds(0.3f);

            // ---- ишак
            var donkey = cr.Donkey;
            var dride = donkey.GetComponent<Posht.Riding.DonkeyRide>();
            playerRb.position = donkey.MountPoint - donkey.transform.right * 1.2f;
            yield return new WaitForSeconds(0.4f);
            // Управление 2026-12-13: садимся контекстной ГЛАВНОЙ (как игрок пешком), а не напрямую
            var foot = installer.FootContext;
            yield return null;
            ScreenCapture.CaptureScreenshot(Path.Combine(Application.persistentDataPath, "smoke_controls_foot_mount.png"));
            yield return null;
            bool blocked = foot && foot.Current == Posht.Gameplay.Player.FootAction.MountBlocked;
            Check(foot && (foot.Current == Posht.Gameplay.Player.FootAction.Mount && installer.Hud.ActionLabel == "СЕСТЬ"
                           || blocked && !string.IsNullOrEmpty(installer.Hud.ActionLabel) && installer.Hud.ActionLabel != "СЕСТЬ"),
                $"у ишака главная кнопка — «{installer.Hud.ActionLabel}» ({(foot ? foot.Current.ToString() : "нет FootContext")}): «СЕСТЬ» или причина, почему нельзя");
            if (foot) foot.Press();
            yield return null;
            if (blocked) Check(ctl.Riding == null, "на чужого (не купленного) ишака главная не сажает");
            if (ctl.Riding == null) ctl.Mount(donkey); // не куплен — дальше проверяем езду, как раньше, напрямую
            yield return null;
            var ui = ctl.Ui;
            bool screen = Posht.UI.TouchUi.Enabled;                       // без сенсорного экрана экранных кнопок нет — правят клавиши
            Check(!screen && !ui.IsVisible(Posht.Riding.RideTouchControls.Btn.Boost) && !ui.IsVisible(Posht.Riding.RideTouchControls.Btn.Horn) || ui.IsVisible(Posht.Riding.RideTouchControls.Btn.Boost) && ui.IsVisible(Posht.Riding.RideTouchControls.Btn.Horn)
                  && !ui.IsVisible(Posht.Riding.RideTouchControls.Btn.Gas) && !ui.ArrowsVisible,
                screen ? "на ишаке кнопки: ПОДГОНЯТЬ и ИА! есть, ГАЗ и стрелок нет" : "на ишаке: экрана с касанием нет — кнопки езды скрыты");
            Check(ctl.Riding == (Posht.Riding.IMountable)donkey && !brain.enabled && rideCam.enabled,
                $"сел на ишака: Cinemachine выкл — {(!brain.enabled ? "да" : "НЕТ")}, камера езды вкл — {(rideCam.enabled ? "да" : "НЕТ")}");
            if (rideCam.FirstPerson) rideCam.ToggleView();
            var d0 = donkey.transform.position;
            for (float t = 0; t < 4f; t += Time.deltaTime) { input.ScriptMove = new Vector2(0f, 0.8f); yield return null; }
            yield return MeasureRide("Ишак, рысь/галоп, 3-е лицо", 2f, stats, perf, () => input.ScriptMove = new Vector2(0f, 0.8f));
            ScreenCapture.CaptureScreenshot(Path.Combine(Application.persistentDataPath, "smoke_ride_donkey_third.png"));
            yield return null;
            rideCam.ToggleView();
            yield return new WaitForSeconds(0.6f);
            yield return MeasureRide("Ишак, 1-е лицо", 1.5f, stats, perf, () => input.ScriptMove = new Vector2(0f, 0.5f));
            ScreenCapture.CaptureScreenshot(Path.Combine(Application.persistentDataPath, "smoke_ride_donkey_first.png"));
            yield return null;
            rideCam.ToggleView();
            float dz = Flat(donkey.transform.position - d0).magnitude;
            Check(dz > 10f && donkey.transform.position.y > -0.5f, $"ишак проехал вдоль рядов {dz:0} м ({dride.Brain.Gait}, {dride.Speed:0.0} м/с), не провалился");
            input.ScriptMove = Vector2.zero;
            for (float t = 0; t < 6f && !donkey.CanDismount; t += Time.deltaTime) yield return null;
            var camBefore = cam.transform.position;
            ctl.Dismount();
            yield return null; yield return null;
            float jump = Vector3.Distance(camBefore, cam.transform.position);
            yield return new WaitForSeconds(0.8f);
            Check(ctl.Riding == null && brain.enabled && !rideCam.enabled && installer.CartController.enabled,
                $"слез с ишака: Cinemachine снова вкл — {(brain.enabled ? "да" : "НЕТ")}, ввод базара вкл — {(installer.CartController.enabled ? "да" : "НЕТ")}");
            Check(jump < 0.5f, $"камера без рывка при высадке (сдвиг за 2 кадра {jump:0.00} м, порог 0.5)");
            if (foot)
            {
                // то же нажатие сразу после высадки не должно ни снова сажать, ни впрягать в тачку
                bool harnessedBefore = installer.CartController.IsHarnessed;
                foot.Press();
                yield return null;
                Check(ctl.Riding == null && installer.CartController.IsHarnessed == harnessedBefore,
                    "главная сразу после высадки ничего не делает (пауза 0.3 с)");
            }
            Check(ctl.Player.position.y > -0.5f && ctl.Player.parent == null, $"игрок на земле (y={ctl.Player.position.y:0.00})");
            ScreenCapture.CaptureScreenshot(Path.Combine(Application.persistentDataPath, "smoke_ride_donkey_exit.png"));
            yield return new WaitForSeconds(0.3f);

            // ---- микровэн
            var van = cr.Van;
            Check(van && cr.VanSpotPath >= ChorsuRiding.VanFreePath - 0.01f,
                $"микровэн на улице у оптовки: {(van ? cr.VanSpot.ToString("F1") : "—")}, свободно впереди {cr.VanSpotPath:0} м");
            if (van)
            {
                var car = van.GetComponent<Posht.Riding.ArcadeCar>();
                playerRb.position = van.MountPoint - van.transform.right * 0.5f;
                yield return new WaitForSeconds(0.4f);
                ctl.Mount(van);
                yield return null;
                Check(!Posht.UI.TouchUi.Enabled && !ctl.Ui.IsVisible(Posht.Riding.RideTouchControls.Btn.Gas) && !ctl.Ui.IsVisible(Posht.Riding.RideTouchControls.Btn.Brake) || ctl.Ui.IsVisible(Posht.Riding.RideTouchControls.Btn.Gas) && ctl.Ui.IsVisible(Posht.Riding.RideTouchControls.Btn.Brake)
                      && !ctl.Ui.IsVisible(Posht.Riding.RideTouchControls.Btn.Boost) && ctl.Ui.ArrowsVisible == Posht.Riding.Feel.Controls.carArrows,
                    $"в машине кнопки (касание {(Posht.UI.TouchUi.Enabled ? "есть" : "нет — скрыты")}): ГАЗ и ТОРМОЗ есть, ПОДГОНЯТЬ нет, стрелки ◀ ▶ — {(ctl.Ui.ArrowsVisible ? "да" : "нет")}");
                Check(ctl.Riding == (Posht.Riding.IMountable)van && car.Controlled && !brain.enabled, "сел в микровэн");
                if (rideCam.FirstPerson) rideCam.ToggleView();
                var c0 = van.transform.position;
                for (float t = 0; t < 2.5f; t += Time.deltaTime) { input.ScriptMove = new Vector2(0f, 1f); yield return null; }
                int resets0 = car.Resets;
                yield return MeasureRide("Микровэн по улице, 3-е лицо", 1.5f, stats, perf, () => input.ScriptMove = new Vector2(0f, 0.6f));
                ScreenCapture.CaptureScreenshot(Path.Combine(Application.persistentDataPath, "smoke_ride_van_third.png"));
                yield return null;
                float driven = Flat(van.transform.position - c0).magnitude;
                float kmh = car.Speed * 3.6f;
                var touch = new List<string>();                              // во что упёрся — иначе «0 км/ч» не объяснить
                foreach (var h in Physics.OverlapBox(van.transform.position + Vector3.up * 0.9f, new Vector3(1.2f, 0.7f, 2.8f), van.transform.rotation, ~0, QueryTriggerInteraction.Ignore))
                    if (!h.transform.IsChildOf(van.transform)) touch.Add($"{h.transform.parent?.name}/{h.name} {h.bounds.center:0.0}");
                Debug.Log($"[SMOKE] ride вэн {c0:0.0} → {van.transform.position:0.0}, нос {van.transform.forward:0.00}, рядом: {string.Join("; ", touch)}");
                Check(driven >= 25f && kmh > 15f && car.Resets == resets0 && Vector3.Angle(van.transform.up, Vector3.up) < 20f,
                    $"проехал по улице {driven:0} м, на колёсах, скорость {kmh:0} км/ч, сбросов «застряла» {car.Resets - resets0}");
                // тормоз и стоп, дальше салон
                for (float t = 0; t < 5f && Mathf.Abs(car.Speed) > 0.5f; t += Time.deltaTime) { input.ScriptMove = new Vector2(0f, car.Speed > 0 ? -1f : 0f); yield return null; }
                input.ScriptMove = Vector2.zero;
                rideCam.ToggleView();
                yield return new WaitForSeconds(0.6f);
                yield return MeasureRide("Микровэн, салон (1-е лицо)", 1.5f, stats, perf, null);
                ScreenCapture.CaptureScreenshot(Path.Combine(Application.persistentDataPath, "smoke_ride_van_interior.png"));
                yield return null;
                // салон стоя — замер для каждого профиля, с выключением SSAO в салоне и без (как было)
                var config = GraphicsConfig.Load();
                foreach (var t in new[] { GraphicsTier.Low, GraphicsTier.Medium, GraphicsTier.High })
                {
                    var p = config ? config.Get(t) : null;
                    if (p) GraphicsProfileService.Apply(p);
                    QualitySettings.vSyncCount = 0; Application.targetFrameRate = 1000;
                    yield return new WaitForSeconds(0.6f);
                    yield return MeasureRide($"Салон стоя, {t}", 1.2f, stats, perf, null);
                    if (t == GraphicsTier.High)
                    {
                        Posht.Riding.SsaoGuard.Bypass = true;
                        yield return new WaitForSeconds(0.4f);
                        yield return MeasureRide("Салон стоя, High, SSAO как было (до Ф7)", 1.2f, stats, perf, null);
                        ScreenCapture.CaptureScreenshot(Path.Combine(Application.persistentDataPath, "smoke_ride_van_interior_oldssao.png"));
                        yield return null;
                        Posht.Riding.SsaoGuard.Bypass = false;
                        yield return null;
                    }
                }
                GraphicsProfileService.ApplyStart();
                rideCam.ToggleView();
                yield return new WaitForSeconds(0.6f);
                yield return BollardStep(car, input, Check);
                ctl.Dismount();
                yield return new WaitForSeconds(0.8f);
                float side = Vector3.Dot(ctl.Player.position - van.transform.position, van.transform.right);
                Check(ctl.Riding == null && brain.enabled && side < -0.8f && ctl.Player.position.y > -0.5f, $"вышел из машины налево (сбоку {side:0.0} м), Cinemachine вкл");
            }
            input.ScriptMove = null;

            r.AppendLine();
            r.AppendLine("| Что | Кадр, мс | FPS | p95, мс | худший, мс | GPU, мс |");
            r.AppendLine("|---|---|---|---|---|---|");
            foreach (var row in perf) r.AppendLine(row);
            r.AppendLine();
            r.AppendLine("Скриншоты: smoke_ride_donkey_third/first/exit.png, smoke_ride_van_third/interior/bollards.png, smoke_ride_van_interior_oldssao.png");
        }

        /// <summary>
        /// Столбики на въезде в ряды тканей (северный пандус): машину ставим в 14 м к северу носом на юг и даём полный газ 3 с.
        /// Микровэн (1.6 м) не должен проехать за линию столбиков (просвет 1.4 м — только для ишака, аравы и тачки).
        /// </summary>
        IEnumerator BollardStep(Posht.Riding.ArcadeCar car, Posht.Riding.RideInput input, System.Action<bool, string> check)
        {
            const float lineZ = ChorsuBollardsInfo.TextilesNorthLineZ;
            var start = new Vector3(ChorsuBollardsInfo.TextilesCenterX, 0.05f, lineZ + 14f);
            var rot = Quaternion.Euler(0f, 180f, 0f);
            bool clear = !Physics.BoxCast(start + Vector3.up * 1.0f + Vector3.back * 2.1f, new Vector3(0.95f, 0.7f, 0.3f), Vector3.back, out var hit, rot,
                                           9f, ChorsuRiding.ObstacleMask, QueryTriggerInteraction.Ignore);
            car.ResetTo(start, rot);
            yield return new WaitForSeconds(0.3f);
            float front = float.MaxValue;
            for (float t = 0; t < 3f; t += Time.deltaTime)
            {
                input.ScriptMove = new Vector2(0f, 1f);
                front = Mathf.Min(front, car.transform.position.z - 2.1f);
                yield return null;
            }
            input.ScriptMove = Vector2.zero;
            ScreenCapture.CaptureScreenshot(Path.Combine(Application.persistentDataPath, "smoke_ride_van_bollards.png"));
            yield return null;
            check(front > lineZ - 0.6f, $"микровэн упёрся в столбики у рядов тканей: нос не дальше {lineZ - front:0.00} м за линией (дорога к ним {(clear ? "свободна" : "занята: " + hit.collider.name)})");
            for (float t = 0; t < 2f && Mathf.Abs(car.Speed) > 0.3f; t += Time.deltaTime) yield return null;
        }

        static IEnumerator MeasureRide(string label, float seconds, PerfStats stats, List<string> rows, System.Action each)
        {
            var frames = new List<float>();
            double gpu = 0; int n = 0;
            for (float t = 0; t < seconds; t += Time.unscaledDeltaTime)
            {
                each?.Invoke();
                yield return null;
                frames.Add(Time.unscaledDeltaTime * 1000f);
                stats.Tick(Time.unscaledDeltaTime);
                gpu += stats.GpuMs; n++;
            }
            frames.Sort();
            float avg = frames.Average();
            rows.Add($"| {label} | {avg:0.0} | {1000f / avg:0} | {frames[(int)(frames.Count * 0.95f)]:0.0} | {frames[^1]:0.0} | {gpu / System.Math.Max(1, n):0.0} |");
            Log($"ride perf {label}: {avg:0.0} мс, GPU {gpu / System.Math.Max(1, n):0.0}");
        }

        string _breakdown = "";

        /// <summary>
        /// Что рисуется в кадре (профиль Medium, точка замера тачки): видимые рендереры (вкл. тени) по группам иерархии
        /// и по мешам — чтобы понять, что даёт draw calls и треугольники.
        /// </summary>
        static string Breakdown()
        {
            var byGroup = new Dictionary<string, (int n, long tris, int shadow)>();
            var byMesh = new Dictionary<string, (int n, long tris)>();
            int total = 0, visible = 0;
            foreach (var r in FindObjectsByType<Renderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                total++;
                if (!r.enabled || !r.isVisible) continue;
                visible++;
                Mesh m = r is SkinnedMeshRenderer smr ? smr.sharedMesh : r.TryGetComponent<MeshFilter>(out var mf) ? mf.sharedMesh : null;
                long tris = 0;
                if (m) for (int i = 0; i < m.subMeshCount; i++) tris += m.GetIndexCount(i) / 3;
                var t = r.transform; var path = new List<string>();
                while (t) { path.Insert(0, t.name); t = t.parent; }
                string key = path.Count > 2 ? path[0] + "/" + path[1] + "/" + Trim(path[2]) : string.Join("/", path);
                var g = byGroup.TryGetValue(key, out var x) ? x : default;
                byGroup[key] = (g.n + 1, g.tris + tris, g.shadow + (r.shadowCastingMode != UnityEngine.Rendering.ShadowCastingMode.Off ? 1 : 0));
                string mk = m ? m.name : r.GetType().Name;
                var y = byMesh.TryGetValue(mk, out var z) ? z : default;
                byMesh[mk] = (y.n + 1, y.tris + tris);
            }
            var sb = new StringBuilder();
            sb.AppendLine($"### Что в кадре (Medium): рендереров в сцене {total}, видимых (с тенями) {visible}");
            sb.AppendLine();
            sb.AppendLine("| Группа | Рендереров | Треуг. | С тенью |");
            sb.AppendLine("|---|---|---|---|");
            foreach (var kv in byGroup.OrderByDescending(k => k.Value.n).Take(25))
                sb.AppendLine($"| {kv.Key} | {kv.Value.n} | {kv.Value.tris / 1000f:0.0}k | {kv.Value.shadow} |");
            sb.AppendLine();
            sb.AppendLine("| Меш | Экземпляров | Треуг. всего |");
            sb.AppendLine("|---|---|---|");
            foreach (var kv in byMesh.OrderByDescending(k => k.Value.tris).Take(20))
                sb.AppendLine($"| {kv.Key} | {kv.Value.n} | {kv.Value.tris / 1000f:0.0}k |");
            return sb.ToString();

            static string Trim(string n)
            {
                int i = n.Length;
                while (i > 0 && (char.IsDigit(n[i - 1]) || n[i - 1] == '_' || n[i - 1] == ' ' || n[i - 1] == '(' || n[i - 1] == ')')) i--;
                return i > 0 ? n.Substring(0, i) : n;
            }
        }

        static int CountBrokenMaterials(out string list)
        {
            var bad = new HashSet<string>();
            foreach (var r in FindObjectsByType<Renderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            foreach (var m in r.sharedMaterials)
                if (m && (!m.shader || !m.shader.isSupported || m.shader.name.Contains("InternalErrorShader")))
                    bad.Add($"{m.name} ({(m.shader ? m.shader.name : "нет шейдера")})");
            list = string.Join(", ", bad.Take(8));
            return bad.Count;
        }

        void Finish(bool ok, string why)
        {
            if (_report.Length == 0) _report.AppendLine($"# Smoke test — {Application.platform}\n\n{why}");
            string path = Path.Combine(Application.persistentDataPath, "smoke_report.md"); _report.Append(SoundShots.Tally());
            File.WriteAllText(path, _report.ToString());
            Log($"RESULT {(ok ? "PASS" : "FAIL")}: {why}. Отчёт: {path}\n{_report}");
            StartCoroutine(QuitSoon());
        }

        static IEnumerator QuitSoon()
        {
            yield return new WaitForSecondsRealtime(1f);
            AutoRun.Quit();
        }

        static Vector3 Flat(Vector3 v) => new(v.x, 0, v.z);

        static void Log(string s) => Debug.Log("[SMOKE] " + s);

        /// <summary>Проба груза: покой 3 с → подхват → бег прямо 6 с → бег с поворотами 6 с. Считает дыни на каждом этапе.</summary>
        IEnumerator CargoProbe(ChorsuSceneInstaller installer)
        {
            var zone = installer.Cart.GetComponent<CartCargoZone>();
            var motor = FindAnyObjectByType<PlayerMotor>();
            var input = new ScriptedInput();
            motor.Init(input, null);
            var t0 = Time.time;
            using var sub = GameBootstrap.Current.Events.Subscribe<CargoSpilled>(e =>
                {
                    var near = Physics.OverlapSphere(installer.Cart.transform.position, 2f, ~((1 << ProjectLayers.Cargo) | (1 << ProjectLayers.Cart) | (1 << ProjectLayers.Player)), QueryTriggerInteraction.Ignore)
                        .Select(c => c.name + "@" + c.transform.position.ToString("F1")).Distinct().Take(8);
                    Log($"  упала {e.ItemId} t={Time.time - t0:0.0} с у {e.Position:F1}, тачка v={installer.Cart.Body.linearVelocity.magnitude:0.0} м/с; рядом: {string.Join(", ", near)}");
                });
            Log($"проба груза: старт {zone.Count()}");
            yield return new WaitForSeconds(3f);
            Log($"после 3 с покоя: {zone.Count()}");
            installer.CartController.ToggleHarness();
            yield return new WaitForSeconds(1f);
            Log($"после подхвата: {zone.Count()} (впрягся {installer.CartController.IsHarnessed})");
            // через оба учебных бордюра (z 80 и 62) — как идёт новичок от метро к куполу
            var dir = new Vector3(16f, 0f, 55f) - motor.transform.position; dir.y = 0; dir.Normalize();
            Log($"игрок {motor.transform.position:F1}, курс на (16, 55)");
            input.Move = new Vector2(dir.x, dir.z);
            for (int i = 1; i <= 40; i++)
            {
                yield return new WaitForSeconds(0.25f);
                var c = installer.Cart; var pl = motor.GetComponent<Rigidbody>();
                if (c.transform.position.z < 92f && c.transform.position.z > 70f)
                {
                    var own = c.Body;
                    var touch = Physics.OverlapSphere(c.transform.position + Vector3.up * 0.3f, 1.3f, ~0, QueryTriggerInteraction.Ignore)
                        .Where(h => h.attachedRigidbody != own && h.attachedRigidbody != pl)
                        .Select(h => $"{h.name}[{LayerMask.LayerToName(h.gameObject.layer)}]@{h.transform.position:F1}").Distinct().Take(6);
                    var wh = c.wheels.Select(w => { var o = c.transform.TransformPoint(w.attachLocal);
                        return Physics.Raycast(o + Vector3.up * 0.5f, Vector3.down, out var h, 3f, c.groundMask, QueryTriggerInteraction.Ignore) ? $"{o.y:0.00}→{h.collider.name}@{h.point.y:0.00}" : $"{o.y:0.00}→нет"; });
                    var harness = c.GetComponent<CartHarness>();
                    var fh = Vector3.ProjectOnPlane(c.transform.forward, Vector3.up); var vh = Vector3.ProjectOnPlane(c.Body.linearVelocity, Vector3.up);
                    var toPl = Vector3.ProjectOnPlane(pl.position - c.transform.position, Vector3.up);
                    Log($"   рыск: тачка↔скорость {Vector3.SignedAngle(fh, vh, Vector3.up):0}°, тачка↔игрок {Vector3.SignedAngle(-fh, toPl, Vector3.up):0}°, игрок смотрит {Vector3.SignedAngle(-fh, Vector3.ProjectOnPlane(pl.transform.forward, Vector3.up), Vector3.up):0}°, ω {c.Body.angularVelocity:F2}");
                    Log($"   крен {c.RollDeg:0}° растяжка {harness.Stretch:0.00} колёса [{string.Join("; ", wh)}] рядом: {string.Join(", ", touch.Take(2))}");
                }
                if (i % 4 == 0 || (c.transform.position.z < 75f && c.transform.position.z > 68f))
                    Log($"бег {i * 0.25f:0.00} с: {zone.Count()}, тачка {c.transform.position:F2} v={c.Body.linearVelocity.magnitude:0.0} тангаж {c.transform.eulerAngles.x:0} колёс {c.GroundedWheels}, впряжён {installer.CartController.IsHarnessed}, игрок {pl.position:F2} v={pl.linearVelocity.magnitude:0.0}");
            }
            input.Move = Vector2.zero;
            yield return new WaitForSeconds(1.5f);
            for (int i = 1; i <= 6; i++)
            {
                var side = Vector3.Cross(Vector3.up, dir) * (i % 2 == 0 ? 1f : -1f);
                var m = (dir + side).normalized; input.Move = new Vector2(m.x, m.z);
                yield return new WaitForSeconds(1f); Log($"зигзаг {i} с: {zone.Count()}");
            }
            input.Move = Vector2.zero;
            yield return new WaitForSeconds(1.5f);
            Log($"итог: {zone.Count()}");
        }
    }
}
