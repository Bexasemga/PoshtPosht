using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Posht.UI
{
    /// <summary>
    /// Экранная кнопка в едином стиле (2026-12-13): минимализм с восточной ноткой — плоский диск приглушённого
    /// цвета роли, тонкое светлое кольцо внутри, тонкая линейная иконка и подпись. За главной кнопкой —
    /// тонкая золотая восьмиконечная звезда (гирих). Маленькие служебные — тёмный полупрозрачный диск с кольцом.
    /// Нажатие — кнопка чуть сжимается и светлеет; смена действия — лёгкий «вдох».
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
        [SerializeField] bool ornament;
        [SerializeField] bool autoBuild;

        Image _fill, _iconImg, _star;
        Text _label;
        float _size, _press, _pop;
        bool _down, _dimmed, _built;
        int _baseFont;
        static Font _font;
        static readonly Color Ivory = new(0.96f, 0.92f, 0.83f);
        static readonly Color Ink = new(0.07f, 0.07f, 0.12f);

        public Text Label => _label;
        public string Caption => _label ? _label.text : label;
        public GameIcon IconId => icon;

        /// <summary>Настроить до <see cref="Build"/> (из фабрики или генератора префаба).</summary>
        public void Setup(Color c, GameIcon i, string text, Kind k, bool withOrnament = false, bool buildOnAwake = false)
        {
            color = c; icon = i; label = text; kind = k; ornament = withOrnament; autoBuild = buildOnAwake;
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

            if (ornament) _star = Img("Star", transform, GameButtonArt.Star, new Color(0.86f, 0.7f, 0.36f, 0.75f), 1.3f, Vector2.zero);
            _fill = Img("Fill", transform, GameButtonArt.Flat, Color.white, 1f, Vector2.zero);
            Img("Ring", transform, GameButtonArt.Ring, new Color(Ivory.r, Ivory.g, Ivory.b, small ? 0.7f : 0.55f), small ? 1f : 0.88f, Vector2.zero);

            float iconSize = _size * (small ? 0.48f : 0.36f);
            _iconImg = Img("Icon", transform, GameButtonArt.Icon(icon), Ivory, iconSize / _size, new Vector2(0, small ? 0 : _size * 0.08f));
            _iconImg.enabled = icon != GameIcon.None;

            // подпись: у больших и средних — внутри под иконкой; у маленьких — слева от кнопки
            var lgo = new GameObject("Label", typeof(RectTransform), typeof(Text));
            lgo.transform.SetParent(transform, false);
            var lrt = (RectTransform)lgo.transform;
            _label = lgo.GetComponent<Text>();
            _label.font = _font; _label.fontStyle = FontStyle.Bold; _label.color = Ivory; _label.raycastTarget = false;
            _label.horizontalOverflow = HorizontalWrapMode.Overflow; _label.verticalOverflow = VerticalWrapMode.Overflow;
            if (small)
            {
                lrt.anchorMin = lrt.anchorMax = new Vector2(0f, 0.5f); lrt.pivot = new Vector2(1f, 0.5f);
                lrt.anchoredPosition = new Vector2(-12f, 0f); lrt.sizeDelta = new Vector2(160f, 30f);
                _label.alignment = TextAnchor.MiddleRight;
                _baseFont = 20;
                var sh = lgo.AddComponent<Outline>(); sh.effectColor = new Color(0.07f, 0.07f, 0.12f, 0.85f); sh.effectDistance = new Vector2(2f, -2f);
            }
            else
            {
                lrt.anchorMin = lrt.anchorMax = new Vector2(0.5f, 0.5f);
                lrt.anchoredPosition = new Vector2(0, -_size * 0.2f); lrt.sizeDelta = new Vector2(_size, _size * 0.18f);
                _label.alignment = TextAnchor.MiddleCenter;
                _baseFont = Mathf.RoundToInt(_size * 0.11f);
            }
            ApplyColor();
            SetLabel(label, pop: false);
        }

        /// <summary>Подпись: длинная ужимается под круг (<see cref="ControlSlots.FitFontSize"/>), смена — «подпрыгивание».</summary>
        public void SetLabel(string text, bool pop = true)
        {
            if (!_built) { label = text; return; }
            text ??= "";
            if (_label.text == text) return;
            _label.text = text;
            _label.fontSize = kind == Kind.Small ? _baseFont : ControlSlots.FitFontSize(text, _baseFont, _size * 0.85f);
            if (pop && gameObject.activeInHierarchy) _pop = 1f;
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

        void ApplyColor()
        {
            var c = _dimmed ? Color.Lerp(color, new Color(0.42f, 0.42f, 0.44f), 0.8f) : color;
            if (kind == Kind.Small) c = Color.Lerp(Ink, c, 0.35f);
            c.a = kind == Kind.Small ? 0.62f : 0.9f;
            _fill.color = c;
            if (_star) _star.enabled = !_dimmed;
        }

        public void OnPointerDown(PointerEventData e) => _down = true;
        public void OnPointerUp(PointerEventData e) => _down = false;
        void OnDisable() { _down = false; _press = 0f; _pop = 0f; transform.localScale = Vector3.one; }

        void Update()
        {
            if (!_built) return;
            float dt = Time.unscaledDeltaTime;
            float was = _press;
            _press = Mathf.MoveTowards(_press, _down ? 1f : 0f, dt * 12f);
            _pop = Mathf.MoveTowards(_pop, 0f, dt * 3f);
            float s = (1f - 0.07f * _press) * (1f + 0.06f * Mathf.Sin(_pop * Mathf.PI));
            transform.localScale = new Vector3(s, s, 1f);
            if (_press != was) { ApplyColor(); var c = _fill.color; _fill.color = Color.Lerp(c, Color.white, 0.18f * _press); }
            if (_star) _star.rectTransform.localRotation = Quaternion.Euler(0, 0, 22.5f * _press);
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
