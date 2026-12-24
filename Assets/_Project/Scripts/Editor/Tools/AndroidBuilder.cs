using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace Posht.EditorTools.Tools
{
    /// <summary>
    /// Этап 11: сборка Android APK (Tools/Posht/Build Android APK).
    /// Настройки игрока задаются здесь через API (не руками в YAML): id пакета, IL2CPP + ARM64, только горизонтальная
    /// ориентация, Android 8.0+. APK подписывается отладочным ключом Unity — для тестовой установки на телефон;
    /// для Google Play нужен собственный keystore. Отчёт — Builds/Android/BuildReport.md.
    /// Batch: -executeMethod Posht.EditorTools.Tools.AndroidBuilder.BuildBatch
    /// </summary>
    public static class AndroidBuilder
    {
        public const string OutDir = "Builds/Android";
        public const string ApkName = "PoshtPosht_Chorsu.apk";
        public const string PackageId = "com.posht.chorsu";

        public static void ConfigurePlayer()
        {
            PlayerSettings.companyName = "Posht";
            PlayerSettings.productName = "POSHT-POSHT! Chorsu";
            PlayerSettings.SetApplicationIdentifier(UnityEditor.Build.NamedBuildTarget.Android, PackageId);
            PlayerSettings.bundleVersion = "0.1.0";
            PlayerSettings.Android.bundleVersionCode = 1;
            PlayerSettings.SetScriptingBackend(UnityEditor.Build.NamedBuildTarget.Android, ScriptingImplementation.IL2CPP);
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
            PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel26;
            PlayerSettings.Android.targetSdkVersion = AndroidSdkVersions.AndroidApiLevelAuto;
            PlayerSettings.defaultInterfaceOrientation = UIOrientation.AutoRotation;
            PlayerSettings.allowedAutorotateToLandscapeLeft = true;
            PlayerSettings.allowedAutorotateToLandscapeRight = true;
            PlayerSettings.allowedAutorotateToPortrait = false;
            PlayerSettings.allowedAutorotateToPortraitUpsideDown = false;
            PlayerSettings.enableFrameTimingStats = true; // CPU/GPU-время кадра для панели производительности
            PlayerSettings.Android.optimizedFramePacing = true; // Swappy: ровный интервал кадров при targetFrameRate
            PlayerSettings.Android.renderOutsideSafeArea = true; // вырезы экрана обрабатывает SafeAreaFitter HUD
            EditorUserBuildSettings.buildAppBundle = false;
            AssetDatabase.SaveAssets();
        }

        [MenuItem("Tools/Posht/Build Android APK")]
        public static BuildReport Build()
        {
            ConfigurePlayer();
            FestivalAssets.Ensure();
            if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.Android)
                EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.Android, BuildTarget.Android);

            Generators.CharacterAnimatorBuilder.EnsureFresh();
            var scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray();
            Directory.CreateDirectory(OutDir);
            string apk = Path.Combine(OutDir, ApkName);
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = scenes,
                locationPathName = apk,
                target = BuildTarget.Android,
                targetGroup = BuildTargetGroup.Android,
                options = DevOptions(),
            });
            WriteReport(report, scenes, apk);
            return report;
        }

        /// <summary>Аргумент <c>-devbuild</c> в командной строке Unity → Development-сборка с подключением Profiler
        /// (для замеров: счётчики GC Alloc работают только в ней). Без аргумента — обычная сборка.</summary>
        public static BuildOptions DevOptions() =>
            System.Environment.GetCommandLineArgs().Any(a => a == "-devbuild")
                ? BuildOptions.Development | BuildOptions.ConnectWithProfiler
                : BuildOptions.None;

        public static void BuildBatch()
        {
            var r = Build();
            EditorApplication.Exit(r.summary.result == BuildResult.Succeeded ? 0 : 1);
        }

        static void WriteReport(BuildReport r, string[] scenes, string apk)
        {
            var s = r.summary;
            var sb = new StringBuilder();
            sb.AppendLine("# Android build");
            sb.AppendLine();
            sb.AppendLine($"- Результат: **{s.result}**, ошибок {s.totalErrors}, предупреждений {s.totalWarnings}");
            sb.AppendLine($"- Время сборки: {s.totalTime:mm\\:ss}");
            if (File.Exists(apk)) sb.AppendLine($"- APK: `{apk}`, {new FileInfo(apk).Length / (1024f * 1024f):0.0} МБ");
            sb.AppendLine($"- Пакет: `{PackageId}`, версия {PlayerSettings.bundleVersion} ({PlayerSettings.Android.bundleVersionCode})");
            sb.AppendLine($"- IL2CPP, {PlayerSettings.Android.targetArchitectures}, Android {PlayerSettings.Android.minSdkVersion}+, Unity {Application.unityVersion}");
            sb.AppendLine($"- Сцены: {string.Join(", ", scenes.Select(Path.GetFileNameWithoutExtension))}");
            sb.AppendLine($"- Уровни качества: {string.Join(", ", QualitySettings.names)}");
            sb.AppendLine();
            if (s.result != BuildResult.Succeeded)
            {
                sb.AppendLine("## Ошибки");
                foreach (var step in r.steps)
                foreach (var m in step.messages.Where(m => m.type is LogType.Error or LogType.Exception))
                    sb.AppendLine("- " + m.content.Split('\n')[0]);
            }
            Directory.CreateDirectory(OutDir);
            File.WriteAllText(Path.Combine(OutDir, "BuildReport.md"), sb.ToString());
            Debug.Log("[AndroidBuilder]\n" + sb);
        }
    }
}
