using System;
using System.Collections.Generic;
using Posht.Audio;
using Posht.Core.Events;
using Posht.Gameplay.Economy;
using Posht.Graphics;
using Posht.UI;
using UnityEngine;
using UnityEngine.UI;

namespace Posht.App
{
    public enum Dish { Bread, Kebab, Plov }

    /// <summary>
    /// Мини-игры у огня (2026-12-24), от первого лица: лепёшки в тандыре, шашлык на мангале, плов в казане. Управление одно: смотришь на вещь —
    /// главная кнопка пишет, что с ней сделать. Правила — <see cref="CookLogic"/>, крупный план — из мастерской <see cref="StageKit"/>,
    /// шейдеры Posht/Bake (сырое → румяное → уголь) и Posht/Coals (живой жар). Части: Cooking.Bread, .Kebab, .Plov.
    /// </summary>
    [DefaultExecutionOrder(300)]
    public sealed partial class Cooking : StageKit
    {
        sealed class Station { public Dish Dish; public Vector3 At; public float Yaw, Near; public string Label, Title, How; }

        readonly List<Station> _stations = new();
        Transform _player, _set, _seatAt; SeatView _seat; EventBus _events; ChorsuOrders _orders;
        Station _now; Action<int> _done; Vector3 _backAt; float _backYaw;
        readonly List<float> _marks = new(); bool _over; float _overAt, _began;
        Light _fire; ParticleSystem _sparks; readonly List<SoundLoop> _loops = new(); SoundLoop _hiss, _bubble; float _hissVol, _popAt;
        Material _coals; float _fan;
        RectTransform _hud; Text _title, _hint, _word; Image _needle, _zone, _bar, _cross; readonly List<Image> _pips = new(); float _wordUntil;

        public static Cooking Current { get; private set; }
        public bool Playing => _now != null;
        public Dish? Now => _now?.Dish;
        public int Marks => _marks.Count;
        public int Stars { get; private set; } = -1;
        public float Average { get { if (_marks.Count == 0) return 0f; float s = 0f; foreach (var m in _marks) s += m; return s / _marks.Count; } }
        /// <summary>Съёмка и автопрогон: повар играет сам.</summary>
        public bool Robot { get; set; }
        /// <summary>Кончилась любая игра: блюдо и звёзды.</summary>
        public event Action<Dish, int> Finished;

        public static Cooking Install(Camera cam, Atmosphere atm, Transform player, SeatView seat, FootContext foot, EventBus events, ChorsuOrders orders)
        {
            if (AutoRun.Filming || !seat || !foot) return null;
            var c = new GameObject("[Cooking]").AddComponent<Cooking>();
            c._cam = cam; c._atm = atm; c._day = atm ? atm.GetComponent<DayCycle>() : null; c._player = player; c._seat = seat; c._events = events; c._orders = orders;
            Transform At(string n) => GameObject.Find("[Places]")?.transform.Find(n);
            var bake = At("Bakery"); var food = At("Food");
            if (bake) c._stations.Add(new Station { Dish = Dish.Bread, At = bake.TransformPoint(-1.3f, 0f, 3.0f), Yaw = 180f, Near = 1.5f, Label = "ПЕЧЬ ЛЕПЁШКИ", Title = "Лепёшки в тандыре", How = "Прилепи лепёшку к стенке и сними румяной" });
            if (food)
            {
                c._stations.Add(new Station { Dish = Dish.Plov, At = food.TransformPoint(-9.75f - 1.35f, 0f, 2.5f), Yaw = 180f, Near = 1.7f, Label = "ГОТОВИТЬ ПЛОВ", Title = "Плов в казане", How = "Закладывай по порядку, когда готово предыдущее" });
                c._stations.Add(new Station { Dish = Dish.Kebab, At = food.TransformPoint(-3.25f - 1.5f, 0f, 2.5f), Yaw = 180f, Near = 1.7f, Label = "ЖАРИТЬ ШАШЛЫК", Title = "Шашлык на углях", How = "Переворачивай, сбивай пламя, снимай румяным" });
            }
            c._bakery = bake; c._food = food;
            foot.Uses.Add(c.Use);
            Current = c;
            return c;
        }

