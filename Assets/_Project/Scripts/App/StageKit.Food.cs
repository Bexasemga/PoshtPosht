using System;
using System.Collections.Generic;
using System.Linq;
using Posht.Gameplay.World;
using UnityEngine;
using UnityEngine.Rendering;

namespace Posht.App
{
    /// <summary>
    /// Еда и птицы крупным планом. В моделях рис — это диск с кубиками, специя — усечённый конус: издали хорошо, вблизи нет.
    /// Здесь они строятся заново: плов по зёрнышку, горки пряностей в медных чашах, лепёшки с узором чекича, расправленные крылья.
    /// Всё — из формул.
    /// </summary>
    public abstract partial class StageKit
    {
        // ------------------------------------------------------------------ палитра еды
        private protected enum Food { Rice, Carrot, Meat, Pea, Raisin, Garlic, GreenChilli, Barberry, Cumin, Pepper, Coriander, Sesame, Nigella, Cinnamon, RedChilli, Straw }
        private protected static readonly (Color dark, Color light)[] FoodCol =
        {
            (new(0.70f, 0.47f, 0.20f), new(0.97f, 0.86f, 0.62f)), (new(0.76f, 0.27f, 0.03f), new(0.94f, 0.48f, 0.09f)), (new(0.20f, 0.09f, 0.045f), new(0.47f, 0.25f, 0.13f)),
            (new(0.78f, 0.58f, 0.28f), new(0.96f, 0.82f, 0.52f)), (new(0.14f, 0.04f, 0.03f), new(0.36f, 0.12f, 0.08f)), (new(0.80f, 0.66f, 0.46f), new(0.98f, 0.93f, 0.82f)),
            (new(0.12f, 0.30f, 0.05f), new(0.36f, 0.56f, 0.14f)), (new(0.38f, 0.02f, 0.03f), new(0.68f, 0.08f, 0.08f)), (new(0.28f, 0.16f, 0.06f), new(0.62f, 0.44f, 0.22f)),
            (new(0.04f, 0.035f, 0.03f), new(0.20f, 0.17f, 0.14f)), (new(0.50f, 0.36f, 0.16f), new(0.80f, 0.64f, 0.36f)), (new(0.86f, 0.76f, 0.54f), new(1.00f, 0.95f, 0.82f)),
            (new(0.02f, 0.02f, 0.025f), new(0.09f, 0.09f, 0.10f)), (new(0.34f, 0.15f, 0.06f), new(0.58f, 0.31f, 0.14f)), (new(0.45f, 0.02f, 0.01f), new(0.82f, 0.10f, 0.04f)),
            (new(0.70f, 0.55f, 0.25f), new(0.92f, 0.80f, 0.50f)),
        };
        /// <summary>Все вершины одного зёрнышка берут одну точку этой текстуры: столбец — что это, высота — тон.</summary>
        private protected Material FoodMat(float smooth) => LitMat("food" + smooth, _txFood ??= Tex(256, (x, y) => { var c = FoodCol[Mathf.Clamp((int)((x * 0.5f + 0.5f) * 16f), 0, 15)]; return Color.Lerp(c.dark, c.light, y * 0.5f + 0.5f); }), Color.white, smooth);
        private protected Texture2D _txFood;

        /// <summary>Сетка из множества мелких тел.</summary>
        private protected sealed class Heap
        {
            public readonly List<Vector3> P = new(), N = new(); public readonly List<Vector2> U = new(); public readonly List<int> T = new();
            static float S(float x, float e) => Mathf.Sign(x) * Mathf.Pow(Mathf.Abs(x), e);

            /// <summary>Тело вокруг длинной оси X. box: 1 — эллипсоид, 0.45 — скруглённый брусок; bend — изгиб вверх; rough — неровность; lobes — дольки.</summary>
            public void Add(Food what, float tone, Vector3 at, Quaternion q, Vector3 half, int sides = 5, int rings = 3, float box = 1f, float bend = 0f, float rough = 0f, float seed = 0f, int lobes = 0)
            {
                int b = P.Count; var uv = new Vector2(((int)what + 0.5f) / 16f, Mathf.Clamp(tone, 0.02f, 0.98f));
                for (int r = 0; r <= rings + 1; r++)
                {
                    float a = Mathf.PI * r / (rings + 1), cx = -Mathf.Cos(a), sn = Mathf.Sin(a); int m = r == 0 || r == rings + 1 ? 1 : sides;
                    for (int k = 0; k < m; k++)
                    {
                        float f = Mathf.PI * 2f * k / sides, cy = Mathf.Cos(f), cz = Mathf.Sin(f);
                        var p = new Vector3(S(cx, box) * half.x, S(sn, box) * S(cy, box) * half.y, S(sn, box) * S(cz, box) * half.z);
                        var n = new Vector3(S(cx, 2f - box) / half.x, S(sn, 2f - box) * S(cy, 2f - box) / half.y, S(sn, 2f - box) * S(cz, 2f - box) / half.z).normalized;
                        float g = 1f;
                        if (rough > 0f) g += rough * (Mathf.PerlinNoise(cx * 2.1f + seed * 7.3f + 9f, cy * 2.1f + cz * 1.7f + seed * 3.1f + 9f) - 0.5f) * 2f;
                        if (lobes > 0) g *= 1f - 0.13f * Mathf.Pow(1f - Mathf.Abs(Mathf.Sin(f * lobes * 0.5f)), 3f) * sn;
                        p *= g; p.y += bend * (cx * cx - 0.35f) * half.x;
                        P.Add(at + q * p); N.Add(q * n); U.Add(uv);
                    }
                }
                int first = b + 1, last = b + 1 + rings * sides;
                for (int k = 0; k < sides; k++)
                {
                    int k1 = (k + 1) % sides;
                    T.Add(b); T.Add(first + k1); T.Add(first + k);
                    int e = first + (rings - 1) * sides; T.Add(last); T.Add(e + k); T.Add(e + k1);
                    for (int r = 0; r < rings - 1; r++) { int i = first + r * sides; T.Add(i + k); T.Add(i + k1); T.Add(i + sides + k); T.Add(i + k1); T.Add(i + sides + k1); T.Add(i + sides + k); }
                }
            }
            public Mesh Build(string name)
            {
                var m = new Mesh { name = name, indexFormat = IndexFormat.UInt32 };
                m.SetVertices(P); m.SetNormals(N); m.SetUVs(0, U); m.SetTriangles(T, 0); m.RecalculateBounds(); return m;
            }
        }

