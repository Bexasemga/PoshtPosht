using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Posht.UI
{
    /// <summary>
    /// Экранная кнопка (2026-12-25, «стекло и глазурь»). Обычная и маленькая — тёмное стекло: мягкая тень, блик сверху,
    /// волосяной ободок цвета роли. Главная — глазурь цвета роли с золотым ободком; когда делать нечего (<see cref="SetIdle"/>),
    /// она уменьшается и становится таким же стеклом без надписи, а с появлением действия загорается.
    /// Визуал строится кодом: <see cref="Build"/> вызывают фабрики, а в префабе — <c>Awake</c> (autoBuild).
    /// Ввод — OnScreenButton на том же объекте (он и есть цель нажатия).
    /// </summary>
    public sealed class GameButton : MonoBehaviour, IPointerDownHandler, IPointerUpHandler
    {
        public enum Kind { Big, Normal, Small }

        [SerializeField] Color color = new(0.12f, 0.64f, 0.63f);
        [SerializeField] GameIcon icon = GameIcon.Action;
        [SerializeField] string label = "";
        [SerializeField] Kind kind = Kind.Normal;
        [SerializeField] bool autoBuild;

        Image _fill, _iconImg, _ring, _gloss;
        Text _label;
        float _size, _press, _pop, _wake = 1f;
        bool _idle;
        RectTransform _plate;
        bool _down, _dimmed, _built;
        int _baseFont;
        static Font _font;
        static readonly Color Ivory = new(0.96f, 0.92f, 0.83f);
        static readonly Color Ink = new(0.05f, 0.07f, 0.11f), Gold = new(0.95f, 0.8f, 0.48f);

        public Text Label => _label;
        public string Caption => _label ? _label.text : label;
        public GameIcon IconId => icon;

        /// <summary>Настроить до <see cref="Build"/> (из фабрики или генератора префаба).</summary>
        public void Setup(Color c, GameIcon i, string text, Kind k, bool buildOnAwake = false)
        {
            color = c; icon = i; label = text; kind = k; autoBuild = buildOnAwake;
        }

        void Awake()
        {
            if (autoBuild) Build();
        }

        public void Build()
        {
            if (_built) return;
            _built = true;
            _font ??= Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            var rt = (RectTransform)transform;
            _size = Mathf.Max(rt.sizeDelta.x, 40f);
            bool small = kind == Kind.Small;

            // цель нажатия — прозрачный круг на корне
            if (!TryGetComponent<Image>(out var hit)) hit = gameObject.AddComponent<Image>();
            hit.sprite = GameButtonArt.Flat; hit.color = new Color(1, 1, 1, 0f); hit.raycastTarget = true;

            Img("Shadow", transform, GameButtonArt.Shadow, new Color(0.01f, 0.02f, 0.05f, 0.42f), 1.42f, new Vector2(0, -_size * 0.035f));
            _fill = Img("Fill", transform, GameButtonArt.Flat, Color.white, 1f, Vector2.zero);
            _gloss = Img("Gloss", transform, GameButtonArt.Gloss, new Color(1f, 1f, 1f, 0.3f), 1f, Vector2.zero);
            _ring = Img("Ring", transform, GameButtonArt.Ring, Ivory, 1f, Vector2.zero);

            bool caption = !small && !string.IsNullOrEmpty(label);
            float iconSize = _size * (small ? 0.46f : 0.4f);
            _iconImg = Img("Icon", transform, GameButtonArt.Icon(icon), Ivory, iconSize / _size, new Vector2(0, caption ? _size * 0.075f : 0f));
            _iconImg.enabled = icon != GameIcon.None;

            // подпись: у больших и средних — внутри под иконкой; у маленьких — слева от кнопки
            if (small)
            {
                var plate = Img("Plate", transform, null, Color.white, 1f, Vector2.zero);
                UiSkin.DressChip(plate, 36f);
                _plate = plate.rectTransform;
                _plate.anchorMin = _plate.anchorMax = new Vector2(0f, 0.5f); _plate.pivot = new Vector2(1f, 0.5f); _plate.anchoredPosition = new Vector2(-8f, 0f);
            }
            var lgo = new GameObject("Label", typeof(RectTransform), typeof(Text));
            lgo.transform.SetParent(transform, false);
            var lrt = (RectTransform)lgo.transform;
            _label = lgo.GetComponent<Text>();
            _label.font = _font; _label.fontStyle = FontStyle.Bold; _label.color = Ivory; _label.raycastTarget = false;
            _label.horizontalOverflow = HorizontalWrapMode.Overflow; _label.verticalOverflow = VerticalWrapMode.Overflow;
            if (small)
            {
                lrt.anchorMin = lrt.anchorMax = new Vector2(0f, 0.5f); lrt.pivot = new Vector2(1f, 0.5f);
                lrt.anchoredPosition = new Vector2(-24f, 0f); lrt.sizeDelta = new Vector2(160f, 30f);
                _label.alignment = TextAnchor.MiddleRight;
                _baseFont = 18;
            }
            else
            {
                lrt.anchorMin = lrt.anchorMax = new Vector2(0.5f, 0.5f);
                lrt.anchoredPosition = new Vector2(0, -_size * 0.245f); lrt.sizeDelta = new Vector2(_size, _size * 0.18f);
                _label.alignment = TextAnchor.MiddleCenter;
                _baseFont = Mathf.RoundToInt(_size * (kind == Kind.Big ? 0.112f : 0.135f));
            }
            ApplyColor();
            FitPlate();
            SetLabel(label, pop: false);
        }

        /// <summary>Подпись: длинная ужимается под круг (<see cref="ControlSlots.FitFontSize"/>), смена — «подпрыгивание».</summary>
        public void SetLabel(string text, bool pop = true)
        {
            if (!_built) { label = text; return; }
            text ??= "";
            if (_label.text == text) return;
            _label.text = text;
            _label.fontSize = kind == Kind.Small ? _baseFont : ControlSlots.FitFontSize(text, _baseFont, _size * 0.8f);
            FitPlate();
            if (pop && gameObject.activeInHierarchy) _pop = 1f;
        }

        void FitPlate()
        {
            if (!_plate) return;
            _plate.gameObject.SetActive(_label.text.Length > 0);
            _plate.sizeDelta = new Vector2(_label.preferredWidth + 32f, 36f);
        }

        public void SetIcon(GameIcon i)
        {
            if (icon == i && _built) return;
            icon = i;
            if (!_built) return;
            _iconImg.sprite = GameButtonArt.Icon(i);
            _iconImg.enabled = i != GameIcon.None;
        }

        public void SetColor(Color c)
        {
            color = c;
            if (!_built) return;
            ApplyColor();
        }

        /// <summary>Нельзя сейчас (например, «ЧУЖОЙ ИШАК»): кнопка серая, но видна и объясняет почему.</summary>
        public void SetDimmed(bool dimmed)
        {
            if (_dimmed == dimmed) return;
            _dimmed = dimmed;
            if (_built) ApplyColor();
        }

        /// <summary>Рядом нечего делать: главная — маленькое бледное стекло без надписи; действие появилось — загорается.</summary>
        public void SetIdle(bool idle)
        {
            if (_idle == idle) return;
            _idle = idle;
            if (!idle) _pop = 1f;
        }

        static Color Bright(Color c) { float m = Mathf.Max(c.r, Mathf.Max(c.g, c.b)); return m > 0f ? new Color(c.r / m, c.g / m, c.b / m) : c; }

        void ApplyColor()
        {
            var role = _dimmed ? Color.Lerp(color, new Color(0.4f, 0.42f, 0.46f), 0.85f) : color;
            var glass = Color.Lerp(Ink, role, 0.22f); glass.a = 0.76f;
            float wake = kind == Kind.Big && !_dimmed ? _wake : 0f, seen = kind == Kind.Big ? Mathf.Lerp(0.7f, 1f, _wake) : 1f;
            var lit = role; lit.a = 0.95f;
            var c = Color.Lerp(glass, lit, wake);
            _fill.color = Color.Lerp(c, new Color(1f, 1f, 1f, c.a), 0.16f * _press);
            _gloss.color = new Color(1f, 1f, 1f, Mathf.Lerp(0.16f, 0.42f, wake));
            var edge = Color.Lerp(Color.Lerp(role, Ivory, 0.55f), Gold, wake); edge.a = Mathf.Lerp(0.85f, 1f, wake);
            _ring.color = edge;
            var ink = kind == Kind.Normal && !_dimmed ? Color.Lerp(Bright(role), Ivory, 0.35f) : Ivory;      // на стекле цвет роли несёт значок
            _iconImg.color = new Color(ink.r, ink.g, ink.b, (_dimmed ? 0.75f : 1f) * seen);
            if (kind == Kind.Big)
            {
                _label.color = new Color(Ivory.r, Ivory.g, Ivory.b, _wake);
                _iconImg.rectTransform.anchoredPosition = new Vector2(0f, _size * 0.075f * _wake);
            }
        }

        public void OnPointerDown(PointerEventData e) => _down = true;
        public void OnPointerUp(PointerEventData e) => _down = false;
        void OnDisable() { _down = false; _press = 0f; _pop = 0f; transform.localScale = Vector3.one; }

        void Update()
        {
            if (!_built) return;
            float dt = Time.unscaledDeltaTime;
            float was = _press, slept = _wake;
            _press = Mathf.MoveTowards(_press, _down ? 1f : 0f, dt * 12f);
            _pop = Mathf.MoveTowards(_pop, 0f, dt * 3f);
            _wake = Mathf.MoveTowards(_wake, _idle ? 0f : 1f, dt * 6f);
            float s = (1f - 0.07f * _press) * (1f + 0.06f * Mathf.Sin(_pop * Mathf.PI)) * Mathf.Lerp(0.74f, 1f, Mathf.SmoothStep(0f, 1f, _wake));
            transform.localScale = new Vector3(s, s, 1f);
            if (_press != was || _wake != slept) ApplyColor();
        }

        Image Img(string name, Transform parent, Sprite sprite, Color c, float scale, Vector2 offset)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            var r = (RectTransform)go.transform;
            r.anchorMin = r.anchorMax = new Vector2(0.5f, 0.5f);
            r.sizeDelta = Vector2.one * _size * scale;
            r.anchoredPosition = offset;
            var img = go.GetComponent<Image>();
            img.sprite = sprite; img.color = c; img.raycastTarget = false;
            return img;
        }
    }
}
