using System.Linq;
using Posht.Riding;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Posht.EditorTools.Generators
{
    /// <summary>
    /// Сцена «Полигон езды»: свет, камера и [RidingLab] со ссылками на ассеты. Трасса собирается при запуске.
    /// Перезапускаемый: сцена и пресеты пересоздаются, ползунки (пресеты в Resources/Feel) не затираются.
    /// -executeMethod Posht.EditorTools.Generators.RidingLabGenerator.Generate
    /// </summary>
    public static class RidingLabGenerator
    {
        const string FeelFolder = "Assets/_Project/Resources/Feel";

        [MenuItem("Tools/Posht/Generate Riding Lab")]
        public static void Generate()
        {
            EnsurePresets();
            var palette = GreyboxPalette.LoadOrCreateAssets();
            var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
            var sun = Object.FindFirstObjectByType<Light>();
            if (sun)
            {
                sun.transform.rotation = Quaternion.Euler(42f, -35f, 0f);
                sun.intensity = 1.6f;
                sun.color = new Color(1f, 0.95f, 0.86f);
                sun.shadows = LightShadows.Soft;
            }
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.66f, 0.74f, 0.88f);
            RenderSettings.ambientEquatorColor = new Color(0.86f, 0.77f, 0.66f);
            RenderSettings.ambientGroundColor = new Color(0.48f, 0.40f, 0.32f);
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = new Color(0.82f, 0.83f, 0.85f);
            RenderSettings.fogStartDistance = 60f;
            RenderSettings.fogEndDistance = 400f;
            var cam = Camera.main;
            cam.transform.SetPositionAndRotation(new Vector3(0, 3, -12), Quaternion.Euler(12, 0, 0));
            cam.farClipPlane = 450f;

            var lab = new GameObject("[RidingLab]").AddComponent<RidingLab>();
            lab.PlayerPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Prefabs/P_Player.prefab");
            lab.DonkeyModel = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Art/Models/Environment/Props/SM_Donkey_Khurjun.fbx");
            lab.PeoplePrefabs = new[] { "BuyerM", "BuyerF", "Opa", "Student", "Tourist", "Porter" }
                .Select(n => AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/_Project/Prefabs/NPC/P_Actor_{n}.prefab"))
                .Where(g => g).ToArray();
            lab.StallModels = AssetDatabase.FindAssets("t:Model SM_Stall_", new[] { "Assets/_Project/Art/Models/Stalls" })
                .Select(g => AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(g)))
                .Where(g => g && g.name.StartsWith("SM_Stall_")).Take(6).ToArray();
            lab.Ground = palette.Ground;
            lab.Paving = palette.Paving;
            lab.Wall = palette.Wall;
            lab.Accent = palette.WallAccent;
            lab.Kerb = palette.Crate;
            lab.Stall = palette.Stall;
            // Фаза 5: микровэн
            var car = lab.gameObject.AddComponent<CarLabSpawner>();
            car.Model = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Art/Models/Environment/Props/SM_Minivan.fbx");
            car.Glass = CarGlass();
            if (!car.Model) Debug.LogError("[RidingLab] нет SM_Minivan.fbx");
            if (!lab.PlayerPrefab) Debug.LogError("[RidingLab] нет P_Player.prefab");
            if (!lab.DonkeyModel) Debug.LogError("[RidingLab] нет SM_Donkey_Khurjun.fbx");

            EditorSceneManager.SaveScene(scene, ChorsuSceneGenerator.RidingLabScenePath);
            ChorsuSceneGenerator.UpdateBuildSettings();
            AssetDatabase.SaveAssets();
            Debug.Log($"[RidingLab] сцена {ChorsuSceneGenerator.RidingLabScenePath}: людей {lab.PeoplePrefabs.Length}, лотков {lab.StallModels.Length}");
        }

        /// <summary>Прозрачное стекло машины (ассет — чтобы прозрачный вариант шейдера попал в сборку).</summary>
        static Material CarGlass()
        {
            const string path = "Assets/_Project/Art/Materials/M_CarGlass.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!m)
            {
                m = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                AssetDatabase.CreateAsset(m, path);
            }
            var c = new Color(0.62f, 0.75f, 0.8f, 0.28f);
            m.SetColor("_BaseColor", c);
            m.SetFloat("_Surface", 1f);
            m.SetFloat("_Blend", 0f);
            m.SetFloat("_Smoothness", 0.92f);
            m.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            m.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_SrcBlendAlpha", (float)UnityEngine.Rendering.BlendMode.One);
            m.SetFloat("_DstBlendAlpha", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_ZWrite", 0f);
            m.SetOverrideTag("RenderType", "Transparent");
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
            m.SetShaderPassEnabled("ShadowCaster", false);
            EditorUtility.SetDirty(m);
            return m;
        }

        /// <summary>Пресеты ощущений в Resources/Feel — создаются, только если их нет (настройки не затираются).</summary>
        public static void EnsurePresets()
        {
            GreyboxPalette.EnsureFolder(FeelFolder);
            Make<DonkeyFeel>("Donkey");
            Make<CarFeel>("Car");
            Make<CameraComfort>("Comfort");
            Make<WalkFeel>("Walk");
            EnsureRideAssets();
        }

        /// <summary>Resources/Riding/RideAssets — модели ишака и микровэна для базара (ссылки обновляются при каждом запуске).</summary>
        public static void EnsureRideAssets()
        {
            const string folder = "Assets/_Project/Resources/Riding", path = folder + "/RideAssets.asset";
            GreyboxPalette.EnsureFolder(folder);
            var a = AssetDatabase.LoadAssetAtPath<RideAssets>(path);
            if (!a) { a = ScriptableObject.CreateInstance<RideAssets>(); AssetDatabase.CreateAsset(a, path); }
            a.DonkeyModel = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Art/Models/Environment/Props/SM_Donkey_Khurjun.fbx");
            a.MinivanModel = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Art/Models/Environment/Props/SM_Minivan.fbx");
            a.CarGlass = CarGlass();
            EditorUtility.SetDirty(a);
            AssetDatabase.SaveAssets();
        }

        static void Make<T>(string name) where T : ScriptableObject
        {
            string path = $"{FeelFolder}/{name}.asset";
            if (AssetDatabase.LoadAssetAtPath<T>(path)) return;
            AssetDatabase.CreateAsset(ScriptableObject.CreateInstance<T>(), path);
        }
    }
}
