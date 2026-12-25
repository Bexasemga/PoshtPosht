using UnityEngine;

namespace Posht.Graphics
{
    /// <summary>
    /// Погода Чорсу (чистая логика, без сцены): ясно → короткий летний ливень → мокро → высохло.
    /// Ливень по расписанию игровых часов (один раз за световой день, после обеда) или по кнопке (F7, автопрогон).
    /// Выход — три числа 0..1, их читают небо, солнце, лужи, земля и частицы дождя:
    /// <see cref="Overcast"/> (облака и тусклое солнце), <see cref="Rain"/> (капли), <see cref="Wet"/> (мокрые поверхности).
    /// Старт всегда ясный и сухой — снимки и тесты освещения не зависят от погоды.
    /// </summary>
    /// <summary>Какое сейчас небо: сколько облаков (0..1), какие (0 — слоистые, 0.5 — кучевые, 1 — грозовые башни) и сколько перистых.</summary>
    public struct SkyLook
    {
        public float Cover, Type, Cirrus;
        public SkyLook(float cover, float type, float cirrus) { Cover = cover; Type = type; Cirrus = cirrus; }
        public static SkyLook Lerp(SkyLook a, SkyLook b, float t) => new(Mathf.Lerp(a.Cover, b.Cover, t), Mathf.Lerp(a.Type, b.Type, t), Mathf.Lerp(a.Cirrus, b.Cirrus, t));
    }

    public sealed class Weather
    {
        [Tooltip("Ливень по расписанию, минуты от полуночи")]
        public float showerStart = 14 * 60 + 40, showerEnd = 15 * 60 + 20;
        public bool scheduleEnabled = true;
        /// <summary>Сек. реального времени на набег туч / начало дождя / высыхание.</summary>
        public float cloudInSeconds = 12f, rainInSeconds = 6f, wetInSeconds = 25f, drySeconds = 150f;

        public float Overcast { get; private set; }
        public float Rain { get; private set; }
        public float Wet { get; private set; }
        /// <summary>Снегопад 0..1: зимой тучи приносят снег, а не ливень.</summary>
        public float Snow { get; private set; }
        /// <summary>Зима (ставит Seasons): осадки — снег, луж нет.</summary>
        public bool Cold { get; set; }
        /// <summary>Утренний туман 0..1: стоит на рассвете, к девяти тает. Насколько густой — решает сезон (<see cref="MistPeak"/>).</summary>
        public float Mist { get; private set; }
        /// <summary>Пыль в воздухе 0..1: сухой ветер после полудня и вал перед ливнем.</summary>
        public float Dust { get; private set; }
        /// <summary>Порыв ветра 0..1 и добавка к обычной силе ветра (−1 — штиль).</summary>
        public float Gust { get; private set; }
        public float WindGain { get; private set; }
        /// <summary>Радуга 0..1: дождь прошёл, капли ещё в воздухе, солнце вышло.</summary>
        public float Rainbow { get; private set; }
        /// <summary>Сила тумана и пыли по сезону (ставит Seasons); нули — погода как раньше.</summary>
        public float MistPeak { get; set; }
        public float DustPeak { get; set; }
        /// <summary>Съёмка: туман, пыль и радуга заданы вручную.</summary>
        public Vector3? Air { get; set; }
        float _clock; bool _fresh = true, _skyFresh = true;

        /// <summary>Небо прямо сейчас. Перед ливнем и грозой облака растут два игровых часа, после — расходятся.</summary>
        public SkyLook Sky { get; private set; } = new(0.42f, 0.5f, 0.3f);
        SkyLook _fair;

