using Posht.DevTools;
using Posht.Gameplay.Player;
using Posht.Graphics;
using Posht.UI;
using Unity.Cinemachine;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Posht.App
{
    /// <summary>
    /// Главное меню поверх живого базара (камера медленно облетает площадь), пауза и настройки. Кнопка паузы — сверху по центру, Esc.
    /// Инструменты разработчика (полигон, ползунки ощущений) — внизу настроек, а не на игровом экране.
    /// В автопрогоне и съёмке (<see cref="AutoRun"/>) меню не показывается.
    /// </summary>
    public sealed class GameMenu : MonoBehaviour
    {
        const string VolKey = "posht.vol", MusicKey = "posht.music";
        static bool _seenTitle;                 // после выхода с полигона сразу игра, а не заставка

        ChorsuSceneInstaller _scene;
        PlayerInputReader _input;
        CinemachineBrain _brain;
        Camera _cam;
        RectTransform _root, _title, _pause, _settings, _pauseButton;
        Canvas[] _gameUi;
        bool[] _gameUiOn;
        RawImage _pattern;
        Text _gfx, _lang;
        float _t;

        public static float MusicVolume { get; private set; } = 0.6f;
        public bool TitleVisible => _title && _title.gameObject.activeSelf;
        public bool Paused { get; private set; }
        public static GameMenu Current { get; private set; }

        public static GameMenu Install(ChorsuSceneInstaller scene, PlayerInputReader input, Camera cam)
        {
            Loc.Install();
            AudioListener.volume = PlayerPrefs.GetFloat(VolKey, 1f);
            MusicVolume = PlayerPrefs.GetFloat(MusicKey, 0.6f);
            var m = new GameObject("[GameMenu]").AddComponent<GameMenu>();
            m._scene = scene; m._input = input; m._cam = cam; m._brain = cam.GetComponent<CinemachineBrain>();
            m.Build();
            return m;
        }

        void Awake() => Current = this;
        void OnDestroy() { Time.timeScale = 1f; AudioListener.pause = false; if (Current == this) Current = null; }

        static readonly Vector2 C = new(0.5f, 0.5f);

        void Build()
        {
            _root = Ui.Canvas("MenuCanvas", 500, transform);
            _pauseButton = (RectTransform)Ui.Button(_root, "II", new Color(0.1f, 0.12f, 0.17f, 0.8f), () => SetPause(true), new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -14), new Vector2(84, 60), 28).transform;

            // --- заставка
            _title = Ui.Fill(_root, "Title", new Color(0, 0, 0, 0), true);
            var side = Ui.Fill(_title, "Side", new Color(0.05f, 0.07f, 0.11f, 0.78f), false);
            side.anchorMax = new Vector2(0.4f, 1);
            _pattern = new GameObject("Girih", typeof(RectTransform), typeof(RawImage)).GetComponent<RawImage>();
            var prt = _pattern.rectTransform; prt.SetParent(side, false); prt.anchorMin = Vector2.zero; prt.anchorMax = Vector2.one; prt.offsetMin = prt.offsetMax = Vector2.zero;
            _pattern.texture = UiSkin.Girih; _pattern.color = new Color(UiSkin.Gold.r, UiSkin.Gold.g, UiSkin.Gold.b, 0.07f); _pattern.raycastTarget = false;
            _pattern.uvRect = new Rect(0, 0, 4, 5.6f);
            var edge = Ui.Fill(side, "Edge", UiSkin.Gold, false); edge.anchorMin = new Vector2(1, 0); edge.offsetMin = new Vector2(-4, 0);
            var L = new Vector2(0, 0.5f);
            Ui.Label(side, "POSHT-POSHT!", 80, TextAnchor.MiddleLeft, UiSkin.Gold, L, L, new Vector2(70, 300), new Vector2(680, 110), true);
            Ui.Label(side, "CHORSU", 54, TextAnchor.MiddleLeft, UiSkin.Cream, L, L, new Vector2(74, 214), new Vector2(660, 70), true);
            Ui.Label(side, "Базар просыпается. Тачка ждёт.", 28, TextAnchor.MiddleLeft, new Color(1, 1, 1, 0.75f), L, L, new Vector2(76, 156), new Vector2(620, 44));
            var size = new Vector2(440, 88);
            Ui.Button(side, "ИГРАТЬ", UiSkin.Leaf, Play, L, L, new Vector2(74, 40), size, 40);
            Ui.Button(side, "НАСТРОЙКИ", UiSkin.Blue, () => ShowSettings(true), L, L, new Vector2(74, -66), size, 32);
            Ui.Button(side, "РУССКИЙ", new Color(0.3f, 0.32f, 0.38f), () => Loc.Current = Loc.Language.Ru, L, L, new Vector2(74, -176), new Vector2(140, 60), 22);
            Ui.Button(side, "O'ZBEK", new Color(0.3f, 0.32f, 0.38f), () => Loc.Current = Loc.Language.Uz, L, L, new Vector2(224, -176), new Vector2(140, 60), 22);
            Ui.Button(side, "ENGLISH", new Color(0.3f, 0.32f, 0.38f), () => Loc.Current = Loc.Language.En, L, L, new Vector2(374, -176), new Vector2(140, 60), 22);

            // --- пауза
            _pause = Ui.Fill(_root, "Pause", new Color(0, 0, 0, 0.5f), true);
            var card = Ui.Panel(_pause, "Card", C, C, Vector2.zero, new Vector2(560, 640));
            var top = new Vector2(0.5f, 1);
            Ui.Label(card, "ПАУЗА", 46, TextAnchor.MiddleCenter, UiSkin.Gold, top, top, new Vector2(0, -50), new Vector2(480, 60), true);
            var b = new Vector2(420, 84);
            Ui.Button(card, "ПРОДОЛЖИТЬ", UiSkin.Leaf, () => SetPause(false), top, top, new Vector2(0, -140), b, 34);
            Ui.Button(card, "ФОТОРЕЖИМ", UiSkin.Teal, () => { SetPause(false); if (_scene.Photo) _scene.Photo.Open(); }, top, top, new Vector2(0, -240), b, 32);
            Ui.Button(card, "НАСТРОЙКИ", UiSkin.Blue, () => ShowSettings(true), top, top, new Vector2(0, -340), b, 32);
            Ui.Button(card, "В МЕНЮ", UiSkin.Brick, () => { SetPause(false); ShowTitle(true); }, top, top, new Vector2(0, -440), b, 32);

            // --- настройки
            _settings = Ui.Fill(_root, "Settings", new Color(0, 0, 0, 0.55f), true);
            var sc = Ui.Panel(_settings, "Card", C, C, Vector2.zero, new Vector2(860, 760));
            Ui.Label(sc, "НАСТРОЙКИ", 44, TextAnchor.MiddleCenter, UiSkin.Gold, top, top, new Vector2(0, -46), new Vector2(700, 60), true);
            float y = -130;
            void Row(string name) => Ui.Label(sc, name, 30, TextAnchor.MiddleLeft, UiSkin.Cream, new Vector2(0, 1), new Vector2(0, 1), new Vector2(80, y), new Vector2(330, 60));
            var R = new Vector2(1, 1);
            Row("Графика"); _gfx = Ui.Button(sc, "HIGH", UiSkin.Teal, () => { _scene.CycleGraphics(); Refresh(); }, R, R, new Vector2(-80, y), new Vector2(360, 64), 28).GetComponentInChildren<Text>(); y -= 92;
            Row("Язык"); _lang = Ui.Button(sc, "РУССКИЙ", UiSkin.Teal, () => { Loc.Current = (Loc.Language)(((int)Loc.Current + 1) % 3); Refresh(); }, R, R, new Vector2(-80, y), new Vector2(360, 64), 28).GetComponentInChildren<Text>(); y -= 92;
            Row("Громкость"); Ui.Slider(sc, AudioListener.volume, v => { AudioListener.volume = v; PlayerPrefs.SetFloat(VolKey, v); }, R, R, new Vector2(-80, y - 6), new Vector2(360, 50)); y -= 92;
            Row("Музыка"); Ui.Slider(sc, MusicVolume, v => { MusicVolume = v; PlayerPrefs.SetFloat(MusicKey, v); }, R, R, new Vector2(-80, y - 6), new Vector2(360, 50)); y -= 100;
            Ui.Label(sc, "Для разработчика", 22, TextAnchor.MiddleLeft, new Color(1, 1, 1, 0.5f), new Vector2(0, 1), new Vector2(0, 1), new Vector2(80, y), new Vector2(500, 40)); y -= 46;
            var grey = new Color(0.3f, 0.32f, 0.38f);
            Ui.Button(sc, "ПОЛЗУНКИ ОЩУЩЕНИЙ", grey, () => { ShowSettings(false); SetPause(false); if (TitleVisible) Play(); TuningPanel.Toggle(); }, new Vector2(0, 1), new Vector2(0, 1), new Vector2(80, y), new Vector2(340, 58), 22);
            if (Application.CanStreamedLevelBeLoaded(DevMenu.LabScene))
                Ui.Button(sc, "ПОЛИГОН", grey, () => { Time.timeScale = 1f; SceneManager.LoadScene(DevMenu.LabScene); }, R, R, new Vector2(-80, y), new Vector2(340, 58), 22);
            Ui.Button(sc, "ГОТОВО", UiSkin.Leaf, () => ShowSettings(false), new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0, 44), new Vector2(340, 80), 34);

            _pause.gameObject.SetActive(false); _settings.gameObject.SetActive(false); _title.gameObject.SetActive(false);
            Refresh();
        }

        void Start()
        {
            if (!AutoRun.On && !_seenTitle) ShowTitle(true);
        }

        void Refresh()
        {
            var tier = GraphicsProfileService.Current ? GraphicsProfileService.Current.tier : GraphicsTier.High;
            _gfx.text = tier switch { GraphicsTier.Low => "НИЗКАЯ", GraphicsTier.Medium => "СРЕДНЯЯ", GraphicsTier.High => "ВЫСОКАЯ", _ => "УЛЬТРА" };
            _lang.text = Loc.Current switch { Loc.Language.Uz => "O'ZBEKCHA", Loc.Language.En => "ENGLISH", _ => "РУССКИЙ" };
        }

        public void ShowSettings(bool on) { _settings.gameObject.SetActive(on); Refresh(); }

        /// <summary>Спрятать игровые экраны на время заставки и фото, потом вернуть как было.</summary>
        public void HideGameUi(bool hide)
        {
            if (hide)
            {
                if (_gameUi != null) return;
                _gameUi = FindObjectsByType<Canvas>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
                _gameUiOn = new bool[_gameUi.Length];
                for (int i = 0; i < _gameUi.Length; i++)
                {
                    var c = _gameUi[i];
                    if (!c.isRootCanvas || c.renderMode == RenderMode.WorldSpace || c.transform == _root || c.name.StartsWith("Photo")) { _gameUi[i] = null; continue; }
                    _gameUiOn[i] = c.enabled; c.enabled = false;
                }
            }
            else
            {
                if (_gameUi == null) return;
                for (int i = 0; i < _gameUi.Length; i++) if (_gameUi[i]) _gameUi[i].enabled = _gameUiOn[i];
                _gameUi = null;
            }
            _pauseButton.gameObject.SetActive(!hide);
        }

        /// <summary>Забрать камеру и ввод у игры (заставка, фото) и вернуть.</summary>
        public void TakeCamera(bool take)
        {
            if (_scene.Riding && _scene.Riding.Ride && _scene.Riding.Ride.Riding != null) { if (_input) _input.enabled = _input.enabled; return; }
            if (_brain) _brain.enabled = !take;
            if (_input) _input.enabled = !take;
        }

        void ShowTitle(bool on)
        {
            if (on && _scene.Riding && _scene.Riding.Ride && _scene.Riding.Ride.Riding != null) _scene.Riding.Ride.Dismount();
            _title.gameObject.SetActive(on);
            HideGameUi(on); TakeCamera(on);
            _t = 0f;
        }

        public void Play() { _seenTitle = true; ShowTitle(false); }

        public void SetPause(bool on)
        {
            if (TitleVisible) return;
            Paused = on;
            Time.timeScale = on ? 0f : 1f;
            AudioListener.pause = on;
            _pause.gameObject.SetActive(on);
            if (!on) _settings.gameObject.SetActive(false);
        }

        void Update()
        {
            var kb = Keyboard.current;
            if (kb == null || !kb.escapeKey.wasPressedThisFrame) return;
            if (_settings.gameObject.activeSelf) ShowSettings(false);
            else if (_scene.Photo && _scene.Photo.IsOpen) _scene.Photo.Close();
            else if (!TitleVisible) SetPause(!Paused);
        }

        void LateUpdate()
        {
            if (!TitleVisible) return;
            if (_brain && _brain.enabled) TakeCamera(true);        // транспорт при старте сцены включает камеру игрока обратно
            _t += Time.unscaledDeltaTime;
            _pattern.uvRect = new Rect(_t * 0.006f, _t * 0.004f, 4, 5.6f);
            // облёт северной площади: купол в правой половине кадра, снизу — базар
            float a = Mathf.Sin(_t * 0.05f) * 26f;
            var pos = Quaternion.Euler(0, a, 0) * new Vector3(6f, 0, 96f) + Vector3.up * (7.5f + Mathf.Sin(_t * 0.07f) * 1.5f);
            _cam.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(new Vector3(10f, 9f, 0) - pos));
        }
    }
}
