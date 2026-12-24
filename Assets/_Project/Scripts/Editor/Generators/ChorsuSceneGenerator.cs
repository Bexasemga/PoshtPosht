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
    /// будут потеряны при перегенерации; меняйте код ChorsuGreyboxBuilder (раскладка, коллайдеры)
    /// и ChorsuArtDresser (видимые модели из Blender).
    /// </summary>
    public static class ChorsuSceneGenerator
    {
        public const string ScenesFolder = "Assets/_Project/Scenes";
        public const string ChorsuScenePath = ScenesFolder + "/Chorsu.unity";
        public const string BootScenePath = ScenesFolder + "/Boot.unity";
        public const string GeneratedModels = "Assets/_Project/Art/Models/Generated";
        public const string DomeMeshPath = GeneratedModels + "/SM_ChorsuDome.asset";
        public const string NavMeshPath = ScenesFolder + "/Chorsu/NavMesh-Chorsu.asset";

        [MenuItem("Tools/Posht/Generate Chorsu Scene", priority = 0)]
        public static void GenerateChorsuMenu()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            GenerateChorsu();
            EditorUtility.DisplayDialog("Posht", "Сцена Chorsu сгенерирована (greybox + арт).\nPlay: WASD — идти, ПКМ + мышь — камера, F2 — свободная камера.", "OK");
        }

        [MenuItem("Tools/Posht/Generate Boot Scene", priority = 1)]
        public static void GenerateBootMenu()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            GenerateBoot();
        }

        /// <summary>Для batchmode: -executeMethod Posht.EditorTools.Generators.ChorsuSceneGenerator.GenerateAll</summary>
        [MenuItem("Tools/Posht/Generate All (profiles + Boot + Chorsu)", priority = -1)]
        public static void GenerateAll()
        {
            ProjectSetup.Apply();
            Posht.EditorTools.Art.PaletteMaterials.Build(); // графика по ТЗ: металл/стекло/пластик — свои глянец и металличность
            GraphicsProfilesBuilder.Build(); // этап 10: профили LOW/MEDIUM/HIGH/ULTRA
            Posht.EditorTools.Art.PaletteMaterials.EnsurePeople();
            Posht.EditorTools.Tools.WearAssets.Ensure(); // сезонная одежда прохожих
            GenerateBoot();
            GenerateChorsu();
            RidingLabGenerator.Generate(); // Фаза 3: полигон езды (ишак, машина, камеры)
        }

        public static void GenerateChorsu()
        {
            GreyboxPalette.EnsureFolder(GeneratedModels);
            GreyboxPalette.EnsureFolder(ScenesFolder + "/Chorsu");

            var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
            var palette = GreyboxPalette.LoadOrCreateAssets();
            var dome = SaveMesh(DomeMeshFactory.Create(ChorsuGreyboxBuilder.DomeRadius + 0.6f, ChorsuGreyboxBuilder.DomeHeight), DomeMeshPath);

            var result = new ChorsuGreyboxBuilder(palette, dome).Build();
            // Арт-слой (этап 2 визуального брифа): до запекания NavMesh — у деревьев свои коллайдеры
            Posht.EditorTools.Art.PaletteMaterials.BuildAndFixModels();
            var art = ChorsuArtDresser.Dress(result.Root);
            if (art.Missing.Count > 0) Debug.LogError("[ChorsuSceneGenerator] " + art);
            else Debug.Log("[ChorsuSceneGenerator] " + art);
            // Эталоны масштаба (капсула 1.75 м, кубы) нужны только серому прототипу — в игровом кадре их не видно
            var ruler = result.Root.transform.Find("Ruler_Scale");
            if (ruler) ruler.gameObject.SetActive(false);
            ChorsuBollards.Build(result.Root); // Ф7.1: столбики у рядов и купола — до NavMesh (толпа их обходит)
            SetupLighting();
            SetupCamera(result.Spawn);
            BakeNavMesh(result.Root);
            // Этап 8: мини-карта (вид сверху без игрока/NPC) и портрет героя для HUD — до сборки префаба HUD
            Posht.EditorTools.UI.MobileHudBuilder.BakeMiniMap();
            Posht.EditorTools.UI.MobileHudBuilder.RenderAvatar();
            ChorsuGameplayRigBuilder.Build(palette, result.Spawn, Camera.main);
            Posht.EditorTools.UI.MobileHudBuilder.BakeMiniMap(); // ещё раз: теперь на карте видны арена, мастерские, блошиный рынок и двор
            // ночь Ф9, п.3: дальние прилавки — кусками по 10 м (после мини-карты и расстановки продавцов: им нужны LODGroup прилавков)
            // графика: небо, облака, время суток, пар/дым, пятна света, лужи, объёмный свет (до склейки прилавков — им нужны имена)
            Debug.Log("[ChorsuSceneGenerator] " + ChorsuAtmosphereDresser.Dress(result.Root));
            Debug.Log("[ChorsuSceneGenerator] " + ChorsuSurfaceDresser.Apply(result.Root)); // рельеф и майолика на архитектуре
            Debug.Log("[ChorsuSceneGenerator] " + ChorsuGarlands.Build(result.Root)); // гирлянды лампочек над рядами
            Debug.Log("[ChorsuSceneGenerator] ContactAO: " + ChorsuContactAO.Build()); // контактные тени под предметами — до слияния прилавков в куски
            Debug.Log("[ChorsuSceneGenerator] StallCovers: " + ChorsuStallCovers.Build()); // брезент на прилавки для вечернего закрытия — до слияния в куски
            Debug.Log("[ChorsuSceneGenerator] " + ChorsuLampVariants.Apply()); // плафоны ламп разных оттенков и яркости — до слияния в куски
            var market = result.Root.transform.Find("Art_Chorsu/Art_Market");
            Debug.Log("[ChorsuSceneGenerator] StallChunkCombiner: " + StallChunkCombiner.Combine(market));
            ChorsuProbeVolumes.Prepare(); // APV: объём проб вокруг купола, окклюзия неба (данные запекаются отдельно — BakeInScene)
            ChorsuLightingSetup.BakeReflections(); // сцена собрана целиком — запекаем отражения рынка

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

        // Свет и атмосфера — этап 9 (ChorsuLightingSetup, меню Tools/Posht/Setup Lighting)
        static void SetupLighting() => ChorsuLightingSetup.Apply();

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

        public const string RidingLabScenePath = ScenesFolder + "/RidingLab.unity";

        public static void UpdateBuildSettings()
        {
            var list = new System.Collections.Generic.List<EditorBuildSettingsScene>();
            foreach (var p in new[] { BootScenePath, ChorsuScenePath, RidingLabScenePath })
                if (File.Exists(p)) list.Add(new EditorBuildSettingsScene(p, true));
            EditorBuildSettings.scenes = list.ToArray();
        }
    }
}
