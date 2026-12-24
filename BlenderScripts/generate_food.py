"""Нонвойхона, ряд уличной еды и малые торговые купола (2026-12-24).

Запуск — как у generate_places.py:  Blender -b -P generate_food.py -- stats | export [имена] | render [группы]
Координаты Unity, лицо в +Z, pivot на земле. Расставляет ChorsuFoodBuilder; размеры BK_*, OV_*, SD_R продублированы там.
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

PI2 = 2 * math.pi
BK_W, BK_D = 11.4, 5.4          # пекарня
OV_W, OV_D, OV_H = 2.5, 1.7, 1.22   # модуль тандыра
SD_R = 5.2                      # малый купол: радиус по столбам


def build(col, name, lod):
    d = PL.DT(lod=lod, seed=zlib.crc32(name.encode()))
    ASSETS[name][0](d)
    return d.finish_obj(f"SM_{name}_LOD{lod}", col)


def non(d, c, r=0.14, n=(0, 1, 0), spin=0.0):
    """Лепёшка: c — середина дна, n — куда смотрит лицо. Вблизи — рисунок NonTop с чекичем, вдали — светлый диск."""
    N = Vector(n).normalized()
    U = N.cross(Vector((0, 0, 1)) if abs(N.z) < 0.9 else Vector((0, 1, 0))).normalized()
    V = U.cross(N)
    c = Vector(c)
    if d.lod == 2:
        d.tb(c, c + N * r * 0.2, r, 7, "NonCrust", r1=r * 0.92)
        d.tb(c + N * r * 0.2, c + N * r * 0.21, r * 0.68, 7, "NonCenter")
        return
    m = (18, 10)[d.lod]
    prof = ((1.0, 0.0), (1.0, 0.13), (0.92, 0.25), (0.78, 0.25), (0.66, 0.12)) if d.lod == 0 else ((1.0, 0.0), (0.97, 0.22), (0.68, 0.14))

    def ring(k, h):
        return [(c + (U * math.cos(q) + V * math.sin(q)) * (k * r) + N * (h * r), (0.5 + 0.485 * k * math.cos(q + spin), 0.5 + 0.485 * k * math.sin(q + spin)))
                for q in (PI2 * i / m for i in range(m))]
    loops = [ring(k, h) for k, h in prof]
    for a, b in zip(loops, loops[1:]):
        for i in range(m):
            q = [a[i], a[(i + 1) % m], b[(i + 1) % m], b[i]]
            mid = sum((p for p, _ in q), Vector()) / 4 - c
            out = (mid - N * mid.dot(N)).normalized() * 0.6 + N * 0.5
            d.poly([p for p, _ in q], ("Goods", "NonTop"), [uv for _, uv in q], out)
    d.poly([p for p, _ in loops[-1]], ("Goods", "NonTop"), [uv for _, uv in loops[-1]], N)


def rack(d, x0, x1, y, z, rows, r=0.15, lean=62.0):
    """Наклонная витрина: лепёшки лицом к покупателю, рядами вверх."""
    a = math.radians(lean)
    up, nrm = Vector((0, math.sin(a), -math.cos(a))), Vector((0, math.cos(a), math.sin(a)))
    n = max(2, int((x1 - x0) / (2 * r + 0.03)))
    h = rows * (2 * r + 0.03) + 0.06
    o = Vector(((x0 + x1) / 2, y, z))
    d.obox(o + up * h / 2 - nrm * 0.02, (Vector(((x1 - x0) / 2 + 0.05, 0, 0)), up * h / 2, nrm * 0.015), "WoodLight")
    for j in range(rows + 1):
        d.obox(o + up * (j * (2 * r + 0.03) + 0.015) + nrm * 0.03, (Vector(((x1 - x0) / 2 + 0.05, 0, 0)), up * 0.012, nrm * 0.035), "WoodMid")
    for j in range(rows):
        for i in range(n):
            x = x0 + (i + 0.5) * (x1 - x0) / n
            non(d, Vector((x, o.y, o.z)) + up * (r + 0.035 + j * (2 * r + 0.03)) + nrm * 0.003, r * d.r.uniform(0.93, 1.0), nrm, d.r.uniform(0, 6))


def stack(d, c, n, r=0.15):
    for k in range(n if d.lod < 2 else max(1, n // 2)):
        j = 0.012
        non(d, (c[0] + d.r.uniform(-j, j), c[1] + k * r * (0.24 if d.lod < 2 else 0.48), c[2] + d.r.uniform(-j, j)), r * d.r.uniform(0.95, 1.02), (d.r.uniform(-0.05, 0.05), 1, d.r.uniform(-0.05, 0.05)), k)


def sack(d, c, s, key="Burlap", fill="Cream"):
    x, y, z = c
    n = d.seg(12)
    for (h0, r0), (h1, r1) in zip(((0, 0.24), (0.12, 0.3), (0.42, 0.29), (0.6, 0.22)), ((0.12, 0.3), (0.42, 0.29), (0.6, 0.22), (0.68, 0.25))):
        d.tb((x, y + h0 * s, z), (x, y + h1 * s, z), r0 * s, n, key, r1=r1 * s, cap=h0 == 0)
    d.sp((x, y + 0.6 * s, z), 0.22 * s, fill, segs=n, rings=4, sc=(1, 0.4, 1))


def roof(d, W, D_, y, front, key, edge="WoodDark", th=0.05):
    """Односкатная крыша: настил и покрытие, свес вперёд front."""
    c, half = (0, y, front / 2), (D_ + front) / 2
    d.obox(c, ((W / 2 + 0.3, 0, 0), (0, th, 0), (0, -0.09 * half, half)), "~planks")
    d.obox((0, y + 0.1, front / 2), ((W / 2 + 0.4, 0, 0), (0, 0.035, 0), (0, -0.09 * half, half + 0.08)), key)
    d.bx((0, y - 0.09 * half - 0.02, front / 2 + half + 0.02), (W + 0.7, 0.2, 0.08), edge)


def column(d, x, z, y1):
    n = d.seg(12)
    d.bx((x, 0.2, z), (0.34, 0.26, 0.34), "Stone")
    d.tb((x, 0.33, z), (x, 0.55, z), 0.08, n, "WoodDark", r1=0.15)
    d.tb((x, 0.55, z), (x, 0.8, z), 0.15, n, "WoodMid", r1=0.08)
    d.tb((x, 0.8, z), (x, y1 - 0.25, z), 0.09, n, "WoodMid", r1=0.07)
    d.tb((x, y1 - 0.25, z), (x, y1, z), 0.075, n, "WoodDark", r1=0.2)


# ===================================================================== нонвойхона
def b_bakery(d):
    """Навес пекарни: задняя стена с нишами хлеба, стол для теста, витрины с нонами; печи ставятся отдельно (Bakery_Oven)."""
    lod = d.lod
    W, D_ = BK_W, BK_D
    zb, zf = -D_ / 2 + 0.14, D_ / 2 - 0.4
    d.bx((0, 0.05, 0), (W + 0.3, 0.1, D_ + 0.3), "~pave")
    d.bx((0, 1.6, zb), (W, 3.0, 0.28), "MilkWall")
    for s in (-1, 1):
        d.bx((s * (W / 2 - 0.12), 1.6, zb + 1.1), (0.24, 3.0, 2.1), "MilkWall")
    if lod < 2:
        d.bx((0, 2.72, zb + 0.15), (W - 0.5, 0.3, 0.03), "~majol")
        for yy in (2.55, 2.89):
            d.bx((0, yy, zb + 0.155), (W - 0.5, 0.035, 0.05), "Cream")
        for i in range(5):                                        # ниши со стопками хлеба над печами
            x = (i - 2) * 2.1
            PL.niche(d, x, 2.0, 0.95, 0.74, zb + 0.14, "~ganch")
            d.bx((x, 1.98, zb + 0.24), (1.08, 0.05, 0.26), "WoodMid")
            for k in (-1, 1):
                stack(d, (x + k * 0.22, 2.01, zb + 0.24), 3, 0.12)
    for x in (-W / 2 + 0.25, -W / 6, W / 6, W / 2 - 0.25):
        column(d, x, zf, 3.0)
    d.bx((0, 3.08, zf), (W + 0.3, 0.2, 0.22), "WoodDark")
    if lod < 2:
        d.bx((0, 3.08, zf + 0.112), (W, 0.14, 0.014), "~carveS")
        for i in range((13, 7)[lod]):
            x = -W / 2 + 0.3 + i * (W - 0.6) / ((13, 7)[lod] - 1)
            d.beam((x, 3.42, zb), (x, 3.22, zf + 0.7), 0.09, 0.11, "WoodMid")
    roof(d, W, D_, 3.52, 0.8, "Terracotta")
    # труба
    d.bx((W / 2 - 1.2, 4.2, zb + 0.5), (0.7, 1.4, 0.6), "SunBrick")
    d.bx((W / 2 - 1.2, 4.95, zb + 0.5), (0.86, 0.12, 0.76), "ClayDark")
    # вывеска
    d.bx((0, 3.98, zf + 0.75), (4.4, 0.72, 0.08), "WoodDark")
    d.bx((0, 3.98, zf + 0.8), (4.24, 0.58, 0.02), "Terracotta")
    if lod < 2:
        d.bx((0, 3.98, zf + 0.813), (4.04, 0.46, 0.01), "Cream")
        TX.put(d.face, "NONVOYXONA", (0, 3.98, zf + 0.822), 0.27, 3.7, d.k("DoppiBlack"))
        for s in (-1, 1):
            non(d, (s * 2.55, 3.98, zf + 0.8), 0.3, (0, 0, 1))
    # два прилавка с витринами, между ними проход
    for s in (-1, 1):
        xc = s * 3.3
        d.bx((xc, 0.45, 1.75), (3.6, 0.72, 0.66), "WoodMid")
        d.bx((xc, 0.83, 1.75), (3.76, 0.06, 0.8), "WoodLight")
        if lod < 2:
            for k in range(4):
                d.bx((xc - 1.35 + k * 0.9, 0.45, 2.085), (0.74, 0.52, 0.02), "~carveS")
        rack(d, xc - 1.75, xc + 0.35, 0.87, 1.88, 2)
        for k in range(4):
            stack(d, (xc + 0.62 + (k % 2) * 0.36, 0.865, 1.6 + (k // 2) * 0.34), (6, 4, 5, 3)[k], 0.155)
    # стол для теста: шарики, раскатанные лепёшки, скалка, мука
    d.bx((0, 0.8, 0.35), (2.5, 0.07, 0.8), "WoodLight")
    for x in (-1.1, 1.1):
        for z in (0.05, 0.65):
            d.bx((x, 0.43, z), (0.08, 0.68, 0.08), "WoodDark")
    if lod < 2:
        d.bx((0, 0.838, 0.35), (2.3, 0.004, 0.66), "ClothWhite")
        for i in range((12, 6)[lod]):
            d.sp((-1.0 + (i % 4) * 0.19, 0.87, 0.12 + (i // 4) * 0.2), 0.075, "Cream", segs=10, rings=6, sc=(1, 0.7, 1))
        for i in range(3):
            d.cyl_y((0.05 + i * 0.34, 0.841, 0.3 + 0.1 * (i % 2)), 0.14, 0.018, 16, "Cream")
        d.tb((0.35, 0.87, 0.62), (0.85, 0.87, 0.58), 0.028, 8, "WoodMid")
    for x, z in ((-1.9, 0.55), (-2.35, 0.1), (-1.85, 0.0)):
        sack(d, (x, 0.1, z), 0.95, "ClothWhite")
    # дрова у левой стены
    for i in range((15, 8, 4)[lod]):
        r_, q = i // 5, i % 5
        d.tb((-W / 2 + 0.42 + q * 0.16 + 0.08 * (r_ % 2), 0.18 + r_ * 0.14, 0.2), (-W / 2 + 0.42 + q * 0.16 + 0.08 * (r_ % 2), 0.18 + r_ * 0.14, 1.0), 0.075, 7, ("WoodMid", "BarkGrey", "WoodDark")[i % 3])


def b_bakery_oven(d):
    """Тандыр в глиняной тумбе: улей лежит горлом к пекарю, внутри жар; на полке — рукавица-енгча и вода."""
    lod = d.lod
    n = d.seg(24)
    W, D_, H = OV_W, OV_D, OV_H
    d.bx((0, 0.16, 0), (W, 0.32, D_), "SunBrick")
    d.bx((0, 0.34 + (H - 0.34) / 2, -0.36), (W - 0.06, H - 0.34, 0.94), "ClayWall")
    d.bx((0, H + 0.03, -0.36), (W + 0.02, 0.07, 1.04), "ClayDark")
    # улей: смотрит вперёд и чуть вверх; тумба сзади, чтобы не закрывала горло
    ax = Vector((0, 0.34, 1)).normalized()
    c = Vector((0, 0.74, 0.42))
    prof = ((-0.5, 0.56), (0.0, 0.54), (0.2, 0.47), (0.34, 0.38), (0.4, 0.36))
    for (t0, r0), (t1, r1) in zip(prof, prof[1:]):
        d.tb(c + ax * t0, c + ax * t1, r0, n, "ClayWall", r1=r1, cap=False)
    d.tb(c + ax * 0.4, c + ax * 0.43, 0.365, n, "Clay", r1=0.29, cap=False)
    # нутро: тёмные стенки, лепёшки на них, угли
    d.tb(c - ax * 0.22, c + ax * 0.43, 0.47, n, "SootDark", r1=0.29, cap=False)
    d.tb(c - ax * 0.22, c - ax * 0.21, 0.47, n, "SootDark")
    if lod < 2:
        U = Vector((1, 0, 0)); V = ax.cross(U)
        # закопчённый венец
        for k in range(10):
            q = PI2 * k / 10
            d.sp(c + ax * 0.415 + (U * math.cos(q) + V * math.sin(q)) * 0.33, 0.035, "ClayDark", segs=6, rings=4)
        d.cyl_y((W / 2 - 0.3, H + 0.065, -0.05), 0.13, 0.16, 12, "Copper", r1=0.16)
        d.cyl_y((W / 2 - 0.3, H + 0.2, -0.05), 0.145, 0.004, 12, "AryqWater")
        d.sp((-W / 2 + 0.34, H + 0.13, -0.05), 0.16, "ClothRed", segs=12, rings=6, sc=(1.1, 0.5, 0.9))
        stack(d, (-W / 2 + 0.34, H + 0.065, -0.45), 4, 0.15)
        stack(d, (W / 2 - 0.42, H + 0.065, -0.45), 5, 0.15)


def b_cookfill_oven(d):
    """Начинка тандыра отдельно: угли и лепёшки на стенках. У печи, где играют в мини-игру, её прячут."""
    lod = d.lod
    ax = Vector((0, 0.34, 1)).normalized()
    c = Vector((0, 0.74, 0.42))
    for i in range((40, 16, 5)[lod]):
        q, k = i * 2.4, math.sqrt(i / 40) * 0.38
        d.bl(c - ax * 0.17 + Vector((math.cos(q) * k, -0.12 + math.sin(q) * k * 0.5, 0)), 0.055, ("Ember", "SootDark", "ClayDark")[i % 3], sub=0, jit=0.3)
    if lod < 2:
        U = Vector((1, 0, 0)); V = ax.cross(U)
        for k in range(7):
            q = 0.5 + k * 0.9
            dr = U * math.cos(q) + V * math.sin(q)
            non(d, c + ax * 0.12 + dr * 0.37, 0.115, -dr + ax * 0.25)


# ===================================================================== ряд еды
def counter(d, x0, x1, z, key="WoodMid", h=0.92):
    w, xc = x1 - x0, (x0 + x1) / 2
    d.bx((xc, 0.1 + (h - 0.16) / 2, z), (w, h - 0.16, 0.6), key)
    d.bx((xc, h - 0.02, z), (w + 0.1, 0.06, 0.74), "WoodLight")
    if d.lod < 2:
        k = max(1, int(w / 0.8))
        for i in range(k):
            d.bx((x0 + (i + 0.5) * w / k, 0.1 + (h - 0.16) / 2, z + 0.305), (w / k - 0.1, h - 0.36, 0.02), "~carveS")
    return h + 0.01


def plate(d, c, r=0.13, food=None):
    x, y, z = c
    n = d.seg(16)
    d.cyl_y((x, y, z), r * 0.6, 0.02, n, "Porcelain", r1=r, cap=False)
    d.cyl_y((x, y + 0.008, z), r * 0.9, 0.003, n, "Porcelain")
    if d.lod == 0:
        d.ring((x, y + 0.02, z), r * 0.96, 0.006, n, "Cobalt", axis="y")
    if food and d.lod < 2:
        for i in range((9, 4)[d.lod]):
            q, k = i * 2.4, math.sqrt(i / 9.0) * r * 0.55
            d.sp((x + math.cos(q) * k, y + 0.03 + 0.02 * (1 - k / r), z + math.sin(q) * k), r * 0.2, food[i % len(food)], segs=7, rings=4, sc=(1, 0.75, 1))


def b_food_plov(d):
    """OSH: казан плова на очаге перед павильоном, ляганы, лепёшки, миски салата."""
    zb, zf = PL.booth(d, "OSH", "TealDeep", "~awnGreen", "MilkWall")
    with d.at((-1.35, 0.1, 0.55)):
        P._hearth(d, 0.62, 0.46)
        P._kazan(d, 0.34, 0.68, None, None)                         # пустой: плов кладёт игра (FineProps), в мини-игре его варят
    y = counter(d, 0.1, 2.5, 1.2)
    for i in range(3):
        plate(d, (0.5 + i * 0.62, y, 1.33), 0.24, ("PlovRice", "Carrot", "PlovRice", "Kazy"))
    for i in range(4):
        plate(d, (0.4 + i * 0.52, y, 1.0), 0.11, ("Tomato", "ClothWhite", "Cucumber"))
    stack(d, (2.3, y, 1.05), 5, 0.14)
    for x in (-0.7, 0.75):
        PL.samovar(d, (x + 1.2, 0.1, -1.0), 0.8) if x > 0 else sack(d, (x - 0.9, 0.1, -1.1), 0.9, fill="PlovRice")


KEBAB = (-2.40, -0.45)   # участок мангала, где играют: его угли и шампуры — отдельной моделью


def _kebabs(d, ok):
    """Угли и шампуры мангала на участке ok(x)."""
    lod = d.lod
    x0, x1, z, y = -2.3, 0.55, 1.0, 0.86
    for i in range((60, 24, 6)[lod]):
        x = d.r.uniform(x0 + 0.08, x1 - 0.08)
        if not ok(x):
            continue
        d.bl((x, y - 0.095, z + d.r.uniform(-0.13, 0.13)), d.r.uniform(0.03, 0.05), ("BulbAmber", "SootDark", "BulbAmber", "CapGrey")[i % 4], sub=0, jit=0.25)
    m = (17, 9, 5)[lod]
    for i in range(m):                                              # шампуры поперёк мангала
        x = x0 + 0.16 + i * (x1 - x0 - 0.32) / (m - 1)
        if not ok(x):
            continue
        d.tb((x, y + 0.095, z - 0.36), (x, y + 0.095, z + 0.42), 0.005, 4, "Silver")
        if lod == 2:
            d.bx((x, y + 0.1, z), (0.05, 0.05, 0.34), "Kazy")
            continue
        for k in range(6):
            fat = k % 3 == 2
            d.sp((x, y + 0.1, z - 0.15 + k * 0.058), 0.032, "Cream" if fat else ("Kazy", "NonCrust")[(i + k) % 2], segs=7, rings=5, sc=(1, 0.9, 0.7 if fat else 1.05), jit=0.08)


def b_cookfill_kebab(d):
    _kebabs(d, lambda x: KEBAB[0] < x < KEBAB[1])


def b_food_shashlik(d):
    """SHASHLIK: длинный мангал с углями и шампурами, лук, лепёшки, веер."""
    lod = d.lod
    zb, zf = PL.booth(d, "SHASHLIK", "Bordo", "~awnRed", "ClayWall")
    x0, x1, z, y = -2.3, 0.55, 1.0, 0.86
    d.bx(((x0 + x1) / 2, y - 0.14, z), (x1 - x0, 0.04, 0.34), "CastIron")
    for s in (-1, 1):
        d.obox(((x0 + x1) / 2, y - 0.03, z + s * 0.19), (((x1 - x0) / 2, 0, 0), (0, 0.11, s * 0.02), (0, 0, 0.012)), "CastIron")
        d.bx(((x0 if s < 0 else x1), y - 0.03, z), (0.024, 0.22, 0.4), "CastIron")
    for x in (x0 + 0.12, x1 - 0.12):
        for s in (-1, 1):
            d.tb((x, 0.1, z + s * 0.2), (x, y - 0.12, z + s * 0.15), 0.02, 6, "CastIron")
    _kebabs(d, lambda x: not KEBAB[0] < x < KEBAB[1])
    yc = counter(d, 1.0, 2.55, 1.15)
    stack(d, (1.3, yc, 1.0), 5, 0.14); stack(d, (1.62, yc, 1.05), 3, 0.14)
    plate(d, (2.05, yc, 1.2), 0.2, ("ClothWhite", "RosePink", "ClothWhite"))
    plate(d, (2.35, yc, 0.95), 0.13, ("Kazy", "Cream"))
    d.bx((-0.9, 0.5, -0.9), (2.2, 0.8, 0.5), "WoodMid")
    for i in range((10, 5, 0)[lod]):
        d.sp((-1.8 + i * 0.2, 0.95, -0.9 + 0.08 * (i % 2)), 0.06, ("Cream", "Tomato")[i % 2], segs=9, rings=6)


def b_food_somsa(d):
    """SOMSA: тандыр-улей, горки треугольной самсы на подносах."""
    lod = d.lod
    zb, zf = PL.booth(d, "SOMSA", "Terracotta", "~awnPink", "MilkWall")
    n = d.seg(22)
    c = Vector((-1.4, 0.1, 0.35))
    d.bx(c + Vector((0, 0.2, 0)), (1.6, 0.4, 1.5), "SunBrick")
    for (y0, r0), (y1, r1) in zip(((0.4, 0.68), (0.62, 0.68), (0.88, 0.55), (1.04, 0.38)), ((0.62, 0.68), (0.88, 0.55), (1.04, 0.38), (1.1, 0.4))):
        d.tb(c + Vector((0, y0, 0)), c + Vector((0, y1, 0)), r0, n, "ClayWall", r1=r1, cap=False)
    d.tb(c + Vector((0, 1.1, 0)), c + Vector((0, 0.6, 0)), 0.34, n, "SootDark", r1=0.5, cap=False)
    d.cyl_y(c + Vector((0, 0.62, 0)), 0.5, 0.01, n, "BulbAmber")

    def somsa(x, y, z, yaw, s=0.075):
        with d.at((x, y, z), yaw):
            b = [Vector((s * 1.15 * math.sin(q), 0, s * 1.15 * math.cos(q))) for q in (0, PI2 / 3, 2 * PI2 / 3)]
            t = [v * 0.62 + Vector((0, s * 0.62, 0)) for v in b]
            for i in range(3):
                j = (i + 1) % 3
                d.face([b[i], b[j], t[j], t[i]], d.k("SamsaCrust"), out=(b[i] + b[j]))
            d.face(t, d.k("NonCrust"), out=(0, 1, 0))
            if d.lod == 0:
                for i in range(4):
                    d.bx((d.r.uniform(-0.02, 0.02), s * 0.63, d.r.uniform(-0.02, 0.02)), (0.006, 0.003, 0.006), "Seeds" if i % 2 else "DoppiBlack")
    y = counter(d, -0.35, 2.5, 1.2)
    for t in range(3):
        x = 0.1 + t * 0.92
        d.cyl_y((x, y, 1.2), 0.34, 0.025, d.seg(20), "Copper", r1=0.38)
        for lay, (cnt, rr) in enumerate(((9, 0.25), (6, 0.15), (1, 0.0))):
            if lod == 2 and lay:
                break
            for i in range(cnt if lod < 2 else 5):
                q = PI2 * i / max(1, cnt) + lay
                somsa(x + math.cos(q) * rr, y + 0.025 + lay * 0.05, 1.2 + math.sin(q) * rr, math.degrees(q) * -1 + 40 * i)
    PL.bowl(d, (2.42, y, 0.98), 0.09, "Cobalt", "Tomato")
    for x in (0.6, 1.3, 2.0):
        sack(d, (x, 0.1, -1.0), 0.85, "ClothWhite")


def b_food_lagmon(d):
    """LAG'MON: два котла с паром, мотки тянутой лапши на жерди, стопки кос, чайник."""
    lod = d.lod
    zb, zf = PL.booth(d, "LAG'MON", "Cobalt", "~awnBlue", "ClayWall")
    for x, soup in ((-2.0, "Tomato"), (-0.75, "SpiceYellow")):
        with d.at((x, 0.1, 0.6)):
            P._hearth(d, 0.5, 0.42)
            P._kazan(d, 0.32, 0.54, soup, ("PepperRed", "Carrot", "PepperYellow", "Cucumber", "Kazy"))
    d.tb((-0.1, 2.05, 1.45), (2.6, 2.05, 1.45), 0.025, 8, "WoodMid")
    for i in range((9, 5, 3)[lod]):                                 # мотки лапши
        x = 0.15 + i * 2.2 / ((9, 5, 3)[lod] - 1)
        for k in range((7, 3, 1)[lod]):
            z = 1.40 + k * 0.016
            d.tb((x - 0.045 + 0.015 * k, 2.06, z), (x - 0.05 + 0.016 * k, 1.5 + 0.02 * (k % 3), z), (0.008, 0.016, 0.05)[lod], (5, 4, 4)[lod], "Cream")
    y = counter(d, 0.2, 2.5, 1.15)
    for i in range(3):
        for k in range((6, 4, 2)[lod]):
            PL.bowl(d, (0.5 + i * 0.3, y + k * 0.035, 1.0), 0.11, ("Cobalt", "RishtanTurq", "Cobalt")[i], "Porcelain")
    for i in range(3):
        PL.bowl(d, (1.45 + i * 0.34, y, 1.28), 0.13, "RishtanTurq", ("Tomato", "SpiceYellow", "Tomato")[i])
    PL.teapot(d, (2.35, y, 0.95), 0.1, "Cobalt")
    PL.teapot(d, (2.05, y, 0.95), 0.1, "Porcelain")


