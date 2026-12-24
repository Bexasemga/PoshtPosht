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
        }
    }
}
