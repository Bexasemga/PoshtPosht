using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.OnScreen;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;
using Posht.UI;

namespace Posht.Riding
{
    /// <summary>
    /// Экранное управление режимов езды (строится кодом) — места кнопок общие со всеми режимами (ControlSlots):
    /// слева плавающий стик (в машине — стрелки ◀ ▶, если так выбрано в «Управлении»), справа ГЛАВНАЯ
    /// (ишак — подгонять, вокруг мигает кольцо в такт копыт; машина — ГАЗ), КРИК (иа / биби), ТОРМОЗ (машина),
    /// ДОП (дрифт отдельной кнопкой / взять на полигоне), сверху маленькие ВИД и ВЫЙТИ.
    /// Сверху — строка состояния и морковки. Свайп по правой половине — обзор.
    /// Кнопки пишут в виртуальный геймпад (OnScreenButton) — тот же путь, что у клавиатуры и геймпада.
    /// </summary>
    public sealed class RideTouchControls : MonoBehaviour, IDragHandler
    {
        public enum Btn { Boost, Horn, Camera, Mount, Grab, Gas, Brake, Drift }

        static Sprite _circle, _ring, _arrow;
        Font _font;
        readonly Dictionary<Btn, (GameObject go, Text label)> _buttons = new();
        Image _beatRing;
        Text _status, _hint;
        RectTransform _carrotRow;
        readonly List<Image> _carrots = new();
        float _beat, _hintTimer;
        GameObject _look, _stick, _arrows;
        FloatingStick _floating;
        bool _pedals;
        bool _minimal;

        public static RideTouchControls Create(Transform parent = null)
        {
            var go = new GameObject("[RideTouchControls]");
            if (parent) go.transform.SetParent(parent, false);
            return go.AddComponent<RideTouchControls>();
        }

        void Awake()
        {
            _font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (!EventSystem.current) new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
            Build();
        }

        public void OnDrag(PointerEventData e) => RideInput.Instance.AddTouchLook(e.delta * (1080f / Mathf.Max(1, Screen.height)));

        public void SetButton(Btn b, string label, bool visible = true)
        {
            if (!_buttons.TryGetValue(b, out var x)) return;
            x.go.SetActive(visible && !_minimal);
            if (label == null) return;
            if (!_baseFont.TryGetValue(b, out var bs)) _baseFont[b] = bs = x.label.fontSize;
            x.label.text = label;
            x.label.fontSize = ControlSlots.FitFontSize(label, bs, ((RectTransform)x.go.transform).sizeDelta.x);
        }
        readonly Dictionary<Btn, int> _baseFont = new();

        public void SetStatus(string text) => _status.text = text;

        /// <summary>
        /// Пешком на базаре: свой стик и кнопки у HUD базара (садятся контекстной ГЛАВНОЙ) — здесь только вспышки.
        /// В транспорте — полный набор.
        /// </summary>
        public void SetMinimal(bool minimal)
        {
            _minimal = minimal;
            _look.SetActive(!minimal);
            ApplyLeft();
            _status.gameObject.SetActive(!minimal);
            if (minimal) _carrotRow.gameObject.SetActive(false);
            foreach (var (b, x) in _buttons)
                x.go.SetActive(!minimal && x.go.activeSelf);
            if (!minimal && _buttons.TryGetValue(Btn.Camera, out var cam)) cam.go.SetActive(true);
        }

        public bool Minimal => _minimal;

        /// <summary>Видна ли кнопка сейчас (автопрогон проверяет набор кнопок в режиме).</summary>
        public bool IsVisible(Btn b) => _buttons.TryGetValue(b, out var x) && x.go.activeInHierarchy;
        public bool ArrowsVisible => _arrows && _arrows.activeInHierarchy;

        /// <summary>Машина: слева стрелки ◀ ▶ вместо стика (если включено в «Управлении»), справа ГАЗ/ТОРМОЗ.</summary>
        public void SetPedals(bool pedals)
        {
            if (_pedals == pedals) return;
            _pedals = pedals;
            ApplyLeft();
        }

