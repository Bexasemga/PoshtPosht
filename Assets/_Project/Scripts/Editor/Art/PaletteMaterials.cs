using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace Posht.EditorTools.Art
{
    /// <summary>
    /// Общие материалы палитры: Blender-материал "PAL_&lt;ключ&gt;" = Unity-материал "M_PAL_&lt;ключ&gt;" (URP Lit, GPU Instancing).
    /// Источник цветов — palette.json, его пишет BlenderScripts/export_assets.py. Повторный запуск обновляет материалы,
    /// не меняя GUID (ссылки в моделях и префабах сохраняются).
    /// </summary>
    public static class PaletteMaterials
    {
        public const string Folder = "Assets/_Project/Art/Materials/Palette";
        public const string JsonPath = Folder + "/palette.json";
        public const string Prefix = "M_PAL_";

        [Serializable] class Entry { public string key; public string hex; public float roughness; public float metallic; public float emission; }
        [Serializable] class Atlas { public string key; public int cell; public int cols; public int width; public int height; }
        [Serializable] class Root { public Atlas atlas; public Entry[] colors; }

        public const string AtlasKey = "Atlas";
        public static string AlbedoPath => $"{Folder}/T_PAL_Atlas_Albedo.png";
        public static string MaskPath => $"{Folder}/T_PAL_Atlas_MetalSmooth.png";

        public static string PathFor(string key) => $"{Folder}/{Prefix}{key}.mat";

        /// <summary>То же для -executeMethod (там нельзя параметры).</summary>
        public static void BuildBatch() => BuildAndFixModels();

        /// <summary>
        /// Строит палитру и переимпортирует только те модели, у которых остались пустые/чужие материалы
        /// (их импортировали раньше, чем появился новый цвет палитры). Возвращает число переимпортированных.
        /// </summary>
        public static int BuildAndFixModels(string modelsRoot = "Assets/_Project/Art/Models")
        {
            Build();
            int n = 0;
            foreach (var guid in AssetDatabase.FindAssets("t:Model", new[] { modelsRoot }))
            {
                string p = AssetDatabase.GUIDToAssetPath(guid);
                var go = AssetDatabase.LoadAssetAtPath<GameObject>(p);
                if (go == null) continue;
                bool stale = false;
                foreach (var r in go.GetComponentsInChildren<Renderer>(true))
                foreach (var m in r.sharedMaterials)
                    if (m == null || !AssetDatabase.GetAssetPath(m).StartsWith(Folder)) stale = true;
                if (!stale) continue;
                AssetDatabase.ImportAsset(p, ImportAssetOptions.ForceUpdate);
                n++;
            }
            if (n > 0) Debug.Log($"[Palette] переимпортировано моделей с новыми цветами: {n}");
            return n;
        }

        [MenuItem("Tools/Posht/Art/Build Palette Materials")]
        public static int Build()
        {
            if (!File.Exists(JsonPath))
            {
                Debug.LogError($"[Palette] Нет {JsonPath} — сначала запустите BlenderScripts/export_assets.py");
                return 0;
            }
            var root = JsonUtility.FromJson<Root>(File.ReadAllText(JsonPath));
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            int n = 0;
            foreach (var e in root.colors)
            {
                string path = PathFor(e.key);
                var m = AssetDatabase.LoadAssetAtPath<Material>(path);
                bool created = m == null;
                var sh = e.key.StartsWith("Window") ? Shader.Find("Posht/Window") : IsSkin(e.key) ? Shader.Find("Posht/Skin") : e.key is "CarPaint" or "CarGlass" ? Shader.Find("Posht/" + e.key) : shader;   // окна домов: комната за стеклом
                if (created) m = new Material(sh);
                else if (m.shader != sh) m.shader = sh;

                ColorUtility.TryParseHtmlString(e.hex, out var c);
                m.SetColor("_BaseColor", c);
                Surface(e, out float smooth, out float metal);
                m.SetFloat("_Smoothness", smooth);
                m.SetFloat("_Metallic", metal);
                if (IsSkin(e.key)) m.SetFloat("_Parallax", Wetness(e.key));
                m.enableInstancing = true;
                if (e.key == "GlassClear") Glass(m, c);
                if (e.key == "CarGlass") m.SetColor("_BaseColor", new Color(c.r, c.g, c.b, 0.2f));
                if (e.key == "CarPaint") { m.SetFloat("_Smoothness", 0.5f); m.SetFloat("_Parallax", 0.6f); m.SetFloat("_BumpScale", 1f); }
                if (e.key.StartsWith("Window")) { m.SetFloat("_Smoothness", 0.94f); m.SetColor("_EmissionColor", Color.black); }
                else if (e.key is "GlassClear" or "CarPaint" or "CarGlass") m.SetColor("_EmissionColor", Color.black);
                else if (e.emission > 0)
                {
                    m.EnableKeyword("_EMISSION");
                    m.SetColor("_EmissionColor", c * e.emission * 0.5f);
                    m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.BakedEmissive;
                }
                else
                {
                    m.DisableKeyword("_EMISSION");
                    m.SetColor("_EmissionColor", Color.black);
                    m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.EmissiveIsBlack;
                }
                if (created) AssetDatabase.CreateAsset(m, path);
                else EditorUtility.SetDirty(m);
                n++;
            }
            if (root.atlas != null && root.atlas.cell > 0) { BuildAtlas(root, shader); n++; }
            n += TexturedMaterials.Build(); // этап 6: M_TEX_<группа> (текстурные массивы)
            AssetDatabase.SaveAssets();
            Debug.Log($"[Palette] Материалов палитры: {n}");
            return n;
        }

        /// <summary>
        /// Атлас палитры: клетка cell×cell px на цвет (порядок = palette.json). Blender кладёт UV граней в центр клетки,
        /// поэтому многоцветный меш рисуется одним материалом M_PAL_Atlas (1 draw call вместо N).
        /// Albedo (sRGB) + MetallicGloss (linear: R = metallic, A = smoothness). Без сжатия и мипов — цвета не смешиваются.
        /// </summary>
        /// <summary>
        /// Стилизованный PBR (графика по ТЗ): по умолчанию матово, как было ((1 − roughness) × 0.8).
        /// Свои значения только у того, что должно читаться материалом: металл и медь блестят, чугун — тускло,
        /// стекло и фары — гладкие, пластик машин — полуматовый. Остальное не глянцевое, иначе «всё как мокрое».
        /// </summary>
        static void Surface(Entry e, out float smooth, out float metal)
        {
            smooth = Mathf.Clamp01(1f - e.roughness) * 0.8f;
            metal = e.metallic;
            switch (e.key)
            {
                case "Skin": case "SkinLight": case "SkinDark": case "SkinShadow": smooth = 0.36f; break;
                case "Lip": case "LipRose": smooth = 0.52f; break;
                case "EyeWhite": case "IrisBrown": smooth = 0.86f; break;
                case "Metal": smooth = 0.58f; metal = 0.85f; break;
                case "Silver": smooth = 0.7f; metal = 0.95f; break;
                case "Gold": smooth = 0.66f; metal = 0.9f; break;
                case "Copper": smooth = 0.6f; metal = 0.85f; break;
                case "CastIron": smooth = 0.32f; metal = 0.6f; break;
                case "GlassDark": case "WindowLit": case "WindowFar": smooth = 0.9f; metal = 0.1f; break;
                case "LensClear": smooth = 0.92f; metal = 0.1f; break;
                case "LensRed": case "LensAmber": smooth = 0.85f; break;
                case "PianoBlack": smooth = 0.82f; break;
                case "CarPlastic": smooth = 0.3f; break;
                case "Glint": smooth = 0.9f; break;
                case "AryqWater": smooth = 0.9f; break;
            }
        }

        /// <summary>Кожа, губы и глаза — свой шейдер Posht/Skin (подповерхностный свет, румянец из цвета вершин).</summary>
        static bool IsSkin(string key) => key is "Skin" or "SkinLight" or "SkinDark" or "SkinShadow" or "Lip" or "LipRose" or "EyeWhite" or "IrisBrown";

        static float Wetness(string key) => key switch { "EyeWhite" => 0.8f, "IrisBrown" => 1f, "Lip" or "LipRose" => 0.25f, _ => 0f };

        public static string PeoplePath => $"{Folder}/{Prefix}{AtlasKey}_People.mat";
        static string SkinMaskPath => $"{Folder}/T_PAL_Atlas_Skin.png";

        /// <summary>
        /// Атлас для людей: те же цвета, но кожа, губы и глаза считаются шейдером Posht/Skin (маска по клеткам палитры).
        /// Тело остаётся одним материалом. Моделям Characters/SK_* его назначает ArtImportPostprocessor.
        /// </summary>
        static void BuildPeopleMaterial(Material atlas, Color32[] skin, Atlas a)
        {
            WriteTexture(SkinMaskPath, skin, a, false);
            var m = AssetDatabase.LoadAssetAtPath<Material>(PeoplePath);
            bool created = !m; var sh = Shader.Find("Posht/Skin");
            if (created) m = new Material(sh); else if (m.shader != sh) m.shader = sh;
            m.SetColor("_BaseColor", Color.white);
            m.SetTexture("_BaseMap", atlas.GetTexture("_BaseMap"));
            m.SetTexture("_MetallicGlossMap", atlas.GetTexture("_MetallicGlossMap"));
            m.SetTexture("_SkinMask", AssetDatabase.LoadAssetAtPath<Texture2D>(SkinMaskPath));
            m.SetFloat("_Parallax", 0f); m.EnableKeyword("_PEOPLE_ATLAS"); m.enableInstancing = true;
            if (created) AssetDatabase.CreateAsset(m, PeoplePath); else EditorUtility.SetDirty(m);
        }

        /// <summary>Перечитать модели людей, у которых ещё старый материал тела. Отметка — userData в .meta, поэтому делается один раз.</summary>
        [MenuItem("Tools/Posht/Art/Ensure People Skin")]
        public static void EnsurePeople()
        {
            if (!AssetDatabase.LoadAssetAtPath<Material>(PeoplePath)) Build();
            const string mark = "people-atlas-1"; int n = 0;
            AssetDatabase.StartAssetEditing();
            try
            {
                foreach (var g in AssetDatabase.FindAssets("SK_ t:Model", new[] { "Assets/_Project/Art/Models/Characters" }))
                {
                    var mi = AssetImporter.GetAtPath(AssetDatabase.GUIDToAssetPath(g)) as ModelImporter;
                    if (!mi || mi.userData == mark) continue;
                    mi.userData = mark; mi.SaveAndReimport(); n++;
                }
            }
            finally { AssetDatabase.StopAssetEditing(); }
            Debug.Log($"[Palette] людей с шейдером кожи перечитано: {n}");
        }

        /// <summary>Прозрачное стекло (остановка, витрины): премультиплицированная альфа — блик и отражение остаются яркими.</summary>
        static void Glass(Material m, Color c)
        {
            m.SetColor("_BaseColor", new Color(c.r, c.g, c.b, 0.16f));
            m.SetFloat("_Surface", 1f);
            m.SetFloat("_Blend", 1f);
            m.SetFloat("_ZWrite", 0f);
            m.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.One);
            m.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_SrcBlendAlpha", (float)UnityEngine.Rendering.BlendMode.One);
            m.SetFloat("_DstBlendAlpha", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_Smoothness", 0.95f);
            m.SetFloat("_Metallic", 0f);
            m.SetOverrideTag("RenderType", "Transparent");
            m.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.EnableKeyword("_ALPHAPREMULTIPLY_ON");
            m.SetShaderPassEnabled("ShadowCaster", false);
            m.SetShaderPassEnabled("DepthOnly", false);
            m.SetShaderPassEnabled("DepthNormals", false);
        }

        static void BuildAtlas(Root root, Shader shader)
        {
            var a = root.atlas;
            var albedo = new Color32[a.width * a.height];
            var mask = new Color32[a.width * a.height];
            var skin = new Color32[a.width * a.height];
            for (int i = 0; i < root.colors.Length; i++)
            {
                var e = root.colors[i];
                ColorUtility.TryParseHtmlString(e.hex, out var c);
                Surface(e, out float smooth, out float metal);
                var mc = new Color(metal, SurfaceType(e.key) / 8f, IsCloth(e.key) ? 1f : 0f, smooth);
                int cx = (i % a.cols) * a.cell, cy = a.height - (i / a.cols + 1) * a.cell;
                for (int y = cy; y < cy + a.cell; y++)
                for (int x = cx; x < cx + a.cell; x++)
                {
                    albedo[y * a.width + x] = c;
                    mask[y * a.width + x] = mc;
                    skin[y * a.width + x] = IsSkin(e.key) ? new Color(1f, Wetness(e.key), 0f, 1f) : new Color(0f, 0f, 0f, 1f);
                }
            }
            WriteTexture(AlbedoPath, albedo, a, true);
            WriteTexture(MaskPath, mask, a, false);

            string path = PathFor(AtlasKey);
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            bool created = m == null;
            if (created) m = new Material(shader);
            else if (m.shader != shader) m.shader = shader;
            m.SetColor("_BaseColor", Color.white);
            m.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(AlbedoPath));
            m.SetTexture("_MetallicGlossMap", AssetDatabase.LoadAssetAtPath<Texture2D>(MaskPath));
            m.EnableKeyword("_METALLICSPECGLOSSMAP");
            m.SetFloat("_Metallic", 1f);
            m.SetFloat("_Smoothness", 1f);         // URP: smoothness = альфа маски × _Smoothness
            m.SetFloat("_SmoothnessTextureChannel", 0f); // 0 = альфа metallic-карты
            m.DisableKeyword("_SMOOTHNESS_TEXTURE_ALBEDO_CHANNEL_A");
            m.DisableKeyword("_EMISSION");
            m.SetColor("_EmissionColor", Color.black);
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.EmissiveIsBlack;
            m.enableInstancing = true;
            if (created) AssetDatabase.CreateAsset(m, path);
            else EditorUtility.SetDirty(m);
            BuildPeopleMaterial(m, skin, a);
            BuildSurfaceMaterial(SurfacePath, m, 0f);
            BuildSurfaceMaterial(SurfaceCityPath, m, 1f);
            BuildSurfaceMaterial(SurfaceMarketPath, m, 2f);
        }

        /// <summary>Ткань навесов и тентов: колышется от ветра в Posht/Surface (канал B маски атласа).</summary>
        public static bool IsCloth(string key) => key.StartsWith("Cloth") || key.StartsWith("Adras");

        /// <summary>Тип поверхности для шейдера Posht/Surface (канал G маски атласа; URP Lit его не читает).
        /// 1 штукатурка, 2 кирпич, 3 майолика, 4 глазурованная черепица, 5 бетонная панель, 0 — без узора.</summary>
        public static int SurfaceType(string key) => key switch
        {
            "Sand" or "Cream" or "Stone" or "ChalkYellow" => 1,
            "Terracotta" or "Clay" or "ClayDark" => 2,
            "MarketBlue" or "Cobalt" or "RishtanTurq" => 3,
            "Turquoise" => 4,
            "Concrete" or "ConcreteDark" => 5,
            _ => 0,
        };

        /// <summary>Архитектура с рельефом: купол/ворота (без афиш) и дома (с афишами). Ставит ChorsuSurfaceDresser.</summary>
        public static string SurfacePath => $"{Folder}/{Prefix}{AtlasKey}_Surface.mat";
        public static string SurfaceCityPath => $"{Folder}/{Prefix}{AtlasKey}_SurfaceCity.mat";
        public static string SurfaceMarketPath => $"{Folder}/{Prefix}{AtlasKey}_SurfaceMarket.mat";

        static void BuildSurfaceMaterial(string path, Material atlas, float mode) // mode: 0 памятники, 1 дома (+афиши), 2 ряды (только ветер)
        {
            var shader = Shader.Find("Posht/Surface");
            if (!shader) { Debug.LogError("[Palette] нет шейдера Posht/Surface"); return; }
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            bool created = m == null;
            if (created) m = new Material(shader);
            else if (m.shader != shader) m.shader = shader;
            m.SetColor("_BaseColor", Color.white);
            m.SetTexture("_BaseMap", atlas.GetTexture("_BaseMap"));
            m.SetTexture("_MetallicGlossMap", atlas.GetTexture("_MetallicGlossMap"));
            m.EnableKeyword("_METALLICSPECGLOSSMAP");
            m.SetFloat("_Metallic", 1f);
            m.SetFloat("_Smoothness", 1f);
            m.SetFloat("_BumpScale", 1f);
            m.SetFloat("_Parallax", mode);
            m.enableInstancing = true;
            if (created) AssetDatabase.CreateAsset(m, path);
            else EditorUtility.SetDirty(m);
        }

        static void WriteTexture(string path, Color32[] px, Atlas a, bool srgb)
        {
            var t = new Texture2D(a.width, a.height, TextureFormat.RGBA32, false, !srgb);
            t.SetPixels32(px);
            t.Apply();
            File.WriteAllBytes(path, t.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(t);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            var ti = (TextureImporter)AssetImporter.GetAtPath(path);
            ti.textureType = TextureImporterType.Default;
            ti.sRGBTexture = srgb;
            ti.alphaSource = TextureImporterAlphaSource.FromInput;
            ti.alphaIsTransparency = false;
            ti.mipmapEnabled = false;
            ti.filterMode = FilterMode.Point;
            ti.wrapMode = TextureWrapMode.Clamp;
            ti.npotScale = TextureImporterNPOTScale.None;
            ti.textureCompression = TextureImporterCompression.Uncompressed;
            foreach (var platform in new[] { "Android", "iPhone", "Standalone" })
                ti.SetPlatformTextureSettings(new TextureImporterPlatformSettings
                {
                    name = platform, overridden = true, format = TextureImporterFormat.RGBA32,
                    maxTextureSize = 256, textureCompression = TextureImporterCompression.Uncompressed
                });
            ti.SaveAndReimport();
        }
    }
}