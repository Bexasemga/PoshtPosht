using UnityEngine;

namespace Posht.Graphics
{
    public enum GraphicsStartMode { Auto, Low, Medium, High }

    /// <summary>
    /// Конфигурация графики: три профиля и стартовый режим. Лежит в Resources (PoshtGraphicsConfig),
    /// чтобы попасть в сборку вместе с URP-ассетами профилей. Auto выбирает профиль по памяти устройства.
    /// </summary>
    [CreateAssetMenu(menuName = "Posht/Graphics Config", fileName = "PoshtGraphicsConfig")]
    public sealed class GraphicsConfig : ScriptableObject
    {
        public const string ResourcePath = "PoshtGraphicsConfig";

        public GraphicsProfile low;
        public GraphicsProfile medium;
        public GraphicsProfile high;
        public GraphicsStartMode startMode = GraphicsStartMode.Auto;
        [Tooltip("Auto на телефоне: ОЗУ меньше — LOW")]
        public int lowMemoryMb = 3500;

        public GraphicsProfile Get(GraphicsTier tier) => tier switch
        {
            GraphicsTier.Low => low,
            GraphicsTier.Medium => medium,
            _ => high,
        };

        public static GraphicsConfig Load() => Resources.Load<GraphicsConfig>(ResourcePath);

        /// <summary>Профиль «Auto»: ПК/редактор — HIGH; телефон — LOW при малой ОЗУ, иначе MEDIUM.
        /// HIGH на телефоне сам не включается (Фаза 1, цель 60 FPS везде): объём ОЗУ не говорит о мощности GPU,
        /// а MSAA 4× + SSAO + 4 каскада теней на телефоне 60 FPS не держат. Вручную HIGH выбрать можно.</summary>
        public GraphicsTier AutoTier(bool mobile, int memoryMb)
        {
            if (!mobile) return GraphicsTier.High;
            if (memoryMb < lowMemoryMb) return GraphicsTier.Low;
            return GraphicsTier.Medium;
        }
    }
}
