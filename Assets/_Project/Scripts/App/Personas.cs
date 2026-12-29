using System;
using System.Collections.Generic;
using Posht.Core.Events;
using Posht.Gameplay.Cart;
using Posht.Gameplay.Items;
using Posht.Gameplay.NPC;
using Posht.Graphics;
using Posht.UI;
using UnityEngine;
using Kind = Posht.App.PersonaTable.Kind;
using Thing = Posht.App.PersonaTable.Thing;

namespace Posht.App
{
    /// <summary>
    /// Постоянные знакомые на базаре (2026-12-24): пекарь, кузнец и старик из чайханы. У каждого цепочка из четырёх поручений (<see cref="PersonaTable"/>):
    /// принести, отнести, приготовить. Судьбы переплетены, а за последнее поручение у места появляется памятный подарок — он остаётся навсегда.
    /// Вещи и подарки — из мастерской <see cref="StageKit"/> (Personas.Things). Прогресс: «&lt;SavePrefix&gt;persona.&lt;id&gt;».
    /// </summary>
    [DefaultExecutionOrder(310)]
    public sealed partial class Personas : StageKit
    {
        sealed class Who { public PersonaTable.Persona P; public Transform Actor, Star; public Vector3 Talk, Gift; public float Yaw, GiftYaw; public int Done; public Quaternion Rest; public GameObject Reward; }

        const float TalkRadius = 1.7f, GiveRadius = 2.6f;

        readonly List<Who> _who = new(); readonly Dictionary<string, Vector3> _where = new();
        Transform _player; SeatView _seat; EventBus _events; ChorsuOrders _orders; PlayerCartController _cart; MobileHud _hud; WorldSpeech _speech; Cooking _cook;
        OrderUi _ui; Who _talk; Who _busy; bool _cooked; CargoItem _item; float _until;

        public static Personas Current { get; private set; }
        public bool Talking => _ui && _ui.OfferVisible;
        /// <summary>Начатое поручение (автопрогон).</summary>
        public PersonaTable.Step Active => _busy?.P.Steps[_busy.Done];
        public CargoItem Item => _item;
        public int Count => _who.Count;
        public int Finished { get { int n = 0; foreach (var w in _who) if (w.Done >= w.P.Steps.Length) n++; return n; } }
        public int DoneOf(string id) => _who.Find(w => w.P.Id == id)?.Done ?? -1;
        public Vector3 Where(string id) => _where[id];

