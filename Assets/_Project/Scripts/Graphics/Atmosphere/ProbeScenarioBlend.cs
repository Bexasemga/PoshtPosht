using UnityEngine;
using UnityEngine.Rendering;

namespace Posht.Graphics
{
    /// <summary>
    /// Запечённый свет зала по времени суток (APV-сценарии, см. Editor/ChorsuProbeVolumes).
    /// «Default» — только окклюзия неба (цвет неба приходит в рантайме из ambient), «Day» — тёплый отскок солнца от пола и стен,
    /// «Night» — отскок от фонарей и ламп. Днём смешиваем Default→Day по силе солнца (утро и закат — слабый отскок, пасмурно — ещё слабее),
    /// ночью Default→Night по глубине ночи. Читает только глобалы атмосферы (_PoshtSunColor, _PoshtNight) — ссылок на DayCycle нет.
    /// </summary>
    public sealed class ProbeScenarioBlend : MonoBehaviour
    {
        public string baseScenario = "Default", dayScenario = "Day", nightScenario = "Night";
        [Tooltip("Яркость солнца (макс. компонента _PoshtSunColor), при которой отскок Day полный — такая же при запекании")]
        public float dayRef = 1.9f;
        [Range(0f, 2f), Tooltip("Общая сила запечённого отскока")]
        public float strength = 1.7f;

        static readonly int SunColId = Shader.PropertyToID("_PoshtSunColor");
        static readonly int NightId = Shader.PropertyToID("_PoshtNight");
        string _other;
        float _alpha = -1f;

        // Unity 6.6: если смешивать сценарии с первого кадра, окклюзия неба в текстуры проб не попадает (UpdateSharedData копирует
        // только validity) — рассеянного света неба нет ни в зале, ни в рядах. Сначала даём ячейкам загрузиться без смеси.
        const int WarmFrames = 24;
        int _warm;

        void OnEnable() { _warm = 0; _other = null; _alpha = -1f; }

        void LateUpdate() => Apply(Shader.GetGlobalVector(SunColId), Shader.GetGlobalFloat(NightId));

        /// <summary>Выставить смесь сценариев (вызывается и из кадров-съёмок в редакторе).</summary>
        public void Apply(Vector4 sunCol, float night)
        {
            var prv = ProbeReferenceVolume.instance;
            if (prv.currentBakingSet == null) return;
            prv.numberOfCellsBlendedPerFrame = 4000;   // зал целиком — несколько кадров, а не секунды
            if (prv.lightingScenario != baseScenario) { prv.lightingScenario = baseScenario; _alpha = -1f; }
            if (Application.isPlaying && _warm < WarmFrames)
            {
                if (_warm++ == 0) prv.BlendLightingScenario(null, 0f);
                return;
            }
            float dayK = Mathf.Clamp01(Mathf.Max(sunCol.x, sunCol.y, sunCol.z) / Mathf.Max(0.01f, dayRef)) * (1f - Mathf.Clamp01(night));
            float nightK = Mathf.Clamp01(night);
            bool day = dayK >= nightK;
            string other = day ? dayScenario : nightScenario;
            float a = Mathf.Clamp01((day ? dayK : nightK) * strength);
            if (other == _other && Mathf.Abs(a - _alpha) < 0.004f) return;
            _other = other; _alpha = a;
            prv.BlendLightingScenario(other, a);
        }
    }
}
