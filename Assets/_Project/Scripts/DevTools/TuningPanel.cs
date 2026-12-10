using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace Posht.DevTools
{
    /// <summary>
    /// Панель ползунков «кайфа» прямо на телефоне: вкладки — зарегистрированные в TuningStore пресеты,
    /// строки — их поля. Открыть/закрыть: F1 или кнопка ⚙ в углу экрана (DevMenu → TuningPanel.Toggle()).
    /// Построена кодом (uGUI), живёт между сценами.
    /// </summary>
    public sealed class TuningPanel : MonoBehaviour
    {
        static TuningPanel _instance;
        GameObject _root;
        RectTransform _content, _tabs;
        Font _font;
        int _tab;
        readonly List<(TuningStore.Field f, Slider s, Text v)> _rows = new();

        public static bool IsOpen => _instance && _instance._root.activeSelf;

        public static void Toggle()
        {
            Ensure();
            _instance.SetOpen(!_instance._root.activeSelf);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Ensure()
        {
            if (_instance) return;
            var go = new GameObject("[TuningPanel]");
            DontDestroyOnLoad(go);
            _instance = go.AddComponent<TuningPanel>();
        }

        void Awake()
        {
            _font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            BuildUi();
            _root.SetActive(false);
            TuningStore.Changed += OnStoreChanged;
        }

        void OnDestroy() => TuningStore.Changed -= OnStoreChanged;

        void OnStoreChanged()
        {
            if (_root.activeSelf) Rebuild();
        }

        void Update()
        {
            var kb = Keyboard.current;
            if (kb != null && kb.f1Key.wasPressedThisFrame) Toggle();
            if (_root.activeSelf)
                foreach (var (f, s, v) in _rows)
                    if (!Mathf.Approximately(s.value, f.Get())) { s.SetValueWithoutNotify(f.Get()); v.text = Fmt(f); }
        }

        void SetOpen(bool open)
        {
            if (open) { EnsureEventSystem(); Rebuild(); }
            else TuningStore.Save();
            _root.SetActive(open);
        }

        static void EnsureEventSystem()
        {
            if (EventSystem.current) return;
            var es = new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
            DontDestroyOnLoad(es);
        }

        // ---------------------------------------------------------------- UI

        void BuildUi()
        {
            var canvasGo = new GameObject("Canvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvasGo.transform.SetParent(transform, false);
            var canvas = canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 32010;
            var scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 1f;

            _root = Panel(canvasGo.transform, "Root", new Color(0.05f, 0.06f, 0.08f, 0.88f));
            var rt = (RectTransform)_root.transform;
            rt.anchorMin = new Vector2(0.5f, 0f); rt.anchorMax = new Vector2(1f, 1f);
            rt.offsetMin = new Vector2(0, 16); rt.offsetMax = new Vector2(-16, -16);

            _tabs = (RectTransform)Panel(_root.transform, "Tabs", Color.clear).transform;
            Stretch(_tabs, new Vector2(0, 1), new Vector2(1, 1), new Vector2(12, -96), new Vector2(-12, -12));
            var hl = _tabs.gameObject.AddComponent<HorizontalLayoutGroup>();
            hl.spacing = 8; hl.childForceExpandHeight = true; hl.childForceExpandWidth = true;

            // прокручиваемый список
            var view = Panel(_root.transform, "View", new Color(0, 0, 0, 0.25f));
            var vrt = (RectTransform)view.transform;
            Stretch(vrt, Vector2.zero, Vector2.one, new Vector2(12, 96), new Vector2(-12, -108));
            view.AddComponent<RectMask2D>();
            var content = new GameObject("Content", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
            content.transform.SetParent(view.transform, false);
            _content = (RectTransform)content.transform;
            _content.anchorMin = new Vector2(0, 1); _content.anchorMax = new Vector2(1, 1); _content.pivot = new Vector2(0.5f, 1);
            _content.offsetMin = _content.offsetMax = Vector2.zero;
            var vl = content.GetComponent<VerticalLayoutGroup>();
            vl.spacing = 6; vl.padding = new RectOffset(12, 12, 8, 8);
            vl.childControlHeight = true; vl.childControlWidth = true; vl.childForceExpandHeight = false;
            content.GetComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            var scroll = view.AddComponent<ScrollRect>();
            scroll.content = _content; scroll.horizontal = false; scroll.viewport = vrt;
            scroll.movementType = ScrollRect.MovementType.Clamped; scroll.scrollSensitivity = 40;

            var bar = Panel(_root.transform, "Buttons", Color.clear);
            Stretch((RectTransform)bar.transform, Vector2.zero, new Vector2(1, 0), new Vector2(12, 12), new Vector2(-12, 84));
            var bl = bar.AddComponent<HorizontalLayoutGroup>();
            bl.spacing = 10; bl.childForceExpandWidth = true; bl.childForceExpandHeight = true;
            Button(bar.transform, "Сбросить вкладку", () => { TuningStore.Reset(_tab); Rebuild(); });
            Button(bar.transform, "Экспорт", () =>
            {
                var json = TuningStore.Export();
                GUIUtility.systemCopyBuffer = json;
                Debug.Log("[Tuning] export\n" + json);
            });
            Button(bar.transform, "Закрыть", () => SetOpen(false));
        }

        void Rebuild()
        {
            for (int i = _tabs.childCount - 1; i >= 0; i--) Destroy(_tabs.GetChild(i).gameObject);
            for (int i = _content.childCount - 1; i >= 0; i--) Destroy(_content.GetChild(i).gameObject);
            _rows.Clear();
            if (TuningStore.Count == 0)
            {
                Label(_content, "Пресетов нет: откройте «Лабораторию езды».", 30, 60);
                return;
            }
            _tab = Mathf.Clamp(_tab, 0, TuningStore.Count - 1);
            for (int i = 0; i < TuningStore.Count; i++)
            {
                int idx = i;
                var b = Button(_tabs, TuningStore.Title(i), () => { _tab = idx; Rebuild(); });
                b.GetComponent<Image>().color = i == _tab ? new Color(0.95f, 0.65f, 0.2f, 1f) : new Color(1, 1, 1, 0.15f);
            }
            string group = null;
            foreach (var f in TuningStore.Fields(_tab))
            {
                if (f.Group != group && !string.IsNullOrEmpty(f.Group))
                {
                    group = f.Group;
                    Label(_content, group, 30, 48).color = new Color(0.95f, 0.75f, 0.35f);
                }
                Row(f);
            }
        }

        void Row(TuningStore.Field f)
        {
            var row = new GameObject("Row", typeof(RectTransform), typeof(LayoutElement));
            row.transform.SetParent(_content, false);
            row.GetComponent<LayoutElement>().preferredHeight = 84;

            var label = Label(row.transform, f.Label, 26, 0);
            Stretch(label.rectTransform, new Vector2(0, 0.5f), new Vector2(0.78f, 1), Vector2.zero, Vector2.zero);
            var value = Label(row.transform, Fmt(f), 26, 0);
            value.alignment = TextAnchor.MiddleRight;
            Stretch(value.rectTransform, new Vector2(0.78f, 0.5f), new Vector2(1, 1), Vector2.zero, Vector2.zero);

            var slider = MakeSlider(row.transform);
            Stretch((RectTransform)slider.transform, Vector2.zero, new Vector2(1, 0.5f), new Vector2(0, 4), new Vector2(0, -4));
            slider.minValue = f.Min; slider.maxValue = f.Max;
            slider.wholeNumbers = f.IsInt || f.IsBool;
            slider.SetValueWithoutNotify(f.Get());
            slider.onValueChanged.AddListener(v => { f.Set(v); value.text = Fmt(f); });
            _rows.Add((f, slider, value));
        }

        static string Fmt(TuningStore.Field f) =>
            f.IsBool ? (f.Get() > 0.5f ? "вкл" : "выкл") : f.IsInt ? ((int)f.Get()).ToString() : f.Get().ToString("0.###");

        Slider MakeSlider(Transform parent)
        {
            var go = new GameObject("Slider", typeof(RectTransform), typeof(Slider));
            go.transform.SetParent(parent, false);
            var bg = Panel(go.transform, "Bg", new Color(1, 1, 1, 0.15f));
            Stretch((RectTransform)bg.transform, new Vector2(0, 0.35f), new Vector2(1, 0.65f), Vector2.zero, Vector2.zero);
            var area = new GameObject("Fill Area", typeof(RectTransform));
            area.transform.SetParent(go.transform, false);
            Stretch((RectTransform)area.transform, new Vector2(0, 0.35f), new Vector2(1, 0.65f), Vector2.zero, Vector2.zero);
            var fill = Panel(area.transform, "Fill", new Color(0.95f, 0.65f, 0.2f, 0.9f));
            Stretch((RectTransform)fill.transform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            var handleArea = new GameObject("Handle Area", typeof(RectTransform));
            handleArea.transform.SetParent(go.transform, false);
            Stretch((RectTransform)handleArea.transform, Vector2.zero, Vector2.one, new Vector2(18, 0), new Vector2(-18, 0));
            var handle = Panel(handleArea.transform, "Handle", Color.white);
            ((RectTransform)handle.transform).sizeDelta = new Vector2(36, 0);
            var s = go.GetComponent<Slider>();
            s.fillRect = (RectTransform)fill.transform;
            s.handleRect = (RectTransform)handle.transform;
            s.targetGraphic = handle.GetComponent<Image>();
            return s;
        }

        GameObject Button(Transform parent, string text, UnityEngine.Events.UnityAction onClick)
        {
            var go = Panel(parent, text, new Color(1, 1, 1, 0.15f));
            go.AddComponent<Button>().onClick.AddListener(onClick);
            var t = Label(go.transform, text, 26, 0);
            t.alignment = TextAnchor.MiddleCenter;
            Stretch(t.rectTransform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            return go;
        }

        Text Label(Transform parent, string text, int size, float height)
        {
            var go = new GameObject("Label", typeof(RectTransform), typeof(Text));
            go.transform.SetParent(parent, false);
            var t = go.GetComponent<Text>();
            t.font = _font; t.fontSize = size; t.color = Color.white; t.text = text;
            t.alignment = TextAnchor.MiddleLeft; t.raycastTarget = false;
            t.horizontalOverflow = HorizontalWrapMode.Wrap; t.verticalOverflow = VerticalWrapMode.Truncate;
            if (height > 0) go.AddComponent<LayoutElement>().preferredHeight = height;
            return t;
        }

        static GameObject Panel(Transform parent, string name, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            var img = go.GetComponent<Image>();
            img.color = color;
            img.raycastTarget = color.a > 0f;
            return go;
        }

        static void Stretch(RectTransform rt, Vector2 min, Vector2 max, Vector2 offMin, Vector2 offMax)
        {
            rt.anchorMin = min; rt.anchorMax = max; rt.offsetMin = offMin; rt.offsetMax = offMax;
        }
    }
}
