using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;

namespace Posht.App
{
    /// <summary>
    /// Фильм: ветка урюка крупно (первый кадр — цветок в контровом солнце), чимганские горы на горизонте,
    /// гладкие гирлянды и посуда на полках вместо гранёных. Всё из формул, живёт один план.
    /// </summary>
    public sealed partial class Trailer
    {
        // ------------------------------------------------------------------ цветущая ветка
        Texture2D _txBloom;
        /// <summary>Слева — лепесток (u поперёк, v от чашечки к краю), справа — полосы: тычинка, пыльник, чашечка, лист, кора, бутон.</summary>
        Texture2D BloomTex() => _txBloom ??= Tex(512, (x, y) =>
        {
            float v = y * 0.5f + 0.5f;
            if (x < 0f)
            {
                float a = (x + 0.5f) * 2f;
                var c = Color.Lerp(new Color(0.93f, 0.42f, 0.50f), new Color(1f, 0.86f, 0.87f), Mathf.SmoothStep(0f, 1f, v / 0.55f));
                c = Color.Lerp(c, new Color(1f, 0.95f, 0.94f), Mathf.SmoothStep(0f, 1f, (v - 0.4f) / 0.5f));
                float vein = Mathf.Pow(Mathf.Abs(Mathf.Cos(a * (6f - 2.5f * v) * Mathf.PI)), 14f) * (1f - v) * 0.8f;
                return Color.Lerp(c, new Color(0.95f, 0.55f, 0.62f), vein * 0.6f + 0.18f * Mathf.PerlinNoise(x * 14f + 9f, y * 14f + 9f));
            }
            int k = Mathf.Clamp((int)(x * 6f), 0, 5);
            Color[] lo = { new(0.95f, 0.72f, 0.74f), new(0.86f, 0.46f, 0.06f), new(0.34f, 0.05f, 0.06f), new(0.20f, 0.34f, 0.07f), new(0.13f, 0.075f, 0.05f), new(0.80f, 0.22f, 0.32f) };
            Color[] hi = { new(1f, 0.94f, 0.90f), new(1f, 0.78f, 0.22f), new(0.56f, 0.13f, 0.11f), new(0.46f, 0.62f, 0.18f), new(0.32f, 0.20f, 0.14f), new(1f, 0.66f, 0.70f) };
            return Color.Lerp(lo[k], hi[k], k == 4 ? Fbm(x * 40f + 9f, y * 6f + 9f) : v);
        });

