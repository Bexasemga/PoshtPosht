using System.Collections.Generic;
using UnityEngine;

namespace Posht.Gameplay.World
{
    /// <summary>
    /// План земли квартала (2026-12-22): где мощение, орнамент, газон и натоптанность. Чистая геометрия (поля расстояний в метрах:
    /// &gt; 0 — внутри). Им пользуются карта слоёв для Posht/GroundPlan, трава, парк и расстановка деревьев — всё стоит согласованно.
    /// Аллеи ведут от купола к метро, рядам, медресе и мечети; между ними — скверы с газонами.
    /// Нужен и в игре: по нему звук шагов знает, что под ногами (App/Soundscape.Ground).
    /// </summary>
    public static class ChorsuGroundPlan
    {
        public const float Size = 320f;           // план: ±160 м
        public const float Dome = 36f;            // = ChorsuGreyboxBuilder.DomeRadius (сверяет SoundTests)

        // ---- примитивы
        static float Rect(float x, float z, float x0, float x1, float z0, float z1, float r = 0f)
        {
            float qx = Mathf.Abs(x - (x0 + x1) / 2) - (x1 - x0) / 2 + r, qz = Mathf.Abs(z - (z0 + z1) / 2) - (z1 - z0) / 2 + r;
            float o = new Vector2(Mathf.Max(qx, 0), Mathf.Max(qz, 0)).magnitude + Mathf.Min(Mathf.Max(qx, qz), 0);
            return r - o;
        }
        static float Disc(float x, float z, float cx, float cz, float r) => r - new Vector2(x - cx, z - cz).magnitude;
        static float Way(float x, float z, float ax, float az, float bx, float bz, float half)
        {
            Vector2 p = new(x - ax, z - az), b = new(bx - ax, bz - az);
            float t = Mathf.Clamp01(Vector2.Dot(p, b) / b.sqrMagnitude);
            return half - (p - b * t).magnitude;
        }
        static float Max(params float[] v) { float m = v[0]; for (int i = 1; i < v.Length; i++) if (v[i] > m) m = v[i]; return m; }

        /// <summary>Центр сквера с водоёмом на южной аллее.</summary>
        public static readonly Vector3 Hauz = new(0f, 0f, -74f);
        const float HauzR = 13f;

        // площадки рядов (ChorsuGreyboxBuilder.BuildStallBlock)
        public static readonly Rect[] Blocks =
        {
            new(45, 25, 60, 50), new(50, -20, 50, 30), new(45, -70, 50, 30), new(-100, -30, 50, 50),
        };

        // скверы: x0, x1, z0, z1
        public static readonly (float x0, float x1, float z0, float z1)[] Lawns =
        {
            (-114, -54, -69, -46), (-114, -72, -98, -84), (-68, -37, -98, -84), (-28, -17, -69, -58),         // юго-запад
            (17, 40, -69, -52), (17, 60, -96, -84), (84, 114, -112, -84), (102, 115, -68, -42),               // юго-восток
            (106, 115, -18, 8), (110, 116, 28, 72), (50, 84, 86, 110), (90, 114, 82, 110),                    // восток и север
            (30, 41, 52, 82), (-12, -4.5f, 58, 80),                                                           // острова площади
            (-116, -105, -28, 18), (-26, -14, 88, 110),                                                        // запад, у фонтана
        };

        // острова газона в мощении северной площади (в стороне от пути метро → купол)
        static readonly (float x0, float x1, float z0, float z1)[] Islands =
        {
            (30, 41, 52, 82), (-12, -4.5f, 58, 80),
        };

        public static float Paving(float x, float z)
        {
            float a = Max(Disc(x, z, 0, 0, Dome + 21f),
                Rect(x, z, -7, 7, -102, -40), Rect(x, z, -36, 36, -104.5f, -97), Disc(x, z, Hauz.x, Hauz.z, HauzR),
                Rect(x, z, -120, 120, -83, -73), Rect(x, z, 64, 76, -108, -76), Rect(x, z, 50, 84, -110, -100, 2f));   // юг: к медресе и мечети
            a = Max(a, Way(x, z, 2, 50, 25, 94, 5.5f), Rect(x, z, 8, 42, 86, 113, 2f), Disc(x, z, -24, 72, 11f), Way(x, z, -24, 72, 4, 56, 3f),
                Rect(x, z, -46, -29, 60, 102, 2f), Way(x, z, -30, 84, 12, 90, 3f));                                     // север: метро, фонтан, кафе
            a = Max(a, Rect(x, z, 44, 121, 13, 22), Rect(x, z, 44, 121, -38, -23), Rect(x, z, -121, -44, 23, 46),
                Rect(x, z, -121, -44, -43, -33));                                                                       // к рядам и опту
            float ring = Mathf.Min(Rect(x, z, -122, 122, -115, 115), -Rect(x, z, -117.5f, 117.5f, -111.5f, 111.5f));     // дорожка по краю
            a = Mathf.Max(a, ring);
            // северная площадь: сплошное мощение от купола до метро, в нём — острова газонов
            a = Max(a, Rect(x, z, -13, 43, 44, 113, 3f), Rect(x, z, -24, 24, -130, -110));                              // и двор медресе
            // новые места (22.12): мощёный пятачок у мастеров, дорожки к канату, блошиному рынку и воротам двора
            a = Max(a, Rect(x, z, 84, 99, -20, 11, 1.5f), Way(x, z, -30, 68, -48, 58, 2f), Way(x, z, -70, -80, -70, -103, 2f), Way(x, z, -41, 90, -41, 103.6f, 1.7f));
            foreach (var i in Islands) a = Mathf.Min(a, -Rect(x, z, i.x0, i.x1, i.z0, i.z1, 2f) );
            foreach (var b in Blocks) a = Mathf.Max(a, Rect(x, z, b.xMin - 3f, b.xMax + 3f, b.yMin - 3f, b.yMax + 3f, 1f));
            return Mathf.Min(a, 3f);
        }

