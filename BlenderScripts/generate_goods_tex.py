"""Этап 6, раскатка текстур: товары с настоящими UV (группа Goods, материал TEX_Goods).

Подменяют палитровые модели в generate_products.BUILDERS (дыня, арбуз, гранат, помидор, яблоко, огурец, перец, нон)
и атлас (ткань Cloth, икат). Имена, оси и размеры — прежние: pivot в центре, дыня/арбуз/огурец лежат вдоль Unity Z,
остальное «стоит» вдоль Unity Y. Мелочь (виноград, сухофрукты, курт, специи) остаётся палитровой — её видно
горками, а у горок своя текстура-«россыпь» (generate_market.PILE).
Кожура: u — вокруг оси (тайлится), v — от низа/хвостика (0) к верху/носику (1).
"""
import math
import os
import random
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from mathutils import Vector  # noqa: E402

from posht_tex import TB, enc, slice_of  # noqa: E402

GOODS, CLOTH = "TEX_Goods", "TEX_Cloth"


def SL(name):
    return slice_of("Goods", name)


def lathe(tb, pos, segs, rings, sl, key=GOODS, urep=1.0, vrep=1.0):
    """Поверхность вращения: pos(u, t) -> точка (Unity), u 0..1 вокруг оси, t 0..1 от полюса до полюса.
    Шов по u дублирует вершины (UV на шве не рвутся), обход наружу проверяется на экваторе."""
    idx = [[tb.vert(pos(i / segs, j / rings)) for j in range(rings + 1)] for i in range(segs + 1)]
    j0 = rings // 2
    a_, b_, c_ = Vector(pos(0, j0 / rings)), Vector(pos(1 / segs, j0 / rings)), Vector(pos(0, (j0 + 1) / rings))
    ax = Vector(pos(0, 0)) + (Vector(pos(0, 1)) - Vector(pos(0, 0))) * (j0 / rings)  # точка на оси рядом
    flip = (b_ - a_).cross(c_ - a_).dot(a_ - ax) < 0
    for i in range(segs):
        for j in range(rings):
            cells = [(i, j), (i + 1, j), (i + 1, j + 1), (i, j + 1)]
            if flip:
                cells = cells[::-1]
            tb.face_idx([idx[p][q] for p, q in cells], key, [enc(p / segs * urep, q / rings * vrep, sl) for p, q in cells])


def _star(tb, c, n, r_tip, half_w, key, y_drop=0.0):
    """Звёздочка-чашелистик (двусторонние треугольники) в плоскости XZ над точкой c."""
    c = Vector(c)
    for i in range(n):
        a = i / n * 2 * math.pi
        tip = c + Vector((math.cos(a) * r_tip, -y_drop, math.sin(a) * r_tip))
        side = Vector((-math.sin(a), 0, math.cos(a))) * half_w
        tb.face([c - side, c + side, tip], key, [(0, 0)] * 3, out=(0, 1, 0))
        tb.face([c - side, c + side, tip], key, [(0, 0)] * 3, out=(0, -1, 0))


# ======================================================================== дыня (из пробы) и арбуз
def build_melon(col, variant=0, lod=0):
    """Дыня: V0 — «гуляби» (оранжево-жёлтая, частая сетка), V1 — «торпеда» (бледная, крупная светлая сетка).
    10 долек, лёгкие бугры. LOD0 ≈1.5k, LOD1 ≈300, LOD2 ≈120 треугольников."""
    segs, rings = (36, 16, 10)[lod], (22, 10, 6)[lod]
    R, Lz, ex = 0.118 / 1.03, (0.132, 0.17)[variant % 2], (0.78, 0.7)[variant % 2]
    ph = random.Random(300 + variant).uniform(0, 6.28)
    tb = TB()

    def pos(u, t):
        a = 2 * math.pi * u
        s = math.sin(math.pi * t)
        rib = 1 + 0.03 * math.cos(10 * a) * min(1.0, s * 2.5)
        bump = 1 + 0.012 * math.sin(3 * a + ph) * math.sin(2 * math.pi * t * 1.5 + ph)
        r = R * (s ** ex) * rib * bump
        return (r * math.cos(a), r * math.sin(a), -Lz * math.cos(math.pi * t))
    lathe(tb, pos, segs, rings, SL(("MelonGulyabi", "MelonTorpedo")[variant % 2]))
    if lod < 2:
        tb.cyl((0, 0, Lz - 0.006), (0, 0.012, Lz + 0.028), 0.011, 6, "Stem", 0, r1=0.007)
    return tb.finish(f"SM_Melon_V{variant}_LOD{lod}", col, smooth_angle=70)


