# Люди: живой гул базара из записей, выкрики и реплики по-узбекски, бормотание, кашель, смех, аплодисменты.
from snd import *
from snd import _p, _d, C
from reg import cue
from cues_wheels import rms
from cues_nature import throat
import voice, lines

TURK, DOME = 'fs406128_bazaar_turkish', 'fs424837_bazaar_grand_dome'
GOOD = ((.4, 10.4), (11.7, 21.6), (27.2, 36.4), (39.0, 49.4))                 # без отчётливых выкриков и щелчков


def splice(parts, cross=1.2):
    """Куски записи подряд с плавными переходами."""
    o = parts[0]; f = N(cross); k = np.linspace(0, np.pi / 2, f); a, b = (np.cos(k), np.sin(k)) if o.ndim == 1 else (np.cos(k)[:, None], np.sin(k)[:, None])
    for p in parts[1:]: o = np.concatenate([o[:-f], o[-f:] * a + p[:f] * b, p[f:]])
    return o
def tone_st(x, curve): return np.stack([shape(x[:, 0], curve), shape(x[:, 1], curve)], 1)


# ------------------------------------------------------------------ гул
def fast(x, k): return np.stack([speed(x[:, 0], k), speed(x[:, 1], k)], 1)
def far_hall(at, k, n):
    """Второй, далёкий базар под первым: зальная запись, слева и справа — разные её минуты."""
    x = raw(DOME, .5, 68.5); s = N(1); y = np.stack([speed(np.roll(x, -int((at + d) * s))[:int(n * k) + 8], k)[:n] for d in (0, 29)], 1); return rms(tone_st(y, [(90, -20), (260, -4), (600, 0), (1800, -1), (4500, -8), (9000, -18)]))
@cue('bed_street', 3, lv=-24, loop=True)
def _(r, v):   # три разных базара: другой порядок кусков, другая скорость (другие голоса), под ними — второй, дальний. Движок играет два разом и бродит по ним
    o, k, at = (((0, 1, 2, 3), 1., 4), ((2, 0, 3, 1), .93, 21), ((3, 1, 0, 2), 1.07, 43))[v]; a = fast(splice([raw(TURK, *GOOD[i], stereo=True) for i in o]), k); a = rms(a[:, ::-1] if v == 1 else a)
    return loop(tone_st(a + far_hall(at, (1.05, .97, .91)[v], len(a)) * .5, [(60, -8), (140, -3), (300, 0), (1000, 0), (1900, 3), (3200, 5), (7000, 5), (14000, -1)]), 2.0)
@cue('bed_quiet', 2, lv=-27, loop=True)
def _(r, v):   # утро и вечер: людей мало, всё дальше
    a = fast(splice([raw(TURK, *GOOD[i], stereo=True) for i in ((3, 0, 2), (1, 3, 0))[v]]), (1, .94)[v]); return loop(tone_st(a, [(60, -10), (200, -2), (700, 0), (2000, -5), (4500, -13), (9000, -24)]), 2.0)
@cue('bed_dome', 3, lv=-24, loop=True)
def _(r, v):   # запись моно, поэтому левый, правый и середина — разные минуты одного зала; три варианта — разные сдвиги и скорости
    x = raw(DOME, .5, 68.5); s = N(1); k = (1., .94, 1.06)[v]; cut = lambda at: speed(np.roll(x, -int(at * s))[:int(40 * s * k)], k); L, R, M = (cut(at) for at in ((0, 25, 12), (37, 9, 58), (50, 18, 31))[v]); n = min(map(len, (L, R, M)))
    return loop(tone_st(np.stack([L[:n] * .8 + M[:n] * .5, R[:n] * .8 + M[:n] * .5], 1), [(60, -6), (150, 0), (1200, 0), (3000, 2.5), (9000, 4), (15000, -1)]), 2.0)
# кучка людей: по два куска записи подряд, у каждого своя скорость
KNOT = (((.6, 9.8), 1., (27.4, 36.0), .95), ((12.0, 21.0), .97, (39.2, 48.8), 1.05), ((27.4, 36.0), 1.04, (4.0, 10.3), .93), ((39.2, 48.8), .94, (12.0, 21.0), 1.02), ((4.0, 10.3), 1.08, (39.2, 48.8), .98), ((13.0, 21.4), .91, (.6, 9.8), 1.06))
@cue('walla', 6, loop=True)
def _(r, v): a, k, b, q = KNOT[v]; return loop(shape(splice([speed(raw(TURK, *a), k), speed(raw(TURK, *b), q)], .8), [(110, -14), (220, -2), (400, 0), (1100, 0), (2000, 3), (3500, 5), (8000, 2)]), 1.0)
@cue('walla_hall', 3, loop=True)
def _(r, v): a, b, q = (((2, 13), (30, 40), .95), ((24, 35), (56, 66), 1.04), ((47, 58), (12, 22), .93))[v]; return loop(shape(splice([raw(DOME, *a), speed(raw(DOME, *b), q)], .8), [(110, -12), (240, 0), (1200, 0), (3000, 2), (8000, 0)]), 1.0)


