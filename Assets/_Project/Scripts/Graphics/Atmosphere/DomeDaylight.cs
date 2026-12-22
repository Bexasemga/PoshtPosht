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
        /// <summary>Рассеянный свет неба из фонаря: холоднее солнца и ламп.</summary>
        static readonly Color SkyTint = new(0.84f, 0.92f, 1f);

        /// <summary>Множитель прожектора (HallLighting: днём — вполсилы, чтобы солнечный диск был виден, в ливень — ещё темнее).</summary>
        public float Dim { get; set; } = 1f;

        static readonly int NightId = Shader.PropertyToID("_PoshtNight");
        float _last = -1f, _lastDim = -1f;

        void Update()
        {
            float night = Mathf.Clamp01(Shader.GetGlobalFloat(NightId));
            if (Mathf.Abs(night - _last) < 0.01f && Mathf.Abs(Dim - _lastDim) < 0.005f) return;
            _last = night; _lastDim = Dim;
            if (sun)
            {
                sun.color = SkyTint;
                sun.intensity = sunDay * Dim * (1f - night);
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
