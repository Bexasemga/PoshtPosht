using System;

namespace Posht.App
{
    /// <summary>
    /// Хан-атлас для фильма (Trailer.FilmSilk): рисунок считается по нитям основы. У каждой нити свой сдвиг вдоль ткани —
    /// отсюда растушёванные «язычки» по краям, как у настоящего иката, где красят нити до ткачества. Чистый C#, без UnityEngine:
    /// рисунок можно посмотреть и вне игры. Собственные узоры в традиции Маргилана, не копия чьей-то ткани.
    /// </summary>
    public static class FilmIkat
    {
        public const int Count = 6;

        static readonly uint[][] Pal =
        {
            // фон, кольцо 1, кольцо 2, кольцо 3, сердце, гребень, кромка гребня
            new uint[] { 0xE9A51C, 0x14225E, 0xF4EBD6, 0xB8162C, 0x0F7A55, 0x5A0F2E, 0xF4EBD6 },   // шафран
            new uint[] { 0xA8112B, 0xF3E7CE, 0x16235F, 0xEBA31B, 0xF3E7CE, 0x101840, 0xE9A51C },   // гранат
            new uint[] { 0x0E6E58, 0xF2E8D2, 0xC21A35, 0xF0B02A, 0x15225C, 0x0B2F3A, 0xF2E8D2 },   // изумруд
            new uint[] { 0xF1E6D0, 0x17256A, 0xE7A222, 0xB3142C, 0xF1E6D0, 0xB3142C, 0x17256A },   // слоновая кость
            new uint[] { 0x1B2C7C, 0xF3E9D6, 0xD8412A, 0xF1B733, 0x0E7A6A, 0x0C1236, 0xF1B733 },   // индиго
            new uint[] { 0xC43A6E, 0xF5EAD8, 0x1A2260, 0xF0AE28, 0x12806A, 0x4A0E36, 0xF5EAD8 },   // малина
        };

        static double H(int n, int s) { unchecked { uint h = (uint)(n * 374761393 + s * 668265263); h = (h ^ (h >> 13)) * 1274126177; h ^= h >> 16; return h / 4294967296.0; } }
        static double N(double x, int s) { int i = (int)Math.Floor(x); double f = x - i; f = f * f * (3 - 2 * f); return H(i, s) * (1 - f) + H(i + 1, s) * f; }
        static double Frac(double v) => v - Math.Floor(v);
        static double Tri(double v) => 1 - Math.Abs(Frac(v) * 2 - 1);

        /// <summary>Картинка n×n, RGBA по байтам, снизу вверх. По ширине две мотивные колонки, по длине — три повтора.</summary>
        public static byte[] Draw(int variant, int n)
        {
            var pal = Pal[variant % Pal.Length];
            var px = new byte[n * n * 4];
            const int Threads = 340;
            const int S2 = 2;
            for (int x = 0; x < n; x++)
            {
                double u = (x + 0.5) / n;
                int th = (int)(u * Threads);
                double tu = (th + 0.5) / Threads;
                // пучки нитей перевязывают вместе: сдвиг пучка больше, сдвиг нити мельче
                double shift = (H(th, variant) - 0.5) * 0.020 + (N(th / 4.0, variant + 7) - 0.5) * 0.034 + (N(th / 17.0, variant + 19) - 0.5) * 0.030;
                double tone = 0.93 + 0.12 * H(th, variant + 31);
                double cx = Frac(tu * 2) * 2 - 1, ax = Math.Abs(cx);                 // колонка мотива: -1..1, зеркальна
                int col = (int)(tu * 2);
                for (int y = 0; y < n; y++)
                {
                    double v = (y + 0.5) / n + shift;
                    double cell = v * 3 + col * 0.5;                                  // колонки со сдвигом на полраппорта
                    double cy = Frac(cell) * 2 - 1, ay = Math.Abs(cy);
                    int c = 0, c2 = -1; double mix = 0;
                    // «миндаль»: вытянутый вдоль основы, с талией — кольца по расстоянию
                    double w = 0.66 * (1 - 0.30 * Math.Exp(-cy * cy / 0.05)) * Math.Sqrt(Math.Max(0, 1 - Math.Pow(ay / 0.93, 2.2)));
                    double d = w > 1e-3 ? ax / w : 9;
                    if (variant % 3 == 1) d = Math.Pow(Math.Pow(ax / 0.64, 1.5) + Math.Pow(ay / 0.90, 1.5), 1 / 1.5);           // ромб
                    if (variant % 3 == 2) d = Math.Pow(ax / 0.60, 2) + Math.Pow(ay / (0.62 + 0.30 * Math.Cos(ax * 5.2)), 2);     // «гранат» с венцом
                    if (d < 1.0) c = 1;
                    if (d < 0.80) c = 2;
                    if (d < 0.64) c = 3;
                    if (d < 0.34) c = 4;
                    if (d < 0.13) c = 2;
                    // гребни у стыка колонок: зубья растут навстречу миндалю
                    double tooth = Math.Pow(Tri(v * 3 * 7 + 0.25), 1.35);
                    double edge = 1 - 0.075 - 0.20 * tooth * (0.55 + 0.45 * ay);
                    if (c == 0)
                    {
                        if (ax > edge) c = 5; else if (ax > edge - 0.045) c = 6;
                        // мелкие «капли» в пустых углах фона
                        double gx = (ax - 0.60) / 0.085, gy = (Frac(cell + 0.5) * 2 - 1) / 0.17, g = gx * gx + gy * gy;
                        if (c == 0 && g < 1) c = g < 0.38 ? 2 : 1;
                    }
                    // край красителя: в пределах нити цвет уходит в соседний мягко
                    double r, gg, b;
                    { uint p = pal[c]; r = (p >> 16) & 255; gg = (p >> 8) & 255; b = p & 255; }
                    if (c2 >= 0) { uint p = pal[c2]; r += (((p >> 16) & 255) - r) * mix; gg += (((p >> 8) & 255) - gg) * mix; b += ((p & 255) - b) * mix; }
                    double t2 = tone * (0.965 + 0.07 * N(v * 140 + th * 3.1, variant + 3));
                    int o = (y * n + x) * 4;
                    px[o] = B(r * t2); px[o + 1] = B(gg * t2); px[o + 2] = B(b * t2); px[o + 3] = 255;
                }
            }
            return px;
        }

        static byte B(double v) => (byte)(v < 0 ? 0 : v > 255 ? 255 : v);
    }
}
