# Всё, что катится: тачка, ишак, микровэн, маршрутка, грузовик, мопед, гудки.
from snd import *
from snd import _p, _d, C
from reg import cue
from cues_foley import plank, box, tap, unit


# ------------------------------------------------------------------ тачка
def deck(s, r, amount=1.0):
    """Гудит деревянный кузов: его трясёт неровностями."""
    n = N(s); f = band(white(s, r), 18, 300, 2) * (1 + .7 * smooth(n, 5, r)) + grit(s, r, 26, (1, 5), 120, 900) * 1.4; return modal(f, [(62, .10, 1.2), (118, .09, 1), (173, .08, .8), (241, .06, .7), (356, .05, .5), (512, .04, .35), (760, .03, .22), (1120, .02, .12)]) * amount
def rolling(r, a=.25, b=6.6): x = calm(raw('fs193598_cart_rolling', a, b)); return x / np.sqrt((x ** 2).mean())
def rms(x): return x / (np.sqrt((x ** 2).mean()) + 1e-12)
@cue('cart_tile', 1, loop=True)
def _(r, v): x = rolling(r); s = len(x) / SR; return loop(shelf(hp(x, 60), 4500, -5) * .8 + rms(deck(s, r))[:len(x)] * .62 + rms(grit(s, r, 300, (.2, 1), 1800, 7000))[:len(x)] * .10, .7)
@cue('cart_asphalt', 1, loop=True)
def _(r, v): x = rolling(r); s = len(x) / SR; return loop(lp(x, 2600) * .7 + rms(band(white(s, r), 260, 2400, 2) * (1 + .4 * smooth(N(s), 9, r)))[:len(x)] * .40 + rms(deck(s, r))[:len(x)] * .55 + rms(grit(s, r, 700, (.2, 1.2), 900, 5000))[:len(x)] * .22, .7)
@cue('cart_dirt', 1, loop=True)
def _(r, v): x = rolling(r); s = len(x) / SR; n = len(x); return loop(lp(x, 700) * .7 + rms(deck(s, r))[:n] * .45 + rms(grit(s, r, 900, (.6, 3), 380, 2800, 1 + .7 * smooth(N(s), 3, r)))[:n] * .42, .7)
@cue('cart_snow', 1, loop=True)
def _(r, v): s = 6.3; n = N(s); w = 1 + .8 * smooth(n, 6, r); return loop(rms(grit(s, r, 3000, (.25, 1.2), 900, 5600, w, 2.4)) * .6 + rms(band(white(s, r), 500, 2200, 2) * w ** 2) * .4 + rms(lp(deck(s, r), 300)) * .3, .6)
@cue('cart_joint', 8)
def _(r, v): g = r.uniform(.018, .034); return mix((unit(modal(knock(.2, r, 1.1, .3), [(88, .06, 1), (143, .06, .9), (236, .05, .8), (410, .035, .6), (690, .025, .4), (1240, .015, .3), (2150, .01, .2)])), 0, 1), (tap(r, 520, 6, .02, .8, .4), g, .5), (plank(r, 200, .04), g, .3), sec=.24)
@cue('cart_knock', 6)
def _(r, v): return mix((box(r, .72), 0, .9), (unit(modal(knock(.4, r, 4, .15), [(54, .16, 1.2), (83, .13, 1), (131, .10, .8), (214, .07, .5)])), 0, 1.2), (plank(r, 165, .08), .02, .5), (unit(speed(trim(raw(f'k_metalClick')), r.uniform(.7, .9))), .03, .12), sec=.5)
@cue('cart_creak', 8)
def _(r, v):
    if v % 2 == 0: return shelf(unit(speed(trim(raw(f'k_creak{v//2%3+1}')), r.uniform(.72, 1.1))), 3500, -5)
    s = r.uniform(.16, .30); n = N(s); f = r.uniform(420, 640) * (1 + .22 * np.sin(np.pi * T(s) / s) + .03 * smooth(n, 40, r)); ph = np.cumsum(f) / SR; p = np.maximum(0, np.sin(2 * np.pi * ph)) ** 9 * (1 + .3 * smooth(n, 120, r))      # сухая ось: рывки трения
    return modal(p * np.sin(np.pi * T(s) / s) ** .7, [(1180, .03, 1), (1930, .025, .8), (2870, .02, .55), (640, .03, .6), (4100, .012, .2)]) + band(white(s, r), 1500, 4000) * np.sin(np.pi * T(s) / s) * .02
