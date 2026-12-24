"""Предметы времён года (2026-12-25): осенние горы дынь, арбузов и тыкв, зимние сугробы, снеговик в дўппи, арча с игрушками,
летний квас, мороженое и зонты, весенняя тележка тюльпанов. Расставляет ChorsuSeasonBuilder («[Seasons]/Autumn»…).

Запуск — как у generate_places.py:  Blender -b -P generate_season.py -- stats | export [имена] | render [группы]
Координаты Unity, лицо в +Z, pivot на земле (сосульки — под карнизом, вниз).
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
import posht_foliage as FO  # noqa: E402
import posht_organic as O  # noqa: E402
import posht_text as TX  # noqa: E402

PI2 = 2 * math.pi


def build(col, name, lod):
    d = PL.DT(lod=lod, seed=zlib.crc32(name.encode()))
    ASSETS[name][0](d)
    return d.finish_obj(f"SM_{name}_LOD{lod}", col)


# ===================================================================== плоды
KINDS = {  # слой, радиус, полудлина, показатель полноты, долек, цвет вдали
    "gulyabi": ("MelonGulyabi", 0.125, 0.15, 0.78, 10, "MelonYellow"), "torpedo": ("MelonTorpedo", 0.12, 0.215, 0.72, 10, "MelonNet"),
    "tarvuz": ("Watermelon", 0.165, 0.185, 0.9, 0, "WatermelonDark"),
}


def fruit(d, c, kind, yaw=0.0, k=1.0, roll=0.0, tilt=0.0, fine=1.0):
    """Дыня или арбуз с кожурой из набора Goods: c — центр, ось — по yaw, roll — поворот вокруг оси."""
    layer, R, Lz, ex, ribs, far = KINDS[kind]
    R, Lz = R * k, Lz * k
    q, t = math.radians(yaw), math.radians(tilt)
    ax = Vector((math.sin(q) * math.cos(t), math.sin(t), math.cos(q) * math.cos(t)))
    s = ax.cross(Vector((0, 1, 0))).normalized()
    u = s.cross(ax)
    c = Vector(c)
    n, m = ((14, 9), (8, 5), (6, 3))[d.lod]
    n, m = max(5, int(n * fine)), max(3, int(m * fine))

    def pos(a, b):
        sn = math.sin(math.pi * b)
        r = R * max(sn, 0.0) ** ex * (1 + (0.028 * math.cos(ribs * PI2 * a) * min(1.0, sn * 2.5) if ribs and d.lod == 0 else 0))
        w = PI2 * a + roll
        return c + (s * math.cos(w) + u * math.sin(w)) * r - ax * (Lz * math.cos(math.pi * b))
    for i in range(n):
        for j in range(m):
            ab = [(i / n, j / m), ((i + 1) / n, j / m), ((i + 1) / n, (j + 1) / m), (i / n, (j + 1) / m)]
            if j == 0:
                ab = [ab[0], ab[2], ab[3]]
            elif j == m - 1:
                ab = ab[:3]
            pts = [pos(*p) for p in ab]
            mid = sum(pts, Vector()) / len(pts) - c
            out = mid - ax * (mid.dot(ax) * 0.6)
            if d.lod < 2:
                d.poly(pts, ("Goods", layer), ab, out)
            else:
                d.face(pts, d.k(far), out=out)
    if d.lod == 0:
        d.tb(c + ax * (Lz - 0.004), c + ax * (Lz + 0.03 * k) + Vector((0, 0.012, 0)), 0.011 * k, 5, "Stem", r1=0.007 * k)


def pumpkin(d, c, r, key="Orange", yaw=0.0):
    """Тыква: приплюснутая, глубокие дольки, кривой хвостик."""
    n, m = ((30, 9), (18, 6), (9, 4))[d.lod]
    ribs = 10
    c = Vector(c)
    mi = d.k(key)
    seed = d.r.uniform(0, 6)

    def pos(i, j):
        a, b = PI2 * i / n + yaw, math.pi * j / m
        sn = math.sin(b)
        rr = r * (sn ** 0.72 if sn > 0 else 0) * (1 - 0.13 * (0.5 - 0.5 * math.cos(ribs * a)) ** 2 * min(1, sn * 2)) * (1 + 0.03 * math.sin(2 * a + seed))
        y = -math.cos(b) * r * 0.68
        if b > 2.5:
            y -= r * 0.22 * (b - 2.5) / 0.64
        return c + Vector((math.cos(a) * rr, y, math.sin(a) * rr))
    for i in range(n):
        for j in range(m):
            pts = [pos(i, j), pos(i + 1, j), pos(i + 1, j + 1), pos(i, j + 1)]
            pts = [pts[0]] + pts[2:] if j == 0 else pts[:3] if j == m - 1 else pts
            d.face(pts, mi, out=sum(pts, Vector()) / len(pts) - c)
    if d.lod < 2:
        top = c + Vector((0, r * 0.46, 0))
        d.tb(top, top + Vector((r * 0.06, r * 0.2, 0)), r * 0.13, 6, "CrateGreen", r1=r * 0.08)
        d.tb(top + Vector((r * 0.06, r * 0.2, 0)), top + Vector((r * 0.24, r * 0.32, r * 0.05)), r * 0.08, 6, "CrateGreen", r1=r * 0.06)


def pile(d, W, Dz, layers, step, rise, put, c=(0, 0, 0), round_=0.0):
    """Гора: слои плодов, каждый верхний — в ямках нижнего; внутренние не строим (их не видно). put(p, слой, край)."""
    for k in range(layers):
        w, z = W - 2 * k * step * 0.62, Dz - 2 * k * step * 0.62
        if w < step * 0.6 or z < step * 0.4:
            break
        nx, nz = max(1, round(w / step)), max(1, round(z / step))
        for i in range(nx):
            for j in range(nz):
                depth = min(i, j, nx - 1 - i, nz - 1 - j)
                edge = depth == 0
                top = k == layers - 1 or W - 2 * (k + 1) * step * 0.62 < step * 0.6
                if depth > (1, 0, 0)[d.lod] and not top:
                    continue
                x, y = (i + 0.5 - nx / 2) * w / nx, (j + 0.5 - nz / 2) * z / nz
                if round_ and (abs(x) / (w / 2)) ** 2.4 + (abs(y) / (z / 2)) ** 2.4 > 1.0 + round_:
                    continue
                if d.lod == 2 and (i + j) % 2 and not top:
                    continue
                put(Vector((c[0] + x + d.r.uniform(-1, 1) * step * 0.09, c[1] + rise[0] + k * rise[1], c[2] + y + d.r.uniform(-1, 1) * step * 0.09)), k, edge)


def straw(d, W, Dz, n=260, h=0.05, c=(0, 0, 0)):
    """Соломенная подстилка: плоский мат и торчащие стебли по краю."""
    x0, y0, z0 = c
    m = d.seg(18)
    ring = [Vector((x0 + math.cos(PI2 * i / m) * W / 2 * d.r.uniform(0.94, 1.05), y0 + h, z0 + math.sin(PI2 * i / m) * Dz / 2 * d.r.uniform(0.94, 1.05))) for i in range(m)]
    mi = d.k("Rope")
    d.face(ring, mi, out=(0, 1, 0))
    for a, b in zip(ring, ring[1:] + ring[:1]):
        o = (a + b) / 2 - Vector((x0, y0, z0))
        d.face([a, b, Vector((b.x + o.x * 0.05, y0, b.z + o.z * 0.05)), Vector((a.x + o.x * 0.05, y0, a.z + o.z * 0.05))], mi, out=(o.x, 0.4, o.z))
    for i in range((n, n // 4, 0)[d.lod]):
        a, k = d.r.uniform(0, PI2), d.r.uniform(0.86, 1.12)
        p = Vector((x0 + math.cos(a) * W / 2 * k, y0 + d.r.uniform(0.005, h + 0.03), z0 + math.sin(a) * Dz / 2 * k))
        q, ln = d.r.uniform(0, PI2), d.r.uniform(0.1, 0.28)
        d.tb(p, p + Vector((math.cos(q) * ln, d.r.uniform(-0.01, 0.05), math.sin(q) * ln)), 0.004, 3, ("Rope", "MelonNet", "PlovRice")[i % 3], cap=False)


def sign(d, text, c, w=0.9, h=0.34, yaw=0.0, key="BoardDark", ink="ChalkYellow", post=True):
    """Дощечка с надписью на колышке."""
    with d.at(c, yaw):
        if post:
            d.bx((0, h * 0.5 + 0.35, -0.03), (0.05, h + 0.9, 0.04), "WoodMid")
        d.bx((0, 0.98, 0), (w, h, 0.03), key)
        for s in (-1, 1):
            d.bx((0, 0.98 + s * h / 2, 0.004), (w + 0.05, 0.035, 0.045), "WoodLight")
            d.bx((s * w / 2, 0.98, 0.004), (0.035, h, 0.045), "WoodLight")
        if d.lod < 2:
            TX.put(d.face, text, (0, 0.98, 0.018), h * 0.5, w * 0.8, d.k(ink))


def slice_(d, c, r, kind="tarvuz", yaw=0.0, lean=0.0):
    """Ломоть: дуга корки, белая полоса и мякоть с семечками."""
    rind, mid, flesh = ("WatermelonDark", "AppleGreen", "Tomato") if kind == "tarvuz" else ("MelonYellow", "GrapeGreen", "NonCenter")
    n = (12, 7, 4)[d.lod]
    with d.at(c, yaw):
        arc = lambda k, z, dy=0.0: [Vector((math.cos(math.pi * i / n) * r * k, r - math.sin(math.pi * i / n) * r * k + dy, z)) for i in range(n + 1)]
        t = r * 0.16
        for s in (-1, 1):
            for a, b, key in ((1.0, 0.93, rind), (0.93, 0.84, mid)):
                A, B = arc(a, s * t), arc(b, s * t)
                for i in range(n):
                    d.face([A[i], A[i + 1], B[i + 1], B[i]], d.k(key), out=(0, 0, s))
            d.face(arc(0.84, s * t), d.k(flesh), out=(0, 0, s))
            if d.lod == 0 and kind == "tarvuz":
                for i in range(9):
                    a, k = math.pi * (i + 0.7) / 9.6, 0.5 + 0.16 * (i % 2)
                    d.sp((math.cos(a) * r * k, r - math.sin(a) * r * k, s * t), r * 0.035, "Seeds", segs=5, rings=3, sc=(0.7, 1.2, 0.5))
        A, B = arc(1.0, -t), arc(1.0, t)
        for i in range(n):
            d.face([A[i], A[i + 1], B[i + 1], B[i]], d.k(rind), out=(A[i] - Vector((0, r, 0))))
        d.face([Vector((-r, r, -t)), Vector((r, r, -t)), Vector((r, r, t)), Vector((-r, r, t))], d.k(flesh), out=(0, 1, 0))


# ===================================================================== осень
def scale_(d, c, yaw=0.0):
    """Тарелочные весы с гирями."""
    with d.at(c, yaw):
        d.bx((0, 0.05, 0), (0.42, 0.1, 0.26), "TealDeep")
        d.tb((0, 0.1, 0), (0, 0.2, 0), 0.03, d.seg(8), "Gold")
        d.beam((-0.19, 0.2, 0), (0.19, 0.2, 0), 0.03, 0.02, "Gold")
        for s in (-1, 1):
            d.cyl_y((s * 0.18, 0.21, 0), 0.1, 0.02, d.seg(16), "Gold", r1=0.13)
        for i in range(3):
            d.cyl_y((0.13 + i * 0.05, 0.23, 0), 0.022 - i * 0.004, 0.05 - i * 0.01, 8, "CastIron")
        d.sp((-0.18, 0.31, 0), 0.09, "MelonYellow", segs=d.seg(14), rings=8, sc=(1.25, 0.95, 0.95))


def trestle(d, c, w, dp, h=0.72, yaw=0.0, cloth_="~awnRed"):
    with d.at(c, yaw):
        d.bx((0, h - 0.025, 0), (w, 0.05, dp), "~planks")
        for s in (-1, 1):
            for z in (-1, 1):
                d.beam((s * (w / 2 - 0.12), 0, z * dp * 0.44), (s * (w / 2 - 0.18), h - 0.05, z * dp * 0.2), 0.045, 0.045, "WoodMid")
            d.beam((s * (w / 2 - 0.14), 0.25, -dp * 0.36), (s * (w / 2 - 0.14), 0.25, dp * 0.36), 0.03, 0.05, "WoodMid")
        if cloth_:
            d.bx((0, h + 0.004, 0), (w * 0.86, 0.008, dp + 0.02), cloth_)
            d.bx((0, h - 0.12, dp / 2 + 0.012), (w * 0.86, 0.25, 0.008), cloth_)


def b_melon_heap(d):
    """Гора дынь: гуляби и торпеды на соломе, дощатый бортик, столик с нарезкой, весы, дощечка QOVUN."""
    straw(d, 4.6, 3.2, 420)
    order = ("gulyabi", "torpedo", "torpedo", "gulyabi", "torpedo")

    def put(p, k, edge):
        i = d.r.randrange(5)
        fruit(d, p, order[i], 90 * (d.r.random() < 0.3) + d.r.uniform(-28, 28), d.r.uniform(0.9, 1.12), d.r.uniform(0, 6), d.r.uniform(-9, 9), 1.0 if edge else 0.6)
    pile(d, 3.7, 2.3, 7, (0.27, 0.27, 0.34)[d.lod], (0.13, 0.165), put, round_=0.12)
    d.sp((0, 0.0, 0), 1.0, "Zira", segs=d.seg(20), rings=6, sc=(1.4, 0.86, 0.78), floor=0.04)       # середина горы — чтобы не было щелей
    for s in (-1, 1):
        d.bx((s * 2.3, 0.14, -0.1), (0.05, 0.26, 2.4), "~planks")
    d.bx((0, 0.14, -1.55), (4.6, 0.26, 0.05), "~planks")
    trestle(d, (2.95, 0, 0.9), 1.1, 0.66, 0.72, -14)
    with d.at((2.95, 0.735, 0.9), -14):
        for i in range(4):
            slice_(d, (-0.38 + i * 0.13, 0.0, 0.06 + 0.02 * (i % 2)), 0.105, "melon", 74 + i * 5)
        fruit(d, (-0.2, 0.11, -0.2), "torpedo", 80, 0.95)
        scale_(d, (0.28, 0, 0.0), 6)
        d.bx((0.02, 0.012, 0.24), (0.26, 0.004, 0.035), "Silver"); d.bx((0.2, 0.012, 0.24), (0.12, 0.02, 0.03), "WoodDark")
    sign(d, "QOVUN", (-2.75, 0, 1.25), 0.95, 0.36, 12)
    for x, z, y in ((-1.7, 1.75, 40), (0.6, 1.85, 100), (1.5, 1.7, 10), (-0.5, 1.95, 75)):
        fruit(d, (x, 0.12, z), "torpedo" if y > 50 else "gulyabi", y, 1.0, y)


def b_watermelon_heap(d):
    """Гора арбузов: разрезанные пополам сверху, ломти на столике, дощечка TARVUZ."""
    straw(d, 4.0, 3.1, 360)
    pile(d, 3.3, 2.4, 5, 0.315, (0.17, 0.225), lambda p, k, e: fruit(d, p, "tarvuz", d.r.uniform(0, 360), d.r.uniform(0.92, 1.14), d.r.uniform(0, 6), d.r.uniform(-25, 25), 1.0 if e else 0.6), round_=0.12)
    d.sp((0, 0.0, 0), 1.0, "LeafDeep", segs=d.seg(20), rings=6, sc=(1.2, 0.8, 0.78), floor=0.04)
    d.bx((0, 0.14, -1.5), (4.0, 0.26, 0.05), "~planks")
    trestle(d, (-2.75, 0, 0.85), 1.15, 0.7, 0.72, 16, "~awnGreen")
    with d.at((-2.75, 0.735, 0.85), 16):
        for i in range(5):
            slice_(d, (-0.36 + i * 0.16, 0.0, 0.12), 0.15, "tarvuz", 66 + i * 7)
        slice_(d, (0.28, 0.0, -0.16), 0.17, "tarvuz", 10)
        F.plate(d, (-0.3, 0.0, -0.2), 0.14, ("Tomato", "Tomato", "PomegranateDark"))
    sign(d, "TARVUZ", (2.45, 0, 1.2), 0.98, 0.36, -10)
    for x, z in ((-0.9, 1.75), (1.2, 1.7), (0.2, 1.9)):
        fruit(d, (x, 0.165, z), "tarvuz", x * 60, 1.05, z)


def b_pumpkin_heap(d):
    """Тыквы горкой, початки кукурузы, связки лука, дощечка QOVOQ."""
    straw(d, 3.3, 2.4, 300)
    keys = ("Orange", "Carrot", "ClothOrange", "Kuraga", "CucumberLight")

    def put(p, k, edge):
        r = d.r.uniform(0.2, 0.29) * (1 - 0.06 * k)
        pumpkin(d, p + Vector((0, r * 0.68 - 0.17, 0)), r, keys[d.r.randrange(5) if d.r.random() < 0.8 else 0], d.r.uniform(0, 6))
    pile(d, 2.6, 1.7, 4, 0.4, (0.17, 0.24), put, round_=0.3)
    d.sp((0, 0, 0), 1.0, "RustStreak", segs=d.seg(18), rings=5, sc=(0.85, 0.55, 0.48), floor=0.04)
    for i in range((16, 8, 3)[d.lod]):                              # кукуруза
        x, z = 1.55 + d.r.uniform(-0.22, 0.22), 0.4 + d.r.uniform(-0.45, 0.45)
        q, y = d.r.uniform(-0.5, 0.5), 0.07 + 0.075 * (i // 6)
        a, b = Vector((x - 0.13 * math.cos(q), y, z - 0.13 * math.sin(q))), Vector((x + 0.13 * math.cos(q), y + 0.01, z + 0.13 * math.sin(q)))
        d.tb(a, b, 0.032, d.seg(10), "PepperYellow", r1=0.018)
        for s in (-1, 1):
            d.tb(a, a + (a - b) * 0.35 + Vector((0, 0.05 * s + 0.02, 0.05 * s)), 0.03, 5, "Pistachio", r1=0.004)
    sign(d, "QOVOQ", (-1.75, 0, 1.0), 0.86, 0.33, 10)
    pumpkin(d, (0.5, 0.19, 1.35), 0.28, "Orange"); pumpkin(d, (-0.35, 0.13, 1.45), 0.19, "Carrot", 1.0)


def b_hay(d):
    """Тюки соломы со снопом и вилами."""
    bales = ((-0.62, 0.24, 0, 0), (0.62, 0.24, 0.05, 4), (0.05, 0.72, -0.02, -7), (0.2, 0.24, 0.85, 82))
    for x, y, z, yaw in bales:
        with d.at((x, y, z), yaw):
            d.bx((0, 0, 0), (1.16, 0.46, 0.56), "Rope")
            for s in (-0.3, 0.3):
                d.bx((s, 0, 0), (0.025, 0.475, 0.575), "WoodMid")
            for i in range((520, 90, 0)[d.lod]):
                s, f = d.r.choice((-1, 1)), d.r.randrange(3)
                p = Vector((d.r.uniform(-0.57, 0.57), d.r.uniform(-0.22, 0.22), s * 0.28)) if f == 0 else Vector((d.r.uniform(-0.57, 0.57), 0.23, d.r.uniform(-0.27, 0.27))) if f == 1 else Vector((s * 0.58, d.r.uniform(-0.22, 0.22), d.r.uniform(-0.27, 0.27)))
                q = Vector((d.r.uniform(-0.1, 0.1), d.r.uniform(-0.03, 0.05), d.r.uniform(-0.1, 0.1)))
                d.tb(p - q * 0.5, p + q * 0.5 + p.normalized() * d.r.choice((0.004, 0.004, 0.03)), 0.004, 3, ("MelonNet", "PlovRice", "Rope")[i % 3], cap=False)
    d.tb((1.45, 0, 0.35), (1.02, 1.55, -0.1), 0.018, 6, "WoodLight")
    for s in (-1, 0, 1):
        d.tb((1.02 + s * 0.02, 1.55, -0.1), (0.94 + s * 0.09, 1.86, -0.18), 0.008, 5, "CastIron", r1=0.004)


def leaf_(d, c, L_, yaw, key, up=0.0):
    """Опавший лист: ромб с заломом по жилке."""
    q = math.radians(yaw)
    a, s = Vector((math.cos(q), up, math.sin(q))) * L_, Vector((-math.sin(q), 0.25, math.cos(q))) * (L_ * 0.38)
    s2 = Vector((math.sin(q), 0.25, -math.cos(q))) * (L_ * 0.38)
    c = Vector(c)
    d.face([c - a * 0.5, c - a * 0.05 + s, c + a * 0.5], d.k(key), out=(0, 1, 0))
    d.face([c - a * 0.5, c - a * 0.05 + s2, c + a * 0.5], d.k(key), out=(0, 1, 0))


def b_leaf_pile(d):
    """Куча опавших листьев, метла-супурги и тачка дворника."""
    keys = ("Kuraga", "SpiceRed", "MelonYellow", "RustStreak", "Honey", "SpiceYellow", "ClothRed")
    d.sp((0, 0, 0), 1.0, "RustStreak", segs=d.seg(20), rings=7, sc=(0.9, 0.38, 0.72), floor=0.0, jit=0.05)
    for i in range((1500, 420, 80)[d.lod]):
        a, k = i * 2.39996, (math.sqrt(d.r.random()) * 1.22 if i % 5 < 3 else d.r.uniform(0.74, 1.04))
        x, z = math.cos(a) * k, math.sin(a) * k * 0.8
        y = 0.44 * math.sqrt(max(0.0, 1 - (k / 1.0) ** 2)) + 0.012
        leaf_(d, (x, y + d.r.uniform(0, 0.03), z), d.r.uniform(0.09, 0.17) * (1, 1.6, 2.6)[d.lod], d.r.uniform(0, 360), keys[d.r.randrange(7)], d.r.uniform(-0.5, 0.5))
    p0, p1 = Vector((1.15, 0.0, 0.35)), Vector((0.75, 1.35, 0.0))
    ax = (p1 - p0).normalized()
    d.tb(p0 + ax * 0.45, p1, 0.016, 6, "WoodLight")
    for i in range((60, 24, 8)[d.lod]):
        a, k = i * 2.4, math.sqrt((i + 1) / 60) * 0.15
        d.tb(p0 + ax * 0.52 + Vector((math.cos(a), 0, math.sin(a))) * 0.02, p0 + Vector((math.cos(a) * k, 0.02, math.sin(a) * k)), 0.005, 3, "WoodMid" if i % 2 else "MelonNet", cap=False)
    d.tb(p0 + ax * 0.42, p0 + ax * 0.55, 0.036, 8, "ClothRed")


def b_autumn_crates(d):
    """Ящики хурмы, гранатов и винограда ступеньками, дощечка XURMO."""
    rows = ((-0.62, 0, 0, "Kuraga"), (0, 0, 0, "Pomegranate"), (0.62, 0, 0, "GrapeDark"), (-0.62, 0.3, -0.42, "Orange"), (0, 0.3, -0.42, "GrapeGreen"), (0.62, 0.3, -0.42, "Pomegranate"), (-0.3, 0.6, -0.84, "Kuraga"), (0.32, 0.6, -0.84, "AppleRed"))
    d.bx((0, 0.15, -0.63), (1.86, 0.3, 0.82), "WoodMid"); d.bx((0, 0.45, -0.84), (1.3, 0.3, 0.42), "WoodMid")
    for x, y, z, key in rows:
        P._crate(d, (x, y, z), (0.58, 0.24, 0.4), "WoodLight")
        small = "Grape" in key
        r = 0.02 if small else 0.043
        nx, nz = (int(0.52 / (2 * r)), int(0.34 / (2 * r))) if d.lod == 0 else (6, 4) if d.lod == 1 else (0, 0)
        d.bx((x, y + 0.15, z), (0.53, 0.1, 0.35), key)
        for i in range(nx):
            for j in range(nz):
                px, pz = x + (i + 0.5 - nx / 2) * 0.52 / max(1, nx) + d.r.uniform(-1, 1) * r * 0.2, z + (j + 0.5 - nz / 2) * 0.34 / max(1, nz)
                h = 0.05 * (1 - (2 * (i + 0.5) / nx - 1) ** 2) * (1 - (2 * (j + 0.5) / nz - 1) ** 2)
                d.sp((px, y + 0.21 + h + d.r.uniform(-0.005, 0.01), pz), r * (1 if d.lod == 0 else 1.2), key, segs=(6 if small else 12, 6)[d.lod], rings=(4 if small else 7, 4)[d.lod], sc=(1, 0.86, 1) if not small else (1, 1.2, 1))
                if d.lod == 0 and key in ("Kuraga", "Orange"):
                    d.cyl_y((px, y + 0.21 + h + r * 0.76, pz), r * 0.42, 0.006, 6, "Leaf", r1=r * 0.2)
                elif d.lod == 0 and key == "Pomegranate":
                    d.cyl_y((px, y + 0.21 + h + r * 0.74, pz), r * 0.2, r * 0.3, 6, "PomegranateDark", r1=r * 0.34)
    sign(d, "XURMO", (1.25, 0, 0.15), 0.8, 0.3, -12)


# ===================================================================== зима
SNOW, ICE = "PetuniaWhite", "LensClear"


def b_snow_pile(d):
    """Сугроб, сгребённый у дороги: комья, серая кромка, лопата."""
    prims = [("e", (0, 0.0, 0), (1.25, 0.62, 0.78)), ("e", (0.75, 0.0, 0.15), (0.85, 0.42, 0.65)), ("e", (-0.8, 0.0, -0.1), (0.8, 0.48, 0.6)), ("e", (0.15, 0.3, -0.05), (0.62, 0.45, 0.45))]
    for i in range(26):
        a = d.r.uniform(0, PI2)
        prims.append(("e", (math.cos(a) * d.r.uniform(0.8, 1.7), 0.02, math.sin(a) * d.r.uniform(0.5, 1.0)), (d.r.uniform(0.09, 0.2),) * 3))
    for i in range(14):
        a = d.r.uniform(0, PI2)
        prims.append(("e", (math.cos(a) * 0.6, d.r.uniform(0.3, 0.55), math.sin(a) * 0.4), (d.r.uniform(0.12, 0.2),) * 3))
    O.skin(d, prims, lambda p, n: SNOW if p.y > 0.09 + 0.05 * math.sin(p.x * 5) else "SaltPale", voxel=(0.045, 0.07, 0.12)[d.lod], smooth=(4, 4, 2)[d.lod], ratio=(0.5, 0.3, 0.2)[d.lod])
    d.tb((1.2, 0.35, 0.1), (1.55, 1.45, -0.12), 0.017, 7, "WoodLight")
    d.obox((1.1, 0.16, 0.16), ((0.17, 0, 0), (0.07, 0.24, -0.05), (0, 0.004, 0.012)), "WoodMid")


def b_snowman(d):
    """Снеговик в дўппи: шарф из адраса, морковь, пуговицы-орехи, руки-ветки."""
    prims = [("e", (0, 0.42, 0), (0.52, 0.47, 0.52)), ("e", (0, 1.03, 0.0), (0.37, 0.34, 0.36)), ("e", (0, 1.52, 0.02), (0.26, 0.25, 0.255)), ("e", (0, 0.0, 0), (0.75, 0.12, 0.72))]
    O.skin(d, prims, lambda p, n: SNOW, voxel=(0.028, 0.045, 0.08)[d.lod], smooth=3, ratio=(0.5, 0.35, 0.3)[d.lod])
    n = d.seg(20)
    d.tb((0, 1.68, 0.01), (0, 1.8, 0.0), 0.205, n, "DoppiBlack", r1=0.16)                      # дўппи
    d.sp((0, 1.8, 0), 0.158, "DoppiBlack", segs=n, rings=6, sc=(1, 0.28, 1))
    if d.lod < 2:
        for i in range(4):
            q = i * math.pi / 2 + math.pi / 4
            c = Vector((math.cos(q) * 0.19, 1.735, math.sin(q) * 0.19))
            for k in range(3):
                d.sp(c + Vector((-math.sin(q), 0, math.cos(q))) * (0.035 * (k - 1)) + Vector((0, 0.012 * (k == 1), 0)), 0.018, "Porcelain", segs=6, rings=4)
        d.ring((0, 1.69, 0.01), 0.206, 0.012, n, "Porcelain", axis="y")
    d.tb((0, 1.5, 0.24), (0.01, 1.47, 0.52), 0.036, d.seg(10), "Carrot", r1=0.006)
    for s in (-1, 1):
        d.sp((s * 0.095, 1.585, 0.235), 0.027, "EyeDark", segs=9, rings=6)
        d.tb((s * 0.33, 1.12, 0.02), (s * 0.78, 1.42 + 0.06 * s, 0.1), 0.017, 6, "WoodDark", r1=0.009)
        for k in (0.25, 0.0, -0.22):
            d.tb((s * 0.7, 1.37 + 0.055 * s, 0.09), (s * 0.86, 1.45 + k * 0.55, 0.12 + k * 0.3), 0.009, 5, "WoodDark", r1=0.004)
    for i in range(5):
        a = -0.62 + i * 0.31
        d.sp((math.sin(a) * 0.12, 1.41 + 0.035 * abs(i - 2) * 0.8, 0.255 - abs(i - 2) * 0.012), 0.014, "EyeDark", segs=6, rings=4)
    for y, z in ((1.2, 0.335), (1.05, 0.365), (0.9, 0.36)):
        d.sp((0, y, z), 0.027, "Walnut", segs=9, rings=6)
    m = (28, 14, 8)[d.lod]
    ring = [Vector((math.cos(PI2 * i / m) * 0.245, 1.3 + 0.015 * math.sin(i * 1.7), math.sin(PI2 * i / m) * 0.235)) for i in range(m + 1)]
    for i in range(m):                                                                        # шарф
        d.tb(ring[i], ring[i + 1], 0.058, 8, ("AdrasPink", "Turquoise", "FlowerYellow", "AdrasPurple")[(i // 2) % 4], cap=False)
    for k, (x, l) in enumerate(((0.12, 0.42), (0.2, 0.34))):
        for j in range(5):
            y = 1.27 - j * l / 5
            d.obox((x + 0.012 * j, y - l / 10, 0.27 + 0.03 * j * (0.5 if j < 3 else 0.2)), ((0.05, 0, 0), (0.006, l / 10, -0.008), (0, 0, 0.012)), ("AdrasPink", "Turquoise", "FlowerYellow", "AdrasPurple", "AdrasPink")[(j + k) % 5])


def b_archa(d):
    """Новогодняя арча 5.5 м (в сцене ×1.5): шары, бусы, гирлянда огней, восьмиконечная звезда, снег на лапах, подарки."""
    lod = d.lod
    d.tb((0, 0, 0), (0, 1.2, 0), 0.16, d.seg(9), "WoodMid", r1=0.12)
    if lod < 2:
        d.tb((0, 1.2, 0), (0, 5.0, 0), 0.12, 6, "WoodDark", r1=0.02, cap=False)
    FO.spruce(d)
    R = lambda y: max(0.08, 1.62 - 0.318 * y)                       # огибающая кроны
    balls = ("Bordo", "Gold", "Cobalt", "Silver", "RoseRed", "RishtanTurq")
    n = (110, 60, 26)[lod]
    for i in range(n):
        y = 0.75 + 4.25 * (i + 0.5) / n
        a = i * 2.39996
        r = R(y) * d.r.uniform(0.9, 1.02)
        s = 0.075 * d.r.uniform(0.8, 1.25)
        d.sp((math.cos(a) * r, y - s, math.sin(a) * r), s, balls[i % 6], segs=(12, 8, 6)[lod], rings=(8, 5, 4)[lod])
        if lod == 0:
            d.cyl_y((math.cos(a) * r, y - 0.012, math.sin(a) * r), 0.016, 0.022, 6, "Gold")
    m = (300, 150, 60)[lod]                                          # огни по спирали
    glow = ("BulbAmber", "LedRose", "BulbGlow", "LedBlue")
    prev = None
    for i in range(m):
        t = (i + 0.5) / m
        y = 0.6 + 4.5 * t
        a = t * PI2 * 9
        r = R(y) * 1.03 + 0.02
        p = Vector((math.cos(a) * r, y + 0.05 * math.sin(a * 5), math.sin(a) * r))
        d.sp(p, (0.026, 0.034, 0.05)[lod], glow[i % 4], segs=6, rings=4, sc=(1, 1.35, 1))
        if prev is not None and lod == 0:
            d.tb(prev, p, 0.005, 3, "CrateGreen", cap=False)
        prev = p
    for k, (y0, turns) in enumerate(((1.0, 1), (1.9, 1), (2.8, 1), (3.7, 1))):   # бусы фестонами
        mm = (70, 36, 0)[lod]
        for i in range(mm):
            a = PI2 * i / mm
            y = y0 - 0.12 * abs(math.sin(a * 4))
            d.sp((math.cos(a) * (R(y) + 0.03), y, math.sin(a) * (R(y) + 0.03)), 0.024, "Gold" if k % 2 else "Silver", segs=6, rings=4)
    c = Vector((0, 5.52, 0))                                          # звезда-гирих
    for q in (0, 1):
        for s in (-1, 1):
            pts = []
            for i in range(8):
                a = PI2 * i / 8 + math.pi / 8 * 0
                rr = 0.27 if i % 2 == 0 else 0.15
                pts.append(c + Vector((math.cos(a + q * math.pi / 4) * rr, math.sin(a + q * math.pi / 4) * rr, 0)))
            for i in range(8):
                d.face([c + Vector((0, 0, s * 0.06)), pts[i], pts[(i + 1) % 8]], d.k("BulbGlow" if q else "Gold"), out=(0, 0, s))
    d.tb((0, 5.05, 0), (0, 5.35, 0), 0.02, 6, "Gold")
    d.sp((0, 0, 0), 1.0, SNOW, segs=d.seg(26), rings=6, sc=(1.75, 0.2, 1.75), floor=0.0, jit=0.03)
    gifts = (("RoseRed", "Gold"), ("Cobalt", "Silver"), ("TileGreen", "Gold"), ("AdrasPink", "Porcelain"), ("Turquoise", "Gold"), ("Bordo", "Cream"))
    for i, (key, rib) in enumerate(gifts):
        a = i * 60 + 12
        w, h = 0.26 + 0.07 * (i % 3), 0.2 + 0.08 * ((i + 1) % 3)
        with d.at((math.cos(math.radians(a)) * 1.3, 0.1, math.sin(math.radians(a)) * 1.3), a * 1.7):
            d.bx((0, h / 2, 0), (w, h, w * 0.85), key)
            d.bx((0, h / 2, 0), (w * 0.16, h + 0.008, w * 0.85 + 0.008), rib); d.bx((0, h / 2, 0), (w + 0.008, h + 0.008, w * 0.14), rib)
            if lod < 2:
                for s in (-1, 1):
                    d.ring((s * 0.05, h + 0.035, 0), 0.042, 0.011, 9, rib, sides=4, axis="z")


def b_icicles(d):
    """Сосульки под карнизом: 2 м по X, pivot — верх. Разной длины, гранёный лёд."""
    d.bx((0, 0.015, 0), (2.0, 0.05, 0.09), SNOW)
    x = -0.98
    while x < 0.98:
        ln = 0.05 + 0.34 * d.r.random() ** 2.2
        r = 0.012 + 0.03 * ln
        sg = (6, 4, 3)[d.lod]
        z = d.r.uniform(-0.02, 0.02)
        d.tb((x, 0, z), (x, -ln * 0.45, z), r, sg, ICE, r1=r * 0.62, cap=False)
        d.tb((x, -ln * 0.45, z), (x + d.r.uniform(-0.006, 0.006), -ln, z), r * 0.62, sg, ICE, r1=0.002, cap=False)
        x += (0.028, 0.06, 0.14)[d.lod] + d.r.random() * (0.05, 0.05, 0.08)[d.lod]


def b_winter_plov(d):
    """Большой казан плова на морозе: очаг, огонь, дрова под снегом, ляганы, стопка лепёшек, дощечка OSH."""
    P._hearth(d, 1.02, 0.62)
    with d.at((0, 0, 0)):
        P._kazan(d, 0.44, 1.05, "PlovRice", ("PlovRice", "Carrot", "PlovRice", "Kazy", "PlovRice", "Kuraga", "RaisinGold"))
    if d.lod == 0:
        for i in range(150):
            a, q = d.r.uniform(0, PI2), math.sqrt(d.r.random()) * 0.88
            d.bl((q * math.cos(a), 0.44 + 0.47 * 1.05 + 0.1 * (1 - q), q * math.sin(a)), d.r.uniform(0.018, 0.034), ("PlovRice", "Carrot", "PlovRice", "Kuraga")[i % 4], sub=0, sc=(1.4, 0.6, 1.0), jit=0.2)
        d.sp((0, 1.03, 0), 0.085, "Kurt", segs=12, rings=7, sc=(1, 0.8, 1))                    # головка чеснока
    d.beam((0.5, 1.0, 0.1), (1.45, 1.75, -0.35), 0.035, 0.025, "WoodLight")
    d.obox((0.42, 0.95, 0.13), ((0.12, 0.09, -0.05), (0, 0.006, 0), (0.03, 0, 0.09)), "Silver")
    for i in range((22, 12, 5)[d.lod]):                                                        # поленница
        r, c = i // 6, i % 6
        d.tb((-2.35 + c * 0.17 + 0.08 * (r % 2), 0.08 + r * 0.15, -0.5), (-2.35 + c * 0.17 + 0.08 * (r % 2), 0.08 + r * 0.15, 0.25), 0.078, d.seg(9), "BarkGrey" if (i * 7) % 3 else "WoodMid")
    d.sp((-1.92, 0.62, -0.12), 0.5, SNOW, segs=d.seg(14), rings=5, sc=(1.02, 0.22, 0.86))
    trestle(d, (2.2, 0, 0.55), 1.6, 0.75, 0.76, -10, "~awnBlue")
    with d.at((2.2, 0.775, 0.55), -10):
        for i in range(3):
            F.plate(d, (-0.52 + i * 0.52, 0, 0.12), 0.2, ("PlovRice", "Carrot", "PlovRice", "Kazy"))
        F.stack(d, (0.6, 0, -0.2), 5, 0.14); F.stack(d, (0.28, 0, -0.22), 3, 0.14)
        PL.teapot(d, (-0.45, 0, -0.2), 0.09, "Cobalt")
        for i in range(3):
            PL.bowl(d, (-0.2 + i * 0.13, 0, -0.24), 0.05, "Cobalt")
    sign(d, "OSH", (-1.15, 0, 1.35), 0.7, 0.34, 14)


# ===================================================================== лето
def parasol(d, c, R, h, cols, tilt=0.0):
    """Базарный зонт: полотно клиньями с воланом, спицы, шест."""
    n = 12 if d.lod < 2 else 8
    c = Vector(c)
    d.tb(c, c + Vector((0, h + 0.1, 0)), 0.022, 8, "Porcelain")
    top = c + Vector((0, h, 0))
    rows = ((0.03, 0.0), (0.38, -0.07), (0.72, -0.2), (1.0, -0.4))
    pt = lambda i, k, dy, sag=0.0: top + Vector((math.cos(PI2 * i / n) * R * k, dy * R + sag, math.sin(PI2 * i / n) * R * k))
    for i in range(n):
        key = d.k(cols[i % len(cols)])
        for (k0, y0), (k1, y1) in zip(rows, rows[1:]):
            q = [pt(i, k0, y0), pt(i + 1, k0, y0), pt(i + 1, k1, y1), pt(i, k1, y1)]
            d.face(q, key, out=(0, 1, 0)); d.face([p - Vector((0, 0.006, 0)) for p in q], key, out=(0, -1, 0))
        a, b = pt(i, 1.0, -0.4), pt(i + 1, 1.0, -0.4)
        m = (a + b) / 2
        o = m - top
        q = [a, b, b + Vector((0, -0.09, 0)), m + Vector((0, -0.17, 0)), a + Vector((0, -0.09, 0))]
        d.face(q, key, out=(o.x, 0, o.z)); d.face([p - Vector((o.x, 0, o.z)) * 0.004 for p in q], key, out=(-o.x, 0, -o.z))
        if d.lod == 0:
            d.tb(top - Vector((0, 0.02, 0)), pt(i, 0.98, -0.4) - Vector((0, 0.02, 0)), 0.006, 4, "Silver", cap=False)
    d.sp(top + Vector((0, 0.1, 0)), 0.045, "Gold", segs=10, rings=6)


def b_kvass(d):
    """Жёлтая бочка кваса на колёсах: KVAS, кран, кружки, зонтик."""
    n = d.seg(28)
    y, z0, z1, R = 1.15, -1.25, 0.95, 0.55
    prof = [(z0 - 0.12, 0.22), (z0 - 0.06, 0.42), (z0, R), (z1, R), (z1 + 0.06, 0.42), (z1 + 0.12, 0.22)]
    for (a, r0), (b, r1) in zip(prof, prof[1:]):
        d.tb((0, y, a), (0, y, b), r0, n, "FlowerYellow", r1=r1, cap=a == prof[0][0] or b == prof[-1][0])
    for zz in (-0.95, -0.15, 0.65):
        d.tb((0, y, zz - 0.02), (0, y, zz + 0.02), R + 0.012, n, "Silver")
    for s in (-1, 1):
        d.wheel((s * 0.52, 0.33, -0.2), 0.33, 0.16, d.seg(20), "Rubber", "Porcelain", 0.17)
        d.bx((s * 0.3, 0.55, -0.15), (0.07, 0.1, 2.3), "CastIron")
        d.beam((s * 0.3, 0.55, 1.0), (0.0, 0.42, 1.95), 0.05, 0.06, "CastIron")
        if d.lod < 2:
            with d.at((0, 0, 0), 90 * s):
                TX.put(d.face, "KVAS", (0.16 * s, y, R + 0.014), 0.36, 1.5, d.k("Bordo"))
    d.bx((0, 0.45, -0.2), (1.0, 0.08, 0.08), "CastIron")
    d.tb((0, 0.0, 1.85), (0, 0.42, 1.85), 0.03, 8, "CastIron")
    d.cyl_y((0, y + R, -0.2), 0.16, 0.09, d.seg(16), "Silver")
    d.tb((0, 0.85, z0 - 0.1), (0, 0.85, z0 - 0.3), 0.025, 8, "Gold"); d.tb((0, 0.85, z0 - 0.28), (0, 0.76, z0 - 0.28), 0.018, 7, "Gold")
    d.bx((0, 0.62, z0 - 0.32), (0.8, 0.04, 0.4), "Silver")
    for i in range(5):
        x, zc = -0.3 + i * 0.15, z0 - 0.36 + 0.06 * (i % 2)
        d.cyl_y((x, 0.64, zc), 0.04, 0.12, d.seg(12), "GlassClear"); d.cyl_y((x, 0.645, zc), 0.035, 0.085, d.seg(10), "Raisin"); d.cyl_y((x, 0.73, zc), 0.036, 0.025, d.seg(10), "Cream")
        if d.lod == 0:
            d.ring((x + 0.055, 0.7, zc), 0.03, 0.007, 8, "GlassClear", sides=4, axis="z")
    parasol(d, (0.55, 0, z0 - 0.75), 1.25, 2.25, ("FlowerYellow", "Porcelain"))


def b_icecream(d):
    """Тележка мороженого: MUZQAYMOQ, стеклянная витрина с лотками, рожки, полосатый зонт."""
    lod = d.lod
    for s in (-1, 1):
        d.ring((s * 0.62, 0.36, 0.0), 0.34, 0.025, d.seg(24), "Rubber", sides=6, axis="x")
        d.ring((s * 0.62, 0.36, 0.0), 0.305, 0.012, d.seg(24), "Silver", sides=5, axis="x")
        for i in range((12, 6, 4)[lod]):
            a = PI2 * i / (12, 6, 4)[lod]
            d.tb((s * 0.62, 0.36, 0), (s * 0.62, 0.36 + 0.3 * math.sin(a), 0.3 * math.cos(a)), 0.005, 3, "Silver", cap=False)
        d.tb((s * 0.55, 0.36, 0), (s * 0.67, 0.36, 0), 0.04, 8, "Gold")
    d.bx((0, 0.66, 0), (1.12, 0.6, 0.7), "Porcelain")
    d.bx((0, 0.4, 0), (1.14, 0.07, 0.72), "RishtanTurq"); d.bx((0, 0.94, 0), (1.18, 0.05, 0.76), "RishtanTurq")
    if lod < 2:
        TX.put(d.face, "MUZQAYMOQ", (0, 0.7, 0.353), 0.17, 0.95, d.k("AdrasPink"))
        for i in range(9):
            d.sp((-0.48 + i * 0.12, 0.52, 0.352), 0.022, ("AdrasPink", "FlowerYellow", "RishtanTurq")[i % 3], segs=8, rings=4, sc=(1, 1, 0.3))
    scoops = ("Porcelain", "RosePink", "Pistachio", "Raisin", "FlowerYellow", "Lilac")
    for i, key in enumerate(scoops):
        x, z = -0.36 + (i % 3) * 0.36, -0.15 + (i // 3) * 0.3
        d.bx((x, 0.99, z), (0.32, 0.06, 0.26), "Silver")
        for k in range((7, 4, 1)[lod]):
            a = k * 2.4
            rr = 0.0 if k == 0 else 0.075
            d.sp((x + math.cos(a) * rr * 1.2, 1.035 + 0.02 * (k == 0), z + math.sin(a) * rr), 0.058, key, segs=9, rings=6, jit=0.05)
    for s in (-1, 1):
        d.bx((s * 0.57, 1.13, 0), (0.012, 0.32, 0.7), "GlassClear")
    d.bx((0, 1.13, 0.35), (1.14, 0.32, 0.012), "GlassClear"); d.bx((0, 1.3, 0.1), (1.16, 0.02, 0.52), "GlassClear")
    for i in range((9, 6, 3)[lod]):                                   # рожки в стойке
        x = -0.4 + i * 0.1
        d.tb((x, 1.3, -0.27), (x, 1.47, -0.27), 0.006, d.seg(10), "NonCrust", r1=0.036)
        d.sp((x, 1.5, -0.27), 0.043, scoops[i % 6], segs=10, rings=7, sc=(1, 1.1, 1))
    d.bx((0, 1.36, -0.27), (1.0, 0.02, 0.1), "WoodLight")
    d.tb((-0.5, 0.92, -0.38), (-0.5, 1.0, -0.72), 0.02, 7, "Silver"); d.tb((0.5, 0.92, -0.38), (0.5, 1.0, -0.72), 0.02, 7, "Silver"); d.tb((-0.52, 1.0, -0.72), (0.52, 1.0, -0.72), 0.022, 8, "WoodMid")
    parasol(d, (0.0, 0.92, -0.22), 1.3, 1.42, ("AdrasPink", "Porcelain", "RishtanTurq", "Porcelain"))


def b_summer_table(d):
    """Летний зонт со столиком: ломти арбуза, чайник, табуреты."""
    parasol(d, (0, 0, 0), 1.7, 2.35, ("ClothRed", "Cream", "Turquoise", "Cream"))
    d.cyl_y((0, 0, 0), 0.26, 0.1, d.seg(16), "Concrete")
    d.cyl_y((0, 0.7, 0), 0.58, 0.04, d.seg(28), "WoodLight"); d.cyl_y((0, 0.66, 0), 0.52, 0.05, d.seg(20), "WoodMid")
    for i in range(5):
        slice_(d, (-0.28 + i * 0.12, 0.745, 0.26 - 0.02 * i), 0.13, "tarvuz", 60 + i * 9)
    PL.teapot(d, (0.3, 0.74, -0.2), 0.085, "Cobalt")
    for i in range(3):
        PL.bowl(d, (-0.05 + i * 0.12, 0.74, -0.34), 0.05, "Cobalt")
    F.plate(d, (-0.32, 0.74, -0.18), 0.13, ("GrapeGreen", "Kuraga", "RosePink"))
    for i in range(4):
        a = math.pi / 4 + i * math.pi / 2
        PL.stool(d, (math.cos(a) * 1.0, 0, math.sin(a) * 1.0), "WoodMid", 0.42)


# ===================================================================== весна
def b_tulip_cart(d):
    """Тележка цветочницы: вёдра тюльпанов, нарциссов и сирени, дощечка LOLA, лента."""
    lod = d.lod
    d.bx((0, 0.62, 0), (1.9, 0.06, 0.95), "~planks")
    for z in (-0.47, 0.47):
        d.bx((0, 0.7, z), (1.94, 0.13, 0.035), "Turquoise")
    for s in (-1, 1):
        d.bx((s * 0.96, 0.7, 0), (0.035, 0.13, 0.95), "Turquoise")
        d.wheel((s * 0.55, 0.36, 0.0), 0.36, 0.07, d.seg(20), "WoodMid", "Gold", 0.09) if lod == 2 else None
    if lod < 2:
        for s in (-1, 1):
            z = s * 0.54
            d.ring((0.35, 0.38, z), 0.36, 0.03, d.seg(24), "WoodMid", sides=5, axis="z")
            for i in range(10):
                a = PI2 * i / 10
                d.tb((0.35, 0.38, z), (0.35 + 0.35 * math.cos(a), 0.38 + 0.35 * math.sin(a), z), 0.012, 4, "WoodLight", cap=False)
            d.tb((0.35, 0.38, z - 0.05), (0.35, 0.38, z + 0.05), 0.05, 10, "Gold")
        d.tb((0.35, 0.38, -0.52), (0.35, 0.38, 0.52), 0.025, 7, "CastIron")
    for z in (-0.36, 0.36):
        d.bx((-0.72, 0.3, z), (0.05, 0.6, 0.05), "WoodMid"); d.beam((-0.95, 0.62, z), (-1.75, 0.82, z), 0.045, 0.045, "WoodMid")
    kinds = (("RoseRed", "tulip"), ("FlowerYellow", "tulip"), ("RosePink", "tulip"), ("PetuniaWhite", "tulip"), ("FlowerPurple", "tulip"), ("PoppyRed", "tulip"), ("Orange", "tulip"), ("RosePink", "ball"))
    for i, (key, kind) in enumerate(kinds):
        x, z = -0.7 + (i % 4) * 0.46, -0.22 + (i // 4) * 0.45
        d.cyl_y((x, 0.65, z), 0.12, 0.26, d.seg(16), "Silver", r1=0.165)
        d.ring((x, 0.905, z), 0.165, 0.01, d.seg(16), "Silver", axis="y")
        n = (26, 12, 5)[lod]
        for k in range(n):
            a, q = k * 2.4, math.sqrt((k + 0.5) / n)
            p0 = Vector((x + math.cos(a) * q * 0.09, 0.85, z + math.sin(a) * q * 0.09))
            p1 = Vector((x + math.cos(a) * q * 0.21, 1.2 + 0.1 * (1 - q) + d.r.uniform(-0.03, 0.04), z + math.sin(a) * q * 0.21))
            d.tb(p0, p1, 0.006, 4, "ClothGreen", cap=False)
            d.bloom(p1, 0.034 * (1, 1.4, 2.2)[lod], key, kind)
            if lod == 0 and k % 2:
                o = Vector((math.cos(a + 1), 0, math.sin(a + 1)))
                m = (p0 + p1) / 2
                s = Vector((-o.z, 0, o.x)) * 0.017
                for f in (1, -1):
                    d.face([p0 - s, p0 + s, m + o * 0.05 + Vector((0, 0.06, 0)) + s, p1 + o * 0.06 - Vector((0, 0.06, 0)), m + o * 0.05 + Vector((0, 0.06, 0)) - s], d.k("Leaf"), out=o * f)
    sign(d, "LOLA", (1.35, 0, 0.55), 0.68, 0.3, -14, "Turquoise", "Porcelain")


ASSETS = {
    "Season_MelonHeap": (b_melon_heap, 3, "autumn"), "Season_WatermelonHeap": (b_watermelon_heap, 3, "autumn"), "Season_PumpkinHeap": (b_pumpkin_heap, 3, "autumn"),
    "Season_Hay": (b_hay, 3, "autumn"), "Season_LeafPile": (b_leaf_pile, 3, "autumn"), "Season_AutumnCrates": (b_autumn_crates, 3, "autumn"),
    "Season_SnowPile": (b_snow_pile, 3, "winter"), "Season_Snowman": (b_snowman, 3, "winter"), "Season_Archa": (b_archa, 3, "winter"),
    "Season_Icicles": (b_icicles, 3, "winter"), "Season_WinterPlov": (b_winter_plov, 3, "winter"),
    "Season_Kvass": (b_kvass, 3, "summer"), "Season_IceCream": (b_icecream, 3, "summer"), "Season_SummerTable": (b_summer_table, 3, "summer"),
    "Season_TulipCart": (b_tulip_cart, 3, "spring"),
}
LAYOUTS = {
    "autumn1": ([("Season_MelonHeap", -2.6, 0, 8), ("Season_WatermelonHeap", 3.4, 0, -8)], ((0.4, 2.5, 9.0), (0.3, 0.5, 0.0)), 32, 16.0),
    "autumn2": ([("Season_PumpkinHeap", -2.6, 0, 8), ("Season_Hay", 0.6, -0.4, 0), ("Season_AutumnCrates", 3.3, 0.2, -8), ("Season_LeafPile", 0.7, 2.0, 0)], ((0.4, 2.2, 7.6), (0.4, 0.45, 0.2)), 34, 14.0),
    "winter": ([("Season_Archa", 0.6, -1.4, 0), ("Season_Snowman", -1.9, 0.8, 12), ("Season_WinterPlov", 4.2, 0.4, -10), ("Season_SnowPile", -4.4, -0.2, 20), ("Season_Icicles", -4.0, 1.0, 0, 2.6)], ((0.4, 2.4, 11.0), (0.3, 1.7, 0.0)), 28, 24.0),
    "summer": ([("Season_Kvass", -3.0, 0, 62), ("Season_IceCream", 0.3, 0.8, 0), ("Season_SummerTable", 3.4, 0, 0)], ((0.3, 2.2, 8.6), (0.2, 1.1, 0.0)), 32, 16.0),
    "spring": ([("Season_TulipCart", 0, 0, 0)], ((0.9, 1.9, 4.0), (0.1, 0.8, 0.0)), 36, 8.0),
}


def _hook():
    P.ASSETS, P.LAYOUTS, P.RENDER_SUB, P.build = ASSETS, LAYOUTS, "season", build
    P.HANGING = {"Season_Icicles"}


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
