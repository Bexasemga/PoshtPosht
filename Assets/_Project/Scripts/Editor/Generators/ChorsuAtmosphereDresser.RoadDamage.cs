using System.Collections.Generic;
using UnityEngine;

namespace Posht.EditorTools.Generators
{
    /// <summary>
    /// Повреждения дороги (2026-12-17) — атлас 2×2 с картой высот для шейдера Posht/Ground (глубина до 8 см):
    /// 0 яма (выбоина с рваным краем, щебень и лужица на дне), 1 заплатка (свежий тёмный асфальт, шов по контуру),
    /// 2 «сетка» (асфальт, растрескавшийся ячейками, часть кусков просела), 3 следы шин (резина, плоско).
    /// Альфа-клип: видно только саму повреждённую часть, вокруг — родная поверхность. На границе альфы высота = 1
    /// (верх), чтобы сдвиг рельефа не «вылезал» за край накладки.
    /// </summary>
    public static partial class ChorsuAtmosphereDresser
    {
        const float DamageDepth = 0.12f;

        static Color DamageAtlas(float u, float v) => DamageSample(u, v, out _);
        static float DamageHeight(float u, float v) { DamageSample(u, v, out float h); return h; }

        static Color DamageSample(float u, float v, out float h)
        {
            h = 1f;
            int cx = u < 0.5f ? 0 : 1, cy = v < 0.5f ? 0 : 1;
            float lu = (u - cx * 0.5f) * 2f, lv = (v - cy * 0.5f) * 2f;
            if (lu < 0.05f || lu > 0.95f || lv < 0.05f || lv > 0.95f) return Color.clear;
            return (cx + cy * 2) switch
            {
                0 => Pothole(lu, lv, out h),
                1 => Patch(lu, lv, out h),
                2 => Alligator(lu, lv, out h),
                _ => TireMarks(lu, lv, out h),
            };
        }

        // яма: радиус с рваным краем, стенки слоями, дно — щебень и тёмная вода в самой глубокой части
        static Color Pothole(float u, float v, out float h)
        {
            h = 1f;
            var p = new Vector2(u - 0.5f, v - 0.5f);
            float ang = Mathf.Atan2(p.y, p.x);
            float warp = (Fbm(u, v, 5, 4, 301) - 0.5f) * 0.22f + Mathf.Sin(ang * 3f + 1.3f) * 0.03f;
            float R = 0.3f + warp;
            float r = p.magnitude;
            float t = r / R;                                     // 0 центр, 1 край ямы
            float grit = Fbm(u, v, 96, 2, 307);
            if (t > 1f)
            {
                // кромка: отколотые куски асфальта на 2–4 см за краем (тоже утоплены)
                float crumb = Mathf.Clamp01((Value(u, v, 40, 311) - 0.55f) * 6f) * Mathf.Clamp01((1.13f - t) * 12f);
                if (crumb <= 0f) return Color.clear;
                h = 0.82f - crumb * 0.12f;
                return new Color(0.2f, 0.195f, 0.19f, 1f) * Mathf.Lerp(0.85f, 1.1f, grit);
            }
            // профиль: крутая стенка у края, плоское неровное дно
            float wall = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((t - 0.62f) / 0.38f));
            float bottom = 0.06f + Fbm(u, v, 48, 3, 313) * 0.16f;
            float pebble = Mathf.Clamp01((Fbm(u, v, 128, 2, 317) - 0.58f) * 5f);
            bottom += pebble * 0.1f;
            h = Mathf.Lerp(bottom, 0.9f, wall * wall);
            // цвет: слои асфальта на стенке, щебень и пыль на дне, лужица в центре
            var asphaltLayer = Color.Lerp(new Color(0.16f, 0.16f, 0.17f), new Color(0.3f, 0.29f, 0.28f), Mathf.Repeat(h * 4f, 1f) * 0.6f);
            var floor = Color.Lerp(new Color(0.36f, 0.33f, 0.29f), new Color(0.52f, 0.5f, 0.46f), pebble);
            floor *= Mathf.Lerp(0.85f, 1.1f, grit);
            var c = Color.Lerp(floor, asphaltLayer, wall);
            float water = Mathf.Clamp01((0.42f - t + (Fbm(u, v, 8, 2, 319) - 0.5f) * 0.2f) * 10f);
            c = Color.Lerp(c, new Color(0.09f, 0.09f, 0.085f), water * 0.85f);
            c.a = 1f;
            return c;
        }

