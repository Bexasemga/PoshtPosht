using System.Collections.Generic;
using UnityEngine;

namespace Posht.Gameplay.NPC
{
    /// <summary>
    /// Лицо и характер персонажа: моргание, эмоция, движение губ при речи, взгляд на собеседника и своя походка.
    /// Формы лица (Blink, Smile, Angry, Surprise, Sad, Talk) приходят из Blender (posht_people.py). Компонент кладёт на модель
    /// ArtImportPostprocessor. Считает только <see cref="FaceDirector"/> и только для людей рядом с камерой.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class FaceAnimator : MonoBehaviour, Posht.Core.ISpeaker
    {
        public enum Mood { Calm, Smile, Angry, Surprise, Sad }

        static readonly string[] ShapeNames = { "Blink", "Smile", "Angry", "Surprise", "Sad", "Talk" };
        const int Blink = 0, Talk = 5;
        static readonly int StyleId = Animator.StringToHash("Style");
        static readonly int TalkingId = Animator.StringToHash("Talking");
        static readonly int HagglingId = Animator.StringToHash("Haggling");

        internal static readonly List<FaceAnimator> Alive = new();

        [Tooltip("Походка: 0 — обычная, 1 — старческая, 2 — мягкая женская")]
        public float walkStyle;
        [Tooltip("Обычное выражение лица (0..1 улыбки)")]
        [Range(0, 1)] public float warmth = 0.25f;

        SkinnedMeshRenderer _face;
        readonly int[] _shape = new int[6];
        readonly float[] _w = new float[6];
        readonly float[] _shown = new float[6];
        Animator _anim;
        Transform _head;
        Mood _mood;
        float _moodUntil, _speakUntil, _nextBlink, _blinkT = 1f, _seed, _look;
        Quaternion _lookRot = Quaternion.identity;
        bool _ready, _hasTalking;

        public Mood Current => Time.time < _moodUntil ? _mood : Mood.Calm;
        public bool IsSpeaking => Time.time < _speakUntil;
        public Transform Head => _head;
        /// <summary>Лицо на портрете: мимика работает, даже если человек далеко от камеры.</summary>
        public bool AlwaysLive { get; set; }
        public bool HasFace => _face;

        /// <summary>Показать эмоцию на время.</summary>
        public void Express(Mood mood, float seconds) { _mood = mood; _moodUntil = Time.time + seconds; }

        /// <summary>Говорит: губы двигаются, пока не кончится время.</summary>
        public void Speak(float seconds) => _speakUntil = Mathf.Max(_speakUntil, Time.time + seconds);

        void OnEnable()
        {
            Setup();
            if (_anim && _anim.runtimeAnimatorController) ApplyStyle();
            if (!Alive.Contains(this)) Alive.Add(this);
        }

        void OnDisable() => Alive.Remove(this);

        void ApplyStyle()
        {
            foreach (var p in _anim.parameters)
            {
                if (p.nameHash == StyleId) _anim.SetFloat(StyleId, walkStyle);
                if (p.nameHash == HagglingId) _hasTalking = true;
            }
        }

        void Setup()
        {
            if (_ready) return;
            _ready = true;
            _anim = GetComponent<Animator>();
            _head = _anim && _anim.isHuman ? _anim.GetBoneTransform(HumanBodyBones.Head) : null;
            foreach (var r in GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (!r.sharedMesh || r.sharedMesh.blendShapeCount == 0) continue;
                _face = r;
                for (int i = 0; i < ShapeNames.Length; i++)
                {
                    _shape[i] = -1;
                    for (int k = 0; k < r.sharedMesh.blendShapeCount; k++)
                        if (r.sharedMesh.GetBlendShapeName(k).EndsWith(ShapeNames[i])) { _shape[i] = k; break; }
                }
                break;
            }
            _seed = Mathf.Abs(transform.position.x * 12.9898f + transform.position.z * 78.233f + name.Length * 3.1f) % 100f;
            _nextBlink = Time.time + 1f + _seed % 3f;
        }

        /// <summary>Шаг мимики и взгляда. Вызывает FaceDirector в LateUpdate — после позы аниматора.</summary>
        internal void Tick(float dt, Vector3? lookAt, bool detail)
        {
            float now = Time.time;
            LookAt(lookAt, dt);
            if (!_face || !detail) return;

            // моргание: 0.16 с, иногда двойное
            if (now >= _nextBlink)
            {
                _blinkT = 0f;
                float r = Mathf.PerlinNoise(_seed, now * 0.37f);
                _nextBlink = now + (r > 0.72f ? 0.28f : 1.8f + r * 4.5f);
            }
            _blinkT = Mathf.Min(1f, _blinkT + dt / 0.16f);
            float blink = Mathf.Sin(_blinkT * Mathf.PI);

            var mood = Current;
            float k = 1f - Mathf.Exp(-dt * 7f);
            for (int i = 1; i <= 4; i++)
            {
                float target = (int)mood == i ? 1f : i == 1 && mood == Mood.Calm ? warmth : 0f;
                _w[i] = Mathf.Lerp(_w[i], target, k);
            }
            bool speaking = now < _speakUntil || (_hasTalking && _anim.isActiveAndEnabled && (_anim.GetBool(TalkingId) || _anim.GetBool(HagglingId)));
            // слоги: быстрый шум с паузами между словами
            float syl = speaking ? Mathf.Clamp01(Mathf.PerlinNoise(_seed + now * 7.5f, 3.7f) * 1.9f - 0.45f) * Mathf.Clamp01(Mathf.PerlinNoise(9.1f, _seed + now * 1.6f) * 3f - 0.6f) : 0f;
            _w[Talk] = Mathf.Lerp(_w[Talk], syl * 0.85f, 1f - Mathf.Exp(-dt * 22f));
            _w[Blink] = blink * (1f - 0.35f * _w[1]);
            for (int i = 0; i < 6; i++)
            {
                if (_shape[i] < 0 || Mathf.Abs(_w[i] - _shown[i]) < 0.004f) continue;
                _shown[i] = _w[i];
                _face.SetBlendShapeWeight(_shape[i], _w[i] * 100f);
            }
        }

        void LookAt(Vector3? p, float dt)
        {
            if (!_head) return;
            float want = 0f;
            var target = _head.rotation;
            if (p.HasValue)
            {
                var d = p.Value - _head.position;
                var fwd = transform.forward;
                var flat = new Vector3(d.x, 0, d.z);
                float yaw = Vector3.SignedAngle(fwd, flat, Vector3.up);
                if (Mathf.Abs(yaw) < 80f && flat.sqrMagnitude > 0.09f)
                {
                    float pitch = Mathf.Clamp(-Mathf.Atan2(d.y, flat.magnitude) * Mathf.Rad2Deg, -22f, 22f);
                    yaw = Mathf.Clamp(yaw, -58f, 58f);
                    // поворот головы относительно того, что поставил клип: добавляем рыскание и наклон в осях тела
                    target = Quaternion.AngleAxis(yaw, Vector3.up) * Quaternion.AngleAxis(pitch, transform.right) * _head.rotation;
                    want = 0.8f;
                }
            }
            _look = Mathf.MoveTowards(_look, want, dt * 1.8f);
            if (_look <= 0.001f) { _lookRot = Quaternion.identity; return; }
            // храним сглаженную добавку в мировых осях, чтобы голова не дёргалась вслед за шагом
            var add = want > 0f ? target * Quaternion.Inverse(_head.rotation) : _lookRot;
            _lookRot = Quaternion.Slerp(_lookRot, add, 1f - Mathf.Exp(-dt * 6f));
            _head.rotation = Quaternion.Slerp(Quaternion.identity, _lookRot, _look) * _head.rotation;
        }
    }
}
