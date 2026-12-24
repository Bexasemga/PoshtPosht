using System.Collections.Generic;
using System.Linq;
using Posht.App;
using Posht.Gameplay.NPC;
using UnityEditor;
using UnityEngine;

namespace Posht.EditorTools.Generators
{
    /// <summary>Утро и вечер базара (2026-12-24): машины с товаром, грузчики с ящиками, дворники с тележками. Оживляет <see cref="DayShift"/>.</summary>
    public static partial class ChorsuAmbientLifeBuilder
    {
        // машина у рядов: место, поворот (товар — сзади машины)
        static readonly (Vector3 at, float yaw)[] VanSpots =
        {
            (new Vector3(41f, 0, 52f), 0f), (new Vector3(62f, 0, 80f), 90f), (new Vector3(-46f, 0, -6f), 180f), (new Vector3(-76f, 0, 25f), 90f), (new Vector3(47f, 0, -6f), 0f), (new Vector3(70f, 0, -25f), 90f),
            (new Vector3(41f, 0, 38f), 0f), (new Vector3(80f, 0, 80f), 90f), (new Vector3(-46f, 0, 8f), 0f), (new Vector3(-60f, 0, 24f), 90f), (new Vector3(88f, 0, 80f), 90f), (new Vector3(48f, 0, 4f), 0f), (new Vector3(108f, 0, 60f), 0f),
        };
        static readonly (Vector3 at, float yaw)[] SweepSpots =
        {
            (new Vector3(28f, 0, 80f), 200f), (new Vector3(75f, 0, 71f), 180f), (new Vector3(75f, 0, 5f), 180f), (new Vector3(-76f, 0, 15f), 180f), (new Vector3(6f, 0, 60f), 90f), (new Vector3(-20f, 0, 70f), 90f), (new Vector3(70f, 0, -47f), 180f),
        };

        static void BuildShift()
        {
            _feastRep = new ChorsuArtDresser.Report();
            Physics.SyncTransforms();
            var old = GameObject.Find("[DayShift]"); if (old) Object.DestroyImmediate(old);
            var root = new GameObject("[DayShift]").transform;
            Transform am = Child(root, "Morning"), pm = Child(root, "Evening");
            string[] loads = { "Load_Tomato", "Load_Greens", "Load_Apple", "Load_Non", "Load_Sack" }, men = { "Porter", "Worker", "Aka", "Youth" };
            var busy = new List<string>(); int vans = 0, k = 0;
            foreach (var (at, yaw) in VanSpots)
            {
                if (vans >= 5) break;
                string who = Overlap(at, new Vector3(yaw % 180 == 0 ? 1.4f : 3.9f, 1.1f, yaw % 180 == 0 ? 3.9f : 1.4f));
                if (who != "нет") { busy.Add($"{at}: {who}"); continue; }
                var v = Child(am, "Van" + vans); v.SetPositionAndRotation(Ground(at), Quaternion.Euler(0, yaw, 0));
                Prop2($"{PropsDir}/{(vans % 2 == 0 ? "SM_Truck_Small" : "SM_Car_Van")}.fbx", v, new Vector3(0, 0, 1.4f), vans % 2 == 0 ? 180 : 0);
                Prop("Van_Load", v, new Vector3(0, 0, -2.2f), 180, false);
                Box(v, "Body", new Vector3(0, 1f, 1.4f), new Vector3(1.9f, 2f, 4.6f)); Box(v, "Goods", new Vector3(-0.2f, 0.4f, -2.3f), new Vector3(2.6f, 0.8f, 1.1f));
                for (int i = 0; i < 3; i++, k++)
                {
                    var p = v.TransformPoint(new Vector3((i - 1) * 1.3f, 0, -3.5f));
                    var go = Actor(men[k % men.Length], v, p, yaw + 180f); if (!go) continue;
                    go.name = "Carrier" + k;
                    var rb = go.AddComponent<Rigidbody>(); rb.isKinematic = true; rb.interpolation = RigidbodyInterpolation.Interpolate;
                    var load = Prop2($"{PropsDir}/SM_{loads[k % loads.Length]}.fbx", go.transform, new Vector3(0, 0.98f, 0.38f), 0);
                    if (load) { load.name = "Load"; load.transform.localPosition = new Vector3(0, 0.98f, 0.38f); foreach (var c in load.GetComponentsInChildren<Collider>()) Object.DestroyImmediate(c); }
                    go.AddComponent<PorterWalker>();
                    go.SetActive(false);                                          // маршрут ищет DayShift
                }
                vans++;
            }
            int sw = 0;
            foreach (var (at, yaw) in SweepSpots)
            {
                if (Overlap(at, new Vector3(0.4f, 1.1f, 0.4f)) is var b && b != "нет") { busy.Add($"дворник {at}: {b}"); continue; }
                var go = Actor(sw % 2 == 0 ? "Worker" : "Opa", pm, at, yaw); if (!go) continue;
                go.name = "Sweeper" + sw++;
                var cart = at + Quaternion.Euler(0, yaw, 0) * new Vector3(-1.7f, 0, -0.9f);
                if (Overlap(cart, new Vector3(0.7f, 1.1f, 0.5f)) == "нет") { var c = Child(pm, "Cart" + sw); c.SetPositionAndRotation(Ground(cart), Quaternion.Euler(0, yaw + 25f, 0)); Prop("Sweeper_Cart", c, Vector3.zero, 0); }
            }
            var shift = root.gameObject.AddComponent<DayShift>();
            shift.morning = am; shift.evening = pm;
            shift.broom = AssetDatabase.LoadAssetAtPath<GameObject>($"{PropsDir}/SM_Broom.fbx");
            shift.litter = new[] { ("Cabbage", new Color(0.42f, 0.56f, 0.20f)), ("Onion", new Color(0.62f, 0.30f, 0.12f)), ("Paper", new Color(0.74f, 0.70f, 0.60f)) }.Select(m => LitterMat(m.Item1, m.Item2)).ToArray();
            am.gameObject.SetActive(false); pm.gameObject.SetActive(false);
            Debug.Log($"[DayShift] машин {vans}, грузчиков {k}, дворников {sw}, не найдено {_feastRep.Missing.Count}; занято: {string.Join(" | ", busy)}");
        }

        static Material LitterMat(string name, Color c)
        {
            string path = $"Assets/_Project/Art/Materials/M_Litter_{name}.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!m) { m = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(m, path); }
            m.SetColor("_BaseColor", c); m.SetFloat("_Smoothness", 0.25f); m.SetFloat("_Cull", 0f); m.enableInstancing = true; EditorUtility.SetDirty(m);
            return m;
        }
    }
}
