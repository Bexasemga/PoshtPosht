using System;
using System.Collections.Generic;
using UnityEngine;

namespace Posht.Audio
{
    /// <summary>Как звучит место, где стоит слушатель: два отзвука (рядом и зал) и сколько в них уходит.</summary>
    public struct Room
    {
        public float Near, NearRt, Hall, HallRt, Dark;
        public Room(float near, float nearRt, float hall, float hallRt, float dark) { Near = near; NearRt = nearRt; Hall = hall; HallRt = hallRt; Dark = dark; }
        public static Room Lerp(Room a, Room b, float t) => new(Mathf.Lerp(a.Near, b.Near, t), Mathf.Lerp(a.NearRt, b.NearRt, t), Mathf.Lerp(a.Hall, b.Hall, t), Mathf.Lerp(a.HallRt, b.HallRt, t), Mathf.Lerp(a.Dark, b.Dark, t));
    }

    /// <summary>
    /// Помещения и проёмы между ними. Игра говорит, в каком помещении точка (Of) и где двери; звук из соседнего помещения приходит из ближайшей двери, а не сквозь стену.
    /// Стены внутри одного помещения ищутся лучами по слою Environment.
    /// </summary>
    public static class SoundSpace
    {
        public struct Door { public int A, B; public Vector3 At; public float Loss; }

        public static Func<Vector3, int> Of = _ => 0;
        /// <summary>Звучание места слушателя.</summary>
        public static Func<Vector3, int, Room> RoomAt = (_, _) => Street;
        /// <summary>Сколько проходит сквозь стену из помещения b в помещение a: громкость и срез, Гц.</summary>
        public static Func<int, int, (float gain, float cut)> Through = (_, _) => (0.05f, 420f);
        public static readonly List<Door> Doors = new();
        public static readonly Room Street = new(0.10f, 0.45f, 0.055f, 1.2f, 3200f);

        internal struct Path { public Vector3 From; public float Dist, Gain, Cut; }

        /// <summary>Одна улица без стен и дверей. Кто построил помещения, тот и убирает их за собой, когда сцену закрывают.</summary>
        public static void Reset() { Of = _ => 0; RoomAt = (_, _) => Street; Through = (_, _) => (0.05f, 420f); Doors.Clear(); }

        /// <summary>Путь звука из src до уха: прямо, через дверь или сквозь стену — что громче.</summary>
        internal static Path Find(Vector3 ear, int earSpace, Vector3 src, int srcSpace)
        {
            var p = new Path { From = src, Dist = (src - ear).magnitude, Gain = 1f, Cut = 22000f };
            if (earSpace == srcSpace) return p;
            var (g, c) = Through(earSpace, srcSpace); p.Gain = g; p.Cut = c; float best = g / Mathf.Max(1f, p.Dist);
            foreach (var d in Doors)
            {
                if (!(d.A == earSpace && d.B == srcSpace || d.B == earSpace && d.A == srcSpace)) continue;
                float a = (d.At - ear).magnitude, b = (src - d.At).magnitude, near = Mathf.Clamp01(1f - a / 5f), loss = Mathf.Lerp(d.Loss, 1f, near), len = Mathf.Lerp(a + b, p.Dist, near), v = loss / Mathf.Max(1f, len);
                if (v <= best) continue;
                best = v; p.From = Vector3.Lerp(d.At, src, near); p.Dist = len; p.Gain = loss; p.Cut = Mathf.Lerp(5200f, 20000f, Mathf.Max(near, Mathf.Clamp01(1f - b / 12f)));   // у самого проёма звук ясный, из глубины — глуше
            }
            return p;
        }

        /// <summary>Насколько источник заслонён: 0 — открыт, 1 — за стеной. Два луча, чтобы прилавок глушил слабо, а стена — совсем.</summary>
        internal static float Blocked(Vector3 ear, Vector3 src, int mask)
        {
            Vector3 to = src - ear; float d = to.magnitude; if (d < 2.5f) return 0f;
            Vector3 dir = to / d; float reach = d - 0.9f, hit = 0f;
            if (Physics.Raycast(ear + dir * 0.3f, dir, reach - 0.3f, mask, QueryTriggerInteraction.Ignore)) hit = 0.4f;
            if (hit > 0f) { Vector3 up = src + Vector3.up * 1.7f - ear; float du = up.magnitude; if (Physics.Raycast(ear + up / du * 0.3f, up / du, du - 1.2f, mask, QueryTriggerInteraction.Ignore)) hit = 1f; }
            return hit;
        }
    }
}
