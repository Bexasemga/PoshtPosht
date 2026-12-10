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
            var root = new GameObject("Minivan") { layer = ProjectLayers.Cart };
            root.SetActive(false); // Awake машины — после того, как подставим модель
            root.transform.SetPositionAndRotation(Position, Quaternion.Euler(0f, Yaw, 0f));

            Transform visual;
            if (Model)
            {
                visual = Instantiate(Model, root.transform).transform;
                foreach (var c in visual.GetComponentsInChildren<Collider>()) Destroy(c);
            }
            else visual = GameObject.CreatePrimitive(PrimitiveType.Cube).transform;
            visual.name = "Visual";
            visual.SetParent(root.transform, false);
            visual.localPosition = Vector3.zero;
            visual.localRotation = Quaternion.identity;
            if (Glass)
                foreach (var r in visual.GetComponentsInChildren<Renderer>(true))
                    if (r.name.StartsWith("glass")) r.sharedMaterials = System.Array.ConvertAll(r.sharedMaterials, _ => Glass);

            // кузов: коробка над колёсами (бордюр 0.12 м проходит подвеской, не кузовом), без трения о стены
            var pm = new PhysicsMaterial("CarBody") { dynamicFriction = 0.05f, staticFriction = 0.05f, bounciness = 0.1f,
                frictionCombine = PhysicsMaterialCombine.Minimum };
            var body = root.AddComponent<BoxCollider>();
            body.center = new Vector3(0f, 0.95f, 0f);
            body.size = new Vector3(1.36f, 1.2f, 3.4f);
            body.sharedMaterial = pm;
            var roof = root.AddComponent<BoxCollider>();
            roof.center = new Vector3(0f, 1.7f, -0.15f);
            roof.size = new Vector3(1.3f, 0.4f, 2.9f);
            roof.sharedMaterial = pm;

            var seat = new GameObject("Seat").transform;
            seat.SetParent(root.transform, false);
            seat.localPosition = new Vector3(-0.33f, 0.66f, 0.5f);

            root.AddComponent<Rigidbody>();
            Car = root.AddComponent<ArcadeCar>();
            Car.Visual = visual;
            Car.Cam = lab.Cam;
            Car.Ui = lab.Ui;
            Mount = root.AddComponent<CarMount>();
            Mount.Init(Car, seat);
            root.SetActive(true);
            lab.AddVehicle(Mount);
        }
    }
}
