using System;
using UnityEngine;

namespace Posht.Graphics
{
    /// <summary>
    /// Свет зала по времени суток (22.12). Лучи из окон — параллельные, по настоящему направлению солнца (ночью — луны): светят только окна,
    /// в которые свет заходит с улицы; пятна на плитке сдвигаются туда, куда луч достаёт пола. К ночи лучи гаснут, зажигаются тёплые ореолы
    /// и пятна света под столами, включаются лампы над рядами; из окон по лунному направлению падают слабые синие лучи.
    /// Читает только глобалы атмосферы (_PoshtSunDir/_PoshtSunColor/_PoshtMoonDir/_PoshtNight/_PoshtHorizon) — ссылок на DayCycle нет.
    /// Объекты и ссылки ставит генератор (ChorsuHallBeams).
    /// </summary>
    public sealed class HallLighting : MonoBehaviour
    {
        [Serializable]
        public struct Win
        {
            public Transform fan, patch, glow;
            public Renderer fanR, patchR, glowR;
            public Vector3 origin, radial;
            public float yawDeg;
        }

        public Win[] wins;
        public Renderer oculus, lampGlow, pools;
        public Light[] tableLights;
        public float tableLightMax = 2.2f;
        [Tooltip("Восточные фонари: ночью включаются с базовой яркостью lanternBase[i]")]
        public Light[] lanternLights;
        [Tooltip("Материал дождя (M_Rain): капли падают через круглое окно купола на платформу")]
        public Material rainMat;
        ParticleSystem _oculusRain;
        [Tooltip("Бра подвала: горят, только когда камера под полом зала")]
        public Light[] basementLights;
        public float[] lanternBase;

        static readonly int SunDirId = Shader.PropertyToID("_PoshtSunDir");
        static readonly int SunColId = Shader.PropertyToID("_PoshtSunColor");
        static readonly int MoonDirId = Shader.PropertyToID("_PoshtMoonDir");
        static readonly int NightId = Shader.PropertyToID("_PoshtNight");
        static readonly int HorizonId = Shader.PropertyToID("_PoshtHorizon");
        static readonly int GainId = Shader.PropertyToID("_Gain");
        static readonly int TintId = Shader.PropertyToID("_Tint");
        static readonly int LitId = Shader.PropertyToID("_Lit");
        static readonly Vector3 BaseLocal = new Vector3(0f, -1f, -0.55f).normalized;   // направление веера в местных осях окна (радиус = +Z)
        static readonly Color MoonTint = new(0.62f, 0.74f, 1f), SunTint = new(1f, 0.96f, 0.86f), LampTint = new(1f, 0.76f, 0.48f);

        MaterialPropertyBlock _mpb;
        float _next;

        void OnEnable() => _next = 0f;

        /// <summary>Капли через окно в вершине: столб дождя r≈3.5 м, падает ~2 с и гаснет у платформы (потолок над ней — купол, пола в подвал не пробивает).</summary>
        void UpdateOculusRain(float rain)
        {
            if (!rainMat) return;
            if (!_oculusRain)
            {
                var go = new GameObject("FX_OculusRain");
                go.transform.SetParent(transform, false);
                go.transform.position = new Vector3(0, 27.3f, 0);
                _oculusRain = go.AddComponent<ParticleSystem>();
                _oculusRain.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                var main = _oculusRain.main;
                main.simulationSpace = ParticleSystemSimulationSpace.World;
                main.startLifetime = 2.15f;
                main.startSpeed = 0f;
                main.startSize3D = true;
                main.startSizeX = new ParticleSystem.MinMaxCurve(0.012f, 0.02f);
                main.startSizeY = new ParticleSystem.MinMaxCurve(0.4f, 0.6f);
                main.startSizeZ = 1f;
                main.startColor = new Color(0.8f, 0.86f, 0.92f, 0.45f);
                main.maxParticles = 600;
                var shape = _oculusRain.shape;
                shape.shapeType = ParticleSystemShapeType.Circle;
                shape.radius = 3.4f;
                shape.rotation = new Vector3(90f, 0, 0);
                var vel = _oculusRain.velocityOverLifetime;
                vel.enabled = true;
                vel.space = ParticleSystemSimulationSpace.World;
                vel.x = new ParticleSystem.MinMaxCurve(-0.2f, 0.2f);
                vel.y = new ParticleSystem.MinMaxCurve(-12.5f, -11f);
                vel.z = new ParticleSystem.MinMaxCurve(-0.2f, 0.2f);
                var em = _oculusRain.emission;
                em.rateOverTime = 0f;
                var r = go.GetComponent<ParticleSystemRenderer>();
                r.sharedMaterial = rainMat;
                r.renderMode = ParticleSystemRenderMode.Stretch;
                r.velocityScale = 0.035f;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                r.receiveShadows = false;
                _oculusRain.Play();
            }
            var emission = _oculusRain.emission;
            emission.rateOverTime = rain > 0.08f ? 220f * rain : 0f;
        }