# ------------------------------------------------------------------ голоса
def spoken(text, who, style, seed):
    x = voice.say(text, who, 'say' if style == 'exclaim' else style, seed, effort=.68 if style == 'exclaim' else None, rate=1.06 if style == 'exclaim' else None, f0=voice.WHO[who][0] * 1.22 if style == 'exclaim' else None)
    return echo(x, {'say': .03, 'exclaim': .05, 'cry': .10, 'shout': .10}.get(style, .03), .30, .22)
for _t, _ru, _st, _who in lines.LINES:
    for _w in _who:
        def _make(t=_t, st=_st, w=_w): return lambda r, v: spoken(t, w, st, v)
        _f = _make(); _f.__module__ = 'cues_voice'; cue(f'v_{lines.slug(_t)}_{_w}', 1, {'say': -22, 'exclaim': -20, 'cry': -18, 'shout': -17}[_st])(_f)
@cue('v_player_posht', len(lines.POSHT), lv=-17)
def _(r, v): return echo(voice.say(lines.POSHT[v], 'man', 'shout', 20 + v, f0=131), .08, .30, .22)
for _w in lines.ALL:
    def _bab(w=_w): return lambda r, v: voice.say(lines.BABBLE[(v * 2 + len(w)) % len(lines.BABBLE)], w, 'mumble', v, effort=.22)
    _f = _bab(); _f.__module__ = 'cues_voice'; cue(f'babble_{_w}', 5, -24)(_f)


# ------------------------------------------------------------------ тело: усилие, дыхание, смех, кашель
def grunt(r, s, f, amp, rd=.6, air=.5, o=(560, 1150, 2450, 3400)): return throat(r, s, f, amp, [[a * .9, a, a * .95] for a in o], rd, .5, air, (110, 150, 220, 300))
@cue('effort', 6)
def _(r, v): s = r.uniform(.22, .38); b = r.uniform(118, 150); x = grunt(r, s, np.array([.9, 1.25, 1.05, .8]) * b, [0, 1, .8, 0], .7, .8); return mix((rms(band(white(.12, r), 700, 3800, 1)) * bump(.12, .06, .03), 0, .12), (x, .08, 1), (rms(band(white(.3, r), 600, 3000, 1)) * decay(.3, .25), .1 + s, .10))
def breath(r, s, out): k = [(300, -6), (800, 0), (1600, 1 if out else 3), (2600, 0 if out else 2), (5000, -6 if out else -3), (10000, -16)]; return rms(shape(white(s, r), k)) * np.sin(np.linspace(0, np.pi, N(s))) ** (1.2 if out else 1.6)
@cue('breath_run', 8)
def _(r, v): a, b = r.uniform(.24, .32), r.uniform(.30, .40); return mix((breath(r, a, False), 0, .7), (breath(r, b, True), a + .03, 1))
@cue('sigh', 3)
def _(r, v): return mix((breath(r, .5, False), 0, .5), (breath(r, .9, True), .55, 1))
@cue('cough', 5)
def _(r, v):
    p = []; t = 0; w = (1.0, 1.65, .95, 1.6, 1.0)[v]
    for k in range(2 + v % 2): s = r.uniform(.16, .24); p += [(rms(shape(white(s, r), [(250, -8), (600, 0), (1300, 3), (2600, 1), (5200, -6), (11000, -18)])) * decay(s, .16) * np.minimum(1, T(s) / .004), t, .8), (grunt(r, s, np.array([1.2, 1, .8]) * 130 * w, [0, .9, .2, 0], 1.0, 1.2), t + .02, .35)]; t += s + r.uniform(.06, .16)
    return mix(*p)
def laugh(who, r, n):
    b, tr = voice.WHO[who][0], voice.WHO[who][1]; p = []; t = 0; per = r.uniform(.17, .21); up = r.uniform(1.5, 1.9)
    for k in range(n): s = per * .62; f = b * up * (1 - .055 * k) * r.uniform(.96, 1.05); g = (1 - .075 * k) * r.uniform(.8, 1.05); p += [(throat(r, s, np.array([.95, 1.1, .92]) * f, [0, 1, .5, 0], [np.array(q) * tr for q in ([680, 760], [1250, 1350], [2500, 2550], [3450, 3500])], .75, .2, .5, (90, 120, 180, 260)), t + .045, g), (breath(r, .09, True), t, .22 * g)]; t += per * r.uniform(.94, 1.08)
    return mix(*p)
for _w in ('man', 'old', 'woman', 'boy', 'girl'):
    def _lau(w=_w): return lambda r, v: laugh(w, r, 4 + v)
    _f = _lau(); _f.__module__ = 'cues_crowd'; cue(f'laugh_{_w}', 3, -22)(_f)
