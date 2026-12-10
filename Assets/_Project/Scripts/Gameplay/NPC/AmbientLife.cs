using UnityEngine;

namespace Posht.Gameplay.NPC
{
    /// <summary>
    /// Корень «жизни» вне толпы (сценки торга, грузчики, продавцы кафе и навесов): дальше radius от камеры
    /// люди выключаются целиком (рендер + аниматор + скрипты), ближе — включаются. Проверка 2 раза в секунду.
    /// Каждый прямой потомок — отдельная группа (сценка/грузчик/продавец).
    /// </summary>
    public sealed class AmbientLife : MonoBehaviour
    {
        public float radius = 60f;
        public float checkInterval = 0.5f;

        Transform[] _groups;
        float _next;
        Camera _cam;

        public int ActiveGroups { get; private set; }
        public int TotalGroups => _groups?.Length ?? 0;

        void Awake()
        {
            _groups = new Transform[transform.childCount];
            for (int i = 0; i < _groups.Length; i++) _groups[i] = transform.GetChild(i);
        }

        void Update()
        {
            if (Time.unscaledTime < _next) return;
            _next = Time.unscaledTime + checkInterval;
            if (!_cam) _cam = Camera.main;
            if (!_cam) return;
            var c = _cam.transform.position;
            float r2 = radius * radius;
            int active = 0;
            foreach (var g in _groups)
            {
                if (!g) continue;
                var d = g.position - c; d.y = 0;
                bool on = d.sqrMagnitude < r2;
                if (g.gameObject.activeSelf != on) g.gameObject.SetActive(on);
                if (on) active++;
            }
            ActiveGroups = active;
        }
    }
}
