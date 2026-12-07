using System;
using Posht.Core;
using Posht.Core.Events;
using UnityEngine;
using UnityEngine.AI;

namespace Posht.Gameplay.NPC
{
    /// <summary>
    /// NPC-заглушка (M2): бродит по NavMesh возле «дома». На «Пошт!» в радиусе — оборачивается и отходит в сторону.
    /// При касании тачки/игрока — отшатывается (визуальный наклон, без физики и ragdoll).
    /// </summary>
    [RequireComponent(typeof(NavMeshAgent))]
    public sealed class NpcStub : MonoBehaviour
    {
        enum State { Wander, Idle, Dodge, Stagger }

        public float wanderRadius = 12f;
        public float walkSpeed = 1.2f;
        public float dodgeSpeed = 2.6f;
        public float dodgeDistance = 2.5f;
        public Transform visual;

        NavMeshAgent _agent;
        EventBus _events;
        IDisposable _sub;
        Vector3 _home;
        State _state;
        float _until;
        System.Random _rng;

        public bool IsDodging => _state == State.Dodge;
        public int DodgeCount { get; private set; }
        public int StaggerCount { get; private set; }

        public void Init(EventBus events, int seed)
        {
            _events = events;
            _rng = new System.Random(seed);
            _sub?.Dispose();
            _sub = events.Subscribe<PoshtShouted>(OnPosht);
        }

        void Awake()
        {
            _agent = GetComponent<NavMeshAgent>();
            _home = transform.position;
            _rng ??= new System.Random(name.GetHashCode());
        }

        void OnDestroy() => _sub?.Dispose();

        void Update()
        {
            if (!_agent.isOnNavMesh) return;
            float now = Time.time;
            switch (_state)
            {
                case State.Wander:
                    if (!_agent.pathPending && _agent.remainingDistance < 0.3f)
                        Enter(State.Idle, now + 1f + (float)_rng.NextDouble() * 3f);
                    break;
                case State.Idle:
                    if (now >= _until) PickWanderTarget();
                    break;
                case State.Dodge:
                case State.Stagger:
                    if (now >= _until) { if (visual) visual.localRotation = Quaternion.identity; PickWanderTarget(); }
                    else if (_state == State.Stagger && visual)
                    {
                        float t = 1f - (_until - now) / 0.6f;
                        visual.localRotation = Quaternion.Euler(-25f * Mathf.Sin(t * Mathf.PI), 0, 0);
                    }
                    break;
            }
        }

        void Enter(State s, float until) { _state = s; _until = until; }

        void PickWanderTarget()
        {
            _agent.speed = walkSpeed;
            _agent.isStopped = false;
            _agent.updateRotation = true;
            var p = _home + new Vector3((float)(_rng.NextDouble() * 2 - 1), 0, (float)(_rng.NextDouble() * 2 - 1)) * wanderRadius;
            if (NavMesh.SamplePosition(p, out var hit, 3f, NavMesh.AllAreas)) _agent.SetDestination(hit.position);
            Enter(State.Wander, 0f);
        }

        void OnPosht(PoshtShouted e)
        {
            if (!_agent.isOnNavMesh) return;
            Vector3 toMe = transform.position - e.Position; toMe.y = 0;
            if (toMe.magnitude > e.Radius) return;

            // Отходим вбок от линии движения игрока (и немного от него)
            Vector3 side = Vector3.Cross(Vector3.up, e.Forward).normalized;
            if (Vector3.Dot(side, toMe) < 0) side = -side;
            Vector3 target = transform.position + side * dodgeDistance + toMe.normalized * 0.8f;
            if (NavMesh.SamplePosition(target, out var hit, 2f, NavMesh.AllAreas))
            {
                if (toMe.sqrMagnitude > 0.01f) transform.rotation = Quaternion.LookRotation(-toMe); // обернулся на крик и отходит боком
                _agent.updateRotation = false;
                _agent.speed = dodgeSpeed;
                _agent.isStopped = false;
                _agent.SetDestination(hit.position);
                Enter(State.Dodge, Time.time + 1.6f);
                DodgeCount++;
            }
        }

        void OnTriggerEnter(Collider other)
        {
            int l = other.gameObject.layer;
            if (l != ProjectLayers.Cart && l != ProjectLayers.Player) return;
            if (_state == State.Stagger) return;
            StaggerCount++;
            if (_agent.isOnNavMesh)
            {
                Vector3 away = transform.position - other.transform.position; away.y = 0;
                var target = transform.position + away.normalized * 1.2f;
                if (NavMesh.SamplePosition(target, out var hit, 1.5f, NavMesh.AllAreas))
                {
                    _agent.speed = dodgeSpeed;
                    _agent.SetDestination(hit.position);
                }
            }
            Enter(State.Stagger, Time.time + 0.6f);
        }
    }
}
