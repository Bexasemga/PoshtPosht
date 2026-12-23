using UnityEngine;

namespace Posht.App
{
    /// <summary>
    /// Праздничный состав (Resources/Festival/FestivalProps): танцовщицы, джигит, жених и невеста — модели без покупок в руках.
    /// Нужен и свадьбе в самой игре, и съёмке, поэтому лежит в Resources постоянно. Ссылки проверяет FestivalAssets перед каждой сборкой.
    /// </summary>
    public sealed class FestivalProps : ScriptableObject
    {
        public const string ResourcePath = "Festival/FestivalProps";

        [Tooltip("SK_Raqqosa1…3, SK_Yigit1, SK_KelinOq, SK_Kuyov (BlenderScripts/export_assets.py -- cast)")]
        public GameObject[] cast;

        public static FestivalProps Load() => Resources.Load<FestivalProps>(ResourcePath);
    }
}
