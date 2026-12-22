using System;
using Posht.UI;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Posht.App
{
    /// <summary>Кирпичики экранов, собранных кодом (меню, лавка, фото), в общем виде <see cref="UiSkin"/>.</summary>
    static class Ui
    {
        public static Font Font => Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

        public static RectTransform Canvas(string name, int order, Transform parent = null)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            if (parent) go.transform.SetParent(parent, false);
            var c = go.GetComponent<Canvas>(); c.renderMode = RenderMode.ScreenSpaceOverlay; c.sortingOrder = order;
            var s = go.GetComponent<CanvasScaler>();
            s.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; s.referenceResolution = new Vector2(1920, 1080); s.matchWidthOrHeight = 0.5f;
            if (!EventSystem.current) new GameObject("EventSystem", typeof(EventSystem), typeof(UnityEngine.InputSystem.UI.InputSystemUIInputModule));
            return (RectTransform)go.transform;
        }

        public static RectTransform Rect(Transform parent, string name, Vector2 anchor, Vector2 pivot, Vector2 pos, Vector2 size)
        {
            var rt = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
            rt.SetParent(parent, false);
            rt.anchorMin = rt.anchorMax = anchor; rt.pivot = pivot; rt.anchoredPosition = pos; rt.sizeDelta = size;
            return rt;
        }

        public static RectTransform Fill(Transform parent, string name, Color color, bool block)
        {
            var rt = (RectTransform)new GameObject(name, typeof(RectTransform), typeof(Image)).transform;
            rt.SetParent(parent, false);
            rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one; rt.offsetMin = rt.offsetMax = Vector2.zero;
            var i = rt.GetComponent<Image>(); i.color = color; i.raycastTarget = block;
            return rt;
        }

        public static RectTransform Panel(Transform parent, string name, Vector2 anchor, Vector2 pivot, Vector2 pos, Vector2 size)
        {
            var rt = Rect(parent, name, anchor, pivot, pos, size);
            UiSkin.DressPanel(rt.gameObject.AddComponent<Image>());
            return rt;
        }

        public static Text Label(Transform parent, string text, int size, TextAnchor align, Color color, Vector2 anchor, Vector2 pivot, Vector2 pos, Vector2 box, bool bold = false)
        {
            var rt = Rect(parent, "Text", anchor, pivot, pos, box);
            var t = rt.gameObject.AddComponent<Text>();
            t.font = Font; t.fontSize = size; t.alignment = align; t.color = color; t.text = text; t.fontStyle = bold ? FontStyle.Bold : FontStyle.Normal;
            t.raycastTarget = false; t.horizontalOverflow = HorizontalWrapMode.Wrap; t.verticalOverflow = VerticalWrapMode.Overflow;
            var sh = rt.gameObject.AddComponent<Shadow>(); sh.effectDistance = new Vector2(2, -2); sh.effectColor = new Color(0, 0, 0, 0.6f);
            return t;
        }

        public static Button Button(Transform parent, string text, Color color, Action click, Vector2 anchor, Vector2 pivot, Vector2 pos, Vector2 size, int font = 30)
        {
            var rt = Rect(parent, "Btn_" + text, anchor, pivot, pos, size);
            var img = rt.gameObject.AddComponent<Image>();
            UiSkin.DressButton(img, color);
            var b = rt.gameObject.AddComponent<Button>(); b.targetGraphic = img;
            b.onClick.AddListener(() => { UiSound.Click(); click?.Invoke(); });
            var t = Label(rt, text, font, TextAnchor.MiddleCenter, Color.white, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, size - new Vector2(16, 6), true);
            t.resizeTextForBestFit = true; t.resizeTextMaxSize = font; t.resizeTextMinSize = 14;
            return b;
        }

        public static Slider Slider(Transform parent, float value, Action<float> changed, Vector2 anchor, Vector2 pivot, Vector2 pos, Vector2 size)
        {
            var rt = Rect(parent, "Slider", anchor, pivot, pos, size);
            var bg = Rect(rt, "Bg", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(size.x, 14)).gameObject.AddComponent<Image>();
            bg.color = new Color(1, 1, 1, 0.18f);
            var area = Rect(rt, "Area", Vector2.zero, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            area.anchorMin = new Vector2(0, 0.5f); area.anchorMax = new Vector2(1, 0.5f); area.offsetMin = new Vector2(0, -7); area.offsetMax = new Vector2(0, 7);
            var fill = Rect(area, "Fill", Vector2.zero, new Vector2(0, 0.5f), Vector2.zero, Vector2.zero);
            fill.gameObject.AddComponent<Image>().color = UiSkin.Gold;
            var hArea = Rect(rt, "Handles", Vector2.zero, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            hArea.anchorMin = Vector2.zero; hArea.anchorMax = Vector2.one; hArea.offsetMin = hArea.offsetMax = Vector2.zero;
            var handle = Rect(hArea, "Handle", new Vector2(0, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(46, 46));
            var hi = handle.gameObject.AddComponent<Image>(); hi.sprite = UiSkin.Coin;
            var s = rt.gameObject.AddComponent<Slider>();
            s.fillRect = fill; s.handleRect = handle; s.targetGraphic = hi; s.minValue = 0; s.maxValue = 1; s.value = value;
            handle.sizeDelta = new Vector2(46, 0);
            s.onValueChanged.AddListener(v => changed(v));
            return s;
        }
    }

    /// <summary>Щелчок кнопок и звон монет (синтез).</summary>
    static class UiSound
    {
        static AudioSource _src;
        static AudioClip _click;
        static AudioSource Src
        {
            get
            {
                if (_src) return _src;
                var go = new GameObject("[UiSound]"); UnityEngine.Object.DontDestroyOnLoad(go);
                _src = go.AddComponent<AudioSource>(); _src.spatialBlend = 0f; _src.ignoreListenerPause = true;
                return _src;
            }
        }
        public static void Click()
        {
            if (!_click)
            {
                const int n = 1800; var d = new float[n];
                for (int i = 0; i < n; i++) { float t = i / 22050f; d[i] = (Mathf.Sin(t * 6.283f * 620f) * 0.5f + Mathf.Sin(t * 6.283f * 1510f) * 0.25f) * Mathf.Exp(-t * 95f); }
                _click = AudioClip.Create("click", n, 1, 22050, false); _click.SetData(d, 0);
            }
            Src.PlayOneShot(_click, 0.5f);
        }
        public static void Coin(float pitch) { Src.pitch = pitch; Src.PlayOneShot(Posht.Riding.ProcAudio.Ding, 0.35f); }
        public static void Play(AudioClip c, float v) { Src.pitch = 1f; Src.PlayOneShot(c, v); }
    }
}