@cue('cart_down', 5)
def _(r, v): return mix((plank(r, 140, .09, 2), 0, 1), (box(r, .95), 0, .6), (plank(r, 155, .08, 2), r.uniform(.03, .08), .75), (unit(speed(trim(raw('k_metalLatch')), .7)), .015, .12), sec=.42)
@cue('cart_grab', 5)
def _(r, v): return mix((unit(speed(trim(raw(f'k_handleSmallLeather{"2" if v%2 else ""}')), .9)), 0, .6), (lp(plank(r, 320, .03, 1.5), 2800), .05, .45), (unit(speed(trim(raw(f'k_creak{v%3+1}')), 1.15)), .08, .14), sec=.36)
@cue('cart_break', 3)
def _(r, v): return mix((unit(speed(trim(raw('k_doorClose_3')), .82)), 0, .7), (box(r, .8), .01, .8), (plank(r, 120, .12, 2), .05, .8), (unit(trim(raw(f'k_creak{v+1}'))), .1, .3), (plank(r, 300, .05), .16, .35), sec=.7)
@cue('cart_tip', 3)
def _(r, v): return mix((box(r, .62), 0, 1), (unit(speed(trim(raw('k_doorClose_1')), .6)), .02, .6), (plank(r, 90, .18, 3), 0, 1), *[(plank(r, r.uniform(130, 380), .07), t, r.uniform(.2, .6)) for t in .08 + np.cumsum(r.exponential(.07, 9))], (unit(speed(trim(raw('k_metalPot2')), .7)), .06, .16), sec=1.2)


# ------------------------------------------------------------------ ишак
def hoof(r, f, t, soft=0.0):
    a = unit(modal(knock(.2, r, .8 + soft * 2, .35), body(r, f * r.uniform(.9, 1.12), 8, .35, t, .55))); return lp(a, 3200 - 2200 * soft) if soft else a
@cue('hoof_tile', 8)
def _(r, v): return mix((hoof(r, 720, .035), 0, 1), (hoof(r, 1050, .022), r.uniform(.012, .03), .6), (lp(tap(r, 120, 3, .05, 4, .2), 400), 0, .5), sec=.24)
@cue('hoof_stone', 8)
def _(r, v): return mix((hoof(r, 610, .028), 0, 1), (hoof(r, 880, .018), r.uniform(.014, .03), .5), (grit(.12, r, 500, (.3, 1.4), 1200, 6000, decay(.12, .07)), 0, .22), (lp(tap(r, 110, 3, .05, 4, .2), 380), 0, .6), sec=.24)
@cue('hoof_dirt', 8)
def _(r, v): return mix((hoof(r, 260, .03, .8), 0, .9), (lp(tap(r, 88, 4, .07, 8, .2, .3), 320), 0, 1), (grit(.18, r, 900, (.6, 2.6), 400, 3000, decay(.18, .11)), .004, .35), sec=.28)
@cue('hoof_snow', 6)
def _(r, v): s = .3; e = bump(s, .05, .035) + .4 * bump(s, .15, .04); return grit(s, r, 3200, (.25, 1.3), 700, 5400, e, 2.4) * .7 + mix((lp(tap(r, 82, 4, .07, 9, .1, .3), 260), 0, .9), sec=s)
@cue('bell', 6)
def _(r, v):   # колокольчик на сбруе: литая латунь, неровный ряд мод
    f = (1480, 1660, 1870, 2110, 1570, 1980)[v]; m = [(f, .7, 1), (f * 2.76, .32, .7), (f * 5.2, .14, .35), (f * 1.51, .4, .4), (f * 1.004, .65, .5), (f * 3.9, .2, .3)]; return modal(knock(.9, r, .25, .2) + knock(.9, r, .25, .2, r.uniform(.05, .11)) * r.uniform(.2, .5), m)
