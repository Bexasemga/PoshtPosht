using System.Collections.Generic;
using UnityEngine;

namespace Posht.UI
{
    /// <summary>Иконки экранных кнопок. Рисуются кодом (без ассетов), белые — цвет даёт кнопка.</summary>
    public enum GameIcon
    {
        None, Take, Place, Release, Mount, Cart, Shout, Urge, Gas, Brake, Drift, View, Exit, ArrowLeft, ArrowRight, Action,
        /// <summary>Значки мест на мини-карте: мелкие, поэтому сплошные, а не линейные.</summary>
        MapRope, MapAnvil, MapSamovar, MapHouse, MapBread, MapKazan, MapDome
    }

    /// <summary>
    /// Процедурные спрайты экранных кнопок (2026-12-13, минимализм с восточной ноткой): ровный диск,
    /// тонкое кольцо, восьмиконечная звезда-гирих и тонкие линейные иконки (signed distance fields).
    /// Создаются один раз за запуск и кэшируются.
    /// </summary>
    public static class GameButtonArt
    {
        const int N = 256;
        static Sprite _flat, _ring, _star;
        static readonly Dictionary<GameIcon, Sprite> _icons = new();

        /// <summary>Ровный диск — заливка кнопки.</summary>
        public static Sprite Flat => _flat ??= Make((u, v, d) => Mathf.Clamp01(0.5f - (d - 0.98f) * N * 0.5f));
        /// <summary>Тонкое кольцо по краю.</summary>
        public static Sprite Ring => _ring ??= Make((u, v, d) => Mathf.Clamp01(0.5f - (Mathf.Abs(d - 0.965f) - 0.016f) * N * 0.5f));
        /// <summary>
        /// Восьмиконечная звезда (два квадрата, повёрнутых на 45°) тонкой линией — мотив гириха
        /// с изразцов Ташкента. Углы на краю спрайта.
        /// </summary>
        public static Sprite Star => _star ??= Make((u, v, d) =>
        {
            float x = (u - 0.5f) * 2f, y = (v - 0.5f) * 2f;
            const float h = 0.69f, t = 0.011f;
            float s1 = Mathf.Abs(Mathf.Max(Mathf.Abs(x), Mathf.Abs(y)) - h) - t;
            float rx = (x + y) * 0.70710678f, ry = (x - y) * 0.70710678f;
            float s2 = Mathf.Abs(Mathf.Max(Mathf.Abs(rx), Mathf.Abs(ry)) - h) - t;
            return Mathf.Clamp01(0.5f - Mathf.Min(s1, s2) * N * 0.5f);
        });

        public static Sprite Icon(GameIcon icon)
        {
            if (icon == GameIcon.None) return null;
            if (_icons.TryGetValue(icon, out var s) && s) return s;
            return _icons[icon] = MakeIcon(IconSdf(icon));
        }

        // ------------------------------------------------------------------ генерация

        delegate float Alpha(float u, float v, float d);

        static Sprite Make(Alpha alpha)
        {
            var tex = new Texture2D(N, N, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            var px = new Color32[N * N];
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    float u = (x + 0.5f) / N, v = (y + 0.5f) / N;
                    float d = Vector2.Distance(new Vector2(u, v), new Vector2(0.5f, 0.5f)) * 2f;
                    px[y * N + x] = new Color32(255, 255, 255, (byte)(Mathf.Clamp01(alpha(u, v, d)) * 255));
                }
            tex.SetPixels32(px);
            tex.Apply(false, true);
            return Sprite.Create(tex, new Rect(0, 0, N, N), new Vector2(0.5f, 0.5f), 100f);
        }

        delegate float Sdf(Vector2 p);

