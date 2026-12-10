using System.Collections.Generic;
using UnityEngine;

namespace Posht.Riding
{
    /// <summary>
    /// Ставит машины на полигон и регистрирует их в RidingLab: основная — микровэн (на ней шаги Фазы 5),
    /// рядом — хэтч «Шаҳар» и седан «Ипак». Компонент кладёт генератор сцены рядом с RidingLab.
    /// </summary>
    public sealed class CarLabSpawner : MonoBehaviour
    {
        public GameObject Model;
        public TextAsset Rig;
        public Material Glass;
        public Vector3 Position = new(-2.4f, 0.05f, 4f);
        public float Yaw;
        [Tooltip("Другие машины (хэтч, седан): модели, rig.json и места — по индексу")]
        public GameObject[] ExtraModels = System.Array.Empty<GameObject>();
        public TextAsset[] ExtraRigs = System.Array.Empty<TextAsset>();
        public Vector3[] ExtraPositions = { new(-2.4f, 0.05f, -2f), new(-2.4f, 0.05f, 10.5f) };

        public ArcadeCar Car { get; private set; }
        public CarMount Mount { get; private set; }
        /// <summary>Все машины полигона (первая — основная).</summary>
        public readonly List<CarMount> All = new();

        void Start()
        {
            var lab = RidingLab.Current;
            if (!lab) return;
            Mount = CarFactory.Spawn(Model, Glass, Position, Yaw, lab.Cam, lab.Ui, Rig);
            Car = Mount.GetComponent<ArcadeCar>();
            All.Add(Mount);
            lab.AddVehicle(Mount);
            for (int i = 0; i < ExtraModels.Length; i++)
            {
                if (!ExtraModels[i]) continue;
                var pos = i < ExtraPositions.Length ? ExtraPositions[i] : Position + new Vector3(-3.5f * (i + 1), 0f, 0f);
                var m = CarFactory.Spawn(ExtraModels[i], Glass, pos, Yaw, lab.Cam, lab.Ui, i < ExtraRigs.Length ? ExtraRigs[i] : null);
                All.Add(m);
                lab.AddVehicle(m);
            }
        }
    }
}
