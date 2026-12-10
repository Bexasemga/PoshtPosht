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
        public TextAsset MinivanRig;
        public Material CarGlass;
        /// <summary>Светящийся материал-образец (фары, приборы): его копии получают цвет и яркость.</summary>
        public Material LampGlow;
        /// <summary>Тележка-арава, цепляется за купленным ишаком (Ф9, лавка транспорта).</summary>
        public GameObject ArbaModel;

        public static RideAssets Load() => Resources.Load<RideAssets>("Riding/RideAssets");
    }
}
