using UnityEngine;

namespace Posht.Riding
{
    /// <summary>
    /// Модели транспорта для сцен, которые сами их не хранят (базар): Resources/Riding/RideAssets.
    /// Ассет создаёт и заполняет генератор (RidingLabGenerator.EnsurePresets), руками не правится.
    /// </summary>
    public sealed class RideAssets : ScriptableObject
    {
        public GameObject DonkeyModel;
        public GameObject MinivanModel;
        public Material CarGlass;

        public static RideAssets Load() => Resources.Load<RideAssets>("Riding/RideAssets");
    }
}
