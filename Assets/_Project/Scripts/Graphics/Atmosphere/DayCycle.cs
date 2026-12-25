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
        /// <summary>Объёмные облака и их тени.</summary>
        public CloudSky Clouds { get; } = new();
        /// <summary>Какое небо, во сколько раз быстрее ветер, откуда смотрим (ставит Atmosphere).</summary>
        public SkyLook Sky { get; set; } = new(0.42f, 0.5f, 0.3f);
        public float CloudWind { get; set; } = 1f;
        public Vector3 Eye { get; set; } = new(0f, 2f, 0f);
        /// <summary>Подбор вида (variants.txt): скорость облаков, м/с; густота, 1/м; размер клубов, м; сила тени на земле.</summary>
        [NonSerialized] public float cloudSpeed = 5f, cloudThick = 0.05f, cloudSize = 760f, cloudShade = 0.62f;
        /// <summary>≥ 0 — облачность и тип заданы вручную (съёмка).</summary>
        [NonSerialized] public float cloudCover = -1f, cloudType = -1f;
        /// <summary>Съёмка: сдвинуть облака по ветру, м (поставить тень на нужное место).</summary>
        [NonSerialized] public float cloudAhead;

        public Func<float> Minutes;
        public float Elevation { get; private set; }
        public float Azimuth { get; private set; }
        public Light Sun => sun;

        /// <summary>Множитель плотности объёмного света (профиль).</summary>
        public float VolumetricDensity = 1f;
        /// <summary>Пасмурность от погоды 0..1: тусклое рассеянное солнце, серое небо, гуще дымка.</summary>
        public float Overcast;
        /// <summary>0..1: идёт дождь — дома вдали тонут в пелене, рассеянный свет слабее (ставит Atmosphere).</summary>
        public float Rain { get; set; }
        /// <summary>0..1: камера под куполом — уличная дымка в зал не заходит (ставит Atmosphere).</summary>
        public float Indoor { get; set; }
        /// <summary>0..1: идёт снег — даль тонет в белой пелене (ставит Atmosphere).</summary>
        public float Snow { get; set; }
        /// <summary>0..1: туман или пыль — даль тает; пыль ещё и желтит небо у горизонта (ставит Atmosphere).</summary>
        public float Mist { get; set; }
        public float Dusty { get; set; }
        /// <summary>0..1: вспышка молнии (ставит Atmosphere).</summary>
        public float Flash { get; set; }
        /// <summary>Гроза 0..1: тучи темнее, чем в обычный ливень (ставит Atmosphere).</summary>
        public float Storm { get; set; }
        /// <summary>Съёмка: миг вспышки, с после удара.</summary>
        public float? BoltHold { get; set; }
        [System.NonSerialized] public float boltGlow = 11f, boltRadius = 260f, stormDark = 0.42f;

        // весна — исходный вид; лето: солнце выше и белее, воздух в пыли; осень: низкое золотое солнце, прозрачно и синё; зима: короткий день, бледное небо
        static readonly float[] RiseAt = { 340f, 318f, 382f, 425f }, SetAt = { 1190f, 1215f, 1108f, 1072f }, MaxEl = { 64f, 70f, 44f, 31f };
        static float S(float[] v, float own)
        {
            var w = Seasons.Weights; float sum = w.x + w.y + w.z + w.w;
            return sum < 0.01f ? own : (v[0] * w.x + v[1] * w.y + v[2] * w.z + v[3] * w.w) / sum;
        }
        public float Sunrise => S(RiseAt, sunrise);
        public float Sunset => S(SetAt, sunset);

        UniversalAdditionalLightData _sunData;
        Vector2 _cloudOffset;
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

        // ключи по высоте солнца (°): цвет солнца, сила, небо, дымка.
        // Ночь (2026-12-14): −14° — глубокая ночь (лунный свет), −6° — «синий час», −2° — сразу после заката.
        static readonly float[] Elev = { -14f, -6f, -2f, 4f, 12f, 25f, 45f, 70f };
        static readonly Color[] SunC = { C(0.55f, 0.66f, 1f), C(0.62f, 0.62f, 0.9f), C(1f, 0.38f, 0.18f), C(1f, 0.52f, 0.26f), C(1f, 0.7f, 0.46f), C(1f, 0.85f, 0.68f), C(1f, 0.93f, 0.84f), C(1f, 0.97f, 0.93f) };
        static readonly float[] SunI = { 0f, 0f, 0.25f, 1.0f, 1.6f, 2.05f, 2.3f, 2.4f };
        static readonly Color[] ZenC = { C(0.015f, 0.03f, 0.075f), C(0.05f, 0.08f, 0.2f), C(0.16f, 0.2f, 0.4f), C(0.2f, 0.3f, 0.58f), C(0.18f, 0.36f, 0.72f), C(0.17f, 0.4f, 0.8f), C(0.14f, 0.38f, 0.82f), C(0.12f, 0.36f, 0.82f) };
        static readonly Color[] HorC = { C(0.05f, 0.075f, 0.14f), C(0.36f, 0.27f, 0.38f), C(0.96f, 0.56f, 0.34f), C(0.96f, 0.7f, 0.5f), C(0.84f, 0.8f, 0.74f), C(0.66f, 0.78f, 0.9f), C(0.6f, 0.76f, 0.92f), C(0.58f, 0.75f, 0.92f) };
        static readonly Color[] FogC = { C(0.05f, 0.065f, 0.11f), C(0.24f, 0.21f, 0.3f), C(0.72f, 0.54f, 0.44f), C(0.8f, 0.66f, 0.54f), C(0.72f, 0.74f, 0.76f), C(0.62f, 0.72f, 0.84f), C(0.6f, 0.72f, 0.86f), C(0.58f, 0.71f, 0.86f) };
        static readonly Color[] AmbSky = { C(0.1f, 0.13f, 0.24f), C(0.2f, 0.2f, 0.34f), C(0.3f, 0.32f, 0.46f), C(0.38f, 0.42f, 0.6f), C(0.42f, 0.5f, 0.7f), C(0.44f, 0.54f, 0.76f), C(0.45f, 0.56f, 0.78f), C(0.45f, 0.57f, 0.8f) };
        static readonly Color[] AmbEq = { C(0.08f, 0.09f, 0.15f), C(0.22f, 0.18f, 0.24f), C(0.5f, 0.36f, 0.3f), C(0.56f, 0.44f, 0.38f), C(0.56f, 0.5f, 0.46f), C(0.54f, 0.52f, 0.5f), C(0.53f, 0.53f, 0.52f), C(0.53f, 0.54f, 0.53f) };
        static readonly Color[] AmbGr = { C(0.04f, 0.04f, 0.05f), C(0.12f, 0.09f, 0.09f), C(0.26f, 0.2f, 0.16f), C(0.3f, 0.24f, 0.19f), C(0.32f, 0.26f, 0.21f), C(0.33f, 0.27f, 0.22f), C(0.34f, 0.28f, 0.23f), C(0.34f, 0.29f, 0.24f) };
        static readonly float[] Haze = { 0.7f, 1.3f, 1.6f, 1.45f, 1.15f, 0.9f, 0.6f, 0.5f }; // утренняя/вечерняя дымка гуще

        static readonly int NightId = Shader.PropertyToID("_PoshtNight");
        static readonly int MoonDir = Shader.PropertyToID("_PoshtMoonDir");
        /// <summary>Ночь 0..1: 0 — солнце выше 2°, 1 — ниже −7° (фонари, окна, звёзды).</summary>
        public float Night { get; private set; }
        [Tooltip("Сила лунного света ночью")]
        [SerializeField] float moonIntensity = 0.32f;
        [System.NonSerialized] public float moonTurn = 0f, moonGain = 1.5f;

        /// <summary>Съёмка: во сколько раз усилить рассеянный свет неба (поиск причин тёмных мест).</summary>
        [NonSerialized] public float ambientGain = 1f;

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

        void OnDisable() { Shader.SetGlobalFloat(SkyOn, 0f); Clouds.Release(); }

        void LateUpdate() => Apply();

        /// <summary>Минуты от полуночи: от часов HUD или стартовые 07:35.</summary>
        public float Now => Minutes != null ? Minutes() : 7 * 60 + 35;

        /// <summary>Высота (°) и азимут (° от севера по часовой) солнца для минут от полуночи.</summary>
        public void SunAt(float minutes, out float elevation, out float azimuth)
        {
            float sunrise = Sunrise, sunset = Sunset, maxElevation = S(MaxEl, this.maxElevation);
            float u = (minutes - sunrise) / (sunset - sunrise);
            // дуга чуть приподнята (+3°): у самого горизонта игра темнела бы раньше, чем на часах вечер
            elevation = maxElevation * Mathf.Sin(Mathf.Clamp01(u) * Mathf.PI) + 3f * (1f - Mathf.Abs(u * 2f - 1f));
            // за горизонтом: ~9° в час вниз (сумерки около часа), до −24°
            if (u > 1f) elevation = -Mathf.Min((minutes - sunset) / 60f * 9f, 24f);
            else if (u < 0f) elevation = -Mathf.Min((sunrise - minutes) / 60f * 9f, 24f);
            elevation = Mathf.Max(elevation, -24f);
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
            var sw = Seasons.Weights;
            float dayK = Mathf.InverseLerp(-2f, 8f, el);                          // сезонный оттенок — днём, ночь у всех одна
            sc *= Color.Lerp(Color.white, sw.y * C(1.03f, 1f, 0.93f) + sw.z * C(1.06f, 0.95f, 0.78f) + sw.w * C(1.03f, 0.97f, 0.9f) + (1f - sw.y - sw.z - sw.w) * C(1f, 1f, 1f), dayK);
            si *= 1f + (0.12f * sw.y + 0.12f * sw.z + 0.1f * sw.w) * dayK;
            si *= Mathf.Lerp(1f, 0.32f, ov);
            sc = Color.Lerp(sc, new Color(0.86f, 0.9f, 0.96f), ov);
            // ночью свет даёт луна: высоко на юго-востоке, холодная; солнце под горизонтом не светит
            Night = Mathf.InverseLerp(2f, -7f, el);
            // луна всходит на юго-востоке и идёт на юг, невысоко: от метро она висит над куполом, а не за верхним краем кадра
            float late = Mathf.Repeat(Now - Sunset, 1440f) / 600f;
            float mA = (150f + 70f * late + moonTurn) * Mathf.Deg2Rad, mE = (20f + 12f * Mathf.Sin(Mathf.Clamp01(late) * Mathf.PI)) * Mathf.Deg2Rad;
            var toMoon = new Vector3(Mathf.Sin(mA) * Mathf.Cos(mE), Mathf.Sin(mE), Mathf.Cos(mA) * Mathf.Cos(mE));
            float moonVis = Mathf.InverseLerp(-1.5f, -8f, el);
            Shader.SetGlobalFloat(NightId, Night);
            Shader.SetGlobalVector(MoonDir, toMoon);
            if (sun)
            {
                bool moon = el < -1.5f;
                sun.transform.rotation = Quaternion.LookRotation(moon ? -toMoon : -toSun, Vector3.up);
                sun.color = moon ? new Color(0.62f, 0.72f, 1f) : sc;
                sun.intensity = moon ? moonIntensity * moonGain * moonVis * Mathf.Lerp(1f, 0.35f, ov) : si;
                // у горизонта тени бесконечные и рваные — мягче
                sun.shadowStrength = (moon ? 0.6f : Mathf.Lerp(0.55f, 0.85f, Mathf.InverseLerp(3f, 15f, el))) * Mathf.Lerp(1f, 0.45f, ov);
            }

            var grey = new Color(0.5f, 0.54f, 0.58f);
            grey *= 1f - stormDark * Storm; grey.a = 1f;
            Color zen = Color.Lerp(Eval(ZenC, el), grey * 0.85f, ov), hor = Color.Lerp(Eval(HorC, el), grey * 1.15f, ov);
            float clear = (1f - ov) * dayK;
            zen = Color.Lerp(zen, C(0.24f, 0.44f, 0.78f), 0.35f * sw.y * clear);
            hor = Color.Lerp(hor, C(0.86f, 0.82f, 0.72f), 0.45f * sw.y * clear);
            zen = Color.Lerp(zen, C(0.09f, 0.3f, 0.76f), 0.45f * sw.z * clear);
            hor = Color.Lerp(hor, C(0.8f, 0.8f, 0.78f), 0.3f * sw.z * clear);
            zen = Color.Lerp(zen, C(0.3f, 0.5f, 0.78f), 0.5f * sw.w * clear);
            hor = Color.Lerp(hor, C(0.86f, 0.87f, 0.9f), 0.45f * sw.w * clear);
            hor = Color.Lerp(hor, C(0.74f, 0.77f, 0.81f), Snow * dayK); zen = Color.Lerp(zen, C(0.6f, 0.64f, 0.7f), Snow * dayK);
            // в пасмурь рассеянный свет ровнее и чуть ярче (облака светят сами), в ливень — темнее: тучи плотные
            float dim = Mathf.Lerp(1f, 0.8f, Rain) * ambientGain;
            RenderSettings.ambientSkyColor = Color.Lerp(Eval(AmbSky, el), new Color(0.5f, 0.53f, 0.58f), ov) * dim;
            RenderSettings.ambientEquatorColor = Color.Lerp(Eval(AmbEq, el), new Color(0.46f, 0.48f, 0.5f), ov) * dim;
            if (Flash > 0.001f)
            {
                var bolt = C(0.75f, 0.84f, 1.05f) * (Flash * (1f - 0.7f * Indoor));
                RenderSettings.ambientSkyColor += bolt; RenderSettings.ambientEquatorColor += bolt * 0.6f;
                float all = Clouds.Ready ? 0.12f : 1f;                    // тучи светятся изнутри сами, небо целиком лишь чуть бледнеет
                zen += bolt * (0.5f * all); hor += bolt * (0.8f * all);
            }
            // снег подсвечивает снизу холодным, лето — тёплой пылью
            RenderSettings.ambientGroundColor = Color.Lerp(Color.Lerp(Eval(AmbGr, el), C(0.42f, 0.34f, 0.24f), 0.4f * sw.y * dayK), C(0.5f, 0.55f, 0.64f), 0.75f * sw.w * dayK);
            var fog = Color.Lerp(Eval(FogC, el), grey * 1.1f, ov);
            fog = Color.Lerp(fog, C(0.82f, 0.76f, 0.64f), 0.45f * sw.y * clear);
            fog = Color.Lerp(fog, C(0.8f, 0.83f, 0.88f), Mathf.Max(0.45f * sw.w * clear, Snow * dayK));
            // конец дымки — от профиля (LOW видит ближе), в дождь ближе
            var prof = GraphicsProfileService.Current;
            // лёгкая пыльная дымка на дальних домах: конец ближе (×0.75), начало у 55 м — ближний план чистый
            float end = (prof ? Mathf.Min(prof.fogEnd, prof.cameraFar - 5f) : 560f) * 0.75f;
            // в ливень дома вдали тонут в серой пелене; под куполом воздух чистый, что бы ни было на улице
            float street = 1f - Indoor;
            RenderSettings.fogEndDistance = Mathf.Lerp(end, Mathf.Min(end, Mathf.Lerp(260f, 150f, Rain)), ov * street);
            RenderSettings.fogStartDistance = Mathf.Min(Mathf.Lerp(55f, Mathf.Lerp(25f, 9f, Rain), ov * street), RenderSettings.fogEndDistance * 0.5f);
            float mst = Mist * street;
            RenderSettings.fogEndDistance = Mathf.Lerp(RenderSettings.fogEndDistance, Mathf.Min(end, 230f), mst);
            RenderSettings.fogStartDistance = Mathf.Lerp(RenderSettings.fogStartDistance, 14f, mst);
            var haze0 = C(0.84f, 0.72f, 0.54f) * Mathf.Lerp(1f, 0.6f, ov); haze0.a = 1f;
            fog = Color.Lerp(fog, haze0, 0.6f * Dusty * street * dayK); hor = Color.Lerp(hor, haze0, 0.55f * Dusty * dayK);
            hor = Color.Lerp(hor, fog, 0.35f * Mist * (1f - Dusty));
            float white = Snow * street;
            RenderSettings.fogEndDistance = Mathf.Lerp(RenderSettings.fogEndDistance, Mathf.Min(end, 170f), white);
            RenderSettings.fogStartDistance = Mathf.Lerp(RenderSettings.fogStartDistance, 12f, white);
            RenderSettings.fogEndDistance *= 1f - 0.18f * sw.y * street;
            RenderSettings.fogColor = fog;

            // облака: ветер и медленно меняющаяся облачность
            float t = Time.time;
            var look = Sky;
            look.Cover = Mathf.Clamp(look.Cover + (Mathf.PerlinNoise(t * 0.004f, 3.7f) - 0.5f) * 0.10f * (1f - ov), 0f, 1.1f);
            if (cloudCover >= 0f) look.Cover = cloudCover;
            if (cloudType >= 0f) look.Type = cloudType;
            _cover = look.Cover;
            _cloudOffset += new Vector2(WindField.Dir.x, WindField.Dir.z) * (0.0026f * CloudWind * Time.deltaTime);   // запасное плоское небо
            var sunLin = (Vector4)(sc * (si * 0.85f));
            Shader.SetGlobalFloat(SkyOn, 1f);
            Shader.SetGlobalVector(SunDir, toSun);
            Shader.SetGlobalVector(SunCol, sunLin);
            Shader.SetGlobalVector(Zenith, zen);
            Shader.SetGlobalVector(Horizon, hor);
            Shader.SetGlobalVector(Ground, Color.Lerp(fog, Eval(AmbGr, el), 0.4f));
            // ночью облака — тёмные силуэты с лунной каймой, в сумерках ещё розовые
            float cloudDim = Mathf.Lerp(1f, 0.1f, Night);
            Shader.SetGlobalVector(CloudLit, Color.Lerp(Color.Lerp(Color.white * 1.1f, sc * 1.25f, Mathf.InverseLerp(30f, 3f, el)), grey * 1.25f, ov) * cloudDim);
            Shader.SetGlobalVector(CloudShade, Color.Lerp(Color.Lerp(zen, hor, 0.45f) * 0.72f, grey * 0.62f, ov) * Mathf.Lerp(1f, 0.35f, Night));
            Shader.SetGlobalVector(Cloud, new Vector4(_cloudOffset.x, _cloudOffset.y, _cover, t));

            // объёмные облака и их тень; в пасмурь солнце уже приглушено выше — второй раз тенью не гасим
            Clouds.Tick(this, _sunData, look, Eye, Now, cloudShade * Mathf.Lerp(1f, 0.12f, ov) * Mathf.InverseLerp(2f, 9f, sun ? -sun.transform.forward.y * 57.3f : 0f));

            // объёмный свет: гуще утром и вечером
            float haze = EvalF(Haze, el) * (1f + 0.25f * sw.y + 0.35f * sw.z) * VolumetricDensity * (1f + ov);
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
