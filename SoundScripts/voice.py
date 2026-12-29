# Голос: узбекский текст -> фонемы -> дорожки (высота, связки, форманты, шум) -> звук.
# Годится для выкриков издалека, коротких возгласов и бормотания рядом; разборчивую речь крупным планом заменяют записи (Docs/VOICE_SHEET.md).
from snd import *
from snd import _p, _d, C

FR = 500                                                    # кадров управления в секунду

# Гласные: F1..F4 взрослого мужчины
VOW = {'a': (730, 1320, 2480, 3480), 'O': (590, 930, 2470, 3350), 'o': (440, 820, 2360, 3300), 'u': (350, 890, 2250, 3300), 'i': (370, 2010, 2740, 3560), 'e': (480, 1890, 2550, 3520), '@': (480, 1380, 2480, 3450)}
# Согласные: место (F1..F4), длительность, голос, дыхание, шум (центр, ширина, сила), вид: s смычный, f щелевой, n носовой, l плавный, r дрожащий
CON = {
    'p': ((260, 880, 2200, 3300), .085, 0, 0, (1100, 1600, .55), 's'), 'b': ((240, 880, 2200, 3300), .070, .30, 0, (900, 1200, .25), 's'),
    't': ((290, 1720, 2640, 3500), .080, 0, 0, (4300, 2600, .75), 's'), 'd': ((270, 1700, 2620, 3500), .062, .30, 0, (3800, 2400, .35), 's'),
    'k': ((290, 1750, 2350, 3400), .085, 0, 0, (2100, 1000, .70), 's'), 'g': ((270, 1650, 2300, 3400), .065, .30, 0, (1900, 1000, .35), 's'),
    'q': ((450, 1060, 2350, 3350), .090, 0, 0, (1250, 700, .75), 's'), "'": ((500, 1400, 2500, 3400), .045, .12, 0, None, 'l'),
    's': ((330, 1650, 2600, 3500), .100, 0, 0, (6900, 3600, .42), 'f'), 'z': ((300, 1650, 2600, 3500), .080, .42, 0, (6500, 3400, .20), 'f'),
    'S': ((330, 1850, 2480, 3400), .110, 0, 0, (3000, 1500, .80), 'f'), 'C': ((320, 1850, 2480, 3400), .115, 0, 0, (3300, 1700, .75), 'c'), 'J': ((290, 1850, 2480, 3400), .090, .35, 0, (3000, 1500, .40), 'c'),
    'x': ((560, 1180, 2400, 3400), .090, 0, .25, (1450, 900, .55), 'f'), 'G': ((480, 1120, 2350, 3350), .075, .50, 0, (1300, 800, .22), 'f'), 'h': (None, .065, 0, 1.0, None, 'f'),
    'f': ((330, 1100, 2300, 3400), .085, 0, 0, (5000, 6000, .16), 'f'), 'v': ((320, 850, 2200, 3300), .058, .55, 0, (2500, 3000, .05), 'l'),
    'm': ((270, 1000, 2150, 3300), .075, .62, 0, None, 'n'), 'n': ((280, 1600, 2560, 3500), .068, .62, 0, None, 'n'), 'N': ((290, 1900, 2450, 3400), .080, .58, 0, None, 'n'),
    'l': ((360, 1220, 2680, 3500), .062, .72, 0, None, 'l'), 'r': ((430, 1340, 1780, 3200), .042, .60, 0, None, 'r'), 'y': ((290, 2130, 2880, 3600), .058, .72, 0, None, 'l'),
}
#            высота, длина тракта, хрипотца, дыхание, дрожь голоса, скорость
WHO = {
    'man': (122, 1.00, .10, .16, 0, 1.0), 'man2': (142, 1.045, .22, .12, 0, 1.08), 'big': (104, .955, .30, .12, 0, .94), 'old': (132, 1.00, .46, .26, .03, .86),
    'woman': (208, 1.155, .07, .24, 0, 1.03), 'woman2': (232, 1.19, .14, .20, 0, 1.10), 'granny': (196, 1.12, .42, .30, .035, .88), 'boy': (268, 1.30, .10, .22, 0, 1.08), 'girl': (296, 1.35, .05, .26, 0, 1.05),
}


def phones(word):
    """Узбекская латиница -> фонемы: o — открытая O, o' — закрытая o, g' — G."""
    w = word.lower().replace('ʻ', "'").replace('’', "'").replace('‘', "'").replace('`', "'"); out = []; i = 0
    while i < len(w):
        two = w[i:i + 2]
        if two == 'sh': out.append('S'); i += 2
        elif two == 'ch': out.append('C'); i += 2
        elif two == "o'": out.append('o'); i += 2
        elif two == "g'": out.append('G'); i += 2
        elif two == 'ng' and (i + 2 >= len(w) or w[i + 2] not in 'aeiou'): out.append('N'); i += 2
        else:
            c = w[i]; i += 1
            if c == ':' and out: out.append(':'); continue
            c = {'o': 'O', 'j': 'J', 'w': 'v', 'c': 'k'}.get(c, c)
            if c in VOW or c in CON: out.append(c)
    return out


