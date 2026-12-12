using UnityEngine;
using UnityEngine.Rendering;

namespace Posht.Graphics
{
    public enum GraphicsTier { Low = 0, Medium = 1, High = 2, Ultra = 3 }

    /// <summary>
    /// Графический профиль (бриф, раздел 13). Тени, MSAA, масштаб рендера и SSAO живут в своём URP-ассете профиля
    /// (URP_Low/Medium/High со своими рендерерами); остальное применяет <see cref="GraphicsProfileService"/>.
    /// Значения правятся в инспекторе ассета — это и есть «конфигурация» профилей.
    /// </summary>
    [CreateAssetMenu(menuName = "Posht/Graphics Profile", fileName = "GP_")]
    public sealed class GraphicsProfile : ScriptableObject
    {
        public GraphicsTier tier;

        [Header("Рендер")]
        [Tooltip("URP-ассет профиля: тени (дальность, каскады, разрешение, мягкость), MSAA, render scale, SSAO в рендерере")]
        public RenderPipelineAsset pipeline;
        [Tooltip("Множитель дистанций LOD: меньше — раньше переключаемся на упрощённые модели")]
        public float lodBias = 1f;
        [Tooltip("Дальность камеры, м")]
        public float cameraFar = 600f;
        [Tooltip("Конец дымки, м (дымка прячет границу дальности)")]
        public float fogEnd = 520f;
        public bool bloom = true;
        public bool vignette = true;
        [Tooltip("Лимит FPS; 0 — без ограничения (телефон: частота экрана, ПК: без предела)")]
        public int targetFrameRate = 0;

        [Header("Толпа")]
        public int npcPoolSize = 20;
        public int npcMaxActive = 16;
        public float npcActiveRadius = 45f;
        [Tooltip("Ближе — логика NPC каждый кадр, дальше — npcFarLogicHz раз в секунду")]
        public float npcNearLogicRadius = 25f;
        public float npcFarLogicHz = 4f;
        [Tooltip("Дальше этой дистанции аниматор NPC выключается (упрощённые NPC вдали)")]
        public float npcAnimatorDistance = 999f;
    }
}
