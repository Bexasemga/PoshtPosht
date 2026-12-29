using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using Posht.Audio;
using Posht.Core;
using Posht.Core.Events;
using Posht.Gameplay.Economy;
using Posht.UI;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

namespace Posht.App
{
    /// <summary>
    /// Фоторежим: мир замирает, камера летает вокруг героя (стик/WASD, Q/E — высота, свайп или мышь — взгляд), ползунки — приближение и размытие фона.
    /// Снимки — PNG в папке Photos. Фотозадания: снять купол, медресе, ишака, хауз, аксакалов за чаем, голубей, праздник — за каждое деньги (один раз).
    /// </summary>
    public sealed class PhotoMode : MonoBehaviour
    {
        const float MaxFar = 16f;

        sealed class Task { public string Id, Name; public int Reward; public Func<Vector3?> Where; public float MaxDist = 60f; }

        readonly List<Task> _tasks = new();
        ChorsuSceneInstaller _scene;
        Camera _cam;
        Transform _player;
        EventBus _events;
        RectTransform _root;
        Text _taskText, _note;
        Image _flash;
        Volume _vol;
        DepthOfField _dof;
        Vector3 _pos; float _yaw, _pitch, _fov, _fov0, _blur = 0.4f, _noteUntil;
        bool _busy;

        public bool IsOpen { get; private set; }
        public int Taken { get; private set; }
        public string LastFile { get; private set; }

        public static PhotoMode Install(ChorsuSceneInstaller scene, EventBus events, Camera cam, Transform player)
        {
            var p = new GameObject("[PhotoMode]").AddComponent<PhotoMode>();
            p._scene = scene; p._events = events; p._cam = cam; p._player = player;
            p.Build();
            return p;
        }

        static Vector3? At(string name) { var g = GameObject.Find(name); return g ? g.transform.position : null; }

        void Build()
        {
            void Add(string id, string name, int reward, Func<Vector3?> where, float max = 60f) => _tasks.Add(new Task { Id = id, Name = name, Reward = reward, Where = where, MaxDist = max });
            Add("dome", "Купол Чорсу целиком", 5000, () => new Vector3(0, 14, 0), 120f);
            Add("madrasa", "Медресе Кукельдаш", 5000, () => new Vector3(0, 9, -110), 90f);
            Add("donkey", "Портрет ишака", 8000, () => _scene.Riding && _scene.Riding.Donkey ? _scene.Riding.Donkey.transform.position + Vector3.up : null, 9f);
            Add("tea", "Чаепитие на тапчане", 8000, () => Nearest("Tapchan_"), 12f);
            Add("bench", "Отдых на скамейке", 6000, () => Nearest("Bench_"), 10f);
            Add("festival", "Праздник на площади", 12000, () => Festival.Current && Festival.Current.IsPlaying ? Festival.Current.transform.position + Vector3.up : null, 30f);
            Add("dorvoz", "Канатоходец на канате", 12000, () => At("Dorvoz_Artist") is { } d ? d + Vector3.up : null, 40f);
            Add("smith", "Кузнец за работой", 8000, () => At("Smith_Actor") is { } s ? s + Vector3.up * 1.2f : null, 12f);

            _root = Ui.Canvas("PhotoCanvas", 450, transform);
            var drag = Ui.Fill(_root, "Look", new Color(0, 0, 0, 0), true).gameObject.AddComponent<PhotoDrag>();
            drag.Moved = d => { _yaw += d.x * 0.12f * (_fov / 60f); _pitch = Mathf.Clamp(_pitch - d.y * 0.12f * (_fov / 60f), -75f, 75f); };
            Vector2 BL = Vector2.zero, BR = new(1, 0), TL = new(0, 1), TR = Vector2.one, BC = new(0.5f, 0);
            var card = Ui.Panel(_root, "Tasks", TL, TL, new Vector2(30, -30), new Vector2(520, 400));
            Ui.Label(card, "ФОТОЗАДАНИЯ", 28, TextAnchor.UpperLeft, UiSkin.Gold, TL, TL, new Vector2(44, -38), new Vector2(430, 40), true);
            _taskText = Ui.Label(card, "", 24, TextAnchor.UpperLeft, UiSkin.Cream, TL, TL, new Vector2(44, -84), new Vector2(440, 300));
            Ui.Button(_root, "СНЯТЬ", UiSkin.Gold, Shoot, BC, BC, new Vector2(0, 36), new Vector2(260, 104), 38);
            Ui.Button(_root, "ГОТОВО", UiSkin.Brick, Close, TR, TR, new Vector2(-30, -30), new Vector2(220, 70), 28);
            Ui.Label(_root, "Приближение", 24, TextAnchor.MiddleRight, Color.white, BR, BR, new Vector2(-400, 120), new Vector2(260, 40));
            Ui.Slider(_root, 0.3f, v => _fov = Mathf.Lerp(75f, 14f, v), BR, BR, new Vector2(-40, 115), new Vector2(330, 50));
            Ui.Label(_root, "Размытие фона", 24, TextAnchor.MiddleRight, Color.white, BR, BR, new Vector2(-400, 50), new Vector2(260, 40));
            Ui.Slider(_root, _blur, v => _blur = v, BR, BR, new Vector2(-40, 45), new Vector2(330, 50));
            // полёт: четыре кнопки для телефона
            foreach (var (t, x, y, v) in new[] { ("▲", 110f, 130f, Vector3.forward), ("▼", 110f, 30f, Vector3.back), ("◀", 20f, 80f, Vector3.left), ("▶", 200f, 80f, Vector3.right), ("+", 310f, 130f, Vector3.up), ("−", 310f, 30f, Vector3.down) })
            {
                var b = Ui.Button(_root, t, new Color(0.1f, 0.12f, 0.17f, 0.75f), null, BL, BL, new Vector2(x + 10, y + 10), new Vector2(84, 84), 32);
                var h = b.gameObject.AddComponent<PhotoHold>(); h.Dir = v; h.Owner = this;
            }
            _note = Ui.Label(_root, "", 30, TextAnchor.MiddleCenter, UiSkin.Gold, BC, BC, new Vector2(0, 160), new Vector2(1000, 60), true);
            _flash = Ui.Fill(_root, "Flash", new Color(1, 1, 1, 0), false).GetComponent<Image>();
            _root.gameObject.SetActive(false);

            _vol = gameObject.AddComponent<Volume>(); _vol.isGlobal = true; _vol.priority = 80; _vol.weight = 0f;
            var prof = ScriptableObject.CreateInstance<VolumeProfile>();
            _dof = prof.Add<DepthOfField>(true);
            _dof.mode.Override(DepthOfFieldMode.Bokeh); _dof.focalLength.Override(90f); _dof.aperture.Override(5.6f); _dof.focusDistance.Override(6f);
            _vol.profile = prof; _vol.enabled = false;
        }

