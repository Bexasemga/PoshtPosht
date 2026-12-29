using System;
using Posht.Core;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Posht.Graphics
{
    /// <summary>Пункты детальных настроек графики. Порядок не важен: сохраняются по имени.</summary>
    public enum GraphicsTweak { RenderScale, Msaa, ShadowRes, ShadowDistance, Lod, Crowd, Fps, VSync, Ssao, SunShafts, Volumetric, Bloom, Vignette }

    /// <summary>
    /// Детальные настройки графики поверх профиля: игрок поправил пункт — его значение главнее профильного, остальное как в профиле.
    /// Выбор готового качества поправки стирает. Ассеты профилей не меняются: тени, сглаживание и масштаб пишутся в копию URP-ассета,
    /// и только пока поправки есть (в редакторе правка самого ассета осталась бы в проекте).
    /// </summary>
    public static class GraphicsTweaks
    {
        const string Prefix = "posht.gfx.";
        /// <summary>Автопрогон, съёмка и тесты работают на чистом профиле.</summary>
        public static bool Enabled = true;

        static UniversalRenderPipelineAsset _copy;
        static RenderPipelineAsset _source;

        static string Key(GraphicsTweak t) => Prefix + t;
        public static bool Has(GraphicsTweak t) => Enabled && GamePrefs.HasKey(Key(t));
        public static float Value(GraphicsTweak t, float profile) => Has(t) ? GamePrefs.GetFloat(Key(t), profile) : profile;
        public static bool On(GraphicsTweak t, bool profile) => Has(t) ? GamePrefs.GetFloat(Key(t)) > 0.5f : profile;
        public static void Set(GraphicsTweak t, float value) => GamePrefs.SetFloat(Key(t), value);

        public static bool Any
        {
            get { foreach (GraphicsTweak t in Enum.GetValues(typeof(GraphicsTweak))) if (Has(t)) return true; return false; }
        }

        public static void Clear()
        {
            foreach (GraphicsTweak t in Enum.GetValues(typeof(GraphicsTweak))) GamePrefs.DeleteKey(Key(t));
        }

        static bool NeedsCopy => Has(GraphicsTweak.RenderScale) || Has(GraphicsTweak.Msaa) || Has(GraphicsTweak.ShadowRes) || Has(GraphicsTweak.ShadowDistance);

        /// <summary>URP-ассет для профиля: сам ассет или его копия с поправками игрока.</summary>
        public static RenderPipelineAsset Pipeline(GraphicsProfile p)
        {
            if (!NeedsCopy || p.pipeline is not UniversalRenderPipelineAsset src) return p.pipeline;
            if (!_copy || _source != p.pipeline)
            {
                var old = _copy;
                _copy = UnityEngine.Object.Instantiate(src);
                _copy.name = src.name + " (своя)";
                _copy.hideFlags = HideFlags.HideAndDontSave;
                _source = p.pipeline;
                if (old) { QualitySettings.renderPipeline = _copy; UnityEngine.Object.Destroy(old); }
            }
            _copy.renderScale = Mathf.Clamp(Value(GraphicsTweak.RenderScale, src.renderScale), 0.5f, 2f);
            _copy.msaaSampleCount = (int)Value(GraphicsTweak.Msaa, src.msaaSampleCount);
            _copy.mainLightShadowmapResolution = (int)Value(GraphicsTweak.ShadowRes, src.mainLightShadowmapResolution);
            _copy.additionalLightsShadowmapResolution = Has(GraphicsTweak.ShadowRes) ? _copy.mainLightShadowmapResolution : src.additionalLightsShadowmapResolution;
            _copy.shadowDistance = Value(GraphicsTweak.ShadowDistance, src.shadowDistance);
            return _copy;
        }

        /// <summary>Есть ли эффект в рендерере текущего качества (SSAO нет у LOW/MEDIUM, объёмный свет — только ULTRA).</summary>
        public static bool Available<T>() where T : ScriptableRendererFeature
        {
            if (Current is not { } urp) return false;
            foreach (var data in urp.rendererDataList)
                if (data) foreach (var f in data.rendererFeatures) if (f is T) return true;
            return false;
        }

        public static UniversalRenderPipelineAsset Current => (QualitySettings.renderPipeline ? QualitySettings.renderPipeline : GraphicsSettings.defaultRenderPipeline) as UniversalRenderPipelineAsset;

        public static void DropPipeline()
        {
            if (_copy) UnityEngine.Object.Destroy(_copy);
            _copy = null; _source = null;
        }
    }
}
