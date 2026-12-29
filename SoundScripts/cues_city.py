# Город и техника: далёкий гул, холодильники, лампы, метро, парк, фотоаппарат, радио.
from snd import *
from snd import _p, _d, C
from reg import cue
from cues_foley import plank, box, tap
from cues_wheels import rms, engine, horn
import voice


def hum(s, base, parts, r, drift=.0008):
    """Сетевой гул: ряд гармоник 50 Гц, петля целым числом периодов."""
    n = int(round(s * base)) * int(SR / base); t = np.arange(n) / SR; w = 2 * np.pi * base; return sum(g * np.sin(k * w * t + r.random() * 6.28) for k, g in parts)
def wrap(x, n): return x[:n] if len(x) >= n else np.pad(x, (0, n - len(x)))


# ------------------------------------------------------------------ город вдалеке
@cue('bed_city', 1, lv=-28, loop=True)
def _(r, v):   # машины за домами: волны гула, изредка кто-то проехал
    s = 24.0; n = N(s); o = []
    cars = [(r.uniform(0, s), r.uniform(2.2, 4.5), r.uniform(-.8, .8), r.uniform(.3, 1)) for _ in range(9)]
    for c in range(2):
        x = rms(shape(white(s, r), [(35, -3), (70, 0), (160, -2), (500, -9), (1200, -17), (3500, -32), (9000, -50)]) * (1 + .22 * smooth(n, .4, r)))
        for at, w, p, g in cars: d = (np.arange(n) / SR - at + s / 2) % s - s / 2; x += rms(shape(white(s, r), [(60, -4), (200, 0), (700, 0), (1500, -7), (4000, -20)])) * np.exp(-(d / w) ** 2) * g * .55 * (1 + (p if c else -p) * .5)
        o.append(x)
    return loop(np.stack(o, 1), 1.2)


# ------------------------------------------------------------------ электричество
@cue('fridge', 2, loop=True)
def _(r, v): s = 8.0; x = hum(s, 50, ((1, .5), (2, 1), (3, .25), (4, .5), (6, .3), (8, .16), (12, .08)), r); n = len(x); y = rms(x) * .8 + rms(shape(white(n, r), [(80, 0), (300, 0), (900, -6), (3000, -18), (9000, -36)])) * .5 + modal(sum(knock(n / SR, r, 3, .5, t) for t in np.arange(.1, n / SR - .1, (.31, .26)[v])), [(420, .02, 1), (870, .015, .6)]) * .015; k = N(.3); w = np.linspace(0, 1, k); return np.concatenate([y[:k] * np.sqrt(w) + y[-k:] * np.sqrt(1 - w), y[k:-k]]) if False else loop(np.concatenate([y, y[:k]]), .3)
@cue('ac', 2, loop=True)
def _(r, v): s = 9.4; n = N(s); f = (23.5, 27)[v]; t = np.arange(n) / SR; return loop(rms(shape(white(s, r), [(60, -6), (150, 0), (420, 1), (900, -3), (2200, -12), (6000, -26), (12000, -40)]) * (1 + .10 * np.sin(2 * np.pi * f * t) + .05 * smooth(n, 2, r))) + .20 * np.sin(2 * np.pi * 100 * t) + .10 * np.sin(2 * np.pi * f * 7 * t), .5)
@cue('tube', 2, loop=True)
def _(r, v): s = 6.0; x = hum(s, 100, ((1, .5), (2, .8), (3, .9), (5, .7), (7, .6), (9, .5), (13, .3), (17, .22), (23, .14), (31, .09)), r); n = len(x); return x * (1 + .06 * np.sin(2 * np.pi * np.arange(n) / n * 3)) + rms(band(white(n, r), 4000, 9000, 1)) * .0
@cue('tube_blink', 4)
def _(r, v): return mix((unit(speed(trim(raw('k_metalClick'))[:N(.05)], 1.9)), 0, .6), *[(hum(.09, 100, ((1, .4), (3, .9), (5, .8), (9, .6), (15, .4), (25, .2)), r) * env([(0, 0), (.004, 1), (.07, .6), (.09, 0)], .09)[:4320], t, .20) for t in (.01, .16)], sec=.32)
@cue('spark', 4)
def _(r, v): return grit(.25, r, 160, (.1, .5), 2500, 11000, decay(.25, .15), 1.3) + rms(band(white(.25, r), 1500, 9000, 1)) * decay(.25, .03) * .3


