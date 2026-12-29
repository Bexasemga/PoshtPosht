using System;
using System.Collections.Generic;
using Posht.Audio;
using Posht.Gameplay.Economy;
using Posht.Graphics;
using Posht.UI;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Posht.App
{
    /// <summary>Внешний вид меню: тени по краям, вкладки, название, список слева, карточки справа, полоса подсказок внизу.</summary>
    public sealed partial class GameMenu
    {
        const int TabPlay = 0, TabCollection = 1, TabSettings = 2;
        static readonly string[] Tabs = { "ИГРА", "КОЛЛЕКЦИЯ", "НАСТРОЙКИ" };
        const float Edge = 96f, ItemH = 66f, ListTop = -392f, ListW = 470f;

        /// <summary>Пункт списка: подпись, пояснение; Do — действие, Page — страница справа.</summary>
        sealed class Item { public string Title, Note; public Action Do; public Action Page; public Text Label; public float Lit; }

        static readonly Vector2 C = new(0.5f, 0.5f), TL = new(0, 1), TR = Vector2.one, BL = Vector2.zero, BR = new(1, 0), L = new(0, 0.5f), R = new(1, 0.5f);
        static readonly Color Ink = new(0.09f, 0.10f, 0.14f), Soft = new(1, 1, 1, 0.68f), Line = new(0.93f, 0.74f, 0.36f, 0.4f);

        RectTransform _root, _menu, _safe, _list, _page, _tabsRow, _bar, _cursor, _pauseButton;
        CanvasScaler _scaler;
        CanvasGroup _group, _pageGroup;
        Image _veil, _dark, _dim;
        RawImage _pattern;
        Text _note, _tip, _name;
        readonly List<Item> _items = new();
        int _tab, _sel, _tipIndex;
        float _cursorY, _tipAt;

        void Build()
        {
            _root = Ui.Canvas("MenuCanvas", 500, transform);
            _scaler = _root.GetComponent<CanvasScaler>();
            _pauseButton = Ui.Rect(_root, "Btn_Pause", new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -16), new Vector2(68, 68));
            var pause = _pauseButton.gameObject.AddComponent<GameButton>(); pause.Setup(ControlSlots.ColView, GameIcon.Pause, "", GameButton.Kind.Small); pause.Build();
            _pauseButton.gameObject.AddComponent<Button>().onClick.AddListener(() => SetPause(true));

            _dark = Ui.Fill(_root, "SceneFade", Color.clear, false).GetComponent<Image>();
            _menu = Ui.Fill(_root, "Menu", Color.clear, true);
            _group = _menu.gameObject.AddComponent<CanvasGroup>();
            _dim = Ui.Fill(_menu, "Dim", new Color(0.02f, 0.03f, 0.05f, 0.62f), false).GetComponent<Image>();
            Shade("Left", new Vector2(0, 0), new Vector2(0.62f, 1), UiSkin.Fade, false, 0.95f);
            Shade("Right", new Vector2(0.45f, 0), new Vector2(1, 1), UiSkin.Fade, true, 0.8f);
            Shade("Bottom", new Vector2(0, 0), new Vector2(1, 0.24f), UiSkin.FadeUp, false, 0.7f);
            Shade("Top", new Vector2(0, 0.82f), new Vector2(1, 1), UiSkin.FadeUp, true, 0.6f);
            _pattern = new GameObject("Girih", typeof(RectTransform), typeof(RawImage)).GetComponent<RawImage>();
            var prt = _pattern.rectTransform; prt.SetParent(_menu, false); prt.anchorMin = Vector2.zero; prt.anchorMax = new Vector2(0, 1); prt.pivot = L; prt.sizeDelta = new Vector2(52, 0);
            _pattern.texture = UiSkin.Girih; _pattern.color = new Color(UiSkin.Gold.r, UiSkin.Gold.g, UiSkin.Gold.b, 0.3f); _pattern.raycastTarget = false;

            _safe = Ui.Fill(_menu, "Safe", Color.clear, false);
            _safe.gameObject.AddComponent<SafeAreaFitter>();
            _tabsRow = Ui.Rect(_safe, "Tabs", TL, TL, new Vector2(Edge, -44), new Vector2(1000, 58));

            _name = Ui.Label(_safe, "POSHT-POSHT!", 84, TextAnchor.MiddleLeft, UiSkin.Gold, TL, TL, new Vector2(Edge - 4, -138), new Vector2(760, 110), true);
            Ui.Label(_safe, "C H O R S U", 40, TextAnchor.MiddleLeft, UiSkin.Cream, TL, TL, new Vector2(Edge, -244), new Vector2(420, 54), true);
            Ornament(_safe, new Vector2(Edge, -322), ListW);

            _list = Ui.Rect(_safe, "List", TL, TL, new Vector2(Edge, ListTop), new Vector2(ListW, 400));
            _page = Ui.Rect(_safe, "Page", TR, TR, new Vector2(-Edge, -138), new Vector2(1060, 850));
            _pageGroup = _page.gameObject.AddComponent<CanvasGroup>();
            _bar = Ui.Rect(_safe, "Bar", BL, BL, Vector2.zero, new Vector2(0, 62)); _bar.anchorMax = BR;

            _veil = Ui.Fill(_root, "Veil", Color.clear, false).GetComponent<Image>();
            _veil.enabled = false;
            _menu.gameObject.SetActive(false);
        }

        /// <summary>Тень от края: спрайт темнеет к началу; flip — от противоположного края.</summary>
        void Shade(string name, Vector2 min, Vector2 max, Sprite fade, bool flip, float alpha)
        {
            var rt = Ui.Fill(_menu, name, new Color(0.03f, 0.04f, 0.07f, alpha), false);
            rt.anchorMin = min; rt.anchorMax = max;
            if (flip) rt.localScale = fade == UiSkin.Fade ? new Vector3(-1, 1, 1) : new Vector3(1, -1, 1);
            rt.GetComponent<Image>().sprite = fade;
        }

        static void Ornament(Transform parent, Vector2 at, float width)
        {
            Bar(parent, at + new Vector2(34, -11), new Vector2(width - 34, 2), Line);
            var s = Ui.Rect(parent, "Star", TL, TL, at, new Vector2(24, 24)).gameObject.AddComponent<Image>();
            s.sprite = UiSkin.StarMark; s.color = UiSkin.Gold; s.raycastTarget = false;
        }

        static Image Bar(Transform parent, Vector2 pos, Vector2 size, Color c)
        {
            var i = Ui.Rect(parent, "Line", TL, TL, pos, size).gameObject.AddComponent<Image>();
            i.color = c; i.raycastTarget = false;
            return i;
        }

        static Text Say(Transform parent, string text, int size, Color color, Vector2 pos, Vector2 box, TextAnchor align = TextAnchor.MiddleLeft, bool bold = false) =>
            Ui.Label(parent, Loc.T(text), size, align, color, TL, TL, pos, box, bold);

        static RectTransform Framed(Transform parent, string name, Vector2 anchor, Vector2 pos, Vector2 size)
        {
            var rt = Ui.Rect(parent, name, anchor, anchor, pos, size);
            var i = rt.gameObject.AddComponent<Image>(); i.sprite = UiSkin.Frame; i.type = Image.Type.Sliced; i.raycastTarget = false;
            return rt;
        }

        static void Clear(Transform t) { for (int i = t.childCount - 1; i >= 0; i--) { var g = t.GetChild(i).gameObject; g.SetActive(false); Destroy(g); } }

        static MenuHit Hit(RectTransform rt, Action click, Action enter = null)
        {
            var g = rt.GetComponent<Graphic>();
            if (!g) { g = rt.gameObject.AddComponent<Image>(); g.color = Color.clear; }
            g.raycastTarget = true;
            var h = rt.gameObject.AddComponent<MenuHit>(); h.Click = click; h.Enter = enter;
            return h;
        }

        // ------------------------------------------------------------------ показ
        void ShowMenu()
        {
            _menu.gameObject.SetActive(Open);
            if (!Open) return;
            _group.alpha = 1f;
            _dim.enabled = Paused;
            _dark.color = Color.clear;
            _tab = TabPlay; _sel = 0; _row = -1;
            Relabel();
        }

        /// <summary>Собрать подписи заново: другая вкладка, другой язык.</summary>
        void Relabel()
        {
            if (!_menu || !Open) return;
            BuildTabs(); BuildItems(); BuildBar();
            int row = _row;
            ShowPage();
            if (row >= 0) FocusRow(Mathf.Min(row, _rows.Count - 1));
            _cursorY = -_sel * ItemH;
        }

        void SelectTab(int tab)
        {
            if (!Open || _tab == tab) return;
            Sound.Ui("ui_tab");
            _tab = tab; _sel = 0; _row = -1;
            Relabel();
        }

        /// <summary>Открыть вкладку и пункт (снимки для проверки).</summary>
        public void Show(int tab, int item) { if (!Open) return; _tab = tab; _sel = item; _row = -1; _asleep = false; _idle = 0f; Relabel(); }

        void Select(int i)
        {
            i = Mathf.Clamp(i, 0, _items.Count - 1);
            if (i == _sel) return;
            _sel = i; _row = -1; UiSound.Move();
            _note.text = Loc.T(_items[i].Note);
            if (_items[i].Page != null) ShowPage();
        }

        void BuildTabs()
        {
            Clear(_tabsRow);
            bool keys = !TouchUi.Enabled;
            float x = 0f;
            void Cap(string k) { if (keys) { KeyCap(_tabsRow, k, new Vector2(x, -13)); x += 46f; } }
            Cap("Q");
            for (int i = 0; i < Tabs.Length; i++)
            {
                int t = i; bool on = i == _tab;
                var rt = Ui.Rect(_tabsRow, "Tab", TL, TL, new Vector2(x, 0), new Vector2(256, 58));
                var img = rt.gameObject.AddComponent<Image>(); img.type = Image.Type.Sliced;
                img.sprite = on ? UiSkin.Plate : UiSkin.Frame;
                Hit(rt, () => SelectTab(t));
                var l = Ui.Label(rt, Loc.T(Tabs[i]), 26, TextAnchor.MiddleCenter, on ? Ink : UiSkin.Cream, C, C, Vector2.zero, new Vector2(236, 50), true);
                l.resizeTextForBestFit = true; l.resizeTextMinSize = 16; l.resizeTextMaxSize = 26;
                if (on) l.GetComponent<Shadow>().enabled = false;
                x += 270f;
            }
            Cap("E");
        }

        static void KeyCap(Transform parent, string key, Vector2 pos, float w = 32f)
        {
            var rt = Ui.Rect(parent, "Key", TL, TL, pos, new Vector2(w, 32));
            rt.gameObject.AddComponent<Image>().color = UiSkin.Cream;
            Ui.Label(rt, key, 20, TextAnchor.MiddleCenter, Ink, C, C, Vector2.zero, new Vector2(w, 32), true).GetComponent<Shadow>().enabled = false;
        }

        void BuildItems()
        {
            Clear(_list); _items.Clear();
            Fill(_items);
            _sel = Mathf.Clamp(_sel, 0, _items.Count - 1);
            _cursor = Ui.Rect(_list, "Cursor", TL, TL, Vector2.zero, new Vector2(ListW, ItemH - 6));
            var ci = _cursor.gameObject.AddComponent<Image>(); ci.sprite = UiSkin.Plate; ci.type = Image.Type.Sliced; ci.raycastTarget = false;
            var st = Ui.Rect(_cursor, "Star", R, R, new Vector2(-18, 0), new Vector2(30, 30)).gameObject.AddComponent<Image>();
            st.sprite = UiSkin.StarMark; st.color = UiSkin.Teal; st.raycastTarget = false;
            for (int i = 0; i < _items.Count; i++)
            {
                int k = i; var it = _items[i];
                var rt = Ui.Rect(_list, "Item", TL, TL, new Vector2(0, -i * ItemH), new Vector2(ListW, ItemH));
                Hit(rt, () => { if (_busy || _asleep) return; Select(k); Submit(); }, () => { if (!_asleep && _items[k].Page == null && _row < 0) Select(k); });
                it.Label = Ui.Label(rt, Loc.T(it.Title), 30, TextAnchor.MiddleLeft, UiSkin.Cream, TL, TL, new Vector2(24, -3), new Vector2(ListW - 84, ItemH - 6), true);
                it.Label.resizeTextForBestFit = true; it.Label.resizeTextMinSize = 18; it.Label.resizeTextMaxSize = 30;
                it.Lit = i == _sel ? 1f : 0f;
                Bar(rt, new Vector2(0, -ItemH + 3), new Vector2(ListW, 1.5f), Line);
            }
            _note = Ui.Label(_list, Loc.T(_items[_sel].Note), 25, TextAnchor.UpperLeft, Soft, TL, TL, new Vector2(4, -_items.Count * ItemH - 22), new Vector2(ListW, 100));
            _note.fontStyle = FontStyle.Italic;
        }

        void BuildBar()
        {
            Clear(_bar);
            var bg = Ui.Fill(_bar, "Bg", new Color(0.03f, 0.04f, 0.06f, 0.7f), false);
            var top = Ui.Fill(bg, "Edge", Line, false); top.anchorMin = TL; top.offsetMin = new Vector2(0, -2);
            float x = Edge;
            void Key(string k, float w, string what)
            {
                KeyCap(_bar, k, new Vector2(x, -15), w); x += w + 12f;
                var t = Say(_bar, what, 22, Soft, new Vector2(x, -13), new Vector2(330, 36)); x += t.preferredWidth + 40f;
            }
            if (!TouchUi.Enabled)
            {
                Key("↑↓", 48, "выбор"); Key("Enter", 74, "открыть"); Key("Esc", 56, "назад");
                if (_title) Key("H", 32, "спрятать меню");
            }
            var langs = new[] { ("RU", Loc.Language.Ru), ("UZ", Loc.Language.Uz), ("EN", Loc.Language.En) };
            for (int i = 0; i < 3; i++)
            {
                var (n, l) = langs[i]; bool on = Loc.Current == l;
                var rt = Ui.Rect(_bar, "Lang", BR, BR, new Vector2(-Edge - (2 - i) * 84, 8), new Vector2(76, 46));
                var img = rt.gameObject.AddComponent<Image>(); img.sprite = on ? UiSkin.Plate : UiSkin.Frame; img.type = Image.Type.Sliced;
                Hit(rt, () => { UiSound.Click(); Loc.Current = l; });
                Ui.Label(rt, n, 22, TextAnchor.MiddleCenter, on ? Ink : UiSkin.Cream, C, C, Vector2.zero, new Vector2(70, 40), true).GetComponent<Shadow>().enabled = !on;
            }
        }

        // ------------------------------------------------------------------ движение
        void Animate()
        {
            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f), ease = 1f - Mathf.Exp(-dt * 16f);
            _group.alpha = Mathf.MoveTowards(_group.alpha, _asleep ? 0f : 1f, dt * (_asleep ? 0.8f : 3f));
            _group.blocksRaycasts = !_asleep;
            _pageGroup.alpha = Mathf.MoveTowards(_pageGroup.alpha, 1f, dt * 5f);
            _pattern.uvRect = new Rect(0, Time.unscaledTime * 0.012f, 1f, Mathf.Max(1f, _root.rect.height / 52f));
            _cursorY = Mathf.Lerp(_cursorY, -_sel * ItemH, ease);
            if (_cursor) _cursor.anchoredPosition = new Vector2(0, _cursorY - 3f);
            for (int i = 0; i < _items.Count; i++)
            {
                var it = _items[i];
                it.Lit = Mathf.Lerp(it.Lit, i == _sel ? 1f : 0f, ease);
                if (!it.Label) continue;
                it.Label.color = Color.Lerp(UiSkin.Cream, Ink, it.Lit);
                it.Label.rectTransform.anchoredPosition = new Vector2(Mathf.Lerp(12f, 26f, it.Lit), -3);
                it.Label.GetComponent<Shadow>().enabled = it.Lit < 0.5f;
            }
            for (int i = 0; i < _rows.Count; i++) if (_rows[i].Back) _rows[i].Back.color = new Color(1, 1, 1, Mathf.Lerp(_rows[i].Back.color.a, i == _row ? 0.16f : 0.035f, ease));
            if (_tip)
            {
                float t = Time.unscaledTime - _tipAt;
                if (t > 9f) { _tipAt = Time.unscaledTime; _tipIndex = (_tipIndex + 1) % Tips.Length; _tip.text = Loc.T(Tips[_tipIndex]); t = 0f; }
                _tip.color = new Color(1, 1, 1, 0.85f * Mathf.Clamp01(Mathf.Min(t, 9f - t) * 2.5f));
            }
        }

        // ------------------------------------------------------------------ карточки первой вкладки
        static readonly string[] Tips =
        {
            "Поворачивай плавно: на бордюре и в резком повороте груз слетает первым.", "Крикни «Пошт!» — люди впереди расступятся.",
            "На блошином рынке постой у подстилки: вдруг найдётся редкость.", "Не соглашайся на первую цену: торгуйся, пока у продавца есть терпение.",
            "После обеда бывает ливень. Зайди под купол и посмотри на круглое окно.", "Опоздаешь — Ойбек довезёт раньше тебя.",
        };

        void Cards()
        {
            var o = _scene.Orders;
            if (o && o.Progress != null)
            {
                var p = o.Progress;
                Head(_page, "МОЙ ПУТЬ", new Vector2(500, 0));
                var c = Framed(_page, "Me", TR, new Vector2(0, -40), new Vector2(560, 196));
                Say(c, $"Уровень {p.Level}", 38, UiSkin.Gold, new Vector2(32, -22), new Vector2(300, 52), TextAnchor.MiddleLeft, true);
                Ui.Label(c, PlayerProgress.FormatSum(p.Money), 30, TextAnchor.MiddleRight, UiSkin.Cream, TR, TR, new Vector2(-32, -24), new Vector2(260, 48), true);
                Bar(c, new Vector2(32, -88), new Vector2(496, 10), new Color(1, 1, 1, 0.16f));
                Bar(c, new Vector2(32, -88), new Vector2(Mathf.Max(8f, 496 * p.LevelProgress01), 10), UiSkin.Gold);
                Say(c, $"Заказов: {p.Completed}", 25, Soft, new Vector2(32, -122), new Vector2(240, 44));
                Ui.Label(c, Loc.T($"Уважение: {p.Respect}"), 25, TextAnchor.MiddleRight, Soft, TR, TR, new Vector2(-32, -122), new Vector2(240, 44));
            }
            Head(_page, "СЕГОДНЯ НА БАЗАРЕ", new Vector2(500, -430));
            var n = Framed(_page, "News", TR, new Vector2(0, -470), new Vector2(560, 356));
            float min = _scene.Hud.GameMinutes;
            Ui.Label(n, $"{(int)min / 60:00}:{(int)min % 60:00}", 60, TextAnchor.MiddleLeft, UiSkin.Gold, TL, TL, new Vector2(32, -22), new Vector2(200, 72), true);
            Say(n, Festival.At(min) switch
            {
                Festival.Kind.Navruz => "На площади варят сумаляк", Festival.Kind.Music => "Музыканты играют на площади",
                Festival.Kind.Plov => "На площади общий плов", Festival.Kind.Melons => "На площади праздник дыни", Festival.Kind.Harvest => "На площади праздник урожая", Festival.Kind.NewYear => "Новый год у арчи", Festival.Kind.Wedding => "На площади свадьба", _ => "На площади пока тихо",
            }, 27, UiSkin.Cream, new Vector2(210, -22), new Vector2(320, 72), TextAnchor.MiddleLeft, true);
            Say(n, Seasons.ByCalendar ? YearMode.Forecast(Seasons.Today) : min switch
            {
                < 11f * 60 => "Дальше: музыканты в 11:00", < 16f * 60 => "Дальше: общий плов в 16:00", < 18.5f * 60 => "Дальше: свадьба в 18:30", _ => "Завтра утром: сумаляк",
            }, 25, Soft, new Vector2(32, -108), new Vector2(496, 40));
            Bar(n, new Vector2(32, -164), new Vector2(496, 1.5f), Line);
            Say(n, "СОВЕТ", 22, UiSkin.Gold, new Vector2(32, -182), new Vector2(300, 34), TextAnchor.MiddleLeft, true);
            _tip = Say(n, Tips[_tipIndex], 27, Color.clear, new Vector2(32, -220), new Vector2(496, 116), TextAnchor.UpperLeft);
            _tipAt = Time.unscaledTime;
        }

        static void Head(Transform parent, string text, Vector2 pos) => Say(parent, text, 26, UiSkin.Cream, pos, new Vector2(560, 34), TextAnchor.MiddleLeft, true);
    }

    /// <summary>Нажатие и наведение. Не Button: тот запоминается «выбранным», и Enter срабатывал бы второй раз.</summary>
    sealed class MenuHit : MonoBehaviour, IPointerClickHandler, IPointerEnterHandler
    {
        public Action Click, Enter;
        public void OnPointerClick(PointerEventData e) => Click?.Invoke();
        public void OnPointerEnter(PointerEventData e) => Enter?.Invoke();
    }
}
