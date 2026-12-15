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
        const string Props = "Assets/_Project/Art/Models/Environment/Props/";

        [MenuItem("Tools/Posht/Generate Riding Lab")]
        public static void Generate()
        {
            Posht.EditorTools.Art.PaletteMaterials.BuildAndFixModels(); // цвета машин (фары, плюш, салон) — до загрузки моделей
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
            lab.PeoplePrefabs = new[] { "BuyerM", "BuyerF", "Opa", "Student", "Tourist", "Porter", "Elder", "Kelin", "Aka" }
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
            // «Детальные машины»: микровэн «Карвон» (основной), хэтч «Шаҳар», седан «Ипак» — модели и rig.json из car_kit.py
            car.Model = AssetDatabase.LoadAssetAtPath<GameObject>(Props + "SM_Car_Van.fbx");
            car.Rig = AssetDatabase.LoadAssetAtPath<TextAsset>(Props + "SM_Car_Van.rig.json");
            car.ExtraModels = new[] { "Hatch", "Sedan" }.Select(n => AssetDatabase.LoadAssetAtPath<GameObject>(Props + $"SM_Car_{n}.fbx")).ToArray();
            car.ExtraRigs = new[] { "Hatch", "Sedan" }.Select(n => AssetDatabase.LoadAssetAtPath<TextAsset>(Props + $"SM_Car_{n}.rig.json")).ToArray();
            car.Glass = CarGlass();
            if (!car.Model || !car.Rig || car.ExtraModels.Any(m => !m)) Debug.LogError("[RidingLab] нет моделей SM_Car_*.fbx / rig.json");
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
            // графика по ТЗ: тонированное стекло с премультиплицированной альфой — отражение неба и блик солнца
            // остаются яркими, а сквозь стекло виден салон (раньше прозрачное стекло было почти невидимым)
            var c = new Color(0.22f, 0.3f, 0.34f, 0.42f);
            m.SetColor("_BaseColor", c);
            m.SetFloat("_Surface", 1f);
            m.SetFloat("_Blend", 1f);
            m.SetFloat("_Smoothness", 0.95f);
            m.SetFloat("_SpecularHighlights", 1f);
            m.SetFloat("_EnvironmentReflections", 1f);
            m.EnableKeyword("_ALPHAPREMULTIPLY_ON");
            m.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.One);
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
            MakeCar("CarHatch", "Hatch");
            MakeCar("CarSedan", "Sedan");
            Make<CameraComfort>("Comfort");
            Make<WalkFeel>("Walk");
            Make<ControlFeel>("Controls");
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
            a.MinivanModel = AssetDatabase.LoadAssetAtPath<GameObject>(Props + "SM_Car_Van.fbx");
            a.MinivanRig = AssetDatabase.LoadAssetAtPath<TextAsset>(Props + "SM_Car_Van.rig.json");
            a.CarGlass = CarGlass();
            a.ArbaModel = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Art/Models/Environment/Props/SM_Arba_Cart.fbx");
            a.HatchModel = AssetDatabase.LoadAssetAtPath<GameObject>(Props + "SM_Car_Hatch.fbx");
            a.HatchRig = AssetDatabase.LoadAssetAtPath<TextAsset>(Props + "SM_Car_Hatch.rig.json");
            a.SedanModel = AssetDatabase.LoadAssetAtPath<GameObject>(Props + "SM_Car_Sedan.fbx");
            a.SedanRig = AssetDatabase.LoadAssetAtPath<TextAsset>(Props + "SM_Car_Sedan.rig.json");
            a.MelonRind = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Project/Art/Materials/Palette/M_PAL_MelonNet.mat");
            a.MelonFlesh = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Project/Art/Materials/Palette/M_PAL_MelonYellow.mat");
            a.LampGlow = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Project/Art/Materials/Palette/M_PAL_BulbGlow.mat");
            const string env = "Assets/_Project/Art/Models/Environment/Props/", pal = "Assets/_Project/Art/Materials/Palette/";
            a.BroomModel = AssetDatabase.LoadAssetAtPath<GameObject>(env + "SM_Broom.fbx");
            a.BucketModel = AssetDatabase.LoadAssetAtPath<GameObject>(env + "SM_Bucket.fbx");
            a.HayModel = AssetDatabase.LoadAssetAtPath<GameObject>(env + "SM_Hay.fbx");
            a.LeafMat = AssetDatabase.LoadAssetAtPath<Material>(pal + "M_PAL_LeafBright.mat");
            a.LeafMat2 = AssetDatabase.LoadAssetAtPath<Material>(pal + "M_PAL_Marigold.mat");
            a.WaterMat = AssetDatabase.LoadAssetAtPath<Material>(pal + "M_PAL_AryqWater.mat");
            EditorUtility.SetDirty(a);
            AssetDatabase.SaveAssets();
        }

        /// <summary>Пресет машины со значениями модели (хэтч лёгкий и вёрткий, седан тяжёлый и быстрый).</summary>
        static void MakeCar(string name, string model)
        {
            string path = $"{FeelFolder}/{name}.asset";
            if (AssetDatabase.LoadAssetAtPath<CarFeel>(path)) return;
            var f = ScriptableObject.CreateInstance<CarFeel>();
            f.ApplyPreset(model);
            AssetDatabase.CreateAsset(f, path);
        }

        static void Make<T>(string name) where T : ScriptableObject
        {
            string path = $"{FeelFolder}/{name}.asset";
            if (AssetDatabase.LoadAssetAtPath<T>(path)) return;
            AssetDatabase.CreateAsset(ScriptableObject.CreateInstance<T>(), path);
        }
    }
}
