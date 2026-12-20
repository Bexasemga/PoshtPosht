using System.Collections.Generic;
using Posht.Core;
using UnityEditor;
using UnityEngine;

namespace Posht.EditorTools.Generators
{
    /// <summary>
    /// Восточные фонари зала и подвала (22.12) — только там, где свет нужен по-настоящему:
    /// 1) под козырьком центрального павильона — люстры из фонарей между колоннами, подвесные «фанусы» и «луковки» по кругу (освещают платформу и колонну);
    /// 2) под плитой галереи — цепочка подвесных фонарей разных размеров и форм вдоль внешнего прохода (там темнее всего: сверху плита);
    /// 3) бортики четырёх спусков в подвал — низкие фонарики вдоль ступеней (чтобы не упасть);
    /// 4) входные порталы зала — парные напольные столбы-светильники по сторонам прохода;
    /// 5) кладовые подвала — бра по обе стороны каждой арки.
    /// Свет: тёплые точечные лампы без теней (днём гасит HallLighting, ночью включает; в подвале горят всегда). Стекло фонарей — материалы
    /// BulbAmber/BulbGlow: NightLights усиливает их свечение в сумерках. Места проверяются на столкновение с геометрией — занятые пропускаются.
    /// Модели — generate_props.py (Lantern_*), без коллайдеров (мелкий декор: груз о них не должен разливаться).
    /// </summary>
    public static class ChorsuHallLanterns
    {
        const string Props = "Assets/_Project/Art/Models/Environment/Props";
        static readonly Color Warm = new(1f, 0.72f, 0.42f);

        static int _placed, _skipped;
        static Transform _root;
        static readonly List<Light> Night = new();
        static readonly List<float> NightBase = new();

        public static Light[] Basement;

        public static Light[] Build(Transform parent, out float[] baseIntensity)
        {
            _placed = _skipped = 0;
            Night.Clear(); NightBase.Clear();
            _root = new GameObject("Hall_Lanterns").transform;
            _root.SetParent(parent, false);
            Physics.SyncTransforms();

            // 1. павильон в центре (козырёк — плита с низом y 4.4, колонны 8 шт. на радиусе 6.6, углы 22.5 + 45·i)
            for (int i = 0; i < 8; i++)
            {
                float aPillar = 22.5f + 45f * i, aMid = 45f * i;
                Hang("Lantern_Chandelier", Pol(aMid, 6.5f, 4.4f), 0, 1.0f, light: true, range: 10f, intensity: 2.2f);
                Hang(i % 2 == 0 ? "Lantern_Fanus" : "Lantern_Onion", Pol(aPillar, 5.7f, 4.4f), aPillar, 1.0f, light: false);
                Hang(i % 2 == 0 ? "Lantern_Onion" : "Lantern_Fanus", Pol(aPillar, 7.5f, 4.4f), aPillar + 90f, 0.9f, light: false);
            }

            // 2. под плитой галереи (верх 4.5 м; низ ~4.2): каждые 9°, формы и размеры чередуются; свет у каждого третьего
            string[] kinds = { "Lantern_Fanus", "Lantern_Onion", "Lantern_Fanus" };
            float[] sizes = { 1.15f, 0.95f, 0.8f };
            for (int i = 0; i < 40; i++)
            {
                float a = i * 9f + 4.5f;
                Hang(kinds[i % 3], Pol(a, 32.4f, 4.2f), a, sizes[(i / 2) % 3], light: i % 3 == 0, range: 9f, intensity: 1.8f);
            }

            // 3. бортики спусков: низкие фонарики вдоль ступеней
            float zA = ChorsuGreyboxBuilder.StairZ0, zB = ChorsuGreyboxBuilder.StairZ1, sx0 = ChorsuGreyboxBuilder.StairHalfWidth + 0.12f;
            foreach (float sgn in new[] { 1f, -1f })
                foreach (float sx in new[] { -1f, 1f })
                    for (int i = 0; i < 3; i++)
                    {
                        float z = sgn * Mathf.Lerp(zA + 0.9f, zB - 0.9f, i / 2f);
                        Stand("Lantern_Kerb", new Vector3(sx * sx0, 1.075f, z), 0f, 1.0f, light: i == 1, range: 6f, intensity: 1.2f, probe: false);
                    }

            // 4. порталы зала (оси 0/90/180/270): парные столбы у прохода
            foreach (float a in new[] { 0f, 90f, 180f, 270f })
                foreach (float u in new[] { -2.6f, 2.6f })
                {
                    var p = PolSide(a, 33.2f, u);
                    Stand("Lantern_Pole", p, a + 180f, 1.0f, light: true, range: 9f, intensity: 2.0f, probe: true);
                }

            // 5. кладовые подвала: бра по обе стороны арки (пол −3.4, стена кольца r 18.5), горят всегда
            var always = new List<Light>();
            foreach (float a in new[] { 36f, 72f, 108f, 252f, 288f, 324f })
                foreach (float u in new[] { -2.05f, 2.05f })
                {
                    var p = PolSide(a, 18.42f, u); p.y = -1.75f;
                    var go = Spawn("Lantern_Sconce", p, a + 180f, 1.0f);
                    if (!go) continue;
                    if (u > 0)
                    {
                        var l = MakeLight(go.transform, new Vector3(0, -0.2f, 0.35f), 6f, 1.4f);
                        always.Add(l);                    // включает HallLighting, когда камера в подвале
                    }
                }
            Debug.Log($"[Lanterns] размещено {_placed}, пропущено из-за занятого места {_skipped}, ламп для ночи {Night.Count}, постоянных в подвале {always.Count}");
            Basement = always.ToArray();
            baseIntensity = NightBase.ToArray();
            return Night.ToArray();
        }