        sealed class Bloom
        {
            public readonly List<Vector3> V = new(); public readonly List<Vector2> U = new(); public readonly List<int> T = new();
            static Vector2 Sw(int k, float v) => new(0.5f + (k + 0.5f) / 12f, Mathf.Clamp(v, 0.03f, 0.97f));
            void Grid(int nu, int nv, Func<float, float, Vector3> p, Func<float, float, Vector2> uv)
            {
                int b = V.Count;
                for (int j = 0; j <= nv; j++) for (int i = 0; i <= nu; i++) { float s = i / (float)nu, t = j / (float)nv; V.Add(p(s, t)); U.Add(uv(s, t)); }
                for (int j = 0; j < nv; j++) for (int i = 0; i < nu; i++) { int a = b + j * (nu + 1) + i; T.AddRange(new[] { a, a + nu + 1, a + 1, a + 1, a + nu + 1, a + nu + 2 }); }
            }
            void Ball(Vector3 at, Quaternion q, Vector3 r, int k, int n) => Grid(n, Mathf.Max(3, n / 2), (s, t) => at + q * Vector3.Scale(r, new Vector3(Mathf.Sin(t * Mathf.PI) * Mathf.Cos(s * 6.2832f), Mathf.Cos(t * Mathf.PI), Mathf.Sin(t * Mathf.PI) * Mathf.Sin(s * 6.2832f))), (s, t) => Sw(k, 1f - t));
            public void Limb(Vector3[] p, float r0, float r1, int k)
            {
                Grid(9, p.Length - 1, (s, t) => { int i = Mathf.RoundToInt(t * (p.Length - 1)); var d = (p[Mathf.Min(i + 1, p.Length - 1)] - p[Mathf.Max(i - 1, 0)]).normalized; var x = Vector3.Cross(d, Mathf.Abs(d.y) > 0.9f ? Vector3.right : Vector3.up).normalized; var z = Vector3.Cross(d, x); float a = s * 6.2832f, r = Mathf.Lerp(r0, r1, t) * (1f + 0.12f * Mathf.Sin(i * 2.3f + a * 2f)); return p[i] + (x * Mathf.Cos(a) + z * Mathf.Sin(a)) * r; }, (s, t) => Sw(k, 0.5f + 0.4f * Mathf.Sin(t * 31f + s * 6f)));
            }
            /// <summary>Цветок: пять ложечек с волнистым краем, чашечка, тычинки с пыльниками. q·Y — куда смотрит.</summary>
            public void Flower(Vector3 at, Quaternion q, float R, float open, int id, int fine)
            {
                int nu = 4 + 2 * fine, nv = 4 + 3 * fine;
                for (int k = 0; k < 5; k++)
                {
                    float jit = Hash(id * 5 + k, 61, -5f, 5f), up = Mathf.Lerp(62f, 16f, open) + Hash(id * 5 + k, 62, -9f, 9f), sz = R * Hash(id * 5 + k, 63, 0.92f, 1.06f), ph = Hash(id * 5 + k, 64, 0f, 6.28f);
                    var pq = q * Quaternion.Euler(0f, k * 72f + jit, 0f) * Quaternion.Euler(-up, 0f, 0f);
                    Grid(nu, nv, (s, t) =>
                    {
                        float a = s * 2f - 1f, w = 0.50f * Mathf.Pow(Mathf.Sin(Mathf.PI * Mathf.Pow(Mathf.Lerp(0.035f, 0.965f, t), 1.30f)), 0.62f), l = t * (1f - 0.10f * a * a * t) - 0.035f * Mathf.Exp(-a * a * 24f) * t * t;
                        float cup = 0.26f * a * a * w * 2f + 0.20f * t * t * t - 0.16f * Mathf.Sin(t * Mathf.PI) + 0.030f * t * t * Mathf.Sin(a * 6f + ph) * Mathf.Abs(a);
                        return at + pq * new Vector3(a * w * sz, cup * sz, (0.05f + l * 0.95f) * sz);
                    }, (s, t) => new Vector2(0.02f + 0.46f * s, Mathf.Lerp(0.02f, 0.98f, t)));
                }
                Ball(at - q * Vector3.up * R * 0.07f, q, new Vector3(0.13f, 0.12f, 0.13f) * R, 2, 8);
                int st = fine > 0 ? 20 : 7;
                for (int k = 0; k < st; k++)
                {
                    var d = q * Quaternion.Euler(0f, k * 137.5f, 0f) * Quaternion.Euler(Hash(id * 31 + k, 65, 6f, 44f), 0f, 0f) * Vector3.up; float L = R * Hash(id * 31 + k, 66, 0.34f, 0.56f); var e = at + d * L;
                    var x = Vector3.Cross(d, Vector3.right).normalized * R * 0.011f; if (fine > 0) { Grid(1, 1, (s, t) => at + d * L * t + x * (s * 2f - 1f), (s, t) => Sw(0, t)); var z = Vector3.Cross(d, x).normalized * R * 0.011f; Grid(1, 1, (s, t) => at + d * L * t + z * (s * 2f - 1f), (s, t) => Sw(0, t)); }
                    Ball(e, q, Vector3.one * R * 0.034f, 1, fine > 0 ? 6 : 4);
                }
            }
            public void Bud(Vector3 at, Quaternion q, float R) { Ball(at + q * Vector3.up * R * 0.9f, q, new Vector3(0.62f, 0.86f, 0.62f) * R, 5, 10); Ball(at + q * Vector3.up * R * 0.25f, q, new Vector3(0.50f, 0.50f, 0.50f) * R, 2, 8); }
            public void Leaf(Vector3 at, Quaternion q, float L) => Grid(4, 6, (s, t) => { float a = s * 2f - 1f, w = 0.22f * Mathf.Sin(Mathf.PI * Mathf.Pow(t, 0.8f)); return at + q * new Vector3(a * w * L, 0.16f * L * Mathf.Abs(a) * w * 3f - 0.2f * L * t * t, t * L); }, (s, t) => Sw(3, 0.3f + 0.6f * t));
        }

