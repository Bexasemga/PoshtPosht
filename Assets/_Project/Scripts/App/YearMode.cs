using System.Collections.Generic;
using Posht.Audio;
using Posht.Core.Events;
using Posht.Gameplay.Economy;
using Posht.Graphics;
using Posht.UI;
using UnityEngine;
using UnityEngine.UI;

namespace Posht.App
{
    /// <summary>
    /// «Год на Чорсу»: значок с числом и температурой, панель года (прогноз, что в сезоне, три дела, «до утра»), итоги сезона.
    /// Календарь ведёт <see cref="Seasons"/>, товар — <see cref="SeasonMarket"/>, дела — <see cref="SeasonGoals"/>. Если игрок выбрал в меню
    /// одно время года навсегда, дела и смена сезонов стоят, а рынок живёт по выбранному сезону.
    /// </summary>
    public sealed class YearMode : MonoBehaviour
    {
        static readonly string[] Names = { "ВЕСНА", "ЛЕТО", "ОСЕНЬ", "ЗИМА" };
        static readonly string[] Hello =
        {
            "Весна пришла: зацвёл урюк, на базаре первая клубника", "Лето: дыни подешевели, но на жаре всё портится быстрее",
            "Осень: виноград и гранаты, по утрам туман", "Зима: на снегу скользко, зато товар почти не портится",
        };
        static readonly Color[] Tint = { new(0.86f, 0.42f, 0.56f), new(0.93f, 0.62f, 0.16f), new(0.76f, 0.36f, 0.13f), new(0.27f, 0.52f, 0.74f) };

        MobileHud _hud; EventBus _events; ChorsuOrders _o; MyStall _stall; Transform _player; Atmosphere _atm;
        Seasons _s;
        RectTransform _panel, _result; Text _badge, _title, _today, _next, _market, _resultBody, _resultTitle; Image _badgeBack;
        readonly List<(Text text, Text pay, RectTransform bar)> _rows = new();
        Button _sleep;
        float _tick, _seasonMoney; int _delivered;
        CanvasGroup _night; float _nightAt = -1f; bool _slept;

        public SeasonGoals Goals { get; private set; }
        public bool Visible => _panel && _panel.gameObject.activeSelf;
        public bool ResultVisible => _result && _result.gameObject.activeSelf;
        public static YearMode Current { get; private set; }

        public static YearMode Install(MobileHud hud, EventBus events, ChorsuOrders orders, MyStall stall, Transform player, Atmosphere atm)
        {
            if (!hud || !orders || !stall || !atm || !atm.Seasons) return null;
            var y = new GameObject("[YearMode]").AddComponent<YearMode>();
            y._hud = hud; y._events = events; y._o = orders; y._stall = stall; y._player = player; y._atm = atm; y._s = atm.Seasons;
            if (orders.SavePrefix.Contains("smoke")) { PlayerPrefs.DeleteKey(orders.SavePrefix + "year.season"); for (int i = 0; i < 3; i++) PlayerPrefs.DeleteKey(orders.SavePrefix + "year.goal" + i); }
            y.Goals = new SeasonGoals(new PlayerPrefsStore(), orders.SavePrefix);
            y.Goals.Begin(y.SeasonIndex);
            y.Goals.Completed += y.Paid;
            stall.Biz.Sold += (good, n) => { if (Seasons.ByCalendar || orders.SavePrefix.Contains("smoke")) y.Goals.Add(GoalKind.Sell, n, StallBusiness.Goods[good].Id); };
            orders.Finished += y.Delivered;
            Seasons.DayChanged += y.NewDay;
            Seasons.Changed += y.SeasonChanged;
            stall.SetSeason((int)Seasons.Now);
            y.Build();
            Current = y;
            return y;
        }

        void OnDestroy()
        {
            Seasons.DayChanged -= NewDay; Seasons.Changed -= SeasonChanged;
            if (_o) _o.Finished -= Delivered;
            if (Current == this) Current = null;
        }

        int SeasonIndex => Seasons.ByCalendar ? Seasons.Day / Seasons.Length : (int)Seasons.Now;
        bool Counting => Seasons.ByCalendar || _o.SavePrefix.Contains("smoke");

