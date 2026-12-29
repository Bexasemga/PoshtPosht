# Мастера, кухня, лавка, чайхана: железо, дерево, глина, огонь, масло, чай, метла, брезент, монеты.
from snd import *
from reg import cue
from cues_foley import plank, box, tap, clay, sack
from cues_wheels import rms


# ------------------------------------------------------------------ огонь
def fire(s, r, roar=1.0, pops=9.0, body_=220):
    """Пламя дышит (низ), гудит в трубе и потрескивает: мелкая крошка часто, крупные щелчки редко."""
    n = N(s); b = .6 + .4 * smooth(n, 3.2, r) + .25 * smooth(n, 9, r); low = rms(band(white(s, r), 35, body_, 2) * np.maximum(b, .1)) * .75 * roar; mid = rms(band(white(s, r), 300, 2400, 1) * np.maximum(b, .1) ** 1.6) * .16
    fine = grit(s, r, 95, (.15, .9), 1500, 9000, None, 3.5) * 1.1; big = grit(s, r, pops, (.5, 3.0), 700, 4200, None, 2.2) * 2.6; tail = np.zeros(n)
    for a in r.integers(0, max(1, n - N(.06)), int(pops * s * .5)): L = N(.05); tail[a:a + L] += band(r.standard_normal(L), 900, 6000, 2) * np.exp(-np.arange(L) / N(.009)) * r.uniform(.1, .7) ** 2
    return low + mid + fine + big + tail * 1.4
@cue('fire_forge', 1, loop=True)
def _(r, v):   # горн: пламя плюс дыхание мехов раз в две с половиной секунды
    s = 10.4; n = N(s); t = np.arange(n) / SR; br = np.maximum(0, np.sin(2 * np.pi * t / 2.5)) ** 1.4; air = rms(band(white(s, r), 140, 1500, 2)) * br; return loop(fire(s, r, 1, 12) * (.7 + .6 * br) + air * .34, .4)
@cue('fire_tandir', 1, loop=True)
def _(r, v): s = 9.4; return loop(shape(fire(s, r, 1.1, 7, 190), [(60, 0), (110, 4), (180, 3), (500, 0), (3000, -3), (9000, -8)]), .4)
@cue('fire_coals', 1, loop=True)
def _(r, v): s = 9.4; n = N(s); return loop(fire(s, r, .35, 5) + rms(band(white(s, r), 3500, 11000, 1) * (1 + .5 * smooth(n, 5, r))) * .05, .4)
@cue('fire_wood', 1, loop=True)
def _(r, v): s = 10.4; return loop(fire(s, r, .8, 16), .4)
@cue('fire_pop', 6)
def _(r, v): return unit(grit(.25, r, 26, (.4, 3), 900, 5200, decay(.25, .16), 1.2)) + mix((modal(knock(.2, r, .5, .9), [(r.uniform(900, 1700), .012, 1), (r.uniform(2200, 4200), .008, .8), (r.uniform(300, 520), .02, .5)]), .01, .8), sec=.25)


# ------------------------------------------------------------------ кузнец и железо
def anvil(r, t, bright=1.0): return [(f * r.uniform(.994, 1.006), t * d, g) for f, d, g in ((512, .5, .45), (948, 1, .9), (1287, .8, .7), (1836, .9, 1 * bright), (2475, .7, .85 * bright), (3310, .6, .7 * bright), (4120, .5, .55 * bright), (5480, .35, .4 * bright), (7150, .25, .25 * bright))]
@cue('hammer_iron', 6)
def _(r, v): return mix((unit(modal(knock(.7, r, .55, .5), anvil(r, .34, .7))), 0, .75), (lp(tap(r, 210, 5, .05, 1.6, .3), 1500), 0, .8), (unit(modal(knock(.3, r, .4, .8), body(r, 1500, 7, .4, .03))), 0, .45), (grit(.3, r, 240, (.2, 1), 3000, 10000, decay(.3, .12)), .002, .16))
@cue('hammer_ring', 4)
def _(r, v): return mix((unit(modal(knock(1.1, r, .28, .3), anvil(r, .95, 1.1))), 0, .7), (unit(modal(knock(.9, r, .25, .2), anvil(r, .7, 1))), r.uniform(.11, .15), .28), sec=1.2)
@cue('quench', 3)
def _(r, v):
    s = 1.9; n = N(s); e = env([(0, 0), (.02, 1), (.25, .75), (.9, .3), (s, 0)], s); return rms(band(white(s, r), 1800, 12000, 1)) * e * (.75 + .35 * smooth(n, 24, r)) * .6 + bubbles(s, r, 420, 160, 1500, 1.2, .4, e) * 1.0 + grit(s, r, 700, (.2, 1), 2500, 9000, e) * .5