        static Vector3 Pol(float deg, float r, float y)
        {
            float t = deg * Mathf.Deg2Rad;
            return new Vector3(r * Mathf.Sin(t), y, r * Mathf.Cos(t));
        }

        /// <summary>Точка на радиусе r со смещением u вдоль касательной.</summary>
        static Vector3 PolSide(float deg, float r, float u)
        {
            float t = deg * Mathf.Deg2Rad;
            return new Vector3(r * Mathf.Sin(t) + u * Mathf.Cos(t), 0f, r * Mathf.Cos(t) - u * Mathf.Sin(t));
        }

        static GameObject Spawn(string model, Vector3 pos, float yaw, float scale)
        {
            var pf = AssetDatabase.LoadAssetAtPath<GameObject>($"{Props}/SM_{model}.fbx");
            if (!pf) { Debug.LogWarning($"[Lanterns] нет модели {model}"); return null; }
            var go = (GameObject)PrefabUtility.InstantiatePrefab(pf, _root);
            go.name = model;
            go.transform.SetPositionAndRotation(pos, Quaternion.Euler(0, yaw, 0));
            go.transform.localScale = Vector3.one * scale;
            _placed++;
            return go;
        }

        static Light MakeLight(Transform at, Vector3 local, float range, float intensity)
        {
            var go = new GameObject("Light");
            go.transform.SetParent(at, false);
            go.transform.localPosition = local;
            var l = go.AddComponent<Light>();
            l.type = LightType.Point; l.range = range; l.intensity = intensity; l.shadows = LightShadows.None; l.color = Warm;
            l.enabled = false;
            return l;
        }

        /// <summary>Подвесной: пивот в точке крепления; тело ~0.7–1.3 м вниз — проверяем, что оно ни во что не упирается.</summary>
        static void Hang(string model, Vector3 attach, float yaw, float scale, bool light, float range = 8f, float intensity = 1.6f)
        {
            float body = model == "Lantern_Chandelier" ? 0.9f : 0.9f * scale;
            if (Physics.CheckSphere(attach + Vector3.down * (body * 0.5f), 0.3f * scale + (model == "Lantern_Chandelier" ? 0.5f : 0f), 1 << ProjectLayers.Environment, QueryTriggerInteraction.Ignore))
            { _skipped++; return; }
            var go = Spawn(model, attach, yaw, scale);
            if (go && light) Register(MakeLight(go.transform, new Vector3(0, -0.55f * scale, 0), range, intensity), intensity);
        }

        /// <summary>Напольный/бортиковый: пивот на опоре; для столбов проверяем свободное место капсулой.</summary>
        static void Stand(string model, Vector3 pos, float yaw, float scale, bool light, float range, float intensity, bool probe)
        {
            if (probe && Physics.CheckCapsule(pos + Vector3.up * 0.3f, pos + Vector3.up * 2.8f, 0.35f, ~(1 << ProjectLayers.NPC), QueryTriggerInteraction.Ignore))
            { _skipped++; return; }
            var go = Spawn(model, pos, yaw, scale);
            if (go && light) Register(MakeLight(go.transform, new Vector3(0, (model == "Lantern_Pole" ? 2.75f : 0.7f) * scale, 0), range, intensity), intensity);
        }

        static void Register(Light l, float baseIntensity) { Night.Add(l); NightBase.Add(baseIntensity); }
    }
}
