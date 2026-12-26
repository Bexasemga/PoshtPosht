using System.Collections.Generic;
using Posht.Core.Events;
using Posht.Gameplay.Economy;
using Posht.UI;
using UnityEngine;

namespace Posht.App
{
    /// <summary>
    /// Новые места на улице: канатоходцы, ряд ремесленников, блошиный рынок, двор махалли. Расстановка — «[Places]» из генератора
    /// (ChorsuPlacesBuilder); здесь — включение людей по расстоянию, музыка у каната, подсказки и находки на блошином рынке.
    /// Дети места: «Decor» стоит всегда, «People…» — рядом с камерой, «Show…» — издалека (канатоходца видно с площади).
    /// </summary>
    public sealed class StreetPlaces : MonoBehaviour
    {
        const float PeopleRadius = 62f, ShowRadius = 150f, HintRadius = 26f;

        /// <summary>Находки: вид подстилки → две вещи. Каждую можно найти один раз (сохраняется).</summary>
        public static readonly (string kind, string what, int sum)[] Finds =
        {
            ("Samovar", "пиала с золотой рыбкой", 6000), ("Samovar", "медный кумган с чеканкой", 9000),
            ("Radio", "радиола, которая ещё поёт", 12000), ("Radio", "пластинка с дойрой", 5000),
            ("Books", "книга про Насреддина", 5000), ("Books", "значок с ласточкой", 4000),
            ("Tools", "ключ от старых ворот", 7000), ("Tools", "керосиновая лампа, почти волшебная", 8000),
            ("Carpet", "лоскут старинного сюзане", 15000), ("Carpet", "коврик-малютка", 7000),
        };
        public const int CollectionBonus = 50000;

        sealed class Group { public GameObject Go; public float R2; public Vector3 At; }
        sealed class Cloth { public Vector3 At; public int Find; }

        MobileHud _hud; EventBus _events; Transform _player; ChorsuOrders _orders; Camera _cam;
        readonly List<Group> _groups = new();
        readonly List<Cloth> _cloths = new();
        readonly List<(Vector3 at, string text)> _hints = new();
        AudioSource _music;
        float _next, _digging;
        Cloth _at;
        Vector3 _last;

        public static StreetPlaces Current { get; private set; }
        public int Found { get; private set; }
        public int ActiveGroups { get; private set; }
        public int ClothCount => _cloths.Count;
        /// <summary>Подстилка, где ещё лежит находка (для автопрогона).</summary>
        public Vector3? NextFind { get { foreach (var c in _cloths) if (c.Find >= 0) return c.At; return null; } }

        public static StreetPlaces Install(MobileHud hud, EventBus events, Transform player, Camera cam, ChorsuOrders orders, Material smoke = null)
        {
            var g = GameObject.Find("[Places]");
            if (!g) return null;
            var p = g.AddComponent<StreetPlaces>();
            p._hud = hud; p._events = events; p._player = player; p._cam = cam; p._orders = orders;
            p.Collect(smoke);
            Current = p;
            return p;
        }

        void OnDestroy() { if (Current == this) Current = null; }

        string Key(int i) => (_orders ? _orders.SavePrefix : "posht.") + "find." + i;

        /// <summary>Найдена ли вещь (страница «Находки» в меню).</summary>
        public bool HasFind(int i) => PlayerPrefs.GetInt(Key(i), 0) == 1;

