# Основа генератора звуков: шум с нужной окраской, моды тел, удары, трение, пузыри, петли без шва, громкость по BS.1770, запись WAV.
# Python — из Blender (в нём numpy), медленные места — dsp.c. Числа повторяемы: у каждого звука своё зерно.
import ctypes, hashlib, os, struct, subprocess, sys, tempfile, zlib
import numpy as np

SR = 48000
HERE = os.path.dirname(os.path.abspath(__file__))
RAW = os.environ.get('POSHT_RAW', os.path.join(tempfile.gettempdir(), 'posht_raw'))      # сюда decode_raw.py кладёт записи
P = ctypes.POINTER(ctypes.c_double)


def _lib():
    src = os.path.join(HERE, 'dsp.c'); tag = hashlib.md5(open(src, 'rb').read()).hexdigest()[:10]
    out = os.path.join(tempfile.gettempdir(), f'posht_dsp_{tag}.dylib')
    if not os.path.exists(out):
        tmp = out + str(os.getpid()); subprocess.check_call(['clang', '-O3', '-ffast-math', '-shared', '-fPIC', '-o', tmp, src]); os.replace(tmp, out)
    return ctypes.CDLL(out)


C = _lib()
def _p(a): return a.ctypes.data_as(P)
def _d(v): return ctypes.c_double(float(v))
def arr(x): return np.ascontiguousarray(x, np.float64).copy()
def full(v, n): return arr(np.full(n, float(v))) if np.isscalar(v) else arr(np.interp(np.linspace(0, 1, n), np.linspace(0, 1, len(v)), v) if len(v) != n else v)


# ------------------------------------------------------------------ случай и время
def rng(*key):
    s = zlib.crc32('|'.join(map(str, key)).encode()); C.seed(ctypes.c_ulonglong(s)); return np.random.default_rng(s)
def N(sec): return max(1, int(round(sec * SR)))
def T(sec): return np.arange(N(sec)) / SR
def db(v): return 10 ** (v / 20)
def dB(v): return 20 * np.log10(max(float(v), 1e-9))
def env(pts, sec):
    """Ломаная [(секунда, значение)…]."""
    return np.interp(T(sec), [p[0] for p in pts], [p[1] for p in pts])
def decay(sec, t60, start=0.0):
    t = T(sec) - start; return np.where(t < 0, 0.0, np.exp(-6.9078 * np.maximum(t, 0) / t60))
def bump(sec, at, w):
    return np.exp(-((T(sec) - at) / w) ** 2)
def smooth(n, hz, r, sr=SR):
    """Медленный случайный ход −1…1 с частотой около hz: дыхание, рука, ветер."""
    m = max(4, int(n / sr * hz) + 4); k = r.standard_normal(m); x = np.linspace(0, m - 3.001, n); i = x.astype(int); t = x - i
    a, b, c, d = k[i], k[i + 1], k[np.minimum(i + 2, m - 1)], k[np.minimum(i + 3, m - 1)]
    v = b + 0.5 * t * (c - a + t * (2 * a - 5 * b + 4 * c - d + t * (3 * (b - c) + d - a))); return np.clip(v / 1.8, -1.4, 1.4)


# ------------------------------------------------------------------ шум и фильтры
def white(sec, r): return r.standard_normal(N(sec)) if isinstance(sec, float) else r.standard_normal(sec)
def shape(x, curve):
    """Окраска по кривой [(Гц, дБ)…], по логарифму частоты."""
    n = len(x); m = 1 << int(np.ceil(np.log2(n + 2048))); S = np.fft.rfft(x, m); f = np.maximum(np.fft.rfftfreq(m, 1 / SR), 1)
    g = np.interp(np.log2(f), [np.log2(max(c[0], 1)) for c in curve], [c[1] for c in curve]); return np.fft.irfft(S * 10 ** (g / 20), m)[:n]
