using System;
using System.Collections;
using System.Collections.Generic;
using Posht.Audio;
using Posht.Core;
using Posht.DevTools;
using Posht.Gameplay.Player;
using Posht.Riding;
using Posht.UI;
using Unity.Cinemachine;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Posht.App
{
    /// <summary>
    /// Главное меню и пауза. Заставка идёт поверх живого зала под куполом (<see cref="TitleScene"/>): вкладки сверху, список слева,
    /// карточки и страницы справа. Пауза — те же вкладки поверх замершей игры. Здесь — состояние, ввод и переходы;
    /// внешний вид — GameMenu.View.cs, страницы и настройки — GameMenu.Pages.cs.
    /// Управление: мышь и касание; ↑↓ Enter Esc, Q/E — вкладки, H — спрятать меню и смотреть на купол; геймпад.
    /// В автопрогоне и съёмке (<see cref="AutoRun"/>) меню не показывается.
    /// </summary>
    public sealed partial class GameMenu : MonoBehaviour
    {
        const string VolKey = "posht.vol";
        const float IdleHide = 40f;
        static bool _seenTitle;                 // после выхода с полигона сразу игра, а не заставка

        ChorsuSceneInstaller _scene;
        PlayerInputReader _input;
        CinemachineBrain _brain;
        Camera _cam;
        TitleScene _back;
        readonly List<Canvas> _hidden = new();
        bool _hiding, _title, _busy, _asleep;
        float _veilA = 0f, _idle;
        int _titleFrames;

        public static GameMenu Current { get; private set; }
        public bool TitleVisible => _title;
        public bool Paused { get; private set; }
        /// <summary>Часы неба для заставки; null — небо идёт по часам базара.</summary>
        public float? SkyMinutes => _back ? _back.SkyMinutes : null;
        public TitleScene Background => _back;
        bool Open => _title || Paused;

        public static GameMenu Install(ChorsuSceneInstaller scene, PlayerInputReader input, Camera cam)
        {
            Loc.Install();
            AudioListener.volume = AutoRun.Silent ? 0f : GamePrefs.GetFloat(VolKey, 1f);
            var m = new GameObject("[GameMenu]").AddComponent<GameMenu>();
            m._scene = scene; m._input = input; m._cam = cam; m._brain = cam.GetComponent<CinemachineBrain>();
            m._back = TitleScene.Create(scene, cam, m.transform);
            m.Build();
            return m;
        }

        void Awake() { Current = this; Loc.Changed += Relabel; }
        void OnDestroy()
        {
            Loc.Changed -= Relabel;
            Time.timeScale = 1f; AudioListener.pause = false;
            if (Current == this) Current = null;
        }

        void Start()
        {
            if (AutoRun.On || _seenTitle) return;
            ShowTitle(true);
            _veilA = 1f;
            StartCoroutine(Opening());
        }

        /// <summary>Первый показ: из темноты.</summary>
        IEnumerator Opening()
        {
            _busy = true;
            for (int i = 0; i < 8; i++) yield return null;                        // свет зала и толпа встают на места
            _busy = false;
            yield return Veil(0f, 1.6f);
        }

        IEnumerator Veil(float to, float seconds)
        {
            while (!Mathf.Approximately(_veilA, to)) { _veilA = Mathf.MoveTowards(_veilA, to, Mathf.Min(Time.unscaledDeltaTime, 0.05f) / seconds); yield return null; }
        }

        // ------------------------------------------------------------------ состояние
        /// <summary>Открыть или закрыть настройки (вкладка меню).</summary>
        public void ShowSettings(bool on) => SelectTab(on ? TabSettings : TabPlay);

        /// <summary>Спрятать игровые экраны на время заставки и фото, потом вернуть как было.</summary>
        public void HideGameUi(bool hide)
        {
            _hiding = hide;
            if (hide) HideNew();
            else
            {
                foreach (var c in _hidden) if (c) c.enabled = true;
                _hidden.Clear();
            }
            _pauseButton.gameObject.SetActive(!hide && !Open);
        }

        void HideNew()
        {
            foreach (var c in FindObjectsByType<Canvas>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                if (!c.enabled || !c.isRootCanvas || c.renderMode == RenderMode.WorldSpace || c.transform == _root || c.name.StartsWith("Photo")) continue;
                c.enabled = false;
                _hidden.Add(c);
            }
        }

        /// <summary>Забрать камеру и ввод у игры (заставка, фото) и вернуть.</summary>
        public void TakeCamera(bool take)
        {
            if (_scene.Riding && _scene.Riding.Ride && _scene.Riding.Ride.Riding != null) return;
            if (_brain) _brain.enabled = !take;
            if (_input) _input.enabled = !take;
        }

        /// <summary>Показать или убрать заставку сразу, без затемнения.</summary>
        public void ShowTitle(bool on)
        {
            if (_title == on) return;
            if (on)
            {
                if (Paused) SetPause(false);
                if (_scene.Riding && _scene.Riding.Ride && _scene.Riding.Ride.Riding != null) _scene.Riding.Ride.Dismount();
            }
            _title = on; _titleFrames = 0; _idle = 0f; _asleep = false;
            if (on) _back.Begin(); else _back.End();
            HideGameUi(on); TakeCamera(on);
            ShowMenu();
        }

        /// <summary>Из заставки в игру: затемнение, возврат часов, погоды и камеры, потом — then.</summary>
        public void Play() { if (_title && !_busy) Sound.Ui("st_start"); Leave(null); }

        void Leave(Action then)
        {
            if (!_title || _busy) return;
            StopAllCoroutines();
            StartCoroutine(LeaveRoutine(then));
        }

        IEnumerator LeaveRoutine(Action then)
        {
            _busy = true; _seenTitle = true;
            yield return Veil(1f, 0.45f);
            ShowTitle(false);
            for (float t = 0f, f = 0; t < 0.3f || f < 6; t += Time.unscaledDeltaTime, f++) yield return null;   // камера и свет — уже игровые
            _busy = false;
            then?.Invoke();
            yield return Veil(0f, 0.7f);
        }

        void ToTitle()
        {
            if (_busy) return;
            SetPause(false);
            StopAllCoroutines();
            StartCoroutine(Go());
            IEnumerator Go()
            {
                _busy = true;
                yield return Veil(1f, 0.4f);
                ShowTitle(true);
                for (int i = 0; i < 6; i++) yield return null;
                _busy = false;
                yield return Veil(0f, 1f);
            }
        }

        void Lab()
        {
            _seenTitle = true; Time.timeScale = 1f; AudioListener.pause = false;
            SceneManager.LoadScene(DevMenu.LabScene);
        }

        static void Quit() { GamePrefs.Save(); Application.Quit(); }

        public void SetPause(bool on)
        {
            if (_title || _busy || Paused == on) return;
            Paused = on; Sound.Ui(on ? "ui_open" : "ui_close");
            Time.timeScale = on ? 0f : 1f;
            AudioListener.pause = on;
            if (!on) RideInput.Instance.Suppress(3);                               // Enter/клик из меню не должен стать прыжком или гудком
            HideGameUi(on);                                                        // карточка заказа и мини-карта под меню только мешают читать
            ShowMenu();
            if (!on) GamePrefs.Save();
        }

        // ------------------------------------------------------------------ ввод
        void Update()
        {
            _scaler.matchWidthOrHeight = Screen.width > Screen.height * 1.5f ? 1f : 0f;
            var kb = Keyboard.current; var pad = Gamepad.current;
            bool esc = kb != null && kb.escapeKey.wasPressedThisFrame;
            if (!Open)
            {
                if (!esc && !(pad != null && pad.startButton.wasPressedThisFrame)) return;
                if (_scene.Photo && _scene.Photo.IsOpen) _scene.Photo.Close(); else SetPause(true);
                return;
            }
            Animate();
            if (_busy) return;
            if (_title && Wake(kb, pad)) return;

            bool P(Key k) => kb != null && kb[k].wasPressedThisFrame;
            if (P(Key.H) && _title) { _asleep = true; return; }
            if (P(Key.Q) || pad != null && pad.leftShoulder.wasPressedThisFrame) { SelectTab((_tab + Tabs.Length - 1) % Tabs.Length); return; }
            if (P(Key.E) || pad != null && pad.rightShoulder.wasPressedThisFrame) { SelectTab((_tab + 1) % Tabs.Length); return; }
            if (esc || pad != null && pad.buttonEast.wasPressedThisFrame) { Back(); return; }
            int dy = (P(Key.DownArrow) || P(Key.S) || pad != null && pad.dpad.down.wasPressedThisFrame ? 1 : 0) - (P(Key.UpArrow) || P(Key.W) || pad != null && pad.dpad.up.wasPressedThisFrame ? 1 : 0);
            int dx = (P(Key.RightArrow) || P(Key.D) || pad != null && pad.dpad.right.wasPressedThisFrame ? 1 : 0) - (P(Key.LeftArrow) || P(Key.A) || pad != null && pad.dpad.left.wasPressedThisFrame ? 1 : 0);
            bool ok = P(Key.Enter) || P(Key.NumpadEnter) || P(Key.Space) || pad != null && pad.buttonSouth.wasPressedThisFrame;
            if (dy != 0) Move(dy);
            else if (dx != 0) Side(dx);
            else if (ok) Submit();
        }

        /// <summary>Долго не трогают — меню уходит, остаётся живой купол; первое же движение его возвращает (и больше ничего не делает).</summary>
        bool Wake(Keyboard kb, Gamepad pad)
        {
            bool any = kb != null && kb.anyKey.wasPressedThisFrame
                       || Mouse.current is { } ms && (ms.delta.ReadValue().sqrMagnitude > 4f || ms.leftButton.wasPressedThisFrame || ms.scroll.ReadValue().y != 0f)
                       || Touchscreen.current is { } ts && ts.primaryTouch.press.wasPressedThisFrame
                       || pad != null && (pad.buttonSouth.wasPressedThisFrame || pad.buttonEast.wasPressedThisFrame || pad.dpad.ReadValue() != Vector2.zero);
            _idle = any ? 0f : _idle + Time.unscaledDeltaTime;
            if (_idle > IdleHide) _asleep = true;
            if (!_asleep) return false;
            if (any && _group.alpha < 0.6f) _asleep = false;
            return true;
        }

        void Back()
        {
            if (_row >= 0 || _tab != TabPlay) Sound.Ui("ui_back");
            if (_row >= 0) { FocusRow(-1); return; }
            if (_tab != TabPlay) { SelectTab(TabPlay); return; }
            if (Paused) SetPause(false);
        }

        void LateUpdate()
        {
            _veil.color = new Color(0.02f, 0.02f, 0.03f, _veilA);
            _veil.raycastTarget = _veilA > 0.4f;
            if (_veil.enabled != _veilA > 0.001f) _veil.enabled = _veilA > 0.001f;
            if (!_title) return;
            if (++_titleFrames is 3 or 12) HideNew();                             // экраны, которые собрались уже после меню
            if (_brain && _brain.enabled) TakeCamera(true);                       // транспорт при старте сцены включает камеру игрока обратно
            _dark.color = new Color(0.02f, 0.02f, 0.03f, _back.Dark);
            var look = Vector2.zero;
            if (!TouchUi.Enabled && Mouse.current is { } ms && Application.isFocused)
            {
                var p = ms.position.ReadValue();
                look = new Vector2(Mathf.Clamp(p.x / Screen.width * 2f - 1f, -1f, 1f), Mathf.Clamp(p.y / Screen.height * 2f - 1f, -1f, 1f));
            }
            _back.Aim(look);
        }
    }
}
