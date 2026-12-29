using System;
using System.Collections;
using System.Linq;
using Posht.Audio;
using Posht.Core.Events;
using Posht.Gameplay.Cart;
using Posht.Gameplay.Economy;
using Posht.Gameplay.NPC;
using Posht.UI;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.UI;

namespace Posht.App
{
    /// <summary>
    /// Большая цель (<see cref="Career"/>) в сцене: следит за делами, раздаёт награды уровней и уважения, говорит голосом Саид-аки.
    /// Финал: выкупил место под куполом — вечер у метро, первая тачка уходит ученику, салют. После финала ученик сам возит товар в лавку.
    /// </summary>
    public sealed class CareerMode : MonoBehaviour
    {
        ChorsuOrders _o; MyStall _stall; StallBuyers _buyers; Rival _rival; Personas _friends; EventBus _events; MobileHud _hud;
        Transform _player, _said; PlayerCartController _ctl; CartPhysics _cart; NpcDirector _crowd; SeatView _seat; TalkCard _card;
        float _hold0, _next; int _level = -1, _respect = -1; GameObject _pupil; NavMeshAgent _pupilAgent; Animator _pupilAnim; bool _toStall; float _wait;
        CanvasGroup _night; Text _nightText; RectTransform _end; Text _endBody;

        public Career Path { get; private set; }
        public bool FinalePlaying { get; private set; }
        public bool EndVisible => _end && _end.gameObject.activeSelf;
        public Transform Pupil => _pupil ? _pupil.transform : null;
        public static CareerMode Current { get; private set; }

        public static CareerMode Install(ChorsuOrders o, MyStall stall, StallBuyers buyers, Rival rival, Personas friends, EventBus events, MobileHud hud, Transform player,
                                         PlayerCartController ctl, CartPhysics cart, NpcDirector crowd, SeatView seat, FootContext foot, TalkCard card)
        {
            if (AutoRun.Filming || !o || !stall || !card) return null;
            var c = new GameObject("[Career]").AddComponent<CareerMode>();
            c._o = o; c._stall = stall; c._buyers = buyers; c._rival = rival; c._friends = friends; c._events = events; c._hud = hud; c._player = player; c._ctl = ctl; c._cart = cart; c._crowd = crowd; c._seat = seat; c._card = card;
            c._said = crowd ? crowd.transform.Find("SaidAka") : null;
            c._hold0 = cart.GetComponent<CartCargoZone>().holdAccel;
            c.Path = new Career(new PlayerPrefsStore(), o.SavePrefix);
            if (o.SavePrefix.Contains("smoke")) c.Path.Reset();
            if (foot) foot.Uses.Add(c.Use);
            stall.Hire = c.Hire; stall.HireBlock = () => c.Path.HelperBlock(o.Progress);
            c.Build(); c.Apply();
            c._level = o.Progress.Level; c._respect = o.Progress.Respect;
            return Current = c;
        }

        void OnDestroy() { if (Current == this) Current = null; }

        public CareerFacts Facts()
        {
            var p = _o.Progress;
            return new CareerFacts
            {
                Level = p.Level, Respect = p.Respect, Stall = _stall.Biz.Level, Hauls = _stall.Run.Hauls, Deals = _buyers ? _buyers.Deals : 0, RivalWins = _rival ? _rival.Wins : 0, Friends = _friends ? _friends.Finished : 0,
                Donkey = p.Owns(OwnedTransport.Donkey), Arava = p.Owns(OwnedTransport.Arava), Van = p.Owns(OwnedTransport.Van), Helper = Path.Helper, Retired = Path.Retired,
            };
        }

        /// <summary>Награды уровня, уважения и сюжета — в лавку, тачку и помощника.</summary>
        void Apply()
        {
            int l = _o.Progress.Level, r = _o.Progress.Respect; var b = _stall.Biz;
            b.Discount = LevelPerks.Discount(l) + RespectPerks.Discount(r);
            b.SpoilBonus = LevelPerks.Spoil(l);
            b.TrafficBonus = LevelPerks.Traffic(l) * RespectPerks.Traffic(r) * (Path.Retired ? 1.5f : 1f);   // второе место, под куполом
            b.ExtraRoom = RespectPerks.Room(r) + (Path.Retired ? 120 : 0);
            _stall.Helper = Path.Helper; _stall.HelperFee = Path.Retired ? 1f : 1.12f;                       // после финала партии возит ученик
            _cart.GetComponent<CartCargoZone>().holdAccel = _hold0 * LevelPerks.Hold(l);
        }

