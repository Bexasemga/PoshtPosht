using UnityEngine;

namespace Posht.Graphics
{
    /// <summary>
    /// Ночь: фонари и уличные светильники загораются в сумерках.
    /// Источники света ставит генератор (выключенными); здесь включаются только ближайшие к камере —
    /// бюджет по профилю графики. Свечение плафонов (BulbGlow, BulbAmber, LedGlow, LedBlue) днём приглушено.
    /// Дальним лампам светят пятна Posht/LightPool: граница — глобальный _PoshtPoolNear (дальность последнего включённого источника).
    /// Окна домов светятся сами — шейдер Posht/NightWindow читает глобальный _PoshtNight от DayCycle.
    /// </summary>
    public sealed class NightLights : MonoBehaviour
    {
        public Light[] lights;
        [Tooltip("Может ли источник отбрасывать тень (уличные прожекторы)")]
        public bool[] shadowable;
        [Tooltip("Материалы плафонов (тёплые, оранжевые, белые, синие): днём свечение слабое, ночью полное")]
        public Material[] glowMats;
        [Tooltip("Материалы окон: ночью светятся своим цветом, днём эмиссия ноль")]
        public Material[] nightMats;
        public Color[] nightColors;
        [Tooltip("Дальше этого расстояния от камеры свет не включается, м")]
        public float radius = 80f;

        static readonly int EmissionId = Shader.PropertyToID("_EmissionColor");
        static readonly int PoolNearId = Shader.PropertyToID("_PoshtPoolNear");
        // Forward+: число источников на объект не ограничено, стоимость — по тайлам экрана
        static readonly int[] Budget = { 6, 12, 32, 56 };   // Low, Medium, High, Ultra
        static readonly int[] ShadowBudget = { 0, 0, 2, 4 }; // мягкие тени у ближайших уличных прожекторов

        /// <summary>Во сколько раз ярче уличные фонари (прожекторы на столбах).</summary>
        public const float Street = 2.4f;

        DayCycle _day;
        Camera _cam;
        float[] _base, _d;
        int[] _i;
        Color[] _glow;
        float _next;
        int _budget = 16, _shadows = 2;

        public int Lit { get; private set; }
        /// <summary>Свечение плафонов днём (на улице — еле заметное; пока камера в зале, Atmosphere поднимает: там лампы горят весь день).</summary>
        public float DayGlow { get; set; } = 0.12f;

        public void Init(Camera cam, DayCycle day)
        {
            _cam = cam;
            _day = day;
            lights ??= new Light[0];
            _base = new float[lights.Length];
            _d = new float[lights.Length];
            _i = new int[lights.Length];
            for (int k = 0; k < lights.Length; k++)
                if (lights[k])
                {
                    var l = lights[k];
                    _base[k] = l.intensity;
                    // уличные фонари: дорога и площадь под ними почти не светлели — светят сильнее, прилавки прежние
                    if (l.type == LightType.Spot && l.range > 12f && !l.name.StartsWith("Show_")) { _base[k] *= Street; l.range *= 1.15f; }
                    Vary(l, ref _base[k]);
                    l.enabled = false;
                }
            glowMats ??= new Material[0];
            _glow = new Color[glowMats.Length];
            for (int k = 0; k < glowMats.Length; k++)
                if (glowMats[k] && glowMats[k].HasProperty(EmissionId)) _glow[k] = SafeBase(glowMats[k]);
            GraphicsProfileService.Changed -= OnProfile;
            GraphicsProfileService.Changed += OnProfile;
            OnProfile(GraphicsProfileService.Current);
        }

        void OnProfile(GraphicsProfile p)
        {
            int t = p ? (int)p.tier : 2;
            t = Mathf.Clamp(t, 0, Budget.Length - 1);
            _budget = Budget[t];
            _shadows = ShadowBudget[t];
            _next = 0f;
        }

        void OnDestroy()
        {
            GraphicsProfileService.Changed -= OnProfile;
            // материал общий (ассет): возвращаем дневное значение, чтобы в редакторе ничего не «запеклось»
            SetGlow(1f, true);
            Shader.SetGlobalFloat(PoolNearId, 0f);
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
            SetGlow(Mathf.Lerp(DayGlow, 1f, Mathf.SmoothStep(0f, 1f, n)), false);
            SetWindows(Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.1f, 0.8f, n)));
            if (Time.unscaledTime < _next) { Fade(n); return; }
            _next = Time.unscaledTime + 0.4f;

            var cam = _cam ? _cam : Camera.main;
            if (!cam || n <= 0.02f)
            {
                for (int k = 0; k < lights.Length; k++) if (lights[k]) lights[k].enabled = false;
                Lit = 0;
                Shader.SetGlobalFloat(PoolNearId, 0f);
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
            int sh = 0;
            float far = 0f;
            for (int j = 0; j < m; j++)
            {
                int k = _i[j];
                var l = lights[k];
                // до своего порога включения лампа выключена совсем (утром/днём — ни одного лишнего источника)
                bool on = j < _budget && n > Threshold(k);
                l.enabled = on;
                if (!on) continue;
                Lit++;
                far = Mathf.Max(far, (l.transform.position - c).magnitude);
                // тени — ближайшим уличным прожекторам (у прилавков тени дал бы навес, но это дорого)
                bool cast = sh < _shadows && shadowable != null && k < shadowable.Length && shadowable[k] && _d[j] < 35f;
                if (cast) sh++;
                l.shadows = cast ? LightShadows.Soft : LightShadows.None;
            }
            // пятна света дальних ламп проявляются там, где кончаются настоящие источники
            Shader.SetGlobalFloat(PoolNearId, Lit < m ? far : radius);
            Fade(n);
        }