        // ------------------------------------------------------------------ события
        void Delivered(OrderDef o, int stars)
        {
            if (!Counting || stars <= 0 || o.OwnStall) return;
            _delivered++; _seasonMoney += _o.LastPay;
            Goals.Add(GoalKind.Deliver);
            if (stars == 3) Goals.Add(GoalKind.Perfect);
        }

        void Paid(SeasonGoal g, int pay)
        {
            _o.Progress.AddMoney(pay); _o.Progress.AddXp(20);
            GameSound.Sting("st_goal", 0.3f);
            _events.Publish(new HintMessage($"Дело сезона сделано: +{PlayerProgress.FormatSum(pay)}"));
            Refresh();
        }

        void SeasonChanged(Season s)
        {
            _stall.SetSeason((int)s);
            if (!Seasons.ByCalendar) { Goals.Begin(SeasonIndex); Refresh(); }
        }

        void NewDay(int day)
        {
            if (!Seasons.ByCalendar) return;
            int was = Goals.Index, done = Goals.DoneCount, earned = Goals.Earned;
            if (Goals.Begin(SeasonIndex))
            {
                if (!AutoRun.On) ShowResult(was & 3, done, earned);
                _delivered = 0; _seasonMoney = 0f;
            }
            else if (!AutoRun.On) _events.Publish(new HintMessage(Forecast(Seasons.Today)));
            Refresh();
        }

        /// <summary>Праздник сезона рядом — засчитать «приди».</summary>
        public void Visited() { if (Counting) Goals.Add(GoalKind.Visit); }

        // ------------------------------------------------------------------ слова
        public static string Forecast(DayWeather w) => w switch
        {
            DayWeather.Shower => "Днём короткий дождь", DayWeather.Thunder => "После обеда гроза", DayWeather.Drizzle => "Морось почти весь день", DayWeather.Fog => "Утром густой туман",
            DayWeather.Dust => "Днём пыльный ветер", DayWeather.Heat => "Сильная жара", DayWeather.Snowfall => "Снегопад, дороги занесёт", DayWeather.Frost => "Ясно и морозно", _ => "Ясно, без осадков",
        };

        public string DateLine()
        {
            if (!Seasons.ByCalendar) return Names[(int)Seasons.Now];
            var (d, m) = YearCycle.Date(Seasons.Day, Seasons.Length);
            return $"{d} {m}";
        }

        int Temperature => YearCycle.Temperature(Seasons.State, Seasons.Today, _hud.GameMinutes);

