using UnityEngine;

namespace Posht.App
{
    /// <summary>Зритель: голова и взгляд следят за целью (канатоходец над площадкой).</summary>
    [RequireComponent(typeof(Animator))]
    public sealed class Watcher : MonoBehaviour
    {
        public Transform target;
        Animator _a;
        void Awake() => _a = GetComponent<Animator>();
        void OnAnimatorIK(int layer)
        {
            if (!_a || !target) return;
            _a.SetLookAtWeight(0.95f, 0.15f, 0.85f, 0f, 0.55f);
            _a.SetLookAtPosition(target.position + Vector3.up * 1.3f);
        }
    }
}