def b_food_table(d):
    """Общий стол 3.2 м с клеёнкой и двумя лавками (сиденье 0.45): чай, лепёшки, тарелки."""
    lod = d.lod
    d.bx((0, 0.73, 0), (3.2, 0.05, 0.9), "WoodMid")
    d.bx((0, 0.758, 0), (3.24, 0.012, 0.94), "~q4")
    for s in (-1, 1):
        d.obox((0, 0.66, s * 0.472), ((1.62, 0, 0), (0, 0.1, 0), (0, 0, 0.004)), "~q4")
        d.bx((s * 1.3, 0.36, 0), (0.1, 0.7, 0.66), "WoodDark")
        d.bx((0, 0.425, s * 0.84), (3.1, 0.05, 0.34), "WoodLight")
        for x in (-1.3, 1.3):
            d.bx((x, 0.2, s * 0.84), (0.08, 0.4, 0.28), "WoodDark")
    y = 0.766
    foods = (("PlovRice", "Carrot", "PlovRice", "Kazy"), ("Kazy", "Cream", "NonCrust"), ("SamsaCrust", "NonCrust"), ("Tomato", "ClothWhite", "Cucumber"))
    for i in range(4):
        for s in (-1, 1):
            plate(d, (-1.2 + i * 0.8, y, s * 0.27), 0.125, foods[(i + (s > 0)) % 4] if (i * 3 + s) % 4 else None)
            if lod < 2:
                PL.bowl(d, (-0.98 + i * 0.8, y, s * 0.16), 0.045, "Cobalt" if i % 2 else "Porcelain", "Honey")
    for x in (-0.8, 0.8):
        PL.teapot(d, (x, y, 0.0), 0.085, "Cobalt" if x < 0 else "Porcelain")
        stack(d, (x + 0.42, y, 0.0), 2, 0.13)