def say(text, who='man', style='say', seed=0, f0=None, effort=None, rate=None):
    """style: say — речь, cry — нараспев через ряды, shout — окрик, mumble — под нос. Знаки: «,» и пробел — паузы, «?» — вверх, «!» — размах, «:» — тянуть."""
    r = rng('voice', text, who, style, seed); base, tract, rough, breath, trem, sp = WHO[who]; base *= r.uniform(.94, 1.06); tract *= r.uniform(.985, 1.015)
    eff = effort if effort is not None else {'say': .42, 'cry': .86, 'shout': 1.0, 'mumble': .12}[style]; sp *= rate or {'say': 1.0, 'cry': .82, 'shout': .95, 'mumble': 1.12}[style]
    base = (f0 or base) * {'say': 1.06, 'cry': 1.62, 'shout': 1.75, 'mumble': .97}[style] * (1 if who not in ('boy', 'girl', 'woman2') else .93)
    ask, bang = text.rstrip().endswith('?'), '!' in text
    chunks = [c.split() for c in text.replace('!', ',').replace('?', ',').replace('.', ',').replace('…', ',').split(',') if c.strip()]
    seg = []                                                 # (фонема, длительность, подъём в полутонах, ударение)
    for ci, words in enumerate(chunks):
        if ci: seg.append((' ', {'cry': .20, 'shout': .10}.get(style, .16) * r.uniform(.8, 1.3), 0, 0))
        for wi, w in enumerate(words):
            ph = phones(w); vs = [i for i, p in enumerate(ph) if p in VOW]; last_word = wi == len(words) - 1
            if wi and style != 'cry': seg.append((' ', .018 * r.uniform(.5, 1.5), 0, 0))
            for i, p in enumerate(ph):
                if p == ':': continue
                stress = 1.0 if vs and i == vs[-1] else 0.0
                if p in VOW:
                    d = {'i': .062, 'u': .068, 'a': .100, 'O': .108, 'e': .092, 'o': .090, '@': .06}[p] * (1.28 if stress else .92); long = sum(1 for q in ph[i + 1:i + 5] if q == ':' and True) if i + 1 < len(ph) and ph[i + 1] == ':' else 0
                    d += .16 * long
                    if stress and last_word: d *= {'cry': 2.3, 'shout': 1.9, 'say': 1.35, 'mumble': 1.2}[style]
                    up = {'cry': 2.0, 'shout': 3.0, 'say': 2.4, 'mumble': 1.2}[style] * stress * (1.35 if bang else 1)
                else: d, up = CON[p][1] * (.9 if style == 'mumble' else 1), None
                seg.append((p, d / sp * r.uniform(.88, 1.14), up, stress))
    total = sum(s[1] for s in seg) + .10; n = N(total); m = int(total * FR) + 1; tk = np.arange(m) / FR
    F = np.zeros((4, m)); av = np.zeros(m); ah = np.zeros(m); na = np.zeros(m); pit = np.zeros(m); dip = np.ones(m); noise = np.zeros(n); t = .03; last = np.array(VOW['@'], float); F[:] = last[:, None]; pts = [(0, 0)]; nv = sum(1 for s in seg if s[0] in VOW); k = 0
    look = lambda i: next((np.array(VOW[s[0]], float) for s in seg[i + 1:i + 4] if s[0] in VOW), last)
    for i, (p, d, up, st) in enumerate(seg):
        a, b = int(t * FR), max(int(t * FR) + 1, int((t + d) * FR)); nxt = look(i)
        if p == ' ': F[:, a:b] = ((last + nxt) / 2)[:, None]
        elif p in VOW:
            v = np.array(VOW[p], float) * r.uniform(.97, 1.03, 4)
            if style == 'mumble': v = v * .68 + np.array(VOW['@']) * .32
            v[0] += 95 * eff * (1 if v[0] > 450 else .4); F[:, a:b] = v[:, None]; av[a:b] = 1; k += 1; q = k / max(nv, 1)
            fall = {'say': -3.0, 'cry': -.6, 'shout': -1.0, 'mumble': -2.4}[style] * q; e = up + fall + r.uniform(-.5, .5)
            if k == nv and ask: pts += [(t + d * .25, e), (t + d * .9, e + 5.5)]
            elif k == nv and style in ('say', 'mumble'): pts += [(t + d * .2, e), (t + d * .95, e - 4.0)]
            elif style == 'cry' and st: pts += [(t + .05, e - 1.5), (t + min(.18, d * .4), e + 1.0), (t + d * .8, e + r.uniform(-.8, .3)), (t + d, e - 2.2)]
            elif style == 'shout' and st: pts += [(t + .03, e - 1), (t + d * .35, e + 1.5), (t + d, e - 5.0)]
            else: pts += [(t + d * .5, e)]
            last = v
        else:
            loc, _, vo, br, nz, kind = CON[p]; loc = nxt if loc is None else np.array(loc, float)
            if p in 'kg': loc = np.array([loc[0], np.clip(nxt[1] * 1.12, 1050, 2300), 2350, 3400])
            F[:, a:b] = (loc * .72 + nxt * .28 if kind in 'sfc' and loc is not nxt else loc)[:, None]; av[a:b] = vo; ah[a:b] = br
            if kind == 'n': na[a:b] = 1
            if kind == 'r': dip[a:b] = .35 + .65 * np.abs(np.cos(np.pi * (np.arange(b - a) / FR) / .040))
            if nz:
                fc, bw, g = nz; fc *= tract ** .7 * r.uniform(.95, 1.05)
                if kind in 'sc':                               # смычка, взрыв, придыхание
                    hold = d * (.62 if kind == 's' else .42); at = t + hold; L = .016 if kind == 's' else d - hold; av[a:int(at * FR)] = vo * .8
                    if vo == 0: ah[int(at * FR):int((t + d) * FR) + 8] = .85 * (kind == 's'); av[int(at * FR):b] = 0
                    e = np.exp(-np.arange(N(.05)) / SR / .007) if kind == 's' else np.sin(np.linspace(0, np.pi, N(L + .01))) ** .55
                else: at = t - .006; e = np.sin(np.linspace(0, np.pi, N(d + .02))) ** .6
                w = r.standard_normal(len(e)); w = band(band(w, max(80, fc - bw / 2), fc + bw / 2, 2), fc * .62, None, 5) + band(w, fc * 1.5, fc * 2.6, 3) * .30; j = N(at); w = w[:n - j]; noise[j:j + len(w)] += w / (np.sqrt((w ** 2).mean()) + 1e-9) * e[:len(w)] * g * (.42 - .16 * eff)
        t += d
    F[:, int(t * FR):] = last[:, None]
    def sm(x, ms): k = np.exp(-.5 * (np.arange(-60, 61) / (ms / 1000 * FR)) ** 2); return np.convolve(np.pad(x, 60, 'edge'), k / k.sum(), 'valid')
    up = lambda x: arr(np.interp(np.arange(n) / SR, tk, x))
    F = np.stack([sm(f, 15 if style != 'mumble' else 20) for f in F]) * tract; av, ah, na = sm(av, 5) * dip, sm(ah, 5), sm(na, 7)
    pt = np.interp(tk, [p[0] for p in pts], [p[1] for p in pts]); pt = sm(pt, 22); vib = sm(np.clip((np.convolve(av > .9, np.ones(int(.25 * FR)) / (.25 * FR), 'full')[:m] - .85) * 6, 0, 1), 30)
    wob = smooth(m, 3.0, r, FR) * .35 + smooth(m, 11.0, r, FR) * .12; pt = pt + wob + vib * .42 * np.sin(2 * np.pi * (5.3 + r.uniform(-.4, .4)) * tk) + trem * 14 * np.sin(2 * np.pi * 4.6 * tk + 1)
    f = base * 2 ** (pt / 12); rd = np.clip(2.05 - 1.5 * eff + .28 * smooth(m, 4, r, FR) - .05 * pt + (1 - np.clip(av, 0, 1)) * .5, .38, 2.5)
    amp = av * (1 + .10 * smooth(m, 6, r, FR)) * 10 ** (.022 * pt)
    src = np.zeros(n); a_ = [up(f), up(rd), up(amp), up(ah * (.6 + breath) + av * (breath * .45 + .22 * eff))]; C.glottis(n, *(_p(x) for x in a_), _d(rough + .10 * eff), _d(SR), _p(src))
    x = arr(src); nz = up(na)
    y = arr(x); C.antires(_p(y), n, _p(full(900 * tract, n)), _p(full(160.0, n)), _d(SR)); C.reson(_p(y), n, _p(full(270 * tract, n)), _p(full(110.0, n)), _d(SR)); x = x * (1 - nz) + y * nz * .55
    wide = 1 + .55 * na + .8 * ah + .25 * (1 - eff)
    for i, (bw, lo) in enumerate(((62, 0), (82, 0), (125, 0), (190, 0))): x = arr(x); C.reson(_p(x), n, _p(up(np.clip(F[i], 180, 9000))), _p(up(bw * wide * tract)), _d(SR))
    for fr, bw in ((4300, 260), (5300, 420), (6700, 700)): x = arr(x); C.reson(_p(x), n, _p(full(fr * tract, n)), _p(full(bw, n)), _d(SR))
    k = tract ** .5                                         # крик ярче речи: окраска снята с живых выкриков в записи базара
    x = shape(x, [(100, -12 * eff), (300 * k, -5 * eff), (700 * k, 0), (1200 * k, 14 * eff), (1950 * k, 26 * eff), (2800 * k, 23 * eff), (3900 * k, 22 * eff), (6000 * k, 8 * eff), (12000, -6 * eff)]); x = x / (np.sqrt((x ** 2).mean()) + 1e-9) * .1
    voiced = np.sqrt((x[np.interp(np.arange(n) / SR, tk, av) > .8] ** 2).mean()) if (av > .8).any() else .1
    y = x + noise * voiced * .62; y = hp(y, 85)
    if style == 'mumble': y = shape(y, [(200, 0), (900, 4), (1500, 9), (2600, 8), (4200, 2), (7000, -8)])
    return fade(trim(y, -42), .004, .03)
