"""Угощение праздников: свадебный стол и дастархан (2026-12-24). Плоды круглые и с кожурой, лепёшки с рисунком, скатерть складками.

Запуск: Blender -b -P generate_feast.py -- stats | export | render
"""
import math
import os
import sys
import zlib

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from mathutils import Vector  # noqa: E402

import generate_food as F  # noqa: E402
import generate_places as PL  # noqa: E402
import generate_props as P  # noqa: E402

PI2 = 2 * math.pi
LINEN = ("Cloth", "CottonWhite")


def build(col, name, lod):
    d = PL.DT(lod=lod, seed=zlib.crc32(name.encode()))
    ASSETS[name][0](d)
    return d.finish_obj(f"SM_{name}_LOD{lod}", col)


def lathe(d, c, prof, key, seg=20, sq=None):
    """Тело вращения: prof — (радиус, высота). key — строка или список по поясам."""
    n = d.seg(seg)
    c = Vector(c)
    pt = lambda r, h, i: c + Vector((r * math.cos(PI2 * i / n), h, r * math.sin(PI2 * i / n)))
    for k, ((r0, h0), (r1, h1)) in enumerate(zip(prof, prof[1:])):
        kk = d.k(key if isinstance(key, str) else key[min(k, len(key) - 1)])
        for i in range(n):
            q = [pt(r0, h0, i), pt(r0, h0, i + 1), pt(r1, h1, i + 1), pt(r1, h1, i)]
            if r1 < 1e-5:
                q = q[:3]
            elif r0 < 1e-5:
                q = [q[0], q[2], q[3]]
            a = PI2 * (i + .5) / n
            d.face(q, kk, out=Vector((math.cos(a) * (h1 - h0), r0 - r1, math.sin(a) * (h1 - h0))))


def fruit(d, c, r, layer, fb, squash=0.92, stem=True):
    """Плод с кожурой из атласа товаров: ямка у черенка, хвостик, у граната — корона."""
    c = Vector(c)
    if d.lod:
        d.sp(tuple(c), r, fb, segs=8, rings=5, sc=(1, squash, 1))
        return
    spin = d.r.uniform(0, 6)
    tilt = Vector((d.r.uniform(-.35, .35), 1, d.r.uniform(-.35, .35))).normalized()
    U = tilt.cross(Vector((0, 0, 1))).normalized()
    W = U.cross(tilt)

    def pos(a, b):
        th = math.pi * b
        rr = math.sin(th) * r
        h = math.cos(th) * r * squash
        h -= .26 * r * math.exp(-(th / .42) ** 2) + -.10 * r * math.exp(-((math.pi - th) / .4) ** 2)
        q = PI2 * a + spin
        return c + U * (rr * math.cos(q)) + W * (rr * math.sin(q)) + tilt * h
    # выпуклую форму кроем полосами: наружу — от середины плода
    nu, nv = 14, 9
    for i in range(nu):
        for j in range(nv):
            ab = [(i / nu, j / nv), ((i + 1) / nu, j / nv), ((i + 1) / nu, (j + 1) / nv), (i / nu, (j + 1) / nv)]
            if j == 0:
                ab = [ab[0], ab[2], ab[3]]
            elif j == nv - 1:
                ab = ab[:3]
            pts = [pos(a, b) for a, b in ab]
            mid = sum(pts, Vector()) / len(pts) - c
            d.poly(pts, ("Goods", layer), [(a, 1 - b) for a, b in ab], mid.normalized() + tilt * (.8 if j < 2 else 0))
    top = c + tilt * r * squash * .74
    if layer == "Pomegranate":
        for k in range(5):
            q = PI2 * k / 5
            v = U * math.cos(q) + W * math.sin(q)
            d.tb(tuple(top + v * r * .12), tuple(top + v * r * .26 + tilt * r * .42), r * .09, 4, fb, r1=r * .02)
    elif stem:
        d.tb(tuple(top), tuple(top + tilt * r * .42 + U * r * .14), r * .05, 5, "BarkBrown" if "BarkBrown" in _pal() else "WoodDark")


