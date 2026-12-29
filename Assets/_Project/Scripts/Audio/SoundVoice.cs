using UnityEngine;

namespace Posht.Audio
{
    /// <summary>
    /// Один звучащий голос. Источник Unity «плоский» (громкость с учётом расстояния ставит SoundHost), а место в пространстве делает этот фильтр: задержка между ушами
    /// (до 0.65 мс), тень головы на верхах для дальнего уха, глухота расстояния и стен, посыл в эхо. Работает в звуковом потоке, память не выделяет.
    /// </summary>
    [RequireComponent(typeof(AudioSource))]
    sealed class SoundVoice : MonoBehaviour
    {
        public enum Kind { Point, Bed, Dry }

        internal AudioSource Src; internal CueDef Def; internal string Cue; internal Transform Follow; internal bool HadFollow; internal Vector3 At, Now; internal float Trim = 1f, Vol, Pitch, Born, Dist, Level, Fair, Occl, Occlude, Doppler = 1f, Cutoff, Turn, Gate, GateTo, GateSpeed; internal bool Soft; internal int Space, Order; internal bool Busy, Held, Fresh; internal Kind Mode;

        // чего хотим — пишет игра; что есть — ведёт звуковой поток, плавно за один блок
        volatile float _gl, _gr, _dl, _dr, _al, _ar, _cut, _send; volatile bool _reset; volatile int _mode;
        float cgl, cgr, cdl, cdr, cal, car, ccut, csend, lp1, lp2, xl, yl, xr, yr; readonly float[] _ring = new float[128]; int _w; float _w0;

        void Awake() { Src = GetComponent<AudioSource>(); Src.playOnAwake = false; Src.spatialBlend = 0f; Src.dopplerLevel = 0f; Src.reverbZoneMix = 0f; Src.bypassReverbZones = true; }

        /// <summary>Замолчать плавно: дальше голос вернётся в запас сам.</summary>
        internal void Leave(float fade) { GateTo = 0f; GateSpeed = 1f / Mathf.Max(0.01f, fade); Held = false; }

        /// <summary>side — куда смотрит источник: −1 слева, 1 справа; cut — срез верхов, Гц; send — доля в эхо относительно прямого звука.</summary>
        internal void Aim(float side, float cut, float send, int rate, bool snap)
        {
            _w0 = 3920f / rate; float th = Mathf.Acos(Mathf.Clamp(side, -1f, 1f)), tl = Mathf.PI - th, back = 1f / _w0;
            _dr = back * (th < 1.5708f ? 1f - Mathf.Cos(th) : th - 0.5708f); _dl = back * (tl < 1.5708f ? 1f - Mathf.Cos(tl) : tl - 0.5708f);
            _ar = 1.05f + 0.95f * Mathf.Cos(th * 1.2f); _al = 1.05f + 0.95f * Mathf.Cos(tl * 1.2f);
            _gr = Mathf.Sqrt(1f + 0.45f * side); _gl = Mathf.Sqrt(1f - 0.45f * side);
            _cut = cut > 17500f ? 1f : 1f - Mathf.Exp(-6.2832f * cut / rate); _send = send; _mode = (int)Mode; if (snap) _reset = true;
        }

        /// <summary>Общий фон: стереопара стоит в мире и поворачивается вместе с головой.</summary>
        internal void AimBed(float yaw, float cut, float send, int rate, bool snap)
        {
            float c = Mathf.Cos(yaw); _gl = Mathf.Sqrt(0.5f + 0.5f * c); _gr = Mathf.Sqrt(0.5f - 0.5f * c); _cut = cut > 17500f ? 1f : 1f - Mathf.Exp(-6.2832f * cut / rate); _send = send; _mode = (int)Mode; if (snap) _reset = true;
        }

        unsafe void OnAudioFilterRead(float[] data, int channels)
        {
            int mode = _mode; if (channels != 2 || mode == (int)Kind.Dry) return;
            int n = Mathf.Min(data.Length / 2, SendBus.Max); float k = 1f / n;
            if (_reset) { _reset = false; cgl = _gl; cgr = _gr; cdl = _dl; cdr = _dr; cal = _al; car = _ar; ccut = _cut; csend = _send; lp1 = lp2 = xl = yl = xr = yr = 0f; System.Array.Clear(_ring, 0, 128); }
            float sgl = (_gl - cgl) * k, sgr = (_gr - cgr) * k, scut = (_cut - ccut) * k, ssend = (_send - csend) * k; bool send = SendBus.Beat > 0;
            fixed (float* d = data, ring = _ring, sl = SendBus.L, sr = SendBus.R)
            {
                if (mode == (int)Kind.Bed)
                {
                    for (int i = 0; i < n; i++)
                    {
                        cgl += sgl; cgr += sgr; ccut += scut; csend += ssend; float l = d[i * 2], r = d[i * 2 + 1];
                        lp1 += (l - lp1) * ccut + 1e-18f; lp2 += (r - lp2) * ccut + 1e-18f;
                        l = lp1 * cgl + lp2 * cgr; r = lp2 * cgl + lp1 * cgr; d[i * 2] = l; d[i * 2 + 1] = r; if (send) { sl[i] += l * csend; sr[i] += r * csend; }
                    }
                    return;
                }
                float sdl = (_dl - cdl) * k, sdr = (_dr - cdr) * k, sal = (_al - cal) * k, sar = (_ar - car) * k, w0 = _w0, q = 1f / (1f + w0), a1 = (1f - w0) * q; int w = _w;
                for (int i = 0; i < n; i++)
                {
                    cgl += sgl; cgr += sgr; cdl += sdl; cdr += sdr; cal += sal; car += sar; ccut += scut; csend += ssend;
                    float x = (d[i * 2] + d[i * 2 + 1]) * 0.5f; lp1 += (x - lp1) * ccut + 1e-18f; lp2 += (lp1 - lp2) * ccut; ring[w & 127] = lp2;
                    float el = Tap(ring, w, cdl + 2f), er = Tap(ring, w, cdr + 2f);
                    yl = ((cal + w0) * el + (w0 - cal) * xl) * q + a1 * yl; xl = el; yr = ((car + w0) * er + (w0 - car) * xr) * q + a1 * yr; xr = er;   // тень головы: полюс и ноль (Браун и Дуда, 1998)
                    d[i * 2] = yl * cgl; d[i * 2 + 1] = yr * cgr; if (send) { sl[i] += lp2 * csend * cgl; sr[i] += lp2 * csend * cgr; }
                    w++;
                }
                _w = w & 0x3fffffff;
            }
        }

        /// <summary>Отсчёт с дробной задержкой: кубическая кривая через четыре соседа, иначе верх «плавал» бы при повороте головы.</summary>
        static unsafe float Tap(float* ring, int w, float delay)
        {
            int k = (int)delay; float f = delay - k; int i = w - k;
            float a = ring[(i + 1) & 127], b = ring[i & 127], c = ring[(i - 1) & 127], e = ring[(i - 2) & 127];
            float m = (c - a) * 0.5f, s = (e - b) * 0.5f, v = b - c; return ((2f * v + m + s) * f - 3f * v - 2f * m - s) * f * f + m * f + b;
        }
    }
}