        Transform _bakery, _food;

        void OnDestroy() { if (Current == this) Current = null; }

        public Vector3? Place(Dish d) { foreach (var s in _stations) if (s.Dish == d) return s.At; return null; }

        FootUse? Use()
        {
            if (Playing)
            {
                if (_seat.Busy || _over) return new FootUse("…", GameIcon.Action, () => { }, true, true);
                var (label, act) = _now.Dish switch { Dish.Bread => BreadAct(), Dish.Kebab => KebabAct(), _ => PlovAct() };
                return new FootUse(label, GameIcon.Action, act ?? (() => { }), true, act == null);
            }
            if (_seat.Busy || _seat.Seated) return null;
            foreach (var s in _stations)
                if ((_player.position - s.At).sqrMagnitude < s.Near * s.Near && _player.position.y > -1f) return new FootUse(s.Label, GameIcon.Action, () => Begin(s.Dish, null));
            return null;
        }

        /// <summary>Встать к огню. done — звёзды (−1, если ушёл).</summary>
        public bool Begin(Dish dish, Action<int> done)
        {
            var s = _stations.Find(x => x.Dish == dish);
            if (s == null || Playing || _seat.Busy || _seat.Seated) return false;
            _now = s; _done = done; _marks.Clear(); _over = false; Stars = -1; _fan = 0f; _picked = -1;
            _backAt = _player.position; _backYaw = _player.eulerAngles.y;
            _set = new GameObject("CookSet").transform; _set.SetParent(transform, false);
            _seatAt = new GameObject("Seat").transform; _seatAt.SetParent(_set, false);
            _coals ??= new Material(Shader.Find("Posht/Coals")) { name = "Cook_Coals" };
            Vector3 eye; float pitch, fov;
            switch (dish)
            {
                case Dish.Bread: BreadSet(out eye, out pitch, out fov); break;
                case Dish.Kebab: KebabSet(out eye, out pitch, out fov); break;
                default: PlovSet(out eye, out pitch, out fov); break;
            }
            _seatAt.position = eye;
            _seat.Sit(_seatAt, Vector3.zero, dish == Dish.Bread ? 180f : 0f, pitch, 60f, fov, () => { BuildHud(); _began = Time.time; });
            return true;
        }

        void Finish()
        {
            if (_over) return;
            _over = true; _overAt = Time.time; Stars = CookLogic.Stars(Average);
            Say(Stars switch { 3 => "Мастер! Лучше и не бывает", 2 => "Хорошая работа, ука!", 1 => "Есть можно. В другой раз выйдет лучше", _ => "Ничего, научишься" }, 3f);
            Sound.Ui(Stars switch { 3 => "st_order_best", 0 => "st_fail", _ => "st_order_done" });
        }

        /// <summary>Уйти от огня: досрочно — без награды.</summary>
        public void Leave()
        {
            if (!Playing || _seat.Busy || !_seat.Seated) return;
            int stars = _over ? Stars : -1; var dish = _now.Dish; var done = _done;
            _seat.Stand(_backAt, _backYaw, () =>
            {
                _now = null; _done = null; Quiet(false);
                if (_hud) Destroy(_hud.gameObject);
                if (_set) Destroy(_set.gameObject);
                foreach (var g in _spawned) if (g) Destroy(g); _spawned.Clear();
                foreach (var h in _hidden) if (h) h.SetActive(true); _hidden.Clear();
                Clear();
            });
            if (stars < 0) { done?.Invoke(-1); return; }
            if (done == null && stars > 0 && _orders)
            {
                int pay = stars * 2500; _orders.Progress.AddMoney(pay); _orders.Progress.AddXp(stars * 12);
                _events.Publish(new HintMessage($"+{pay:N0} сум и {stars * 12} опыта за помощь у огня".Replace(',', ' ')));
            }
            Finished?.Invoke(dish, stars);
            done?.Invoke(stars);
        }

