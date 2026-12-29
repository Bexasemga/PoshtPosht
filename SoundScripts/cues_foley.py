# Шаги, одежда, руки, груз. Основа живая: шаги и ткань Kenney, ящик, мешок, глина и арбуз с Freesound; окраска поверхности — синтез.
from snd import *
from reg import cue


# ------------------------------------------------------------------ шаги
def sole(r, k=1.0, cut=None):
    """Живой шаг: глухое тело подошвы."""
    x = unit(trim(raw(f'k_footstep{r.integers(10):02d}'))); x = speed(x, k * r.uniform(.9, 1.14)); return lp(x, cut) if cut else x
def step(r, heel, toe=None, skin=None, soft=.6, gap=None, sec=.36):
    """Пятка, перекат, носок; skin(огибающая) — трение подошвы о поверхность."""
    g = gap or r.uniform(.062, .095); press = env([(0, 0), (.006, 1), (g, .45), (g + .02, .8), (g + .11, 0)], sec) * r.uniform(.85, 1.1)
    p = [(sole(r), 0, soft), (heel, .001, 1.0)]
    if toe is not None: p.append((toe, g, r.uniform(.38, .62)))
    if skin is not None: p.append((skin(press), 0, 1.0))
    return mix(*p, sec=sec)
def tap(r, f, n=7, t=.022, ms=.45, gr=.5, sec=.12, tilt=.7): return unit(modal(knock(sec, r, ms * r.uniform(.8, 1.3), gr), body(r, f * r.uniform(.88, 1.14), n, .4, t, tilt)))

@cue('step_tile', 8)
def _(r, v): return step(r, tap(r, 980) * .62 + lp(tap(r, 260, 4, .03, 1.5, .2), 900) * .5, tap(r, 1250, 6, .016) * .8, lambda e: grit(.36, r, 260, (.2, .9), 2200, 9000, e) * .22, .75)
@cue('step_stone', 8)
def _(r, v): return step(r, tap(r, 620, 6, .014, .9, .9) * .5, tap(r, 760, 5, .012, .8, .9) * .7, lambda e: grit(.36, r, 900, (.2, 1.2), 1100, 7500, e) * .30 + band(white(.36, r), 500, 3200) * e * .035, .85)
@cue('step_dirt', 8)
def _(r, v): return step(r, lp(tap(r, 210, 4, .03, 3, .4), 700) * .5, None, lambda e: grit(.36, r, 1100, (.5, 2.6), 420, 3600, e) * .34 + band(white(.36, r), 250, 1500) * e * .06, .95)
@cue('step_gravel', 6)
def _(r, v): return step(r, tap(r, 700, 5, .012, .8, 1) * .25, None, lambda e: grit(.4, r, 1500, (.8, 4.5), 700, 5200, np.interp(np.linspace(0, .4, N(.4)), np.linspace(0, .36, len(e)), e), 2.6)[:N(.36)] * .55, .6)
@cue('step_grass', 6)
def _(r, v):
    def skin(e): w = band(white(.36, r), 1800, 9000, 2) * follow(np.abs(smooth(N(.36), 90, r)), .001, .01) * np.convolve(e, np.hanning(1200) / 600, 'same'); return w * .16 + grit(.36, r, 240, (.3, 1.4), 1500, 7000, e) * .16
    return shelf(step(r, lp(tap(r, 150, 3, .04, 4, .2), 420) * .4, None, skin, .62), 6000, -7)
@cue('step_wood', 8)
def _(r, v):
    m = body(r, 128 * r.uniform(.85, 1.2), 10, .45, .16, .8); h = unit(modal(knock(.34, r, 1.6, .25), m)); t = unit(modal(knock(.3, r, 1.3, .3), m))
    x = step(r, mix((h, 0, .95), (tap(r, 900, 5, .02), 0, .22)), t, lambda e: grit(.36, r, 90, (.3, 1), 1500, 6000, e) * .10, .55)
    return mix((x,), (unit(speed(trim(raw(f'k_creak{r.integers(3)+1}')), r.uniform(.8, 1.3))), .05, .10)) if v % 3 == 2 else x
