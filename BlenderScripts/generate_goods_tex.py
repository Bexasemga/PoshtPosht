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


def lathe(tb, pos, segs, rings, sl, key=GOODS, urep=1.0, vrep=1.0, uvf=None):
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
            uv = (lambda p, q: uvf(p / segs, q / rings)) if uvf else (lambda p, q: (p / segs * urep, q / rings * vrep))
            tb.face_idx([idx[p][q] for p, q in cells], key, [enc(*uv(p, q), sl) for p, q in cells])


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


# ======================================================================== сухофрукты, виноград, курт — «живые» плоды на горках
_PEAKS = {}


def _peaks(name, k=12):
    """Макушки плодов в слое-россыпи (u, v 0..1): окно UV вокруг макушки даёт чистую шкурку без щелей."""
    if not _PEAKS:
        import numpy as np
        import posht_tex as T
        n = 128
        names, sl = T.GROUPS["Goods"], T.goods_slices(n)
        for nm, t in zip(names, sl):
            if not nm.startswith("Pile"):
                continue
            h = T.blur(t.height, 1.5)
            pts = []
            for f in np.argsort(h, axis=None)[::-1][:6000]:
                y, x = divmod(int(f), n)
                if all(((x - px + n / 2) % n - n / 2) ** 2 + ((y - py + n / 2) % n - n / 2) ** 2 > (0.07 * n) ** 2 for px, py in pts):
                    pts.append((x, y))
                    if len(pts) >= k:
                        break
            _PEAKS[nm] = [(x / n, 1 - y / n) for x, y in pts]
    return _PEAKS[name]


def blob(tb, c, r, segs, rings, name, rnd, w, jit=0.0, taper=0.0, yaw=0.0):
    """Эллипсоид-плод (полуоси r) с шкуркой — окном w×w вокруг случайной макушки слоя name (зеркально по шву)."""
    u0, v0 = rnd.choice(_peaks(name))
    u0, v0 = min(max(u0 - w / 2, 0.0), 1 - w), min(max(v0 - w / 2, 0.0), 1 - w)
    ph = rnd.uniform(0, 6.28)
    c = Vector(c)

    def pos(u, t):
        a, phi = 2 * math.pi * u + yaw, math.pi * t
        s_ = math.sin(phi)
        j = 1 + jit * math.sin(3 * a + ph) * s_
        z = -r[2] * math.cos(phi) * j
        k = 1 - taper * max(0.0, z / r[2])
        return (c.x + r[0] * s_ * math.cos(a) * j * k, c.y + r[1] * s_ * math.sin(a) * j * k, c.z + z)
    lathe(tb, pos, segs, rings, SL(name), uvf=lambda uu, vv: (u0 + w * abs(2 * uu - 1), v0 + w * abs(2 * vv - 1)))


def _lod(a, lod, lo=3):
    return max(lo, round(a * (1, 0.7, 0.5)[lod]))


def build_grapes(col, variant=0, lod=0):
    """Гроздь ~16 см: ягоды-шарики с шкуркой PileGrapes(Dark), веточка. LOD2 — одна «капля»."""
    tb, rnd = TB(), random.Random(400 + variant)
    name = ("PileGrapes", "PileGrapesDark")[variant % 2]
    if lod == 2:
        for x, y, z, r in ((0, 0, 0.03, 0.026), (0.022, 0.01, -0.005, 0.022), (-0.02, -0.012, -0.012, 0.022),
                           (0.004, 0.018, -0.03, 0.02), (-0.004, -0.004, -0.058, 0.016)):  # гроздь из 5 крупных «ягод»
            blob(tb, (x, y, z), (r,) * 3, 6, 3, name, rnd, 0.02)
    else:
        for y, n in [(0.055, 7), (0.03, 7), (0.005, 6), (-0.02, 5), (-0.045, 3), (-0.068, 1)]:
            rr = 0.012 + 0.03 * (y + 0.07) / 0.125
            for k in range(n):
                a = 2 * math.pi * k / n + rnd.uniform(-0.2, 0.2) + y * 20
                blob(tb, (rr * math.cos(a), rr * math.sin(a) * 0.85, y), (0.0125,) * 3, 6 if lod == 0 else 5, 3,
                     name, rnd, 0.02)
        tb.cyl((0, 0, 0.06), (0, 0, 0.09), 0.003, 4, "Stem", 0, r1=0.002)
    return tb.finish(f"SM_Grapes_V{variant}_LOD{lod}", col, smooth_angle=60)


def _single(name, r, win, taper=0.0, jit=0.08, seed=500):
    def build(col, variant=0, lod=0, _n=name):
        tb, rnd = TB(), random.Random(seed + variant)
        sc = (1, 1, 1) if variant == 0 else (1.12, 0.8, 1.05)
        blob(tb, (0, 0, 0), tuple(a * b for a, b in zip(r, sc)), _lod(10, lod), _lod(7, lod, 3), _n, rnd, win, jit=jit, taper=taper)
        return tb
    return build


