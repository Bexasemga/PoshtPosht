# Природа Ташкента: птицы, насекомые, звери, вода, ветер в листве и навесах.
from snd import *
from snd import _p, _d, C
from reg import cue
from cues_foley import tap
from cues_wheels import rms


def st(fn, r, *a): return np.stack([fn(r, *a), fn(r, *a)], 1)                 # два независимых канала
def tone(f, sec, r, a=.01, d=.02, harm=((1, 1),), jit=.0, am=None):
    """Свист птицы: дорожка высоты, обертоны, атака и спад."""
    n = N(sec); f = full(f, n) * (1 + jit * smooth(n, 60, r)); ph = 2 * np.pi * np.cumsum(f) / SR; x = sum(g * np.sin(k * ph) for k, g in harm); e = np.minimum(1, np.minimum(T(sec)[:n] / a, (sec - T(sec)[:n]) / d)); return x * np.clip(e, 0, 1) ** 1.3 * (1 if am is None else am)
def throat(r, sec, f0, amp, forms, rd=.5, rough=.2, air=.15, bw=(90, 130, 200, 260)):
    """Голос зверя: те же связки, свои форманты. Кривые — точками по ходу звука."""
    n = N(sec); f = full(f0, n) * (1 + .02 * smooth(n, 14, r)); a = full(amp, n); o = np.zeros(n); C.glottis(n, _p(arr(f)), _p(full(rd, n)), _p(arr(a)), _p(arr(a * air)), _d(rough), _d(SR), _p(o)); o = arr(o)
    for k, w in zip(forms, bw): o = arr(o); C.reson(_p(o), n, _p(full(k, n)), _p(full(w, n)), _d(SR))
    return shelf(rms(o), 1500, 8)