        void Update()
        {
            if (Time.unscaledTime < _next) return;
            _next = Time.unscaledTime + 0.08f;
            _mpb ??= new MaterialPropertyBlock();
            var sd = Shader.GetGlobalVector(SunDirId);
            var sc = Shader.GetGlobalVector(SunColId);
            var md = Shader.GetGlobalVector(MoonDirId);
            var hz = Shader.GetGlobalVector(HorizonId);
            float night = Mathf.Clamp01(Shader.GetGlobalFloat(NightId));
            if (sd.sqrMagnitude < 0.01f) return;                         // атмосферы нет (редактор без игры)

            float sunUp = Mathf.Clamp01(Mathf.InverseLerp(-0.03f, 0.10f, sd.y));
            float lumSun = (sc.x + sc.y + sc.z) / 3f;
            float rain = Mathf.Clamp01(Shader.GetGlobalFloat("_PoshtRain"));
            UpdateOculusRain(rain);
            float brightDay = Mathf.Clamp01(lumSun / 1.4f) * (1f - 0.88f * rain);        // дождь и тучи: лучи и солнечные пятна гаснут
            var toSrc = Vector3.Lerp(new Vector3(md.x, md.y, md.z), new Vector3(sd.x, sd.y, sd.z), sunUp).normalized;
            var hDir = new Vector3(toSrc.x, 0, toSrc.z);
            hDir = hDir.sqrMagnitude < 1e-4f ? Vector3.forward : hDir.normalized;
            float e = Mathf.Clamp(Mathf.Asin(Mathf.Clamp(toSrc.y, -1f, 1f)) * Mathf.Rad2Deg, 28f, 80f) * Mathf.Deg2Rad;   // у горизонта луч был бы бесконечным
            var d = -(hDir * Mathf.Cos(e) + Vector3.up * Mathf.Sin(e));       // куда идёт свет
            var dH = new Vector3(d.x, 0, d.z).normalized;

            float lit = 0.6f * sunUp;
            float lf = LightFactor(hz, sc, lit);
            var tint = Color.Lerp(MoonTint, SunTint, sunUp);
            float moonK = night * (1f - sunUp);

            for (int k = 0; k < wins.Length; k++)
            {
                var w = wins[k];
                float face = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(-Vector3.Dot(dH, w.radial) * 1.5f));   // свет заходит в это окно
                float vis = 1.4f * brightDay * sunUp * (0.15f + 0.85f * face) + 0.34f * moonK * (0.12f + 0.88f * face);
                float gain = Mathf.Min(vis / lf, 8f);
                var yaw = Quaternion.Euler(0, w.yawDeg, 0);
                if (w.fan)
                {
                    w.fan.SetPositionAndRotation(w.origin, Quaternion.FromToRotation(yaw * BaseLocal, d) * yaw);
                    Set(w.fanR, lit, gain, tint);
                }
                if (w.glow) Set(w.glowR, lit, Mathf.Min(gain * (0.5f + 0.7f * face), 8f), tint);
                if (w.patch)
                {
                    float t = (w.origin.y - 0.07f) / -d.y;
                    var hit = w.origin + d * t;
                    float r = new Vector2(hit.x, hit.z).magnitude;
                    float inside = Mathf.Clamp01((33f - r) / 4f) * Mathf.Clamp01((r - 3f) / 3f);          // за стеной зала и у колонны пятна нет
                    hit.y = r < 8.3f ? 0.55f : 0.07f;                                                      // платформа в центре выше пола
                    w.patch.SetPositionAndRotation(hit, Quaternion.LookRotation(dH));
                    w.patch.localScale = new Vector3(1f, 1f, Mathf.Clamp(1f / Mathf.Sin(e), 1f, 2.2f));
                    Set(w.patchR, lit, gain * inside * 0.7f, tint);
                }
            }

            // круглое окно в вершине: днём яркое, зависит от высоты солнца; ночью — слабое лунно-синее
            float zen = Mathf.Clamp01(sd.y);
            float visOc = 1.2f * brightDay * sunUp * (0.4f + 0.6f * zen) + 0.16f * moonK;
            if (oculus) Set(oculus, lit, Mathf.Min(visOc / lf, 8f), tint);

            // искусственный свет: нарастает с сумерек (comp — поправка на дневной множитель шейдера: _Lit 0 → цвет неба)
            float lamp = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.05f, 0.7f, night));
            lamp = Mathf.Max(lamp, 0.55f * rain * sunUp);                     // в ливень днём в зале зажигают фонари
            float lf0 = LightFactor(hz, sc, 0f);
            if (lampGlow) Set(lampGlow, 0f, Mathf.Min((0.2f + 0.85f * lamp) / lf0, 10f), LampTint);
            if (pools) Set(pools, 0f, Mathf.Min(0.42f * lamp / lf0, 10f), LampTint);
            if (basementLights != null)
            {
                var cam = Camera.main;
                bool below = cam && cam.transform.position.y < -0.3f;
                foreach (var l in basementLights) if (l) l.enabled = below;
            }
            if (lanternLights != null)
            {
                bool on = lamp > 0.01f;
                for (int i = 0; i < lanternLights.Length; i++)
                {
                    var l = lanternLights[i];
                    if (!l) continue;
                    l.enabled = on;
                    l.intensity = (lanternBase != null && i < lanternBase.Length ? lanternBase[i] : 1.5f) * lamp;
                }
            }
            if (tableLights != null)
            {
                bool on = lamp > 0.01f;
                foreach (var l in tableLights)
                {
                    if (!l) continue;
                    l.enabled = on;
                    l.intensity = tableLightMax * lamp;
                }
            }
        }

        static float LightFactor(Vector4 hz, Vector4 sc, float lit)
        {
            float h = (hz.x + hz.y + hz.z) / 3f, s = (sc.x + sc.y + sc.z) / 3f;
            return Mathf.Max(0.08f, Mathf.Lerp(h * 0.9f + 0.1f, s * 0.75f + h * 0.35f, lit));
        }

        void Set(Renderer r, float lit, float gain, Color tint)
        {
            if (!r) return;
            r.GetPropertyBlock(_mpb);
            _mpb.SetFloat(LitId, lit);
            _mpb.SetFloat(GainId, gain);
            _mpb.SetColor(TintId, tint);
            r.SetPropertyBlock(_mpb);
        }
    }
}
