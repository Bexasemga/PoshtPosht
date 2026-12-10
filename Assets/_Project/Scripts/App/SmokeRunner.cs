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

            bool ok = pink == 0 && _errors.Count == 0 && harnessed && travelled > 5f && melonsEnd >= melonsStart - 2;
            Finish(ok, ok ? "всё в порядке" : "есть проблемы — см. отчёт");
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
