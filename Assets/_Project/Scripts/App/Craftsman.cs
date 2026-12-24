using UnityEngine;

namespace Posht.App
{
    /// <summary>
    /// Мастер за работой (ряд ремесленников): кузнец бьёт молотом — звон и искры, гончар тянет стенку на крутящемся круге,
    /// резчик стучит киянкой, бешикчи качает колыбель; Kick — удар ногой для детей с мячом (<see cref="BallGame"/>).
    /// Руки ведёт IK, инструмент следует за кистью. Висит рядом с Animator.
    /// </summary>
    [RequireComponent(typeof(Animator))]
    public sealed class Craftsman : MonoBehaviour
    {
        public enum Work { Hammer, Wheel, Carve, Rock, Kick }
        static readonly int SitId = Animator.StringToHash("SitBench");

        public Work work;
        public bool sit;
        [Tooltip("Инструмент в правой руке")] public Transform tool;
        [Tooltip("Куда бьёт / что держит")] public Transform target;
        [Tooltip("Что крутится или качается")] public Transform turn;
        public float beat = 1.15f;

        Animator _a;
        Transform _hand;
        Quaternion _spineParent, _spineRest, _chestParent, _chestRest;      // поза покоя корпуса — от неё считается наклон
        AudioSource _src;
        ParticleSystem _sparks;
        float _phase, _prev, _lift;
        int _hits;

        /// <summary>Мах ногой 0..1 — ставит BallGame.</summary>
        public float Swing { get; set; }
        public int Hits => _hits;
        /// <summary>Где левая рука кузнеца держит клещи.</summary>
        public Vector3 HoldPoint => target.position - transform.right * 0.355f + Vector3.up * 0.17f - transform.forward * 0.34f;

        void Awake()
        {
            _a = GetComponent<Animator>();
            _hand = _a.GetBoneTransform(HumanBodyBones.RightHand);
            Rest(HumanBodyBones.Spine, out _spineParent, out _spineRest);
            Rest(HumanBodyBones.Chest, out _chestParent, out _chestRest);
            _phase = Mathf.Repeat(transform.position.x * 0.37f + transform.position.z * 0.13f, 1f);
            if (work is Work.Hammer or Work.Carve)
            {
                _src = gameObject.AddComponent<AudioSource>();
                _src.playOnAwake = false; _src.spatialBlend = 1f; _src.rolloffMode = AudioRolloffMode.Linear; _src.dopplerLevel = 0f;
                _src.minDistance = 2.5f; _src.maxDistance = work == Work.Hammer ? 42f : 20f;
                _src.clip = work == Work.Hammer ? CraftSynth.Anvil : CraftSynth.Mallet;
            }
            if (work == Work.Hammer && target) _sparks = CraftSynth.Sparks(target);
        }

        void OnEnable()
        {
            if (!sit || !_a) return;
            _a.SetBool(SitId, true); _a.Play("SitBench", 0, 0.3f);
        }

        void Update()
        {
            float dt = Time.deltaTime;
            switch (work)
            {
                case Work.Hammer:
                case Work.Carve:
                {
                    float c = Time.time / beat + _phase, u = c - Mathf.Floor(c);
                    int group = work == Work.Hammer ? 6 : 9;
                    bool rest = Mathf.FloorToInt(c) % group >= group - 1;          // пауза: перевести дух, посмотреть на работу
                    // замах — удар — отскок
                    float h = u < 0.56f ? Mathf.SmoothStep(0.06f, 1f, u / 0.56f) : u < 0.7f ? 1f - Mathf.Pow((u - 0.56f) / 0.14f, 2f) : 0.1f * Mathf.Sin((u - 0.7f) / 0.3f * Mathf.PI);
                    _lift = rest ? Mathf.MoveTowards(_lift, 0.12f, dt * 2f) : h;
                    if (!rest && _prev < 0.7f && u >= 0.7f) { _lift = 0f; Strike(); }     // кадр удара касается железа при любой частоте кадров
                    _prev = u;
                    break;
                }
                case Work.Wheel: if (turn) turn.Rotate(0f, 320f * dt, 0f, Space.Self); break;
                case Work.Rock: if (turn) turn.localRotation = Quaternion.Euler(Mathf.Sin(Time.time * 1.9f) * 10f, 0f, 0f); break;
                case Work.Kick: Swing = Mathf.MoveTowards(Swing, 0f, dt * 2.6f); break;
            }
        }

        void Strike()
        {
            _hits++;
            if (_src) { _src.pitch = Random.Range(0.96f, 1.05f); _src.PlayOneShot(_src.clip, Random.Range(0.55f, 0.85f)); }
            if (_sparks) _sparks.Emit(Random.Range(12, 24));
        }

        // направление инструмента: от хвата к бойку; поднят — смотрит вверх-назад
        Quaternion ToolRotation => Quaternion.AngleAxis(-(work == Work.Hammer ? 118f : 62f) * _lift, transform.right) * Quaternion.LookRotation(transform.forward, Vector3.up);