        /// <summary>Небо дня без самих осадков.</summary>
        SkyLook Fair(float minutes)
        {
            // к полудню земля прогревается и кучевых больше, утром и вечером они тают
            float warm = Mathf.InverseLerp(6f * 60f, 13f * 60f, minutes) * (1f - Mathf.InverseLerp(17f * 60f, 21f * 60f, minutes));
            var s = Kind switch
            {
                DayWeather.Heat => new SkyLook(0.10f + 0.12f * warm, 0.35f, 0.35f),
                DayWeather.Dust => new SkyLook(0.18f, 0.3f, 0.25f),
                DayWeather.Fog => new SkyLook(0.50f, 0.25f, 0.4f),
                DayWeather.Drizzle => new SkyLook(0.90f, 0.15f, 0.3f),
                DayWeather.Snowfall => new SkyLook(0.88f, 0.15f, 0.3f),
                DayWeather.Frost => new SkyLook(0.08f, 0.2f, 0.7f),
                DayWeather.Thunder => new SkyLook(0.36f + 0.10f * warm, 0.65f, 0.35f),
                DayWeather.Shower => new SkyLook(0.36f + 0.12f * warm, 0.55f, 0.3f),
                _ => new SkyLook(0.30f + 0.14f * warm, 0.45f, 0.45f),
            };
            if (!scheduleEnabled || Kind is not (DayWeather.Thunder or DayWeather.Shower)) return s;
            float near = minutes < showerStart ? Mathf.InverseLerp(showerStart - 120f, showerStart, minutes) : 1f - Mathf.InverseLerp(showerEnd, showerEnd + 80f, minutes);
            return SkyLook.Lerp(s, Kind == DayWeather.Thunder ? new SkyLook(0.70f, 1f, 0.5f) : new SkyLook(0.62f, 0.75f, 0.3f), near * near);
        }

        void TickSky(float minutes, float dt)
        {
            var goal = Fair(minutes);
            _fair = _skyFresh ? goal : SkyLook.Lerp(_fair, goal, 1f - Mathf.Exp(-dt / 20f));
            _skyFresh = false;
            var storm = new SkyLook(1.06f, Kind == DayWeather.Thunder ? 1f : Cold || Kind == DayWeather.Drizzle ? 0.2f : 0.7f, 0f);
            Sky = SkyLook.Lerp(_fair, storm, Overcast);
        }

        /// <summary>Какой сегодня день (ставит Seasons): гроза, туман, пыль, жара.</summary>
        public DayWeather Kind { get; private set; } = DayWeather.Shower;
        public (float from, float to)? DefaultShower => (14 * 60 + 40, 15 * 60 + 20);
        /// <summary>Молния 0..1: вспышка в грозу; гром следом играет App.</summary>
        public float Flash { get; private set; }
        /// <summary>Гроза 0..1: насколько тучи чернее обычного ливня.</summary>
        public float Storm { get; private set; }
        public event System.Action<float> Lightning;      // расстояние, м
        /// <summary>Съёмка: вспышка застыла через столько секунд после удара.</summary>
        public float? HoldBolt { get; set; }
        /// <summary>Съёмка: мокро, как сразу после ливня.</summary>
        public float? HoldWet { get; set; }
        /// <summary>Сила последней молнии: дальняя зарница слабее удара над базаром.</summary>
        public float BoltPower { get; private set; } = 1f;
        float _nextBolt = 4f, _boltAge = 9f;

        /// <summary>План дня: вид погоды и окно осадков; null — сухо.</summary>
        public void SetDay(DayWeather kind, (float from, float to)? rain)
        {
            Kind = kind;
            scheduleEnabled = rain.HasValue;
            if (rain is { } r) { showerStart = r.from; showerEnd = r.to; }
        }
        /// <summary>Сила осадков дня: морось слабее ливня.</summary>
        float Strength => Forced == null && Kind == DayWeather.Drizzle ? 0.35f : 1f;

        void TickBolt(float dt)
        {
            _boltAge += dt;
            // короткий удар, провал и угасание — в такт свету в тучах (CloudSky)
            Flash = CloudSky.Pulse(HoldBolt ?? _boltAge) * BoltPower;
            Storm = Kind == DayWeather.Thunder && !Cold ? Overcast : 0f;
            // до дождя, пока тучи только собираются, вдали уже играют зарницы
            bool rain = Rain >= 0.5f, far = !rain && Sky.Type > 0.85f;
            if (HoldBolt.HasValue || Kind != DayWeather.Thunder || Cold || !(rain || far) || (_nextBolt -= dt) > 0f) return;
            float n = Mathf.PerlinNoise(_clock * 3.7f, 8.1f);
            _nextBolt = 5f + 14f * n; _boltAge = 0f;
            float d = far ? Mathf.Lerp(2200f, 3400f, n) : 450f + 1500f * Mathf.PerlinNoise(_clock * 5.1f, 2.4f);
            BoltPower = far ? 0.45f : Mathf.Lerp(1f, 0.7f, Mathf.InverseLerp(500f, 2000f, d));
            Lightning?.Invoke(d);
        }