        /// <summary>Орнамент: кольцо вокруг купола, ось южной аллеи, площадки у метро, фонтана, медресе и мечети.</summary>
        public static float Girih(float x, float z)
        {
            float r = new Vector2(x, z).magnitude;
            float a = Mathf.Min(r - 41f, 46.5f - r);
            a = Max(a, Rect(x, z, -2.4f, 2.4f, -61, -57f + 9f), Rect(x, z, -2.4f, 2.4f, -97, -87),
                Mathf.Min(Disc(x, z, Hauz.x, Hauz.z, HauzR - 2f), -Disc(x, z, Hauz.x, Hauz.z, 6.2f)),
                Rect(x, z, -12, 12, -103.5f, -98), Rect(x, z, 60, 80, -108.5f, -102),
                Rect(x, z, 17.6f, 32.4f, 90, 99.4f), Mathf.Min(Disc(x, z, -24, 72, 8.5f), -Disc(x, z, -24, 72, 3.2f)));
            // двор медресе: ковёр вокруг водоёма и дорожка от прохода
            a = Max(a, Mathf.Min(Disc(x, z, 0, -120, 6f), -Disc(x, z, 0, -120, 2.7f)), Rect(x, z, -2.4f, 2.4f, -114.5f, -110));
            foreach (float s in new[] { 0f, 90f, 180f, 270f })                       // ковёр перед каждым порталом
            {
                float c = Mathf.Cos(s * Mathf.Deg2Rad), n = Mathf.Sin(s * Mathf.Deg2Rad);
                float u = x * c - z * n, v = x * n + z * c;
                a = Mathf.Max(a, Rect(u, v, -4.5f, 4.5f, 37, 56));
            }
            return a;
        }

        public static float Lawn(float x, float z)
        {
            float a = -9f;
            foreach (var l in Lawns) a = Mathf.Max(a, Rect(x, z, l.x0, l.x1, l.z0, l.z1, 3f));
            // полосы за дорожкой по краю — до тротуара улицы
            float m = Mathf.Max(Mathf.Abs(x), Mathf.Abs(z));
            a = Mathf.Max(a, Mathf.Min(m - 123.5f, 129.6f - m));
            return Mathf.Min(a, 0.3f - Paving(x, z));
        }

        /// <summary>Натоптано и насорено 0..1: проходы рядов, опт, места у кафе.</summary>
        public static float Wear(float x, float z)
        {
            float a = 0f;
            foreach (var b in Blocks)
            {
                if (!b.Contains(new Vector2(x, z))) continue;
                // ряды идут вдоль X с шагом 6.5 м (стол 2.5 + проход 4): натоптано по центру прохода, солома — у прилавков
                float t = Mathf.Repeat(z - (b.yMin + 3f), 6.5f);
                float aisle = Mathf.Clamp01((t - 2.5f) / 4f);
                a = Mathf.Max(a, t < 2.5f ? 0.55f : Mathf.Lerp(0.9f, 0.45f, 1f - Mathf.Abs(aisle * 2f - 1f)));
            }
            float opt = Mathf.Clamp01(Rect(x, z, -132, -46, 50, 112, 4f) / 6f) * 0.75f;
            float melon = Mathf.Clamp01(Rect(x, z, -104, -52, 28, 46, 3f) / 4f) * 0.7f;
            float cafe = Mathf.Clamp01(Rect(x, z, -44, -30, 60, 102, 3f) / 4f) * 0.4f;
            // натоптано вокруг каната, между подстилками блошиного рынка и во дворе
            float ring = 1f - Mathf.Clamp01(Mathf.Abs(new Vector2((x + 64f) / 1.35f, z - 54.5f).magnitude - 6.5f) / 3f);
            float flea = Mathf.Clamp01(Rect(x, z, -106, -58, -118, -103, 4f) / 3f) * 0.7f;
            float yard = Mathf.Clamp01(Rect(x, z, -50, -32, 104, 111.5f, 1f) / 1.5f) * 0.55f;
            a = Mathf.Max(a, Mathf.Max(ring * 0.8f, Mathf.Max(flea, yard)));
            return Mathf.Max(a, Mathf.Max(opt, Mathf.Max(melon, cafe)));
        }
    }
}