        bool Hire()
        {
            if (!Path.HireHelper(_o.Progress)) return false;
            Apply();
            _events.Publish(new HintMessage("Жасур теперь работает в твоей лавке"));
            return true;
        }

        void Update()
        {
            Walk();
            if (Time.time < _next) return;
            _next = Time.time + 0.7f;
            var p = _o.Progress;
            if (p.Level != _level || p.Respect != _respect)
            {
                if (p.Level > _level && _level > 0) _events.Publish(new HintMessage($"Уровень {p.Level}: {LevelPerks.Of(p.Level)}"));
                else foreach (var (at, text) in RespectPerks.All) if (_respect < at && p.Respect >= at) _events.Publish(new HintMessage($"Обрў {at}: {text}"));
                _level = p.Level; _respect = p.Respect; Apply();
            }
            if (_o.State == ChorsuOrders.Phase.Active || FinalePlaying) return;
            var done = Path.Check(Facts(), p);
            if (done == null) return;
            GameSound.Sting("st_goal"); Apply();
            string gain = done.Xp > 0 ? $" · +{done.Xp} опыта" : "";
            _events.Publish(new HintMessage($"Большая цель: {done.Title}{gain}"));
            _next = Time.time + 4f;                                                                          // не сыпать подсказками подряд
            _o.RefreshGoal();
        }

        // ------------------------------------------------------------------ Саид-ака
        FootUse? Use()
        {
            if (!_said || FinalePlaying || _card.Talking || _friends && _friends.Talking || _ctl.Carried || _ctl.IsHarnessed || _seat && (_seat.Busy || _seat.Seated) || _o.State == ChorsuOrders.Phase.Active) return null;
            var d = _player.position - _said.position; d.y = 0f;
            return d.sqrMagnitude > 2.6f * 2.6f || !_said.gameObject.activeInHierarchy ? null : new FootUse("САИД-АКА", GameIcon.Action, Talk);
        }

        public void Talk()
        {
            var s = Path.Now;
            if (s == null) { _card.Show(_said, "Саид-ака", "Прихожу иногда посидеть. Не за прилавком, просто так. Хорошо у тебя, уста.", "Место под куполом твоё", ("РАХМАТ, УСТОЗ!", UiSkin.Leaf, null)); return; }
            if (Path.PlaceReady)
            {
                bool can = _o.Progress.CanAfford(Career.PlacePrice);
                string price = PlayerProgress.FormatSum(Career.PlacePrice);
                if (can) _card.Show(_said, "Саид-ака", s.Words, $"Место под куполом: {price}", ($"ПО РУКАМ, УСТОЗ!", UiSkin.Leaf, () => Finale()), ("ДАЙ ПОДУМАТЬ", UiSkin.Blue, null));
                else _card.Show(_said, "Саид-ака", s.Words, $"Место под куполом: {price}\nВ кошельке: {PlayerProgress.FormatSum(_o.Progress.Money)}", ("НАКОПЛЮ!", UiSkin.Blue, null));
                return;
            }
            var (have, need) = s.Of(Facts());
            _card.Show(_said, "Саид-ака", s.Words, $"Цель {Path.Index + 1} из {Career.Steps.Length}: {Loc.T(s.Title)}" + (need > 1 ? $" · {Mathf.Min(have, need)}/{need}" : ""), ("ПОНЯЛ, УСТОЗ!", UiSkin.Leaf, null));
        }

        // ------------------------------------------------------------------ финал
        public bool Finale()
        {
            if (FinalePlaying || !Path.BuyPlace(_o.Progress)) return false;
            StartCoroutine(Play());
            return true;
        }