        void TickAir(float minutes, float dt, bool rain)
        {
            _clock += dt;
            float dry = Mathf.Clamp01(1f - Wet * 2.5f) * (1f - Rain);
            float peak = MistPeak, dustPeak = DustPeak;
            if (Kind == DayWeather.Fog) peak = 1f; else if (Kind == DayWeather.Heat) peak = 0f;
            float late = Kind == DayWeather.Fog ? 120f : 0f;                                    // в туманный день он держится до одиннадцати
            float mist = peak * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(7f * 60f + late, 9f * 60f + late, minutes))) * Mathf.InverseLerp(4f * 60f, 5f * 60f, minutes) * (1f - Rain);
            float noon = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(12f * 60f + 20f, 12f * 60f + 50f, minutes)) * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(13f * 60f + 20f, 13f * 60f + 50f, minutes)));
            if (Kind == DayWeather.Dust) { dustPeak = Mathf.Max(dustPeak, 0.9f); noon = Mathf.InverseLerp(11f * 60f, 12f * 60f, minutes) * (1f - Mathf.InverseLerp(17f * 60f, 18f * 60f, minutes)); }
            bool front = rain && !Cold && Overcast > 0.05f && Rain < 0.4f;                       // перед ливнем ветер поднимает пыль
            float dust = Mathf.Max(dustPeak * noon, front ? 0.85f * Mathf.Min(1f, DustPeak * 3f) : 0f) * dry;
            float bow = Cold ? 0f : Mathf.Clamp01(Wet * 2.2f - 0.2f) * (1f - Rain) * (1f - 0.8f * Overcast);
            if (Air is { } a) { mist = a.x; dust = a.y; bow = a.z; }
            float k = _fresh || Air.HasValue ? 1000f : dt;
            _fresh = false;
            Mist = Mathf.MoveTowards(Mist, mist, k / 20f); Dust = Mathf.MoveTowards(Dust, dust, k / 5f); Rainbow = Mathf.MoveTowards(Rainbow, bow, k / 10f);
            float n = Mathf.PerlinNoise(_clock * 0.085f, 5.3f), calm = 1f - Mist;
            float gust = Mathf.Clamp01((n - 0.52f) * 3.2f) * (0.45f + 0.55f * Mathf.Max(Dust, Mathf.Max(Snow, Overcast)));
            Gust = Mathf.MoveTowards(Gust, Mathf.Max(gust, front ? 0.9f : 0f) * calm, dt * 0.8f);
            WindGain = Mathf.MoveTowards(WindGain, -0.65f * Mist + 0.9f * Dust + 0.5f * Snow + 0.35f * Rain, dt * 0.5f);
        }

        /// <summary>null — по расписанию, true/false — принудительно (отладка, автопрогон).</summary>
        public bool? Forced { get; set; }

        public bool WantsRain(float gameMinutes) =>
            Forced ?? (scheduleEnabled && gameMinutes >= showerStart && gameMinutes < showerEnd);

        /// <summary>Шаг на dt реальных секунд.</summary>
        public void Tick(float gameMinutes, float dt)
        {
            bool rain = WantsRain(gameMinutes);
            // тучи приходят раньше дождя и уходят позже
            Overcast = Mathf.MoveTowards(Overcast, rain ? 1f : 0f, dt / cloudInSeconds);
            float rainTarget = rain && Overcast > 0.6f ? Strength : 0f;
            Snow = Mathf.MoveTowards(Snow, Cold ? rainTarget : 0f, dt / rainInSeconds);
            if (Cold) rainTarget = 0f;
            Rain = Mathf.MoveTowards(Rain, rainTarget, dt / rainInSeconds);
            Wet = Rain > 0.05f
                ? Mathf.MoveTowards(Wet, 1f, dt * Rain / wetInSeconds)
                : Mathf.MoveTowards(Wet, 0f, dt / drySeconds);
            if (HoldWet is { } hw) Wet = hw;
            TickAir(gameMinutes, dt, rain);
            TickSky(gameMinutes, dt);
            TickBolt(dt);
        }

        /// <summary>Погода целиком: заставка меню запоминает её, крутит свою и возвращает как было.</summary>
        public (float overcast, float rain, float wet, bool? forced) State
        {
            get => (Overcast, Rain, Wet, Forced);
            set { Overcast = value.overcast; Rain = value.rain; Wet = value.wet; Forced = value.forced; _skyFresh = true; }
        }

        /// <summary>Сразу в нужное состояние (снимки, тесты).</summary>
        public void Snap(bool rain)
        {
            Forced = rain;
            Overcast = rain ? 1f : 0f;
            Rain = Wet = rain && !Cold ? 1f : 0f;
            Snow = rain && Cold ? 1f : 0f;
            _fresh = _skyFresh = true;
        }
    }
}