@cue('snort', 4)
def _(r, v):   # фырканье: губы хлопают в потоке воздуха
    s = r.uniform(.5, .75); n = N(s); e = env([(0, 0), (.04, 1), (s * .5, .7), (s, 0)], s); f = np.linspace(31, 19, n) * (1 + .15 * smooth(n, 12, r)); fl = np.maximum(0, np.sin(2 * np.pi * np.cumsum(f) / SR)) ** 2
    x = white(s, r); return sweep(band(x, 160, 5200, 2), np.linspace(900, 480, n), .8) * e * (.25 + fl) + band(x, 300, 1400) * e * fl * .5
def ass_voice(r, parts):
    """Рёв ишака теми же связками, но с длинным трактом: вдох — визг, выдох — хрип."""
    s = sum(p[0] for p in parts) + .1; n = N(s); f0 = np.zeros(n); av = np.zeros(n); ah = np.zeros(n); rd = np.zeros(n); F = np.zeros((4, n)); t = 0
    for d, a, b, voice, air, press, fr in parts:
        i, j = N(t) if t else 0, N(t + d); k = np.linspace(0, 1, j - i); f0[i:j] = a + (b - a) * k ** .8; e = np.minimum(1, np.minimum(k * d / .05, (1 - k) * d / .06)); av[i:j] = voice * e; ah[i:j] = air * e; rd[i:j] = press; F[:, i:j] = np.array(fr)[:, None]; t += d
    f0[f0 == 0] = 300; F[F == 0] = 800; rd[rd == 0] = 1; q = np.hanning(1201); q /= q.sum(); F = np.stack([np.convolve(np.pad(f, 600, 'edge'), q, 'valid') for f in F]); f0 = f0 * (1 + .05 * smooth(n, 9, r) + .03 * smooth(n, 31, r))
    o = np.zeros(n); C.glottis(n, _p(arr(f0)), _p(arr(rd)), _p(arr(av)), _p(arr(ah)), _d(.95), _d(SR), _p(o))
    for i, bw in enumerate((130, 170, 240, 320)): o = arr(o); C.reson(_p(o), n, _p(arr(F[i])), _p(full(bw, n)), _d(SR))
    return shape(o, [(100, -14), (300, -4), (600, 4), (1400, 16), (2600, 20), (5000, 14), (9000, 4)])
@cue('bray', 3)
def _(r, v):
    IN, OUT = (520, 1500, 2300, 3300), (640, 1150, 2050, 2900); p = [(.20, 420, 520, .3, .8, .8, IN)]
    for i in range((3, 4, 3)[v]): k = 1 - .10 * i; p += [(r.uniform(.42, .55), 610 * k * r.uniform(.95, 1.06), 720 * k, .45, 1.0, .55, IN), (r.uniform(.50, .66), 330 * k * r.uniform(.94, 1.05), 255 * k, 1.0, .5, .34, OUT)]
    return ass_voice(r, p + [(.35, 210, 150, .7, .6, .6, (520, 1050, 1900, 2800))])
@cue('munch', 5)
def _(r, v): s = .34; e = bump(s, .06, .03) + .8 * bump(s, .2, .035); return grit(s, r, 620, (.5, 2.4), 500, 4200, e, 1.5) + bubbles(s, r, 200, 400, 1400, 1.5, .2, e) * .5 + mix((lp(plank(r, 260, .02, 2), 1200), .05, .3), (lp(plank(r, 240, .02, 2), 1100), .19, .25), sec=s)