        // ------------------------------------------------------------------ экран
        void Build()
        {
            var b = _o.Ui.MakeChip(_o.Ui.Safe, "ГОД", GameIcon.Season, Tint[0], Toggle, 21);
            OrderUi.Place((RectTransform)b.transform, new Vector2(0, 1), new Vector2(36f, -300f), new Vector2(236f, 48f), new Vector2(0, 1));
            _badge = b.GetComponentInChildren<Text>(); _badgeBack = b.transform.Find("Icon").GetComponent<Image>();
            var root = Ui.Canvas("YearCanvas", 41, transform);
            Vector2 C = new(0.5f, 0.5f), TL = new(0, 1), TR = Vector2.one, TC = new(0.5f, 1), BC = new(0.5f, 0);
            _panel = Ui.Fill(root, "Dim", new Color(0, 0, 0, 0.7f), true);
            var back = Ui.Rect(_panel, "Back", C, C, Vector2.zero, new Vector2(1176, 816)).gameObject.AddComponent<Image>(); back.color = new Color(0.08f, 0.09f, 0.125f, 1f); back.raycastTarget = false;
            var card = Ui.Panel(_panel, "Card", C, C, Vector2.zero, new Vector2(1200, 840));
            Ui.Label(card, "ГОД НА ЧОРСУ", 42, TextAnchor.MiddleCenter, UiSkin.Gold, TC, TC, new Vector2(0, -38), new Vector2(700, 56), true);
            _title = Ui.Label(card, "", 30, TextAnchor.MiddleCenter, UiSkin.Cream, TC, TC, new Vector2(0, -98), new Vector2(1080, 44), true);
            _today = Ui.Label(card, "", 26, TextAnchor.MiddleLeft, Color.white, TL, TL, new Vector2(64, -164), new Vector2(520, 44));
            _next = Ui.Label(card, "", 26, TextAnchor.MiddleLeft, Color.white, TL, TL, new Vector2(620, -164), new Vector2(520, 44));
            _market = Ui.Label(card, "", 26, TextAnchor.MiddleLeft, UiSkin.Gold, TL, TL, new Vector2(64, -214), new Vector2(1076, 44));
            Ui.Label(card, "ДЕЛА СЕЗОНА", 26, TextAnchor.MiddleLeft, UiSkin.Gold, TL, TL, new Vector2(64, -280), new Vector2(600, 36), true);
            for (int i = 0; i < 3; i++)
            {
                var row = Ui.Rect(card, "Goal" + i, TL, TL, new Vector2(60, -326 - i * 108), new Vector2(1080, 98)); row.gameObject.AddComponent<Image>().color = new Color(1, 1, 1, 0.06f);
                var t = Ui.Label(row, "", 26, TextAnchor.MiddleLeft, Color.white, TL, TL, new Vector2(22, -10), new Vector2(760, 52));
                var pay = Ui.Label(row, "", 26, TextAnchor.MiddleRight, UiSkin.Gold, TR, TR, new Vector2(-22, -10), new Vector2(280, 52), true);
                var line = Ui.Rect(row, "Line", TL, TL, new Vector2(22, -72), new Vector2(1036, 10)); line.gameObject.AddComponent<Image>().color = new Color(1, 1, 1, 0.14f);
                var bar = Ui.Rect(line, "Bar", TL, TL, Vector2.zero, new Vector2(0, 10)); bar.gameObject.AddComponent<Image>().color = UiSkin.Gold;
                _rows.Add((t, pay, bar));
            }
            Ui.Label(card, $"Все три дела — премия {PlayerProgress.FormatSum(SeasonGoals.Bonus)}", 24, TextAnchor.MiddleLeft, UiSkin.Cream, TL, TL, new Vector2(64, -656), new Vector2(620, 40));
            _sleep = Ui.Button(card, "ДО СЛЕДУЮЩЕГО УТРА", UiSkin.Teal, Sleep, BC, BC, new Vector2(0, 40), new Vector2(560, 78), 27);
            Ui.Button(card, "X", UiSkin.Brick, Toggle, TR, TR, new Vector2(-34, -34), new Vector2(66, 60), 28);
            _panel.gameObject.SetActive(false);

            _result = Ui.Fill(root, "Result", new Color(0, 0, 0, 0.72f), true);
            var rc = Ui.Panel(_result, "Card", C, C, Vector2.zero, new Vector2(980, 560));
            _resultTitle = Ui.Label(rc, "", 44, TextAnchor.MiddleCenter, UiSkin.Gold, TC, TC, new Vector2(0, -50), new Vector2(860, 60), true);
            _resultBody = Ui.Label(rc, "", 30, TextAnchor.UpperCenter, UiSkin.Cream, TC, TC, new Vector2(0, -150), new Vector2(860, 260));
            Ui.Button(rc, "ДАЛЬШЕ", UiSkin.Leaf, () => { _result.gameObject.SetActive(false); }, BC, BC, new Vector2(0, 44), new Vector2(360, 80), 30);
            _result.gameObject.SetActive(false);

            var n = Ui.Fill(root, "Night", new Color(0.02f, 0.025f, 0.06f, 1f), true); _night = n.gameObject.AddComponent<CanvasGroup>();
            _night.alpha = 0f; n.gameObject.SetActive(false);
            Refresh();
        }

        public void Toggle() { _panel.gameObject.SetActive(!Visible); Sound.Ui(Visible ? "ui_open" : "ui_close"); Refresh(); }