def build_watermelon(col, variant=0, lod=0):
    """Арбуз ~30×34 см: почти шар, полосы и земляное пятно — текстура. V1 чуть круглее."""
    segs, rings = (40, 18, 10)[lod], (24, 10, 6)[lod]
    R, Lz = (0.15, 0.152)[variant % 2], (0.17, 0.158)[variant % 2]
    ph = random.Random(200 + variant).uniform(0, 6.28)
    tb = TB()

    def pos(u, t):
        a = 2 * math.pi * u
        s = math.sin(math.pi * t)
        bump = 1 + 0.01 * math.sin(3 * a + ph) * math.sin(2 * math.pi * t + ph)
        r = R * (s ** 0.88) * bump
        return (r * math.cos(a), r * math.sin(a), -Lz * math.cos(math.pi * t))
    lathe(tb, pos, segs, rings, SL("Watermelon"), urep=1.0)
    if lod < 2:
        tb.cyl((0, 0, Lz - 0.005), (0, 0.004, Lz + 0.022), 0.009, 5, "Stem", 0, r1=0.006)
    return tb.finish(f"SM_Watermelon_V{variant}_LOD{lod}", col, smooth_angle=70)


# ======================================================================== «стоячие» плоды (ось Unity Y)
def _upright(pos_r_y, u, t):
    r, y = pos_r_y(u, t)
    a = 2 * math.pi * u
    return (r * math.cos(a), y, r * math.sin(a))


def build_pomegranate(col, variant=0, lod=0):
    """Гранат Ø9.4 см: чуть гранёный (6 граней), приплюснутый, корона из 6 зубцов."""
    segs, rings = (24, 12, 8)[lod], (16, 8, 6)[lod]
    R = 0.047
    rnd = random.Random(300 + variant)
    ph = rnd.uniform(0, 6.28)
    tb = TB()

    def ry(u, t):
        a = 2 * math.pi * u
        s = math.sin(math.pi * t)
        k = 1 + 0.03 * math.cos(6 * a + ph) * s + 0.015 * math.sin(2 * a + ph)
        y = -R * 0.92 * math.cos(math.pi * t)
        if t > 0.85:  # плечики к короне
            y -= R * 0.12 * ((t - 0.85) / 0.15) ** 2
        return R * (s ** 0.9) * k, y
    lathe(tb, lambda u, t: _upright(ry, u, t), segs, rings, SL("Pomegranate"))
    if lod < 2:
        top = R * 0.8
        tb.cyl((0, top - 0.004, 0), (0, top + 0.012, 0), 0.012, 6, "PomegranateDark", 0, r1=0.014)
        for i in range(6):
            a = i / 6 * 2 * math.pi
            base = Vector((math.cos(a) * 0.012, top + 0.012, math.sin(a) * 0.012))
            tip = Vector((math.cos(a) * 0.017, top + 0.026, math.sin(a) * 0.017))
            side = Vector((-math.sin(a), 0, math.cos(a))) * 0.005
            for o in (1, -1):
                tb.face([base - side, base + side, tip], "PomegranateDark", [(0, 0)] * 3,
                        out=Vector((math.cos(a), 0, math.sin(a))) * o)
    return tb.finish(f"SM_Pomegranate_V{variant}_LOD{lod}", col, smooth_angle=60)


