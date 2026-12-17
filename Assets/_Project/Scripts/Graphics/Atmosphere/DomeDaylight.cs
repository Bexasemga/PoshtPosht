using UnityEngine;

namespace Posht.Graphics
{
    /// <summary>
    /// Свет под куполом по времени суток: прожектор из фонаря — днём (гаснет к ночи), тёплые лампы яруса — только с сумерек, ярче к ночи.
    /// Ночь берём из глобала _PoshtNight (ставит <see cref="DayCycle"/>), без ссылок на другие компоненты.
    /// Ставит генератор (ChorsuAtmosphereDresser.DressDomeLight).
    /// </summary>
    public sealed class DomeDaylight : MonoBehaviour
    {
        public Light sun;
        public float sunDay = 500f;
        public Light[] lamps;
        public float lampDay = 30f, lampNight = 70f;

        static readonly int NightId = Shader.PropertyToID("_PoshtNight");
        float _last = -1f;

        void Update()
        {
            float night = Mathf.Clamp01(Shader.GetGlobalFloat(NightId));
            if (Mathf.Abs(night - _last) < 0.01f) return;
            _last = night;
            if (sun)
            {
                sun.intensity = sunDay * (1f - night);
                sun.enabled = night < 0.98f;
            }
            if (lamps == null) return;
            // кольцо ламп днём выключено (света из фонаря хватает), зажигается в сумерках: 0.1 → 0.35
            float k = Mathf.InverseLerp(0.1f, 0.35f, night);
            foreach (var l in lamps)
            {
                if (!l) continue;
                l.enabled = k > 0f;
                l.intensity = Mathf.Lerp(lampDay, lampNight, night) * k;
            }
        }
    }
}