@cue('whistle', 4)
def _(r, v):   # подозвать кого-то свистом
    k = ((.18, (1700, 2500, 2450), .24, (2300, 1650, 1600)), (.30, (1500, 2650, 2600), .0, ()), (.14, (2100, 2150, 2100), .30, (2100, 2800, 1700)), (.10, (1900, 2300), .12, (2350, 2400)))[v]; p = []; t = 0
    for d, f in ((k[0], k[1]), (k[2], k[3])):
        if d: n = N(d); c = full(np.array(f, float), n) * (1 + .006 * smooth(n, 14, r)); x = np.sin(2 * np.pi * np.cumsum(c) / SR); e = np.minimum(1, np.minimum(T(d) / .015, (d - T(d)) / .03)); p.append(((x + rms(sweep(white(d, r), c, 6)) * .10) * e, t, 1)); t += d + .05
    return echo(mix(*p), .15, .4)


# ------------------------------------------------------------------ толпа: хлопки, «ура», вздох, дети
def clap(r): f = r.uniform(780, 1900); return unit(modal(knock(.09, r, .7, .9), [(f, .012, 1), (f * 1.7, .009, .8), (f * 2.9, .006, .5), (f * .5, .014, .4)]) + band(white(.09, r), 700, 6000, 1) * decay(.09, .022) * .8)
def applause(s, r, people, e):
    n = N(s); o = np.zeros((n + N(.2), 2)); bank = [clap(r) for _ in range(40)]
    for q in range(people):
        t = r.uniform(0, .5); per = r.uniform(.19, .29); g = r.uniform(.25, 1) ** 1.5; w = (r.uniform(-1, 1) + 1) * np.pi / 4; own = bank[r.integers(40)]
        while t < s: i = N(t) if t else 0; a = g * r.uniform(.7, 1) * e[min(i, n - 1)]; o[i:i + len(own), 0] += own * a * np.cos(w); o[i:i + len(own), 1] += own * a * np.sin(w); t += per * r.normal(1, .05)
    return o[:n]
@cue('applause', 3)
def _(r, v): s = (2.6, 3.6, 4.6)[v]; return applause(s, r, (14, 26, 40)[v], env([(0, 0), (.35, 1), (s * .55, .9), (s, 0)], s)).mean(1)
@cue('clap_beat', 4)
def _(r, v):   # хлопают в такт дойре
    o = np.zeros(N(.25))
    for q in range(12): o += mix((clap(r), abs(r.normal(.02, .012)), r.uniform(.3, 1)), sec=.25)
    return o
def chorus(r, s, n, vowels, lift, amp):
    o = np.zeros(N(s))
    for q in range(n):
        w = lines.ALL[r.integers(len(lines.ALL))]; b, tr = voice.WHO[w][0], voice.WHO[w][1]; a = voice.VOW[vowels[0]]; z = voice.VOW[vowels[-1]]; d = r.uniform(.0, .14); L = s - d - r.uniform(0, s * .25)
        o += mix((throat(r, L, np.array(lift) * b * r.uniform(1.35, 1.8), amp, [np.array([x, (x + y) / 2, y]) * tr for x, y in zip(a, z)], .5, .25, .4, (90, 120, 180, 260)), d, r.uniform(.3, 1)), sec=s)
    return o
@cue('cheer', 3)
def _(r, v): s = (1.5, 2.0, 2.6)[v]; return rms(chorus(r, s, 22, ('e@', 'aO', 'Oa')[v], [.9, 1.15, 1.1, .85], [0, 1, .8, 0])) + rms(applause(s, r, 16, env([(0, 0), (.4, 1), (s, 0)], s)).mean(1)) * .5
@cue('gasp', 3)
def _(r, v): s = .95; return rms(chorus(r, s, 14, 'O@', [1.1, 1.25, .9], [0, .9, .3, 0])) * .8 + rms(sum(mix((breath(r, .3, False), r.uniform(0, .12), 1), sec=s) for _ in range(8))) * .35
@cue('kids', 2, loop=True)
def _(r, v):   # двор: возня и крики вдалеке
    s = 16.0; o = np.zeros(N(s)); words = ('Gol!', 'Pas ber!', 'Bu yoqqa!', 'Ey!', "Bo'l!", 'Menga!', 'Yugur!', 'Ushla!')
    for q in range(15): x = voice.say(words[r.integers(8)], ('boy', 'girl')[r.integers(2)], 'shout', int(r.integers(999))); o += mix((unit(x), r.uniform(0, s - 1.2), r.uniform(.25, 1)), sec=s)
    for q in range(3): o += mix((unit(laugh(('boy', 'girl')[q % 2], r, 5)), r.uniform(0, s - 1.6), .4), sec=s)
    y = room(o, .7, .6, .5, .35, .02, .01).mean(1)[:N(s)]; return loop(lp(y, 4200), .5)
