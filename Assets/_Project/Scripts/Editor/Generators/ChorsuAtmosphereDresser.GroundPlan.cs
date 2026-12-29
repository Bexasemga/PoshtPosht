using UnityEditor;
using Posht.Gameplay.World;
using UnityEngine;

namespace Posht.EditorTools.Generators
{
    /// <summary>Карта и материал земли по плану (ChorsuGroundPlan → Posht/GroundPlan): слои, орнамент «звезда и крест», солома.</summary>
    public static partial class ChorsuAtmosphereDresser
    {
        const float SdRange = 1.2f;      // метров на весь размах канала

        static Material GroundPlanMat(Texture2D macro)
        {
            var plan = Tex("T_Ground_Plan", 2048, (u, v) =>
            {
                float x = (u - 0.5f) * ChorsuGroundPlan.Size, z = (v - 0.5f) * ChorsuGroundPlan.Size;
                float E(float sd) => Mathf.Clamp01(0.5f + sd / SdRange);
                return new Color(E(ChorsuGroundPlan.Paving(x, z)), E(ChorsuGroundPlan.Girih(x, z)), E(ChorsuGroundPlan.Lawn(x, z)), ChorsuGroundPlan.Wear(x, z));
            }, linear: true, alpha: true, clamp: true);
            var imp = (TextureImporter)AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(plan));
            imp.textureCompression = TextureImporterCompression.CompressedHQ;
            imp.maxTextureSize = 2048;
            imp.alphaIsTransparency = false;
            imp.SaveAndReimport();
            plan = AssetDatabase.LoadAssetAtPath<Texture2D>(AssetDatabase.GetAssetPath(plan));

            var shader = AssetDatabase.LoadAssetAtPath<Shader>($"{ShaderFolder}/GroundPlan.shader");
            var path = $"{MatFolder}/M_Ground_Plan.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!m) { m = new Material(shader); AssetDatabase.CreateAsset(m, path); }
            m.shader = shader;
            Texture2D T(string n) => AssetDatabase.LoadAssetAtPath<Texture2D>($"{TexFolder}/{n}.png");
            m.SetTexture("_Plan", plan);
            m.SetFloat("_PlanSize", ChorsuGroundPlan.Size);
            m.SetTexture("_BaseMap", T("T_Ground_Earth"));
            m.SetTexture("_EarthH", T("T_Ground_Earth_H"));
            m.SetTexture("_PaveMap", T("T_Ground_Paving"));
            m.SetTexture("_PaveH", T("T_Ground_Paving_H"));
            m.SetTexture("_GirihMap", Tex("T_Ground_Girih", 1024, GirihColor, linear: false, alpha: true));
            m.SetTexture("_GirihH", HeightTex("T_Ground_Girih_H", 1024, GirihHeight));
            m.SetTexture("_LawnMap", Tex("T_Lawn", 256, LawnSoil, linear: false));
            m.SetTexture("_LitterMap", Tex("T_Ground_Litter", 1024, Litter, linear: false, alpha: true));
            m.SetTexture("_Macro", macro);
            m.SetFloat("_Smoothness", 0.18f);
            m.enableInstancing = true;
            EditorUtility.SetDirty(m);
            return m;
        }

        // ------------------------------------------------------------ «звезда и крест»: клетка 1.2 м, 4×4 клетки на 4.8 м
        const int GirihCells = 4;

        /// <summary>Расстояние до границы звезды (&lt; 0 — внутри) в долях клетки и координаты внутри клетки.</summary>
        static float StarSd(float u, float v, out float fx, out float fy, out int cx, out int cy)
        {
            float x = u * GirihCells, y = v * GirihCells;
            cx = Mathf.FloorToInt(x); cy = Mathf.FloorToInt(y);
            fx = x - cx - 0.5f; fy = y - cy - 0.5f;
            float ax = Mathf.Abs(fx), ay = Mathf.Abs(fy);
            return Mathf.Min(Mathf.Max(ax, ay), (ax + ay) * 0.70711f) - 0.35355f;   // два квадрата: вершины соседних звёзд касаются
        }

        static float GirihHeight(float u, float v)
        {
            float d = StarSd(u, v, out float fx, out float fy, out _, out _);
            float joint = Mathf.Clamp01(Mathf.Abs(d) / 0.018f);
            float inner = Mathf.Clamp01(Mathf.Abs(d + 0.13f) / 0.012f);
            float quarter = d > 0 ? 1f : Mathf.Min(inner, 1f);
            // крест разрезан по осям на 4 камня
            if (d > 0) quarter = Mathf.Clamp01(Mathf.Min(0.5f - Mathf.Abs(fx), 0.5f - Mathf.Abs(fy)) / 0.012f);
            return Mathf.Clamp01(0.15f + 0.75f * Mathf.Min(joint, quarter) + (Fbm(u, v, 48, 3, 611) - 0.5f) * 0.14f);
        }

