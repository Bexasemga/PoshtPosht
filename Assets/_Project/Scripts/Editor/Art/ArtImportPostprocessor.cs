using UnityEditor;
using UnityEngine;

namespace Posht.EditorTools.Art
{
    /// <summary>
    /// Единые настройки импорта моделей из Blender (Assets/_Project/Art/Models/**.fbx):
    /// метры без пересчёта осей (оси приводятся при экспорте), без камер/света, материалы — общая палитра M_PAL_*,
    /// персонажи (Characters/) — Humanoid, прилавки и окружение — UV2 для запечённого света.
    /// </summary>
    public class ArtImportPostprocessor : AssetPostprocessor
    {
        const string ModelsRoot = "Assets/_Project/Art/Models/";

        bool IsOurs => assetPath.StartsWith(ModelsRoot) && assetPath.EndsWith(".fbx", System.StringComparison.OrdinalIgnoreCase);

        void OnPreprocessModel()
        {
            if (!IsOurs) return;
            var mi = (ModelImporter)assetImporter;
            mi.globalScale = 1f;
            mi.useFileScale = true;
            mi.bakeAxisConversion = false;
            mi.importCameras = false;
            mi.importLights = false;
            mi.importVisibility = false;
            mi.importBlendShapes = assetPath.Contains("/Characters/") && !IsAnimFile;   // мимика (FaceAnimator)
            mi.isReadable = false;
            mi.meshCompression = ModelImporterMeshCompression.Off;
            mi.importNormals = ModelImporterNormals.Import;
            mi.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
            mi.materialName = ModelImporterMaterialName.BasedOnMaterialName;
            mi.materialSearch = ModelImporterMaterialSearch.Local;

            bool character = assetPath.Contains("/Characters/");
            bool staticEnv = assetPath.Contains("/Stalls/") || assetPath.Contains("/Environment/");
            mi.importAnimation = IsAnimFile; // клипы — только из Characters/Anims/A_*.fbx
            if (character)
            {
                mi.animationType = ModelImporterAnimationType.Human;
                mi.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            }
            else
            {
                // сезонная одежда — со скиннингом, но без своего аватара: кости берёт у человека (App/SeasonWear)
                mi.animationType = assetPath.Contains("/Wear/WN_") ? ModelImporterAnimationType.Generic : ModelImporterAnimationType.None;
            }
            // дома East — без UV2: свет статики берётся из зондов (APV), вторая развёртка только раздувает вершины
            mi.generateSecondaryUV = staticEnv && !assetPath.Contains("/Environment/East/") && !assetPath.Contains("/SM_Far_");   // у SM_Far_ второй UV свой — номера комнат
        }

        bool IsAnimFile => assetPath.Contains("/Characters/Anims/");

        /// <summary>Клипы, которые не зацикливаются (разовые действия).</summary>
        public static readonly string[] OneShotClips = { "PickUp", "Greet", "Refuse" };

        /// <summary>
        /// A_Walk.fbx -> один клип "Walk": цикл (кроме разовых), анимации «на месте» — поворот/высота/позиция корня
        /// запекаются в позу (скорость и поворот задаёт геймплей).
        /// </summary>
        void OnPreprocessAnimation()
        {
            if (!IsOurs || !IsAnimFile) return;
            var mi = (ModelImporter)assetImporter;
            var defaults = mi.defaultClipAnimations;
            if (defaults == null || defaults.Length == 0) return;
            string name = System.IO.Path.GetFileNameWithoutExtension(assetPath);
            if (name.StartsWith("A_")) name = name.Substring(2);
            var c = defaults[0];
            c.name = name;
            c.loopTime = System.Array.IndexOf(OneShotClips, name) < 0;
            c.loopPose = c.loopTime;
            c.lockRootRotation = true;
            c.lockRootHeightY = true;
            c.lockRootPositionXZ = true;
            c.keepOriginalOrientation = true;
            c.keepOriginalPositionY = true;
            c.keepOriginalPositionXZ = true;
            mi.clipAnimations = new[] { c };
        }

