using System;
using System.Collections.Generic;
using Posht.Core;
using UnityEngine;

namespace Posht.Graphics
{
    public enum Season { Spring, Summer, Autumn, Winter }

    /// <summary>
    /// Время года Чорсу: один базар, четыре вида. Ведёт глобалы шейдеров (_PoshtSeason — листва, трава, лужи; _PoshtCover — снег, листья,
    /// лепестки в <see cref="SeasonCoverFeature"/>), включает сезонные предметы («[Seasons]/Autumn»…) и цветники по сроку цветения,
    /// зимой меняет ливень на снегопад. Солнце, небо и цвет кадра берут вес сезона из <see cref="Weights"/>.
    /// По календарю год идёт сам (<see cref="YearCycle"/>): природа меняется плавно, предметы сезона — ночью; выбор игрока — GamePrefs «posht.season» (−1 — календарь, 0…3).
    /// Без компонента (редактор, тесты логики) веса нулевые: всё выглядит как исходная весна.
    /// </summary>
    public sealed class Seasons : MonoBehaviour
    {
        public const string Key = "posht.season", DayKey = "posht.seasonday", LengthKey = "posht.seasonlength";
        static readonly int SeasonId = Shader.PropertyToID("_PoshtSeason"), CoverId = Shader.PropertyToID("_PoshtCover"), RoofParams = Shader.PropertyToID("_PoshtRoofParams"),
            PlanId = Shader.PropertyToID("_PoshtPlanTex"), PhaseId = Shader.PropertyToID("_PoshtPhase"), ThawId = Shader.PropertyToID("_PoshtThaw");

        // когда цветёт: весна, лето, осень, зима
        static readonly (string name, bool sp, bool su, bool au, bool wi)[] Blooms =
        {
            ("Flora_Tulips", true, false, false, false), ("Flora_Iris", true, false, false, false), ("Flora_Poppies", true, true, false, false),
            ("Flora_Hollyhock", true, true, false, false), ("Flora_Lavender", true, true, false, false), ("Flora_RoseBush", true, true, true, false),
            ("Flora_Chrysanthemum", true, false, true, false),
        };

        public static Season Now { get; private set; }
        /// <summary>x — весна, y — лето, z — осень, w — зима; нули — сезонов нет.</summary>
        public static Vector4 Weights { get; private set; }
        public static event Action<Season> Changed;
        /// <summary>−1 — по календарю, 0…3 — всегда этот сезон.</summary>
        public static int Choice { get; private set; } = -1;
        /// <summary>Природа прямо сейчас: цветение, листопад, снег, талая вода.</summary>
        public static YearState State { get; private set; }
        /// <summary>Сколько дней прошло с начала игры и сколько дней длится сезон.</summary>
        public static int Day { get; private set; }
        public static int Length { get; private set; } = YearCycle.DefaultDays;
        public static bool ByCalendar => Choice < 0;
        /// <summary>Наступил новый игровой день (номер дня).</summary>
        public static event Action<int> DayChanged;
        public static DayWeather Today => ByCalendar || !_fixed ? YearCycle.WeatherOf(SkyDay, Length) : DayWeather.Clear;
        static bool _fixed;
        /// <summary>По какому дню года смотрим погоду: сезон выбран в меню — дни идут, но всегда внутри этого сезона.</summary>
        static int SkyDay => ByCalendar ? Day : YearCycle.DayWithin((Season)(Choice & 3), Day, Length);

        Weather _weather;
        RoofMap _roofs;
        readonly List<(GameObject go, int kind)> _flowers = new();
        readonly List<Renderer> _stains = new();                 // мокрые пятна на плитке: под снегом их не видно
        readonly GameObject[] _props = new GameObject[4];
        bool _mapSent;

