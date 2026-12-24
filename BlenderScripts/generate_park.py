"""Парк «Анхор» у второй станции метро (2026-12-24): колесо обозрения, горбатый мост, набережная, ротонда, лебеди-лодки, шары, арка.

Запуск: Blender -b -P generate_park.py -- stats | export | render
Размеры моста и набережной продублированы в ChorsuParkBuilder.cs — менять вместе. Канал вымышленный, не копия места.
"""
import math
import os
import sys
import zlib

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from mathutils import Vector  # noqa: E402

import generate_feast as FE  # noqa: E402
import generate_metro as MM  # noqa: E402
import generate_places as PL  # noqa: E402
import generate_props as P  # noqa: E402
import posht_text as TX  # noqa: E402

PI2 = 2 * math.pi
WHEEL_R, WHEEL_H, CABINS = 13.0, 15.6, 16
BR_L, BR_W, BR_H = 13.0, 3.4, 1.35                                            # мост: длина вдоль Z, ширина, горб


def build(col, name, lod):
    d = MM.MT(lod=lod, seed=zlib.crc32(name.encode()))
    ASSETS[name][0](d)
    return d.finish_obj(f"SM_{name}_LOD{lod}", col)


def b_wheel(d):
    """Обод колеса (вращается вокруг X, ось — в нуле): два кольца, спицы, лампочки."""
    lod = d.lod
    n = (CABINS * 4, CABINS * 2, CABINS)[lod]
    for sx in (-1, 1):
        for R, r, key in ((WHEEL_R, .11, "Porcelain"), (WHEEL_R * .86, .07, "Turquoise"), (WHEEL_R * .34, .07, "Gold")):
            pts = [Vector((sx * .95, math.cos(PI2 * i / n) * R, math.sin(PI2 * i / n) * R)) for i in range(n)]
            for i in range(n):
                d.tb(tuple(pts[i]), tuple(pts[(i + 1) % n]), r, (8, 6, 4)[lod], key, cap=False)
        for R, key in ((WHEEL_R - .20, "LedBlue"), (WHEEL_R * .86 - .16, "LedRose"), (WHEEL_R * .34 + .15, "BulbGlow")):
            for i in range(n):
                p0, p1 = (Vector((sx * 1.06, math.cos(PI2 * j / n) * R, math.sin(PI2 * j / n) * R)) for j in (i, i + 1))
                d.tb(tuple(p0), tuple(p1), .045, (6, 4, 3)[lod], key, cap=False)
        for k in range(CABINS):
            a = PI2 * k / CABINS
            u = Vector((0, math.cos(a), math.sin(a)))
            d.tb(tuple(Vector((sx * .56, 0, 0)) + u * WHEEL_R * .40), tuple(Vector((sx * 1.0, 0, 0)) + u * WHEEL_R * .82), .035, (5, 4, 3)[lod], ("BulbGlow", "LedRose")[k % 2])
            d.tb((sx * .35, 0, 0), tuple(Vector((sx * .95, 0, 0)) + u * WHEEL_R), .05, (6, 5, 3)[lod], "Porcelain" if k % 2 else "Turquoise")
            if lod < 2:
                for q in (0, 1):                                                # раскосы между кольцами
                    a2 = a + (q * 2 - 1) * PI2 / CABINS / 2
                    v = Vector((0, math.cos(a2), math.sin(a2)))
                    d.tb(tuple(Vector((sx * .95, 0, 0)) + u * WHEEL_R * .86), tuple(Vector((sx * .95, 0, 0)) + v * WHEEL_R), .035, 5, "Gold")
        if lod < 2:
            for i in range(CABINS * 6):
                a = PI2 * i / (CABINS * 6)
                d.sp((sx * 1.08, math.cos(a) * WHEEL_R, math.sin(a) * WHEEL_R), .11, ("BulbGlow", "LedRose", "LedBlue")[i // 2 % 3], segs=6, rings=4)
            for k in range(CABINS):
                a = PI2 * (k + .0) / CABINS
                for t in (.45, .55, .65, .75):
                    d.sp((sx * (.35 + .60 * t + .07), math.cos(a) * WHEEL_R * t, math.sin(a) * WHEEL_R * t), .06, "BulbGlow", segs=6, rings=4)
    for k in range(CABINS):
        a = PI2 * k / CABINS
        u = Vector((0, math.cos(a), math.sin(a))) * WHEEL_R
        d.tb(tuple(u + Vector((-1.02, 0, 0))), tuple(u + Vector((1.02, 0, 0))), .07, 6, "Gold")
    d.tb((-1.1, 0, 0), (1.1, 0, 0), .55, d.seg(20), "Cobalt")
    for sx in (-1, 1):
        d.tb((sx * 1.1, 0, 0), (sx * 1.2, 0, 0), .75, d.seg(20), "Gold", r1=.55)
        with d.at((sx * 1.215, 0, 0), 90 * sx):
            PL.star8(d, (0, 0, .002), .42, "Porcelain"); PL.star8(d, (0, 0, .010), .28, "Turquoise")


def b_cabin(d):
    """Кабинка: корзина с крышей-куполом. Подвес — в нуле, висит вниз."""
    lod = d.lod
    n = d.seg(16)
    d.tb((0, 0, 0), (0, -.45, 0), .04, 6, "Gold")
    prof = [(.05, -.38), (.22, -.42), (.55, -.58), (.82, -.80), (.88, -.90)]
    for k in range(n):                                                          # крыша дольками
        a0, a1 = PI2 * k / n, PI2 * (k + 1) / n
        for (r0, h0), (r1, h1) in zip(prof, prof[1:]):
            d.face([Vector((math.cos(a) * r, h, math.sin(a) * r)) for a, r, h in ((a0, r0, h0), (a1, r0, h0), (a1, r1, h1), (a0, r1, h1))], d.k("Turquoise" if k % 2 else "ClothWhite"), out=Vector((math.cos(a0), 1, math.sin(a0))))
    d.cyl_y((0, -.93, 0), .88, .03, n, "Gold")
    for k in range(4):
        a = PI2 * (k + .5) / 4
        d.tb((math.cos(a) * .78, -.92, math.sin(a) * .78), (math.cos(a) * .78, -1.75, math.sin(a) * .78), .025, 6, "Gold")
    FE.lathe(d, (0, -2.28, 0), [(.30, -.06), (.62, 0), (.80, .10), (.84, .30), (.82, .52), (.86, .56), (.80, .56), (.77, .30), (.72, .12), (0, .10)], ["Gold", "ClothRed", "ClothRed", "ClothYellow", "ClothRed", "Gold", "Cream", "Cream", "WoodMid"], 20)
    if lod < 2:
        d.ring((0, -1.90, 0), .62, .10, n, "Leather", axis="y")
        d.cyl_y((0, -2.18, 0), .05, .55, 8, "Gold"); d.cyl_y((0, -1.65, 0), .24, .03, d.seg(14), "WoodLight")


def b_wheel_base(d):
    """Опоры колеса: два А-образных пилона, посадочный помост, касса. Ось — на высоте WHEEL_H."""
    lod = d.lod
    for sx in (-1, 1):
        for sz in (-1, 1):
            d.beam((sx * 2.4, 0, sz * 5.2), (sx * 1.42, WHEEL_H, 0), .42, .42, "Porcelain", up=(1, 0, 0))
            d.bx((sx * 2.4, .20, sz * 5.2), (1.1, .4, 1.1), "Stone")
        for t in (.25, .5, .75):
            z = 5.2 * (1 - t)
            x = 2.4 - .98 * t
            d.tb((sx * x, WHEEL_H * t, -z), (sx * x, WHEEL_H * t, z), .10, 8, "Turquoise")
        if lod < 2:
            for t0, t1 in ((0.03, .25), (.25, .5), (.5, .75)):
                for q in (-1, 1):
                    z0, z1 = 5.2 * (1 - t0) * q, -5.2 * (1 - t1) * q
                    d.tb((sx * (2.4 - .98 * t0), WHEEL_H * t0, z0), (sx * (2.4 - .98 * t1), WHEEL_H * t1, z1), .05, 6, "Gold")
        d.tb((sx * 1.25, WHEEL_H, 0), (sx * 1.75, WHEEL_H, 0), .62, d.seg(18), "Cobalt")
    d.bx((0, .14, 0), (3.9, .28, 4.6), "~planks"); d.bx((0, .30, 2.32), (3.9, .04, .08), "Gold")
    for i in range(2):
        d.bx((0, .07 - .0 * i, 2.45 + .28 * i), (2.0, .14 if i else .20, .30), "WoodMid")
    if lod < 2:
        for sx in (-1, 1):
            for z in (-2.1, -.7, .7, 2.1):
                d.tb((sx * 1.88, .28, z), (sx * 1.88, 1.25, z), .03, 6, "Porcelain")
            for y in (.75, 1.25):
                d.tb((sx * 1.88, y, -2.1), (sx * 1.88, y, 2.1), .025, 6, "Turquoise")
    # касса
    with d.at((3.9, 0, 3.6), 0):
        d.bx((0, .55, 0), (1.5, 1.1, 1.3), "ClothRed"); d.bx((0, 1.62, 0), (1.42, 1.0, 1.22), "GlassClear"); d.bx((0, 1.14, .06), (1.62, .07, 1.5), "~planks")
        for x in (-.72, .72):
            for z in (-.62, .62):
                d.bx((x, 1.62, z), (.07, 1.04, .07), "Porcelain")
        with d.at((0, 2.1, 0), 0):
            m = d.seg(12)
            for k in range(m):
                a0, a1 = PI2 * k / m, PI2 * (k + 1) / m
                d.face([Vector((math.cos(a0) * 1.15, .06, math.sin(a0) * 1.15)), Vector((math.cos(a1) * 1.15, .06, math.sin(a1) * 1.15)), Vector((0, .95, 0))], d.k("ClothRed" if k % 2 else "ClothWhite"), out=Vector((math.cos(a0), 1, math.sin(a0))))
                d.face([Vector((math.cos(a0) * 1.15, .06, math.sin(a0) * 1.15)), Vector((math.cos(a1) * 1.15, .06, math.sin(a1) * 1.15)), Vector((0, .05, 0))], d.k("Cream"), out=Vector((0, -1, 0)))
        d.sp((0, 3.08, 0), .08, "Gold")
        if lod < 2:
            d.bx((0, 2.28, .74), (1.1, .26, .03), "Cobalt"); TX.put(d.face, "KASSA", (0, 2.28, .758), .15, .95, d.k("ClothWhite"))


def _hump(z):
    t = max(-1, min(1, 2 * z / BR_L))
    return BR_H * .5 * (1 + math.cos(math.pi * t))


def b_bridge(d):
    """Горбатый мост через канал: арка, каменный настил, балюстрада, майолика на щеках, фонарики."""
    lod = d.lod
    n = (28, 16, 8)[lod]
    zs = [-BR_L / 2 + BR_L * i / n for i in range(n + 1)]
    W = BR_W / 2
    under = lambda z: -.75 + (1.62 + .1) * math.sqrt(max(0, 1 - (z / 4.3) ** 2)) if abs(z) < 4.3 else -.75
    for a, b in zip(zs, zs[1:]):
        ya, yb = _hump(a) + .02, _hump(b) + .02
        d.face([Vector((-W, ya, a)), Vector((W, ya, a)), Vector((W, yb, b)), Vector((-W, yb, b))], d.k("SunBrick"), out=Vector((0, 1, 0)))
        ua, ub = min(under(a), ya - .30), min(under(b), yb - .30)
        d.face([Vector((-W, ua, a)), Vector((W, ua, a)), Vector((W, ub, b)), Vector((-W, ub, b))], d.k("Travertine"), out=Vector((0, -1, 0)))
        for s in (-1, 1):
            d.face([Vector((s * (W + .12), y, z)) for y, z in ((ua, a), (ub, b), (yb + .10, b), (ya + .10, a))], d.k("~majolS" if lod < 2 and abs((a + b) / 2) < 5 else "Travertine"), out=Vector((s, 0, 0)))
            d.beam((s * W, ya + .10, a), (s * W, yb + .10, b), .30, .16, "Stone")
            d.beam((s * W, ya + .92, a), (s * W, yb + .92, b), .22, .10, "Stone")
            d.beam((s * (W + .13), ua + .05, a), (s * (W + .13), ub + .05, b), .06, .14, "Gold" if lod < 2 else "Stone")
    k = (30, 15, 0)[lod]
    for i in range(k):                                                         # балясины-вазочки
        z = -BR_L / 2 + .35 + (BR_L - .7) * i / (k - 1)
        y = _hump(z) + .18
        for s in (-1, 1):
            if lod == 0:
                FE.lathe(d, (s * W, y, z), [(.055, 0), (.045, .08), (.085, .24), (.040, .46), (.036, .58), (.060, .70)], "Porcelain", 10)
            else:
                d.tb((s * W, y, z), (s * W, y + .70, z), .055, 5, "Porcelain")
    for z in (-BR_L / 2 + .1, 0, BR_L / 2 - .1):                                 # тумбы с фонарями
        y = _hump(z)
        for s in (-1, 1):
            d.bx((s * W, y + .55, z), (.40, 1.10, .40), "Stone"); d.bx((s * W, y + 1.13, z), (.50, .08, .50), "Porcelain")
            if lod < 2:
                d.tb((s * W, y + 1.17, z), (s * W, y + 1.45, z), .035, 8, "CastIron")
                d.sp((s * W, y + 1.60, z), .17, "BulbGlow", segs=d.seg(14), rings=8); d.tb((s * W, y + 1.74, z), (s * W, y + 1.88, z), .09, 8, "Gold", r1=.01)


def b_quay(d):
    """Звено набережной 4 м вдоль X: каменная стенка (вода со стороны −Z), бордюр, чугунная решётка с гирихом."""
    lod = d.lod
    d.bx((0, -.62, -.16), (4, 1.36, .32), "Travertine"); d.bx((0, .10, -.12), (4, .14, .48), "Stone")
    d.bx((0, -.20, -.325), (4, .10, .02), "~majolS" if lod < 2 else "Turquoise")
    for x in (-1.98,):
        d.bx((x, .62, -.12), (.20, .96, .20), "Stone"); d.sp((x, 1.18, -.12), .12, "Porcelain", segs=d.seg(12), rings=6)
    d.bx((0, .98, -.12), (3.8, .05, .06), "CastIron"); d.bx((0, .26, -.12), (3.8, .04, .05), "CastIron")
    if lod < 2:
        for i in range(8):
            x = -1.62 + i * .47
            d.ring((x, .62, -.12), .20, .012, (16, 8)[lod], "CastIron", sides=4, axis="z")
            if lod == 0:
                d.obox((x, .62, -.12), ((.14, .14, 0), (.010, -.010, 0), (0, 0, .010)), "CastIron"); d.obox((x, .62, -.12), ((-.14, .14, 0), (.010, .010, 0), (0, 0, .010)), "CastIron")
                d.sp((x, .62, -.12), .03, "Gold", segs=8, rings=5)
            d.tb((x + .235, .27, -.12), (x + .235, .97, -.12), .010, 4, "CastIron")


def b_rotunda(d):
    """Ротонда: восемь стройных колонн, купол с рёбрами, ганчевый фриз, круглая скамья."""
    lod = d.lod
    n = (32, 16, 8)[lod]
    for k, (r, y) in enumerate(((3.3, 0), (3.0, .14), (2.7, .28))):
        d.cyl_y((0, y, 0), r, .14, n, "Travertine" if k < 2 else "~floor")
    for k in range(8):
        a = PI2 * (k + .5) / 8
        x, z = math.cos(a) * 2.25, math.sin(a) * 2.25
        FE.lathe(d, (x, .42, z), [(.24, 0), (.24, .10), (.17, .16), (.155, .30), (.165, 1.2), (.135, 2.55), (.17, 2.62), (.26, 2.86), (.28, 2.92)], ["Stone", "Gold", "Porcelain", "Porcelain", "Porcelain", "Gold", "Turquoise", "Porcelain"], 14)
    for r, y, h, key in ((2.62, 3.34, .16, "Stone"), (2.56, 3.50, .46, "~majolS"), (2.72, 3.96, .10, "Stone"), (2.66, 4.06, .05, "Gold")):
        d.tb((0, y, 0), (0, y + h, 0), r, n, key)
    d.tb_in((0, 3.34, 0), (0, 4.0, 0), 1.96, n, "MilkWall")
    d.ring((0, 3.34, 0), 2.28, .02, n, "Gold", axis="y")
    prof = [(2.45, 0), (2.50, .35), (2.38, .85), (2.02, 1.40), (1.40, 1.92), (.70, 2.28), (.12, 2.50)]
    m = (48, 24, 8)[lod]
    for (r0, h0), (r1, h1) in zip(prof, prof[1:]):
        for k in range(m):
            a0, a1 = PI2 * k / m, PI2 * (k + 1) / m
            rib = 1.03 if (k // 2) % 2 else 1.0
            q = [Vector((math.cos(a) * r * rib, 4.11 + h, math.sin(a) * r * rib)) for a, r, h in ((a0, r0, h0), (a1, r0, h0), (a1, r1, h1), (a0, r1, h1))]
            am = (a0 + a1) / 2
            d.face(q, d.k("Turquoise" if (k // 2) % 2 else "TealDeep"), out=Vector((math.cos(am), .5, math.sin(am))))
            if lod < 2:
                qi = [Vector((v.x * .94, v.y - .05, v.z * .94)) for v in q]
                d.face(qi, d.k("Cobalt" if (k // 3) % 2 else "MilkWall"), out=Vector((-math.cos(am), -.5, -math.sin(am))))
    FE.lathe(d, (0, 6.58, 0), [(.16, 0), (.20, .08), (.07, .20), (.14, .32), (.05, .46), (.02, .80), (0, .82)], "Gold", 12)
    if lod < 2:
        for k in range(8):                                                     # скамья по кругу, один проём свободен
            if k in (6, 1):
                continue
            a0, a1 = PI2 * k / 8 + PI2 / 16 + .10, PI2 * (k + 1) / 8 + PI2 / 16 - .10
            q = [(math.cos(a) * r, math.sin(a) * r) for a, r in ((a0, 1.65), (a1, 1.65), (a1, 2.08), (a0, 2.08))]
            top = [Vector((x, .88, z)) for x, z in q]
            d.face(top, d.k("WoodLight"), out=Vector((0, 1, 0)))
            for (x0, z0), (x1, z1) in zip(q, q[1:] + q[:1]):
                d.face([Vector((x0, .88, z0)), Vector((x1, .88, z1)), Vector((x1, .80, z1)), Vector((x0, .80, z0))], d.k("WoodMid"), out=Vector(((x0 + x1) / 2, 0, (z0 + z1) / 2)) - Vector((math.cos((a0 + a1) / 2) * 1.86, 0, math.sin((a0 + a1) / 2) * 1.86)))
            for a in (a0 + .08, a1 - .08):
                d.bx((math.cos(a) * 1.86, .61, math.sin(a) * 1.86), (.12, .38, .12), "Stone")
        d.tb((0, 5.9, 0), (0, 3.6, 0), .015, 6, "Gold")
        d.sp((0, 3.45, 0), .20, "BulbGlow", segs=12, rings=8); d.ring((0, 3.45, 0), .24, .02, 16, "Gold", axis="y")


def b_swan(d):
    """Лебедь-лодка на педалях: корпус, крылья-борта, шея, сиденье. Ватерлиния — y = 0, нос +Z."""
    from posht_organic import skin  # noqa: F401  (тело гладкое — телами вращения, скелет не нужен)
    lod = d.lod
    nu, nv = (20, 10, 6)[lod], (12, 7, 4)[lod]

    def hull(a, b):                                                            # a — вокруг, b — от хвоста к груди
        z = -1.25 + 2.35 * b
        w = .74 * math.sin(math.pi * min(1, .12 + .92 * b)) ** .55
        h = .62 * math.sin(math.pi * min(1, .16 + .86 * b)) ** .5
        q = math.pi * a + math.pi
        return Vector((math.cos(q) * w, .32 + math.sin(q) * h, z))
    for i in range(nu):
        for j in range(nv):
            q = [hull(i / nu, j / nv), hull((i + 1) / nu, j / nv), hull((i + 1) / nu, (j + 1) / nv), hull(i / nu, (j + 1) / nv)]
            m = sum(q, Vector()) / 4
            d.face(q, d.k("ClothWhite"), out=Vector((m.x, m.y - .4, 0)))
    d.bx((0, .20, -.05), (.92, .05, 1.35), "WoodLight")
    for s in (-1, 1):                                                          # крылья слоями перьев
        for r in range((4, 2, 1)[lod]):
            for k in range((7, 4, 2)[lod]):
                t = (k + .5) / (7, 4, 2)[lod]
                z = .72 - 1.75 * t
                y = .34 + .36 * math.sin(math.pi * min(1, t * .8 + .18)) + .07 * r
                L_ = .46 - .06 * r
                x = s * (.70 + .035 * (3 - r))
                a, b, c, e = Vector((x, y, z + .18)), Vector((x + s * .05, y + .12, z - .05)), Vector((x + s * .02, y + .16 + .08 * t, z - L_)), Vector((x, y - .05, z - .08))
                for sg in (1, -1):
                    d.face([a, b, c, e], d.k("ClothWhite" if r % 2 else "Porcelain"), out=Vector((s * sg, .2 * sg, 0)))
    pts = [Vector((0, .42, 1.02)), Vector((0, .78, 1.30)), Vector((0, 1.18, 1.36)), Vector((0, 1.52, 1.22)), Vector((0, 1.78, 1.12)), Vector((0, 1.96, 1.20)), Vector((0, 1.99, 1.36))]
    rad = (.26, .17, .125, .11, .105, .115, .12)
    P_, R_ = [], []                                                            # шея — плавной кривой
    for i in range(len(pts) - 1):
        a, b, c, e = pts[max(0, i - 1)], pts[i], pts[i + 1], pts[min(len(pts) - 1, i + 2)]
        for q in range((5, 3, 1)[lod]):
            t = q / (5, 3, 1)[lod]
            P_.append(.5 * (2 * b + (c - a) * t + (2 * a - 5 * b + 4 * c - e) * t * t + (3 * b - a - 3 * c + e) * t ** 3)); R_.append(rad[i] * (1 - t) + rad[i + 1] * t)
    pts, rad = P_ + [pts[-1]], R_ + [rad[-1]]
    for (a, b), (r0, r1) in zip(zip(pts, pts[1:]), zip(rad, rad[1:])):
        d.tb(tuple(a), tuple(b), r0, d.seg(14), "ClothWhite", r1=r1, cap=False)
        d.sp(tuple(b), r1 * .995, "ClothWhite", segs=d.seg(14), rings=6)
    d.sp((0, 1.98, 1.42), .135, "ClothWhite", segs=d.seg(14), rings=8, sc=(.9, .9, 1.2))
    d.tb((0, 1.955, 1.53), (0, 1.90, 1.80), .060, 8, "Orange", r1=.022); d.sp((0, 2.03, 1.56), .045, "DoppiBlack", segs=8, rings=5)
    for s in (-1, 1):
        d.sp((s * .108, 2.03, 1.47), .022, "DoppiBlack", segs=8, rings=5)
    if lod < 2:
        d.bx((0, .42, -.35), (1.0, .10, .42), "ClothRed"); d.bx((0, .70, -.60), (1.0, .50, .08), "ClothRed"); d.bx((0, .52, .35), (.10, .5, .06), "Silver"); d.ring((0, .82, .33), .14, .014, 14, "DoppiBlack", axis="z")
        d.bx((0, .955, -.60), (1.04, .03, .10), "Gold")


def b_balloons(d):
    """Тележка продавца шаров: связка разноцветных шаров, полосатый зонт, сладкая вата."""
    lod = d.lod
    d.bx((0, .72, 0), (1.3, .62, .72), "ClothWhite"); d.bx((0, .72, .365), (1.2, .52, .012), "~seat" if lod < 2 else "Turquoise"); d.bx((0, 1.05, 0), (1.42, .05, .84), "WoodLight")
    for s in (-1, 1):
        d.wheel((s * .52, .34, .40), .34, .04, d.seg(18), "ClothRed", "Gold", axis="z"); d.wheel((s * .52, .34, -.40), .34, .04, d.seg(18), "ClothRed", "Gold", axis="z")
        d.tb((s * .5, .9, -.36), (s * .5, 1.02, -.80), .02, 6, "WoodDark")
    d.tb((-.5, 1.02, -.80), (.5, 1.02, -.80), .022, 8, "WoodDark")
    d.tb((-.45, 1.05, 0), (-.45, 2.15, 0), .02, 6, "Silver")
    for i in range((6, 4, 2)[lod]):                                            # вата на палочках
        x = .0 + .12 * i
        d.tb((x, 1.07, .22), (x, 1.32, .22), .006, 4, "WoodLight"); d.sp((x, 1.40, .22), .085, ("RosePink", "ClothWhite", "LedBlue")[i % 3], segs=10, rings=7, sc=(1, 1.15, 1), jit=.06)
    keys = ("ClothRed", "ClothYellow", "ClothBlue", "ClothGreen", "RosePink", "Turquoise", "Orange", "AdrasPurple", "ClothWhite")
    n = (26, 16, 8)[lod]
    root = Vector((-.45, 1.9, 0))
    for i in range(n):
        q, t = i * 2.4, math.sqrt((i + .5) / n)
        c = root + Vector((math.cos(q) * t * .78, 1.35 + .62 * (1 - t * t) + .12 * math.sin(i * 1.7), math.sin(q) * t * .78))
        key = keys[i % len(keys)]
        d.sp(tuple(c), .185, key, segs=d.seg(16), rings=(11, 7, 5)[lod], sc=(1, 1.18, 1))
        if lod < 2:
            d.tb(tuple(c - Vector((0, .215, 0))), tuple(c - Vector((0, .25, 0))), .012, 5, key, r1=.026)
            d.tb(tuple(c - Vector((0, .24, 0))), tuple(root), .0022, 3, "Cream", cap=False)


def b_gate(d):
    """Входная арка парка 9 м: два пилона в майолике, стрельчатый пролёт, гирлянда лампочек, надпись."""
    lod = d.lod
    for s in (-1, 1):
        d.bx((s * 3.7, 2.4, 0), (1.3, 4.8, 1.0), "Travertine"); d.bx((s * 3.7, .22, 0), (1.5, .44, 1.2), "Stone")
        for z in (-1, 1):
            d.bx((s * 3.7, 2.55, z * .505), (.86, 3.5, .02), "~majol")
        d.bx((s * 3.7, 4.86, 0), (1.56, .16, 1.24), "Stone"); d.bx((s * 3.7, 4.97, 0), (1.44, .06, 1.14), "Gold")
        FE.lathe(d, (s * 3.7, 5.0, 0), [(.52, 0), (.56, .16), (.50, .46), (.30, .78), (.06, .98), (.05, 1.15), (0, 1.3)], ["Turquoise", "Turquoise", "TealDeep", "Turquoise", "Gold", "Gold"], 20)
    n = (20, 12, 6)[lod]
    for z in (0,):
        P_ = [Vector((math.cos(math.pi * i / n) * 3.05, 3.6 + math.sin(math.pi * i / n) ** .8 * 1.35, z)) for i in range(n + 1)]
        for a, b in zip(P_, P_[1:]):
            d.beam(tuple(a), tuple(b), .34, .26, "Porcelain"); d.beam(tuple(a + Vector((0, .16, 0))), tuple(b + Vector((0, .16, 0))), .40, .05, "Gold")
        if lod < 2:
            for i in range(0, 2 * n + 1):
                a = math.pi * i / (2 * n)
                for zz in (-.20, .20):
                    d.sp((math.cos(a) * 2.88, 3.6 + math.sin(a) ** .8 * 1.20, zz), .055, "BulbGlow", segs=6, rings=4)
    d.bx((0, 5.42, 0), (4.7, .72, .16), "Cobalt")
    for y in (5.05, 5.79):
        d.bx((0, y, 0), (4.8, .05, .20), "Gold")
    for s in (-1, 1):
        TX.put(d.face, "ANHOR BOG'I", (0, 5.42, s * .086), .44, 4.2, d.k("ClothWhite"), side=s)


# ---------------------------------------------------------------- земля парка: дорожки, площади, бордюры, ограда (план — и в ChorsuParkBuilder.Paved)
CZ, CW = -10.0, 4.6                                                            # канал: ось, полуширина
HX, Z_S, Z_N = 55.5, -56.0, 45.0                                               # ограда
RECTS = [(-7, 7, 24, 33.4), (-2.6, 2.6, 22, 25), (-2.6, 2.6, -2.2, 7), (-52, 52, -5.4, -2.0), (-52, 52, -18.0, -14.6), (-2.6, 2.6, -29, -17.8),
         (8, 22, -37.7, -34.3), (-20, -7, -37.7, -34.3), (9, 40, 12.4, 15.6), (-40, -9, 12.4, 15.6), (18.5, 38, -44, -28)]
RINGS = [(0, 14, 10.0), (0, -36, 8.6), (-27, -36, 7.6)]
BRICK, TRAV, DARK, TILE = ("Arch", "BrickPave"), ("Arch", "Travertine"), ("Arch", "FloorTileDark"), ("Arch", "FloorTile")


def cell(d, pts, tex, t, fb):
    """Клетка мощения: UV сворачиваются к нулю — номер слоя упакован в u, большие координаты его сбивают."""
    if d.lod > 1:
        d.face([Vector(p) for p in pts], d.k(fb), out=Vector((0, 1, 0)))
        return
    ou, ov = (math.floor(min(p[k] for p in pts) / t) for k in (0, 2))
    d.poly([Vector(p) for p in pts], tex, [(p[0] / t - ou, p[2] / t - ov) for p in pts], (0, 1, 0))


def prect(d, x0, x1, z0, z1, y, tex, t, fb):
    nu, nv = max(1, round((x1 - x0) / 3)), max(1, round((z1 - z0) / 3))
    X, Z = [x0 + (x1 - x0) * i / nu for i in range(nu + 1)], [z0 + (z1 - z0) * i / nv for i in range(nv + 1)]
    for i in range(nu):
        for j in range(nv):
            cell(d, [(X[i], y, Z[j]), (X[i + 1], y, Z[j]), (X[i + 1], y, Z[j + 1]), (X[i], y, Z[j + 1])], tex, t, fb)


def pring(d, cx, cz, r0, r1, y, tex, t, fb, n=48):
    q = lambda i, r: (cx + math.cos(PI2 * i / n) * r, y, cz + math.sin(PI2 * i / n) * r)
    m = max(1, round((r1 - r0) / 3))
    R = [r0 + (r1 - r0) * j / m for j in range(m + 1)]
    for i in range(n):
        for j in range(m):
            cell(d, [q(i, R[j]), q(i + 1, R[j]), q(i + 1, R[j + 1]), q(i, R[j + 1])], tex, t, fb)


def inside(x, z, skip=None):
    return any(q is not skip and q[0] - .01 < x < q[1] + .01 and q[2] - .01 < z < q[3] + .01 for q in RECTS) or any(q is not skip and math.hypot(x - q[0], z - q[1]) < q[2] + .01 for q in RINGS)


def star(d, cx, cz, r, y, tex, t, fb, k=8, inner=.62, a0=0.0):
    pts = []
    for i in range(2 * k):
        a, q = a0 + PI2 * i / (2 * k), r if i % 2 == 0 else r * inner
        pts.append((cx + math.cos(a) * q, cz + math.sin(a) * q))
    for i in range(2 * k):
        (ax, az), (bx, bz) = pts[i], pts[(i + 1) % (2 * k)]
        mid = [((cx + ax) / 2, (cz + az) / 2), ((cx + bx) / 2, (cz + bz) / 2)]
        cell(d, [(cx, y, cz), (mid[0][0], y, mid[0][1]), (mid[1][0], y, mid[1][1])], tex, t, fb)
        cell(d, [(mid[0][0], y, mid[0][1]), (ax, y, az), (bx, y, bz), (mid[1][0], y, mid[1][1])], tex, t, fb)


def b_ground(d):
    lod = d.lod
    for q in RECTS:
        prect(d, *q, .022, BRICK, 1.08, "SunBrick")
        x0, x1, z0, z1 = q
        lx, lz = x1 - x0, z1 - z0                                              # полосы травертина по краям дорожки
        for (a, b, c, e) in ((x0, x1, z0, z0 + .34), (x0, x1, z1 - .34, z1)) if lx > lz else ((x0, x0 + .34, z0, z1), (x1 - .34, x1, z0, z1)):
            prect(d, a, b, c, e, .027, TRAV, 1.5, "Travertine")
        step = .5 if lod == 0 else 2.0
        for (ax, az, bx, bz) in ((x0, z0, x1, z0), (x0, z1, x1, z1), (x0, z0, x0, z1), (x1, z0, x1, z1)):   # бордюр там, где за краем газон
            L_ = math.hypot(bx - ax, bz - az)
            n = max(1, round(L_ / (.25, .5, 1.0)[lod]))
            start = None
            for i in range(n + 1):                                             # край ощупывается мелко: у стыков дорожек бордюр кончается ровно
                ok = False
                if i < n:
                    mx, mz = ax + (bx - ax) * (i + .5) / n, az + (bz - az) * (i + .5) / n
                    ox, oz = (0, math.copysign(.12, mz - (z0 + z1) / 2)) if az == bz else (math.copysign(.12, mx - (x0 + x1) / 2), 0)
                    ok = not (inside(mx + ox, mz + oz, q) or inside(mx, mz, q) or abs(mz + oz - CZ) < CW + .5 or (abs(mx) < 2.7 and mz > 33))
                if ok and start is None:
                    start = i
                if start is not None and (not ok or i - start >= round(2.0 * n / L_)):
                    t0, t1 = start / n, i / n
                    cx_, cz_, w = ax + (bx - ax) * (t0 + t1) / 2 + ox * .6, az + (bz - az) * (t0 + t1) / 2 + oz * .6, L_ * (t1 - t0) - .02
                    d.bx((cx_, .05, cz_), ((w, .10, .14) if az == bz else (.14, .10, w)), "Stone")
                    start = i if ok else None
    for (cx, cz, r) in RINGS:
        n = (64, 40, 20)[lod]
        pring(d, cx, cz, .01, r, .032, BRICK, 1.08, "SunBrick", n)
        for (a, b, tex, t, fb) in ((r - .55, r, TRAV, 1.5, "Travertine"), (r * .62, r * .62 + .30, DARK, 1.2, "PaveDark"), (r * .62 + .30, r * .62 + .5, TRAV, 1.5, "Travertine")):
            pring(d, cx, cz, a, b, .038, tex, t, fb, n)
        star(d, cx, cz, r * .60, .037, TRAV, 1.5, "Travertine", 8, .72)
        star(d, cx, cz, r * .52, .042, TILE, 1.2, "SunBrick", 8, .66, PI2 / 16)
        star(d, cx, cz, r * .34, .047, DARK, 1.2, "PaveDark", 8, .70)
        for i in range(n):
            a = PI2 * (i + .5) / n
            x, z = cx + math.cos(a) * (r + .07), cz + math.sin(a) * (r + .07)
            if not inside(cx + math.cos(a) * (r + .1), cz + math.sin(a) * (r + .1), (cx, cz, r)):
                with d.at((x, 0, z), math.degrees(-a) + 90):
                    d.bx((0, .05, 0), (PI2 * r / n, .10, .14), "Stone")
    # дно и концы канала
    prect(d, -62, 62, CZ - CW, CZ + CW, -1.28, DARK, 2.4, "PaveDark")
    for s in (-1, 1):
        with d.at((s * 61.5, -1.3, CZ), -90 * s):
            d.bx((0, 1.3, -.4), (2 * CW + 1, 2.6, .8), "Travertine"); d.bx((0, 2.7, -.3), (2 * CW + 1.4, .2, 1.1), "Stone")
            MM.arch_fill(d, 4.6, 2.1, .012, "Black" if "Black" in MM.d_keys() else "CastIron", 8); MM.arch_band(d, 4.6, 2.1, .35, 0, .12, "Stone", 8)
        for q in (-1, 1):                                                      # стенка от набережной до оголовка
            d.bx((s * 57.0, -.62, CZ + q * (CW + .16)), (10, 1.36, .32), "Travertine")
    # ограда
    seg = 4.0
    runs = [((-HX, Z_S), (HX, Z_S)), ((-HX, Z_N), (HX, Z_N))] + [((s * HX, a), (s * HX, b)) for s in (-1, 1) for a, b in ((Z_S, CZ - CW - .4), (CZ + CW + .4, Z_N))]
    for (ax, az), (bx, bz) in runs:
        L_ = math.hypot(bx - ax, bz - az)
        n = round(L_ / seg)
        yaw = 0 if az == bz else -90
        for i in range(n):
            t = (i + .5) / n
            w = L_ / n
            with d.at((ax + (bx - ax) * t, 0, az + (bz - az) * t), yaw):
                d.bx((0, .25, 0), (w, .5, .30), "Travertine"); d.bx((0, .53, 0), (w, .06, .38), "Stone")
                d.bx((-w / 2, .95, 0), (.36, 1.9, .36), "Travertine"); d.bx((-w / 2, 1.94, 0), (.46, .10, .46), "Stone")
                if lod < 2:
                    d.sp((-w / 2, 2.10, 0), .14, "Turquoise", segs=(12, 8)[lod], rings=6)
                    for y in (.72, 1.62):
                        d.bx((0, y, 0), (w - .3, .04, .04), "CastIron")
                    k = (18, 9)[lod]
                    for j in range(k):
                        x = -w / 2 + .3 + (w - .5) * j / (k - 1)
                        d.bx((x, 1.18, 0), (.022, 1.25, .022), "CastIron")
                        if lod == 0:
                            d.tb((x, 1.80, 0), (x, 1.92, 0), .024, 4, "Gold", r1=.002, cap=False)
                else:
                    d.bx((0, 1.2, 0), (w - .3, .9, .02), "CastIron")


ASSETS = {
    "Park_Ground": (b_ground, 3, "plan"),
    "Park_Wheel": (b_wheel, 3, "wheel"), "Park_Cabin": (b_cabin, 3, "wheel"), "Park_WheelBase": (b_wheel_base, 3, "wheel"), "Park_Bridge": (b_bridge, 3, "canal"), "Park_Quay": (b_quay, 3, "canal"),
    "Park_Rotunda": (b_rotunda, 3, "canal"), "Park_Swan": (b_swan, 3, "canal"), "Park_Balloons": (b_balloons, 3, "canal"), "Park_Gate": (b_gate, 3, "canal"),
}
_CAB = [("Park_Cabin", 0, math.sin(PI2 * k / CABINS) * WHEEL_R, 0, WHEEL_H + math.cos(PI2 * k / CABINS) * WHEEL_R) for k in range(CABINS)]
LAYOUTS = {
    "wheel": ([("Park_Wheel", 0, 0, 0, WHEEL_H), ("Park_WheelBase", 0, 0, 0)] + _CAB, ((30.0, 6.0, 26.0), (0, 14.0, 0)), 26, 60.0),
    "canal": ([("Park_Bridge", 0, 0, 0), ("Park_Rotunda", 8.5, -11, 0), ("Park_Swan", 5.0, 1.5, 60), ("Park_Balloons", -4.6, 8.0, 0), ("Park_Gate", 0, -13, 0)] + [("Park_Quay", x, z, y) for x in (-8, -4, 4, 8) for z, y in ((5.0, 0), (-5.0, 180))],
              ((10.0, 5.0, 17.5), (1.0, 1.4, -2.0)), 28, 40.0),
    "plan": ([("Park_Ground", 0, 0, 0), ("Park_Rotunda", 0, -36, 0), ("Park_Bridge", 0, CZ, 0), ("Park_Wheel", 28, -36, 0, WHEEL_H), ("Park_WheelBase", 28, -36, 0)], ((34.0, 40.0, 62.0), (0, 0, -8.0)), 26, 120.0),
    "close": ([("Park_Swan", 0, 0, 30), ("Park_Balloons", 2.6, 0, 0), ("Park_Cabin", -2.4, 0, 0, 2.7)], ((.6, 1.9, 7.5), (.2, 1.4, 0)), 34, 12.0),
}


def _hook():
    P.ASSETS, P.LAYOUTS, P.RENDER_SUB, P.build = ASSETS, LAYOUTS, "park", build
    P.HANGING = {"Park_Ground", "Park_Wheel", "Park_Cabin", "Park_Quay", "Park_Bridge", "Park_Swan"}


if __name__ == "__main__":
    _hook()
    args = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    cmd, rest = (args[0] if args else "stats"), (args[1:] or None)
    if cmd == "export":
        P.export_all(rest)
    elif cmd == "render":
        print("RENDERS", P.render(rest))
    else:
        P.stats(rest)