@cue('step_metal', 6)
def _(r, v): m = body(r, 240 * r.uniform(.85, 1.2), 16, .5, .30, .45, 1.1); return step(r, unit(modal(knock(.42, r, .7, .5), m)) * .6, unit(modal(knock(.34, r, .6, .5), m)), None, .7, sec=.5)
@cue('step_carpet', 6)
def _(r, v): c = trim(raw(f'k_cloth{r.integers(4)+1}')); return step(r, lp(tap(r, 120, 3, .04, 5, .1), 300) * .4, None, None, 1.0) + mix((unit(speed(c, r.uniform(1, 1.5))), .01, .16), sec=.36)
@cue('step_snow', 8)
def _(r, v):   # снег: сжатие слоёв — скрипучие толчки, потом осыпание
    s = .40; e = bump(s, .075, .048) + .62 * bump(s, .215, .05); f = r.uniform(170, 260); q = np.sin(2 * np.pi * np.cumsum(f * (1 + .5 * T(s) / s) * (1 + .12 * smooth(N(s), 40, r))) / SR); st = np.maximum(q, 0) ** 5
    return grit(s, r, 3600, (.25, 1.3), 900, 6800, e, 2.4) * .8 + band(white(s, r), 700, 2600) * st * e * .55 + band(white(s, r), 2500, 9000) * e * .06 + mix((sole(r, .85, 420), 0, .35), sec=s)
@cue('step_slush', 6)
def _(r, v): s = .38; e = bump(s, .06, .045) + .5 * bump(s, .2, .05); return bubbles(s, r, 900, 260, 1900, 1.4, .3, e) * .8 + band(white(s, r), 300, 2600) * e * .22 + grit(s, r, 500, (.6, 3), 500, 2600, e) * .4 + mix((sole(r, .9, 500), 0, .5), sec=s)
@cue('step_leaves', 8)
def _(r, v):   # сухая листва: живой шорох мешка, быстрее и ярче
    a = float(r.choice((.6, .75, .95, 1.12, 2.8, 5.65, 6.2, 8.35, 8.5))); x = speed(raw('fs178839_sack_rustle', a, a + .55), r.uniform(1.25, 1.7)); s = .36; e = bump(s, .07, .055) + .7 * bump(s, .2, .06)
    x = np.pad(x, (0, max(0, N(s) - len(x))))[:N(s)]; return shelf(hp(unit(x), 500), 3000, 5) * e + grit(s, r, 420, (.3, 1.5), 1800, 8500, e, 1.6) * .5 + mix((sole(r, .9, 420), 0, .4), sec=s)
@cue('step_water', 8)
def _(r, v): return splash(r, .5, r.uniform(.7, 1.1))
def splash(r, s, big):
    """Шлёпок по воде: удар, пузыри, капли вразлёт."""
    e = decay(s, .16 * big) + .6 * bump(s, .09, .05); hit = band(white(s, r), 380, 5200, 2) * decay(s, .055) * .8; spray = band(white(s, r), 2600, 11000, 2) * bump(s, .05, .045) * .28
    drops = sum(mix((bubbles(.12, r, 60, 900, 4200), r.uniform(.12, s - .13), r.uniform(.15, .5)), sec=s) for _ in range(7)); return hit + spray + bubbles(s, r, 1300 * big, 320 / big, 2600, 1.5, .4, e) * .9 + drops + mix((sole(r, .85, 300), 0, .5), sec=s)
@cue('splash_big', 4)
def _(r, v): return splash(r, .9, r.uniform(1.5, 2.1))
@cue('land', 3)
def _(r, v): return mix((sole(r, .78), 0, 1), (sole(r, .84), r.uniform(.015, .035), .9), (unit(speed(trim(raw(f'k_cloth{v+1}')), .9)), .01, .3), (lp(tap(r, 85, 3, .09, 5, .1, .3), 260), 0, .8), sec=.42)
@cue('stumble', 3)
def _(r, v): return mix(*[(sole(r, r.uniform(.85, 1.1)), t, g) for t, g in ((0, .8), (r.uniform(.13, .17), 1), (r.uniform(.29, .36), .7))], *[(unit(speed(trim(raw(f'k_cloth{i+1}')), 1.1)), .05 + i * .1, .35) for i in range(3)], sec=.7)


# ------------------------------------------------------------------ одежда и руки
@cue('cloth', 8)
def _(r, v): n = ('k_cloth1', 'k_cloth2', 'k_cloth3', 'k_cloth4', 'k_clothBelt', 'k_clothBelt2', 'k_cloth1', 'k_cloth2')[v]; x = trim(raw(n)); return shelf(hp(speed(x, r.uniform(.9, 1.35)), 140), 5500, -6)
@cue('hand', 6)
def _(r, v): n = ('k_handleSmallLeather', 'k_handleSmallLeather2', 'k_beltHandle1', 'k_dropLeather', 'k_beltHandle2', 'k_handleSmallLeather')[v]; return shelf(speed(trim(raw(n)), r.uniform(.85, 1.15)), 6000, -7)
@cue('bump', 5)
def _(r, v): return mix((lp(tap(r, 95, 4, .06, 7, .2, .3), 500), 0, .9), (unit(trim(raw(f'k_cloth{v%4+1}'))), .004, .6), (unit(lp(trim(raw('k_dropLeather')), 1600)), .01, .5), sec=.38)
@cue('pat', 3)
def _(r, v): return mix((lp(tap(r, 180, 4, .03, 3, .5), 1500), 0, 1), (unit(trim(raw(f'k_cloth{v+1}'))), 0, .3), sec=.25)


