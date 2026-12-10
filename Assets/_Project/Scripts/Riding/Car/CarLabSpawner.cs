using Posht.Core;
using UnityEngine;

namespace Posht.Riding
{
    /// <summary>
    /// Ставит микровэн на полигон и регистрирует его в RidingLab. Компонент кладёт генератор сцены рядом с RidingLab.
    /// </summary>
    public sealed class CarLabSpawner : MonoBehaviour
    {
        public GameObject Model;
        public Material Glass;
        public Vector3 Position = new(-2.4f, 0.05f, 4f);
        public float Yaw;

        public ArcadeCar Car { get; private set; }
        public CarMount Mount { get; private set; }

        void Start()
        {
            var lab = RidingLab.Current;
            if (!lab) return;
            var m = CarFactory.Spawn(Model, Glass, Position, Yaw, lab.Cam, lab.Ui);
            Car = m.GetComponent<ArcadeCar>();
            Mount = m;
            lab.AddVehicle(Mount);
        }
    }
}
