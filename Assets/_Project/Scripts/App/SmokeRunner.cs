using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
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
        readonly List<string> _errors = new();
        readonly StringBuilder _report = new();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (!System.Environment.GetCommandLineArgs().Any(a => a.Trim().ToLowerInvariant() == "-smoketest")) return;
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
                _errors.Add(msg.Split('\n')[0]);
        }

        IEnumerator Start()
        {
            string dir = Application.persistentDataPath;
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
            foreach (var tier in new[] { GraphicsTier.Low, GraphicsTier.Medium, GraphicsTier.High })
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
            }
            input.Move = Vector2.zero;
            float travelled = Vector3.Distance(Flat(startPos), Flat(motor.transform.position));
            int melonsEnd = installer.Cart.GetComponent<CartCargoZone>().Count();

            // Вернуть профиль запуска (не оставлять принудительный выбор)
            GraphicsProfileService.ApplyStart();

            // Фаза 7: транспорт на базаре — ишак вдоль фруктовых рядов, микровэн по улице у оптовки
            var ride = new StringBuilder();
            bool rideOk = true;
            yield return RideSteps(installer, ride, stats, ok => rideOk &= ok);

            _report.AppendLine($"# Smoke test — {Application.platform}");
            _report.AppendLine();
            _report.AppendLine($"- Устройство: {SystemInfo.deviceModel}; GPU: {SystemInfo.graphicsDeviceName} ({SystemInfo.graphicsDeviceType}); RAM {SystemInfo.systemMemorySize} МБ; экран {Screen.width}×{Screen.height}");
            _report.AppendLine($"- Загрузка до сцены Chorsu: {loadSeconds:0.0} с; стартовый профиль (Auto): {startTier}");
            _report.AppendLine($"- Тачка взята: {(harnessed ? "да" : "НЕТ")}; пройдено с тачкой: {travelled:0} м; дынь в тачке: {melonsStart} → {melonsEnd}");
            _report.AppendLine($"- Сломанные (розовые) материалы: {pink}{(pink > 0 ? " — " + pinkList : "")}");
            _report.AppendLine($"- Ошибок в логе: {_errors.Count}");
            foreach (var e in _errors.Distinct().Take(10)) _report.AppendLine($"  - {e}");
            _report.AppendLine();
            _report.AppendLine("| Профиль | Кадр, мс | FPS без ограничения | p95, мс | Цель FPS в игре | Скриншот |");
            _report.AppendLine("|---|---|---|---|---|---|");
            foreach (var r in rows) _report.AppendLine(r);
            _report.AppendLine();
            _report.AppendLine("| Профиль | CPU, мс | CPU рендер, мс | GPU, мс | Draw calls | Треуг. | Тени (объектов) | Сборок GC в сек | GC КБ/кадр сред./пик |");
            _report.AppendLine("|---|---|---|---|---|---|---|---|---|");
            foreach (var r in perfRows) _report.AppendLine(r);

            _report.AppendLine();
            _report.AppendLine("## Транспорт на базаре (Фаза 7)");
            _report.AppendLine();
            _report.Append(ride);

            bool ok = pink == 0 && _errors.Count == 0 && harnessed && travelled > 5f && melonsEnd >= melonsStart - 2 && rideOk;
            Finish(ok, ok ? "всё в порядке" : "есть проблемы — см. отчёт");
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
            ctl.Mount(donkey);
            yield return null;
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
            Check(jump < 1.5f, $"камера без рывка при высадке (сдвиг за 2 кадра {jump:0.00} м)");
            Check(ctl.Player.position.y > -0.5f && ctl.Player.parent == null, $"игрок на земле (y={ctl.Player.position.y:0.00})");
            ScreenCapture.CaptureScreenshot(Path.Combine(Application.persistentDataPath, "smoke_ride_donkey_exit.png"));
            yield return new WaitForSeconds(0.3f);

            // ---- микровэн
            var van = cr.Van;
            Check(van, "микровэн на улице у оптовки");
            if (van)
            {
                var car = van.GetComponent<Posht.Riding.ArcadeCar>();
                playerRb.position = van.MountPoint - van.transform.right * 0.5f;
                yield return new WaitForSeconds(0.4f);
                ctl.Mount(van);
                yield return null;
                Check(ctl.Riding == (Posht.Riding.IMountable)van && car.Controlled && !brain.enabled, "сел в микровэн");
                if (rideCam.FirstPerson) rideCam.ToggleView();
                var c0 = van.transform.position;
                for (float t = 0; t < 2.5f; t += Time.deltaTime) { input.ScriptMove = new Vector2(0f, 1f); yield return null; }
                yield return MeasureRide("Микровэн по улице, 3-е лицо", 1.5f, stats, perf, () => input.ScriptMove = new Vector2(0f, 0.6f));
                ScreenCapture.CaptureScreenshot(Path.Combine(Application.persistentDataPath, "smoke_ride_van_third.png"));
                yield return null;
                rideCam.ToggleView();
                yield return new WaitForSeconds(0.6f);
                yield return MeasureRide("Микровэн, салон (1-е лицо)", 1.5f, stats, perf, () => input.ScriptMove = new Vector2(0f, 0.3f));
                ScreenCapture.CaptureScreenshot(Path.Combine(Application.persistentDataPath, "smoke_ride_van_interior.png"));
                yield return null;
                float driven = Flat(van.transform.position - c0).magnitude;
                Check(driven > 15f && Vector3.Angle(van.transform.up, Vector3.up) < 20f, $"проехал по улице {driven:0} м, на колёсах, скорость {car.Speed * 3.6f:0} км/ч");
                // тормоз и стоп: салон стоя — замер для каждого профиля, с выключением SSAO в салоне и без (как было)
                for (float t = 0; t < 5f && Mathf.Abs(car.Speed) > 0.5f; t += Time.deltaTime) { input.ScriptMove = new Vector2(0f, car.Speed > 0 ? -1f : 0f); yield return null; }
                input.ScriptMove = Vector2.zero;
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
            r.AppendLine("Скриншоты: smoke_ride_donkey_third/first/exit.png, smoke_ride_van_third/interior.png, smoke_ride_van_interior_oldssao.png");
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
            string path = Path.Combine(Application.persistentDataPath, "smoke_report.md");
            File.WriteAllText(path, _report.ToString());
            Log($"RESULT {(ok ? "PASS" : "FAIL")}: {why}. Отчёт: {path}\n{_report}");
            StartCoroutine(QuitSoon());
        }

        static IEnumerator QuitSoon()
        {
            yield return new WaitForSecondsRealtime(1f);
            Application.Quit();
        }

        static Vector3 Flat(Vector3 v) => new(v.x, 0, v.z);

        static void Log(string s) => Debug.Log("[SMOKE] " + s);
    }
}
