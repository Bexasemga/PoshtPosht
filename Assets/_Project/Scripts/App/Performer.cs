using UnityEngine;

namespace Posht.App
{
    /// <summary>
    /// Музыкант на площади: руки держат инструмент (IK к точкам модели), инструмент закреплён у рта или груди.
    /// Дойра и рубаб — правая рука бьёт в такт (6/8), карнай и сурнай — чуть покачиваются. Висит рядом с Animator.
    /// </summary>
    [RequireComponent(typeof(Animator))]
    public sealed class Performer : MonoBehaviour
    {
        public enum Play { Horn, Drum, Lute, Stir }
        public Play play;
        public Transform instrument, left, right;
        [Tooltip("Доля такта, с")] public float beat = 0.34f;
        /// <summary>Секунда записи, под которую он играет; нет музыки — обычные часы.</summary>
        public System.Func<float> Clock;

        Animator _a;
        Quaternion _rest;
        float _phase;

        void Awake() { _a = GetComponent<Animator>(); if (instrument) _rest = instrument.localRotation; _phase = (transform.position.x * 3.1f) % 1f; }

        void Update()
        {
            if (!instrument || play != Play.Horn) return;
            float t = Time.time * 1.3f + _phase * 6f;
            instrument.localRotation = _rest * Quaternion.Euler(Mathf.Sin(t) * 4f, Mathf.Sin(t * 0.63f) * 6f, 0f);
        }

        void OnAnimatorIK(int layer)
        {
            if (!_a || !left || !right) return;
            Vector3 r = right.position, l = left.position;
            float s = Clock != null ? Clock() : 0f, t = (s > 0f ? s : Time.time) / beat;
            if (play == Play.Drum) r += right.forward * (Mathf.Abs(Mathf.Sin(t * Mathf.PI)) * 0.10f);
            else if (play == Play.Lute) r += right.up * (Mathf.Sin(t * Mathf.PI * 2f) * 0.035f);
            else if (play == Play.Stir) { var o = new Vector3(Mathf.Cos(t), 0f, Mathf.Sin(t)) * 0.09f; r += o; l += o; }
            Set(AvatarIKGoal.LeftHand, l); Set(AvatarIKGoal.RightHand, r);
        }

        void Set(AvatarIKGoal g, Vector3 p) { _a.SetIKPositionWeight(g, 1f); _a.SetIKPosition(g, p); }
    }
}
