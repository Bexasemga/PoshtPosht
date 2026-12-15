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
        /// <summary>Машины потока на улицах вокруг базара (ночь Ф9, п.4): хэтч «Шаҳар» и седан «Ипак».</summary>
        public GameObject HatchModel, SedanModel;
        public TextAsset HatchRig, SedanRig;
        /// <summary>Куски разбитой дыни (ночь Ф9): корка и мякоть — палитровые материалы.</summary>
        public Material MelonRind, MelonFlesh;
        /// <summary>Трейлер (-trailer): метла, ведро, сено для кат-сцен; листва и вода для частиц.</summary>
        public GameObject BroomModel, BucketModel, HayModel;
        public Material LeafMat, LeafMat2, WaterMat;

        public static RideAssets Load() => Resources.Load<RideAssets>("Riding/RideAssets");
    }
}