        void ShowResult(int season, int done, int earned)
        {
            _resultTitle.text = $"{Names[season]}: ИТОГИ";
            _resultBody.text = $"Заказов довёз: {_delivered}\nЗа заказы: {PlayerProgress.FormatSum(Mathf.RoundToInt(_seasonMoney))}\nДел сезона: {done} из 3\nНаграда за дела: {PlayerProgress.FormatSum(earned)}\n\n{Hello[(int)Seasons.Now]}";
            _result.gameObject.SetActive(true); Sound.Ui("ui_open");
        }

        /// <summary>Проверка и снимки: показать итоги, как в конце сезона.</summary>
        public void PreviewResult() => ShowResult((int)Seasons.Now, Goals.DoneCount, Goals.Earned);
        public void CloseResult() { if (_result.gameObject.activeSelf) Sound.Ui("ui_close"); _result.gameObject.SetActive(false); }

        bool CanSleep => Seasons.ByCalendar && _o.State != ChorsuOrders.Phase.Active;

        /// <summary>Переждать до утра: темнеет, часы переходят на 06:30, наступает новый день. С заказом в пути нельзя.</summary>
        public void Sleep()
        {
            if (!CanSleep) { _events.Publish(new HintMessage("Сначала довези заказ")); return; }
            _panel.gameObject.SetActive(false);
            _night.gameObject.SetActive(true); _nightAt = Time.unscaledTime; _slept = false;
        }

        void Refresh()
        {
            if (!_badge) return;
            int s = (int)Seasons.Now;
            _badge.text = $"{DateLine()} · {(Temperature < 0 ? "−" : "")}{Mathf.Abs(Temperature)}°";
            _badgeBack.color = Color.Lerp(Tint[s], Color.white, 0.35f);
            if (!Visible) return;
            _title.text = Seasons.ByCalendar ? $"{Names[s]} · день {YearCycle.DayInSeason(Seasons.Day, Seasons.Length)} из {Seasons.Length} · год {YearCycle.YearOf(Seasons.Day, Seasons.Length)}" : $"{Names[s]} · время года выбрано в меню";
            _today.text = Seasons.ByCalendar ? $"Сегодня: {Forecast(Seasons.Today)}" : "Календарь стоит";
            _next.text = Seasons.ByCalendar ? $"Завтра: {Forecast(YearCycle.WeatherOf(Seasons.Day + 1, Seasons.Length))}" : "";
            var names = new List<string>();
            foreach (var g in StallBusiness.Goods) if (SeasonMarket.InSeason(g, s)) names.Add(Loc.T(g.Name));
            _market.text = Loc.T("Дешевле всего сейчас:") + " " + string.Join(", ", names);
            for (int i = 0; i < 3; i++)
            {
                var g = Goals.Goals[i]; var r = _rows[i];
                r.text.text = Loc.T(g.Text) + $"  {Goals.Have(i)}/{g.Need}";
                r.pay.text = Goals.Done(i) ? "СДЕЛАНО" : PlayerProgress.FormatSum(g.Pay);
                r.bar.sizeDelta = new Vector2(1036f * Goals.Have(i) / g.Need, 10f);
            }
            _sleep.interactable = CanSleep;
        }

        void Update()
        {
            if (_nightAt >= 0f)
            {
                float t = Time.unscaledTime - _nightAt;
                _night.alpha = t < 0.8f ? t / 0.8f : t < 1.4f ? 1f : 1f - (t - 1.4f) / 0.9f;
                if (!_slept && t >= 0.9f)
                {
                    _slept = true;
                    _hud.SetGameMinutes(MobileHud.DayEnd - 2f);                          // часы проходят полночь сами: день сменит Atmosphere
                    _atm.EndDay();
                    _hud.SetGameMinutes(MobileHud.DayStart + 1f);
                }
                if (t > 2.3f) { _nightAt = -1f; _night.gameObject.SetActive(false); }
            }
            if (Time.unscaledTime < _tick) return;
            _tick = Time.unscaledTime + 0.5f;
            var f = Festival.Current;
            if (f && f.IsPlaying && f.OfSeason && (_player.position - f.transform.position).sqrMagnitude < 22f * 22f) Visited();
            Refresh();
        }
    }
}