def _pal():
    import posht_lib as L
    return L.PALETTE


def grapes(d, c, key, n=34, s=1.0):
    """Гроздь: ягоды плотно, сверху шире, хвостик."""
    x, y, z = c
    if d.lod:
        d.sp((x, y + .035 * s, z), .062 * s, key, segs=8, rings=5, sc=(1.5, .75, 1))
        return
    for i in range(n):
        t = (i + .5) / n
        w = (.040 * (1 - t) ** .6 + .004) * s
        q = i * 2.4
        d.sp((x - .055 * s + .125 * s * t, y + .014 * s + abs(math.sin(q)) * w * .95, z + math.cos(q) * w), .0145 * s, key, segs=8, rings=6, sc=(1.12, 1, 1))
    d.tb((x - .05 * s, y + .045 * s, z), (x - .085 * s, y + .085 * s, z + .01), .003, 5, "LeafDeep")


def lyagan(d, c, R, cell=0):
    """Ляган лёжа: глубокое блюдо, роспись из слоя Rishtan, белый борт с кобальтовым кантом."""
    x, y, z = c
    lathe(d, c, [(R * .5, 0), (R * .55, .012), (R * .93, .040), (R, .044), (R * .985, .049), (R * .78, .026)], ["Cobalt", "RishtanTurq", "Porcelain", "Cobalt", "Porcelain"], 30)
    n = d.seg(30)
    if d.lod < 2:
        u0, v0 = .5 * (cell % 2) + .25, .5 * (cell // 2) + .25
        d.poly([Vector((x + R * .78 * math.cos(PI2 * i / n), y + .026, z + R * .78 * math.sin(PI2 * i / n))) for i in range(n)], ("Arch", "Rishtan"),
               [(u0 + .235 * math.cos(PI2 * i / n), v0 + .235 * math.sin(PI2 * i / n)) for i in range(n)], (0, 1, 0))
    else:
        d.cyl_y((x, y + .02, z), R * .78, .006, n, "RishtanTurq")


def vase_fruit(d, c, R):
    """Ваза на ножке с горкой фруктов: яблоки, гранаты, виноград свисает через край."""
    x, y, z = c
    lathe(d, c, [(R * .55, 0), (R * .5, .012), (R * .14, .03), (R * .11, .085), (R * .5, .115), (R * .95, .155), (R, .16), (R * .9, .155), (0, .125)], ["Gold", "Porcelain", "Cobalt", "Porcelain", "Cobalt", "Gold", "Porcelain"], 26)
    kinds = (("AppleRed", "AppleRed"), ("Pomegranate", "Pomegranate"), ("AppleGreen", "AppleGreen"))
    for i in range(6):
        q = PI2 * i / 6
        ly, fb = kinds[i % 3]
        fruit(d, (x + math.cos(q) * R * .56, y + .185, z + math.sin(q) * R * .56), .040 + .003 * (i % 2), ly, fb)
    for i in range(3):
        q = PI2 * i / 3 + .4
        ly, fb = kinds[(i + 1) % 3]
        fruit(d, (x + math.cos(q) * R * .27, y + .243, z + math.sin(q) * R * .27), .039, ly, fb)
    fruit(d, (x, y + .298, z), .037, "AppleRed", "AppleRed")
    grapes(d, (x + R * .86, y + .165, z + R * .2), "GrapeGreen", 30, .95)
    grapes(d, (x - R * .5, y + .20, z + R * .62), "GrapePurple" if "GrapePurple" in _pal() else "Bordo", 30, .9)


def piala(d, c, r=.042, tea=True, kind=0):
    band = ("Cobalt", "RishtanTurq")[kind % 2]
    lathe(d, c, [(r * .45, 0), (r * .45, r * .1), (r * .72, r * .35), (r * .9, r * .72), (r, r * 1.0), (r * .97, r * 1.02), (r * .86, r * .72)], ["Porcelain", "Porcelain", band, "Porcelain", "Gold", "Porcelain"], 20)
    d.cyl_y((c[0], c[1] + r * .70, c[2]), r * .87, .001, d.seg(20), "Tea" if "Tea" in _pal() else "Marigold")


def choynak(d, c, s=1.0, body="Cobalt", yaw=0.0):
    """Чайник: гладкое тело, крышка с шишечкой, гнутый носик, ручка-ушко, белые «коробочки хлопка» по поясу."""
    with d.at(c, yaw):
        lathe(d, (0, 0, 0), [(.045 * s, 0), (.052 * s, .008 * s), (.078 * s, .035 * s), (.088 * s, .068 * s), (.080 * s, .102 * s), (.054 * s, .126 * s), (.040 * s, .131 * s), (.043 * s, .136 * s), (.030 * s, .150 * s), (.009 * s, .157 * s),
                             (.012 * s, .167 * s), (0, .175 * s)], ["Gold", body, body, body, body, body, "Gold", body, body, "Gold", "Gold"], 26)
        pts = [Vector((.078, .055, 0)) * s, Vector((.115, .075, 0)) * s, Vector((.135, .112, 0)) * s, Vector((.160, .135, 0)) * s]
        for (a, b), (r0, r1) in zip(zip(pts, pts[1:]), ((.019, .014), (.014, .010), (.010, .008))):
            d.tb(tuple(a), tuple(b), r0 * s, d.seg(10), body, r1=r1 * s)
        if d.lod < 2:
            arc = [Vector((-.074 - .052 * math.sin(math.pi * k / 7), .040 + .075 * k / 7, 0)) * s for k in range(8)]
            for a, b in zip(arc, arc[1:]):
                d.tb(tuple(a), tuple(b), .007 * s, 7, body)
        if d.lod == 0:
            for k in range(10):
                q = PI2 * k / 10
                with d.at((math.cos(q) * .0885 * s, .068 * s, math.sin(q) * .0885 * s), 90 - math.degrees(q)):
                    PL.star8(d, (0, 0, .0005), .015 * s, "Porcelain")


def cloth_top(d, W, D_, y, drop=0.0, key=LINEN):
    """Скатерть: гладкая столешница и подол складками; кайма — адрас и золотой шнур."""
    d.tgrid(8, 3, lambda a, b: Vector(((a - .5) * W, y, (b - .5) * D_)), key, lambda a, b: (a * W / .3, b * D_ / .3), "ClothWhite", (0, 1, 0))
    if drop <= 0:
        return
    per = [(-W / 2, D_ / 2), (W / 2, D_ / 2), (W / 2, -D_ / 2), (-W / 2, -D_ / 2)]
    for s in range(4):
        (x0, z0), (x1, z1) = per[s], per[(s + 1) % 4]
        L_ = math.hypot(x1 - x0, z1 - z0)
        nx, nz = ((0, 1), (1, 0), (0, -1), (-1, 0))[s]
        nu = (int(L_ / .045), int(L_ / .15), 2)[d.lod]

        def pos(a, b, x0=x0, z0=z0, x1=x1, z1=z1, L_=L_, nx=nx, nz=nz, off=0.0):
            u = a * L_
            f = (.5 + .5 * math.sin(u * 21 + math.sin(u * 5.1) * 1.4)) * .062 * b ** .8 + .02 * b
            f *= min(1, a * 14, (1 - a) * 14) * .75 + .25
            return Vector((x0 + (x1 - x0) * a + nx * (f + off), y - drop * b, z0 + (z1 - z0) * a + nz * (f + off)))
        nv = (6, 3, 1)[d.lod]
        d.tgrid(nu, nv, lambda a, b: pos(a, b * .80), key, lambda a, b: (a * L_ / .3, b * 2.2), "ClothWhite", (nx, 0, nz))
        d.tgrid(nu, 1, lambda a, b: pos(a, .80 + b * .17), ("Cloth", "AdrasRed"), lambda a, b: (a * L_ / .5, b * .3), "ClothRed", (nx, 0, nz))
        d.tgrid(nu, 1, lambda a, b: pos(a, .97 + b * .03, off=.002), ("Cloth", "AdrasRed"), lambda a, b: (a * L_ / .5, .5), "Gold", (nx, 0, nz))
        if d.lod == 0:                                                       # золотой шнур по кайме
            for i in range(nu):
                d.tb(tuple(pos(i / nu, .80, off=.004)), tuple(pos((i + 1) / nu, .80, off=.004)), .0045, 4, "Gold")


def bouquet(d, c, s=1.0, keys=("RoseRed", "PetuniaWhite", "RosePink")):
    """Букет роз в расписной вазе: каждый цветок — спираль лепестков."""
    x, y, z = c
    lathe(d, c, [(.040 * s, 0), (.052 * s, .03 * s), (.046 * s, .09 * s), (.030 * s, .13 * s), (.048 * s, .165 * s), (.043 * s, .163 * s), (.026 * s, .13 * s)], ["Cobalt", "RishtanTurq", "Porcelain", "RishtanTurq", "Gold", "Cobalt"], 22)
    n = (15, 9, 5)[d.lod]
    for k in range(n):
        q, t = k * 2.4, math.sqrt((k + .5) / n)
        v = Vector((math.cos(q) * t, 1.25 - .55 * t, math.sin(q) * t)).normalized()
        p = Vector((x, y + .16 * s, z)) + v * .165 * s
        key = keys[k % len(keys)]
        if d.lod:
            d.sp(tuple(p), .034 * s, key, segs=6, rings=4)
            continue
        d.tb((x, y + .15 * s, z), tuple(p), .003, 4, "LeafDeep")
        U = v.cross(Vector((.3, .1, 1))).normalized()
        W = U.cross(v)
        for ring, (m, r0, lift, open_) in enumerate(((5, .012, .016, .15), (6, .022, .010, .45), (7, .031, .001, .95))):   # лепестки в три круга
            for j in range(m):
                a = PI2 * (j + .5 * ring) / m
                o = U * math.cos(a) + W * math.sin(a)
                e = W * math.cos(a) - U * math.sin(a)
                b0 = p + o * r0 * .45 * s + v * (lift - .012) * s
                b1 = p + o * r0 * (.9 + .25 * open_) * s + v * (lift + .010) * s
                b2 = p + o * r0 * (1.0 + .55 * open_) * s + v * (lift + .018 - .012 * open_) * s
                w = r0 * .72 * s
                kk = d.k(key)
                for q4 in ([b0 - e * w * .5, b0 + e * w * .5, b1 + e * w, b1 - e * w], [b1 - e * w, b1 + e * w, b2 + e * w * .55, b2 - e * w * .55]):
                    d.face(q4, kk, out=o + v * .4)
                    d.face(q4, kk, out=-o - v * .4)
        for j in range(2):
            a = q + 1.3 + j * 2.2
            o = U * math.cos(a) + W * math.sin(a)
            e = v.cross(o)
            m0, m1, m2 = p - v * .03 * s, p - v * .015 * s + o * .035 * s, p - v * .022 * s + o * .072 * s
            for sg in (1, -1):
                d.face([m0, m1 + e * .017 * s, m2, m1 - e * .017 * s], d.k("LeafBright" if j else "LeafDeep"), out=v * sg)


def sweets(d, c, r):
    """Блюдо сладостей: навват, курага, орехи, парварда."""
    lyagan(d, c, r, 1)
    if d.lod == 2:
        return
    x, y, z = c
    for i in range((44, 14)[d.lod]):
        q, t = i * 2.4, math.sqrt((i + .5) / (44, 14)[d.lod])
        key = ("Navvot", "Kuraga", "ClothWhite", "Walnut" if "Walnut" in _pal() else "WoodLight", "RosePink")[int((q % PI2) / PI2 * 5)]
        d.sp((x + math.cos(q) * t * r * .68, y + .034 + .032 * (1 - t), z + math.sin(q) * t * r * .68), r * .085, key, segs=8, rings=5, sc=(1, .72, .85))


def plov(d, c, R):
    """Плов горкой: рис, соломка моркови, куски мяса, головка чеснока, нут."""
    lyagan(d, c, R, 0)
    x, y, z = c
    d.sp((x, y + .028, z), R * .72, "PlovRice", segs=d.seg(24), rings=(9, 6, 4)[d.lod], sc=(1, .36, 1), floor=y + .02)
    if d.lod == 2:
        return
    h = lambda k: y + .028 + R * .72 * .36 * math.sqrt(max(0, 1 - k * k))
    for i in range((150, 24)[d.lod]):
        q, k = i * 2.4, math.sqrt((i + .5) / (150, 24)[d.lod]) * .96
        a = d.r.uniform(0, math.pi)
        p = Vector((x + math.cos(q) * k * R * .72, h(k) + .001, z + math.sin(q) * k * R * .72))
        l = Vector((math.cos(a), d.r.uniform(-.2, .2), math.sin(a))) * (.013 if i % 3 else .007)
        d.tb(tuple(p - l), tuple(p + l), .0026 if i % 3 else .0021, 4, "Carrot" if i % 3 else "ClothWhite")
    for i in range((9, 4)[d.lod]):
        q, k = i * 2.4, math.sqrt(i / 9) * .42
        d.sp((x + math.cos(q) * k * R, h(k * 1.38) + .010, z + math.sin(q) * k * R), .021, "MeatGrill" if "MeatGrill" in _pal() else "Kazy", segs=8, rings=5, sc=(1.25, .75, .95), jit=.10)
    lathe(d, (x, h(0) + .010, z), [(.012, 0), (.026, .008), (.028, .020), (.015, .034), (.005, .048)], "Cream", 12)


def non_pile(d, c, n, r=.15):
    F.stack(d, c, n, r)


def b_wedding_table(d):
    """Свадебный стол 3 м: скатерть складками с адрасовой каймой, лепёшки, плов, вазы фруктов, чайники, пиалы, розы."""
    H = .78
    d.bx((0, H - .03, 0), (2.94, .04, .84), "WoodMid")
    cloth_top(d, 3.0, .9, H, .768)
    d.tgrid(24 if d.lod == 0 else 6, 1, lambda a, b: Vector(((a - .5) * 3.0, H + .003, (b - .5) * .30)), ("Cloth", "IkatB"), lambda a, b: (b * .5, a * 3.3), "ClothRed", (0, 1, 0))   # дорожка-икат
    y = H + .005
    plov(d, (0, y, .06), .25)
    for s in (-1, 1):
        vase_fruit(d, (s * .78, y, .02), .17)
        sweets(d, (s * .44, y, .22), .13)
        choynak(d, (s * .36, y, -.18), 1.0, "Cobalt", 0 if s > 0 else 180)
        bouquet(d, (s * .58, y, -.27), 1.0)
        non_pile(d, (s * 1.24, y, -.10), 4, .145)
        F.non(d, (s * 1.12, y, .24), .13, (0, 1, 0), 1.0)
        for j in range(4):
            piala(d, (s * (.24 + .30 * j), y, .37 if j != 2 else .38), kind=j)
            if d.lod < 2:
                piala(d, (s * (.20 + .33 * j), y, -.38), kind=j + 1)


def b_dastarkhan(d):
    """Дастархан: ковёр с бахромой, курпачи, скатерть; плов, фрукты, чай."""
    if d.lod < 2:
        nx = 12
        d.tgrid(nx, 8, lambda a, b: Vector(((a - .5) * 3.6, .018 + .002 * math.sin(a * 9) * math.sin(b * 7), (b - .5) * 2.8)), ("Cloth", "Carpet"), lambda a, b: (b, a * 1.3), "Bordo", (0, 1, 0))
        for s in (-1, 1):
            d.bx((0, .008, s * 1.4), (3.6, .018, .012), "Bordo")
            d.bx((s * 1.8, .008, 0), (.012, .018, 2.8), "Bordo")
            for k in range((56, 14)[d.lod]):
                z = -1.38 + 2.76 * k / ((56, 14)[d.lod] - 1)
                d.tb((s * 1.8, .010, z), (s * 1.865, .004, z + d.r.uniform(-.012, .012)), .0045, 4, "Cream", r1=.002)
    else:
        d.bx((0, .012, 0), (3.6, .02, 2.8), "Bordo")
    for z, layer, fb in ((-.98, "AdrasPink", "AdrasPink"), (.98, "AdrasPurple", "AdrasPurple")):          # стёганые курпачи: мягкие валики
        for x in (-.82, .82):
            def pos(a, b, x=x, z=z):
                e = min(a, 1 - a, 1) * 9
                g = min(b, 1 - b, 1) * 5
                k = (min(1, e) * min(1, g)) ** .45
                q = .012 * abs(math.sin(a * math.pi * 6)) + .010 * abs(math.sin(b * math.pi * 3))
                return Vector((x + (a - .5) * 1.54, .02 + (.062 + q) * k, z + (b - .5) * .64))
            d.tgrid((24, 8, 2)[d.lod], (12, 4, 1)[d.lod], pos, ("Cloth", layer), lambda a, b: (a * 2.2, b * .7), fb, (0, 1, 0))
    d.tgrid((30, 6, 1)[d.lod], (12, 2, 1)[d.lod], lambda a, b: Vector(((a - .5) * 2.3, .028 + .0025 * math.sin(a * 31) * math.sin(b * 13), (b - .5) * 1.05)), LINEN, lambda a, b: (a * 7.6, b * 3.5), "ClothWhite", (0, 1, 0))
    for s in (-1, 1):
        d.tgrid(1, 1, lambda a, b: Vector(((a - .5) * 2.3, .033, s * .47 + (b - .5) * .07)), ("Cloth", "AdrasRed"), lambda a, b: (a * 4.6, b * .25), "ClothRed", (0, 1, 0))
    y = .032
    plov(d, (-.05, y, 0), .26)
    vase_fruit(d, (.72, y, .10), .16)
    non_pile(d, (-.78, y, .08), 3, .15)
    F.non(d, (-.52, y, -.28), .14, (0, 1, 0), 2.0)
    sweets(d, (.33, y, .25), .12)
    choynak(d, (.42, y, -.24), 1.05, "Cobalt", 30)
    for j in range(6):
        piala(d, (-.95 + .38 * j, y, .38 if j % 2 else -.40), kind=j)


ASSETS = {"Wedding_Table": (b_wedding_table, 3, "feast"), "Dastarkhan": (b_dastarkhan, 3, "feast")}
LAYOUTS = {
    "wedding": ([("Wedding_Table", 0, 0, 0)], ((.9, 1.75, 2.5), (.05, .82, 0)), 34, 8.0),
    "wclose": ([("Wedding_Table", 0, 0, 0)], ((1.0, 1.25, 1.0), (.62, .86, 0)), 36, 8.0),
    "dastar": ([("Dastarkhan", 0, 0, 0)], ((1.2, 1.7, 2.6), (0, .1, 0)), 32, 8.0),
}


def _hook():
    P.ASSETS, P.LAYOUTS, P.RENDER_SUB, P.build = ASSETS, LAYOUTS, "feast", build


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
