using System.IO;
using UnityEditor;
using UnityEngine;

namespace Posht.EditorTools.Art
{
    /// <summary>
    /// Этап 6 (текстуры): материалы текстурных групп. Blender (posht_tex.py) пишет PNG-строки слоёв
    /// Art/Textures/Tex/T_TEX_&lt;группа&gt;_{A,N,M}.png и даёт граням материал "TEX_&lt;группа&gt;";
    /// при импорте FBX он подменяется на общий M_TEX_&lt;группа&gt; (шейдер Posht/Textured, 1 draw call на группу).
    /// Материалы лежат в папке палитры — так BuildAndFixModels не считает их «чужими».
    /// </summary>
    public static class TexturedMaterials
    {
        public const string TexRoot = "Assets/_Project/Art/Textures/Tex/";
        public static readonly string[] Groups = { "Wood", "Cloth", "Goods", "Arch", "Cloth2" };

        /// <summary>Тонированные варианты: те же массивы, другой цвет (posht_tex.VARIANTS — менять вместе).</summary>
        static readonly (string name, string group, Color tint)[] Variants =
        {
            ("ArchOchre", "Arch", new Color(0.92f, 0.80f, 0.62f)),
            ("ArchRose", "Arch", new Color(0.90f, 0.72f, 0.64f)),
        };

        public static string PathFor(string group) => $"{PaletteMaterials.Folder}/M_TEX_{group}.mat";
        static string ArrayPath(string group, string suffix) => $"{TexRoot}T_TEX_{group}_{suffix}.png";

        [MenuItem("Tools/Posht/Art/Build Textured Materials")]
        public static int Build()
        {
            var shader = Shader.Find("Posht/Textured");
            if (!shader) { Debug.LogError("[Tex] нет шейдера Posht/Textured"); return 0; }
            int n = 0; var fresh = new System.Collections.Generic.List<string>();
            foreach (var g in Groups)
            {
                if (!File.Exists(ArrayPath(g, "A"))) continue; // группа ещё не нарисована
                var a = AssetDatabase.LoadAssetAtPath<Texture2DArray>(ArrayPath(g, "A"));
                var nm = AssetDatabase.LoadAssetAtPath<Texture2DArray>(ArrayPath(g, "N"));
                var mk = AssetDatabase.LoadAssetAtPath<Texture2DArray>(ArrayPath(g, "M"));
                if (!a || !nm || !mk)
                {
                    Debug.LogError($"[Tex] {g}: PNG не импортированы как Texture2DArray (TexArrayPostprocessor)");
                    continue;
                }
                string path = PathFor(g);
                var m = AssetDatabase.LoadAssetAtPath<Material>(path);
                bool created = m == null;
                if (created) m = new Material(shader);
                else if (m.shader != shader) m.shader = shader;
                m.SetTexture("_AlbedoArr", a);
                m.SetTexture("_NormalArr", nm);
                m.SetTexture("_MaskArr", mk);
                m.SetColor("_BaseColor", Color.white);
                m.SetTextureScale("_BaseMap", Vector2.one);
                m.SetTextureOffset("_BaseMap", Vector2.zero);
                m.SetFloat("_BumpScale", g.StartsWith("Cloth") ? 0.8f : 1f);
                m.SetFloat("_Smoothness", 1f);
                m.SetFloat("_Parallax", g.StartsWith("Cloth") ? 0.7f : 0f);   // навесы просвечивают
                m.SetFloat("_OcclusionStrength", 1f);
                m.enableInstancing = true;
                if (created) { AssetDatabase.CreateAsset(m, path); fresh.Add(g); }
                else EditorUtility.SetDirty(m);
                n++;
            }
            foreach (var g in fresh) Reimport(g);
            foreach (var (name, group, tint) in Variants)
            {
                var src = AssetDatabase.LoadAssetAtPath<Material>(PathFor(group));
                if (!src) continue;
                var m = AssetDatabase.LoadAssetAtPath<Material>(PathFor(name));
                bool created = m == null;
                if (created) m = new Material(src);
                else { m.shader = src.shader; m.CopyPropertiesFromMaterial(src); }
                m.name = "M_TEX_" + name;
                m.enableInstancing = true;
                m.SetColor("_BaseColor", tint);
                if (created) AssetDatabase.CreateAsset(m, PathFor(name));
                else EditorUtility.SetDirty(m);
                n++;
            }
            n += BuildFoliage() + BuildFarCity();
            if (n > 0) Debug.Log($"[Tex] текстурных материалов: {n}");
            return n;
        }

        /// <summary>Материал новой группы появился позже моделей: они импортированы без него — импортируем их ещё раз.</summary>
        static void Reimport(string group)
        {
            var name = System.Text.Encoding.ASCII.GetBytes("TEX_" + group); int n = 0;
            foreach (var path in Directory.GetFiles("Assets/_Project/Art/Models", "*.fbx", SearchOption.AllDirectories))
                if (System.MemoryExtensions.IndexOf<byte>(File.ReadAllBytes(path), name) >= 0) { AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate); n++; }
            Debug.Log($"[Tex] новая группа {group}: заново импортировано моделей {n}");
        }

        public const string FoliageTexture = "Assets/_Project/Art/Textures/Foliage/T_Foliage.png", FoliageBare = "Assets/_Project/Art/Textures/Foliage/T_FoliageBare.png";

        public const string FarCityTexture = "Assets/_Project/Art/Textures/Atmos/T_FarCity.png";