        void ApplyLeft()
        {
            bool arrows = _pedals && Feel.Controls.carArrows;
            if (_beatRing) _beatRing.gameObject.SetActive(!_minimal && !_pedals); // такт — только у ишака
            if (_floating) _floating.Floating = Feel.Controls.floatingStick;
            _stick.SetActive(!_minimal && !arrows);
            _arrows.SetActive(!_minimal && arrows);
        }

        /// <summary>Короткая надпись по центру (например «ИДЕАЛЬНО!»), гаснет сама.</summary>
        public void Flash(string text, Color color, float seconds = 0.9f)
        {
            _hint.text = text; _hint.color = color; _hintTimer = seconds;
        }

        /// <summary>Удар копыта (такт): кольцо вокруг кнопки рывка вспыхивает.</summary>
        public void Beat() => _beat = 1f;

        public void SetCarrots(float value, int max)
        {
            _carrotRow.gameObject.SetActive(max > 0 && !_minimal);
            while (_carrots.Count < max)
            {
                var img = Img(_carrotRow, "Carrot", _circle, new Color(1f, 0.55f, 0.1f));
                ((RectTransform)img.transform).sizeDelta = new Vector2(46, 46);
                _carrots.Add(img);
            }
            for (int i = 0; i < _carrots.Count; i++)
            {
                _carrots[i].gameObject.SetActive(i < max);
                float fill = Mathf.Clamp01(value - i);
                _carrots[i].color = fill >= 1f ? new Color(1f, 0.55f, 0.1f) : new Color(1f, 0.55f, 0.1f, 0.15f + 0.35f * fill);
            }
        }

        void Update()
        {
            _beat = Mathf.Max(0f, _beat - Time.unscaledDeltaTime * 5f);
            _beatRing.color = new Color(1f, 0.85f, 0.3f, 0.15f + 0.85f * _beat);
            _beatRing.transform.localScale = Vector3.one * (1f + 0.12f * _beat);
            if (_hintTimer > 0f)
            {
                _hintTimer -= Time.unscaledDeltaTime;
                var c = _hint.color; c.a = Mathf.Clamp01(_hintTimer * 3f); _hint.color = c;
            }
        }

        // ------------------------------------------------------------ UI

