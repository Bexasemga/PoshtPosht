using System;
using Posht.Audio;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Posht.App
{
    /// <summary>
    /// Экраны заказа (Ф9), собираются кодом поверх HUD: полоса заказа сверху (таймер, расстояние, стрелка — видна и в транспорте),
    /// карточка «Новый заказ» с кнопкой «Взять» и экран итога (звёзды, деньги, «Дальше» / «Ещё раз»).
    /// Шрифт — LegacyRuntime (кириллица через системный fallback), как во всём HUD.
    /// </summary>
    public sealed class OrderUi : MonoBehaviour
    {
        public static readonly Color Gold = new(1f, 0.78f, 0.28f);
        public static readonly Color Panel = new(0.09f, 0.07f, 0.06f, 0.88f);
        public static readonly Color Green = new(0.3f, 0.62f, 0.35f);
        public static readonly Color Blue = new(0.25f, 0.5f, 0.68f);
        public static readonly Color Red = new(0.75f, 0.28f, 0.22f);

        Font _font;
        RectTransform _root, _safe;
        /// <summary>Безопасная зона экрана — родитель плашек, стоящих рядом с панелями HUD.</summary>
        public RectTransform Safe => _safe;
        GameObject _strip, _offer, _result, _offerPill;
        Text _stripText, _stripArrow;
        Text _offerTitle, _offerBody, _offerDetails;
        Text _resStars, _resTitle, _resBody;
        RectTransform _offerButtons;
        Button _resNext, _resRetry;

        public bool OfferVisible => _offer && _offer.activeSelf;
        static OrderUi Shown;
        /// <summary>Открыта ли хоть одна карточка разговора: улица на это время тише.</summary>
        public static bool AnyOffer => Shown && Shown.OfferVisible;
        /// <summary>Чем звенит новая карточка: заказ — фразой, разговор — просто открывается.</summary>
        public string Bell { get; set; } = "ui_open";
        /// <summary>Карточка свёрнута крестиком в кнопку «ЗАКАЗ».</summary>
        public bool OfferCollapsed => _offerPill && _offerPill.activeSelf;
        public bool ResultVisible => _result && _result.activeSelf;
        public string ResultStarsText => _resStars ? _resStars.text : "";
        public RectTransform Root => _root;
        public RectTransform StarsRect => _resStars ? _resStars.rectTransform : null;
        public void SetStars(int n) => _resStars.text = new string('★', n) + new string('☆', 3 - Mathf.Clamp(n, 0, 3));
        RawImage _portrait;
        /// <summary>Живой портрет говорящего слева от реплики (рисует App/SpeakerPortrait).</summary>
        public void SetPortrait(Texture t) { _portrait.texture = t; _portrait.transform.parent.gameObject.SetActive(t); LayoutOffer(); }
        public Font Font => _font;

        public event Action NextPressed, RetryPressed, OfferToggled;

        public static OrderUi Create(Transform parent)
        {
            var go = new GameObject("[OrderUi]", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            if (parent) go.transform.SetParent(parent, false);
            var canvas = go.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 30;
            var scaler = go.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 1f;      // как у HUD: иначе на неквадратных экранах плашки разъезжаются с панелями
            return go.AddComponent<OrderUi>();
        }

        void Awake()
        {
            _font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            _root = (RectTransform)transform;
            if (!EventSystem.current)
                new GameObject("EventSystem", typeof(EventSystem), typeof(UnityEngine.InputSystem.UI.InputSystemUIInputModule));
            // плашки игрового экрана — в той же безопасной зоне, что и HUD: иначе на телефоне с вырезом они налезали друг на друга
            _safe = new GameObject("Safe", typeof(RectTransform), typeof(Posht.UI.SafeAreaFitter)).GetComponent<RectTransform>();
            _safe.SetParent(_root, false);
            BuildStrip();
            BuildOffer();
            BuildResult();
        }

        // ------------------------------------------------------------ полоса заказа

        void BuildStrip()
        {
            var rt = Box(_safe, "OrderStrip", Color.white); Posht.UI.UiSkin.DressChip(rt.GetComponent<Image>(), 54f);
            // ниже паузы (y −16…−84) и строки скорости езды (y −92…−132); ширина — по тексту
            Place(rt, new Vector2(0.5f, 1f), new Vector2(0, -140), new Vector2(780, 54), new Vector2(0.5f, 1f));
            _strip = rt.gameObject;
            _stripArrow = Label(rt, "↑", 38, TextAnchor.MiddleCenter, Gold, FontStyle.Bold);
            Place(_stripArrow.rectTransform, new Vector2(0, 0.5f), new Vector2(44, 0), new Vector2(60, 54), new Vector2(0.5f, 0.5f));
            _stripText = Label(rt, "", 25, TextAnchor.MiddleLeft, Color.white, FontStyle.Bold);
            Stretch(_stripText.rectTransform, new Vector2(78, 0), new Vector2(-16, 0));
            _strip.SetActive(false);
        }

        public void SetStrip(string text, float bearingDeg, bool urgent)
        {
            if (!_strip.activeSelf) _strip.SetActive(true);
            if (_stripText.text != text)
            {
                _stripText.text = text;
                ((RectTransform)_strip.transform).sizeDelta = new Vector2(Mathf.Clamp(_stripText.preferredWidth + 112f, 320f, 900f), 54f);
            }
            _stripText.color = urgent ? new Color(1f, 0.55f, 0.45f) : Color.white;
            _stripArrow.text = Arrow(bearingDeg);
        }

        public void HideStrip() { if (_strip.activeSelf) _strip.SetActive(false); }

        /// <summary>Стрелка из 8 направлений: угол цели относительно взгляда камеры (0 — прямо).</summary>
        public static string Arrow(float deg)
        {
            deg = Mathf.Repeat(deg + 22.5f, 360f);
            return ((int)(deg / 45f)) switch { 0 => "↑", 1 => "↗", 2 => "→", 3 => "↘", 4 => "↓", 5 => "↙", 6 => "←", _ => "↖" };
        }

        // ------------------------------------------------------------ новый заказ

        void BuildOffer()
        {
            var rt = Box(_safe, "OrderOffer", Panel);
            // справа под «ТРАНСПОРТ», над кнопками действий: герой и дорога впереди открыты. Высота — по тексту (LayoutOffer)
            Place(rt, new Vector2(1f, 1f), new Vector2(-36, -232), new Vector2(OfferWidth, 330), new Vector2(1f, 1f));
            _offer = rt.gameObject;

            // крестик — свернуть карточку (заказ не пропадает)
            var close = Box(rt, "Btn_Close", new Color(1f, 1f, 1f, 0.08f));
            Place(close, new Vector2(1f, 1f), new Vector2(-10, -14), new Vector2(64, 64), new Vector2(1f, 1f));
            close.GetComponent<Image>().raycastTarget = true;
            close.gameObject.AddComponent<Button>().onClick.AddListener(CollapseOffer);
            var x = Label(close, "✕", 34, TextAnchor.MiddleCenter, new Color(1f, 1f, 1f, 0.85f), FontStyle.Bold);
            Stretch(x.rectTransform, Vector2.zero, Vector2.zero);

            // свёрнутая карточка — кнопка «ЗАКАЗ» над панелью предметов, по нажатию раскрывается
            var pill = (RectTransform)MakeChip(_safe, "ЗАКАЗ", Posht.UI.GameIcon.None, Gold, ExpandOffer, 26, gold: true).transform;
            Place(pill, new Vector2(1f, 1f), new Vector2(-36, -232), new Vector2(200, 56), new Vector2(1f, 1f));
            _offerPill = pill.gameObject;
            _offerPill.SetActive(false);
            var accent = Box(rt, "Accent", Gold);
            accent.anchorMin = new Vector2(0, 1); accent.anchorMax = new Vector2(1, 1);
            accent.pivot = new Vector2(0.5f, 1); accent.offsetMin = new Vector2(0, -6); accent.offsetMax = Vector2.zero;

            _offerTitle = Label(rt, "", 30, TextAnchor.UpperLeft, Gold, FontStyle.Bold);
            Stretch(_offerTitle.rectTransform, new Vector2(28, 0), new Vector2(-28, -18), top: 46);
            _offerBody = Label(rt, "", 26, TextAnchor.UpperLeft, Color.white);
            _offerBody.horizontalOverflow = HorizontalWrapMode.Wrap;
            Stretch(_offerBody.rectTransform, new Vector2(28, 0), new Vector2(-28, -66), top: 110);
            // портрет в золотой рамке
            var frame = Box(rt, "Portrait", Gold);
            Place(frame, new Vector2(0, 1), new Vector2(28, -72), new Vector2(148, 148), new Vector2(0, 1));
            _portrait = new GameObject("Face", typeof(RectTransform), typeof(RawImage)).GetComponent<RawImage>();
            _portrait.transform.SetParent(frame, false); _portrait.raycastTarget = false;
            Stretch(_portrait.rectTransform, new Vector2(4, 4), new Vector2(-4, -4));
            frame.gameObject.SetActive(false);
            _offerDetails = Label(rt, "", 24, TextAnchor.UpperLeft, new Color(0.85f, 0.9f, 0.8f));
            _offerDetails.horizontalOverflow = HorizontalWrapMode.Wrap;
            Stretch(_offerDetails.rectTransform, new Vector2(28, 0), new Vector2(-28, -178), top: 64);

            _offerButtons = new GameObject("Buttons", typeof(RectTransform)).GetComponent<RectTransform>();
            _offerButtons.SetParent(rt, false);
            _offerButtons.anchorMin = new Vector2(0, 0); _offerButtons.anchorMax = new Vector2(1, 0); _offerButtons.pivot = new Vector2(0.5f, 0);
            _offerButtons.offsetMin = new Vector2(28, 20); _offerButtons.offsetMax = new Vector2(-28, 96);
            _offer.SetActive(false);
        }

        /// <summary>Показать карточку заказа. Кнопки: (подпись, цвет, действие) — «Взять» или варианты цены (торг).</summary>
        public void ShowOffer(string title, string body, string details, params (string label, Color color, Action onClick)[] buttons)
        {
            bool fresh = !_offer.activeSelf && !_offerPill.activeSelf; _offerTitle.text = title;
            _offerBody.text = body;
            _offerDetails.text = details;
            for (int i = _offerButtons.childCount - 1; i >= 0; i--) { var old = _offerButtons.GetChild(i).gameObject; old.SetActive(false); Destroy(old); }
            foreach (var (label, color, onClick) in buttons) MakeButton(_offerButtons, label, color, onClick, 30);
            LayoutOffer();
            _offer.SetActive(!_compact);
            _offerPill.SetActive(_compact); Shown = this; if (fresh) Sound.Ui(Bell);
        }

        const float OfferWidth = 660f;
        bool _compact;

        /// <summary>Высота карточки по тексту: реплика, условия и кнопки друг на друга не наезжают.</summary>
        void LayoutOffer()
        {
            float w = OfferWidth - 56f;
            float H(Text t, float cut = 0f) => t.cachedTextGeneratorForLayout.GetPreferredHeight(t.text, t.GetGenerationSettings(new Vector2(w - cut, 0f))) / t.pixelsPerUnit;
            bool face = _portrait && _portrait.texture; float side = face ? 164f : 0f;
            float y = 18f;
            void Put(Text t, float left, float right, float h)
            {
                Stretch(t.rectTransform, new Vector2(left, 0), new Vector2(-right, -y), top: h);
                y += h;
            }
            Put(_offerTitle, 28, 90, 40f); y += 12f;
            Put(_offerBody, 28 + side, 28, Mathf.Max(face ? 150f : 0f, H(_offerBody, side))); y += 16f;
            Put(_offerDetails, 28, 28, H(_offerDetails)); y += 20f;
            var rt = (RectTransform)_offer.transform;
            // больше трёх кнопок (торг) — в два ряда
            int n = 0; for (int i = 0; i < _offerButtons.childCount; i++) if (_offerButtons.GetChild(i).gameObject.activeSelf) n++;
            int cols = n > 3 ? 2 : Mathf.Max(1, n), rows = Mathf.CeilToInt(n / (float)cols);
            float bh = 70f, gap = 12f, th = rows * bh + (rows - 1) * gap;
            _offerButtons.offsetMin = new Vector2(28, 24); _offerButtons.offsetMax = new Vector2(-28, 24 + th);
            int k = 0;
            for (int i = 0; i < _offerButtons.childCount; i++)
            {
                var b = (RectTransform)_offerButtons.GetChild(i);
                if (!b.gameObject.activeSelf) continue;
                int row = k == 0 || n <= 3 ? 0 : (k + (n % 2)) / 2, col = n % 2 == 1 && n > 3 ? (k == 0 ? 0 : (k + 1) % 2) : k % cols;
                bool wide = n > 3 && n % 2 == 1 && k == 0;                                  // первая («По рукам!») — во всю ширину
                float bw = wide ? w : (w - gap * (cols - 1)) / cols;
                Place(b, new Vector2(0, 1), new Vector2(col * (bw + gap), -row * (bh + gap)), new Vector2(bw, bh), new Vector2(0, 1));
                k++;
            }
            rt.sizeDelta = new Vector2(OfferWidth, y + th + 28f);
        }

        bool _autoCollapsed;

        /// <summary>За рулём и верхом карточка не раскрыта: только кнопка «ЗАКАЗ», чтобы не закрывать дорогу.</summary>
        public void SetCompact(bool on)
        {
            if (_compact == on) return;
            _compact = on;
            if (on && _offer.activeSelf) { CollapseOffer(); _autoCollapsed = true; }
            else if (!on && _autoCollapsed) { _autoCollapsed = false; ExpandOffer(); }   // слез — карточка снова открыта; закрытую крестиком не трогаем
        }

        public void HideOffer() { if (_offer.activeSelf) Sound.Ui("ui_close"); _offer.SetActive(false); _offerPill.SetActive(false); }

        /// <summary>Крестик: спрятать карточку, оставить кнопку «ЗАКАЗ» — заказ ждёт.</summary>
        public void CollapseOffer()
        {
            if (!_offer.activeSelf) return;
            _offer.SetActive(false);
            _offerPill.SetActive(true); Sound.Ui("ui_close");
            OfferToggled?.Invoke();
        }

        public void ExpandOffer()
        {
            if (!_offerPill.activeSelf) return;
            _offerPill.SetActive(false);
            _offer.SetActive(true); Shown = this; Sound.Ui("ui_open");
            OfferToggled?.Invoke();
        }

        // ------------------------------------------------------------ итог

        void BuildResult()
        {
            var dim = Box(_root, "OrderResult", new Color(0f, 0f, 0f, 0.45f));
            Stretch(dim, Vector2.zero, Vector2.zero);
            dim.GetComponent<Image>().raycastTarget = true;
            _result = dim.gameObject;
            var rt = Box(dim, "Card", Panel);
            Place(rt, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(860, 620), new Vector2(0.5f, 0.5f));
            _resTitle = Label(rt, "", 40, TextAnchor.UpperCenter, Gold, FontStyle.Bold);
            Stretch(_resTitle.rectTransform, new Vector2(20, 0), new Vector2(-20, -26), top: 60);
            _resStars = Label(rt, "", 110, TextAnchor.UpperCenter, Gold, FontStyle.Bold);
            Stretch(_resStars.rectTransform, new Vector2(20, 0), new Vector2(-20, -84), top: 130);
            _resBody = Label(rt, "", 27, TextAnchor.UpperCenter, Color.white);
            _resBody.horizontalOverflow = HorizontalWrapMode.Wrap;
            _resBody.lineSpacing = 1.1f;
            Stretch(_resBody.rectTransform, new Vector2(40, 0), new Vector2(-40, -220), top: 270);

            var row = new GameObject("Buttons", typeof(RectTransform), typeof(HorizontalLayoutGroup)).GetComponent<RectTransform>();
            row.SetParent(rt, false);
            row.anchorMin = new Vector2(0, 0); row.anchorMax = new Vector2(1, 0); row.pivot = new Vector2(0.5f, 0);
            row.offsetMin = new Vector2(40, 28); row.offsetMax = new Vector2(-40, 118);
            var hl = row.GetComponent<HorizontalLayoutGroup>();
            hl.spacing = 24; hl.childForceExpandWidth = true; hl.childControlWidth = true; hl.childControlHeight = true;
            _resRetry = MakeButton(row, "ЕЩЁ РАЗ", Blue, () => RetryPressed?.Invoke(), 34);
            _resNext = MakeButton(row, "ДАЛЬШЕ", Green, () => NextPressed?.Invoke(), 34);
            _result.SetActive(false);
        }

        public void ShowResult(string title, int stars, string body, bool canNext)
        {
            _resTitle.text = title;
            _resStars.text = new string('★', stars) + new string('☆', 3 - Mathf.Clamp(stars, 0, 3));
            _resStars.color = stars > 0 ? Gold : new Color(0.6f, 0.6f, 0.6f);
            _resBody.text = body;
            _resNext.gameObject.SetActive(canNext);
            _result.SetActive(true);
        }

        public void HideResult() { if (_result.activeSelf) Sound.Ui("ui_close"); _result.SetActive(false); }

        // ------------------------------------------------------------ кирпичики

        public Button MakeButton(Transform parent, string text, Color color, Action onClick, int size)
        {
            var rt = Box(parent, "Btn_" + text, color);
            var img = rt.GetComponent<Image>();
            img.raycastTarget = true;
            Posht.UI.UiSkin.DressButton(img, color);
            var b = rt.gameObject.AddComponent<Button>();
            b.targetGraphic = img;
            b.onClick.AddListener(() => { UiSound.Click(); onClick?.Invoke(); });
            var le = rt.gameObject.AddComponent<LayoutElement>();
            le.minHeight = 70; le.preferredHeight = 76;
            var t = Label(rt, text, size, TextAnchor.MiddleCenter, Color.white, FontStyle.Bold);
            Stretch(t.rectTransform, new Vector2(6, 0), new Vector2(-6, 0));
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            return b;
        }

        /// <summary>Плашка-кнопка игрового экрана: стекло, значок цвета роли, подпись. gold — «нажми сейчас».</summary>
        public Button MakeChip(Transform parent, string text, Posht.UI.GameIcon icon, Color accent, Action onClick, int size, bool gold = false)
        {
            var rt = Box(parent, "Btn_" + text, Color.white);
            var img = rt.GetComponent<Image>();
            img.raycastTarget = true;
            Posht.UI.UiSkin.DressChip(img, 52f, gold);
            var b = rt.gameObject.AddComponent<Button>();
            b.targetGraphic = img;
            b.onClick.AddListener(() => { UiSound.Click(); onClick?.Invoke(); });
            bool mark = icon != Posht.UI.GameIcon.None;
            if (mark)
            {
                var ic = Box(rt, "Icon", accent).GetComponent<Image>();
                ic.sprite = Posht.UI.GameButtonArt.Icon(icon);
                Place(ic.rectTransform, new Vector2(0, 0.5f), new Vector2(32, 0), new Vector2(32, 32), new Vector2(0.5f, 0.5f));
            }
            var t = Label(rt, text, size, TextAnchor.MiddleCenter, gold ? new Color(0.2f, 0.12f, 0.03f) : Posht.UI.UiSkin.Cream, FontStyle.Bold);
            if (gold) t.GetComponent<Shadow>().enabled = false;
            Stretch(t.rectTransform, new Vector2(mark ? 50 : 12, 9), new Vector2(-12, -9));
            t.resizeTextForBestFit = true; t.resizeTextMaxSize = size; t.resizeTextMinSize = 14; t.horizontalOverflow = HorizontalWrapMode.Wrap; t.verticalOverflow = VerticalWrapMode.Truncate;
            return b;
        }

        public RectTransform Box(Transform parent, string name, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            var img = go.GetComponent<Image>();
            img.color = color;
            if (color == Panel) Posht.UI.UiSkin.DressPanel(img);
            img.raycastTarget = false;
            return (RectTransform)go.transform;
        }

        public Text Label(Transform parent, string text, int size, TextAnchor align, Color color, FontStyle style = FontStyle.Normal)
        {
            var go = new GameObject("Text", typeof(RectTransform), typeof(Text));
            go.transform.SetParent(parent, false);
            var t = go.GetComponent<Text>();
            t.font = _font; t.fontSize = size; t.alignment = align; t.color = color; t.text = text; t.fontStyle = style;
            t.raycastTarget = false; t.horizontalOverflow = HorizontalWrapMode.Overflow; t.verticalOverflow = VerticalWrapMode.Overflow;
            go.AddComponent<Shadow>().effectDistance = new Vector2(2, -2);
            return t;
        }

        public static void Place(RectTransform rt, Vector2 anchor, Vector2 pos, Vector2 size, Vector2 pivot)
        {
            rt.anchorMin = rt.anchorMax = anchor; rt.pivot = pivot;
            rt.anchoredPosition = pos; rt.sizeDelta = size;
        }

        /// <summary>Растянуть по родителю с отступами; top &gt; 0 — фиксированная высота от верхнего края.</summary>
        public static void Stretch(RectTransform rt, Vector2 offMin, Vector2 offMax, float top = 0f)
        {
            if (top > 0f)
            {
                rt.anchorMin = new Vector2(0, 1); rt.anchorMax = new Vector2(1, 1); rt.pivot = new Vector2(0.5f, 1);
                rt.offsetMin = new Vector2(offMin.x, offMax.y - top); rt.offsetMax = offMax;
                return;
            }
            rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one; rt.offsetMin = offMin; rt.offsetMax = offMax;
        }
    }
}
