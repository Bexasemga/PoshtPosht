using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Posht.DevTools
{
    /// <summary>
    /// Маленькие кнопки сверху по центру во всех сценах: «⚙ Настройки» (панель ползунков ощущений)
    /// и переход «Полигон» ↔ «Базар». Нужны продюсеру на телефоне — без клавиатуры.
    /// </summary>
    public sealed class DevMenu : MonoBehaviour
    {
        public const string LabScene = "RidingLab";
        public const string BazaarScene = "Chorsu";
        static DevMenu _instance;
        Text _sceneLabel, _tune;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Create()
        {
            if (_instance) return;
            var go = new GameObject("[DevMenu]");
            DontDestroyOnLoad(go);
            _instance = go.AddComponent<DevMenu>();
        }

        void Awake()
        {
            var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            var canvas = gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 31000;
            var scaler = gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 1f;
            gameObject.AddComponent<GraphicRaycaster>();
            _tune = Button(font, "⚙ Настройки", new Vector2(-130, -40), TuningPanel.Toggle);
            _sceneLabel = Button(font, "", new Vector2(130, -40), SwitchScene);
            SceneManager.activeSceneChanged += (_, _) => Refresh();
            Refresh();
        }

        void Refresh()
        {
            // на базаре эти кнопки не нужны: ползунки и полигон — в настройках меню паузы (App/GameMenu)
            bool lab = SceneManager.GetActiveScene().name == LabScene;
            _tune.transform.parent.gameObject.SetActive(lab);
            _sceneLabel.text = lab ? "← Базар" : "Полигон →";
            _sceneLabel.transform.parent.gameObject.SetActive(lab && Application.CanStreamedLevelBeLoaded(BazaarScene));
        }

        static void SwitchScene()
        {
            bool lab = SceneManager.GetActiveScene().name == LabScene;
            SceneManager.LoadScene(lab ? BazaarScene : LabScene);
        }

        Text Button(Font font, string text, Vector2 pos, UnityEngine.Events.UnityAction onClick)
        {
            var go = new GameObject(text, typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(transform, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 1f);
            rt.anchoredPosition = pos;
            rt.sizeDelta = new Vector2(240, 56);
            go.GetComponent<Image>().color = new Color(0, 0, 0, 0.45f);
            go.GetComponent<Button>().onClick.AddListener(() =>
            {
                if (!EventSystem.current) new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
                onClick();
            });
            var t = new GameObject("Text", typeof(RectTransform), typeof(Text)).GetComponent<Text>();
            t.transform.SetParent(go.transform, false);
            var trt = t.rectTransform;
            trt.anchorMin = Vector2.zero; trt.anchorMax = Vector2.one; trt.offsetMin = trt.offsetMax = Vector2.zero;
            t.font = font; t.fontSize = 26; t.color = Color.white; t.alignment = TextAnchor.MiddleCenter; t.text = text;
            t.raycastTarget = false;
            return t;
        }

        void Update()
        {
            // нет EventSystem — кнопки не нажимаются; создаём, если сцена своего не принесла
            if (!EventSystem.current) new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
        }
    }
}