        public static Personas Install(Camera cam, Atmosphere atm, Transform player, SeatView seat, FootContext foot, EventBus events, ChorsuOrders orders, PlayerCartController cart, MobileHud hud, Cooking cook)
        {
            if (AutoRun.Filming || !orders || !foot) return null;
            var p = new GameObject("[Personas_Live]").AddComponent<Personas>();
            p._cam = cam; p._atm = atm; p._player = player; p._seat = seat; p._events = events; p._orders = orders; p._cart = cart; p._hud = hud; p._cook = cook;
            var places = GameObject.Find("[Places]")?.transform; Transform bake = places ? places.Find("Bakery") : null, craft = places ? places.Find("Crafts") : null, food = places ? places.Find("Food") : null;
            var elder = GameObject.Find("[Personas]")?.transform.Find("Elder");
            void Add(string id, Transform actor, Transform place, Vector3 talk, Vector3 gift, float giftYaw)
            {
                if (!actor || !place) { Debug.LogWarning($"[Personas] нет места для {id}"); return; }
                var w = new Who { P = Array.Find(PersonaTable.All, x => x.Id == id), Actor = actor, Talk = place.TransformPoint(talk), Gift = place.TransformPoint(gift), GiftYaw = place.eulerAngles.y + giftYaw, Rest = actor.rotation };
                w.Done = Mathf.Clamp(PlayerPrefs.GetInt(p.Key(id), 0), 0, w.P.Steps.Length); p._who.Add(w); p._where[id] = w.Talk;
            }
            if (AutoRun.On || orders.SavePrefix.Contains("smoke")) foreach (var x in PersonaTable.All) PlayerPrefs.DeleteKey(p.Key(x.Id));                    // автопрогон — с чистого листа
            var ovens = bake ? bake.Find("People_Bakers/Ovens") : null;
            Add("baker", ovens && ovens.childCount > 1 ? ovens.GetChild(1) : null, bake, new Vector3(1.5f, 0f, 3.0f), new Vector3(-6.9f, 0f, 4.7f), 0f);
            Add("smith", craft ? craft.Find("People_Craft_Smith/Smith_Actor") : null, craft, new Vector3(-2.6f, 0f, 2.7f), new Vector3(-3.25f, 0f, 2.75f), 0f);
            Add("elder", elder ? elder.GetComponentInChildren<FaceAnimator>(true)?.transform : null, elder, new Vector3(0.1f, 0f, 1.5f), new Vector3(2.1f, 0f, 0.55f), 0f);
            // новые знакомые стоят у края прохода, спиной к прилавкам: дорогу тачке не перегораживают
            var crowd = FindAnyObjectByType<NpcDirector>();
            void Stand(string id, string model, string spot, Vector3 shift)
            {
                var mid = OrderSpots.Get(spot, Vector3.zero) + shift; var pf = crowd ? Array.Find(crowd.prefabs, x => x && x.name.EndsWith(model)) : null;
                if (!pf) { Add(id, null, null, default, default, 0f); return; }
                if (UnityEngine.AI.NavMesh.SamplePosition(mid, out var on, 4f, UnityEngine.AI.NavMesh.AllAreas)) mid = on.position;
                var at = mid; var look = Vector3.forward;
                if (UnityEngine.AI.NavMesh.FindClosestEdge(mid, out var edge, UnityEngine.AI.NavMesh.AllAreas) && edge.distance > 0.3f)
                { look = mid - edge.position; look.y = 0f; look.Normalize(); at = edge.position + look * 0.15f; }
                var place = new GameObject("Friend_" + id).transform; place.SetParent(p.transform, false); at.y = Ground(at); place.SetPositionAndRotation(at, Quaternion.LookRotation(look));
                var a = Instantiate(pf.gameObject, at, place.rotation, place); a.name = pf.name;
                var npc = a.GetComponent<MarketNpc>(); if (npc) npc.enabled = false;
                var ag = a.GetComponent<UnityEngine.AI.NavMeshAgent>(); if (ag) ag.enabled = false;
                foreach (var c in a.GetComponentsInChildren<Collider>()) c.enabled = false;
                Add(id, a.transform, place, new Vector3(0f, 0f, 1.1f), new Vector3(1.35f, 0f, 0.15f), 0f);
            }
            Stand("tailor", "_Opa", Posht.Gameplay.Economy.OrderTable.Spots.Textiles, new Vector3(0f, 0f, 5f));
            Stand("singer", "_ElderWhite", Posht.Gameplay.Economy.OrderTable.Spots.Domes, new Vector3(3f, 0f, 3f));
            Stand("doctor", "_Granny", Posht.Gameplay.Economy.OrderTable.Spots.FruitRows, new Vector3(5f, 0f, 0f));
            p._where["wholesale"] = OrderSpots.Get(Posht.Gameplay.Economy.OrderTable.Spots.Wholesale, Vector3.zero) + new Vector3(2f, 0f, 0f);
            if (food) p._where["flour"] = food.TransformPoint(9.6f, 0f, 2.9f);
            if (bake) p._where["coal"] = bake.TransformPoint(7.0f, 0f, 4.2f);
            p._where["donkey"] = ChorsuRiding.DonkeyPos + new Vector3(1.6f, 0f, 0f); p._where["feast"] = new Vector3(-6.5f, 0f, 81.5f);
            foreach (var w in p._who) if (hud) hud.AddMapPlace(w.Talk, GameIcon.Action, new Color(0.86f, 0.62f, 0.16f));
            foot.Uses.Insert(0, p.Use);
            if (cook) cook.Finished += p.Cooked;
            if (SpeakerPortrait.Current) SpeakerPortrait.Current.Other = () => p.Talking && p._talk != null ? p._talk.Actor : null;
            Current = p;
            Debug.Log($"[Personas] знакомых {p._who.Count} из {PersonaTable.All.Length}");
            return p;
        }

