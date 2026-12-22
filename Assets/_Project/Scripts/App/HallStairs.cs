using System.Collections.Generic;
using Posht.Core;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering;

namespace Posht.App
{
    /// <summary>
    /// Спуски в подвал под залом (2026-12-22). Проём прорезан и в полу зала, и в асфальте, но его закрывала плоскость дальней
    /// земли (Backdrop_Ground, −3 см, без коллайдера), а сверху лежал пандус платформы: вместо ступеней был виден гладкий
    /// бурый щит, и игрок проваливался в него по пояс. Здесь проёмы открыты: вырез в дальней земле, северный и южный пандусы
    /// убраны (они вели в яму; на платформу поднимаются с запада и востока), торец закрыт мраморным бортиком, ступени и верх
    /// стенок облицованы камнем, лампы-кубики, висевшие под бывшей «крышкой», убраны и из картинки, и из коллайдера.
    /// Размеры проёма — как StairHalfWidth/StairZ0/StairZ1 в ChorsuGreyboxBuilder и STAIR_* в generate_hall.py.
    /// </summary>
    public static class HallStairs
    {
        const float HalfW = 1.5f, Z0 = 9f, Z1 = 14.2f;        // полуширина проёма, верхняя ступень и дальний от центра край
        const int Steps = 20;
        const float Rise = 0.17f;                             // высота ступени (generate_basement.stairs)
        const float Slab = 0.55f;                             // толщина перекрытия над коридором подвала
        const float KerbW = 0.24f, KerbH = 1f;                // бортик по длинным сторонам (модель зала)
        const float Cut = 30f;                                // полразмера выреза в дальней земле: весь под полом зала
        const string CutName = "Backdrop_Ground_Cut";
        static readonly (int layer, float tile) Marble = (3, 2f), Travertine = (8, 1.2f), DarkTile = (2, 1.2f);   // слои группы Arch (posht_tex.py)

        /// <summary>Открыть оба спуска. Повторный вызов ничего не меняет.</summary>
        public static void Open()
        {
            bool cut = CutBackdrop();
            var root = new GameObject("[HallStairs]").transform;
            int ramps = 0;
            foreach (var name in new[] { "Center_Ramp_0", "Center_Ramp_180" })
            {
                var r = GameObject.Find(name);
                if (!r) continue;
                r.SetActive(false);
                ramps++;
                NoWalk(root, r.transform.position.z);
            }
            var mat = StoneMaterial();
            if (mat && cut) { Stone(root, mat, 1f); Stone(root, mat, -1f); }
            int bulbs = 0;
            if (cut)
                try { bulbs = DropBulbs(); }
                catch (System.Exception e) { Debug.LogWarning($"[HallStairs] меш подвала не прочитать с видеокарты, лампы-кубики остались: {e.Message}"); }
            // лампа стояла под «крышкой» у самых верхних ступеней и пережигала их — опускаем вдоль лестницы: тёплый свет идёт снизу
            var lamps = GameObject.Find("Basement_Lights");
            if (cut && lamps)
                foreach (Transform l in lamps.transform)
                    if (l.name == "StairLamp") l.position = new Vector3(0f, -1.35f, Mathf.Sign(l.position.z) * 12.6f);
            Debug.Log($"[HallStairs] дальняя земля {(cut ? "вырезана" : "не найдена")}, пандусов убрано {ramps}, камень {(mat ? "есть" : "нет материала")}, граней висячих ламп убрано {bulbs}");
        }

        /// <summary>Плоскость Unity 10×10 с тем же шагом сетки (туман считается по вершинам), но с дырой посередине.</summary>
        static bool CutBackdrop()
        {
            var go = GameObject.Find("Backdrop_Ground");
            if (!go || !go.TryGetComponent<MeshFilter>(out var mf)) return false;
            if (mf.sharedMesh && mf.sharedMesh.name == CutName) return true;
            float h = Cut / Mathf.Max(1f, go.transform.lossyScale.x);
            var line = new List<float>();
            for (int i = -5; i <= 5; i++) if (Mathf.Abs(i) > h) line.Add(i);
            line.Add(-h); line.Add(h); line.Sort();
            var v = new List<Vector3>(); var uv = new List<Vector2>(); var n = new List<Vector3>(); var tan = new List<Vector4>(); var tri = new List<int>();
            foreach (float z in line)
                foreach (float x in line)
                {
                    v.Add(new Vector3(x, 0f, z)); uv.Add(new Vector2(0.5f - x / 10f, 0.5f - z / 10f));
                    n.Add(Vector3.up); tan.Add(new Vector4(-1f, 0f, 0f, -1f));
                }
            int w = line.Count;
            for (int j = 0; j + 1 < w; j++)
                for (int i = 0; i + 1 < w; i++)
                {
                    if (line[i] >= -h && line[i + 1] <= h && line[j] >= -h && line[j + 1] <= h) continue;
                    int a = j * w + i, b = a + 1, c = a + w, d = c + 1;
                    tri.AddRange(new[] { a, c, b, b, c, d });
                }
            var m = new Mesh { name = CutName };
            m.SetVertices(v); m.SetUVs(0, uv); m.SetNormals(n); m.SetTangents(tan); m.SetTriangles(tri, 0);
            m.RecalculateBounds();
            mf.sharedMesh = m;
            return true;
        }

