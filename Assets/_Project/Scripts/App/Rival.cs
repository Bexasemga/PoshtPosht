using System.Linq;
using Posht.Core.Events;
using Posht.Gameplay.Cart;
using Posht.Gameplay.Economy;
using Posht.Gameplay.NPC;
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
        public int Wins { get; private set; }

        public static Rival Install(ChorsuOrders o, EventBus events, NpcDirector crowd, CartPhysics cart, BazaarLife life)
        {
            var r = new GameObject("[Rival]").AddComponent<Rival>();
            r._o = o; r._events = events; r._crowd = crowd; r._cart = cart; r._life = life;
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
            _events.Publish(new HintMessage("Ойбек везёт туда же! Приедешь первым — премия 15%"));
        }

        /// <summary>Тачка соперника — только видимые меши настоящей тачки, без физики.</summary>
        void AddCart() => GhostCart(_cart, _body.transform);

        /// <summary>То же для ученика героя.</summary>
        public static void GhostCart(CartPhysics cart, Transform owner)
        {
            var root = new GameObject("RivalCart").transform;
            root.SetParent(owner, false); root.localPosition = new Vector3(0, 0, 1.35f);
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
                if (_arrived) Say("Sekin ekansan!", "Медленный ты!"); else Say("Yetolmaysan, uka!", "Не догонишь, ука!");
            }
        }

        void Say(string uz, string ru) { if (_life && _life.Speech) _life.Speech.Say(_body.transform, uz, ru, 3f); }

        void OnFinished(OrderDef d, int stars)
        {
            if (!_racing) return;
            if (!_arrived && stars > 0)
            {
                Wins++;
                int bonus = Mathf.RoundToInt(_o.LastPay * 0.15f / 100f) * 100;
                _o.Progress.AddMoney(bonus);
                _events.Publish(new HintMessage($"Обогнал Ойбека! Премия +{PlayerProgress.FormatSum(bonus)}"));
            }
            _racing = false;
            if (_body) Destroy(_body, 8f);
        }

        void Clear() { _racing = false; if (_body) Destroy(_body); _body = null; }
    }
}