        string Key(string id) => _orders.SavePrefix + "persona." + id;

        void Start() { foreach (var w in _who) if (w.Done >= w.P.Steps.Length) Reward(w); }

        void OnDestroy() { if (Current == this) Current = null; if (_cook) _cook.Finished -= Cooked; }

        // ---------------------------------------------------------------- разговор

        FootUse? Use()
        {
            if (_seat && (_seat.Busy || _seat.Seated) || _cook && _cook.Playing || Talking) return null;
            if (_cart && (_cart.Carried || _cart.IsHarnessed)) return null;
            foreach (var w in _who)
                if (w.Done < w.P.Steps.Length && (_player.position - w.Talk).sqrMagnitude < TalkRadius * TalkRadius && w.Actor.gameObject.activeInHierarchy)
                    return new FootUse("ПОГОВОРИТЬ", GameIcon.Action, () => Talk(w.P.Id));
            return null;
        }

        public void Talk(string id)
        {
            var w = _who.Find(x => x.P.Id == id); if (w == null || w.Done >= w.P.Steps.Length) return;
            if (_busy == w && _cooked) { Complete(); return; }
            var s = w.P.Steps[w.Done];
            if (Locked(w))
            {
                Card(w, w.P.Name, "Ассалому алейкум. Мы с тобой мало знакомы, ука. Поработай, пусть люди о тебе расскажут, тогда и поговорим.", $"Нужно уважение: {_orders.Progress.Respect}/{w.P.Respect}", ("ХОП, ЗАЙДУ ПОЗЖЕ", UiSkin.Blue, Close));
                return;
            }
            if (_busy != null && _busy != w) { Hint("Сначала закончи начатое поручение"); return; }
            string details = $"Поручение {w.Done + 1} из {w.P.Steps.Length} · Награда {Sum(s.Pay)} сум" + (s.Seconds > 0f ? $" · Срок {ChorsuOrders.Clock(s.Seconds)}" : "") + "\n" + s.Task;
            if (_busy == w) Card(w, s, s.Ask, details, ("ПОМОГУ!", UiSkin.Leaf, Close));
            else Card(w, s, s.Ask, details, ("ПОМОГУ!", UiSkin.Leaf, () => { Close(); Begin(w); }), ("ПОЗЖЕ", UiSkin.Blue, Close));
        }

        /// <summary>Взяться за следующее поручение без карточки (автопрогон).</summary>
        public void Take(string id) { var w = _who.Find(x => x.P.Id == id); if (w != null && w.Done < w.P.Steps.Length) Begin(w); }
        public void CloseCard() => Close();

        /// <summary>Пока не заслужил уважения — здоровается, но дел не доверяет. Начатую цепочку не закрываем.</summary>
        bool Locked(Who w) => w.Done == 0 && _busy != w && _orders.Progress.Respect < w.P.Respect;

        void Card(Who w, PersonaTable.Step s, string words, string details, params (string, Color, Action)[] buttons) => Card(w, Loc.T(w.P.Name) + " · " + Loc.T(s.Title), words, details, buttons);

        void Card(Who w, string title, string words, string details, params (string, Color, Action)[] buttons)
        {
            if (!_ui)
            {
                _ui = OrderUi.Create(transform); _ui.OfferToggled += () => { if (_ui.OfferCollapsed) Close(); };              // крестик закрывает совсем
                if (SpeakerPortrait.Current) _ui.SetPortrait(SpeakerPortrait.Current.Picture);
            }
            if (_orders.Ui.OfferVisible) _orders.Ui.CollapseOffer();
            _talk = w; _ui.ShowOffer(Loc.T(title), "«" + Loc.T(words) + "»", details, buttons);
        }

