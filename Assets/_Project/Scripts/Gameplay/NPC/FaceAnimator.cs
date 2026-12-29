using System.Collections.Generic;
using UnityEngine;

namespace Posht.Gameplay.NPC
{
    /// <summary>
    /// Лицо и характер персонажа: моргание, эмоция, движение губ при речи, взгляд на собеседника и своя походка.
    /// Глаза живут отдельно от головы: сначала быстро переводят взгляд, голова догоняет; без цели — мелкие скачки по сторонам.
    /// Формы лица (Blink, Smile, Angry, Surprise, Sad, Talk, Look…, BrowUp, Round) приходят из Blender (posht_people.py). Компонент кладёт на модель
    /// ArtImportPostprocessor. Считает только <see cref="FaceDirector"/> и только для людей рядом с камерой.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class FaceAnimator : MonoBehaviour, Posht.Core.ISpeaker
    {
        public enum Mood { Calm, Smile, Angry, Surprise, Sad }

        static readonly string[] ShapeNames = { "Blink", "Smile", "Angry", "Surprise", "Sad", "Talk", "LookL", "LookR", "LookU", "LookD", "BrowUp", "Round" };
        const int Blink = 0, Talk = 5, LookL = 6, LookR = 7, LookU = 8, LookD = 9, Brow = 10, Round = 11, Shapes = 12;
        const float EyeSide = 15f, EyeUp = 12f;            // градусов взгляда на полную форму
        static readonly int StyleId = Animator.StringToHash("Style");
        static readonly int TalkingId = Animator.StringToHash("Talking");
        static readonly int HagglingId = Animator.StringToHash("Haggling");

        internal static readonly List<FaceAnimator> Alive = new();
        /// <summary>Все живые лица сцены.</summary>
        public static IReadOnlyList<FaceAnimator> All => Alive;
        /// <summary>Заговорил: лицо и секунды. Слушает озвучка — у каждого говорящего рта есть голос.</summary>
        public static event System.Action<FaceAnimator, float> Spoke;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)] static void Forget() => Spoke = null;

        [Tooltip("Походка: 0 — обычная, 1 — старческая, 2 — мягкая женская")]
        public float walkStyle;
        [Tooltip("Обычное выражение лица (0..1 улыбки)")]
        [Range(0, 1)] public float warmth = 0.25f;

        SkinnedMeshRenderer _face;
        readonly int[] _shape = new int[Shapes];
        readonly float[] _w = new float[Shapes];
        readonly float[] _shown = new float[Shapes];
        Animator _anim;
        Transform _head, _neck;
        Vector3 _headFwd = Vector3.forward, _headUp = Vector3.up;      // «вперёд» и «вверх» лица в осях кости
        Vector2 _eye, _glance; float _nextGlance, _browFlash, _greeted = -99f;
        Mood _mood;
        float _moodUntil, _speakUntil, _nextBlink, _blinkT = 1f, _seed, _look;
        Quaternion _lookRot = Quaternion.identity;
        bool _ready, _hasTalking;

        public Mood Current => Time.time < _moodUntil ? _mood : Mood.Calm;
        public bool IsSpeaking => Time.time < _speakUntil;
        public Transform Head => _head;
        /// <summary>На кого смотрит в разговоре (голова собеседника). Сцена торга меняет его по ходу беседы.</summary>
        public Transform Partner { get; set; }
        public Vector2 Eyes => _eye;
        /// <summary>Лицо на портрете: мимика работает, даже если человек далеко от камеры.</summary>
        public bool AlwaysLive { get; set; }
        public bool HasFace => _face;

        /// <summary>Показать эмоцию на время.</summary>
        public void Express(Mood mood, float seconds) { _mood = mood; _moodUntil = Time.time + seconds; }

        /// <summary>Говорит: губы двигаются, пока не кончится время.</summary>
        public void Speak(float seconds) { _speakUntil = Mathf.Max(_speakUntil, Time.time + seconds); Spoke?.Invoke(this, seconds); }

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
            _neck = _anim && _anim.isHuman ? _anim.GetBoneTransform(HumanBodyBones.Neck) : null;
            foreach (var r in GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (!r.sharedMesh || r.sharedMesh.blendShapeCount == 0) continue;
                _face = r;
                int hb = System.Array.IndexOf(r.bones, _head);
                var bind = r.sharedMesh.bindposes;
                if (hb >= 0 && hb < bind.Length)                      // куда смотрит лицо — из позы привязки, а не из случайного кадра анимации
                {
                    _headFwd = bind[hb].MultiplyVector(r.transform.InverseTransformDirection(transform.forward)).normalized;
                    _headUp = bind[hb].MultiplyVector(r.transform.InverseTransformDirection(transform.up)).normalized;
                }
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
            Gaze(lookAt, now, dt);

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
            float breath = 0.06f * Mathf.Sin(now * 0.6f + _seed);          // лицо никогда не застывает совсем
            for (int i = 1; i <= 4; i++)
            {
                float target = (int)mood == i ? 1f : i == 1 && mood == Mood.Calm ? Mathf.Clamp01(warmth + breath) : 0f;
                _w[i] = Mathf.Lerp(_w[i], target, k);
            }
            bool speaking = now < _speakUntil || (_hasTalking && _anim.isActiveAndEnabled && (_anim.GetBool(TalkingId) || _anim.GetBool(HagglingId)));
            // слоги: быстрый шум с паузами между словами
            float syl = speaking ? Mathf.Clamp01(Mathf.PerlinNoise(_seed + now * 7.5f, 3.7f) * 1.9f - 0.45f) * Mathf.Clamp01(Mathf.PerlinNoise(9.1f, _seed + now * 1.6f) * 3f - 0.6f) : 0f;
            _w[Talk] = Mathf.Lerp(_w[Talk], syl * 0.85f, 1f - Mathf.Exp(-dt * 22f));
            // губы не только открываются, но и вытягиваются на «о» и «у»; брови подчёркивают слова
            float o = speaking ? Mathf.Clamp01(Mathf.PerlinNoise(_seed + 40f, now * 4.3f) * 2.4f - 1.05f) : 0f;
            _w[Round] = Mathf.Lerp(_w[Round], o * 0.8f, 1f - Mathf.Exp(-dt * 16f));
            _w[Talk] *= 1f - 0.45f * _w[Round];
            float accent = speaking ? Mathf.Clamp01(Mathf.PerlinNoise(now * 1.1f, _seed + 7f) * 2.6f - 1.3f) : 0f;
            if (now < _browFlash) accent = 1f;
            _w[Brow] = Mathf.Lerp(_w[Brow], accent, 1f - Mathf.Exp(-dt * 11f));
            _w[Blink] = blink * (1f - 0.35f * _w[1]) * (1f - 0.4f * _w[LookD]);
            for (int i = 0; i < Shapes; i++)
            {
                if (_shape[i] < 0 || Mathf.Abs(_w[i] - _shown[i]) < 0.004f) continue;
                _shown[i] = _w[i];
                _face.SetBlendShapeWeight(_shape[i], _w[i] * 100f);
            }
        }

        /// <summary>Встретились взглядом: брови на миг вверх и улыбка. Не чаще раза в 25 с.</summary>
        public void Greet()
        {
            if (Time.time - _greeted < 25f) return;
            _greeted = Time.time; _browFlash = Time.time + 0.32f;
            if (Current == Mood.Calm) Express(Mood.Smile, 2.2f + _seed % 1.5f);
        }

        /// <summary>Глаза: остаток поворота, который голова не добрала, плюс живые скачки. Крупный скачок прячется за морганием.</summary>
        void Gaze(Vector3? p, float now, float dt)
        {
            if (!_head) return;
            if (now >= _nextGlance)
            {
                float a = Mathf.PerlinNoise(_seed * 1.7f, now * 3.1f) * 2f - 1f, b = Mathf.PerlinNoise(now * 2.7f, _seed * 2.3f) * 2f - 1f;
                bool idle = !p.HasValue;
                _glance = idle ? new Vector2(a * 26f, b * 9f - 1.5f) : new Vector2(a * 4f, b * 3f);      // на собеседнике — с глаза на глаз и на губы
                _nextGlance = now + (idle ? 0.7f + 2.6f * Mathf.PerlinNoise(_seed, now) : 0.45f + 1.3f * Mathf.PerlinNoise(_seed, now));
                if (idle && Mathf.Abs(a) > 0.55f && _nextBlink > now + 0.3f) _nextBlink = now;
            }
            var want = _glance;
            if (p.HasValue)
            {
                Vector3 f = _head.TransformDirection(_headFwd), u = _head.TransformDirection(_headUp), r = Vector3.Cross(u, f);
                var d = p.Value - (_head.position + u * 0.07f);
                float z = Vector3.Dot(d, f);
                if (z > 0.05f)
                    want += new Vector2(Mathf.Atan2(Vector3.Dot(d, r), z), Mathf.Atan2(Vector3.Dot(d, u), new Vector2(z, Vector3.Dot(d, r)).magnitude)) * Mathf.Rad2Deg;
            }
            want.x = Mathf.Clamp(want.x, -EyeSide, EyeSide); want.y = Mathf.Clamp(want.y, -EyeUp, EyeUp);
            _eye = Vector2.Lerp(_eye, want, 1f - Mathf.Exp(-dt * 26f));                    // саккада — около 0.1 с
            // x > 0 — вправо от персонажа
            _w[LookR] = Mathf.Clamp01(_eye.x / EyeSide); _w[LookL] = Mathf.Clamp01(-_eye.x / EyeSide);
            _w[LookU] = Mathf.Clamp01(_eye.y / EyeUp); _w[LookD] = Mathf.Clamp01(-_eye.y / EyeUp);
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
            var turn = Quaternion.Slerp(Quaternion.identity, _lookRot, _look);
            if (_neck)                                                      // треть поворота берёт шея: иначе голова крутится, как на штыре
            {
                var h = _head.rotation;
                _neck.rotation = Quaternion.Slerp(Quaternion.identity, turn, 0.35f) * _neck.rotation;
                _head.rotation = h;
            }
            _head.rotation = turn * _head.rotation;
        }
    }
}
