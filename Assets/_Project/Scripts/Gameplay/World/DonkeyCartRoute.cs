using UnityEngine;

namespace Posht.Gameplay.World
{
    /// <summary>
    /// Ишак с повозкой ходит по замкнутому маршруту (точки в мировых координатах, по кругу), шагом.
    /// На отмеченных точках стоит (разгрузка), затем идёт дальше. Поворачивает плавно — как упряжка, а не на месте.
    /// Физика: кинематическое тело + BoxCollider по габаритам (добавляются в рантайме, чтобы повозка
    /// не попала в запекание NavMesh как стена); NavMeshObstacle без вырезания — прохожие обходят её.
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

        int _target;
        float _wait, _v;
        Rigidbody _rb;

        public int Target => _target;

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
            // ближайшая точка маршрута впереди — цель
            float best = float.MaxValue;
            for (int i = 0; i < points.Length; i++)
            {
                var d = points[i] - transform.position;
                if (Vector3.Dot(d, transform.forward) < 0f) continue;
                if (d.sqrMagnitude < best) { best = d.sqrMagnitude; _target = i; }
            }
        }

        void FixedUpdate()
        {
            if (points.Length < 2) return;
            float dt = Time.fixedDeltaTime;
            var pos = _rb.position;
            var to = points[_target] - pos;
            to.y = 0f;

            if (to.magnitude < arriveRadius)
            {
                if (_wait <= 0f && System.Array.IndexOf(stopAt, _target) >= 0) _wait = stopSeconds;
                _target = (_target + 1) % points.Length;
                to = points[_target] - pos;
                to.y = 0f;
            }

            float want = 0f;
            if (_wait > 0f) _wait -= dt;
            else want = speed;

            // плавный поворот к цели; на крутом угле упряжка замедляется
            var fwd = _rb.rotation * Vector3.forward;
            float angle = Vector3.SignedAngle(new Vector3(fwd.x, 0, fwd.z), to, Vector3.up);
            float step = Mathf.Clamp(angle, -turnRate * dt, turnRate * dt) * Mathf.Clamp01(_v / Mathf.Max(0.01f, speed) + 0.2f);
            want *= Mathf.Lerp(1f, 0.55f, Mathf.Clamp01(Mathf.Abs(angle) / 90f));
            _v = Mathf.MoveTowards(_v, want, 0.8f * dt);

            var rot = Quaternion.Euler(0f, step, 0f) * _rb.rotation;
            _rb.MoveRotation(rot);
            _rb.MovePosition(pos + rot * Vector3.forward * (_v * dt));
        }

        void OnDrawGizmosSelected()
        {
            Gizmos.color = Color.yellow;
            for (int i = 0; i < points.Length; i++)
                Gizmos.DrawLine(points[i], points[(i + 1) % points.Length]);
        }
    }
}