        IEnumerator Play()
        {
            FinalePlaying = true;
            _nightText.text = Loc.T("Вечером того же дня. Выход из метро, где всё началось…");
            yield return Fade(1f, 1.2f);
            _o.Ui.HideOffer();
            _o.PutAtStart();
            _hud.SetGameMinutes(20f * 60f + 10f);
            var side = _cart.transform.right; var ahead = _cart.transform.forward;
            var pupil = MakePupil(_cart.transform.position + ahead * 5.6f - side * 0.3f, Quaternion.LookRotation(-ahead));
            GameObject guest = null;
            if (_said)
            {
                guest = Instantiate(_said.gameObject); guest.name = "SaidAka_Finale";
                foreach (var c in guest.GetComponentsInChildren<Collider>()) c.enabled = false;
                foreach (var ob in guest.GetComponentsInChildren<NavMeshObstacle>()) Destroy(ob);
                var at = _cart.transform.position + ahead * 2.6f - side * 1.9f; at.y = _player.position.y;
                guest.transform.SetPositionAndRotation(at, Quaternion.LookRotation(-ahead));                 // слева: справа карточка разговора
                var seller = guest.GetComponent<StallSeller>(); if (seller) seller.Stand(at, Quaternion.LookRotation(-ahead));
            }
            var salute = Fireworks.Create(_player); salute.transform.position = _player.position + ahead * 45f;
            yield return new WaitForSecondsRealtime(1.6f);
            yield return Fade(0f, 1.4f);

            bool next = false;
            void Say(Transform who, string name, string words, string details, params (string, Color)[] answers)
            { next = false; _card.Show(who, name, words, details, () => next = true, answers.Select(a => (a.Item1, a.Item2, (Action)(() => next = true))).ToArray()); }
            IEnumerator Wait() { for (float t = 0f; !next && t < 60f && !(AutoRun.On && t > 1.2f); t += Time.unscaledDeltaTime) { salute.Tick(); yield return null; } _card.Close(); }

            var said = guest ? guest.transform : _said;
            Say(said, "Саид-ака", "С этой тачки ты начал. Помнишь первые дыни? Девять штук, и руки тряслись. Теперь место под куполом твоё.", "Место под куполом выкуплено", ("ПОМНЮ, УСТОЗ", UiSkin.Leaf)); yield return Wait();
            Say(pupil, "Сардор, ученик", "Ассалому алейкум, уста! Мне сказали, вы ищете того, кто не боится вставать до солнца. С чего начать?", "Передай ему первую тачку",
                ("КРИЧИ «ПОШТ!» ГРОМЧЕ", UiSkin.Brick), ("БЕРЕГИ ДЫНИ", UiSkin.Leaf), ("УВАЖАЙ ЛЮДЕЙ", UiSkin.Teal)); yield return Wait();
            Say(pupil, "Сардор, ученик", "Запомню! Пошт-пошт! Дорогу, люди, у меня устоз строгий!", "Тачка в хороших руках", ("В ДОБРЫЙ ПУТЬ!", UiSkin.Gold)); yield return Wait();
            Path.Check(Facts(), _o.Progress); Apply();
            _toStall = true; _wait = 0f;
            for (float t = 0f; t < (AutoRun.On ? 1f : 5f); t += Time.deltaTime) { salute.Tick(); yield return null; }
            ShowEnd();
            for (float t = 0f; EndVisible && t < 40f && !(AutoRun.On && t > 1.5f); t += Time.unscaledDeltaTime) { salute.Tick(); yield return null; }
            FinalePlaying = false;
            if (_o.State != ChorsuOrders.Phase.Active) _o.ShowOffer(_o.Progress.Completed); else _o.RefreshGoal();
            yield return new WaitForSeconds(4f);
            if (guest) Destroy(guest);
            Destroy(salute.gameObject);
        }

        void ShowEnd()
        {
            var p = _o.Progress;
            _endBody.text = $"Заказов довёз: {p.Completed}\nПартий для лавки: {_stall.Run.Hauls}\nСделок у прилавка: {(_buyers ? _buyers.Deals : 0)}\nОбогнал Ойбека: {(_rival ? _rival.Wins : 0)}\nПомог знакомым: {(_friends ? _friends.Finished : 0)}\nОбрў: {p.Respect}\n\nБазар живёт дальше: теперь товар в лавку возит твой ученик.";
            _end.gameObject.SetActive(true); GameSound.Sting("st_level", 0.2f);
        }

        public void CloseEnd() { if (_end.gameObject.activeSelf) Sound.Ui("ui_close"); _end.gameObject.SetActive(false); }

        IEnumerator Fade(float to, float sec)
        {
            _night.gameObject.SetActive(true); float from = _night.alpha;
            for (float t = 0f; t < sec; t += Time.unscaledDeltaTime) { _night.alpha = Mathf.Lerp(from, to, t / sec); yield return null; }
            _night.alpha = to; if (to <= 0f) _night.gameObject.SetActive(false);
        }