# ------------------------------------------------------------------ моторы: вспышки цилиндров через выхлоп, впуск и железо
def engine(r, rpm, cyl=3, load=1.0, cycles=24, diesel=0.0, two=False, pipe=(68, 131, 204, 322, 471), muffle=750, rough=.06):
    """Петля из целого числа рабочих циклов: не щёлкает и не плывёт. diesel — жёсткий стук вспышек."""
    per = (60 if two else 120) / rpm; extra = 2; n = int(per * SR) * (cycles + extra); per = n / SR / (cycles + extra); s = n / SR; own = 1 + r.uniform(-1, 1, cyl) * .13; ex = np.zeros(n + 6000); kn = np.zeros(n + 6000); L = int(SR * .012); u = np.arange(L) / SR
    for c in range(cycles + extra):
        for k in range(cyl):
            at = int((c + k / cyl + r.normal(0, .0022)) * per * SR); at = max(0, at); a = own[k] * (1 + r.normal(0, rough)); w = .0011 + .0006 * (1 - load); p = np.where(u < w, np.sin(np.pi * u / w / 2), np.exp(-(u - w) / (.0021 + .001 * (1 - load)))) - .42 * np.exp(-((u - .0062) / .0021) ** 2)
            ex[at:at + L] += p * a; h = int(SR * .0035); kn[at:at + h] += r.standard_normal(h) * np.exp(-np.arange(h) / (SR * .0009)) * a * (1 + r.normal(0, .2))
    ex, kn = ex[:n], kn[:n]; ps = [(f * r.uniform(.98, 1.02), .035, g) for f, g in zip(pipe, (1, .8, .6, .4, .25))]; out = rms(lp(modal(ex, ps), muffle * (1.0 + .9 * load))) * .8 + rms(lp(ex, 900 + 1500 * load)) * (.28 + .3 * load)
    gate = follow(ex, .0006, .006); gate = gate / gate.max(); breath = rms(band(r.standard_normal(n), 240, 1500, 2) * (gate ** 1.5 + .08)) * (.10 + .16 * load)
    tick = np.zeros(n); m = int((cycles + extra) * cyl * 2)
    for i in range(m): a = int((i + .3 + r.normal(0, .02)) * n / m); tick[min(a, n - 1)] += r.uniform(.5, 1)
    met = rms(modal(tick, [(2150, .006, 1), (3320, .005, .9), (4650, .004, .6), (6100, .003, .4)])) * .055; bl = rms(modal(kn, [(820, .007, 1), (1370, .006, .9), (1980, .005, .8), (2760, .004, .6)])) * (.05 + .09 * load + .42 * diesel)
    f = rpm / 60; ph = 2 * np.pi * np.arange(n) / n * round(f * s * 11.6); whine = (np.sin(ph) + .5 * np.sin(2 * ph)) * .012 * (rpm / 3000)
    x = out + breath + met + bl + whine; k = int(per * SR) * extra; m = n - k; w = np.linspace(0, 1, k); o = x[:m].copy(); o[:k] = x[:k] * np.sqrt(w) + x[m:] * np.sqrt(1 - w); return o