        /// <summary>Ветви урюка у объектива: точка p, взгляд yaw/pitch. Герой — гроздь прямо перед камерой, остальные уходят вправо и вниз.</summary>
        void BlossomSpray(Vector3 p, float yaw, float pitch)
        {
            var w = Quaternion.Euler(-pitch, yaw, 0f); Vector3 W(float x, float y, float z) => p + w * new Vector3(x, y, z);
            var b = new Bloom(); int id = 0;
            void Branch(Vector3[] c, float r0, float r1, float step, float R, int fine, float twig)
            {
                var line = Spline(c, 10); b.Limb(line, r0, r1, 4); float left = step * 0.4f;
                for (int i = 1; i < line.Length; i++)
                {
                    var d = line[i] - line[i - 1]; float L = d.magnitude; left -= L; if (left > 0f) continue; left += step * Hash(id, 70, 0.7f, 1.3f);
                    var side = Quaternion.AngleAxis(id * 137.5f, d.normalized) * Vector3.Cross(d, Vector3.up).normalized; float k = i / (float)line.Length;
                    if (twig > 0f && id % 3 == 0) { var e = line[i] + (side * 0.8f + d.normalized * 0.7f + Vector3.up * 0.35f).normalized * twig * Hash(id, 71, 0.6f, 1.2f); id++; Branch(new[] { line[i], Vector3.Lerp(line[i], e, 0.5f) + Vector3.up * 0.015f, e }, r1 * 0.9f, r1 * 0.45f, step * 0.8f, R, fine, 0f); continue; }
                    // цветки тянутся к небу и к камере
                    var nrm = (side + Vector3.up * 0.45f - w * Vector3.forward * 0.55f).normalized; var at = line[i] + nrm * R * 0.34f; var q = Quaternion.FromToRotation(Vector3.up, nrm) * Quaternion.Euler(0f, Hash(id, 72, 0f, 360f), 0f);
                    float dice = Hash(id, 73); b.Limb(new[] { line[i], at }, r1 * 0.4f, r1 * 0.5f, 2);
                    if (dice < 0.16f || k > 0.95f) b.Bud(at, q, R * 0.30f); else b.Flower(at, q, R * Hash(id, 74, 0.88f, 1.1f), Hash(id, 75, 0.55f, 1f), id, fine);
                    if (dice > 0.80f) b.Leaf(line[i], Quaternion.LookRotation(side + d.normalized) , R * 1.1f);
                    id++;
                }
            }
            float s0 = T("bloom.size", 0.027f);
            Branch(new[] { W(0.62f, -0.34f, 0.78f), W(0.34f, -0.13f, 0.70f), W(0.13f, -0.035f, 0.62f), W(-0.03f, 0.012f, 0.58f), W(-0.17f, 0.062f, 0.60f) }, 0.0090f, 0.0026f, 0.030f, s0, 1, 0.055f);
            Branch(new[] { W(0.60f, -0.36f, 0.95f), W(0.40f, -0.05f, 0.92f), W(0.25f, 0.13f, 0.88f), W(0.16f, 0.23f, 0.86f) }, 0.0085f, 0.0026f, 0.036f, s0, 1, 0.06f);
            for (int k = 0; k < 13; k++)
            {
                float a = Hash(k, 80, -0.5f, 1.0f), z = Hash(k, 81, 1.2f, 2.7f); var root = W(1.3f + 0.2f * z, -1.1f, z + 0.4f); var tip = W(0.10f * z + a * 0.7f, -0.42f + 0.34f * Hash(k, 82) - 0.10f * z, z);
                Branch(new[] { root, Vector3.Lerp(root, tip, 0.4f) + Vector3.up * 0.12f, Vector3.Lerp(root, tip, 0.75f) + Vector3.up * 0.10f, tip }, 0.016f, 0.0030f, 0.036f, s0 * 1.05f, 0, 0.11f);
            }
            var m = new Mesh { name = "Film_Bloom", indexFormat = IndexFormat.UInt32 }; int n = b.V.Count, nt = b.T.Count;
            for (int i = 0; i < n; i++) { b.V.Add(b.V[i]); b.U.Add(b.U[i]); } for (int i = 0; i < nt; i += 3) { b.T.Add(b.T[i] + n); b.T.Add(b.T[i + 2] + n); b.T.Add(b.T[i + 1] + n); }
            m.SetVertices(b.V); m.SetUVs(0, b.U); m.SetTriangles(b.T, 0); m.RecalculateNormals(); m.RecalculateBounds();
            // лепесток просвечивает: сзади солнце, спереди он всё равно светлый
            float g = T("bloom.glow", 0.34f);
            Piece("Bloom", m, LitMat("bloom", BloomTex(), new Color(0.95f, 0.93f, 0.93f), 0.22f, new Color(g, g * 0.80f, g * 0.70f)), null, Vector3.zero, Quaternion.identity);
            _log.AppendLine($"  ветка: цветков {id}, треугольников {b.T.Count / 3}");
        }

