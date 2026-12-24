using System;
using UnityEngine;

namespace Posht.Graphics
{
    /// <summary>
    /// Следы на снегу и в листве: карта 48×48 м вокруг камеры, клетка ≈ 5 см. Адресация по кругу (мировая точка всегда попадает в одну клетку),
    /// поэтому карта едет за камерой без сдвига пикселей — чистятся только полосы, которые вошли в неё заново.
    /// Читает её шейдер покрова (_PoshtTracks): снег примят и темнее, листья разметены. Новый снег следы заносит.
    /// </summary>
    public sealed class TrackField : MonoBehaviour
    {
        public const int N = 1024;
        public const float Size = 48f, Cell = Size / N;
        static readonly int TexId = Shader.PropertyToID("_PoshtTracks"), ParamsId = Shader.PropertyToID("_PoshtTrackParams");

        readonly byte[] _d = new byte[N * N];
        Texture2D _tex;
        int _cx, _cz, _row;
        bool _dirty, _placed;
        float _nextUpload, _fill;

        /// <summary>Сколько отпечатков поставлено с запуска (проверка).</summary>
        public int Stamps { get; private set; }

        public static TrackField Create(Transform parent)
        {
            var f = new GameObject("TrackField").AddComponent<TrackField>();
            f.transform.SetParent(parent, false);
            f._tex = new Texture2D(N, N, TextureFormat.R8, false, true) { name = "PoshtTracks", wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Bilinear };
            f._tex.SetPixelData(f._d, 0); f._tex.Apply(false, false);
            Shader.SetGlobalTexture(TexId, f._tex);
            return f;
        }

        void OnDestroy() { Shader.SetGlobalVector(ParamsId, Vector4.zero); if (_tex) Destroy(_tex); }

        static int Wrap(int v) => v & (N - 1);
        static int ToCell(float v) => Mathf.FloorToInt(v / Cell);

        public void Clear() { Array.Clear(_d, 0, _d.Length); _dirty = true; }

        /// <summary>Карта следует за точкой; refill — сколько следа (0..1) заносит за секунду.</summary>
        public void Tick(Vector3 eye, float refill, float dt)
        {
            int cx = ToCell(eye.x), cz = ToCell(eye.z);
            if (!_placed || Mathf.Abs(cx - _cx) >= N || Mathf.Abs(cz - _cz) >= N) { if (_placed) Clear(); _placed = true; _cx = cx; _cz = cz; }
            const int H = N / 2;
            for (; _cx < cx; _cx++) Column(_cx + H); for (; _cx > cx; _cx--) Column(_cx - H - 1);
            for (; _cz < cz; _cz++) Row(_cz + H); for (; _cz > cz; _cz--) Row(_cz - H - 1);

            // заносит понемногу: за кадр — 32 строки, вся карта за полсекунды
            _fill += refill * dt * 255f * (N / 32);
            int by = (int)_fill;
            if (by > 0)
            {
                for (int r = 0; r < 32; r++, _row = Wrap(_row + 1))
                    for (int i = _row * N, e = i + N; i < e; i++) if (_d[i] != 0) _d[i] = (byte)Mathf.Max(0, _d[i] - by);
                if (_row == 0) _fill -= by;
                _dirty = true;
            }
            Shader.SetGlobalVector(ParamsId, new Vector4(1f / Size, eye.x, eye.z, 1f));
            if (!_dirty || Time.unscaledTime < _nextUpload) return;
            _nextUpload = Time.unscaledTime + 0.06f; _dirty = false;
            _tex.SetPixelData(_d, 0); _tex.Apply(false, false);
        }

        void Column(int x) { x = Wrap(x); for (int z = 0; z < N; z++) _d[z * N + x] = 0; _dirty = true; }
        void Row(int z) { Array.Clear(_d, Wrap(z) * N, N); _dirty = true; }

        /// <summary>Отпечаток-эллипс: along — вдоль шага, половины размеров в метрах, depth 0..1.</summary>
        public void Stamp(Vector3 at, Vector3 along, float halfLength, float halfWidth, float depth)
        {
            if (!_placed || Mathf.Abs(ToCell(at.x) - _cx) > N / 2 - 12 || Mathf.Abs(ToCell(at.z) - _cz) > N / 2 - 12) return;
            along.y = 0f;
            var f = along.sqrMagnitude < 1e-4f ? Vector3.forward : along.normalized;
            float reach = halfLength + Cell;
            int x0 = ToCell(at.x - reach), x1 = ToCell(at.x + reach), z0 = ToCell(at.z - reach), z1 = ToCell(at.z + reach);
            for (int z = z0; z <= z1; z++)
                for (int x = x0; x <= x1; x++)
                {
                    float dx = (x + 0.5f) * Cell - at.x, dz = (z + 0.5f) * Cell - at.z;
                    float u = (dx * f.x + dz * f.z) / (halfLength + Cell * 0.5f), v = (dx * f.z - dz * f.x) / (halfWidth + Cell * 0.5f);
                    float k = Mathf.Clamp01((1f - u * u - v * v) * 2.2f) * depth;
                    int i = Wrap(z) * N + Wrap(x);
                    byte b = (byte)(k * 255f);
                    if (b > _d[i]) { _d[i] = b; _dirty = true; }
                }
            Stamps++;
        }

        /// <summary>Глубина следа в точке 0..1 (проверка).</summary>
        public float At(Vector3 p) => _d[Wrap(ToCell(p.z)) * N + Wrap(ToCell(p.x))] / 255f;
    }
}