@cue('van_idle', 1, loop=True)
def _(r, v): return engine(r, 880, 3, .15, 22, rough=.12)
@cue('van_low', 1, loop=True)
def _(r, v): return engine(r, 1750, 3, .75, 40)
@cue('van_mid', 1, loop=True)
def _(r, v): return engine(r, 2900, 3, .9, 60)
@cue('van_high', 1, loop=True)
def _(r, v): return engine(r, 4400, 3, 1.0, 84)
@cue('van_off', 1, loop=True)
def _(r, v): return engine(r, 2600, 3, .1, 50, rough=.16)
@cue('bus_idle', 1, loop=True)
def _(r, v): return engine(r, 720, 4, .25, 20, .7, pipe=(52, 98, 165, 260, 390), muffle=600, rough=.10)
@cue('bus_drive', 1, loop=True)
def _(r, v): return engine(r, 1650, 4, .8, 40, .55, pipe=(55, 104, 172, 270, 410), muffle=720)
@cue('truck_idle', 1, loop=True)
def _(r, v): return engine(r, 620, 6, .3, 18, .9, pipe=(38, 74, 122, 190, 300), muffle=520, rough=.10)
@cue('truck_drive', 1, loop=True)
def _(r, v): return engine(r, 1400, 6, .9, 34, .7, pipe=(41, 80, 131, 205, 320), muffle=640)
@cue('moped', 1, loop=True)
def _(r, v): return engine(r, 4200, 1, .8, 120, 0, True, pipe=(210, 390, 640, 980, 1500), muffle=2600, rough=.10)
@cue('van_start', 1)
def _(r, v):   # стартёр крутит, мотор подхватывает
    s = 1.9; n = N(s); f = np.interp(T(s), [0, .1, .75, .8], [6, 9.5, 11, 0]); ph = 2 * np.pi * np.cumsum(f) / SR; g = env([(0, 0), (.03, 1), (.74, 1), (.80, 0)], s); w = np.sin(ph * 1); st = (band(white(s, r), 350, 2600, 2) * .35 + np.sin(ph * 38) * .3 + np.sin(ph * 57) * .22) * g * (.55 + .45 * w)
    a = engine(r, 1500, 3, .6, 30, rough=.2); k = np.interp(np.arange(N(1.3)) / SR, [0, .18, .45, 1.3], [.45, 1.15, .95, .62]); b = speed(np.tile(a, 3), k)[:N(1.15)] * env([(0, 0), (.05, 1.1), (.4, .9), (1.15, 0)], 1.15); return rms(st) * .5 * (np.abs(st) > 0) + mix((rms(b) * .8, .74), sec=s)
@cue('van_stop', 1)
def _(r, v): a = engine(r, 880, 3, .1, 22, rough=.2); b = speed(np.tile(a, 2), np.linspace(1, .28, N(.8)))[:N(.75)] * env([(0, 1), (.45, .7), (.75, 0)], .75); return mix((rms(b) * .7, 0), (unit(lp(trim(raw('k_doorClose_4')), 700)) * .6, .55), sec=1.0)
@cue('van_door_open', 2)
def _(r, v): return mix((unit(trim(raw(f'k_doorOpen_{v+1}'))), 0, .8), (unit(speed(trim(raw('k_metalLatch')), .8)), .02, .35), (unit(speed(trim(raw('k_creak3')), .7)), .16, .12), sec=.9)
@cue('van_door_close', 3)
def _(r, v): return mix((unit(speed(trim(raw(f'k_doorClose_{(1,3,4)[v]}')), .88)), 0, .9), (unit(modal(knock(.4, r, 3, .3), [(71, .12, 1.2), (118, .10, 1), (204, .07, .7), (340, .05, .5), (610, .03, .3)])), .16 if v == 0 else .01, .9), (unit(speed(trim(raw('k_metalLatch')), .75)), .17 if v == 0 else .02, .3), sec=.7)
@cue('van_shift', 4)
def _(r, v): return mix((unit(speed(trim(raw('k_metalClick')), r.uniform(.62, .8))), 0, .5), (lp(plank(r, 210, .03, 2), 1500), .02, .7), (lp(plank(r, 170, .04, 3), 900), .11, .8), sec=.3)
@cue('van_hit', 5)
def _(r, v):   # удар кузовом: жесть гнётся и гудит
    m = [(f * r.uniform(.94, 1.07), t, g) for f, t, g in ((58, .14, 1.3), (97, .16, 1), (164, .18, .8), (238, .2, .7), (347, .17, .5), (520, .14, .4), (790, .1, .3), (1260, .07, .22), (1980, .05, .15))]; return mix((unit(modal(knock(.8, r, 2.4, .8), m)), 0, 1), (unit(speed(trim(raw('k_metalPot3')), .55)), .004, .28), (grit(.5, r, 200, (.4, 2.4), 1200, 6000, decay(.5, .2)), .01, .3), (box(r, .7), 0, .5), sec=.9)
