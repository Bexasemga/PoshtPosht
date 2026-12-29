using System;
using System.Collections.Generic;
using System.Linq;
using Posht.Audio;
using Posht.Core;
using Posht.Core.Events;
using Posht.Gameplay.Cart;
using Posht.Gameplay.Economy;
using Posht.Gameplay.Items;
using Posht.Gameplay.NPC;
using Posht.Gameplay.Player;
using Posht.Riding;
using Posht.UI;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Posht.App
{
    /// <summary>
    /// Ф9 — игровой цикл базара: продавец даёт заказ → игрок везёт товар покупателю (тачкой через толпу или на ишаке) →
    /// таймер → оплата по формуле GDD 2.5 → экран итога (звёзды, деньги) → следующий заказ.
    /// Первые три заказа — учебные уровни с растущей сложностью (<see cref="OrderTable"/>), дальше — повторяемые.
    /// Прогресс (кошелёк, опыт, звёзды) — <see cref="PlayerProgress"/> в PlayerPrefs, переживает перезапуск.
    /// Ставится кодом из ChorsuSceneInstaller, сцену не трогает.
    /// </summary>
    public sealed class ChorsuOrders : MonoBehaviour
    {
        public enum Phase { Offer, Active, Result }

        /// <summary>Радиус сдачи и «остановился» по транспорту.</summary>
        const float CartRadius = 3.8f, CartStop = 0.6f;
        const float DonkeyRadius = 5f, DonkeyStop = 1.6f;
        const float VanRadius = 9f, VanStop = 1.2f;

        public static ChorsuOrders Current { get; private set; }

        EventBus _events;
        CartPhysics _cart;
        CartCargoZone _cargo;
        PlayerCartController _cartCtl;
        Rigidbody _playerRb;
        ChorsuRiding _riding;
        NpcDirector _crowd;
        OrderUi _ui;
        Text _questTitle, _questBody, _money, _respect, _level;
        readonly List<(Rigidbody body, Vector3 pos, Quaternion rot)> _startPoses = new();
        CargoItem[] _melons;
        Vector3 _metro;
        GameObject _beacon, _giver, _customer;
        Transform _beaconTop;
        StallSeller _customerSeller;
        bool _customerEngaged;
        float _lastSpeed;
        int _shownMoney = -1, _shownXp = -1, _shownRespect = -1;

        public PlayerProgress Progress { get; private set; }
        public OrderDef Order { get; private set; }
        public Phase State { get; private set; }
        public OrderUi Ui => _ui;
        public Vector3 Target { get; private set; }
        /// <summary>Кто даёт заказ (для портрета и мимики в торге).</summary>
        public Transform Giver => _giver ? _giver.transform : null;
        MobileHud _hud;

        /// <summary>Опт по часам HUD: утром дешевле, вечером дороже (BazaarClock). От него — штраф за потерянный товар.</summary>
        int WholesaleNow(OrderDef o) => Mathf.RoundToInt(o.WholesalePrice * BazaarClock.WholesaleFactor(_hud ? _hud.GameMinutes : 9 * 60f));
        public float Elapsed { get; private set; }
        public float Limit { get; private set; }
        public float Distance { get; private set; }
        /// <summary>Состояние груза в хурджуне/араве/кузове (для тачки — по дыням), 0..1.</summary>
        public float Condition { get; private set; } = 1f;
        public int LastStars { get; private set; }
        public int LastPay { get; private set; }
        public int LastDelivered { get; private set; }
        /// <summary>Множитель цены после торга (1 — как предложили). Выставляет торг перед «Взять».</summary>
        public float PriceMultiplier { get; set; } = 1f;
        /// <summary>Префикс ключей сохранения: в автопрогоне свой, чтобы не трогать сохранение игрока.</summary>
        public string SavePrefix { get; private set; }

        public event Action<OrderDef> Accepted;
        public event Action<OrderDef, int> Finished;
        /// <summary>Перед показом карточки заказа (торг подменяет кнопки).</summary>
        public Func<OrderDef, bool> CustomOffer;

        public static ChorsuOrders Install(EventBus events, CartPhysics cart, CargoItem[] melons, PlayerCartController cartCtl,
                                           ChorsuRiding riding, NpcDirector crowd, MobileHud hud)
        {
            var go = new GameObject("[ChorsuOrders]");
            var o = go.AddComponent<ChorsuOrders>();
            o._events = events;
            o._cart = cart;
            o._cargo = cart.GetComponent<CartCargoZone>();
            o._hud = hud;
            o._melons = melons;
            o._cartCtl = cartCtl;
            o._playerRb = cartCtl.GetComponent<Rigidbody>();
            o._riding = riding;
            o._crowd = crowd;
            o._metro = cartCtl.transform.position;
            bool smoke = Environment.GetCommandLineArgs().Any(a => a.Trim().ToLowerInvariant() is "-smoketest" or "-v4shots" or "-menushots");
            o.SavePrefix = smoke ? "posht.smoke." : "posht.";
            o.Progress = new PlayerProgress(new PlayerPrefsStore(), o.SavePrefix);
            if (smoke) o.Progress.ResetAll();
            o._ui = OrderUi.Create(go.transform); o._ui.Bell = "st_order_new";
            o._ui.NextPressed += o.Next;
            o._ui.OfferToggled += o.RefreshQuest;
            o._ui.RetryPressed += o.Retry;
            if (hud)
            {
                o._questTitle = FindText(hud.transform, "QuestPanel", "Title");
                o._questBody = FindText(hud.transform, "QuestPanel", "Body");
                o._money = FindText(hud.transform, "Money", "Text");
                o._respect = FindText(hud.transform, "Respect", "Text");
                o._level = FindText(hud.transform, "Level", "Text");
            }
            return o;
        }

        void Awake() => Current = this;
        void OnDestroy() { if (Current == this) Current = null; }

        void Start()
        {
            Record(_playerRb);
            Record(_cart.Body);
            _melons = BalancedOrder(_melons);
            foreach (var m in _melons) if (m) Record(m.Body);
            BuildBeacon();
            BuildShop();
            if (_riding) _riding.SetArava(Progress.Owns(OwnedTransport.Arava));
            ShowOffer(Progress.Completed);
        }

        /// <summary>HUD — после всех изменений кадра (сдача заказа в Update), чтобы кошелёк на экране не отставал.</summary>
        void LateUpdate()
        {
            _ui.SetCompact(_riding && _riding.Ride && _riding.Ride.Riding != null);
            RefreshStats();
        }

        /// <summary>
        /// Места в кузове по порядку загрузки: сначала нижний ярус; в ярусе средний ряд, задний (над ножками), последним передний.
        /// Иначе неполная партия ложится вся впереди оси, и стоящая тачка клюёт носом.
        /// </summary>
        CargoItem[] BalancedOrder(CargoItem[] items)
        {
            Vector3 Local(CargoItem m) => _cart.transform.InverseTransformPoint(m.transform.position);
            var real = items.Where(m => m).ToArray();
            if (real.Length < 3) return real;
            float min = real.Min(m => Local(m).z), max = real.Max(m => Local(m).z), mid = (min + max) * 0.5f, row = (max - min) * 0.2f;
            return real.OrderBy(m => Mathf.Round(Local(m).y * 12f)).ThenBy(m => { float z = Local(m).z - mid; return z > row ? 2 : z < -row ? 1 : 0; })
                       .ThenBy(m => Mathf.Round(Mathf.Abs(Local(m).x) * 20f)).ThenBy(m => Local(m).x).ToArray();
        }

        void Record(Rigidbody rb) { if (rb) _startPoses.Add((rb, rb.position, rb.rotation)); }

        // ------------------------------------------------------------ карточка заказа

        public void ShowOffer(int index)
        {
            Order = OrderTable.Get(index, Progress.Owns(OwnedTransport.Donkey), Progress.Owns(OwnedTransport.Arava), Progress.Owns(OwnedTransport.Van),
                                   _hud && _hud.GameMinutes is > 5 * 60 and < 10 * 60, Progress.Level, Progress.Respect);
            State = Phase.Offer;
            PriceMultiplier = 1f;
            _ui.HideResult();
            _ui.HideStrip();
            HideBeacon();
            PlaceGiver();
            if (CustomOffer != null && CustomOffer(Order)) { RefreshQuest(); return; }
            _ui.ShowOffer($"{Order.Title}", $"{Order.Giver}: «{Order.Intro}»", OfferDetails(Order),
                ("ВЗЯТЬ ЗАКАЗ", OrderUi.Green, () => Accept()));
            RefreshQuest();
        }

        /// <summary>Что везём, куда, срок и примерная оплата (при доставке в срок и целым).</summary>
        public string OfferDetails(OrderDef o, float priceMultiplier = 1f)
        {
            EstimateRoute(o, out float dist, out float limit);
            var est = DeliveryPay.Compute(dist, o.Units, o.Transport, o.Kind, limit, 1f, 0, WholesaleNow(o), 0.5f, 0f, priceMultiplier * o.PayFactor);
            string kind = o.Kind switch { OrderKind.Fragile => " · хрупкое", OrderKind.Urgent => " · срочно", OrderKind.Bulk => " · крупный", _ => "" };
            string how = o.Transport switch { TransportRef.Donkey => o.LentTransport ? "ишак (дают на время)" : "ишак", TransportRef.Van => "микровэн", _ => "тачка" };
            return $"{o.Amount} → {o.Customer} · ~{dist:0} м · срок {Clock(limit)} · {how}{kind}{(o.PayFactor > 1f ? " · уважаемый заказчик" : "")}\nОплата в срок: ~{PlayerProgress.FormatSum(est.Total)}{WholesaleNote()}";
        }

        string WholesaleNote()
        {
            float f = BazaarClock.WholesaleFactor(_hud ? _hud.GameMinutes : 9 * 60f);
            return f < 0.99f ? " · утро: опт дешевле, потеря стоит меньше" : f > 1.01f ? " · вечер: опт дороже" : "";
        }

        void EstimateRoute(OrderDef o, out float dist, out float limit)
        {
            var from = OrderSpots.Get(o.GiverSpot, _metro);
            var to = OrderSpots.Get(o.TargetSpot, _metro);
            dist = OrderSpots.PathLength(from, to, o.Transport == TransportRef.Van);
            limit = DeliveryPay.TimeLimit(dist, o.Units, o.Transport) * LevelPerks.Time(Progress.Level);
        }

        // ------------------------------------------------------------ старт заказа

        public void Accept()
        {
            if (State != Phase.Offer || Order == null) return;
            _ui.HideOffer();
            var ride = _riding ? _riding.Ride : null;
            var wanted = WantedVehicle(Order);
            if (ride != null && ride.Riding != null && (ride.Riding != wanted || Order.OwnStall)) ride.Dismount();   // своя партия всегда стартует от оптовки, даже если уже сидишь верхом у лавки
            _cartCtl.ForceReset();

            switch (Order.Transport)
            {
                case TransportRef.Cart:
                    var shift = CartStart(Order);
                    foreach (var (body, pos0, rot0) in _startPoses)
                    {
                        Vector3 pos = shift.MultiplyPoint3x4(pos0); Quaternion rot = shift.rotation * rot0;
                        body.transform.SetParent(null, true);
                        body.position = pos; body.rotation = rot;
                        body.transform.SetPositionAndRotation(pos, rot);
                        if (!body.isKinematic) { body.linearVelocity = Vector3.zero; body.angularVelocity = Vector3.zero; }
                    }
                    LoadCart(Order);
                    _cargo.ResetHold();
                    break;
                case TransportRef.Donkey when _riding && _riding.Donkey:
                    if (ride.Riding == null)
                    {
                        if (Order.OwnStall) ResetDonkey(OrderSpots.Get(Order.GiverSpot, _metro), 90f);
                        else ResetDonkey(ChorsuRiding.DonkeyPos, ChorsuRiding.DonkeyYaw);
                        PutPlayer(_riding.Donkey.MountPoint - _riding.Donkey.transform.right * 1.3f);
                    }
                    _riding.Donkey.GetComponent<DonkeyRide>().Brain.Tense = true; // в важной доставке ишак не капризничает
                    break;
                case TransportRef.Van when _riding && _riding.Van:
                    if (ride.Riding == null)
                    {
                        _riding.Van.GetComponent<ArcadeCar>().ResetTo(_riding.VanSpot, Quaternion.Euler(0f, ChorsuRiding.VanYaw, 0f));
                        PutPlayer(_riding.Van.MountPoint - _riding.Van.transform.right * 0.8f);
                    }
                    break;
            }
            Physics.SyncTransforms();

            var from = OrderSpots.Get(Order.GiverSpot, _metro);
            Target = OrderSpots.Get(Order.TargetSpot, _metro);
            Distance = OrderSpots.PathLength(from, Target, Order.Transport == TransportRef.Van);
            Limit = DeliveryPay.TimeLimit(Distance, Order.Units, Order.Transport) * LevelPerks.Time(Progress.Level);
            Elapsed = 0f;
            Condition = 1f;
            _lastSpeed = 0f;
            ShowBeacon(Target);
            if (_hud) _hud.SetMapTarget(Target);
            PlaceCustomer(Target, from);
            State = Phase.Active;
            _events?.Publish(new HintMessage(Order.OwnStall ? "Партия твоя. Вези к лавке!" : $"Заказ принят: {Order.Amount} → {Order.Customer}"));
            Accepted?.Invoke(Order);
            RefreshQuest();
        }

        IMountable WantedVehicle(OrderDef o) => !_riding ? null : o.Transport switch
        {
            TransportRef.Donkey => _riding.Donkey,
            TransportRef.Van => _riding.Van,
            _ => null,
        };

        void ResetDonkey(Vector3 pos, float yaw)
        {
            var d = _riding.Donkey;
            var rb = d.GetComponent<Rigidbody>();
            if (rb) { rb.position = pos; rb.linearVelocity = Vector3.zero; }
            d.transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, yaw, 0f));
            d.GetComponent<DonkeyRide>().ResetYaw(yaw);
        }

        void PutPlayer(Vector3 p)
        {
            if (Physics.Raycast(p + Vector3.up * 2f, Vector3.down, out var hit, 5f, 1 << ProjectLayers.Environment, QueryTriggerInteraction.Ignore)) p.y = hit.point.y + 0.02f;
            _playerRb.position = p;
            _playerRb.transform.position = p;
            _playerRb.linearVelocity = Vector3.zero;
        }

        // ------------------------------------------------------------ в пути

        void Update()
        {
            DevKeys();
            if (_hud) _hud.ShowShout(!_ui.OfferVisible);
            if (State != Phase.Active) { AnimateBeacon(); return; }
            Elapsed += Time.deltaTime;
            AnimateBeacon();

            if (!Carrier(out var pos, out var vel, out float radius, out float stop)) return;
            float speed = new Vector2(vel.x, vel.z).magnitude;
            TrackCondition(speed);
            float dist = Flat(pos - Target).magnitude;

            var player = _playerRb.transform.position;
            if (_customerSeller && !_customerEngaged && Flat(player - Target).magnitude < 7f) { _customerSeller.Engage(_playerRb.transform); _customerEngaged = true; }

            if (dist < radius && speed < stop) { Complete(false); return; }
            if (!Order.OwnStall && Elapsed > 1.5f * Limit) { Complete(true); return; }

            var cam = Camera.main;
            float bearing = 0f;
            if (cam)
            {
                var f = Flat(cam.transform.forward); var to = Flat(Target - cam.transform.position);
                if (f.sqrMagnitude > 1e-4f && to.sqrMagnitude > 1e-4f) bearing = Vector3.SignedAngle(f, to, Vector3.up);
            }
            string cargo = Order.Transport == TransportRef.Cart ? $"{_cargo.Count()}/{Order.Units}" : $"груз {Condition * 100f:0}%";
            if (Order.OwnStall) _ui.SetStrip($"{Order.Customer} · {dist:0} м · {cargo}", bearing, false);
            else _ui.SetStrip($"{Order.Customer} · {Clock(Elapsed)} / {Clock(Limit)} · {dist:0} м · {cargo}", bearing, Elapsed > Limit);
        }

        bool Carrier(out Vector3 pos, out Vector3 vel, out float radius, out float stop)
        {
            pos = vel = Vector3.zero; radius = CartRadius; stop = CartStop;
            switch (Order.Transport)
            {
                case TransportRef.Donkey when _riding && _riding.Donkey:
                    pos = _riding.Donkey.transform.position;
                    vel = _riding.Donkey.GetComponent<DonkeyRide>().Velocity;
                    radius = DonkeyRadius; stop = DonkeyStop;
                    return true;
                case TransportRef.Van when _riding && _riding.Van:
                    pos = _riding.Van.transform.position;
                    vel = _riding.Van.GetComponent<Rigidbody>().linearVelocity;
                    radius = VanRadius; stop = VanStop;
                    return true;
                case TransportRef.Cart:
                    pos = _cart.transform.position;
                    vel = _cart.Body.linearVelocity;
                    return true;
            }
            return false;
        }

        /// <summary>
        /// Груз без отдельных тел (хурджун ишака, арава, кузов машины): резкое торможение (удар) мнёт груз,
        /// рывок и галоп трясут. Тачка считается по настоящим дыням.
        /// </summary>
        void TrackCondition(float speed)
        {
            if (Order.Transport == TransportRef.Cart) { _cargo.CountWithCondition(out float avg); Condition = avg; _lastSpeed = speed; return; }
            float dt = Time.deltaTime;
            if (_lastSpeed - speed > 4.5f) Damage(0.12f, "Груз тряхнуло!");
            _lastSpeed = speed;
            if (Order.Transport == TransportRef.Donkey && _riding && _riding.Donkey)
            {
                var gait = _riding.Donkey.GetComponent<DonkeyRide>().Brain.Gait;
                if (gait == Gait.Dash) Condition -= 0.035f * dt;
                else if (gait == Gait.Gallop) Condition -= 0.008f * dt;
            }
            if (Order.Melts && Limit > 1f) Condition -= 0.32f / Limit * dt;          // лёд тает: к сроку останется две трети
            Condition = Mathf.Clamp01(Condition);
        }

        /// <summary>Повредить груз (удар, столкновение с людьми).</summary>
        public void Damage(float amount, string hint = null)
        {
            if (State != Phase.Active) return;
            Condition = Mathf.Clamp01(Condition - amount);
            if (hint != null) _events?.Publish(new HintMessage(hint));
        }

        // ------------------------------------------------------------ сдача и итог

        void Complete(bool late)
        {
            if (Order.OwnStall) { CompleteHaul(); return; }
            int units = Order.Units, delivered, lost;
            float avg;
            if (Order.Transport == TransportRef.Cart)
            {
                delivered = Mathf.Min(units, _cargo.CountWithCondition(out avg));
                lost = units - delivered;
            }
            else
            {
                avg = Condition;
                lost = Condition < 0.5f ? Mathf.Min(units, Mathf.CeilToInt(units * (0.5f - Condition) * 2f)) : 0;
                delivered = units - lost;
            }
            int stars = late ? 0 : DeliveryPay.Stars(Elapsed, Limit, delivered, units, avg);
            float tip = stars == 3 ? 0.05f + (Progress.Respect >= RespectPerks.Tips ? 0.05f : 0f) + LevelPerks.Tip(Progress.Level) : 0f;
            var pay = DeliveryPay.Compute(Distance, units, Order.Transport, Order.Kind, Elapsed, avg, lost, WholesaleNow(Order),
                                          Order.Tutorial ? 0.5f : 1f, tip, PriceMultiplier * Order.PayFactor);
            int total = late || delivered == 0 ? 0 : pay.Total;
            int levelBefore = Progress.Level, moreXp = LevelPerks.OrderXp(levelBefore, stars);
            Progress.RecordOrder(Order.Index, stars, total, moreXp);
            LastStars = stars; LastPay = total; LastDelivered = delivered;
            State = Phase.Result;
            _ui.HideStrip();
            HideBeacon();
            if (_customerSeller && _customerEngaged) { _customerSeller.Release(); _customerEngaged = false; }
            if (Order.Transport == TransportRef.Donkey && _riding && _riding.Donkey) _riding.Donkey.GetComponent<DonkeyRide>().Brain.Tense = false;

            string title = late ? "Опоздал…" : stars == 0 ? "Не довёз" : stars == 3 ? "Отлично!" : "Доставлено!";
            var body = new System.Text.StringBuilder();
            if (stars > 0) body.AppendLine($"{Order.Customer}: «{Order.Thanks}»");
            else body.AppendLine(late ? $"{Order.Customer} не дождался. Попробуй ещё раз." : "Товар не доехал.");
            body.AppendLine($"Довёз {delivered} · уронил {units - delivered} · состояние {avg * 100f:0}% · время {Clock(Elapsed)} из {Clock(Limit)}");
            if (total > 0)
            {
                body.Append($"Оплата: +{PlayerProgress.FormatSum(total)}  (база {Num(pay.Base)} × скорость {pay.KSpeed:0.00} × качество {pay.Q:0.00}");
                if (Mathf.Abs(PriceMultiplier - 1f) > 0.001f) body.Append($" × торг {PriceMultiplier:0.00}");
                if (Order.PayFactor > 1f) body.Append($" × почёт {Order.PayFactor:0.00}");
                if (pay.Penalty > 0) body.Append($" − штраф {Num(pay.Penalty)}");
                if (pay.Tip > 0) body.Append($" + чаевые {Num(pay.Tip)}");
                body.AppendLine(")");
            }
            body.AppendLine($"Кошелёк: {PlayerProgress.FormatSum(Progress.Money)} · Ур. {Progress.Level} (+{PlayerProgress.XpForDelivery(stars) + moreXp} опыта)");
            if (Progress.Level > levelBefore) body.AppendLine($"НОВЫЙ УРОВЕНЬ {Progress.Level}! {LevelPerks.Of(Progress.Level)}");
            _ui.ShowResult(title, stars, body.ToString().TrimEnd(), stars > 0);
            Finished?.Invoke(Order, stars);
            RefreshQuest();
        }

        // ------------------------------------------------------------ своя партия с оптовки

        StockRun _run; StallBusiness _biz;

        /// <summary>Повезти оплаченную партию с оптовки к своей лавке. Другой заказ в пути — нельзя.</summary>
        public bool StartHaul(StockRun run, StallBusiness biz, TransportRef transport)
        {
            if (State == Phase.Active || run == null || run.Paid <= 0) return false;
            _run = run; _biz = biz;
            Order = new OrderDef
            {
                Index = Progress.Completed, OwnStall = true, Title = "Товар для лавки", Giver = "Оптовик", Customer = "Моя лавка",
                GiverSpot = OrderTable.Spots.Wholesale, TargetSpot = OrderTable.Spots.MyStall, Goods = "ящик", GoodsFew = "ящика", GoodsPlural = "ящиков",
                Units = run.Crates, Kind = OrderKind.Normal, Transport = transport, Look = CargoLook.Crate,
            };
            State = Phase.Offer; PriceMultiplier = 1f;
            _ui.HideResult();
            Accept();
            return true;
        }

        /// <summary>Бросить свою партию: оптовик вернёт половину денег.</summary>
        public int AbandonHaul()
        {
            if (State != Phase.Active || !Order.OwnStall) return 0;
            int back = _run.Abandon(Progress);
            EndTrip();
            ShowOffer(Progress.Completed);
            return back;
        }

        void CompleteHaul()
        {
            bool cart = Order.Transport == TransportRef.Cart; int units = _run.Units, paid = _run.Paid;
            float Whole(int slot) => !cart ? Condition : slot < _melons.Length && _melons[slot] is { } m && m && m.gameObject.activeInHierarchy && !m.IsCarried && _cargo.Contains(m.transform.position) ? 1f - m.Damage : 0f;
            int got = _run.Unload(_biz, Whole, out int lost), stars = StockRun.Stars(got, units), level = Progress.Level;
            Progress.AddXp(StockRun.Xp(stars));
            LastStars = stars; LastPay = 0; LastDelivered = got;
            EndTrip();
            if (cart) foreach (var m in _melons) if (m) m.gameObject.SetActive(false);        // ящики разобрали на прилавок
            State = Phase.Result;
            var body = new System.Text.StringBuilder();
            body.AppendLine($"На прилавке: {got} из {units}");
            body.AppendLine($"Партия стоила {PlayerProgress.FormatSum(paid)}");
            body.AppendLine(lost > 0 ? $"Побилось в дороге на {PlayerProgress.FormatSum(lost)}: это твои деньги" : "Ничего не побил — вся прибыль твоя");
            body.AppendLine($"+{StockRun.Xp(stars)} опыта");
            if (Progress.Level > level) body.AppendLine($"НОВЫЙ УРОВЕНЬ {Progress.Level}! {LevelPerks.Of(Progress.Level)}");
            _ui.ShowResult(stars == 0 ? "Всё разбил…" : "Товар в лавке!", stars, body.ToString().TrimEnd(), true);
            Finished?.Invoke(Order, stars);
            RefreshQuest();
        }

        void EndTrip()
        {
            State = Phase.Result;
            _ui.HideStrip();
            HideBeacon();
            if (Order.Transport == TransportRef.Donkey && _riding && _riding.Donkey) _riding.Donkey.GetComponent<DonkeyRide>().Brain.Tense = false;
        }

        /// <summary>Груз по заказу: сколько мест, какой вид. Лишние тела спрятаны.</summary>
        void LoadCart(OrderDef o)
        {
            for (int i = 0; i < _melons.Length; i++)
            {
                var m = _melons[i]; if (!m) continue;
                bool on = i < o.Units;
                if (m.gameObject.activeSelf != on) m.gameObject.SetActive(on);
                m.ResetState();
                if (!on) continue;
                if (CargoSkins.Current) CargoSkins.Current.Dress(m, o.Look, o.OwnStall ? _run.GoodAt(i) : -1);
                _cargo.Track(m);
            }
        }

        /// <summary>Сдвиг стартовой расстановки (игрок, тачка, груз): у метро — как в сцене, иначе — свободное место у точки, носом к дороге.</summary>
        Matrix4x4 CartStart(OrderDef o)
        {
            if (o.GiverSpot == OrderTable.Spots.Metro || _startPoses.Count < 2) return Matrix4x4.identity;
            var from = OrderSpots.Get(o.GiverSpot, _metro); var to = OrderSpots.Get(o.TargetSpot, _metro);
            var (_, cp, cr) = _startPoses[1];
            float baseGround = cp.y; if (Physics.Raycast(cp + Vector3.up, Vector3.down, out var h0, 4f, 1 << ProjectLayers.Environment, QueryTriggerInteraction.Ignore)) baseGround = h0.point.y;
            var path = new UnityEngine.AI.NavMeshPath();
            for (int ring = 0; ring < 7; ring++)
                for (int a = 0; a < (ring == 0 ? 1 : 8); a++)
                {
                    var p = from + Quaternion.Euler(0f, 45f * a, 0f) * Vector3.forward * (1.5f * ring);
                    if (!UnityEngine.AI.NavMesh.SamplePosition(p, out var hit, 1f, UnityEngine.AI.NavMesh.AllAreas)) continue;
                    p = hit.position; Ground(ref p);
                    var dir = Flat(to - p);
                    if (UnityEngine.AI.NavMesh.CalculatePath(p, to, UnityEngine.AI.NavMesh.AllAreas, path) && path.corners.Length > 1) dir = Flat(path.corners[1] - p);
                    if (dir.sqrMagnitude < 0.01f) continue;
                    var rot = Quaternion.LookRotation(dir);
                    if (Physics.CheckBox(p + Vector3.up * 0.95f - rot * Vector3.forward * 0.5f, new Vector3(0.65f, 0.6f, 1.7f), rot, 1 << ProjectLayers.Environment, QueryTriggerInteraction.Ignore)) continue;
                    var turn = rot * Quaternion.Inverse(Quaternion.Euler(0f, cr.eulerAngles.y, 0f));
                    return Matrix4x4.TRS(new Vector3(p.x, p.y + cp.y - baseGround, p.z), turn, Vector3.one) * Matrix4x4.Translate(-cp);
                }
            Debug.LogWarning($"[ChorsuOrders] у точки {o.GiverSpot} нет места для тачки — старт у метро");
            return Matrix4x4.identity;
        }

        /// <summary>Отказаться от предложенного заказа (после неудачного торга) — следующий по списку.</summary>
        public void Skip() { if (State == Phase.Offer && Order != null) ShowOffer(Order.Index + 1); }
        public void Next() { if (State == Phase.Result) ShowOffer(Progress.Completed); }
        public void Retry() { if (State == Phase.Result) ShowOffer(Order.Index); }

        // ------------------------------------------------------------ люди: продавец и покупатель

        void PlaceGiver()
        {
            var at = OrderSpots.Get(Order.GiverSpot, _metro);
            if (Order.GiverSpot == OrderTable.Spots.Metro && _startPoses.Count > 1)
            {
                // у тачки на старте, справа, лицом к игроку
                var cartPos = _startPoses[1].pos; var cartRot = _startPoses[1].rot;
                at = cartPos + cartRot * new Vector3(1.8f, 0f, 0.6f);
            }
            else at += Vector3.right * 1.8f;
            if (!_giver) _giver = ClonePerson("FruitSeller", "Giver_KarimAka");
            if (!_giver) return;
            Ground(ref at);
            var look = Flat(_playerRb.position - at);
            _giver.transform.SetPositionAndRotation(at, look.sqrMagnitude > 0.01f ? Quaternion.LookRotation(look) : Quaternion.identity);
        }

        void PlaceCustomer(Vector3 target, Vector3 from)
        {
            _customerEngaged = false;
            if (_customer && _customer.name != "SaidAka") Destroy(_customer);
            _customer = null; _customerSeller = null;
            if (Order.OwnStall) return;
            if (Order.TargetSpot == OrderTable.Spots.SaidStall && _crowd)
            {
                var said = _crowd.transform.Find("SaidAka");
                if (said) { _customer = said.gameObject; _customerSeller = said.GetComponent<StallSeller>(); return; }
            }
            _customer = ClonePerson("SpiceSeller", "Customer_" + Order.Customer);
            if (!_customer) return;
            var dir = Flat(target - from).normalized;
            if (dir.sqrMagnitude < 0.01f) dir = Vector3.forward;
            var side = Vector3.Cross(Vector3.up, dir);
            var p = target + side * 1.7f + dir * 1.2f;
            Ground(ref p);
            _customer.transform.SetPositionAndRotation(p, Quaternion.LookRotation(-dir));
            _customerSeller = _customer.GetComponent<StallSeller>();
        }

        /// <summary>Копия продавца из толпы (модель с аниматором): без коллайдеров и препятствий NavMesh — в проходе не мешает.</summary>
        GameObject ClonePerson(string modelHint, string name)
        {
            if (!_crowd || _crowd.poiSellers == null) return null;
            StallSeller src = _crowd.poiSellers.FirstOrDefault(s => s && s.transform.Find(modelHint));
            src ??= _crowd.poiSellers.FirstOrDefault(s => s);
            if (!src) return null;
            var go = Instantiate(src.gameObject);
            go.name = name;
            foreach (var c in go.GetComponentsInChildren<Collider>()) c.enabled = false;
            foreach (var ob in go.GetComponentsInChildren<UnityEngine.AI.NavMeshObstacle>()) Destroy(ob);
            return go;
        }

        static void Ground(ref Vector3 p)
        {
            if (Physics.Raycast(p + Vector3.up * 3f, Vector3.down, out var hit, 6f, 1 << ProjectLayers.Environment, QueryTriggerInteraction.Ignore)) p.y = hit.point.y;
        }

        // ------------------------------------------------------------ маяк над целью

        void BuildBeacon()
        {
            _beacon = new GameObject("[OrderBeacon]");
            Renderer src = null; // материал для маяка — обычный (не Posht/Textured: у него массивы текстур, маяк стал бы «деревянным»)
            foreach (var r0 in _cart.GetComponentsInChildren<Renderer>())
                if (r0.sharedMaterial && r0.sharedMaterial.shader && r0.sharedMaterial.shader.name != "Posht/Textured") { src = r0; break; }
            Material mat = src && src.sharedMaterial ? new Material(src.sharedMaterial) : null;
            if (mat)
            {
                if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", null);
                if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", OrderUi.Gold);
                mat.color = OrderUi.Gold;
            }
            Part(PrimitiveType.Cylinder, new Vector3(0f, 5f, 0f), new Vector3(0.12f, 5f, 0.12f));
            Part(PrimitiveType.Cylinder, new Vector3(0f, 0.04f, 0f), new Vector3(2.6f, 0.015f, 2.6f));
            _beaconTop = Part(PrimitiveType.Cube, new Vector3(0f, 10.6f, 0f), new Vector3(0.7f, 0.7f, 0.7f));
            _beacon.SetActive(false);

            Transform Part(PrimitiveType t, Vector3 pos, Vector3 scale)
            {
                var g = GameObject.CreatePrimitive(t);
                Destroy(g.GetComponent<Collider>());
                g.transform.SetParent(_beacon.transform, false);
                g.transform.localPosition = pos; g.transform.localScale = scale;
                var r = g.GetComponent<MeshRenderer>();
                if (mat) r.sharedMaterial = mat;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                r.receiveShadows = false;
                return g.transform;
            }
        }

        void ShowBeacon(Vector3 p) { if (!_beacon) return; _beacon.transform.position = p; _beacon.SetActive(true); }
        void HideBeacon() { if (_beacon) _beacon.SetActive(false); if (_hud) _hud.SetMapTarget(null); }

        void AnimateBeacon()
        {
            if (!_beacon || !_beacon.activeSelf) return;
            _beaconTop.localRotation = Quaternion.Euler(45f, Time.time * 90f, 45f);
            _beaconTop.localPosition = new Vector3(0f, 10.6f + Mathf.Sin(Time.time * 2.5f) * 0.3f, 0f);
        }

        // ------------------------------------------------------------ HUD

        void RefreshQuest()
        {
            if (_questTitle) _questTitle.text = Order == null ? "ЗАКАЗ" : Order.OwnStall ? "ТОВАР ДЛЯ ЛАВКИ" : Order.Tutorial ? $"УРОВЕНЬ {Order.Index + 1} ИЗ {OrderTable.TutorialCount}" : $"ЗАКАЗ {Order.Index + 1}";
            if (_questBody && Order != null)
                _questBody.text = State switch
                {
                    Phase.Active when Order.OwnStall => "Вези ящики к своей лавке. Что разобьёшь — твой убыток.",
                    Phase.Active => $"Вези {Order.Amount}: {Order.Customer}. Иди к золотому столбу.",
                    Phase.Result => "Готово! Жми «Дальше».",
                    _ => _ui.OfferCollapsed ? $"{Order.Giver} ждёт. Жми «Заказ» справа." : GoalLine() ?? $"{Order.Giver} даёт заказ. Жми «Взять заказ».",
                };
        }

        /// <summary>Пока заказ не взят, на табло — большая цель.</summary>
        string GoalLine() => !Order.Tutorial && CareerMode.Current && CareerMode.Current.Path.Now is { } s ? $"Большая цель: {s.Title}" : null;
        public void RefreshGoal() => RefreshQuest();

        /// <summary>Финал: игрок и первая тачка — там, где всё начиналось.</summary>
        public void PutAtStart()
        {
            var ride = _riding ? _riding.Ride : null;
            if (ride != null && ride.Riding != null) ride.Dismount();
            _cartCtl.ForceReset();
            foreach (var m in _melons) if (m) m.gameObject.SetActive(false);
            for (int i = 0; i < 2 && i < _startPoses.Count; i++)
            {
                var (body, pos, rot) = _startPoses[i];
                body.position = pos; body.rotation = rot; body.transform.SetPositionAndRotation(pos, rot);
                if (!body.isKinematic) { body.linearVelocity = Vector3.zero; body.angularVelocity = Vector3.zero; }
            }
            Physics.SyncTransforms();
        }

        void RefreshStats()
        {
            if (Progress.Money != _shownMoney && _money) { _shownMoney = Progress.Money; _money.text = PlayerProgress.FormatSum(_shownMoney); }
            if (Progress.Respect != _shownRespect && _respect) { _shownRespect = Progress.Respect; _respect.text = $"Обрў {_shownRespect}"; }
            if (Progress.Xp != _shownXp && _level) { _shownXp = Progress.Xp; _level.text = $"Ур. {Progress.Level}"; }
        }

        static Text FindText(Transform root, string block, string child)
        {
            var b = FindDeep(root, block);
            var c = b ? FindDeep(b, child) : null;
            return c ? c.GetComponent<Text>() : null;
        }

        static Transform FindDeep(Transform t, string name)
        {
            if (t.name == name) return t;
            for (int i = 0; i < t.childCount; i++) { var r = FindDeep(t.GetChild(i), name); if (r) return r; }
            return null;
        }

        // ------------------------------------------------------------ лавка транспорта (П2)

        GameObject _shop;
        readonly List<(ShopEntry e, Button b, Text label)> _shopRows = new();
        Text _shopWallet;
        public bool ShopVisible => _shop && _shop.activeSelf;

        void BuildShop()
        {
            var open = _ui.MakeChip(_ui.Safe, "ТРАНСПОРТ", Posht.UI.GameIcon.Cart, new Color(0.52f, 0.74f, 0.95f), ToggleShop, 21);
            OrderUi.Place((RectTransform)open.transform, new Vector2(1f, 1f), new Vector2(-36f, -168f), new Vector2(222f, 52f), new Vector2(1f, 1f));

            var dim = _ui.Box(_ui.Root, "TransportShop", new Color(0f, 0f, 0f, 0.45f));
            OrderUi.Stretch(dim, Vector2.zero, Vector2.zero);
            dim.GetComponent<Image>().raycastTarget = true;
            _shop = dim.gameObject;
            var card = _ui.Box(dim, "Card", OrderUi.Panel);
            OrderUi.Place(card, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1000f, 660f), new Vector2(0.5f, 0.5f));
            var title = _ui.Label(card, "ЛАВКА ТРАНСПОРТА", 38, TextAnchor.UpperCenter, OrderUi.Gold, FontStyle.Bold);
            OrderUi.Stretch(title.rectTransform, new Vector2(20, 0), new Vector2(-20, -22), top: 50);
            _shopWallet = _ui.Label(card, "", 26, TextAnchor.UpperCenter, Color.white);
            OrderUi.Stretch(_shopWallet.rectTransform, new Vector2(20, 0), new Vector2(-20, -74), top: 36);
            for (int i = 0; i < TransportShop.Catalog.Length; i++)
            {
                var e = TransportShop.Catalog[i];
                var row = _ui.Box(card, "Row_" + e.Transport, new Color(1f, 1f, 1f, 0.06f));
                OrderUi.Place(row, new Vector2(0.5f, 1f), new Vector2(0f, -126f - i * 140f), new Vector2(940f, 126f), new Vector2(0.5f, 1f));
                var name = _ui.Label(row, $"{e.Name} — {PlayerProgress.FormatSum(e.Price)}", 30, TextAnchor.UpperLeft, OrderUi.Gold, FontStyle.Bold);
                OrderUi.Stretch(name.rectTransform, new Vector2(20, 0), new Vector2(-330, -12), top: 40);
                var blurb = _ui.Label(row, e.Blurb, 23, TextAnchor.UpperLeft, Color.white);
                blurb.horizontalOverflow = HorizontalWrapMode.Wrap;
                OrderUi.Stretch(blurb.rectTransform, new Vector2(20, 8), new Vector2(-330, -56));
                var entry = e;
                var b = _ui.MakeButton(row, "КУПИТЬ", OrderUi.Green, () => Buy(entry.Transport), 25);
                OrderUi.Place((RectTransform)b.transform, new Vector2(1f, 0.5f), new Vector2(-16f, 0f), new Vector2(300f, 90f), new Vector2(1f, 0.5f));
                _shopRows.Add((e, b, b.GetComponentInChildren<Text>()));
            }
            var close = _ui.MakeButton(card, "ЗАКРЫТЬ", OrderUi.Red, ToggleShop, 28);
            OrderUi.Place((RectTransform)close.transform, new Vector2(0.5f, 0f), new Vector2(0f, 24f), new Vector2(320f, 72f), new Vector2(0.5f, 0f));
            _shop.SetActive(false);
            Progress.Changed += RefreshShop;
        }

        public void ToggleShop()
        {
            if (!_shop) return;
            _shop.SetActive(!_shop.activeSelf); Sound.Ui(_shop.activeSelf ? "ui_open" : "ui_close");
            if (_shop.activeSelf) RefreshShop();
        }

        void RefreshShop()
        {
            if (!_shop || !_shop.activeSelf) return;
            _shopWallet.text = $"В кошельке: {PlayerProgress.FormatSum(Progress.Money)} · ур. {Progress.Level}";
            foreach (var (e, b, label) in _shopRows)
            {
                string block = TransportShop.Block(Progress, e);
                b.interactable = block == null;
                label.text = block == null ? "КУПИТЬ" : Progress.Owns(e.Transport) ? "ТВОЙ" : block.ToUpperInvariant();
                b.GetComponent<Image>().color = block == null ? OrderUi.Green : Progress.Owns(e.Transport) ? new Color(0.25f, 0.4f, 0.28f) : new Color(0.3f, 0.3f, 0.3f);
            }
        }

        /// <summary>Купить транспорт (кнопка лавки и автопрогон). Арава сразу цепляется к ишаку.</summary>
        public bool Buy(OwnedTransport t)
        {
            if (!TransportShop.TryBuy(Progress, t)) return false;
            var e = TransportShop.Get(t);
            _events?.Publish(new HintMessage($"Куплено: {e.Name}!")); // коротко: длинная подсказка наезжала на панель лавки
            if (t == OwnedTransport.Arava && _riding) _riding.SetArava(true);
            RefreshShop();
            return true;
        }

        /// <summary>
        /// Можно ли сесть на этот транспорт: свой — да; ишак ещё и на время учебного заказа «на ишаке».
        /// Текст — на кнопку посадки вместо «СЕСТЬ».
        /// </summary>
        public string MountBlock(IMountable v)
        {
            if (!_riding || v == null) return null;
            if (ReferenceEquals(v, _riding.Donkey))
            {
                if (Progress.Owns(OwnedTransport.Donkey)) return null;
                if (State == Phase.Active && Order != null && Order.Transport == TransportRef.Donkey) return null;
                return "ЧУЖОЙ ИШАК";
            }
            if (ReferenceEquals(v, _riding.Van)) return Progress.Owns(OwnedTransport.Van) ? null : "НЕ ТВОЯ";
            return null;
        }

        // ------------------------------------------------------------ отладка и автопрогон

        void DevKeys()
        {
            var kb = Keyboard.current;
            if (kb == null) return;
            if (kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame)
            {
                if (State == Phase.Offer) Accept(); // Enter — взять по текущей цене (и с торгом)
                else if (State == Phase.Result) { if (LastStars > 0) Next(); else Retry(); }
            }
            if (!Debug.isDebugBuild && !Application.isEditor) return;
            if (kb.f8Key.wasPressedThisFrame && State == Phase.Active) TeleportCarrierToTarget(); // F8 — «довезти» (проверка цикла)
            if (kb.f7Key.wasPressedThisFrame) // F7 — +500 000 сум и +1000 опыта (проверка лавки)
            {
                Progress.AddMoney(500_000);
                Progress.AddXp(1000);
                _events?.Publish(new HintMessage($"Отладка: кошелёк {PlayerProgress.FormatSum(Progress.Money)}, ур. {Progress.Level}"));
            }
        }

        /// <summary>Перенести транспорт с грузом к покупателю (автопрогон и F8 в dev-сборке). Тачку — вместе с дынями.</summary>
        public void TeleportCarrierToTarget()
        {
            if (State != Phase.Active) return;
            var target = Target;
            switch (Order.Transport)
            {
                case TransportRef.Cart:
                    _cartCtl.ForceReset();
                    var start = _cart.Body.position;
                    float groundStart = start.y, groundTarget = target.y;
                    if (Physics.Raycast(start + Vector3.up, Vector3.down, out var h0, 4f, 1 << ProjectLayers.Environment, QueryTriggerInteraction.Ignore)) groundStart = h0.point.y;
                    if (Physics.Raycast(target + Vector3.up * 2f, Vector3.down, out var h1, 5f, 1 << ProjectLayers.Environment, QueryTriggerInteraction.Ignore)) groundTarget = h1.point.y;
                    var delta = new Vector3(target.x - start.x, groundTarget - groundStart + 0.04f, target.z - start.z);
                    var bodies = new List<Rigidbody> { _cart.Body };
                    foreach (var m in _cargo.Tracked) if (m && !m.IsCarried && _cargo.Contains(m.transform.position)) bodies.Add(m.Body);
                    foreach (var b in bodies)
                    {
                        b.position += delta; b.transform.position += delta;
                        b.linearVelocity = Vector3.zero; b.angularVelocity = Vector3.zero;
                    }
                    PutPlayer(target - _cart.transform.forward * 2.2f);
                    break;
                case TransportRef.Donkey when _riding && _riding.Donkey:
                    ResetDonkey(target, _riding.Donkey.transform.eulerAngles.y);
                    break;
                case TransportRef.Van when _riding && _riding.Van:
                    _riding.Van.GetComponent<ArcadeCar>().ResetTo(target + Vector3.up * 0.05f, _riding.Van.transform.rotation);
                    break;
            }
            Physics.SyncTransforms();
        }

        public static string Clock(float s) { s = Mathf.Max(0f, s); return $"{(int)(s / 60f)}:{(int)(s % 60f):00}"; }
        static string Num(int v) => v.ToString("#,0", System.Globalization.CultureInfo.InvariantCulture).Replace(',', ' ');
        static Vector3 Flat(Vector3 v) => new(v.x, 0f, v.z);
    }
}
