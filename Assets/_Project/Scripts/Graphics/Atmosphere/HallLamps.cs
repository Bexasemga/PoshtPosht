using System.Collections.Generic;
using UnityEngine;

namespace Posht.Graphics
{
    /// <summary>
    /// Лампы над прилавками зала: у каждого стола свой тёплый конус вниз, на товар (в модели прилавка — две лампы на y ≈ 1.85, z −0.35).
    /// Как на настоящем базаре, горят и днём: тёплый товар на фоне холодного света из купола. Включены только ближайшие к камере,
    /// бюджет по профилю; загораются и гаснут плавно. Создаёт и ведёт <see cref="HallLighting"/>.
    /// </summary>
    public sealed class HallLamps : MonoBehaviour
    {
        static readonly int[] Budget = { 0, 6, 16, 26 };                         // LOW, MEDIUM, HIGH, ULTRA

        [Range(0f, 12f), Tooltip("Сила лампы над столом")] public float power = 6f;

        Light[] _lights;
        float[] _k, _goal, _d;
        int[] _i;
        float _next;

        public static HallLamps Create(Transform parent)
        {
            var go = new GameObject("HallLamps");
            go.transform.SetParent(parent, false);
            var h = go.AddComponent<HallLamps>();
            var list = new List<Light>();
            foreach (var c in Counters("SM_HallCounter_"))
            {
                var l = new GameObject("CounterLamp").AddComponent<Light>();
                l.transform.SetParent(go.transform, false);
                l.transform.SetPositionAndRotation(c.TransformPoint(0f, 2.3f, 0.05f), Quaternion.LookRotation(c.TransformDirection(0f, -1f, -0.16f), c.forward));
                l.type = LightType.Spot;
                l.spotAngle = 124f; l.innerSpotAngle = 46f;
                l.range = 5f;
                l.color = new Color(1f, 0.77f, 0.5f);                            // ≈ 3000 K
                l.shadows = LightShadows.None;
                l.enabled = false;
                list.Add(l);
            }
            int n = list.Count;
            h._lights = list.ToArray();
            h._k = new float[n]; h._goal = new float[n]; h._d = new float[n]; h._i = new int[n];
            return h;
        }

        /// <summary>Прилавки зала («SM_HallCounter_», 60 шт.) и галереи («SM_GalleryCounter_»): корень модели — передняя кромка стола, +Z — к покупателю.</summary>
        public static List<Transform> Counters(string prefix)
        {
            var res = new List<Transform>();
            foreach (var g in FindObjectsByType<LODGroup>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                if (g.name.StartsWith(prefix, System.StringComparison.Ordinal)) res.Add(g.transform);
            res.Sort((a, b) => a.position.sqrMagnitude.CompareTo(b.position.sqrMagnitude));
            return res;
        }

        /// <summary>Кадр ламп: k — общая сила 0..1 (день, сумерки, дождь).</summary>
        public void Tick(float k)
        {
            var cam = Camera.main;
            if (!cam || _lights.Length == 0) return;
            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.1f);
            if (Time.unscaledTime >= _next)
            {
                _next = Time.unscaledTime + 0.3f;
                int t = GraphicsProfileService.Current ? Mathf.Clamp((int)GraphicsProfileService.Current.tier, 0, 3) : 2;
                var cp = cam.transform.position; var f = cam.transform.forward;
                bool near = new Vector2(cp.x, cp.z).magnitude < 55f;
                for (int i = 0; i < _lights.Length; i++)
                {
                    var to = _lights[i].transform.position - cp;
                    float d = to.magnitude;
                    if (Vector3.Dot(to, f) < 0f) d = d * 1.8f + 5f;              // за спиной — в последнюю очередь
                    _d[i] = d; _i[i] = i; _goal[i] = 0f;
                }
                System.Array.Sort(_d, _i);
                if (near && k > 0.01f) for (int j = 0; j < Mathf.Min(Budget[t], _i.Length); j++) _goal[_i[j]] = 1f;
            }
            for (int i = 0; i < _lights.Length; i++)
            {
                _k[i] = Mathf.MoveTowards(_k[i], _goal[i], dt * 2.5f);
                var l = _lights[i];
                bool on = _k[i] > 0.01f && k > 0.01f;
                if (l.enabled != on) l.enabled = on;
                if (on) l.intensity = power * k * _k[i];
            }
        }
    }
}
