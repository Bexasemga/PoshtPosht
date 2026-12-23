using System.Collections.Generic;
using UnityEngine;

namespace Posht.Graphics
{
    /// <summary>
    /// Подсветка зданий ночью (2026-12-24): прожекторы у подножия четырёх порталов купола, бирюзовая заливка самого купола
    /// и тихий тёплый свет на портал Кукельдаша. Без теней; включаются в сумерках и гаснут днём.
    /// Источники стоят на месте и не входят в бюджет <see cref="NightLights"/>: их видно с площади целиком, а не по одному.
    /// </summary>
    public sealed class CityNight : MonoBehaviour
    {
        const float Far = 170f;
        static readonly bool[] Tier = { false, true, true, true };              // LOW — без подсветки
        [System.NonSerialized] public float portal = 260f, dome = 300f, madrasa = 200f;

        sealed class Lamp { public Light l; public int kind; public float at; }
        readonly List<Lamp> _lamps = new();
        DayCycle _day;
        Camera _cam;

        public static CityNight Install(DayCycle day, Camera cam)
        {
            if (!day || !cam) return null;
            var c = new GameObject("[CityNight]").AddComponent<CityNight>();
            c._day = day; c._cam = cam;
            c.Build();
            return c;
        }

        void Build()
        {
            var warm = new Color(1f, 0.72f, 0.42f); var gold = new Color(1f, 0.82f, 0.56f); var teal = new Color(0.42f, 0.86f, 0.95f);
            for (int a = 0; a < 4; a++)
            {
                var r = Quaternion.Euler(0f, a * 90f, 0f);
                foreach (float s in new[] { -1f, 1f })
                    Add(0, r * new Vector3(s * 8.5f, 0.35f, 46.5f), r * new Vector3(s * 4f, 8.5f, 38f), s < 0 ? warm : gold, 62f, 24f);
                // выше крон: источник в листве зажигал дерево, а купол получал одно пятно
                foreach (float turn in new[] { 27f, 63f })
                {
                    var d = Quaternion.Euler(0f, a * 90f + turn, 0f);
                    Add(1, d * new Vector3(0f, 11f, 58f), d * new Vector3(0f, 15f, 24f), teal, 92f, 56f);
                }
            }
            foreach (float s in new[] { -1f, 1f }) Add(2, new Vector3(s * 9f, 0.35f, -92f), new Vector3(s * 4f, 12f, -103f), gold, 66f, 28f);
        }

        void Add(int kind, Vector3 from, Vector3 to, Color c, float angle, float range)
        {
            var go = new GameObject(kind == 0 ? "Portal" : kind == 1 ? "Dome" : "Madrasa");
            go.transform.SetParent(transform, false);
            go.transform.SetPositionAndRotation(from, Quaternion.LookRotation(to - from));
            var l = go.AddComponent<Light>();
            l.type = LightType.Spot; l.color = c; l.spotAngle = angle; l.innerSpotAngle = angle * 0.35f; l.range = range;
            l.shadows = LightShadows.None; l.enabled = false;
            _lamps.Add(new Lamp { l = l, kind = kind, at = 0.35f + 0.05f * (_lamps.Count % 5) });
        }

        void LateUpdate()
        {
            float n = _day.Night;
            int t = GraphicsProfileService.Current ? Mathf.Clamp((int)GraphicsProfileService.Current.tier, 0, 3) : 2;
            var eye = _cam.transform.position;
            var flat = new Vector2(eye.x, eye.z);
            float r = flat.magnitude;
            var dir = r > 1f ? flat / r : Vector2.up;
            foreach (var x in _lamps)
            {
                // дальнюю сторону купола закрывает он сам, а из зала фасадов не видно вовсе
                var lp = x.l.transform.position;
                float seen = 1f;
                if (x.kind != 2)
                {
                    float side = (lp.x * dir.x + lp.z * dir.y) / new Vector2(lp.x, lp.z).magnitude;
                    seen = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-0.5f, -0.2f, side)) * Mathf.InverseLerp(30f, 37f, r);
                }
                float k = Mathf.Clamp01((n - x.at) * 4f) * seen;
                bool on = k > 0.001f && Tier[t] && (lp - eye).sqrMagnitude < Far * Far;
                if (x.l.enabled != on) x.l.enabled = on;
                if (on) x.l.intensity = k * (x.kind == 0 ? portal : x.kind == 1 ? dome : madrasa);
            }
        }
    }
}