        // ------------------------------------------------------------------ горы
        /// <summary>Три гряды по кругу: цвет берут у горизонта, дальняя светлее, подножие тает в дымке. dark — насколько темнее неба, snow — светлые вершины.</summary>
        void Mountains(float dark, float snow, float height = 1f)
        {
            var h = Shader.GetGlobalVector(HorizonId); var sky = new Color(h.x, h.y, h.z);
            for (int k = 0; k < 3; k++)
            {
                float R = 700f - k * 45f, top = (112f - k * 27f) * height, deep = dark * (0.45f + 0.28f * k); const int N = 1440;
                var v = new List<Vector3>(); var c = new List<Color>(); var t = new List<int>();
                var body = Color.Lerp(sky, new Color(sky.r * 0.30f, sky.g * 0.36f, sky.b * 0.62f), deep); var cap = Color.Lerp(body, new Color(sky.r * 1.12f, sky.g * 1.05f, sky.b * 1.10f), snow * (1f - 0.35f * k));
                for (int i = 0; i <= N; i++)
                {
                    float a = i * Mathf.PI * 2f / N, x = Mathf.Cos(a), z = Mathf.Sin(a), s = 7f + 4f * k; float ridge = 0f, amp = 0.55f, f = s * 0.5f;
                    for (int o = 0; o < 6; o++) { float n = 1f - Mathf.Abs(2f * Mathf.PerlinNoise(x * f + 40f + k * 13f, z * f + 40f + o * 7f) - 1f); ridge += amp * n * n; amp *= 0.5f; f *= 2.1f; }
                    float y = top * (0.30f + 0.62f * ridge), snowLine = y * (0.70f + 0.20f * Mathf.PerlinNoise(i * 0.31f, k * 9f));
                    v.Add(new Vector3(x * R, y, z * R)); c.Add(cap);
                    v.Add(new Vector3(x * R, snowLine, z * R)); c.Add(body);
                    v.Add(new Vector3(x * R, y * 0.35f, z * R)); var mid = Color.Lerp(body, sky, 0.35f); mid.a = 0.85f; c.Add(mid);
                    v.Add(new Vector3(x * R, -12f, z * R)); var low = sky; low.a = 0.45f; c.Add(low);
                    if (i < N) for (int j = 0; j < 3; j++) { int q = i * 4 + j; t.AddRange(new[] { q, q + 1, q + 4, q + 4, q + 1, q + 5 }); }
                }
                var m = new Mesh { name = "Film_Mountains", indexFormat = IndexFormat.UInt32 }; m.SetVertices(v); m.SetColors(c); m.SetTriangles(t, 0); m.RecalculateBounds();
                var mat = new Material(Shader.Find("Sprites/Default")) { renderQueue = 2600 + k };
                Piece("Mountains" + k, m, mat, null, Vector3.zero, Quaternion.identity, false);
            }
            _log.AppendLine($"  горы: горизонт {sky}, дальняя граница камеры {_cam.farClipPlane:0}");
        }

