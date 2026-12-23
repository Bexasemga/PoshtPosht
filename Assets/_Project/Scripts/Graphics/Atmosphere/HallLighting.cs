using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace Posht.Graphics
{
    /// <summary>
    /// Свет зала по времени суток (22.12). Днём три слоя: слабый холодный фон (запечённые пробы), настоящее солнце
    /// из окон купола с тенями (<see cref="HallSun"/>) и тёплые лампы над прилавками (<see cref="HallLamps"/>) — на их контрасте и держится картинка.
    /// Лучи из окон — параллельные, по настоящему направлению солнца (ночью — луны). К ночи лучи гаснут, зажигаются тёплые ореолы
    /// и пятна света под столами; из окон по лунному направлению падают слабые синие лучи. В ливень солнца нет: горят лампы, из круглого
    /// окна льёт столб дождя (<see cref="OculusRain"/>).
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
        [Tooltip("Материал дождя (M_Rain): капли падают через круглое окно купола на платформу — OculusRain")]
        public Material rainMat;
        [Tooltip("Бра подвала: горят, только когда камера под полом зала")]
        public Light[] basementLights;
        public float[] lanternBase;

        // Вид зала днём. Не сериализуется нарочно: сцену собирает генератор, а подбор идёт в коде (съёмка -hallshots с variants.txt).
        /// <summary>Лампы над прилавками днём (в сумерки и в дождь — на полную).</summary>
        [NonSerialized] public float dayCounterLamps = 0.8f;
        /// <summary>Общие лампы рядов и восточные фонари днём.</summary>
        [NonSerialized] public float dayLamps = 0.3f;
        /// <summary>Видимые лучи из окон купола; много — молочная дымка на весь зал.</summary>
        [NonSerialized] public float fans = 0.42f;
        /// <summary>Клубы пыли в воздухе зала: на полной силе — ровная молочная муть поверх всего.</summary>
        [NonSerialized] public float haze = 0.35f;
        /// <summary>Рассеянный отвесный свет под круглым окном.</summary>
        [NonSerialized] public float column = 0.3f;
        /// <summary>Сияние вокруг солнечных пятен на полу.</summary>
        [NonSerialized] public float patches = 0.25f;
        /// <summary>Ореолы ламп: больше 0.4 — сливаются над рядами в «пламя».</summary>
        [NonSerialized] public float halo = 0.26f;
        /// <summary>Рассеянный свет из круглого окна (прожектор LanternSun).</summary>
        [NonSerialized] public float skylight = 0.6f;
        /// <summary>Запечённый свет проб, пока камера в зале. На полной силе он заливает зал ровно — солнца и ламп не видно.</summary>
        [NonSerialized] public float probes = 0.48f;
        /// <summary>Доля света неба в пробах: больше — фон холоднее.</summary>
        [NonSerialized] public float probesSky = 1.3f;
        /// <summary>Переливы лучей из окон 0..1: каждый луч дышит сам по себе и чуть золотится (заставка меню; в игре 0).</summary>
        [NonSerialized] public float shimmer;
        /// <summary>Во сколько раз фон темнее в ливень.</summary>
        [NonSerialized] public float storm = 0.6f;

        OculusRain _oculusRain;
        HallSun _sun;
        HallLamps _lamps;
        DomeDaylight _dome;
        Vector3 _toSun = Vector3.up;
        Color _sunColor = Color.white;
        float _sunK, _lampK;
        ProbeVolumesOptions _probes;
        Material _haze;
        float _haze0;

        static readonly int SunDirId = Shader.PropertyToID("_PoshtSunDir");
        static readonly int SunColId = Shader.PropertyToID("_PoshtSunColor");
        static readonly int MoonDirId = Shader.PropertyToID("_PoshtMoonDir");
        static readonly int NightId = Shader.PropertyToID("_PoshtNight");
        static readonly int HorizonId = Shader.PropertyToID("_PoshtHorizon");
        static readonly int GainId = Shader.PropertyToID("_Gain");
        static readonly int TintId = Shader.PropertyToID("_Tint");
        static readonly int LitId = Shader.PropertyToID("_Lit");
        static readonly int IndoorId = Shader.PropertyToID("_PoshtIndoor");
        static readonly Vector3 BaseLocal = new Vector3(0f, -1f, -0.55f).normalized;   // направление веера в местных осях окна (радиус = +Z)
        static readonly Color GoldTint = new(1f, 0.8f, 0.46f), MoonTint = new(0.62f, 0.74f, 1f), SunTint = new(0.93f, 0.97f, 1f), RainTint = new(0.66f, 0.82f, 1f), LampTint = new(1f, 0.76f, 0.48f);

        MaterialPropertyBlock _mpb;
        float _next;

        void OnEnable() => _next = 0f;

        /// <summary>Ливень через окно в вершине купола — отдельный эффект со своими каплями, светом и мокрой платформой.</summary>
        void UpdateOculusRain(float rain)
        {
            if (!rainMat || (!_oculusRain && rain <= 0.02f)) return;
            if (!_oculusRain) _oculusRain = OculusRain.Create(transform, rainMat);
            _oculusRain.Rain = rain;
            if (!Application.isPlaying) _oculusRain.Refresh();
        }

        void Start()
        {
            if (!Application.isPlaying) return;
            _sun = HallSun.Create(this);
            _lamps = HallLamps.Create(transform);
            _dome = FindAnyObjectByType<DomeDaylight>();
            HallFloor.Tune();
            // старые лучи-конусы висели неподвижно, куда бы ни светило солнце, — их заменили лучи по солнцу
            var still = GameObject.Find("DomeLight/Beams");
            if (still) still.SetActive(false);
            foreach (var name in new[] { "Hall_Haze", "Hall_Mist" })
            {
                var go = GameObject.Find(name);
                var r = go ? go.GetComponent<ParticleSystemRenderer>() : null;
                if (!r || !r.sharedMaterial) continue;
                if (!_haze) { _haze = new Material(r.sharedMaterial) { name = "M_HallHazeGame" }; _haze0 = _haze.GetFloat(GainId); }
                r.sharedMaterial = _haze;
            }
            foreach (var v in FindObjectsByType<Volume>(FindObjectsSortMode.None))
                if (v.sharedProfile && v.sharedProfile.Has<ProbeVolumesOptions>() && v.profile.TryGet(out _probes)) break;   // profile — копия, ассет не портим
        }

        void Update()
        {
            Refresh();
            if (_sun) _sun.Tick(_toSun, _sunColor, _sunK);
            if (_lamps) _lamps.Tick(_lampK);
        }

        void Refresh()
        {
            if (Time.unscaledTime < _next) return;
            _next = shimmer > 0f ? 0f : Time.unscaledTime + 0.08f;       // переливы — каждый кадр, иначе видны ступеньки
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
            float brightDay = Mathf.Clamp01(lumSun / 1.4f) * (1f - 0.97f * rain);        // дождь и тучи: лучи и солнечные пятна гаснут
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
                float face = Mathf.Clamp01(Vector3.Dot((w.radial * 0.55f + Vector3.up).normalized, toSrc) * 1.25f);   // как свет падает на это окно
                float vis = 1.4f * fans * brightDay * sunUp * face + 0.34f * moonK * (0.12f + 0.88f * face);
                var beam = tint;
                if (shimmer > 0f)
                {
                    float n = Mathf.PerlinNoise(Time.unscaledTime * 0.16f, k * 7.31f), g = Mathf.PerlinNoise(k * 3.7f, Time.unscaledTime * 0.11f);
                    vis *= Mathf.Lerp(1f, Mathf.Lerp(0.25f, 1.9f, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.2f, 0.8f, n))), shimmer);
                    beam = Color.Lerp(tint, GoldTint, shimmer * sunUp * Mathf.Clamp01(g * 1.4f - 0.2f));
                }
                float gain = Mathf.Min(vis / lf, 8f);
                var yaw = Quaternion.Euler(0, w.yawDeg, 0);
                if (w.fan)
                {
                    w.fan.SetPositionAndRotation(w.origin, Quaternion.FromToRotation(yaw * BaseLocal, d) * yaw);
                    Set(w.fanR, lit, gain, beam);
                }
                if (w.glow) Set(w.glowR, lit, Mathf.Min(gain * (0.5f + 0.7f * face), 8f), beam);
                if (w.patch)
                {
                    float t = (w.origin.y - 0.07f) / -d.y;
                    var hit = w.origin + d * t;
                    float r = new Vector2(hit.x, hit.z).magnitude;
                    float inside = Mathf.Clamp01((33f - r) / 4f) * Mathf.Clamp01((r - 3f) / 3f);          // за стеной зала и у колонны пятна нет
                    hit.y = r < 8.3f ? 0.55f : 0.07f;                                                      // платформа в центре выше пола
                    w.patch.SetPositionAndRotation(hit, Quaternion.LookRotation(dH));
                    w.patch.localScale = new Vector3(1f, 1f, Mathf.Clamp(1f / Mathf.Sin(e), 1f, 2.2f));
                    Set(w.patchR, lit, Mathf.Min((1.4f * patches * brightDay * sunUp * face + 0.24f * moonK * face) / lf, 8f) * inside, tint);
                }
            }

            // круглое окно в вершине: днём яркое, зависит от высоты солнца; ночью — слабое лунно-синее
            float zen = Mathf.Clamp01(sd.y);
            float visOc = 1.2f * column * brightDay * sunUp * (0.4f + 0.6f * zen) + 0.16f * moonK;
            // в ливень солнца нет, но из окна льётся холодный свет — на нём виден столб капель
            visOc = Mathf.Max(visOc, 0.85f * rain * sunUp);
            if (oculus) Set(oculus, lit, Mathf.Min(visOc / lf, 8f), Color.Lerp(tint, RainTint, rain * sunUp));

            // искусственный свет: нарастает с сумерек (comp — поправка на дневной множитель шейдера: _Lit 0 → цвет неба)
            float lamp = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.05f, 0.7f, night));
            float nightLamp = lamp;
            var eye = Camera.main;
            float near = eye ? Mathf.SmoothStep(1f, 0f, Mathf.InverseLerp(55f, 75f, new Vector2(eye.transform.position.x, eye.transform.position.z).magnitude)) : 1f;
            lamp = Mathf.Max(lamp, Mathf.Lerp(dayLamps, 0.85f, rain) * sunUp * near);      // днём вполсилы, в ливень — все фонари; издалека их не видно
            float lf0 = LightFactor(hz, sc, 0f);
            if (lampGlow) Set(lampGlow, 0f, Mathf.Min(halo * (0.35f + 0.65f * lamp) / lf0, 10f), LampTint);
            if (pools) Set(pools, 0f, Mathf.Min(0.42f * Mathf.Max(nightLamp, 0.6f * rain * sunUp) / lf0, 10f), LampTint);
            // ночью ряды закрыты брезентом — лампы над столами вполовину
            _lampK = Mathf.Max(Mathf.Lerp(dayCounterLamps, 1f, rain) * sunUp, 0.45f * nightLamp);

            // настоящее солнце: сила — от яркости неба, цвет — тот же, что у солнца на улице
            _toSun = new Vector3(sd.x, sd.y, sd.z).normalized;
            float peak = Mathf.Max(sc.x, sc.y, sc.z, 1e-3f);
            _sunColor = new Color(sc.x / peak, sc.y / peak, sc.z / peak);
            _sunK = brightDay * sunUp;
            if (_haze)
            {
                _haze.SetFloat(GainId, _haze0 * Mathf.Lerp(haze, 1f, night));
                _haze.SetColor(TintId, Color.Lerp(new Color(0.9f, 0.96f, 1.06f), Color.white, night));
            }
            // рассеянный свет из круглого окна: днём слабее солнца и холоднее, в ливень — ещё слабее
            if (_dome) _dome.Dim = skylight * Mathf.Lerp(1f, 0.55f, rain);
            if (_probes)
            {
                // на улице и ночью — как запечено; под куполом днём фон тише
                float hall = Mathf.Clamp01(Shader.GetGlobalFloat(IndoorId)) * (1f - night);
                _probes.intensityMultiplier.Override(Mathf.Lerp(1f, probes * Mathf.Lerp(1f, storm, rain), hall));
                _probes.skyOcclusionIntensityMultiplier.Override(Mathf.Lerp(1f, probesSky, hall));
            }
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