# ------------------------------------------------------------------ метро
def train(r, s, kmh, inside=False):
    """Вагон: гул мотора, вой редуктора, стыки парами, шорох рельсов."""
    n = N(s); v = kmh / 3.6; t = np.arange(n) / SR; k = kmh / 60; roll = rms(shape(white(s, r), [(35, 2), (90, 3), (220, 0), (700, -3), (1600, -9 if inside else -5), (4000, -24 if inside else -13), (9000, -44 if inside else -26)]) * (1 + .12 * smooth(n, 3, r)))
    f = 430 * k; whine = sum(g * np.sin(2 * np.pi * np.cumsum(np.full(n, f * m) * (1 + .002 * smooth(n, 2, r))) / SR) for m, g in ((1, .5), (2, .4), (2.51, .25), (3.02, .2), (4.02, .1))); per = 12.5 / v; J = np.zeros(n)
    for a in np.arange(.05, s - .3, per):
        for d in (0, 2.1 / v): i = N(a + d); m = min(N(.2), n - i); J[i:i + m] += (unit(modal(knock(.2, r, 2.4, .5), [(68, .08, 1.1), (112, .07, 1), (210, .05, .9), (390, .04, .8), (820, .03, .55), (1600, .02, .34), (2700, .012, .2)])))[:m] * r.uniform(.8, 1.1)
    return roll * .7 + rms(whine) * (.16 if inside else .22) + J * (6.5 if inside else 7.5)
@cue('metro_run', 1, loop=True)
def _(r, v): s = 12.5 / (55 / 3.6) * 12; return loop(train(r, s + .5, 55, True), .5)
@cue('metro_pass', 1, loop=True)
def _(r, v): s = 12.5 / (45 / 3.6) * 9; return loop(train(r, s + .5, 45), .5)
@cue('metro_wind', 1, loop=True)
def _(r, v): s = 9.0; n = N(s); return loop(rms(shape(white(s, r), [(30, 2), (80, 3), (200, 0), (600, -8), (1500, -18), (5000, -36)]) * (1 + .25 * smooth(n, .8, r))) + rms(sweep(white(s, r), 210 * 2 ** (.3 * smooth(n, .6, r)), 5)) * .18, .6)
@cue('metro_brake', 2)
def _(r, v):   # тонкий вой колодок перед остановкой
    s = 3.0; n = N(s); e = env([(0, 0), (.5, .5), (2.1, 1), (2.8, .3), (s, 0)], s); o = np.zeros(n)
    for f, g in ((1720, .5), (2580, 1), (3890, .7), (5210, .35)): o += g * np.sin(2 * np.pi * np.cumsum(f * (1.02 - .05 * T(s) / s) * (1 + .002 * smooth(n, 20, r))) / SR) * (1 + .5 * smooth(n, 9, r))
    return (rms(o) * .6 + rms(band(white(s, r), 900, 7000, 1)) * .5) * e
