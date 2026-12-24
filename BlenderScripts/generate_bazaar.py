"""Оптовый рынок и кафешки: навесы с товаром, горы дынь/арбузов/моркови/капусты, мешки, тележки, зонты,
столики; чайхана с топчанами, шашлычная с мангалом, бочка кваса, тандыр с самсой, сок-киоск.

Ставятся ChorsuBazaarDresser (оптовка, пустыри между домами) — модели в Environment/Props, коллайдер по габаритам
добавляет дресер. Вывески без надписей и логотипов: только пиктограммы (чайник, шампур, стакан).

Запуск (headless):
  Blender -b -P generate_bazaar.py                -- stats
  Blender -b -P generate_bazaar.py -- export       (FBX -> Assets/_Project/Art/Models/Environment/Props/)
  Blender -b -P generate_bazaar.py -- render       (превью -> Blender/Renders/bazaar/)

Соглашения — как в generate_props: координаты Unity, лицо (сторона покупателя) смотрит в +Z, pivot на земле
в центре основания, ключи палитры только существующие, SM_<Имя>_LOD<n>.
"""
import math
import os
import random
import sys
import zlib

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import posht_lib as L  # noqa: E402
import posht_text as TX  # noqa: E402
from mathutils import Vector  # noqa: E402
from generate_props import D, tris, min_y, fresh_col, _sack, _crate, _pcrate  # noqa: E402

OUT_DIR = os.path.join(L.UNITY_MODELS, "Environment", "Props")
RENDER_SUB = "bazaar"


# ===================================================================== общее
def _sk(d, c, sc, key, yaw=0.0, ear=True):
    """Мешок; у дальнего LOD — просто брусок (у _sack нет LOD2)."""
    if d.lod >= 2:
        with d.at(c, yaw):
            d.bx((0, sc[1] * 0.85, 0), (sc[0] * 2, sc[1] * 1.7, sc[2] * 2), key)
        return
    _sack(d, c, sc, key, yaw, ear)