# ------------------------------------------------------------------ груз: ящик, мешок, дыня, посуда, ткань, мелочь
BOX = None
def box(r, k=1.0):
    global BOX
    BOX = BOX or [h for h in hits('fs456977_box_drop_asphalt', -24)]; return unit(speed(BOX[r.integers(len(BOX))], k * r.uniform(.92, 1.1)))
def plank(r, f=150, t=.09, ms=1.6): return unit(modal(knock(.3, r, ms, .35), body(r, f * r.uniform(.85, 1.2), 12, .5, t, .7)))
@cue('crate_hit', 6)
def _(r, v): return mix((box(r, .9), 0, 1), (plank(r, 120, .12), .002, .7), (plank(r, 210), r.uniform(.03, .07), .4))
@cue('crate_put', 6)
def _(r, v): return mix((lp(plank(r, 135, .09, 3), 2200), 0, .8), (lp(plank(r, 180, .06, 2.5), 2500), r.uniform(.035, .08), .5), (lp(box(r, 1.05), 2600), 0, .45), (unit(trim(raw(f'k_bookPlace{r.integers(3)+1}'))), 0, .5))
@cue('crate_take', 5)
def _(r, v): return mix((unit(speed(trim(raw('k_handleSmallLeather')), r.uniform(.8, 1))), 0, .5), (lp(plank(r, 230, .04, 2), 2600), .06, .35), (unit(speed(trim(raw(f'k_creak{v%3+1}')), 1.3)), .05, .16), (unit(trim(raw(f'k_cloth{v%4+1}'))), .1, .3))
@cue('crate_rattle', 8)
def _(r, v): return mix(*[(plank(r, r.uniform(190, 420), .045, r.uniform(.7, 1.6)), t, r.uniform(.25, 1)) for t in np.cumsum(r.uniform(.018, .07, r.integers(2, 5)))], (box(r, 1.35), 0, .3))
SACK = ((.15, .55), (.58, 1.45), (2.75, 3.45), (5.61, 6.1), (6.16, 6.5), (7.06, 7.35), (8.31, 8.85), (12.7, 12.95))
def sack(r, i, k=1.0): a, b = SACK[i % 8]; return unit(speed(trim(raw('fs178839_sack_rustle', a, b)), k * r.uniform(.92, 1.08)))
@cue('sack_take', 5)
def _(r, v): return shelf(sack(r, v, .95), 5000, -4)
@cue('sack_put', 5)
def _(r, v): return mix((lp(tap(r, 78, 4, .10, 9, .3, .4), 420), 0, 1), (sack(r, v + 3, .85), 0, .5), (grit(.3, r, 900, (.4, 1.8), 700, 3800, decay(.3, .2)), .01, .35))
@cue('sack_hit', 4)
def _(r, v): return mix((lp(tap(r, 70, 5, .12, 7, .4, .5), 600), 0, 1), (sack(r, v + 5, .9), 0, .6), (sack(r, v, 1.1), .06, .3))
def fruit(r, k=1.0): return unit(speed(raw('fs646778_watermelon_knock'), k * r.uniform(.93, 1.08)))
@cue('melon_soft', 6)
def _(r, v): return mix((lp(fruit(r, 1.02), 900), 0, 1), (unit(lp(trim(raw(f'k_footstep{v:02d}')), 700)), 0, .3))
@cue('melon_hit', 5)
def _(r, v): return mix((fruit(r, .88), 0, 1), (unit(lp(tap(r, 105, 4, .07, 4, .3, .3), 700)), 0, .7), (grit(.12, r, 260, (.4, 1.6), 900, 4200, decay(.12, .08)), .002, .3))
@cue('melon_take', 4)
def _(r, v): return mix((unit(trim(raw(f'k_handleSmallLeather{"2" if v%2 else ""}'))), 0, .6), (lp(fruit(r, 1.15), 700), .05, .35), (unit(trim(raw(f'k_cloth{v+1}'))), .04, .3))
@cue('melon_splat', 5)
def _(r, v):
    h = hits('fs739187_watermelon_drop_squelch', -24); x = unit(h[v % len(h)]); s = .85; e = bump(s, .05, .05) + .5 * decay(s, .4, .06)
    wet = bubbles(s, r, 700, 240, 1700, 1.3, .3, e) * .8 + band(white(s, r), 500, 4500, 2) * (decay(s, .07) * .5 + bump(s, .07, .03) * .3); crack = grit(s, r, 480, (.4, 2.4), 900, 5200, decay(s, .12)) * .9; drops = sum(mix((lp(tap(r, r.uniform(240, 700), 4, .02, 2, .8), 2600), t, r.uniform(.1, .32)), sec=s) for t in r.uniform(.12, .6, 9))
    return mix((x, 0, 1), (wet, .004, .6), (crack, 0, .6), (drops, 0, 1), sec=s)