@cue('metro_door_open', 2)
def _(r, v): return mix((shape(white(.55, r), [(300, -14), (1600, 0), (5000, 0), (12000, -8)]) * env([(0, 0), (.01, .8), (.2, .35), (.55, 0)], .55), 0, .10), (rms(band(white(.7, r), 120, 1300, 1)) * env([(0, 0), (.1, .7), (.55, .9), (.7, 0)], .7), .08, .16), (unit(modal(knock(.4, r, 3, .4), [(92, .09, 1.2), (165, .08, 1), (310, .06, .7), (690, .03, .4)])), .66, .9), sec=1.15)
@cue('metro_door_close', 2)
def _(r, v): return mix((rms(band(white(.8, r), 120, 1500, 1)) * env([(0, 0), (.08, .7), (.62, 1), (.7, 0)], .8), 0, .16), (unit(modal(knock(.5, r, 3.5, .5), [(78, .12, 1.3), (138, .1, 1.1), (262, .07, .8), (540, .04, .5), (1240, .02, .3)])), .68, 1), (shape(white(.35, r), [(300, -14), (2000, 0), (9000, -4)]) * decay(.35, .2), .72, .06), sec=1.35)
@cue('metro_hall', 1, lv=-27, loop=True)
def _(r, v):   # зал станции: вентиляция и гул свода
    s = 15.0; n = N(s); o = []
    for c in range(2): o.append(rms(shape(white(s, r), [(35, 0), (75, 4), (130, 2), (300, -3), (800, -10), (2500, -24), (8000, -44)]) * (1 + .1 * smooth(n, .7, r))) + .22 * np.sin(2 * np.pi * 100 * np.arange(n) / SR + c) + .10 * np.sin(2 * np.pi * 149 * np.arange(n) / SR + 2 * c))
    return loop(np.stack(o, 1), .8)
def chime(r, notes, step=.24, t=1.1):
    p = [(modal(knock(t, r, .6, .05), [(f, t * .7, 1), (f * 2.0, t * .5, .35), (f * 3.01, t * .3, .2), (f * 4.2, t * .15, .12)]), i * step, 1) for i, f in enumerate(notes)]; return mix(*p)
def pa(x, r):
    """Громкоговоритель станции: рупор, лёгкий хрип, эхо зала."""
    y = drive(unit(band(x, 330, 4200, 2)), 2.2); y = peak(peak(y, 1100, 4, 1.2), 2400, 5, 1.4); return room(y, 2.6, .55, .9, .34, .035, 1.6)
# объявления: сигнал и женский голос; текст — в Docs/VOICE_SHEET.md
for name, text, notes, seed in (('metro_doors', "Ehtiyot bo'ling, eshiklar yopiladi", (784, 587), 5), ('metro_chorsu', 'Chorsu bekati', (587, 784), 6), ('metro_anhor', "Anhor bog'i bekati", (587, 784), 7),
                                ('metro_next_chorsu', 'Keyingi bekat, Chorsu', (587, 698, 784), 8), ('metro_next_anhor', "Keyingi bekat, Anhor bog'i", (587, 698, 784), 7)):
    @cue(name, 1)
    def _(r, v, text=text, notes=notes, seed=seed): return pa(mix((unit(chime(r, notes)), 0, .5), (unit(voice.say(text, 'woman', 'say', seed, f0=205, effort=.55, rate=.88)), .75 + .2 * (len(notes) - 2), 1)), r)
@cue('turnstile', 3)
def _(r, v): return mix((unit(speed(trim(raw('k_metalLatch')), .8)), 0, .8), (lp(plank(r, 170, .05, 3), 1200), .12, .9), (np.sin(2 * np.pi * 1760 * T(.08)) * env([(0, 0), (.004, 1), (.07, 1), (.08, 0)], .08), .0, .12), sec=.5)


# ------------------------------------------------------------------ парк
@cue('wheel_motor', 1, loop=True)
def _(r, v): s = 9.6; n = N(s); t = np.arange(n) / SR; return loop(rms(sum(g * np.sin(2 * np.pi * 73 * k * t + k) for k, g in ((1, 1), (2, .7), (3, .4), (5, .25), (8, .15)))) * .6 + rms(band(white(s, r), 90, 900, 1)) * .4 + modal(sum(knock(s, r, 2.5, .4, a) for a in np.arange(.1, s - .2, .8)), [(190, .06, 1), (430, .04, .6), (980, .025, .3)]) * .05, .4)
@cue('wheel_creak', 6)
def _(r, v):   # кабинка качнулась на оси
    s = r.uniform(.5, 1.1); n = N(s); f = r.uniform(230, 390) * (1 + .3 * np.sin(np.pi * T(s) / s) + .03 * smooth(n, 25, r)); p = np.maximum(0, np.sin(2 * np.pi * np.cumsum(f) / SR)) ** 9 * (1 + .4 * smooth(n, 60, r)); return modal(p * np.sin(np.pi * T(s) / s) ** .8, [(780, .05, 1), (1290, .04, .8), (2140, .03, .6), (3300, .02, .35), (460, .05, .5)])