def band(x, lo, hi, order=4):
    n = len(x); m = 1 << int(np.ceil(np.log2(n + 2048))); S = np.fft.rfft(x, m); f = np.maximum(np.fft.rfftfreq(m, 1 / SR), 1e-3)
    g = 1 / np.sqrt(1 + (lo / f) ** (2 * order)) if lo else 1.0
    if hi: g = g / np.sqrt(1 + (f / hi) ** (2 * order))
    return np.fft.irfft(S * g, m)[:n]
def _bq(x, b0, b1, b2, a0, a1, a2):
    y = arr(x); c = arr([b0 / a0, b1 / a0, b2 / a0, a1 / a0, a2 / a0]); C.biquad(_p(y), len(y), _p(c)); return y
def _w(f, q): w = 2 * np.pi * min(f, SR * 0.47) / SR; return np.cos(w), np.sin(w) / (2 * q)
def lp(x, f, q=0.707): c, a = _w(f, q); return _bq(x, (1 - c) / 2, 1 - c, (1 - c) / 2, 1 + a, -2 * c, 1 - a)
def hp(x, f, q=0.707): c, a = _w(f, q); return _bq(x, (1 + c) / 2, -(1 + c), (1 + c) / 2, 1 + a, -2 * c, 1 - a)
def bp(x, f, q=1.0): c, a = _w(f, q); return _bq(x, a, 0, -a, 1 + a, -2 * c, 1 - a)
def peak(x, f, g, q=1.0): A = 10 ** (g / 40); c, a = _w(f, q); return _bq(x, 1 + a * A, -2 * c, 1 - a * A, 1 + a / A, -2 * c, 1 - a / A)
def shelf(x, f, g, high=True):
    A = 10 ** (g / 40); c, a = _w(f, 0.707); s = 2 * np.sqrt(A) * a; k = -1 if high else 1
    return _bq(x, A * ((A + 1) - k * (A - 1) * c + s), k * 2 * A * ((A - 1) - k * (A + 1) * c), A * ((A + 1) - k * (A - 1) * c - s), (A + 1) + k * (A - 1) * c + s, -k * 2 * ((A - 1) + k * (A + 1) * c), (A + 1) + k * (A - 1) * c - s)
def sweep(x, fc, q=1.0, mode=1):
    """Фильтр с движущейся частотой: 0 низ, 1 полоса, 2 верх."""
    y = arr(x); C.svf(_p(y), len(y), _p(full(fc, len(y))), _p(full(q, len(y))), mode, _d(SR)); return y


# ------------------------------------------------------------------ тела: удар, трение, перекат
def modal(force, modes):
    """modes: [(Гц, t60 с, сила)…]; force — сила во времени."""
    f = arr(force); o = np.zeros(len(f)); m = arr([a for a, _, _ in modes]), arr([b for _, b, _ in modes]), arr([c for _, _, c in modes])
    C.modal(_p(f), len(f), _p(m[0]), _p(m[1]), _p(m[2]), len(modes), _d(SR), _p(o)); return o
def knock(sec, r, ms=1.0, grit=0.3, at=0.0):
    """Сила удара: полусинус длиной ms (мягкое — длиннее) и крошка шума поверх."""
    n = N(sec); x = np.zeros(n); m = max(2, N(ms / 1000)); i = N(at) if at else 0; h = np.sin(np.pi * np.arange(m) / m) ** 1.5; h = h / h.sum()
    e = min(m, n - i); x[i:i + e] += h[:e] * 30
    if grit: k = min(n - i, N(ms / 1000 * 3)); x[i:i + k] += r.standard_normal(k) * np.exp(-np.arange(k) / (m * 0.8)) * grit * 30 / m
    return x