        static readonly Color[] Tints =
        {   // тёплый янтарь, мёд, мягкий белый, лёгкая медь, редкий прохладный
            new Color(1.00f, 0.74f, 0.45f), new Color(1.00f, 0.84f, 0.58f), new Color(1.00f, 0.93f, 0.80f),
            new Color(1.00f, 0.66f, 0.38f), new Color(0.86f, 0.93f, 1.00f),
        };

        /// <summary>
        /// Живое разнообразие ламп (2026-12-22): у каждой — свой оттенок, яркость (тусклые и яркие) и радиус. Детерминированно
        /// по позиции лампы: при каждом запуске та же картина. Не трогает ламп, которых мало (меньше 3 шт. в округе — как есть).
        /// </summary>
        static void Vary(Light l, ref float baseIntensity)
        {
            var p = l.transform.position;
            int h = unchecked((int)(Mathf.Round(p.x * 10f) * 73856093f + Mathf.Round(p.y * 10f) * 19349663f + Mathf.Round(p.z * 10f) * 83492791f));
            var r = new System.Random(h);
            double u = r.NextDouble();
            // яркость: около четверти ламп тусклые, четверть яркие, остальные около нормы
            float gain = u < 0.25 ? Mathf.Lerp(0.45f, 0.75f, (float)r.NextDouble())
                       : u > 0.75 ? Mathf.Lerp(1.25f, 1.6f, (float)r.NextDouble())
                       : Mathf.Lerp(0.85f, 1.15f, (float)r.NextDouble());
            double tu = r.NextDouble();
            var tint = tu < 0.34 ? Tints[0] : tu < 0.6 ? Tints[1] : tu < 0.8 ? Tints[2] : tu < 0.93 ? Tints[3] : Tints[4];
            // оттенок задаёт характер лампы, но исходный цвет не теряем (генератор уже подобрал его по типу светильника)
            l.color = Color.Lerp(l.color, tint, 0.65f);
            l.range *= Mathf.Lerp(0.88f, 1.15f, (float)r.NextDouble());
            baseIntensity *= gain;
        }

        /// <summary>База свечения лампы. В редакторе прошлый прогон мог оставить в ассете затемнённое значение
        /// (днём k≈0), и лампы ночью не светили бы вовсе — тогда берём эталон по имени материала.</summary>
        static Color SafeBase(Material m)
        {
            // янтарные лампы — фиксированная насыщенная база (белое свечение после тонмаппинга выгорало бы в белый)
            string n = m.name;
            if (TryVariantBase(n, out var vb)) return vb;
            if (n.Contains("BulbGlow")) return new Color(2.6f, 0.95f, 0.22f, 2.6f);
            if (n.Contains("BulbAmber")) return new Color(2.6f, 0.8f, 0.15f, 2.6f);
            var c = m.GetColor(EmissionId);
            if (Mathf.Max(c.r, c.g, c.b) >= 0.2f) return c;
            if (n.Contains("LedGlow")) return new Color(2.2f, 2.3f, 2.5f, 2.5f);
            if (n.Contains("LedBlue")) return new Color(0.5f, 1.0f, 2.2f, 2.2f);
            if (n.Contains("LedRose")) return new Color(1.8f, 0.5f, 0.8f, 1.8f);
            return c;
        }

        // Вариантные плафоны (2026-12-22): материалы M_PAL_<Bulb>_L<оттенок><яркость> раздаёт генератор сцены (ChorsuLampVariants).
        // Причина прежних неудач: SafeBase возвращал для любого имени с "BulbGlow"/"BulbAmber" одну и ту же базу, затирая вариант.
        // Итоговый пик канала 0.36–1.5: выше (линейно >1) всё клипуется в одинаковый лимонный, и разница оттенков не видна.
        public const int VariantHues = 5, VariantLevels = 4;
        static readonly Color[] VariantHue =
        {   // янтарь, мёд, мягкий белый, медь, редкий прохладный
            new Color(2.6f, 0.80f, 0.15f), new Color(2.6f, 1.45f, 0.45f), new Color(2.4f, 1.95f, 1.35f),
            new Color(2.6f, 0.52f, 0.10f), new Color(1.75f, 2.1f, 2.6f),
        };
        static readonly float[] VariantLevel = { 0.14f, 0.26f, 0.40f, 0.58f };

        public static string VariantSuffix(int hue, int level) => $"_L{hue}{level}";

        public static bool TryVariantBase(string matName, out Color c)
        {
            c = default;
            int i = matName.LastIndexOf("_L", System.StringComparison.Ordinal);
            if (i < 0 || matName.Length != i + 4) return false;
            int h = matName[i + 2] - '0', l = matName[i + 3] - '0';
            if (h < 0 || h >= VariantHues || l < 0 || l >= VariantLevels) return false;
            c = VariantHue[h] * VariantLevel[l];
            c.a = c.maxColorComponent;
            return true;
        }

        static float Threshold(int k) => 0.15f + 0.35f * Mathf.Repeat(k * 0.61803f, 1f);

        float _glowK = -1f;

        void SetGlow(float k, bool force)
        {
            if (!force && Mathf.Abs(k - _glowK) < 0.002f) return;
            _glowK = k;
            if (glowMats == null || _glow == null) return;
            for (int i = 0; i < glowMats.Length && i < _glow.Length; i++)
                if (glowMats[i]) glowMats[i].SetColor(EmissionId, _glow[i] * k);
        }

        void Fade(float n)
        {
            for (int k = 0; k < lights.Length; k++)
            {
                var l = lights[k];
                if (!l || !l.enabled) continue;
                // свой порог включения: фонари загораются вразнобой (по хешу номера)
                float th = Threshold(k);
                l.intensity = _base[k] * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(th, th + 0.25f, n));
            }
        }
    }
}