        void Build()
        {
            MakeSprites();
            var canvas = gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 100;
            var scaler = gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 1f;
            gameObject.AddComponent<GraphicRaycaster>();

            // зона обзора — правая половина (под кнопками)
            var look = Img(transform, "LookArea", null, new Color(0, 0, 0, 0));
            look.raycastTarget = true;
            Anchor(look.rectTransform, new Vector2(0.42f, 0), new Vector2(1, 0.85f), Vector2.zero, Vector2.zero);
            look.gameObject.AddComponent<LookForwarder>().Owner = this;
            _look = look.gameObject;

            // стик: прозрачная зона левого нижнего угла, кольцо — под пальцем (FloatingStick)
            var zone = Img(transform, "StickZone", null, new Color(0, 0, 0, 0));
            zone.raycastTarget = true;
            Anchor(zone.rectTransform, Vector2.zero, ControlSlots.StickZoneMax, Vector2.zero, Vector2.zero);
            var stickBase = Img(zone.transform, "StickBase", _ring, new Color(1, 1, 1, 0.55f));
            Place(stickBase.rectTransform, Vector2.zero, ControlSlots.StickHome, Vector2.one * ControlSlots.StickSize);
            var knob = Img(stickBase.transform, "Knob", _circle, new Color(1, 1, 1, 0.85f));
            knob.rectTransform.sizeDelta = new Vector2(130, 130);
            zone.gameObject.SetActive(false);
            _floating = zone.gameObject.AddComponent<FloatingStick>();
            _floating.Base = stickBase.rectTransform;
            _floating.Knob = knob.rectTransform;
            _floating.Floating = Feel.Controls.floatingStick;
            zone.gameObject.SetActive(true);
            _stick = zone.gameObject;

            // стрелки ◀ ▶ (машина) — пишут в крестовину виртуального геймпада
            var arrows = new GameObject("Arrows", typeof(RectTransform));
            arrows.transform.SetParent(transform, false);
            Anchor((RectTransform)arrows.transform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            Arrow(arrows.transform, "Left", ControlSlots.ArrowLeft, ControlSlots.PathLeft, 180f);
            Arrow(arrows.transform, "Right", ControlSlots.ArrowRight, ControlSlots.PathRight, 0f);
            _arrows = arrows;
            _arrows.SetActive(false);

            // кнопки справа — по слотам
            _beatRing = Img(transform, "BeatRing", _ring, new Color(1f, 0.85f, 0.3f, 0.2f));
            Place(_beatRing.rectTransform, new Vector2(1, 0), ControlSlots.Main, Vector2.one * (ControlSlots.MainSize + 50));
            _beatRing.raycastTarget = false;
            var orange = new Color(0.93f, 0.52f, 0.13f);
            MakeButton(Btn.Boost, "ПОДГОНЯТЬ", ControlSlots.PathMain, ControlSlots.Main, ControlSlots.MainSize, orange);
            MakeButton(Btn.Gas, "ГАЗ", ControlSlots.PathGas, ControlSlots.Main, ControlSlots.MainSize, new Color(0.25f, 0.62f, 0.3f));
            MakeButton(Btn.Brake, "ТОРМОЗ", ControlSlots.PathBrake, ControlSlots.Brake, ControlSlots.BrakeSize, new Color(0.78f, 0.26f, 0.22f));
            MakeButton(Btn.Horn, "ИА!", ControlSlots.PathShout, ControlSlots.Shout, ControlSlots.ShoutSize, new Color(0.25f, 0.55f, 0.65f));
            MakeButton(Btn.Drift, "ДРИФТ", ControlSlots.PathMain, ControlSlots.Extra, ControlSlots.ExtraSize, orange);
            MakeButton(Btn.Grab, "ВЗЯТЬ", ControlSlots.PathGrab, ControlSlots.Extra, ControlSlots.ExtraSize, new Color(0.55f, 0.4f, 0.25f));
            MakeButton(Btn.Mount, "СЕСТЬ", ControlSlots.PathExit, ControlSlots.Exit, ControlSlots.SmallSize, new Color(0.3f, 0.6f, 0.35f));
            MakeButton(Btn.Camera, "ВИД", ControlSlots.PathView, ControlSlots.View, ControlSlots.SmallSize, new Color(0.35f, 0.35f, 0.45f));
            foreach (var b in new[] { Btn.Gas, Btn.Brake, Btn.Drift }) _buttons[b].go.SetActive(false);

            // строка состояния, морковки, вспышка
            _status = Label(transform, "", 30, TextAnchor.UpperCenter);
            Anchor(_status.rectTransform, new Vector2(0.25f, 1), new Vector2(0.75f, 1), new Vector2(0, -150), new Vector2(0, -80));
            var row = new GameObject("Carrots", typeof(RectTransform), typeof(HorizontalLayoutGroup));
            row.transform.SetParent(transform, false);
            _carrotRow = (RectTransform)row.transform;
            Anchor(_carrotRow, new Vector2(0.4f, 1), new Vector2(0.6f, 1), new Vector2(0, -210), new Vector2(0, -155));
            var hl = row.GetComponent<HorizontalLayoutGroup>();
            hl.childAlignment = TextAnchor.MiddleCenter; hl.spacing = 12; hl.childControlWidth = hl.childControlHeight = false;
            _hint = Label(transform, "", 64, TextAnchor.MiddleCenter);
            _hint.fontStyle = FontStyle.Bold;
            Anchor(_hint.rectTransform, new Vector2(0.2f, 0.6f), new Vector2(0.8f, 0.75f), Vector2.zero, Vector2.zero);
            _hint.gameObject.AddComponent<Outline>().effectDistance = new Vector2(3, -3);
        }

        void MakeButton(Btn b, string text, string path, Vector2 pos, float size, Color color)
        {
            var img = Img(transform, b.ToString(), _circle, color);
            img.raycastTarget = true;
            Place(img.rectTransform, new Vector2(1, 0), pos, new Vector2(size, size));
            img.gameObject.SetActive(false);
            img.gameObject.AddComponent<OnScreenButton>().controlPath = path;
            img.gameObject.SetActive(true);
            var label = Label(img.transform, text, size > 200 ? 38 : size > 130 ? 28 : 21, TextAnchor.MiddleCenter);
            label.fontStyle = FontStyle.Bold;
            Anchor(label.rectTransform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            _buttons[b] = (img.gameObject, label);
        }

        void Arrow(Transform parent, string name, Vector2 pos, string path, float angle)
        {
            var img = Img(parent, name, _circle, new Color(0.2f, 0.2f, 0.25f, 0.55f));
            img.raycastTarget = true;
            Place(img.rectTransform, Vector2.zero, pos, Vector2.one * ControlSlots.ArrowSize);
            img.gameObject.SetActive(false);
            img.gameObject.AddComponent<OnScreenButton>().controlPath = path;
            img.gameObject.SetActive(true);
            var tri = Img(img.transform, "Tri", _arrow, Color.white);
            tri.rectTransform.sizeDelta = Vector2.one * ControlSlots.ArrowSize * 0.45f;
            tri.rectTransform.localRotation = Quaternion.Euler(0, 0, angle);
        }

        static void MakeSprites()
        {
            if (_circle) return;
            _circle = MakeDisc(1f);
            _ring = MakeDisc(0.82f);
            _arrow = MakeTriangle();
        }

        /// <summary>Треугольник остриём вправо (стрелка ▶), сглаженные края.</summary>
        static Sprite MakeTriangle()
        {
            const int n = 64;
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float u = (x + 0.5f) / n, v = (y + 0.5f) / n;
                    // ширина треугольника на высоте u: 1 у основания (u=0.1), 0 у острия (u=0.9)
                    float half = Mathf.Clamp01((0.9f - u) / 0.8f) * 0.5f;
                    float d = Mathf.Min(half - Mathf.Abs(v - 0.5f), u - 0.1f) * n;
                    px[y * n + x] = new Color32(255, 255, 255, (byte)(Mathf.Clamp01(d + 0.5f) * 255));
                }
            tex.SetPixels32(px);
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f), 100f);
        }

