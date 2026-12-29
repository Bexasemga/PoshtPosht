using System;
using Posht.Core;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Posht.Graphics
{
    /// <summary>
    /// Применяет графический профиль: URP-ассет (тени/MSAA/render scale/SSAO), LOD bias, дальность камеры и дымки,
    /// bloom/виньетка в глобальном Volume, целевой FPS. Выбор игрока хранится в GamePrefs (F6 — переключить).
    /// В редакторе исходные настройки качества возвращаются при выходе из Play Mode (QualitySettings — это настройки проекта).
    /// </summary>
    public static class GraphicsProfileService
    {
        public const string PrefsKey = "posht.graphics.tier";
        static readonly int PomStepsId = Shader.PropertyToID("_PoshtPomSteps");

        public static GraphicsProfile Current { get; private set; }
        public static event Action<GraphicsProfile> Changed;

        static bool _saved;
        static RenderPipelineAsset _origPipeline;
        static float _origLodBias;
        static int _origVSync;
        static VolumeProfile _runtimeVolumeProfile;

        /// <summary>Стартовый уровень: выбор игрока → режим конфига → Auto.</summary>
        public static GraphicsTier StartTier(GraphicsConfig config)
        {
            if (GamePrefs.HasKey(PrefsKey)) return (GraphicsTier)Mathf.Clamp(GamePrefs.GetInt(PrefsKey), 0, GraphicsConfig.TierCount(Application.isMobilePlatform) - 1);
            return config.startMode switch
            {
                GraphicsStartMode.Low => GraphicsTier.Low,
                GraphicsStartMode.Medium => GraphicsTier.Medium,
                GraphicsStartMode.High => GraphicsTier.High,
                GraphicsStartMode.Ultra => Application.isMobilePlatform ? GraphicsTier.High : GraphicsTier.Ultra,
                _ => config.AutoTier(Application.isMobilePlatform, SystemInfo.systemMemorySize),
            };
        }

        public static GraphicsProfile ApplyStart()
        {
            var config = GraphicsConfig.Load();
            if (!config) { Debug.LogWarning("[Graphics] нет Resources/PoshtGraphicsConfig — профиль не применён"); return null; }
            return Apply(config.Get(StartTier(config)));
        }

        public static GraphicsProfile Apply(GraphicsProfile p, bool remember = false)
        {
            if (!p) return null;
            SaveOriginals();
            var pipeline = GraphicsTweaks.Pipeline(p);
            if (pipeline && QualitySettings.renderPipeline != pipeline) QualitySettings.renderPipeline = pipeline;
            QualitySettings.lodBias = GraphicsTweaks.Value(GraphicsTweak.Lod, p.lodBias);
            QualitySettings.vSyncCount = GraphicsTweaks.Has(GraphicsTweak.VSync) ? (int)GraphicsTweaks.Value(GraphicsTweak.VSync, 0f) : _origVSync;
            Application.targetFrameRate = ResolveFrameRate((int)GraphicsTweaks.Value(GraphicsTweak.Fps, p.targetFrameRate));

            var cam = Camera.main;
            if (cam) cam.farClipPlane = p.cameraFar;
            if (RenderSettings.fog)
            {
                RenderSettings.fogEndDistance = Mathf.Min(p.fogEnd, p.cameraFar - 5f);
                RenderSettings.fogStartDistance = Mathf.Min(RenderSettings.fogStartDistance, RenderSettings.fogEndDistance * 0.5f);
            }
            ApplyVolume(p);
            // глубина земли (Posht/Ground): шаги Parallax Occlusion по профилю; Low — один сдвиг без самозатенения
            Shader.SetGlobalFloat(PomStepsId, p.tier switch { GraphicsTier.Low => 0f, GraphicsTier.Medium => 8f, GraphicsTier.High => 14f, _ => 22f });

            if (remember) { GamePrefs.SetInt(PrefsKey, (int)p.tier); GamePrefs.Save(); }
            Current = p;
            Changed?.Invoke(p);
            return p;
        }

        /// <summary>
        /// targetFrameRate профиля: число — жёсткий лимит; 0 — «без ограничения» (решение продюсера, Фаза 1):
        /// ПК — без лимита (-1, vSync выключен); телефон — частота экрана (60/90/120 Гц): выше экран не покажет,
        /// а значение -1 на Android означает 30 FPS.
        /// </summary>
        public static int ResolveFrameRate(int profileFps)
        {
            if (profileFps > 0) return profileFps;
            if (!Application.isMobilePlatform) return -1;
            int hz = Mathf.RoundToInt((float)Screen.currentResolution.refreshRateRatio.value);
            return Mathf.Max(60, hz);
        }

        static void ApplyVolume(GraphicsProfile p)
        {
            foreach (var vol in UnityEngine.Object.FindObjectsByType<Volume>(FindObjectsInactive.Exclude))
            {
                if (!vol.isGlobal || !vol.sharedProfile) continue;
                // собственная копия профиля на время игры — ассет на диске не меняется
                if (!vol.HasInstantiatedProfile()) _runtimeVolumeProfile = vol.profile;
                var prof = vol.profile;
                if (prof.TryGet<Bloom>(out var bloom)) bloom.active = GraphicsTweaks.On(GraphicsTweak.Bloom, p.bloom);
                if (prof.TryGet<Vignette>(out var vignette)) vignette.active = GraphicsTweaks.On(GraphicsTweak.Vignette, p.vignette);
            }
        }

        static void SaveOriginals()
        {
            if (_saved) return;
            _saved = true;
            _origPipeline = QualitySettings.renderPipeline;
            _origLodBias = QualitySettings.lodBias;
            _origVSync = QualitySettings.vSyncCount;
#if UNITY_EDITOR
            Application.quitting += Restore;
#endif
        }

        /// <summary>Вернуть настройки качества проекта (редактор: выход из Play Mode, тесты).</summary>
        public static void Restore()
        {
            if (!_saved) return;
            QualitySettings.renderPipeline = _origPipeline;
            QualitySettings.lodBias = _origLodBias;
            QualitySettings.vSyncCount = _origVSync;
            GraphicsTweaks.DropPipeline();
            _saved = false;
#if UNITY_EDITOR
            Application.quitting -= Restore;
#endif
            if (_runtimeVolumeProfile) UnityEngine.Object.Destroy(_runtimeVolumeProfile);
            Current = null;
        }
    }
}
