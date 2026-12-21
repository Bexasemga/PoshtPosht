using System.IO;
using Posht.App;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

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

        public static void BuildMacBatch()
        {
            BuildReport report = null;
            try
            {
                EnsureProps();
                report = DesktopBuilder.BuildMac();
            }
            finally { RemoveProps(); }
            EditorApplication.Exit(report != null && report.summary.result == BuildResult.Succeeded ? 0 : 1);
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
            EditorUtility.SetDirty(props);
            AssetDatabase.SaveAssets();
            Debug.Log($"[TrailerBuild] Resources/Trailer: мёд {(props.honeyCounter ? "есть" : "НЕТ — " + HoneyModel)}");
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