        static Sprite MakeDisc(float inner)
        {
            const int n = 128;
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[n * n];
            float r = n / 2f - 1f;
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(n / 2f, n / 2f));
                    float a = Mathf.Clamp01(r - d + 0.5f);
                    if (inner < 1f) a *= Mathf.Clamp01(d - r * inner + 0.5f);
                    px[y * n + x] = new Color32(255, 255, 255, (byte)(a * 255));
                }
            tex.SetPixels32(px);
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f), 100f);
        }

        Image Img(Transform parent, string name, Sprite sprite, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            var img = go.GetComponent<Image>();
            img.sprite = sprite; img.color = color; img.raycastTarget = false;
            return img;
        }

        Text Label(Transform parent, string text, int size, TextAnchor align)
        {
            var go = new GameObject("Text", typeof(RectTransform), typeof(Text));
            go.transform.SetParent(parent, false);
            var t = go.GetComponent<Text>();
            t.font = _font; t.fontSize = size; t.alignment = align; t.color = Color.white; t.text = text;
            t.raycastTarget = false; t.horizontalOverflow = HorizontalWrapMode.Overflow;
            return t;
        }

        static void Place(RectTransform rt, Vector2 anchor, Vector2 pos, Vector2 size)
        {
            rt.anchorMin = rt.anchorMax = anchor; rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = pos; rt.sizeDelta = size;
        }

        static void Anchor(RectTransform rt, Vector2 min, Vector2 max, Vector2 offMin, Vector2 offMax)
        {
            rt.anchorMin = min; rt.anchorMax = max; rt.offsetMin = offMin; rt.offsetMax = offMax;
        }

        /// <summary>Свайп по зоне обзора → владельцу.</summary>
        sealed class LookForwarder : MonoBehaviour, IDragHandler
        {
            public RideTouchControls Owner;
            public void OnDrag(PointerEventData e) => Owner.OnDrag(e);
        }
    }
}
