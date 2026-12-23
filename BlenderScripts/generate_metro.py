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


def build(col, name, lod):
    d = PL.DT(lod=lod, seed=zlib.crc32(name.encode()))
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


def b_hall(d):
    """Кассовый зал: стены в мраморе, майоликовый пояс, кассы, турникеты, схема линий."""
    lod = d.lod
    h1 = -2.0
    z0, z1, W = M_Z1, M_V1, M_VW
    d.bx((0, M_F - 0.05, (z0 + z1) / 2), (2 * W, 0.1, z1 - z0), "Marble" if "Marble" in d_keys() else "Travertine")
    quad(d, [(-W, h1, z0), (W, h1, z0), (W, h1, z1), (-W, h1, z1)], "Cream", (0, -1, 0))
    for s in (-1, 1):
        quad(d, [(s * W, M_F, z0), (s * W, M_F, z1), (s * W, h1, z1), (s * W, h1, z0)], "Travertine", (-s, 0, 0))
        xm = s * (M_SW + W) / 2                                            # простенки по бокам лестницы
        d.bx((xm, (M_F + h1) / 2, z0 - 0.1), (W - M_SW, h1 - M_F, 0.2), "Travertine")
        d.bx((s * (W - 0.03), M_F + 2.75, (z0 + z1) / 2), (0.06, 0.5, z1 - z0), "~majol")
        d.bx((s * (W - 0.05), M_F + 0.12, (z0 + z1) / 2), (0.1, 0.24, z1 - z0), "Stone")
        if lod < 2:
            d.bx((s * W * 0.55, h1 - 0.05, (z0 + z1) / 2), (0.3, 0.08, z1 - z0 - 1.2), "MetroGlow")
    quad(d, [(-M_SW, M_TOP, z0), (M_SW, M_TOP, z0), (M_SW, h1, z0), (-M_SW, h1, z0)], "TealDeep", (0, 0, 1))
    # касса слева: окно, прилавок, вывеска
    x = -W + 0.45
    d.bx((x, M_F + 0.55, 8.4), (0.9, 1.1, 2.6), "WoodMid"); d.bx((x + 0.05, M_F + 1.13, 8.4), (1.05, 0.06, 2.7), "Stone")
    d.bx((x, M_F + 1.7, 8.4), (0.7, 1.1, 2.5), "GlassClear"); d.bx((x, M_F + 2.4, 8.4), (0.95, 0.3, 2.7), "Cobalt")
    # турникеты: пять тумб, четыре прохода по 1.1 м
    for i in range(5):
        x = -2.9 + i * 1.45
        d.bx((x, M_F + 0.52, 9.6), (0.26, 1.04, 1.3), "Metal"); d.bx((x, M_F + 1.06, 9.6), (0.3, 0.06, 1.36), "Cobalt")
        if lod < 2:
            d.bx((x, M_F + 1.1, 9.1), (0.16, 0.02, 0.2), "LedBlue")
    for s in (-1, 1):
        d.bx((s * (3.05 + W) / 2, M_F + 0.5, 9.6), (W - 3.05, 0.05, 0.05), "Metal"); d.bx((s * (3.05 + W) / 2, M_F + 0.95, 9.6), (W - 3.05, 0.05, 0.05), "Metal")
    # схема линий на правой стене: три линии с кружками (названия — только наша станция)
    if lod < 2:
        x = W - 0.07
        d.bx((x, M_F + 1.6, 8.3), (0.05, 1.3, 2.3), "Cream")
        for k, (key, pts) in enumerate((("ClothRed", ((-1.0, 1.2), (-0.3, 1.5), (1.0, 1.5))), ("Cobalt", ((-0.9, 2.05), (0.1, 1.5), (0.5, 1.15), (1.0, 1.15))), ("TealDeep", ((-0.2, 2.1), (-0.2, 1.3), (0.6, 1.9), (1.0, 1.9))))):
            for (a, b), (e, f) in zip(pts, pts[1:]):
                d.beam((x - 0.035, M_F + b, 8.3 + a), (x - 0.035, M_F + f, 8.3 + e), 0.02, 0.05, key)
            for a, b in pts:
                d.tb((x - 0.03, M_F + b, 8.3 + a), (x - 0.055, M_F + b, 8.3 + a), 0.055, 10, "ClothWhite")