# ===================================================================== малый купол
def b_small_dome(d):
    """Торговый павильон под бирюзовым ребристым куполом: восемь арок, изразцовый барабан, золотой шпиль, кольцо прилавков."""
    lod = d.lod
    R, y_top, y_drum = SD_R, 4.3, 5.2
    ang = [math.radians(22.5 + 45 * i) for i in range(8)]
    C = [Vector((R * math.sin(a), 0, R * math.cos(a))) for a in ang]
    n8 = [Vector((math.sin(math.radians(45 * (i + 1))), 0, math.cos(math.radians(45 * (i + 1))))) for i in range(8)]
    d.cyl_y((0, 0, 0), R + 0.75, 0.1, 32 if lod == 0 else 16, "Travertine")
    d.cyl_y((0, 0.1, 0), R + 0.35, 0.02, 32 if lod == 0 else 16, "SunBrick")
    for i in range(8):
        p = C[i]
        yaw = math.degrees(ang[i])
        with d.at((p.x, 0, p.z), yaw):
            d.bx((0, 0.4, 0), (0.86, 0.8, 0.7), "Travertine")
            d.bx((0, y_top / 2 + 0.3, 0), (0.62, y_top - 0.6, 0.5), "SunBrick")
            if lod < 2:
                d.bx((0, 2.35, 0.262), (0.4, 2.6, 0.02), "~majol")
                d.bx((0, 0.83, 0), (0.74, 0.08, 0.6), "Cream")
        # арка между столбами i и i+1
        q = C[(i + 1) % 8]
        m, half = (p + q) / 2, (q - p).length / 2
        e, N = (q - p).normalized(), n8[i]
        w = half - 0.28
        k = (9, 5, 3)[lod]
        arc = P.two_center_arch(w, 0.5, 2.5, k, 0.72)
        th = 0.2
        for (xa, ya), (xb, yb) in zip(arc, arc[1:]):
            for s in (1, -1):
                o = N * (th * s)
                d.face([m + e * xa + o + Vector((0, ya, 0)), m + e * xb + o + Vector((0, yb, 0)), m + e * xb + o + Vector((0, y_top, 0)), m + e * xa + o + Vector((0, y_top, 0))], d.k("TealDeep" if s > 0 else "Cream"), out=N * s)
            d.face([m + e * xa + N * th + Vector((0, ya, 0)), m + e * xb + N * th + Vector((0, yb, 0)), m + e * xb - N * th + Vector((0, yb, 0)), m + e * xa - N * th + Vector((0, ya, 0))], d.k("Cream"), out=(0, -1, 0))
            if lod == 0:
                d.beam(m + e * xa + N * 0.215 + Vector((0, ya + 0.05, 0)), m + e * xb + N * 0.215 + Vector((0, yb + 0.05, 0)), 0.04, 0.1, "Gold", up=N)
        if lod < 2:                                                # гирих-звёзды в пазухах
            with d.at((m.x, 0, m.z), 45.0 * (i + 1)):
                for s in (-1, 1):
                    PL.star8(d, (s * w * 0.74, 3.86, 0.206), 0.2, "Gold")
    n = (32, 16, 8)[lod]
    def ring(y, r1, h, key, r0=R * 0.96):
        """Кольцо, а не диск: диск закрывал бы роспись плоским потолком."""
        for i in range(n):
            a, b = PI2 * i / n, PI2 * (i + 1) / n
            c = Vector((math.sin((a + b) / 2), 0, math.cos((a + b) / 2)))
            P_ = lambda q, r, yy: Vector((r * math.sin(q), yy, r * math.cos(q)))
            d.face([P_(a, r1, y), P_(b, r1, y), P_(b, r1, y + h), P_(a, r1, y + h)], d.k(key), out=c)
            d.face([P_(a, r0, y), P_(b, r0, y), P_(b, r0, y + h), P_(a, r0, y + h)], d.k("Cream"), out=-c)
            for yy, o in ((y, -1), (y + h, 1)):
                d.face([P_(a, r0, yy), P_(b, r0, yy), P_(b, r1, yy), P_(a, r1, yy)], d.k(key), out=(0, o, 0))
    ring(y_top, R + 0.32, 0.16, "Travertine")
    ring(y_top + 0.16, R + 0.02, y_drum - y_top - 0.16, "CobaltMaj")
    if lod < 2:
        for i in range(n):
            q = math.degrees(PI2 * (i + 0.5) / n)
            with d.at((0, 0, 0), q):
                d.bx((0, (y_top + y_drum) / 2 + 0.08, (R + 0.02) * math.cos(math.pi / n) + 0.02), (0.6 if lod == 0 else 1.2, 0.5, 0.03), "~majol")
    ring(y_drum, R + 0.22, 0.12, "Gold")
    # купол: рёбра-гофры
    ribs, sub, rows = 24, (4, 2, 1)[lod], (12, 7, 4)[lod]
    y0, H = y_drum + 0.12, 4.0

    def pt(i, j):
        t = j / rows
        r = R * (1.02 * math.cos(t * math.pi / 2) ** 0.82 if t < 1 else 0.0)
        a = PI2 * i / (ribs * sub)
        r *= 1 + 0.035 * abs(math.sin(ribs * a / 2)) * (1 - t * 0.6)
        return Vector((r * math.sin(a), y0 + H * math.sin(t * math.pi / 2), r * math.cos(a)))
    for j in range(rows):
        for i in range(ribs * sub):
            f = [pt(i, j), pt(i + 1, j), pt(i + 1, j + 1), pt(i, j + 1)]
            if j == rows - 1:
                f = f[:3]
            mid = sum(f, Vector()) / len(f)
            rib = i // sub
            key = "Turquoise" if rib % 2 else "RishtanTurq"
            if lod < 2 and j in (1, 2) and rib % 2 == 0:
                key = "Cobalt"
            d.face(f, d.k(key), out=mid - Vector((0, y0 - 1, 0)))
    # изнанка купола — расписной шатёр: бирюзовые и кремовые клинья, золотые рёбра, пояс майолики, звезда в зените
    def inner(q, t):
        r = R * 0.97 * math.cos(t * math.pi / 2) ** 0.8 if t < 1 else 0.0
        return Vector((r * math.sin(q), y_top + 0.05 + 4.2 * math.sin(t * math.pi / 2), r * math.cos(q)))
    J = (6, 4, 2)[lod]
    for i in range(16):
        a, b = PI2 * i / 16, PI2 * (i + 1) / 16
        for j in range(J):
            f = [inner(a, j / J), inner(b, j / J), inner(b, (j + 1) / J), inner(a, (j + 1) / J)][:3 if j == J - 1 else 4]
            d.face(f, d.k("Cobalt" if j == 1 and lod < 2 else ("Cream", "Turquoise")[i % 2]), out=Vector((0, y_top - 1, 0)) - sum(f, Vector()) / len(f))
            if lod == 0:
                d.beam(inner(a, j / J) * 0.995, inner(a, (j + 1) / J) * 0.995, 0.06, 0.05, "Gold")
    d.cyl_y((0, y_top + 4.0, 0), 0.5, 0.12, 12, "Gold")
    yt = y0 + H
    d.cyl_y((0, yt - 0.05, 0), 0.34, 0.16, 12, "Gold", r1=0.16)
    d.sp((0, yt + 0.32, 0), 0.24, "Gold", segs=12, rings=8)
    d.sp((0, yt + 0.72, 0), 0.15, "Gold", segs=10, rings=6)
    d.tb((0, yt + 0.8, 0), (0, yt + 1.5, 0), 0.06, 8, "Gold", r1=0.008)
    # кольцо прилавков: четыре дуги, горки сухофруктов на подносах
    goods = ("Kuraga", "Raisin", "Almond", "Walnut", "RaisinGold", "Pistachio", "Date", "Hazelnut", "Navvot", "Kurt", "Kuraga", "Almond")
    for s in range(4):
        with d.at((0, 0.12, 0), 45 + 90 * s):
            d.bx((0, 0.4, 2.3), (2.5, 0.78, 0.8), "WoodMid")
            d.bx((0, 0.82, 2.3), (2.64, 0.06, 0.94), "WoodLight")
            if lod < 2:
                for x in (-0.8, 0, 0.8):
                    d.bx((x, 0.4, 2.705), (0.68, 0.56, 0.02), "~carveS")
            for i in range(6):
                x, z, g = -0.84 + (i % 3) * 0.84, 2.1 + (i // 3) * 0.42, goods[(i + s * 3) % 12]
                d.cyl_y((x, 0.85, z), 0.17, 0.05, d.seg(14), "Copper", r1=0.2)
                heap(d, (x, 0.9, z), 0.18, 0.15, g)


def heap(d, c, r, h, key):
    """Горка россыпью: гладкий холмик и отдельные плоды сверху."""
    x, y, z = c
    d.sp((x, y, z), r, key, segs=d.seg(14), rings=(7, 5, 4)[d.lod], sc=(1, h / r, 1), floor=y)
    for i in range((22, 7, 0)[d.lod]):
        q, k = i * 2.4, math.sqrt((i + 0.5) / 22 if d.lod == 0 else (i + 0.5) / 7) * 0.92
        d.sp((x + math.cos(q) * k * r, y + h * math.sqrt(1 - k * k) + 0.004, z + math.sin(q) * k * r), 0.026, key, segs=6, rings=4, sc=(1.25, 0.8, 1), jit=0.12)


ASSETS = {
    "Bakery": (b_bakery, 3, "bakery"), "Bakery_Oven": (b_bakery_oven, 3, "bakery"),
    "Food_Plov": (b_food_plov, 3, "food"), "Food_Shashlik": (b_food_shashlik, 3, "food"), "Food_Somsa": (b_food_somsa, 3, "food"), "Food_Lagmon": (b_food_lagmon, 3, "food"),
    "CookFill_Oven": (b_cookfill_oven, 3, "bakery"), "CookFill_Kebab": (b_cookfill_kebab, 3, "food"),
    "Food_Table": (b_food_table, 3, "food"), "Small_Dome": (b_small_dome, 3, "dome"),
}
LAYOUTS = {
    "bakery": ([("Bakery", 0, 0, 0)] + [("Bakery_Oven", x, -1.45, 0, 0.1) for x in (-3.9, -1.3, 1.3, 3.9)], ((2.0, 2.4, 12.5), (0.0, 1.7, 0.0)), 30, 24.0),
    "oven": ([("Bakery_Oven", 0, 0, 0)], ((0.9, 1.7, 3.6), (0.0, 0.75, 0.0)), 34, 8.0),
    "food1": ([("Food_Plov", -3.3, 0, 0), ("Food_Shashlik", 3.3, 0, 0), ("Food_Table", 0, 3.4, 0)], ((0.8, 2.6, 10.5), (0.0, 1.3, 0.0)), 28, 24.0),
    "food2": ([("Food_Somsa", -3.3, 0, 0), ("Food_Lagmon", 3.3, 0, 0)], ((0.5, 2.3, 9.5), (0.0, 1.4, 0.0)), 27, 24.0),
    "dome": ([("Small_Dome", 0, 0, 0)], ((7.0, 3.4, 22.0), (0.0, 4.6, 0.0)), 28, 40.0),
}


def _hook():
    P.ASSETS, P.LAYOUTS, P.RENDER_SUB, P.build = ASSETS, LAYOUTS, "food", build
    P.HANGING = set()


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
