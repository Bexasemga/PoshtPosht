"""Товары этапа 3 (бриф, раздел 4): огурец, виноград, перец, курага, изюм, грецкий орех, миндаль, финики,
лепёшка нон, курт, мешок специй, зира, ткань атлас.

Каждый товар — build_<id>(col, variant, lod) -> Object, координаты Unity (через MB из generate_chorsu),
pivot в центре объёма (как физический коллайдер), реальные размеры в метрах. Варианты — цвет/форма.
Регистрируются в generate_products.BUILDERS (экспорт: Products/SM_<Name>_V0/V1.fbx, LOD0–2).
"""
import math
import os
import random
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from mathutils import Vector  # noqa: E402

import posht_lib as L  # noqa: E402
from generate_chorsu import MB, UP  # noqa: E402


# ===================================================================== примитивы в осях Unity
def sphere(m, c, r, segs, rings, mi, scale=(1, 1, 1), jitter=0.0, rnd=None, mi_fn=None, deform=None):
    """UV-сфера, полюса по Y. mi_fn(i, j) -> индекс материала грани. deform(p_local) -> p_local."""
    c = Vector(c)
    sx, sy, sz = scale
    grid = []
    for j in range(rings + 1):
        phi = math.pi * j / rings - math.pi / 2
        row = []
        for i in range(segs):
            th = 2 * math.pi * i / segs
            p = Vector((math.cos(phi) * math.cos(th) * r * sx, math.sin(phi) * r * sy, math.cos(phi) * math.sin(th) * r * sz))
            if jitter and rnd and 0 < j < rings:
                p *= 1 + rnd.uniform(-jitter, jitter)
            if deform:
                p = deform(p)
            row.append(c + p)
        grid.append(row)
    for j in range(rings):
        for i in range(segs):
            k = (i + 1) % segs
            q = [grid[j][i], grid[j][k], grid[j + 1][k], grid[j + 1][i]]
            if j == 0:
                q = [grid[0][i], grid[1][k], grid[1][i]]
            elif j == rings - 1:
                q = [grid[j][i], grid[j][k], grid[j + 1][i]]
            ctr = sum(q, Vector()) / len(q)
            m.face(q, mi_fn(i, j) if mi_fn else mi, out=ctr - c)


def _lod(n, lod, lo=4):
    return max(lo, int(round(n * (1.0, 0.6, 0.4)[lod])))


def _done(m, name, col, keys, smooth=45):
    ob = m.finish(name, col, keys)
    if smooth:
        L.shade(ob, smooth_angle=smooth)
    return ob


# ===================================================================== фрукты/овощи
def build_cucumber(col, variant=0, lod=0):
    """Огурец 18 см, слегка изогнут, тёмный с светлыми продольными полосками, пупырышки (цветом)."""
    m = MB()
    segs, rings = _lod(8, lod), _lod(8, lod, 3)
    bend = 0.012 if variant == 0 else -0.008

    def deform(p):
        t = p.y / 0.09
        return Vector((p.x + bend * (1 - t * t), p.y, p.z))
    # ось огурца — Y (длина), потом поворачиваем на бок поворотом вершин: делаем сразу лёжа по Z
    sphere(m, (0, 0, 0), 1.0, segs, rings, 0, scale=(0.022, 0.09, 0.022),
           mi_fn=lambda i, j: 1 if i % 4 == 0 else 0, deform=deform)
    ob = _done(m, f"SM_Cucumber_V{variant}_LOD{lod}", col, ["Cucumber", "CucumberLight"])
    ob.data.transform(__import__("mathutils").Matrix.Rotation(math.radians(90), 4, "X"))  # лёжа вдоль Unity Z
    return ob


def build_grapes(col, variant=0, lod=0):
    """Гроздь ~16 см: ягоды-конус, веточка сверху. LOD2 — одна гранёная «капля»."""
    m = MB()
    rnd = random.Random(400 + variant)
    if lod == 2:
        sphere(m, (0, 0, 0), 1.0, 6, 4, 0, scale=(0.045, 0.075, 0.04))
    else:
        rows = [(0.055, 7), (0.03, 7), (0.005, 6), (-0.02, 5), (-0.045, 3), (-0.068, 1)]
        for y, n in rows:
            rr = 0.012 + 0.03 * (y + 0.07) / 0.125
            for k in range(n):
                a = 2 * math.pi * k / n + rnd.uniform(-0.2, 0.2) + y * 20
                p = (rr * math.cos(a), y, rr * math.sin(a) * 0.85)
                sphere(m, p, 0.0125, 6 if lod == 0 else 4, 4 if lod == 0 else 3, 0)
        m.cyl((0, 0.06, 0), 0.003, 0.03, 4, 1)
    keys = [["GrapeGreen", "Stem"], ["GrapeDark", "Stem"]][variant % 2]
    return _done(m, f"SM_Grapes_V{variant}_LOD{lod}", col, keys)


