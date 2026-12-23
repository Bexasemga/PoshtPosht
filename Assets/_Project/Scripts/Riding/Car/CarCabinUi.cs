using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;
using Posht.UI;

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

            // один низкий ряд у нижнего края, между стиком и кнопками езды: приборы, руль и дорога остаются открытыми
            float x = -377f;
            var amber = new Color(0.9f, 0.6f, 0.15f); var grey = new Color(0.55f, 0.57f, 0.68f); var teal = new Color(0.3f, 0.65f, 0.7f);
            _headLabel = Button("ФАРЫ", ref x, new Color(0.9f, 0.84f, 0.5f), c => c.CycleHead());
            Button("<", ref x, amber, c => c.SetBlinker(CarCabin.Blink.Left), 50f);
            Button("АВАР.", ref x, new Color(0.9f, 0.3f, 0.24f), c => c.SetBlinker(CarCabin.Blink.Hazard));
            Button(">", ref x, amber, c => c.SetBlinker(CarCabin.Blink.Right), 50f);
            Button("ДВОРН.", ref x, grey, c => c.ToggleWipers());
            Button("ПЛАФОН", ref x, grey, c => c.ToggleDome(), 96f);
            _radioLabel = Button("РАДИО", ref x, teal, c => c.ToggleRadio());
            Button("СТАНЦ.", ref x, teal, c => c.NextStation());
            Button("ГРОМК.", ref x, teal, c => c.CycleVolume());
        }

        void Update()
        {
            var c = CarCabin.Active;
            if (!c) return;
            _headLabel.text = c.HeadMode switch { 1 => "БЛИЖН.", 2 => "ДАЛЬН.", _ => "ФАРЫ" };
            _radioLabel.text = c.RadioOn ? CarSounds.Stations[c.Station].Freq : "РАДИО";
        }

        Text Button(string text, ref float x, Color color, System.Action<CarCabin> act, float w = 84f)
        {
            var go = new GameObject(text, typeof(RectTransform), typeof(Image), typeof(UnityEngine.UI.Button));
            go.transform.SetParent(transform, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0f);
            rt.pivot = new Vector2(0, 0);
            rt.anchoredPosition = new Vector2(x, 12f);
            rt.sizeDelta = new Vector2(w, 50f);
            x += w + 6f;
            var img = go.GetComponent<Image>();
            var fill = Color.Lerp(UiSkin.Ink, color, 0.3f); fill.a = 0.8f;
            UiSkin.DressButton(img, fill);
            go.GetComponent<UnityEngine.UI.Button>().onClick.AddListener(() => { if (CarCabin.Active) act(CarCabin.Active); });
            var lg = new GameObject("Label", typeof(RectTransform), typeof(Text));
            lg.transform.SetParent(go.transform, false);
            var lrt = (RectTransform)lg.transform;
            lrt.anchorMin = Vector2.zero; lrt.anchorMax = Vector2.one; lrt.offsetMin = lrt.offsetMax = Vector2.zero;
            var t = lg.GetComponent<Text>();
            t.font = _font; t.fontSize = 18; t.fontStyle = FontStyle.Bold; t.alignment = TextAnchor.MiddleCenter;
            t.color = Color.Lerp(UiSkin.Cream, color, 0.35f); t.text = text; t.raycastTarget = false;
            return t;
        }
    }
}
