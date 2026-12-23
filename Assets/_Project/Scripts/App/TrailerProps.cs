using UnityEngine;

namespace Posht.App
{
    /// <summary>
    /// Модели для трейлера, которых нет в сценах (Resources/Trailer/TrailerProps). Ассет создаёт
    /// Posht.EditorTools.Tools.TrailerBuild на время сборки и удаляет после — в обычную игру они не попадают.
    /// </summary>
    public sealed class TrailerProps : ScriptableObject
    {
        public const string ResourcePath = "Trailer/TrailerProps";

        [Tooltip("Медовый прилавок зала (SM_HallCounter_Honey_W30): генератор не поставил ни одного")]
        public GameObject honeyCounter;
        [Tooltip("Праздничный состав фильма (SK_Raqqosa1…, SK_KelinOq, SK_Kuyov): танцуют без покупок в руках")]
        public GameObject[] cast;

        public static TrailerProps Load() => Resources.Load<TrailerProps>(ResourcePath);
    }
}
