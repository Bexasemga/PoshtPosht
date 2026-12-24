"""Станция метро «Чорсу» под павильоном (2026-12-24): лестница, кассовый зал с турникетами, островная платформа под сводом, поезд.

Запуск: Blender -b -P generate_metro.py -- stats | export | render
Координаты Unity относительно центра павильона (ChorsuArtDresser.MetroCenter), вход с −Z, станция уходит на +Z.
Размеры M_* продублированы в ChorsuMetroBuilder.cs — менять вместе. Облик станции — свой, не копия настоящей.
"""
import math
import os
import sys
import zlib

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from mathutils import Vector  # noqa: E402

import generate_places as PL  # noqa: E402
import generate_props as P  # noqa: E402
import posht_text as TX  # noqa: E402

M_STEPS, M_RISE, M_RUN = 34, 0.18, 0.28
M_Z0 = -3.6                                 # верхняя ступень
M_F = -M_STEPS * M_RISE                     # пол станции: −6.12
M_Z1 = M_Z0 + M_STEPS * M_RUN               # низ лестницы: 5.92
M_SW = 2.3                                  # полуширина лестницы
M_VW, M_V1 = 4.6, 11.0                      # кассовый зал: полуширина, конец
M_PW, M_TW, M_L1 = 4.4, 8.3, 47.0           # платформа, стена за путями, дальний конец
M_TOP = -0.75                               # верх свода
CAR_L = 16.6


_A = lambda layer, t, **k: PL.Spec("Arch", layer, (t, t), jitter=False, **k)


class MT(PL.DT):
    """Построитель метро: камень, мрамор, ганч и плитка — из атласа архитектуры."""

    tex = {**PL.TEX, "Travertine": _A("Travertine", 1.5), "Stone": _A("Marble", 1.8)}
    tex.pop("MilkWall")
    soft = {**PL.SOFT, "~floor": (_A("FloorTile", 1.2), "Travertine"), "~floorD": (_A("FloorTileDark", 1.2), "Stone"), "~marble": (_A("Marble", 1.6), "Stone"),
            "~wall": (_A("Travertine", 1.5), "Travertine"), "~majolS": (_A("Majolica", 0.30), "Turquoise"), "~ganchW": (_A("Ganch", 0.42), "MilkWall"), "~seat": (PL._cl("IkatA", (0.5, 0.75)), "Turquoise")}


def build(col, name, lod):
    d = MT(lod=lod, seed=zlib.crc32(name.encode()))
    ASSETS[name][0](d)
    return d.finish_obj(f"SM_{name}_LOD{lod}", col)


def quad(d, pts, key, out):
    d.face([Vector(p) for p in pts], d.k(key), out=Vector(out))


def b_stairs(d):
    lod = d.lod
    # ступени: проступь и подступёнок
    for i in range(M_STEPS):
        y0, z0 = -i * M_RISE, M_Z0 + i * M_RUN
        quad(d, [(-M_SW, y0, z0), (M_SW, y0, z0), (M_SW, y0 - M_RISE, z0), (-M_SW, y0 - M_RISE, z0)], "Stone", (0, 0, 1))
        quad(d, [(-M_SW, y0 - M_RISE, z0), (M_SW, y0 - M_RISE, z0), (M_SW, y0 - M_RISE, z0 + M_RUN), (-M_SW, y0 - M_RISE, z0 + M_RUN)], "Travertine", (0, 1, 0))
        if lod == 0:
            d.bx((0, y0 - M_RISE + 0.003, z0 + M_RUN - 0.03), (2 * M_SW, 0.006, 0.05), "Cobalt" if i % 4 else "Gold")
    # стены лестницы: мрамор снизу, изразцовая полоса, белёный верх; потолок под площадью
    for s in (-1, 1):
        x = s * M_SW
        quad(d, [(x, 0.0, M_Z0), (x, 0.0, 4.4), (x, M_F, M_Z1), (x, M_F, M_Z0)], "Travertine", (-s, 0, 0))
        quad(d, [(x, 0.0, 4.4), (x, M_TOP, 4.4), (x, M_TOP, M_Z1), (x, M_F, M_Z1)], "Travertine", (-s, 0, 0))
        up = Vector((0, -M_RISE, M_RUN)).normalized()
        a, b = Vector((s * (M_SW - 0.02), 1.15 - 0.25, M_Z0)), Vector((s * (M_SW - 0.02), M_F + 1.15, M_Z1))
        if lod < 2:
            d.beam(Vector((s * (M_SW - 0.12), 0.95, M_Z0 - 0.3)), Vector((s * (M_SW - 0.12), M_F + 0.95, M_Z1)), 0.05, 0.05, "Gold")
            for k in range((9, 5)[lod]):
                t = k / ((9, 5)[lod] - 1)
                y, z = t * M_F, M_Z0 + t * (M_Z1 - M_Z0)
                d.bx((s * (M_SW - 0.12), y + 0.47, z), (0.04, 0.96, 0.04), "Metal")
        d.bx((s * (M_SW + 0.12), 0.45, (M_Z0 + 4.4) / 2), (0.24, 0.9, 4.4 - M_Z0), "Travertine")      # парапет вокруг проёма
        d.bx((s * (M_SW + 0.12), 0.93, (M_Z0 + 4.4) / 2), (0.32, 0.06, 4.4 - M_Z0 + 0.08), "Stone")
        if lod < 2:
            for i in range(5):
                d.bx((s * (M_SW + 0.246), 0.48, M_Z0 + 0.85 + i * 1.57), (0.02, 0.5, 1.2), "~majol")
    quad(d, [(-M_SW, M_TOP, 4.4), (M_SW, M_TOP, 4.4), (M_SW, M_TOP, M_Z1), (-M_SW, M_TOP, M_Z1)], "Cream", (0, -1, 0))
    quad(d, [(-M_SW, 0.0, 4.4), (M_SW, 0.0, 4.4), (M_SW, M_TOP, 4.4), (-M_SW, M_TOP, 4.4)], "TealDeep", (0, 0, -1))


PI2 = 2 * math.pi


def d_keys():
    import posht_lib as L
    return L.PALETTE


def vault(x):
    """Высота свода над платформенным залом: пологий эллипс от пят на стенах."""
    y_s = M_F + 2.9
    return y_s + (M_TOP - y_s) * math.sqrt(max(0.0, 1 - (x / M_TW) ** 2))


# ---------------------------------------------------------------- стрельчатая арка (местные оси: X — вправо, Y — вверх, лицо +Z)
def arch(w, h, n):
    """Правая половина контура арки: (x, y) от пола до вершины."""
    rise = min(h * .55, w * .62)
    hs = h - rise
    return [(w / 2, 0.0)] + [(w / 2 * (1 - t ** 1.9) ** .92 if t < 1 else 0.0, hs + rise * (1.28 * t - .28 * t * t)) for t in [i / n for i in range(n + 1)]]


def arch_fill(d, w, h, z, key, n=8):
    p = arch(w, h, n)
    for (x0, y0), (x1, y1) in zip(p, p[1:]):
        if y1 - y0 < 1e-5:
            continue
        pts = [(-x0, y0, z), (x0, y0, z), (x1, y1, z), (-x1, y1, z)]
        d.face([Vector(q) for q in (pts if x1 > 1e-4 else pts[:3])], d.k(key), out=Vector((0, 0, 1)))


