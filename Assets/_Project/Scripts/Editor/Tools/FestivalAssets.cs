using System.Collections.Generic;
using Posht.App;
using UnityEditor;
using UnityEngine;

namespace Posht.EditorTools.Tools
{
    /// <summary>
    /// То, без чего праздники в сборке ломаются молча: модели танцоров, жениха и невесты (Resources/Festival/FestivalProps) и контроллер
    /// анимаций людей. Зовётся перед каждой сборкой — обычной и трейлерной. Batch: -executeMethod Posht.EditorTools.Tools.FestivalAssets.Ensure
    /// </summary>
    public static class FestivalAssets
    {
        const string Folder = "Assets/_Project/Resources/Festival", AssetPath = Folder + "/FestivalProps.asset";
        const string CharacterModels = "Assets/_Project/Art/Models/Characters/SK_{0}.fbx";
        /// <summary>Праздничный состав (generate_characters.CAST): без покупок в руках.</summary>
        static readonly string[] Cast = { "Raqqosa1", "Raqqosa2", "Raqqosa3", "Yigit1", "KelinOq", "Kuyov" };

        [MenuItem("Tools/Posht/Festival/Ensure Cast")]
        public static void Ensure() { EnsureAnimator(); EnsureCast(); WearAssets.Ensure(); }

        static void EnsureCast()
        {
            var cast = new List<GameObject>();
            foreach (var n in Cast)
            {
                var m = AssetDatabase.LoadAssetAtPath<GameObject>(string.Format(CharacterModels, n));
                if (m) cast.Add(m); else Debug.LogError($"[Festival] нет модели {n}: BlenderScripts/export_assets.py -- cast");
            }
            var p = AssetDatabase.LoadAssetAtPath<FestivalProps>(AssetPath);
            if (p && p.cast != null && System.Linq.Enumerable.SequenceEqual(p.cast, cast)) return;
            if (!p)
            {
                if (!AssetDatabase.IsValidFolder(Folder)) AssetDatabase.CreateFolder("Assets/_Project/Resources", "Festival");
                p = ScriptableObject.CreateInstance<FestivalProps>(); AssetDatabase.CreateAsset(p, AssetPath);
            }
            p.cast = cast.ToArray(); EditorUtility.SetDirty(p); AssetDatabase.SaveAssets();
            Debug.Log($"[Festival] праздничный состав: {cast.Count} из {Cast.Length}");
        }

        /// <summary>
        /// Контроллер анимаций людей — производный (его собирает CharacterAnimatorBuilder) и в git не обновляется, поэтому в свежей
        /// копии он может быть старым: без «сидит», «танцует», «торгуется» гости стоят на дастархане, а на свадьбе никто не танцует.
        /// Перед сборкой проверяем и при нужде собираем заново.
        /// </summary>
        static void EnsureAnimator()
        {
            var ac = AssetDatabase.LoadAssetAtPath<UnityEditor.Animations.AnimatorController>(Generators.CharacterAnimatorBuilder.ControllerPath);
            if (ac && System.Array.Exists(ac.parameters, x => x.name == "Sitting") && System.Array.Exists(ac.parameters, x => x.name == "Dancing")) return;
            ac = Generators.CharacterAnimatorBuilder.Build();
            Debug.Log($"[Festival] контроллер людей собран заново: {(ac ? ac.parameters.Length : 0)} параметров");
        }
    }
}
