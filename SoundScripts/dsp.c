// Медленные места генератора звуков: всё, где отсчёт зависит от предыдущего (фильтры, моды, связки, эхо, ограничитель).
// Собирает и подключает snd.py: clang -O3 -shared. Все массивы — double, правятся на месте или пишутся в out.
#include <math.h>
#include <stdlib.h>
#include <string.h>
#define PI 3.14159265358979323846
typedef double D;

static unsigned long long rs = 88172645463325252ULL;
void seed(unsigned long long s) { rs = s * 2654435761ULL + 88172645463325252ULL; }
static inline D rnd(void) { rs ^= rs << 13; rs ^= rs >> 7; rs ^= rs << 17; return (D)(rs >> 11) / 9007199254740992.0; }
static inline D gauss(void) { D u = rnd() + 1e-12, v = rnd(); return sqrt(-2 * log(u)) * cos(2 * PI * v); }

void biquad(D *x, int n, const D *c)
{
    D a = 0, b = 0;
    for (int i = 0; i < n; i++) { D v = x[i], y = c[0] * v + a; a = c[1] * v - c[3] * y + b; b = c[2] * v - c[4] * y; x[i] = y; }
}

// Фильтр с плавающей частотой: 0 — низ, 1 — полоса (в пике 1), 2 — верх
void svf(D *x, int n, const D *fc, const D *q, int mode, D sr)
{
    D s1 = 0, s2 = 0;
    for (int i = 0; i < n; i++)
    {
        D f = fc[i] < 10 ? 10 : fc[i] > sr * 0.47 ? sr * 0.47 : fc[i], g = tan(PI * f / sr), k = 1 / q[i];
        D a1 = 1 / (1 + g * (g + k)), v3 = x[i] - s2, v1 = a1 * (s1 + g * v3), v2 = s2 + g * v1;
        s1 = 2 * v1 - s1; s2 = 2 * v2 - s2;
        x[i] = mode == 0 ? v2 : mode == 1 ? k * v1 : x[i] - k * v1 - v2;
    }
}

// Резонатор Клатта: усиление на нуле 1, частота и ширина свои у каждого отсчёта
void reson(D *x, int n, const D *f, const D *bw, D sr)
{
    D y1 = 0, y2 = 0;
    for (int i = 0; i < n; i++)
    {
        D r = exp(-PI * bw[i] / sr), c = -r * r, b = 2 * r * cos(2 * PI * f[i] / sr), a = 1 - b - c, y = a * x[i] + b * y1 + c * y2;
        y2 = y1; y1 = y; x[i] = y;
    }
}

void antires(D *x, int n, const D *f, const D *bw, D sr)
{
    D x1 = 0, x2 = 0;
    for (int i = 0; i < n; i++)
    {
        D r = exp(-PI * bw[i] / sr), c = -r * r, b = 2 * r * cos(2 * PI * f[i] / sr), a = 1 - b - c, v = x[i], y = (v - b * x1 - c * x2) / a;
        x2 = x1; x1 = v; x[i] = y;
    }
}

// Набор мод (дерево, глина, железо), который толкает любая сила: удар, трение, перекат
void modal(const D *force, int n, const D *f, const D *t60, const D *g, int m, D sr, D *out)
{
    for (int k = 0; k < m; k++)
    {
        if (f[k] >= sr * 0.48) continue;
        D w = 2 * PI * f[k] / sr, r = exp(-6.907755 / (t60[k] * sr)), b = 2 * r * cos(w), c = -r * r, s = sin(w) * g[k], y1 = 0, y2 = 0;
        for (int i = 0; i < n; i++) { D y = s * force[i] + b * y1 + c * y2; y2 = y1; y1 = y; out[i] += y; }
    }
}