        void Close() { if (_ui) _ui.HideOffer(); }

        void Hint(string s) => _events.Publish(new HintMessage(s));
        static string Sum(int n) => n.ToString("#,0", System.Globalization.CultureInfo.InvariantCulture).Replace(',', ' ');

        // ---------------------------------------------------------------- поручение

        void Begin(Who w)
        {
            if (_busy != null || _orders.State == ChorsuOrders.Phase.Active && w.P.Steps[w.Done].Kind == Kind.Carry && _cart.IsHarnessed) { Hint("Руки должны быть свободны"); return; }
            _busy = w; _cooked = false; var s = w.P.Steps[w.Done];
            if (s.Kind == Kind.Carry) { PlaceItem(s); _until = s.Seconds > 0f ? Time.time + s.Seconds : 0f; }
            Hint(s.Task); Aim();
        }

        /// <summary>Вещь ждёт у того, кто её отдаёт.</summary>
        void PlaceItem(PersonaTable.Step s)
        {
            if (_item) DropItem();
            var at = _where[s.From]; var to = _player.position - at; to.y = 0f;
            if (_who.Exists(w => w.P.Id == s.From)) at += (to.sqrMagnitude > 0.04f && to.magnitude < 3f ? to.normalized : Vector3.zero) * 0.1f + Vector3.right * 0.55f;
            at.y = Ground(at) + 0.02f;
            var go = new GameObject("Quest_" + s.Thing); go.transform.position = at + Vector3.up * CargoFactory.MelonRadius;
            _item = CargoFactory.BuildMelon(go); _item.itemId = "quest"; _item.Init(_events);
            Make(s.Thing, go.transform);
            _item.Release(go.transform.position, Quaternion.Euler(0f, 30f, 0f), placedByPlayer: true);
        }

        void DropItem() { if (!_item) return; if (_cart.Carried == _item) _cart.DropCarried(); Destroy(_item.gameObject); _item = null; }

        Vector3 Target()
        {
            var s = Active; if (_cooked) return _busy.Talk;
            if (s.Kind == Kind.Cook) return _cook && _cook.Place(s.Dish) is { } c ? c : _busy.Talk;
            return _item && _item.IsCarried ? _where[s.To] : _item ? _item.transform.position : _where[s.From];
        }

        void Aim() { if (_hud && _orders.State != ChorsuOrders.Phase.Active) _hud.SetMapTarget(_busy != null ? Target() : null); }

        void Cooked(Dish dish, int stars)
        {
            if (_busy == null || Active.Kind != Kind.Cook || Active.Dish != dish || _cooked) return;
            if (stars < 2) { Hint("Повар просит хотя бы две звезды. Попробуй ещё раз"); return; }
            _cooked = true; Hint("Готово! Вернись за похвалой"); Aim();
        }

        void Complete()
        {
            var w = _busy; var s = Active; DropItem(); _busy = null; _cooked = false; _until = 0f;
            w.Done++; PlayerPrefs.SetInt(Key(w.P.Id), w.Done); PlayerPrefs.Save();
            bool last = w.Done >= w.P.Steps.Length; int xp = last ? 120 : 50, respect = last ? 4 : 2;
            _orders.Progress.AddMoney(s.Pay); _orders.Progress.AddXp(xp); _orders.Progress.AddRespect(respect); GameSound.Sting("st_task");
            if (_ui) _ui.HideStrip();
            var by = _who.Find(x => x.P.Id == s.To) ?? w;
            string details = $"Получено: {Sum(s.Pay)} сум · +{xp} опыта · обрў +{respect}" + (w.Done >= w.P.Steps.Length ? $"\nЗнакомые на базаре: {Finished} из {PersonaTable.All.Length}" : "");
            Card(by, s, s.Reply, details, ("НА ЗДОРОВЬЕ!", UiSkin.Leaf, Close));
            var face = by.Actor.GetComponentInChildren<FaceAnimator>(); if (face) { PeopleSound.Word(face, true, "rahmat"); face.Express(FaceAnimator.Mood.Smile, 6f); face.Speak(3f); }
            if (w.Done >= w.P.Steps.Length) Reward(w);
            if (_hud && _orders.State != ChorsuOrders.Phase.Active) _hud.SetMapTarget(null);
        }