        // ------------------------------------------------------------------ гирлянды рядов
        /// <summary>Гирлянды фруктовых рядов заново: круглые лампочки с цоколем и тонкий провод. Пролёты, сквозь которые летит камера, не ставятся.</summary>
        List<Renderer> SmoothGarlands(Func<float, Pose> cam, float sec, float keep)
        {
            var src = FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None).FirstOrDefault(r => r.name == "Garlands_Fruits"); if (!src) { _log.AppendLine("  гирлянды: не найдены"); return null; }
            var mats = src.sharedMaterials; var path = new List<Vector3>(); for (float t = 0f; t <= sec + 0.2f; t += 0.05f) path.Add(cam(t).P);
            var bulb = Lathe("Film_Bulb", Spline(new[] { V(0.0004f, 1.36f, 0f), V(0.40f, 1.05f, 0f), V(0.74f, 0.62f, 0f), V(1.04f, 0.05f, 0f), V(0.82f, -0.68f, 0f), V(0.42f, -1.06f, 0f), V(0.0004f, -1.20f, 0f) }, 5).Select(p => new Vector2(p.x, p.y)).ToArray(), 28);
            var cap = Lathe("Film_BulbCap", new[] { new Vector2(0.0004f, 1.95f), new Vector2(0.36f, 1.93f), new Vector2(0.42f, 1.80f), new Vector2(0.44f, 1.05f), new Vector2(0.36f, 0.95f) }, 20);
            int n = 0, skipped = 0; const float Top = 0.15f + 2.17f;
            for (float z = 29.25f; z < 65f; z += 6.5f)
                for (float x = 48f; x + 13.2f <= 102f; x += 16.2f)
                    for (int k = 0; k < 6; k++)
                    {
                        float zS = z + 1.97f, zN = z + 6.5f - 1.97f; Vector3 a = V(x + k * 2.2f, Top, k % 2 == 0 ? zS : zN), e = V(x + k * 2.2f + 2.2f, Top, k % 2 == 0 ? zN : zS);
                        Vector3 At(float t, float drop) => Vector3.Lerp(a, e, t) + Vector3.down * (0.88f * t * (1f - t) + drop);
                        bool near = false; for (int i = 0; i <= 12 && !near; i++) { var p = At(i / 12f, 0.03f); foreach (var c in path) if ((c - p).sqrMagnitude < keep * keep) { near = true; break; } }
                        if (near) { skipped++; continue; }
                        if ((At(0.5f, 0f) - path[path.Count / 2]).sqrMagnitude > 34f * 34f) continue;
                        var wire = Tube("Film_Wire", _ => 0.006f, At(0f, 0f), At(0.25f, 0f), At(0.5f, 0f), At(0.75f, 0f), At(1f, 0f)); Piece("Wire", wire, mats[0], null, Vector3.zero, Quaternion.identity, false);
                        int nb = Mathf.Max(2, Mathf.RoundToInt(Vector3.Distance(a, e) / 0.45f));
                        for (int i = 1; i < nb; i++) { n++; var g = Piece("Bulb", bulb, mats[1 + n % 3], null, At(i / (float)nb, 0.066f), Quaternion.identity, false); g.transform.localScale = Vector3.one * 0.040f; Piece("Cap", cap, mats[0], g.transform, Vector3.zero, Quaternion.identity, false); }
                    }
            _log.AppendLine($"  гирлянды: лампочек {n}, пролётов убрано с пути {skipped}");
            src.enabled = false; return new List<Renderer> { src };
        }

        /// <summary>Гладкие расписные ляганы поверх гранёных на полках гончарной лавки.</summary>
        void ShelfPlates()
        {
            var st = FindObjectsByType<LODGroup>(FindObjectsSortMode.None).Where(g => g.name.StartsWith("SM_Stall_Ceramics_W22")).OrderBy(g => (g.transform.position - V(71.9f, 0f, -45.3f)).sqrMagnitude).FirstOrDefault()?.transform; if (!st) return;
            const float L = 14f * Mathf.Deg2Rad;
            foreach (var (y, z, k) in new[] { (1.22f, -0.78f, 2), (1.62f, -1.05f, 3) })
                for (int i = 0; i < 5; i++)
                {
                    float R = (i + k) % 2 == 0 ? 0.19f : 0.16f;
                    Lagan(st, V(-0.83f + i * 0.415f, y + 0.02f + R * Mathf.Cos(L) + 0.008f, z - 0.04f - R * Mathf.Sin(L) + 0.03f), Facing(14f), R * 1.04f, Glaze((i * 2 + k) % 4));
                    _spawned.Add(st.GetChild(st.childCount - 1).gameObject);
                }
            _log.AppendLine($"  полки: {st.position:0.00}");
        }

        /// <summary>Птицы, летящие с прошлых планов, — тоже с расправленными крыльями.</summary>
        void WingsInAir() { foreach (var f in _flocks) if (f && f.Flying > 0) OpenWings(f); }
    }
}