        private protected GameObject Piece(string name, Mesh mesh, Material mat, Transform parent, Vector3 at, Quaternion q, bool shadow = true)
        {
            var g = new GameObject("Film_" + name, typeof(MeshFilter), typeof(MeshRenderer)); if (!parent) _spawned.Add(g);
            g.transform.SetParent(parent, false); g.transform.localPosition = at; g.transform.localRotation = q;
            g.GetComponent<MeshFilter>().sharedMesh = mesh; var r = g.GetComponent<MeshRenderer>(); r.sharedMaterial = mat; r.shadowCastingMode = shadow ? ShadowCastingMode.On : ShadowCastingMode.Off;
            return g;
        }

        /// <summary>Тело вращения: профиль (радиус, высота) снаружи внутрь, гладкие нормали.</summary>
        private protected static Mesh Lathe(string name, Vector2[] prof, int seg)
        {
            var v = new List<Vector3>(); var uv = new List<Vector2>(); var t = new List<int>(); int n = prof.Length;
            for (int i = 0; i <= seg; i++) for (int j = 0; j < n; j++) { float a = i * Mathf.PI * 2f / seg; v.Add(new Vector3(Mathf.Sin(a) * prof[j].x, prof[j].y, Mathf.Cos(a) * prof[j].x)); uv.Add(new Vector2((float)i / seg, (float)j / (n - 1))); }
            for (int i = 0; i < seg; i++) for (int j = 0; j < n - 1; j++) { int a = i * n + j, b = a + n; t.AddRange(new[] { a, b, a + 1, b, b + 1, a + 1 }); }
            var m = new Mesh { name = name }; m.SetVertices(v); m.SetUVs(0, uv); m.SetTriangles(t, 0); m.RecalculateNormals();
            var nn = m.normals; for (int j = 0; j < n; j++) nn[j] = nn[seg * n + j] = (nn[j] + nn[seg * n + j]).normalized; m.normals = nn; m.RecalculateBounds(); return m;
        }

        /// <summary>Горка: круг радиуса R, высота h(доля радиуса, угол); текстура ложится сверху.</summary>
        private protected static Mesh Mound(string name, float R, Func<float, float, float> h, int seg = 96, int rings = 40)
        {
            var v = new List<Vector3>(); var uv = new List<Vector2>(); var t = new List<int>();
            for (int j = 0; j <= rings; j++) for (int i = 0; i <= seg; i++)
            {
                float k = (float)j / rings, a = i * Mathf.PI * 2f / seg, x = Mathf.Sin(a) * k, z = Mathf.Cos(a) * k;
                v.Add(new Vector3(x * R, h(k, a), z * R)); uv.Add(new Vector2(x * 0.5f + 0.5f, z * 0.5f + 0.5f));
            }
            for (int j = 0; j < rings; j++) for (int i = 0; i < seg; i++) { int a = j * (seg + 1) + i, b = a + seg + 1; t.AddRange(new[] { a, b, b + 1, a, b + 1, a + 1 }); }
            var m = new Mesh { name = name, indexFormat = IndexFormat.UInt32 }; m.SetVertices(v); m.SetUVs(0, uv); m.SetTriangles(t, 0); m.RecalculateNormals();
            var n = m.normals; for (int j = 0; j <= rings; j++) { int a = j * (seg + 1); n[a] = n[a + seg] = (n[a] + n[a + seg]).normalized; } for (int i = 0; i <= seg; i++) n[i] = Vector3.up; m.normals = n; m.RecalculateBounds(); return m;
        }

        private protected static float Fbm(float x, float y) { float s = 0f, a = 0.5f; for (int i = 0; i < 4; i++) { s += a * Mathf.PerlinNoise(x + 31.7f * i, y + 17.3f * i); x *= 2.03f; y *= 2.03f; a *= 0.5f; } return s / 0.9375f; }

