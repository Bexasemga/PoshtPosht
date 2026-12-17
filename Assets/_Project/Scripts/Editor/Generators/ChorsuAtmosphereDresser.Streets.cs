using System.Collections.Generic;
using System.Linq;
using Posht.Graphics;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Posht.EditorTools.Generators
{
    /// <summary>
    /// Окружение v3 (2026-12-13): улицы по краю базара, где ездят машины (<c>StreetTraffic</c> находит полосы z≈135 и x≈135),
    /// получают асфальт с разметкой, «зебры», люки, решётки ливнёвки, бордюр и тротуар из плитки.
    /// Всё — плоские накладки без коллайдеров (полосы машин, NavMesh и физика не меняются). Асфальт и тротуар мокнут в дождь.
    /// </summary>
    public static partial class ChorsuAtmosphereDresser
    {
        const float RoadW = 7f;            // ширина проезжей части, м
        const float RoadDash = 6f;         // период штриховой осевой (штрих 3 м + разрыв 3 м)
        const float RoadNorthZ = 135f, RoadEastX = 135f, RoadEnd = 131.5f, MapMin = -150f;
        const float SidewalkW = 2.1f;

        static int DressStreets(GameObject root, Transform parent, Atmosphere atm)
        {
            var old = parent.Find("Streets");
            if (old) Object.DestroyImmediate(old.gameObject);
            var holder = new GameObject("Streets").transform;
            holder.SetParent(parent, false);

            var macro = AssetDatabase.LoadAssetAtPath<Texture2D>($"{TexFolder}/T_Ground_Macro.png");
            var road = GroundMat("M_Road_Asphalt", Tex("T_Road_Asphalt", 1024, Asphalt, linear: false),
                NormalTex("T_Road_Asphalt_N", 512, AsphaltHeight, 0.9f), macro, 0.2f,
                HeightTex("T_Road_Asphalt_H", 1024, RoadHeight), 0.025f);
            road.SetTextureScale("_DetailAlbedoMap", new Vector2(RoadW / 40f, RoadDash / 40f));
            var walk = GroundMat("M_Sidewalk", AssetDatabase.LoadAssetAtPath<Texture2D>($"{TexFolder}/T_Ground_Paving.png"),
                AssetDatabase.LoadAssetAtPath<Texture2D>($"{TexFolder}/T_Ground_Paving_N.png"), macro, 0.24f,
                AssetDatabase.LoadAssetAtPath<Texture2D>($"{TexFolder}/T_Ground_Paving_H.png"), PavingDepth);
            walk.SetTextureScale("_DetailAlbedoMap", Vector2.one * (PavingTileM / 45f));
            var zebra = DecalMat("M_Road_Zebra", Tex("T_Road_Zebra", 512, Zebra, linear: false, alpha: true, clamp: true), 0.3f);
            var manhole = DecalMat("M_Road_Manhole", Tex("T_Road_Manhole", 128, Manhole, linear: false, alpha: true, clamp: true), 0.45f);
            manhole.SetFloat("_Metallic", 0.5f);
            var grate = DecalMat("M_Road_Grate", Tex("T_Road_Grate", 128, Grate, linear: false, alpha: true, clamp: true), 0.35f);
            var curbMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Project/Art/Materials/Palette/M_PAL_Concrete.mat");

            var wet = new List<Renderer>();
            int n = 0;
            MeshRenderer Quad(string name, Vector3 center, Vector2 size, float yaw, Rect uv, Material m, float lift)
            {
                var mesh = SaveMesh(QuadMesh(size, uv), $"Assets/_Project/Art/Generated/M_Street_{name}.asset");
                var go = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
                go.transform.SetParent(holder, false);
                go.transform.SetPositionAndRotation(center + Vector3.up * lift, Quaternion.Euler(0, yaw, 0));
                go.GetComponent<MeshFilter>().sharedMesh = mesh;
                var r = go.GetComponent<MeshRenderer>();
                r.sharedMaterial = m;
                r.shadowCastingMode = ShadowCastingMode.Off;
                n++;
                return r;
            }

            float len = RoadEnd - MapMin;           // 281.5 м — у обеих улиц одинаково
            float mid = (RoadEnd + MapMin) * 0.5f;
            // проезжая часть: u — поперёк (0..1 = 7 м), v — вдоль в периодах штриха
            wet.Add(Quad("Road_North", new Vector3(mid, 0, RoadNorthZ), new Vector2(len, RoadW), 90f, new Rect(0, 0, 1, len / RoadDash), road, 0.006f));
            wet.Add(Quad("Road_East", new Vector3(RoadEastX, 0, mid), new Vector2(len, RoadW), 0f, new Rect(0, 0, 1, len / RoadDash), road, 0.006f));
            // перекрёсток: только асфальт (полоса текстуры между краевой и осевой линией)
            wet.Add(Quad("Road_Corner", new Vector3(RoadEastX, 0, RoadNorthZ), new Vector2(RoadW, RoadW), 0f, new Rect(0.18f, 0, 0.2f, 0.2f), road, 0.006f));

            // тротуар вдоль внутренней стороны и бордюр
            float wz = RoadNorthZ - RoadW / 2 - SidewalkW / 2, wx = RoadEastX - RoadW / 2 - SidewalkW / 2;
            wet.Add(Quad("Sidewalk_North", new Vector3((MapMin + RoadEnd - SidewalkW) * 0.5f, 0, wz), new Vector2(RoadEnd - SidewalkW - MapMin, SidewalkW), 90f,
                new Rect(0, 0, SidewalkW / PavingTileM, (RoadEnd - SidewalkW - MapMin) / PavingTileM), walk, 0.004f));
            wet.Add(Quad("Sidewalk_East", new Vector3(wx, 0, (MapMin + RoadEnd) * 0.5f), new Vector2(RoadEnd - MapMin, SidewalkW), 0f,
                new Rect(0, 0, SidewalkW / PavingTileM, (RoadEnd - MapMin) / PavingTileM), walk, 0.004f));
            void Curb(string name, Vector3 c, Vector3 size)
            {
                var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
                Object.DestroyImmediate(go.GetComponent<Collider>()); // только вид: высота 7 см, ногам и колёсам не мешает
                go.name = name;
                go.transform.SetParent(holder, false);
                go.transform.position = c + Vector3.up * size.y * 0.5f;
                go.transform.localScale = size;
                if (curbMat) go.GetComponent<MeshRenderer>().sharedMaterial = curbMat;
                n++;
            }
            Curb("Curb_North", new Vector3(mid, 0, RoadNorthZ - RoadW / 2 - 0.1f), new Vector3(len, 0.07f, 0.2f));
            Curb("Curb_East", new Vector3(RoadEastX - RoadW / 2 - 0.1f, 0, mid), new Vector3(0.2f, 0.07f, len));

            // «зебры» у метро и у рядов
            foreach (float x in new[] { 25f, -30f })
                Quad($"Zebra_N{x:0}", new Vector3(x, 0, RoadNorthZ), new Vector2(3.2f, RoadW), 90f, new Rect(0, 0, 1, 1), zebra, 0.012f);
            foreach (float z in new[] { 0f, -60f })
                Quad($"Zebra_E{z:0}", new Vector3(RoadEastX, 0, z), new Vector2(3.2f, RoadW), 0f, new Rect(0, 0, 1, 1), zebra, 0.012f);
            // люки на полосе движения, решётки ливнёвки у бордюра
            foreach (float x in new[] { -122f, -84f, -48f, 8f, 58f, 102f })
                Quad($"Manhole_N{x:0}", new Vector3(x, 0, RoadNorthZ + 1.7f), new Vector2(0.72f, 0.72f), x * 7f, new Rect(0, 0, 1, 1), manhole, 0.012f);
            foreach (float z in new[] { -118f, -86f, -28f, 34f, 92f })
                Quad($"Manhole_E{z:0}", new Vector3(RoadEastX - 1.7f, 0, z), new Vector2(0.72f, 0.72f), z * 7f, new Rect(0, 0, 1, 1), manhole, 0.012f);
            for (float x = -140f; x < RoadEnd - 4f; x += 24f)
                if (Mathf.Abs(x - 25f) > 4 && Mathf.Abs(x + 30f) > 4)
                    Quad($"Grate_N{x:0}", new Vector3(x, 0, RoadNorthZ - RoadW / 2 + 0.32f), new Vector2(0.9f, 0.42f), 90f, new Rect(0, 0, 1, 1), grate, 0.012f);
            for (float z = -140f; z < RoadEnd - 4f; z += 24f)
                if (Mathf.Abs(z) > 4 && Mathf.Abs(z + 60f) > 4)
                    Quad($"Grate_E{z:0}", new Vector3(RoadEastX - RoadW / 2 + 0.32f, 0, z), new Vector2(0.9f, 0.42f), 0f, new Rect(0, 0, 1, 1), grate, 0.012f);

            atm.wetGround = (atm.wetGround ?? new Renderer[0]).Concat(wet).ToArray();

            // проверка: что из коллайдеров стоит на проезжей части (в лог — для настройки раскладки)
            Physics.SyncTransforms();
            var hits = Physics.OverlapBox(new Vector3(mid, 0.6f, RoadNorthZ), new Vector3(len / 2, 0.5f, RoadW / 2 - 0.3f), Quaternion.identity, ~0, QueryTriggerInteraction.Ignore)
                .Concat(Physics.OverlapBox(new Vector3(RoadEastX, 0.6f, mid), new Vector3(RoadW / 2 - 0.3f, 0.5f, len / 2), Quaternion.identity, ~0, QueryTriggerInteraction.Ignore))
                .Select(c => c.name).Distinct().Take(25).ToList();
            Debug.Log($"[Streets] на проезжей части коллайдеров: {hits.Count} {string.Join(", ", hits)}");
            return n;
        }

        static Material DecalMat(string name, Texture2D tex, float smooth)
        {
            var path = $"{MatFolder}/{name}.mat";
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!m) { m = new Material(shader); AssetDatabase.CreateAsset(m, path); }
            m.shader = shader;
            m.SetTexture("_BaseMap", tex);
            m.SetColor("_BaseColor", Color.white);
            m.SetFloat("_AlphaClip", 1f);
            m.SetFloat("_Cutoff", 0.5f);
            m.EnableKeyword("_ALPHATEST_ON");
            m.SetFloat("_Smoothness", smooth);
            m.SetFloat("_Metallic", 0f);
            m.renderQueue = (int)RenderQueue.AlphaTest;
            m.enableInstancing = true;
            EditorUtility.SetDirty(m);
            return m;
        }

        static Mesh QuadMesh(Vector2 size, Rect uv)
        {
            float hx = size.x / 2, hz = size.y / 2;
            // u — поперёк (вдоль локального X размера size.y), v — вдоль (size.x): для дорог yaw=90 кладёт длину по X мира
            var m = new Mesh { name = "StreetQuad" };
            m.vertices = new[] { new Vector3(-hz, 0, -hx), new Vector3(hz, 0, -hx), new Vector3(-hz, 0, hx), new Vector3(hz, 0, hx) };
            m.uv = new[] { new Vector2(uv.xMin, uv.yMin), new Vector2(uv.xMax, uv.yMin), new Vector2(uv.xMin, uv.yMax), new Vector2(uv.xMax, uv.yMax) };
            m.triangles = new[] { 0, 2, 1, 1, 2, 3 };
            m.normals = Enumerable.Repeat(Vector3.up, 4).ToArray();
            m.tangents = Enumerable.Repeat(new Vector4(1, 0, 0, -1), 4).ToArray();
            m.RecalculateBounds();
            return m;
        }

        // ---- текстуры улиц (u — поперёк дороги 0..1 = 7 м, v — вдоль, период 6 м)
        static float AsphaltHeight(float u, float v)
        {
            float grit = Fbm(u, v, 96, 2, 211);
            float patch = Fbm(u, v, 4, 3, 223);
            return grit * 0.5f + patch * 0.2f - Crack(u * 0.5f + 0.13f, v) * 0.2f;
        }

        // высота асфальта для глубины: щебень, накатанные колеи ниже, трещины на всю глубину, разметка — слой краски
        static float RoadHeight(float u, float v)
        {
            float grit = Fbm(u, v, 96, 2, 211), fine = Fbm(u, v, 192, 1, 233);
            float rut = Mathf.Exp(-Mathf.Pow((u - 0.27f) / 0.07f, 2)) + Mathf.Exp(-Mathf.Pow((u - 0.73f) / 0.07f, 2));
            float h = 0.78f + (grit - 0.5f) * 0.18f + (fine - 0.5f) * 0.08f - rut * 0.22f;
            h -= Crack(u * 0.5f + 0.13f, v) * 0.6f;
            float x = u * RoadW;
            float edge = Line(x, 0.35f, 0.12f) + Line(x, RoadW - 0.35f, 0.12f);
            float dash = (v * RoadDash % RoadDash) < 3f ? 1f : 0f;
            float paint = Mathf.Clamp01(edge + Line(x, RoadW / 2, 0.12f) * dash);
            float wear = Mathf.Clamp01((Fbm(u, v, 24, 3, 241) - 0.32f) * 3f);
            return h + paint * wear * 0.06f;
        }

        static Color Asphalt(float u, float v)
        {
            // мелкий щебень, пятна заплаток, светлее в колеях; разметка — тёплая белая краска с потёртостями
            var baseC = new Color(0.25f, 0.255f, 0.27f);
            float grit = Fbm(u, v, 96, 2, 211), fine = Fbm(u, v, 192, 1, 233);
            float patch = Fbm(u, v, 4, 3, 223);
            var c = baseC * Mathf.Lerp(0.88f, 1.1f, grit) * Mathf.Lerp(0.96f, 1.04f, fine);
            c = Color.Lerp(c, new Color(0.2f, 0.205f, 0.22f), Mathf.Clamp01((patch - 0.58f) * 6f) * 0.7f);   // заплатки
            float rut = Mathf.Exp(-Mathf.Pow((u - 0.27f) / 0.06f, 2)) + Mathf.Exp(-Mathf.Pow((u - 0.73f) / 0.06f, 2));
            c *= 1f + rut * 0.06f;                                                                              // накатанные колеи
            c = Color.Lerp(c, baseC * 0.7f, Crack(u * 0.5f + 0.13f, v) * 0.6f);
            float w = RoadW;
            float x = u * w;                                                                                   // метры поперёк
            float edge = Line(x, 0.35f, 0.12f) + Line(x, w - 0.35f, 0.12f);
            float dash = (v * RoadDash % RoadDash) < 3f ? 1f : 0f;
            float center = Line(x, w / 2, 0.12f) * dash;
            float paint = Mathf.Clamp01(edge + center);
            float wear = Mathf.Clamp01((Fbm(u, v, 24, 3, 241) - 0.32f) * 3f);
            c = Color.Lerp(c, new Color(0.88f, 0.87f, 0.82f), paint * wear);
            c.a = 1;
            return c;
        }

        static float Line(float x, float at, float width) => Mathf.Clamp01(1f - (Mathf.Abs(x - at) - width / 2) * 60f);

        static Color Zebra(float u, float v)
        {
            float x = u * RoadW;
            bool stripe = x > 0.6f && x < RoadW - 0.6f && ((x - 0.6f) % 1f) < 0.5f;
            // потёртость — редкие мелкие проплешины, полоса читается целиком
            float wear = Fbm(u, v, 40, 2, 251);
            float a = stripe && v > 0.03f && v < 0.97f && wear > 0.22f ? 1f : 0f;
            return new Color(0.9f, 0.89f, 0.85f, a);
        }

        static Color Manhole(float u, float v)
        {
            float dx = u - 0.5f, dy = v - 0.5f, r = Mathf.Sqrt(dx * dx + dy * dy) * 2f;
            if (r > 1f) return new Color(0, 0, 0, 0);
            var iron = new Color(0.2f, 0.19f, 0.18f);
            float ring = r > 0.86f ? 0.75f : 1f;
            float grid = (Mathf.Repeat(u * 9f, 1f) < 0.16f || Mathf.Repeat(v * 9f, 1f) < 0.16f) && r < 0.7f ? 1.35f : 1f;
            float rust = Fbm(u, v, 8, 2, 261);
            var c = iron * ring * grid;
            c = Color.Lerp(c, new Color(0.34f, 0.22f, 0.14f), Mathf.Clamp01((rust - 0.6f) * 4f) * 0.6f);
            c.a = 1;
            return c;
        }

        static Color Grate(float u, float v)
        {
            if (u < 0.04f || u > 0.96f || v < 0.06f || v > 0.94f) return new Color(0.26f, 0.25f, 0.24f, 1);
            bool bar = Mathf.Repeat(u * 10f, 1f) < 0.45f;
            return bar ? new Color(0.24f, 0.23f, 0.22f, 1) : new Color(0.03f, 0.03f, 0.03f, 1);
        }
    }
}
