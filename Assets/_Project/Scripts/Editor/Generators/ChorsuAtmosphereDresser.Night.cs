using System.Collections.Generic;
using Posht.Graphics;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Posht.EditorTools.Generators
{
    /// <summary>
    /// Ночь (2026-12-17): источники света во всех светильниках — по имени модели (таблица <see cref="LampSpecs"/>).
    /// Цвет — по цветовой температуре, как у настоящих ламп: натрий 2000 K, лампы накаливания 2100–2700 K,
    /// абажуры 2900 K, светодиоды 4000–6000 K. Все источники выключены: включает <see cref="NightLights"/>
    /// ближайшие к камере по бюджету профиля, а дальним даёт мягкие пятна света на земле (Posht/LightPool,
    /// меши по клеткам 60 м). Тени — только у уличных прожекторов, ближайшим, на High/Ultra.
    /// Окна домов (палитра WindowLit/WindowFar) получают эмиссию, которую NightLights гасит днём.
    /// Всё лежит в [Atmosphere]/NightLights — пересоздаётся при каждой генерации.
    /// </summary>
    public static partial class ChorsuAtmosphereDresser
    {
        struct LampSpec
        {
            public string Name;            // подстрока имени экземпляра модели
            public LightType Type;
            public float Kelvin, Intensity, Range, Angle, Inner;
            public Vector3 Pos, Dir;       // в локальных координатах модели
            public bool Shadows;
            public float Pool;             // сила пятна света вдали
        }

        static LampSpec Spec(string n, LightType t, float k, float i, float r, Vector3 p, Vector3 dir = default,
            float ang = 0f, float inner = 0f, bool sh = false, float pool = 0.5f)
            => new() { Name = n, Type = t, Kelvin = k, Intensity = i, Range = r, Pos = p, Dir = dir == default ? Vector3.down : dir,
                       Angle = ang, Inner = inner, Shadows = sh, Pool = pool };

        // порядок важен: StallLamp_* раньше Lamp_* (подстрока). Позиции — по моделям generate_props.py
        static readonly LampSpec[] LampSpecs =
        {
            Spec("StallLamp_Bulb", LightType.Point, 2300f, 3.4f, 5.5f, new Vector3(0, -0.42f, 0), pool: 0.55f),
            Spec("StallLamp_Shade", LightType.Spot, 2900f, 7f, 6.5f, new Vector3(0, -0.42f, 0), Vector3.down, 150f, 85f, pool: 0.6f),
            Spec("StallLamp_Tube", LightType.Spot, 6000f, 6f, 6.5f, new Vector3(0, -0.24f, 0), Vector3.down, 165f, 110f, pool: 0.6f),
            Spec("StallLamp_Lantern", LightType.Point, 2100f, 2.8f, 5f, new Vector3(0, -0.48f, 0), pool: 0.45f),
            Spec("StallLamp_Clamp", LightType.Spot, 5200f, 10f, 7.5f, new Vector3(0, -0.06f, 0.3f), new Vector3(0, -0.6f, 0.8f), 80f, 40f, pool: 0.6f),
            Spec("Lamp_Classic2", LightType.Spot, 2700f, 13f, 14f, new Vector3(1.05f, 3.4f, 0), new Vector3(0.12f, -1f, 0), 150f, 55f, pool: 0.7f),
            Spec("Lamp_HiTech", LightType.Spot, 4800f, 50f, 18f, new Vector3(1.17f, 4.9f, 0), Vector3.down, 140f, 75f, true, 1f),
            Spec("Lamp_Daisy", LightType.Spot, 4000f, 110f, 28f, new Vector3(0, 8.9f, 0), Vector3.down, 155f, 95f, true, 1.3f),
            Spec("Lamp_Console", LightType.Spot, 5600f, 80f, 24f, new Vector3(1.87f, 7.9f, 0), new Vector3(0.25f, -1f, 0), 130f, 70f, true, 1.1f),
            // старые: чугунный фонарь базара (тёплая лампа под плафоном) и «кобра» на бетонной опоре (натрий)
            Spec("StreetLamp", LightType.Spot, 2700f, 18f, 13f, new Vector3(1.05f, 3.15f, 0), new Vector3(0.12f, -1f, 0), 150f, 55f, pool: 0.8f),
            Spec("UtilityPole", LightType.Spot, 2000f, 60f, 22f, new Vector3(1.97f, 7.2f, 0), new Vector3(0.33f, -1f, 0), 128f, 70f, true, 1.1f),
            // новые места (generate_places.py): прожекторы канатоходцев, «гуси» над вывесками мастеров, фонари у ворот двора
            Spec("Show_Flood", LightType.Spot, 3400f, 95f, 24f, new Vector3(0, -0.36f, 0.2f), new Vector3(0, -0.6f, 0.8f), 100f, 55f, true, 0.9f),
            Spec("Sign_Lamp", LightType.Spot, 3000f, 1.1f, 3.2f, new Vector3(0, 0.15f, 0.27f), new Vector3(0, -0.88f, -0.47f), 128f, 60f, pool: 0f),
            Spec("Foot_Light", LightType.Spot, 3000f, 5.5f, 6.5f, new Vector3(0, 0.24f, 0.08f), new Vector3(0, 0.72f, 0.69f), 112f, 60f, pool: 0f),   // рампа у задника арены
            Spec("Kerosene_Lamp", LightType.Point, 1900f, 1.3f, 4.2f, new Vector3(0, 0.6f, 0), pool: 0.3f),     // выше стекла: иначе под фонарём белое пятно
            Spec("Yard_Tandir", LightType.Point, 1900f, 1.7f, 4.5f, new Vector3(0, 1.3f, 0), pool: 0.3f),      // отсвет углей
            // нонвойхона и ряд еды (generate_food.py): жар тандыров, угли мангала и очагов
            Spec("Bakery_Oven", LightType.Point, 1900f, 2.2f, 5f, new Vector3(0, 0.95f, 1.25f), pool: 0.3f),
            Spec("Food_Plov", LightType.Point, 1900f, 1.6f, 4f, new Vector3(-1.35f, 0.5f, 1.7f), pool: 0.3f),
            Spec("Food_Shashlik", LightType.Point, 1900f, 2f, 4.5f, new Vector3(-0.9f, 1.25f, 1f), pool: 0.3f),
            Spec("Food_Lagmon", LightType.Point, 1900f, 1.6f, 4f, new Vector3(-1.35f, 0.5f, 1.7f), pool: 0.3f),
            // парк «Анхор» (generate_park.py): гирлянда арки, фонарики моста, люстра ротонды, сияние колеса
            Spec("Park_Gate", LightType.Point, 2700f, 6f, 9f, new Vector3(0, 4.3f, 0), pool: 0.6f),
            Spec("Park_Bridge", LightType.Point, 2700f, 5f, 9f, new Vector3(0, 2.9f, 0), pool: 0f),
            Spec("Park_Rotunda", LightType.Point, 2700f, 5f, 8f, new Vector3(0, 3.2f, 0), pool: 0.4f),
            Spec("Park_WheelBase", LightType.Point, 3000f, 26f, 22f, new Vector3(4.5f, 9f, 0), pool: 0.8f),
            Spec("Park_Balloons", LightType.Point, 2700f, 2.2f, 5f, new Vector3(0.4f, 2.2f, 0.6f), pool: 0.3f),
            Spec("Gate_Lamp", LightType.Point, 2300f, 2.6f, 5.5f, new Vector3(0, -0.24f, 0.34f), pool: 0.5f),
        };

        static int DressNight(Transform parent, Atmosphere atm)
        {
            var old = parent.Find("NightLights");
            if (old) Object.DestroyImmediate(old.gameObject);
            var holder = new GameObject("NightLights").transform;
            holder.SetParent(parent, false);

            var lights = new List<Light>();
            var shadowable = new List<bool>();
            var pools = new Dictionary<Vector2Int, (List<Vector3> v, List<Color> c, List<Vector2> uv, List<int> t)>();
            var count = new Dictionary<string, int>();
            int poolCount = 0;
            const int poolMask = ~((1 << 8) | (1 << 9) | (1 << 10) | (1 << 11) | (1 << 13));   // без игрока, тачки, груза, NPC, триггеров
            Physics.SyncTransforms();

            foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Exclude))
            {
                if (!PrefabUtility.IsAnyPrefabInstanceRoot(t.gameObject)) continue;
                string n = t.name;
                int si = System.Array.FindIndex(LampSpecs, s => n.Contains(s.Name));
                if (si < 0) continue;
                var s = LampSpecs[si];
                // двурогий столб: свой прожектор под каждым плафоном (точечный у столба давал ореол на столбе, а не на земле)
                for (int horn = 0; horn < (s.Name == "Lamp_Classic2" ? 2 : 1); horn++)
                {
                var flip = horn == 0 ? Vector3.one : new Vector3(-1f, 1f, 1f);
                var pos = t.TransformPoint(Vector3.Scale(s.Pos, flip));
                var col = Mathf.CorrelatedColorTemperatureToRGB(s.Kelvin);
                var l = MakeLight(holder, $"{s.Name}_{lights.Count}", pos, s.Type, col, s.Intensity, s.Range);
                var dir = t.TransformDirection(Vector3.Scale(s.Dir, flip)).normalized;
                if (s.Type == LightType.Spot)
                {
                    l.transform.rotation = Quaternion.LookRotation(dir, Mathf.Abs(dir.y) > 0.99f ? t.forward : Vector3.up);
                    l.spotAngle = s.Angle;
                    l.innerSpotAngle = s.Inner;
                }
                lights.Add(l);
                shadowable.Add(s.Shadows && s.Type == LightType.Spot);
                count[s.Name] = count.TryGetValue(s.Name, out var c0) ? c0 + 1 : 1;

                // пятно света: куда светит лампа (вниз или вдоль луча прожектора)
                if (s.Pool <= 0f) continue;                                      // лампа над вывеской до земли не достаёт
                var rayDir = s.Type == LightType.Spot ? dir : Vector3.down;
                if (!FindPoolSurface(pos, rayDir, s.Range, poolMask, out var hit)) continue;
                float h = pos.y - hit.y + 0.3f;
                float rad = s.Type == LightType.Spot ? h * Mathf.Tan(Mathf.Min(s.Angle, 140f) * 0.5f * Mathf.Deg2Rad) * 0.8f : h * 1.2f;
                rad = Mathf.Clamp(rad, 1.2f, s.Range * 0.6f);
                var key = new Vector2Int(Mathf.FloorToInt(hit.x / 60f), Mathf.FloorToInt(hit.z / 60f));
                if (!pools.TryGetValue(key, out var pm)) pools[key] = pm = (new List<Vector3>(), new List<Color>(), new List<Vector2>(), new List<int>());
                int b = pm.v.Count;
                var cc = col * s.Pool;
                cc.a = 1f;
                var p0 = hit + Vector3.up * 0.03f;
                pm.v.Add(p0 + new Vector3(-rad, 0, -rad)); pm.v.Add(p0 + new Vector3(rad, 0, -rad));
                pm.v.Add(p0 + new Vector3(rad, 0, rad)); pm.v.Add(p0 + new Vector3(-rad, 0, rad));
                pm.uv.Add(new Vector2(-1, -1)); pm.uv.Add(new Vector2(1, -1)); pm.uv.Add(new Vector2(1, 1)); pm.uv.Add(new Vector2(-1, 1));
                for (int k = 0; k < 4; k++) pm.c.Add(cc);
                pm.t.AddRange(new[] { b, b + 2, b + 1, b, b + 3, b + 2 });
                poolCount++;
                }
            }

            // меши пятен по клеткам 60 м (сохраняются в сцене, как остальные сгенерированные меши)
            var poolMat = PoolMaterial();
            var poolRoot = new GameObject("LightPools").transform;
            poolRoot.SetParent(holder, false);
            foreach (var kv in pools)
            {
                var mesh = new Mesh { name = $"LightPools_{kv.Key.x}_{kv.Key.y}", indexFormat = IndexFormat.UInt32 };
                mesh.SetVertices(kv.Value.v);
                mesh.SetColors(kv.Value.c);
                mesh.SetUVs(0, kv.Value.uv);
                mesh.SetTriangles(kv.Value.t, 0);
                mesh.RecalculateBounds();
                var go = new GameObject(mesh.name, typeof(MeshFilter), typeof(MeshRenderer));
                go.transform.SetParent(poolRoot, false);
                go.GetComponent<MeshFilter>().sharedMesh = mesh;
                var mr = go.GetComponent<MeshRenderer>();
                mr.sharedMaterial = poolMat;
                mr.shadowCastingMode = ShadowCastingMode.Off;
                mr.receiveShadows = false;
                mr.lightProbeUsage = LightProbeUsage.Off;
                mr.reflectionProbeUsage = ReflectionProbeUsage.Off;
            }

            var night = parent.GetComponent<NightLights>() ?? parent.gameObject.AddComponent<NightLights>();
            night.lights = lights.ToArray();
            night.shadowable = shadowable.ToArray();
            // светящиеся плафоны всех цветов: днём приглушены, ночью полные
            var glows = new List<Material>();
            foreach (var key in new[] { "BulbGlow", "BulbAmber", "LedGlow", "LedBlue", "LedRose" })
            {
                var m = AssetDatabase.LoadAssetAtPath<Material>(Posht.EditorTools.Art.PaletteMaterials.PathFor(key));
                if (m) glows.Add(m); else Debug.LogWarning($"[Night] нет материала палитры {key} — Build Palette Materials");
            }
            night.glowMats = glows.ToArray();
            // окна: эмиссия включена в материале (иначе вариант шейдера вырежется из сборки), цвет — от NightLights
            var mats = new List<Material>();
            var cols = new List<Color>();
            void Window(string key, Color glow)
            {
                var m = AssetDatabase.LoadAssetAtPath<Material>(Posht.EditorTools.Art.PaletteMaterials.PathFor(key));
                if (!m) { Debug.LogWarning($"[Night] нет материала палитры {key} — Build Palette Materials"); return; }
                m.EnableKeyword("_EMISSION");
                m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
                m.SetColor("_EmissionColor", Color.black);
                EditorUtility.SetDirty(m);
                mats.Add(m); cols.Add(glow);
            }
            // окна домов: разные по вечерам — тёплое яркое, тусклое, белое «дневное», синеватый отсвет телевизора
            Window("WindowLit", new Color(1f, 0.64f, 0.3f) * 1.35f);
            Window("WindowLitDim", new Color(1f, 0.58f, 0.26f) * 0.6f);
            Window("WindowLitWhite", new Color(1f, 0.92f, 0.78f) * 1.2f);
            Window("WindowLitTV", new Color(0.5f, 0.68f, 1f) * 1.1f);
            Window("WindowFar", new Color(1f, 0.74f, 0.44f) * 0.42f);
            night.nightMats = mats.ToArray();
            night.nightColors = cols.ToArray();
            atm.night = night;
            EditorUtility.SetDirty(night);
            var parts = new List<string>();
            foreach (var kv in count) parts.Add($"{kv.Key} {kv.Value}");
            Debug.Log($"[Night] источников {lights.Count} ({string.Join(", ", parts)}), пятен света {poolCount} в {pools.Count} мешах, материалов окон {mats.Count}");
            return lights.Count;
        }

        /// <summary>Поверхность под лампой: первое попадание в «пол» (нормаль вверх) ниже самой лампы.</summary>
        static bool FindPoolSurface(Vector3 from, Vector3 dir, float range, int mask, out Vector3 point)
        {
            point = default;
            var hits = Physics.RaycastAll(from, dir, range * 1.2f, mask, QueryTriggerInteraction.Ignore);
            System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
            foreach (var h in hits)
            {
                if (h.normal.y < 0.6f || h.point.y > from.y - 0.4f) continue;
                point = h.point;
                return true;
            }
            return false;
        }

        static Material PoolMaterial()
        {
            const string path = "Assets/_Project/Art/Materials/M_LightPool.mat";
            var sh = Shader.Find("Posht/LightPool");
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!m)
            {
                m = new Material(sh) { name = "M_LightPool" };
                AssetDatabase.CreateAsset(m, path);
            }
            else if (m.shader != sh) m.shader = sh;
            EditorUtility.SetDirty(m);
            return m;
        }

        static Light MakeLight(Transform holder, string name, Vector3 pos, LightType type, Color c, float intensity, float range)
        {
            var go = new GameObject(name);
            go.transform.SetParent(holder, false);
            go.transform.position = pos;
            var l = go.AddComponent<Light>();
            l.type = type;
            l.color = c;
            l.intensity = intensity;
            l.range = range;
            l.shadows = LightShadows.None;
            l.shadowStrength = 0.8f;
            l.renderMode = LightRenderMode.Auto;
            l.lightmapBakeType = LightmapBakeType.Realtime;
            l.enabled = false;
            return l;
        }
    }
}
