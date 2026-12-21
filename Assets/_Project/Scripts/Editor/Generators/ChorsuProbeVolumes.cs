using System;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.Rendering;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace Posht.EditorTools.Generators
{
    /// <summary>
    /// Запечённый «затенённый» свет зала: Adaptive Probe Volumes (APV) с запечённой окклюзией неба.
    ///
    /// Почему не лайтмапы. Время суток в игре динамическое (солнце ходит, луна, фонари, дождь), а лайтмапа замораживает
    /// освещение момента запекания, и поверхности с лайтмапой игнорируют рантаймовый ambient — зал светился бы днём ночью.
    /// У APV с «Sky Occlusion» запекается только геометрия — насколько каждая проба видит небо (SH L0/L1, 2 отскока, средний
    /// альбедо 0.6), а цвет приходит в рантайме: шейдер умножает окклюзию на текущий ambient, который пишет DayCycle.
    /// Поэтому день/ночь/дождь остаются динамическими, лучи и лампы — реалтаймовыми, двойного света нет: при включённой
    /// окклюзии неба Unity вообще не кладёт небо в запечённый SH (ignoreEnvironmentLight), а все источники у нас Realtime.
    /// Итог: мягкое затенение углов, колонн, галереи, подвала, объём зала «темнее» его окон. Тёплый отскок от реальных ламп —
    /// отдельный шаг (сценарии APV), см. HANDOFF.
    ///
    /// Объём — только вокруг купола и подвала (Local): улица за ним остаётся как была (ambient без окклюзии).
    /// Меню Tools/Posht/Probe Volumes/*; батч: ChorsuProbeVolumes.BakeInScene (нужна графика, без -nographics).
    /// </summary>
    public static class ChorsuProbeVolumes
    {
        public const string BakingSetPath = "Assets/_Project/Scenes/Chorsu/Chorsu Baking Set.asset";
        public const string OptionsPath = ChorsuLightingSetup.Folder + "/VP_ChorsuProbes.asset";
        public const string LightingSettingsPath = ChorsuLightingSetup.Folder + "/LS_Chorsu.lighting";

        // Купол r≈36.6, площадь до 48, подвал на y=-3.4: берём с запасом, чтобы пробы у порталов были на обеих сторонах стены
        static readonly Vector3 VolumeCenter = new(0f, 7f, 0f);
        static readonly Vector3 VolumeSize = new(92f, 44f, 92f);

        /// <summary>Сколько света от неба в зале: окклюзия × ambient. Больше 1 — компенсация тёмных пробелов между окнами.</summary>
        public const float SkyOcclusionGain = 1.0f;

        // ------------------------------------------------------------------ до сохранения сцены
        /// <summary>Вызывается из GenerateChorsu до SaveScene: URP-ассеты, объём проб, настройки света, фильтр ContributeGI.</summary>
        public static void Prepare()
        {
            EnablePipelines();
            BuildVolume();
            BuildOptionsVolume();
            EnsureLightingSettings();
            FilterContributors();
        }

        /// <summary>В обоих URP-ассетах (и профилях качества) включить Adaptive Probe Volumes вместо групп проб.</summary>
        public static void EnablePipelines()
        {
            foreach (var guid in AssetDatabase.FindAssets("t:UniversalRenderPipelineAsset"))
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                var asset = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(path);
                if (!asset) continue;
                var so = new SerializedObject(asset);
                so.FindProperty("m_LightProbeSystem").enumValueIndex = (int)LightProbeSystem.ProbeVolumes;
                so.FindProperty("m_ProbeVolumeSHBands").enumValueIndex = 0;   // L1: для запечённой окклюзии неба хватает
                so.FindProperty("m_SupportProbeVolumeScenarios").boolValue = true;           // сценарии Default/Day/Night
                so.FindProperty("m_SupportProbeVolumeScenarioBlending").boolValue = true;    // и плавная смесь между ними
                so.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(asset);
            }
            AssetDatabase.SaveAssets();
        }

        static void BuildVolume()
        {
            var old = GameObject.Find("[AdaptiveProbeVolume]");
            if (old) UnityEngine.Object.DestroyImmediate(old);
            var go = new GameObject("[AdaptiveProbeVolume]");
            go.transform.position = VolumeCenter;
            var pv = go.AddComponent<ProbeVolume>();
            pv.mode = ProbeVolume.Mode.Local;
            pv.size = VolumeSize;
            pv.overrideRendererFilters = false;
        }

        /// <summary>Свой Volume с параметрами APV (профиль утреннего света трогать не надо).</summary>
        static void BuildOptionsVolume()
        {
            GreyboxPalette.EnsureFolder(ChorsuLightingSetup.Folder);
            var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(OptionsPath);
            if (!profile)
            {
                profile = ScriptableObject.CreateInstance<VolumeProfile>();
                AssetDatabase.CreateAsset(profile, OptionsPath);
            }
            var opt = profile.components.OfType<ProbeVolumesOptions>().FirstOrDefault();
            if (!opt)
            {
                opt = profile.Add<ProbeVolumesOptions>(true);
                opt.name = nameof(ProbeVolumesOptions);
                AssetDatabase.AddObjectToAsset(opt, profile);
            }
            opt.skyOcclusionIntensityMultiplier.Override(SkyOcclusionGain);
            opt.normalBias.Override(0.12f);       // пробы в пол/стены: небольшой сдвиг от поверхности против «просвечивания»
            opt.viewBias.Override(0.12f);
            opt.samplingNoise.Override(0.2f);     // шум выборки прячет границы кирпичей проб
            EditorUtility.SetDirty(opt);
            EditorUtility.SetDirty(profile);

            var go = GameObject.Find("[APV_Options]") ?? new GameObject("[APV_Options]");
            if (!go.TryGetComponent<Volume>(out var vol)) vol = go.AddComponent<Volume>();
            vol.isGlobal = true;
            vol.priority = 1;
            vol.sharedProfile = profile;
            if (!go.TryGetComponent<Posht.Graphics.ProbeScenarioBlend>(out _)) go.AddComponent<Posht.Graphics.ProbeScenarioBlend>();
        }

        static void EnsureLightingSettings()
        {
            var ls = AssetDatabase.LoadAssetAtPath<LightingSettings>(LightingSettingsPath);
            if (!ls)
            {
                ls = new LightingSettings();
                AssetDatabase.CreateAsset(ls, LightingSettingsPath);
            }
            ls.bakedGI = true;            // для APV нужен включённый Baked GI; лайтмапы мы не запекаем (только APV-бейк)
            ls.realtimeGI = false;
            ls.mixedBakeMode = MixedLightingMode.IndirectOnly;
            ls.directSampleCount = 32;
            ls.indirectSampleCount = 512;
            ls.environmentSampleCount = 256;
            ls.maxBounces = 3;
            EditorUtility.SetDirty(ls);
            Lightmapping.lightingSettings = ls;
        }

        /// <summary>
        /// Кто затеняет небо: все статические непрозрачные меши. Прозрачные (стёкла окон, лучи, дымка, ореолы) убираем из
        /// ContributeGI — иначе окна «закрыты» и зал чёрный. Остальным ставим «свет от проб» вместо лайтмапы.
        /// </summary>
        static void FilterContributors()
        {
            int kept = 0, dropped = 0;
            foreach (var mr in UnityEngine.Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Include))
            {
                var flags = GameObjectUtility.GetStaticEditorFlags(mr.gameObject);
                if (!flags.HasFlag(StaticEditorFlags.ContributeGI)) continue;
                bool transparent = mr.sharedMaterials.Any(m => m && (m.renderQueue >= 2450 || m.shader.name.Contains("SoftParticle")
                                                                    || m.shader.name.Contains("Skylight") || m.shader.name.Contains("LightPool")
                                                                    || m.name.Contains("Glass") || m.name.Contains("Window")));
                if (transparent)
                {
                    GameObjectUtility.SetStaticEditorFlags(mr.gameObject, flags & ~StaticEditorFlags.ContributeGI);
                    dropped++;
                    continue;
                }
                mr.receiveGI = ReceiveGI.LightProbes;
                kept++;
            }
            Debug.Log($"[ProbeVolumes] ContributeGI: затеняют небо {kept}, прозрачных убрано {dropped}");
        }

        // ------------------------------------------------------------------ набор запекания
        /// <summary>Создать/обновить Baking Set (окклюзия неба вкл.) и привязать к нему открытую сцену Chorsu (она должна быть сохранена).</summary>
        public static ProbeVolumeBakingSet EnsureBakingSet(Scene scene)
        {
            var set = AssetDatabase.LoadAssetAtPath<ProbeVolumeBakingSet>(BakingSetPath);
            bool isNew = !set;
            if (isNew)
            {
                set = ScriptableObject.CreateInstance<ProbeVolumeBakingSet>();
                Call(set, "SetDefaults");
                set.name = "Chorsu Baking Set";
                AssetDatabase.CreateAsset(set, BakingSetPath);
            }
            Set(set, "singleSceneMode", true);
            set.minDistanceBetweenProbes = 0.5f;     // кирпич проб 1.5 м, где есть геометрия — плотнее вдвое по сравнению с умолчанием
            set.simplificationLevels = 3;
            set.skyOcclusion = true;
            set.skyOcclusionBakingSamples = 4096;
            set.skyOcclusionBakingBounces = 3;
            set.skyOcclusionAverageAlbedo = 0.6f;
            set.skyOcclusionShadingDirection = false; // без направления неба: окклюзия множит прежний ambient (трёхцветный: тёплая земля снизу). С направлением зал уходил в голубой — ambient брался «в сторону неба»
            set.skyOcclusionBackFaceCulling = false;

            string guid = AssetDatabase.AssetPathToGUID(scene.path);
            if (!set.sceneGUIDs.Contains(guid)) set.TryAddScene(guid);
            EditorUtility.SetDirty(set);
            AssetDatabase.SaveAssets();
            Call(typeof(ProbeVolumeBakingSet), "SyncBakingSets");
            ProbeReferenceVolume.instance.SetActiveBakingSet(set);
            return set;
        }

        // ------------------------------------------------------------------ запекание
        public const string ScenarioSky = "Default", ScenarioDay = "Day", ScenarioNight = "Night";

        // что запекать (по умолчанию — всё): POSHT_APV="Day,Night" — только эти сценарии (данные Default и раскладка проб уже есть)
        static string[] RequestedScenarios()
        {
            var env = Environment.GetEnvironmentVariable("POSHT_APV");
            return string.IsNullOrWhiteSpace(env) ? new[] { ScenarioSky, ScenarioDay, ScenarioNight }
                                                  : System.Array.ConvertAll(env.Split(',', StringSplitOptions.RemoveEmptyEntries), x => x.Trim());
        }

        [MenuItem("Tools/Posht/Probe Volumes/Prepare + Bake (нужна графика)")]
        public static void BakeInScene()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
            {
                Debug.LogWarning("[ProbeVolumes] -nographics: запекание проб пропущено (оставлены прежние данные)");
                if (Application.isBatchMode) EditorApplication.Exit(0);
                return;
            }
            var scene = EditorSceneManager.OpenScene(ChorsuSceneGenerator.ChorsuScenePath, OpenSceneMode.Single);
            Prepare();
            EditorSceneManager.SaveScene(scene);                        // пер-сценовые данные появятся при сохранении (после привязки набора)
            var set = EnsureBakingSet(scene);
            foreach (var sc in new[] { ScenarioDay, ScenarioNight }) set.TryAddScenario(sc);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            WarmUpPipeline();
            Debug.Log($"[ProbeVolumes] APV: инициализирован={ProbeReferenceVolume.instance.isInitialized}, набор={(ProbeReferenceVolume.instance.currentBakingSet ? ProbeReferenceVolume.instance.currentBakingSet.name : "нет")}");

            var queue = new System.Collections.Generic.Queue<string>(RequestedScenarios());
            var t0 = EditorApplication.timeSinceStartup;
            bool running = false;
            string current = null;
            System.Collections.Generic.List<(Light l, bool en, LightmapBakeType t, Quaternion rot, float inten, Color col)> saved = null;
            EditorApplication.update += Poll;

            void Poll()
            {
                if (running && AdaptiveProbeVolumes.isRunning) return;
                if (running)
                {
                    running = false;
                    RestoreLights(saved);
                    Debug.Log($"[ProbeVolumes] сценарий «{current}» запечён: {EditorApplication.timeSinceStartup - t0:0} с от старта");
                    if (current == ScenarioSky)
                    {   // раскладка проб одна на все сценарии: дальше только свет
                        Set(set, "freezePlacement", true);
                        SetFreezing(true);
                    }
                }
                if (queue.Count == 0)
                {
                    EditorApplication.update -= Poll;
                    ProbeReferenceVolume.instance.lightingScenario = ScenarioSky;
                    EditorUtility.SetDirty(set);
                    var sc = SceneManager.GetActiveScene();
                    EditorSceneManager.MarkSceneDirty(sc);
                    EditorSceneManager.SaveScene(sc);
                    AssetDatabase.SaveAssets();
                    Report(EditorApplication.timeSinceStartup - t0);
                    if (Application.isBatchMode) EditorApplication.Exit(0);
                    return;
                }
                current = queue.Dequeue();
                if (current != ScenarioSky && !set.HasBakedData(ScenarioSky)) { Debug.LogError("[ProbeVolumes] нет базового сценария Default — запеките всё"); queue.Clear(); return; }
                if (current != ScenarioSky) { Set(set, "freezePlacement", true); SetFreezing(true); }
                ProbeReferenceVolume.instance.lightingScenario = current;
                saved = PushLights(current);
                if (!AdaptiveProbeVolumes.BakeAsync())
                {
                    Debug.LogError($"[ProbeVolumes] не удалось запустить запекание «{current}»");
                    RestoreLights(saved);
                    queue.Clear();
                    return;
                }
                running = true;
            }
        }

        static void SetFreezing(bool on)
        {
            var f = typeof(AdaptiveProbeVolumes).GetProperty("isFreezingPlacement", Any) ?? (MemberInfo)typeof(AdaptiveProbeVolumes).GetField("isFreezingPlacement", Any);
            if (f is PropertyInfo pi) pi.SetValue(null, on); else if (f is FieldInfo fi) fi.SetValue(null, on);
        }

        // Типичный «средний полдень»: солнце, чей отскок запекаем в Day (рантайм смешивает по силе солнца, dayRef ≈ эта яркость)
        static readonly Vector3 BakeSunEuler = new(52f, 340f, 0f);     // высота 52°, свет с юго-востока на северо-запад
        static readonly Color BakeSunColor = new(1f, 0.86f, 0.66f);   // теплее настоящего полуденного: отскок от бежевой плитки должен читаться тёплым
        const float BakeSunIntensity = 3.2f;

        /// <summary>Подготовить источники под сценарий: Day — солнце как Mixed с типичным направлением; Night — все лампы объёма Mixed и включены.</summary>
        static System.Collections.Generic.List<(Light, bool, LightmapBakeType, Quaternion, float, Color)> PushLights(string scenario)
        {
            var list = new System.Collections.Generic.List<(Light, bool, LightmapBakeType, Quaternion, float, Color)>();
            int touched = 0;
            var half = VolumeSize * 0.5f;
            foreach (var l in UnityEngine.Object.FindObjectsByType<Light>(FindObjectsInactive.Include))
            {
                list.Add((l, l.enabled, l.lightmapBakeType, l.transform.rotation, l.intensity, l.color));
                if (scenario == ScenarioDay && l.type == LightType.Directional && l == RenderSettings.sun)
                {
                    l.transform.rotation = Quaternion.Euler(BakeSunEuler);
                    l.color = BakeSunColor; l.intensity = BakeSunIntensity;
                    l.enabled = true; l.lightmapBakeType = LightmapBakeType.Mixed; touched++;
                }
                else if (scenario == ScenarioDay && l.type != LightType.Directional && l.enabled && l.transform.parent && l.transform.parent.name == "Basement_Lights")
                {   // подвал без окон: днём его тёплый отскок дают только его же лампы (они горят всегда)
                    l.lightmapBakeType = LightmapBakeType.Mixed; touched++;
                }
                else if (scenario == ScenarioNight && l.type != LightType.Directional)
                {
                    var d = l.transform.position - VolumeCenter;
                    if (Mathf.Abs(d.x) > half.x || Mathf.Abs(d.y) > half.y || Mathf.Abs(d.z) > half.z) continue;
                    l.enabled = true; l.lightmapBakeType = LightmapBakeType.Mixed; touched++;
                }
            }
            Debug.Log($"[ProbeVolumes] сценарий «{scenario}»: источников в запекании {touched}");
            return list;
        }

        static void RestoreLights(System.Collections.Generic.List<(Light l, bool en, LightmapBakeType t, Quaternion rot, float inten, Color col)> saved)
        {
            if (saved == null) return;
            foreach (var (l, en, t, rot, inten, col) in saved)
            {
                if (!l) continue;
                l.enabled = en; l.lightmapBakeType = t; l.transform.rotation = rot; l.intensity = inten; l.color = col;
            }
        }

        /// <summary>
        /// В батче рендер-пайплайн создаётся лишь при первом кадре, а APV инициализируется в его конструкторе —
        /// без кадра BakeAsync отказывает («не инициализирован»). Рисуем один кадр временной камерой.
        /// </summary>
        static void WarmUpPipeline()
        {
            var go = new GameObject("APV_WarmUp");
            var cam = go.AddComponent<Camera>();
            var rt = new RenderTexture(64, 64, 16);
            cam.targetTexture = rt;
            go.transform.position = new Vector3(0f, 1.7f, -10f);
            cam.Render();
            cam.Render();
            cam.targetTexture = null;
            UnityEngine.Object.DestroyImmediate(rt);
            UnityEngine.Object.DestroyImmediate(go);
        }

        static void Report(double seconds)
        {
            var set = AssetDatabase.LoadAssetAtPath<ProbeVolumeBakingSet>(BakingSetPath);
            long bytes = 0;
            foreach (var f in System.IO.Directory.GetFiles(System.IO.Path.GetDirectoryName(BakingSetPath), "Chorsu Baking Set*.bytes")) bytes += new System.IO.FileInfo(f).Length;
            Debug.Log($"[ProbeVolumes] запекание APV: {seconds:0} с, данных на диске {bytes / 1048576.0:0.0} МБ, Default={(set && set.HasBakedData(ScenarioSky) ? "да" : "НЕТ")}, Day={(set && set.HasBakedData(ScenarioDay) ? "да" : "НЕТ")}, Night={(set && set.HasBakedData(ScenarioNight) ? "да" : "НЕТ")}");
        }

        // ------------------------------------------------------------------ reflection-помощники (часть API у Unity internal)
        const BindingFlags Any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        static void Call(object target, string method)
        {
            var type = target as Type ?? target.GetType();
            var m = type.GetMethod(method, Any);
            if (m == null) { Debug.LogWarning($"[ProbeVolumes] нет метода {type.Name}.{method}"); return; }
            m.Invoke(target is Type ? null : target, null);
        }

        static void Set(object target, string field, object value)
        {
            var f = target.GetType().GetField(field, Any);
            if (f == null) { Debug.LogWarning($"[ProbeVolumes] нет поля {field}"); return; }
            f.SetValue(target, value);
        }
    }
}
