using System.Collections.Generic;
using UnityEngine;

namespace Posht.Riding
{
    public enum Gait { Stand, Walk, Trot, Gallop, Dash, Sulk }
    public enum DashGrade { None, Weak, Good, Perfect, Refused }

    /// <summary>
    /// Характер и аллюры ишака — чистая логика без Unity-объектов (покрыта EditMode-тестами).
    /// Стик выбирает аллюр (галоп — только после удержания полного стика), рывок тратит морковку
    /// и оценивается по попаданию в такт копыт, спам рывка или рывок без морковок — обида (кроме
    /// напряжённых моментов), доверие удлиняет рывки и сокращает обиды.
    /// </summary>
    public sealed class DonkeyBrain
    {
        readonly DonkeyFeel _f;
        readonly Queue<float> _presses = new();
        float _dashTimer, _dashTotal, _dashSpeed, _fullStick, _sulkTimer;

        public Gait Gait { get; private set; }
        public float TargetSpeed { get; private set; }
        public float Carrots { get; private set; }
        public float Trust { get; private set; }
        public DashGrade LastGrade { get; private set; }
        /// <summary>Напряжённый момент (доставка на время): ишак не упрямится, только грустит.</summary>
        public bool Tense { get; set; }
        /// <summary>Последний отказ был «грустью» в напряжённый момент (а не обидой).</summary>
        public bool LastRefusalSad { get; private set; }

        public int MaxCarrots => _f.carrots + (Trust >= 100f ? 1 : 0);
        public float DashLeft01 => _dashTotal > 0f ? Mathf.Clamp01(_dashTimer / _dashTotal) : 0f;
        public bool Sulking => _sulkTimer > 0f;
        int TrustLevel => Mathf.FloorToInt(Mathf.Clamp(Trust, 0f, 100f) / 25f);

        public DonkeyBrain(DonkeyFeel feel)
        {
            _f = feel;
            Trust = feel.startTrust;
            Carrots = MaxCarrots;
        }

        /// <summary>Оценка нажатия по расстоянию до удара копыта (мс). Нет такта (стоит) — «хорошо».</summary>
        public static DashGrade Judge(float msFromBeat, float perfectMs, float goodMs)
        {
            if (float.IsNaN(msFromBeat)) return DashGrade.Good;
            float ms = Mathf.Abs(msFromBeat);
            return ms <= perfectMs ? DashGrade.Perfect : ms <= goodMs ? DashGrade.Good : DashGrade.Weak;
        }

        /// <summary>stick — отклонение стика 0..1.</summary>
        public void Tick(float dt, float stick)
        {
            if (_sulkTimer > 0f)
            {
                _sulkTimer -= dt;
                Gait = Gait.Sulk;
                TargetSpeed = 0f;
                return;
            }
            if (_dashTimer > 0f)
            {
                _dashTimer -= dt;
                Gait = Gait.Dash;
                TargetSpeed = _dashSpeed;
                if (_dashTimer > 0f) return;
            }

            _fullStick = stick > 0.9f ? _fullStick + dt : 0f;
            if (stick < 0.08f) Gait = Gait.Stand;
            else if (_fullStick >= _f.gallopDelay) Gait = Gait.Gallop;
            else if (stick > 0.55f) Gait = Gait.Trot;
            else Gait = Gait.Walk;

            TargetSpeed = Gait switch
            {
                Gait.Walk => _f.walkSpeed * Mathf.Lerp(0.55f, 1f, Mathf.InverseLerp(0.08f, 0.55f, stick)),
                Gait.Trot => _f.trotSpeed,
                Gait.Gallop => _f.gallopSpeed,
                _ => 0f,
            };

            float regen = Gait switch
            {
                Gait.Stand or Gait.Walk => 1f / Mathf.Max(0.1f, _f.carrotRegenWalk),
                Gait.Trot => 1f / Mathf.Max(0.1f, _f.carrotRegenTrot),
                _ => 0f,
            };
            Carrots = Mathf.Min(MaxCarrots, Carrots + regen * dt);
        }

        /// <summary>Нажатие «рывок». now — время в секундах, msFromBeat — до ближайшего удара копыта (NaN — такта нет).</summary>
        public DashGrade TryDash(float now, float msFromBeat)
        {
            _presses.Enqueue(now);
            while (_presses.Count > 0 && now - _presses.Peek() > _f.spamWindow) _presses.Dequeue();
            LastRefusalSad = false;
            if (_sulkTimer > 0f) return LastGrade = DashGrade.Refused;

            bool spam = _presses.Count >= _f.spamPresses;
            if (spam || Carrots < 1f)
            {
                if (Tense) LastRefusalSad = true;
                else StartSulk();
                return LastGrade = DashGrade.Refused;
            }

            Carrots -= 1f;
            var grade = Judge(msFromBeat, _f.perfectWindowMs, _f.goodWindowMs);
            float trustScale = 1f + 0.1f * TrustLevel;
            (_dashSpeed, _dashTotal) = grade switch
            {
                DashGrade.Perfect => (_f.perfectSpeed, _f.perfectTime * trustScale),
                DashGrade.Good => (_f.dashSpeed, _f.dashTime * trustScale),
                _ => (_f.weakSpeed, _f.weakTime),
            };
            _dashTimer = _dashTotal;
            Gait = Gait.Dash;
            TargetSpeed = _dashSpeed;
            if (grade == DashGrade.Perfect) AddTrust(1f);
            return LastGrade = grade;
        }

        void StartSulk()
        {
            _sulkTimer = Mathf.Max(0.3f, _f.sulkTime - 0.15f * TrustLevel);
            _dashTimer = 0f;
            _presses.Clear();
            Gait = Gait.Sulk;
            TargetSpeed = 0f;
        }

        /// <summary>Угостить морковкой: +доверие, +1 морковка (решение обиды — морковка).</summary>
        public void Treat()
        {
            AddTrust(5f);
            _sulkTimer = 0f;
            Carrots = Mathf.Min(MaxCarrots, Carrots + 1f);
        }

        public void AddTrust(float v) => Trust = Mathf.Clamp(Trust + v, 0f, 100f);
    }
}
