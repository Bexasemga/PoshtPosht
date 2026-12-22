using System.Linq;
using System.Text;
using Posht.EditorTools.Generators;
using Posht.Gameplay.World;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Posht.EditorTools.Tools
{
    /// <summary>
    /// Карта свободных мест базара текстом (клетка 3 м): # — занято, r — зона уважения, " — газон, w — путь людей, . — свободно.
    /// Печатается в лог и нужна, чтобы новые места не ставить «по памяти».
    /// </summary>
    public static class FreeSpaceMap
    {
        public static void PrintBatch()
        {
            EditorSceneManager.OpenScene("Assets/_Project/Scenes/Chorsu.unity");
            Physics.SyncTransforms();
            const int half = 126, step = 3;
            int n = half * 2 / step;
            var g = new char[n, n];
            for (int i = 0; i < n; i++) for (int j = 0; j < n; j++)
            {
                float x = -half + (i + 0.5f) * step, z = -half + (j + 0.5f) * step;
                g[i, j] = ChorsuGroundPlan.Lawn(x, z) > 0 ? '"' : '.';
                var cs = Physics.OverlapBox(new Vector3(x, 1.4f, z), new Vector3(1.5f, 1.2f, 1.5f), Quaternion.identity, ~0, QueryTriggerInteraction.Collide);
                if (cs.Any(c => c.GetComponentInParent<RespectZone>())) g[i, j] = 'r';
                if (cs.Any(c => !c.isTrigger)) g[i, j] = '#';
            }
            foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsInactive.Include))
            {
                var b = r.bounds;
                if (b.size.y < 0.3f || b.size.x > 14 || b.size.z > 14 || b.min.y > 2.5f || b.max.y < 0.2f) continue;
                for (float x = b.min.x; x <= b.max.x + 0.01f; x += 1f) for (float z = b.min.z; z <= b.max.z + 0.01f; z += 1f)
                {
                    int i = Mathf.FloorToInt((x + half) / step), j = Mathf.FloorToInt((z + half) / step);
                    if (i >= 0 && j >= 0 && i < n && j < n && g[i, j] != 'r') g[i, j] = '#';
                }
            }
            var sb = new StringBuilder("FREEMAP\n");
            sb.Append("       "); for (int i = 0; i < n; i++) sb.Append(i % 10 == 0 ? $"{-half + i * step,-10}" : ""); sb.Append('\n');
            for (int j = n - 1; j >= 0; j--)
            {
                sb.Append($"{-half + j * step,5}  ");
                for (int i = 0; i < n; i++) sb.Append(g[i, j]);
                sb.Append('\n');
            }
            Debug.Log(sb.ToString());
        }
    }
}