        static Color GirihColor(float u, float v)
        {
            float d = StarSd(u, v, out float fx, out float fy, out int cx, out int cy);
            float id = Hash(cx % GirihCells, cy % GirihCells, 617);
            float grain = Fbm(u, v, 64, 3, 619);
            Color c; float glaze = 0f;
            if (d < -0.13f)                                                    // середина звезды: бирюзовая или кобальтовая глазурь
            {
                bool cobalt = ((cx + cy) & 1) == 0;
                c = cobalt ? new Color(0.17f, 0.29f, 0.5f) : new Color(0.2f, 0.5f, 0.52f);
                float rr = Mathf.Sqrt(fx * fx + fy * fy);
                float petal = 0.12f + 0.035f * Mathf.Cos(8f * Mathf.Atan2(fy, fx));
                c = Color.Lerp(c, new Color(0.83f, 0.78f, 0.67f), Mathf.Clamp01((0.014f - Mathf.Abs(rr - petal)) / 0.006f));
                c *= Mathf.Lerp(0.88f, 1.1f, id);
                glaze = 1f;
            }
            else if (d < 0f) c = new Color(0.76f, 0.68f, 0.55f) * Mathf.Lerp(0.93f, 1.06f, id);     // светлая кайма звезды
            else c = new Color(0.6f, 0.42f, 0.31f) * Mathf.Lerp(0.9f, 1.08f, Hash((cx * 2 + (fx > 0 ? 1 : 0)) % 8, (cy * 2 + (fy > 0 ? 1 : 0)) % 8, 623));   // терракотовый крест
            float h = GirihHeight(u, v);
            c = Color.Lerp(new Color(0.42f, 0.36f, 0.29f), c, Mathf.Clamp01((h - 0.2f) * 3f));
            float worn = Mathf.Clamp01((Fbm(u, v, 10, 4, 631) - 0.52f) * 5f);  // стёртая глазурь
            c = Color.Lerp(c, new Color(0.66f, 0.58f, 0.47f), worn * 0.4f);
            c *= Mathf.Lerp(0.9f, 1.07f, grain);
            c.a = glaze * (1f - worn * 0.8f);
            return c;
        }

        // ------------------------------------------------------------ солома, шелуха, листики: штрихи по клеткам, 3 м
        static Color Litter(float u, float v)
        {
            const int N = 34;
            var res = new Color(0.72f, 0.6f, 0.36f, 0f);
            int bx = Mathf.FloorToInt(u * N), by = Mathf.FloorToInt(v * N);
            for (int oy = -1; oy <= 1; oy++)
            for (int ox = -1; ox <= 1; ox++)
            {
                int cx = ((bx + ox) % N + N) % N, cy = ((by + oy) % N + N) % N;
                float k = Hash(cx, cy, 701);
                if (k < 0.45f) continue;
                float px = bx + ox + Hash(cx, cy, 703), py = by + oy + Hash(cx, cy, 709);
                float a = Hash(cx, cy, 719) * Mathf.PI * 2f, ca = Mathf.Cos(a), sa = Mathf.Sin(a);
                float dx = u * N - px, dy = v * N - py;
                float lx = dx * ca + dy * sa, ly = -dx * sa + dy * ca;
                bool straw = k < 0.88f;
                float L = straw ? Mathf.Lerp(0.35f, 0.75f, Hash(cx, cy, 727)) : 0.2f, W = straw ? 0.035f : 0.1f;
                ly += straw ? (Hash(cx, cy, 733) - 0.5f) * 0.5f * lx * lx : 0f;
                float al = Mathf.Clamp01((L - Mathf.Abs(lx)) / 0.06f) * Mathf.Clamp01((W * (straw ? 1f : Mathf.Sqrt(Mathf.Max(0f, 1f - lx * lx / (L * L)))) - Mathf.Abs(ly)) / 0.02f);
                if (al <= res.a) continue;
                var c = straw ? Color.Lerp(new Color(0.8f, 0.68f, 0.4f), new Color(0.6f, 0.47f, 0.27f), Hash(cx, cy, 739))
                      : Hash(cx, cy, 743) < 0.5f ? new Color(0.45f, 0.5f, 0.2f) : new Color(0.58f, 0.36f, 0.2f);
                res = c; res.a = al;
            }
            return res;
        }
    }
}
