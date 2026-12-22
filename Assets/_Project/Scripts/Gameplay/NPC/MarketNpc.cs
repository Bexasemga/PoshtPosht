using System;
using Posht.Core;
using Posht.Core.Events;
using UnityEngine;
using UnityEngine.AI;

namespace Posht.Gameplay.NPC
{
    /// <summary>
    /// Покупатель на базаре — простой конечный автомат на NavMesh:
    ///   Walk → (к прилавку) Browse: смотрит товар, оглядывается, берёт в руки, торгуется с продавцом → снова Walk;
    ///   Chat — разговор с другим NPC (пару назначает NpcDirector); Idle — короткая пауза;
    ///   Dodge — на «Пошт!» оборачивается и отходит вбок; Stagger — отшатывается от тачки/игрока.
    /// Логику тикает NpcDirector (вдали реже); без директора (тесты) NPC тикает сам и просто бродит у «дома».
    /// </summary>
    [RequireComponent(typeof(NavMeshAgent))]
    public sealed class MarketNpc : MonoBehaviour
    {
        public enum State { Idle, Walk, Browse, Chat, Dodge, Stagger }

        static readonly int SpeedId = Animator.StringToHash("Speed");
        static readonly int TalkingId = Animator.StringToHash("Talking");
        static readonly int LookId = Animator.StringToHash("LookAround");
        static readonly int PickId = Animator.StringToHash("PickUp");
        static readonly int GreetId = Animator.StringToHash("Greet");
        static readonly int RefuseId = Animator.StringToHash("Refuse");
        static readonly int HagglingId = Animator.StringToHash("Haggling");

        public float wanderRadius = 12f;
        public float walkSpeed = 1.2f;
        public float dodgeSpeed = 2.6f;
        public float dodgeDistance = 2.5f;
        public Transform visual;

        NavMeshAgent _agent;
        Animator _anim;
        FaceAnimator _face;
        EventBus _events;
        IDisposable _sub;
        Vector3 _home;
        State _state;
        float _until, _nextGesture;
        System.Random _rng;
        INpcWorld _world;
        Transform _poi;
        MarketNpc _partner;

        public State Current => _state;
        public bool IsDodging => _state == State.Dodge;
        public bool IsFree => (_state == State.Idle || _state == State.Browse) && _partner == null;
        public int DodgeCount { get; private set; }
        public int StaggerCount { get; private set; }
        public int BrowseCount { get; private set; }
        public int ChatCount { get; private set; }
        public float NextChatAllowed { get; set; }

        public void Init(EventBus events, int seed)
        {
            _events = events;
            _rng = new System.Random(seed);
            _sub?.Dispose();
            _sub = events.Subscribe<PoshtShouted>(OnPosht);
        }

        /// <summary>Подключить к директору: цели — его точки интереса, логику тикает он.</summary>
        public void Attach(INpcWorld world) => _world = world;

        /// <summary>Сброс при выдаче из пула.</summary>
        public void Respawn(Vector3 pos, float yaw)
        {
            _partner = null;
            _poi = null;
            if (visual) visual.localRotation = Quaternion.identity;
            transform.SetPositionAndRotation(pos, Quaternion.Euler(0, yaw, 0));
            if (_agent.isOnNavMesh) _agent.Warp(pos);
            _home = pos;
            SetTalking(false);
            Enter(State.Idle, Time.time + 0.5f + (float)_rng.NextDouble() * 2f);
        }

        void Awake()
        {
            _agent = GetComponent<NavMeshAgent>();
            _anim = GetComponentInChildren<Animator>();
            _face = GetComponentInChildren<FaceAnimator>();
            _home = transform.position;
            _rng ??= new System.Random(name.GetHashCode());
            walkSpeed *= 0.85f + (float)new System.Random(name.GetHashCode()).NextDouble() * 0.35f;
        }

        void OnDestroy() => _sub?.Dispose();

        /// <summary>Упрощённый NPC вдали (профиль LOW/MEDIUM): аниматор выключен, поза замирает, логика работает.</summary>
        public void SetAnimated(bool on)
        {
            if (_anim && _anim.enabled != on) _anim.enabled = on;
        }

        public bool IsAnimated => _anim && _anim.enabled;