        void Collect(Material smoke)
        {
            foreach (Transform place in transform)
            {
                _hints.Add((place.position, place.name switch
                {
                    "Dorvoz" => "Канатоходцы! Посмотри наверх",
                    "Crafts" => "Ряд мастеров: кузнец, гончар, резчик и бешикчи",
                    "Flea" => "Блошиный рынок. Постой у подстилки — вдруг найдёшь редкость",
                    "Bakery" => "Нонвойхона: лепёшки прямо из тандыра. Утром здесь дают заказы",
                    "Food" => "Ряд еды: плов, шашлык, самса и лагман",
                    "Domes" => "Малые купола: сухофрукты и сладости в тени",
                    "Madrasa" => "Медресе Кукельдаш. Здесь тихо: шагом, пожалуйста",
                    _ => "Двор махалли: чай, нарды и горячие лепёшки",
                }));
                var (icon, tint) = place.name switch
                {
                    "Dorvoz" => (GameIcon.MapRope, new Color(0.74f, 0.2f, 0.2f)),
                    "Crafts" => (GameIcon.MapAnvil, new Color(0.52f, 0.33f, 0.17f)),
                    "Flea" => (GameIcon.MapSamovar, new Color(0.43f, 0.28f, 0.56f)),
                    "Bakery" => (GameIcon.MapBread, new Color(0.78f, 0.48f, 0.16f)),
                    "Food" => (GameIcon.MapKazan, new Color(0.72f, 0.28f, 0.14f)),
                    "Domes" => (GameIcon.MapDome, new Color(0.1f, 0.5f, 0.56f)),
                    "Madrasa" => (GameIcon.MapDome, new Color(0.2f, 0.34f, 0.6f)),
                    _ => (GameIcon.MapHouse, new Color(0.22f, 0.48f, 0.33f)),
                };
                if (_hud) _hud.AddMapPlace(place.position, icon, tint);
                foreach (Transform c in place)
                {
                    bool people = c.name.StartsWith("People"), show = c.name.StartsWith("Show");
                    if (!people && !show) continue;
                    float r = show ? ShowRadius : PeopleRadius;
                    _groups.Add(new Group { Go = c.gameObject, R2 = r * r, At = c.position });
                }
                if (place.name == "Dorvoz")
                {
                    _music = place.gameObject.AddComponent<AudioSource>();
                    _music.clip = MusicSynth.Doira; _music.loop = true; _music.spatialBlend = 1f; _music.dopplerLevel = 0f;
                    _music.rolloffMode = AudioRolloffMode.Linear; _music.minDistance = 6f; _music.maxDistance = 58f;
                    var hero = place.Find("Show/Dorvoz_Artist"); var lamp = place.Find("Show/Projector");
                    if (hero && lamp) PlaceGlow.Follow(lamp, hero, smoke);
                }
                if (place.name == "Crafts" && place.Find("People_Craft_Smith/Hearth") is { } hearth) PlaceGlow.Forge(hearth);
                if (place.name == "Bakery" && place.Find("Glow") is { } ovens) PlaceGlow.Forge(ovens);
                foreach (var game in place.GetComponentsInChildren<BallGame>(true)) game.Player = _player;
                if (place.name != "Flea") continue;
                var seen = new Dictionary<string, int>();
                foreach (Transform t in place.Find("Decor"))
                {
                    if (!t.name.StartsWith("SM_Flea_")) continue;
                    string kind = t.name.Substring(8);
                    int cut = kind.IndexOfAny(new[] { ' ', '(', '_' });
                    if (cut > 0) kind = kind.Substring(0, cut);
                    seen.TryGetValue(kind, out int n); seen[kind] = n + 1;
                    int find = -1, k = 0;
                    for (int i = 0; i < Finds.Length; i++) if (Finds[i].kind == kind && k++ == n) find = i;
                    _cloths.Add(new Cloth { At = t.position, Find = find });
                }
            }
            if (_orders && _orders.SavePrefix.Contains("smoke")) for (int i = 0; i < Finds.Length; i++) PlayerPrefs.DeleteKey(Key(i));   // автопрогон — с чистого листа
            for (int i = 0; i < Finds.Length; i++) if (PlayerPrefs.GetInt(Key(i), 0) == 1) Found++;
        }

        void Update()
        {
            if (_music) _music.volume = GameMenu.MusicVolume * 0.7f * MetroStation.StreetHeard;
            Dig();
            if (Time.time < _next) return;
            _next = Time.time + 0.4f;
            if (!_cam) return;
            var c = _cam.transform.position;
            int on = 0;
            foreach (var g in _groups)
            {
                var d = g.At - c; d.y = 0f;
                bool near = d.sqrMagnitude < g.R2 * (g.Go.activeSelf ? 1.12f : 1f);      // запас — чтобы не мигало на границе
                if (g.Go.activeSelf != near) g.Go.SetActive(near);
                if (near) on++;
            }
            ActiveGroups = on;
            if (_music)
            {
                bool hear = (_music.transform.position - c).sqrMagnitude < 65f * 65f && _hud.GameMinutes is > 8 * 60 and < 21 * 60;
                if (hear && !_music.isPlaying) _music.Play(); else if (!hear && _music.isPlaying) _music.Stop();
            }
            if (AutoRun.On || !_player) return;
            for (int i = 0; i < _hints.Count; i++)
            {
                var d = _hints[i].at - _player.position; d.y = 0f;
                if (d.sqrMagnitude > HintRadius * HintRadius) continue;
                _events.Publish(new HintMessage(_hints[i].text));
                _hints.RemoveAt(i);
                break;
            }
        }

        /// <summary>Постоял у подстилки полторы секунды — находка. Едущий мимо не «копается».</summary>
        void Dig()
        {
            if (!_player) return;
            float dt = Time.deltaTime;
            var p = _player.position;
            bool still = dt > 1e-5f && (p - _last).magnitude / dt < 0.35f;
            _last = p;
            Cloth near = null;
            foreach (var c in _cloths)
            {
                var d = c.At - p; d.y = 0f;
                if (d.sqrMagnitude < 2.3f * 2.3f) { near = c; break; }
            }
            if (near != _at) { _at = near; _digging = 0f; }
            if (near == null || !still || near.Find < 0) return;
            _digging += dt;
            if (_digging < 1.5f) return;
            TakeFind(near.Find);
            near.Find = -1;
        }

        /// <summary>Засчитать находку: деньги, подсказка; последняя — ещё и за всю коллекцию.</summary>
        public bool TakeFind(int i)
        {
            if (PlayerPrefs.GetInt(Key(i), 0) == 1) return false;
            PlayerPrefs.SetInt(Key(i), 1);
            Found++;
            var f = Finds[i];
            bool all = Found == Finds.Length;
            int sum = f.sum + (all ? CollectionBonus : 0);
            if (_orders) _orders.Progress.AddMoney(sum);
            UiSound.Click();
            _events.Publish(new HintMessage(all ? $"Вся коллекция собрана! +{PlayerProgress.FormatSum(sum)}"
                : $"Находка {Found}/{Finds.Length}: {f.what} · +{PlayerProgress.FormatSum(sum)}"));
            return true;
        }
    }
}
