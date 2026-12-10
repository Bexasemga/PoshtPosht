using Posht.Core;
using UnityEngine;

namespace Posht.Riding
{
    /// <summary>Микровэн из модели: кузов-коробки, Rigidbody, место водителя, ArcadeCar + CarMount. Полигон и базар — одинаково.</summary>
    public static class CarFactory
    {
        public static CarMount Spawn(GameObject model, Material glass, Vector3 pos, float yaw, RideCamera cam, RideTouchControls ui)
        {
            var root = new GameObject("Minivan") { layer = ProjectLayers.Cart };
            root.SetActive(false); // Awake машины — после того, как подставим модель
            root.transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, yaw, 0f));

            Transform visual;
            if (model)
            {
                visual = Object.Instantiate(model, root.transform).transform;
                foreach (var c in visual.GetComponentsInChildren<Collider>()) Object.Destroy(c);
            }
            else visual = GameObject.CreatePrimitive(PrimitiveType.Cube).transform;
            visual.name = "Visual";
            visual.SetParent(root.transform, false);
            visual.localPosition = Vector3.zero;
            visual.localRotation = Quaternion.identity;
            if (glass)
                foreach (var r in visual.GetComponentsInChildren<Renderer>(true))
                    if (r.name.StartsWith("glass")) r.sharedMaterials = System.Array.ConvertAll(r.sharedMaterials, _ => glass);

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
            var car = root.AddComponent<ArcadeCar>();
            car.Visual = visual;
            car.Cam = cam;
            car.Ui = ui;
            var mount = root.AddComponent<CarMount>();
            mount.Init(car, seat);
            root.SetActive(true);
            return mount;
        }
    }
}
