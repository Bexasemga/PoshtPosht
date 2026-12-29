using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace Posht.UI
{
    /// <summary>
    /// Реплики над головами прохожих и продавцов: строка по-узбекски + русская подпись (плейтест 15.12).
    /// Пул из нескольких баблов в канвасе HUD, каждый следует за своим Transform; дальше 28 м и за спиной — не видно.
    /// </summary>
    public sealed class WorldSpeech : MonoBehaviour
    {
        const int PoolSize = 5;
        const float MaxDistance = 28f;
        const float MaxWidth = 560f;

        sealed class Bubble
        {
            public RectTransform Root;
            public CanvasGroup Group;
            public Text Uz, Ru;
            public Transform Who;
            public float Until, Height;
            public bool Dirty;
            public LayoutElement UzSize, RuSize;
        }

        /// <summary>Кто-то сказал вслух: кто, текст по-узбекски, секунды. Слушает озвучка (App/PeopleSound).</summary>
        public static event System.Action<Transform, string, float> Said;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)] static void Forget() => Said = null;

        readonly List<Bubble> _pool = new();
        Camera _cam;
        RectTransform _canvas;
        Font _font;

        public static WorldSpeech Create(MobileHud hud, Camera cam)
        {
            var go = new GameObject("WorldSpeech", typeof(RectTransform));
            go.transform.SetParent(hud.transform, false);
            go.transform.SetAsFirstSibling(); // под кнопками и панелями
            var rt = (RectTransform)go.transform;
            rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one; rt.offsetMin = rt.offsetMax = Vector2.zero;
            var ws = go.AddComponent<WorldSpeech>();
            ws._cam = cam;
            ws._canvas = rt;
            ws._font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            for (int i = 0; i < PoolSize; i++) ws._pool.Add(ws.Make());
            return ws;
        }

        /// <summary>Сказать. Тот же говорящий — заменяет свою реплику; пул занят — вытесняется самая старая.</summary>
        public void Say(Transform who, string uz, string ru, float seconds = 3f, float height = 2.15f)
        {
            if (!who) return;
            Bubble b = null;
            foreach (var x in _pool) if (x.Who == who) { b = x; break; }
            if (b == null) foreach (var x in _pool) if (Time.time >= x.Until) { b = x; break; }
            if (b == null) { b = _pool[0]; foreach (var x in _pool) if (x.Until < b.Until) b = x; }
            b.Who = who; b.Until = Time.time + seconds; b.Height = height;
            Said?.Invoke(who, uz, seconds);
            who.GetComponentInChildren<Posht.Core.ISpeaker>()?.Speak(seconds * 0.8f);
            b.Uz.text = uz;
            b.Ru.text = ru;
            b.Ru.gameObject.SetActive(!string.IsNullOrEmpty(ru));
            // ширина строк — по самому длинному тексту, но не шире MaxWidth (дальше перенос): фон всегда больше текста
            b.UzSize.preferredWidth = Mathf.Min(MaxWidth, b.Uz.preferredWidth + 6f);
            b.RuSize.preferredWidth = Mathf.Min(MaxWidth, b.Ru.preferredWidth + 6f);
            b.Dirty = true;
        }

        public bool IsSaying(Transform who)
        {
            foreach (var x in _pool) if (x.Who == who && Time.time < x.Until) return true;
            return false;
        }

        void LateUpdate()
        {
            if (!_cam) return;
            foreach (var b in _pool)
            {
                bool show = b.Who && Time.time < b.Until && b.Who.gameObject.activeInHierarchy;
                Vector3 sp = default;
                if (show)
                {
                    var wp = b.Who.position + Vector3.up * b.Height;
                    sp = _cam.WorldToScreenPoint(wp);
                    show = sp.z > 0.5f && sp.z < MaxDistance;
                }
                b.Root.gameObject.SetActive(show);
                if (!show) continue;
                if (b.Dirty) { b.Dirty = false; LayoutRebuilder.ForceRebuildLayoutImmediate(b.Root); }
                RectTransformUtility.ScreenPointToLocalPointInRectangle(_canvas, sp, null, out var local);
                b.Root.anchoredPosition = local;
                float left = b.Until - Time.time;
                b.Group.alpha = Mathf.Clamp01(left * 3f) * Mathf.Lerp(1f, 0.75f, sp.z / MaxDistance);
                b.Root.localScale = Vector3.one * Mathf.Lerp(1f, 0.7f, sp.z / MaxDistance);
            }
        }

        Bubble Make()
        {
            var go = new GameObject("Bubble", typeof(RectTransform), typeof(Image), typeof(CanvasGroup),
                                    typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
            go.transform.SetParent(transform, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0f);
            var img = go.GetComponent<Image>();
            img.color = new Color(0.99f, 0.96f, 0.88f, 0.92f);
            img.raycastTarget = false;
            var lg = go.GetComponent<VerticalLayoutGroup>();
            lg.padding = new RectOffset(20, 20, 10, 10);
            lg.childAlignment = TextAnchor.MiddleCenter;
            lg.childControlWidth = lg.childControlHeight = true;
            lg.childForceExpandWidth = lg.childForceExpandHeight = false;
            var fit = go.GetComponent<ContentSizeFitter>();
            fit.horizontalFit = fit.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            var g = go.GetComponent<CanvasGroup>();
            g.blocksRaycasts = g.interactable = false;
            var b = new Bubble
            {
                Root = rt, Group = g,
                Uz = Line(go.transform, 36, FontStyle.Bold, new Color(0.22f, 0.12f, 0.05f)),
                Ru = Line(go.transform, 27, FontStyle.Italic, new Color(0.35f, 0.3f, 0.25f)),
            };
            b.UzSize = b.Uz.gameObject.AddComponent<LayoutElement>();
            b.RuSize = b.Ru.gameObject.AddComponent<LayoutElement>();
            go.SetActive(false);
            return b;
        }

        Text Line(Transform parent, int size, FontStyle style, Color color)
        {
            var go = new GameObject("Line", typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var t = go.AddComponent<Text>();
            t.font = _font; t.fontSize = size; t.fontStyle = style; t.color = color;
            t.alignment = TextAnchor.MiddleCenter;
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            t.raycastTarget = false;
            return t;
        }
    }
}