def body(r, f0, n, spread=0.35, t=0.12, tilt=1.0, inh=1.0, damp=1.0):
    """Случайные моды тела: основная f0, выше — чаще и короче. inh — растянутость ряда, damp — как быстро глохнет верх."""
    out = []; f = f0
    for i in range(n):
        out.append((f, t * (f0 / f) ** (0.6 * damp) * r.uniform(0.7, 1.3), r.uniform(0.5, 1.0) * (f0 / f) ** (0.5 * tilt)))
        f = f0 * (1 + (i + 1) * inh * r.uniform(1 - spread, 1 + spread) * 0.62)
    return out
def bubbles(sec, r, rate, fmin, fmax, power=1.6, rise=0.25, gain=None):
    """Вода — это пузыри: каждый звенит на своей высоте, чуть повышая тон, пока выходит наверх."""
    n = N(sec); o = np.zeros(n + SR); m = r.poisson(rate * sec); at = r.integers(0, n, m); f = fmin * (fmax / fmin) ** (r.random(m) ** power)
    g = r.random(m) ** 2 * (0.2 + 0.8 * (fmin / f) ** 0.4)
    if gain is not None: g = g * gain[np.minimum(at, n - 1)]
    for a, fr, k in zip(at, f, g):
        d = 0.13 * fr + 0.0072 * fr ** 1.5; L = int(min(SR * 0.35, SR * 6.0 / d)); t = np.arange(L) / SR
        o[a:a + L] += k * np.exp(-d * t) * np.sin(2 * np.pi * fr * t * (1 + rise * r.random() * d * t * 0.12)) * np.minimum(1, t * 3000)
    return o[:n]
def grit(sec, r, rate, ms=(0.3, 2.0), lo=900, hi=9000, gain=None, power=2.0):
    """Крошка: песок, снег, треск углей — россыпь коротких щелчков, каждый со своей окраской."""
    n = N(sec); o = np.zeros(n + 4000); m = r.poisson(rate * sec); at = r.integers(0, n, m); g = r.random(m) ** power
    if gain is not None: g = g * gain[np.minimum(at, n - 1)]
    f = lo * (hi / lo) ** r.random(m); L = (SR * (ms[0] + (ms[1] - ms[0]) * r.random(m)) / 1000).astype(int) + 4
    for a, k, fr, l in zip(at, g, f, L):
        t = np.arange(l * 4); o[a:a + l * 4][:len(t)] += k * np.exp(-t / l) * np.sin(2 * np.pi * fr * t / SR + r.random() * 6.28) * r.choice((-1, 1))
    return o[:n]


# ------------------------------------------------------------------ сборка
def mix(*parts, sec=None):
    """(звук, секунда, громкость)… на одной ленте."""
    parts = [p if isinstance(p, tuple) else (p,) for p in parts]; parts = [(p[0], p[1] if len(p) > 1 else 0.0, p[2] if len(p) > 2 else 1.0) for p in parts]
    n = N(sec) if sec else max(N(a) * (a > 0) + len(x) for x, a, g in parts); o = np.zeros(n)
    for x, a, g in parts: i = N(a) if a > 0 else 0; e = min(len(x), n - i); o[i:i + max(e, 0)] += x[:max(e, 0)] * g
    return o
def unit(x): return x / max(1e-9, np.abs(x).max())
def fade(x, a=0.002, b=0.01):
    x = arr(x); i, j = min(N(a), len(x)), min(N(b), len(x)); w = np.sin(np.linspace(0, np.pi / 2, i)) ** 2; v = np.sin(np.linspace(np.pi / 2, 0, j)) ** 2
    if x.ndim == 1: x[:i] *= w; x[-j:] *= v
    else: x[:i] *= w[:, None]; x[-j:] *= v[:, None]
    return x
def speed(x, k):
    """Быстрее или медленнее вместе с высотой; k — число или кривая."""
    x = arr(x)
    if np.isscalar(k): m = int(len(x) / k); pos = np.arange(m) * float(k)
    else: m = int(len(x) / np.mean(k)); pos = np.concatenate([[0], np.cumsum(full(k, m))[:-1]])
    o = np.zeros(m); C.warp(_p(x), len(x), _p(arr(pos)), m, _p(o)); return o
