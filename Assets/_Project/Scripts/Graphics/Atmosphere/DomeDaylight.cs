using UnityEngine;

namespace Posht.Graphics
{
    /// <summary>
    /// Свет под куполом по времени суток: прожектор из фонаря — днём (гаснет к ночи), тёплые лампы яруса — ярче вечером.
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
            foreach (var l in lamps)
                if (l) l.intensity = Mathf.Lerp(lampDay, lampNight, night);
        }
    }
}