        /// <summary>Дальние дома: M_TEX_FarCity (Posht/FarCity) с одним атласом фасадов (generate_farcity.py).</summary>
        static int BuildFarCity()
        {
            var shader = Shader.Find("Posht/FarCity");
            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(FarCityTexture);
            if (!shader || !tex) { Debug.LogWarning("[Tex] дальние дома: нет шейдера Posht/FarCity или T_FarCity.png"); return 0; }
            var m = AssetDatabase.LoadAssetAtPath<Material>(PathFor("FarCity"));
            bool created = m == null;
            if (created) m = new Material(shader);
            else if (m.shader != shader) m.shader = shader;
            m.SetTexture("_BaseMap", tex);
            if (created) AssetDatabase.CreateAsset(m, PathFor("FarCity"));
            else EditorUtility.SetDirty(m);
            return 1;
        }

        /// <summary>Листва v4: M_TEX_Foliage (Posht/Foliage) с одной текстурой листьев (posht_foliage.py).</summary>
        static int BuildFoliage()
        {
            var shader = Shader.Find("Posht/Foliage");
            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(FoliageTexture);
            if (!shader || !tex) { Debug.LogWarning("[Tex] листва: нет шейдера Posht/Foliage или T_Foliage.png"); return 0; }
            string path = PathFor("Foliage");
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            bool created = m == null;
            if (created) m = new Material(shader);
            else if (m.shader != shader) m.shader = shader;
            m.SetTexture("_BaseMap", tex);
            m.SetTexture("_BareMap", AssetDatabase.LoadAssetAtPath<Texture2D>(FoliageBare));
            m.enableInstancing = true;
            m.doubleSidedGI = true;
            if (created) AssetDatabase.CreateAsset(m, path);
            else EditorUtility.SetDirty(m);
            return 1;
        }
    }

    /// <summary>
    /// PNG-строки слоёв (Art/Textures/Tex/T_TEX_*_{A,N,M}.png) -> Texture2DArray: слои квадратные, в одну строку,
    /// столбцов = ширина / высота. Цвет — sRGB, нормали и маска — линейные. Нормали — обычная текстура
    /// (раскодирует шейдер: xyz*2-1), чтобы не зависеть от поддержки normal map у массивов.
    /// </summary>
    public class TexArrayPostprocessor : AssetPostprocessor
    {
        void OnPreprocessTexture()
        {
            if (assetPath is TexturedMaterials.FoliageTexture or TexturedMaterials.FoliageBare)
            {
                var fi = (TextureImporter)assetImporter;
                fi.textureType = TextureImporterType.Default;
                fi.sRGBTexture = true;
                fi.alphaSource = TextureImporterAlphaSource.FromInput;
                fi.alphaIsTransparency = false;      // цвет под прозрачным уже «лиственный»
                fi.mipmapEnabled = true;
                fi.mipMapsPreserveCoverage = true;   // вдали крона не редеет
                fi.alphaTestReferenceValue = 0.42f;
                fi.wrapMode = TextureWrapMode.Clamp;
                fi.filterMode = FilterMode.Trilinear;
                fi.anisoLevel = 4;
                fi.maxTextureSize = 2048;
                fi.textureCompression = TextureImporterCompression.CompressedHQ;
                return;
            }
            if (assetPath == TexturedMaterials.FarCityTexture)
            {
                var ci = (TextureImporter)assetImporter;
                ci.textureType = TextureImporterType.Default; ci.sRGBTexture = true;
                ci.alphaSource = TextureImporterAlphaSource.FromInput; ci.alphaIsTransparency = false;   // альфа — маска окон, а не прозрачность
                ci.mipmapEnabled = true; ci.wrapMode = TextureWrapMode.Clamp; ci.filterMode = FilterMode.Trilinear; ci.anisoLevel = 4;
                ci.maxTextureSize = 2048; ci.textureCompression = TextureImporterCompression.Compressed;
                return;
            }
            if (!assetPath.StartsWith(TexturedMaterials.TexRoot) || !assetPath.EndsWith(".png")) return;
            var ti = (TextureImporter)assetImporter;
            if (!PngSize(assetPath, out int w, out int h) || h <= 0) return;
            var s = new TextureImporterSettings();
            ti.ReadTextureSettings(s);
            s.textureType = TextureImporterType.Default;
            s.textureShape = TextureImporterShape.Texture2DArray;
            s.flipbookColumns = Mathf.Max(1, w / h);
            s.flipbookRows = 1;
            s.sRGBTexture = assetPath.EndsWith("_A.png");
            s.alphaSource = TextureImporterAlphaSource.None;
            s.mipmapEnabled = true;
            s.wrapMode = TextureWrapMode.Repeat;
            s.filterMode = FilterMode.Trilinear;
            s.aniso = 4;
            ti.SetTextureSettings(s);
            ti.maxTextureSize = 16384;
            ti.textureCompression = TextureImporterCompression.Compressed;
        }

        /// <summary>Ширина и высота из заголовка PNG (IHDR) — размер нужен до импорта.</summary>
        static bool PngSize(string path, out int w, out int h)
        {
            w = h = 0;
            try
            {
                using var f = File.OpenRead(path);
                var b = new byte[24];
                if (f.Read(b, 0, 24) < 24) return false;
                w = (b[16] << 24) | (b[17] << 16) | (b[18] << 8) | b[19];
                h = (b[20] << 24) | (b[21] << 16) | (b[22] << 8) | b[23];
                return true;
            }
            catch (IOException) { return false; }
        }
    }
}
