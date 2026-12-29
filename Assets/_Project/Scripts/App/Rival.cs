using System.Linq;
using Posht.Audio;
using Posht.Core.Events;
using Posht.Gameplay.Cart;
using Posht.Gameplay.Economy;
using Posht.Gameplay.NPC;
using Posht.UI;
using UnityEngine;
using UnityEngine.AI;

namespace Posht.App
{
    /// <summary>
    /// Соперник Ойбек: на части заказов с тачкой едет к тому же покупателю. Приехал раньше него — премия 15% и уважение,
    /// позже — только обидная реплика. Идёт по NavMesh со своей тачкой; скорость растёт с твоим уровнем.
    /// </summary>
    public sealed class Rival : MonoBehaviour
    {
        ChorsuOrders _o; EventBus _events; NpcDirector _crowd; CartPhysics _cart; BazaarLife _life;
        GameObject _body; NavMeshAgent _agent; Animator _anim;
        bool _racing, _arrived;
        float _nextLine;
        static readonly int SpeedId = Animator.StringToHash("Speed"), PushingId = Animator.StringToHash("Pushing"), DancingId = Animator.StringToHash("Dancing");

        public bool Racing => _racing;
        public int Wins => Story.Wins;
        /// <summary>Его история: от насмешек до дружбы.</summary>
        public RivalStory Story { get; private set; }
        bool _tell; float _tellAt;

        public static Rival Install(ChorsuOrders o, EventBus events, NpcDirector crowd, CartPhysics cart, BazaarLife life)
        {
            var r = new GameObject("[Rival]").AddComponent<Rival>();
            r._o = o; r._events = events; r._crowd = crowd; r._cart = cart; r._life = life;
            r.Story = new RivalStory(new PlayerPrefsStore(), o.SavePrefix);
            if (o.SavePrefix.Contains("smoke")) r.Story.Reset();
            o.Accepted += r.OnAccepted; o.Finished += r.OnFinished;
            return r;
        }

        /// <summary>Гонка — на заказах с тачкой после обучения: каждый третий и каждый восьмой (когда есть ишак, тачка едет реже).</summary>
        public static bool IsRace(OrderDef d) => d != null && !d.Tutorial && !d.OwnStall && d.Transport == TransportRef.Cart && d.Index - OrderTable.TutorialCount is > 0 and var k && (k % 3 == 1 || k % 8 == 0);

        void OnAccepted(OrderDef d)
        {
            Clear();
            if (!IsRace(d)) return;
            var pf = _crowd.prefabs.FirstOrDefault(p => p && p.name.Contains("Youth")) ?? _crowd.prefabs.FirstOrDefault(p => p);
            if (!pf) return;
            var start = _cart.transform.position + _cart.transform.right * 2.6f;
            if (!NavMesh.SamplePosition(start, out var hit, 4f, NavMesh.AllAreas)) return;
            _body = Instantiate(pf.gameObject, hit.position, _cart.transform.rotation);
            _body.name = "Rival_Oybek";
            foreach (var c in _body.GetComponentsInChildren<Collider>()) c.enabled = false;
            var npc = _body.GetComponent<MarketNpc>(); if (npc) npc.enabled = false;
            _anim = _body.GetComponentInChildren<Animator>();
            _agent = _body.GetComponent<NavMeshAgent>();
            _agent.enabled = true; _agent.isStopped = false; _agent.speed = Mathf.Min(1.75f, 1.35f + _o.Progress.Level * 0.03f); _agent.stoppingDistance = 2.5f; _agent.angularSpeed = 160f;
            _agent.SetDestination(_o.Target);
            AddCart();
            _racing = true; _arrived = false; _nextLine = Time.time + 1.5f;
            _events.Publish(new HintMessage(Story.Friend ? "Ойбек едет с тобой! Первому — премия 25%, второму — доля" : "Ойбек везёт туда же! Приедешь первым — премия 15%"));
        }

        /// <summary>Тачка соперника — только видимые меши настоящей тачки, без физики.</summary>
        void AddCart() => GhostCart(_cart, _body.transform);

        /// <summary>То же для ученика героя.</summary>
        public static void GhostCart(CartPhysics cart, Transform owner)
        {
            var root = new GameObject("RivalCart").transform;
            root.SetParent(owner, false); root.localPosition = new Vector3(0, 0, 1.35f); CartSound.Ghost(root, Vector3.zero);
            foreach (var r in cart.GetComponentsInChildren<MeshRenderer>())
            {
                if (!r.enabled || r.GetComponentInParent<Posht.Gameplay.Items.CargoItem>() || !r.TryGetComponent<MeshFilter>(out var f)) continue;
                var g = new GameObject(r.name, typeof(MeshFilter), typeof(MeshRenderer)).transform;
                g.SetParent(root, false);
                g.localPosition = cart.transform.InverseTransformPoint(r.transform.position); g.localRotation = Quaternion.Inverse(cart.transform.rotation) * r.transform.rotation; g.localScale = r.transform.lossyScale;
                g.GetComponent<MeshFilter>().sharedMesh = f.sharedMesh; g.GetComponent<MeshRenderer>().sharedMaterials = r.sharedMaterials;
            }
        }

