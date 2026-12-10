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
            if (!lab.PlayerPrefab) Debug.LogError("[RidingLab] нет P_Player.prefab");
            if (!lab.DonkeyModel) Debug.LogError("[RidingLab] нет SM_Donkey_Khurjun.fbx");

            EditorSceneManager.SaveScene(scene, ChorsuSceneGenerator.RidingLabScenePath);
            ChorsuSceneGenerator.UpdateBuildSettings();
            AssetDatabase.SaveAssets();
            Debug.Log($"[RidingLab] сцена {ChorsuSceneGenerator.RidingLabScenePath}: людей {lab.PeoplePrefabs.Length}, лотков {lab.StallModels.Length}");
        }

        /// <summary>Пресеты ощущений в Resources/Feel — создаются, только если их нет (настройки не затираются).</summary>
        public static void EnsurePresets()
        {
            GreyboxPalette.EnsureFolder(FeelFolder);
            Make<DonkeyFeel>("Donkey");
            Make<CarFeel>("Car");
            Make<CameraComfort>("Comfort");
            Make<WalkFeel>("Walk");
        }

        static void Make<T>(string name) where T : ScriptableObject
        {
            string path = $"{FeelFolder}/{name}.asset";
            if (AssetDatabase.LoadAssetAtPath<T>(path)) return;
            AssetDatabase.CreateAsset(ScriptableObject.CreateInstance<T>(), path);
        }
    }
}