@cue('tongs', 3)
def _(r, v): return mix((unit(speed(trim(raw('k_metalLatch')), .85)), 0, .6), (unit(modal(knock(.3, r, .4, .4), [(1130, .06, 1), (1790, .05, .8), (2870, .035, .6), (4300, .02, .4)])), .04, .5), sec=.4)
@cue('tin_tap', 6)
def _(r, v):   # жестянщик и чеканщик: тонкий лист
    m = [(f * r.uniform(.95, 1.05), t, g) for f, t, g in ((640, .08, .6), (1180, .09, .9), (1760, .08, 1), (2540, .07, .8), (3680, .05, .6), (5200, .035, .4))]; return unit(modal(knock(.35, r, .35, .4), m)) + mix((lp(plank(r, 260, .03), 1500), 0, .4), sec=.35)


# ------------------------------------------------------------------ дерево
@cue('chisel', 6)
def _(r, v): return mix((unit(modal(knock(.25, r, .9, .3), body(r, 430 * r.uniform(.9, 1.15), 8, .4, .04, .6))), 0, .9), (grit(.2, r, 700, (.3, 1.6), 900, 6000, decay(.2, .06)), .003, .5), (lp(plank(r, 150, .06, 2), 900), 0, .5), sec=.26)
@cue('plane', 4)
def _(r, v):   # рубанок: стружка идёт с мелкой рябью
    s = r.uniform(.45, .65); n = N(s); e = env([(0, 0), (.05, .8), (s * .6, 1), (s - .06, .7), (s, 0)], s); rip = .7 + .3 * np.sin(2 * np.pi * np.cumsum(r.uniform(68, 92) * (1 + .15 * smooth(n, 8, r))) / SR)
    return rms(shape(white(s, r), [(200, -10), (700, 0), (1500, 3), (3200, 2), (7000, -4), (14000, -14)])) * e * rip * .8 + grit(s, r, 420, (.3, 1.8), 900, 5200, e) * .8 + mix((lp(plank(r, 190, .05, 3), 900), s - .07, .35), sec=s)
@cue('sand', 4)
def _(r, v): s = .42; e = bump(s, .1, .06) + .85 * bump(s, .29, .06); return rms(band(white(s, r), 1800, 9000, 1)) * e
@cue('wood_tap', 6)
def _(r, v): return mix((unit(modal(knock(.25, r, 1.0, .25), body(r, 330 * r.uniform(.85, 1.2), 9, .45, .06, .6))), 0, 1), (lp(plank(r, 170, .05, 2), 900), 0, .4), sec=.25)
@cue('cradle', 4)
def _(r, v): return mix((lp(plank(r, 120, .09, 4), 900), 0, .8), (lp(plank(r, 150, .08, 4), 900), .62, .65), (unit(speed(trim(raw(f'k_creak{v%3+1}')), .8)), .16, .2), sec=1.0)
@cue('wood_creak', 5)
def _(r, v): return shelf(unit(speed(trim(raw(f'k_creak{v%3+1}')), r.uniform(.62, .95))), 3000, -6)


# ------------------------------------------------------------------ глина
@cue('potter_wheel', 1, loop=True)
def _(r, v):
    s = 8.4; n = N(s); t = np.arange(n) / SR; w = np.sin(2 * np.pi * 2.25 * t); rum = rms(band(white(s, r), 30, 160, 2) * (1 + .45 * w)) * .7 + (np.sin(2 * np.pi * 45 * t) + .4 * np.sin(2 * np.pi * 90 * t)) * .25 * (1 + .2 * w)
    knockw = modal(sum(knock(s, r, 4, .1, (k + .5) / 2.25 + r.normal(0, .004)) for k in range(int(s * 2.25) - 1)), [(118, .07, 1), (240, .04, .5), (420, .03, .2)]); wet = np.maximum(0, smooth(n, .9, r)); return loop(rum + rms(knockw) * .22 + rms(band(white(s, r), 600, 3800, 1) * wet * (1 + .5 * np.roll(w, 9000))) * .09 + bubbles(s, r, 60, 400, 1600, 1.4, .3, wet) * .7, .4)