def build_pepper(col, variant=0, lod=0):
    """Сладкий перец: 4 доли, 8 см, зелёная плодоножка."""
    m = MB()
    segs, rings = _lod(12, lod), _lod(7, lod, 4)

    def deform(p):
        a = math.atan2(p.z, p.x)
        k = 1 + 0.12 * math.cos(4 * a)
        taper = 1 - 0.25 * max(0.0, -p.y / 0.04)
        return Vector((p.x * k * taper, p.y, p.z * k * taper))
    sphere(m, (0, 0, 0), 1.0, segs, rings, 0, scale=(0.037, 0.042, 0.037), deform=deform)
    if lod < 2:
        m.cyl((0, 0.036, 0), 0.007, 0.022, 5, 1, top_radius=0.005)
    keys = [["PepperRed", "Leaf"], ["PepperYellow", "Leaf"]][variant % 2]
    return _done(m, f"SM_Pepper_V{variant}_LOD{lod}", col, keys)


# ===================================================================== сухофрукты и орехи
def build_kuraga(col, variant=0, lod=0):
    """Курага: приплюснутая половинка 3.5 см."""
    m = MB()
    sphere(m, (0, 0, 0), 1.0, _lod(8, lod), _lod(4, lod, 3), 0, scale=(0.018, 0.006, 0.016),
           jitter=0.08, rnd=random.Random(500 + variant))
    return _done(m, f"SM_Kuraga_V{variant}_LOD{lod}", col, [["Kuraga"], ["Orange"]][variant % 2], smooth=60)


def build_raisin(col, variant=0, lod=0):
    """Изюм: горсть (кучка 6 см) — по одной изюминке брать незачем. V0 тёмный, V1 золотистый."""
    m = MB()
    rnd = random.Random(550 + variant)
    n = (14, 8, 1)[lod]
    if lod == 2:
        sphere(m, (0, 0.01, 0), 1.0, 6, 3, 0, scale=(0.032, 0.016, 0.03))
    for k in range(n if lod < 2 else 0):
        a, rr = rnd.uniform(0, 6.28), rnd.uniform(0, 0.022)
        y = 0.005 + (0.022 - rr) * 0.5 + rnd.uniform(0, 0.004)
        sphere(m, (rr * math.cos(a), y, rr * math.sin(a)), 0.006, 5, 3, 0, scale=(1, 0.7, 1.3))
    return _done(m, f"SM_Raisin_V{variant}_LOD{lod}", col, [["Raisin"], ["RaisinGold"]][variant % 2], smooth=60)