        /// <summary>Сетка путей запечена вместе с пандусом: закрываем это место, чтобы прохожие не шли по воздуху.</summary>
        static void NoWalk(Transform root, float z)
        {
            var go = new GameObject("Stair_NoWalk");
            go.transform.SetParent(root, false);
            go.transform.position = new Vector3(0f, 0.4f, z);
            var o = go.AddComponent<NavMeshObstacle>();
            o.shape = NavMeshObstacleShape.Box;
            o.size = new Vector3(3.4f, 1.6f, 3.6f);
            o.carving = true;
        }

        static Material StoneMaterial()
        {
            var hall = GameObject.Find("SM_ChorsuHall_LOD0");
            if (!hall || !hall.TryGetComponent<MeshRenderer>(out var r)) return null;
            foreach (var m in r.sharedMaterials) if (m && m.shader && m.shader.name == "Posht/Textured") return m;
            return null;
        }

        /// <summary>Торцевой бортик, облицовка верха стенок, порог и каменные ступени одного спуска; sgn — север (+1) или юг.</summary>
        static void Stone(Transform root, Material mat, float sgn)
        {
            float w = 2f * (HalfW + KerbW), z = Z1 + KerbW / 2f, run = (Z1 - Z0) / Steps;
            var go = new GameObject("Stair_Stone") { layer = ProjectLayers.Environment };
            go.transform.SetParent(root, false);
            var b = new Boxes();
            Vector3 At(float x, float y, float zz) => new(x, y, sgn * zz);
            b.Add(At(0f, KerbH / 2f, z), new Vector3(w, KerbH, KerbW), Marble);
            b.Add(At(0f, 1.04f, Z1 + 0.16f), new Vector3(w + 0.06f, 0.07f, 0.22f), Marble);                      // плита сверху: встык с боковыми
            // верх стенок колодца: там в одной плоскости лежали срез асфальта и плитка подвала
            float deep = Slab + 0.01f;
            foreach (float sx in new[] { -1f, 1f }) b.Add(At(sx * (HalfW - 0.006f), -deep / 2f, (Z0 + Z1) / 2f), new Vector3(0.012f, deep, Z1 - Z0), Marble);
            b.Add(At(0f, -deep / 2f, Z1 - 0.006f), new Vector3(2f * HalfW, deep, 0.012f), Marble);
            b.Add(At(0f, 0.035f - 0.1025f, Z0 - 0.04f), new Vector3(2f * HalfW, 0.205f, 0.13f), Marble);         // порог у верхней ступени
            for (int k = 0; k < Steps; k++)
            {
                float y = -Rise * (k + 1), za = Z0 + run * k;
                b.Add(At(0f, y - 0.013f, za + run / 2f + 0.01f), new Vector3(2f * HalfW - 0.03f, 0.05f, run + 0.02f), Travertine);   // проступь с выпуском
                b.Add(At(0f, y + Rise / 2f, za + 0.005f), new Vector3(2f * HalfW - 0.03f, Rise, 0.012f), Marble);                    // подступёнок
                b.Add(At(0f, y + 0.0135f, za + run - 0.012f), new Vector3(2f * HalfW - 0.3f, 0.003f, 0.035f), DarkTile);            // тёмная полоса у края: ступени читаются сверху
            }
            go.AddComponent<MeshFilter>().sharedMesh = b.Build("Stair_Stone");
            go.AddComponent<MeshRenderer>().sharedMaterial = mat;
            var c = go.AddComponent<BoxCollider>();
            c.center = At(0f, KerbH / 2f, z); c.size = new Vector3(w, KerbH, KerbW);
        }