        // ------------------------------------------------------------------ плов
        /// <summary>Рис горкой: тысячи зёрен вдоль поверхности, полоски моркови, нут, изюм, барбарис, мясо и головка чеснока сверху. rim — чугунный борт, он закрывает гранёный.</summary>
        private protected Transform PlovHeap(Vector3 at, float R, float H, float pow, int grains, float size, float rimR, float rimY)
        {
            var rnd = new System.Random(11); float R01() => (float)rnd.NextDouble(); float Rn(float a, float b) => a + (b - a) * R01();
            float Hh(float k, float a) => H * (1f - Mathf.Pow(Mathf.Clamp01(k), pow)) + 0.030f * R * (Fbm(Mathf.Sin(a) * k * 4f + 20f, Mathf.Cos(a) * k * 4f + 20f) - 0.5f);
            var root = new GameObject("Film_Plov").transform; _spawned.Add(root.gameObject); root.position = at;
            var under = Tex(512, (x, y) => { float n = Fbm(x * 34f + 50f, y * 34f + 50f), g = Mathf.PerlinNoise(x * 90f + 70f, y * 30f + 70f); return Color.Lerp(new Color(0.42f, 0.25f, 0.09f), new Color(0.84f, 0.63f, 0.34f), Mathf.Clamp01(n * 0.9f + g * 0.5f - 0.15f)); });
            Piece("PlovBase", Mound("Film_PlovBase", R, Hh), LitMat("plovbase", under, Color.white, 0.42f), root, Vector3.zero, Quaternion.identity, false);
            Quaternion Lay(float x, float z, float tilt)
            {
                const float e = 0.04f;
                float hx = (HAt(x + e, z) - HAt(x - e, z)) / (2f * e * R), hz = (HAt(x, z + e) - HAt(x, z - e)) / (2f * e * R);
                return Quaternion.FromToRotation(Vector3.up, new Vector3(-hx, 1f, -hz)) * Quaternion.Euler(Rn(-tilt, tilt), Rn(0f, 360f), Rn(-tilt, tilt));
            }
            float HAt(float x, float z) => Hh(Mathf.Sqrt(x * x + z * z), Mathf.Atan2(x, z));
            (float x, float z) Spot(float max) { float a = Rn(0f, Mathf.PI * 2f), k = Mathf.Sqrt(R01()) * max; return (Mathf.Sin(a) * k, Mathf.Cos(a) * k); }
            Vector3 On(float x, float z, float up) => new(x * R, HAt(x, z) + up, z * R);

            var rice = new Heap();
            for (int i = 0; i < grains; i++)
            {
                var (x, z) = Spot(0.985f); float up = Rn(-0.0010f, 0.0042f) * size, L = Rn(0.0050f, 0.0066f) * size, w = Rn(0.0015f, 0.0019f) * size;
                // нижние зёрна темнее: между верхними видна тень и масло
                rice.Add(Food.Rice, 0.10f + 0.62f * Mathf.InverseLerp(-0.001f * size, 0.0042f * size, up) + Rn(-0.10f, 0.28f), On(x, z, up), Lay(x, z, 24f), new Vector3(L, w, w * 1.1f), 5, 3, 0.9f);
            }
            Piece("PlovRice", rice.Build("Film_Rice"), FoodMat(0.56f), root, Vector3.zero, Quaternion.identity, false);

            var top = new Heap(); float q = size;
            for (int i = 0; i < 420; i++) { var (x, z) = Spot(0.95f); top.Add(Food.Carrot, R01(), On(x, z, Rn(0.001f, 0.006f) * q), Lay(x, z, 16f), new Vector3(Rn(0.014f, 0.024f), 0.0022f, 0.0024f) * q, 6, 4, 0.5f, Rn(-0.10f, 0.10f)); }
            for (int i = 0; i < 95; i++) { var (x, z) = Spot(0.93f); top.Add(Food.Pea, R01(), On(x, z, 0.004f * q), Lay(x, z, 90f), Vector3.one * Rn(0.0046f, 0.0058f) * q, 9, 6, 1f, 0f, 0.10f, i); }
            for (int i = 0; i < 80; i++) { var (x, z) = Spot(0.93f); top.Add(Food.Raisin, R01(), On(x, z, 0.003f * q), Lay(x, z, 30f), new Vector3(0.0066f, 0.0040f, 0.0044f) * q, 8, 6, 1f, 0f, 0.35f, i); }
            for (int i = 0; i < 110; i++) { var (x, z) = Spot(0.95f); top.Add(Food.Barberry, R01(), On(x, z, 0.003f * q), Lay(x, z, 40f), new Vector3(0.0040f, 0.0023f, 0.0023f) * q, 7, 5); }
            for (int i = 0; i < 260; i++) { var (x, z) = Spot(0.96f); top.Add(Food.Cumin, R01(), On(x, z, 0.0045f * q), Lay(x, z, 25f), new Vector3(0.0030f, 0.0007f, 0.0007f) * q, 5, 3); }
            // мясо — венком вокруг чеснока
            for (int i = 0; i < 11; i++)
            {
                float a = i * Mathf.PI * 2f / 11f + Rn(-0.16f, 0.16f), k = (i % 2 == 0 ? 0.30f : 0.42f) + Rn(-0.03f, 0.03f), x = Mathf.Sin(a) * k, z = Mathf.Cos(a) * k;
                top.Add(Food.Meat, Rn(0.25f, 0.9f), On(x, z, 0.012f * q), Lay(x, z, 14f), new Vector3(Rn(0.026f, 0.040f), Rn(0.014f, 0.019f), Rn(0.018f, 0.027f)) * q, 26, 18, 0.62f, Rn(-0.05f, 0.12f), 0.62f, i * 1.7f);
            }
            for (int i = 0; i < 2; i++) top.Add(Food.Garlic, 0.82f - 0.2f * i, On(-0.05f + 0.14f * i, 0.03f - 0.07f * i, 0.016f * q), Quaternion.Euler(12f * i, 40f * i, 84f + 10f * i), new Vector3(0.027f, 0.031f, 0.031f) * q, 40, 14, 1f, 0f, 0.03f, i, 9);
            for (int i = 0; i < 2; i++) { float a = 2.3f + i * 2.4f; top.Add(Food.GreenChilli, 0.45f + 0.3f * i, On(Mathf.Sin(a) * 0.52f, Mathf.Cos(a) * 0.52f, 0.008f * q), Quaternion.Euler(0f, a * Mathf.Rad2Deg + 60f, 0f), new Vector3(0.052f, 0.0085f, 0.0085f) * q, 14, 14, 0.9f, 0.22f); }
            Piece("PlovTop", top.Build("Film_PlovTop"), FoodMat(0.62f), root, Vector3.zero, Quaternion.identity);

            IronRim(root, R, rimR, rimY);
            return root;
        }

        private protected Material Iron() { var m = LitMat("iron", null, new Color(0.055f, 0.050f, 0.048f), 0.58f); m.SetFloat("_Metallic", 0.55f); return m; }

        /// <summary>Гладкий чугунный борт поверх гранёного и стенка вниз до еды (R — радиус её края).</summary>
        private protected void IronRim(Transform root, float R, float rimR, float rimY)
        {
            var pr = new List<Vector2>(); for (int i = 0; i <= 14; i++) { float a = Mathf.Lerp(-70f, 200f, i / 14f) * Mathf.Deg2Rad; pr.Add(new Vector2(rimR + Mathf.Cos(a) * 0.027f, rimY + Mathf.Sin(a) * 0.027f)); }
            pr.Add(new Vector2(Mathf.Max(R * 1.005f, rimR - 0.045f), -0.02f));
            pr.Insert(0, new Vector2(rimR - 0.004f, rimY - 0.13f));
            Piece("KazanRim", Lathe("Film_KazanRim", pr.ToArray(), 128), Iron(), root, Vector3.zero, Quaternion.identity);
        }

        // ------------------------------------------------------------------ круглое — круглым: модели сделаны из 12–24 граней, крупно видны углы
        /// <summary>Сечение обруча: прямоугольник с фаской, обход против часовой — лицом наружу.</summary>
        private protected static Vector2[] Band(float r0, float r1, float half, float bevel)
        {
            var c = new[] { new Vector2(r0, -half), new Vector2(r1, -half), new Vector2(r1, half), new Vector2(r0, half) }; var p = new List<Vector2>();
            for (int i = 0; i < 4; i++) { Vector2 a = c[i], b = c[(i + 1) % 4], d = (b - a).normalized * bevel; p.Add(a + d); p.Add(a + d * 1.6f); p.Add(b - d * 1.6f); p.Add(b - d); }
            p.Add(p[0]); return p.ToArray();
        }

