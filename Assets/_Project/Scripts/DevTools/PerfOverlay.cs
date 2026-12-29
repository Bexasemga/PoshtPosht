using System.Text;
using Posht.Core;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Posht.DevTools
{
    /// <summary>
    /// Панель производительности поверх игры (Фаза 1): FPS, кадр (средний/худший), CPU/GPU, draw calls, треугольники,
    /// тени, мусор GC за кадр и число сборок, активные Rigidbody, профиль графики.
    /// Включение: <b>F4</b> или <b>касание тремя пальцами</b>. Выбор запоминается. В Development-сборке включена сразу.
    /// Обновляет текст 4 раза в секунду и не мусорит в кадре (StringBuilder переиспользуется).
    /// </summary>
    public sealed class PerfOverlay : MonoBehaviour
    {
        const string PrefsKey = "posht.perf.overlay";
        /// <summary>Имя профиля графики (выставляет App-слой; DevTools не знает про Posht.Graphics).</summary>
        public static System.Func<string> TierName;

        PerfStats _stats;
        Text _text;
        GameObject _panel;
        readonly StringBuilder _sb = new(256);
        float _nextText, _nextBodies;
        int _bodies, _awakeBodies, _gcStart, _gcLast;
        float _gcPerSec, _gcRateFrom, _nextGcRate;
        bool _touchLatch;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (FindAnyObjectByType<PerfOverlay>()) return;
            var go = new GameObject("[PerfOverlay]");
            DontDestroyOnLoad(go);
            go.AddComponent<PerfOverlay>();
        }

        void Awake()
        {
            _stats = new PerfStats();
            _gcStart = _gcLast = System.GC.CollectionCount(0);
            BuildUi();
            bool show = GamePrefs.HasKey(PrefsKey) ? GamePrefs.GetInt(PrefsKey) == 1 : Debug.isDebugBuild && !Application.isEditor;
            _panel.SetActive(show);
        }

        void OnDestroy() => _stats?.Dispose();

        void BuildUi()
        {
            var canvasGo = new GameObject("Canvas", typeof(Canvas), typeof(CanvasScaler));
            canvasGo.transform.SetParent(transform, false);
            var canvas = canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 32000;
            var scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 1f;

            _panel = new GameObject("Panel", typeof(RectTransform), typeof(Image));
            _panel.transform.SetParent(canvasGo.transform, false);
            var rt = (RectTransform)_panel.transform;
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0, 1);
            rt.anchoredPosition = new Vector2(12, -12);
            rt.sizeDelta = new Vector2(430, 300);
            var img = _panel.GetComponent<Image>();
            img.color = new Color(0, 0, 0, 0.6f);
            img.raycastTarget = false;

            var textGo = new GameObject("Text", typeof(RectTransform), typeof(Text));
            textGo.transform.SetParent(_panel.transform, false);
            var trt = (RectTransform)textGo.transform;
            trt.anchorMin = Vector2.zero; trt.anchorMax = Vector2.one;
            trt.offsetMin = new Vector2(12, 8); trt.offsetMax = new Vector2(-12, -8);
            _text = textGo.GetComponent<Text>();
            _text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            _text.fontSize = 24;
            _text.color = Color.white;
            _text.raycastTarget = false;
            _text.horizontalOverflow = HorizontalWrapMode.Overflow;
            _text.verticalOverflow = VerticalWrapMode.Overflow;
        }

        void Update()
        {
            _stats.Tick(Time.unscaledDeltaTime);
            if (TogglePressed()) SetVisible(!_panel.activeSelf);
            if (!_panel.activeSelf) return;

            float now = Time.unscaledTime;
            if (now >= _nextBodies)
            {
                _nextBodies = now + 1f;
                var rbs = FindObjectsByType<Rigidbody>();
                _bodies = rbs.Length; _awakeBodies = 0;
                foreach (var rb in rbs) if (!rb.isKinematic && !rb.IsSleeping()) _awakeBodies++;
            }
            if (now < _nextText) return;
            _nextText = now + 0.25f;

            _stats.FrameMs(out float avg, out float worst);
            _sb.Clear();
            _sb.Append("FPS ").Append(avg > 0 ? Mathf.RoundToInt(1000f / avg) : 0)
               .Append("   кадр ").Append(avg.ToString("0.0")).Append(" мс  (худший ").Append(worst.ToString("0.0")).Append(")\n");
            _sb.Append("CPU ").Append(_stats.CpuMainMs.ToString("0.0")).Append(" / рендер ").Append(_stats.CpuRenderMs.ToString("0.0"))
               .Append("   GPU ").Append(_stats.GpuMs > 0 ? _stats.GpuMs.ToString("0.0") : "н/д").Append(" мс   цель ")
               .Append(Application.targetFrameRate).Append("\n");
            if (_stats.RenderCountersAvailable)
            {
                _sb.Append("Draw calls ").Append(_stats.DrawCalls).Append("   SetPass ").Append(_stats.SetPass).Append('\n');
                _sb.Append("Треуг. ").Append((_stats.Triangles / 1000f).ToString("0")).Append("k   тени ").Append(_stats.ShadowCasters).Append('\n');
            }
            else _sb.Append("Draw calls: счётчик недоступен\n");
            int gcNow = System.GC.CollectionCount(0);
            if (now >= _nextGcRate) { _gcPerSec = (gcNow - _gcLast) / Mathf.Max(0.001f, now - _gcRateFrom); _gcLast = gcNow; _gcRateFrom = now; _nextGcRate = now + 2f; }
            _sb.Append("GC ");
            if (PerfStats.DevCountersAvailable) _sb.Append((_stats.GcBytesThisFrame / 1024f).ToString("0.0")).Append(" КБ/кадр   ");
            _sb.Append("сборок ").Append(_gcPerSec.ToString("0.0")).Append("/с (всего ").Append(gcNow - _gcStart).Append(")\n");
            _sb.Append("Rigidbody ").Append(_bodies).Append(" (не спят ").Append(_awakeBodies).Append(")\n");
            _sb.Append("Профиль ").Append(TierName != null ? TierName() : "?").Append("   ")
               .Append(Screen.width).Append('×').Append(Screen.height);
            _text.text = _sb.ToString();
        }

        bool TogglePressed()
        {
            var kb = Keyboard.current;
            if (kb != null && kb.f4Key.wasPressedThisFrame) return true;
            int touches = 0;
            var ts = Touchscreen.current;
            if (ts != null)
            {
                foreach (var t in ts.touches) if (t.press.isPressed) touches++;
                if (touches >= 3 && !_touchLatch) { _touchLatch = true; return true; }
                if (touches == 0) _touchLatch = false;
            }
            return false;
        }

        void SetVisible(bool v)
        {
            _panel.SetActive(v);
            GamePrefs.SetInt(PrefsKey, v ? 1 : 0);
            GamePrefs.Save();
        }
    }
}
