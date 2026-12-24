using UnityEngine;

namespace Posht.Gameplay.NPC
{
    /// <summary>
    /// Продавец у прилавка: стоит на месте (без NavMesh-агента — дёшево), сам по себе то предлагает товар (Sell),
    /// то оглядывается; пока у прилавка покупатель — разговаривает с ним и поворачивается к нему.
    /// </summary>
    public sealed class StallSeller : MonoBehaviour
    {
        static readonly int TalkingId = Animator.StringToHash("Talking");
        static readonly int SellingId = Animator.StringToHash("Selling");
        static readonly int LookId = Animator.StringToHash("LookAround");

        static readonly int ArrangeId = Animator.StringToHash("Arranging");

        /// <summary>Утро: раскладывает товар, пока нет покупателя.</summary>
        public bool Laying { get; set; }
        bool _canLay;

        Animator _anim;
        Quaternion _rest;
        float _next, _sellUntil;
        int _buyers;
        Transform _buyer;
        System.Random _rng;

        public bool IsTalking => _buyers > 0;

        void Awake()
        {
            _anim = GetComponentInChildren<Animator>();
            _rest = transform.rotation;
            if (_anim) foreach (var p in _anim.parameters) if (p.nameHash == ArrangeId) _canLay = true;
            _rng = new System.Random(name.GetHashCode());
            _next = Time.time + (float)_rng.NextDouble() * 4f;
        }

        /// <summary>Поставить на место (продавцы рядов переходят от прилавка к прилавку из общего запаса).</summary>
        public void Stand(Vector3 pos, Quaternion rot)
        {
            transform.SetPositionAndRotation(pos, rot);
            _rest = rot;
            _buyers = 0; _buyer = null; _sellUntil = 0f;
            _next = Time.time + (float)_rng.NextDouble() * 5f;
        }

        /// <summary>Кто сейчас у прилавка (null — никого).</summary>
        public void Attend(Transform buyer) { _buyer = buyer; _buyers = buyer ? 1 : 0; }

        public void Engage(Transform buyer)
        {
            _buyers++;
            _buyer = buyer;
        }

        public void Release()
        {
            _buyers = Mathf.Max(0, _buyers - 1);
            if (_buyers == 0) _buyer = null;
        }

        void Update()
        {
            if (!_anim) return;
            float now = Time.time;
            _anim.SetBool(TalkingId, _buyers > 0);
            var look = _rest;
            if (_buyers > 0 && _buyer)
            {
                var d = _buyer.position - transform.position; d.y = 0;
                if (d.sqrMagnitude > 0.01f) look = Quaternion.LookRotation(d);
            }
            transform.rotation = Quaternion.RotateTowards(transform.rotation, look, 120f * Time.deltaTime);

            bool lay = Laying && _buyers == 0;
            if (_canLay) _anim.SetBool(ArrangeId, lay);
            _anim.SetBool(SellingId, !lay && _buyers == 0 && now < _sellUntil);
            if (_buyers == 0 && now >= _next)
            {
                if (_rng.NextDouble() < 0.5) _sellUntil = now + 4f; else _anim.SetTrigger(LookId);
                _next = now + 6f + (float)_rng.NextDouble() * 6f;
            }
        }
    }
}