// Огибающая: быстрый подъём, медленный спад
void follow(const D *x, int n, D up, D down, D sr, D *out)
{
    D a = exp(-1 / (up * sr)), r = exp(-1 / (down * sr)), e = 0;
    for (int i = 0; i < n; i++) { D v = fabs(x[i]); e = v > e ? v + (e - v) * a : v + (e - v) * r; out[i] = e; }
}

// ------------------------------------------------------------------ голосовые связки: модель LF, форма задаётся Rd (0.4 — крик, 1 — речь, 2.5 — шёпот)
typedef struct { D tp, te, ta, eps, alpha, e0, wg; } LF;
static LF lf(D rd)
{
    D ra = (-1 + 4.8 * rd) / 100, rk = (22.4 + 11.8 * rd) / 100, rg = 1 / (4 * ((0.11 * rd / (0.5 + 1.2 * rk)) - ra) / rk);
    LF p; p.tp = 1 / (2 * rg); p.te = p.tp * (1 + rk); p.ta = ra < 0.002 ? 0.002 : ra; if (p.te > 0.92) { D k = 0.92 / p.te; p.te *= k; p.tp *= k; }
    D tb = 1 - p.te; if (p.ta > tb * 0.9) p.ta = tb * 0.9;
    p.eps = 1 / p.ta; for (int i = 0; i < 12; i++) p.eps = (1 - exp(-p.eps * tb)) / p.ta;
    p.wg = PI / p.tp;
    D back = -(1 / (p.eps * p.ta)) * ((1 - exp(-p.eps * tb)) / p.eps - tb * exp(-p.eps * tb));   // площадь хвоста (Ee = 1)
    D lo = -60, hi = 60;
    for (int i = 0; i < 48; i++)
    {
        D a = (lo + hi) / 2, s = sin(p.wg * p.te), e0 = -1 / (exp(a * p.te) * s);
        D open = e0 * (exp(a * p.te) * (a * s - p.wg * cos(p.wg * p.te)) + p.wg) / (a * a + p.wg * p.wg);
        if (open + back > 0) lo = a; else hi = a;                                                          // больше alpha — уже положительный горб
        p.alpha = a; p.e0 = e0;
    }
    return p;
}

// f0, rd, av (голос), ah (дыхание) — на каждый отсчёт. rough: 0 — чистый голос, 1 — хрип. out — производная потока.
void glottis(int n, const D *f0, const D *rd, const D *av, const D *ah, D rough, D sr, D *out)
{
    D t = 0, len = 1, amp = 1, drift = 0; int odd = 0; LF p = lf(1); D prev = 0;
    for (int i = 0; i < n; i++)
    {
        if (i == 0 || t >= len)
        {
            t = i == 0 ? 0 : t - len; odd ^= 1;
            drift += (gauss() * 0.010 - drift * 0.12);
            D sub = rough > 0.35 && odd ? (rough - 0.35) * 0.5 * (0.6 + 0.4 * rnd()) : 0;               // двойной период: хрипотца
            len = (sr / f0[i]) * (1 + drift + gauss() * (0.0035 + 0.016 * rough) + sub * 0.12);
            amp = (1 + gauss() * (0.03 + 0.12 * rough)) * (1 - sub);
            D r = rd[i] * (1 + gauss() * 0.04); p = lf(r < 0.3 ? 0.3 : r > 2.7 ? 2.7 : r);
        }
        D u = t / len, y;
        if (u < p.te) y = p.e0 * exp(p.alpha * u) * sin(p.wg * u);
        else y = -(1 / (p.eps * p.ta)) * (exp(-p.eps * (u - p.te)) - exp(-p.eps * (1 - p.te)));
        D open = u < p.te ? 0.35 + 0.65 * sin(PI * u / p.te) : 0.22;                                      // дыхание слышно, пока щель открыта
        D w = gauss(), hiss = w - prev * 0.6; prev = w;
        out[i] = y * amp * av[i] + hiss * 0.12 * (ah[i] * (0.45 + 0.55 * open) + av[i] * rough * 0.35 * open);
        t += 1;
    }
}