def build_kuraga(col, variant=0, lod=0):
    """Курага: приплюснутая половинка 3.5 см."""
    tb = _single("PileKuraga", (0.018, 0.016, 0.006), 0.03, seed=500)(col, variant, lod)
    return tb.finish(f"SM_Kuraga_V{variant}_LOD{lod}", col, smooth_angle=60)


def build_raisin(col, variant=0, lod=0):
    """Изюм: горсть-кучка 6 см (14/8/1 изюминок), шкурка PileRaisin."""
    tb, rnd = TB(), random.Random(550 + variant)
    if lod == 2:
        blob(tb, (0, 0, 0.01), (0.032, 0.03, 0.016), 6, 3, "PileRaisin", rnd, 0.03)
    else:
        for k in range((14, 8)[lod]):
            a, rr = rnd.uniform(0, 6.28), rnd.uniform(0, 0.022)
            blob(tb, (rr * math.cos(a), rr * math.sin(a), 0.005 + (0.022 - rr) * 0.5 + rnd.uniform(0, 0.004)),
                 (0.006, 0.0078, 0.0042), 6, 4, "PileRaisin", rnd, 0.03, yaw=rnd.uniform(0, 6.28))
    return tb.finish(f"SM_Raisin_V{variant}_LOD{lod}", col, smooth_angle=60)


def build_walnut(col, variant=0, lod=0):
    """Грецкий орех 3.2 см: бугристый."""
    tb = _single("PileWalnut", (0.016, 0.0152, 0.0173), 0.05, jit=0.1, seed=600)(col, variant, lod)
    return tb.finish(f"SM_Walnut_V{variant}_LOD{lod}", col, smooth_angle=70)


def build_almond(col, variant=0, lod=0):
    """Миндаль 2.4 см: заострённая «капля», плоская."""
    tb = _single("PileAlmond", (0.008, 0.005, 0.012), 0.04, taper=0.55, jit=0.0, seed=620)(col, variant, lod)
    return tb.finish(f"SM_Almond_V{variant}_LOD{lod}", col, smooth_angle=60)


def build_date(col, variant=0, lod=0):
    """Финик 3.5 см: вытянутый, глянцевый."""
    tb = _single("PileDate", (0.011, 0.01, 0.018), 0.04, jit=0.06, seed=650)(col, variant, lod)
    return tb.finish(f"SM_Date_V{variant}_LOD{lod}", col, smooth_angle=60)


def build_kurt(col, variant=0, lod=0):
    """Курт: шарик 3.5 см; V1 — приплюснутый «таблеткой»."""
    sc = (0.0175, 0.0175, 0.0175) if variant == 0 else (0.0201, 0.0201, 0.01225)
    tb = _single("PileKurt", sc, 0.03, jit=0.08, seed=700)(col, 0, lod)
    return tb.finish(f"SM_Kurt_V{variant}_LOD{lod}", col, smooth_angle=50)


def fruit_ball(tb, c, rp, rq, skin, segs, rnd, rings=4, up=True, yaw=None, jit=0.04):
    """Целый плод с кожурой (весь слой skin на плод): rp — полуось по полюсам, rq — поперёк; up — полюс вверх.
    Для горок: сотни таких плодов на низких гранях дают настоящий объём, а не рельеф на плоскости."""
    yaw = rnd.uniform(0, 6.28) if yaw is None else yaw
    ph, cy, sy = rnd.uniform(0, 6.28), math.cos(yaw), math.sin(yaw)
    tilt = rnd.uniform(-0.35, 0.35)
    ct, st_ = math.cos(tilt), math.sin(tilt)
    c = Vector(c)

    def pos(u, t):
        a, phi = 2 * math.pi * u, math.pi * t
        s_ = math.sin(phi)
        j = 1 + jit * math.sin(3 * a + ph) * s_
        px, py, pz = -rp * math.cos(phi) * j, rq * s_ * math.sin(a) * j, rq * s_ * math.cos(a) * j  # полюс по x
        if up:  # полюс вверх + лёгкий наклон
            px, py = py, px
            px, py = px * ct - py * st_, px * st_ + py * ct
        return (c.x + px * cy - pz * sy, c.y + py, c.z + px * sy + pz * cy)
    lathe(tb, pos, segs, rings, SL(skin))


TEX_BUILDERS = {
    "Melon": build_melon, "Watermelon": build_watermelon, "Pomegranate": build_pomegranate, "Tomato": build_tomato,
    "Apple": build_apple, "Pepper": build_pepper, "Cucumber": build_cucumber, "Non": build_non, "Atlas": build_atlas,
    "Grapes": build_grapes, "Kuraga": build_kuraga, "Raisin": build_raisin, "Walnut": build_walnut, "Almond": build_almond,
    "Date": build_date, "Kurt": build_kurt,
}