        static Sprite MakeIcon(Sdf sdf)
        {
            const int n = 160;
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[n * n];
            float pxSize = 2f / n;
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    var p = new Vector2((x + 0.5f) / n * 2f - 1f, (y + 0.5f) / n * 2f - 1f);
                    float a = Mathf.Clamp01(0.5f - sdf(p) / pxSize);
                    px[y * n + x] = new Color32(255, 255, 255, (byte)(a * 255));
                }
            tex.SetPixels32(px);
            tex.Apply(false, true);
            return Sprite.Create(tex, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f), 100f);
        }

        // ------------------------------------------------------------------ SDF-примитивы (координаты −1..1, y вверх)

        static float Circle(Vector2 p, Vector2 c, float r) => (p - c).magnitude - r;
        static float RingD(Vector2 p, Vector2 c, float r, float th) => Mathf.Abs((p - c).magnitude - r) - th;

        static float Seg(Vector2 p, Vector2 a, Vector2 b, float r)
        {
            Vector2 pa = p - a, ba = b - a;
            float h = Mathf.Clamp01(Vector2.Dot(pa, ba) / Vector2.Dot(ba, ba));
            return (pa - ba * h).magnitude - r;
        }

        static float Poly(Vector2 p, float r, params Vector2[] pts)
        {
            float d = float.MaxValue;
            for (int i = 0; i + 1 < pts.Length; i++) d = Mathf.Min(d, Seg(p, pts[i], pts[i + 1], r));
            return d;
        }

        static float Box(Vector2 p, Vector2 c, Vector2 half, float round)
        {
            var q = new Vector2(Mathf.Abs(p.x - c.x), Mathf.Abs(p.y - c.y)) - half + Vector2.one * round;
            return new Vector2(Mathf.Max(q.x, 0), Mathf.Max(q.y, 0)).magnitude + Mathf.Min(Mathf.Max(q.x, q.y), 0) - round;
        }

        /// <summary>Выпуклый многоугольник (порядок вершин любой).</summary>
        static float Convex(Vector2 p, params Vector2[] v)
        {
            float area = 0f;
            for (int i = 0; i < v.Length; i++) { var a0 = v[i]; var b0 = v[(i + 1) % v.Length]; area += a0.x * b0.y - b0.x * a0.y; }
            float flip = area < 0 ? -1f : 1f;
            float inside = float.MinValue, edge = float.MaxValue;
            for (int i = 0; i < v.Length; i++)
            {
                Vector2 a = v[i], b = v[(i + 1) % v.Length], e = b - a;
                var nrm = new Vector2(e.y, -e.x).normalized * flip; // наружу
                inside = Mathf.Max(inside, Vector2.Dot(p - a, nrm));
                edge = Mathf.Min(edge, Seg(p, a, b, 0f));
            }
            return inside > 0 ? edge : inside;
        }

        /// <summary>Дуга кольца: угол точки в [from, to] (радианы, через верх, from &lt; to).</summary>
        static float Arc(Vector2 p, Vector2 c, float r, float th, float from, float to)
        {
            var q = p - c;
            float a = Mathf.Atan2(q.y, q.x);
            if (a < from) a += Mathf.PI * 2f;
            if (a >= from && a <= to) return Mathf.Abs(q.magnitude - r) - th;
            Vector2 e1 = c + new Vector2(Mathf.Cos(from), Mathf.Sin(from)) * r, e2 = c + new Vector2(Mathf.Cos(to), Mathf.Sin(to)) * r;
            return Mathf.Min((p - e1).magnitude, (p - e2).magnitude) - th;
        }

        static float Union(params float[] d) { float m = float.MaxValue; foreach (var x in d) m = Mathf.Min(m, x); return m; }
        /// <summary>a без b с зазором gap (чтобы фигуры не сливались).</summary>
        static float Cut(float a, float b, float gap) => Mathf.Max(a, -(b - gap));

        static Vector2 V(float x, float y) => new(x, y);

        const float L = 0.065f; // толщина линии иконок

        static Sdf IconSdf(GameIcon icon)
        {
            switch (icon)
            {
                case GameIcon.Take:
                case GameIcon.Action:
                    return p => Union(
                        Poly(p, L, V(-0.6f, -0.2f), V(-0.6f, -0.72f), V(0.6f, -0.72f), V(0.6f, -0.2f)),
                        Seg(p, V(0, -0.38f), V(0, 0.72f), L),
                        Poly(p, L, V(-0.32f, 0.42f), V(0, 0.74f), V(0.32f, 0.42f)));
                case GameIcon.Place:
                    return p => Union(
                        Poly(p, L, V(-0.6f, -0.2f), V(-0.6f, -0.72f), V(0.6f, -0.72f), V(0.6f, -0.2f)),
                        Seg(p, V(0, 0.74f), V(0, -0.4f), L),
                        Poly(p, L, V(-0.32f, -0.08f), V(0, -0.4f), V(0.32f, -0.08f)));
                case GameIcon.Release:
                    return p => Union(
                        Poly(p, L, V(-0.25f, 0.45f), V(-0.68f, 0f), V(-0.25f, -0.45f)),
                        Poly(p, L, V(0.25f, 0.45f), V(0.68f, 0f), V(0.25f, -0.45f)));
                case GameIcon.Mount: // стул: спинка, сиденье, ножки — «сесть»
                    return p => Union(
                        Poly(p, L, V(-0.38f, 0.72f), V(-0.38f, -0.72f)),
                        Poly(p, L, V(-0.38f, -0.04f), V(0.46f, -0.04f), V(0.46f, -0.72f)));
                case GameIcon.Cart:
                    return p => Union(
                        Poly(p, L, V(-0.82f, 0.26f), V(-0.55f, -0.18f), V(0.2f, -0.18f), V(0.5f, 0.26f), V(-0.82f, 0.26f)),
                        RingD(p, V(0.15f, -0.5f), 0.17f, L * 0.9f),
                        Seg(p, V(0.5f, 0.26f), V(0.86f, 0.5f), L));
                case GameIcon.Shout:
                    return p => Union(
                        Poly(p, L, V(-0.55f, 0.17f), V(0.1f, 0.48f), V(0.1f, -0.48f), V(-0.55f, -0.17f), V(-0.55f, 0.17f)),
                        Arc(p, V(0.1f, 0), 0.36f, L, -0.7f, 0.7f),
                        Arc(p, V(0.1f, 0), 0.62f, L, -0.6f, 0.6f));
                case GameIcon.Urge:
                    return p => Union(
                        Poly(p, L, V(-0.58f, 0.46f), V(-0.14f, 0f), V(-0.58f, -0.46f)),
                        Poly(p, L, V(0.0f, 0.46f), V(0.44f, 0f), V(0.0f, -0.46f)));
                case GameIcon.Gas:
                    return p => Union(
                        Poly(p, L, V(-0.48f, 0.02f), V(0f, 0.48f), V(0.48f, 0.02f)),
                        Poly(p, L, V(-0.48f, -0.44f), V(0f, 0.02f), V(0.48f, -0.44f)));
                case GameIcon.Brake:
                    return p => Union(
                        RingD(p, V(0, 0), 0.44f, L * 0.9f),
                        Seg(p, V(0, 0.22f), V(0, -0.04f), L),
                        Circle(p, V(0, -0.2f), L * 1.1f),
                        Arc(p, V(0, 0), 0.7f, L * 0.9f, Mathf.PI * 0.74f, Mathf.PI * 1.26f),
                        Arc(p, V(0, 0), 0.7f, L * 0.9f, -Mathf.PI * 0.26f, Mathf.PI * 0.26f));
                case GameIcon.Drift:
                    return p =>
                    {
                        float th0 = -0.26f, r = 0.5f;
                        var c = V(0, -0.08f);
                        var e = c + V(Mathf.Cos(th0), Mathf.Sin(th0)) * r;
                        var t = V(Mathf.Sin(th0), -Mathf.Cos(th0));
                        var n = V(Mathf.Cos(th0), Mathf.Sin(th0));
                        return Union(Arc(p, c, r, L, th0, Mathf.PI * 1.08f),
                            Poly(p, L, e + n * 0.22f - t * 0.05f, e + t * 0.25f, e - n * 0.22f - t * 0.05f));
                    };
                case GameIcon.View:
                    return p =>
                    {
                        float lens = Mathf.Max(Circle(p, V(0, -0.5f), 0.92f), Circle(p, V(0, 0.5f), 0.92f));
                        return Union(Mathf.Abs(lens) - L * 0.9f, RingD(p, V(0, 0), 0.18f, L * 0.9f));
                    };
                case GameIcon.Exit:
                    return p => Union(
                        Poly(p, L, V(0.05f, 0.42f), V(0.05f, 0.62f), V(-0.62f, 0.62f), V(-0.62f, -0.62f), V(0.05f, -0.62f), V(0.05f, -0.42f)),
                        Seg(p, V(-0.25f, 0), V(0.78f, 0), L),
                        Poly(p, L, V(0.5f, 0.28f), V(0.78f, 0f), V(0.5f, -0.28f)));
                case GameIcon.MapRope: // канатоходец с шестом
                    return p => Union(
                        Poly(p, 0.05f, V(-0.92f, -0.5f), V(-0.45f, -0.6f), V(0f, -0.63f), V(0.45f, -0.6f), V(0.92f, -0.5f)),
                        Circle(p, V(0f, 0.62f), 0.2f),
                        Seg(p, V(0f, 0.3f), V(0f, -0.04f), 0.14f),
                        Seg(p, V(0f, -0.06f), V(-0.2f, -0.52f), 0.1f), Seg(p, V(0f, -0.06f), V(0.22f, -0.52f), 0.1f),
                        Poly(p, 0.06f, V(-0.9f, 0.04f), V(0f, 0.2f), V(0.9f, 0.04f)));
                case GameIcon.MapAnvil: // наковальня с рогом
                    return p => Union(
                        Convex(p, V(-0.35f, 0.5f), V(0.8f, 0.5f), V(0.8f, 0.16f), V(-0.35f, 0.16f)),
                        Convex(p, V(-0.95f, 0.46f), V(-0.3f, 0.5f), V(-0.3f, 0.1f)),
                        Convex(p, V(-0.12f, 0.2f), V(0.46f, 0.2f), V(0.3f, -0.4f), V(0.04f, -0.4f)),
                        Convex(p, V(-0.02f, -0.3f), V(0.36f, -0.3f), V(0.66f, -0.66f), V(-0.32f, -0.66f)));
                case GameIcon.MapSamovar: // самовар: труба, пузатое тело, ручки, носик
                    return p => Union(
                        Convex(p, V(-0.42f, 0.42f), V(0.42f, 0.42f), V(0.24f, -0.42f), V(-0.24f, -0.42f)),
                        Box(p, V(0f, 0.66f), V(0.16f, 0.2f), 0.05f), Box(p, V(0f, -0.66f), V(0.38f, 0.1f), 0.05f), Box(p, V(0f, -0.5f), V(0.12f, 0.14f), 0.02f),
                        RingD(p, V(-0.56f, 0.24f), 0.17f, 0.055f), RingD(p, V(0.56f, 0.24f), 0.17f, 0.055f),
                        Poly(p, 0.075f, V(0.2f, -0.2f), V(0.58f, -0.2f), V(0.58f, -0.36f)));
                case GameIcon.MapHouse: // дом с аркой ворот
                    return p => Mathf.Max(
                        Union(Convex(p, V(-0.9f, 0.08f), V(0f, 0.82f), V(0.9f, 0.08f)), Box(p, V(0f, -0.32f), V(0.62f, 0.44f), 0.03f)),
                        -Union(Box(p, V(0f, -0.56f), V(0.2f, 0.32f), 0f), Circle(p, V(0f, -0.24f), 0.2f)));
                case GameIcon.MapBread: // лепёшка: круг, кольцо и наколы посередине
                    return p => Mathf.Max(Circle(p, V(0f, 0f), 0.86f), -Union(RingD(p, V(0f, 0f), 0.52f, 0.05f),
                        Circle(p, V(0f, 0.2f), 0.075f), Circle(p, V(0.19f, -0.1f), 0.075f), Circle(p, V(-0.19f, -0.1f), 0.075f)));
                case GameIcon.MapKazan: // казан с паром
                    return p => Union(Mathf.Max(Circle(p, V(0f, 0.1f), 0.76f), p.y - 0.02f), Box(p, V(0f, 0.06f), V(0.92f, 0.075f), 0.05f),
                        Poly(p, 0.06f, V(-0.3f, 0.26f), V(-0.2f, 0.46f), V(-0.32f, 0.64f), V(-0.22f, 0.84f)),
                        Poly(p, 0.06f, V(0.24f, 0.26f), V(0.34f, 0.46f), V(0.22f, 0.64f), V(0.32f, 0.84f)));
                case GameIcon.MapDome: // купол на барабане
                    return p => Union(Mathf.Max(Circle(p, V(0f, -0.02f), 0.66f), -(p.y + 0.02f)), Box(p, V(0f, -0.2f), V(0.74f, 0.1f), 0.02f),
                        Box(p, V(-0.52f, -0.55f), V(0.1f, 0.28f), 0f), Box(p, V(0.52f, -0.55f), V(0.1f, 0.28f), 0f), Box(p, V(0f, -0.55f), V(0.1f, 0.28f), 0f), Box(p, V(0f, 0.76f), V(0.05f, 0.18f), 0f));
                case GameIcon.ArrowLeft:
                    return p => Poly(p, L * 1.3f, V(0.25f, 0.55f), V(-0.3f, 0f), V(0.25f, -0.55f));
                case GameIcon.ArrowRight:
                    return p => Poly(p, L * 1.3f, V(-0.25f, 0.55f), V(0.3f, 0f), V(-0.25f, -0.55f));
                default:
                    return p => 1f;
            }
        }
    }
}
