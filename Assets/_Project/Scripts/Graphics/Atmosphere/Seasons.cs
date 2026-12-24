using System;
using System.Collections.Generic;
using UnityEngine;

namespace Posht.Graphics
{
    public enum Season { Spring, Summer, Autumn, Winter }

    /// <summary>
    /// Время года Чорсу: один базар, четыре вида. Ведёт глобалы шейдеров (_PoshtSeason — листва, трава, лужи; _PoshtCover — снег, листья,
    /// лепестки в <see cref="SeasonCoverFeature"/>), включает сезонные предметы («[Seasons]/Autumn»…) и цветники по сроку цветения,
    /// зимой меняет ливень на снегопад. Солнце, небо и цвет кадра берут вес сезона из <see cref="Weights"/>.
    /// По календарю сезон меняется с каждым игровым днём; выбор игрока — PlayerPrefs «posht.season» (−1 — календарь, 0…3).
    /// Без компонента (редактор, тесты логики) веса нулевые: всё выглядит как исходная весна.
    /// </summary>
    public sealed class Seasons : MonoBehaviour
    {
        public const string Key = "posht.season", DayKey = "posht.seasonday";
        static readonly int SeasonId = Shader.PropertyToID("_PoshtSeason"), CoverId = Shader.PropertyToID("_PoshtCover"), RoofParams = Shader.PropertyToID("_PoshtRoofParams"),
            PlanId = Shader.PropertyToID("_PoshtPlanTex");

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
        static int _day;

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
            s._weather = weather; s._roofs = roofs;
            if (plan) Shader.SetGlobalTexture(PlanId, plan);
            foreach (var g in FindObjectsByType<LODGroup>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                for (int k = 0; k < Blooms.Length; k++)
                    if (g.name.Contains(Blooms[k].name)) s._flowers.Add((g.gameObject, k));
            var root = GameObject.Find("[Seasons]");
            if (root) for (int k = 0; k < 4; k++) s._props[k] = root.transform.Find(((Season)k).ToString())?.gameObject;
            Choice = fixedTo.HasValue ? (int)fixedTo.Value : PlayerPrefs.GetInt(Key, -1);
            _day = fixedTo.HasValue ? 0 : PlayerPrefs.GetInt(DayKey, 0);
            s.Set(Target);
            return s;
        }

        static Season Target => Choice >= 0 ? (Season)(Choice & 3) : (Season)(_day & 3);

        /// <summary>Выбор игрока в настройках: −1 — по календарю.</summary>
        public void Choose(int choice)
        {
            Choice = Mathf.Clamp(choice, -1, 3);
            PlayerPrefs.SetInt(Key, Choice);
            Set(Target);
        }

        /// <summary>Наступил новый игровой день: по календарю приходит следующее время года.</summary>
        public void NextDay(bool remember)
        {
            _day++;
            if (remember) PlayerPrefs.SetInt(DayKey, _day);
            if (Target != Now) Set(Target);
        }

        public void Set(Season s)
        {
            Now = s;
            Weights = new Vector4(s == Season.Spring ? 1 : 0, s == Season.Summer ? 1 : 0, s == Season.Autumn ? 1 : 0, s == Season.Winter ? 1 : 0);
            Shader.SetGlobalVector(SeasonId, Weights);
            Shader.SetGlobalVector(CoverId, new Vector4(Weights.w, Weights.z, Weights.x * 0.9f, 0f));
            SeasonCoverFeature.RuntimeEnabled = s != Season.Summer;
            _weather.Cold = s == Season.Winter;
            _weather.MistPeak = s switch { Season.Spring => 0.55f, Season.Summer => 0.12f, Season.Autumn => 1f, _ => 0.75f };
            _weather.DustPeak = s switch { Season.Spring => 0.35f, Season.Summer => 1f, Season.Autumn => 0.6f, _ => 0f };
            foreach (var (go, k) in _flowers)
                if (go) go.SetActive(s switch { Season.Spring => Blooms[k].sp, Season.Summer => Blooms[k].su, Season.Autumn => Blooms[k].au, _ => Blooms[k].wi });
            Stains();
            for (int k = 0; k < 4; k++) if (_props[k]) _props[k].SetActive(k == (int)s);
            if (_mapSent && _roofs != null) _roofs.Leafless = s is Season.Autumn or Season.Winter;
            Changed?.Invoke(s);
            Debug.Log($"[Seasons] {s}: цветников {_flowers.Count}, предметы {(_props[(int)s] ? _props[(int)s].transform.childCount : 0)}");
        }

        void Stains()
        {
            if (_stains.Count == 0 && GameObject.Find("Grime") is { } grime)      // пятна создаёт HallFloor при запуске, возможно позже нас
                foreach (var r in grime.GetComponentsInChildren<Renderer>(true)) if (r.name.StartsWith("Stains_")) _stains.Add(r);
            foreach (var r in _stains) if (r) r.enabled = Now != Season.Winter;
        }

        void Update()
        {
            if (_mapSent) return;
            bool ready = _roofs != null && _roofs.Ready;
            Shader.SetGlobalVector(RoofParams, new Vector4(RoofMap.Half, RoofMap.N, ready ? 1f : 0f, 320f));
            if (!ready) return;
            _mapSent = true;
            Stains();
            _roofs.Leafless = Now is Season.Autumn or Season.Winter;
        }

        void OnDestroy()
        {
            Weights = Vector4.zero;
            Shader.SetGlobalVector(SeasonId, Vector4.zero);
            Shader.SetGlobalVector(CoverId, Vector4.zero);
            SeasonCoverFeature.RuntimeEnabled = false;
            _roofs?.Release();
            Changed = null;
        }
    }
}