        /// <summary>Материал "PAL_x" из FBX -> общий "M_PAL_x". Палитра должна существовать до импорта (Build Palette Materials).</summary>
        Material OnAssignMaterialModel(Material material, Renderer renderer)
        {
            if (!IsOurs || material == null) return null;
            string name = material.name;
            if (name.StartsWith("TEX_"))
            {
                var tex = AssetDatabase.LoadAssetAtPath<Material>(TexturedMaterials.PathFor(name.Substring(4)));
                if (tex == null) Debug.LogWarning($"[ArtImport] {assetPath}: нет {name} — запустите Build Palette Materials (текстуры в Art/Textures/Tex)");
                return tex;
            }
            if (!name.StartsWith("PAL_")) return null;
            if (name == "PAL_Atlas" && assetPath.Contains("/Characters/SK_"))
            {
                var people = AssetDatabase.LoadAssetAtPath<Material>(PaletteMaterials.PeoplePath);   // живая кожа
                if (people) return people;
            }
            var shared = AssetDatabase.LoadAssetAtPath<Material>(PaletteMaterials.PathFor(name.Substring(4)));
            if (shared == null) Debug.LogWarning($"[ArtImport] {assetPath}: нет материала палитры для {name} — запустите Build Palette Materials");
            return shared;
        }

        /// <summary>
        /// Пороги LOD (доля высоты экрана) по семействам. Последний порог — отсечение;
        /// купол не отсекается никогда (0), мелкие фасадные детали исчезают раньше всех.
        /// </summary>
        void OnPostprocessModel(GameObject root)
        {
            if (!IsOurs) return;
            if (assetPath.Contains("/Characters/SK_"))
            {
                var face = root.AddComponent<Posht.Gameplay.NPC.FaceAnimator>();
                string who = System.IO.Path.GetFileNameWithoutExtension(assetPath).Substring(3);
                face.walkStyle = who is "SaidAka" or "Elder" or "ElderWhite" or "Granny" or "Granny2" or "Opa" ? 1f
                    : who is "Kelin" or "BuyerF" or "YoungWoman" or "Vendor2" ? 2f : 0f;
                face.warmth = who is "Restaurateur" or "Businessman" or "Porter" or "Worker" or "Smith" ? 0.05f : who is "Girl" or "Boy" or "Boy2" or "Dorvoz" or "Kelin" or "SaidAka" ? 0.45f : 0.25f;
            }
            var group = root.GetComponent<LODGroup>();
            if (group == null) return;
            float[] h = assetPath.Contains("/Characters/") ? new[] { 0.22f, 0.07f, 0.01f }
                : assetPath.Contains("SM_ChorsuDome") ? new[] { 0.35f, 0.12f, 0f }
                : assetPath.Contains("/Facades/") ? new[] { 0.05f, 0.012f }
                : assetPath.Contains("/Trees/") ? new[] { 0.2f, 0.06f, 0.008f }
                : assetPath.Contains("/Stalls/SM_Stall_") ? new[] { 0.3f, 0.1f, 0.012f }
                : assetPath.Contains("/Stalls/SM_HallCounter_") || assetPath.Contains("/Stalls/SM_GalleryCounter_") ? new[] { 0.1f, 0.012f }
                : assetPath.Contains("/Stalls/SM_Prop_") ? new[] { 0.15f, 0.02f }
                : assetPath.Contains("/Environment/Props/") ? new[] { 0.12f, 0.02f, 0.006f }
                // дома: полная модель до ~70 м, средняя до ~150 м, дальше силуэт с окнами (раньше полная держалась до 145 м, а LOD2 не включался)
                : assetPath.Contains("/Environment/East/") ? new[] { 0.3f, 0.14f, 0f }
                : assetPath.Contains("/Environment/") ? new[] { 0.15f, 0f }
                : null;
            if (h == null) return;
            var lods = group.GetLODs();
            for (int i = 0; i < lods.Length; i++)
                lods[i].screenRelativeTransitionHeight = h[Mathf.Min(i, h.Length - 1)] * (i < h.Length ? 1f : 0.5f);
            // пороги должны строго убывать
            for (int i = 1; i < lods.Length; i++)
                if (lods[i].screenRelativeTransitionHeight >= lods[i - 1].screenRelativeTransitionHeight)
                    lods[i].screenRelativeTransitionHeight = lods[i - 1].screenRelativeTransitionHeight * 0.5f;
            group.SetLODs(lods);
            // 21.12: без перекрёстного растворения — шейдер Textured дизерит объект в зоне перехода и даёт «шум» на столах
            if (assetPath.Contains("/Stalls/")) group.fadeMode = LODFadeMode.None;
        }
    }
}
