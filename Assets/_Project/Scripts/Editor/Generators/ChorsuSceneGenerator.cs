using System.IO;
using Posht.Core;
using Posht.Core.Boot;
using Posht.DevTools;
using Posht.EditorTools.Setup;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace Posht.EditorTools.Generators
{
    /// <summary>
    /// Генераторы сцен. Сцены — производные артефакты: правки руками в Chorsu.unity
    /// будут потеряны при перегенерации; меняйте код ChorsuGreyboxBuilder.
    /// </summary>
    public static class ChorsuSceneGenerator
    {
        public const string ScenesFolder = "Assets/_Project/Scenes";
        public const string ChorsuScenePath = ScenesFolder + "/Chorsu.unity";
        public const string BootScenePath = ScenesFolder + "/Boot.unity";
        public const string GeneratedModels = "Assets/_Project/Art/Models/Generated";
        public const string DomeMeshPath = GeneratedModels + "/SM_ChorsuDome.asset";
        public const string NavMeshPath = ScenesFolder + "/Chorsu/NavMesh-Chorsu.asset";

        [MenuItem("Tools/Posht/Generate Chorsu Greybox", priority = 0)]
        public static void GenerateChorsuMenu()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            GenerateChorsu();
            EditorUtility.DisplayDialog("Posht", "Сцена Chorsu сгенерирована.\nPlay: WASD — идти, ПКМ + мышь — камера, F2 — свободная камера.", "OK");
        }

        [MenuItem("Tools/Posht/Generate Boot Scene", priority = 1)]
        public static void GenerateBootMenu()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            GenerateBoot();
        }

        /// <summary>Для batchmode: -executeMethod Posht.EditorTools.Generators.ChorsuSceneGenerator.GenerateAll</summary>
        public static void GenerateAll()
        {
            ProjectSetup.Apply();
            GenerateBoot();
            GenerateChorsu();
        }

        public static void GenerateChorsu()
        {
            GreyboxPalette.EnsureFolder(GeneratedModels);
            GreyboxPalette.EnsureFolder(ScenesFolder + "/Chorsu");

            var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
            var palette = GreyboxPalette.LoadOrCreateAssets();
            var dome = SaveMesh(DomeMeshFactory.Create(ChorsuGreyboxBuilder.DomeRadius + 0.6f, ChorsuGreyboxBuilder.DomeHeight), DomeMeshPath);

            var result = new ChorsuGreyboxBuilder(palette, dome).Build();
            SetupLighting();
            SetupCamera(result.Spawn);
            BakeNavMesh(result.Root);
            ChorsuGameplayRigBuilder.Build(palette, result.Spawn, Camera.main);

            EditorSceneManager.SaveScene(scene, ChorsuScenePath);
            UpdateBuildSettings();
            AssetDatabase.SaveAssets();
            Debug.Log($"[ChorsuSceneGenerator] Generated {ChorsuScenePath}");
        }

        public static void GenerateBoot()
        {
            GreyboxPalette.EnsureFolder(ScenesFolder);
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            new GameObject("[Bootstrap]", typeof(GameBootstrap));
            EditorSceneManager.SaveScene(scene, BootScenePath);
            UpdateBuildSettings();
            Debug.Log($"[ChorsuSceneGenerator] Generated {BootScenePath}");
        }

        /// <summary>Добавляет NavMeshSurface на корень и запекает NavMesh по коллайдерам слоя Environment.</summary>
        public static NavMeshSurface BuildNavMesh(GameObject root)
        {
            var surface = root.AddComponent<NavMeshSurface>();
            surface.collectObjects = CollectObjects.Children;
            surface.useGeometry = NavMeshCollectGeometry.PhysicsColliders;
            surface.layerMask = 1 << ProjectLayers.Environment;
            surface.agentTypeID = 0; // Humanoid: радиус 0.5, высота 2
            surface.BuildNavMesh();
            return surface;
        }

        static void BakeNavMesh(GameObject root)
        {
            var surface = BuildNavMesh(root);
            var data = surface.navMeshData;
            if (AssetDatabase.LoadAssetAtPath<NavMeshData>(NavMeshPath) != null)
                AssetDatabase.DeleteAsset(NavMeshPath);
            AssetDatabase.CreateAsset(data, NavMeshPath);
            surface.navMeshData = AssetDatabase.LoadAssetAtPath<NavMeshData>(NavMeshPath);
            surface.RemoveData();
            surface.AddData();
        }

        static void SetupLighting()
        {
            // Рассвет над Чорсу: низкое тёплое солнце с востока
            foreach (var go in SceneManager.GetActiveScene().GetRootGameObjects())
            foreach (var l in go.GetComponentsInChildren<Light>())
            {
                if (l.type != LightType.Directional) continue;
                l.name = "Sun_Dawn";
                l.transform.rotation = Quaternion.Euler(28f, -65f, 0f);
                l.color = new Color(1f, 0.86f, 0.70f);
                l.intensity = 1.6f;
                l.shadows = LightShadows.Soft;
            }
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.62f, 0.70f, 0.85f);
            RenderSettings.ambientEquatorColor = new Color(0.75f, 0.66f, 0.58f);
            RenderSettings.ambientGroundColor = new Color(0.32f, 0.28f, 0.24f);
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = new Color(0.86f, 0.80f, 0.74f);
            RenderSettings.fogStartDistance = 220f;
            RenderSettings.fogEndDistance = 900f;
        }

        static void SetupCamera(Transform spawn)
        {
            var cam = Camera.main;
            if (cam == null) return;
            cam.farClipPlane = 800f;
            cam.transform.position = spawn.position + new Vector3(0, 14f, 18f);
            cam.transform.LookAt(ChorsuGreyboxBuilder.DomeCenter + Vector3.up * 8f);
            cam.gameObject.AddComponent<DebugFlyCamera>();
        }

        static Mesh SaveMesh(Mesh mesh, string path)
        {
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (existing == null)
            {
                AssetDatabase.CreateAsset(mesh, path);
                return mesh;
            }
            EditorUtility.CopySerialized(mesh, existing); // сохраняем GUID
            existing.name = Path.GetFileNameWithoutExtension(path);
            EditorUtility.SetDirty(existing);
            return existing;
        }

        static void UpdateBuildSettings()
        {
            var list = new System.Collections.Generic.List<EditorBuildSettingsScene>();
            foreach (var p in new[] { BootScenePath, ChorsuScenePath })
                if (File.Exists(p)) list.Add(new EditorBuildSettingsScene(p, true));
            EditorBuildSettings.scenes = list.ToArray();
        }
    }
}