# ------------------------------------------------------------------ птицы
SP = None
def chirp(r, k=1.0):
    """Живой чирик из записи: одна птица, поэтому другим особям меняем высоту."""
    global SP
    if SP is None:
        x = band(raw('fs383160_birds_sparrow_city'), 1900, 13000, 3); h = SR // 200; n = len(x) // h; e = np.sqrt((x[:n * h].reshape(n, h) ** 2).mean(1)); fl = np.convolve(e, np.ones(200) / 200, 'same'); SP = []; i = 0
        while i < n:
            if e[i] > fl[i] * 3.2:
                j = i
                while j < n and e[j:j + 8].max() > fl[i] * 1.6: j += 1
                if 10 <= j - i <= 60 and e[i:j].max() > fl[i] * 8: SP.append(unit(fade(x[max(0, i * h - 240):j * h + 1200], .003, .02)))
                i = j
            i += 1
        def tone(y): f = np.abs(np.fft.rfft(y[:len(y) // 512 * 512].reshape(-1, 512) * np.hanning(512))) ** 2; w = f.sum(1); return ((f.max(1) / (w + 1e-12)) * w).sum() / w.sum()   # щелчки и шорохи — не чириканье
        SP = [y for y in SP if tone(y) > .3]
    return speed(SP[r.integers(len(SP))], k * r.uniform(.96, 1.05))
@cue('sparrow', 10)
def _(r, v):   # один чирик, перекличка, гвалт в кусте
    if v < 3: return chirp(r, (.92, 1.06, 1.18)[v])
    p = []; t = 0
    if v < 6:
        k = r.uniform(.9, 1.2)
        for i in range(v - 1): x = chirp(r, k); p.append((x, t, r.uniform(.7, 1))); t += len(x) / SR * r.uniform(.8, 1.4)
        return mix(*p)
    return mix(*[(chirp(r, r.uniform(.86, 1.3)), t, r.uniform(.25, 1)) for t in np.sort(r.uniform(0, 1.3, 9 + v))])
@cue('dove', 3)
def _(r, v):   # горлица, запись
    x = band(raw('fs516091_birds_turtledove'), 260, 1500, 3); e = follow(x, .01, .12); k = ((0, 4.4), (4.2, 8.8), (8.6, 13.4))[v]; return fade(x[N(k[0]):N(k[1])], .05, .15)
@cue('dove_laugh', 5)
def _(r, v):   # малая горлица, «кумушка»: пять-шесть мягких слогов со смешком
    p = []; t = 0; base = r.uniform(520, 600)
    for d, f, g in ((.11, .92, .5), (.12, .98, .65), (.21, 1.12, 1), (.13, 1.02, .75), (.15, .95, .6), (.17, .9, .4))[:6 - v % 2]:
        k = np.array([.93, 1.03, 1.0, .94]) * base * f; x = tone(k, d, r, .035, .05, ((1, 1), (2, .06), (3, .015)), .006); x = x + rms(band(white(d, r), base * .8, base * 2.4, 2)) * np.sin(np.linspace(0, np.pi, N(d))) * .05; p.append((x, t, g)); t += d + r.uniform(.045, .075)
    return mix(*p)
@cue('myna', 8)
def _(r, v):   # майна: свист, скрип и ворчание вперемешку, каждый слог по два-три раза
    p = []; t = 0
    for k in range(r.integers(2, 5)):
        kind = r.integers(4); rep = r.integers(2, 4); f = r.uniform(1500, 2700); d = r.uniform(.07, .14); gap = r.uniform(.05, .09)
        for i in range(rep):
            if kind == 0: x = tone([f, f * 1.35, f * 1.2], d, r, .008, .02, ((1, 1), (2, .22), (3, .08)), .01)
            elif kind == 1: a = np.maximum(0, np.sin(2 * np.pi * r.uniform(70, 95) * T(d))) ** 2; x = tone([f * .55, f * .62, f * .5], d, r, .006, .02, ((1, 1), (2, .8), (3, .6), (4, .4), (5, .25)), .03, .25 + a)
            elif kind == 2: x = unit(modal(knock(.05, r, .3, .3), [(f * .9, .02, 1), (f * 1.7, .012, .6), (f * 2.6, .008, .4)]))
            else: x = tone([f * 1.5, f * 1.1], d * .7, r, .005, .015, ((1, 1), (2, .4), (3, .15)), .012)
            p.append((x, t, r.uniform(.6, 1))); t += len(x) / SR + gap
        t += r.uniform(.03, .1)
    return mix(*p)
@cue('swift', 6)
def _(r, v):   # стрижи: визгливая трель, стайка из двух-четырёх птиц
    p = []
    for k in range(r.integers(2, 5)): s = r.uniform(.45, .85); n = N(s); f = np.interp(np.linspace(0, 1, n), [0, .3, .75, 1], np.array([4900, 6100, 5800, 4700]) * r.uniform(.9, 1.08)); tr = r.uniform(78, 105); p.append((tone(f * (1 + .055 * np.sin(2 * np.pi * tr * T(s))), s, r, .05, .14, ((1, 1), (2, .25)), .006, .45 + .55 * np.maximum(0, np.sin(2 * np.pi * tr * T(s) + 1))), r.uniform(0, .5), r.uniform(.4, 1)))
    return mix(*p)
@cue('rook', 6)
def _(r, v):   # грачи и вороны зимой
    p = []; t = 0; f = r.uniform(300, 390)
    for k in range(1 + v % 3): s = r.uniform(.26, .40); x = throat(r, s, np.array([.92, 1.08, 1.0, .82]) * f, [0, 1, .9, .7, 0], ([900, 1150, 1000], [1500, 1750, 1600], [2700, 2900, 2700], [3900, 4000, 3900]), .42, 1.2, .9, (170, 220, 320, 420)); p.append((x, t, 1 - .12 * k)); t += s + r.uniform(.12, .3)
    return mix(*p)
@cue('bedana', 4)
def _(r, v):   # перепёлка в клетке над чайханой: «вавак — бит-билик!»
    p = []; t = 0
    if v % 2 == 0: p += [(throat(r, .20, np.array([210, 260, 215]) * r.uniform(.95, 1.05), [0, .8, 0], ([620, 780, 640], [1250, 1450, 1300], [2500] * 2, [3400] * 2), 1.0, .4, .5), i * .27, .30) for i in range(2)]; t = .66
    for k in range(2 + v % 2):
        for d, a, f0, f1, g in ((.075, 0, 1500, 2050, .85), (.045, .20, 1750, 2350, .8), (.075, .295, 1650, 2150, 1)): p.append((tone(np.array([f0, f1, f1 * .97]), d, r, .008, .018, ((1, 1), (2, .16), (3, .06)), .004), t + a, g))
        t += r.uniform(.72, .85)
    return mix(*p)
@cue('owl', 3)
def _(r, v): f = r.uniform(1290, 1400); return tone([f * .985, f, f * .995, f * .97], .26, r, .045, .09, ((1, 1), (2, .035)), .003)
@cue('rooster', 3)
def _(r, v):
    p = []; t = 0; b = r.uniform(430, 500)
    for d, f, g in ((.16, (1, 1.25, 1.1), .6), (.13, (1.3, 1.5, 1.4), .7), (.24, (1.55, 1.85, 1.7), 1), (.85, (1.5, 1.72, 1.6, 1.25, .85), .95)): p.append((throat(r, d, np.array(f) * b, [0, 1, 1, .8, 0] if d < .5 else [0, 1, 1, .9, .6, 0], ([800, 1050, 950], [1700, 2100, 1900], [2900] * 2, [4100] * 2), .4, .5, .35, (150, 200, 300, 380)), t, g)); t += d + .035
    return mix(*p)
def flap(r, big=1.0): s = .10; e = bump(s, .022, .010 * big) + .5 * bump(s, .06, .014); return rms(shape(white(s, r), [(120, 0), (350, 3), (900, 2), (2400, -2), (6000, -8), (12000, -20)])) * e
@cue('wings', 6)
def _(r, v):   # голубь взлетает: хлопки крыльев и уходящие взмахи
    p = []; t = 0; g = 1
    for k in range(r.integers(9, 15)): p.append((flap(r, 1 + .3 * r.random()), t, g * r.uniform(.8, 1.1))); (k < 4) and p.append((unit(band(white(.03, r), 700, 5200, 1) * decay(.03, .012)), t + .004, .9 * g)); t += r.uniform(.075, .095) * (1 + k * .012); g *= .88
    return mix(*p)
@cue('flock', 3)
def _(r, v):   # стая срывается с места
    s = 2.8; o = np.zeros(N(s))
    for b in range(26):
        t = abs(r.normal(0, .22)); g = r.uniform(.25, 1); k = 0; per = r.uniform(.075, .1)
        while t < s - .12: o += mix((flap(r, 1.2), t, g * np.exp(-t * 1.1)), sec=s); t += per * r.uniform(.94, 1.07); k += 1
    return o
@cue('flock_fly', 1, loop=True)
def _(r, v):   # стая в воздухе: шелест многих крыльев
    s = 5.4; o = np.zeros(N(s))
    for b in range(14):
        t = r.uniform(0, .1); g = r.uniform(.3, 1); per = r.uniform(.105, .14)
        while t < s - .12: o += mix((flap(r, 1.6), t, g * r.uniform(.7, 1)), sec=s); t += per * r.uniform(.96, 1.05)
    return loop(lp(o, 3000), .4)
@cue('coo_soft', 4)
def _(r, v):   # голуби под навесом: воркование
    p = []; t = 0; f = r.uniform(230, 270)
    for k in range(r.integers(2, 4)): d = r.uniform(.32, .55); n = N(d); am = .55 + .45 * np.sin(2 * np.pi * r.uniform(19, 25) * T(d)); p.append((tone(np.array([.85, 1.12, 1.2, .95]) * f, d, r, .06, .12, ((1, 1), (2, .35), (3, .08)), .01, am), t, r.uniform(.7, 1))); t += d + r.uniform(.05, .12)
    return mix(*p)


# ------------------------------------------------------------------ насекомые
@cue('cicada', 2, loop=True)
def _(r, v):   # саратан: стрекот накатывает волнами
    s = 11.0; n = N(s); f = (5200, 6100)[v]; pr = (210, 175)[v]; t = np.arange(n) / SR; p = np.maximum(0, np.sin(2 * np.pi * pr * t * (1 + 0))) ** 3; w = .45 + .55 * np.clip(.5 + .9 * smooth(n, .35, r), 0, 1.2)
    return loop((rms(band(white(s, r), f * .82, f * 1.35, 3)) * .6 + np.sin(2 * np.pi * np.cumsum(f * (1 + .01 * smooth(n, 3, r))) / SR) * .8) * (.12 + p) * w, .8)
def cricket(s, r, f, rate, pulses=3):
    n = N(s); o = np.zeros(n); t = r.uniform(0, 1 / rate); L = N(.0155); w = np.hanning(L)
    while t < s - .12:
        for k in range(pulses): i = N(t + k * .0275) if t + k * .0275 > 0 else 0; m = min(L, n - i); ph = 2 * np.pi * f * (1 - .008 * k) * np.arange(L) / SR; o[i:i + m] += (np.sin(ph) + .1 * np.sin(2 * ph))[:m] * w[:m] * (.75 + .125 * k)
        t += r.normal(1 / rate, .02)
    return o
@cue('cricket', 3, loop=True)
def _(r, v): return loop(cricket(8.3, r, (4550, 4180, 4900)[v], (2.7, 2.1, 3.3)[v], (3, 4, 3)[v]), .1)
@cue('bed_crickets', 1, lv=-26, loop=True)
def _(r, v):   # летняя ночь: хор вокруг
    s = 19.0; o = np.zeros((N(s), 2))
    for k in range(26): x = cricket(s, r, r.uniform(3900, 5200), r.uniform(1.8, 3.4), r.integers(2, 5)); d = r.uniform(.12, 1); o += pan(lp(x, 3500 + 9000 * d) * d ** 1.5, r.uniform(-1, 1))
    y = np.stack([rms(band(white(s, r), 4200, 6200, 2)) for _ in range(2)], 1) * .05 * np.abs(o).max(); return loop(o + y, .6)
def buzz(s, r, f, noise=.12):
    n = N(s); w = f * (1 + .06 * smooth(n, 1.6, r) + .02 * smooth(n, 9, r)); ph = np.cumsum(w) / SR; x = 2 * (ph % 1) - 1; x = np.tanh(2.2 * x) + .35 * np.sin(4 * np.pi * ph); return shape(x, [(100, -10), (250, 0), (700, 2), (1600, 0), (3200, -7), (7000, -20)]) * np.clip(.55 + .55 * smooth(n, .8, r), .05, 1.2) + rms(band(white(s, r), 300, 3000, 1)) * noise * .2
@cue('fly', 2, loop=True)
def _(r, v): return loop(buzz(7.4, r, (196, 215)[v]), .4)
@cue('bee', 2, loop=True)
def _(r, v): return loop(lp(buzz(7.4, r, (228, 244)[v]) + .7 * buzz(7.4, r, (236, 222)[v]), 2400), .4)
@cue('frog', 5)
def _(r, v):   # озёрная лягушка в канале парка
    s = r.uniform(.6, 1.2); n = N(s); rate = np.linspace(13, 20, n) * r.uniform(.9, 1.1); g = np.maximum(0, np.sin(2 * np.pi * np.cumsum(rate) / SR)) ** 3 * env([(0, 0), (.1, .8), (s * .7, 1), (s, 0)], s); return throat(r, s, np.full(4, r.uniform(150, 185)), [1, 1], ([700, 850], [1500, 1700], [2400, 2500], [3300] * 2), .45, .6, .3) * g


# ------------------------------------------------------------------ кошки, собаки
@cue('cat', 5)
def _(r, v):
    s = r.uniform(.5, .95); b = r.uniform(480, 640); return throat(r, s, np.array([.82, 1.08, 1.18, 1.1, .85]) * b, [0, .5, 1, 1, .7, 0], ([420, 900, 1150, 950, 520], [1500, 2300, 2150, 1500, 950], [2900, 3300, 3200, 2900], [4300, 4500, 4300]), .55, .12, .25, (120, 150, 240, 300))
@cue('purr', 1, loop=True)
def _(r, v):
    s = 7.2; n = N(s); t = np.arange(n) / SR; breath = np.sin(2 * np.pi * t / 1.8); rate = 25.5 + 1.6 * np.sign(breath); p = np.maximum(0, np.sin(2 * np.pi * np.cumsum(rate) / SR)) ** 6; return loop(modal(p * r.standard_normal(n) * .5 + p, [(92, .025, 1), (178, .02, .7), (330, .014, .4), (620, .01, .2)]) * (.35 + .65 * np.abs(breath) ** .5), .2)
@cue('dog', 6)
def _(r, v):
    p = []; t = 0; b = r.uniform(330, 480)
    for k in range(1 + v % 4): d = r.uniform(.11, .17); p.append((throat(r, d, np.array([.8, 1.25, 1.1, .7]) * b, [0, 1, .9, .3, 0], ([650, 950, 700], [1350, 1700, 1400], [2500, 2700], [3600] * 2), .5, .8, .5, (150, 200, 300, 380)), t, r.uniform(.8, 1))); t += d + r.uniform(.12, .3)
    return mix(*p)


# ------------------------------------------------------------------ вода
def stream(s, r, rate, lo, hi, hiss, a=500, b=7000): n = N(s); w = 1 + .35 * smooth(n, 1.8, r); return bubbles(s, r, rate, lo, hi, 1.5, .3, w) + rms(band(white(s, r), a, b, 1) * np.maximum(w, .2)) * hiss
@cue('water_aryq', 2, loop=True)
def _(r, v): return loop(stream(12.4, r, 190, 280, 2300, .035, 400, 4500), .4)
@cue('water_fountain', 1, loop=True)
def _(r, v):   # большой фонтан: стена брызг
    s = 12.4; n = N(s); w = 1 + .18 * smooth(n, 1.2, r); return loop(rms(shape(white(s, r), [(80, -8), (250, -2), (700, 0), (1800, 1), (4500, 0), (9000, -4), (16000, -14)]) * w) * .30 + bubbles(s, r, 900, 260, 3600, 1.5, .3, w) * .55 + grit(s, r, 1500, (.2, 1), 1800, 9000, w, 3) * .5, .4)
@cue('water_small', 1, loop=True)
def _(r, v): return loop(stream(9.4, r, 230, 700, 3400, .02, 900, 7000), .4)
@cue('water_lap', 1, loop=True)
def _(r, v):   # хауз и канал: ленивый плеск о камень
    s = 14.4; n = N(s); w = .18 + np.maximum(0, smooth(n, .7, r)) ** 1.4; return loop(bubbles(s, r, 60, 200, 1100, 1.4, .3, w) * 1.4 + rms(band(white(s, r), 160, 1100, 2) * w) * .05 + bubbles(s, r, 5, 500, 1500, 1.3, .3) * .5, .5)
@cue('water_gutter', 1, loop=True)
def _(r, v): return loop(modal(stream(8.4, r, 160, 350, 1900, .03) * .3, [(310, .04, .6), (540, .03, .5), (930, .02, .4)]) * .5 + stream(8.4, r, 160, 350, 1900, .03), .4)
@cue('drip', 8)
def _(r, v):
    f = r.uniform(780, 2300); s = .22; t = T(s); d = r.uniform(.022, .035); b = np.sin(2 * np.pi * f * t * (1 + .9 * t)) * np.exp(-t / d) * np.minimum(1, t * 1800); return mix((b, d * .4, 1), (band(white(.02, r), 2500, 9000, 1) * decay(.02, .006), 0, .10), (np.sin(2 * np.pi * f * 1.35 * t * (1 + .7 * t)) * np.exp(-t / d / .6), .05, .22 * r.random()), sec=.32)


# ------------------------------------------------------------------ ветер
def gusts(n, r, hz=.35): return np.clip(.78 + .40 * smooth(n, hz, r) + .14 * smooth(n, hz * 4, r), .34, 1.5)
@cue('bed_wind', 1, lv=-26, loop=True)
def _(r, v):
    s = 20.0; n = N(s); g = gusts(n, r, .22); o = []
    for c in range(2): k = np.clip(g + .22 * smooth(n, .7, r), .05, 1.7); x = shape(white(s, r), [(30, -4), (90, 0), (240, 0), (600, -5), (1500, -12), (4000, -24), (10000, -40)]); o.append(rms(x) * k ** 1.3 + rms(sweep(white(s, r), 380 * 2 ** (1.1 * k - .4), 2.6)) * k ** 2 * .16)
    return loop(np.stack(o, 1), 1.0)
@cue('gust', 5)
def _(r, v):
    s = r.uniform(2.0, 3.2); n = N(s); e = np.sin(np.linspace(0, np.pi, n)) ** 1.6 * (1 + .35 * smooth(n, 5, r)); return rms(shape(white(s, r), [(40, 0), (180, 1), (500, -2), (1400, -7), (4000, -16), (9000, -28)])) * e + rms(sweep(white(s, r), 340 + 520 * e, 3)) * e ** 1.5 * .22
@cue('leaves', 2, lv=-26, loop=True)
def _(r, v):   # листва: летняя шелестит мягко, осенняя сухо
    s = 14.0; n = N(s); g = gusts(n, r, .4); dry = v == 1; return loop(rms(shape(white(s, r), [(300, -20), (900, -7), (2400, 0), (5200, 1 if dry else -1), (9000, -3 if dry else -8), (15000, -14)]) * g ** 1.5 * (1 + .45 * smooth(n, 14, r))) + grit(s, r, 900 if dry else 420, (.2, 1.2), 1700, 8500 if dry else 6500, g ** 2, 2.2) * (.9 if dry else .4), .8)
@cue('awning', 8)
def _(r, v):   # полог под ветром: наполнился и хлопнул
    s = r.uniform(.5, .9); t0 = r.uniform(.16, .3); f = r.uniform(60, 95); return mix((rms(band(white(s, r), 60, 900, 1)) * bump(s, t0 - .05, .09), 0, .35), (lp(tap(r, f, 6, .09, 7, 1.2, .5), 1300), t0, 1), (unit(speed(trim(raw(f'k_cloth{v%4+1}')), r.uniform(.6, .8))), t0 - .02, .45), (lp(tap(r, f * 1.4, 5, .05, 5, 1.2, .3), 1500), t0 + r.uniform(.1, .2), .4), sec=s + .25)
@cue('flags', 1, loop=True)
def _(r, v):   # гирлянда флажков: мелкая дробь ткани
    s = 9.4; o = np.zeros(N(s))
    for k in range(6):
        t = r.uniform(0, .1); per = r.uniform(.07, .11)
        while t < s - .06: L = .045; o += mix((band(white(L, r), 350, 4200, 1) * bump(L, .012, .007), t, r.uniform(.2, 1)), sec=s); t += per * r.uniform(.7, 1.5)
    return loop(o * gusts(len(o), r, .6), .4)