        /// <summary>Для съёмки: подарок знакомого сразу или все вещи из поручений на столе перед пекарней.</summary>
        public void Show(string id)
        {
            var w = _who.Find(x => x.P.Id == id); if (w != null) { Reward(w); return; }
            if (id != "things") return;
            var table = ClothTable(new Vector3(62f, 0f, -29f), 0f, 3.0f, 0.8f, -1); int i = 0;
            foreach (Thing t in Enum.GetValues(typeof(Thing))) if (t != Thing.None) { var g = new GameObject("Show_" + t).transform; g.SetParent(table, false); g.localPosition = new Vector3(-1.32f + 0.235f * i++, CargoFactory.MelonRadius, 0f); Make(t, g); }
        }

        void Reward(Who w) { if (!w.Reward) w.Reward = Gift(w); }

        // ---------------------------------------------------------------- каждый кадр

        float _nextAim;

        void Update()
        {
            float dt = Time.deltaTime; if (dt <= 0f) return;
            foreach (var w in _who)
            {
                bool near = w.Actor.gameObject.activeInHierarchy && (_player.position - w.Talk).sqrMagnitude < 9f && (Talking && _talk == w || (_player.position - w.Talk).sqrMagnitude < 3f);
                if (w.P.Id == "baker")
                {   // пекарь отворачивается от печи к гостю
                    var to = _player.position - w.Actor.position; to.y = 0f;
                    w.Actor.rotation = Quaternion.RotateTowards(w.Actor.rotation, near && to.sqrMagnitude > 0.1f ? Quaternion.LookRotation(to) : w.Rest, dt * 200f);
                }
                Star(w, dt);
            }
            if (Talking && (_player.position - _talk.Talk).sqrMagnitude > 64f && (_player.position - _talk.Actor.position).sqrMagnitude > 64f) Close();
            if (_busy == null) return;
            var s = Active;
            if (s.Kind == Kind.Carry)
            {
                if (!_item || _item.transform.position.y < -8f) PlaceItem(s);
                var goal = _where[s.To]; var d = _item.transform.position - goal; d.y = 0f;
                if ((_item.IsCarried || _item.IsSpilled || s.From != s.To) && d.sqrMagnitude < GiveRadius * GiveRadius && Picked) { Picked = false; Complete(); return; }
                if (_item.IsCarried) Picked = true;
                if (_until > 0f && Time.time > _until) { Hint("Не успел: остыло. Вернись, попробуем ещё раз"); DropItem(); _busy = null; _until = 0f; Picked = false; if (_ui) _ui.HideStrip(); Aim(); return; }
            }
            if (Time.time > _nextAim) { _nextAim = Time.time + 0.5f; Aim(); }
            Strip(s);
        }

        /// <summary>Вещь уже брали в руки: без этого стоящая у цели посылка сдалась бы сама.</summary>
        bool Picked { get; set; }

        void Strip(PersonaTable.Step s)
        {
            if (!_ui) return;
            if (_orders.State == ChorsuOrders.Phase.Active || _cook && _cook.Playing || !_cam) { _ui.HideStrip(); return; }
            var to = Target() - _cam.transform.position; to.y = 0f; var f = _cam.transform.forward; f.y = 0f;
            _ui.SetStrip(Loc.T(_cooked ? "Готово! Вернись за похвалой" : s.Task) + $" · {to.magnitude:0} м" + (_until > 0f ? " · " + ChorsuOrders.Clock(_until - Time.time) : ""), Vector3.SignedAngle(f, to, Vector3.up), _until > 0f && _until - Time.time < 30f);
        }

        void LateUpdate() => PumpTextures();
    }
}
