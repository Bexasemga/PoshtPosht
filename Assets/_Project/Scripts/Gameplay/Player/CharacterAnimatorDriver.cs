using System;
using UnityEngine;

namespace Posht.Gameplay.Player
{
    /// <summary>
    /// Передаёт состояние игрока в Animator (AC_Character): скорость, «толкает тачку», «несёт товар»;
    /// пока игрок впряжён — IK кладёт кисти на ручки тачки (поза толкания сходится с реальным хватом).
    /// Источники состояния задаёт composition root (Player не зависит от сборки Cart).
    /// Висит на объекте модели (рядом с Animator), чтобы получать OnAnimatorIK.
    /// </summary>
    [RequireComponent(typeof(Animator))]
    public sealed class CharacterAnimatorDriver : MonoBehaviour
    {
        static readonly int SpeedId = Animator.StringToHash("Speed");
        static readonly int PushingId = Animator.StringToHash("Pushing");
        static readonly int CarryingId = Animator.StringToHash("Carrying");

        [SerializeField] float speedDamp = 0.1f;
        [Tooltip("Как быстро руки «прилипают» к ручкам, с")]
        [SerializeField] float ikBlendTime = 0.25f;

        Animator _anim;
        PlayerMotor _motor;
        Func<bool> _pushing, _carrying;
        Func<(Vector3 left, Vector3 right)?> _grips;
        float _ik, _ikVel;

        public float IkWeight => _ik;
        /// <summary>Сидит верхом (ишак, машина): скорость для аниматора — 0, позу ног задаёт RiderPose.</summary>
        public bool Seated { get; set; }
        /// <summary>Хват поверх источника из Init (поводья/руль, пока игрок в транспорте); null — обычный.</summary>
        public Func<(Vector3 left, Vector3 right)?> GripsOverride { get; set; }

        public void Init(PlayerMotor motor, Func<bool> pushing, Func<bool> carrying, Func<(Vector3 left, Vector3 right)?> grips)
        {
            _motor = motor;
            _pushing = pushing;
            _carrying = carrying;
            _grips = grips;
        }

        (Vector3 left, Vector3 right)? Grips() => GripsOverride != null ? GripsOverride() : _grips?.Invoke();

        void Awake() => _anim = GetComponent<Animator>();

        void Update()
        {
            if (_motor == null) return;
            _anim.SetFloat(SpeedId, Seated ? 0f : _motor.HorizontalSpeed, speedDamp, Time.deltaTime);
            _anim.SetBool(PushingId, _pushing != null && _pushing());
            _anim.SetBool(CarryingId, _carrying != null && _carrying());
            float goal = Grips() != null ? 1f : 0f;
            _ik = Mathf.SmoothDamp(_ik, goal, ref _ikVel, ikBlendTime);
        }

        void OnAnimatorIK(int layer)
        {
            var g = Grips();
            if (_ik < 0.01f || g == null) return;
            Set(AvatarIKGoal.LeftHand, g.Value.left);
            Set(AvatarIKGoal.RightHand, g.Value.right);
        }

        void Set(AvatarIKGoal goal, Vector3 p)
        {
            _anim.SetIKPositionWeight(goal, _ik);
            _anim.SetIKPosition(goal, p);
        }
    }
}