        readonly List<GameObject> _hidden = new();
        void Hide(Transform place, string name) { foreach (var t in place.GetComponentsInChildren<Transform>()) if (t.name == name) { t.gameObject.SetActive(false); _hidden.Add(t.gameObject); } }

        void Clear() { _loaves.Clear(); _slots.Clear(); _skewers.Clear(); _bowls.Clear(); _layers.Clear(); _fire = null; foreach (var l in _loops) l.Stop(0.8f); _loops.Clear(); _hiss = _bubble = null; _sparks = null; _pad = null; _ring = null; _lid = null; _ladle = null; _fanT = null; }

        void Mark(float q, float bake)
        {
            _marks.Add(q);
            int i = _marks.Count - 1; if (i < _pips.Count) _pips[i].color = Color.Lerp(new Color(0.75f, 0.2f, 0.12f), new Color(0.45f, 0.85f, 0.35f), q);
            Say(CookLogic.Word(bake), 1.6f);
            if (q > 0.85f) UiSound.Coin(1f + 0.05f * i); else if (q > 0.45f) UiSound.Click(); else UiSound.Error();
        }

        void Say(string s, float sec) { if (_word) { _word.text = Loc.T(s); _wordUntil = Time.time + sec; } }

        // ---------------------------------------------------------------- общий кадр

        void Update()
        {
            if (!Playing || !_hud || _seat.Busy) return;
            float dt = Time.deltaTime; if (dt <= 0f) return;
            var kb = UnityEngine.InputSystem.Keyboard.current; if (kb != null && kb.backspaceKey.wasPressedThisFrame) { Leave(); return; }
            _word.enabled = Time.time < _wordUntil;
            if (_over) { if (Time.time - _overAt > 3.4f) Leave(); }
            else switch (_now.Dish) { case Dish.Bread: BreadStep(dt); break; case Dish.Kebab: KebabStep(dt); break; default: PlovStepFrame(dt); break; }
            _fan = Mathf.MoveTowards(_fan, 0f, dt * 0.8f);
            _coals.SetFloat("_Fan", _fan); if (_hiss != null) _hiss.Volume = _hissVol * (1f + 0.6f * _fan);
            if (Time.time > _popAt) { _popAt = Time.time + UnityEngine.Random.Range(0.35f, 1.6f) * (1f - 0.6f * _fan); Hear(_now.Dish == Dish.Kebab && UnityEngine.Random.value < 0.6f ? "sizzle_drop" : "fire_pop", UnityEngine.Random.Range(0.5f, 1f)); }
            if (_fire) _fire.intensity = _fireBase * (0.82f + 0.18f * Mathf.PerlinNoise(Time.time * 5f, 3f) + 0.14f * Mathf.PerlinNoise(Time.time * 13f, 8f) + 0.7f * _fan);
        }

        float _fireBase;

        void LateUpdate() { PumpTextures(); if (Playing) FxLight(); }

        Light Fire(Vector3 at, float range, float power)
        {
            var l = new GameObject("Fire").AddComponent<Light>(); l.transform.SetParent(_set, false); l.transform.position = at;
            l.type = LightType.Point; l.color = new Color(1f, 0.48f, 0.17f); l.range = range; _fireBase = power; l.intensity = power; l.shadows = LightShadows.None;
            return _fire = l;
        }

        /// <summary>Длящийся голос очага: замолкает вместе с игрой.</summary>
        SoundLoop Sing(string cue, Vector3 at, float vol) { var l = Sound.Loop(cue, null, at, vol); _loops.Add(l); return l; }
        void Hiss(string cue, Vector3 at, float vol) { _hiss = Sing(cue, at, vol); _hissVol = vol; }
        /// <summary>Звук под руками повара.</summary>
        void Hear(string cue, float vol = 1f, float pitch = 1f) => Sound.Play(cue, _seatAt.position + _cam.transform.forward * 0.7f, vol, pitch);