        /// <summary>
        /// Кубики-лампы над ступенями (generate_basement.stairs: x 0, y −0.9) висели под «крышкой», в открытом проёме они парят.
        /// Меш подвала в сборке не читается процессором — берём его буферы с видеокарты и собираем копию без этих граней.
        /// </summary>
        static int DropBulbs()
        {
            var go = GameObject.Find("SM_ChorsuBasement");
            var mf = go ? go.GetComponentInChildren<MeshFilter>() : null;
            var src = mf ? mf.sharedMesh : null;
            if (!src || src.GetVertexAttributeFormat(VertexAttribute.Position) != VertexAttributeFormat.Float32) return 0;
            const MeshUpdateFlags Raw = MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices | MeshUpdateFlags.DontNotifyMeshUsers;
            var dst = new Mesh { name = src.name + "_Open" };
            dst.SetVertexBufferParams(src.vertexCount, src.GetVertexAttributes());
            int ps = src.GetVertexAttributeStream(VertexAttribute.Position), po = src.GetVertexAttributeOffset(VertexAttribute.Position), stride = 0;
            byte[] pos = null;
            for (int s = 0; s < src.vertexBufferCount; s++)
            {
                using var vb = src.GetVertexBuffer(s);
                var data = new byte[vb.count * vb.stride];
                vb.GetData(data);
                dst.SetVertexBufferData(data, 0, 0, data.Length, s, Raw);
                if (s == ps) { pos = data; stride = vb.stride; }
            }
            int[] index;
            using (var ib = src.GetIndexBuffer())
            {
                index = new int[ib.count];
                if (src.indexFormat == IndexFormat.UInt16) { var d = new ushort[ib.count]; ib.GetData(d); for (int i = 0; i < d.Length; i++) index[i] = d[i]; }
                else ib.GetData(index);
            }
            int dropped = 0;
            for (int s = 0; s < src.subMeshCount; s++)
            {
                var sm = src.GetSubMesh(s);
                for (int i = sm.indexStart; i + 2 < sm.indexStart + sm.indexCount; i += 3)
                {
                    bool bulb = true;
                    for (int k = 0; k < 3 && bulb; k++)
                    {
                        int o = (index[i + k] + sm.baseVertex) * stride + po;
                        float x = System.BitConverter.ToSingle(pos, o), y = System.BitConverter.ToSingle(pos, o + 4), z = Mathf.Abs(System.BitConverter.ToSingle(pos, o + 8));
                        bulb = Mathf.Abs(x) < 0.09f && Mathf.Abs(y + 0.9f) < 0.06f && z > Z0 && z < Z1 + 0.75f;
                    }
                    if (!bulb) continue;
                    index[i + 1] = index[i + 2] = index[i];
                    dropped++;
                }
            }
            if (dropped == 0) { Object.Destroy(dst); return 0; }
            dst.SetIndexBufferParams(index.Length, IndexFormat.UInt32);
            dst.SetIndexBufferData(index, 0, 0, index.Length, Raw);
            dst.subMeshCount = src.subMeshCount;
            for (int s = 0; s < src.subMeshCount; s++) dst.SetSubMesh(s, src.GetSubMesh(s), Raw);
            dst.bounds = src.bounds;
            if (mf.TryGetComponent<MeshCollider>(out var mc)) mc.sharedMesh = dst;
            mf.sharedMesh = dst;
            return dropped;
        }

        /// <summary>Коробки из камня по мировой сетке: UV кодирует слой массива так же, как модели зала (Posht/Textured).</summary>
        sealed class Boxes
        {
            readonly List<Vector3> _v = new(), _n = new(); readonly List<Vector4> _t = new(); readonly List<Vector2> _uv = new(); readonly List<int> _i = new();

            (int layer, float tile) _tex;

            public void Add(Vector3 c, Vector3 s, (int layer, float tile) tex)
            {
                _tex = tex;
                var e = s / 2f;
                Face(c + new Vector3(0, e.y, 0), Vector3.right * e.x, Vector3.forward * e.z, Vector3.up);
                Face(c + new Vector3(0, 0, e.z), Vector3.right * e.x, Vector3.up * e.y, Vector3.forward);
                Face(c - new Vector3(0, 0, e.z), Vector3.right * e.x, Vector3.up * e.y, Vector3.back);
                Face(c + new Vector3(e.x, 0, 0), Vector3.forward * e.z, Vector3.up * e.y, Vector3.right);
                Face(c - new Vector3(e.x, 0, 0), Vector3.forward * e.z, Vector3.up * e.y, Vector3.left);
            }

            void Face(Vector3 c, Vector3 a, Vector3 b, Vector3 n)
            {
                int k = _v.Count;
                var t = a.normalized; var up = b.normalized;
                float w = Mathf.Sign(Vector3.Dot(Vector3.Cross(n, t), up));
                foreach (var p in new[] { c - a - b, c + a - b, c + a + b, c - a + b })
                {
                    _v.Add(p); _n.Add(n); _t.Add(new Vector4(t.x, t.y, t.z, w));
                    _uv.Add(new Vector2(Vector3.Dot(p, t) / _tex.tile + 32f + 64f * _tex.layer, Vector3.Dot(p, up) / _tex.tile + 32f));
                }
                bool cw = Vector3.Dot(Vector3.Cross(a, b), n) > 0f;                     // Unity: лицевая сторона — по часовой стрелке
                _i.AddRange(cw ? new[] { k, k + 1, k + 2, k, k + 2, k + 3 } : new[] { k, k + 2, k + 1, k, k + 3, k + 2 });
            }

            public Mesh Build(string name)
            {
                var m = new Mesh { name = name };
                m.SetVertices(_v); m.SetNormals(_n); m.SetTangents(_t); m.SetUVs(0, _uv); m.SetTriangles(_i, 0);
                m.RecalculateBounds();
                return m;
            }
        }
    }
}