def arch_band(d, w, h, b, z0, z1, key, n=8, side=None):
    """Архивольт: полоса шириной b вокруг проёма w×h, лицо на z1, до z0 — откосы."""
    a, o = arch(w, h, n), arch(w + 2 * b, h + b * 1.25, n)
    for s in (-1, 1):
        for (p, q), (u, v) in zip(zip(a, a[1:]), zip(o, o[1:])):
            P_ = lambda c, z: Vector((s * c[0], c[1], z))
            d.face([P_(p, z1), P_(q, z1), P_(v, z1), P_(u, z1)], d.k(key), out=Vector((0, 0, 1)))
            m = Vector((s * (p[0] + q[0]) / 2, (p[1] + q[1]) / 2 - h * .4, 0))
            d.face([P_(p, z0), P_(q, z0), P_(q, z1), P_(p, z1)], d.k(side or key), out=-m)
            d.face([P_(u, z0), P_(v, z0), P_(v, z1), P_(u, z1)], d.k(side or key), out=m)


def disc(d, c, r, key, n=16, a0=0.0, a1=PI2):
    x, y, z = c
    pts = [Vector((x + r * math.cos(a0 + (a1 - a0) * i / n), y + r * math.sin(a0 + (a1 - a0) * i / n), z)) for i in range(n + (0 if a1 - a0 > 6.2 else 1))]
    d.face(pts, d.k(key), out=Vector((0, 0, 1)))


def poly(d, pts, z, key):
    d.face([Vector((x, y, z)) for x, y in pts], d.k(key), out=Vector((0, 0, 1)))


def pic_dome(d, w, h, z):
    """Мозаика: купол Чорсу, солнце, арки."""
    disc(d, (0, h * .66, z), w * .33, "Gold", 24)
    disc(d, (0, h * .66, z + .004), w * .30, "Marigold", 24)
    for k in range(16):
        a = PI2 * k / 16
        poly(d, [(math.cos(a - .05) * w * .35, h * .66 + math.sin(a - .05) * w * .35), (math.cos(a) * w * .43, h * .66 + math.sin(a) * w * .43), (math.cos(a + .05) * w * .35, h * .66 + math.sin(a + .05) * w * .35)], z + .002, "Gold")
    n = 12
    R, y0 = w * .37, h * .34
    for k in range(n):                                                        # купол дольками
        a0, a1 = math.pi * k / n, math.pi * (k + 1) / n
        f = lambda a, r: (-math.cos(a) * r, y0 + math.sin(a) * r * .82)
        poly(d, [(f(a0, R)[0] * .999, y0), f(a0, R), f(a1, R), (f(a1, R)[0] * .999, y0)], z + .010, ("Turquoise", "TealDeep")[k % 2])
    poly(d, [(-R * 1.06, y0 - .10), (R * 1.06, y0 - .10), (R * 1.02, y0 + .02), (-R * 1.02, y0 + .02)], z + .014, "Gold")
    poly(d, [(-R * 1.02, h * .06), (R * 1.02, h * .06), (R * 1.02, y0 - .10), (-R * 1.02, y0 - .10)], z + .010, "Cream")
    for k in range(5):
        x = (k - 2) * R * .40
        aw, ah = R * .27, (y0 - .16 - h * .06)
        q = arch(aw, ah, 5)
        poly(d, [(x + a, h * .06 + b) for a, b in q] + [(x - a, h * .06 + b) for a, b in reversed(q[:-1])], z + .015, "Cobalt" if k % 2 else "TealDeep")
    PL.star8(d, (0, y0 + R * .82 + .07, z + .012), .07, "Gold")


def pic_anor(d, w, h, z):
    """Мозаика: гранатовое дерево."""
    poly(d, [(-.05, h * .05), (.05, h * .05), (.028, h * .55), (-.028, h * .55)], z + .004, "Terracotta")
    for k in range(9):
        s = -1 if k % 2 else 1
        y, L_ = h * (.24 + .065 * k), w * (.34 - .022 * k)
        a = Vector((s * L_, y + L_ * .42))
        poly(d, [(0, y - .02), (a.x, a.y - .012), (a.x, a.y + .012), (0, y + .02)], z + .003, "Terracotta")
        for t in (.45, .72, .95):
            c = Vector((s * L_ * t, y + L_ * .42 * t))
            for q in (-1, 1):
                v = Vector((s * .10, q * .085))
                nrm = Vector((-v.y, v.x)) * .28
                m = c + v * .5
                poly(d, [tuple(c), tuple(m + nrm), tuple(c + v), tuple(m - nrm)], z + .006, ("TileGreen", "Turquoise", "LeafBright")[(k + q) % 3])
        disc(d, (a.x, a.y - .07, z + .010), .078, "Pomegranate", 12)
        disc(d, (a.x - .02, a.y - .055, z + .012), .030, "ClothRed", 8)
        poly(d, [(a.x - .022, a.y + .0), (a.x + .022, a.y + .0), (a.x + .034, a.y + .04), (a.x, a.y + .02), (a.x - .034, a.y + .04)], z + .012, "Gold")


def pic_water(d, w, h, z):
    """Мозаика «Анхор»: волны, плакучая ива, белые птицы."""
    disc(d, (w * .14, h * .60, z), w * .15, "Marigold", 20)
    for r in range(6):
        y = h * (.05 + .055 * r)
        n = 10
        for k in range(n):
            x0 = -w * .5 + w * k / n + (.5 * w / n if r % 2 else 0)
            rr = w / n * .56
            c = (min(x0 + rr, w * .5 - rr), y)
            half = min(1.0, (w * .5) / (abs(c[0]) + rr))
            for m, key in ((1, ("Cobalt", "Turquoise", "TealDeep")[r % 3]), (.62, "ClothWhite"), (.42, ("Turquoise", "Cobalt", "RishtanTurq")[r % 3])):
                disc(d, (c[0] * half, c[1], z + .003 * r + .002 * (1 - m)), rr * m, key, 8, 0, math.pi)
    poly(d, [(-w * .27, h * .30), (-w * .20, h * .30), (-w * .19, h * .74), (-w * .235, h * .74)], z + .020, "Terracotta")
    for k in range(15):
        x = -w * .23 + (k - 7) * w * .030
        top = h * .80 - abs(k - 7) * h * .012
        L_ = h * (.36 - .012 * abs(k - 5))
        for j in range(6):
            y = top - L_ * j / 6
            xx = x + (k - 7) * .010 * j
            if abs(xx) > w * .46 or y > h * .84:
                continue
            poly(d, [(xx, y), (xx + .030, y - L_ / 11), (xx, y - L_ / 5.6), (xx - .030, y - L_ / 11)], z + .022 + .001 * (j % 2), ("TileGreen", "LeafBright", "Turquoise")[(j + k) % 3])
    for x, y, s in ((w * .02, h * .52, 1.0), (w * .24, h * .45, .8), (w * .30, h * .72, .6)):
        for q in (-1, 1):
            poly(d, [(x, y), (x + q * .10 * s, y + .075 * s), (x + q * .20 * s, y + .03 * s), (x + q * .09 * s, y + .035 * s)], z + .025, "ClothWhite")