@cue('clay_slap', 5)
def _(r, v): s = .32; return mix((lp(tap(r, 130, 4, .05, 5, .5), 900), 0, 1), (band(white(s, r), 300, 3200, 1) * decay(s, .05), 0, .35), (bubbles(s, r, 500, 300, 1400, 1.3, .3, decay(s, .09)), 0, .7), sec=s)
@cue('pot_tap', 5)
def _(r, v): f = r.uniform(430, 640); return unit(modal(knock(.5, r, .6, .2), [(f, .20, 1), (f * 1.83, .13, .7), (f * 2.71, .09, .5), (f * 4.1, .05, .35), (f * .5, .06, .5)]))


# ------------------------------------------------------------------ нож, мясо, доска
@cue('knife_chop', 8)
def _(r, v): return mix((unit(speed(onset(raw('k_chop')), r.uniform(1.0, 1.35))), 0, .55), (unit(modal(knock(.2, r, .8, .3), body(r, 360 * r.uniform(.9, 1.12), 8, .4, .035, .6))), 0, .8), (grit(.12, r, 420, (.4, 2), 800, 4500, decay(.12, .05)), 0, .35), sec=.22)
@cue('cleaver', 6)
def _(r, v): return mix((unit(modal(knock(.4, r, 1.6, .3), body(r, 135 * r.uniform(.92, 1.1), 10, .4, .09, .7))), 0, 1), (unit(speed(onset(raw('k_chop')), r.uniform(.72, .9))), 0, .6), (unit(modal(knock(.3, r, .3, .4), [(2300, .05, 1), (3700, .04, .8), (5600, .03, .5)])), .001, .16), (band(white(.3, r), 300, 2200, 1) * decay(.3, .07), .002, .18), sec=.42)
@cue('knife_sharpen', 5)
def _(r, v): x = trim(raw(f'k_drawKnife{v%3+1}')); y = speed(x, r.uniform(.95, 1.3)); return mix((unit(y), 0, .8), (unit(speed(x, r.uniform(1.2, 1.5))), len(y) / SR * .75, .7))
@cue('dough', 5)
def _(r, v): s = .5; e = bump(s, .12, .07) + .7 * bump(s, .32, .07); return mix((lp(tap(r, 95, 3, .08, 14, .2), 380), .06, .9), (rms(band(white(s, r), 200, 1900, 1)) * e * .3, 0, .6), (sack(r, v, .8) * .3, .05, .2), (bubbles(s, r, 160, 260, 900, 1.3, .2, e), 0, .5), sec=s)
@cue('bread_slap', 5)
def _(r, v):   # лепёшка на горячую стенку: шлепок, гулкая печь, шипение воды с рук
    s = .7; return mix((lp(tap(r, 142, 5, .13, 4, .5, .4), 1100), 0, 1), (band(white(.2, r), 500, 5200, 1) * decay(.2, .035), 0, .6), (rms(band(white(s, r), 3500, 11000, 1)) * env([(0, 0), (.05, .5), (.2, .3), (s, 0)], s), .01, .06), sec=s)
@cue('bread_crunch', 5)
def _(r, v): s = .42; e = env([(0, 0), (.02, 1), (.12, .5), (.2, .9), (.3, .4), (s, 0)], s); return grit(s, r, 700, (.4, 2.6), 700, 5600, e, 1.7) + rms(band(white(s, r), 600, 4000, 1)) * e * .05
@cue('skewer', 6)
def _(r, v): return mix(*[(unit(modal(knock(.35, r, .2, .2), [(f, .10, 1), (f * 1.62, .08, .8), (f * 2.51, .05, .6), (f * 3.4, .03, .4)])), t, g) for f, t, g in zip(r.uniform(1700, 3000, 4), np.cumsum(r.uniform(.0, .07, 4)), (1, .7, .5, .35))], (lp(plank(r, 240, .03), 1400), 0, .3), sec=.5)
@cue('fan', 5)
def _(r, v):   # картонка над углями
    s = .30; e = bump(s, .09, .035) + .7 * bump(s, .2, .03); return rms(band(white(s, r), 70, 650, 1)) * e + mix((lp(tap(r, 240, 5, .03, 3, .8), 2200), .07, .3), (lp(tap(r, 200, 5, .03, 3, .8), 2000), .18, .2), sec=s)