def build_tomato(col, variant=0, lod=0):
    """Помидор Ø7 см: приплюснутый, 5 долей, ямка у плодоножки, зелёная звёздочка."""
    segs, rings = (24, 12, 8)[lod], (14, 8, 6)[lod]
    R = 0.036 * (1.0, 0.92)[variant % 2]
    tb = TB()

    def ry(u, t):
        a = 2 * math.pi * u
        s = math.sin(math.pi * t)
        k = 1 + 0.05 * math.cos(5 * a) * s
        y = -R * 0.78 * math.cos(math.pi * t)
        if t > 0.8:
            y -= R * 0.18 * ((t - 0.8) / 0.2) ** 2
        return R * (s ** 0.8) * k, y
    lathe(tb, lambda u, t: _upright(ry, u, t), segs, rings, SL("Tomato"))
    if lod < 2:
        _star(tb, (0, R * 0.62 + 0.003, 0), 5, 0.02, 0.004, "Leaf", y_drop=0.004)
    return tb.finish(f"SM_Tomato_V{variant}_LOD{lod}", col, smooth_angle=70)


def build_apple(col, variant=0, lod=0):
    """Яблоко Ø7.6 см: ямки сверху и снизу, сужение книзу; V0 — красное с румянцем, V1 — зелёное."""
    segs, rings = (24, 12, 8)[lod], (16, 8, 6)[lod]
    R = 0.038
    tb = TB()

    def ry(u, t):
        s = math.sin(math.pi * t)
        y = -R * 0.9 * math.cos(math.pi * t)
        taper = 0.88 + 0.12 * min(1.0, t * 1.6)
        if t > 0.82:
            y -= R * 0.32 * ((t - 0.82) / 0.18) ** 2
        if t < 0.12:
            y += R * 0.12 * ((0.12 - t) / 0.12) ** 2
        return R * (s ** 0.75) * taper, y
    lathe(tb, lambda u, t: _upright(ry, u, t), segs, rings, SL(("AppleRed", "AppleGreen")[variant % 2]))
    if lod < 2:
        tb.cyl((0, R * 0.5, 0), (0.003, R * 1.12, 0), 0.0028, 4, "Stem", 0)
    return tb.finish(f"SM_Apple_V{variant}_LOD{lod}", col, smooth_angle=70)


def build_pepper(col, variant=0, lod=0):
    """Сладкий перец 7.5×8.5 см: 4 доли, сужение книзу, ямка и плодоножка сверху. V0 — красный, V1 — жёлтый."""
    segs, rings = (24, 12, 8)[lod], (14, 7, 5)[lod]
    R, H = 0.037, 0.042
    tb = TB()

    def ry(u, t):
        a = 2 * math.pi * u
        s = math.sin(math.pi * t)
        y = -H * math.cos(math.pi * t)
        k = 1 + 0.12 * math.cos(4 * a) * min(1.0, s * 1.5)
        taper = 1 - 0.25 * max(0.0, -y / 0.04)
        if t > 0.85:
            y -= H * 0.2 * ((t - 0.85) / 0.15) ** 2
        return R * (s ** 0.65) * k * taper, y
    lathe(tb, lambda u, t: _upright(ry, u, t), segs, rings, SL(("PepperRed", "PepperYellow")[variant % 2]))
    if lod < 2:
        tb.cyl((0, H * 0.7, 0), (0.004, H + 0.018, 0), 0.0065, 6, "Leaf", 0, r1=0.0045)
    return tb.finish(f"SM_Pepper_V{variant}_LOD{lod}", col, smooth_angle=60)


def build_cucumber(col, variant=0, lod=0):
    """Огурец 18 см вдоль Unity Z, слегка изогнут; к хвостику (z−) тоньше, пупырышки — текстура."""
    segs, rings = (14, 8, 6)[lod], (18, 8, 5)[lod]
    R, Lz = 0.022, 0.09
    bend = 0.012 if variant == 0 else -0.008
    tb = TB()

    def pos(u, t):
        a = 2 * math.pi * u
        s = math.sin(math.pi * t)
        z = -Lz * math.cos(math.pi * t)
        r = R * (s ** 0.35) * (0.86 + 0.14 * t)
        return (r * math.cos(a) + bend * (1 - (z / Lz) ** 2), r * math.sin(a), z)
    lathe(tb, pos, segs, rings, SL("Cucumber"), urep=1.0, vrep=1.0)
    return tb.finish(f"SM_Cucumber_V{variant}_LOD{lod}", col, smooth_angle=70)


