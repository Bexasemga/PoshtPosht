using System.Collections.Generic;
using Unity.Collections;
using UnityEditor;
using UnityEngine;

namespace Posht.EditorTools.Generators
{
    /// <summary>
    /// След предмета на земле: где он её касается или низко нависает. Нужен контактным теням: по одному габариту беседка
    /// на столбах, зонт или ворота давали чёрный прямоугольник во всю свою площадь.
    /// Сетка в осях предмета, в клетке — самая низкая поверхность над землёй. Касание (до 0.3 м) и всё, что окружено
    /// стенками, — полная тень; нависание слабеет к 1.4 м; навес выше тени не даёт. Занятые клетки режутся на
    /// прямоугольники: сплошная тумба — один, беседка — по одному на столб. Плоское полотно (ковёр, подстилка) следа не
    /// оставляет — только то, что на нём стоит.
    /// </summary>
    public sealed class FootprintTracer
    {
        const float Touch = 0.3f, Reach = 1.4f, Sheet = 0.05f;

        public struct Part { public Vector2 Center, Half; public float Weight; }

        /// <summary>Средняя сила тени по габариту: 1 — сплошная тумба, около 0 — навес на столбах.</summary>
        public float Dense { get; private set; }
        /// <summary>Прямоугольники следа в осях кадра (x, z) от начала предмета.</summary>
        public readonly List<Part> Parts = new();

        float[] _w;
        int[] _sum;                 // интегральная картинка занятых клеток
        int _nx, _nz;
        Vector2 _min, _cell;

        static readonly Dictionary<(Mesh, string), FootprintTracer> Cache = new();
        public static void ClearCache() => Cache.Clear();

        /// <summary>toFrame — из координат меша в оси пятна (без сдвига). Одинаковые предметы считаются один раз.</summary>
        public static FootprintTracer Trace(Mesh mesh, Matrix4x4 toFrame)
        {
            string key = $"{toFrame.m00:0.00} {toFrame.m01:0.00} {toFrame.m02:0.00} {toFrame.m10:0.00} {toFrame.m11:0.00} {toFrame.m12:0.00} {toFrame.m20:0.00} {toFrame.m21:0.00} {toFrame.m22:0.00}";
            if (!Cache.TryGetValue((mesh, key), out var f)) { Cache[(mesh, key)] = f = new FootprintTracer(); f.Run(mesh, toFrame); }
            return f;
        }

        void Run(Mesh mesh, Matrix4x4 m)
        {
            using var data = MeshUtility.AcquireReadOnlyMeshData(mesh);      // читает и меши без Read/Write
            var md = data[0];
            if (md.vertexCount == 0) return;
            var raw = new NativeArray<Vector3>(md.vertexCount, Allocator.Temp);
            md.GetVertices(raw);
            var p = new Vector3[raw.Length];
            Vector3 lo = Vector3.one * 1e9f, hi = -lo;
            for (int i = 0; i < p.Length; i++) { p[i] = m.MultiplyPoint3x4(raw[i]); lo = Vector3.Min(lo, p[i]); hi = Vector3.Max(hi, p[i]); }
            raw.Dispose();
            var size = Vector3.Max(hi - lo, Vector3.one * 0.02f);
            float cell = Mathf.Clamp(Mathf.Max(size.x, size.z) / 48f, 0.06f, 0.25f);
            _nx = Mathf.Clamp(Mathf.CeilToInt(size.x / cell), 1, 200); _nz = Mathf.Clamp(Mathf.CeilToInt(size.z / cell), 1, 200);
            _min = new Vector2(lo.x, lo.z); _cell = new Vector2(size.x / _nx, size.z / _nz);

            float[] low = new float[_nx * _nz], top = new float[_nx * _nz];
            System.Array.Fill(low, 1e9f);
            for (int s = 0; s < md.subMeshCount; s++)
            {
                var sub = md.GetSubMesh(s);
                if (sub.topology != MeshTopology.Triangles || sub.indexCount == 0) continue;
                var idx = new NativeArray<int>(sub.indexCount, Allocator.Temp);
                md.GetIndices(idx, s);
                for (int i = 0; i + 2 < idx.Length; i += 3) Splat(low, top, p[idx[i]], p[idx[i + 1]], p[idx[i + 2]], lo.y, cell);
                idx.Dispose();
            }

            _w = new float[low.Length];
            for (int i = 0; i < low.Length; i++) _w[i] = top[i] < Sheet ? 0f : 1f - Mathf.Clamp01((low[i] - Touch) / (Reach - Touch));
            FillInside();
            float sum = 0f;
            foreach (var w in _w) sum += w;
            Dense = sum / _w.Length;

            _sum = new int[(_nx + 1) * (_nz + 1)];
            for (int z = 0; z < _nz; z++)
                for (int x = 0; x < _nx; x++)
                    _sum[(z + 1) * (_nx + 1) + x + 1] = _sum[z * (_nx + 1) + x + 1] + _sum[(z + 1) * (_nx + 1) + x] - _sum[z * (_nx + 1) + x] + (_w[z * _nx + x] >= 0.4f ? 1 : 0);
            Split(new RectInt(0, 0, _nx, _nz), 0);
        }