# ------------------------------------------------------------------ масло, казан, вода, чай
def fry(s, r, dense=1.0, wet=1.0): n = N(s); w = 1 + .35 * smooth(n, 2.2, r) + .2 * smooth(n, 11, r); return grit(s, r, 2600 * dense, (.12, .7), 1800, 11000, w, 3) * 1.2 + rms(band(white(s, r), 2600, 13000, 1) * np.maximum(w, .1)) * .16 + bubbles(s, r, 240 * wet, 500, 2600, 1.5, .2) * .5
@cue('sizzle', 1, loop=True)
def _(r, v): return loop(fry(7.4, r), .4)
@cue('sizzle_hard', 1, loop=True)
def _(r, v): return loop(fry(6.4, r, 2.2, 2), .4)
@cue('sizzle_drop', 5)
def _(r, v): s = 1.1; e = env([(0, 0), (.015, 1), (.12, .7), (.5, .22), (s, 0)], s); return fry(s, r, 2.6, 2) * e + mix((lp(tap(r, 160, 3, .03, 4, .4), 700), 0, .15), sec=s)
@cue('drip_hiss', 5)
def _(r, v): s = r.uniform(.35, .7); e = env([(0, 0), (.006, 1), (.06, .6), (s, 0)], s) ; return rms(band(white(s, r), 2800, 12000, 1)) * e * (.7 + .4 * smooth(N(s), 40, r)) + grit(s, r, 500, (.2, 1), 1800, 8000, e) * .8
@cue('boil', 1, loop=True)
def _(r, v): s = 8.4; n = N(s); w = 1 + .5 * smooth(n, 2.5, r); return loop(bubbles(s, r, 85, 130, 620, 1.2, .35, w) * 1.3 + bubbles(s, r, 60, 500, 1500, 1.5, .3, w) * .5 + rms(band(white(s, r), 120, 900, 1) * np.maximum(w, .1)) * .07, .4)
@cue('simmer', 1, loop=True)
def _(r, v):   # самовар: пузыри на дне, пар в кране, потрескивание трубы
    s = 9.4; n = N(s); return loop(bubbles(s, r, 60, 380, 1500, 1.3, .3) * .8 + rms(band(white(s, r), 4200, 11000, 1) * (1 + .3 * smooth(n, 1.6, r))) * .055 + rms(band(white(s, r), 90, 420, 1)) * .06 + grit(s, r, 3, (.5, 2), 1200, 4200) * .7, .4)
KAZAN = [(286, .22, 1), (431, .18, .8), (655, .15, .8), (980, .11, .7), (1490, .08, .55), (2230, .055, .45), (3350, .035, .3)]
@cue('ladle', 6)
def _(r, v):   # капкир по чугуну: скребок и звон
    s = .75; n = N(s); e = env([(0, 0), (.08, .7), (.3, 1), (.42, 0)], s); sc = band(white(s, r), 900, 6500, 1) * e * (1 + .5 * smooth(n, 45, r)); return rms(modal(sc * .3, KAZAN)) * e * .28 + rms(sc) * .10 + mix((unit(modal(knock(.5, r, .5, .3), KAZAN)), r.uniform(.40, .5), .8), (unit(modal(knock(.4, r, .4, .3), KAZAN)), .02, .3), sec=s)
@cue('lid', 3)
def _(r, v): return mix((unit(modal(knock(.8, r, .7, .4), [(f * r.uniform(.97, 1.03), t, g) for f, t, g in KAZAN] + [(4800, .05, .2)])), 0, 1), (unit(modal(knock(.6, r, .5, .3), KAZAN)), .09, .35), (unit(speed(trim(raw('k_metalPot1')), .85)), 0, .3), sec=.9)
@cue('tea_pour', 5)
def _(r, v):   # струйка в пиалу: тон ползёт вверх, пока она наполняется
    s = r.uniform(1.3, 2.0); n = N(s); e = env([(0, 0), (.06, 1), (s - .25, .85), (s - .05, .15), (s, 0)], s); f = np.linspace(r.uniform(750, 900), r.uniform(1500, 1900), n); x = bubbles(s, r, 520, 420, 3200, 1.6, .3, e) + rms(band(white(s, r), 500, 6000, 1)) * e * .10
    return x * .6 + sweep(x, f, 5) * 1.6 + mix(*[(bubbles(.12, r, 40, 900, 2600), s - .13 + i * .0, .4) for i in range(1)], sec=s)
