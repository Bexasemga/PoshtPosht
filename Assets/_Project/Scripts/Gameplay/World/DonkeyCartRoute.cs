using Posht.Core;
using UnityEngine;

namespace Posht.Gameplay.World
{
    /// <summary>
    /// Ишак с повозкой ходит по замкнутому маршруту (точки в мировых координатах, по кругу), шагом.
    /// На отмеченных точках стоит (разгрузка), затем идёт дальше. Поворачивает плавно — как упряжка, а не на месте.
    /// Физика: кинематическое тело + BoxCollider по габаритам (добавляются в рантайме, чтобы повозка
    /// не попала в запекание NavMesh как стена); NavMeshObstacle без вырезания — прохожие обходят её.
    /// Игроку, его тачке, ишаку и микровэну уступает: встаёт, не доезжая, и ждёт, пока путь не освободится (<see cref="FreeAhead"/>).
    /// Шаги, уши и колёса — DonkeyAnimator (скорость он считает сам по смещению).
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(DonkeyAnimator))]
    public sealed class DonkeyCartRoute : MonoBehaviour
    {
        [SerializeField] Vector3[] points = System.Array.Empty<Vector3>();
        [Tooltip("Индексы точек, где упряжка стоит.")]
        [SerializeField] int[] stopAt = System.Array.Empty<int>();
        [SerializeField] float stopSeconds = 7f;
        [SerializeField] float speed = 1.1f;
        [SerializeField] float turnRate = 38f;
        [SerializeField] float arriveRadius = 1.6f;
        [SerializeField] Vector3 colliderCenter = new(0f, 0.8f, -0.4f);
        [SerializeField] Vector3 colliderSize = new(1.6f, 1.6f, 3.6f);

        const float Accel = 0.8f;                   // разгон и обычное торможение, м/с²

        /// <summary>Где упряжка и чем занята. Настоящий ход и ход, проигранный вперёд, считает один и тот же <see cref="Step"/>.</summary>
        struct Ride
        {
            public Vector3 Pos;
            public Quaternion Rot;
            public float V, Wait;
            public int Target;
        }

        Ride _ride;
        Rigidbody _rb;

        public int Target => _ride.Target;

        public void Configure(Vector3[] route, int[] stops, Vector3 boxCenter, Vector3 boxSize)
        {
            points = route;
            stopAt = stops;
            colliderCenter = boxCenter;
            colliderSize = boxSize;
        }

        void Awake()
        {
            if (!TryGetComponent<BoxCollider>(out var box)) box = gameObject.AddComponent<BoxCollider>();
            box.center = colliderCenter;
            box.size = colliderSize;
            _rb = gameObject.AddComponent<Rigidbody>();
            _rb.isKinematic = true;
            _rb.interpolation = RigidbodyInterpolation.Interpolate;
            var obstacle = gameObject.AddComponent<UnityEngine.AI.NavMeshObstacle>();
            obstacle.shape = UnityEngine.AI.NavMeshObstacleShape.Box;
            obstacle.center = colliderCenter;
            obstacle.size = colliderSize;
            obstacle.carving = false;
            _half = colliderSize * 0.5f - Vector3.one * Skin;
            _reach = new Vector2(Mathf.Abs(colliderCenter.x) + colliderSize.x * 0.5f, Mathf.Abs(colliderCenter.z) + colliderSize.z * 0.5f).magnitude;
            // ближайшая точка маршрута впереди — цель
            float best = float.MaxValue;
            for (int i = 0; i < points.Length; i++)
            {
                var d = points[i] - transform.position;
                if (Vector3.Dot(d, transform.forward) < 0f) continue;
                if (d.sqrMagnitude < best) { best = d.sqrMagnitude; _ride.Target = i; }
            }
        }

        void FixedUpdate()
        {
            if (points.Length < 2) return;
            float dt = Time.fixedDeltaTime;
            _ride.Pos = _rb.position;
            _ride.Rot = _rb.rotation;

            float free = FreeAhead(_ride);
            if (free <= Gap) _hold = Patience;
            else if (_hold > 0f && free > Gap + Restart) _hold -= dt;
            // ход, который обычным торможением гасится как раз к Gap; вышли под самую морду — тормозит настолько резко, насколько нужно
            float cap = _hold > 0f ? 0f : Mathf.Min(speed, Mathf.Sqrt(2f * Accel * (free - Gap)));
            float brake = Mathf.Clamp(_ride.V * _ride.V / (2f * Mathf.Max(free - 0.15f, 0.01f)), Accel * 1.5f, HardBrake);
            Step(ref _ride, dt, cap, brake);

            _rb.MoveRotation(_ride.Rot);
            _rb.MovePosition(_ride.Pos);
        }

        /// <summary>Один шаг по маршруту. cap — быстрее нельзя: у неуступающей это её обычный ход, 0 — стой.</summary>
        void Step(ref Ride r, float dt, float cap, float brake)
        {
            var to = points[r.Target] - r.Pos;
            to.y = 0f;

            if (to.magnitude < arriveRadius)
            {
                if (r.Wait <= 0f && System.Array.IndexOf(stopAt, r.Target) >= 0) r.Wait = stopSeconds;
                r.Target = (r.Target + 1) % points.Length;
                to = points[r.Target] - r.Pos;
                to.y = 0f;
            }

            float want = 0f;
            if (r.Wait > 0f) r.Wait -= dt;
            else want = speed;

            // плавный поворот к цели; на крутом угле упряжка замедляется. На остановке она доворачивает на месте (0.2),
            // а уступая — нет: колёса стоят, но нос и хвост сметали бы стоящего рядом
            var fwd = r.Rot * Vector3.forward;
            float angle = Vector3.SignedAngle(new Vector3(fwd.x, 0, fwd.z), to, Vector3.up);
            float top = Mathf.Max(0.01f, speed);
            float step = Mathf.Clamp(angle, -turnRate * dt, turnRate * dt) * Mathf.Clamp01(r.V / top + 0.2f * (cap / top));
            want *= Mathf.Lerp(1f, 0.55f, Mathf.Clamp01(Mathf.Abs(angle) / 90f));
            r.V = Mathf.MoveTowards(r.V, Mathf.Min(want, cap), (r.V > cap ? brake : Accel) * dt);

            r.Rot = Quaternion.Euler(0f, step, 0f) * r.Rot;
            r.Pos += r.Rot * Vector3.forward * (r.V * dt);
        }

        // ---- уступить дорогу: кинематическое тело для игрока — движущаяся стена, 29.12.2026 арава протащила его через ряды на 12 м
        /// <summary>Кого ждём: игрок и слой транспорта — тачка, ишак, микровэн. Груза тут нет нарочно: оброненная дыня держала бы упряжку вечно.</summary>
        const int YieldMask = (1 << ProjectLayers.Player) | (1 << ProjectLayers.Cart);
        const float Gap = 0.8f;                     // столько не доезжаем, м
        const float Restart = 0.4f;                 // трогаемся, когда стало свободнее ещё на столько…
        const float Patience = 0.5f;                // …и уже столько секунд: иначе ползла бы за человеком по сантиметру
        const float HardBrake = 4f;                 // выскочили под морду: полный ход гаснет за 15 см
        const float Skin = 0.05f;                   // корпус для проверки чуть уже: прислонившийся к борту — не помеха
        const float Tick = 0.1f;                    // шаг проигрыша, с
        Vector3 _half;
        float _reach, _hold;

        /// <summary>
        /// Сколько корпус ещё пройдёт до касания с тем, кого ждём, м (дальше тормозного пути не заглядывает).
        /// Ход проигрывается вперёд тем же законом, и в каждой позе проверяется весь корпус. Луч вперёд на углах врёт в обе стороны:
        /// не видит стоящего у борта, которого сметут нос или хвост, и ждёт того, кто стоит за поворотом.
        /// Путь — по самой быстрой точке корпуса: доворот на месте тоже путь.
        /// </summary>
        float FreeAhead(Ride r)
        {
            float look = Gap + Restart + speed * speed / (2f * Accel);
            if (!Physics.CheckSphere(r.Pos + Vector3.up * colliderCenter.y, _reach + look, YieldMask, QueryTriggerInteraction.Ignore)) return look;
            if (Busy(r.Pos, r.Rot)) return 0f;
            bool onTheWay = r.V > 0f || r.Wait <= 0f;
            float gone = 0f;
            for (int i = 0; i < 64 && gone < look; i++)
            {
                var a = r;
                Step(ref r, Tick, speed, Accel);
                float part = Vector3.Distance(a.Pos, r.Pos) + Quaternion.Angle(a.Rot, r.Rot) * Mathf.Deg2Rad * _reach;
                if (Busy(r.Pos, r.Rot))
                {
                    // касание между двумя позами: уточняем делением пополам, чтобы ход не дёргался
                    float lo = 0f, hi = 1f;
                    for (int k = 0; k < 5; k++)
                    {
                        float m = (lo + hi) * 0.5f;
                        if (Busy(Vector3.Lerp(a.Pos, r.Pos, m), Quaternion.Slerp(a.Rot, r.Rot, m))) hi = m; else lo = m;
                    }
                    return gone + part * lo;
                }
                gone += part;
                if (onTheWay && r.Wait > 0f && r.V <= 0f) break;    // доехала до своей остановки: дальше не загадываем
            }
            return look;
        }

        bool Busy(Vector3 pos, Quaternion rot) =>
            Physics.CheckBox(pos + rot * colliderCenter, _half, rot, YieldMask, QueryTriggerInteraction.Ignore);

        void OnDrawGizmosSelected()
        {
            Gizmos.color = Color.yellow;
            for (int i = 0; i < points.Length; i++)
                Gizmos.DrawLine(points[i], points[(i + 1) % points.Length]);
        }
    }
}
