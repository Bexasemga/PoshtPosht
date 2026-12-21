using System.Collections.Generic;
using UnityEngine;

namespace Posht.Graphics
{
    /// <summary>
    /// Вечернее закрытие рядов (2026-12-22): на каждый прилавок и стол зала накидывается брезент (объекты ставит
    /// <c>ChorsuStallCovers</c>). Включает <c>BazaarLife</c> вместе с уходом продавцов. Брезент появляется «волной» —
    /// у каждого своя задержка, ложится за полсекунды; утром так же снимается.
    /// </summary>
    public sealed class StallCovers : MonoBehaviour
    {
        [Tooltip("Брезенты (ставит генератор)")]
        public Transform[] covers;
        [Tooltip("Разброс задержек волны, с")]
        public float spread = 6f;

        struct St { public Transform t; public Vector3 full; public float delay; public float k; public bool target; }
        St[] _st;
        bool _closed;
        bool _init;

        public bool Closed => _closed;

        void Init()
        {
            _init = true;
            _st = new St[covers != null ? covers.Length : 0];
            for (int i = 0; i < _st.Length; i++)
            {
                var t = covers[i];
                if (!t) continue;
                _st[i] = new St { t = t, full = t.localScale, delay = Random.value * spread, k = t.gameObject.activeSelf ? 1f : 0f, target = false };
            }
        }

        /// <summary>Закрыть/открыть ряды. instant — без волны (загрузка сцены в нужное время суток).</summary>
        public void SetClosed(bool closed, bool instant = false)
        {
            if (!_init) Init();
            _closed = closed;
            for (int i = 0; i < _st.Length; i++)
            {
                var s = _st[i];
                if (!s.t) continue;
                s.target = closed;
                if (instant) { s.k = closed ? 1f : 0f; Apply(ref s); }
                else s.delay = Random.value * spread;
                _st[i] = s;
            }
            enabled = true;
        }

        float _t0;
        void OnEnable() { _t0 = Time.time; }

        void Update()
        {
            if (!_init) { Init(); }
            bool busy = false;
            float dt = Time.deltaTime;
            for (int i = 0; i < _st.Length; i++)
            {
                var s = _st[i];
                if (!s.t) continue;
                float goal = s.target ? 1f : 0f;
                if (Mathf.Approximately(s.k, goal)) continue;
                busy = true;
                s.delay -= dt;
                if (s.delay <= 0f) { s.k = Mathf.MoveTowards(s.k, goal, dt * 2f); Apply(ref s); }
                _st[i] = s;
            }
            if (!busy) enabled = false;
        }

        static void Apply(ref St s)
        {
            bool on = s.k > 0.001f;
            if (s.t.gameObject.activeSelf != on) s.t.gameObject.SetActive(on);
            // брезент «ложится»: сверху вниз, с лёгким перелётом
            float e = Mathf.SmoothStep(0f, 1f, s.k);
            float over = 1f + 0.06f * Mathf.Sin(e * Mathf.PI);
            s.t.localScale = new Vector3(s.full.x, s.full.y * Mathf.Lerp(0.3f, 1f, e) * over, s.full.z);
        }
    }
}
