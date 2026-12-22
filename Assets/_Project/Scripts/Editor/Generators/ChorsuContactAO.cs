using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Posht.Core;

namespace Posht.EditorTools.Generators
{
    /// <summary>
    /// Контактные тени (2026-12-22): под каждым предметом, стоящим на поверхности, кладём мягкое тёмное пятно по его
    /// габариту. Все пятна — один меш без коллайдера (<c>[ContactAO]</c>), шейдер <c>Posht/ContactAO</c>. Дополняет пробы
    /// света и SSAO: контакт колонны/прилавка/ящика с полом читается всегда, днём и ночью.
    /// Запускать ДО <c>StallChunkCombiner</c> (иначе прилавки слиты в куски по 10 м и габариты теряются).
    /// Стоящим считается предмет, под низом которого в пределах 0.2 м есть горизонтальная поверхность Environment.
    /// </summary>
    public static class ChorsuContactAO
    {
        public const string RootName = "[ContactAO]";
        const string MeshPath = "Assets/_Project/Scenes/Chorsu/ContactAO.asset";
        const string MatPath = "Assets/_Project/Art/Materials/M_ContactAO.mat";

        [MenuItem("Tools/Posht/Contact AO/Build in open scene")]
        static void Menu() { Debug.Log("[ContactAO] " + Build()); }

        /// <summary>Batch: открыть Chorsu, собрать пятна, сохранить сцену.</summary>
        public static void BuildBatch()
        {
            EditorSceneManager.OpenScene(ChorsuSceneGenerator.ChorsuScenePath, OpenSceneMode.Single);
            Debug.Log("[ContactAO] " + Build());
            EditorSceneManager.SaveOpenScenes();
            AssetDatabase.SaveAssets();
        }

        public static void Diag()
        {
            EditorSceneManager.OpenScene(ChorsuSceneGenerator.ChorsuScenePath, OpenSceneMode.Single);
            var go = GameObject.Find(RootName);
            if (!go) { Debug.Log("[ContactAO-diag] нет объекта"); return; }
            var r = go.GetComponent<MeshRenderer>(); var mf = go.GetComponent<MeshFilter>();
            Debug.Log($"[ContactAO-diag] active={go.activeInHierarchy} layer={go.layer} enabled={r.enabled} shader={(r.sharedMaterial ? (r.sharedMaterial.shader ? r.sharedMaterial.shader.name : "null") : "nomat")} supported={(r.sharedMaterial && r.sharedMaterial.shader ? r.sharedMaterial.shader.isSupported : false)} verts={mf.sharedMesh.vertexCount} bounds={r.bounds} queue={r.sharedMaterial.renderQueue} color={r.sharedMaterial.GetColor("_Color")} pos={go.transform.position}");
            var v = mf.sharedMesh.vertices; Debug.Log($"[ContactAO-diag] v0={v[0]} v1={v[1]} ymin={System.Linq.Enumerable.Min(v, x => x.y)} ymax={System.Linq.Enumerable.Max(v, x => x.y)}");
        }

        static bool IsTree(string n) => n.Contains("Tree_") || n.Contains("Flora_") || n.Contains("Bush_");

        struct Quad { public Vector3 c; public Vector2 half; public Vector2 inner; public float a; }

        public static string Build()
        {
            var old = GameObject.Find(RootName);
            if (old) Object.DestroyImmediate(old);
            Physics.SyncTransforms();

            int mask = 1 << ProjectLayers.Environment;
            var quads = new List<Quad>();
            int seen = 0, noSupport = 0, tooBig = 0, tooSmall = 0;
            foreach (var mr in Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Exclude))
            {
                if (!mr.enabled || !mr.gameObject.activeInHierarchy) continue;
                if (mr.gameObject.layer != ProjectLayers.Environment) continue;
                var m = mr.sharedMaterial;
                if (!m || !m.shader || m.renderQueue >= 2450) continue;      // прозрачное, стёкла, пятна света
                var n = mr.name;
                if (n.StartsWith("Ground") || n.Contains("Floor") || n.Contains("Road") || n.Contains("Street")) continue;
                var b = mr.bounds;
                seen++;
                if (n.Contains("Pergola_") || n.Contains("Kukeldash") || n.Contains("Mosque")) continue;
                if (n.Contains("Lamp_") || n.Contains("StreetLamp") || n.Contains("UtilityPole") || n.Contains("RoadSign"))   // столб: пятно у основания, не под плафоном
                {
                    if (!n.EndsWith("_LOD0")) continue;
                    var foot = mr.transform.position;
                    b = new Bounds(new Vector3(foot.x, b.center.y, foot.z), new Vector3(0.5f, b.size.y, 0.5f));
                }
                if (IsTree(n))   // дерево стоит на стволе: пятно по стволу, а не чёрный квадрат на всю крону
                {
                    if (!n.EndsWith("_LOD0")) continue;
                    var foot = mr.transform.position;
                    b = new Bounds(new Vector3(foot.x, b.center.y, foot.z), new Vector3(0.7f, b.size.y, 0.7f));
                }
                if (b.size.y < 0.15f) { tooSmall++; continue; }              // плоские накладки (разметка, лужи)
                if (b.size.x > 9f || b.size.z > 9f) { tooBig++; continue; }  // пол, стены, купол
                if (b.size.x * b.size.z < 0.04f) { tooSmall++; continue; }

                // опора: горизонтальная поверхность сразу под низом, не он сам
                var origin = new Vector3(b.center.x, b.min.y + 0.05f, b.center.z);
                var hits = Physics.RaycastAll(origin, Vector3.down, 0.3f, mask, QueryTriggerInteraction.Ignore);
                RaycastHit? best = null;
                foreach (var h in hits)
                {
                    if (h.collider.transform.IsChildOf(mr.transform) || mr.transform.IsChildOf(h.collider.transform)) continue;
                    if (h.normal.y < 0.9f) continue;
                    if (best == null || h.distance < best.Value.distance) best = h;
                }
                if (best == null) { noSupport++; continue; }

                float pad = Mathf.Clamp(0.25f + 0.1f * b.size.y, 0.3f, 0.6f);
                float tall = Mathf.Clamp01(b.size.y / 1.2f);
                quads.Add(new Quad
                {
                    c = new Vector3(b.center.x, best.Value.point.y + 0.02f, b.center.z),
                    half = new Vector2(b.extents.x + pad, b.extents.z + pad),
                    inner = new Vector2(b.extents.x / (b.extents.x + pad), b.extents.z / (b.extents.z + pad)),
                    a = Mathf.Lerp(0.5f, 0.75f, tall),
                });
            }