        void Build()
        {
            var root = Ui.Canvas("CareerCanvas", 58, transform); Vector2 C = new(0.5f, 0.5f), TC = new(0.5f, 1f), BC = new(0.5f, 0f);
            var n = Ui.Fill(root, "Night", new Color(0.02f, 0.025f, 0.06f, 1f), true); _night = n.gameObject.AddComponent<CanvasGroup>(); _night.alpha = 0f;
            _nightText = Ui.Label(n, "", 36, TextAnchor.MiddleCenter, UiSkin.Cream, C, C, Vector2.zero, new Vector2(1300, 200)); n.gameObject.SetActive(false);
            _end = Ui.Fill(root, "End", new Color(0, 0, 0, 0.62f), true);
            var card = Ui.Panel(_end, "Card", C, C, Vector2.zero, new Vector2(1040, 780));
            Ui.Label(card, "УСТА ЧОРСУ", 54, TextAnchor.MiddleCenter, UiSkin.Gold, TC, TC, new Vector2(0, -48), new Vector2(900, 74), true);
            _endBody = Ui.Label(card, "", 30, TextAnchor.UpperCenter, UiSkin.Cream, TC, TC, new Vector2(0, -150), new Vector2(900, 460));
            Ui.Button(card, "ЖИТЬ ДАЛЬШЕ", UiSkin.Leaf, CloseEnd, BC, BC, new Vector2(0, 44), new Vector2(440, 84), 32);
            _end.gameObject.SetActive(false);
        }

        // ------------------------------------------------------------------ ученик с первой тачкой
        void Start() { if (Path.Retired) MakePupil(OrderSpots.Get(OrderTable.Spots.Wholesale, Vector3.zero), Quaternion.identity); }

        Transform MakePupil(Vector3 at, Quaternion look)
        {
            if (_pupil) Destroy(_pupil);
            var pf = _crowd.prefabs.FirstOrDefault(p => p && p.name.Contains("Student")) ?? _crowd.prefabs.FirstOrDefault(p => p && p.name.Contains("Youth")) ?? _crowd.prefabs.FirstOrDefault(p => p);
            if (!pf || !NavMesh.SamplePosition(at, out var hit, 5f, NavMesh.AllAreas)) return null;
            _pupil = Instantiate(pf.gameObject, hit.position, look); _pupil.name = "Pupil_Sardor";
            foreach (var c in _pupil.GetComponentsInChildren<Collider>()) c.enabled = false;
            var npc = _pupil.GetComponent<MarketNpc>(); if (npc) npc.enabled = false;
            _pupilAnim = _pupil.GetComponentInChildren<Animator>(); _pupilAgent = _pupil.GetComponent<NavMeshAgent>();
            _pupilAgent.enabled = true; _pupilAgent.speed = 1.25f; _pupilAgent.stoppingDistance = 2f; _pupilAgent.angularSpeed = 150f; _pupilAgent.updateRotation = false;
            Rival.GhostCart(_cart, _pupil.transform);
            _wait = float.MaxValue;
            if (!FinalePlaying) _wait = 0f;
            return _pupil.transform;
        }

        static readonly int SpeedId = Animator.StringToHash("Speed"), PushingId = Animator.StringToHash("Pushing");

        void Walk()
        {
            if (!_pupil || !_pupilAgent || !_pupilAgent.isOnNavMesh) return;
            var v = _pupilAgent.velocity; v.y = 0f;
            if (_pupilAnim) { _pupilAnim.SetFloat(SpeedId, v.magnitude); _pupilAnim.SetBool(PushingId, true); }
            if (v.sqrMagnitude > 0.05f) _pupil.transform.rotation = Quaternion.RotateTowards(_pupil.transform.rotation, Quaternion.LookRotation(v), 150f * Time.deltaTime);
            if (Time.time < _wait || _pupilAgent.pathPending || _pupilAgent.hasPath && _pupilAgent.remainingDistance > 2.4f) return;
            _pupilAgent.SetDestination(OrderSpots.Get(_toStall ? OrderTable.Spots.MyStall : OrderTable.Spots.Wholesale, Vector3.zero));
            _toStall = !_toStall; _wait = Time.time + 9f;
        }
    }
}