        /// <summary>Колёса повозки: деревянный обод и железная шина, гладкие. Крутятся вместе с колесом.</summary>
        private protected void SmoothWheels(Transform cart)
        {
            int n = 0;
            foreach (var r in cart.GetComponentsInChildren<MeshRenderer>())
            {
                if (!r.name.StartsWith("wheel_") || r.name.Contains("LOD1") || r.name.Contains("LOD2")) continue;
                var q = Quaternion.Euler(0f, 0f, 90f); n++;
                _spawned.Add(Piece("WheelWood", Lathe("Film_WheelWood", Band(0.421f, 0.507f, 0.046f, 0.006f), 96), Walnut(), r.transform, Vector3.zero, q));
                _spawned.Add(Piece("WheelIron", Lathe("Film_WheelIron", Band(0.500f, 0.531f, 0.040f, 0.005f), 96), Iron(), r.transform, Vector3.zero, q));
            }
            // колесо стоит на камнях, а не в них: кузов приподнимаем на недостающее
            var w = cart.GetComponentsInChildren<MeshRenderer>().FirstOrDefault(x => x.name.StartsWith("wheel_")); if (w)
            {
                float sunk = cart.position.y + 0.531f * w.transform.lossyScale.y - w.transform.position.y; var top = w.transform; while (top.parent != cart) top = top.parent;
                if (sunk > 0f && sunk < 0.2f) top.localPosition += Vector3.up * sunk / cart.lossyScale.y;
                _log.AppendLine($"  колесо утоплено на {sunk:0.000} м, поднят узел {top.name}");
            }
            _log.AppendLine($"  гладких колёс: {n}");
        }

        /// <summary>Золотой пояс у шатра-фонаря на макушке купола (сверху он — центр круга).</summary>
        private protected void LanternBand()
        {
            var g = LitMat("goldband", null, new Color(1f, 0.70f, 0.20f), 0.66f); g.SetFloat("_Metallic", 0.72f);
            Piece("LanternBand", Lathe("Film_LanternBand", Band(5.15f, 5.56f, 0.205f, 0.05f), 160), g, null, new Vector3(0f, 30.59f, 0f), Quaternion.identity);
        }

        private protected Texture2D _txSumalak;
        /// <summary>Сумаляк: густая медовая гладь, закрученная веслом. Возвращает поверхность — её можно медленно крутить.</summary>
        private protected Transform Sumalak(Transform pot)
        {
            var root = new GameObject("Film_Sumalak").transform; root.SetPositionAndRotation(pot.TransformPoint(0f, 0.684f, 0f), pot.rotation); _spawned.Add(root.gameObject);
            float Fold(float k, float a) => Mathf.Sin(a * 2f + k * 21f + 1.6f * Mathf.Sin(a + 0.7f)) * Mathf.Clamp01(k * 5f) * Mathf.Clamp01((1f - k) * 4f);
            var tex = _txSumalak ??= Tex(768, (x, y) =>
            {
                float k = Mathf.Sqrt(x * x + y * y), a = Mathf.Atan2(x, y), f = 0.5f + 0.5f * Fold(k, a), n = Fbm(x * 9f + 40f, y * 9f + 40f);
                var c = Color.Lerp(new Color(0.20f, 0.065f, 0.018f), new Color(0.47f, 0.20f, 0.060f), Mathf.Clamp01(0.30f * f + 0.75f * n)); c.a = 1f; return c;
            });
            IronRim(root, 0.598f, 0.640f, 0.063f);
            return Piece("Sumalak", Mound("Film_Sumalak", 0.602f, (k, a) => 0.0085f * Fold(k, a) - 0.010f * (1f - k) + 0.004f * Fbm(k * Mathf.Sin(a) * 6f + 20f, k * Mathf.Cos(a) * 6f + 20f), 128, 64), LitMat("sumalak", tex, Color.white, 0.80f), root, Vector3.zero, Quaternion.identity, false).transform;
        }

        // ------------------------------------------------------------------ стол под скатертью
        private protected Texture2D _txLinen;
        /// <summary>Стол для съёмки: скатерть лежит сверху и волнами спадает вперёд (+Z). Возвращает середину столешницы.</summary>
        private protected Transform ClothTable(Vector3 at, float yaw, float w, float d, int cloth, float scale = 1.25f)
        {
            at.y = Ground(at) + 0.86f;
            var root = new GameObject("Film_Table").transform; _spawned.Add(root.gameObject); root.SetPositionAndRotation(at, Quaternion.Euler(0f, yaw, 0f));
            const int NX = 140, NS = 60; float drop = 0.62f, len = d + drop; var v = new List<Vector3>(); var uv = new List<Vector2>(); var t = new List<int>();
            for (int j = 0; j <= NS; j++) for (int i = 0; i <= NX; i++)
            {
                float s = len * j / NS, x = (i / (float)NX - 0.5f) * w, over = Mathf.Max(0f, s - d), y, z;
                const float rr = 0.022f; float arc = rr * Mathf.PI * 0.5f;                       // кромка стола скруглена
                if (over <= 0f) { y = 0f; z = s - d * 0.5f; } else if (over < arc) { float a = over / rr; y = -rr * (1f - Mathf.Cos(a)); z = d * 0.5f + rr * Mathf.Sin(a); } else { y = -rr - (over - arc); z = d * 0.5f + rr; }
                float fold = Mathf.Clamp01(over / drop), wave = Mathf.Sin(x * 21f + 0.7f) * 0.55f + Mathf.Sin(x * 37f + 2.1f) * 0.3f + Mathf.Sin(x * 9f) * 0.4f;
                z += wave * 0.034f * fold; y += (Fbm(x * 5f + 9f, s * 5f + 9f) - 0.5f) * 0.004f;
                v.Add(new Vector3(x, y, z)); uv.Add(new Vector2(x * scale + 0.5f, s * scale));
            }
            for (int j = 0; j < NS; j++) for (int i = 0; i < NX; i++) { int a = j * (NX + 1) + i, b = a + NX + 1; t.AddRange(new[] { a, b, b + 1, a, b + 1, a + 1 }); }
            var m = new Mesh { name = "Film_TableCloth" }; m.SetVertices(v); m.SetUVs(0, uv); m.SetTriangles(t, 0); m.RecalculateNormals(); m.RecalculateTangents(); m.RecalculateBounds();
            Piece("TableCloth", m, cloth >= 0 ? SilkMat(cloth) : LitMat("linen" + cloth, _txLinen ??= Tex(512, (x, y) => { float a = 0.5f + 0.5f * Mathf.Sin(x * 804f), b = 0.5f + 0.5f * Mathf.Sin(y * 804f), n = Fbm(x * 40f + 90f, y * 6f + 90f), k = 0.62f + 0.30f * Mathf.Max(a, b) + 0.34f * (n - 0.5f); return new Color(k, k, k, 1f); }), cloth == -1 ? new Color(0.070f, 0.105f, 0.235f) : cloth == -2 ? new Color(0.66f, 0.51f, 0.33f) : new Color(0.24f, 0.040f, 0.050f), 0.16f), root, Vector3.zero, Quaternion.identity);
            return root;
        }