        // заплатка: прямоугольник с рваными краями, свежий тёмный асфальт, шов-канавка по контуру
        static Color Patch(float u, float v, out float h)
        {
            h = 1f;
            float n = (Value(u, v, 24, 331) - 0.5f) * 0.03f;
            float hx = 0.34f + (Hash(1, 2, 333) - 0.5f) * 0.05f, hy = 0.26f;
            float dx = Mathf.Abs(u - 0.5f) - hx - n, dy = Mathf.Abs(v - 0.5f) - hy - n;
            float d = Mathf.Max(dx, dy);
            if (d > 0.012f) return Color.clear;
            float grit = Fbm(u, v, 128, 2, 337);
            if (d > -0.004f)
            {
                h = 0.72f;                                       // шов — канавка с битумом
                return new Color(0.07f, 0.07f, 0.075f, 1f);
            }
            h = 0.97f + (grit - 0.5f) * 0.05f;                    // свежий слой почти вровень
            var c = new Color(0.17f, 0.172f, 0.18f) * Mathf.Lerp(0.85f, 1.12f, grit);
            c.a = 1f;
            return c;
        }

        // «сетка»: ячейки Вороного по пятну, трещины по краям ячеек, часть кусков просела
        static Color Alligator(float u, float v, out float h)
        {
            h = 1f;
            var p = new Vector2(u - 0.5f, v - 0.5f);
            float blob = p.magnitude + (Fbm(u, v, 4, 3, 341) - 0.5f) * 0.25f;
            if (blob > 0.4f) return Color.clear;
            float scale = 9f;
            var g = new Vector2(u * scale, v * scale);
            int gx = Mathf.FloorToInt(g.x), gy = Mathf.FloorToInt(g.y);
            float d1 = 9f, d2 = 9f; int cell = 0;
            for (int y = -1; y <= 1; y++)
            for (int x = -1; x <= 1; x++)
            {
                int ix = gx + x, iy = gy + y;
                var site = new Vector2(ix + 0.15f + Hash(ix, iy, 343) * 0.7f, iy + 0.15f + Hash(ix, iy, 347) * 0.7f);
                float d = (g - site).magnitude;
                if (d < d1) { d2 = d1; d1 = d; cell = ix * 31 + iy; }
                else if (d < d2) d2 = d;
            }
            float edge = (d2 - d1) * 0.5f / scale;               // расстояние до края ячейки, в UV
            float w = 0.006f * Mathf.Clamp01((0.4f - blob) * 8f) + 0.002f;
            if (edge < w)
            {
                h = 0.25f + edge / w * 0.3f;
                return new Color(0.06f, 0.06f, 0.06f, 1f);
            }
            // ореол пыли вдоль трещины — сплошной по альфе, на верхнем уровне
            if (edge < w * 2.4f) { h = 0.97f; return new Color(0.24f, 0.23f, 0.22f, 1f); }
            // просевший кусок: только он и видим (свой цвет — чуть светлее, выкрошенный)
            if (Hash(cell, 7, 349) > 0.72f)
            {
                h = 0.82f + (Fbm(u, v, 64, 2, 353) - 0.5f) * 0.06f;
                return new Color(0.27f, 0.265f, 0.26f, 1f) * Mathf.Lerp(0.85f, 1.1f, Fbm(u, v, 96, 2, 359));
            }
            return Color.clear;
        }

        // следы шин: две полосы резины вдоль v (накладка вытянута вдоль дороги), рваные, плоские
        static Color TireMarks(float u, float v, out float h)
        {
            h = 1f;
            float bend = Mathf.Sin(v * 3.1f) * 0.04f;
            float a = Mathf.Abs(u - 0.3f - bend), b = Mathf.Abs(u - 0.7f - bend);
            float tread = Mathf.Min(a, b);
            if (tread > 0.06f) return Color.clear;
            float fadeEnds = Mathf.Clamp01(Mathf.Min(v - 0.05f, 0.95f - v) * 6f);
            float streak = Value(u * 0.2f, v, 64, 361) * 0.6f + Value(u, v, 160, 367) * 0.4f;
            if (streak * fadeEnds * (1f - tread / 0.06f) < 0.28f) return Color.clear;
            return new Color(0.055f, 0.055f, 0.06f, 1f);
        }
    }
}
