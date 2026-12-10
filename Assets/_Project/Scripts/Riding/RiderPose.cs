using UnityEngine;

namespace Posht.Riding
{
    /// <summary>
    /// Поза «верхом» поверх анимации (Humanoid): бёдра вперёд и в стороны, колени согнуты.
    /// Повороты в осях корня персонажа — не зависят от осей костей в FBX. Работает в LateUpdate после Animator.
    /// </summary>
    [RequireComponent(typeof(Animator))]
    public sealed class RiderPose : MonoBehaviour
    {
        [Range(0f, 1f)] public float Weight;
        public float ThighLift = 75f, ThighSpread = 18f, KneeBend = 80f;

        Animator _anim;
        Transform _lt, _rt, _lk, _rk;

        void Awake()
        {
            _anim = GetComponent<Animator>();
            if (!_anim.isHuman) { enabled = false; return; }
            _lt = _anim.GetBoneTransform(HumanBodyBones.LeftUpperLeg);
            _rt = _anim.GetBoneTransform(HumanBodyBones.RightUpperLeg);
            _lk = _anim.GetBoneTransform(HumanBodyBones.LeftLowerLeg);
            _rk = _anim.GetBoneTransform(HumanBodyBones.RightLowerLeg);
        }

        void LateUpdate()
        {
            if (Weight <= 0.001f || !_lt) return;
            var root = transform;
            Vector3 right = root.right, fwd = root.forward;
            Bend(_lt, Quaternion.AngleAxis(-ThighLift * Weight, right) * Quaternion.AngleAxis(-ThighSpread * Weight, fwd));
            Bend(_rt, Quaternion.AngleAxis(-ThighLift * Weight, right) * Quaternion.AngleAxis(ThighSpread * Weight, fwd));
            Bend(_lk, Quaternion.AngleAxis(KneeBend * Weight, right));
            Bend(_rk, Quaternion.AngleAxis(KneeBend * Weight, right));
        }

        static void Bend(Transform t, Quaternion worldDelta)
        {
            if (t) t.rotation = worldDelta * t.rotation;
        }
    }
}