        void Update()
        {
            if (_world == null) Tick();
            if (_anim && _anim.enabled && _agent.isOnNavMesh) _anim.SetFloat(SpeedId, _agent.velocity.magnitude, 0.15f, Time.deltaTime);
        }

        /// <summary>Шаг логики (директор вызывает его реже для дальних NPC).</summary>
        public void Tick()
        {
            if (!_agent.isOnNavMesh) return;
            float now = Time.time;
            switch (_state)
            {
                case State.Walk:
                    if (!_agent.pathPending && _agent.remainingDistance < 0.35f)
                    {
                        if (_poi) StartBrowse();
                        else Enter(State.Idle, now + 1f + (float)_rng.NextDouble() * 3f);
                    }
                    break;
                case State.Idle:
                    if (now >= _until) PickTarget();
                    break;
                case State.Browse:
                    if (_poi) FaceTowards(_poi.position + _poi.forward);
                    if (now >= _nextGesture) Gesture();
                    if (now >= _until) { _world?.OnBrowseEnd(this, _poi); SetTalking(false); _poi = null; PickTarget(); }
                    break;
                case State.Chat:
                    if (_partner) FaceTowards(_partner.transform.position);
                    if (now >= _until || !_partner || !_partner.isActiveAndEnabled) EndChat();
                    break;
                case State.Dodge:
                case State.Stagger:
                    if (now >= _until) { if (visual) visual.localRotation = Quaternion.identity; PickTarget(); }
                    else if (_state == State.Stagger && visual)
                    {
                        float t = 1f - (_until - now) / 0.6f;
                        visual.localRotation = Quaternion.Euler(-25f * Mathf.Sin(t * Mathf.PI), 0, 0);
                    }
                    break;
            }
        }

        void Enter(State s, float until) { _state = s; _until = until; }

        void PickTarget()
        {
            _agent.speed = walkSpeed;
            _agent.isStopped = false;
            _agent.updateRotation = true;
            SetTalking(false);
            // 55% — к прилавку (точка интереса директора), 35% — пройтись по улице, иначе — побродить рядом
            if (_world != null)
            {
                double r = _rng.NextDouble();
                if (r < 0.55)
                {
                    _poi = _world.PickPoi(this, _rng);
                    if (_poi && _agent.SetDestination(_poi.position)) { Enter(State.Walk, 0f); return; }
                    _poi = null;
                }
                else if (r < 0.9)
                {
                    var w = _world.PickWalkPoint(this, _rng);
                    if (w && _agent.SetDestination(w.position)) { Enter(State.Walk, 0f); return; }
                }
            }
            var p = _home + new Vector3((float)(_rng.NextDouble() * 2 - 1), 0, (float)(_rng.NextDouble() * 2 - 1)) * wanderRadius;
            if (NavMesh.SamplePosition(p, out var hit, 3f, NavMesh.AllAreas)) _agent.SetDestination(hit.position);
            Enter(State.Walk, 0f);
        }

        void StartBrowse()
        {
            _agent.isStopped = true;
            _agent.updateRotation = false;
            BrowseCount++;
            Enter(State.Browse, Time.time + 4f + (float)_rng.NextDouble() * 5f);
            _nextGesture = Time.time + 0.6f;
            _world?.OnBrowseStart(this, _poi);
        }

        void Gesture()
        {
            double r = _rng.NextDouble();
            if (!_anim) { _nextGesture = Time.time + 3f; return; }
            if (r < 0.25) _anim.SetTrigger(LookId);
            else if (r < 0.45) { _anim.SetTrigger(PickId); Feel(FaceAnimator.Mood.Smile, 2f); }
            else if (r < 0.58) { SetTalking(false); _anim.SetTrigger(RefuseId); Feel(FaceAnimator.Mood.Sad, 2.2f); }   // дорого
            else if (r < 0.80) { SetTalking(false); _anim.SetBool(HagglingId, true); }                                 // торгуется руками
            else SetTalking(true);
            _nextGesture = Time.time + 2.5f + (float)_rng.NextDouble() * 2f;
        }