def d_keys():
    import posht_lib as L
    return L.PALETTE


def vault(x):
    """Высота свода над платформенным залом: пологий эллипс от пят на стенах."""
    y_s = M_F + 2.9
    return y_s + (M_TOP - y_s) * math.sqrt(max(0.0, 1 - (x / M_TW) ** 2))


def b_platform(d):
    """Платформенный зал: островная платформа, рёбра свода с золотыми звёздами, путевые стены в кобальтовой майолике, люстры, скамьи."""
    lod = d.lod
    z0, z1, TR = M_V1, M_L1, M_F - 1.15
    L_ = z1 - z0
    zc = (z0 + z1) / 2
    d.bx((0, M_F - 0.1, zc), (2 * M_PW, 0.2, L_), "Travertine")
    if lod < 2:
        for i in range(18):
            zz = z0 + 1.0 + i * 2.0
            for k, (r, key) in enumerate(((0.62, "Cobalt"), (0.42, "Cream"), (0.24, "Terracotta"))):
                quad(d, [(-r, M_F + 0.003 + k * 0.002, zz), (0, M_F + 0.003 + k * 0.002, zz + r), (r, M_F + 0.003 + k * 0.002, zz), (0, M_F + 0.003 + k * 0.002, zz - r)], key, (0, 1, 0))
        for x in (-1.1, 1.1, -3.1, 3.1):
            d.bx((x, M_F + 0.002, zc), (0.1, 0.006, L_), "Stone")
    for s in (-1, 1):
        d.bx((s * (M_PW - 0.02), M_F - 0.65, zc), (0.06, 1.0, L_), "ConcreteDark" if "ConcreteDark" in d_keys() else "Concrete")
        d.bx((s * (M_PW - 0.55), M_F + 0.003, zc), (0.14, 0.008, L_), "Marigold")                        # линия безопасности
        d.bx((s * (M_PW - 0.08), M_F + 0.003, zc), (0.16, 0.01, L_), "Cream")
        quad(d, [(s * M_PW, TR, z0), (s * M_TW, TR, z0), (s * M_TW, TR, z1), (s * M_PW, TR, z1)], "PaveDark", (0, 1, 0))
        xc = s * (M_PW + M_TW) / 2
        for r in (-0.72, 0.72):
            d.bx((xc + r, TR + 0.12, zc), (0.07, 0.14, L_), "Silver")
        if lod == 0:
            for i in range(int(L_ / 0.9)):
                d.bx((xc, TR + 0.03, z0 + 0.45 + i * 0.9), (2.2, 0.07, 0.22), "WoodDark")
        # путевая стена: цоколь, панно майолики между полуколоннами, название станции
        x = s * M_TW
        quad(d, [(x, TR, z0), (x, TR, z1), (x, M_F + 2.95, z1), (x, M_F + 2.95, z0)], "Travertine", (-s, 0, 0))
        bays = 6
        for i in range(bays):
            zz = z0 + (i + 0.5) * L_ / bays
            d.bx((x - s * 0.03, M_F + 1.3, zz), (0.06, 2.0, L_ / bays - 0.9), "CobaltMaj")
            if lod < 2:
                d.bx((x - s * 0.07, M_F + 1.3, zz), (0.03, 1.5, L_ / bays - 1.5), "~majol")
                d.bx((x - s * 0.06, M_F + 2.36, zz), (0.05, 0.06, L_ / bays - 0.8), "Gold")
        if lod < 2:
            for zz in (z0 + L_ * 0.25, z0 + L_ * 0.75):
                d.bx((x - s * 0.1, M_F + 1.3, zz), (0.04, 0.66, 3.0), "ClothWhite")
                TX.put(lambda pts, mi, out=None, X=x - s * 0.125, S=s, Z=zz: d.face([Vector((X, p[1], Z - S * p[0])) for p in pts], mi, out=Vector((-S, 0, 0))), "CHORSU", (0, M_F + 1.3, 0), 0.44, 2.6, d.k("DoppiBlack"), side=-1)
    # свод: рёбра-арки и гладкие пролёты
    n = (20, 12, 6)[lod]
    xs = [-M_TW * math.cos(math.pi * i / n) for i in range(n + 1)]
    ribs = 9
    for a, b in zip(xs, xs[1:]):
        m = (a + b) / 2
        quad(d, [(a, vault(a), z0), (b, vault(b), z0), (b, vault(b), z1), (a, vault(a), z1)], "Cream" if abs(m) > 1.6 else "Turquoise", (-m * 0.2, -1, 0))
        if lod < 2:
            for i in range(ribs):
                zz = z0 + 0.25 + i * (L_ - 0.5) / (ribs - 1)
                d.beam((a, vault(a) - 0.07, zz), (b, vault(b) - 0.07, zz), 0.4, 0.16, "Ganch" if "Ganch" in d_keys() else "MilkWall")
    # торцы: южный с проёмом из кассового зала, северный глухой с панно; порталы тоннелей — чёрные
    for zz, nz, hole in ((z0, 1, True), (z1, -1, False)):
        for a, b in zip(xs, xs[1:]):
            m = abs((a + b) / 2)
            lo = M_F + 4.12 if hole and m < M_VW * 0.75 else M_F if m < M_PW else M_F + 2.75
            va, vb = vault(a), vault(b)
            if max(va, vb) > lo:
                quad(d, [(a, lo, zz), (b, lo, zz), (b, max(vb, lo), zz), (a, max(va, lo), zz)], "Travertine", (0, 0, nz))
        for s in (-1, 1):
            quad(d, [(s * M_PW, TR, zz + nz * 0.01), (s * M_TW, TR, zz + nz * 0.01), (s * M_TW, M_F + 2.75, zz + nz * 0.01), (s * M_PW, M_F + 2.75, zz + nz * 0.01)], "SootDark", (0, 0, nz))
            d.bx((s * (M_PW + M_TW) / 2, M_F + 2.8, zz + nz * 0.08), (M_TW - M_PW, 0.14, 0.16), "Gold")
    if lod < 2:
        d.bx((0, M_F + 1.75, z1 - 0.05), (5.6, 2.5, 0.08), "Gold"); d.bx((0, M_F + 1.75, z1 - 0.1), (5.4, 2.3, 0.06), "~majol")
        for x in (-1.8, 0, 1.8):
            with d.at((x, M_F + 1.75, z1 - 0.14), 180):
                PL.star8(d, (0, 0, 0), 0.62, "Gold"); PL.star8(d, (0, 0, 0.012), 0.44, "Cobalt"); PL.star8(d, (0, 0, 0.024), 0.2, "Cream")
    # люстры-цветки и скамьи вокруг восьмигранных колонн-ваз
    for i in range(4):
        zz = z0 + L_ * (i + 0.5) / 4
        y = vault(0)
        d.tb((0, y, zz), (0, y - 0.75, zz), 0.03, 6, "Gold")
        d.tb((0, y - 0.75, zz), (0, y - 1.0, zz), 0.62, d.seg(16), "Gold", r1=0.5)
        k = (12, 8, 0)[lod]
        for j in range(k):
            q = 2 * math.pi * j / k
            d.sp((0.72 * math.cos(q), y - 0.95, zz + 0.72 * math.sin(q)), 0.13, "MetroGlow", segs=8, rings=6)
        d.sp((0, y - 1.05, zz), 0.34, "MetroGlow", segs=d.seg(14), rings=6, sc=(1, 0.6, 1))
    for zz in (17.5, 29.0, 40.5):
        d.bx((0, M_F + 0.42, zz), (0.5, 0.07, 2.6), "WoodLight")
        for q in (-1.0, 1.0):
            d.bx((0, M_F + 0.2, zz + q), (0.44, 0.4, 0.12), "Stone")
        d.bx((0, M_F + 0.8, zz), (0.06, 0.5, 2.6), "WoodMid")
        d.bx((0, M_F + 0.55, zz), (0.05, 0.3, 0.1), "Metal")


