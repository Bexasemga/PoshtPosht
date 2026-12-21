using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace Posht.EditorTools.Generators
{
    /// <summary>
    /// Этап 9 визуального брифа (раздел 2.3): раннее утро 07:35 над Чорсу.
    /// Низкое тёплое солнце с востока (длинные мягкие тени), процедурное утреннее небо, светлый трёхцветный ambient
    /// (без тёмных провалов), лёгкая воздушная перспектива (линейный туман), SSAO в рендерерах Mobile и PC,
    /// мягкая постобработка (Neutral-тонмаппинг, тёплый баланс белого, слабый bloom и виньетка — без DOF/motion blur),
    /// один запечённый reflection probe на весь рынок (отражения на гладких материалах: купол, золото, медь).
    /// Освещение realtime (одно направленное солнце) — см. DEVLOG этапа 9: почему не запечённые лайтмапы.
    /// Меню: Tools/Posht/Setup Lighting (на открытой сцене). Генератор Chorsu вызывает Apply() и BakeReflections().
    /// </summary>
    public static class ChorsuLightingSetup
    {
        public const string Folder = "Assets/_Project/Art/Lighting";
        public const string SkyPath = Folder + "/SKY_Morning_0735.mat";
        public const string ProfilePath = Folder + "/VP_ChorsuMorning.asset";
        public const string ReflectionPath = Folder + "/RP_Market.exr";

        /// <summary>Солнце: высота 22° над горизонтом, светит с востока-северо-востока (слева от кадра «метро → купол»).</summary>
        public static readonly Vector3 SunEuler = new(22f, -68f, 0f);
        public static readonly Color SunColor = new(1f, 0.85f, 0.68f);
        public const float SunIntensity = 1.9f;

        [MenuItem("Tools/Posht/Setup Lighting")]
        public static void Menu()
        {
            Apply();
            BakeReflections();
            EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
            AssetDatabase.SaveAssets();
            Debug.Log("[ChorsuLightingSetup] утро 07:35 настроено");
        }

        public static void Apply()
        {
            GreyboxPalette.EnsureFolder(Folder);
            var sun = Sun();
            RenderSettings.sun = sun;
            Sky();
            Ambient();
            Fog();
            PostVolume();
            Pipelines();
            var cam = Camera.main;
            if (cam)
            {
                var data = cam.GetUniversalAdditionalCameraData();
                data.renderPostProcessing = true;
                data.antialiasing = AntialiasingMode.None; // MSAA из пайплайна; FXAA/SMAA — в профилях этапа 10
            }
        }

        // ------------------------------------------------------------------ солнце
        static Light Sun()
        {
            var light = Object.FindObjectsByType<Light>(FindObjectsInactive.Include).FirstOrDefault(l => l.type == LightType.Directional);
            if (!light) light = new GameObject("Sun").AddComponent<Light>();
            light.type = LightType.Directional;
            light.name = "Sun_0735";
            light.transform.rotation = Quaternion.Euler(SunEuler);
            light.color = SunColor;
            light.intensity = SunIntensity;
            light.shadows = LightShadows.Soft;
            light.shadowStrength = 0.82f; // тени глубокие, но без чёрных провалов
            light.lightmapBakeType = LightmapBakeType.Realtime;
            return light;
        }

        // ------------------------------------------------------------------ небо
        static void Sky()
        {
            var shader = Shader.Find("Skybox/Procedural");
            var mat = AssetDatabase.LoadAssetAtPath<Material>(SkyPath);
            if (!mat)
            {
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, SkyPath);
            }
            mat.shader = shader;
            mat.SetFloat("_SunDisk", 2f);             // High Quality
            mat.SetFloat("_SunSize", 0.04f);
            mat.SetFloat("_SunSizeConvergence", 5f);
            mat.SetFloat("_AtmosphereThickness", 1.0f);
            mat.SetColor("_SkyTint", new Color(0.5f, 0.54f, 0.6f)); // почти нейтральный: сильный синий + оранжевое рассеяние = зелень у горизонта
            mat.SetColor("_GroundColor", new Color(0.78f, 0.70f, 0.60f));
            mat.SetFloat("_Exposure", 1.2f);
            EditorUtility.SetDirty(mat);
            RenderSettings.skybox = mat;
        }

        // ------------------------------------------------------------------ рассеянный свет
        static void Ambient()
        {
            // Трёхцветный ambient считается сразу (без запекания): голубое небо сверху, тёплый песок от земли
            RenderSettings.ambientMode = AmbientMode.Trilight;
            // ниже и холоднее, чем раньше: тени должны держать объём, а не заливаться тёплым светом
            RenderSettings.ambientSkyColor = new Color(0.44f, 0.54f, 0.76f);
            RenderSettings.ambientEquatorColor = new Color(0.54f, 0.52f, 0.5f);
            RenderSettings.ambientGroundColor = new Color(0.33f, 0.27f, 0.22f);
        }

        // ------------------------------------------------------------------ воздушная перспектива
        static void Fog()
        {
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = new Color(0.62f, 0.72f, 0.84f); // цвет горизонта, а не серая пелена
            RenderSettings.fogStartDistance = 75f;
            RenderSettings.fogEndDistance = 560f;
        }

        // ------------------------------------------------------------------ постобработка
        /// <summary>Только профиль постобработки (batch): открывает сцену без сохранения, профиль пишется в ассет.</summary>
        public static void ApplyPost()
        {
            UnityEditor.SceneManagement.EditorSceneManager.OpenScene(ChorsuSceneGenerator.ChorsuScenePath, UnityEditor.SceneManagement.OpenSceneMode.Single);
            PostVolume(); AssetDatabase.SaveAssets();
        }

        static void PostVolume()
        {
            var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(ProfilePath);
            if (!profile)
            {
                profile = ScriptableObject.CreateInstance<VolumeProfile>();
                AssetDatabase.CreateAsset(profile, ProfilePath);
            }
            foreach (var c in profile.components.ToArray())
            {
                AssetDatabase.RemoveObjectFromAsset(c);
                Object.DestroyImmediate(c, true);
            }
            profile.components.Clear();

            var tone = Add<Tonemapping>(profile);
            tone.mode.Override(TonemappingMode.Neutral);

            var color = Add<ColorAdjustments>(profile);
            color.postExposure.Override(0.1f);
            color.contrast.Override(14f);
            color.saturation.Override(14f);

            var wb = Add<WhiteBalance>(profile);
            wb.temperature.Override(4f);
            wb.tint.Override(0f);

            // холодные тени, тёплые света — объём без «грязи»
            var smh = Add<ShadowsMidtonesHighlights>(profile);
            smh.shadows.Override(new Vector4(0.94f, 0.98f, 1.08f, -0.02f));
            smh.midtones.Override(new Vector4(1f, 1f, 1f, 0f));
            smh.highlights.Override(new Vector4(1.05f, 1.01f, 0.95f, 0f));

            var bloom = Add<Bloom>(profile);
            bloom.threshold.Override(1.0f);
            bloom.intensity.Override(0.5f);
            bloom.scatter.Override(0.7f);
            bloom.highQualityFiltering.Override(false);
            bloom.downscale.Override(BloomDownscaleMode.Half);
            bloom.maxIterations.Override(5);

            var vignette = Add<Vignette>(profile);
            vignette.intensity.Override(0.2f);
            vignette.smoothness.Override(0.45f);
            vignette.color.Override(new Color(0.2f, 0.12f, 0.06f));

            EditorUtility.SetDirty(profile);
            AssetDatabase.SaveAssets();

            var go = GameObject.Find("[PostFX_Morning]") ?? new GameObject("[PostFX_Morning]");
            if (!go.TryGetComponent<Volume>(out var vol)) vol = go.AddComponent<Volume>();
            vol.isGlobal = true;
            vol.priority = 0;
            vol.sharedProfile = profile;
        }

        static T Add<T>(VolumeProfile profile) where T : VolumeComponent
        {
            var c = profile.Add<T>(true);
            c.name = typeof(T).Name;
            c.hideFlags = HideFlags.HideInInspector | HideFlags.HideInHierarchy;
            AssetDatabase.AddObjectToAsset(c, profile);
            return c;
        }

        // ------------------------------------------------------------------ тени и SSAO в пайплайнах
        /// <summary>Только URP-ассеты и SSAO (без пересборки сцены): batch -executeMethod ...ChorsuLightingSetup.ApplyPipelines.</summary>
        public static void ApplyPipelines() { Pipelines(); AssetDatabase.SaveAssets(); }

        static void Pipelines()
        {
            // профиль качества Mobile — целевой для Android; PC — редактор/ПК. Профили LOW/MEDIUM/HIGH — этап 10.
            Pipeline("Assets/Settings/Mobile_RPAsset.asset", shadowDistance: 60, cascades: 2, shadowRes: 2048);
            Pipeline("Assets/Settings/PC_RPAsset.asset", shadowDistance: 80, cascades: 4, shadowRes: 2048);
            var pc = AssetDatabase.LoadAssetAtPath<UniversalRendererData>("Assets/Settings/PC_Renderer.asset");
            var mobile = AssetDatabase.LoadAssetAtPath<UniversalRendererData>("Assets/Settings/Mobile_Renderer.asset");
            Ssao(pc, pc, intensity: 1.1f, radius: 0.55f, downsample: false, depthNormals: true, samples: 1);
            Ssao(mobile, pc, intensity: 0.6f, radius: 0.3f, downsample: true, depthNormals: false, samples: 2);
        }

        static void Pipeline(string path, float shadowDistance, int cascades, int shadowRes)
        {
            var asset = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(path);
            if (!asset) { Debug.LogWarning($"[ChorsuLightingSetup] нет {path}"); return; }
            var so = new SerializedObject(asset);
            so.FindProperty("m_ShadowDistance").floatValue = shadowDistance;
            so.FindProperty("m_ShadowCascadeCount").intValue = cascades;
            so.FindProperty("m_MainLightShadowmapResolution").intValue = shadowRes;
            so.FindProperty("m_SoftShadowsSupported").boolValue = true;
            so.FindProperty("m_SupportsHDR").boolValue = true;
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(asset);
        }

        /// <summary>SSAO-фича в рендерере: если нет — копия из PC-рендерера (там у неё уже назначены шейдер и шумовые текстуры).</summary>
        internal static void Ssao(UniversalRendererData data, UniversalRendererData template, float intensity, float radius, bool downsample, bool depthNormals, int samples)
        {
            if (!data) return;
            var feature = data.rendererFeatures.FirstOrDefault(f => f is ScreenSpaceAmbientOcclusion);
            if (!feature)
            {
                var source = template ? template.rendererFeatures.FirstOrDefault(f => f is ScreenSpaceAmbientOcclusion) : null;
                if (!source) { Debug.LogWarning("[ChorsuLightingSetup] нет образца SSAO"); return; }
                feature = Object.Instantiate(source);
                feature.name = "ScreenSpaceAmbientOcclusion";
                AssetDatabase.AddObjectToAsset(feature, data);
                data.rendererFeatures.Add(feature);
                var dso = new SerializedObject(data);
                var map = dso.FindProperty("m_RendererFeatureMap");
                map.arraySize = data.rendererFeatures.Count;
                for (int i = 0; i < data.rendererFeatures.Count; i++)
                    if (AssetDatabase.TryGetGUIDAndLocalFileIdentifier(data.rendererFeatures[i], out _, out long id))
                        map.GetArrayElementAtIndex(i).longValue = id;
                dso.ApplyModifiedPropertiesWithoutUndo();
            }
            feature.SetActive(true);
            var so = new SerializedObject(feature);
            so.FindProperty("m_Settings.Intensity").floatValue = intensity;
            so.FindProperty("m_Settings.Radius").floatValue = radius;
            so.FindProperty("m_Settings.Downsample").boolValue = downsample;
            so.FindProperty("m_Settings.Source").enumValueIndex = depthNormals ? 1 : 0;
            so.FindProperty("m_Settings.Samples").enumValueIndex = samples; // 0 High, 1 Medium, 2 Low
            so.FindProperty("m_Settings.DirectLightingStrength").floatValue = 0.2f;
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(feature);
            EditorUtility.SetDirty(data);
        }

        // ------------------------------------------------------------------ отражения
        /// <summary>Запекает один reflection probe на весь рынок (128 px). Вызывать, когда сцена собрана.</summary>
        public static void BakeReflections()
        {
            var go = GameObject.Find("[ReflectionProbe_Market]") ?? new GameObject("[ReflectionProbe_Market]");
            go.transform.position = new Vector3(0f, 12f, 10f);
            if (!go.TryGetComponent<ReflectionProbe>(out var probe)) probe = go.AddComponent<ReflectionProbe>();
            probe.mode = ReflectionProbeMode.Custom;
            probe.size = new Vector3(320f, 80f, 340f);
            probe.resolution = 128;
            probe.hdr = true;
            probe.boxProjection = false;
            probe.importance = 1;
            probe.intensity = 1f;
            probe.cullingMask = ~(1 << LayerMask.NameToLayer("UI"));
            // Без видеокарты (-nographics) Unity «запекает» мусор: почти все пиксели = 65504 (максимум half),
            // и в игре вся геометрия становится белой. Такой запуск отражения не перезапекает.
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
            {
                var keep = AssetDatabase.LoadAssetAtPath<Cubemap>(ReflectionPath);
                if (keep && !IsSaneReflection(ReflectionPath)) keep = null;
                Debug.LogWarning("[ChorsuLightingSetup] -nographics: отражения не запекаются " +
                                 (keep ? "(оставлены прежние)" : "(взяты от неба)") +
                                 " — запечь заново: Tools/Posht/Bake Reflections (с графикой)");
                UseReflection(probe, keep);
                return;
            }
            if (!Lightmapping.BakeReflectionProbe(probe, ReflectionPath))
            {
                Debug.LogWarning("[ChorsuLightingSetup] reflection probe не запёкся");
                return;
            }
            AssetDatabase.ImportAsset(ReflectionPath, ImportAssetOptions.ForceSynchronousImport);
            if (!IsSaneReflection(ReflectionPath))
            {
                Debug.LogError("[ChorsuLightingSetup] запечённые отражения пересвечены — беру отражения от неба");
                UseReflection(probe, null);
                return;
            }
            UseReflection(probe, AssetDatabase.LoadAssetAtPath<Cubemap>(ReflectionPath));
        }

        /// <summary>Меню / batch (без -nographics!): открыть Chorsu, запечь отражения, сохранить сцену.</summary>
        [MenuItem("Tools/Posht/Bake Reflections")]
        public static void BakeReflectionsInScene()
        {
            var scene = EditorSceneManager.OpenScene(ChorsuSceneGenerator.ChorsuScenePath, OpenSceneMode.Single);
            BakeReflections();
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
        }

        /// <summary>Отражения в разумных пределах: средняя яркость кубмапы ≤ 8 и нет inf/NaN.</summary>
        public static bool IsSaneReflection(string path)
        {
            var imp = AssetImporter.GetAtPath(path) as TextureImporter;
            if (!imp) return false;
            bool wasReadable = imp.isReadable;
            if (!wasReadable) { imp.isReadable = true; imp.SaveAndReimport(); }
            try
            {
                var cube = AssetDatabase.LoadAssetAtPath<Cubemap>(path);
                if (!cube) return false;
                double sum = 0; int n = 0;
                for (int f = 0; f < 6; f++)
                    foreach (var c in cube.GetPixels((CubemapFace)f))
                    {
                        float v = (c.r + c.g + c.b) / 3f;
                        if (float.IsNaN(v) || float.IsInfinity(v)) return false;
                        sum += v; n++;
                    }
                double mean = sum / Mathf.Max(1, n);
                Debug.Log($"[ChorsuLightingSetup] отражения {path}: средняя яркость {mean:0.###}");
                return mean <= 8.0;
            }
            finally
            {
                if (!wasReadable) { imp.isReadable = false; imp.SaveAndReimport(); }
            }
        }

        static void UseReflection(ReflectionProbe probe, Cubemap cube)
        {
            probe.customBakedTexture = cube;
            probe.enabled = cube;
            // объекты вне коробки пробы тоже отражают рынок, а не серое «ничто»; без запечённой карты — небо
            RenderSettings.defaultReflectionMode = cube ? DefaultReflectionMode.Custom : DefaultReflectionMode.Skybox;
            RenderSettings.customReflectionTexture = cube;
            RenderSettings.reflectionIntensity = 0.85f;
        }
    }
}