@cue('sip', 4)
def _(r, v): s = r.uniform(.28, .45); n = N(s); e = env([(0, 0), (.05, .7), (s * .7, 1), (s, 0)], s); return sweep(band(white(s, r), 500, 6500, 1), np.linspace(1300, 2500, n), 1.8) * e * (.6 + .5 * np.abs(smooth(n, 45, r))) + bubbles(s, r, 260, 700, 2600, 1.4, .3, e) * .22
@cue('spoon', 4)
def _(r, v): return mix(*[(unit(modal(knock(.3, r, .2, .2), [(f, .12, 1), (f * 1.51, .08, .6), (f * 2.4, .05, .5), (f * 3.3, .03, .3)])), t, g) for f, t, g in zip(r.uniform(2100, 2900, 5), np.cumsum(r.uniform(.09, .16, 5)), r.uniform(.4, 1, 5))], sec=.95)


# ------------------------------------------------------------------ лавка: крупа, орехи, пакеты, весы, деньги
def pour(s, r, rate, ms, lo, hi): e = env([(0, 0), (.06, 1), (s * .65, .8), (s, 0)], s) * (1 + .3 * smooth(N(s), 7, r)); return grit(s, r, rate, ms, lo, hi, e, 1.6) + rms(band(white(s, r), lo, hi, 1)) * e * .05
@cue('nuts_pour', 5)
def _(r, v): return pour(r.uniform(.6, .95), r, 620, (.8, 3.2), 750, 4200)
@cue('grain_pour', 5)
def _(r, v): return pour(r.uniform(.6, .95), r, 3400, (.15, .8), 2200, 9000)
@cue('scoop', 5)
def _(r, v): x = pour(.35, r, 900, (.5, 2.5), 700, 4600); return mix((x, 0, .8), (unit(modal(knock(.2, r, .5, .4), [(900, .04, 1), (1500, .03, .8), (2600, .02, .5)])), .02, .3), (pour(.4, r, 700, (.5, 2.5), 900, 5000), .4, .5), sec=.9)
@cue('bag', 6)
def _(r, v):   # тонкий пакет
    s = r.uniform(.4, .75); n = N(s); e = np.maximum(0, .5 + .9 * smooth(n, 7, r)) * env([(0, 0), (.03, 1), (s - .1, .8), (s, 0)], s); return grit(s, r, 1500, (.12, .9), 2200, 10500, e, 2.6) * 1.1 + rms(band(white(s, r), 2500, 9000, 1)) * e * .05
@cue('scale', 3)
def _(r, v): return mix((lp(plank(r, 200, .04, 2), 1600), 0, .7), (unit(speed(trim(raw('k_metalClick')), .8)), .01, .25), (np.sin(2 * np.pi * 2093 * T(.09)) * env([(0, 0), (.003, 1), (.085, 1), (.09, 0)], .09), .22, .14), sec=.4)
@cue('coins', 6)
def _(r, v):
    if v < 4: h = trim(raw('k_handleCoins2' if v % 2 else 'k_handleCoins')); a = int(r.uniform(0, .35) * len(h)); return speed(fade(h[a:a + N(.45)], .003, .08), r.uniform(.95, 1.2))
    return mix(*[(unit(modal(knock(.4, r, .15, .2), [(f, .16, 1), (f * 1.48, .12, .8), (f * 2.02, .09, .5), (f * .53, .05, .3)])), t, g) for f, t, g in zip(r.uniform(3600, 5600, 4), np.cumsum(r.uniform(.02, .09, 4)), (1, .7, .6, .3))], sec=.5)
@cue('notes', 5)
def _(r, v): return mix(*[(unit(speed(trim(raw(f'k_bookFlip{r.integers(3)+1}')), r.uniform(1.7, 2.4))), t, r.uniform(.5, 1)) for t in np.arange(4) * r.uniform(.09, .13)], sec=.75)
@cue('paper', 4)
def _(r, v): return shelf(speed(trim(raw(('k_bookFlip1', 'k_bookFlip2', 'k_bookFlip3', 'k_bookOpen')[v])), r.uniform(.95, 1.2)), 6000, -3)
@cue('stamp', 2)
def _(r, v): return mix((lp(plank(r, 150, .07, 3), 1300), 0, 1), (unit(trim(raw('k_bookPlace2'))), 0, .5), sec=.4)