        /// <summary>Искры над огнём: медленно вверх, гаснут.</summary>
        ParticleSystem Sparks(Vector3 at, float radius, float rate, float rise)
        {
            var ps = Fx("Sparks", FxMat("spark", Tex(32, (x, y) => { float k = Mathf.Clamp01(1f - Mathf.Sqrt(x * x + y * y)); return new Color(1f, 1f, 1f, k * k); }), true, 3f, 0f), 200);
            ps.transform.position = at; var main = ps.main; main.startLifetime = Rnd(0.6f, 1.7f); main.startSize = Rnd(0.003f, 0.009f); main.startSpeed = 0f; main.startColor = new Color(1f, 0.55f, 0.16f, 1f);
            var sh = ps.shape; sh.enabled = true; sh.shapeType = ParticleSystemShapeType.Sphere; sh.radius = radius;
            var v = ps.velocityOverLifetime; v.enabled = true; v.space = ParticleSystemSimulationSpace.World; v.x = Rnd(-0.12f, 0.12f); v.y = Rnd(rise * 0.5f, rise * 1.4f); v.z = Rnd(-0.12f, 0.12f);
            var ns = ps.noise; ns.enabled = true; ns.strength = 0.25f; ns.frequency = 1.6f; var c = ps.colorOverLifetime; c.enabled = true; c.color = Grad((0f, Color.white), (0.6f, new Color(1f, 0.5f, 0.3f, 0.9f)), (1f, new Color(1f, 0.2f, 0.1f, 0f)));
            var em = ps.emission; em.rateOverTime = rate; ps.Play(); return _sparks = ps;
        }

        void Puff() => _txPuff ??= Tex(128, (x, y) => { float k = Mathf.Clamp01(1f - Mathf.Sqrt(x * x + y * y)), n = Fbm(x * 2.5f + 9f, y * 2.5f + 9f); return new Color(1f, 1f, 1f, Mathf.SmoothStep(0f, 1f, k * 1.3f) * Mathf.Clamp01(n * 1.6f - 0.2f)); });

        /// <summary>Горка углей: неровные куски разного размера.</summary>
        Mesh CoalMesh(Func<int, (Vector3 at, float r)> where, int n)
        {
            var h = new Heap();
            for (int i = 0; i < n; i++)
            {
                var (at, r) = where(i);
                h.Add(Food.Cinnamon, Hash(i, 3), at, Quaternion.Euler(Hash(i, 4, 0f, 360f), Hash(i, 5, 0f, 360f), Hash(i, 6, 0f, 360f)), new Vector3(r * Hash(i, 7, 1f, 1.7f), r * Hash(i, 8, 0.6f, 1f), r), 9, 6, 0.55f, 0f, 0.42f, i * 1.3f);
            }
            var m = h.Build("Cook_Coals"); m.RecalculateNormals(); return m;
        }

        static Mesh Inside(Mesh m) { var t = m.triangles; for (int i = 0; i < t.Length; i += 3) (t[i], t[i + 1]) = (t[i + 1], t[i]); m.triangles = t; m.RecalculateNormals(); return m; }

        int _picked = -1;
        /// <summary>На что смотрят: ближайшая к середине экрана точка, не дальше max градусов.</summary>
        int Pick(int n, Func<int, Vector3?> at, float max)
        {
            int best = -1; float d = max; var eye = _cam.transform.position; var f = _cam.transform.forward;
            for (int i = 0; i < n; i++)
            {
                if (at(i) is not { } p) continue;
                float a = Vector3.Angle(p - eye, f) - (i == _picked ? 1.2f : 0f);           // выбранное держится чуть дольше
                if (a < d) { d = a; best = i; }
            }
            return _picked = best;
        }

        // ---------------------------------------------------------------- надписи

