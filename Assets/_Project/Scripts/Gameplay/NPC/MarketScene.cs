using UnityEngine;

namespace Posht.Gameplay.NPC
{
    /// <summary>
    /// Сценка из нескольких стоящих людей (без NavMesh): торг продавца с покупателем, разговор компании, перекус у столика.
    /// Говорят по очереди: говорящий — Talking (продавец в торге — Selling: «смотри, какой товар!»),
    /// остальные слушают, иногда оглядываются; покупатель в торге иногда берёт товар в руки (PickUp) — «щупает».
    /// Все поворачиваются к говорящему. Порядок реплик детерминирован (seed от имени).
    /// </summary>
    public sealed class MarketScene : MonoBehaviour
    {
        public enum Kind { Bargain, Chat, Eat }

        static readonly int TalkingId = Animator.StringToHash("Talking");
        static readonly int SellingId = Animator.StringToHash("Selling");
        static readonly int LookId = Animator.StringToHash("LookAround");
        static readonly int PickId = Animator.StringToHash("PickUp");

        public Kind kind = Kind.Chat;
        [Tooltip("В торге: индекс продавца (остальные — покупатели)")]
        public int sellerIndex;

        Animator[] _anims;
        Transform[] _people;
        Quaternion[] _rest;
        System.Random _rng;
        int _speaker = -1;
        float _next;

        public int Speaker => _speaker;
        public int Count => _people?.Length ?? 0;

        void Awake()
        {
            _anims = GetComponentsInChildren<Animator>();
            _people = new Transform[_anims.Length];
            _rest = new Quaternion[_anims.Length];
            for (int i = 0; i < _anims.Length; i++)
            {
                // человек — прямой потомок сценки, аниматор — в его модели
                var t = _anims[i].transform;
                while (t.parent != transform && t.parent != null) t = t.parent;
                _people[i] = t;
                _rest[i] = t.rotation;
            }
            _rng = new System.Random(name.GetHashCode());
            _next = Time.time + (float)_rng.NextDouble() * 2f;
        }

        void Update()
        {
            if (_anims.Length == 0) return;
            float now = Time.time;
            if (now >= _next) NextTurn(now);

            // слушатели поворачиваются к говорящему (но не дальше 50° от своей позы)
            for (int i = 0; i < _people.Length; i++)
            {
                var target = _rest[i];
                if (_speaker >= 0 && _speaker != i)
                {
                    var d = _people[_speaker].position - _people[i].position; d.y = 0;
                    if (d.sqrMagnitude > 0.01f)
                        target = Quaternion.RotateTowards(_rest[i], Quaternion.LookRotation(d), 50f);
                }
                _people[i].rotation = Quaternion.RotateTowards(_people[i].rotation, target, 90f * Time.deltaTime);
            }
        }

        void NextTurn(float now)
        {
            int prev = _speaker;
            // в торге продавец и покупатель чередуются; в компании — любой, кроме только что говорившего
            if (kind == Kind.Bargain && _anims.Length > 1)
                _speaker = prev == sellerIndex ? Other(sellerIndex) : sellerIndex;
            else
            {
                _speaker = _rng.Next(_anims.Length);
                if (_anims.Length > 1 && _speaker == prev) _speaker = (_speaker + 1) % _anims.Length;
            }
            // пауза: иногда все молчат (за столом — чаще: жуют)
            bool pause = _rng.NextDouble() < (kind == Kind.Eat ? 0.35 : 0.15);
            if (pause) _speaker = -1;

            for (int i = 0; i < _anims.Length; i++)
            {
                var a = _anims[i];
                if (!a || !a.isActiveAndEnabled) continue;
                bool speaking = i == _speaker;
                bool sellerTalks = speaking && kind == Kind.Bargain && i == sellerIndex && _rng.NextDouble() < 0.6;
                a.SetBool(SellingId, sellerTalks);
                a.SetBool(TalkingId, speaking && !sellerTalks);
                if (!speaking)
                {
                    double r = _rng.NextDouble();
                    if (kind == Kind.Bargain && i != sellerIndex && r < 0.25) a.SetTrigger(PickId);   // щупает товар
                    else if (r < 0.2) a.SetTrigger(LookId);
                }
            }
            _next = now + (pause ? 1.5f : 2.5f) + (float)_rng.NextDouble() * 3f;
        }

        int Other(int idx) => (idx + 1 + _rng.Next(_anims.Length - 1)) % _anims.Length;
    }
}
