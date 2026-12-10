using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace Posht.Riding
{
    /// <summary>
    /// Кнопки салона на экране (строятся кодом, видны только в машине): фары, поворотники, аварийка, радио,
    /// станция, громкость, дворники, плафон. На Mac те же действия — клавиши (L, 1/2/3, M, N, B, K, I; T — сброс суточного).
    /// </summary>
    public sealed class CarCabinUi : MonoBehaviour
    {
        static CarCabinUi _inst;
        Font _font;
        Text _radioLabel, _headLabel;

        public static void Show(bool on)
        {
            if (on && !_inst)
            {
                var go = new GameObject("[CarCabinUi]");
                _inst = go.AddComponent<CarCabinUi>();
            }
            if (_inst) _inst.gameObject.SetActive(on);
        }

        void Awake()
        {
            _font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (!EventSystem.current) new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
            var canvas = gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 101;
            var scaler = gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 1f;
            gameObject.AddComponent<GraphicRaycaster>();

            // два ряда внизу по центру: между стиком (слева) и кнопками езды (справа)
            float x = -315f;
            _headLabel = Button("ФАРЫ", ref x, 104f, new Color(0.85f, 0.8f, 0.45f), c => c.CycleHead());
            Button("<", ref x, 104f, new Color(0.9f, 0.6f, 0.15f), c => c.SetBlinker(CarCabin.Blink.Left), 70f);
            Button("АВАР.", ref x, 104f, new Color(0.85f, 0.25f, 0.2f), c => c.SetBlinker(CarCabin.Blink.Hazard), 96f);
            Button(">", ref x, 104f, new Color(0.9f, 0.6f, 0.15f), c => c.SetBlinker(CarCabin.Blink.Right), 70f);
            Button("ДВОРН.", ref x, 104f, new Color(0.4f, 0.4f, 0.5f), c => c.ToggleWipers());
            Button("ПЛАФОН", ref x, 104f, new Color(0.4f, 0.4f, 0.5f), c => c.ToggleDome());
            x = -185f;
            _radioLabel = Button("РАДИО", ref x, 30f, new Color(0.3f, 0.55f, 0.6f), c => c.ToggleRadio());
            Button("СТАНЦ.", ref x, 30f, new Color(0.3f, 0.55f, 0.6f), c => c.NextStation());
            Button("ГРОМК.", ref x, 30f, new Color(0.3f, 0.55f, 0.6f), c => c.CycleVolume());
        }

        void Update()
        {
            var c = CarCabin.Active;
            if (!c) return;
            _headLabel.text = c.HeadMode switch { 1 => "БЛИЖН.", 2 => "ДАЛЬН.", _ => "ФАРЫ" };
            _radioLabel.text = c.RadioOn ? CarSounds.Stations[c.Station].Freq : "РАДИО";
        }

        Text Button(string text, ref float x, float y, Color color, System.Action<CarCabin> act, float w = 118f)
        {
            var go = new GameObject(text, typeof(RectTransform), typeof(Image), typeof(UnityEngine.UI.Button));
            go.transform.SetParent(transform, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0f);
            rt.pivot = new Vector2(0, 0);
            rt.anchoredPosition = new Vector2(x, y);
            rt.sizeDelta = new Vector2(w, 64f);
            x += w + 8f;
            var img = go.GetComponent<Image>();
            img.color = new Color(color.r, color.g, color.b, 0.82f);
            go.GetComponent<UnityEngine.UI.Button>().onClick.AddListener(() => { if (CarCabin.Active) act(CarCabin.Active); });
            var lg = new GameObject("Label", typeof(RectTransform), typeof(Text));
            lg.transform.SetParent(go.transform, false);
            var lrt = (RectTransform)lg.transform;
            lrt.anchorMin = Vector2.zero; lrt.anchorMax = Vector2.one; lrt.offsetMin = lrt.offsetMax = Vector2.zero;
            var t = lg.GetComponent<Text>();
            t.font = _font; t.fontSize = 24; t.fontStyle = FontStyle.Bold; t.alignment = TextAnchor.MiddleCenter;
            t.color = Color.white; t.text = text; t.raycastTarget = false;
            return t;
        }
    }
}
