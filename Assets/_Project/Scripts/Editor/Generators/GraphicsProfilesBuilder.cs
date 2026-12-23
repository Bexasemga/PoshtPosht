using System.Linq;
using Posht.Graphics;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace Posht.EditorTools.Generators
{
    /// <summary>
    /// Этап 10 (бриф, раздел 13): графические профили LOW / MEDIUM / HIGH.
    /// Создаёт URP_Low/Medium/High (копии Mobile/PC-ассетов со своими рендерерами: SSAO выкл / облегчённый / полный),
    /// профили GP_Low/Medium/High и конфиг Resources/PoshtGraphicsConfig. Перезапуск обновляет те же ассеты (GUID сохраняются).
    /// Значения потом можно править в инспекторе профилей — генератор при следующем запуске вернёт их к этим умолчаниям.
    /// </summary>
    public static class GraphicsProfilesBuilder
    {
        public const string Folder = "Assets/_Project/Settings/Graphics";
        public const string ConfigPath = "Assets/_Project/Resources/PoshtGraphicsConfig.asset";

        struct Spec
        {
            public GraphicsTier tier;
            public string srcAsset, srcRenderer;
            public float shadowDistance; public int cascades, shadowRes; public bool softShadows;
            public int msaa; public float renderScale; public bool hdr; public int renderingMode;
            public int ssao; // 0 — выкл, 1 — облегчённый, 2 — полный
            public float lodBias, far, fogEnd; public bool bloom, vignette; public int fps;
            public int npcPool, npcMax; public float npcRadius, npcNear, npcFarHz, npcAnim;
        }

        static readonly Spec[] Specs =
        {
            new() { tier = GraphicsTier.Low, srcAsset = "Assets/Settings/Mobile_RPAsset.asset", srcRenderer = "Assets/Settings/Mobile_Renderer.asset",
                shadowDistance = 30, cascades = 1, shadowRes = 1024, softShadows = false, msaa = 1, renderScale = 0.8f, hdr = false, ssao = 0, renderingMode = 0,
                lodBias = 0.5f, far = 300, fogEnd = 280, bloom = false, vignette = false, fps = 0,
                npcPool = 12, npcMax = 10, npcRadius = 35, npcNear = 15, npcFarHz = 2, npcAnim = 25 },
            new() { tier = GraphicsTier.Medium, srcAsset = "Assets/Settings/Mobile_RPAsset.asset", srcRenderer = "Assets/Settings/Mobile_Renderer.asset",
                shadowDistance = 50, cascades = 2, shadowRes = 1024, softShadows = true, msaa = 2, renderScale = 0.9f, hdr = true, ssao = 0, renderingMode = 0, // SSAO выкл: дорогой на телефоне (Фаза 1)
                lodBias = 0.8f, far = 450, fogEnd = 420, bloom = true, vignette = true, fps = 0,
                npcPool = 26, npcMax = 24, npcRadius = 45, npcNear = 25, npcFarHz = 4, npcAnim = 40 },
            new() { tier = GraphicsTier.High, srcAsset = "Assets/Settings/PC_RPAsset.asset", srcRenderer = "Assets/Settings/PC_Renderer.asset",
                // ночь Ф9: 4 каскада → 2 и 80 → 60 м — проход теней был больше половины draw calls HIGH (2270)
                // графика по ТЗ: 60 → 70 м, каскады те же (2), карта 2048
                shadowDistance = 70, cascades = 2, shadowRes = 2048, softShadows = true, msaa = 4, renderScale = 1f, hdr = true, ssao = 2, renderingMode = 2,
                lodBias = 1.5f, far = 800, fogEnd = 560, bloom = true, vignette = true, fps = 0,
                npcPool = 42, npcMax = 40, npcRadius = 55, npcNear = 30, npcFarHz = 6, npcAnim = 999 },
            // ULTRA — только ПК (на Android/iOS уровень исключён): 4 каскада 4096 до 110 м, объёмный свет, дальние LOD
            new() { tier = GraphicsTier.Ultra, srcAsset = "Assets/Settings/PC_RPAsset.asset", srcRenderer = "Assets/Settings/PC_Renderer.asset",
                shadowDistance = 110, cascades = 4, shadowRes = 4096, softShadows = true, msaa = 4, renderScale = 1f, hdr = true, ssao = 2, renderingMode = 2,
                lodBias = 2.2f, far = 1000, fogEnd = 640, bloom = true, vignette = true, fps = 0,
                npcPool = 62, npcMax = 60, npcRadius = 65, npcNear = 34, npcFarHz = 8, npcAnim = 999 },
        };

        [MenuItem("Tools/Posht/Build Graphics Profiles")]
        public static GraphicsConfig Build()
        {
            GreyboxPalette.EnsureFolder(Folder);
            GreyboxPalette.EnsureFolder("Assets/_Project/Resources");
            var pcRenderer = AssetDatabase.LoadAssetAtPath<UniversalRendererData>("Assets/Settings/PC_Renderer.asset");

            var profiles = new GraphicsProfile[Specs.Length];
            foreach (var s in Specs)
            {
                string name = s.tier.ToString();
                var renderer = CopyOnce<UniversalRendererData>(s.srcRenderer, $"{Folder}/Renderer_{name}.asset");
                var asset = CopyOnce<UniversalRenderPipelineAsset>(s.srcAsset, $"{Folder}/URP_{name}.asset");

                var so = new SerializedObject(asset);
                var list = so.FindProperty("m_RendererDataList");
                list.arraySize = 1;
                list.GetArrayElementAtIndex(0).objectReferenceValue = renderer;
                so.FindProperty("m_DefaultRendererIndex").intValue = 0;
                so.FindProperty("m_ShadowDistance").floatValue = s.shadowDistance;
                so.FindProperty("m_ShadowCascadeCount").intValue = s.cascades;
                so.FindProperty("m_MainLightShadowmapResolution").intValue = s.shadowRes;
                if (s.cascades == 4)
                {
                    so.FindProperty("m_Cascade4Split").vector3Value = new Vector3(0.07f, 0.2f, 0.47f);
                }
                if (s.softShadows) so.FindProperty("m_SoftShadowQuality").intValue = s.tier >= GraphicsTier.High ? 3 : 1;
                so.FindProperty("m_SoftShadowsSupported").boolValue = s.softShadows;
                so.FindProperty("m_MSAA").intValue = s.msaa;
                so.FindProperty("m_RenderScale").floatValue = s.renderScale;
                so.FindProperty("m_SupportsHDR").boolValue = s.hdr;
                // GPU Resident Drawer пробовали (этап 10): на этой сцене draw calls не изменились — выключен
                so.FindProperty("m_GPUResidentDrawerMode").intValue = 0;
                so.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(asset);

                var rso = new SerializedObject(renderer);
                rso.FindProperty("m_RenderingMode").intValue = s.renderingMode; // LOW/MEDIUM — Forward (дешевле на слабых телефонах), HIGH — Forward+ как у PC
                rso.ApplyModifiedPropertiesWithoutUndo();

                if (s.ssao == 0)
                {
                    foreach (var f in renderer.rendererFeatures.Where(f => f is ScreenSpaceAmbientOcclusion)) f.SetActive(false);
                    EditorUtility.SetDirty(renderer);
                }
                else if (s.ssao == 1) ChorsuLightingSetup.Ssao(renderer, pcRenderer, 0.6f, 0.3f, downsample: true, depthNormals: false, samples: 2);
                else ChorsuLightingSetup.Ssao(renderer, pcRenderer, 0.7f, 0.3f, downsample: false, depthNormals: true, samples: 1);

                var path = $"{Folder}/GP_{name}.asset";
                var p = AssetDatabase.LoadAssetAtPath<GraphicsProfile>(path);
                if (!p) { p = ScriptableObject.CreateInstance<GraphicsProfile>(); AssetDatabase.CreateAsset(p, path); }
                p.tier = s.tier;
                p.pipeline = asset;
                p.lodBias = s.lodBias;
                p.cameraFar = s.far;
                p.fogEnd = s.fogEnd;
                p.bloom = s.bloom;
                p.vignette = s.vignette;
                p.targetFrameRate = s.fps;
                p.npcPoolSize = s.npcPool;
                p.npcMaxActive = s.npcMax;
                p.npcActiveRadius = s.npcRadius;
                p.npcNearLogicRadius = s.npcNear;
                p.npcFarLogicHz = s.npcFarHz;
                p.npcAnimatorDistance = s.npcAnim;
                EditorUtility.SetDirty(p);
                profiles[(int)s.tier] = p;
            }

            DisableStaticBatching();
            RegisterQualityLevels(profiles);

            var config = AssetDatabase.LoadAssetAtPath<GraphicsConfig>(ConfigPath);
            if (!config) { config = ScriptableObject.CreateInstance<GraphicsConfig>(); AssetDatabase.CreateAsset(config, ConfigPath); }
            config.low = profiles[0];
            config.medium = profiles[1];
            config.high = profiles[2];
            config.ultra = profiles[3];
            EditorUtility.SetDirty(config);
            AssetDatabase.SaveAssets();
            Debug.Log("[GraphicsProfilesBuilder] LOW / MEDIUM / HIGH / ULTRA готовы: " + ConfigPath);
            return config;
        }

        /// <summary>
        /// Статический батчинг ВЫКЛЮЧЕН (этап 11). На этапе 10 он снижал draw calls, пока у каждого прилавка было 2–5 материалов.
        /// После палитры-атласа (1 материал на модель) выигрыш почти исчез (LOW 493 → 546 draw calls без него),
        /// а цена осталась: при сборке Unity склеивал ~4200 объектов в отдельные копии мешей — 261 МБ мешей в сцене,
        /// APK 116 МБ и столько же лишней памяти на телефоне. Без батчинга: APK 40 МБ, меши 7.5 МБ; время кадра LOW/MEDIUM
        /// на M2 чуть лучше в обоих прогонах, HIGH — в пределах шума измерения.
        /// SRP Batcher делает отдельные вызовы дешёвыми. Флаги BatchingStatic на объектах оставлены (безвредны).
        /// </summary>
        static void DisableStaticBatching()
        {
            foreach (var t in new[] { BuildTarget.Android, BuildTarget.iOS, BuildTarget.StandaloneOSX, BuildTarget.StandaloneWindows64 })
                PlayerSettings.SetStaticBatchingForPlatform(t, false);
            Debug.Log($"[GraphicsProfilesBuilder] static batching выкл: Android {PlayerSettings.GetStaticBatchingForPlatform(BuildTarget.Android)}");
            AssetDatabase.SaveAssets();
        }

        public static readonly string[] LevelNames = { "Low", "Medium", "High", "Ultra" };

        /// <summary>
        /// Уровни качества Low/Medium/High с URP_Low/Medium/High для всех платформ.
        /// Зачем: при сборке URP оставляет только варианты шейдеров для пайплайнов из Quality-уровней целевой платформы.
        /// Шаблонные Mobile/PC не включали URP_* (а PC вообще исключён для Android) — на телефоне профиль HIGH
        /// (Forward+, SSAO) мог остаться без нужных шейдеров. Правка через SerializedObject (не руками в YAML).
        /// По умолчанию: телефон — Medium, ПК/редактор — High (дальше профиль всё равно выбирает Auto/F6).
        /// </summary>
        static void RegisterQualityLevels(GraphicsProfile[] profiles)
        {
            var qs = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/QualitySettings.asset")[0];
            var so = new SerializedObject(qs);
            var levels = so.FindProperty("m_QualitySettings");
            if (levels.arraySize == 0) { Debug.LogError("[GraphicsProfilesBuilder] нет уровней качества"); return; }
            while (levels.arraySize < LevelNames.Length) levels.InsertArrayElementAtIndex(0); // копия первого уровня
            while (levels.arraySize > LevelNames.Length) levels.DeleteArrayElementAtIndex(levels.arraySize - 1);
            for (int i = 0; i < LevelNames.Length; i++)
            {
                var e = levels.GetArrayElementAtIndex(i);
                e.FindPropertyRelative("name").stringValue = LevelNames[i];
                e.FindPropertyRelative("customRenderPipeline").objectReferenceValue = profiles[i].pipeline;
                var ex = e.FindPropertyRelative("excludedTargetPlatforms");
                ex.ClearArray();
                if (i == 3) // ULTRA — не для телефонов: и шейдеры его пайплайна в APK не тянем
                    foreach (var platform in new[] { "Android", "iPhone" })
                    {
                        ex.InsertArrayElementAtIndex(ex.arraySize);
                        ex.GetArrayElementAtIndex(ex.arraySize - 1).stringValue = platform;
                    }
            }
            so.FindProperty("m_CurrentQuality").intValue = 2;
            var map = so.FindProperty("m_PerPlatformDefaultQuality");
            for (int i = 0; i < map.arraySize; i++)
            {
                var pair = map.GetArrayElementAtIndex(i);
                string platform = pair.FindPropertyRelative("first").stringValue;
                pair.FindPropertyRelative("second").intValue = platform is "Standalone" or "PS4" or "PS5"
                    or "GameCoreScarlett" or "GameCoreXboxOne" ? 2 : 1;
            }
            so.ApplyModifiedPropertiesWithoutUndo();
            AssetDatabase.SaveAssets();
            Debug.Log("[GraphicsProfilesBuilder] уровни качества: " + string.Join(", ", QualitySettings.names));
        }

        static T CopyOnce<T>(string src, string dst) where T : Object
        {
            var existing = AssetDatabase.LoadAssetAtPath<T>(dst);
            if (existing) return existing;
            if (!AssetDatabase.CopyAsset(src, dst)) throw new System.Exception($"не удалось скопировать {src} → {dst}");
            return AssetDatabase.LoadAssetAtPath<T>(dst);
        }
    }
}
