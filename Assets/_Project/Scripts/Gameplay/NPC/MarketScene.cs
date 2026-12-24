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
        public enum Kind { Bargain, Chat, Eat, Tapchan, Bench, Dance }

        static readonly int TalkingId = Animator.StringToHash("Talking");
        static readonly int SellingId = Animator.StringToHash("Selling");
        static readonly int LookId = Animator.StringToHash("LookAround");
        static readonly int PickId = Animator.StringToHash("PickUp");
        static readonly int RefuseId = Animator.StringToHash("Refuse");
        static readonly int HagglingId = Animator.StringToHash("Haggling");
        static readonly int SittingId = Animator.StringToHash("Sitting");
        static readonly int TeaId = Animator.StringToHash("Tea");
        static readonly int BenchId = Animator.StringToHash("SitBench");
        static readonly int DancingId = Animator.StringToHash("Dancing");

        public Kind kind = Kind.Chat;
        [Tooltip("В торге: индекс продавца (остальные — покупатели)")]
        public int sellerIndex;

        Animator[] _anims;
        FaceAnimator[] _faces;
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
            _faces = new FaceAnimator[_anims.Length];
            _people = new Transform[_anims.Length];
            _rest = new Quaternion[_anims.Length];
            for (int i = 0; i < _anims.Length; i++)
            {
                // человек — прямой потомок сценки, аниматор — в его модели
                var t = _anims[i].transform;
                while (t.parent != transform && t.parent != null) t = t.parent;
                _people[i] = t;
                _faces[i] = _anims[i].GetComponent<FaceAnimator>();
                _rest[i] = t.rotation;
            }
            _rng = new System.Random(name.GetHashCode());
            _next = Time.time + (float)_rng.NextDouble() * 2f;
        }

        bool Seated => kind == Kind.Tapchan || kind == Kind.Bench;

        /// <summary>Аниматор выключенной группы забывает параметры — позу сидящих и танцующих ставим при каждом включении.</summary>
        void OnEnable()
        {
            if (_anims == null) return;
            int id = kind == Kind.Tapchan ? SittingId : kind == Kind.Bench ? BenchId : kind == Kind.Dance ? DancingId : 0;
            if (id == 0) return;
            foreach (var a in _anims)
            {
                if (!a) continue;
                a.SetBool(id, true);
                a.Play(kind == Kind.Tapchan ? "Sit" : kind == Kind.Bench ? "SitBench" : "Dance", 0, (float)_rng.NextDouble());   // сразу в позе, без «вставания»
            }
        }

        void Update()
        {
            if (_anims.Length == 0 || kind == Kind.Dance) return;
            float now = Time.time;
            if (now >= _next) NextTurn(now);

            if (Seated) return;                                      // сидящих возит вагон метро и лодка: мировой поворот им держать нельзя
            // слушатели поворачиваются к говорящему (но не дальше 50° от своей позы)
            for (int i = 0; i < _people.Length; i++)
            {
                var target = _rest[i];
                if (_speaker >= 0 && _speaker != i && !Seated)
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

            // слушатели смотрят на говорящего, он — на одного из них
            for (int i = 0; i < _faces.Length; i++)
            {
                if (!_faces[i]) continue;
                int at = _faces.Length < 2 ? -1 : i != _speaker && _speaker >= 0 ? _speaker : Other(i);
                _faces[i].Partner = at >= 0 && _faces[at] ? _faces[at].Head : null;
            }

            for (int i = 0; i < _anims.Length; i++)
            {
                var a = _anims[i];
                if (!a || !a.isActiveAndEnabled) continue;
                bool speaking = i == _speaker;
                if (speaking && _faces[i])
                {
                    _faces[i].Speak(2.2f);
                    if (_rng.NextDouble() < 0.45) _faces[i].Express(FaceAnimator.Mood.Smile, 2.5f);
                }
                if (Seated)                                          // сидящие говорят лицом; кто молчит — пьёт чай
                {
                    if (kind == Kind.Tapchan) a.SetBool(TeaId, !speaking && _rng.NextDouble() < 0.55);
                    continue;
                }
                bool haggles = speaking && kind == Kind.Bargain && _rng.NextDouble() < 0.6;
                bool sellerTalks = speaking && kind == Kind.Bargain && i == sellerIndex && _rng.NextDouble() < 0.6;
                a.SetBool(SellingId, sellerTalks);
                a.SetBool(HagglingId, haggles && !sellerTalks);
                a.SetBool(TalkingId, speaking && !sellerTalks && !haggles);
                if (!speaking)
                {
                    double r = _rng.NextDouble();
                    if (kind == Kind.Bargain && i != sellerIndex && r < 0.25) a.SetTrigger(PickId);   // щупает товар
                    else if (kind == Kind.Bargain && i != sellerIndex && r < 0.36)                    // «дорого!»
                    {
                        a.SetTrigger(RefuseId);
                        if (_faces[i]) _faces[i].Express(FaceAnimator.Mood.Sad, 2.5f);
                    }
                    else if (r < 0.2) a.SetTrigger(LookId);
                }
            }
            _next = now + (pause ? 1.5f : 2.5f) + (float)_rng.NextDouble() * 3f;
        }

        int Other(int idx) => (idx + 1 + _rng.Next(_anims.Length - 1)) % _anims.Length;
    }
}
