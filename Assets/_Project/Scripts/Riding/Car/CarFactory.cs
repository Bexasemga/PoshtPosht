using Posht.Core;
using UnityEngine;

namespace Posht.Riding
{
    /// <summary>
    /// Машина из модели: кузов-коробки, Rigidbody, место водителя, ArcadeCar + CarMount + CarCabin (приборы, свет, радио).
    /// Размеры — из rig.json модели (null — микровэн Фазы 5). Полигон и базар — одинаково.
    /// </summary>
    public static class CarFactory
    {
        public static CarMount Spawn(GameObject model, Material glass, Vector3 pos, float yaw, RideCamera cam, RideTouchControls ui,
                                     TextAsset rigJson = null)
        {
            var rig = CarRig.Parse(rigJson);
            var root = new GameObject(rig.name) { layer = ProjectLayers.Cart };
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
            if (glass && rig.name != "Minivan")   // у микровэна стекло своё, прозрачнее: за ним подробный салон
                foreach (var r in visual.GetComponentsInChildren<Renderer>(true))
                    if (r.name.StartsWith("glass")) r.sharedMaterials = System.Array.ConvertAll(r.sharedMaterials, _ => glass);

            // кузов: коробка над колёсами (бордюр 0.12 м проходит подвеской, не кузовом), без трения о стены
            var pm = new PhysicsMaterial("CarBody") { dynamicFriction = 0.05f, staticFriction = 0.05f, bounciness = 0.1f,
                frictionCombine = PhysicsMaterialCombine.Minimum };
            if (rig.name == "Minivan" || rig.colliders == null || rig.colliders.Length == 0)
            {
                // микровэн — прежние коробки Фазы 5 (габариты и поведение у стен не меняются)
                AddBox(root, new Vector3(0f, 0.95f, 0f), new Vector3(1.36f, 1.2f, 3.4f), pm);
                AddBox(root, new Vector3(0f, 1.7f, -0.15f), new Vector3(1.3f, 0.4f, 2.9f), pm);
            }
            else
                foreach (var b in rig.colliders) AddBox(root, CarRig.V(b.center), CarRig.V(b.size), pm);

            var seat = new GameObject("Seat").transform;
            seat.SetParent(root.transform, false);
            seat.localPosition = rig.Seat;

            root.AddComponent<Rigidbody>();
            var car = root.AddComponent<ArcadeCar>();
            car.Visual = visual;
            car.Cam = cam;
            car.Ui = ui;
            car.Rig = rig;
            car.FeelPreset = Feel.CarFor(rig.name);
            var mount = root.AddComponent<CarMount>();
            mount.Init(car, seat, rig);
            if (model && rig.HasCabin) root.AddComponent<CarCabin>().Init(car, rig);
            root.SetActive(true);
            return mount;
        }

        static void AddBox(GameObject root, Vector3 c, Vector3 s, PhysicsMaterial pm)
        {
            var b = root.AddComponent<BoxCollider>();
            b.center = c;
            b.size = s;
            b.sharedMaterial = pm;
        }
    }
}
