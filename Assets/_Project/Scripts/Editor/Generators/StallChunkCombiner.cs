using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Posht.EditorTools.Generators
{
    /// <summary>
    /// Ночь Ф9, п.3 (телефоны): дальние прилавки склеиваются кусками по сетке <see cref="Cell"/> м.
    /// Было: каждый прилавок — свой LODGroup (LOD0/LOD1/LOD2), ~230 дальних LOD2 в кадре = ~230 draw calls + столько же в тенях.
    /// Стало: прилавок рисует себя сам только до дистанции «стыка» (порог <see cref="HandOff"/> доли экрана), дальше —
    /// общий меш куска (LOD2 всех прилавков клетки, один материал палитры → один вызов), без тени.
    /// Стык: кусок включается на ~радиус клетки РАНЬШЕ, чем гаснут его прилавки, — дыр нет, а в полосе перекрытия рисуются
    /// одинаковые меши LOD2 в одном месте (не мерцают, как мерцали бы LOD1 поверх LOD2).
    /// Почему не статический батчинг — см. GraphicsProfilesBuilder.DisableStaticBatching (261 МБ копий мешей).
    /// Здесь копируются только LOD2 (~400 треуг. на прилавок). Меши — ассеты в <see cref="Folder"/> с сохранением GUID.
    /// </summary>
    public static class StallChunkCombiner
    {
        public const string Folder = "Assets/_Project/Art/Generated/StallChunks";
        /// <summary>Сторона клетки, м: меньше — меньше полоса перекрытия, больше — меньше вызовов.</summary>
        public const float Cell = 10f;
        /// <summary>Доля высоты экрана, ниже которой прилавок отдаёт себя куску (у прилавков LOD2 начинается с 0.1).</summary>
        public const float HandOff = 0.06f;
        /// <summary>2·tan(FOV/2) при FOV ≈ 60° — пересчёт доли экрана в дистанцию для оценки полосы перекрытия.</summary>
        const float FovK = 1.155f;

        public struct Result { public int Stalls, Chunks, Triangles; public override string ToString() => $"прилавков {Stalls} → кусков {Chunks}, треуг. в кусках {Triangles}"; }

        public static Result Combine(Transform market)
        {
            var res = new Result();
            if (!market) return res;
            Directory.CreateDirectory(Folder);
            var groups = market.GetComponentsInChildren<LODGroup>(true)
                .Where(g => g.name.StartsWith("SM_Stall_") && g.lodCount >= 3).ToList();
            var cells = new Dictionary<Vector2Int, List<LODGroup>>();
            foreach (var g in groups)
            {
                var p = g.transform.position;
                var key = new Vector2Int(Mathf.FloorToInt(p.x / Cell), Mathf.FloorToInt(p.z / Cell));
                if (!cells.TryGetValue(key, out var list)) cells[key] = list = new List<LODGroup>();
                list.Add(g);
            }

            var root = new GameObject("Stall_FarChunks").transform;
            root.SetParent(market, false);
            var used = new HashSet<string>();
            foreach (var kv in cells.OrderBy(k => k.Key.x).ThenBy(k => k.Key.y))
            {
                var list = kv.Value;
                if (list.Count < 2) continue; // одиночке склеивать не с кем
                // центр клетки по прилавкам; меш — в локальных координатах куска
                var center = list.Aggregate(Vector3.zero, (a, g) => a + g.transform.position) / list.Count;
                var go = new GameObject($"StallFar_{kv.Key.x}_{kv.Key.y}", typeof(MeshFilter), typeof(MeshRenderer));
                go.transform.SetParent(root, false);
                go.transform.position = center;
                var toLocal = go.transform.worldToLocalMatrix;

                var byMat = new Dictionary<Material, List<CombineInstance>>();
                float stallSize = 0f, cullH = 0f;
                var lastRenderers = new List<Renderer>();
                foreach (var g in list)
                {
                    var lods = g.GetLODs();
                    var last = lods[lods.Length - 1];
                    cullH += last.screenRelativeTransitionHeight;
                    stallSize += g.size;
                    foreach (var r in last.renderers)
                    {
                        if (r is not MeshRenderer mr || !mr.TryGetComponent<MeshFilter>(out var mf) || !mf.sharedMesh) continue;
                        var mats = mr.sharedMaterials;
                        for (int s = 0; s < mf.sharedMesh.subMeshCount; s++)
                        {
                            var m = mats[Mathf.Min(s, mats.Length - 1)];
                            if (!m) continue;
                            if (!byMat.TryGetValue(m, out var l)) byMat[m] = l = new List<CombineInstance>();
                            l.Add(new CombineInstance { mesh = mf.sharedMesh, subMeshIndex = s, transform = toLocal * mr.localToWorldMatrix });
                        }
                        lastRenderers.Add(r);
                    }
                }
                if (byMat.Count == 0) { Object.DestroyImmediate(go); continue; }
                stallSize /= list.Count; cullH /= list.Count;

                var parts = new List<CombineInstance>();
                var temps = new List<Mesh>();
                foreach (var m in byMat)
                {
                    var part = new Mesh { indexFormat = IndexFormat.UInt32 };
                    part.CombineMeshes(m.Value.ToArray(), true, true);
                    temps.Add(part);
                    parts.Add(new CombineInstance { mesh = part, transform = Matrix4x4.identity });
                }
                string name = go.name;
                used.Add(name + ".asset");
                var mesh = LoadOrCreate($"{Folder}/{name}.asset");
                mesh.Clear();
                mesh.indexFormat = parts.Sum(p => p.mesh.vertexCount) > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16;
                mesh.CombineMeshes(parts.ToArray(), false, false);
                mesh.RecalculateBounds();
                EditorUtility.SetDirty(mesh);
                foreach (var t in temps) Object.DestroyImmediate(t);
                go.GetComponent<MeshFilter>().sharedMesh = mesh;
                var cr = go.GetComponent<MeshRenderer>();
                cr.sharedMaterials = byMat.Keys.ToArray();
                cr.shadowCastingMode = ShadowCastingMode.Off; // далеко: тени дальних прилавков не видны, а проход теней дорогой
                cr.receiveShadows = true;
                res.Triangles += mesh.triangles.Length / 3;

                // прилавки: без LOD2 — гаснут на пороге HandOff (был порог LOD1→LOD2 = 0.1, теперь LOD1 тянется до 0.06,
                // а LOD2 остаётся только в куске). Рендереры LOD2 убираем — иначе рисовались бы всегда, вне LODGroup.
                foreach (var g in list)
                {
                    var lods = g.GetLODs();
                    var keep = lods.Take(lods.Length - 1).ToArray();
                    keep[keep.Length - 1].screenRelativeTransitionHeight = Mathf.Min(HandOff, keep.Length > 1 ? keep[keep.Length - 2].screenRelativeTransitionHeight * 0.9f : HandOff);
                    g.SetLODs(keep);
                }
                foreach (var r in lastRenderers) if (r) Object.DestroyImmediate(r);

                // кусок: LOD0 — пусто (вблизи рисуют прилавки), LOD1 — склеенный меш, дальше — отсечение как у прилавков.
                // Дистанции: прилавок гаснет на D = size/(HandOff·K); кусок включается на D − радиус клетки.
                var lg = go.AddComponent<LODGroup>();
                lg.fadeMode = LODFadeMode.None;
                lg.SetLODs(new[] { new LOD(0.5f, new Renderer[0]), new LOD(0.01f, new Renderer[] { cr }) });
                lg.RecalculateBounds();
                float chunkSize = Mathf.Max(lg.size, stallSize);
                float radius = Cell * 0.75f;
                float dHand = stallSize / (HandOff * FovK);
                float dOn = Mathf.Max(dHand - radius, dHand * 0.5f);
                float dCull = stallSize / (Mathf.Max(cullH, 0.001f) * FovK) + radius;
                float hOn = Mathf.Clamp(chunkSize / (dOn * FovK), 0.002f, 0.95f);
                float hCull = Mathf.Clamp(chunkSize / (dCull * FovK), 0.0005f, hOn * 0.9f);
                lg.SetLODs(new[] { new LOD(hOn, new Renderer[0]), new LOD(hCull, new Renderer[] { cr }) });
                GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccludeeStatic);
                res.Stalls += list.Count;
                res.Chunks++;
            }

            // устаревшие меши кусков (раскладка рядов поменялась) — удалить
            foreach (var f in Directory.GetFiles(Folder, "*.asset"))
                if (!used.Contains(Path.GetFileName(f))) AssetDatabase.DeleteAsset(f.Replace('\\', '/'));
            return res;
        }

        static Mesh LoadOrCreate(string path)
        {
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (mesh) return mesh;
            mesh = new Mesh();
            AssetDatabase.CreateAsset(mesh, path);
            return mesh;
        }
    }
}