@cue('pedal', 1, loop=True)
def _(r, v):   # лебедь: педали и плицы по воде
    s = 8.0; n = N(s); t = np.arange(n) / SR; w = np.maximum(0, np.sin(2 * np.pi * 1.5 * t)) ** 1.5; return loop(bubbles(s, r, 330, 260, 1900, 1.4, .3, w) + rms(band(white(s, r), 250, 3200, 1) * w) * .16 + modal(sum(knock(s, r, 3, .3, a) for a in np.arange(.1, s - .2, 1 / 1.5)), [(210, .05, 1), (470, .03, .6)]) * .04, .4)
@cue('balloon', 4)
def _(r, v): s = r.uniform(.12, .3); n = N(s); f = r.uniform(620, 1050) * (1 + .35 * np.sin(np.pi * T(s) / s * r.uniform(.8, 1.6)) + .04 * smooth(n, 50, r)); return shape(np.maximum(0, np.sin(2 * np.pi * np.cumsum(f) / SR)) ** 5, [(200, -20), (600, 0), (2500, 3), (6000, -3), (12000, -18)]) * np.sin(np.pi * T(s) / s)
@cue('bike_bell', 2)
def _(r, v): return mix(*[(modal(knock(.9, r, .2, .2), [(2480, .5, 1), (2496, .48, .7), (5200, .25, .5), (8100, .12, .25)]), t, g) for t, g in ((0, 1), (.11, .8), (.22, .9), (.34, .7))][: 4 if v else 2])


# ------------------------------------------------------------------ фото, телефон
@cue('photo', 3)
def _(r, v): return mix((unit(speed(trim(raw('k_metalClick')), 1.35)), 0, .7), (lp(plank(r, 480, .02, .8), 4500), .002, .5), (unit(speed(trim(raw('k_metalClick')), 1.1)), .075, .6), (lp(plank(r, 390, .025, 1), 3800), .078, .5), (rms(band(white(.14, r), 900, 5000, 1)) * env([(0, 0), (.01, .5), (.13, .3), (.14, 0)], .14), .1, .03), sec=.32)
@cue('phone', 2)
def _(r, v):   # чужой телефон в толпе: своя простая мелодия
    N_ = ((880, 1109, 1319, 1109, 880, 1319), (988, 1175, 988, 1319, 1175, 988))[v]; x = mix(*[(np.sign(np.sin(2 * np.pi * f * T(.13))) * .4 * env([(0, 0), (.004, 1), (.1, .7), (.13, 0)], .13) + np.sin(4 * np.pi * f * T(.13)) * .4 * env([(0, 0), (.004, 1), (.13, 0)], .13), i * .15) for i, f in enumerate(N_ * 2)]); return band(x, 900, 5200, 2)


# ------------------------------------------------------------------ салют
@cue('rocket', 4)
def _(r, v):   # хлопок мортиры, свист вверх, шипение
    s = r.uniform(1.0, 1.4); n = N(s); f = np.geomspace(r.uniform(850, 1200), r.uniform(2500, 3400), n) * (1 + .018 * smooth(n, 28, r)); e = env([(0, 0), (.04, 1), (s * .5, .45), (s, 0)], s)
    return mix((unit(lp(white(.3, r), 210)) * decay(.3, .2), 0, 1), (np.sin(2 * np.pi * np.cumsum(f) / SR) * (.5 + .5 * smooth(n, 42, r)) * e, .03, .34 if v % 2 else .1), (shape(white(s, r), [(300, -22), (1000, -4), (3500, 0), (9000, -7)]) * e, .03, .3))