        // ------------------------------------------------------------------ пряности
        private protected static readonly (string key, Color col, Food seed, int n)[] SpiceKind =
        {
            ("turmeric", new(0.95f, 0.60f, 0.05f), Food.Straw, 0), ("paprika", new(0.74f, 0.10f, 0.03f), Food.RedChilli, 260), ("cumin", new(0.46f, 0.30f, 0.13f), Food.Cumin, 2600), ("sumac", new(0.40f, 0.04f, 0.09f), Food.Barberry, 420),
            ("coriander", new(0.66f, 0.50f, 0.25f), Food.Coriander, 1500), ("mint", new(0.32f, 0.42f, 0.14f), Food.GreenChilli, 700), ("saffron", new(0.86f, 0.26f, 0.03f), Food.Carrot, 380), ("pepper", new(0.12f, 0.10f, 0.08f), Food.Pepper, 1700), ("ginger", new(0.93f, 0.80f, 0.55f), Food.Sesame, 200),
        };

        /// <summary>Чаша с горкой пряности. Возвращает вершину горки.</summary>
        private protected Vector3 SpiceBowl(Transform table, Vector3 at, int kind, float scale = 1f)
        {
            var (key, col, seed, count) = SpiceKind[kind]; var rnd = new System.Random(100 + kind); float Rn(float a, float b) => a + (b - a) * (float)rnd.NextDouble();
            var root = new GameObject("Film_Spice").transform; root.SetParent(table, false); root.localPosition = at; root.localScale = Vector3.one * scale; root.localRotation = Quaternion.Euler(0f, kind * 47f, 0f);
            _bowl ??= Lathe("Film_Bowl", new Vector2[] { new(0.002f, 0f), new(0.055f, 0f), new(0.060f, 0.004f), new(0.086f, 0.012f), new(0.106f, 0.034f), new(0.114f, 0.052f), new(0.1195f, 0.0545f), new(0.121f, 0.058f), new(0.1185f, 0.061f), new(0.113f, 0.059f), new(0.106f, 0.048f) }, 96);
            var copper = LitMat("copper", _txHammer ??= Tex(512, (x, y) => { float n = Mathf.PerlinNoise(x * 24f + 40f, y * 9f + 40f); return Color.Lerp(new Color(0.72f, 0.36f, 0.20f), new Color(1f, 0.62f, 0.40f), n); }), Color.white, 0.80f); copper.SetFloat("_Metallic", 1f);
            Piece("Bowl", _bowl, copper, root, Vector3.zero, Quaternion.identity);
            const float R = 0.110f, y0 = 0.050f; float H = 0.088f, sd = kind * 3.7f + 11f;
            // насыпь: склон прямой, вершина чуть скруглена, кое-где осыпалось
            float Hh(float k, float a) => y0 + H * (1f - (Mathf.Sqrt(k * k + 0.006f) - 0.0775f) / 0.925f) * (1f - 0.10f * Mathf.Pow(k, 6f)) + 0.012f * (Fbm(Mathf.Sin(a) * k * 3f + sd, Mathf.Cos(a) * k * 3f + sd) - 0.5f) * Mathf.Clamp01(k * 4f);
            var tx = Tex(512, (x, y) =>
            {
                float g = Hash01(x, y), n = Fbm(x * 7f + sd, y * 7f + sd), fine = Mathf.PerlinNoise(x * 95f + sd, y * 95f + sd);
                var c = col * (0.66f + 0.34f * n + 0.26f * fine + 0.16f * (g - 0.5f)); c.a = 1f; return c;
            });
            Piece("Powder", Mound("Film_Powder", R, Hh, 96, 44), LitMat("spice_" + key, tx, Color.white, 0.10f), root, Vector3.zero, Quaternion.identity);
            if (count > 0)
            {
                var h = new Heap(); bool flat = kind is 5 or 1, round = kind is 4 or 7; float len = round ? 0.0021f : flat ? 0.0030f : kind == 2 ? 0.0032f : 0.0016f;
                for (int i = 0; i < count; i++)
                {
                    float a = Rn(0f, Mathf.PI * 2f), k = Mathf.Sqrt((float)rnd.NextDouble()) * 0.99f, s = Rn(0.8f, 1.25f);
                    var half = round ? Vector3.one * len * s : flat ? new Vector3(len, 0.0003f, len * 0.6f) * s : kind == 2 ? new Vector3(len, 0.00075f, 0.00075f) * s : Vector3.one * len * 0.7f * s;
                    h.Add(seed, (float)rnd.NextDouble(), new Vector3(Mathf.Sin(a) * k * R, Hh(k, a) + 0.0006f, Mathf.Cos(a) * k * R), Quaternion.Euler(Rn(-25f, 25f), Rn(0f, 360f), Mathf.Rad2Deg * 0.6f + Rn(-20f, 20f)), half, round ? 7 : 5, round ? 5 : 3);
                }
                // просыпалось на скатерть
                for (int i = 0; i < 46; i++) { float a = Rn(0f, Mathf.PI * 2f), k = Rn(0.125f, 0.19f); h.Add(seed, (float)rnd.NextDouble(), new Vector3(Mathf.Sin(a) * k, 0.0012f, Mathf.Cos(a) * k), Quaternion.Euler(0f, Rn(0f, 360f), 0f), new Vector3(len, Mathf.Min(len, 0.0009f), len * 0.5f), 5, 3); }
                Piece("Seeds", h.Build("Film_Seeds"), FoodMat(0.28f), root, Vector3.zero, Quaternion.identity, false);
            }
            return root.TransformPoint(0f, y0 + H, 0f);
        }
        private protected Mesh _bowl, _crumb; Texture2D _txHammer;
        private protected static float Hash01(float x, float y) { float h = Mathf.Sin(x * 1271.7f + y * 3117.3f) * 43758.5453f; return h - Mathf.Floor(h); }