def loop(x, cross=0.4):
    """Петля без шва: хвост вплавлен в начало с равной мощностью."""
    f = N(cross); n = len(x) - f; o = arr(x[:n]); k = np.linspace(0, 1, f); a, b = np.sqrt(k), np.sqrt(1 - k)
    if x.ndim > 1: a, b = a[:, None], b[:, None]
    o[:f] = x[:f] * a + x[n:] * b; return o
def calm(x, over=2.5, k=61, n=8192):
    """Снимает узкие свисты записи: что торчит над соседними частотами больше чем на over дБ, опускает до них. Петлю не ломает — фильтр ходит по кругу."""
    S = np.mean([np.abs(np.fft.rfft(x[i:i + n] * np.hanning(n))) ** 2 for i in range(0, len(x) - n, n // 2)], 0); d = 10 * np.log10(S + 1e-15); m = len(d)
    g = np.maximum(0, d - np.array([np.median(d[max(0, i - k):i + k + 1]) for i in range(m)]) - over); g[:int(200 / SR * n)] = 0; g = np.max([np.roll(g, j) for j in range(-3, 4)], 0); g = np.convolve(g, np.hanning(7) / np.hanning(7).sum(), 'same')
    return np.fft.irfft(np.fft.rfft(x) * db(-np.interp(np.fft.rfftfreq(len(x), 1 / SR), np.fft.rfftfreq(n, 1 / SR), g)), len(x))
def drive(x, k): return np.tanh(x * k) / np.tanh(k)
def follow(x, up=0.002, down=0.05): a = arr(x); o = np.zeros(len(a)); C.follow(_p(a), len(a), _d(up), _d(down), _d(SR), _p(o)); return o
def room(x, rt=1.2, hf=0.5, size=0.6, wet=0.2, pre=0.01, tail=None):
    """Стереоэхо; моно на входе раскладывается на оба канала."""
    x = np.asarray(x, np.float64); l, r = (x, x) if x.ndim == 1 else (x[:, 0], x[:, 1]); t = N(tail if tail is not None else rt * 0.8); d = N(pre)
    li, ri = (np.concatenate([np.zeros(d), v, np.zeros(max(0, t - d))]) for v in (l, r)); li, ri = arr(li), arr(ri); a, b = np.zeros(len(li)), np.zeros(len(li))
    C.room(_p(li), _p(ri), len(li), _d(rt), _d(hf), _d(size), _d(SR), _p(a), _p(b)); o = np.stack([a, b], 1) * wet; o[:len(l), 0] += l; o[:len(l), 1] += r; return o
def echo(x, wet=0.12, rt=0.35, size=0.25): y = room(x, rt, 0.5, size, wet, 0.004); return y.mean(1)
def pan(x, p):
    """−1…1 с равной мощностью."""
    a = (np.clip(p, -1, 1) + 1) * np.pi / 4; return np.stack([x * np.cos(a), x * np.sin(a)], 1) * 1.19


# ------------------------------------------------------------------ живые записи
_cache = {}
def raw(name, a=0.0, b=None, stereo=False):
    if name not in _cache:
        p = os.path.join(RAW, name + '.wav'); h = open(p, 'rb').read(); ch = struct.unpack('<H', h[22:24])[0]; i = h.index(b'data'); _cache[name] = np.frombuffer(h[i + 8:], '<f4').reshape(-1, ch).astype(np.float64)
    x = _cache[name][N(a) if a else 0:N(b) if b else None]
    return arr(x) if stereo else arr(x.mean(1))
def trim(x, th=-46):
    """Срезать тишину по краям."""
    e = follow(x, 0.001, 0.01); on = np.nonzero(e > e.max() * db(th))[0]; return fade(x[max(0, on[0] - 60):on[-1] + 480], 0.0008, 0.006) if len(on) else x
def onset(x, th=0.30, pre=0.0015):
    """Начать ровно с удара: запись часто открывается замахом."""
    e = follow(x, 0.0005, 0.01); i = int(np.argmax(e > e.max() * th)); return fade(x[max(0, i - N(pre)):], 0.0006, 0.02)
def hits(name, th=-26, gap=0.06, pre=0.004, post=0.12):
    """Отдельные удары записи."""
    x = raw(name); h = SR // 200; n = len(x) // h; e = np.sqrt((x[:n * h].reshape(n, h) ** 2).mean(1)); on = e > e.max() * db(th); out = []; i = 0; g = int(gap * 200)
    while i < n:
        if on[i]:
            j = k = i
            while j < n and j - k < g: k = j if on[j] else k; j += 1
            out.append(fade(x[max(0, i * h - N(pre)):min(len(x), k * h + N(post))], 0.001, 0.03)); i = j
        i += 1
    return out


# ------------------------------------------------------------------ громкость и запись
def kweight(x): y = _bq(x, 1.53512485958697, -2.69169618940638, 1.19839281085285, 1, -1.69065929318241, 0.73248077421585); return _bq(y, 1, -2, 1, 1, -1.99004745483398, 0.99007225036621)
def loudest(x, win=0.12):
    """Самое громкое место: взвешенная энергия в окне win, дБ. Для коротких звуков: слух складывает энергию за десятую секунды."""
    ch = [x] if x.ndim == 1 else [x[:, 0], x[:, 1]]; e = sum(kweight(c) ** 2 for c in ch); w = N(win); c = np.concatenate([[0], np.cumsum(np.concatenate([e, np.zeros(w)]))]); return 10 * np.log10((c[w:] - c[:-w]).max() / w + 1e-12)
def lufs(x):
    ch = [x] if x.ndim == 1 else [x[:, 0], x[:, 1]]; e = sum(kweight(c) ** 2 for c in ch); w, h = N(0.4), N(0.1)
    if len(e) < w: return 10 * np.log10(e.mean() + 1e-12) - 0.691
    c = np.concatenate([[0], np.cumsum(e)]); b = np.array([(c[i + w] - c[i]) / w for i in range(0, len(e) - w + 1, h)]); l = 10 * np.log10(b + 1e-12) - 0.691
    g = b[l > -70]; g = g[10 * np.log10(g) - 0.691 > 10 * np.log10(g.mean()) - 0.691 - 10] if len(g) else g; return 10 * np.log10(g.mean()) - 0.691 if len(g) else -120.0
def limit(x, ceil=0.89, look=0.0015, rel=0.06):
    s = x.ndim > 1; l, r = (arr(x[:, 0]), arr(x[:, 1])) if s else (arr(x), arr(x)); C.limit(_p(l), _p(r), len(l), _d(ceil), N(look), _d(rel), _d(SR)); return np.stack([l, r], 1) if s else l
def level(x, to, looped=False, crest=5.0):
    """Привести к громкости to; пики, которые не влезают, мягко прижать (не больше чем на crest дБ), остальное — убавить целиком."""
    x = x * db(to - (lufs(x) if looped else loudest(x))); over = dB(np.abs(x).max()) + 1.0
    if over > crest: x = x * db(crest - over)
    return limit(x) if over > 0 else x
def write(path, x, sr=SR):
    x = np.asarray(x); ch = 1 if x.ndim == 1 else x.shape[1]; r = np.random.default_rng(1); d = (r.random(x.shape) - r.random(x.shape)) / 32768; v = np.clip(np.round((x + d) * 32767), -32768, 32767).astype('<i2').tobytes()
    os.makedirs(os.path.dirname(path), exist_ok=True)
    open(path, 'wb').write(b'RIFF' + struct.pack('<I', 36 + len(v)) + b'WAVEfmt ' + struct.pack('<IHHIIHH', 16, 1, ch, sr, sr * ch * 2, ch * 2, 16) + b'data' + struct.pack('<I', len(v)) + v)