@cue('tomato', 5)
def _(r, v): s = .3; return bubbles(s, r, 900, 300, 1500, 1.4, .2, bump(s, .035, .03)) * .9 + band(white(s, r), 250, 2600, 2) * bump(s, .03, .022) * .6 + mix((lp(tap(r, 150, 3, .04, 4, .3), 700), 0, .7), sec=s)
@cue('fruit_roll', 5)
def _(r, v): return mix(*[(lp(tap(r, r.uniform(150, 260), 4, .035, 3, .3), 900), t, g) for t, g in zip(np.cumsum(r.uniform(.07, .16, 6)), (1, .7, .55, .4, .28, .18))])
@cue('melon_roll', 2, loop=True)
def _(r, v):
    s = 3.4; f = lp(white(s, r), 260) * (1 + .8 * np.sin(2 * np.pi * 1.9 * T(s) + v)) + grit(s, r, 60, (1, 4), 200, 900) * 2; return loop(modal(f, [(96, .05, 1), (188, .05, .8), (310, .04, .4), (520, .03, .25)]) + band(white(s, r), 900, 3000) * .02 * (1.2 + np.sin(2 * np.pi * 1.9 * T(s) + v)), .4)
CLAY = None
def clay(r, k=1.0, hard=True):
    global CLAY
    CLAY = CLAY or [h for h in hits('fs770042_ceramic_amphora', -30) if len(h) > N(.1)]; x = unit(speed(CLAY[r.integers(len(CLAY))], k * r.uniform(.94, 1.07))); return x if hard else lp(x, 3000)
@cue('dish_put', 6)
def _(r, v): return mix((clay(r, 1.35, False), 0, .9), (clay(r, 1.6), r.uniform(.03, .09), .35), (lp(plank(r, 190, .05, 2.5), 1600), 0, .4))
@cue('dish_take', 5)
def _(r, v): return mix((clay(r, 1.7), 0, .5), (unit(trim(raw('k_handleSmallLeather'))), .02, .35), (clay(r, 1.9, False), .07, .3))
@cue('dish_clink', 8)
def _(r, v): f = r.uniform(1700, 2700); return unit(modal(knock(.5, r, .22, .2), [(f, .22, 1), (f * 1.52, .15, .6), (f * 2.38, .10, .5), (f * 3.1, .07, .35), (f * .42, .05, .4), (f * 4.2, .04, .2)])) * .8 + mix((clay(r, 2.2), 0, .25), sec=.5)
@cue('dish_break', 4)
def _(r, v):
    s = 1.0; o = mix((clay(r, .95), 0, 1), (clay(r, 1.2), .012, .8), (grit(s, r, 380, (.5, 3), 1800, 9000, decay(s, .22)), 0, .8), sec=s)
    for t in .05 + r.exponential(.16, 26): f = r.uniform(1500, 6500); o += mix((modal(knock(.16, r, .2, .3), [(f, r.uniform(.04, .16), 1), (f * 1.47, .06, .6), (f * 2.2, .04, .3)]), min(t, .8), r.uniform(.012, .05)), sec=s)
    return o
@cue('cloth_put', 5)
def _(r, v): return mix((unit(speed(trim(raw(f'k_cloth{v%4+1}')), .85)), 0, 1), (lp(tap(r, 90, 3, .06, 9, .1, .3), 260), .01, .7), (sack(r, v, .7) * .5, .02, .25))
@cue('cloth_take', 5)
def _(r, v): return mix((unit(speed(trim(raw(f'k_cloth{(v+1)%4+1}')), 1.15)), 0, 1), (unit(speed(trim(raw('k_clothBelt')), .9)), .05, .25))
@cue('basket', 5)
def _(r, v): return grit(.4, r, 210, (.5, 2.6), 700, 3600, env([(0, 0), (.03, 1), (.2, .5), (.4, 0)], .4), 1.4) + mix((lp(plank(r, 260, .03, 3), 1500), 0, .35), sec=.4)
@cue('metal_put', 5)
def _(r, v): return mix((unit(speed(trim(raw(f'k_metalPot{v%3+1}')), r.uniform(.95, 1.25))), 0, .8), (lp(plank(r, 170, .06, 2), 1500), 0, .4))
