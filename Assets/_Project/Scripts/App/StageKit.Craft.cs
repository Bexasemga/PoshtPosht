using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Posht.App
{
    /// <summary>
    /// Ремёсла крупно. Посуда в моделях прилавков сделана из 8–10 граней — вблизи видны углы, поэтому риштанские ляганы, чайники и чеканная медь здесь — тела вращения с расписанной кодом глазурью.
    /// </summary>
    public abstract partial class StageKit
    {
        // ------------------------------------------------------------------ формы
        /// <summary>Плавная линия через точки (Катмулл — Ром).</summary>
        private protected static Vector3[] Spline(IReadOnlyList<Vector3> c, int seg)
        {
            var p = new List<Vector3>();
            for (int i = 0; i < c.Count - 1; i++)
            {
                Vector3 a = c[Mathf.Max(0, i - 1)], b = c[i], d = c[i + 1], e = c[Mathf.Min(c.Count - 1, i + 2)];
                for (int k = 0; k < seg; k++) { float t = k / (float)seg; p.Add(0.5f * (2f * b + (d - a) * t + (2f * a - 5f * b + 4f * d - e) * (t * t) + (3f * b - a - 3f * d + e) * (t * t * t))); }
            }
            p.Add(c[^1]); return p.ToArray();
        }

        /// <summary>Посуда на гончарном круге: профиль снизу вверх и обратно внутрь. planar — роспись ложится сверху, как на тарелку, иначе вокруг стенки.</summary>
        private protected static Mesh Thrown(string name, float planar, params float[] ry)
        {
            var c = new List<Vector3>(); for (int i = 0; i < ry.Length; i += 2) c.Add(new Vector3(ry[i], ry[i + 1], 0f));
            var prof = Spline(c, 6).Select(p => new Vector2(Mathf.Max(0.0004f, p.x), p.y)).ToArray(); const int Seg = 128;
            var m = Lathe(name, prof, Seg); var v = m.vertices; var uv = new Vector2[v.Length]; int n = prof.Length;
            var len = new float[n]; for (int j = 1; j < n; j++) len[j] = len[j - 1] + (prof[j] - prof[j - 1]).magnitude;
            for (int i = 0; i <= Seg; i++) for (int j = 0; j < n; j++) { int q = i * n + j; uv[q] = planar > 0f ? new Vector2(v[q].x / planar * 0.5f + 0.5f, v[q].z / planar * 0.5f + 0.5f) : new Vector2(i / (float)Seg, len[j] / len[n - 1]); }
            m.uv = uv; m.RecalculateTangents(); return m;
        }

        /// <summary>Ручка, носик: труба вдоль плавной линии, rad — радиус по длине (0..1).</summary>
        private protected static Mesh Tube(string name, Func<float, float> rad, params Vector3[] line) => TubeOf(name, rad, 18, 12, line);

        /// <summary>То же с числом граней Sides и шагов seg на участок.</summary>
        private protected static Mesh TubeOf(string name, Func<float, float> rad, int Sides, int seg, params Vector3[] line)
        {
            var p = Spline(line, seg); var v = new List<Vector3>(); var uv = new List<Vector2>(); var t = new List<int>(); var u = Vector3.forward;
            for (int i = 0; i < p.Length; i++)
            {
                var d = (p[Mathf.Min(i + 1, p.Length - 1)] - p[Mathf.Max(i - 1, 0)]).normalized; u = Vector3.ProjectOnPlane(u, d).normalized; var w = Vector3.Cross(d, u); float k = i / (float)(p.Length - 1), r = rad(k);
                for (int s = 0; s <= Sides; s++) { float a = s * Mathf.PI * 2f / Sides; v.Add(p[i] + (u * Mathf.Cos(a) + w * Mathf.Sin(a)) * r); uv.Add(new Vector2(s / (float)Sides, k)); }
            }
            for (int i = 0; i < p.Length - 1; i++) for (int s = 0; s < Sides; s++) { int a = i * (Sides + 1) + s, b = a + Sides + 1; t.AddRange(new[] { a, a + 1, b, b, a + 1, b + 1 }); }
            var m = new Mesh { name = name }; m.SetVertices(v); m.SetUVs(0, uv); m.SetTriangles(t, 0); m.RecalculateNormals();
            int mid = p.Length / 2 * (Sides + 1); if (Vector3.Dot(m.normals[mid], v[mid] - p[p.Length / 2]) < 0f) { t.Reverse(); m.SetTriangles(t, 0); m.RecalculateNormals(); }
            m.RecalculateTangents(); m.RecalculateBounds(); return m;
        }

        // ------------------------------------------------------------------ роспись
        private protected static readonly Color GWhite = new(0.90f, 0.90f, 0.86f), GCobalt = new(0.025f, 0.075f, 0.36f), GTurq = new(0.02f, 0.38f, 0.44f), GSky = new(0.22f, 0.62f, 0.68f), GOchre = new(0.76f, 0.42f, 0.09f), GNavy = new(0.012f, 0.026f, 0.11f), GRust = new(0.50f, 0.13f, 0.05f);

        /// <summary>Сколько из n прямых на расстоянии d от центра точка не перешла: чётность и номер дают мозаику «звезда в звезде».</summary>
        private protected static int Facets(float x, float y, float d, int n, float turn, ref float edge)
        {
            int c = 0; for (int k = 0; k < n; k++) { float a = (k + turn) * Mathf.PI * 2f / n, q = d - (x * Mathf.Sin(a) + y * Mathf.Cos(a)); if (q > 0f) c++; edge = Mathf.Min(edge, Mathf.Abs(q)); }
            return n - c;
        }

        private protected readonly Dictionary<int, Texture2D> _lagan = new();
        /// <summary>Роспись лягана: 0 и 2 — лепестки и розетка, 1 и 3 — гирих из пересекающихся прямых.</summary>
        private protected Texture2D LaganTex(int kind)
        {
            if (_lagan.TryGetValue(kind, out var have) && have) return have;
            bool star = kind % 2 == 1; int nRim = star ? 48 : 40, nBig = kind == 2 ? 12 : 16, nRose = kind == 2 ? 8 : 12;
            Color A = kind == 2 ? GTurq : GCobalt, B = kind == 2 ? GCobalt : GTurq, ground = kind == 3 ? GCobalt : GWhite;
            return _lagan[kind] = Tex(1024, (x0, y0) =>
            {
                float x = x0 + 0.010f * (Mathf.PerlinNoise(x0 * 5f + 30f, y0 * 5f + 30f) - 0.5f), y = y0 + 0.010f * (Mathf.PerlinNoise(x0 * 5f + 60f, y0 * 5f + 60f) - 0.5f);   // рука мастера, не циркуль
                float k = Mathf.Sqrt(x * x + y * y), a = Mathf.Atan2(x, y); var c = ground;
                void Put(Color q, float d, float w = 0.006f) => c = Color.Lerp(c, q, Mathf.Clamp01(0.5f - d / w));
                float Rep(int n, float shift) { float s = Mathf.PI * 2f / n; return (Mathf.Repeat(a / s + shift, 1f) - 0.5f) * s * k; }
                static float Hyp(float p, float q) => Mathf.Sqrt(p * p + q * q);
                if (star)
                {
                    float e = 1f; int n = kind == 3 ? 10 : 12, f = Facets(x, y, 0.285f, n, 0f, ref e) + Facets(x, y, 0.56f, n, 0.5f, ref e) + Facets(x, y, 0.80f, n, 0f, ref e);
                    c = kind == 3 ? (f % 4) switch { 0 => GCobalt, 1 => GSky, 2 => GWhite, _ => GTurq } : (f % 4) switch { 0 => GWhite, 1 => GTurq, 2 => GCobalt, _ => GSky };
                    if (f == 0) c = k < 0.10f ? GOchre : c;
                    Put(kind == 3 ? GOchre : GNavy, e - 0.0045f, 0.004f);
                }
                else
                {
                    float u = Rep(nBig, 0f), h = (k - 0.60f) / 0.235f, half = Mathf.PI / nBig * k;
                    if (h > -0.1f && h < 1.1f)
                    {
                        float w = Mathf.Min(half * 0.90f, 0.105f * Mathf.Sqrt(Mathf.Max(0f, 1f - Mathf.Pow(Mathf.Clamp01(h), 2.4f))) * Mathf.SmoothStep(0f, 1f, (h + 0.05f) * 4f));
                        Put(GNavy, Mathf.Abs(u) - w); Put(B, Mathf.Abs(u) - w + 0.008f); Put(GWhite, Mathf.Abs(u) - w * 0.60f); Put(A, Mathf.Abs(u) - w * 0.42f); Put(GOchre, Hyp(u, k - 0.672f) - 0.017f);
                        float u2 = Rep(nBig, 0.5f), h2 = (k - 0.735f) / 0.105f; if (h2 > 0f && h2 < 1f) Put(A, Mathf.Abs(u2) - 0.020f * Mathf.Sin(Mathf.PI * h2));
                    }
                    Put(A, Mathf.Abs(k - 0.578f) - 0.013f); Put(GOchre, Mathf.Abs(k - 0.553f) - 0.004f);
                    float r = Rep(nRose, 0f), g = k / 0.53f;
                    if (g < 1f)
                    {
                        float w = Mathf.Min(Mathf.PI / nRose * k * 0.93f, 0.125f * Mathf.Pow(Mathf.Sin(Mathf.PI * Mathf.Clamp01(g)), 0.75f)); bool odd = (Mathf.FloorToInt(a / (Mathf.PI * 2f / nRose) + 64f) & 1) == 0;
                        Put(GNavy, Mathf.Abs(r) - w); Put(odd ? A : B, Mathf.Abs(r) - w + 0.007f); Put(GSky, Mathf.Abs(r) - w * 0.46f); Put(GWhite, Mathf.Abs(r) - w * 0.17f);
                        float r2 = Rep(nRose, 0.5f); Put(GOchre, Hyp(r2, k - 0.475f) - 0.015f);
                    }
                    Put(GNavy, k - 0.140f); Put(GOchre, k - 0.130f); Put(GWhite, k - 0.090f); Put(A, k - 0.070f);
                    Put(GWhite, Hyp(Rep(8, 0f), k - 0.110f) - 0.010f);
                }
                Put(kind == 3 ? GWhite : A, 0.885f - k); Put(kind == 3 ? GCobalt : GWhite, Hyp(Rep(nRim, 0f), k - 0.940f) - 0.018f); Put(B, Mathf.Abs(k - 0.868f) - 0.010f); Put(GOchre, 0.985f - k);
                c *= 0.90f + 0.17f * Mathf.PerlinNoise(x * 7f + 20f, y * 7f + 20f); c.a = 1f; return c;
            });
        }

        private protected readonly Dictionary<int, Texture2D> _band = new();
        /// <summary>Роспись стенки кувшина и чайника: пояса лепестков, ромбов и полос. 0 — кобальт, 1 — бирюза, 2 — чеканка по меди.</summary>
        private protected Texture2D BandTex(int kind)
        {
            if (_band.TryGetValue(kind, out var have) && have) return have;
            Color hi = new(1f, 0.60f, 0.40f), lo = new(0.34f, 0.15f, 0.08f), mid = new(0.90f, 0.50f, 0.32f); bool cu = kind == 2;
            Color bg = cu ? mid : kind == 0 ? GCobalt : GTurq, A = cu ? lo : GWhite, B = cu ? hi : kind == 0 ? GTurq : GCobalt, dot = cu ? lo : GOchre;
            return _band[kind] = Tex(1024, (x, y) =>
            {
                float u = (x + 1f) * 0.5f, v = (y + 1f) * 0.5f; var c = bg;
                void Put(Color q, float d, float w = 0.006f) => c = Color.Lerp(c, q, Mathf.Clamp01(0.5f - d / w));
                float T(int n, float shift) => (Mathf.Repeat(u * n + shift, 1f) - 0.5f) / n * 2.6f;           // длина окружности к высоте ≈ 2.6
                foreach (float at in new[] { 0.10f, 0.30f, 0.575f, 0.70f }) { Put(A, Mathf.Abs(v - at) - 0.006f); Put(dot, Mathf.Abs(v - at - 0.013f) - 0.0025f, 0.003f); }
                float h = (v - 0.325f) / 0.225f, t = T(10, 0f);
                if (h > 0f && h < 1f) { float w = 0.118f * Mathf.Sqrt(1f - Mathf.Pow(h, 2.2f)); Put(A, Mathf.Abs(t) - w); Put(B, Mathf.Abs(t) - w * 0.80f); Put(A, Mathf.Abs(t) - w * 0.42f); Put(bg, Mathf.Abs(t) - w * 0.26f); Put(dot, Mathf.Sqrt(t * t + (v - 0.355f) * (v - 0.355f)) - 0.012f); }
                float z = Mathf.Abs(T(22, 0f)) + Mathf.Abs(v - 0.638f); Put(A, z - 0.040f); Put(B, z - 0.026f); Put(dot, z - 0.010f);
                if (v < 0.285f && v > 0.115f) { float q = T(26, 0f); Put(A, Mathf.Abs(q) - 0.008f - 0.018f * Mathf.InverseLerp(0.285f, 0.115f, v)); }
                if (v > 0.725f && v < 0.93f) Put(A, Mathf.Abs(T(14, v * 3f)) - 0.012f);
                c *= cu ? 0.80f + 0.30f * Fbm(u * 22f + 7f, v * 14f + 7f) : 0.90f + 0.18f * Mathf.PerlinNoise(u * 9f, v * 9f); c.a = 1f; return c;
            });
        }

        private protected Texture2D _txTray, _txBrass;
        private protected Material Glaze(int kind) => LitMat("glaze" + kind, LaganTex(kind), Color.white, 0.90f);
        private protected Material GlazeBand(int kind) => LitMat("glazeband" + kind, BandTex(kind), Color.white, 0.90f);
        private protected Material Chased() { var m = LitMat("chased", BandTex(2), Color.white, 0.76f); m.SetFloat("_Metallic", 1f); return m; }
        private protected Material Brass() { var m = LitMat("brass", _txBrass ??= Tex(256, (x, y) => Color.Lerp(new Color(0.78f, 0.54f, 0.20f), new Color(1f, 0.80f, 0.40f), Fbm(x * 9f + 5f, y * 5f + 5f))), Color.white, 0.78f); m.SetFloat("_Metallic", 1f); return m; }
        private protected Material Tray()
        {
            var m = LitMat("tray", _txTray ??= Tex(1024, (x, y) =>
            {
                float k = Mathf.Sqrt(x * x + y * y), e = 1f; int f = Facets(x, y, 0.25f, 16, 0f, ref e) + Facets(x, y, 0.47f, 16, 0.5f, ref e) + Facets(x, y, 0.70f, 16, 0f, ref e);
                var c = (f & 1) == 0 ? new Color(1f, 0.62f, 0.42f) : new Color(0.74f, 0.37f, 0.22f); float a = Mathf.Atan2(x, y), rim = Mathf.Abs(k - 0.86f) - 0.055f, s = Mathf.PI * 2f / 40f, u = (Mathf.Repeat(a / s, 1f) - 0.5f) * s * k;
                c = Color.Lerp(c, new Color(0.95f, 0.56f, 0.37f), Mathf.Clamp01(0.5f + (k - 0.80f) / 0.006f)); c = Color.Lerp(c, new Color(0.30f, 0.13f, 0.07f), Mathf.Clamp01(0.5f - (Mathf.Sqrt(u * u + (k - 0.86f) * (k - 0.86f)) - 0.026f) / 0.006f) * (rim < 0f ? 1f : 0f));
                float line = Mathf.Min(k < 0.80f ? e : 1f, Mathf.Min(Mathf.Abs(k - 0.80f), Mathf.Abs(k - 0.925f))); c = Color.Lerp(new Color(0.24f, 0.10f, 0.05f), c, Mathf.Clamp01((line - 0.0030f) / 0.0035f));
                c *= 0.82f + 0.26f * Fbm(x * 8f + 9f, y * 8f + 9f); c.a = 1f; return c;
            }), Color.white, 0.76f); m.SetFloat("_Metallic", 1f); return m;
        }

        // ------------------------------------------------------------------ предметы
        private protected Mesh _mPlate, _mJug, _mJugHandle, _mJugSpout, _mJugLid, _mPot, _mPotLid, _mPotSpout, _mPotHandle, _mPiala, _mMortar, _mPestle;

        /// <summary>Ляган радиуса R: q — как стоит (Euler(90 − наклон, …) — лицом к камере).</summary>
        private protected void Lagan(Transform parent, Vector3 at, Quaternion q, float R, Material m)
        {
            _mPlate ??= Thrown("Film_Lagan", 1f, 0f, 0f, 0.42f, 0f, 0.50f, 0.012f, 0.72f, 0.060f, 0.94f, 0.170f, 1.0f, 0.205f, 0.985f, 0.222f, 0.93f, 0.200f, 0.72f, 0.100f, 0.50f, 0.052f, 0.25f, 0.040f, 0f, 0.038f);
            Piece("Lagan", _mPlate, m, parent, at, q).transform.localScale = Vector3.one * R;
        }

        /// <summary>Кувшин с ручкой и носиком (офтоба): ручка — влево от носика.</summary>
        private protected void Jug(Transform parent, Vector3 at, float yaw, float scale, Material body, Material trim)
        {
            var root = new GameObject("Film_Jug").transform; root.SetParent(parent, false); root.localPosition = at; root.localRotation = Quaternion.Euler(0f, yaw, 0f); root.localScale = Vector3.one * scale;
            _mJug ??= Thrown("Film_JugBody", 0f, 0f, 0f, 0.048f, 0f, 0.052f, 0.006f, 0.038f, 0.022f, 0.050f, 0.050f, 0.076f, 0.092f, 0.077f, 0.122f, 0.056f, 0.168f, 0.030f, 0.208f, 0.0225f, 0.240f, 0.026f, 0.264f, 0.036f, 0.280f, 0.0335f, 0.284f, 0.022f, 0.262f, 0.018f, 0.235f);
            _mJugLid ??= Thrown("Film_JugLid", 0f, 0.036f, 0.281f, 0.035f, 0.292f, 0.022f, 0.308f, 0.008f, 0.318f, 0.007f, 0.326f, 0.012f, 0.335f, 0.008f, 0.345f, 0f, 0.349f);
            _mJugHandle ??= Tube("Film_JugHandle", k => 0.0065f - 0.0018f * Mathf.Sin(k * Mathf.PI), new(-0.024f, 0.258f, 0f), new(-0.064f, 0.275f, 0f), new(-0.106f, 0.235f, 0f), new(-0.108f, 0.170f, 0f), new(-0.074f, 0.108f, 0f));
            _mJugSpout ??= Tube("Film_JugSpout", k => Mathf.Lerp(0.017f, 0.0062f, Mathf.Sqrt(k)), new(0.060f, 0.098f, 0f), new(0.098f, 0.122f, 0f), new(0.110f, 0.172f, 0f), new(0.118f, 0.222f, 0f), new(0.142f, 0.246f, 0f));
            Piece("JugBody", _mJug, body, root, Vector3.zero, Quaternion.identity); Piece("JugLid", _mJugLid, trim, root, Vector3.zero, Quaternion.identity);
            Piece("JugHandle", _mJugHandle, trim, root, Vector3.zero, Quaternion.identity); Piece("JugSpout", _mJugSpout, trim, root, Vector3.zero, Quaternion.identity);
        }

        /// <summary>Чайник.</summary>
        private protected void Teapot(Transform parent, Vector3 at, float yaw, float scale, Material body, Material trim)
        {
            var root = new GameObject("Film_Teapot").transform; root.SetParent(parent, false); root.localPosition = at; root.localRotation = Quaternion.Euler(0f, yaw, 0f); root.localScale = Vector3.one * scale;
            _mPot ??= Thrown("Film_PotBody", 0f, 0f, 0f, 0.044f, 0f, 0.047f, 0.006f, 0.064f, 0.022f, 0.083f, 0.054f, 0.080f, 0.084f, 0.058f, 0.108f, 0.041f, 0.116f, 0.039f, 0.121f, 0.034f, 0.117f);
            _mPotLid ??= Thrown("Film_PotLid", 0f, 0.0405f, 0.119f, 0.037f, 0.129f, 0.020f, 0.139f, 0.008f, 0.143f, 0.0075f, 0.150f, 0.0125f, 0.158f, 0.008f, 0.167f, 0f, 0.170f);
            _mPotSpout ??= Tube("Film_PotSpout", k => Mathf.Lerp(0.018f, 0.0078f, Mathf.Sqrt(k)), new(0.064f, 0.040f, 0f), new(0.102f, 0.056f, 0f), new(0.116f, 0.092f, 0f), new(0.138f, 0.122f, 0f));
            _mPotHandle ??= Tube("Film_PotHandle", k => 0.0070f, new(-0.058f, 0.104f, 0f), new(-0.096f, 0.116f, 0f), new(-0.126f, 0.088f, 0f), new(-0.116f, 0.050f, 0f), new(-0.076f, 0.034f, 0f));
            Piece("PotBody", _mPot, body, root, Vector3.zero, Quaternion.identity); Piece("PotLid", _mPotLid, trim, root, Vector3.zero, Quaternion.identity);
            Piece("PotSpout", _mPotSpout, trim, root, Vector3.zero, Quaternion.identity); Piece("PotHandle", _mPotHandle, trim, root, Vector3.zero, Quaternion.identity);
        }

        private protected void Piala(Transform parent, Vector3 at, float scale, Material m)
        {
            _mPiala ??= Thrown("Film_Piala", 0f, 0f, 0f, 0.023f, 0f, 0.025f, 0.008f, 0.041f, 0.022f, 0.055f, 0.044f, 0.0605f, 0.061f, 0.0585f, 0.0625f, 0.052f, 0.045f, 0.036f, 0.022f, 0f, 0.014f);
            Piece("Piala", _mPiala, m, parent, at, Quaternion.identity).transform.localScale = Vector3.one * scale;
        }

        private protected static Quaternion Facing(float lean, float yaw = 0f) => Quaternion.Euler(0f, yaw, 0f) * Quaternion.Euler(90f - lean, 0f, 0f);

        /// <summary>Гладкие расписные ляганы поверх гранёных на полках гончарной лавки SM_Stall_Ceramics_W22.</summary>
        private protected List<GameObject> ShelfPlates(Transform stall)
        {
            const float L = 14f * Mathf.Deg2Rad; var made = new List<GameObject>();
            foreach (var (y, z, k) in new[] { (1.22f, -0.78f, 2), (1.62f, -1.05f, 3) })
                for (int i = 0; i < 5; i++)
                {
                    float R = (i + k) % 2 == 0 ? 0.19f : 0.16f;
                    Lagan(stall, V(-0.83f + i * 0.415f, y + 0.02f + R * Mathf.Cos(L) + 0.008f, z - 0.04f - R * Mathf.Sin(L) + 0.03f), Facing(14f), R * 1.04f, Glaze((i * 2 + k) % 4));
                    made.Add(stall.GetChild(stall.childCount - 1).gameObject);
                }
            return made;
        }

        /// <summary>Риштанская керамика: ряд ляганов на ступеньке, перед ними чайники, кувшин и пиалы.</summary>
        private protected void CeramicTable(Transform table)
        {
            Step(table, 2.1f, 0.09f, 0.26f, -0.23f);
            for (int i = -2; i <= 2; i++) { float R = i % 2 == 0 ? 0.188f : 0.170f; Lagan(table, new Vector3(i * 0.375f, 0.092f + R * 0.96f, -0.20f), Facing(15f, -i * 3f), R, Glaze((i + 4) % 4)); }
            Teapot(table, new Vector3(-0.20f, 0f, 0.10f), 18f, 1.05f, GlazeBand(0), GlazeBand(1)); Teapot(table, new Vector3(0.56f, 0f, 0.06f), -160f, 1.0f, GlazeBand(1), GlazeBand(0));
            Jug(table, new Vector3(0.21f, 0f, 0.02f), 8f, 0.98f, GlazeBand(1), GlazeBand(0));
            Piala(table, new Vector3(0.02f, 0f, 0.20f), 1f, GlazeBand(1)); Piala(table, new Vector3(0.38f, 0f, 0.19f), 1f, GlazeBand(0)); Piala(table, new Vector3(-0.43f, 0f, 0.16f), 1f, GlazeBand(1)); Piala(table, new Vector3(-0.43f, 0.021f, 0.16f), 1f, GlazeBand(0)); Piala(table, new Vector3(-0.43f, 0.042f, 0.16f), 1f, GlazeBand(1));
            Lagan(table, new Vector3(-0.72f, 0.004f, 0.10f), Quaternion.identity, 0.15f, Glaze(1));
        }

        /// <summary>Медный ряд: чеканный поднос, офтоба, ступка с пестом, чайник.</summary>
        private protected void CopperTable(Transform table)
        {
            Step(table, 2.1f, 0.08f, 0.26f, -0.23f);
            for (int i = -1; i <= 1; i++) { float R = i == 0 ? 0.235f : 0.195f; Lagan(table, new Vector3(i * 0.50f, 0.082f + R * 0.96f, -0.20f), Facing(14f, -i * 4f), R, Tray()); }
            Jug(table, new Vector3(-0.23f, 0f, 0.06f), 12f, 1.18f, Chased(), Brass()); Jug(table, new Vector3(0.52f, 0f, 0.02f), 172f, 1.02f, Chased(), Brass()); Teapot(table, new Vector3(0.20f, 0f, 0.12f), -8f, 1.1f, Chased(), Brass());
            _mMortar ??= Thrown("Film_Mortar", 0f, 0f, 0f, 0.052f, 0f, 0.054f, 0.010f, 0.040f, 0.024f, 0.037f, 0.044f, 0.042f, 0.084f, 0.054f, 0.112f, 0.058f, 0.119f, 0.054f, 0.123f, 0.047f, 0.112f, 0.036f, 0.080f, 0f, 0.052f);
            _mPestle ??= Thrown("Film_Pestle", 0f, 0f, 0f, 0.012f, 0.003f, 0.014f, 0.014f, 0.0075f, 0.034f, 0.0062f, 0.105f, 0.0105f, 0.130f, 0.009f, 0.146f, 0f, 0.152f);
            Piece("Mortar", _mMortar, Brass(), table, new Vector3(-0.02f, 0f, 0.17f), Quaternion.identity); Piece("Pestle", _mPestle, Brass(), table, new Vector3(-0.030f, 0.058f, 0.17f), Quaternion.Euler(6f, 0f, -17f));
            for (int i = 0; i < 3; i++) Piala(table, new Vector3(-0.50f + 0.004f * i, 0.020f * i, 0.13f), 1.05f, Chased());
        }
    }
}
