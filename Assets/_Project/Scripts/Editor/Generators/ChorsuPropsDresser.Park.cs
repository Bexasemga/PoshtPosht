using System.Collections.Generic;
using Posht.Core;
using Posht.Gameplay.World;
using UnityEngine;

namespace Posht.EditorTools.Generators
{
    /// <summary>
    /// Скверы (2026-12-22): хауз на южной аллее, виноградные галереи, тапчаны под чинарами, клумбы-звёзды, деревья и кусты
    /// на газонах ChorsuGroundPlan. Как и вся зелень — только на свободное место; пропуски пишутся в лог.
    /// </summary>
    public static partial class ChorsuPropsDresser
    {
        internal static void Park()
        {
            Physics.SyncTransforms();
            var skipped = new List<string>();
            var count = new Dictionary<string, int>();
            bool Busy(Vector3 pos, float yaw, Vector3 half) =>
                Physics.CheckBox(pos + Vector3.up * (0.25f + half.y), half, Quaternion.Euler(0, yaw, 0), ~0, QueryTriggerInteraction.Ignore);
            GameObject Try(string name, Vector3 pos, float yaw, Vector3 half, float scale = 1f)
            {
                if (Busy(pos, yaw, half)) { skipped.Add($"{name}@({pos.x:0},{pos.z:0})"); return null; }
                var go = Place(name, pos, yaw);
                if (!go) return null;
                go.transform.localScale = Vector3.one * scale;
                count[name] = count.TryGetValue(name, out var c) ? c + 1 : 1;
                return go;
            }
            void Solid(GameObject go) { if (go) { AddBoundsCollider(go); Physics.SyncTransforms(); } }
            void Trunk(GameObject go)
            {
                if (!go) return;
                var col = go.AddComponent<CapsuleCollider>();
                col.radius = 0.3f; col.height = 2.6f; col.center = new Vector3(0, 1.3f, 0);
                go.layer = ProjectLayers.Environment;
                Physics.SyncTransforms();
            }

            // ---- хауз: восьмигранник из 8 коробок-бортов (не один ящик: у воды можно ходить по кругу)
            var h = ChorsuGroundPlan.Hauz;
            var hauz = Try("Hauz", h, 0, new Vector3(4.6f, 0.4f, 4.6f));
            if (hauz)
            {
                hauz.layer = ProjectLayers.Environment;
                for (int i = 0; i < 8; i++)
                {
                    var w = new GameObject("Hauz_Wall") { layer = ProjectLayers.Environment };
                    w.transform.SetParent(hauz.transform, false);
                    w.transform.localRotation = Quaternion.Euler(0, i * 45f, 0);
                    var b = w.AddComponent<BoxCollider>();
                    b.center = new Vector3(0, 0.5f, 2.95f); b.size = new Vector3(5.1f, 1f, 6.3f);
                }
                Physics.SyncTransforms();
                for (int i = 0; i < 8; i++)
                {
                    float a = i * 45f + 22.5f;
                    Solid(Try("Bench", h + Dir(a) * 10.2f, a + 180f, new Vector3(0.9f, 0.3f, 0.35f)));
                }
                foreach (float a in new[] { 45f, 135f, 225f, 315f })
                    Solid(Try("Planter_Long", h + Dir(a) * 11.6f, a, new Vector3(0.8f, 0.25f, 0.3f)));
                Flock(h + new Vector3(7.5f, 0, 2.5f), 60);
            }

            // ---- виноградные галереи на поперечной аллее, по обе стороны от хауза
            foreach (float s in new[] { -1f, 1f })
                for (int i = 0; i < 5; i++)
                {
                    var p = new Vector3(s * (20f + i * 4f), 0, -78f);
                    var go = Try("Pergola_4m", p, 90, new Vector3(1.8f, 0.6f, 1.9f));
                    if (!go) continue;
                    go.layer = ProjectLayers.Environment;
                    foreach (float px in new[] { -1.8f, 1.8f })
                        foreach (float pz in new[] { -2f, 0f, 2f })
                        {
                            var b = go.AddComponent<BoxCollider>();
                            b.center = new Vector3(px, 1.2f, pz); b.size = new Vector3(0.14f, 2.4f, 0.14f);
                        }
                    Physics.SyncTransforms();
                    if (i % 2 == 0) Solid(Try("Bench", p + new Vector3(0, 0, 1.25f), 180, new Vector3(0.8f, 0.3f, 0.2f)));
                }

            // ---- газоны: деревья сеткой со сдвигом, между ними — тапчаны, клумбы, кусты, цветы
            var r = new System.Random(2212);
            float R(float a, float b) => a + (float)r.NextDouble() * (b - a);
            var kinds = new[] { "Flora_Chinar", "Flora_Chinar", "Flora_Mulberry", "Flora_Mulberry", "Flora_Apricot", "Flora_Judas", "Flora_Pomegranate", "Flora_Willow" };
            var flowers = new[] { "Flora_Tulips", "Flora_Iris", "Flora_Poppies", "Flora_Hollyhock", "Flora_Chrysanthemum", "Flora_RoseBush", "Flora_Lavender" };
            int li = 0;
            foreach (var l in ChorsuGroundPlan.Lawns)
            {
                float w = l.x1 - l.x0, d = l.z1 - l.z0;
                bool big = w > 14f && d > 9f;
                if (big)
                {
                    // два тапчана в тени у края аллеи, клумба-звезда по центру
                    var c = new Vector3((l.x0 + l.x1) / 2, 0, (l.z0 + l.z1) / 2);
                    Solid(Try("Flowerbed_Star", c, 0, new Vector3(2.4f, 0.3f, 2.4f)));
                    foreach (float k in new[] { 0.24f, 0.76f })
                        Solid(Try("Tapchan", new Vector3(Mathf.Lerp(l.x0, l.x1, k), 0, c.z + R(-1f, 1f)), c.z < -70f ? 0f : 180f, new Vector3(1.4f, 0.5f, 1.2f)));
                }
                const float step = 7.5f;
                for (float x = l.x0 + 3f; x < l.x1 - 2f; x += step)
                for (float z = l.z0 + 3f; z < l.z1 - 2f; z += step)
                {
                    var p = new Vector3(x + R(-1.6f, 1.6f), 0, z + R(-1.6f, 1.6f));
                    if (ChorsuGroundPlan.Lawn(p.x, p.z) < 1.4f) continue;
                    double k = r.NextDouble();
                    if (k < 0.62) Trunk(Try(kinds[r.Next(kinds.Length)], p, R(0, 360), new Vector3(1.1f, 0.6f, 1.1f), R(0.85f, 1.25f)));
                    else if (k < 0.8) Solid(Try(r.Next(2) == 0 ? "Bush_Lilac" : "Bush_Boxwood", p, R(0, 360), new Vector3(0.8f, 0.4f, 0.8f), R(0.9f, 1.2f)));
                    int nf = r.Next(3);
                    for (int f = 0; f < nf; f++)
                    {
                        var q = p + new Vector3(R(-3f, 3f), 0, R(-3f, 3f));
                        if (ChorsuGroundPlan.Lawn(q.x, q.z) > 0.8f) Try(flowers[(li + r.Next(3)) % flowers.Length], q, R(0, 360), new Vector3(0.5f, 0.2f, 0.5f), R(0.9f, 1.3f));
                    }
                }
                li++;
            }

            // ---- пирамидальные тополя строем вдоль аллеи к медресе и скамьи между ними
            for (float z = -58f; z >= -96f; z -= 6f)
                foreach (float s in new[] { -1f, 1f })
                {
                    if (Mathf.Abs(z - h.z) < 15f) continue;
                    Trunk(Try("Flora_Poplar", new Vector3(s * 9f, 0, z), z * 13f, new Vector3(0.7f, 0.6f, 0.7f), 0.95f));
                }

            // ---- двор медресе: водоём посередине, шелковицы по углам, скамьи у худжр
            var kd = ChorsuGreyboxBuilder.KukeldashCenter;
            Solid(Try("Fountain_Big", kd, 22.5f, new Vector3(2.4f, 0.3f, 2.4f)));
            foreach (float s in new[] { -1f, 1f })
            {
                foreach (float z in new[] { -5f, 5f })
                    Trunk(Try("Flora_Mulberry", kd + new Vector3(s * 11f, 0, z), s * 40f + z, new Vector3(0.8f, 0.6f, 0.8f), 0.8f));
                Solid(Try("Flowerbed_Star", kd + new Vector3(s * 17f, 0, 0), 0, new Vector3(2.3f, 0.3f, 2.3f), 0.8f));
                foreach (float z in new[] { -7.6f, 7.6f })
                    Solid(Try("Bench", kd + new Vector3(s * 6f, 0, z), z > 0 ? 180f : 0f, new Vector3(0.8f, 0.3f, 0.3f)));
                Solid(Try("Tapchan", kd + new Vector3(s * 21.5f, 0, 6.5f), -90f * s, new Vector3(1.2f, 0.5f, 1.2f)));
            }
            // площадь мечети: кипарисы и скамьи по сторонам
            var mq = ChorsuGreyboxBuilder.MosqueCenter;
            foreach (float s in new[] { -1f, 1f })
            {
                for (int i = 0; i < 3; i++)
                    Trunk(Try("Flora_Cypress", mq + new Vector3(s * (9.5f + i * 3.6f), 0, 17.2f), i * 70f, new Vector3(0.5f, 0.6f, 0.5f)));
                Solid(Try("Bench", mq + new Vector3(s * 13f, 0, 19.2f), 0, new Vector3(0.8f, 0.3f, 0.3f)));
            }

            var sb = new List<string>();
            foreach (var kv in count) sb.Add($"{kv.Key} {kv.Value}");
            Debug.Log($"[Park] поставлено: {string.Join(", ", sb)}; пропущено {skipped.Count}: {string.Join(", ", skipped)}");
        }
    }
}