        private protected Texture2D _txWood;
        private protected void Step(Transform table, float w, float h, float d, float z)
        {
            var g = GameObject.CreatePrimitive(PrimitiveType.Cube); Destroy(g.GetComponent<Collider>()); g.transform.SetParent(table, false); g.transform.localPosition = new Vector3(0f, h * 0.5f, z); g.transform.localScale = new Vector3(w, h, d);
            g.GetComponent<MeshRenderer>().sharedMaterial = Walnut();
        }
        private protected Material Walnut() => LitMat("walnut", _txWood ??= Tex(256, (x, y) => Color.Lerp(new Color(0.20f, 0.10f, 0.05f), new Color(0.42f, 0.23f, 0.11f), Fbm(x * 2f + 9f, y * 26f + 9f))), Color.white, 0.42f);

        /// <summary>Девять чаш в два ряда, палочки корицы и стручки между ними. Возвращает вершину горки, на которую сыплют.</summary>
        private protected Vector3 SpiceTable(Transform table)
        {
            Step(table, 1.5f, 0.07f, 0.29f, -0.25f);
            var tip = Vector3.zero; int[] front = { 3, 2, 1, 0 }, back = { 5, 8, 6, 7, 4 };
            for (int i = 0; i < 4; i++) { var p = SpiceBowl(table, new Vector3(-0.39f + 0.26f * i, 0.001f, 0.02f), front[i]); if (front[i] == 1) tip = p; }
            for (int i = 0; i < 5; i++) SpiceBowl(table, new Vector3(-0.52f + 0.26f * i, 0.071f, -0.245f), back[i], 0.94f);
            var h = new Heap(); var rnd = new System.Random(5); float Rn(float a, float b) => a + (b - a) * (float)rnd.NextDouble();
            for (int i = 0; i < 7; i++) h.Add(Food.Cinnamon, Rn(0.2f, 0.9f), new Vector3(-0.27f + Rn(-0.02f, 0.02f), 0.007f + 0.011f * (i % 3), 0.215f + 0.013f * (i / 3)), Quaternion.Euler(0f, 12f + Rn(-9f, 9f), 0f), new Vector3(0.062f, 0.0062f, 0.0062f), 14, 6, 0.55f, 0f, 0.10f, i);
            for (int i = 0; i < 9; i++) h.Add(Food.RedChilli, Rn(0.2f, 1f), new Vector3(0.13f + Rn(-0.07f, 0.07f), 0.010f + 0.004f * (i % 3), 0.225f + Rn(-0.022f, 0.022f)), Quaternion.Euler(Rn(-6f, 6f), Rn(-50f, 50f), Rn(-4f, 4f)), new Vector3(0.036f, 0.0072f, 0.0082f), 14, 12, 0.92f, Rn(0.08f, 0.24f), 0.10f, i);
            Piece("Sticks", h.Build("Film_Sticks"), FoodMat(0.66f), table, Vector3.zero, Quaternion.identity);
            return tip;
        }

        /// <summary>Щепоть сыплется тонкой струйкой на вершину горки; вокруг встаёт лёгкая пыль.</summary>
        private protected void SpicePour(Vector3 tip, Color col, float height)
        {
            // непрозрачные крупинки пишут глубину: струйка остаётся в фокусе, а не мылится вместе с фоном
            if (!_crumb) { var h = new Heap(); h.Add(Food.RedChilli, 0.6f, Vector3.zero, Quaternion.identity, new Vector3(0.62f, 0.42f, 0.46f), 6, 3); _crumb = h.Build("Film_Crumb"); }
            var ps = Fx("Pour", LitMat("pour", null, col, 0.08f), 5000, ParticleSystemRenderMode.Mesh);
            var r = ps.GetComponent<ParticleSystemRenderer>(); r.mesh = _crumb; r.enableGPUInstancing = false; r.receiveShadows = true;
            ps.transform.position = tip + Vector3.up * height; ps.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
            float v0 = 0.35f, life = (-v0 + Mathf.Sqrt(v0 * v0 + 2f * 9.81f * height)) / 9.81f;
            var main = ps.main; main.startLifetime = life; main.startSpeed = v0; main.startSize = Rnd(0.0014f, 0.0040f); main.gravityModifier = 1f;
            main.startRotation3D = true; main.startRotationX = main.startRotationY = main.startRotationZ = Rnd(0f, 6.28f);
            var sh = ps.shape; sh.enabled = true; sh.shapeType = ParticleSystemShapeType.Cone; sh.angle = 1.1f; sh.radius = 0.005f;
            var em = ps.emission; em.rateOverTime = 5200f; main.prewarm = true; ps.Play();
            var dust = col; dust.a = 0.16f;
            Steam(tip + Vector3.down * 0.005f, 0.018f, 26f, 0.05f, 0.09f, dust, 0.14f, 0.9f);
        }

        // ------------------------------------------------------------------ лепёшки
        private protected Texture2D _txBread; readonly Mesh[] _bread = new Mesh[3]; readonly Mesh[] _breadSeeds = new Mesh[3];
        private protected static float BreadDots(float k, float a) { float d = 1f; void Ring(float r, int n, float off) { float da = Mathf.Repeat(a / (Mathf.PI * 2f) * n + off, 1f) - 0.5f; d = Mathf.Min(d, Mathf.Sqrt((k - r) * (k - r) + Mathf.Pow(da * Mathf.PI * 2f * r / n, 2f))); } d = k; Ring(0.10f, 7, 0f); Ring(0.19f, 13, 0.5f); Ring(0.28f, 19, 0f); Ring(0.37f, 26, 0.5f); return d; }