def b_car(d):
    """Вагон 16.6 м, выдуманный: молочный борт, бирюзовая полоса, тёплые окна, двери. Низ колёс — y = 0, нос по +Z."""
    lod = d.lod
    W, L_ = 2.75, CAR_L
    d.bx((0, 0.75, 0), (W - 0.3, 0.5, L_ - 0.6), "SootDark")
    d.bx((0, 1.45, 0), (W, 1.1, L_), "Porcelain"); d.bx((0, 1.3, 0), (W + 0.02, 0.26, L_ + 0.01), "Turquoise"); d.bx((0, 1.52, 0), (W + 0.024, 0.05, L_ + 0.012), "Gold")
    d.bx((0, 2.45, 0), (W - 0.04, 0.95, L_ - 0.04), "TrainGlow")
    d.bx((0, 3.1, 0), (W, 0.4, L_), "Porcelain")
    for s in (-1, 1):
        d.tb((s * (W / 2 - 0.35), 3.2, -L_ / 2), (s * (W / 2 - 0.35), 3.2, L_ / 2), 0.35, d.seg(12), "Porcelain")
    d.bx((0, 3.45, 0), (W - 0.7, 0.2, L_ - 0.02), "Porcelain")
    for s in (-1, 1):
        x = s * W / 2
        for i in range(9):                                          # простенки между окнами
            d.bx((x - s * 0.015, 2.45, -L_ / 2 + 0.25 + i * (L_ - 0.5) / 8), (0.05, 0.96, 0.32), "Porcelain")
        for zz in (-6.0, -2.0, 2.0, 6.0):                           # двери
            d.bx((x + s * 0.004, 2.0, zz), (0.05, 2.1, 1.3), "TealDeep"); d.bx((x + s * 0.01, 2.0, zz), (0.05, 2.1, 0.03), "SootDark")
            for q in (-0.32, 0.32):
                d.bx((x + s * 0.012, 2.4, zz + q), (0.05, 0.8, 0.4), "TrainGlow")
    for s in (-1, 1):                                               # лбы: стекло и фары
        z = s * L_ / 2
        d.bx((0, 2.45, z + s * 0.01), (W - 0.5, 0.85, 0.04), "GlassDark" if "GlassDark" in d_keys() else "SootDark")
        for x in (-0.95, 0.95):
            d.tb((x, 1.3, z), (x, 1.3, z + s * 0.05), 0.13, 10, "MetroGlow" if s > 0 else "ClothRed")
    if lod == 0:
        for zz in (-5.6, -3.6, 3.6, 5.6):
            for x in (-0.72, 0.72):
                d.tb((x - 0.06, 0.42, zz), (x + 0.06, 0.42, zz), 0.42, 14, "CastIron")


ASSETS = {"Metro_Stairs": (b_stairs, 2, "metro"), "Metro_Hall": (b_hall, 2, "metro"), "Metro_Platform": (b_platform, 2, "metro"), "Metro_Car": (b_car, 3, "metro")}
_ALL = [("Metro_Stairs", 0, 0, 0), ("Metro_Hall", 0, 0, 0), ("Metro_Platform", 0, 0, 0), ("Metro_Car", 6.35, 24, 0, M_F - 1.15 + 0.19), ("Metro_Car", 6.35, 41, 0, M_F - 1.15 + 0.19)]
LAYOUTS = {
    "platform": (_ALL, ((-2.6, M_F + 1.9, 12.6), (0.8, M_F + 1.9, 40.0)), 20, 80.0),
    "hall": (_ALL, ((1.6, M_F + 2.3, M_Z1 - 1.6), (-0.4, M_F + 1.4, 12.0)), 18, 80.0),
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
