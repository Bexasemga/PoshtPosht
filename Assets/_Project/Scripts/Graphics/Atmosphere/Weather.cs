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
        float _clock; bool _fresh = true;

        void TickAir(float minutes, float dt, bool rain)
        {
            _clock += dt;
            float dry = Mathf.Clamp01(1f - Wet * 2.5f) * (1f - Rain);
            float mist = MistPeak * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(7f * 60f, 9f * 60f, minutes))) * Mathf.InverseLerp(4f * 60f, 5f * 60f, minutes) * (1f - Rain);
            float noon = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(12f * 60f + 20f, 12f * 60f + 50f, minutes)) * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(13f * 60f + 20f, 13f * 60f + 50f, minutes)));
            bool front = rain && !Cold && Overcast > 0.05f && Rain < 0.4f;                       // перед ливнем ветер поднимает пыль
            float dust = Mathf.Max(DustPeak * noon, front ? 0.85f * Mathf.Min(1f, DustPeak * 3f) : 0f) * dry;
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
            float rainTarget = rain && Overcast > 0.6f ? 1f : 0f;
            Snow = Mathf.MoveTowards(Snow, Cold ? rainTarget : 0f, dt / rainInSeconds);
            if (Cold) rainTarget = 0f;
            Rain = Mathf.MoveTowards(Rain, rainTarget, dt / rainInSeconds);
            Wet = Rain > 0.05f
                ? Mathf.MoveTowards(Wet, 1f, dt * Rain / wetInSeconds)
                : Mathf.MoveTowards(Wet, 0f, dt / drySeconds);
            TickAir(gameMinutes, dt, rain);
        }

        /// <summary>Погода целиком: заставка меню запоминает её, крутит свою и возвращает как было.</summary>
        public (float overcast, float rain, float wet, bool? forced) State
        {
            get => (Overcast, Rain, Wet, Forced);
            set { Overcast = value.overcast; Rain = value.rain; Wet = value.wet; Forced = value.forced; }
        }

        /// <summary>Сразу в нужное состояние (снимки, тесты).</summary>
        public void Snap(bool rain)
        {
            Forced = rain;
            Overcast = rain ? 1f : 0f;
            Rain = Wet = rain && !Cold ? 1f : 0f;
            Snow = rain && Cold ? 1f : 0f;
            _fresh = true;
        }
    }
}