def build_walnut(col, variant=0, lod=0):
    """Грецкий орех 3.2 см: бугристый, со швом."""
    m = MB()
    rnd = random.Random(600 + variant)
    segs = _lod(10, lod)
    sphere(m, (0, 0, 0), 0.016, segs, _lod(7, lod, 4), 0, scale=(1, 1.08, 0.95), jitter=0.1, rnd=rnd,
           mi_fn=lambda i, j: 1 if i in (0, segs // 2) else 0)
    return _done(m, f"SM_Walnut_V{variant}_LOD{lod}", col, ["Walnut", "WoodMid"], smooth=None)


def build_almond(col, variant=0, lod=0):
    """Миндаль 2.4 см: заострённая «капля», плоская."""
    m = MB()

    def deform(p):
        if p.z > 0:
            k = 1 - 0.55 * (p.z / 0.012)
            return Vector((p.x * k, p.y * k, p.z))
        return p
    sphere(m, (0, 0, 0), 1.0, _lod(8, lod), _lod(5, lod, 3), 0, scale=(0.008, 0.005, 0.012), deform=deform)
    return _done(m, f"SM_Almond_V{variant}_LOD{lod}", col, [["Almond"], ["Walnut"]][variant % 2], smooth=60)


def build_date(col, variant=0, lod=0):
    """Финик 3.5 см: вытянутый, глянцевый."""
    m = MB()
    sphere(m, (0, 0, 0), 1.0, _lod(8, lod), _lod(5, lod, 3), 0, scale=(0.011, 0.01, 0.018),
           jitter=0.06, rnd=random.Random(650 + variant))
    return _done(m, f"SM_Date_V{variant}_LOD{lod}", col, [["Date"], ["Raisin"]][variant % 2], smooth=60)


# ===================================================================== другое
def build_non(col, variant=0, lod=0):
    """Лепёшка нон Ø26 см: толстый румяный бортик, плоская светлая середина с наколами-узором."""
    m = MB()
    segs = (20, 12, 8)[lod]
    R, rim_w, rim_h, mid_h = 0.13, 0.04, 0.032, 0.012
    # профиль: (радиус, высота, материал верхней грани)
    prof = [(0.0, mid_h), (R - rim_w, mid_h), (R - rim_w * 0.6, rim_h), (R - rim_w * 0.15, rim_h * 0.92), (R, rim_h * 0.4), (R, 0.0)]
    if lod == 2:
        prof = [(0.0, mid_h), (R - rim_w, mid_h), (R - rim_w * 0.4, rim_h), (R, 0.0)]
    for k in range(len(prof) - 1):
        (r0, y0), (r1, y1) = prof[k], prof[k + 1]
        mi = 1 if k == 0 else 0
        for i in range(segs):
            a0, a1 = 2 * math.pi * i / segs, 2 * math.pi * (i + 1) / segs
            d0, d1 = Vector((math.cos(a0), 0, math.sin(a0))), Vector((math.cos(a1), 0, math.sin(a1)))
            q = [d0 * r0 + UP * y0, d1 * r0 + UP * y0, d1 * r1 + UP * y1, d0 * r1 + UP * y1]
            if r0 == 0:
                q = [UP * y0, d1 * r1 + UP * y1, d0 * r1 + UP * y1]
            nrm = Vector((0, 1, 0)) if abs(y1 - y0) < 1e-6 else (d0 + d1) / 2 * (y0 - y1) + UP * (r1 - r0)
            m.face(q, mi, out=nrm)
    bottom = [Vector((R * math.cos(2 * math.pi * i / segs), 0, R * math.sin(2 * math.pi * i / segs))) for i in range(segs)]
    m.face(bottom, 0, out=(0, -1, 0))
    if lod == 0:  # узор: штамп-наколы кольцами + центр
        rings = [(0.0, 1), (0.03, 6), (0.058, 10)] if variant == 0 else [(0.0, 1), (0.04, 8), (0.07, 12)]
        for rr, n in rings:
            for k in range(n):
                a = 2 * math.pi * k / n
                c = Vector((rr * math.cos(a), mid_h + 0.0015, rr * math.sin(a)))
                dot = [c + Vector((0.004 * math.cos(t), 0, 0.004 * math.sin(t))) for t in (0, 2.09, 4.19)]
                m.face(dot, 0, out=(0, 1, 0))
    ob = _done(m, f"SM_Non_V{variant}_LOD{lod}", col, ["NonCrust", "NonCenter"], smooth=None)
    ob.data.transform(__import__("mathutils").Matrix.Translation(L.U(0, -rim_h / 2, 0)))  # pivot в центре объёма
    return ob


def build_kurt(col, variant=0, lod=0):
    """Курт: шарик 3.5 см, чуть неровный; V1 — приплюснутый «таблеткой»."""
    m = MB()
    sc = (1, 1, 1) if variant == 0 else (1.15, 0.7, 1.15)
    sphere(m, (0, 0, 0), 0.0175, _lod(8, lod), _lod(6, lod, 3), 0, scale=sc, jitter=0.08, rnd=random.Random(700 + variant))
    return _done(m, f"SM_Kurt_V{variant}_LOD{lod}", col, ["Kurt"], smooth=50)


def _sack(m, lod, fill_mi, rnd, h=0.42, r=0.19):
    """Открытый мешок с подвёрнутым краем и горкой содержимого. Pivot — центр объёма."""
    segs = (12, 8, 6)[lod]
    y0 = -h / 2
    rings = [(0.0, r * 0.85), (0.08, r), (h * 0.7, r * 1.02), (h - 0.03, r * 0.96)]
    pts = []
    for y, rr in rings:
        pts.append([Vector((rr * (1 + rnd.uniform(-0.04, 0.04)) * math.cos(2 * math.pi * i / segs), y0 + y,
                            rr * (1 + rnd.uniform(-0.04, 0.04)) * math.sin(2 * math.pi * i / segs))) for i in range(segs)])
    for k in range(len(pts) - 1):
        for i in range(segs):
            j = (i + 1) % segs
            q = [pts[k][i], pts[k][j], pts[k + 1][j], pts[k + 1][i]]
            mid = sum(q, Vector()) / 4
            m.face(q, 0, out=Vector((mid.x, 0, mid.z)))
    m.face(pts[0], 0, out=(0, -1, 0))
    # подвёрнутый край
    top = pts[-1]
    roll = [Vector((p.x * 1.08, p.y + 0.035, p.z * 1.08)) for p in top]
    for i in range(segs):
        j = (i + 1) % segs
        mid = (top[i] + top[j]) / 2
        m.face([top[i], top[j], roll[j], roll[i]], 0, out=Vector((mid.x, 0.3, mid.z)))
    # горка содержимого
    apex = Vector((0, y0 + h + 0.06, 0))
    inner = [Vector((p.x * 0.98, p.y + 0.02, p.z * 0.98)) for p in top]
    for i in range(segs):
        j = (i + 1) % segs
        m.face([inner[i], inner[j], apex], fill_mi, out=(0, 1, 0))
    for i in range(segs):  # чтобы не было щели между краем мешка и горкой
        j = (i + 1) % segs
        m.face([roll[i], roll[j], inner[j], inner[i]], 0, out=(0, 1, 0))


def build_spice_sack(col, variant=0, lod=0):
    """Мешок специй: V0 — красный перец, V1 — куркума."""
    m = MB()
    _sack(m, lod, 1, random.Random(800 + variant))
    return _done(m, f"SM_SpiceSack_V{variant}_LOD{lod}", col, ["Burlap", ["SpiceRed", "SpiceYellow"][variant % 2]], smooth=None)


def build_zira(col, variant=0, lod=0):
    """Зира: V0 — мешок поменьше, V1 — горка-конус на медном блюде (для стола)."""
    m = MB()
    if variant == 0:
        _sack(m, lod, 1, random.Random(850), h=0.32, r=0.15)
        keys = ["Burlap", "Zira"]
    else:
        segs = (14, 10, 6)[lod]
        m.cyl((0, -0.06, 0), 0.17, 0.02, segs, 2, top_radius=0.2)
        ring = [Vector((0.16 * math.cos(2 * math.pi * i / segs), -0.04, 0.16 * math.sin(2 * math.pi * i / segs))) for i in range(segs)]
        apex = Vector((0, 0.09, 0))
        for i in range(segs):
            j = (i + 1) % segs
            mid = (ring[i] + ring[j]) / 2
            m.face([ring[i], ring[j], apex], 1, out=Vector((mid.x, 0.5, mid.z)))
        keys = ["Burlap", "Zira", "Gold"]
    return _done(m, f"SM_Zira_V{variant}_LOD{lod}", col, keys, smooth=None)


def build_atlas(col, variant=0, lod=0):
    """Ткань атлас: сложенный рулон-отрез 50×8×30 см с икат-полосами (зигзаг из цветных лент)."""
    m = MB()
    w, h, d = 0.5, 0.08, 0.3
    m.box((0, 0, 0), (w, h, d), 0)
    palettes = [[1, 2, 3, 4], [2, 4, 1, 3]][variant % 2]
    if lod < 2:
        n = 10 if lod == 0 else 5
        for k in range(n):  # зигзаг-ленты по верху и переднему торцу
            x0 = -w / 2 + w * k / n
            x1 = x0 + w / n
            mi = palettes[k % 4]
            zig = 0.05 if k % 2 == 0 else -0.05
            top = [Vector((x0, h / 2 + 0.002, -d / 2)), Vector((x1, h / 2 + 0.002, -d / 2)),
                   Vector((x1 + zig * 0.3, h / 2 + 0.002, 0)), Vector((x1, h / 2 + 0.002, d / 2)),
                   Vector((x0, h / 2 + 0.002, d / 2)), Vector((x0 + zig * 0.3, h / 2 + 0.002, 0))]
            m.face(top, mi, out=(0, 1, 0))
            m.face([Vector((x0, -h / 2, d / 2 + 0.002)), Vector((x1, -h / 2, d / 2 + 0.002)),
                    Vector((x1, h / 2, d / 2 + 0.002)), Vector((x0, h / 2, d / 2 + 0.002))], mi, out=(0, 0, 1))
    keys = ["Cream", "Turquoise", "ClothRed", "Gold", "ClothBlue"]
    return _done(m, f"SM_Atlas_V{variant}_LOD{lod}", col, keys, smooth=None)


NEW_BUILDERS = {
    "Cucumber": build_cucumber,
    "Grapes": build_grapes,
    "Pepper": build_pepper,
    "Kuraga": build_kuraga,
    "Raisin": build_raisin,
    "Walnut": build_walnut,
    "Almond": build_almond,
    "Date": build_date,
    "Non": build_non,
    "Kurt": build_kurt,
    "SpiceSack": build_spice_sack,
    "Zira": build_zira,
    "Atlas": build_atlas,
}