@cue('van_thump', 5)
def _(r, v): return mix((unit(modal(knock(.35, r, 7, .1), [(47, .12, 1.4), (76, .10, 1), (125, .07, .6), (210, .05, .3)])), 0, 1), (plank(r, 260, .03), .03, .18), (unit(speed(trim(raw('k_metalClick')), .7)), .04, .06), sec=.4)
@cue('tyre_roll', 1, loop=True)
def _(r, v): s = 5.2; n = N(s); return loop(rms(shape(white(s, r), [(60, -6), (180, 0), (420, 2), (900, 5), (1400, 1), (3000, -9), (8000, -22)]) * (1 + .16 * smooth(n, 14, r))) + rms(grit(s, r, 500, (.2, 1), 1500, 6000)) * .10, .6)
@cue('tyre_wet', 1, loop=True)
def _(r, v): s = 5.2; n = N(s); return loop(rms(shape(white(s, r), [(200, -14), (700, -6), (2000, 0), (5000, 2), (9000, -1), (14000, -8)]) * (1 + .22 * smooth(n, 11, r))) + rms(bubbles(s, r, 900, 500, 3200)) * .30, .6)
@cue('tyre_squeal', 1, loop=True)
def _(r, v):   # визг резины: рывки сцепления, две шины вразнобой
    s = 3.4; n = N(s); o = np.zeros(n)
    for f0, g in ((880, 1), (1015, .7)): f = f0 * (1 + .035 * smooth(n, 7, r) + .012 * smooth(n, 60, r)); ph = 2 * np.pi * np.cumsum(f) / SR; o += g * (np.sin(ph) + .55 * np.sin(2 * ph + .4) + .35 * np.sin(3 * ph + 1) + .2 * np.sin(4 * ph)) * (1 + .35 * smooth(n, 30, r))
    return loop(rms(o) * .7 + rms(band(white(s, r), 700, 4200, 2) * (1 + .5 * smooth(n, 40, r))) * .5, .5)
@cue('van_wind', 1, loop=True)
def _(r, v): s = 5.0; n = N(s); return loop(rms(sweep(shape(white(s, r), [(60, 0), (300, -3), (1000, -10), (4000, -24)]), 420 * 2 ** (.5 * smooth(n, .8, r)), .6, 0)) * (1 + .25 * smooth(n, 1.5, r)), .6)
@cue('blinker', 2)
def _(r, v): return mix((unit(speed(trim(raw('k_metalClick'))[:N(.06)], 1.5 if v else 1.25)), 0, 1), (lp(plank(r, 900 if v else 760, .012, .5), 5000), 0, .5), sec=.09)
def horn(r, fs, s, bright=1.0, wob=0.0):
    """Мембранный сигнал: резкая волна через рупор; пара нот чуть расстроена."""
    n = N(s); o = np.zeros(n); e = env([(0, 0), (.012, 1), (s - .05, .96), (s, 0)], s); start = 1 - .05 * np.exp(-T(s) / .018)
    for f in fs: ph = np.cumsum(f * start * (1 + .0012 * smooth(n, 25, r) + wob * np.sin(2 * np.pi * 6 * T(s)))) / SR + r.random(); o += np.tanh(3.2 * np.sin(2 * np.pi * ph) + 1.1 * np.sin(4 * np.pi * ph + .7))
    return shape(o * e, [(200, -8), (450, 0), (1200, 4 * bright), (2300, 9 * bright), (3400, 5 * bright), (6000, -8), (12000, -24)])
