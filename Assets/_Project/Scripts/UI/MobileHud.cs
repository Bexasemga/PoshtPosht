using System;
using Posht.Core.Events;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Posht.UI
{
    /// <summary>
    /// Мобильный HUD: экранный стик и кнопки (они эмулируют геймпад через OnScreenStick/OnScreenButton),
    /// зона свайпа камеры, всплывающая подсказка о нажатой кнопке. F1 — скрыть/показать экранные контролы.
    /// </summary>
    public sealed class MobileHud : MonoBehaviour
    {
        [SerializeField] GameObject controlsRoot;
        [SerializeField] Text toast;
        [SerializeField] GameObject keyboardHint;
        [SerializeField] float toastSeconds = 1.2f;

        IDisposable _sub;
        float _toastUntil;

        public void Init(EventBus events)
        {
            _sub?.Dispose();
            _sub = events.Subscribe<PlayerButtonPressed>(e => ShowToast(Label(e.Button)));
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
            bool touch = Application.isMobilePlatform || Touchscreen.current != null;
            if (keyboardHint) keyboardHint.SetActive(!touch);
            if (toast) toast.text = "";
        }

        void OnDestroy() => _sub?.Dispose();

        void Update()
        {
            var kb = Keyboard.current;
            if (kb != null && kb.f1Key.wasPressedThisFrame && controlsRoot)
                controlsRoot.SetActive(!controlsRoot.activeSelf);
            if (toast && toast.text.Length > 0 && Time.unscaledTime > _toastUntil)
                toast.text = "";
        }

        public void ShowToast(string text)
        {
            if (!toast) return;
            toast.text = text;
            _toastUntil = Time.unscaledTime + toastSeconds;
        }

        // Тексты временные; на M5 переедут в Localization-таблицы
        static string Label(PlayerButton b) => b switch
        {
            PlayerButton.Posht => "Пошт-пошт!",
            PlayerButton.Grab => "Тачка (будет на M2)",
            PlayerButton.Action => "Действие",
            PlayerButton.Photo => "Фото (будет на M8)",
            _ => b.ToString(),
        };
    }
}
