using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Posht.Graphics
{
    /// <summary>
    /// «Киношный» вид для записи трейлера (<c>-trailer dome</c>), игра это не вызывает:
    /// сверхвыборка (render scale до 2 — сглаживание без мерцания на мелочи), дальние LOD, глубина резкости Bokeh.
    /// Фокусное расстояние объектива считается из FOV (кадр 24 мм), поэтому размытие фона на крупных планах «как у камеры».
    /// Вызывать после <see cref="GraphicsProfileService.Apply"/>: профиль меняет URP-ассет и lodBias.
    /// </summary>
    public static class TrailerLook
    {
        static Volume _vol;
        static DepthOfField _dof;

        public static void Setup(Camera cam, float renderScale, float lodBias)
        {
            if (GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset urp)
                urp.renderScale = Mathf.Clamp(renderScale, 0.5f, 2f);
            QualitySettings.lodBias = lodBias;
            QualitySettings.maximumLODLevel = 0;
            if (cam && cam.TryGetComponent<UniversalAdditionalCameraData>(out var data)) data.renderPostProcessing = true;
            if (_vol) return;

            var go = new GameObject("[TrailerDof]");
            Object.DontDestroyOnLoad(go);
            _vol = go.AddComponent<Volume>();
            _vol.isGlobal = true;
            _vol.priority = 500f;
            _vol.weight = 0f;
            var profile = ScriptableObject.CreateInstance<VolumeProfile>();
            _dof = profile.Add<DepthOfField>(true);
            _dof.mode.Override(DepthOfFieldMode.Bokeh);
            _dof.bladeCount.Override(7);
            _dof.bladeCurvature.Override(0.85f);
            _vol.sharedProfile = profile;
        }

        /// <summary>Глубина резкости на кадр. aperture ≤ 0 — выключена (общие планы).</summary>
        public static void Dof(float aperture, float focusDistance, float verticalFov)
        {
            if (!_vol) return;
            _vol.weight = aperture > 0f ? 1f : 0f;
            if (aperture <= 0f) return;
            _dof.aperture.value = Mathf.Clamp(aperture, 1f, 32f);
            _dof.focusDistance.value = Mathf.Max(0.1f, focusDistance);
            _dof.focalLength.value = Mathf.Clamp(12f / Mathf.Tan(Mathf.Max(1f, verticalFov) * 0.5f * Mathf.Deg2Rad), 1f, 300f);
        }
    }
}