        /// <summary>Ташкентская лепёшка: пышный румяный борт, продавленная середина с узором чекича, кунжут и седана.</summary>
        private protected void Bread(Transform parent, Vector3 at, Quaternion q, int kind, float scale = 1f)
        {
            const float R = 0.142f; kind %= 3; float sd = 40f + kind * 9.1f;
            float Edge(float a) => 1f + 0.018f * Mathf.Sin(a * 3f + sd) + 0.012f * Mathf.Sin(a * 7f + sd * 2f);
            float Hh(float k, float a)
            {
                float y = k < 0.74f ? Mathf.Lerp(0.0125f, 0.0415f, Mathf.SmoothStep(0f, 1f, (k - 0.43f) / 0.31f)) : 0.0415f * Mathf.Sqrt(Mathf.Max(0f, 1f - Mathf.Pow((k - 0.74f) / 0.26f, 2f)));
                float n = Fbm(Mathf.Sin(a) * k * 6f + sd, Mathf.Cos(a) * k * 6f + sd) - 0.5f;
                return y + n * 0.010f * Mathf.Clamp01(k * 1.6f) * (k < 0.97f ? 1f : 0f) - 0.0048f * Mathf.Exp(-Mathf.Pow(BreadDots(k, a) / 0.017f, 2f)) * (k < 0.45f ? 1f : 0f);
            }
            _txBread ??= Tex(1024, (x, y) =>
            {
                float k = Mathf.Sqrt(x * x + y * y), a = Mathf.Atan2(x, y), n = Fbm(x * 5f + 60f, y * 5f + 60f), fine = Fbm(x * 26f + 80f, y * 26f + 80f);
                Color pale = new(0.90f, 0.77f, 0.55f), gold = new(0.78f, 0.49f, 0.20f), brown = new(0.52f, 0.26f, 0.09f), burnt = new(0.30f, 0.13f, 0.05f);
                float rim = Mathf.SmoothStep(0f, 1f, (k - 0.40f) / 0.22f), top = Mathf.Exp(-Mathf.Pow((k - 0.72f) / 0.17f, 2f));
                var c = Color.Lerp(pale, gold, Mathf.Clamp01(rim * 0.85f + (n - 0.5f) * 0.9f)); c = Color.Lerp(c, brown, Mathf.Clamp01(top * (n * 1.7f - 0.45f)));
                c = Color.Lerp(c, burnt, Mathf.Clamp01((fine - 0.66f) * 5f) * top * 0.55f);                            // пузырьки у стенки тандыра
                if (k < 0.45f) c = Color.Lerp(c, brown, 0.85f * Mathf.Exp(-Mathf.Pow(BreadDots(k, a) / 0.015f, 2f)));
                c *= 0.93f + 0.14f * fine; c.a = 1f; return c;
            });
            if (!_bread[kind])
            {
                var m = Mound("Film_Bread" + kind, R, Hh, 180, 76); var v = m.vertices; for (int i = 0; i < v.Length; i++) { float e = Edge(Mathf.Atan2(v[i].x, v[i].z)); v[i].x *= e; v[i].z *= e; } m.vertices = v; m.RecalculateNormals(); _bread[kind] = m;
                var h = new Heap(); var rnd = new System.Random(kind + 3); float Rn(float a, float b) => a + (b - a) * (float)rnd.NextDouble();
                for (int i = 0; i < 230; i++)
                {
                    bool black = i % 4 == 0; float a = Rn(0f, Mathf.PI * 2f), k = black ? Rn(0.03f, 0.56f) : Mathf.Sqrt(Rn(0.02f, 0.72f));
                    h.Add(black ? Food.Nigella : Food.Sesame, (float)rnd.NextDouble(), new Vector3(Mathf.Sin(a) * k * R, Hh(k, a) + 0.0006f, Mathf.Cos(a) * k * R), Quaternion.Euler(Rn(-14f, 14f), Rn(0f, 360f), Rn(-14f, 14f)), black ? new Vector3(0.0019f, 0.0009f, 0.0010f) : new Vector3(0.0027f, 0.0009f, 0.0016f), 6, 4);
                }
                _breadSeeds[kind] = h.Build("Film_BreadSeeds");
            }
            var g = Piece("Bread", _bread[kind], LitMat("bread", _txBread, Color.white, 0.34f), parent, at, q); g.transform.localScale = Vector3.one * scale;
            Piece("BreadSeeds", _breadSeeds[kind], FoodMat(0.36f), g.transform, Vector3.zero, Quaternion.identity, false);
            // спинка, чтобы стоящая лепёшка не просвечивала сзади
            Piece("BreadBack", _breadBack ??= Mound("Film_BreadBack", R * 0.99f, (k, a) => 0f, 64, 4), LitMat("breadback", null, new Color(0.80f, 0.58f, 0.30f), 0.12f), g.transform, Vector3.zero, Quaternion.Euler(180f, 0f, 0f));
        }
        private protected Mesh _breadBack;

        /// <summary>Лепёшки веером в два ряда, как в колясках на Чорсу.</summary>
        private protected void BreadTable(Transform table)
        {
            Step(table, 1.45f, 0.085f, 0.24f, -0.225f);
            for (int i = 0; i < 6; i++) Bread(table, new Vector3(-0.52f + 0.205f * i, 0.205f + 0.004f * (i % 2), -0.205f + 0.010f * i), Quaternion.Euler(0f, 5f - 2f * i, 0f) * Quaternion.Euler(58f, 0f, 0f) * Quaternion.Euler(0f, 50f * i, 0f), i, 1.02f);
            for (int i = 0; i < 5; i++) Bread(table, new Vector3(-0.42f + 0.205f * i, 0.082f, 0.045f + 0.014f * i), Quaternion.Euler(0f, 6f - 3f * i, 0f) * Quaternion.Euler(33f, 0f, 0f) * Quaternion.Euler(0f, 71f * i, 0f), i + 1);
            Bread(table, new Vector3(0.30f, 0.004f, 0.27f), Quaternion.Euler(0f, 20f, 0f), 2, 0.92f);
        }

        // ------------------------------------------------------------------ крылья
        private protected Mesh _wingArm, _wingHand; private protected readonly List<Renderer> _foldedOff = new();