// ------------------------------------------------------------------ эхо помещения: 16 линий задержки, перемешанных отражением Хаусхолдера
void room(const D *l, const D *r, int n, D rt, D hf, D size, D sr, D *ol, D *or_)
{
    static const int base[16] = { 1051, 1181, 1327, 1453, 1613, 1789, 1951, 2143, 2351, 2549, 2791, 3049, 3313, 3631, 3947, 4289 };
    D *buf[16]; int len[16], pos[16]; D g[16], lp[16], a[16];
    for (int k = 0; k < 16; k++)
    {
        len[k] = (int)(base[k] * size) | 1; if (len[k] < 32) len[k] = 33; buf[k] = calloc(len[k], sizeof(D)); pos[k] = 0; lp[k] = 0;
        g[k] = pow(10, -3.0 * len[k] / (rt * sr)); D gh = pow(10, -3.0 * len[k] / (rt * hf * sr)), q = gh / g[k]; a[k] = (1 - q) / (1 + q);
    }
    for (int i = 0; i < n; i++)
    {
        D out[16], sum = 0, sl = 0, sr_ = 0;
        for (int k = 0; k < 16; k++) { D v = buf[k][pos[k]] * g[k]; lp[k] = v * (1 - a[k]) + lp[k] * a[k]; out[k] = lp[k]; sum += lp[k]; }
        sum *= 2.0 / 16;
        for (int k = 0; k < 16; k++)
        {
            D in = (k & 1) ? r[i] : l[i];
            buf[k][pos[k]] = in * 0.35 * ((k & 2) ? 1 : -1) + out[k] - sum; if (++pos[k] >= len[k]) pos[k] = 0;
            if (k & 1) sr_ += out[k] * ((k & 4) ? 1 : -1); else sl += out[k] * ((k & 4) ? 1 : -1);
        }
        ol[i] = sl * 0.5; or_[i] = sr_ * 0.5;
    }
    for (int k = 0; k < 16; k++) free(buf[k]);
}

// Ограничитель с упреждением: пики не выше ceil, без щелчков
void limit(D *l, D *r, int n, D ceil, int look, D rel, D sr)
{
    D *g = malloc(sizeof(D) * n), k = 1, back = exp(-1 / (rel * sr));
    for (int i = 0; i < n; i++) { D p = fmax(fabs(l[i]), fabs(r[i])); g[i] = p > ceil ? ceil / p : 1; }
    D *m = malloc(sizeof(D) * n);
    for (int i = 0; i < n; i++) { D v = 1; for (int j = i; j < i + look && j < n; j++) if (g[j] < v) v = g[j]; m[i] = v; }
    for (int i = 0; i < n; i++) { D t = m[i]; k = t < k ? t : t + (k - t) * back; g[i] = k; }
    D s = 0; for (int i = 0; i < look && i < n; i++) s += g[0];
    for (int i = 0; i < n; i++) { s += g[i] - (i >= look ? g[i - look] : g[0]); D v = s / look; if (v > m[i]) v = m[i]; l[i] *= v; r[i] *= v; }
    free(g); free(m);
}

// Перемотка с любой скоростью: pos — откуда брать каждый отсчёт (кубическая интерполяция)
void warp(const D *x, int n, const D *pos, int m, D *out)
{
    for (int i = 0; i < m; i++)
    {
        D p = pos[i]; int k = (int)floor(p); D t = p - k;
        D a = k > 0 && k - 1 < n ? x[k - 1] : 0, b = k >= 0 && k < n ? x[k] : 0, c = k + 1 >= 0 && k + 1 < n ? x[k + 1] : 0, d = k + 2 >= 0 && k + 2 < n ? x[k + 2] : 0;
        out[i] = b + 0.5 * t * (c - a + t * (2 * a - 5 * b + 4 * c - d + t * (3 * (b - c) + d - a)));
    }
}
