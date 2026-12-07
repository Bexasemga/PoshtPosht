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
    /// F1 — скрыть/показать экранные контролы.
    /// </summary>
    public sealed class MobileHud : MonoBehaviour
    {
        [SerializeField] GameObject controlsRoot;
        [SerializeField] Text toast;
        [SerializeField] GameObject keyboardHint;
        [SerializeField] RectTransform bubble;
        [SerializeField] Text bubbleText;
        [SerializeField] float toastSeconds = 1.8f;

        readonly List<IDisposable> _subs = new();
        float _toastUntil, _bubbleUntil;
        Transform _bubbleAnchor;
        Camera _camera;

        public void Init(EventBus events, Transform playerHead, Camera camera)
        {
            foreach (var s in _subs) s.Dispose();
            _subs.Clear();
            _bubbleAnchor = playerHead;
            _camera = camera;
            _subs.Add(events.Subscribe<HintMessage>(e => ShowToast(e.Text)));
            _subs.Add(events.Subscribe<PoshtShouted>(_ => ShowBubble("Пошт-пошт!", 1.2f)));
            _subs.Add(events.Subscribe<CargoSpilled>(_ => ShowToast("Ой! Товар упал — подбери (F)")));
            _subs.Add(events.Subscribe<CartHarnessChanged>(e => { if (!e.BrokeAway) ShowToast(e.Harnessed ? "Впрягся в тачку" : "Отпустил тачку"); }));
            _subs.Add(events.Subscribe<PlayerButtonPressed>(e => { if (e.Button == PlayerButton.Photo) ShowToast("Фото — будет на M8"); }));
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
            if (bubble) bubble.gameObject.SetActive(false);
        }

        void OnDestroy()
        {
            foreach (var s in _subs) s.Dispose();
        }

        void Update()
        {
            var kb = Keyboard.current;
            if (kb != null && kb.f1Key.wasPressedThisFrame && controlsRoot)
                controlsRoot.SetActive(!controlsRoot.activeSelf);
            if (toast && toast.text.Length > 0 && Time.unscaledTime > _toastUntil)
                toast.text = "";
        }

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
            bubble.gameObject.SetActive(true);
            _bubbleUntil = Time.unscaledTime + seconds;
        }
    }
}
