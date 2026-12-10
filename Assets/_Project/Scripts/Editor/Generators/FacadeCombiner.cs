using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Posht.EditorTools.Generators
{
    /// <summary>
    /// Фаза 1 (производительность): модули фасада одного дома (окна, балконы, витрины, карниз, крышный декор —
    /// ~20 объектов с LOD0/LOD1 каждый) склеиваются в один меш на уровень LOD и один LODGroup на дом.
    /// Было ~1070 модулей = ~1070 draw calls в основном проходе и столько же в тенях, стало 55 домов.
    /// Почему не статический батчинг: он копирует ВСЕ ~4200 объектов сцены (261 МБ мешей, APK 116 МБ — этап 11),
    /// а здесь копии только фасадов: ~350 тыс. вершин ≈ 22 МБ. Дистанции смены LOD и отсечения — как у модулей.
    /// Меши — ассеты в <see cref="Folder"/>, перезаписываются с сохранением GUID (генератор перезапускаемый).
    /// </summary>
    public static class FacadeCombiner
    {
        public const string Folder = "Assets/_Project/Art/Generated/Facades";

        public static int Combine(Transform house)
        {
            var groups = house.GetComponentsInChildren<LODGroup>(true).Where(g => g.transform != house).ToArray();
            if (groups.Length == 0) return 0;
            // дистанции модулей: переход/отсечение в долях высоты экрана относительно размера модуля
            var first = groups[0].GetLODs();
            float moduleSize = groups.Average(g => g.size);
            float h1 = first.Length > 1 ? first[0].screenRelativeTransitionHeight : 0.05f;
            float hCull = first[first.Length - 1].screenRelativeTransitionHeight;

            var lodRenderers = new List<Renderer>();
            for (int level = 0; level < 2; level++)
            {
                var byMat = new Dictionary<Material, List<CombineInstance>>();
                foreach (var g in groups)
                {
                    var lods = g.GetLODs();
                    var lod = lods[Mathf.Min(level, lods.Length - 1)];
                    foreach (var r in lod.renderers)
                    {
                        if (r is not MeshRenderer mr || !mr.TryGetComponent<MeshFilter>(out var mf) || !mf.sharedMesh) continue;
                        var mats = mr.sharedMaterials;
                        for (int s = 0; s < mf.sharedMesh.subMeshCount; s++)
                        {
                            var m = mats[Mathf.Min(s, mats.Length - 1)];
                            if (!byMat.TryGetValue(m, out var list)) byMat[m] = list = new List<CombineInstance>();
                            list.Add(new CombineInstance { mesh = mf.sharedMesh, subMeshIndex = s, transform = house.worldToLocalMatrix * mr.localToWorldMatrix });
                        }
                    }
                }
                if (byMat.Count == 0) continue;

                // сначала склеиваем по материалу, затем — в один меш с подмешем на материал
                var parts = new List<CombineInstance>();
                var temps = new List<Mesh>();
                foreach (var kv in byMat)
                {
                    var part = new Mesh { indexFormat = IndexFormat.UInt32 };
                    part.CombineMeshes(kv.Value.ToArray(), true, true);
                    temps.Add(part);
                    parts.Add(new CombineInstance { mesh = part, transform = Matrix4x4.identity });
                }
                var mesh = LoadOrCreate($"{Folder}/{Sanitize(house.name)}_LOD{level}.asset");
                mesh.Clear();
                mesh.indexFormat = parts.Sum(p => p.mesh.vertexCount) > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16;
                mesh.CombineMeshes(parts.ToArray(), false, false);
                mesh.RecalculateBounds();
                EditorUtility.SetDirty(mesh);
                foreach (var t in temps) Object.DestroyImmediate(t);

                var go = new GameObject($"Facade_LOD{level}", typeof(MeshFilter), typeof(MeshRenderer));
                go.transform.SetParent(house, false);
                go.GetComponent<MeshFilter>().sharedMesh = mesh;
                var mr2 = go.GetComponent<MeshRenderer>();
                mr2.sharedMaterials = byMat.Keys.ToArray();
                mr2.shadowCastingMode = ShadowCastingMode.On;
                lodRenderers.Add(mr2);
            }

            int removed = groups.Length;
            foreach (var g in groups) Object.DestroyImmediate(g.gameObject);

            var lg = house.gameObject.AddComponent<LODGroup>();
            lg.fadeMode = LODFadeMode.CrossFade;
            lg.animateCrossFading = true;
            lg.SetLODs(lodRenderers.Select(r => new LOD(0, new[] { r })).ToArray());
            lg.RecalculateBounds();
            float k = lg.size / Mathf.Max(0.01f, moduleSize); // дом больше модуля в k раз — переходы при той же дистанции
            var arr = lg.GetLODs();
            if (arr.Length == 2)
            {
                arr[1].screenRelativeTransitionHeight = Mathf.Clamp(hCull * k, 0.001f, 0.5f);
                arr[0].screenRelativeTransitionHeight = Mathf.Clamp(h1 * k, arr[1].screenRelativeTransitionHeight + 0.01f, 0.95f);
            }
            else arr[0].screenRelativeTransitionHeight = Mathf.Clamp(hCull * k, 0.001f, 0.5f);
            lg.SetLODs(arr);
            return removed;
        }

        static Mesh LoadOrCreate(string path)
        {
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (mesh) return mesh;
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            mesh = new Mesh();
            AssetDatabase.CreateAsset(mesh, path);
            return mesh;
        }

        static string Sanitize(string s) => string.Concat(s.Select(c => char.IsLetterOrDigit(c) || c == '_' || c == '-' ? c : '_'));
    }
}
