using System.Collections.Generic;
using UnityEngine;

namespace Posht.App
{
    /// <summary>Куски разбитой дыни и лужица мякоти — меши из кода: изогнутая долька (корка снаружи, мякоть внутри) и неровная клякса с семечками.</summary>
    static class MelonShards
    {
        static readonly Mesh[] _shards = new Mesh[4];
        static Mesh _splat, _seed;

        /// <summary>Долька длиной ~1 (масштабируется), подмеши: 0 — корка, 1 — мякоть.</summary>
        public static Mesh Shard(int k)
        {
            k = Mathf.Abs(k) % _shards.Length;
            if (_shards[k]) return _shards[k];
            var rng = new System.Random(71 + k);
            float R() => (float)rng.NextDouble();
            float half = Mathf.Lerp(0.38f, 0.62f, R()), t0 = Mathf.Lerp(0.12f, 0.3f, R()), t1 = Mathf.Lerp(0.62f, 0.9f, R()), thick = 0.62f;
            const int N = 6, M = 7;
            var v = new List<Vector3>(); var rind = new List<int>(); var flesh = new List<int>();
            Vector3 P(float a, float t, float r) => new(r * 0.5f * Mathf.Sin(t * Mathf.PI) * Mathf.Sin(a), r * 0.5f * Mathf.Sin(t * Mathf.PI) * Mathf.Cos(a) - 0.36f, -0.66f * Mathf.Cos(t * Mathf.PI) * Mathf.Lerp(1f, r, 0.4f));
            var jag = new float[M + 1, 2]; var end = new float[N + 1, 2];
            for (int j = 0; j <= M; j++) { jag[j, 0] = (R() - 0.5f) * 0.16f; jag[j, 1] = (R() - 0.5f) * 0.16f; }
            for (int i = 0; i <= N; i++) { end[i, 0] = (R() - 0.5f) * 0.07f; end[i, 1] = (R() - 0.5f) * 0.07f; }
            (float a, float t) At(int i, int j)
            {
                float u = i / (float)N, w = j / (float)M;
                return (Mathf.Lerp(-half + jag[j, 0], half + jag[j, 1], u), Mathf.Lerp(t0 + end[i, 0], t1 + end[i, 1], w));
            }
            void Sheet(float r, List<int> tris, bool flip)
            {
                int b = v.Count;
                for (int i = 0; i <= N; i++) for (int j = 0; j <= M; j++) { var (a, t) = At(i, j); v.Add(P(a, t, r)); }
                for (int i = 0; i < N; i++) for (int j = 0; j < M; j++)
                {
                    int p = b + i * (M + 1) + j, q = p + M + 1;
                    if (flip) { tris.AddRange(new[] { p, q, p + 1, q, q + 1, p + 1 }); } else { tris.AddRange(new[] { p, p + 1, q, q, p + 1, q + 1 }); }
                }
            }
            Sheet(1f, rind, false); Sheet(1f - thick * 0.5f, flesh, true);
            void Edge(System.Func<int, (int i, int j)> at, int n, bool flip)
            {
                int b = v.Count;
                for (int s = 0; s <= n; s++) { var (i, j) = at(s); var (a, t) = At(i, j); v.Add(P(a, t, 1f)); v.Add(P(a, t, 1f - thick * 0.5f)); }
                for (int s = 0; s < n; s++) { int p = b + s * 2; if (flip) flesh.AddRange(new[] { p, p + 1, p + 2, p + 1, p + 3, p + 2 }); else flesh.AddRange(new[] { p, p + 2, p + 1, p + 1, p + 2, p + 3 }); }
            }
            Edge(s => (0, s), M, false); Edge(s => (N, s), M, true); Edge(s => (s, 0), N, true); Edge(s => (s, M), N, false);
            var m = new Mesh { name = "MelonShard" + k, subMeshCount = 2 };
            m.SetVertices(v); m.SetTriangles(rind, 0); m.SetTriangles(flesh, 1);
            m.RecalculateNormals(); m.RecalculateBounds();
            // корка должна смотреть наружу, иначе вывернуть всё
            if (Vector3.Dot(m.normals[(N / 2) * (M + 1) + M / 2], Vector3.up) < 0f)
            {
                for (int s = 0; s < 2; s++) { var t = m.GetTriangles(s); System.Array.Reverse(t); m.SetTriangles(t, s); }
                m.RecalculateNormals();
            }
            return _shards[k] = m;
        }

        /// <summary>Плоская клякса радиусом ~0.5 с языками и каплями вокруг, лицом вверх.</summary>
        public static Mesh Splat()
        {
            if (_splat) return _splat;
            var rng = new System.Random(5); float R() => (float)rng.NextDouble();
            var v = new List<Vector3>(); var tr = new List<int>();
            void Blob(Vector2 c, float r, int n, float rough, float h)
            {
                int b = v.Count; v.Add(new Vector3(c.x, h, c.y));
                float p1 = R() * 6f, p2 = R() * 6f;
                for (int i = 0; i < n; i++)
                {
                    float a = i * Mathf.PI * 2f / n, k = 1f + rough * (Mathf.Sin(a * 3f + p1) * 0.5f + Mathf.Sin(a * 7f + p2) * 0.35f + (R() - 0.5f) * 0.3f);
                    v.Add(new Vector3(c.x + Mathf.Cos(a) * r * k, 0f, c.y + Mathf.Sin(a) * r * k));
                }
                for (int i = 0; i < n; i++) tr.AddRange(new[] { b, b + 1 + (i + 1) % n, b + 1 + i });
            }
            Blob(Vector2.zero, 0.36f, 40, 0.42f, 0.02f);
            for (int i = 0; i < 9; i++) { float a = R() * 6.28f, d = 0.42f + R() * 0.3f; Blob(new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * d, 0.02f + R() * 0.045f, 10, 0.2f, 0.01f); }
            _splat = new Mesh { name = "MelonSplat" }; _splat.SetVertices(v); _splat.SetTriangles(tr, 0); _splat.RecalculateNormals(); _splat.RecalculateBounds();
            return _splat;
        }

        /// <summary>Семечки россыпью (один меш) — кладутся поверх кляксы.</summary>
        public static Mesh Seeds()
        {
            if (_seed) return _seed;
            var rng = new System.Random(9); float R() => (float)rng.NextDouble();
            var v = new List<Vector3>(); var tr = new List<int>();
            for (int s = 0; s < 34; s++)
            {
                float a = R() * 6.28f, d = Mathf.Sqrt(R()) * 0.32f, y = R() * 6.28f; int b = v.Count;
                var c = new Vector3(Mathf.Cos(a) * d, 0.024f, Mathf.Sin(a) * d); var f = new Vector3(Mathf.Cos(y), 0, Mathf.Sin(y)); var g = new Vector3(-f.z, 0, f.x);
                v.Add(c + f * 0.016f); v.Add(c + g * 0.007f); v.Add(c - f * 0.016f); v.Add(c - g * 0.007f); v.Add(c + Vector3.up * 0.006f);
                for (int i = 0; i < 4; i++) tr.AddRange(new[] { b + 4, b + (i + 1) % 4, b + i });
            }
            _seed = new Mesh { name = "MelonSeeds" }; _seed.SetVertices(v); _seed.SetTriangles(tr, 0); _seed.RecalculateNormals(); _seed.RecalculateBounds();
            if (_seed.normals[4].y < 0) { var t = _seed.GetTriangles(0); System.Array.Reverse(t); _seed.SetTriangles(t, 0); _seed.RecalculateNormals(); }
            return _seed;
        }
    }
}
