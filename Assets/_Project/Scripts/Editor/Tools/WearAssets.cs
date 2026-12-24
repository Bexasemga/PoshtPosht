using System.Collections.Generic;
using System.IO;
using System.Linq;
using Posht.App;
using UnityEditor;
using UnityEngine;

namespace Posht.EditorTools.Tools
{
    /// <summary>
    /// Собирает Resources/Wear/SeasonWearSet из моделей Art/Models/Wear (generate_wear.py). Зовётся из GenerateAll и перед сборкой.
    /// Batch: -executeMethod Posht.EditorTools.Tools.WearAssets.Ensure
    /// </summary>
    public static class WearAssets
    {
        const string Models = "Assets/_Project/Art/Models/Wear", Folder = "Assets/_Project/Resources/Wear", AssetPath = Folder + "/SeasonWearSet.asset";

        [MenuItem("Tools/Posht/Wear/Ensure Season Wear")]
        public static void Ensure()
        {
            var items = new List<SeasonWearSet.Item>();
            foreach (var path in Directory.GetFiles(Models, "WN_*.fbx").OrderBy(p => p, System.StringComparer.Ordinal))
            {
                var go = AssetDatabase.LoadAssetAtPath<GameObject>(path.Replace('\\', '/'));
                if (!go) { Debug.LogError("[Wear] не читается " + path); continue; }
                var it = new SeasonWearSet.Item { who = Path.GetFileNameWithoutExtension(path).Substring(3) };
                foreach (var r in go.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                {
                    var bones = r.bones.Select(b => b ? b.name : "").ToArray();
                    if (r.name.EndsWith("Winter_LOD0")) { it.winter = r.sharedMesh; it.winterBones = bones; it.winterMats = r.sharedMaterials; }
                    else if (r.name.EndsWith("Winter_LOD1")) { it.winterFar = r.sharedMesh; it.winterFarBones = bones; it.winterFarMats = r.sharedMaterials; }
                    else if (r.name.EndsWith("Summer")) { it.summer = r.sharedMesh; it.summerBones = bones; it.summerMats = r.sharedMaterials; }
                }
                if (!it.winter || !it.winterFar) { Debug.LogError("[Wear] нет зимней одежды в " + path); continue; }
                items.Add(it);
            }
            if (!AssetDatabase.IsValidFolder(Folder)) AssetDatabase.CreateFolder("Assets/_Project/Resources", "Wear");
            var set = AssetDatabase.LoadAssetAtPath<SeasonWearSet>(AssetPath);
            if (!set) { set = ScriptableObject.CreateInstance<SeasonWearSet>(); AssetDatabase.CreateAsset(set, AssetPath); }
            set.items = items.ToArray();
            set.umbrellaSun = AssetDatabase.LoadAssetAtPath<GameObject>(Models + "/SM_Umbrella_Sun.fbx");
            set.umbrellaRain = AssetDatabase.LoadAssetAtPath<GameObject>(Models + "/SM_Umbrella_Rain.fbx");
            EditorUtility.SetDirty(set); AssetDatabase.SaveAssetIfDirty(set);
            Debug.Log($"[Wear] одежда для {items.Count} человек, шляп {items.Count(i => i.summer)}, зонты {(set.umbrellaSun && set.umbrellaRain ? "есть" : "НЕТ")}");
        }
    }
}
