using Posht.Audio;
using UnityEngine;

namespace Posht.App
{
    /// <summary>
    /// Канатоходец (дорвоз): ходит по канату туда-обратно, шест уравновешивает наклоны тела, ступни ставятся точно на канат (IK).
    /// На середине иногда замирает и приветствует зрителей. Висит рядом с Animator; двигает корень актёра.
    /// Высота, длина и провис каната — как в BlenderScripts/generate_places.py (ROPE_Y, ROPE_X, SAG), менять вместе.
    /// </summary>
    [RequireComponent(typeof(Animator))]
    public sealed class RopeWalker : MonoBehaviour
    {
        public const float RopeY = 6.2f, RopeX = 8.6f, Sag = 0.2f, Edge = 8.1f;
        static readonly int SpeedId = Animator.StringToHash("Speed"), GreetId = Animator.StringToHash("Greet");

        public Transform rig, body, pole, left, right;
        public float speed = 0.62f;

        Animator _a;
        float _x = -Edge, _dir = 1f, _wait = 1.5f, _yaw = 90f, _v, _lean;
        bool _saluted;

        /// <summary>Зрители стоят с юга, внизу.</summary>
        Vector3 Public => rig.TransformPoint(0f, 1.5f, -4f);

        /// <summary>Стоит на площадке или середине (для снимков и тестов).</summary>
        public bool Resting => _wait > 0f;
        public float X => _x;

        public static float HeightAt(float x) => RopeY - Sag * (1f - x / RopeX * (x / RopeX));

        void Awake() { _a = GetComponent<Animator>(); }

        void OnEnable() { if (_a && _a.isActiveAndEnabled) _a.Play("Locomotion", 0, 0f); }

        void Update()
        {
            if (!rig || !body) return;
            float dt = Time.deltaTime, want = 0f;
            if (_wait > 0f) _wait -= dt;
            else
            {
                want = speed;
                _x += _dir * _v * dt;
                if (_x * _dir >= Edge) { _x = Edge * _dir; _dir = -_dir; _wait = 3.2f; _saluted = false; want = 0f; Sound.Play("cheer", Public, 0.8f); Soundscape.Later(0.5f, "applause", Public, 0.9f); }
                else if (!_saluted && Mathf.Abs(_x) < 0.12f)
                {
                    _saluted = true; Sound.Play("applause", Public); Soundscape.Later(0.9f, "whistle", Public + Vector3.right * 2f, 0.8f);
                    _wait = 4f; want = 0f;
                    if (_a) _a.SetTrigger(GreetId);
                }
            }
            if (want > 0f && _v <= 0f && Mathf.Abs(_x) > Edge - 0.1f) Sound.Play("gasp", Public, 0.8f);                                          // шагнул с площадки на канат
            _v = Mathf.MoveTowards(_v, want, dt * 1.4f);
            if (_a) _a.SetFloat(SpeedId, _v, 0.15f, dt);

            // разворот — на площадке; по канату идёт ровно
            _yaw = Mathf.MoveTowardsAngle(_yaw, _dir > 0 ? 90f : -90f, dt * 95f);
            float t = Time.time;
            bool onRope = Mathf.Abs(_x) < Edge - 0.2f;
            float sway = (Mathf.Sin(t * 1.9f) * 2.6f + Mathf.Sin(t * 0.83f + 1.7f) * 2.2f) * (onRope ? 1f : 0.25f);
            _lean = Mathf.Lerp(_lean, sway, dt * 4f);
            body.position = rig.TransformPoint(new Vector3(_x, HeightAt(_x), 0f));
            body.rotation = rig.rotation * Quaternion.Euler(0f, _yaw, 0f) * Quaternion.Euler(0f, 0f, _lean);
            if (pole) pole.localRotation = Quaternion.Euler(0f, Mathf.Sin(t * 0.7f) * 3f, -_lean * 2.4f + Mathf.Sin(t * 2.3f) * 1.5f);
        }

        void OnAnimatorIK(int layer)
        {
            if (!_a) return;
            Hand(AvatarIKGoal.LeftHand, left); Hand(AvatarIKGoal.RightHand, right);
            Foot(AvatarIKGoal.LeftFoot); Foot(AvatarIKGoal.RightFoot);
        }

        void Hand(AvatarIKGoal g, Transform t)
        {
            if (!t) return;
            _a.SetIKPositionWeight(g, 1f); _a.SetIKPosition(g, t.position);
        }

        void Foot(AvatarIKGoal g)
        {
            var p = body.InverseTransformPoint(_a.GetIKPosition(g));
            p.x *= 0.12f;                                         // обе ступни — на одной линии
            _a.SetIKPositionWeight(g, 0.95f); _a.SetIKPosition(g, body.TransformPoint(p));
        }
    }
}