@cue('horn_van', 3)
def _(r, v): f = (415, 502); return mix(*((horn(r, f, .17), 0), (horn(r, f, .34), .25))) if v == 0 else horn(r, f, .52) if v == 1 else mix((horn(r, f, .12), 0), (horn(r, f, .14), .19))
@cue('horn_bus', 3)
def _(r, v): f = (305, 384); return horn(r, f, (.55, .3, .85)[v], .8)
@cue('horn_car', 4)
def _(r, v): f = ((440, 554), (392, 466), (510, 638), (349, 440))[v]; return horn(r, f, (.28, .5, .2, .7)[v], .9)
@cue('horn_truck', 2)
def _(r, v): return horn(r, (165, 208, 247), (.9, .5)[v], .5)
@cue('air_brake', 3)
def _(r, v): s = r.uniform(.5, .9); return shape(white(s, r), [(300, -20), (1500, -4), (4000, 0), (9000, -2), (16000, -10)]) * env([(0, 0), (.008, 1), (.06, .8), (s * .7, .25), (s, 0)], s) + mix((lp(plank(r, 190, .04, 2), 1800), 0, .6), sec=s)
@cue('brake_squeak', 3)
def _(r, v): s = .55; n = N(s); f = r.uniform(1900, 2600) * (1 - .06 * T(s) / s + .006 * smooth(n, 30, r)); ph = 2 * np.pi * np.cumsum(f) / SR; return (np.sin(ph) + .4 * np.sin(2 * ph) + .15 * np.sin(3 * ph)) * env([(0, 0), (.12, .6), (.4, 1), (.55, 0)], s) * (1 + .3 * smooth(n, 45, r)) + band(white(s, r), 1500, 5000) * .05
@cue('reverse_beep', 1)
def _(r, v): t = T(.42); return (np.sin(2 * np.pi * 1250 * t) + .35 * np.sin(2 * np.pi * 3750 * t)) * env([(0, 0), (.004, 1), (.40, 1), (.42, 0)], .42)


# ------------------------------------------------------------------ рывок и мелочи салона
@cue('whoosh', 4)
def _(r, v): s = r.uniform(.42, .64); n = N(s); k = np.linspace(0, 1, n); return mix((unit(sweep(white(s, r), 260 + 2500 * np.sin(np.pi * k) ** 1.6, .9)) * env([(0, 0), (s * .38, 1), (s, 0)], s), 0, 1), (lp(white(s, r), 190) * env([(0, 0), (s * .3, 1), (s, 0)], s), 0, .8))
@cue('wiper', 4)
def _(r, v):   # один взмах щётки: резина по стеклу, моторчик, стук на краю
    s = .62; n = N(s); e = env([(0, 0), (.05, 1), (.5, .8), (.59, .12), (s, 0)], s); t = T(s)
    rub = shape(white(s, r), [(200, -14), (800, 0), (2200, -3), (5200, -16)]) * (1 + .5 * smooth(n, 38, r)); m = lp(sum(np.sin(2 * np.pi * 96 * k * t + k) / k for k in (1, 2, 3, 5)), 800)
    f = r.uniform(620, 900) * (1 + .22 * t / s); q = np.maximum(0, np.sin(2 * np.pi * np.cumsum(f) / SR)) ** 7 * bump(s, .47, .05) * r.uniform(.05, .3)
    return mix((unit(rub) * e, 0, .75), (unit(m) * e, 0, .28), (q, 0, 1), (lp(plank(r, 190, .035, 1.4), 1000), .55, .4))
@cue('cabin_click', 4)
def _(r, v): return mix((unit(speed(trim(raw('k_metalClick'))[:N(.05)], r.uniform(1.5, 1.95))), 0, .45), (lp(plank(r, r.uniform(820, 1300), .009, .5), 6000), 0, .7), (lp(plank(r, r.uniform(640, 900), .012, .5), 4200), .038, .35), sec=.09)
