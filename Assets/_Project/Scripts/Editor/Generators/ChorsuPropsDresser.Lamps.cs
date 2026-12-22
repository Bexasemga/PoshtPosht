using System.Collections.Generic;
using Posht.Core;
using UnityEngine;

namespace Posht.EditorTools.Generators
{
    /// <summary>
    /// Фонари (2026-12-17): у каждой палатки свой светильник под навесом и уличные фонари по мотивам ташкентских.
    /// Модели — generate_props.py (группа «lamps»), источники света к ним ставит ChorsuAtmosphereDresser.DressNight
    /// по имени модели (цвет — по цветовой температуре: оранжевые лампы накаливания, тёплые абажуры, белые светодиоды).
    /// </summary>
    public static partial class ChorsuPropsDresser
    {
        // виды светильников прилавка и их доля: лампа накаливания, абажур, светодиодная линейка, восточный фонарь
        static readonly (string model, float weight)[] StallLampKinds =
        {
            ("StallLamp_Bulb", 0.32f), ("StallLamp_Shade", 0.24f), ("StallLamp_Tube", 0.28f), ("StallLamp_Lantern", 0.16f),
        };

        /// <summary>Светильник у каждой палатки: подвес под навесом (луч вверх по меше навеса), без навеса — прожектор на стойке.</summary>
        internal static void StallLamps()
        {
            var parent = new GameObject("Art_StallLamps").transform;
            parent.SetParent(_parent.parent, false);
            var rnd = new System.Random(1717);
            int hung = 0, clamped = 0;
            var counts = new Dictionary<string, int>();
            var stalls = new List<Transform>();
            foreach (var lg in Object.FindObjectsByType<LODGroup>(FindObjectsInactive.Exclude))
                if (lg.name.StartsWith("SM_Stall_") && lg.gameObject.activeInHierarchy) stalls.Add(lg.transform);

            foreach (var st in stalls)
            {
                float w = st.name.Contains("_W30") ? 3.0f : 2.2f;
                // временные MeshCollider на LOD0 — найти низ навеса
                var temp = new List<MeshCollider>();
                foreach (var mf in st.GetComponentsInChildren<MeshFilter>())
                    if (mf.name.Contains("_LOD0") && mf.sharedMesh)
                    {
                        var mc = mf.gameObject.AddComponent<MeshCollider>();
                        mc.sharedMesh = mf.sharedMesh;
                        temp.Add(mc);
                    }
                Physics.SyncTransforms();
                float x = ((float)rnd.NextDouble() - 0.5f) * w * 0.3f;
                var from = st.TransformPoint(new Vector3(x, 1.5f, -0.45f));
                Vector3 hang = default;
                bool roof = false;
                foreach (var h in Physics.RaycastAll(from, st.up, 1.6f, ~0, QueryTriggerInteraction.Ignore))
                    if (temp.Contains(h.collider as MeshCollider) && (!roof || h.point.y < hang.y)) { hang = h.point; roof = true; }
                foreach (var mc in temp) Object.DestroyImmediate(mc);

                GameObject go;
                string model;
                if (roof && hang.y > from.y + 0.65f)
                {
                    double r = rnd.NextDouble(), acc = 0;
                    model = StallLampKinds[0].model;
                    foreach (var (m, wt) in StallLampKinds) { acc += wt; if (r <= acc) { model = m; break; } }
                    // линейка — вдоль прилавка, остальные — случайный поворот
                    float yaw = model == "StallLamp_Tube" ? st.eulerAngles.y : (float)rnd.NextDouble() * 360f;
                    go = ChorsuArtDresser.Place($"{Props}/SM_{model}.fbx", parent, hang - Vector3.up * 0.01f, yaw, _rep);
                    hung++;
                }
                else
                {
                    // навеса нет (зонт, гора дынь, витрина) — прожектор на левой передней стойке, светит на товар
                    model = "StallLamp_Clamp";
                    var post = st.TransformPoint(new Vector3(-w / 2f + 0.035f, 2.0f, 0.2f));
                    go = ChorsuArtDresser.Place($"{Props}/SM_{model}.fbx", parent, post, st.eulerAngles.y + 180f, _rep);
                    clamped++;
                }
                if (!go) continue;
                go.name = $"SM_{model}_{hung + clamped}";
                counts[model] = counts.TryGetValue(model, out var c) ? c + 1 : 1;
            }
            var list = new List<string>();
            foreach (var kv in counts) list.Add($"{kv.Key.Replace("StallLamp_", "")} {kv.Value}");
            Debug.Log($"[Lamps] палаток {stalls.Count}: под навесом {hung}, на стойке {clamped} ({string.Join(", ", list)})");
        }

