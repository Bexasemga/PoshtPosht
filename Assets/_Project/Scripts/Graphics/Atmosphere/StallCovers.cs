using System;
using System.Collections.Generic;
using UnityEngine;

namespace Posht.Graphics
{
    /// <summary>
    /// Брезент на прилавках (ставит генератор <c>ChorsuStallCovers</c>). У каждого прилавка своя очередь (<see cref="Rank"/>): утром ряды раскрываются
    /// один за другим, вечером так же накрываются — доля закрытых приходит из <c>BazaarClock.Covered</c>. Полотно раскатывается рулоном (шейдер Posht/Tarp).
    /// </summary>
    public sealed class StallCovers : MonoBehaviour
    {
        [Tooltip("Брезенты (ставит генератор)")]
        public Transform[] covers;
        [Tooltip("Разброс начала, когда закрывают все сразу (съёмка), с")]
        public float spread = 6f;

        const float Seconds = 2.6f;
        static readonly int RollId = Shader.PropertyToID("_Roll");

        struct St { public Transform t; public MeshRenderer r; public float rank, k, delay; public bool on; }
        St[] _st;
        float _share;
        MaterialPropertyBlock _mpb;

        /// <summary>Прилавок начали накрывать (true) или раскрывать — для звука.</summary>
        public event Action<Vector3, bool> Moved;
        /// <summary>Закрыто почти всё.</summary>
        public bool Closed => _share > 0.7f;
        public float Share => _share;

        void Init()
        {
            if (_st != null) return;
            _mpb = new MaterialPropertyBlock();
            _st = new St[covers != null ? covers.Length : 0];
            for (int i = 0; i < _st.Length; i++)
            {
                var t = covers[i]; if (!t) continue;
                bool on = t.gameObject.activeSelf;
                _st[i] = new St { t = t, r = t.GetComponent<MeshRenderer>(), rank = Rank(t.position), k = on ? 1f : 0f, on = on };
            }
        }

        /// <summary>Очередь прилавка 0…1: соседи закрываются вразнобой, но ряд в целом — примерно вместе.</summary>
        static float Rank(Vector3 p)
        {
            float h = Mathf.Repeat(Mathf.Sin(p.x * 12.9898f + p.z * 78.233f) * 43758.5453f, 1f);
            float row = Mathf.PerlinNoise(p.x * 0.045f + 31f, p.z * 0.045f + 7f);
            return Mathf.Clamp(h * 0.7f + row * 0.3f, 0.01f, 0.99f);
        }

        /// <summary>Эти прилавки закрываются последними и открываются первыми: у них берут поручения.</summary>
        public void KeepOpen(IEnumerable<Vector3> at, float radius = 2.4f)
        {
            Init();
            foreach (var p in at)
                for (int i = 0; i < _st.Length; i++)
                    if (_st[i].t && (_st[i].t.position - p).sqrMagnitude < radius * radius) _st[i].rank = Mathf.Lerp(0.74f, 0.99f, _st[i].rank);
        }

        /// <summary>Доля закрытых прилавков 0…1. instant — без движения (загрузка, съёмка).</summary>
        public void SetShare(float share, bool instant = false) => Set(share, instant, 0f);

        void Set(float share, bool instant, float wave)
        {
            Init();
            if (Mathf.Approximately(share, _share) && !instant) return;
            _share = share;
            for (int i = 0; i < _st.Length; i++)
            {
                ref var s = ref _st[i]; if (!s.t) continue;
                bool on = s.rank < share || share >= 1f;
                if (instant) { s.on = on; s.k = on ? 1f : 0f; Apply(ref s); }
                else if (on != s.on) { s.on = on; s.delay = s.rank * wave; Moved?.Invoke(s.t.position, on); }
            }
            enabled = true;
        }

        public void SetClosed(bool closed, bool instant = false) => Set(closed ? 1f : 0f, instant, spread);

        /// <summary>Номер брезента у точки (−1 — нет).</summary>
        public int Find(Vector3 at, float radius)
        {
            Init();
            int best = -1; float d = radius * radius;
            for (int i = 0; i < _st.Length; i++)
            {
                if (!_st[i].t) continue;
                var to = _st[i].t.position - at; to.y = 0f;
                if (to.sqrMagnitude < d && Mathf.Abs(_st[i].t.position.y - at.y) < 2f) { d = to.sqrMagnitude; best = i; }
            }
            return best;
        }

        public bool IsOn(int i) { Init(); return i >= 0 && i < _st.Length && _st[i].on; }

        void Update()
        {
            Init();
            bool busy = false;
            for (int i = 0; i < _st.Length; i++)
            {
                ref var s = ref _st[i];
                float goal = s.on ? 1f : 0f;
                if (!s.t || s.k == goal) continue;
                busy = true;
                if (s.delay > 0f) { s.delay -= Time.deltaTime; continue; }
                s.k = Mathf.MoveTowards(s.k, goal, Time.deltaTime / Seconds);
                Apply(ref s);
            }
            if (!busy) enabled = false;
        }

        void Apply(ref St s)
        {
            bool vis = s.k > 0.001f;
            if (s.t.gameObject.activeSelf != vis) s.t.gameObject.SetActive(vis);
            if (!vis || !s.r) return;
            if (s.k >= 1f) { s.r.SetPropertyBlock(null); return; }                 // готовое полотно — снова в общей пачке
            _mpb.SetFloat(RollId, Mathf.Lerp(0.24f, 0.995f, Mathf.SmoothStep(0f, 1f, s.k)));
            s.r.SetPropertyBlock(_mpb);
        }
    }
}
