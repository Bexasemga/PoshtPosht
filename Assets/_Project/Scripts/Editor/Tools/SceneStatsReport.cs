using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Posht.EditorTools.Tools
{
    /// <summary>Отчёт по сцене Chorsu для оптимизации: рендереры, меши, материалы, LOD, static — по группам верхнего уровня.</summary>
    public static class SceneStatsReport
    {
        [MenuItem("Tools/Posht/Report Scene Stats")]
        public static void Menu() => Debug.Log(Build());

        public static void RunBatch()
        {
            EditorSceneManager.OpenScene(Generators.ChorsuSceneGenerator.ChorsuScenePath);
            Debug.Log(Build());
        }

        public static string Build()
        {
            var sb = new StringBuilder("[SceneStats]\n");
            var all = Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None).Where(r => r.enabled && r.gameObject.activeInHierarchy).ToArray();
            sb.AppendLine($"Рендереров: {all.Length}, мешей: {all.OfType<MeshRenderer>().Select(r => r.GetComponent<MeshFilter>()?.sharedMesh).Distinct().Count()}, " +
                          $"материалов: {all.SelectMany(r => r.sharedMaterials).Distinct().Count()}, LODGroup: {Object.FindObjectsByType<LODGroup>(FindObjectsSortMode.None).Length}, " +
                          $"static: {all.Count(r => GameObjectUtility.GetStaticEditorFlags(r.gameObject).HasFlag(StaticEditorFlags.BatchingStatic))}");
            foreach (var g in all.GroupBy(r => Path(r.transform, 2)).OrderByDescending(g => g.Count()).Take(25))
            {
                var meshes = g.OfType<MeshRenderer>().Select(r => r.GetComponent<MeshFilter>()?.sharedMesh).Where(m => m).ToArray();
                sb.AppendLine($"  {g.Key}: {g.Count()} рендереров, {meshes.Distinct().Count()} мешей, {g.SelectMany(r => r.sharedMaterials).Distinct().Count()} мат., " +
                              $"tris {meshes.Sum(m => (long)m.triangles.Length / 3):N0}, static {g.Count(r => GameObjectUtility.GetStaticEditorFlags(r.gameObject).HasFlag(StaticEditorFlags.BatchingStatic))}");
            }
            return sb.ToString();
        }

        static string Path(Transform t, int depth)
        {
            var chain = new System.Collections.Generic.List<string>();
            for (var x = t; x; x = x.parent) chain.Insert(0, x.name);
            return string.Join("/", chain.Take(depth));
        }
    }
}
