using UnityEngine;

namespace Posht.Audio
{
    /// <summary>
    /// Отзвук помещения: восемь линий задержки, перемешанных отражением Хаусхолдера, с рассеиванием на входе и лёгким дрожанием длины (без металлического звона).
    /// Чистый C#, работает в звуковом потоке: память выделяется один раз. Размер линий постоянный, меняются время затухания, глухота и громкость — плавно.
    /// </summary>
    sealed class Fdn
    {
        static readonly float[] Base = { 2473, 2909, 3307, 3719, 4327, 4877, 5557, 6271 };                    // при 48 кГц и размере 1: 51–131 мс — путь звука через зал
        static readonly int[] ApL = { 142, 107, 379, 277 }, ApR = { 151, 113, 367, 293 };

        /// <summary>Чего хотим: секунды затухания, срез верхов в хвосте (Гц), громкость отзвука. Пишет игра, читает звуковой поток.</summary>
        public volatile float Rt = 1f, Dark = 4000f, Level;

        readonly int _rate, _size, _mask;
        readonly float[] _buf, _lp = new float[8], _lo = new float[8], _g = new float[8], _y = new float[8];
        readonly int[] _len = new int[8], _apLen = new int[8], _apAt = new int[8];
        readonly float[] _ap;
        int _w; float _rt = -1f, _level, _norm, _phase;

        public Fdn(int rate, float size)
        {
            _rate = rate; float k = size * rate / 48000f;
            int need = Mathf.CeilToInt(Base[7] * k) + 64; _size = Mathf.NextPowerOfTwo(need); _mask = _size - 1; _buf = new float[_size * 8];
            for (int i = 0; i < 8; i++) _len[i] = Mathf.Max(40, Mathf.RoundToInt(Base[i] * k));
            float a = Mathf.Max(0.35f, size) * rate / 48000f; int at = 0;
            for (int i = 0; i < 8; i++) { _apLen[i] = Mathf.Max(8, Mathf.RoundToInt((i < 4 ? ApL[i] : ApR[i - 4]) * a)); _apAt[i] = at; at += 1024; }
            _ap = new float[at];
        }

        /// <summary>Прибавляет отзвук входа (левый и правый посыл) к стереосигналу out (L, R вперемешку).</summary>
        public unsafe void Process(float* inL, float* inR, float* o, int n)
        {
            float rt = Mathf.Clamp(Rt, 0.05f, 12f); if (_rt < 0f) _rt = rt; _rt += (rt - _rt) * 0.06f;
            float mean = 0f; for (int k = 0; k < 8; k++) { _g[k] = Mathf.Pow(10f, -3f * _len[k] / (_rate * _rt)); mean += _g[k]; }
            mean *= 0.125f; _norm = Mathf.Sqrt(Mathf.Max(0.02f, 1f - mean * mean));                            // долгий хвост не должен быть громче короткого: громкость задаёт Level
            float damp = 1f - Mathf.Exp(-6.2832f * Mathf.Clamp(Dark, 300f, _rate * 0.42f) / _rate), low = 1f - Mathf.Exp(-6.2832f * 110f / _rate);
            float level = _level, step = (Level - _level) / n; _level = Level;
            _phase += n / (float)_rate; if (_phase > 1000f) _phase -= 1000f;
            float m0 = 9f + 8f * Mathf.Sin(6.2832f * 0.31f * _phase), m1 = 9f + 8f * Mathf.Sin(6.2832f * 0.44f * _phase + 1f), m2 = 9f + 8f * Mathf.Sin(6.2832f * 0.57f * _phase + 2f), m3 = 9f + 8f * Mathf.Sin(6.2832f * 0.70f * _phase + 3f);
            float* mod = stackalloc float[4]; mod[0] = m0; mod[1] = m1; mod[2] = m2; mod[3] = m3;
            fixed (float* buf = _buf, lp = _lp, lo = _lo, g = _g, y = _y, ap = _ap) fixed (int* len = _len, al = _apLen, aa = _apAt)
            {
                int w = _w;
                for (int i = 0; i < n; i++)
                {
                    float a = inL[i] * _norm + 1e-18f, b = inR[i] * _norm - 1e-18f;
                    for (int k = 0; k < 4; k++)
                    {
                        float* p = ap + aa[k] + w % al[k]; float d = *p, v = a - 0.62f * d; *p = v; a = d + 0.62f * v;
                        p = ap + aa[k + 4] + w % al[k + 4]; d = *p; v = b - 0.62f * d; *p = v; b = d + 0.62f * v;
                    }
                    float sum = 0f;
                    for (int k = 0; k < 8; k++)
                    {
                        float* line = buf + k * _size; float r;
                        if (k < 4) { float at = mod[k]; int q = (int)at; float f = at - q; int c = w - len[k] + q; r = line[c & _mask] * (1f - f) + line[(c + 1) & _mask] * f; }
                        else r = line[(w - len[k]) & _mask];
                        lp[k] += (r - lp[k]) * damp; float d = lp[k] * g[k]; lo[k] += (d - lo[k]) * low; y[k] = d - lo[k] * 0.35f; sum += y[k];
                    }
                    sum *= 0.25f;
                    for (int k = 0; k < 8; k++) buf[k * _size + (w & _mask)] = y[k] - sum + ((k & 1) == 0 ? a : b);
                    level += step;
                    o[i * 2] += (y[0] - y[2] + y[4] - y[6]) * 0.5f * level; o[i * 2 + 1] += (y[1] - y[3] + y[5] - y[7]) * 0.5f * level;
                    w++;
                }
                _w = w & 0x3fffffff;
            }
        }
    }
}