        void Splat(float[] low, float[] top, Vector3 a, Vector3 b, Vector3 c, float ground, float cell)
        {
            if (Mathf.Min(a.y, Mathf.Min(b.y, c.y)) - ground > Reach) return;
            float edge = Mathf.Max(Flat(a - b), Mathf.Max(Flat(b - c), Flat(c - a)));
            int k = Mathf.Clamp(Mathf.CeilToInt(edge / (cell * 0.7f)), 1, 160);
            Vector3 u = (b - a) / k, v = (c - a) / k;
            for (int i = 0; i <= k; i++)
                for (int j = 0; j <= k - i; j++)
                {
                    var q = a + u * i + v * j;
                    int x = Mathf.Clamp((int)((q.x - _min.x) / _cell.x), 0, _nx - 1), z = Mathf.Clamp((int)((q.z - _min.y) / _cell.y), 0, _nz - 1);
                    int at = z * _nx + x;
                    low[at] = Mathf.Min(low[at], q.y - ground);
                    top[at] = Mathf.Max(top[at], q.y - ground);
                }
        }

        static float Flat(Vector3 d) => Mathf.Sqrt(d.x * d.x + d.z * d.z);

        /// <summary>Клетки, до которых нельзя дойти снаружи, — под полом дома или внутри тумбы: полная тень.</summary>
        void FillInside()
        {
            var seen = new bool[_w.Length];
            var queue = new Queue<int>();
            void Visit(int x, int z)
            {
                if (x < 0 || z < 0 || x >= _nx || z >= _nz) return;
                int i = z * _nx + x;
                if (seen[i] || _w[i] >= 1f) return;
                seen[i] = true; queue.Enqueue(i);
            }
            for (int x = 0; x < _nx; x++) { Visit(x, 0); Visit(x, _nz - 1); }
            for (int z = 0; z < _nz; z++) { Visit(0, z); Visit(_nx - 1, z); }
            while (queue.Count > 0)
            {
                int i = queue.Dequeue(), x = i % _nx, z = i / _nx;
                Visit(x - 1, z); Visit(x + 1, z); Visit(x, z - 1); Visit(x, z + 1);
            }
            for (int i = 0; i < _w.Length; i++) if (!seen[i]) _w[i] = 1f;
        }

        int Count(int x0, int z0, int x1, int z1)
        {
            int n = _nx + 1;
            return _sum[z1 * n + x1] - _sum[z0 * n + x1] - _sum[z1 * n + x0] + _sum[z0 * n + x0];
        }

        /// <summary>Обжать прямоугольник до занятых клеток; пустой — false.</summary>
        bool Shrink(ref RectInt r)
        {
            int x0 = r.xMin, x1 = r.xMax, z0 = r.yMin, z1 = r.yMax;
            if (Count(x0, z0, x1, z1) == 0) return false;
            while (Count(x0, z0, x0 + 1, z1) == 0) x0++;
            while (Count(x1 - 1, z0, x1, z1) == 0) x1--;
            while (Count(x0, z0, x1, z0 + 1) == 0) z0++;
            while (Count(x0, z1 - 1, x1, z1) == 0) z1--;
            r = new RectInt(x0, z0, x1 - x0, z1 - z0);
            return true;
        }

        void Split(RectInt r, int depth)
        {
            if (!Shrink(ref r)) return;
            int area = r.width * r.height, best = int.MaxValue;
            RectInt left = default, right = default;
            if (Count(r.xMin, r.yMin, r.xMax, r.yMax) < area * 0.55f && depth < 8 && Mathf.Max(r.width, r.height) > 2)
                for (int axis = 0; axis < 2; axis++)
                    for (int c = 1; c < (axis == 0 ? r.width : r.height); c++)
                    {
                        var a = axis == 0 ? new RectInt(r.xMin, r.yMin, c, r.height) : new RectInt(r.xMin, r.yMin, r.width, c);
                        var b = axis == 0 ? new RectInt(r.xMin + c, r.yMin, r.width - c, r.height) : new RectInt(r.xMin, r.yMin + c, r.width, r.height - c);
                        int s = (Shrink(ref a) ? a.width * a.height : 0) + (Shrink(ref b) ? b.width * b.height : 0);
                        if (s < best) { best = s; left = a; right = b; }
                    }
            if (best < area * 0.92f) { Split(left, depth + 1); Split(right, depth + 1); return; }
            float w = 0f;
            for (int z = r.yMin; z < r.yMax; z++) for (int x = r.xMin; x < r.xMax; x++) w += _w[z * _nx + x];
            Parts.Add(new Part
            {
                Center = _min + Vector2.Scale(_cell, new Vector2(r.xMin + r.xMax, r.yMin + r.yMax) * 0.5f),
                Half = Vector2.Scale(_cell, new Vector2(r.width, r.height)) * 0.5f, Weight = w / area,
            });
        }
    }
}