        /// <summary>
        /// Уличные фонари: hi-tech с синей полосой — на тротуаре со стороны базара (между опорами с «коброй»),
        /// консольные светодиодные — через один с ними, классические двурогие — вокруг фонтана,
        /// «ромашки» — на площадях. Ставятся только на свободное место.
        /// </summary>
        internal static void StreetLamps()
        {
            int placed = 0;
            var skipped = new List<string>();
            const float walkN = 130.4f, walkE = 130.4f;

            bool Lamp(string model, Vector3 pos, float yaw, float poleR)
            {
                var c = pos + Vector3.up * 1.4f;
                var sp = ChorsuGreyboxBuilder.SpawnPosition;
                if ((new Vector2(pos.x - sp.x, pos.z - sp.z)).sqrMagnitude < 6.5f * 6.5f)      // у выхода из метро камера за спиной не должна упираться в столб
                {
                    skipped.Add($"{model}@spawn");
                    return false;
                }
                if (Physics.CheckBox(c, new Vector3(poleR + 0.15f, 1.1f, poleR + 0.15f), Quaternion.identity, ~0, QueryTriggerInteraction.Ignore))
                {
                    skipped.Add($"{model}@({pos.x:0},{pos.z:0})");
                    return false;
                }
                var go = Place(model, pos, yaw);
                if (!go) return false;
                var cap = go.AddComponent<CapsuleCollider>();
                cap.radius = poleR; cap.height = 4f; cap.center = new Vector3(0, 2f, 0);
                go.layer = ProjectLayers.Environment;
                Physics.SyncTransforms();
                placed++;
                return true;
            }

            // тротуар у базара, между опорами с «коброй» (опоры через 30 м от −138): через один hi-tech и
            // консольный светодиодный; голова (+X) — к дороге. Дальняя сторона дороги занята задним планом.
            int k = 0;
            for (float t = -123f; t <= 126f; t += 30f, k++)
            {
                string model = k % 2 == 0 ? "Lamp_HiTech" : "Lamp_Console";
                float r = k % 2 == 0 ? 0.1f : 0.12f;
                Lamp(model, new Vector3(t, 0, walkN - 0.85f), 270f, r);
                Lamp(model, new Vector3(walkE - 0.85f, 0, t), 0f, r);
            }
            // фонтан: четыре классических по диагоналям
            var f = new Vector3(-24f, 0, 72f);
            foreach (var (dx, dz) in new[] { (7.5f, 7.5f), (-7.5f, 7.5f), (7.5f, -7.5f), (-7.5f, -7.5f) })
                Lamp("Lamp_Classic2", f + new Vector3(dx, 0, dz), Mathf.Atan2(dx, dz) * Mathf.Rad2Deg + 90f, 0.16f);
            // площади: «ромашки» (у метро, перед аркой, у фонтана с юга)
            var m = ChorsuArtDresser.MetroCenter;
            foreach (var p in new[] { m + new Vector3(0, 0, -13f), new Vector3(-12.5f, 0, -62f), new Vector3(12.5f, 0, -62f), f + new Vector3(0, 0, -14f), new Vector3(-62f, 0, -62f) })
                Lamp("Lamp_Daisy", p, 18f, 0.2f);

            // площадь перед входом (2026-12-21): аллея классических фонарей к метро и «ромашки» (у самих порталов точечный свет пересвечивает стены — там свет даёт зал)
            for (float z = 52f; z <= 100f; z += 16f)
                foreach (float x in new[] { -9f, 9f })
                    Lamp("Lamp_Classic2", new Vector3(x, 0, z), x < 0 ? 90f : 270f, 0.16f);
            foreach (var p in new[] { new Vector3(-26f, 0, 60f), new Vector3(24f, 0, 62f), new Vector3(-30f, 0, 92f) })
                Lamp("Lamp_Daisy", p, 18f, 0.2f);

            Debug.Log($"[Lamps] уличных фонарей {placed}, пропущено {skipped.Count}: {string.Join(", ", skipped)}");
        }
    }
}
