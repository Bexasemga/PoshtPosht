using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Posht.Graphics
{
    /// <summary>
    /// Смена времени суток над Чорсу: солнце идёт по дуге восток → юг → запад по игровым часам HUD,
    /// цвет и сила солнца, небо (Posht/SkyClouds), рассеянный свет, дымка, облака и их тени (cookie солнца),
    /// объёмный свет (_PoshtVol*). Всё — от высоты солнца: утро и вечер тёплые и длинные, полдень белый и короткий.
    /// Часы — источник <see cref="Minutes"/> (ставит SceneInstaller); без него — стоит 07:35.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class DayCycle : MonoBehaviour
    {
        [SerializeField] Light sun;
        [Tooltip("Восход и закат, минуты от полуночи (лето в Ташкенте)")]
        [SerializeField] float sunrise = 5 * 60 + 40, sunset = 19 * 60 + 50;
        [SerializeField] float maxElevation = 64f;
        [Tooltip("Азимут восхода и заката (° от севера по часовой)")]
        [SerializeField] float azimuthRise = 78f, azimuthSet = 282f;
        [Tooltip("Ветер облаков, м/с (тени облаков бегут по рынку)")]
        [SerializeField] Vector2 wind = new(2.2f, 0.9f);
        [SerializeField] float cookieSize = 150f;

        public Func<float> Minutes;
        public float Elevation { get; private set; }
        public float Azimuth { get; private set; }
        public Light Sun => sun;

        /// <summary>Множитель плотности объёмного света (профиль).</summary>
        public float VolumetricDensity = 1f;
        /// <summary>Пасмурность от погоды 0..1: тусклое рассеянное солнце, серое небо, гуще дымка.</summary>
        public float Overcast;

        UniversalAdditionalLightData _sunData;
        Vector2 _cloudOffset, _cookieMeters;
        float _cover = 0.45f;

        static readonly int SkyOn = Shader.PropertyToID("_PoshtSkyOn");
        static readonly int SunDir = Shader.PropertyToID("_PoshtSunDir");
        static readonly int SunCol = Shader.PropertyToID("_PoshtSunColor");
        static readonly int Zenith = Shader.PropertyToID("_PoshtZenith");
        static readonly int Horizon = Shader.PropertyToID("_PoshtHorizon");
        static readonly int Ground = Shader.PropertyToID("_PoshtGround");
        static readonly int CloudLit = Shader.PropertyToID("_PoshtCloudLit");
        static readonly int CloudShade = Shader.PropertyToID("_PoshtCloudShade");
        static readonly int Cloud = Shader.PropertyToID("_PoshtCloud");
        static readonly int VolParams = Shader.PropertyToID("_PoshtVolParams");
        static readonly int VolColor = Shader.PropertyToID("_PoshtVolColor");
        static readonly int VolAmbient = Shader.PropertyToID("_PoshtVolAmbient");

        // ключи по высоте солнца (°): цвет солнца, сила, небо, дымка
        static readonly float[] Elev = { -2f, 4f, 12f, 25f, 45f, 70f };
        static readonly Color[] SunC = { C(1f, 0.38f, 0.18f), C(1f, 0.52f, 0.26f), C(1f, 0.7f, 0.46f), C(1f, 0.85f, 0.68f), C(1f, 0.93f, 0.84f), C(1f, 0.97f, 0.93f) };
        static readonly float[] SunI = { 0.25f, 1.0f, 1.6f, 2.05f, 2.3f, 2.4f };
        static readonly Color[] ZenC = { C(0.16f, 0.2f, 0.4f), C(0.2f, 0.3f, 0.58f), C(0.18f, 0.36f, 0.72f), C(0.17f, 0.4f, 0.8f), C(0.14f, 0.38f, 0.82f), C(0.12f, 0.36f, 0.82f) };
        static readonly Color[] HorC = { C(0.96f, 0.56f, 0.34f), C(0.96f, 0.7f, 0.5f), C(0.84f, 0.8f, 0.74f), C(0.66f, 0.78f, 0.9f), C(0.6f, 0.76f, 0.92f), C(0.58f, 0.75f, 0.92f) };
        static readonly Color[] FogC = { C(0.72f, 0.54f, 0.44f), C(0.8f, 0.66f, 0.54f), C(0.72f, 0.74f, 0.76f), C(0.62f, 0.72f, 0.84f), C(0.6f, 0.72f, 0.86f), C(0.58f, 0.71f, 0.86f) };
        static readonly Color[] AmbSky = { C(0.3f, 0.32f, 0.46f), C(0.38f, 0.42f, 0.6f), C(0.42f, 0.5f, 0.7f), C(0.44f, 0.54f, 0.76f), C(0.45f, 0.56f, 0.78f), C(0.45f, 0.57f, 0.8f) };
        static readonly Color[] AmbEq = { C(0.5f, 0.36f, 0.3f), C(0.56f, 0.44f, 0.38f), C(0.56f, 0.5f, 0.46f), C(0.54f, 0.52f, 0.5f), C(0.53f, 0.53f, 0.52f), C(0.53f, 0.54f, 0.53f) };
        static readonly Color[] AmbGr = { C(0.26f, 0.2f, 0.16f), C(0.3f, 0.24f, 0.19f), C(0.32f, 0.26f, 0.21f), C(0.33f, 0.27f, 0.22f), C(0.34f, 0.28f, 0.23f), C(0.34f, 0.29f, 0.24f) };
        static readonly float[] Haze = { 1.6f, 1.45f, 1.15f, 0.9f, 0.6f, 0.5f }; // утренняя/вечерняя дымка гуще

        static Color C(float r, float g, float b) => new(r, g, b, 1f);

        public void Init(Light sunLight, Func<float> minutes)
        {
            sun = sunLight;
            Minutes = minutes;
            if (sun) _sunData = sun.GetUniversalAdditionalLightData();
            Shader.SetGlobalFloat(SkyOn, 1f);
            Apply();
        }

        void Awake()
        {
            if (sun) _sunData = sun.GetUniversalAdditionalLightData();
        }

        void OnDisable() => Shader.SetGlobalFloat(SkyOn, 0f);

        void LateUpdate() => Apply();

        /// <summary>Минуты от полуночи: от часов HUD или стартовые 07:35.</summary>
        public float Now => Minutes != null ? Minutes() : 7 * 60 + 35;

        /// <summary>Высота (°) и азимут (° от севера по часовой) солнца для минут от полуночи.</summary>
        public void SunAt(float minutes, out float elevation, out float azimuth)
        {
            float u = (minutes - sunrise) / (sunset - sunrise);
            // дуга чуть приподнята (+3°): у самого горизонта игра темнела бы раньше, чем на часах вечер
            elevation = Mathf.Max(maxElevation * Mathf.Sin(Mathf.Clamp01(u) * Mathf.PI) + 3f * (1f - Mathf.Abs(u * 2f - 1f)), 1.5f);
            if (u < 0f || u > 1f) elevation = 1.5f;
            azimuth = Mathf.Lerp(azimuthRise, azimuthSet, Mathf.Clamp01(u));
        }

        public void Apply()
        {
            SunAt(Now, out float el, out float az);
            Elevation = el; Azimuth = az;

            // направление на солнце (+X восток, +Z север)
            float e = el * Mathf.Deg2Rad, a = az * Mathf.Deg2Rad;
            var toSun = new Vector3(Mathf.Sin(a) * Mathf.Cos(e), Mathf.Sin(e), Mathf.Cos(a) * Mathf.Cos(e));

            Color sc = Eval(SunC, el);
            float si = EvalF(SunI, el);
            float ov = Overcast;
            si *= Mathf.Lerp(1f, 0.32f, ov);
            sc = Color.Lerp(sc, new Color(0.86f, 0.9f, 0.96f), ov);
            if (sun)
            {
                sun.transform.rotation = Quaternion.LookRotation(-toSun, Vector3.up);
                sun.color = sc;
                sun.intensity = si;
                // у горизонта тени бесконечные и рваные — мягче
                sun.shadowStrength = Mathf.Lerp(0.55f, 0.85f, Mathf.InverseLerp(3f, 15f, el)) * Mathf.Lerp(1f, 0.45f, ov);
            }

            var grey = new Color(0.5f, 0.54f, 0.58f);
            Color zen = Color.Lerp(Eval(ZenC, el), grey * 0.85f, ov), hor = Color.Lerp(Eval(HorC, el), grey * 1.15f, ov);
            // в пасмурь рассеянный свет ровнее и чуть ярче (облака светят сами)
            RenderSettings.ambientSkyColor = Color.Lerp(Eval(AmbSky, el), new Color(0.5f, 0.53f, 0.58f), ov);
            RenderSettings.ambientEquatorColor = Color.Lerp(Eval(AmbEq, el), new Color(0.46f, 0.48f, 0.5f), ov);
            RenderSettings.ambientGroundColor = Eval(AmbGr, el);
            var fog = Color.Lerp(Eval(FogC, el), grey * 1.1f, ov);
            // конец дымки — от профиля (LOW видит ближе), в дождь ближе
            var prof = GraphicsProfileService.Current;
            float end = prof ? Mathf.Min(prof.fogEnd, prof.cameraFar - 5f) : 560f;
            RenderSettings.fogEndDistance = Mathf.Lerp(end, Mathf.Min(end, 260f), ov);
            RenderSettings.fogStartDistance = Mathf.Min(Mathf.Lerp(75f, 25f, ov), RenderSettings.fogEndDistance * 0.5f);
            RenderSettings.fogColor = fog;

            // облака: ветер и медленно меняющаяся облачность
            float t = Time.time;
            _cloudOffset += wind * (Time.deltaTime / 900f);
            _cookieMeters += wind * Time.deltaTime;
            _cover = Mathf.Lerp(Mathf.Lerp(0.32f, 0.55f, Mathf.PerlinNoise(t * 0.004f, 3.7f)), 0.95f, ov);
            var sunLin = (Vector4)(sc * (si * 0.85f));
            Shader.SetGlobalFloat(SkyOn, 1f);
            Shader.SetGlobalVector(SunDir, toSun);
            Shader.SetGlobalVector(SunCol, sunLin);
            Shader.SetGlobalVector(Zenith, zen);
            Shader.SetGlobalVector(Horizon, hor);
            Shader.SetGlobalVector(Ground, Color.Lerp(fog, Eval(AmbGr, el), 0.4f));
            Shader.SetGlobalVector(CloudLit, Color.Lerp(Color.Lerp(Color.white * 1.1f, sc * 1.25f, Mathf.InverseLerp(30f, 3f, el)), grey * 1.25f, ov));
            Shader.SetGlobalVector(CloudShade, Color.Lerp(Color.Lerp(zen, hor, 0.45f) * 0.72f, grey * 0.62f, ov));
            Shader.SetGlobalVector(Cloud, new Vector4(_cloudOffset.x, _cloudOffset.y, _cover, t));

            // тени облаков: cookie солнца плывёт с той же скоростью, что и облака на небе (в метрах)
            if (_sunData && sun.cookie)
            {
                _sunData.lightCookieSize = new Vector2(cookieSize, cookieSize);
                _sunData.lightCookieOffset = _cookieMeters;
            }

            // объёмный свет: гуще утром и вечером
            float haze = EvalF(Haze, el) * VolumetricDensity * (1f + ov);
            Shader.SetGlobalVector(VolParams, new Vector4(0.006f * haze, 0.08f, 0.62f, 70f));
            Shader.SetGlobalVector(VolColor, (Vector4)(sc * (si * 0.4f)));
            Shader.SetGlobalVector(VolAmbient, (Vector4)(fog * 0.12f));
        }

        static int Seg(float el, out float k)
        {
            int i = 0;
            while (i < Elev.Length - 2 && el > Elev[i + 1]) i++;
            k = Mathf.Clamp01((el - Elev[i]) / (Elev[i + 1] - Elev[i]));
            return i;
        }

        static Color Eval(Color[] c, float el) { int i = Seg(el, out float k); return Color.Lerp(c[i], c[i + 1], k); }
        static float EvalF(float[] f, float el) { int i = Seg(el, out float k); return Mathf.Lerp(f[i], f[i + 1], k); }
    }
}
