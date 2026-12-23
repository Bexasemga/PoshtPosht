using System;
using System.Collections.Generic;
using Posht.Graphics;
using UnityEngine;
using UnityEngine.Rendering;

namespace Posht.App
{
    /// <summary>
    /// Живой свет новых мест: горн кузницы (дрожит, ночью сильнее) и прожектор на треноге, который вечером ведёт канатоходца
    /// по канату, — с видимым лучом. Создаётся при запуске (<see cref="StreetPlaces"/>); остальные лампы — обычные светильники,
    /// их включает NightLights.
    /// </summary>
    public sealed class PlaceGlow : MonoBehaviour
    {
        static readonly int NightId = Shader.PropertyToID("_PoshtNight"), GainId = Shader.PropertyToID("_Gain"), TintId = Shader.PropertyToID("_Tint");
        const float Cone = 15f;                                                  // уже 8° не делать: на чипах Apple свет пропадает (точность half)

        /// <summary>Освещённость артиста прожектором (уличное солнце в полдень — около 2.4).</summary>
        [NonSerialized] public float power = 3.4f;
        /// <summary>Видимый луч прожектора.</summary>
        [NonSerialized] public float beam = 0.5f;
        /// <summary>Горн днём и ночью.</summary>
        [NonSerialized] public float forgeDay = 1.3f, forgeNight = 4.2f;

        Light _light;
        Transform _hero, _head, _ray;
        Material _rayMat;
        Mesh _rayMesh;
        float _seed;

        static PlaceGlow Make(Transform at, string name, LightType type, Color color, float range)
        {
            var g = new GameObject(name).AddComponent<PlaceGlow>();
            g.transform.SetParent(at, false);
            g._light = g.gameObject.AddComponent<Light>();
            g._light.type = type; g._light.color = color; g._light.range = range; g._light.shadows = LightShadows.None;
            g._seed = at.position.x * 0.31f + at.position.z * 0.17f;
            return g;
        }

        public static PlaceGlow Forge(Transform hearth) => Make(hearth, "ForgeGlow", LightType.Point, new Color(1f, 0.42f, 0.13f), 5.5f);

        /// <summary>Прожектор на артиста. head — голова прожектора (вместе с моделью): её поворачиваем целиком. soft — материал дыма, из него делается луч.</summary>
        public static PlaceGlow Follow(Transform head, Transform hero, Material soft)
        {
            var g = Make(head, "FollowSpot", LightType.Spot, new Color(1f, 0.93f, 0.8f), 36f);
            g._hero = hero; g._head = head;
            g.transform.localPosition = new Vector3(0f, 0f, 0.32f);              // у стекла: корпус себя не засвечивает
            g._light.spotAngle = Cone; g._light.innerSpotAngle = Cone * 0.62f;
            if (soft) g.BuildRay(soft);
            return g;
        }

        void LateUpdate()
        {
            float night = Shader.GetGlobalFloat(NightId);
            if (!_hero)
            {
                var cam = Camera.main;                                          // жар виден вблизи: за 60 м источник только тратит бюджет света
                bool close = !cam || (cam.transform.position - transform.position).sqrMagnitude < 3600f;
                if (_light.enabled != close) _light.enabled = close;
                if (!close) return;
                float t = Time.time;
                float flicker = 0.7f + 0.3f * Mathf.PerlinNoise(t * 6.5f, _seed) + 0.16f * Mathf.PerlinNoise(t * 17f, _seed + 9f);
                _light.intensity = Mathf.Lerp(forgeDay, forgeNight, night) * flicker;
                return;
            }
            bool on = night > 0.1f && _hero.gameObject.activeInHierarchy;
            if (_light.enabled != on) _light.enabled = on;
            if (_ray && _ray.gameObject.activeSelf != on) _ray.gameObject.SetActive(on);
            if (!on) return;
            float s = Mathf.Clamp01(night * 1.6f);
            var to = _hero.position + Vector3.up * 0.95f - _head.position;
            _head.rotation = Quaternion.LookRotation(to);
            float d2 = to.sqrMagnitude, k = d2 / (_light.range * _light.range);
            _light.intensity = s * power * d2 / Mathf.Max(0.2f, (1f - k * k) * (1f - k * k));   // яркость на артисте одна и та же по всему канату
            if (_ray) DrawRay(to, s);
        }