        static Vector3? Nearest(string prefix)
        {
            var cam = Camera.main; if (!cam) return null;
            Vector3? best = null; float bd = 1e9f;
            foreach (var m in FindObjectsByType<Posht.Gameplay.NPC.MarketScene>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                if (!m.name.StartsWith(prefix)) continue;
                float d = (m.transform.position - cam.transform.position).sqrMagnitude;
                if (d < bd) { bd = d; best = m.transform.position + Vector3.up; }
            }
            return best;
        }

        string KeyOf(Task t) => (_scene.Orders ? _scene.Orders.SavePrefix : "posht.") + "photo." + t.Id;
        /// <summary>Задания для страницы меню: название, награда, снято ли.</summary>
        public IEnumerable<(string name, int reward, bool done)> TaskList { get { foreach (var t in _tasks) yield return (t.Name, t.Reward, Done(t)); } }
        bool Done(Task t) => GamePrefs.GetInt(KeyOf(t), 0) == 1;

        public void Open()
        {
            if (IsOpen || (_scene.Riding && _scene.Riding.Ride && _scene.Riding.Ride.Riding != null)) { if (!IsOpen) _events?.Publish(new HintMessage("Фото — пешком: сначала слезь")); return; }
            IsOpen = true; Sound.Ui("ui_open");
            if (GameMenu.Current) { GameMenu.Current.HideGameUi(true); GameMenu.Current.TakeCamera(true); }
            _pos = _cam.transform.position; var e = _cam.transform.eulerAngles; _yaw = e.y; _pitch = Mathf.DeltaAngle(0, e.x);
            _fov0 = _cam.fieldOfView; _fov = _fov0;
            Time.timeScale = 0f;
            _root.gameObject.SetActive(true);
            _vol.enabled = true;
            RefreshTasks();
        }

        public void Close()
        {
            if (!IsOpen) return;
            IsOpen = false; Time.timeScale = 1f; Sound.Ui("ui_close");
            _root.gameObject.SetActive(false);
            _vol.enabled = false; _vol.weight = 0f; _cam.fieldOfView = _fov0;
            if (GameMenu.Current) { GameMenu.Current.HideGameUi(false); GameMenu.Current.TakeCamera(false); }
        }

        void RefreshTasks()
        {
            var sb = new System.Text.StringBuilder();
            foreach (var t in _tasks) sb.AppendLine(Done(t) ? $"★ {t.Name}" : $"☆ {t.Name} · {PlayerProgress.FormatSum(t.Reward)}");
            _taskText.text = sb.ToString().TrimEnd();
        }