        /// <param name="fixedTo">автопрогон и съёмка: сезон задан запуском, память игрока не трогаем</param>
        public static Seasons Install(Transform parent, Weather weather, RoofMap roofs, Texture plan, Season? fixedTo)
        {
            var s = new GameObject("Seasons").AddComponent<Seasons>();
            s.transform.SetParent(parent, false);
            s._weather = weather; s._roofs = roofs; _fixed = fixedTo.HasValue;
            if (plan) Shader.SetGlobalTexture(PlanId, plan);
            foreach (var g in FindObjectsByType<LODGroup>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                for (int k = 0; k < Blooms.Length; k++)
                    if (g.name.Contains(Blooms[k].name)) s._flowers.Add((g.gameObject, k));
            var root = GameObject.Find("[Seasons]");
            if (root) for (int k = 0; k < 4; k++) s._props[k] = root.transform.Find(((Season)k).ToString())?.gameObject;
            Choice = fixedTo.HasValue ? (int)fixedTo.Value : GamePrefs.GetInt(Key, -1);
            Day = fixedTo.HasValue ? 0 : Mathf.Max(0, GamePrefs.GetInt(DayKey, 1));   // новая игра начинается в апреле: урюк уже цветёт
            Length = Mathf.Clamp(GamePrefs.GetInt(LengthKey, YearCycle.DefaultDays), YearCycle.MinDays, YearCycle.MaxDays);
            s.Set(Target); s.Plan();
            return s;
        }

        static Season Target => Choice >= 0 ? (Season)(Choice & 3) : YearCycle.SeasonOf(Day, Length);

        /// <summary>Выбор игрока в настройках: −1 — по календарю.</summary>
        public void Choose(int choice)
        {
            Choice = Mathf.Clamp(choice, -1, 3);
            GamePrefs.SetInt(Key, Choice);
            Set(Target); Plan();
        }

        /// <summary>Длина сезона в днях. День сезона пересчитывается, чтобы время года не прыгнуло.</summary>
        public void SetLength(int days)
        {
            days = Mathf.Clamp(days, YearCycle.MinDays, YearCycle.MaxDays);
            if (days == Length) return;
            int whole = Day / Length, into = Day % Length;
            Day = whole * days + Mathf.Min(days - 1, into * days / Length);
            Length = days;
            GamePrefs.SetInt(LengthKey, Length); GamePrefs.SetInt(DayKey, Day);
            Set(Target); Plan();
        }

        /// <summary>Перевести календарь на день (проверка, съёмка): память игрока не трогает.</summary>
        public void GoToDay(int day) { Choice = -1; Day = Mathf.Max(0, day); Set(Target); Plan(); DayChanged?.Invoke(Day); }

        /// <summary>Съёмка: показать природу в точке года 0..4 — держится до следующего выбора сезона.</summary>
        public void ShowAt(float u)
        {
            Choice = (int)Mathf.Repeat(u, 4f);
            Set((Season)Choice);
            Apply(YearCycle.At(u));
            Stains();
        }

        /// <summary>Осадки сегодняшнего дня. Съёмка и автопрогон — всегда короткий ливень после обеда.</summary>
        void Plan()
        {
            if (!ByCalendar && _fixed) { _weather.SetDay(DayWeather.Shower, _weather.DefaultShower); return; }
            _weather.SetDay(Today, YearCycle.RainWindow(SkyDay, Length));
        }

        /// <summary>Вернуть погоду дня после съёмки.</summary>
        public void Replan() => Plan();

        /// <summary>Наступил новый игровой день: по календарю приходит следующее время года.</summary>
        public void NextDay(bool remember)
        {
            Day++;
            if (remember) GamePrefs.SetInt(DayKey, Day);
            if (Target != Now) Set(Target);
            Plan();
            DayChanged?.Invoke(Day);
        }

        public void Set(Season s)
        {
            Now = s;
            Apply(ByCalendar ? YearCycle.At(YearCycle.Position(Day, _minutes, Length)) : YearCycle.Peak(s));
            foreach (var (go, k) in _flowers)
                if (go) go.SetActive(s switch { Season.Spring => Blooms[k].sp, Season.Summer => Blooms[k].su, Season.Autumn => Blooms[k].au, _ => Blooms[k].wi });
            Stains();
            for (int k = 0; k < 4; k++) if (_props[k]) _props[k].SetActive(k == (int)s);
            Changed?.Invoke(s);
            Debug.Log($"[Seasons] {s}: цветников {_flowers.Count}, предметы {(_props[(int)s] ? _props[(int)s].transform.childCount : 0)}");
        }

        void Stains()
        {
            if (_stains.Count == 0 && GameObject.Find("Grime") is { } grime)      // пятна создаёт HallFloor при запуске, возможно позже нас
                foreach (var r in grime.GetComponentsInChildren<Renderer>(true)) if (r.name.StartsWith("Stains_")) _stains.Add(r);
            foreach (var r in _stains) if (r) r.enabled = State.Snow < 0.5f;
        }

        float _minutes = 455f; bool _leafless, _snowy;

        /// <summary>Часы идут — природа меняется: каждый кадр от Atmosphere.</summary>
        public void Tick(float minutes)
        {
            _minutes = minutes;
            if (ByCalendar) Apply(YearCycle.At(YearCycle.Position(Day, minutes, Length)));
        }

        void Apply(in YearState y)
        {
            State = y; Weights = y.Weights;
            Shader.SetGlobalVector(SeasonId, y.Weights);
            Shader.SetGlobalVector(PhaseId, new Vector4(y.Blossom, y.Turn, y.Bare, 1f));
            Shader.SetGlobalVector(CoverId, new Vector4(y.Snow, y.Litter, y.Petals, 0f));
            Shader.SetGlobalVector(ThawId, new Vector4(y.Melt, 0f, 0f, 0f));
            SeasonCoverFeature.RuntimeEnabled = y.Snow > 0.01f || y.Litter > 0.01f || y.Petals > 0.01f;
            _weather.Cold = y.Snow > 0.05f || y.Weights.w > 0.5f;
            _weather.MistPeak = Vector4.Dot(y.Weights, new Vector4(0.55f, 0.12f, 1f, 0.75f));
            _weather.DustPeak = Vector4.Dot(y.Weights, new Vector4(0.35f, 1f, 0.6f, 0f));
            if (_mapSent && _leafless != y.Bare > 0.3f) { _leafless = !_leafless; _roofs.Leafless = _leafless; }
            if (_snowy != y.Snow >= 0.5f) { _snowy = !_snowy; Stains(); }
        }

        void Update()
        {
            if (_mapSent) return;
            bool ready = _roofs != null && _roofs.Ready;
            Shader.SetGlobalVector(RoofParams, new Vector4(RoofMap.Half, RoofMap.N, ready ? 1f : 0f, 320f));
            if (!ready) return;
            _mapSent = true;
            Stains();
            _roofs.Leafless = _leafless = State.Bare > 0.3f;
        }

        void OnDestroy()
        {
            Weights = Vector4.zero; State = default;
            Shader.SetGlobalVector(PhaseId, Vector4.zero); Shader.SetGlobalVector(ThawId, Vector4.zero);
            Shader.SetGlobalVector(SeasonId, Vector4.zero);
            Shader.SetGlobalVector(CoverId, Vector4.zero);
            SeasonCoverFeature.RuntimeEnabled = false;
            _roofs?.Release();
            Changed = null; DayChanged = null;
        }
    }
}
