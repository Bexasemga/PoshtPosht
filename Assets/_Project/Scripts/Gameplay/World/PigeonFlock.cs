using System.Collections.Generic;
using UnityEngine;

namespace Posht.Gameplay.World
{
    /// <summary>
    /// Стайка голубей (дети — модели SM_Pigeon из BlenderScripts/generate_animals.py: части head, leg_L/R, wing_L/R).
    /// Каждый голубь бродит вокруг места стаи: шаг с характерным «кивком» (голова стоит на месте, пока тело
    /// догоняет, затем рывком вперёд), клюёт, оглядывается. Если игрок подошёл ближе fleeRadius — вспархивает
    /// с хлопаньем крыльев и садится в нескольких метрах подальше от него, потом стая потихоньку возвращается.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PigeonFlock : MonoBehaviour
    {
        [SerializeField] float wanderRadius = 2.5f;
        [SerializeField] float fleeRadius = 3.5f;
        [SerializeField] float walkSpeed = 0.35f;
        [SerializeField] float stepLength = 0.065f;
        [SerializeField] float activeRadius = 45f;   // дальше от камеры — замирают

        enum State { Idle, Walk, Peck, Fly }

        sealed class Bird
        {
            public Transform T;
            public AnimalParts P;
            public State S;
            public float Timer, Step, Yaw, LookYaw, LookTarget, Peck, FlyT, FlyDur, Flap;
            public Vector3 Target, From;
            public bool Soar;                 // улетает насовсем (кат-сцены): FlyT — секунды от взлёта, <0 — ещё ждёт
            public Vector3 Vel;
            public float Climb, Pitch;
        }

        /// <summary>Птица взлетела (true) или села: где. Слушает озвучка.</summary>
        public static event System.Action<Vector3, bool> Flapped;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)] static void Forget() => Flapped = null;

        readonly List<Bird> _birds = new();
        Transform _player;
        System.Random _rng;
        float _groundY;

        public int Count => _birds.Count;
        public int Flying { get { int n = 0; foreach (var b in _birds) if (b.S == State.Fly) n++; return n; } }

        void Awake()
        {
            var p = transform.position;
            _groundY = p.y;
            _rng = new System.Random(Mathf.RoundToInt(Mathf.Abs(p.x * 131f + p.z * 17f)) + 7);
            foreach (Transform c in transform)
            {
                var b = new Bird
                {
                    T = c, P = new AnimalParts(c), Yaw = c.eulerAngles.y,
                    S = State.Idle, Timer = R(0.2f, 2f), Step = R(0f, 2f),
                };
                _birds.Add(b);
            }
        }

        float R(float a, float b) => a + (float)_rng.NextDouble() * (b - a);

        void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f) return;
            if (_player == null) { var go = GameObject.FindWithTag("Player"); if (go != null) _player = go.transform; }
            // далеко от игрока (или от камеры, если игрока нет) — не считаем
            var eye = EyeOverride != null ? EyeOverride : _player != null ? _player : (Camera.main != null ? Camera.main.transform : null);
            if (eye != null && (eye.position - transform.position).sqrMagnitude > activeRadius * activeRadius) return;
            foreach (var b in _birds) Tick(b, dt);
        }

        void Tick(Bird b, float dt)
        {
            var pos = b.T.position;
            // --- испуг: игрок рядом — взлетаем прочь от него
            if (b.S != State.Fly && _player != null && EyeOverride == null)
            {
                var away = pos - _player.position; away.y = 0f;
                if (away.sqrMagnitude < fleeRadius * fleeRadius) StartFlight(b, away, _player.position);
            }

            b.Timer -= dt;
            float headShift = 0f, pecking = 0f, legL = 0f, legR = 0f, wing = 0f;
            switch (b.S)
            {
                case State.Idle:
                    if (_rng.NextDouble() < dt * 1.5) b.LookTarget = R(-50f, 50f);   // резкие повороты головы
                    if (b.Timer <= 0f) NextAction(b);
                    break;
                case State.Peck:
                    b.Peck += dt * 3.2f;                                              // ~3 клевка в секунду
                    pecking = Mathf.Pow(Mathf.Max(0f, Mathf.Sin(b.Peck * Mathf.PI * 2f)), 0.6f);
                    if (b.Timer <= 0f) { b.Peck = 0f; NextAction(b); }
                    break;
                case State.Walk:
                {
                    var to = b.Target - pos; to.y = 0f;
                    float d = to.magnitude;
                    if (d < 0.05f || b.Timer <= 0f) { NextAction(b); break; }
                    float want = Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg;
                    b.Yaw = Mathf.MoveTowardsAngle(b.Yaw, want, 260f * dt);
                    float turn = Mathf.Abs(Mathf.DeltaAngle(b.Yaw, want));
                    float step = walkSpeed * dt * Mathf.Clamp01(1.2f - turn / 90f);
                    b.T.position = pos + Quaternion.Euler(0, b.Yaw, 0) * Vector3.forward * Mathf.Min(step, d);
                    b.Step += step / stepLength;
                    // кивок: 70% шага голова неподвижна в мире (тело уезжает вперёд), 30% — рывок вперёд
                    float s = b.Step - Mathf.Floor(b.Step);
                    const float A = 0.022f;
                    headShift = s < 0.7f ? Mathf.Lerp(A, -A, s / 0.7f) : Mathf.Lerp(-A, A, Mathf.SmoothStep(0f, 1f, (s - 0.7f) / 0.3f));
                    float ph = b.Step * Mathf.PI;                                     // два кивка — полный цикл лап
                    legL = Mathf.Sin(ph) * 28f; legR = -legL;
                    b.LookTarget = 0f;
                    break;
                }
                case State.Fly when b.Soar:
                {
                    // взлёт без посадки: горизонталь разгоняется до Vel (1 − e^(−kt)), вертикаль — подскок на hop и ровный набор
                    // высоты; нос вверх по вектору скорости; взмахи реже испуганных (6.5 → 4.5 Гц), чтобы читались на 30 к/с
                    b.FlyT += dt;
                    b.Yaw = Mathf.MoveTowardsAngle(b.Yaw, Mathf.Atan2(b.Vel.x, b.Vel.z) * Mathf.Rad2Deg, 540f * dt);
                    b.LookTarget = 0f;
                    float t = b.FlyT;
                    if (t < 0f) { pecking = -0.3f; wing = 14f; break; }                // присел, голова вверх, крылья чуть разведены
                    const float kH = 1.7f, kV = 3.5f, hop = 0.75f;
                    float eH = Mathf.Exp(-kH * t), eV = Mathf.Exp(-kV * t);
                    var p = b.From + b.Vel * (t - (1f - eH) / kH);
                    p.y = b.From.y + hop * (1f - eV) + b.Climb * t;
                    b.T.position = p;
                    float vh = b.Vel.magnitude * (1f - eH), vv = hop * kV * eV + b.Climb;
                    b.Pitch = Mathf.Clamp(Mathf.Atan2(vv, Mathf.Max(0.05f, vh)) * Mathf.Rad2Deg, 0f, 55f);
                    float u = Mathf.Clamp01(t / 1.6f);
                    b.Flap += dt * Mathf.Lerp(6.5f, 4.5f, u);
                    wing = 18f + Mathf.Sin(b.Flap * Mathf.PI * 2f) * Mathf.Lerp(80f, 58f, u);
                    legL = legR = -55f * Mathf.Clamp01(t * 5f);
                    break;
                }
                case State.Fly:
                {
                    b.FlyT += dt / b.FlyDur;
                    float u = Mathf.Clamp01(b.FlyT);
                    var p = Vector3.Lerp(b.From, b.Target, Mathf.SmoothStep(0f, 1f, u));
                    p.y = _groundY + Mathf.Sin(u * Mathf.PI) * Mathf.Min(1.8f, b.FlyDur * 0.9f);
                    b.T.position = p;
                    b.Flap += dt * 9f;
                    // хлопанье: на взлёте и посадке — широко, в полёте — короче
                    float amp = Mathf.Lerp(75f, 45f, Mathf.Sin(u * Mathf.PI));
                    wing = 20f + Mathf.Sin(b.Flap * Mathf.PI * 2f) * amp;
                    legL = legR = -55f * Mathf.Sin(Mathf.Clamp01(u * 1.2f) * Mathf.PI);   // лапки поджаты
                    if (u >= 1f) { Flapped?.Invoke(b.T.position, false); b.S = State.Idle; b.Timer = R(0.6f, 1.5f); var g = b.T.position; g.y = _groundY; b.T.position = g; }
                    break;
                }
            }
            bool soaring = b.S == State.Fly && b.Soar;
            b.T.rotation = Quaternion.Euler(soaring ? -b.Pitch : 0f, b.Yaw, 0f);
            b.LookYaw = Mathf.MoveTowards(b.LookYaw, b.LookTarget, 400f * dt);            // голубь вертит головой рывками
            b.P.Shift("head", headShift);
            b.P.Rotate("head", pecking * 55f + (b.S == State.Fly ? -10f : 0f) + (soaring ? b.Pitch * 0.7f : 0f), b.LookYaw);
            b.P.Rotate("leg_L", legL, 0f);
            b.P.Rotate("leg_R", legR, 0f);
            b.P.Rotate("wing_L", 0f, 0f, -wing);
            b.P.Rotate("wing_R", 0f, 0f, wing);
        }

        void NextAction(Bird b)
        {
            double r = _rng.NextDouble();
            var home = transform.position;
            var off = b.T.position - home; off.y = 0f;
            if (off.magnitude > wanderRadius || r < 0.45)
            {
                // к случайной точке; если отбился от стаи — обратно к ней
                var c = off.magnitude > wanderRadius ? home : b.T.position;
                float a = R(0f, Mathf.PI * 2f), rad = R(0.3f, 1.2f);
                b.Target = c + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * rad;
                var fromHome = b.Target - home; fromHome.y = 0f;
                if (fromHome.magnitude > wanderRadius) b.Target = home + fromHome.normalized * wanderRadius * 0.8f;
                b.S = State.Walk; b.Timer = 6f;
            }
            else if (r < 0.8) { b.S = State.Peck; b.Timer = R(0.6f, 1.8f); }
            else { b.S = State.Idle; b.Timer = R(0.8f, 2.5f); }
        }

        /// <summary>Кат-сцены: «глаз» вместо игрока (стайка живёт рядом с камерой, игрок её не пугает).</summary>
        [System.NonSerialized] public Transform EyeOverride;

        /// <summary>Спугнуть всю стайку из точки <paramref name="threat"/> (кат-сцены трейлера): взлетают все разом, вразнобой.</summary>
        public void Scare(Vector3 threat)
        {
            foreach (var bird in _birds)
                if (bird.S != State.Fly)
                {
                    var away = bird.T.position - threat; away.y = 0f;
                    StartFlight(bird, away, threat);
                    bird.FlyDur *= 1.6f;
                    bird.FlyT = -R(0f, 0.25f) / bird.FlyDur;   // взлёт вразнобой
                }
        }

        /// <summary>
        /// Кат-сцены трейлера: вся стайка взлетает и уходит по направлению <paramref name="dir"/> (±<paramref name="spread"/>°)
        /// с набором высоты, не садясь. Каждый голубь сначала разворачивается и приседает — взлёт вразнобой за <paramref name="stagger"/> с.
        /// </summary>
        public void Soar(Vector3 dir, float speed = 2.6f, float climb = 1.2f, float spread = 18f, float stagger = 0.35f)
        {
            dir.y = 0f;
            dir = dir.sqrMagnitude > 1e-4f ? dir.normalized : Vector3.forward;
            foreach (var b in _birds)
            {
                var d = Quaternion.Euler(0f, R(-spread, spread), 0f) * dir;
                b.S = State.Fly; b.Soar = true;
                b.From = b.T.position;
                b.Vel = d * speed * R(0.85f, 1.15f);
                b.Climb = climb * R(0.8f, 1.25f);
                b.FlyT = -R(0.05f, stagger);
                b.Flap = R(0f, 1f);
                b.Pitch = 0f;
                Flapped?.Invoke(b.From, true);
            }
        }

        /// <summary>Положения птиц (звук крыльев/воркования в трейлере).</summary>
        public Vector3 Center
        {
            get
            {
                if (_birds.Count == 0) return transform.position;
                var c = Vector3.zero;
                foreach (var b in _birds) c += b.T.position;
                return c / _birds.Count;
            }
        }

        void StartFlight(Bird b, Vector3 away, Vector3 threat)
        {
            var dir = away.sqrMagnitude > 1e-4f ? away.normalized : Vector3.forward;
            dir = Quaternion.Euler(0f, R(-35f, 35f), 0f) * dir;
            b.From = b.T.position;
            // садимся за пределами зоны испуга, считая от игрока (иначе тут же взлетим снова)
            threat.y = _groundY;
            b.Target = threat + dir * (fleeRadius + R(1.2f, 3f));
            b.Yaw = Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg;
            b.FlyDur = Mathf.Max(0.8f, (b.Target - b.From).magnitude / 3.2f);
            b.FlyT = 0f; b.Flap = R(0f, 1f);
            b.S = State.Fly;
            Flapped?.Invoke(b.From, true);
        }
    }
}