        public void Fly(Vector3 dir, float dt)
        {
            var move = Quaternion.Euler(0, _yaw, 0) * new Vector3(dir.x, 0, dir.z) + Vector3.up * dir.y;
            var next = _pos + move * (5f * dt);
            var from = _player.position + Vector3.up * 1.5f;
            if ((next - from).magnitude > MaxFar) next = from + (next - from).normalized * MaxFar;
            if (Physics.CheckSphere(next, 0.25f, 1 << Posht.Core.ProjectLayers.Environment, QueryTriggerInteraction.Ignore)) return;
            _pos = next;
        }

        void LateUpdate()
        {
            if (!IsOpen) return;
            float dt = Time.unscaledDeltaTime;
            var kb = Keyboard.current;
            if (kb != null)
            {
                float K(Key a, Key b) => (kb[a].isPressed ? 1 : 0) - (kb[b].isPressed ? 1 : 0);
                var v = new Vector3(K(UnityEngine.InputSystem.Key.D, UnityEngine.InputSystem.Key.A), K(UnityEngine.InputSystem.Key.E, UnityEngine.InputSystem.Key.Q), K(UnityEngine.InputSystem.Key.W, UnityEngine.InputSystem.Key.S));
                if (v != Vector3.zero) Fly(v, dt);
                if (kb.spaceKey.wasPressedThisFrame) Shoot();
            }
            var rot = Quaternion.Euler(_pitch, _yaw, 0);
            _cam.transform.SetPositionAndRotation(_pos, rot);
            _cam.fieldOfView = _fov;
            // фокус — на том, что в центре кадра
            float focus = Physics.SphereCast(_pos, 0.15f, rot * Vector3.forward, out var hit, 200f, ~0, QueryTriggerInteraction.Collide) ? hit.distance : 60f;
            _dof.focusDistance.value = Mathf.Lerp(_dof.focusDistance.value, Mathf.Max(0.8f, focus), 1f - Mathf.Exp(-dt * 8f));
            _dof.aperture.value = Mathf.Lerp(16f, 1.8f, _blur);
            _vol.weight = _blur < 0.03f ? 0f : 1f;
            if (_flash.color.a > 0f) _flash.color = new Color(1, 1, 1, Mathf.MoveTowards(_flash.color.a, 0, dt * 2.5f));
            if (_note.text.Length > 0 && Time.unscaledTime > _noteUntil) _note.text = "";
        }

        public void Shoot() { if (!_busy && IsOpen) StartCoroutine(ShootRoutine()); }

        IEnumerator ShootRoutine()
        {
            _busy = true;
            var c = _root.GetComponent<Canvas>(); c.enabled = false;
            yield return new WaitForEndOfFrame();
            var tex = ScreenCapture.CaptureScreenshotAsTexture();
            c.enabled = true;
            try
            {
                var dir = Path.Combine(Application.persistentDataPath, "Photos");
                Directory.CreateDirectory(dir);
                LastFile = Path.Combine(dir, $"chorsu_{DateTime.Now:yyyyMMdd_HHmmss}.png");
                File.WriteAllBytes(LastFile, tex.EncodeToPNG());
                Taken++;
                Note("Снимок сохранён");
            }
            catch (Exception e) { Note("Не удалось сохранить снимок"); Debug.LogWarning($"[Photo] {e.Message}"); }
            Destroy(tex);
            _flash.color = new Color(1, 1, 1, 0.9f);
            Sound.Ui("photo");
            foreach (var t in _tasks)
            {
                if (Done(t) || t.Where() is not { } w) continue;
                var v = _cam.WorldToViewportPoint(w);
                if (v.z < 0.3f || v.z > t.MaxDist || v.x < 0.22f || v.x > 0.78f || v.y < 0.18f || v.y > 0.85f) continue;
                GameSound.Sting("st_task", 0.35f); GamePrefs.SetInt(KeyOf(t), 1);
                if (_scene.Orders) _scene.Orders.Progress.AddMoney(t.Reward);
                Note($"Фотозадание: {t.Name} · +{PlayerProgress.FormatSum(t.Reward)}");
                break;
            }
            RefreshTasks();
            _busy = false;
        }

        void Note(string s) { _note.text = s; _noteUntil = Time.unscaledTime + 3.5f; }
    }

    sealed class PhotoDrag : MonoBehaviour, IDragHandler { public Action<Vector2> Moved; public void OnDrag(PointerEventData e) => Moved?.Invoke(e.delta * (1080f / Mathf.Max(1, Screen.height))); }

    sealed class PhotoHold : MonoBehaviour, IPointerDownHandler, IPointerUpHandler
    {
        public Vector3 Dir; public PhotoMode Owner; bool _down;
        public void OnPointerDown(PointerEventData e) => _down = true;
        public void OnPointerUp(PointerEventData e) => _down = false;
        void OnDisable() => _down = false;
        void Update() { if (_down && Owner) Owner.Fly(Dir, Time.unscaledDeltaTime); }
    }
}
