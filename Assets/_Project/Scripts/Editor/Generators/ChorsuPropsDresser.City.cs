using System.Collections.Generic;
using Posht.Core;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Posht.EditorTools.Generators
{
    /// <summary>
    /// Окружение v3: городская мебель у улиц по краю базара — остановки, бетонные опоры с провисающими проводами,
    /// знаки и столбики у «зебр», велопарковка, стенды-карты, кондиционеры на фасадах. Ставится последним
    /// и только на свободное место (как зелень v2). Раскладка улиц — константы в ChorsuAtmosphereDresser.Streets.
    /// </summary>
    public static partial class ChorsuPropsDresser
    {
        const float WalkN = 130.4f, WalkE = 130.4f;   // середина тротуара у северной и восточной улицы

        internal static void CityProps()
        {
            Physics.SyncTransforms();
            var skipped = new List<string>();
            int placed = 0;
            GameObject Free(string name, Vector3 pos, float yaw, Vector3 half)
            {
                var c = pos + Vector3.up * (0.25f + half.y);
                if (Physics.CheckBox(c, half, Quaternion.Euler(0, yaw, 0), ~0, QueryTriggerInteraction.Ignore))
                {
                    skipped.Add($"{name}@({pos.x:0},{pos.z:0})");
                    return null;
                }
                var go = Put(name, pos, yaw);
                if (go) { Physics.SyncTransforms(); placed++; }
                return go;
            }

            // остановки: открытой стороной к дороге
            Free("BusStop", new Vector3(-12f, 0, WalkN), 0, new Vector3(2.1f, 1f, 0.9f));
            Free("BusStop", new Vector3(WalkE, 0, 36f), 90, new Vector3(2.1f, 1f, 0.9f));
            Free("BikeRack", new Vector3(-5.5f, 0, WalkN - 0.2f), 90, new Vector3(0.4f, 0.3f, 1.1f));
            Free("InfoBoard", new Vector3(-17.5f, 0, WalkN - 0.3f), 180, new Vector3(0.8f, 0.8f, 0.25f));
            Free("InfoBoard", new Vector3(-24f + 5.5f, 0, 72f + 6.5f), 200, new Vector3(0.8f, 0.8f, 0.25f));

            // знаки и столбики у «зебр» (по обе стороны перехода)
            foreach (float x in new[] { 25f, -30f })
            {
                Free("RoadSign", new Vector3(x - 2.6f, 0, WalkN + 0.6f), 0, new Vector3(0.3f, 0.6f, 0.3f));
                foreach (float dx in new[] { -1.9f, -1.0f, 1.0f, 1.9f })
                    Free("Bollard", new Vector3(x + dx, 0, WalkN + 0.7f), 0, new Vector3(0.1f, 0.3f, 0.1f));
            }
            foreach (float z in new[] { 0f, -60f })
            {
                Free("RoadSign", new Vector3(WalkE + 0.6f, 0, z + 2.6f), 90, new Vector3(0.3f, 0.6f, 0.3f));
                foreach (float dz in new[] { -1.9f, -1.0f, 1.0f, 1.9f })
                    Free("Bollard", new Vector3(WalkE + 0.7f, 0, z + dz), 0, new Vector3(0.1f, 0.3f, 0.1f));
            }

            int poles = Poles(true) + Poles(false);
            int ac = AcUnits();
            Debug.Log($"[ChorsuPropsDresser] город v3: поставлено {placed}, опор {poles}, кондиционеров {ac}, пропущено {skipped.Count}: {string.Join(", ", skipped)}");
        }

        /// <summary>Опоры через 30 м вдоль тротуара и провода между ними (3 провода, цепная линия с провисом 0.6 м).</summary>
        static int Poles(bool north)
        {
            var tops = new List<Vector3>();
            float yaw = north ? 270f : 0f;                             // траверса поперёк линии, локальный +X (светильник) — к дороге
            for (float t = -138f; t <= 126f; t += 30f)
            {
                var pos = north ? new Vector3(t, 0, WalkN + 0.75f) : new Vector3(WalkE + 0.75f, 0, t);
                if (Physics.CheckBox(pos + Vector3.up * 1.2f, new Vector3(0.25f, 1f, 0.25f), Quaternion.identity, ~0, QueryTriggerInteraction.Ignore))
                    continue;
                var go = Place("UtilityPole", pos, yaw);
                if (!go) continue;
                var cap = go.AddComponent<CapsuleCollider>();
                cap.radius = 0.16f; cap.height = 8.5f; cap.center = new Vector3(0, 4.25f, 0);
                go.layer = ProjectLayers.Environment;
                tops.Add(pos);
            }
            if (tops.Count < 2) return tops.Count;

            var side = north ? Vector3.forward : Vector3.right;        // локальный X траверсы в мире
            var verts = new List<Vector3>(); var tris = new List<int>();
            const int segs = 14, ring = 4;
            const float r = 0.012f, sag = 0.6f;
            for (int i = 0; i + 1 < tops.Count; i++)
            foreach (float off in new[] { -0.7f, 0.25f, 0.7f })
            {
                var a = tops[i] + side * off + Vector3.up * 8.16f;      // локальный +X опоры = side
                var b = tops[i + 1] + side * off + Vector3.up * 8.16f;
                var dir = (b - a).normalized;
                var n1 = Vector3.Cross(dir, Vector3.up).normalized;
                int baseV = verts.Count;
                for (int s = 0; s <= segs; s++)
                {
                    float u = s / (float)segs;
                    var p = Vector3.Lerp(a, b, u) + Vector3.down * (sag * 4f * u * (1f - u));
                    for (int k = 0; k < ring; k++)
                    {
                        float ang = k * Mathf.PI * 2f / ring;
                        verts.Add(p + (n1 * Mathf.Cos(ang) + Vector3.up * Mathf.Sin(ang)) * r);
                    }
                }
                for (int s = 0; s < segs; s++)
                for (int k = 0; k < ring; k++)
                {
                    int i0 = baseV + s * ring + k, i1 = baseV + s * ring + (k + 1) % ring;
                    tris.AddRange(new[] { i0, i1, i0 + ring, i1, i1 + ring, i0 + ring });
                }
            }
            var mesh = new Mesh { name = "PowerLines" };
            mesh.SetVertices(verts); mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals(); mesh.RecalculateBounds();
            string path = $"Assets/_Project/Art/Generated/M_PowerLines_{(north ? "N" : "E")}.asset";
            var old = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (old) { old.Clear(); EditorUtility.CopySerialized(mesh, old); mesh = old; }
            else AssetDatabase.CreateAsset(mesh, path);
            var wires = new GameObject($"PowerLines_{(north ? "N" : "E")}", typeof(MeshFilter), typeof(MeshRenderer));
            wires.transform.SetParent(_parent, false);
            wires.GetComponent<MeshFilter>().sharedMesh = mesh;
            var mr = wires.GetComponent<MeshRenderer>();
            mr.sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Project/Art/Materials/Palette/M_PAL_Rubber.mat");
            mr.shadowCastingMode = ShadowCastingMode.Off;
            return tops.Count;
        }

        /// <summary>Кондиционеры на фасадах за улицами: луч от дороги к дому, блок — на найденную стену.</summary>
        static int AcUnits()
        {
            var rng = new System.Random(4242);
            int n = 0;
            void Line(bool north)
            {
                for (float t = -136f; t <= 128f; t += 9f + (float)rng.NextDouble() * 7f)
                {
                    float y = 3.2f + (rng.Next(3)) * 3.1f + (float)rng.NextDouble() * 0.4f;
                    var from = north ? new Vector3(t, y, 135f) : new Vector3(135f, y, t);
                    var dir = north ? Vector3.forward : Vector3.right;
                    if (!Physics.Raycast(from, dir, out var hit, 14f, ~0, QueryTriggerInteraction.Ignore)) continue;
                    if (Vector3.Dot(hit.normal, -dir) < 0.9f || hit.collider.name.Contains("Bound")) continue;
                    var go = Place("AC_Unit", hit.point + hit.normal * 0.01f, Mathf.Atan2(hit.normal.x, hit.normal.z) * Mathf.Rad2Deg);
                    if (go) n++;
                }
            }
            Line(true);
            Line(false);
            return n;
        }
    }
}