        readonly List<Canvas> _quiet = new(); GameObject _info;
        /// <summary>У огня мешают карта, кошелёк и карточка заказа: остаются только кнопки, обзор и надписи игры.</summary>
        void Quiet(bool on)
        {
            if (on)
            {
                var hud = FindAnyObjectByType<MobileHud>(); _info = hud ? hud.transform.Find("SafeArea/Info")?.gameObject : null;
                foreach (var c in FindObjectsByType<Canvas>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                    if (c.enabled && c.isRootCanvas && c.renderMode != RenderMode.WorldSpace && !(hud && c.transform == hud.transform) && c.name is not ("SeatVeil" or "MenuCanvas" or "PhotoCanvas" or "RewardCanvas")) { c.enabled = false; _quiet.Add(c); }
            }
            else { foreach (var c in _quiet) if (c) c.enabled = true; _quiet.Clear(); }
            if (_info) _info.SetActive(!on);
        }

        void BuildHud()
        {
            Quiet(true);
            _hud = Ui.Canvas("CookHud", 60, transform);
            var top = Ui.Panel(_hud, "Top", new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -92f), new Vector2(760f, 128f));
            _title = Ui.Label(top, Loc.T(_now.Title), 34, TextAnchor.UpperCenter, UiSkin.Gold, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -14f), new Vector2(700f, 44f), true);
            _hint = Ui.Label(top, Loc.T(_now.How), 24, TextAnchor.UpperCenter, UiSkin.Cream, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -58f), new Vector2(700f, 32f));
            int n = _now.Dish switch { Dish.Bread => Loaves, Dish.Kebab => SkewerCount, _ => CookLogic.Plov.Length + 1 };
            _pips.Clear();
            for (int i = 0; i < n; i++)
            {
                var p = Ui.Rect(top, "Pip", new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2((i - (n - 1) / 2f) * 34f, 12f), new Vector2(26f, 26f)).gameObject.AddComponent<Image>();
                p.sprite = UiSkin.StarMark; p.color = new Color(1f, 1f, 1f, 0.22f); p.raycastTarget = false; _pips.Add(p);
            }
            // готовность того, на что смотришь: зелёное — в самый раз
            _bar = Ui.Rect(_hud, "Bar", new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 60f), new Vector2(480f, 26f)).gameObject.AddComponent<Image>(); UiSkin.DressPanel(_bar); _bar.raycastTarget = false;
            _zone = Ui.Rect(_bar.transform, "Zone", new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(480f * CookLogic.Low / 2f, 0f), new Vector2(480f * (CookLogic.High - CookLogic.Low) / 2f, 14f)).gameObject.AddComponent<Image>(); _zone.color = new Color(0.42f, 0.80f, 0.34f, 0.95f); _zone.raycastTarget = false;
            _needle = Ui.Rect(_bar.transform, "Needle", new Vector2(0f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(8f, 38f)).gameObject.AddComponent<Image>(); _needle.color = UiSkin.Gold; _needle.raycastTarget = false;
            _cross = Ui.Rect(_hud, "Cross", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(20f, 20f)).gameObject.AddComponent<Image>(); _cross.sprite = UiSkin.StarMark; _cross.color = new Color(1f, 0.9f, 0.6f, 0.7f); _cross.raycastTarget = false;
            _word = Ui.Label(_hud, "", 40, TextAnchor.MiddleCenter, Color.white, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 190f), new Vector2(900f, 60f), true);
            _word.gameObject.AddComponent<Outline>().effectColor = new Color(0f, 0f, 0f, 0.7f);
            Ui.Button(_hud, Loc.T("УЙТИ"), UiSkin.Brick, Leave, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-28f, -28f), new Vector2(170f, 64f), 26);
        }

        void ShowBar(float? bake)
        {
            if (!_bar) return;
            if (_bar.gameObject.activeSelf != bake.HasValue) _bar.gameObject.SetActive(bake.HasValue);
            if (bake is { } b) _needle.rectTransform.anchoredPosition = new Vector2(Mathf.Clamp01(b / 2f) * 480f, 0f);
        }
    }
}
