using System;
using System.Collections.Generic;
using Posht.Core.Events;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Posht.UI
{
    /// <summary>
    /// Мобильный HUD: экранный стик и кнопки (эмулируют геймпад через OnScreenStick/OnScreenButton),
    /// зона свайпа камеры, тосты-подсказки и облачко «Пошт-пошт!» над головой игрока.
    /// F1 — скрыть/показать экранные контролы, H — подсказка клавиш.
    /// Этап 8: мини-карта, игровые часы (с 07:35), время суток, сеть, счётчик дынь в инвентаре.
    /// </summary>
    public sealed class MobileHud : MonoBehaviour
    {
        [SerializeField] GameObject controlsRoot;
        [Tooltip("Плавающий стик (ControlSlots) — режим «под пальцем» включает App по настройке «Управление»")]
        [SerializeField] FloatingStick stick;
        [Tooltip("Подпись контекстной ГЛАВНОЙ кнопки (ВЗЯТЬ / ПОЛОЖИТЬ / ТАЧКА / СЕСТЬ …)")]
        [SerializeField] GameButton actionButton;
        [SerializeField] Text toast;
        [SerializeField] GameObject keyboardHint;
        [SerializeField] RectTransform bubble;
        [SerializeField] Text bubbleText;
        [SerializeField] float toastSeconds = 1.8f;
        [Header("Этап 8: информационные блоки")]
        [SerializeField] HudMiniMap miniMap;
        [SerializeField] Text mapClock;
        [SerializeField] Text barClock;
        [SerializeField] Text barPhase;
        [SerializeField] Text barNetwork;
        [SerializeField] Image barNetworkIcon;
        [Tooltip("Касание инфо-строки (сеть) — смена графического профиля (на телефоне нет F6).")]
        [SerializeField] Button graphicsButton;

        /// <summary>Игрок коснулся переключателя графики в инфо-строке.</summary>
        public event Action GraphicsTapped;
        [SerializeField] Text melonCount;
        [SerializeField] Image melonIcon;
        [SerializeField] float keyboardHintSeconds = 15f;
        [Tooltip("Игровых минут за реальную секунду. 0.5 — световой день 06:30–19:50 за ~27 минут игры (солнце идёт по часам, DayCycle)")]
        [SerializeField] float gameMinutesPerSecond = 0.5f;

        /// <summary>Старт игрового дня — 07:35 (бриф: утро).</summary>
        public const float StartMinutes = 7 * 60 + 35;

        readonly List<IDisposable> _subs = new();
        float _toastUntil, _bubbleUntil;
        Transform _bubbleAnchor;
        Camera _camera;
        Func<int> _melons;
        float _startTime, _nextSlowUpdate;
        int _shownMinute = -1, _shownMelons = -1;
        bool _hintAutoHidden;
        NetworkReachability _shownNet = (NetworkReachability)(-1);

        /// <summary>Игровое время в минутах от полуночи.</summary>
        public float GameMinutes
        {
            get
            {
                // после ночи (22:30) — снова утро 06:30: игровой день идёт по кругу
                float m = StartMinutes - DayStart + (Time.time - _startTime) * gameMinutesPerSecond;
                return DayStart + Mathf.Repeat(m, DayEnd - DayStart);
            }
        }

        public const float DayStart = 6 * 60 + 30, DayEnd = 22 * 60 + 30;

        /// <summary>Перевести часы (отладка F9, автопрогон): дальше время идёт обычным ходом.</summary>
        public void SetGameMinutes(float minutes)
        {
            float m = Mathf.Clamp(minutes, DayStart, DayEnd - 1f);
            _startTime = Time.time - (m - StartMinutes) / Mathf.Max(gameMinutesPerSecond, 1e-4f);
        }

        void OnGraphicsTapped() => GraphicsTapped?.Invoke();


        /// <summary>Подпись контекстной ГЛАВНОЙ кнопки; null — по умолчанию «ДЕЙСТВИЕ».</summary>
        public void SetActionLabel(string text) => SetAction(text, GameIcon.Action, false);

        /// <summary>Контекстная ГЛАВНАЯ: надпись, иконка и «нельзя» (серая, но объясняет почему).</summary>
        public void SetAction(string text, GameIcon icon, bool blocked)
        {
            text ??= "ДЕЙСТВИЕ";
            _actionText = text; _actionBlocked = blocked;
            RefreshKeyPrompt();
            if (!actionButton) return;
            actionButton.SetLabel(text);
            actionButton.SetIcon(icon);
            actionButton.SetDimmed(blocked);
            actionButton.SetIdle(!blocked && text == "ДЕЙСТВИЕ");
        }

        /// <summary>Метка цели заказа на мини-карте (null — убрать).</summary>
        public void SetMapTarget(Vector3? world) { if (miniMap) miniMap.SetTarget(world); }
        /// <summary>Значок места на мини-карте (виден, пока место рядом).</summary>
        public void AddMapPlace(Vector3 world, GameIcon icon, Color color) { if (miniMap) miniMap.AddPlace(world, icon, color); }
        /// <summary>Мини-карта нарисована только для базара: в парке у второй станции её нет.</summary>
        public void ShowMap(bool on) { if (miniMap) miniMap.gameObject.SetActive(on); }
        public int MapPlacesShown => miniMap ? miniMap.PlacesShown : 0;

        public string ActionLabel => actionButton ? actionButton.Caption : null;

        CanvasGroup _shout;
        /// <summary>Пока раскрыта карточка заказа, «ПОШТ!» под ней не видна и не нажимается.</summary>
        public void ShowShout(bool on)
        {
            if (!_shout)
            {
                var t = controlsRoot ? controlsRoot.transform.Find("Btn_Posht") : null;
                if (!t) return;
                _shout = t.gameObject.AddComponent<CanvasGroup>();
            }
            _shout.alpha = on ? 1f : 0f; _shout.blocksRaycasts = on;
        }

        /// <summary>Стик под пальцем (true) или на месте (false).</summary>
        public void SetFloatingStick(bool floating)
        {
            if (stick) stick.Floating = floating;
        }

        public void Init(EventBus events, Transform playerHead, Camera camera, Transform player = null, Func<int> melonsInCart = null)
        {
            _melons = melonsInCart;
            if (graphicsButton)
            {
                graphicsButton.onClick.RemoveListener(OnGraphicsTapped);
                graphicsButton.onClick.AddListener(OnGraphicsTapped);
            }
            _startTime = Time.time;
            if (miniMap && player) miniMap.Init(player);
            foreach (var s in _subs) s.Dispose();
            _subs.Clear();
            _bubbleAnchor = playerHead;
            _camera = camera;
            _subs.Add(events.Subscribe<HintMessage>(e => ShowToast(e.Text)));
            _subs.Add(events.Subscribe<PoshtShouted>(e => { if (e.Voice) ShowBubble("Пошт-пошт!", 1.2f); }));
            _subs.Add(events.Subscribe<CargoSpilled>(_ => ShowToast("Ой! Товар упал — подбери (кнопка ВЗЯТЬ)")));
            _subs.Add(events.Subscribe<CartHarnessChanged>(e => { if (!e.BrokeAway) ShowToast(e.Harnessed ? "Впрягся в тачку" : "Отпустил тачку"); }));
        }

        void Awake()
        {
            // EventSystem создаём в рантайме: без назначенных действий модуль сам возьмёт DefaultInputActions для UI.
            if (UnityEngine.EventSystems.EventSystem.current == null)
                new GameObject("EventSystem", typeof(UnityEngine.EventSystems.EventSystem),
                    typeof(UnityEngine.InputSystem.UI.InputSystemUIInputModule));
        }

        void Start()
        {
            bool touch = TouchUi.Enabled;
            // длинная строка клавиш больше не висит поверх купола: её заменило обучение первой минуты (H — показать)
            if (keyboardHint) keyboardHint.SetActive(false);
            ApplyTouchUi();
            TouchUi.Changed += ApplyTouchUi;
            if (toast) toast.text = "";
            if (bubble) bubble.gameObject.SetActive(false);
        }

        Text _keyPrompt;
        string _actionText = "ДЕЙСТВИЕ";
        bool _actionBlocked;

        /// <summary>На ПК экранных кнопок нет — контекстное действие подписано у прицела: «[F] ВЗЯТЬ».</summary>
        void ApplyTouchUi()
        {
            bool touch = TouchUi.Enabled;
            if (controlsRoot) controlsRoot.SetActive(touch);
            if (!touch && !_keyPrompt)
            {
                var go = new GameObject("KeyPrompt", typeof(RectTransform));
                go.transform.SetParent(transform, false);
                _keyPrompt = go.AddComponent<Text>();
                _keyPrompt.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                _keyPrompt.fontSize = 34; _keyPrompt.fontStyle = FontStyle.Bold;
                _keyPrompt.alignment = TextAnchor.MiddleCenter;
                _keyPrompt.raycastTarget = false;
                go.AddComponent<Outline>().effectDistance = new Vector2(2, -2);
                var rt = (RectTransform)go.transform;
                rt.anchorMin = new Vector2(0.3f, 0.2f); rt.anchorMax = new Vector2(0.7f, 0.27f);
                rt.offsetMin = rt.offsetMax = Vector2.zero;
            }
            if (_keyPrompt) _keyPrompt.gameObject.SetActive(!touch);
            RefreshKeyPrompt();
        }

        void RefreshKeyPrompt()
        {
            if (!_keyPrompt || !_keyPrompt.gameObject.activeSelf) return;
            bool none = string.IsNullOrEmpty(_actionText) || _actionText == "ДЕЙСТВИЕ";
            _keyPrompt.text = none ? "" : $"[F]  {_actionText}";
            _keyPrompt.color = _actionBlocked ? new Color(1f, 1f, 1f, 0.55f) : new Color(1f, 0.93f, 0.7f);
        }

        void OnDestroy()
        {
            TouchUi.Changed -= ApplyTouchUi;
            foreach (var s in _subs) s.Dispose();
        }

        void Update()
        {
            TouchUi.Poll();
            var kb = Keyboard.current;
            if (kb != null && kb.f1Key.wasPressedThisFrame && controlsRoot)
                controlsRoot.SetActive(!controlsRoot.activeSelf);
            if (kb != null && kb.hKey.wasPressedThisFrame && keyboardHint)
                keyboardHint.SetActive(!keyboardHint.activeSelf);
            if (!_hintAutoHidden && Time.time - _startTime > keyboardHintSeconds)
            {
                _hintAutoHidden = true;
                if (keyboardHint) keyboardHint.SetActive(false);
            }
            if (toast && toast.text.Length > 0 && Time.unscaledTime > _toastUntil)
                toast.text = "";
            if (Time.unscaledTime >= _nextSlowUpdate)
            {
                _nextSlowUpdate = Time.unscaledTime + 0.25f;
                RefreshInfo();
            }
        }

        void RefreshInfo()
        {
            int minute = Mathf.FloorToInt(GameMinutes) % (24 * 60);
            if (minute != _shownMinute)
            {
                _shownMinute = minute;
                string hhmm = $"{minute / 60:00}:{minute % 60:00}";
                if (mapClock) mapClock.text = hhmm;
                if (barClock) barClock.text = hhmm;
                if (barPhase) barPhase.text = PhaseName(minute);
            }
            var net = Application.internetReachability;
            if (net != _shownNet)
            {
                _shownNet = net;
                if (barNetwork) barNetwork.text = net switch
                {
                    NetworkReachability.ReachableViaLocalAreaNetwork => "Wi-Fi",
                    NetworkReachability.ReachableViaCarrierDataNetwork => "Моб. сеть",
                    _ => "Офлайн",
                };
                if (barNetworkIcon) barNetworkIcon.color = net == NetworkReachability.NotReachable
                    ? new Color(1, 1, 1, 0.35f) : new Color(0.55f, 0.85f, 0.5f, 1f);
            }
            if (_melons != null)
            {
                int n = _melons();
                if (n != _shownMelons)
                {
                    _shownMelons = n;
                    if (melonCount) melonCount.text = n.ToString();
                    if (melonIcon) melonIcon.color = new Color(1, 1, 1, n > 0 ? 1f : 0.35f);
                }
            }
        }

        public static string PhaseName(int minuteOfDay) => minuteOfDay switch
        {
            < 5 * 60 => "Ночь",
            < 11 * 60 => "Утро",
            < 17 * 60 => "День",
            < 21 * 60 => "Вечер",
            _ => "Ночь",
        };

        void LateUpdate()
        {
            if (!bubble || !bubble.gameObject.activeSelf) return;
            if (Time.unscaledTime > _bubbleUntil || !_bubbleAnchor || !_camera) { bubble.gameObject.SetActive(false); return; }
            var sp = _camera.WorldToScreenPoint(_bubbleAnchor.position + Vector3.up * 0.6f);
            if (sp.z < 0) { bubble.gameObject.SetActive(false); return; }
            bubble.position = sp;
            float t = 1f - (_bubbleUntil - Time.unscaledTime) / 1.2f;
            bubble.localScale = Vector3.one * (t < 0.15f ? Mathf.Lerp(0.6f, 1.1f, t / 0.15f) : 1f); // «поп»
        }

        public void ShowToast(string text)
        {
            if (!toast) return;
            toast.text = text;
            _toastUntil = Time.unscaledTime + toastSeconds;
        }

        public void ShowBubble(string text, float seconds)
        {
            if (!bubble) return;
            bubbleText.text = text;
            bubble.gameObject.SetActive(true);                                     // ширину текста считаем уже на включённом холсте
            // фон — по тексту: «Пошт-пошт!» и длинная фраза прохожему раньше делили одну ширину 300, и фраза вылезала за край
            const float max = 640f;
            bubbleText.horizontalOverflow = HorizontalWrapMode.Overflow;
            float w = bubbleText.preferredWidth;
            bubbleText.horizontalOverflow = HorizontalWrapMode.Wrap;
            int lines = Mathf.CeilToInt(w / max);
            bubble.sizeDelta = new Vector2(Mathf.Max(300f, Mathf.Min(w, max) + 64f), 90f + (lines - 1) * 46f);
            _bubbleUntil = Time.unscaledTime + seconds;
        }
    }
}