# ======================================================================== нон
def build_non(col, variant=0, lod=0):
    """Лепёшка нон Ø26 см: толстый румяный бортик, плоская середина. Штамп-чекич, кунжут, румянец — текстура
    NonTop (проекция сверху). Дно берёт клочок корки с края текстуры. Pivot — центр объёма."""
    segs = (32, 16, 8)[lod]
    R, rim_w, rim_h, mid_h = 0.13, 0.04, 0.032, 0.012
    prof = [(0.0, mid_h), (R - rim_w, mid_h), (R - rim_w * 0.6, rim_h), (R - rim_w * 0.15, rim_h * 0.92), (R, rim_h * 0.4), (R, 0.0)]
    if lod == 2:
        prof = [(0.0, mid_h), (R - rim_w, mid_h), (R - rim_w * 0.4, rim_h), (R, 0.0)]
    sl = SL("NonTop")
    rot = (0.0, 0.7)[variant % 2]
    y0 = -rim_h / 2
    tb = TB()

    def uv_top(p):
        x = p.x * math.cos(rot) - p.z * math.sin(rot)
        z = p.x * math.sin(rot) + p.z * math.cos(rot)
        return enc(0.5 + x / R * 0.49, 0.5 + z / R * 0.49, sl)

    def P(r, y, a):
        return Vector((r * math.cos(a), y0 + y, r * math.sin(a)))
    for k in range(len(prof) - 1):
        (r0, h0), (r1, h1) = prof[k], prof[k + 1]
        for i in range(segs):
            a0, a1 = 2 * math.pi * i / segs, 2 * math.pi * (i + 1) / segs
            q = [P(r0, h0, a0), P(r0, h0, a1), P(r1, h1, a1), P(r1, h1, a0)]
            if r0 == 0:
                q = [P(0, h0, 0), P(r1, h1, a1), P(r1, h1, a0)]
            d = Vector((math.cos((a0 + a1) / 2), 0, math.sin((a0 + a1) / 2)))
            nrm = Vector((0, 1, 0)) if abs(h1 - h0) < 1e-6 else d * (h0 - h1) + Vector((0, 1, 0)) * (r1 - r0)
            tb.face(q, GOODS, [uv_top(p) for p in q], out=nrm)
    bottom = [P(R, 0, 2 * math.pi * i / segs) for i in range(segs)]
    tb.face(bottom, GOODS, [enc(0.94 + 0.02 * p.x / R, 0.5 + 0.02 * p.z / R, sl) for p in bottom], out=(0, -1, 0))
    return tb.finish(f"SM_Non_V{variant}_LOD{lod}", col, smooth_angle=40)


# ======================================================================== атлас (ткань)
def build_atlas(col, variant=0, lod=0):
    """Отрез атласа 50×8×30 см, сложенный стопкой: икат из Cloth (V0 — IkatA, V1 — IkatB), мягкие фаски."""
    from posht_tex import slice_of as so
    sl = so("Cloth", ("IkatA", "IkatB")[variant % 2])
    tb = TB()
    bev = (0.012, 0.008, 0.0)[lod]
    tb.box((0, 0, 0), (0.5, 0.08, 0.3), CLOTH, sl, bevel=bev, tile=(0.6, 0.9))
    if lod == 0:  # складки: три слоя чуть разной ширины
        for k, y in enumerate((-0.026, 0.0, 0.026)):
            tb.box((0.003 * (k - 1), y, 0.151), (0.49 - 0.006 * k, 0.02, 0.004), CLOTH, sl, bevel=0.002,
                   tile=(0.6, 0.9), uvoff=(0.1 * k, 0.0))
    return tb.finish(f"SM_Atlas_V{variant}_LOD{lod}", col, smooth_angle=35)


TEX_BUILDERS = {
    "Melon": build_melon, "Watermelon": build_watermelon, "Pomegranate": build_pomegranate, "Tomato": build_tomato,
    "Apple": build_apple, "Pepper": build_pepper, "Cucumber": build_cucumber, "Non": build_non, "Atlas": build_atlas,
}