# ------------------------------------------------------------------ метла, брезент, жалюзи
@cue('broom', 8)
def _(r, v): s = r.uniform(.42, .62); n = N(s); e = env([(0, 0), (.05, .7), (s * .45, 1), (s, 0)], s) ** 1.3; return rms(shape(white(s, r), [(300, -12), (900, -2), (2200, 2), (5000, 1), (9000, -5), (15000, -14)])) * e * (.8 + .3 * smooth(n, 38, r)) + grit(s, r, 900, (.2, 1.4), 1200, 7500, e) * .55
@cue('tarp', 4)
def _(r, v): s = 1.4; n = N(s); e = env([(0, 0), (.1, .6), (.5, 1), (.9, .5), (s, 0)], s) * (.75 + .5 * smooth(n, 8, r)); return mix((rms(shape(white(s, r), [(80, 0), (300, 2), (900, 0), (2500, -4), (6000, -10), (12000, -20)])) * e, 0, .55), *[(unit(speed(trim(raw(f'k_cloth{i%4+1}')), r.uniform(.55, .75))), t, .6) for i, t in enumerate((.02, .3, .62, .95))], (lp(tap(r, 70, 4, .1, 8, .4), 500), .98, .6), sec=s)
@cue('shutter', 3)
def _(r, v):   # рольставни: ламели щёлкают по направляющим, конец — удар
    s = 1.7; o = np.zeros(N(s)); t = .02; k = 0
    while t < 1.35: o += mix((unit(modal(knock(.14, r, .7, .5), [(f * r.uniform(.95, 1.05), d, g) for f, d, g in ((230, .05, 1), (410, .05, .9), (760, .04, .8), (1320, .03, .6), (2300, .02, .4))])), t, r.uniform(.25, .5) * (1 + .4 * (k % 2))), sec=s); t += .052 + .03 * abs(t - .7) * r.uniform(.8, 1.2); k += 1
    return o + mix((box(r, .7), 1.4, .9), (unit(modal(knock(.3, r, 3, .4), [(96, .1, 1), (180, .08, .8), (330, .06, .6)])), 1.4, .9), sec=s) + rms(band(white(s, r), 150, 1500, 1)) * env([(0, 0), (.1, .045), (1.3, .045), (1.45, 0)], s)
@cue('rope', 5)
def _(r, v): s = r.uniform(.3, .5); n = N(s); f = r.uniform(75, 130) * (1 + .35 * np.sin(np.pi * T(s) / s) + .1 * smooth(n, 20, r)); p = np.maximum(0, np.sin(2 * np.pi * np.cumsum(f) / SR)) ** 7; return modal(p * np.sin(np.pi * T(s) / s), [(310, .04, 1), (560, .035, .8), (940, .025, .5), (1600, .015, .3)]) + rms(band(white(s, r), 400, 2600, 1)) * np.sin(np.pi * T(s) / s) * .012


# ------------------------------------------------------------------ чайхана и двор: нарды, мяч
@cue('dice', 5)
def _(r, v):
    p = []; t = 0.0
    for k in range(7): p.append((unit(modal(knock(.09, r, .3, .3), [(f * r.uniform(.9, 1.1), d, g) for f, d, g in ((1450, .012, 1), (2380, .010, .9), (3900, .007, .6))])), t, .9 ** k * r.uniform(.4, 1))); p.append((lp(plank(r, 380, .03, 1), 2600), t, .35 * .85 ** k)); t += r.uniform(.03, .085) * (1.05 if k < 4 else .7)
    return mix(*p, sec=.7)
@cue('checker', 6)
def _(r, v): return mix((unit(modal(knock(.2, r, .45, .3), [(720, .03, 1), (1240, .022, .9), (2050, .015, .7), (3300, .010, .4)])), 0, .9), (lp(plank(r, 260 * r.uniform(.9, 1.1), .06, 1.5), 1800), 0, .7), sec=.22)
@cue('ball_kick', 5)
def _(r, v): return mix((unit(modal(knock(.3, r, 5, .15), [(118 * r.uniform(.93, 1.07), .10, 1.2), (205, .06, .7), (415, .05, .4)])), 0, 1), (band(white(.1, r), 700, 4200, 1) * decay(.1, .02), 0, .35), sec=.32)
@cue('ball_bounce', 5)
def _(r, v): return mix((unit(modal(knock(.3, r, 3.5, .1), [(168 * r.uniform(.93, 1.07), .09, 1), (338, .07, .6), (720, .05, .3), (1280, .03, .15)])), 0, 1), (band(white(.06, r), 900, 4000, 1) * decay(.06, .012), 0, .15), sec=.3)