        private protected static Mesh TwoSided(string name, List<Vector3> v, List<Vector2> uv, List<int> t)
        {
            int n = v.Count, k = t.Count; for (int i = 0; i < n; i++) { v.Add(v[i]); uv.Add(uv[i]); } for (int i = 0; i < k; i += 3) { t.Add(t[i] + n); t.Add(t[i + 2] + n); t.Add(t[i + 1] + n); }
            var m = new Mesh { name = name }; m.SetVertices(v); m.SetUVs(0, uv); m.SetTriangles(t, 0); m.RecalculateNormals(); m.RecalculateBounds(); return m;
        }

        /// <summary>В модели голубя крылья сложены, в полёте размаха не видно. Как только птица оторвалась от земли, у неё расправленные крылья: плечо машет, кисть с перьями отстаёт.</summary>
        private protected void OpenWings(PigeonFlock flock)
        {
            if (!flock) return;
            if (!_wingArm)
            {
                List<Vector3> v = new(); List<Vector2> uv = new(); List<int> t = new();
                for (int i = 0; i <= 6; i++) for (int j = 0; j <= 5; j++) { float x = i / 6f, c = j / 5f, z0 = Mathf.Lerp(0.052f, 0.066f, x), z1 = Mathf.Lerp(-0.080f, -0.062f, x) - 0.006f * Mathf.Abs(Mathf.Sin(x * 12f)); v.Add(new Vector3(x * 0.135f, 0.014f * Mathf.Sin(c * Mathf.PI) * (1f - 0.4f * x), Mathf.Lerp(z0, z1, c))); uv.Add(new Vector2(0.25f, c)); }
                for (int i = 0; i < 6; i++) for (int j = 0; j < 5; j++) { int a = i * 6 + j; t.AddRange(new[] { a, a + 6, a + 1, a + 1, a + 6, a + 7 }); }
                _wingArm = TwoSided("Film_WingArm", v, uv, t); v = new(); uv = new(); t = new();
                for (int f = 0; f < 9; f++)
                {
                    float s = f / 8f, ang = Mathf.Lerp(-84f, -14f, Mathf.Pow(s, 0.85f)) * Mathf.Deg2Rad, L = Mathf.Lerp(0.098f, 0.176f, Mathf.Pow(s, 0.8f)) * (f == 8 ? 0.93f : 1f), w = 0.0145f; int b = v.Count;
                    Vector3 o = new(0.052f * s, 0.0012f * f, Mathf.Lerp(0.020f, 0.058f, s)), d = new(Mathf.Cos(ang), 0f, Mathf.Sin(ang)), n = new(-d.z, 0f, d.x);
                    for (int j = 0; j <= 7; j++) { float k = j / 7f, ww = w * Mathf.Sqrt(Mathf.Clamp01(1.02f - Mathf.Pow(k, 5f))) * (0.75f + 0.25f * k); var c = o + d * (L * k) + Vector3.up * (0.010f * Mathf.Sin(k * Mathf.PI * 0.5f)); v.Add(c - n * ww); v.Add(c + n * ww); uv.Add(new Vector2(0.75f, k)); uv.Add(new Vector2(0.75f, k)); }
                    for (int j = 0; j < 7; j++) { int a = b + j * 2; t.AddRange(new[] { a, a + 1, a + 2, a + 2, a + 1, a + 3 }); }
                }
                _wingHand = TwoSided("Film_WingHand", v, uv, t);
            }
            var mat = LitMat("wing", _txWing ??= Tex(128, (x, y) =>
            {
                float k = y * 0.5f + 0.5f; Color grey = new(0.60f, 0.65f, 0.72f), dark = new(0.15f, 0.16f, 0.20f), pale = new(0.80f, 0.83f, 0.87f);
                if (x < 0f) return Color.Lerp(Color.Lerp(grey, pale, k * 0.5f), dark, Mathf.Exp(-Mathf.Pow((k - 0.66f) / 0.05f, 2f)) + Mathf.Exp(-Mathf.Pow((k - 0.88f) / 0.05f, 2f)));
                return Color.Lerp(pale, dark, Mathf.SmoothStep(0f, 1f, (k - 0.25f) / 0.6f));
            }), Color.white, 0.22f);
            int id = 0;
            foreach (Transform bird in flock.transform)
            {
                var folded = bird.GetComponentsInChildren<Renderer>(true).Where(r => r.name.StartsWith("wing_") && r.enabled).ToList(); _foldedOff.AddRange(folded);
                var arm = new Transform[2]; var hand = new Transform[2];
                for (int s = 0; s < 2; s++)
                {
                    float side = s == 0 ? -1f : 1f;
                    var a = Piece("WingArm", _wingArm, mat, bird, new Vector3(side * 0.030f, 0.112f, 0.030f), Quaternion.identity); a.transform.localScale = new Vector3(side, 1f, 1f); _spawned.Add(a);
                    var h = Piece("WingHand", _wingHand, mat, a.transform, new Vector3(0.128f, 0f, 0f), Quaternion.identity); arm[s] = a.transform; hand[s] = h.transform; a.SetActive(false);
                }
                float y0 = bird.position.y, ph = Hash(id, 77, 0f, 1f), rate = Hash(id++, 78, 4.6f, 5.8f), air = 0f;
                _late.Add(() =>
                {
                    if (!bird || !arm[0]) return;
                    bool up = bird.position.y > y0 + 0.012f; foreach (var r in folded) if (r) r.enabled = !up;
                    air = up ? air + Time.deltaTime : 0f; ph += Time.deltaTime * Mathf.Lerp(rate * 1.35f, rate, air / 1.2f);
                    float w = ph * Mathf.PI * 2f, amp = Mathf.Lerp(60f, 44f, air / 1.5f), a = 14f + amp * Mathf.Sin(w + 0.35f * Mathf.Sin(w)), hnd = 34f * Mathf.Sin(w - 1.05f) - 6f, twist = -14f * Mathf.Cos(w);
                    for (int s = 0; s < 2; s++) { arm[s].gameObject.SetActive(up); arm[s].localRotation = Quaternion.Euler(twist, 0f, (s == 0 ? -1f : 1f) * a); hand[s].localRotation = Quaternion.Euler(twist * 0.6f, 0f, hnd); }
                });
            }
        }
        private protected Texture2D _txWing;
    }
}