            // дубли: части одного предмета дают почти совпадающие пятна
            var kept = new List<Quad>();
            foreach (var q in quads)
            {
                bool dup = false;
                foreach (var k in kept)
                    if (Mathf.Abs(k.c.x - q.c.x) < 0.15f && Mathf.Abs(k.c.z - q.c.z) < 0.15f && Mathf.Abs(k.c.y - q.c.y) < 0.2f
                        && Mathf.Abs(k.half.x - q.half.x) < 0.3f && Mathf.Abs(k.half.y - q.half.y) < 0.3f) { dup = true; break; }
                if (!dup) kept.Add(q);
            }
            if (kept.Count > 12000) kept.RemoveRange(12000, kept.Count - 12000);

            var verts = new List<Vector3>(kept.Count * 4);
            var uvs = new List<Vector2>(kept.Count * 4);
            var cols = new List<Color>(kept.Count * 4);
            var tris = new List<int>(kept.Count * 6);
            foreach (var q in kept)
            {
                int i0 = verts.Count;
                verts.Add(q.c + new Vector3(-q.half.x, 0, -q.half.y)); uvs.Add(new Vector2(-1, -1));
                verts.Add(q.c + new Vector3(-q.half.x, 0, q.half.y)); uvs.Add(new Vector2(-1, 1));
                verts.Add(q.c + new Vector3(q.half.x, 0, q.half.y)); uvs.Add(new Vector2(1, 1));
                verts.Add(q.c + new Vector3(q.half.x, 0, -q.half.y)); uvs.Add(new Vector2(1, -1));
                for (int k = 0; k < 4; k++) cols.Add(new Color(q.inner.x, q.inner.y, 0, q.a));
                tris.AddRange(new[] { i0, i0 + 1, i0 + 2, i0, i0 + 2, i0 + 3 });
            }

            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(MeshPath);
            bool isNew = !mesh;
            if (isNew) mesh = new Mesh { name = "ContactAO" };
            mesh.Clear();
            mesh.indexFormat = IndexFormat.UInt32;
            mesh.SetVertices(verts); mesh.SetUVs(0, uvs); mesh.SetColors(cols); mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();
            if (isNew) AssetDatabase.CreateAsset(mesh, MeshPath); else EditorUtility.SetDirty(mesh);

            var mat = AssetDatabase.LoadAssetAtPath<Material>(MatPath);
            if (!mat)
            {
                mat = new Material(Shader.Find("Posht/ContactAO")) { name = "M_ContactAO" };
                AssetDatabase.CreateAsset(mat, MatPath);
            }

            mat.shader = Shader.Find("Posht/ContactAO");
            mat.SetColor("_Color", new Color(0.07f, 0.05f, 0.04f, 1f));
            mat.SetFloat("_Strength", 1f);
            EditorUtility.SetDirty(mat);

            var go = new GameObject(RootName);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false;
            r.lightProbeUsage = LightProbeUsage.Off; r.reflectionProbeUsage = ReflectionProbeUsage.Off;
            r.allowOcclusionWhenDynamic = false;
            GameObjectUtility.SetStaticEditorFlags(go, 0);
            return $"пятен {kept.Count} (рассмотрено {seen}, без опоры {noSupport}, крупных {tooBig}, мелких {tooSmall}, дублей {quads.Count - kept.Count})";
        }
    }
}