        void Update()
        {
            if (_tell) Tell();
            if (!_racing || !_body) return;
            float sp = _agent.velocity.magnitude;
            if (_anim) { _anim.SetFloat(SpeedId, sp); _anim.SetBool(PushingId, !_arrived); }
            if (!_arrived && !_agent.pathPending && _agent.remainingDistance < 3f && (_body.transform.position - _o.Target).sqrMagnitude < 30f)
            {
                _arrived = true;
                if (_anim) _anim.SetBool(DancingId, true);
                _events.Publish(new HintMessage("Ойбек приехал первым"));
                Say("Birinchi men keldim!", "Я первый приехал!");
            }
            if (Time.time > _nextLine)
            {
                _nextLine = Time.time + 14f;
                if (Story.Friend) { if (_arrived) Say("Choyni qo'ydim, kel!", "Чай уже поставил, догоняй!"); else Say("Qani, do'stim, bo'l!", "Давай, друг, поднажми!"); }
                else if (_arrived) Say("Sekin ekansan!", "Медленный ты!"); else Say("Yetolmaysan, uka!", "Не догонишь, ука!");
            }
        }

        void Say(string uz, string ru) { if (_life && _life.Speech) _life.Speech.Say(_body.transform, uz, ru, 3f); }

        void OnFinished(OrderDef d, int stars)
        {
            if (!_racing) return;
            bool won = !_arrived && stars > 0;
            int bonus = stars > 0 ? Mathf.RoundToInt(_o.LastPay * Story.Share(won) / 100f) * 100 : 0;
            if (stars > 0) Story.Finish(won);
            if (!won && bonus > 0) { _o.Progress.AddMoney(bonus); _events.Publish(new HintMessage($"Ойбек поделился выручкой: +{PlayerProgress.FormatSum(bonus)}")); }
            if (won)
            {
                _o.Progress.AddMoney(bonus);
                _events.Publish(new HintMessage($"Обогнал Ойбека! Премия +{PlayerProgress.FormatSum(bonus)}"));
            }
            _racing = false;
            _tell = Story.Ready != null && !AutoRun.On && !_o.SavePrefix.Contains("smoke"); _tellAt = Time.time + 1f;
            if (_body && !_tell) Destroy(_body, 8f);
        }

        /// <summary>Итоги закрыты — Ойбек подходит поговорить.</summary>
        void Tell()
        {
            if (Time.time < _tellAt || _o.State != ChorsuOrders.Phase.Offer || !TalkCard.Current || TalkCard.Current.Talking || CareerMode.Current && CareerMode.Current.FinalePlaying) return;
            _tell = false; var c = Story.Ready; var cam = Camera.main; if (c == null || !cam) return;
            if (_body)
            {
                var f = cam.transform.forward; f.y = 0f;
                if (NavMesh.SamplePosition(cam.transform.position + f.normalized * 2.4f + Vector3.down * 1.5f, out var hit, 3f, NavMesh.AllAreas) && _agent && _agent.Warp(hit.position)) _body.transform.rotation = Quaternion.LookRotation(-f);
                if (_anim) { _anim.SetBool(PushingId, false); _anim.SetBool(DancingId, false); _anim.SetFloat(SpeedId, 0f); }
                Destroy(_body, 45f);
            }
            void Reply(bool yes)
            {
                bool paid = !yes || _o.Progress.CanAfford(c.Cost), closed = Story.Answer(yes, _o.Progress);
                if (!paid) _events.Publish(new HintMessage("Не хватает денег. Ойбек подойдёт ещё раз"));
                else if (closed && Story.Friend) { GameSound.Sting("st_respect"); _events.Publish(new HintMessage("Ойбек теперь твой напарник: премия 25%, за второе место — доля")); }
                else if (closed && yes && c.Respect > 0) { GameSound.Sting("st_respect"); _events.Publish(new HintMessage($"Обрў +{c.Respect}")); }
            }
            string details = c.Cost > 0 ? $"Ремонт тачки: {PlayerProgress.FormatSum(c.Cost)}" : $"Гонки с Ойбеком: побед {Story.Wins}, поражений {Story.Losses}";
            string title = Loc.T("Ойбек") + " · " + Loc.T(c.Title); var who = _body ? _body.transform : null;
            if (c.No == null) TalkCard.Current.Show(who, title, c.Words, details, () => Reply(true), (c.Yes, UiSkin.Leaf, () => Reply(true)));
            else TalkCard.Current.Show(who, title, c.Words, details, () => { if (!c.Waits) Reply(false); }, (c.Yes, UiSkin.Leaf, () => Reply(true)), (c.No, UiSkin.Blue, () => Reply(false)));
        }

        void Clear() { _racing = _tell = false; if (_body) Destroy(_body); _body = null; }
    }
}
