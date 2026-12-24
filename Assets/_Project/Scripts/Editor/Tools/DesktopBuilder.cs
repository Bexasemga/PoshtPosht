using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace Posht.EditorTools.Tools
{
    /// <summary>
    /// Сборки для ПК (Tools/Posht/Build macOS App, Build Windows EXE). Backend Mono — быстрая сборка для тестов.
    /// Windows требует модуль «Windows Build Support (Mono)» в Unity Hub.
    /// Batch: -executeMethod Posht.EditorTools.Tools.DesktopBuilder.BuildMacBatch / BuildWindowsBatch
    /// </summary>
    public static class DesktopBuilder
    {
        [MenuItem("Tools/Posht/Build macOS App")]
        public static BuildReport BuildMac() =>
            Build(BuildTarget.StandaloneOSX, "Builds/macOS/PoshtPosht_Chorsu.app");

        [MenuItem("Tools/Posht/Build Windows EXE")]
        public static BuildReport BuildWindows() =>
            Build(BuildTarget.StandaloneWindows64, "Builds/Windows/PoshtPosht_Chorsu.exe");

        public static void BuildMacBatch() => Exit(BuildMac());
        public static void BuildWindowsBatch() => Exit(BuildWindows());

        static BuildReport Build(BuildTarget target, string path)
        {
            if (!BuildPipeline.IsBuildTargetSupported(BuildTargetGroup.Standalone, target))
            {
                Debug.LogError($"[DesktopBuilder] Модуль сборки {target} не установлен (Unity Hub → Installs → Add modules)");
                return null;
            }
            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Standalone, AndroidBuilder.PackageId);
            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.iOS, AndroidBuilder.PackageId);
            PlayerSettings.SetScriptingBackend(NamedBuildTarget.Standalone, ScriptingImplementation.Mono2x);
            PlayerSettings.fullScreenMode = FullScreenMode.Windowed;
            PlayerSettings.defaultScreenWidth = 1600;
            PlayerSettings.defaultScreenHeight = 900;
            PlayerSettings.resizableWindow = true;
            PlayerSettings.enableFrameTimingStats = true; // CPU/GPU-время кадра для панели производительности (F4)
            Generators.CharacterAnimatorBuilder.EnsureFresh();
            Generators.RidingLabGenerator.EnsureRideAssets(); // модели транспорта базара (Resources/Riding/RideAssets) — всегда свежие
            FestivalAssets.Ensure(); // праздничный состав и контроллер людей: без них на свадьбе никто не танцует
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray(),
                locationPathName = path,
                target = target,
                targetGroup = BuildTargetGroup.Standalone,
                options = AndroidBuilder.DevOptions(),
            });
            Debug.Log($"[DesktopBuilder] {target}: {report.summary.result}, {report.summary.totalSize / (1024f * 1024f):0.0} МБ, ошибок {report.summary.totalErrors} → {path}");
            return report;
        }

        static void Exit(BuildReport r) =>
            EditorApplication.Exit(r != null && r.summary.result == BuildResult.Succeeded ? 0 : 1);
    }
}