@cue('burst', 6)
def _(r, v):   # разрыв: удар в грудь, раскат над городом, у половины — золотой треск
    s = 2.8; n = N(s); hit = unit(lp(white(s, r), r.uniform(110, 170), .8)) * decay(s, .7); snap = unit(band(white(.1, r), 600, 6500, 2)) * decay(.1, .045); roll = unit(shape(white(s, r), [(50, 0), (180, -2), (700, -13), (3000, -30)])) * decay(s, 2.0)
    x = mix((hit, 0, 1), (snap, 0, .5), (roll, .03, .34), (unit(grit(s - .4, r, 80, (.3, 1.6), 1500, 9000)) * env([(0, 0), (.15, 1), (1.1, .6), (s - .4, 0)], s - .4), .4, .16 if v % 2 else 0)); return echo(x, .22, 1.7, .9)
@cue('crackle', 3)
def _(r, v): s = r.uniform(1.4, 1.9); return echo(unit(grit(s, r, 120, (.3, 2.2), 1400, 9500, power=2.6)) * env([(0, 0), (.1, 1), (s * .6, .7), (s, 0)], s), .15, .9, .7)


# ------------------------------------------------------------------ магнитола
def speaker(x):
    """Динамик в двери: 170…6200 Гц, лёгкий перегруз."""
    y = drive(unit(band(x, 170, 6200, 2)), 1.5); return peak(peak(y, 330, 3, 1), 2500, 4, 1.2)
def ether(s, r):
    n = N(s); return rms(shape(white(s, r), [(100, -16), (500, 0), (2600, 0), (6000, -9), (11000, -28)]) * (1 + .3 * smooth(n, 3, r))) + 1.1 * np.sin(2 * np.pi * np.cumsum(1500 + 700 * smooth(n, .7, r)) / SR) * np.clip(smooth(n, .9, r), 0, 1) ** 2 + .8 * unit(grit(s, r, 12, (.2, 1), 900, 6000))
@cue('radio_static', 1, loop=True)
def _(r, v): return loop(ether(5.4, r))
@cue('radio_tune', 4)
def _(r, v): s = .46; n = N(s); w = np.sin(2 * np.pi * np.cumsum(np.geomspace(*((2600, 420), (380, 3000), (3200, 900), (700, 2400))[v], n)) / SR); return (ether(s, r) + .7 * w) * env([(0, 0), (.01, 1), (.3, .9), (.44, .4), (s, 0)], s)
@cue('radio_talk', 1, loop=True)
def _(r, v):   # «Бозор хабар»: двое ведущих, заставка, тихая подложка. Текст свой — он же в Docs/VOICE_SHEET.md
    lines = (('woman', "Assalomu alaykum, aziz tinglovchilar, to'lqinda Bozor xabar"), ('man', "Bugun Chorsuda qovun shirin, uzum yangi, non issiq"), ('woman', "Ob havo, kunduzi quyoshli, kechqurun salqin"),
             ('man', "Yo'lda ehtiyot bo'ling, aravaga yo'l bering!"), ('woman', "Rahmat, endi esa musiqa"))
    t = 1.9; parts = [(unit(chime(r, (587, 784, 880))), .05, .5)]
    for i, (who, text) in enumerate(lines): x = unit(voice.say(text, who, 'say', 40 + i, effort=.5, rate=.98)); parts.append((x, t, .8)); t += len(x) / SR + r.uniform(.35, .6)
    s = t + 1.2; b = .5; n = N(s); bed = sum(g * np.sin(2 * np.pi * f * T(s)) for f, g in ((146.8, 1), (220, .7), (293.7, .35))) * (.55 + .45 * np.abs(np.sin(np.pi * T(s) / (2 * b)))); tick = mix(*[(lp(plank(r, 520 if i % 4 else 340, .02, .9), 3000), i * b, .9 if i % 4 == 0 else .4) for i in range(int(s / b))], sec=s)
    x = mix(*parts, (unit(bed), 0, .07), (unit(tick), 0, .12), (unit(chime(r, (880, 784, 587))), t, .4), sec=s); return loop(speaker(x) + .004 * white(n, r), .12)