def _fruit_crate(d, c, fruit, yaw=0.0, r=0.07, plastic=None, n=6):
    """Ящик с фруктами/овощами: деревянный или пластиковый, сверху горка плодов (LOD1 — цветная крышка)."""
    with d.at(c, yaw):
        if plastic:
            _pcrate(d, (0, 0, 0), plastic)
        else:
            _crate(d, (0, 0, 0), (0.6, 0.28, 0.4), "WoodLight")
        if d.lod == 0:
            rr = random.Random(hash((c, fruit)) & 0xffff)
            for i in range(n):
                x = -0.2 + (i % 3) * 0.2 + rr.uniform(-0.03, 0.03)
                z = -0.09 + (i // 3) * 0.18 + rr.uniform(-0.03, 0.03)
                d.bl((x, 0.27 + r * 0.6, z), r * 1.15, fruit, sub=0, jit=0.08)
        else:
            d.bx((0, 0.27, 0), (0.56, 0.06, 0.36), fruit)


def _poles_tarp(d, W, Dp, cloth, stripe, hf=2.3, hb=2.7):
    """Навес: 4 жерди, наклонный тент с полосами и бахромой спереди."""
    lod = d.lod
    for x in (-W / 2 + 0.1, W / 2 - 0.1):
        d.bx((x, hf / 2, Dp / 2 - 0.1), (0.07, hf, 0.07), "WoodMid")
        d.bx((x, hb / 2, -Dp / 2 + 0.1), (0.07, hb, 0.07), "WoodMid")
        if lod == 0:
            d.beam((x, hf - 0.05, Dp / 2 - 0.1), (x, hb - 0.05, -Dp / 2 + 0.1), 0.05, 0.05, "WoodDark")
    # тент — полосы, наклон от задней стойки к передней
    n = int(W / 0.6) if lod == 0 else 1
    w = W / n
    for i in range(n):
        x0 = -W / 2 + i * w
        key = cloth if (i % 2 == 0 or lod > 0) else stripe
        p = [(x0, hb + 0.05, -Dp / 2 - 0.1), (x0 + w, hb + 0.05, -Dp / 2 - 0.1),
             (x0 + w, hf + 0.05, Dp / 2 + 0.25), (x0, hf + 0.05, Dp / 2 + 0.25)]
        d.card(p, key, th=0.02)
    if lod == 0:
        for i in range(n):                                    # фестоны спереди
            x0 = -W / 2 + i * w
            d.card([(x0, hf + 0.05, Dp / 2 + 0.25), (x0 + w, hf + 0.05, Dp / 2 + 0.25),
                    (x0 + w / 2, hf - 0.2, Dp / 2 + 0.26)], stripe if i % 2 == 0 else cloth)


def _table(d, W, z, top="WoodLight", h=0.8, dp=0.9, drape=None):
    d.bx((0, h - 0.02, z), (W, 0.04, dp), top)
    for x in (-W / 2 + 0.08, W / 2 - 0.08):
        for zz in (z - dp / 2 + 0.06, z + dp / 2 - 0.06):
            d.bx((x, (h - 0.04) / 2, zz), (0.05, h - 0.04, 0.05), "WoodMid")
    if drape:
        d.bx((0, h - 0.2, z + dp / 2 + 0.01), (W, 0.36, 0.015), drape)


def _scale_table(d, c):
    """Настольные весы: платформа, циферблат."""
    with d.at(c):
        d.bx((0, 0.04, 0), (0.3, 0.08, 0.3), "ClothWhite")
        d.bx((0, 0.09, 0.02), (0.26, 0.015, 0.22), "Metal")
        if d.lod == 0:
            d.bx((0, 0.16, -0.12), (0.18, 0.14, 0.04), "ClothWhite")
            d.bx((0, 0.17, -0.098), (0.13, 0.09, 0.005), "Cream")


def _sign_icon(d, c, w, h, bg, icon):
    """Вывеска: щит, золотая рамка, слева пиктограмма, справа надпись (узкие щиты — только пиктограмма)."""
    x, y, z = c
    d.bx((x, y, z), (w, h, 0.05), bg)
    if d.lod > 0:
        return
    for s in (-1, 1):
        d.bx((x, y + s * (h / 2 - 0.02), z + 0.028), (w, 0.025, 0.012), "Gold")
        d.bx((x + s * (w / 2 - 0.02), y, z + 0.028), (0.025, h, 0.012), "Gold")
    text = {"teapot": "CHOYXONA", "skewer": "KABOB", "samsa": "SOMSA", "cup": "SHARBAT"}[icon]
    if w >= 0.75:
        room = w - 0.62
        TX.put(d.face, text, (x - w / 2 + 0.06 + room / 2, y, z + 0.03), min(0.2, h * 0.42), room, d.k("DoppiBlack" if bg in ("Orange", "Turquoise", "ClothOrange") else "ClothWhite"))
        x += w / 2 - 0.32
    if icon == "teapot":
        d.sp((x, y - 0.03, z + 0.04), 0.13, "Porcelain", segs=8, rings=4, sc=(1.2, 0.9, 0.4))
        d.beam((x + 0.15, y, z + 0.05), (x + 0.27, y + 0.08, z + 0.05), 0.03, 0.03, "Porcelain")
        d.bx((x, y + 0.13, z + 0.05), (0.07, 0.04, 0.02), "Cobalt")
    elif icon == "skewer":
        d.beam((x - 0.3, y - 0.12, z + 0.04), (x + 0.3, y + 0.12, z + 0.04), 0.02, 0.02, "Silver")
        for i in range(4):
            t = -0.18 + i * 0.12
            d.bx((x + t, y + t * 0.4, z + 0.05), (0.08, 0.08, 0.04), "Kazy" if i % 2 == 0 else "PepperRed")
    elif icon == "cup":
        d.bx((x, y - 0.02, z + 0.04), (0.16, 0.22, 0.02), "ClothWhite")
        d.bx((x, y + 0.03, z + 0.05), (0.14, 0.1, 0.02), icon_key(bg))
        d.beam((x + 0.02, y + 0.1, z + 0.05), (x + 0.08, y + 0.24, z + 0.05), 0.015, 0.015, "ClothRed")
    elif icon == "samsa":
        for dx in (-0.12, 0.12):
            _tri(d, x + dx, y - 0.08, z + 0.04, 0.2, 0.13, 0.03, "SamsaCrust")


def _tri(d, x, y, z, w, h, depth, key):
    """Треугольная призма (самса): основание на y, ребро вдоль Z."""
    d.prism([(-w / 2, 0), (w / 2, 0), (0, h)], lambda u, yy, dd: Vector((x + u, y + yy, z + dd)), -depth / 2, depth / 2, d.k(key))


def icon_key(bg):
    return "Orange" if bg != "Orange" else "Gold"


# ===================================================================== оптовые навесы 5.5 × 3
def _canopy_base(d, cloth, stripe):
    W, Dp = 5.5, 3.0
    _poles_tarp(d, W, Dp, cloth, stripe)
    _table(d, W - 0.4, 0.75, drape=stripe if d.lod == 0 else None)
    return W, Dp


def b_wcanopy_veg(d):
    """Оптовый навес: помидоры, огурцы, перец, морковь — ящиками; сзади мешки лука и картошки."""
    W, Dp = _canopy_base(d, "ClothBlue", "ClothWhite")
    goods = ["Tomato", "Cucumber", "PepperRed", "Tomato", "Carrot", "PepperYellow", "Tomato", "Cucumber"]
    for i, g in enumerate(goods[: (8, 4, 2)[d.lod]]):
        x = -2.25 + (i % 4) * 1.5
        z = 0.95 if i < 4 else 0.55
        _fruit_crate(d, (x, 0.8, z), g, yaw=(i * 7) % 11 - 5, plastic=("MarketBlue", "ClothRed", "CrateGreen")[i % 3])
    if d.lod < 2:
        _scale_table(d, (1.9, 0.8, 0.4))
        for i in range(5 if d.lod == 0 else 2):
            _sk(d, (-2.2 + i * 1.0, 0, -0.9), (0.32, 0.36, 0.26), "Burlap" if i % 2 else "ClothRed", yaw=i * 13)
        for i in range(3 if d.lod == 0 else 1):
            _sk(d, (-1.7 + i * 1.0, 0.62, -0.95), (0.3, 0.32, 0.24), "Burlap", yaw=i * 17 + 5)


def b_wcanopy_fruit(d):
    """Оптовый навес: яблоки, гранаты, виноград, айва; ящики штабелем сзади."""
    W, Dp = _canopy_base(d, "ClothRed", "ClothWhite")
    goods = ["AppleRed", "Pomegranate", "GrapeGreen", "AppleGreen", "GrapeDark", "AppleRed", "MelonYellow", "Pomegranate"]
    for i, g in enumerate(goods[: (8, 4, 2)[d.lod]]):
        x = -2.25 + (i % 4) * 1.5
        z = 0.95 if i < 4 else 0.55
        _fruit_crate(d, (x, 0.8, z), g, yaw=(i * 5) % 9 - 4)
    if d.lod < 2:
        for i in range(6 if d.lod == 0 else 2):
            _crate(d, (-2.0 + (i % 3) * 0.7, (i // 3) * 0.28, -0.9), (0.6, 0.28, 0.4), "WoodLight", (i * 11) % 9 - 4)
        _scale_table(d, (1.9, 0.8, 0.45))


def b_wcanopy_dry(d):
    """Оптовый навес: открытые мешки — рис, нут, маш, курага, изюм, специи; совок в мешке."""
    W, Dp = _canopy_base(d, "ClothGreen", "Cream")
    fills = ["PlovRice", "Almond", "Pistachio", "Kuraga", "Raisin", "SpiceRed", "RaisinGold", "SpiceYellow"]
    for i, f in enumerate(fills[: (8, 4, 2)[d.lod]]):
        x = -2.2 + (i % 4) * 1.45
        z = 0.95 if i < 4 else 0.5
        with d.at((x, 0.8, z)):
            d.cyl_y((0, 0, 0), 0.24, 0.3, d.seg(10), "Burlap")
            d.sp((0, 0.29, 0), 0.22, f, segs=d.seg(10), rings=3, sc=(1, 0.35, 1), floor=0.29)
            if d.lod == 0 and i % 3 == 0:
                d.beam((0.05, 0.33, 0.0), (0.18, 0.5, -0.05), 0.05, 0.02, "Silver")
    if d.lod < 2:
        _scale_table(d, (2.0, 0.8, 0.4))
        for i in range(6 if d.lod == 0 else 2):
            _sk(d, (-2.2 + (i % 3) * 0.9, (i // 3) * 0.6, -0.95), (0.32, 0.34, 0.26), "ClothWhite", yaw=i * 9)


def b_wcanopy_potato(d):
    """Оптовый навес: пирамида мешков картошки и лука в сетках, открытый мешок, ведро-мерка."""
    W, Dp = 5.5, 3.0
    _poles_tarp(d, W, Dp, "ClothYellow", "ClothRed")
    n = (14, 6, 3)[d.lod]
    k = 0
    for row, cnt in enumerate((5, 4, 3, 2)):
        for i in range(cnt):
            if k >= n:
                break
            x = -1.8 + i * 0.9 + row * 0.45
            key = "Burlap" if (i + row) % 2 == 0 else "Orange"
            _sk(d, (x, row * 0.55, -0.3), (0.38, 0.4, 0.3), key, yaw=(i * 13 + row * 7) % 20 - 10, ear=False)
            k += 1
    if d.lod < 2:
        with d.at((1.8, 0, 0.9)):                     # открытый мешок картошки
            d.cyl_y((0, 0, 0), 0.3, 0.5, d.seg(10), "Burlap")
            for i in range(7 if d.lod == 0 else 1):
                a = i * 0.9
                d.bl((math.cos(a) * 0.13, 0.52, math.sin(a) * 0.13), 0.08, "Almond", sub=0)
        d.cyl_y((1.1, 0, 1.0), 0.16, 0.26, d.seg(10), "MarketBlue", r1=0.2)
        _crate(d, (-2.1, 0, 1.0), (0.6, 0.28, 0.4), "WoodLight", 10)
        if d.lod == 0:
            for i in range(5):
                d.bl((-2.3 + (i % 3) * 0.18, 0.32, 0.95 + (i // 3) * 0.15), 0.08, "ClothRed", sub=0)  # лук


# ===================================================================== горы товара на земле
def _heap(d, c, rx, rz, h, keys, r, seed, n0=60):
    """Гора плодов: ядро-полусфера и плоды по поверхности."""
    rr = random.Random(seed)
    with d.at(c):
        d.sp((0, 0, 0), 1.0, keys[0], segs=d.seg(12), rings=4, sc=(rx, h, rz), floor=0.0)
        n = (n0, n0 // 3, 0)[d.lod]
        for i in range(n):
            a = rr.uniform(0, 2 * math.pi)
            t = rr.uniform(0, 0.95)
            x, z = math.cos(a) * rx * t, math.sin(a) * rz * t
            y = h * math.sqrt(max(0.0, 1 - t * t))
            d.bl((x, y, z), r * rr.uniform(0.85, 1.15), rr.choice(keys), sub=0, jit=0.06)


def _fruit(d, c, r, kind, yaw=0.0, roll=0.0):
    """Плод с формой: дыня с дольками и сеткой, арбуз с зубчатыми полосами, капуста с листьями, морковь с хвостиком."""
    n, m = {"melon": (20, 9), "water": (24, 9), "cabbage": (14, 8), "carrot": (8, 1)}[kind] if d.lod == 0 else {"melon": (10, 5), "water": (12, 5), "cabbage": (8, 4), "carrot": (5, 1)}[kind]
    ca, sa, cr, sr = math.cos(math.radians(yaw)), math.sin(math.radians(yaw)), math.cos(math.radians(roll)), math.sin(math.radians(roll))

    def W(x, y, z):                       # ось плода — z; крен, потом поворот
        y, z = y * cr - z * sr, y * sr + z * cr
        return (c[0] + x * ca + z * sa, c[1] + y, c[2] - x * sa + z * ca)
    if kind == "carrot":
        d.tb(W(0, 0, -r * 1.6), W(0, 0, r * 0.6), r * 0.05, n, "Carrot", r1=r * 0.42)
        d.sp(W(0, 0, r * 0.6), r * 0.42, "Carrot", segs=n, rings=4)
        if d.lod == 0:
            for k in range(3):
                d.tb(W(0, 0, r * 0.9), W((k - 1) * r * 0.4, r * 0.2, r * 1.6), r * 0.05, 4, "LeafBright", r1=0.002)
        return
    L_ = {"melon": 1.32, "water": 1.12, "cabbage": 0.95}[kind]
    keys = {"melon": ("MelonYellow", "MelonNet"), "water": ("WatermelonDark", "WatermelonLight"), "cabbage": ("LeafBright", "AppleGreen")}[kind]
    P = []
    for j in range(m + 1):
        t = math.pi * j / m
        row = []
        for i in range(n):
            a = 2 * math.pi * i / n
            rb = 1.0 + (0.035 * math.cos(n / 2 * a) if kind == "melon" else 0.03 * math.sin(3 * a + 5 * t) if kind == "cabbage" else 0.0)
            q = r * math.sin(t) ** (0.8 if kind == "melon" else 1.0) * rb
            row.append(W(q * math.cos(a), q * math.sin(a), -r * L_ * math.cos(t)))
        P.append(row)
    ctr = Vector(c)
    for j in range(m):
        for i in range(n):
            q = [P[j][i], P[j][(i + 1) % n], P[j + 1][(i + 1) % n], P[j + 1][i]]
            if j == 0:
                q = [q[0], q[2], q[3]]
            elif j == m - 1:
                q = [q[0], q[1], q[2]]
            k = keys[1] if (i % 2 if kind == "melon" else (i + (j % 2)) % 4 == 0 if kind == "water" else (i * 3 + j) % 7 == 0) else keys[0]
            mid = sum((Vector(p) for p in q), Vector()) / len(q)
            d.face(q, d.k(k), out=mid - ctr)
    if d.lod == 0:
        d.tb(W(0, 0, r * L_ * 0.97), W(0, r * 0.12, r * L_ * 1.16), r * 0.09, 5, "Stem", r1=r * 0.05)


def _pile(d, c, rx, rz, h, kind, r, seed):
    """Уложенная гора: ряды плодов кольцами по склону, вплотную, каждый со своим поворотом. LOD2 — гладкий холм."""
    rr = random.Random(seed)
    core = {"melon": "MelonNet", "water": "WatermelonDark", "cabbage": "AppleGreen", "carrot": "Carrot"}[kind]
    with d.at(c):
        d.sp((0, 0, 0), 1.0, core, segs=d.seg(18), rings=6, sc=(rx * 0.93, h * 0.9, rz * 0.93), floor=0.0)
        if d.lod == 2:
            return
        long_r = r * (1.25 if kind == "melon" else 1.0)
        steps = max(2, int(math.hypot(max(rx, rz), h) / (r * 1.62)))
        for s in range(steps + 1):
            e = (math.pi / 2) * s / steps
            ex, ez, y = rx * math.cos(e), rz * math.cos(e), h * math.sin(e)
            per = math.pi * (ex + ez)
            n = max(1, int(per / (2.02 * long_r)))
            for i in range(n):
                a = 2 * math.pi * (i + 0.5 * (s % 2)) / n
                k = rr.uniform(0.9, 1.08)
                x, z = ex * math.cos(a), ez * math.sin(a)
                if d.lod == 1 and (i + s) % 2:
                    continue
                _fruit(d, (x, max(r * 0.8, y + r * 0.35), z), r * k * (1.0 if d.lod == 0 else 1.3), kind,
                       yaw=90 - math.degrees(a) + 90 + rr.uniform(-28, 28), roll=rr.uniform(-12, 12))


def _straw_mat(d, w, dp):
    d.bx((0, 0.01, 0), (w, 0.02, dp), "RaisinGold")
    if d.lod == 0:
        for i in range(int(w / 0.3)):
            d.bx((-w / 2 + 0.15 + i * 0.3, 0.022, 0), (0.04, 0.005, dp - 0.05), "Burlap")


def _shade_umbrella(d, c, r, keys, h=2.4):
    x, y, z = c
    d.tb((x, y, z), (x, y + h, z), 0.025, 4, "Metal")
    n = (8, 6, 4)[d.lod]
    for i in range(n):
        a0, a1 = 2 * math.pi * i / n, 2 * math.pi * (i + 1) / n
        d.card([(x, y + h + 0.35, z), (x + math.cos(a0) * r, y + h - 0.1, z + math.sin(a0) * r),
                (x + math.cos(a1) * r, y + h - 0.1, z + math.sin(a1) * r)], keys[i % len(keys)], th=0.02)


def b_pile_melons(d):
    """Гора дынь на соломенной подстилке, ящик-прилавок, весы, зонт от солнца."""
    _straw_mat(d, 3.2, 2.4)
    _pile(d, (0, 0.02, -0.1), 1.15, 0.85, 0.62, "melon", 0.145, 3)
    _crate(d, (1.3, 0, 0.9), (0.6, 0.28, 0.4), "WoodLight", -8)
    if d.lod < 2:
        _scale_table(d, (1.3, 0.28, 0.9))
        _shade_umbrella(d, (-1.3, 0, 0.9), 1.3, ["ClothWhite", "ClothRed"])


def b_pile_watermelons(d):
    """Гора арбузов в загородке из досок, разрезанный арбуз на ящике."""
    _straw_mat(d, 3.4, 2.4)
    if d.lod < 2:
        for x in (-1.6, 1.6):
            d.bx((x, 0.2, -0.1), (0.05, 0.4, 2.0), "WoodMid")
        d.bx((0, 0.2, -1.1), (3.2, 0.4, 0.05), "WoodMid")
    _pile(d, (0, 0.02, -0.15), 1.3, 0.82, 0.62, "water", 0.19, 5)
    _crate(d, (1.0, 0, 0.95), (0.6, 0.28, 0.4), "WoodLight", 5)
    if d.lod == 0:
        for s_, x_ in ((-1, 0.86), (1, 1.14)):                                    # разрезанный арбуз: корка, белая кайма, мякоть, семечки
            d.sp((x_, 0.42, 0.95), 0.13, "WatermelonDark", segs=20, rings=10, sc=(1, 1, 1), ceil=0.42)
            d.cyl_y((x_, 0.417, 0.95), 0.128, 0.006, 20, "Cream")
            d.cyl_y((x_, 0.42, 0.95), 0.112, 0.006, 20, "Tomato")
            for q in range(9):
                d.sp((x_ + 0.07 * math.cos(q * 0.7), 0.427, 0.95 + 0.07 * math.sin(q * 0.7)), 1.0, "EyeDark", segs=5, rings=3, sc=(0.005, 0.003, 0.009))
    if d.lod < 2:
        _shade_umbrella(d, (-1.4, 0, 0.95), 1.2, ["ClothBlue", "ClothWhite"])


def b_pile_carrots(d):
    """Морковь кучами на брезенте: красная и жёлтая (для плова), мешки, нож-шинковка на доске."""
    d.bx((0, 0.01, 0), (3.0, 0.02, 2.2), "ClothBlue")
    _pile(d, (-0.7, 0.02, -0.2), 0.74, 0.54, 0.4, "carrot", 0.09, 7)
    _heap(d, (0.75, 0.02, -0.2), 0.7, 0.55, 0.4, ["Kuraga", "ChalkYellow", "Kuraga"], 0.07, 8, 60)
    if d.lod < 2:
        for i in range(3):
            _sk(d, (-1.1 + i * 0.9, 0, 0.85), (0.3, 0.34, 0.24), "Orange", yaw=i * 15, ear=d.lod == 0)
        _scale_table(d, (1.2, 0.0, 0.9))


def b_pile_cabbage(d):
    """Капуста горой, рядом свёкла и редька в ящиках."""
    d.bx((0, 0.01, 0), (2.8, 0.02, 2.0), "ClothGreen")
    _pile(d, (0, 0.02, -0.25), 0.92, 0.62, 0.5, "cabbage", 0.14, 11)
    _fruit_crate(d, (-0.8, 0, 0.75), "PomegranateDark", yaw=6)
    _fruit_crate(d, (0.0, 0, 0.8), "ClothWhite", yaw=-4)
    _fruit_crate(d, (0.8, 0, 0.75), "PomegranateDark", yaw=3, plastic="MarketBlue")


def b_sack_stack(d):
    """Штабель мешков муки и сахара на поддоне: 3 ряда, брезент на углу."""
    for z in (-0.5, 0.0, 0.5):
        d.bx((0, 0.06, z), (1.8, 0.12, 0.12), "WoodLight")
    n = 0
    lim = (16, 7, 3)[d.lod]
    for row in range(3):
        for i in range(3 - (row > 1)):
            for j in range(2):
                if n >= lim:
                    break
                x = -0.55 + i * 0.55 + row * 0.15
                key = "ClothWhite" if (i + j + row) % 3 else "Cream"
                _sk(d, (x, 0.12 + row * 0.38, -0.25 + j * 0.5), (0.27, 0.22, 0.42), key, yaw=90 + (i * 7) % 9 - 4, ear=False)
                n += 1
    if d.lod == 0:
        d.card([(0.4, 1.3, -0.6), (0.95, 1.3, -0.6), (0.95, 0.2, -0.65), (0.6, 0.6, -0.62)], "ClothBlue")


# ===================================================================== инвентарь двора
def b_handcart(d):
    """Тележка грузчика (аравакаш): длинная платформа, два колеса, ручки; ящики на ней."""
    lod = d.lod
    d.bx((0, 0.5, 0), (0.9, 0.05, 1.8), "WoodLight")
    for x in (-0.42, 0.42):
        d.bx((x, 0.5, -0.2), (0.06, 0.08, 2.6), "WoodMid")                     # оглобли-ручки
        d.wheel((x + (0.08 if x > 0 else -0.08), 0.34, 0.2), 0.34, 0.07, d.seg(14), "Rubber", hub_key="Metal")
    d.bx((0, 0.2, 0.75), (0.05, 0.4, 0.05), "Metal")                           # подставка
    if lod < 2:
        _pcrate(d, (-0.15, 0.53, 0.3), "MarketBlue", 4)
        _pcrate(d, (0.12, 0.53, -0.25), "ClothRed", -6)
        if lod == 0:
            _pcrate(d, (0.0, 0.81, 0.05), "CrateGreen", 10)


def b_umbrella_market(d):
    """Большой зонт на бетонной утяжелке, под ним табурет."""
    d.cyl_y((0, 0, 0), 0.3, 0.12, d.seg(10), "Concrete")
    _shade_umbrella(d, (0, 0.12, 0), 1.6, ["ClothRed", "ClothWhite"], h=2.3)
    if d.lod < 2:
        d.cyl_y((0.5, 0, 0.4), 0.17, 0.42, d.seg(8), "MarketBlue")


def _chair(d, c, yaw, key):
    with d.at(c, yaw):
        d.bx((0, 0.44, 0), (0.42, 0.04, 0.42), key)
        d.bx((0, 0.7, -0.2), (0.42, 0.5, 0.04), key)
        if d.lod == 0:
            for x in (-0.18, 0.18):
                for z in (-0.18, 0.18):
                    d.beam((x, 0, z), (x * 1.1, 0.44, z * 1.1), 0.03, 0.03, key)
        else:
            d.bx((0, 0.22, 0), (0.36, 0.44, 0.36), key)


def _tea_set(d, c):
    x, y, z = c
    d.sp((x, y + 0.08, z), 0.08, "Porcelain", segs=d.seg(8), rings=4, sc=(1, 0.9, 1), floor=y)
    if d.lod == 0:
        d.beam((x + 0.07, y + 0.08, z), (x + 0.14, y + 0.13, z), 0.015, 0.015, "Porcelain")
        for i in range(3):
            a = i * 2.1
            d.cyl_y((x + math.cos(a) * 0.2, y, z + math.sin(a) * 0.2), 0.035, 0.04, 6, "Cobalt" if i % 2 else "Porcelain", r1=0.045)


def b_table_chairs(d):
    """Пластиковый стол, 4 стула, чайник и пиалы — «перекус» у будки."""
    d.bx((0, 0.72, 0), (0.8, 0.03, 0.8), "ClothWhite")
    for x in (-0.33, 0.33):
        for z in (-0.33, 0.33):
            d.bx((x, 0.36, z), (0.04, 0.72, 0.04), "ClothWhite")
    for i, a in enumerate((0, 90, 180, 270)):
        r = math.radians(a)
        _chair(d, (math.sin(r) * 0.65, 0, math.cos(r) * 0.65), a + 180, "ClothWhite" if i % 2 else "MarketBlue")
    if d.lod < 2:
        _tea_set(d, (0, 0.735, 0))
        if d.lod == 0:
            d.sp((-0.2, 0.735, 0.15), 0.12, "NonCrust", segs=8, rings=3, sc=(1, 0.25, 1), floor=0.735)   # лепёшка


def b_barrels_tires(d):
    """Синие бочки с водой и стопка шин у грузовиков."""
    for i, (x, z) in enumerate(((-0.6, 0), (0.0, 0.15), (-0.3, 0.6))):
        d.cyl_y((x, 0, z), 0.28, 0.9, d.seg(12), "ClothBlue")
        if d.lod == 0:
            for y in (0.3, 0.6):
                d.tb((x, y, z), (x, y + 0.03, z), 0.29, 12, "MarketBlue")
            d.cyl_y((x, 0.9, z), 0.08, 0.03, 8, "Cream")
    for k in range((4, 3, 2)[d.lod]):
        y = k * 0.2
        d.tb((0.9, y, -0.1), (0.9, y + 0.2, -0.1), 0.38, d.seg(14), "Rubber")
        if d.lod == 0:
            d.tb((0.9, y + 0.199, -0.1), (0.9, y + 0.201, -0.1), 0.2, 12, "CastIron")


# ===================================================================== кафешки
def b_cafe_chaikhana(d):
    """Чайхана под навесом: два топчана с ковриками и столиком, самовар на прилавке, вывеска-чайник."""
    lod = d.lod
    W, Dp = 7.0, 5.0
    # навес на деревянных столбах с резными капителями
    for x in (-W / 2 + 0.15, 0, W / 2 - 0.15):
        for z in (-Dp / 2 + 0.15, Dp / 2 - 0.15):
            d.bx((x, 1.5, z), (0.14, 3.0, 0.14), "WoodMid")
            if lod == 0:
                d.bx((x, 2.95, z), (0.3, 0.1, 0.3), "WoodDark")
    d.bx((0, 3.1, 0), (W + 0.6, 0.12, Dp + 0.6), "WoodDark")
    d.bx((0, 3.22, 0), (W + 0.4, 0.12, Dp + 0.4), "Turquoise")
    if lod < 2:
        for i in range(int(W / 0.5)):                                           # виноград по краю
            d.bl((-W / 2 + 0.25 + i * 0.5, 3.0, Dp / 2 + 0.3), 0.28, "Leaf" if i % 2 else "LeafDeep", sub=0)
    # задняя стенка-прилавок с самоваром
    d.bx((0, 0.5, -Dp / 2 + 0.4), (3.0, 1.0, 0.6), "WoodLight")
    d.bx((0, 1.02, -Dp / 2 + 0.4), (3.1, 0.04, 0.7), "WoodDark")
    with d.at((-0.8, 1.04, -Dp / 2 + 0.4)):                                     # самовар
        d.cyl_y((0, 0, 0), 0.1, 0.08, d.seg(10), "Copper")
        d.sp((0, 0.3, 0), 0.2, "Copper", segs=d.seg(12), rings=6, sc=(1, 1.2, 1))
        d.cyl_y((0, 0.52, 0), 0.05, 0.18, 6, "Gold")
        if lod == 0:
            d.beam((0.18, 0.2, 0), (0.28, 0.18, 0), 0.03, 0.03, "Gold")
    if lod < 2:
        for i in range(6 if lod == 0 else 2):                                   # пиалы стопкой и чайники
            if lod == 0:
                _tea_set(d, (0.2 + i * 0.25, 1.04, -Dp / 2 + 0.35))
            else:
                d.cyl_y((0.3 + i * 0.4, 1.04, -Dp / 2 + 0.4), 0.08, 0.12, 6, "Porcelain")
        _sign_icon(d, (0, 2.4, -Dp / 2 + 0.12), 1.2, 0.6, "Turquoise", "teapot")
    # топчаны
    for k, x in enumerate((-1.75, 1.75)):
        with d.at((x, 0, 0.6)):
            d.bx((0, 0.45, 0), (2.4, 0.1, 2.0), "WoodMid")
            for xx in (-1.1, 1.1):
                for zz in (-0.9, 0.9):
                    d.bx((xx, 0.2, zz), (0.1, 0.4, 0.1), "WoodDark")
            d.bx((0, 0.51, 0), (2.2, 0.03, 1.8), ("Bordo", "Velvet")[k])                # курпача
            if lod == 0:
                d.bx((0, 0.525, 0), (1.8, 0.005, 1.4), "Gold")
                for zz in (-0.82, 0.82):
                    d.bx((0, 0.6, zz), (2.2, 0.18, 0.12), ("ClothRed", "AdrasPink")[k])   # валики
                d.bx((0, 0.7, -0.92), (2.4, 0.5, 0.05), "WoodMid")                       # спинка
            d.bx((0, 0.65, 0.05), (0.9, 0.2, 0.7), "WoodDark")                          # хонтахта
            if lod < 2:
                _tea_set(d, (0, 0.75, 0.05))
                if lod == 0:
                    d.sp((0.25, 0.75, 0.2), 0.12, "NonCrust", segs=8, rings=3, sc=(1, 0.25, 1), floor=0.75)


def b_cafe_shashlik(d):
    """Шашлычная: длинный мангал с шампурами и дымом, прилавок-холодильник, 2 стола, вывеска-шампур."""
    lod = d.lod
    # мангал
    with d.at((-1.4, 0, 0.6)):
        d.bx((0, 0.85, 0), (1.6, 0.25, 0.4), "CastIron")
        for x in (-0.7, 0.7):
            for z in (-0.15, 0.15):
                d.bx((x, 0.37, z), (0.05, 0.74, 0.05), "CastIron")
        d.bx((0, 0.98, 0), (1.5, 0.02, 0.35), "Orange" if lod else "SpiceRed")      # угли
        n = (10, 5, 0)[lod]
        for i in range(n):
            x = -0.65 + i * 0.145
            d.beam((x, 1.03, -0.30), (x, 1.03, 0.36), 0.010, 0.004, "Silver")
            if lod == 0:                                                               # куски мяса и сала с поджаристым боком
                for j in range(6):
                    d.sp((x + d.r.uniform(-0.004, 0.004), 1.034, -0.17 + j * 0.062), 0.031, ("MeatRed", "Kazy", "MeatFat", "Kazy", "MeatRed", "Tomato")[j], segs=8, rings=5, sc=(1.05, 0.85, 0.95), jit=0.10)
                d.ring((x, 1.03, 0.385), 0.020, 0.0035, 8, "Silver", axis="y")
            else:
                d.bx((x, 1.03, -0.01), (0.05, 0.045, 0.36), "Kazy")
    # навес над мангалом и прилавком
    for x in (-2.4, 2.4):
        for z in (-1.2, 1.2):
            d.bx((x, 1.3, z), (0.08, 2.6, 0.08), "Metal")
    d.bx((0, 2.65, 0), (5.1, 0.08, 2.7), "ClothRed")
    if lod == 0:
        for i in range(8):
            d.card([(-2.55 + i * 0.64, 2.61, 1.36), (-1.91 + i * 0.64, 2.61, 1.36), (-2.23 + i * 0.64, 2.38, 1.37)],
                   "ClothWhite" if i % 2 else "ClothRed")
    # прилавок-витрина (лук, помидоры, лепёшки)
    with d.at((1.0, 0, -0.5)):
        d.bx((0, 0.45, 0), (2.2, 0.9, 0.7), "ClothWhite")
        d.bx((0, 0.95, 0.05), (2.1, 0.1, 0.6), "GlassDark")
        if lod < 2:
            for i in range(4):
                d.sp((-0.8 + i * 0.5, 1.02, 0.0), 0.14, "NonCrust", segs=8, rings=3, sc=(1, 0.3, 1), floor=1.0)
            d.cyl_y((0.8, 1.0, 0.1), 0.13, 0.1, 8, "Porcelain")
            if lod == 0:
                for i in range(5):
                    d.bl((0.8 + (i % 3) * 0.06 - 0.06, 1.12, 0.1 + (i // 3) * 0.06), 0.04, "RosePink", sub=0)  # лук
    _sign_icon(d, (0, 2.95, 1.3), 1.4, 0.5, "ClothRed", "skewer")
    # столики со стульями
    if lod < 2:
        for i, x in enumerate((-1.6, 1.4)):
            with d.at((x, 0, 2.6)):
                d.bx((0, 0.72, 0), (0.9, 0.03, 0.7), "ClothWhite")
                d.bx((0, 0.36, 0), (0.06, 0.72, 0.06), "Metal")
                d.bx((0, 0.01, 0), (0.5, 0.02, 0.5), "Metal")
                for s in (-1, 1):
                    _chair(d, (s * 0.65, 0, 0), -s * 90, "MarketBlue" if i else "ClothRed")
                if lod == 0:
                    d.cyl_y((0.1, 0.735, 0), 0.15, 0.02, 10, "Porcelain")
                    for j in range(3):
                        d.beam((-0.05, 0.76, -0.08 + j * 0.06), (0.25, 0.76, -0.08 + j * 0.06), 0.012, 0.012, "Silver")


def b_cafe_kvass(d):
    """Жёлтая бочка-цистерна кваса на колёсах с краном, столик со стаканами, зонт; холодильник-лари с газировкой."""
    lod = d.lod
    with d.at((-0.4, 0, -0.2)):
        d.tb((-1.0, 0.95, 0), (1.0, 0.95, 0), 0.55, d.seg(16), "ChalkYellow")
        if lod == 0:
            for x in (-0.6, 0.0, 0.6):
                d.tb((x, 0.95, 0), (x + 0.04, 0.95, 0), 0.56, 16, "Gold")
        d.cyl_y((0.2, 1.45, 0), 0.18, 0.12, 10, "ChalkYellow")                   # люк
        for x in (-0.6, 0.6):
            d.wheel((x, 0.3, 0.52), 0.3, 0.12, d.seg(12), "Rubber", hub_key="Metal", axis="z")
            d.wheel((x, 0.3, -0.52), 0.3, 0.12, d.seg(12), "Rubber", hub_key="Metal", axis="z")
        d.beam((1.0, 0.6, 0), (1.7, 0.35, 0), 0.06, 0.06, "Metal")              # дышло
        d.bx((0.4, 0.95, 0.56), (0.08, 0.2, 0.08), "Silver")                    # кран
    # столик со стаканами
    with d.at((0.9, 0, 0.9)):
        d.bx((0, 0.85, 0), (0.8, 0.04, 0.5), "ClothWhite")
        d.bx((0, 0.42, 0), (0.05, 0.84, 0.05), "Metal")
        d.bx((0, 0.02, 0), (0.4, 0.04, 0.4), "Metal")
        if lod < 2:
            for i in range(6 if lod == 0 else 2):
                d.cyl_y((-0.3 + i * 0.12, 0.87, 0.05), 0.035, 0.12, 6, "Kuraga" if i % 2 else "Honey", r1=0.04)
    # ларь-холодильник
    with d.at((-1.5, 0, 1.0)):
        d.bx((0, 0.45, 0), (0.9, 0.9, 0.6), "ClothBlue")
        d.bx((0, 0.92, 0), (0.92, 0.04, 0.62), "GlassDark")
        if lod == 0:
            for i in range(6):
                d.cyl_y((-0.32 + i * 0.13, 0.94, 0.0), 0.035, 0.2, 6, ("ClothRed", "ClothGreen", "Orange")[i % 3])
    if lod < 2:
        _shade_umbrella(d, (0.4, 0, 1.4), 1.5, ["ChalkYellow", "ClothWhite"], h=2.2)
        _sign_icon(d, (0.9, 1.3, 1.16), 0.5, 0.35, "ClothBlue", "cup")


def b_cafe_tandoor(d):
    """Тандыр-самсаханa: глиняный тандыр, стол для теста, витрина с самсой, лепёшки на подносе, навес."""
    lod = d.lod
    with d.at((-1.1, 0, -0.1)):
        d.cyl_y((0, 0, 0), 0.75, 0.25, d.seg(14), "ClayDark")                   # постамент
        d.cyl_y((0, 0.25, 0), 0.62, 1.05, d.seg(14), "Clay", r1=0.48)
        d.tb((0, 1.3, 0), (0, 1.33, 0), 0.32, d.seg(12), "CastIron")             # жерло
        if lod == 0:
            d.tb((0, 1.31, 0), (0, 1.33, 0), 0.26, 12, "SpiceRed")
            for i in range(5):
                a = i * 1.25
                d.bx((math.cos(a) * 0.55, 0.6 + (i % 2) * 0.2, math.sin(a) * 0.55), (0.08, 0.06, 0.08), "ClayDark")
            pass  # пар тандыра даёт AtmosEmitter, серый многогранник убран
    _table(d, 1.6, -0.6, top="Cream", h=0.85, dp=0.7)
    if lod < 2:
        for i in range(8 if lod == 0 else 2):                                   # заготовки самсы
            _tri(d, -0.55 + (i % 4) * 0.3, 0.86, -0.75 + (i // 4) * 0.25, 0.14, 0.06, 0.1, "Cream")
    # витрина с готовой самсой
    with d.at((1.2, 0, 0.3)):
        d.bx((0, 0.45, 0), (1.4, 0.9, 0.7), "WoodMid")
        d.bx((0, 1.05, 0), (1.4, 0.3, 0.7), "GlassDark")
        if lod < 2:
            for i in range(10 if lod == 0 else 3):
                _tri(d, -0.5 + (i % 5) * 0.25, 0.92, -0.12 + (i // 5) * 0.2, 0.14, 0.07, 0.12, "SamsaCrust")
            for i in range(4):
                d.sp((-0.45 + i * 0.3, 1.21, 0.15), 0.12, "NonCrust", segs=8, rings=3, sc=(1, 0.25, 1), floor=1.2)
    # навес
    for x in (-2.0, 2.0):
        for z in (-1.1, 1.1):
            d.bx((x, 1.4, z), (0.08, 2.8, 0.08), "WoodMid")
    d.bx((0, 2.85, 0), (4.4, 0.08, 2.6), "ClothOrange")
    if lod == 0:
        for i in range(7):
            d.card([(-2.2 + i * 0.63, 2.81, 1.31), (-1.57 + i * 0.63, 2.81, 1.31), (-1.88 + i * 0.63, 2.6, 1.32)],
                   "ClothYellow" if i % 2 else "ClothOrange")
    _sign_icon(d, (0.6, 3.15, 1.2), 1.1, 0.45, "ClothOrange", "samsa")


def b_cafe_juice(d):
    """Киоск свежевыжатого сока: будка с окном, апельсины/гранаты горкой, соковыжималка, стаканы."""
    lod = d.lod
    W, Dp, H = 2.6, 1.8, 2.5
    d.bx((0, H / 2, -0.2), (W, H, Dp - 0.4), "ClothGreen")
    d.bx((0, 1.55, Dp / 2 - 0.29), (W - 0.6, 0.9, 0.04), "GlassDark")          # окно
    d.bx((0, 1.0, Dp / 2 - 0.05), (W - 0.2, 0.06, 0.5), "ClothWhite")          # подоконник-прилавок
    d.bx((0, H + 0.05, -0.05), (W + 0.3, 0.1, Dp + 0.1), "Cream")
    d.bx((0, 2.2, Dp / 2 + 0.25), (W + 0.2, 0.06, 0.8), "Orange")              # козырёк
    if lod < 2:
        _heap(d, (-0.6, 1.03, Dp / 2 - 0.05), 0.35, 0.2, 0.18, ["Orange", "Kuraga"], 0.06, 13, 18)
        _heap(d, (0.1, 1.03, Dp / 2 - 0.05), 0.3, 0.2, 0.16, ["Pomegranate", "PomegranateDark"], 0.06, 14, 14)
        with d.at((0.75, 1.03, Dp / 2 - 0.05)):                                 # соковыжималка
            d.cyl_y((0, 0, 0), 0.1, 0.25, 8, "Silver")
            d.cyl_y((0, 0.25, 0), 0.07, 0.08, 8, "Orange")
        if lod == 0:
            for i in range(4):
                d.cyl_y((-0.95 + i * 0.12, 1.03, Dp / 2 + 0.12), 0.03, 0.1, 6, ("Orange", "Pomegranate")[i % 2], r1=0.035)
        _sign_icon(d, (0, H - 0.15, Dp / 2 - 0.28), 0.8, 0.35, "Orange", "cup")
        if lod == 0:
            d.bx((1.7, 0.5, 0.6), (0.5, 1.0, 0.5), "ClothBlue")                 # ящик-холодильник
            for i in range(3):
                _fruit_crate(d, (-1.7, i * 0.28, 0.4), "Orange", yaw=i * 9 - 9, plastic="ClothRed")


# ===================================================================== реестр
ASSETS = {
    "WCanopy_Veg": (b_wcanopy_veg, 3),
    "WCanopy_Fruit": (b_wcanopy_fruit, 3),
    "WCanopy_Dry": (b_wcanopy_dry, 3),
    "WCanopy_Potato": (b_wcanopy_potato, 3),
    "Pile_Melons": (b_pile_melons, 3),
    "Pile_Watermelons": (b_pile_watermelons, 3),
    "Pile_Carrots": (b_pile_carrots, 3),
    "Pile_Cabbage": (b_pile_cabbage, 3),
    "Sack_Stack": (b_sack_stack, 3),
    "Handcart": (b_handcart, 3),
    "Umbrella_Market": (b_umbrella_market, 3),
    "Table_Chairs": (b_table_chairs, 3),
    "Barrels_Tires": (b_barrels_tires, 3),
    "Cafe_Chaikhana": (b_cafe_chaikhana, 3),
    "Cafe_Shashlik": (b_cafe_shashlik, 3),
    "Cafe_Kvass": (b_cafe_kvass, 3),
    "Cafe_Tandoor": (b_cafe_tandoor, 3),
    "Cafe_Juice": (b_cafe_juice, 3),
}


def build(col, name, lod):
    d = D(lod=lod, seed=zlib.crc32(name.encode()))
    ASSETS[name][0](d)
    return d.finish_obj(f"SM_{name}_LOD{lod}", col)


def stats(names=None):
    print(f"{'asset':24s} {'LOD0':>6s} {'LOD1':>6s} {'LOD2':>6s}  minY")
    for name in names or ASSETS:
        col = fresh_col("Bazaar")
        objs = [build(col, name, lod) for lod in range(ASSETS[name][1])]
        t = [tris(o) for o in objs]
        my = min(min_y(o) for o in objs)
        flag = "" if abs(my) < 0.01 else "  <-- minY!"
        print(f"{name:24s} " + " ".join(f"{x:6d}" for x in t + [0] * (3 - len(t))) + f"  {my:+.3f}{flag}")


def export_all(names=None):
    written = []
    for name in names or ASSETS:
        col = fresh_col("Bazaar")
        objs = [build(col, name, lod) for lod in range(ASSETS[name][1])]
        path = os.path.join(OUT_DIR, f"SM_{name}.fbx")
        L.export_fbx(objs, path)
        written.append((os.path.relpath(path, L.ROOT), [tris(o) for o in objs]))
    print("EXPORTED", len(written))
    for p, t in written:
        print("  ", p, t)


def render():
    import render_previews as RP
    out = []
    RP.fresh()
    col = L.reset_collection("Preview")
    RP.studio(col, 30.0)
    items = [("WCanopy_Veg", -9, 0, 0), ("WCanopy_Fruit", -3, 0, 0), ("WCanopy_Dry", 3, 0, 0), ("WCanopy_Potato", 9, 0, 0),
             ("Pile_Melons", -9, 6, 0), ("Pile_Watermelons", -5, 6, 0), ("Pile_Carrots", -1, 6, 0), ("Pile_Cabbage", 3, 6, 0),
             ("Sack_Stack", 6.5, 6, 0), ("Handcart", 9, 6, 30), ("Umbrella_Market", 11.5, 6, 0),
             ("Table_Chairs", 13, 3, 0), ("Barrels_Tires", 13, 0, 0)]
    for i, (name, x, z, yaw) in enumerate(items):
        ob = build(col, name, 0)
        ob.name = f"{name}_{i}"
        ob.location = L.U(x, 0, z)
        ob.rotation_euler = (0, 0, math.radians(-yaw))
    out += RP.shoot(f"{RENDER_SUB}/01_wholesale_goods", L.U(2, 9, 22), L.U(2, 0.8, 3), lens=26, res=(1400, 900), clay=False)
    RP.fresh()
    col = L.reset_collection("Preview")
    RP.studio(col, 24.0)
    items = [("Cafe_Chaikhana", -6, 0, 0), ("Cafe_Shashlik", 1.5, 0, 0), ("Cafe_Kvass", 6.5, 1, 0),
             ("Cafe_Tandoor", -1, 7, 0), ("Cafe_Juice", 5, 7, 0)]
    for i, (name, x, z, yaw) in enumerate(items):
        ob = build(col, name, 0)
        ob.name = f"{name}_{i}"
        ob.location = L.U(x, 0, z)
        ob.rotation_euler = (0, 0, math.radians(-yaw))
    out += RP.shoot(f"{RENDER_SUB}/02_cafes", L.U(1, 7, 20), L.U(0, 1.2, 2.5), lens=28, res=(1400, 900), clay=False)
    return out


if __name__ == "__main__":
    args = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    cmd = args[0] if args else "stats"
    rest = args[1:] or None
    if cmd == "export":
        stats(rest)
        export_all(rest)
    elif cmd == "render":
        print("RENDERS", render())
    else:
        stats(rest)