        void Rest(HumanBodyBones bone, out Quaternion parent, out Quaternion local)
        {
            var t = _a.GetBoneTransform(bone);
            parent = t ? Quaternion.Inverse(transform.rotation) * t.parent.rotation : Quaternion.identity;
            local = t ? t.localRotation : Quaternion.identity;
        }

        /// <summary>Наклон корпуса вперёд, градусы: руки у персонажей короткие, стоя прямо мастер не достаёт до работы.</summary>
        void Bend(float spine, float chest)
        {
            _a.SetBoneLocalRotation(HumanBodyBones.Spine, Quaternion.Inverse(_spineParent) * Quaternion.AngleAxis(spine, Vector3.right) * _spineParent * _spineRest);
            if (chest > 0f) _a.SetBoneLocalRotation(HumanBodyBones.Chest, Quaternion.Inverse(_chestParent) * Quaternion.AngleAxis(chest, Vector3.right) * _chestParent * _chestRest);
        }

        /// <summary>Ноги шире, колени чуть согнуты: ступни остаются на полу, таз опускается.</summary>
        void Stance(float down, float step, float wide)
        {
            Vector3 f = transform.forward, r = transform.right;
            var left = _a.GetIKPosition(AvatarIKGoal.LeftFoot); var right = _a.GetIKPosition(AvatarIKGoal.RightFoot);
            _a.bodyPosition += Vector3.down * down - f * (step * 0.25f);
            Set(AvatarIKGoal.LeftFoot, left + f * step - r * wide, 1f);
            Set(AvatarIKGoal.RightFoot, right - f * (step * 0.7f) + r * wide, 1f);
        }

        void LateUpdate()
        {
            if (!tool || !_hand || work is not (Work.Hammer or Work.Carve)) return;
            tool.SetPositionAndRotation(_hand.position, ToolRotation);
        }

        void OnAnimatorIK(int layer)
        {
            if (!_a) return;
            Vector3 f = transform.forward, r = transform.right, o = transform.position;
            switch (work)
            {
                case Work.Hammer when target:
                {
                    // бьёт всем корпусом: на замахе выпрямляется, на ударе наклоняется к наковальне
                    Bend(Mathf.Lerp(30f, 13f, _lift), Mathf.Lerp(12f, 2f, _lift));
                    Stance(0.07f, 0.15f, 0.05f);
                    var low = target.position - f * 0.33f + Vector3.up * 0.11f + r * 0.03f;
                    var high = o + Vector3.up * 1.64f + r * 0.30f + f * 0.20f;
                    var p = Vector3.Lerp(low, high, _lift) + f * (0.12f * Mathf.Sin(_lift * Mathf.PI));
                    Set(AvatarIKGoal.RightHand, p, 1f);
                    // левая держит клещи (рукояти — в модели кузницы)
                    Set(AvatarIKGoal.LeftHand, HoldPoint, 1f);
                    Look(target.position);
                    break;
                }
                case Work.Carve when target:
                {
                    Bend(20f, 8f);
                    Stance(0.03f, 0.08f, 0.03f);
                    var low = target.position - f * 0.2f + Vector3.up * 0.22f + r * 0.1f;
                    Set(AvatarIKGoal.RightHand, low + (Vector3.up * 0.2f - f * 0.05f) * _lift, 1f);
                    Set(AvatarIKGoal.LeftHand, target.position - r * 0.09f + Vector3.up * 0.1f, 1f);
                    Look(target.position);
                    break;
                }
                case Work.Wheel when target:
                {
                    Bend(16f, 6f);
                    float y = 0.1f + 0.08f * Mathf.Sin(Time.time * 0.9f);
                    var c = target.position + Vector3.up * y - f * 0.03f;
                    Set(AvatarIKGoal.RightHand, c + r * 0.15f, 1f); Set(AvatarIKGoal.LeftHand, c - r * 0.15f, 1f);
                    Look(c);
                    break;
                }
                case Work.Rock when target:
                    Set(AvatarIKGoal.RightHand, target.position, 1f);
                    Look(target.position - Vector3.up * 0.3f);
                    break;
                case Work.Kick when Swing > 0.01f:
                {
                    float k = Mathf.Sin(Swing * Mathf.PI);
                    Set(AvatarIKGoal.RightFoot, o + f * (0.1f + 0.42f * k) + r * 0.06f + Vector3.up * (0.08f + 0.2f * k), k);
                    break;
                }
            }
        }

        void Set(AvatarIKGoal g, Vector3 p, float w) { _a.SetIKPositionWeight(g, w); _a.SetIKPosition(g, p); }
        void Look(Vector3 p) { _a.SetLookAtWeight(0.8f, 0.25f, 0.8f, 0f, 0.6f); _a.SetLookAtPosition(p); }
    }
}
