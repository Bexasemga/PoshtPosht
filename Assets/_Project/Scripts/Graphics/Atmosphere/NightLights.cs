using UnityEngine;

namespace Posht.Graphics
{
    /// <summary>
    /// Ночь: фонари и уличные светильники загораются в сумерках.
    /// Источники света ставит генератор (выключенными); здесь включаются только ближайшие к камере —
    /// бюджет по профилю графики. Свечение плафонов (материал BulbGlow) днём приглушено.
    /// Окна домов светятся сами — шейдер Posht/NightWindow читает глобальный _PoshtNight от DayCycle.
    /// </summary>
    public sealed class NightLights : MonoBehaviour
    {
        public Light[] lights;
        [Tooltip("Материал плафонов: днём свечение слабое, ночью полное")]
        public Material glowMat;
        [Tooltip("Материалы окон: ночью светятся своим цветом, днём эмиссия ноль")]
        public Material[] nightMats;
        public Color[] nightColors;
        [Tooltip("Дальше этого расстояния от камеры свет не включается, м")]
        public float radius = 80f;

        static readonly int EmissionId = Shader.PropertyToID("_EmissionColor");
        static readonly int[] Budget = { 4, 8, 16, 28 };   // Low, Medium, High, Ultra

        DayCycle _day;
        Camera _cam;
        float[] _base, _d;
        int[] _i;
        Color _glow;
        bool _hasGlow;
        float _next;
        int _budget = 16;

        public int Lit { get; private set; }

        public void Init(Camera cam, DayCycle day)
        {
            _cam = cam;
            _day = day;
            lights ??= new Light[0];
            _base = new float[lights.Length];
            _d = new float[lights.Length];
            _i = new int[lights.Length];
            for (int k = 0; k < lights.Length; k++)
                if (lights[k]) { _base[k] = lights[k].intensity; lights[k].enabled = false; }
            if (glowMat && glowMat.HasProperty(EmissionId)) { _glow = glowMat.GetColor(EmissionId); _hasGlow = true; }
            GraphicsProfileService.Changed -= OnProfile;
            GraphicsProfileService.Changed += OnProfile;
            OnProfile(GraphicsProfileService.Current);
        }

        void OnProfile(GraphicsProfile p)
        {
            int t = p ? (int)p.tier : 2;
            _budget = Budget[Mathf.Clamp(t, 0, Budget.Length - 1)];
            _next = 0f;
        }

        void OnDestroy()
        {
            GraphicsProfileService.Changed -= OnProfile;
            // материал общий (ассет): возвращаем дневное значение, чтобы в редакторе ничего не «запеклось»
            if (_hasGlow && glowMat) glowMat.SetColor(EmissionId, _glow);
            SetWindows(0f);
        }

        float _windows = -1f;

        void SetWindows(float k)
        {
            if (nightMats == null || Mathf.Abs(k - _windows) < 0.002f) return;
            _windows = k;
            for (int i = 0; i < nightMats.Length; i++)
                if (nightMats[i] && nightColors != null && i < nightColors.Length)
                    nightMats[i].SetColor(EmissionId, nightColors[i] * k);
        }

        void LateUpdate()
        {
            if (!_day || _base == null) return;
            float n = _day.Night;
            // включаются по одному в сумерках, а не все разом: у каждого свой порог
            if (_hasGlow) glowMat.SetColor(EmissionId, _glow * Mathf.Lerp(0.12f, 1f, Mathf.SmoothStep(0f, 1f, n)));
            SetWindows(Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.1f, 0.8f, n)));
            if (Time.unscaledTime < _next) { Fade(n); return; }
            _next = Time.unscaledTime + 0.4f;

            var cam = _cam ? _cam : Camera.main;
            if (!cam || n <= 0.02f)
            {
                for (int k = 0; k < lights.Length; k++) if (lights[k]) lights[k].enabled = false;
                Lit = 0;
                return;
            }
            // ближайшие к камере (и не за спиной далеко) — в пределах бюджета
            var c = cam.transform.position;
            var f = cam.transform.forward;
            int m = 0;
            for (int k = 0; k < lights.Length; k++)
            {
                if (!lights[k]) continue;
                var to = lights[k].transform.position - c;
                float d = to.magnitude;
                if (d > radius) { lights[k].enabled = false; continue; }
                // источники за спиной важнее отбрасывать, чем впереди: штраф к расстоянию
                if (Vector3.Dot(to, f) < 0f) d = d * 1.8f + 6f;
                _d[m] = d; _i[m] = k; m++;
            }
            System.Array.Sort(_d, _i, 0, m);
            Lit = 0;
            for (int j = 0; j < m; j++)
            {
                var l = lights[_i[j]];
                bool on = j < _budget;
                l.enabled = on;
                if (on) Lit++;
            }
            Fade(n);
        }

        void Fade(float n)
        {
            for (int k = 0; k < lights.Length; k++)
            {
                var l = lights[k];
                if (!l || !l.enabled) continue;
                // свой порог включения: фонари загораются вразнобой (по хешу номера)
                float th = 0.15f + 0.35f * Mathf.Repeat(k * 0.61803f, 1f);
                l.intensity = _base[k] * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(th, th + 0.25f, n));
            }
        }
    }
}