        void DrawRay(Vector3 to, float s)
        {
            var cam = Camera.main;
            if (!cam) return;
            float len = to.magnitude;
            var d = to / len;
            var from = transform.position;
            var side = Vector3.ProjectOnPlane(cam.transform.position - from, d);
            float axis = side.magnitude;                                         // камера в самом луче — плоскость встаёт ребром, прячем
            _ray.SetPositionAndRotation(from, Quaternion.LookRotation(axis > 0.01f ? side : Vector3.up, d));
            _ray.localScale = new Vector3(len * Mathf.Tan(Cone * 0.5f * Mathf.Deg2Rad), len, 1f);
            _rayMat.SetFloat(GainId, beam * s / OculusRain.Light0() * Mathf.InverseLerp(0.4f, 3f, axis));
            _rayMat.SetColor(TintId, _light.color);
        }

        /// <summary>Луч — плоскость вдоль оси, всегда повёрнутая к камере: у прожектора узкая и яркая, к артисту шире и слабее.</summary>
        void BuildRay(Material soft)
        {
            const int rows = 12; const float past = 1.35f, w0 = 0.12f;           // за артистом луч тает в воздухе
            var v = new List<Vector3>(); var uv = new List<Vector2>(); var col = new List<Color>(); var tri = new List<int>();
            for (int r = 0; r <= rows; r++)
            {
                float t = r / (float)rows * past, w = Mathf.Lerp(w0, 1f, t);
                float a = Mathf.Lerp(0.85f, 0.16f, Mathf.Sqrt(Mathf.Clamp01(t))) * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.95f, past, t)));
                for (int c = 0; c < 3; c++) { v.Add(new Vector3((c - 1f) * w, t, 0f)); uv.Add(new Vector2(c * 0.5f, 0.5f)); col.Add(new Color(1f, 1f, 1f, a)); }
                if (r == rows) break;
                for (int c = 0; c < 2; c++) { int i = r * 3 + c; tri.AddRange(new[] { i, i + 3, i + 1, i + 1, i + 3, i + 4 }); }
            }
            var m = _rayMesh = new Mesh { name = "FollowRay" };
            m.SetVertices(v); m.SetUVs(0, uv); m.SetColors(col); m.SetTriangles(tri, 0); m.RecalculateBounds();

            var tex = new Texture2D(64, 1, TextureFormat.RGBA32, false, true) { name = "T_FollowRay", wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave };
            for (int x = 0; x < 64; x++)
            {
                float e = Mathf.Abs((x + 0.5f) / 32f - 1f), k = Mathf.Pow(Mathf.Clamp01(1f - e * e), 2.2f);
                tex.SetPixel(x, 0, new Color(1f, 1f, 1f, k));
            }
            tex.Apply(false, true);
            _rayMat = new Material(soft) { name = "M_FollowRay", mainTexture = tex };
            _rayMat.SetTexture("_MainTex", tex);
            _rayMat.SetFloat("_SrcBlend", 1f); _rayMat.SetFloat("_DstBlend", 1f); _rayMat.SetFloat("_Lit", 0f); _rayMat.SetFloat("_SunBoost", 0f);

            var go = new GameObject("FollowRay", typeof(MeshFilter), typeof(MeshRenderer));
            _ray = go.transform;
            _ray.SetParent(_head.parent, false);
            go.GetComponent<MeshFilter>().sharedMesh = m;
            var mr = go.GetComponent<MeshRenderer>();
            mr.sharedMaterial = _rayMat; mr.shadowCastingMode = ShadowCastingMode.Off; mr.receiveShadows = false;
            mr.lightProbeUsage = LightProbeUsage.Off; mr.reflectionProbeUsage = ReflectionProbeUsage.Off;
            go.SetActive(false);
        }

        void OnDestroy()
        {
            if (!_rayMat) return;
            Destroy(_rayMat.mainTexture); Destroy(_rayMat); Destroy(_rayMesh);
        }
    }
}
