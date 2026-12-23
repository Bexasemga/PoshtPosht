using System.IO;
using Posht.App;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Posht.EditorTools.Tools
{
    /// <summary>
    /// Сборка Mac для трейлера (-trailer dome): на время сборки кладёт в Resources/Trailer/TrailerProps ссылки на модели,
    /// которых нет в сценах (медовый прилавок), после сборки удаляет — обычные сборки игры их не тащат.
    /// Batch: -executeMethod Posht.EditorTools.Tools.TrailerBuild.BuildMacBatch
    /// </summary>
    public static class TrailerBuild
    {
        const string Folder = "Assets/_Project/Resources/Trailer";
        const string AssetPath = Folder + "/TrailerProps.asset";
        const string HoneyModel = "Assets/_Project/Art/Models/Stalls/SM_HallCounter_Honey_W30.fbx";
        const string CharacterModels = "Assets/_Project/Art/Models/Characters/SK_{0}.fbx";
        /// <summary>Праздничный состав (generate_characters.CAST): танцовщицы, жених и невеста без покупок в руках.</summary>
        static readonly string[] Cast = { "Raqqosa1", "Raqqosa2", "Raqqosa3", "Yigit1", "KelinOq", "Kuyov" };
        const string DofProfile = "Assets/_Project/Data/Graphics/VP_KeepDepthOfField.asset";

        public static void BuildMacBatch()
        {
            BuildReport report = null;
            try
            {
                EnsureDepthOfField();
                EnsureAnimator();
                EnsureProps();
                report = DesktopBuilder.BuildMac();
            }
            finally { RemoveProps(); }
            EditorApplication.Exit(report != null && report.summary.result == BuildResult.Succeeded ? 0 : 1);
        }

        /// <summary>
        /// Контроллер анимаций людей — производный (его собирает CharacterAnimatorBuilder) и в git не обновляется, поэтому в свежей
        /// копии он может быть старым: без «сидит», «танцует», «торгуется» гости стоят на дастархане, а на свадьбе никто не танцует.
        /// Перед сборкой проверяем и при нужде собираем заново.
        /// </summary>
        public static void EnsureAnimator()
        {
            var ac = AssetDatabase.LoadAssetAtPath<UnityEditor.Animations.AnimatorController>(Generators.CharacterAnimatorBuilder.ControllerPath);
            if (ac && System.Array.Exists(ac.parameters, x => x.name == "Sitting") && System.Array.Exists(ac.parameters, x => x.name == "Dancing")) return;
            ac = Generators.CharacterAnimatorBuilder.Build();
            Debug.Log($"[TrailerBuild] контроллер людей собран заново: {(ac ? ac.parameters.Length : 0)} параметров");
        }

        /// <summary>
        /// Постоянный профиль с глубиной резкости. Размытие фона включает только код (PhotoMode, TalkFocus, TrailerLook), а URP
        /// при сборке смотрит на профили в проекте: нет ни одного с DepthOfField — оба шейдера размытия вырезаются, и в собранной
        /// игре не работают ни «Размытие фона» в фоторежиме, ни фокус в разговоре (нашли 22.12.2026). Профиль нигде не подключён.
        /// </summary>
        [MenuItem("Tools/Posht/Graphics/Keep Depth Of Field In Builds")]
        public static void EnsureDepthOfField()
        {
            if (AssetDatabase.LoadAssetAtPath<VolumeProfile>(DofProfile)) return;
            if (!AssetDatabase.IsValidFolder("Assets/_Project/Data/Graphics")) AssetDatabase.CreateFolder("Assets/_Project/Data", "Graphics");
            var profile = ScriptableObject.CreateInstance<VolumeProfile>();
            AssetDatabase.CreateAsset(profile, DofProfile);
            var dof = profile.Add<DepthOfField>(true);
            dof.name = nameof(DepthOfField);
            dof.mode.Override(DepthOfFieldMode.Bokeh);
            AssetDatabase.AddObjectToAsset(dof, profile);
            EditorUtility.SetDirty(profile);
            AssetDatabase.SaveAssets();
            Debug.Log("[TrailerBuild] профиль глубины резкости создан: " + DofProfile);
        }

        [MenuItem("Tools/Posht/Trailer/Create Props (Resources)")]
        public static void EnsureProps()
        {
            if (!AssetDatabase.IsValidFolder(Folder)) AssetDatabase.CreateFolder("Assets/_Project/Resources", "Trailer");
            var props = AssetDatabase.LoadAssetAtPath<TrailerProps>(AssetPath);
            if (!props)
            {
                props = ScriptableObject.CreateInstance<TrailerProps>();
                AssetDatabase.CreateAsset(props, AssetPath);
            }
            props.honeyCounter = AssetDatabase.LoadAssetAtPath<GameObject>(HoneyModel);
            var cast = new System.Collections.Generic.List<GameObject>();
            foreach (var n in Cast)
            {
                var m = AssetDatabase.LoadAssetAtPath<GameObject>(string.Format(CharacterModels, n));
                if (m) cast.Add(m); else Debug.LogWarning($"[TrailerBuild] нет модели {n}: BlenderScripts/export_assets.py -- cast");
            }
            props.cast = cast.ToArray();
            EditorUtility.SetDirty(props);
            AssetDatabase.SaveAssets();
            Debug.Log($"[TrailerBuild] Resources/Trailer: мёд {(props.honeyCounter ? "есть" : "НЕТ — " + HoneyModel)}, праздничный состав {props.cast.Length} из {Cast.Length}");
        }

        [MenuItem("Tools/Posht/Trailer/Remove Props (Resources)")]
        public static void RemoveProps()
        {
            if (AssetDatabase.IsValidFolder(Folder)) AssetDatabase.DeleteAsset(Folder);
            if (File.Exists(Folder + ".meta")) File.Delete(Folder + ".meta");
            AssetDatabase.Refresh();
        }
    }
}
