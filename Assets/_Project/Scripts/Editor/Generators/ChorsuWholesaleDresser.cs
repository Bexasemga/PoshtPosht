using Posht.EditorTools.Art;
using UnityEditor;
using UnityEngine;

namespace Posht.EditorTools.Generators
{
    /// <summary>
    /// Оптовка: модели из BlenderScripts/generate_wholesale.py ставятся на места серых коробок greybox
    /// (ChorsuGreyboxBuilder.BuildWholesale) один в один по габаритам. Коллайдеры остаются у greybox —
    /// прячем только MeshRenderer (как с куполом и метро). Пандус перекрашивается в бетон палитры.
    /// </summary>
    public static class ChorsuWholesaleDresser
    {
        const string Folder = ChorsuArtDresser.EnvFolder + "/Wholesale";

        public static void Dress(GameObject greyboxRoot, Transform art, ChorsuArtDresser.Report rep)
        {
            var g = greyboxRoot.transform.Find("Wholesale_Optovka");
            if (g == null) return;
            var parent = new GameObject("Art_Wholesale").transform;
            parent.SetParent(art, false);

            foreach (Transform t in g)
            {
                string n = t.name;
                string model = null;
                float yaw = t.eulerAngles.y;
                if (n == "Warehouse") { model = "Wholesale_Warehouse"; yaw += 180f; }       // ворота — во двор (на юг)
                else if (n == "LoadingDock") { model = "Wholesale_Dock"; yaw += 180f; }
                else if (n.StartsWith("Damas_")) { model = n.EndsWith("1") || n.EndsWith("3") ? "Damas_B" : "Damas_A"; yaw += 180f; } // задом к рампе
                else if (n.StartsWith("Truck_")) model = "Truck_Cargo";
                else if (n.StartsWith("Pallet_")) model = $"Pallet_Load_{Mathf.Clamp(Mathf.RoundToInt(t.localScale.y / 0.4f), 1, 4)}";
                else if (n.StartsWith("SupplierBooth_")) { model = "SupplierBooth"; yaw = -90f; } // окном во двор (на запад)
                else if (n == "LoadingDock_Ramp")
                {
                    // клин из Blender: у коробки greybox нет развёртки под фактуру бетона. Верхний край — на 0.3 м внутри платформы
                    var dock = g.Find("LoadingDock");
                    var ramp = ChorsuArtDresser.Place($"{Folder}/SM_Wholesale_DockRamp.fbx", parent, dock.position + new Vector3(14.7f, -0.6f, 0), 0f, rep);
                    if (ramp && t.TryGetComponent<MeshRenderer>(out var rr)) { rr.enabled = false; rep.Hidden++; }
                    continue;
                }
                if (model == null) continue;

                var baseY = t.position.y - t.localScale.y / 2f;
                var go = ChorsuArtDresser.Place($"{Folder}/SM_{model}.fbx", parent,
                    new Vector3(t.position.x, baseY, t.position.z), yaw, rep);
                if (go == null) continue;
                if (t.TryGetComponent<MeshRenderer>(out var r)) { r.enabled = false; rep.Hidden++; }
                rep.Props++;
            }
        }
    }
}