def pic_star(d, w, h, z):
    """Гирих: звёзды в сетке."""
    r = w * .17
    for i in (-1, 0, 1):
        for j in range(4):
            y = h * .14 + j * h * .205
            if abs(i) and j == 3:
                continue
            PL.star8(d, (i * w * .30, y, z), r, "Gold"); PL.star8(d, (i * w * .30, y, z + .004), r * .82, "Cobalt" if (i + j) % 2 else "TealDeep"); PL.star8(d, (i * w * .30, y, z + .008), r * .42, "Porcelain")


def lamp_strip(d, a, b, w=.10):
    d.beam(a, b, w, .05, "MetroGlow")


THEMES = {
    "chorsu": dict(name="CHORSU", field="CobaltMaj", band="~majol", pics=(pic_dome, pic_anor, pic_star), stripe="TealDeep", star="Gold", vault="MilkWall", rib="~ganchW", col="~majolS"),
    "anhor": dict(name="ANHOR", field="RishtanTurq", band="~majolS", pics=(pic_water, pic_star, pic_water), stripe="Turquoise", star="ClothWhite", vault="MilkWall", rib="~marble", col="~marble"),
}


def wall_bays(d, L_, H, th, sign=True, bays=6):
    """Путевая стена длиной L_ и высотой H над полом платформы: пилястры, ниши с мозаикой, мукарнас, скрытый свет."""
    lod = d.lod
    B = L_ / bays
    d.bx((0, .17, .03), (L_, .34, .06), "~marble")
    d.bx((0, .355, .035), (L_, .03, .07), "Gold")
    for i in range(bays + 1):                                                 # пилястры
        x = -L_ / 2 + i * B
        d.bx((x, H / 2, .06), (.56, H, .12), "~marble")
        if lod < 2:
            d.bx((x, H * .44, .125), (.30, H * .56, .012), th["col"])
            for y, w, z in ((.24, .68, .20), (.50, .62, .165), (H - .56, .62, .165), (H - .43, .70, .21), (H - .30, .80, .26)):
                d.bx((x, y, z / 2), (w, .10 if y > 1 else .20 if y < .3 else .06, z), "Stone")
            d.bx((x, H - .60, .10), (.58, .025, .15), "Gold")
    for i in range(bays):
        x = -L_ / 2 + (i + .5) * B
        with d.at((x, .40, 0), 0):
            w, h = 2.55, 2.16
            if lod == 2:
                arch_fill(d, w, h, .03, th["field"], 4)
                continue
            n = (12, 6)[lod]
            arch_fill(d, w, h, .012, th["field"], n)
            arch_band(d, w, h, .05, .0, .070, "Gold", n)
            arch_band(d, w + .10, h + .06, .17, .0, .055, th["band"], n, "Stone")
            arch_band(d, w + .44, h + .27, .035, .0, .080, "Gold", n)
            if sign and i in (1, bays - 2):
                d.bx((0, .95, .055), (2.2, .60, .05), "ClothWhite"); d.bx((0, .95, .045), (2.30, .70, .04), "Gold")
                TX.put(lambda pts, mi, out=None: d.face([Vector((p[0], p[1], p[2])) for p in pts], mi, out=Vector((0, 0, 1))), th["name"], (0, .95, .083), .38, 1.9, d.k("DoppiBlack"))
                PL.star8(d, (0, 1.62, .03), .20, "Gold"); PL.star8(d, (0, 1.62, .036), .15, "Cobalt"); PL.star8(d, (0, 1.62, .042), .07, "Porcelain")
            elif lod == 0:
                th["pics"][i % 3](d, w, h, .022)
            for s in (-1, 1):                                                 # узкие ниши по бокам
                with d.at((s * 1.98, .0, 0), 0):
                    arch_fill(d, .46, 1.62, .010, "~ganchW", n // 2)
                    arch_band(d, .46, 1.62, .05, .0, .05, "Gold" if lod == 0 else th["band"], n // 2)
                    if lod == 0:
                        d.tb((0, .06, .05), (0, .16, .05), .07, 10, "Cobalt", r1=.10); d.tb((0, .16, .05), (0, .40, .05), .10, 10, "RishtanTurq", r1=.045); d.tb((0, .40, .05), (0, .50, .05), .045, 10, "Gold", r1=.07)
    if lod < 2:                                                               # мукарнас: три ряда стрельчатых ячеек с выносом
        for r in range((3, 1)[lod]):
            cw = .235
            m = int(L_ / cw)
            y0, z0 = H - .20 + r * .085, .07 + r * .075
            for k in range(m):
                xx = -L_ / 2 + (k + .5 + (.5 if r % 2 else 0)) * L_ / m
                if xx > L_ / 2 - cw * .4:
                    continue
                a, b = cw * .5, z0 + .075
                apex, l, rr_, ft = Vector((xx, y0 - .075, z0 - .06)), Vector((xx - a, y0 + .085, z0 - .02)), Vector((xx + a, y0 + .085, z0 - .02)), Vector((xx, y0 + .085, b))
                key = d.k(("Porcelain", th["stripe"], "Porcelain")[r])
                d.face([apex, ft, l], key, out=Vector((-.7, -.4, .6))); d.face([apex, rr_, ft], key, out=Vector((.7, -.4, .6)))
    d.bx((0, H + .10, .16), (L_, .10, .34), "Stone"); d.bx((0, H + .055, .325), (L_, .02, .02), "Gold")
    if lod < 2:
        d.bx((0, H + .165, .18), (L_, .03, .14), "MetroGlow")                  # свет, спрятанный в карнизе, моет свод


def star_on(d, x, z, r, keys):
    """Звезда на своде: в касательной плоскости."""
    y = vault(x)
    dy = (vault(x + .05) - vault(x - .05)) / .1
    T_ = Vector((1, dy, 0)).normalized(); N = Vector((dy, -1, 0)).normalized(); Z = Vector((0, 0, 1))
    for m, (rr, key) in enumerate(keys):
        for q in (0, 1):
            a = [PI2 * (i / 4 + q / 8 + .125) for i in range(4)]
            d.face([Vector((x, y, z)) + N * (.02 + .008 * m + .002 * q) + (T_ * math.cos(t) + Z * math.sin(t)) * r * rr for t in a], d.k(key), out=N)


def b_hall(d):
    """Кассовый зал: пилястры и ниши, касса с окном, турникеты, схема линий, кессоны с лампами."""
    lod = d.lod
    h1 = -2.0
    z0, z1, W = M_Z1, M_V1, M_VW
    H = h1 - M_F
    d.bx((0, M_F - 0.05, (z0 + z1) / 2), (2 * W, 0.1, z1 - z0), "~floor")
    if lod < 2:
        for s in (-1, 1):
            d.bx((s * (W - .45), M_F + .002, (z0 + z1) / 2), (.30, .006, z1 - z0), "~floorD")
        for zz in (7.3, 10.55):
            for k, (r, key) in enumerate(((.60, "Cobalt"), (.44, "Cream"), (.26, "Gold"), (.18, "TealDeep"))):
                for q in (0, 1):
                    d.face([Vector((r * math.cos(PI2 * (i / 4 + q / 8)), M_F + .005 + .002 * k + .0007 * q, zz + r * .8 * math.sin(PI2 * (i / 4 + q / 8)))) for i in range(4)], d.k(key), out=Vector((0, 1, 0)))
    quad(d, [(-W, h1, z0), (W, h1, z0), (W, h1, z1), (-W, h1, z1)], "MilkWall", (0, -1, 0))
    if lod < 2:                                                               # кессоны
        for i in range(5):
            x = -W + .92 * (i * 2 + 1) * .5 * 2 * W / (W * 1.84) * (W / 5) * 1.0 if False else -W + (i + .5) * 2 * W / 5
            d.bx((x - W / 5, h1 - .06, (z0 + z1) / 2), (.14, .12, z1 - z0), "Stone")
            for j in range(3):
                zz = z0 + (j + .5) * (z1 - z0) / 3
                if i == 0:
                    d.bx((0, h1 - .055, zz - (z1 - z0) / 6), (2 * W, .11, .14), "Stone")
                with_ring = (x, h1 - .03, zz)
                d.cyl_y((x, h1 - .05, zz), .30, .05, d.seg(16), "Gold"); d.cyl_y((x, h1 - .075, zz), .24, .03, d.seg(16), "MetroGlow")
    for s in (-1, 1):
        quad(d, [(s * W, M_F, z0), (s * W, M_F, z1), (s * W, h1, z1), (s * W, h1, z0)], "~wall", (-s, 0, 0))
        xm = s * (M_SW + W) / 2                                            # простенки по бокам лестницы
        d.bx((xm, (M_F + h1) / 2, z0 - 0.1), (W - M_SW, h1 - M_F, 0.2), "~wall")
        with d.at((s * W, M_F, (z0 + z1) / 2), -90 * s):
            d.bx((0, .16, .03), (z1 - z0, .32, .06), "~marble"); d.bx((0, .335, .035), (z1 - z0, .03, .07), "Gold")
            d.bx((0, 2.62, .03), (z1 - z0, .42, .06), "~majol")
            for y in (2.40, 2.84):
                d.bx((0, y, .04), (z1 - z0, .03, .08), "Gold")
            for x in (-2.45, 2.45):
                d.bx((x, 1.36, .05), (.34, 2.06, .10), "~marble")
        with d.at((xm, M_F, z0), 0):
            if lod < 2:
                arch_fill(d, 1.1, 2.1, .012, "~ganchW", 8); arch_band(d, 1.1, 2.1, .12, 0, .05, "~majolS", 8, "Stone")
    quad(d, [(-M_SW, M_TOP, z0), (M_SW, M_TOP, z0), (M_SW, h1, z0), (-M_SW, h1, z0)], "TealDeep", (0, 0, 1))
    # касса слева: резное дерево, окна с полукруглым вырезом, вывеска
    x = -W + 0.45
    d.bx((x, M_F + 0.55, 8.4), (0.9, 1.1, 2.6), "WoodMid"); d.bx((x + 0.05, M_F + 1.13, 8.4), (1.05, 0.06, 2.7), "~marble")
    d.bx((x, M_F + 1.72, 8.4), (0.7, 1.12, 2.5), "GlassClear"); d.bx((x, M_F + 2.45, 8.4), (0.98, 0.34, 2.74), "Cobalt")
    if lod < 2:
        for i in range(3):
            d.bx((x + .455, M_F + .55, 7.55 + i * .85), (.02, .80, .72), "~carveS")
        for i in range(4):
            d.bx((x + .36, M_F + 1.72, 7.15 + i * .833), (.05, 1.12, .05), "Gold")
        d.bx((x + .495, M_F + 2.30, 8.4), (.02, .025, 2.74), "Gold"); d.bx((x + .495, M_F + 2.60, 8.4), (.02, .025, 2.74), "Gold")
        with d.at((x + .497, M_F + 2.45, 8.4), 90):
            TX.put(lambda pts, mi, out=None: d.face([Vector((p[0], p[1], p[2])) for p in pts], mi, out=Vector((0, 0, 1))), "KASSA", (0, 0, .004), .19, 1.6, d.k("ClothWhite"))
        d.bx((x - .1, M_F + 1.27, 8.0), (.30, .22, .34), "DoppiBlack"); d.bx((x - .1, M_F + 1.22, 8.75), (.24, .10, .30), "Metal")
    # турникеты: тумбы со скруглённой крышкой и стеклянными створками
    for i in range(5):
        x = -2.9 + i * 1.45
        d.bx((x, M_F + 0.50, 9.6), (0.24, 1.0, 1.3), "Silver"); d.bx((x, M_F + .06, 9.6), (.28, .12, 1.34), "CastIron")
        d.tb((x, M_F + 1.0, 8.95), (x, M_F + 1.0, 10.25), .13, d.seg(14), "Cobalt")
        if lod < 2:
            d.bx((x, M_F + 1.135, 9.1), (0.12, 0.012, 0.2), "LedBlue")
            d.bx((x, M_F + .62, 9.6), (.25, .03, 1.31), "Gold")
            if i < 4:
                for q in (-1, 1):                                              # створки раскрыты вдоль прохода
                    d.bx((x + .725 + q * .56, M_F + .72, 9.72), (.02, .50, .34), "GlassClear")
    for s in (-1, 1):
        for y in (.3, .62, .95):
            d.tb((s * 3.05, M_F + y, 9.6), (s * W, M_F + y, 9.6), .025, 8, "Gold" if y > .9 else "Silver")
    # схема линий на правой стене: названия — только наши две станции
    if lod < 2:
        with d.at((W - .07, M_F + 1.45, 8.45), -90):
            d.bx((0, 0, 0), (2.5, 1.42, .05), "Gold"); d.bx((0, 0, .012), (2.40, 1.32, .05), "Cream")
            for k, (key, pts) in enumerate((("ClothRed", ((-1.0, .30), (-0.3, .05), (1.0, .05))), ("Cobalt", ((-0.95, -.42), (0.1, .05), (0.5, .42), (1.0, .42))), ("TealDeep", ((-0.35, -.5), (-0.35, .42), (0.6, -.36))))):
                for a, b in zip(pts, pts[1:]):
                    d.beam((a[0], a[1], .045 + .004 * k), (b[0], b[1], .045 + .004 * k), 0.012, 0.055, key, up=(0, 0, 1)) if False else d.beam((a[0], a[1], .045 + .004 * k), (b[0], b[1], .045 + .004 * k), .055, .012, key, up=(0, 0, 1))
                for a in pts:
                    d.tb((a[0], a[1], .05), (a[0], a[1], .066), .055, 14, key); d.tb((a[0], a[1], .06), (a[0], a[1], .070), .036, 14, "ClothWhite")
            for t, x_, y_ in (("CHORSU", -.72, -.30), ("ANHOR", .30, .22)):
                TX.put(lambda pts, mi, out=None: d.face([Vector((p[0], p[1], p[2])) for p in pts], mi, out=Vector((0, 0, 1))), t, (x_, y_, .042), .10, .6, d.k("DoppiBlack"))


def b_platform(d, theme="chorsu"):
    """Платформенный зал: островная платформа, свод с рёбрами и звёздами, путевые стены с мозаикой, колонны-цветки, люстры."""
    lod = d.lod
    th = THEMES[theme]
    z0, z1, TR = M_V1, M_L1, M_F - 1.15
    L_ = z1 - z0
    zc = (z0 + z1) / 2
    d.bx((0, M_F - 0.1, zc), (2 * M_PW, 0.2, L_), "~floor")
    if lod < 2:
        for i in range(18):
            zz = z0 + 1.0 + i * 2.0
            if any(abs(zz - q) < 1.0 for q in COLS):
                continue
            for k, (r, key) in enumerate(((0.66, "Cobalt"), (0.50, "Cream"), (0.34, th["stripe"]), (.18, "Gold"))):
                for q in (0, 1):
                    d.face([Vector((r * math.cos(PI2 * (j / 4 + q / 8)), M_F + .004 + .002 * k + .0007 * q, zz + r * math.sin(PI2 * (j / 4 + q / 8)))) for j in range(4)], d.k(key), out=Vector((0, 1, 0)))
        for x in (-1.25, 1.25, -3.25, 3.25):
            d.bx((x, M_F + 0.002, zc), (0.22, 0.006, L_), "~floorD")
    for s in (-1, 1):
        d.bx((s * (M_PW - 0.02), M_F - 0.65, zc), (0.06, 1.0, L_), "ConcreteDark")
        d.bx((s * (M_PW - 0.55), M_F + 0.003, zc), (0.16, 0.012, L_), "Marigold")                        # линия безопасности с пупырышками
        if lod == 0:
            for i in range(int(L_ / .25)):
                d.bx((s * (M_PW - .55), M_F + .011, z0 + .125 + i * .25), (.10, .008, .05), "Marigold")
        d.bx((s * (M_PW - 0.08), M_F + 0.003, zc), (0.16, 0.014, L_), "Stone")
        d.bx((s * (M_PW + 0.21), M_F - 0.06, zc), (0.46, 0.13, L_), "Stone")                             # свес плиты к вагону: зазор у дверей 13 см
        quad(d, [(s * M_PW, TR, z0), (s * M_TW, TR, z0), (s * M_TW, TR, z1), (s * M_PW, TR, z1)], "PaveDark", (0, 1, 0))
        xc = s * (M_PW + M_TW) / 2
        for r in (-0.72, 0.72):
            d.bx((xc + r, TR + 0.12, zc), (0.07, 0.14, L_), "Silver")
        if lod == 0:
            for i in range(int(L_ / 0.9)):
                d.bx((xc, TR + 0.03, z0 + 0.45 + i * 0.9), (2.2, 0.07, 0.22), "WoodDark")
        x = s * M_TW
        quad(d, [(x, TR, z0), (x, TR, z1), (x, M_F + 2.95, z1), (x, M_F + 2.95, z0)], "~wall", (-s, 0, 0))
        with d.at((x, M_F, zc), -90 * s):
            wall_bays(d, L_, 2.86, th)
    # свод: гладкие пролёты, рёбра из ганча, пояса звёзд
    n = (28, 14, 6)[lod]
    xs = [-M_TW * math.cos(math.pi * i / n) for i in range(n + 1)]
    ribs = 9
    for a, b in zip(xs, xs[1:]):
        m = (a + b) / 2
        quad(d, [(a, vault(a), z0), (b, vault(b), z0), (b, vault(b), z1), (a, vault(a), z1)], th["vault"], (-m * 0.2, -1, 0))
        if lod < 2:
            for i in range(ribs):
                zz = z0 + 0.25 + i * (L_ - 0.5) / (ribs - 1)
                d.beam((a, vault(a) - 0.07, zz), (b, vault(b) - 0.07, zz), 0.52, 0.16, "Stone")
                d.beam((a, vault(a) - 0.155, zz), (b, vault(b) - 0.155, zz), 0.30, 0.02, th["rib"])
                if lod == 0:
                    for q in (-.19, .19):
                        d.beam((a, vault(a) - 0.16, zz + q), (b, vault(b) - 0.16, zz + q), 0.03, 0.03, "Gold")
    if lod < 2:
        for i in range(ribs - 1):
            zz = z0 + .25 + (i + .5) * (L_ - .5) / (ribs - 1)
            for x, r in ((0, 1.15), (-2.9, .72), (2.9, .72), (-5.3, .62), (5.3, .62)):
                star_on(d, x, zz, r, ((1, th["star"]), (.88, "Cobalt" if theme == "chorsu" else "RishtanTurq"), (.60, th["star"]), (.50, "Porcelain"), (.24, th["stripe"])))
            if lod == 0:
                for x in (-4.1, 4.1, -1.65, 1.65):
                    star_on(d, x, zz, .22, ((1, "Gold"), (.7, th["stripe"])))
    # торцы: южный с проёмом из кассового зала, северный глухой с панно; порталы тоннелей — чёрные
    for zz, nz, hole in ((z0, 1, True), (z1, -1, False)):
        for a, b in zip(xs, xs[1:]):
            m = abs((a + b) / 2)
            lo = M_F + 4.12 if hole and m < M_VW * 0.75 else M_F if m < M_PW else M_F + 2.75
            va, vb = vault(a), vault(b)
            if max(va, vb) > lo:
                quad(d, [(a, lo, zz), (b, lo, zz), (b, max(vb, lo), zz), (a, max(va, lo), zz)], "~wall", (0, 0, nz))
        for s in (-1, 1):
            quad(d, [(s * M_PW, TR, zz + nz * 0.01), (s * M_TW, TR, zz + nz * 0.01), (s * M_TW, M_F + 2.75, zz + nz * 0.01), (s * M_PW, M_F + 2.75, zz + nz * 0.01)], "SootDark", (0, 0, nz))
            if lod < 2:
                with d.at((s * (M_PW + M_TW) / 2, TR, zz + nz * .012), 0 if nz > 0 else 180):
                    arch_band(d, 3.3, 3.55, .16, 0, .14, "Stone", 10); arch_band(d, 3.62, 3.71, .05, 0, .17, "Gold", 10)
            d.bx((s * (M_PW + M_TW) / 2, M_F + 2.8, zz + nz * 0.08), (M_TW - M_PW, 0.14, 0.16), "Gold")
    with d.at((0, M_F, z1 - .01), 180):                                        # большое панно
        if lod < 2:
            arch_fill(d, 5.6, 3.7, .02, th["field"], 14); arch_band(d, 5.6, 3.7, .08, 0, .12, "Gold", 14); arch_band(d, 5.76, 3.8, .34, 0, .10, th["band"], 14, "Stone"); arch_band(d, 6.44, 4.22, .06, 0, .13, "Gold", 14)
            with d.at((0, .25, 0), 0):
                th["pics"][0](d, 5.0, 3.1, .03)
        else:
            arch_fill(d, 5.8, 3.8, .04, th["field"], 5)
    # колонны-цветки
    for zz in COLS:
        d.cyl_y((0, M_F, zz), .62, .10, d.seg(16), "~marble"); d.cyl_y((0, M_F + .10, zz), .54, .10, d.seg(16), "Gold", r1=.46)
        top = vault(0)
        k8 = 8 if lod else 16
        d.tb((0, M_F + .20, zz), (0, top - 1.75, zz), .40, k8, "~marble", r1=.36)
        if lod < 2:
            for y, h in ((M_F + 1.0, .9),):
                d.tb((0, y, zz), (0, y + h, zz), .404, k8, th["col"], r1=.394)
            for y in (M_F + .98, M_F + 1.90, top - 1.80):
                d.tb((0, y, zz), (0, y + .05, zz), .425, k8, "Gold")
        prof = ((.36, 1.75), (.44, 1.30), (.66, .85), (1.05, .45), (1.65, .14), (2.0, .02))
        for (r0, h0), (r1, h1) in zip(prof, prof[1:]):                          # чаша раскрывается в свод лепестками
            m = (16, 12, 8)[lod]
            for q in range(m):
                a0, a1 = PI2 * q / m, PI2 * (q + 1) / m
                P_ = lambda a, r, h: Vector((math.cos(a) * r, top - h, zz + math.sin(a) * r))
                am = (a0 + a1) / 2
                d.face([P_(a0, r0, h0), P_(a1, r0, h0), P_(a1, r1, h1), P_(a0, r1, h1)], d.k("Porcelain" if q % 2 else th["stripe"]), out=Vector((math.cos(am), -.8, math.sin(am))))
    # люстры-цветки
    for i in range(4):
        zz = z0 + L_ * (i + 0.5) / 4
        y = vault(0)
        d.tb((0, y, zz), (0, y - 0.70, zz), 0.03, 6, "Gold")
        d.tb((0, y - .06, zz), (0, y, zz), .20, d.seg(16), "Gold", r1=.30)
        d.tb((0, y - 0.70, zz), (0, y - .80, zz), .10, d.seg(16), "Gold", r1=.18)
        d.ring((0, y - .92, zz), .74, .022, d.seg(28), "Gold", axis="y"); d.ring((0, y - .78, zz), .42, .018, d.seg(22), "Gold", axis="y")
        k = (14, 8, 0)[lod]
        for j in range(k):
            q = PI2 * j / k
            c, s = math.cos(q), math.sin(q)
            d.tb((.12 * c, y - .75, zz + .12 * s), (.74 * c, y - .92, zz + .74 * s), .010, 5, "Gold")
            d.tb((.74 * c, y - .92, zz + .74 * s), (.74 * c, y - .86, zz + .74 * s), .03, 8, "Gold", r1=.07)
            d.sp((.74 * c, y - .79, zz + .74 * s), .085, "MetroGlow", segs=10, rings=7, sc=(1, 1.15, 1))
            if lod == 0:                                                       # хрустальные подвески
                for m in range(3):
                    d.sp((.74 * c, y - .98 - .05 * m, zz + .74 * s), .016 - .003 * m, "Porcelain", segs=6, rings=4, sc=(1, 1.4, 1))
        d.sp((0, y - .98, zz), 0.24, "MetroGlow", segs=d.seg(18), rings=8, sc=(1, 0.75, 1))
        d.sp((0, y - 1.19, zz), .045, "Gold", segs=8, rings=6)
    # скамьи: мраморные тумбы, гнутая рейка, спинка
    for zz in (17.5, 29.0, 40.5):
        for q in (-1.05, 0, 1.05):
            d.bx((0, M_F + 0.19, zz + q), (0.52, 0.38, 0.16), "~marble"); d.bx((0, M_F + .60, zz + q), (.05, .44, .06), "CastIron")
        for sx in (-1, 1):
            for m in range(4):
                d.bx((sx * (.06 + .062 * m), M_F + .41 + (.006 * m), zz), (.052, .035, 2.6), "WoodLight")
            for m in range(3):
                d.bx((sx * (.035 + .008 * m), M_F + .56 + .11 * m, zz), (.024, .085, 2.6), "WoodMid")
        for q in (-1.32, 1.32):
            d.tb((-.28, M_F + .44, zz + q), (.28, M_F + .44, zz + q), .022, 8, "Gold")


COLS = (21.0, 25.2, 32.8, 37.0)
SPANS = ((-8.12, -6.65), (-5.35, -2.65), (-1.35, 1.35), (2.65, 5.35), (6.65, 8.12))
CF, CW = 0.98, 2.75                                                            # пол салона над головкой рельса, ширина вагона


def b_car(d):
    """Вагон 16.6 м, выдуманный: борт с бирюзовой полосой, внутри диваны с икатом, поручни, лампы, схема. Низ колёс — y = 0, нос по +Z."""
    lod = d.lod
    W, L_ = CW, CAR_L
    d.bx((0, 0.70, 0), (W - 0.3, 0.4, L_ - 0.6), "SootDark")
    d.bx((0, CF - .03, 0), (W - .04, .06, L_ - .1), "TrimGrey")
    if lod < 2:
        d.bx((0, CF + .003, 0), (.9, .006, L_ - .4), "~floorD")
    for s in (-1, 1):
        x = s * W / 2
        for a, b in SPANS:                                                      # борт ниже окон: снаружи краска, внутри светлая панель
            zc, w = (a + b) / 2, b - a
            d.bx((x - s * .03, 1.28, zc), (.06, .98, w), "Porcelain"); d.bx((x - s * .075, 1.40, zc), (.03, .86, w), "Cream")
            d.bx((x + s * .002, 1.33, zc), (.012, .26, w), "Turquoise"); d.bx((x + s * .004, 1.485, zc), (.012, .035, w), "Gold"); d.bx((x + s * .004, 1.18, zc), (.012, .02, w), "Gold")
            d.bx((x - s * .045, 1.80, zc), (.13, .05, w), "Silver"); d.bx((x - s * .045, 2.74, zc), (.10, .05, w), "Silver")
            for q in (a + .09, b - .09):
                d.bx((x - s * .045, 2.27, q), (.10, .92, .18), "Porcelain")
            if w > 2:
                d.bx((x - s * .045, 2.27, zc), (.07, .92, .07), "Silver")
            d.bx((x - s * .045, 2.27, zc), (.012, .92, w - .3), "GlassClear")
        d.bx((x - s * .05, 2.97, 0), (.10, .42, L_ - .02), "Porcelain")
        d.bx((x + s * .002, 2.86, 0), (.012, .05, L_ - .02), "Turquoise")
        if lod < 2:
            for zz in (-6.0, -2.0, 2.0, 6.0):
                for q in (-.67, .67):
                    d.bx((x - s * .045, 1.95, zz + q), (.115, 1.96, .035), "Gold" if lod == 0 else "Silver")
                d.bx((x - s * .02, CF - .01, zz), (.16, .03, 1.30), "Silver")
    # крыша и потолок
    k = d.seg(10)
    prev = None
    for i in range(k + 1):
        a = math.pi * i / k
        p = (-math.cos(a) * W / 2, 3.16 + math.sin(a) ** .8 * .36)
        if prev:
            quad(d, [(prev[0], prev[1], -L_ / 2), (p[0], p[1], -L_ / 2), (p[0], p[1], L_ / 2), (prev[0], prev[1], L_ / 2)], "Porcelain", ((p[0] + prev[0]) / 2, 1, 0))
        prev = p
    quad(d, [(-W / 2 + .1, 3.14, -L_ / 2), (W / 2 - .1, 3.14, -L_ / 2), (W / 2 - .1, 3.14, L_ / 2), (-W / 2 + .1, 3.14, L_ / 2)], "MilkWall" if False else "Cream", (0, -1, 0))
    for s in (-1, 1):
        d.beam((s * .62, 3.12, -L_ / 2 + .5), (s * .62, 3.12, L_ / 2 - .5), .22, .04, "TrainGlow")
        quad(d, [(s * (W / 2 - .1), 2.80, -L_ / 2 + .1), (s * (W / 2 - .1), 2.80, L_ / 2 - .1), (s * (W / 2 - .34), 3.14, L_ / 2 - .1), (s * (W / 2 - .34), 3.14, -L_ / 2 + .1)], "TrimBeige", (-s, -1, 0))
    # торцы: снаружи лоб с кабинным стеклом и фарами, внутри стенка с дверью
    for s in (-1, 1):
        z = s * L_ / 2
        d.bx((0, 1.28, z - s * .06), (W, .98, .12), "Porcelain"); d.bx((0, 1.33, z + s * .004), (W, .26, .012), "Turquoise"); d.bx((0, 1.485, z + s * .006), (W, .035, .012), "Gold")
        d.bx((0, 3.0, z - s * .06), (W, .44, .12), "Porcelain")
        for x in (-W / 2 + .12, -.42, .42, W / 2 - .12):
            d.bx((x, 2.27, z - s * .06), (.24 if abs(x) > 1 else .08, 1.02, .12), "Porcelain")
        for x in (-.84, 0, .84):
            d.bx((x, 2.27, z - s * .05), (.78, 1.0, .02), "GlassDark")
        d.bx((0, 3.02, z + s * .004), (1.0, .20, .012), "DoppiBlack")
        for x in (-0.98, 0.98):
            d.tb((x, 1.05, z - s * .01), (x, 1.05, z + s * 0.05), 0.15, d.seg(16), "Silver"); d.tb((x, 1.05, z), (x, 1.05, z + s * 0.06), 0.115, d.seg(16), "MetroGlow" if s > 0 else "ClothRed")
        d.bx((0, .72, z + s * .02), (1.9, .22, .10), "CastIron")
        if lod < 2:
            zi = z - s * .13
            d.bx((0, 1.98, zi), (W - .2, 2.0, .02), "Cream"); d.bx((0, 1.93, zi - s * .015), (.80, 1.90, .02), "TealDeep"); d.bx((0, 2.30, zi - s * .028), (.46, .80, .01), "GlassDark"); d.bx((.30, 1.90, zi - s * .04), (.03, .16, .04), "Gold")
    # салон
    if lod < 2:
        for s in (-1, 1):
            x = s * W / 2
            for a, b in SPANS:
                zc, w = (a + b) / 2, b - a - .10
                d.bx((x - s * .30, CF + .20, zc), (.42, .34, w - .06), "TrimGrey")
                n = max(1, round(w / .54))
                for i in range(n):                                             # сиденья: подушка и спинка на каждого
                    zz = zc - w / 2 + (i + .5) * w / n
                    q = w / n - .035

                    def soft(a_, b_, zz=zz, q=q, x=x, s=s):
                        e = (min(1, min(a_, 1 - a_) * 6) * min(1, min(b_, 1 - b_) * 6)) ** .5
                        return Vector((x - s * (.10 + .43 * a_), CF + .39 + .065 * e, zz + (b_ - .5) * q))

                    def back(a_, b_, zz=zz, q=q, x=x, s=s):
                        e = (min(1, min(a_, 1 - a_) * 6) * min(1, min(b_, 1 - b_) * 6)) ** .5
                        return Vector((x - s * (.095 + .055 * e + .05 * (1 - a_)), CF + .46 + .38 * a_, zz + (b_ - .5) * q))
                    m = (6, 2)[lod]
                    d.tgrid(m, m, soft, ("Cloth", "IkatA"), lambda a_, b_: (b_ * .9, a_ * .7), "Turquoise", (0, 1, 0))
                    d.tgrid(m, m, back, ("Cloth", "IkatA"), lambda a_, b_: (b_ * .9, a_ * .7 + .7), "Turquoise", (-s, .2, 0))
                for zz in (zc - w / 2 - .02, zc + w / 2 + .02):                 # стойки у дверей
                    if abs(zz) > 7.9:
                        continue
                    d.tb((x - s * .55, CF, zz), (x - s * .55, 3.13, zz), .018, d.seg(10), "Gold"); d.tb((x - s * .12, CF + .78, zz), (x - s * .55, CF + .78, zz), .016, 8, "Gold")
                    d.bx((x - s * .33, CF + .60, zz), (.40, .34, .018), "GlassClear")
            d.tb((x - s * .62, CF + 1.93, -L_ / 2 + .5), (x - s * .62, CF + 1.93, L_ / 2 - .5), .016, 8, "Gold")
            if lod == 0:
                for i in range(26):                                            # петли-поручни
                    zz = -7.4 + i * .592
                    d.bx((x - s * .62, CF + 1.84, zz), (.022, .17, .035), "Leather"); d.ring((x - s * .62, CF + 1.70, zz), .055, .010, 12, "Cream", axis="z" if False else "x")
            for zz in (-6.0, -2.0, 2.0, 6.0):                                   # схема над дверями
                with d.at((x - s * .105, 2.96, zz), -90 * s):
                    d.bx((0, 0, 0), (1.2, .24, .012), "ClothWhite"); d.bx((0, 0, .008), (1.02, .022, .008), "Cobalt")
                    if lod == 0:
                        for t in range(7):
                            d.tb((-.48 + .16 * t, 0, .010), (-.48 + .16 * t, 0, .017), .024, 10, "ClothRed" if t in (1, 4) else "Cobalt")
            if lod == 0:
                for k_, (a, b) in enumerate(SPANS[1:4]):                          # плакаты на простенках
                    for zz in ((a + b) / 2,):
                        with d.at((x - s * .108, 2.96, zz), -90 * s):
                            d.bx((0, 0, 0), (1.5, .26, .010), ("Marigold", "RosePink", "Turquoise")[k_]); disc(d, (-.52, 0, .008), .09, "ClothRed"); poly(d, [(-.3, -.05), (.6, -.05), (.6, -.015), (-.3, -.015)], .008, "ClothWhite"); poly(d, [(-.3, .02), (.4, .02), (.4, .07), (-.3, .07)], .008, "ClothWhite")
    if lod == 0:
        for zz in (-5.6, -3.6, 3.6, 5.6):
            for x in (-0.72, 0.72):
                d.tb((x - 0.06, 0.42, zz), (x + 0.06, 0.42, zz), 0.42, 18, "CastIron")
            d.bx((0, .42, zz), (1.8, .12, .12), "CastIron")
        for zz in (-4.6, 4.6):
            d.bx((0, .46, zz), (1.9, .18, 2.6), "SootDark")


def b_door(d):
    """Створка двери вагона 0.65×1.96: тёплая бирюза, окно, золотая кромка. Низ — y = 0, середина — в нуле, вдоль Z."""
    d.bx((0, .34, 0), (.045, .68, .648), "TealDeep"); d.bx((0, 1.86, 0), (.045, .20, .648), "TealDeep")
    for q in (-.265, .265):
        d.bx((0, 1.22, q), (.045, 1.10, .118), "TealDeep")
    d.bx((0, 1.22, 0), (.012, 1.10, .42), "GlassClear")
    d.bx((0, 1.0, .318), (.05, 1.95, .014), "SootDark"); d.bx((0, .52, 0), (.05, .03, .648), "Gold")
    if d.lod < 2:
        for y in (.67, 1.77):
            d.bx((0, y, 0), (.052, .02, .42), "Silver")


def b_tunnel(d):
    """Звено тоннеля 12 м вокруг пути (x = 0, головка рельса — y = 0): тюбинги, кабели, лампы, мостки."""
    lod = d.lod
    n = (18, 12, 8)[lod]
    R, cy = 2.75, 1.75
    a0, a1 = math.radians(-46), math.radians(226)
    pts = [(math.cos(a0 + (a1 - a0) * i / n) * R, cy + math.sin(a0 + (a1 - a0) * i / n) * R) for i in range(n + 1)]
    for p, q in zip(pts, pts[1:]):
        m = Vector(((p[0] + q[0]) / 2, (p[1] + q[1]) / 2 - cy, 0))
        quad(d, [(p[0], p[1], -6), (q[0], q[1], -6), (q[0], q[1], 6), (p[0], p[1], 6)], "ConcreteDark", -m)
        if lod < 2:
            for i in range(8):
                z = -5.25 + i * 1.5
                f = .945
                P_ = lambda c, k, zz: Vector((c[0] * k, cy + (c[1] - cy) * k, zz))
                d.face([P_(p, f, z - .11), P_(q, f, z - .11), P_(q, f, z + .11), P_(p, f, z + .11)], d.k("Concrete"), out=-m)
                for sg in (-1, 1):
                    d.face([P_(p, f, z + sg * .11), P_(q, f, z + sg * .11), P_(q, 1, z + sg * .11), P_(p, 1, z + sg * .11)], d.k("SootDark"), out=Vector((0, 0, sg)))
    quad(d, [(-2.0, -.24, -6), (2.0, -.24, -6), (2.0, -.24, 6), (-2.0, -.24, 6)], "PaveDark", (0, 1, 0))
    for r in (-.72, .72):
        d.bx((r, -.12, 0), (.07, .14, 12), "Silver")
    if lod < 2:
        for i in range(13):
            d.bx((0, -.2, -5.54 + i * .923), (2.2, .07, .22), "WoodDark")
        for s in (-1, 1):
            for k in range(4):
                d.tb((s * 2.45, 1.0 + k * .13, -6), (s * 2.45, 1.0 + k * .13, 6), .035, 6, ("DoppiBlack", "Rubber", "ClothRed", "DoppiBlack")[k])
            for zz in (-3, 3):
                d.bx((s * 2.42, 2.55, zz), (.10, .16, .60), "MetroGlow"); d.bx((s * 2.46, 2.66, zz), (.16, .05, .70), "CastIron")
        d.bx((-2.02, .42, 0), (.62, .06, 12), "Metal"); d.tb((-1.74, 1.35, -6), (-1.74, 1.35, 6), .02, 6, "Marigold")
        for i in range(5):
            d.tb((-1.74, .42, -4.8 + i * 2.4), (-1.74, 1.35, -4.8 + i * 2.4), .018, 5, "Marigold")


def b_sign(d):
    """Вывеска второго павильона: накладка на фриз поверх CHORSU (лицо −Z)."""
    d.bx((0, 4.2, -5.325), (6.2, .5, .03), "Gold"); d.bx((0, 4.42, -5.345), (6.2, .02, .02), "Cobalt"); d.bx((0, 3.98, -5.345), (6.2, .02, .02), "Cobalt")
    TX.put(d.face, "ANHOR", (0, 4.2, -5.346), .36, 5.6, d.k("DoppiBlack"), side=-1)


ASSETS = {"Metro_Stairs": (b_stairs, 2, "metro"), "Metro_Hall": (b_hall, 2, "metro"), "Metro_Platform": (b_platform, 2, "metro"), "Metro_Car": (b_car, 3, "metro"),
          "Metro_PlatformB": (lambda d: b_platform(d, "anhor"), 2, "metro"), "Metro_Door": (b_door, 2, "metro"), "Metro_Tunnel": (b_tunnel, 2, "metro"), "Metro_SignB": (b_sign, 2, "metro")}
_DOORS = [("Metro_Door", 6.35 - 1.33, 24 + z + s * .335, 0 if s > 0 else 180, M_F - .96 + CF) for z in (-6, -2, 2, 6) for s in (-1, 1)]
_ALL = [("Metro_Stairs", 0, 0, 0), ("Metro_Hall", 0, 0, 0), ("Metro_Platform", 0, 0, 0), ("Metro_Car", 6.35, 24, 0, M_F - 1.15 + 0.19), ("Metro_Car", 6.35, 41, 0, M_F - 1.15 + 0.19)]
LAYOUTS = {
    "platform": (_ALL, ((-2.6, M_F + 1.9, 12.6), (0.8, M_F + 1.9, 40.0)), 20, 80.0),
    "hall": (_ALL, ((1.6, M_F + 2.3, M_Z1 - 1.6), (-0.4, M_F + 1.4, 12.0)), 18, 80.0),
    "platformB": ([(("Metro_PlatformB" if n[0] == "Metro_Platform" else n[0]),) + n[1:] for n in _ALL], ((-2.6, M_F + 1.9, 13.6), (3.0, M_F + 1.9, 40.0)), 20, 80.0),
    "wall": (_ALL[:3], ((-3.4, M_F + 1.7, 27.0), (-8.3, M_F + 1.4, 24.5)), 20, 80.0),
    "column": (_ALL[:3], ((-2.7, M_F + 1.6, 16.0), (.4, M_F + 2.6, 24.0)), 18, 80.0),
    "cabin": ([("Metro_Car", 0, 0, 0)], ((.35, CF + 1.6, -7.0), (-.3, CF + 1.0, 4.0)), 17, 20.0),
    "car": ([("Metro_Car", 0, 0, 0)], ((6.0, 2.8, 14.5), (0, 1.8, 2.0)), 26, 20.0),
    "tunnel": ([("Metro_Tunnel", 0, z, 0) for z in (0, 12, 24, 36)], ((.6, 1.9, -5.0), (0, 1.6, 20.0)), 22, 60.0),
    "stairs": (_ALL, ((0.3, 1.7, -7.0), (0, -3.0, 5.0)), 22, 80.0),
}


def _hook():
    P.ASSETS, P.LAYOUTS, P.RENDER_SUB, P.build = ASSETS, LAYOUTS, "metro", build
    P.HANGING = set(ASSETS)


if __name__ == "__main__":
    _hook()
    args = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    cmd, rest = (args[0] if args else "stats"), (args[1:] or None)
    if cmd == "export":
        P.export_all(rest)
    elif cmd == "render":
        import render_previews as RP, bpy
        real = RP.studio

        def lit(col, size=30.0):                                    # под землёй студийного солнца нет: точечные лампы у люстр
            real(col, size)
            for o in list(bpy.data.objects):
                if o.type == "MESH" and ("floor" in o.name.lower() or "ground" in o.name.lower() or "plane" in o.name.lower()):
                    bpy.data.objects.remove(o)
            import posht_lib as L
            for z in (3.0, 8.5, 15.5, 24.5, 33.5, 42.5):
                li = bpy.data.lights.new("m", "POINT"); li.energy = 420; li.shadow_soft_size = 0.6; li.color = (1, 0.9, 0.75)
                ob = bpy.data.objects.new("m", li); ob.location = L.U(0, M_F + 3.4 if z > 6 else -1.5, z); col.objects.link(ob)
        RP.studio = lit
        print("RENDERS", P.render(rest))
    else:
        P.stats(rest)