        /// <summary>Директор свёл двоих — разговор лицом к лицу.</summary>
        public bool TryChat(MarketNpc other, float seconds)
        {
            if (!IsFree || other == this) return false;
            if (_state == State.Browse) _world?.OnBrowseEnd(this, _poi);
            _poi = null;
            _partner = other;
            _agent.isStopped = true;
            _agent.updateRotation = false;
            if (_anim) _anim.SetTrigger(GreetId);   // рука к сердцу, потом разговор
            SetTalking(true);
            Feel(FaceAnimator.Mood.Smile, 4f);
            ChatCount++;
            Enter(State.Chat, Time.time + seconds);
            return true;
        }

        void EndChat()
        {
            var p = _partner;
            _partner = null;
            NextChatAllowed = Time.time + 15f;
            SetTalking(false);
            PickTarget();
            if (p && p._partner == this) p.EndChat(); // расходятся оба
        }

        void SetTalking(bool on)
        {
            if (!_anim) return;
            _anim.SetBool(TalkingId, on);
            _anim.SetBool(HagglingId, false);
        }

        void Feel(FaceAnimator.Mood mood, float seconds) { if (_face) _face.Express(mood, seconds); }

        void FaceTowards(Vector3 p)
        {
            var d = p - transform.position; d.y = 0;
            if (d.sqrMagnitude < 0.01f) return;
            transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(d), 240f * Time.deltaTime);
        }

        /// <summary>Бросить текущее занятие (у прилавка/разговор) — перед возвратом в пул и при испуге.</summary>
        public void LeaveActivity()
        {
            if (_state == State.Browse) _world?.OnBrowseEnd(this, _poi);
            _poi = null;
            SetTalking(false);
            if (_partner) { var p = _partner; _partner = null; if (p._partner == this) p.EndChat(); }
        }

        void OnPosht(PoshtShouted e)
        {
            if (!isActiveAndEnabled || !_agent.isOnNavMesh) return;
            Vector3 toMe = transform.position - e.Position; toMe.y = 0;
            if (toMe.magnitude > e.Radius) return;

            // Отходим вбок от линии движения игрока (и немного от него)
            Vector3 side = Vector3.Cross(Vector3.up, e.Forward).normalized;
            if (Vector3.Dot(side, toMe) < 0) side = -side;
            Vector3 target = transform.position + side * dodgeDistance + toMe.normalized * 0.8f;
            if (NavMesh.SamplePosition(target, out var hit, 2f, NavMesh.AllAreas))
            {
                LeaveActivity();
                if (toMe.sqrMagnitude > 0.01f) transform.rotation = Quaternion.LookRotation(-toMe); // обернулся на крик и отходит боком
                _agent.updateRotation = false;
                _agent.speed = dodgeSpeed;
                _agent.isStopped = false;
                _agent.SetDestination(hit.position);
                Enter(State.Dodge, Time.time + 1.6f);
                DodgeCount++;
                Feel(FaceAnimator.Mood.Surprise, 1.4f);
            }
        }

        void OnTriggerEnter(Collider other)
        {
            int l = other.gameObject.layer;
            if (l != ProjectLayers.Cart && l != ProjectLayers.Player) return;
            if (_state == State.Stagger) return;
            StaggerCount++;
            Feel(FaceAnimator.Mood.Angry, 3f);
            _events?.Publish(new CrowdBumped(transform.position, l == ProjectLayers.Cart));
            LeaveActivity();
            if (_agent.isOnNavMesh)
            {
                Vector3 away = transform.position - other.transform.position; away.y = 0;
                var target = transform.position + away.normalized * 1.2f;
                if (NavMesh.SamplePosition(target, out var hit, 1.5f, NavMesh.AllAreas))
                {
                    _agent.isStopped = false;
                    _agent.speed = dodgeSpeed;
                    _agent.SetDestination(hit.position);
                }
            }
            Enter(State.Stagger, Time.time + 0.6f);
        }
    }

    /// <summary>Мир для NPC: точки интереса у прилавков и реакция продавцов (реализует NpcDirector).</summary>
    public interface INpcWorld
    {
        Transform PickPoi(MarketNpc npc, System.Random rng);
        Transform PickWalkPoint(MarketNpc npc, System.Random rng);
        void OnBrowseStart(MarketNpc npc, Transform poi);
        void OnBrowseEnd(MarketNpc npc, Transform poi);
    }
}
