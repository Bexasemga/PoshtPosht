"""16 типов торговых столов зала Чорсу с товаром (2026-12-20, переписано: прилавки больше не пустые).
Ширина 3.0 м, глубина 1.1 м, pivot — центр передней кромки на полу, лицо к +Z. LOD0 несёт весь товар, LOD1 — основа и рама
(дальние ряды). Типы: Meat, Butcher, Sausage, Poultry, Fish, MilkFridge, DairyChest, Cheese, Churns, Eggs, Honey, NonRack,
Freezer, Island, Kebab, Tubs.
Общая рама (стойки, балки, подвесные лампы, гирлянда флажков, вывеска цвета товара) нужна, чтобы каждый стол цеплял взгляд.
Ключи палитры регистрируются на лету (key()), материалы создаёт finish_textured.
"""
import math
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))

import generate_arch as AR  # noqa: E402
import generate_chorsu as G  # noqa: E402
import posht_text as TX  # noqa: E402
import generate_hall as H  # noqa: E402

D = 1.1
TOP = 0.89                                    # верх мраморной столешницы
_K = []


def key(name):
    if name not in _K:
        _K.append(name)
    return _K.index(name)


class C:
    """Обёртка над MB: короткие методы с ключами палитры по имени."""

    def __init__(self, f=True):
        self.m = G.MB()
        self.f = f

    def box(self, c, s, k, yaw=0.0):
        self.m.box(c, s, key(k), yaw)

    def cyl(self, c, r, h, segs, k, top=None, cap=True):
        self.m.cyl(c, r, h, segs, key(k), top_radius=top, cap=cap)

    def two(self, pts, k, out):
        self.m.face(pts, key(k), out=out)
        self.m.face(pts[::-1], key(k), out=(-out[0], -out[1], -out[2]))


def base(c, w, h=0.84, top=True):
    c.box((0, h / 2 - 0.02, -D / 2), (w, h - 0.04, D), "Porcelain")
    c.box((0, h * 0.7, 0.006), (w - 0.1, 0.1, 0.012), "Turquoise")
    if top:
        c.box((0, h + 0.02, -D / 2 + 0.03), (w + 0.12, 0.06, D + 0.16), "Stone")
        c.box((0, h + 0.02, 0.1), (w + 0.12, 0.04, 0.025), "Silver")


def backwall(c, w, hgt=1.9):
    c.box((0, hgt / 2 + 0.05, -D - 0.04), (w, hgt, 0.07), "Porcelain")
    c.box((0, 0.93, -D), (w, 0.04, 0.02), "Turquoise")


def frame(c, w, hgt, accent, bunting=True, lamps=2):
    """Рама над столом: задние стойки, боковые балки, передняя перекладина, гирлянда флажков, подвесные лампы, вывеска."""
    for sx in (-w / 2, w / 2):
        c.cyl((sx, 0, -D), 0.045, hgt, 6, "Metal")
        c.box((sx, hgt - 0.03, -D / 2), (0.05, 0.05, D + 0.1), "Metal")
    c.box((0, hgt - 0.03, -D), (w, 0.06, 0.06), "Metal")
    c.box((0, hgt - 0.03, 0.06), (w, 0.05, 0.05), "Metal")
    c.box((0, hgt - 0.2, -D + 0.04), (w * 0.62, 0.28, 0.04), accent)
    c.box((0, hgt - 0.055, -D + 0.065), (w * 0.62 + 0.06, 0.02, 0.01), "Gold")
    if c.f:
        dark = accent in ("Honey", "ClothYellow", "NonCrust", "Orange", "Kazy")
        TX.put(c.m.face, TX.STALLS.get(c.label, ""), (0, hgt - 0.2, -D + 0.066), 0.15, w * 0.55, key("DoppiBlack" if dark else "ClothWhite"))
        TX.put(c.m.face, TX.STALLS.get(c.label, ""), (0, hgt - 0.2, -D + 0.013), 0.15, w * 0.55, key("DoppiBlack" if dark else "ClothWhite"), side=-1)   # и с прохода за прилавком
    c.box((0, hgt - 0.34, -D + 0.065), (w * 0.62 + 0.06, 0.03, 0.01), "Gold")
    if not c.f:
        return
    if bunting:
        cols = ("ClothRed", "ClothYellow", "Turquoise", "ClothBlue", "ClothGreen", "AdrasPink")
        n = int(w / 0.27)
        for i in range(n):
            x = -w / 2 + 0.2 + i * (w - 0.4) / (n - 1)
            y = hgt - 0.06 - 0.12 * (1 - (2 * x / w) ** 2)
            c.two([(x - 0.065, y, 0.06), (x + 0.065, y, 0.06), (x, y - 0.15, 0.06)], cols[i % len(cols)], (0, 0, 1))
    for i in range(lamps):
        x = (i - (lamps - 1) / 2) * w * 0.5
        c.box((x, hgt - 0.28, -0.35), (0.012, 0.42, 0.012), "Metal")
        c.cyl((x, hgt - 0.52, -0.35), 0.15, 0.1, 8, "Metal", top=0.04)
        c.cyl((x, hgt - 0.56, -0.35), 0.06, 0.06, 6, "BulbAmber")


def hook_rail(c, w, y, z, step, drop=0.3):
    c.box((0, y, z), (w - 0.1, 0.045, 0.045), "Metal")
    x = -w / 2 + 0.3
    while x < w / 2 - 0.2:
        c.box((x, y - drop / 2, z), (0.03, drop, 0.03), "Metal")
        c.box((x, y - drop, z + 0.04), (0.03, 0.03, 0.1), "Metal")
        x += step


# ------------------------------------------------------------------ товары
def carcass(c, x, ytop, z, s=1.0):
    """Подвешенная туша барана: гладкий торс с талией, рёбра, полоса жира, окорока и ножки."""
    h = 0.78 * s
    n = 10 if c.f else 6
    prof = ((0.0, 0.055), (0.1, 0.105), (0.32, 0.135), (0.55, 0.105), (0.74, 0.125), (0.9, 0.085), (1.0, 0.03))
    for (t0, r0), (t1, r1) in zip(prof, prof[1:]):
        c.cyl((x, ytop - h + t0 * h, z), r0 * s, (t1 - t0) * h, n, "MeatRed" if 0.05 < t0 < 0.7 else "MeatPink", top=r1 * s, cap=t0 == 0.0)
    if c.f:
        for k in range(5):                                           # рёбра
            y = ytop - h * (0.92 - 0.1 * k)
            r = (0.1, 0.118, 0.136, 0.132, 0.12)[k] * s
            for a in (-55, -28, 28, 55):
                q = math.radians(a)
                c.box((x + math.sin(q) * r, y, z + math.cos(q) * r), (0.05 * s, 0.009, 0.008), "MeatFat", a)
        c.box((x, ytop - h * 0.55, z + 0.112 * s), (0.02 * s, h * 0.7, 0.03), "MeatFat")
    for sx in (-1, 1):
        c.cyl((x + sx * 0.055 * s, ytop - 0.24 * s, z), 0.062 * s, 0.16 * s, n - 2, "MeatPink", top=0.028 * s)
        c.cyl((x + sx * 0.055 * s, ytop - 0.09 * s, z), 0.02 * s, 0.12 * s, 5, "MeatFat", top=0.016 * s)


def cut(c, x, y, z, k="Bordo", yaw=0.0, s=(0.14, 0.05, 0.1)):
    """Ломоть: неровный овал с кромкой жира и косточкой."""
    q0 = x * 37.0 + z * 53.0 + math.radians(yaw)
    n, h = 9, s[1] * 0.8

    def loop(f, yy):
        out = []
        for i in range(n):
            a = 2 * math.pi * i / n
            r = f * (1 + 0.16 * math.sin(2 * a + q0) + 0.07 * math.sin(3 * a + q0 * 2))
            u, v = math.cos(a) * s[0] * 0.56 * r, math.sin(a) * s[2] * 0.6 * r
            out.append((x + u * math.cos(q0) - v * math.sin(q0), yy, z + u * math.sin(q0) + v * math.cos(q0)))
        return out
    rings = (loop(0.94, y), loop(1.04, y + h * 0.5), loop(0.95, y + h), loop(0.8, y + h * 1.08))
    for a, b, kk in zip(rings, rings[1:], (k, "MeatFat", "MeatFat")):
        for i in range(n):
            j = (i + 1) % n
            c.m.face([a[i], a[j], b[j], b[i]], key(kk), out=((a[i][0] + a[j][0]) / 2 - x, 0.02, (a[i][2] + a[j][2]) / 2 - z))
    c.m.face(rings[-1], key(k), out=(0, 1, 0))
    c.cyl((x + s[0] * 0.16 * math.cos(q0), y + h * 1.08, z + s[0] * 0.16 * math.sin(q0)), 0.014, 0.005, 6, "MeatFat")


def tray(c, x, z, w, d, k="Silver"):
    c.box((x, TOP + 0.02, z), (w, 0.04, d), k)


def bottle(c, x, y, z, body="Cream", cap="Turquoise", s=1.0):
    c.cyl((x, y, z), 0.036 * s, 0.2 * s, 5, body, top=0.022 * s)
    c.cyl((x, y + 0.2 * s, z), 0.022 * s, 0.03 * s, 4, cap, top=0.02 * s)


def cup(c, x, y, z, lid="ClothBlue"):
    c.cyl((x, y, z), 0.045, 0.07, 6, "Cream", top=0.038)
    c.cyl((x, y + 0.07, z), 0.046, 0.012, 6, lid)


def wheel(c, x, y, z, r, h, k):
    c.cyl((x, y, z), r, h, 9, k)
    c.cyl((x, y + h * 0.9, z), r * 0.98, h * 0.12, 9, "Cream")


def mound(c, x, y, z, r, h, k, segs=7):
    c.cyl((x, y, z), r, h, segs, k, top=r * 0.35)


def fish(c, x, y, z, yaw=0.0, k="Silver"):
    c.box((x, y + 0.025, z), (0.34, 0.05, 0.1), k, yaw)
    c.box((x, y + 0.052, z), (0.3, 0.012, 0.07), "SpruceBlue", yaw)
    a = math.radians(yaw)
    c.box((x + math.cos(a) * 0.2, y + 0.022, z - math.sin(a) * 0.2), (0.07, 0.03, 0.09), k, yaw + 20)


def loaf(c, x, y, z):
    c.cyl((x, y, z), 0.17, 0.045, 7, "NonCrust")
    c.cyl((x, y + 0.045, z), 0.07, 0.008, 5, "NonCenter")


def jar(c, x, y, z, k="Honey", lid="ClothRed"):
    c.cyl((x, y, z), 0.07, 0.17, 6, k)
    c.cyl((x, y + 0.17, z), 0.072, 0.025, 6, lid)


def egg(c, x, y, z):
    c.cyl((x, y, z), 0.026, 0.06, 5, "Cream", top=0.016)


# ------------------------------------------------------------------ типы
def meat(c, w):
    base(c, w)
    backwall(c, w, 1.2)
    frame(c, w, 2.4, "ClothRed")
    hook_rail(c, w, 2.1, -D + 0.2, 0.42)
    if c.f:
        for i in range(6):
            carcass(c, -w / 2 + 0.3 + i * 0.5, 2.1, -D + 0.2, 0.95 + 0.08 * (i % 3))
        for i in range(3):
            tray(c, -w / 2 + 0.55 + i * 0.95, -0.55, 0.8, 0.6)
            for j in range(3):
                cut(c, -w / 2 + 0.3 + i * 0.95 + j * 0.25, TOP + 0.04, -0.45 - (j % 2) * 0.2,
                    k=("Bordo", "MeatRed", "MeatPink")[(i + j) % 3])
        c.cyl((w / 2 - 0.3, TOP, -0.7), 0.2, 0.25, 9, "WoodMid")
        c.box((w / 2 - 0.3, TOP + 0.3, -0.7), (0.2, 0.12, 0.015), "Silver", 20)
        c.box((0, TOP + 0.05, -0.12), (0.8, 0.1, 0.05), "Metal")


def butcher(c, w):
    base(c, w)
    backwall(c, w, 1.2)
    frame(c, w, 2.4, "Bordo")
    hook_rail(c, w, 2.15, -D + 0.2, 0.7, drop=0.4)
    if not c.f:
        return
    for x in (-0.9, 0.0, 0.9):
        carcass(c, x, 2.15, -D + 0.2, 1.4)
    for x in (-w / 4, w / 4):
        c.cyl((x, TOP, -0.55), 0.3, 0.38, 10, "WoodMid")
        c.cyl((x, TOP + 0.38, -0.55), 0.29, 0.015, 10, "WoodLight")
    for j in range(5):
        cut(c, -w / 4 - 0.12 + (j % 3) * 0.1, TOP + 0.4, -0.55 + (j // 3) * 0.12, k=("Bordo", "MeatRed")[j % 2])
    for j in range(4):
        cut(c, w / 4 - 0.12 + (j % 2) * 0.12, TOP + 0.4 + (j // 2) * 0.06, -0.55, k=("MeatPink", "Bordo")[j % 2])
    c.box((0, 1.62, -D + 0.02), (w * 0.5, 0.4, 0.03), "WoodLight")
    for j in range(6):
        c.box((-0.55 + j * 0.22, 1.64, -D + 0.04), (0.035, 0.3, 0.01), "Silver")
    for j in range(4):
        c.cyl((-w / 2 + 0.2 + j * 0.2, 1.82, -0.28), 0.03, 0.09, 7, ("Bordo", "MeatRed")[j % 2], top=0.05)
        c.cyl((-w / 2 + 0.2 + j * 0.2, 1.91, -0.28), 0.05, 0.08, 7, "MeatPink", top=0.02)


def sausage(c, w):
    base(c, w)
    backwall(c, w, 1.6)
    frame(c, w, 2.4, "Kazy")
    if not c.f:
        return
    for y, z, ln, k in ((2.2, -D + 0.12, 0.42, "Kazy"), (1.9, -D + 0.3, 0.36, "Leather"), (2.2, -0.2, 0.3, "Kazy")):
        c.box((0, y, z), (w - 0.1, 0.035, 0.035), "Metal")
        x = -w / 2 + 0.25
        while x < w / 2 - 0.15:
            c.cyl((x, y - ln, z), 0.034, ln, 5, k, cap=False)
            x += 0.15
    tray(c, -0.7, -0.55, 0.9, 0.6, "WoodLight")
    for j in range(9):
        c.cyl((-1.0 + j * 0.065, TOP + 0.04, -0.55), 0.04, 0.02, 6, "Kazy" if j % 3 else "Cream", top=0.04)
    for j in range(3):
        c.cyl((0.5 + j * 0.3, TOP, -0.55), 0.11, 0.1, 7, "Rope")
        for q in range(3):
            c.cyl((0.5 + j * 0.3 - 0.05 + q * 0.05, TOP + 0.1, -0.55), 0.03, 0.12, 5, "Kazy")


def poultry(c, w):
    base(c, w)
    backwall(c, w, 1.2)
    frame(c, w, 2.35, "Orange")
    hook_rail(c, w, 2.05, -D + 0.2, 0.45, drop=0.2)
    if not c.f:
        return
    for i in range(6):
        x = -w / 2 + 0.3 + i * 0.5
        c.cyl((x, 2.05 - 0.55, -D + 0.2), 0.09, 0.4, 7, "Sand", top=0.1)
        c.cyl((x, 2.05 - 0.2, -D + 0.2), 0.05, 0.15, 5, "Sand", top=0.04)
        for sx in (-1, 1):
            c.box((x + sx * 0.06, 2.05 - 0.62, -D + 0.2), (0.025, 0.12, 0.025), "Orange")
    tray(c, 0, -0.5, w - 0.4, 0.75)
    for i in range(6):
        for j in range(2):
            x, z = -w / 2 + 0.45 + i * 0.42, -0.32 - j * 0.34
            c.cyl((x, TOP + 0.04, z), 0.1, 0.1, 7, "Sand", top=0.07)
            c.box((x, TOP + 0.045, z + 0.1), (0.02, 0.02, 0.1), "Orange")
    for i in range(2):
        c.cyl((w / 2 - 0.35 - i * 0.4, TOP, -0.9), 0.14, 0.1, 8, "Rope")
        for q in range(4):
            egg(c, w / 2 - 0.4 - i * 0.4 + (q % 2) * 0.06, TOP + 0.1, -0.9 + (q // 2) * 0.06 - 0.03)


def fish_t(c, w):
    base(c, w, top=False)
    cw = w - 0.2
    c.m.face([(-cw / 2, 0.84, 0.0), (cw / 2, 0.84, 0.0), (cw / 2, 1.0, -D + 0.1), (-cw / 2, 1.0, -D + 0.1)], key("Porcelain"), out=(0, 1, 0.1))
    for sx in (-1, 1):
        c.m.face([(sx * cw / 2, 0.84, 0.0), (sx * cw / 2, 1.0, -D + 0.1), (sx * cw / 2, 0.84, -D + 0.1)], key("Silver"), out=(sx, 0, 0))
    c.box((0, 0.86, 0.0), (w + 0.1, 0.05, 0.05), "Silver")
    backwall(c, w, 1.4)
    frame(c, w, 2.3, "MarketBlue")
    if not c.f:
        return
    for r in range(3):
        for k in range(7):
            fish(c, -cw / 2 + 0.3 + k * 0.4, 0.92 + r * 0.045, -0.15 - r * 0.28 + 0.04 * (k % 2), yaw=(k * 23) % 50 - 25,
                 k=("Silver", "Glint", "PigeonGrey")[(k + r) % 3])
    for k in range(10):
        c.box((-cw / 2 + 0.15 + k * 0.28, 0.93, -0.88 + (k % 3) * 0.05), (0.1, 0.04, 0.1), "Glint", k * 12)
    for k in range(4):
        c.cyl((w / 2 - 0.3 + (k % 2) * 0.1, 0.99, -0.85 + (k // 2) * 0.1), 0.045, 0.07, 6, "ClothYellow")


def chiller(c, x0, x1, y0, y1, zf, zb, levels, fill):
    """Открытая холодильная витрина: каркас, полки и товар fill(c, xa, xb, y, z, уровень)."""
    w = x1 - x0
    xc = (x0 + x1) / 2
    c.box((xc, (y0 + y1) / 2, zb - 0.02), (w, y1 - y0, 0.03), "Silver")
    for sx in (x0, x1):
        c.box((sx, (y0 + y1) / 2, (zf + zb) / 2), (0.04, y1 - y0, zf - zb), "Silver")
    c.box((xc, y1, (zf + zb) / 2), (w + 0.04, 0.04, zf - zb + 0.04), "Silver")
    c.box((xc, y1 - 0.06, zf), (w * 0.9, 0.025, 0.02), "LedGlow")
    c.box((xc, y0 + 0.03, zf), (w, 0.06, 0.03), "LedBlue")
    for i in range(levels):
        y = y0 + 0.08 + i * (y1 - y0 - 0.12) / levels
        c.box((xc, y, (zf + zb) / 2), (w - 0.06, 0.02, zf - zb), "Silver")
        if c.f:
            for zr in (zf - 0.2, zb + 0.22):                                              # два ряда в глубину: полка не выглядит пустой
                fill(c, x0 + 0.08, x1 - 0.08, y + 0.01, zr, i)


def milk_fill(c, xa, xb, y, z, lv):
    n = int((xb - xa) / 0.13)
    for i in range(n):
        x = xa + 0.06 + i * 0.13
        if lv % 4 == 0:
            bottle(c, x, y, z, ("Cream", "ClothBlue", "Cream", "ClothGreen")[i % 4], ("Turquoise", "ClothRed", "ClothYellow")[i % 3])
        elif lv % 4 == 1:
            cup(c, x, y, z, ("ClothBlue", "ClothRed", "ClothGreen", "ClothYellow")[i % 4])
        elif lv % 4 == 2:
            c.box((x, y + 0.03, z), (0.08, 0.06, 0.12), ("ClothYellow", "Cream")[i % 2])
        else:
            bottle(c, x, y, z, "Cream", ("ClothYellow", "ClothRed")[i % 2], 0.9)


def milk_fridge(c, w):
    base(c, w)
    backwall(c, w, 1.5)
    frame(c, w, 2.45, "ClothBlue")
    cw = (w - 0.1) / 3
    for i in range(3):
        x0 = -w / 2 + 0.05 + cw * i + 0.03
        chiller(c, x0, x0 + cw - 0.06, 0.93, 1.92, -0.2, -D + 0.1, 3, milk_fill)


def dairy_chest(c, w):
    base(c, w)
    backwall(c, w, 1.2)
    frame(c, w, 2.4, "Turquoise")
    c.box((0, 1.05, -0.55), (w - 0.5, 0.35, 0.78), "Silver")
    c.box((0, 1.1, -0.55), (w - 0.6, 0.3, 0.68), "Porcelain")
    c.box((0, 1.22, -0.19), (w - 0.5, 0.03, 0.03), "LedBlue")
    if not c.f:
        return
    for i in range(7):
        x = -(w - 0.9) / 2 + i * (w - 0.9) / 6
        for r in range(3):
            cup(c, x, 1.25, -0.3 - r * 0.2, ("ClothBlue", "ClothRed", "ClothGreen", "ClothYellow")[(i + r) % 4])
    c.box((0, 1.4, -D + 0.1), (w - 0.1, 0.03, 0.22), "WoodLight")
    for i in range(6):
        bottle(c, -w / 2 + 0.3 + i * 0.42, 1.43, -D + 0.12, "Cream", ("Turquoise", "ClothGreen", "ClothBlue")[i % 3])
    for i in range(5):
        c.box((-w / 2 + 0.3 + i * 0.55, 1.5, -D + 0.1), (0.14, 0.08, 0.1), ("ClothYellow", "Cream")[i % 2])


def cheese(c, w):
    base(c, w)
    backwall(c, w, 1.2)
    frame(c, w, 2.4, "Honey")
    cols = ("Sand", "Kuraga", "Cream", "Honey", "Navvot")
    for t, (y, wd) in enumerate(((0.9, 2.5), (1.25, 2.0), (1.6, 1.5))):
        c.box((0, y + 0.04, -D + 0.32), (wd, 0.04, 0.5), "WoodLight")
        if not c.f:
            continue
        nn = int(wd // 0.36)
        for k in range(nn):
            x = -wd / 2 + 0.2 + k * (wd - 0.4) / max(1, nn - 1)
            wheel(c, x, y + 0.06, -D + 0.32, 0.15 + 0.02 * (k % 2), 0.09 + 0.02 * (k % 3), cols[(k + t) % 5])
    if not c.f:
        return
    for k in range(3):
        c.box((-0.8 + k * 0.3, TOP + 0.03, -0.35), (0.2, 0.06, 0.12), cols[k], k * 15)
    for xx, zz, nq in ((0.9, -0.4, 5), (1.2, -0.75, 4)):
        c.cyl((xx, TOP, zz), 0.16, 0.1, 9, "Rope")
        for q in range(nq):
            c.cyl((xx - 0.06 + (q % 3) * 0.06, TOP + 0.1, zz + (q // 3) * 0.06 - 0.03), 0.04, 0.05, 5, "Kurt")


def churns(c, w):
    base(c, w)
    backwall(c, w, 1.0)
    frame(c, w, 2.4, "Cobalt")
    c.box((0, 1.4, -D - 0.02), (w * 0.85, 0.7, 0.03), "ClothBlue")
    hook_rail(c, w, 2.0, -D + 0.2, 0.5, drop=0.2)
    if not c.f:
        return
    for k in range(4):
        x = -w / 2 + 0.45 + k * 0.7
        c.cyl((x, TOP, -0.5), 0.17, 0.5, 9, "Silver")
        c.cyl((x, TOP + 0.5, -0.5), 0.1, 0.1, 7, "Silver")
        c.cyl((x, TOP + 0.6, -0.5), 0.12, 0.04, 7, "Metal")
        c.box((x + 0.16, TOP + 0.35, -0.5), (0.05, 0.1, 0.05), "Metal")
    for k in range(5):
        jar(c, -1.2 + k * 0.28, TOP, -0.15, "Cream", "Gold" if k % 2 else "ClothBlue")
    for k in range(5):
        c.cyl((-w / 2 + 0.3 + k * 0.5, 1.6, -D + 0.24), 0.05, 0.06, 6, "Metal", top=0.07)


def eggs(c, w):
    base(c, w)
    backwall(c, w, 1.3)
    frame(c, w, 2.4, "ClothYellow")
    for t in range(3):
        c.box((0, TOP + 0.05 + t * 0.14, -0.4 - t * 0.2), (w - 0.5 - t * 0.2, 0.04, 0.4), "WoodLight")
    c.box((w / 2 - 0.3, TOP + 0.05, -0.15), (0.3, 0.08, 0.3), "Metal")
    c.box((w / 2 - 0.3, TOP + 0.3, -0.25), (0.05, 0.4, 0.05), "Metal")
    if not c.f:
        return
    for t in range(3):
        wd = w - 0.5 - t * 0.2
        for i in range(int((wd - 0.1) // 0.33)):
            x = -(wd - 0.1) / 2 + 0.165 + i * 0.33
            c.box((x, TOP + 0.09 + t * 0.14, -0.4 - t * 0.2), (0.3, 0.05, 0.34), ("Cream", "Sand", "Cream")[(i + t) % 3])
            for r in range(2):
                for q in range(3):
                    egg(c, x - 0.08 + q * 0.08, TOP + 0.115 + t * 0.14, -0.4 - t * 0.2 - 0.07 + r * 0.14)


def honey(c, w):
    base(c, w)
    frame(c, w, 2.4, "Honey")
    c.box((0, 1.5, -D - 0.12), (w, 1.5, 0.04), "WoodDark")
    for t in range(4):
        y = 1.15 + t * 0.35
        c.box((0, y, -D - 0.05), (w, 0.04, 0.3), "WoodLight")
        if c.f:
            for k in range(int((w - 0.3) // 0.27)):
                jar(c, -w / 2 + 0.25 + k * 0.27, y + 0.02, -D - 0.05, ("Honey", "RaisinGold", "Honey", "Navvot")[(k + t) % 4],
                    ("ClothRed", "Gold", "Metal")[(k + t) % 3])
    c.cyl((-w / 4, TOP, -0.45), 0.28, 0.3, 10, "Honey")
    c.cyl((-w / 4, TOP + 0.3, -0.45), 0.29, 0.03, 10, "WoodDark")
    if not c.f:
        return
    for k in range(4):
        c.box((0.1 + k * 0.28, TOP + 0.15, -0.35), (0.04, 0.3, 0.24), "WoodLight")
    for k in range(3):
        jar(c, w / 2 - 0.9 + k * 0.28, TOP, -0.2, "Honey", "ClothRed")
    for k in range(3):
        c.cyl((w / 2 - 0.5, TOP + k * 0.07, -0.65), 0.12, 0.06, 8, ("Walnut", "Almond", "Pistachio")[k])


def nonrack(c, w):
    base(c, w)
    backwall(c, w, 1.0)
    frame(c, w, 2.4, "NonCrust")
    for t in range(2):
        c.box((0, 1.25 + t * 0.5, -0.6), (w - 0.3, 0.04, 0.7), "WoodLight")
    c.box((0, 1.5, -D + 0.02), (w - 0.3, 1.0, 0.03), "WoodDark")
    if not c.f:
        return
    for t in range(2):
        for k in range(5):
            for s in range(2):
                loaf(c, -w / 2 + 0.4 + k * 0.55, 1.27 + t * 0.5 + s * 0.055, -0.6)
    for k in range(4):
        for s in range(4):
            loaf(c, -w / 2 + 0.5 + k * 0.65, TOP + s * 0.055, -0.35 + (s % 2) * 0.03)
    c.cyl((w / 2 - 0.4, TOP, -0.75), 0.2, 0.12, 8, "Rope")
    for k in range(3):
        c.box((w / 2 - 0.45 + k * 0.1, TOP + 0.14, -0.75), (0.12, 0.06, 0.1), "SamsaCrust", k * 30)


def freezer(c, w):
    c.box((0, 0.42, -D / 2), (w, 0.84, D), "Silver")
    c.box((0, 0.6, 0.006), (w - 0.1, 0.12, 0.012), "LedBlue")
    c.box((0, 0.86, -D / 2 - 0.02), (w + 0.08, 0.06, D + 0.08), "Porcelain")
    for z in (-0.05, -D + 0.05):
        c.box((0, 0.9, z), (w, 0.04, 0.05), "Silver")
    for x in (-w / 2, 0, w / 2):
        c.box((x, 0.9, -D / 2), (0.05, 0.04, D), "Silver")
    c.box((w / 4, 0.93, -D / 2), (w / 2 - 0.1, 0.012, D - 0.12), "GlassDark")
    backwall(c, w, 1.6)
    frame(c, w, 2.35, "LedBlue")
    if not c.f:
        return
    kinds = ("Cream", "ClothBlue", "RosePink", "ClothGreen", "ClothYellow", "ClothRed")
    for i in range(4):
        for j in range(3):
            c.box((-w / 2 + 0.25 + i * 0.3, 0.97, -0.25 - j * 0.28), (0.24, 0.1 + 0.03 * ((i + j) % 2), 0.22), kinds[(i * 2 + j) % 6])
    for i in range(3):
        c.box((-w / 2 + 0.4 + i * 0.5, 1.6, -D + 0.02), (0.3, 0.3, 0.02), kinds[i * 2 % 6])


def island(c, w):
    base(c, w)
    cols = ("ClothRed", "ClothBlue", "Cream", "ClothGreen", "ClothYellow", "Orange")

    def fill(c_, xa, xb, y, z, lv):
        for i in range(int((xb - xa - 0.1) // 0.16)):
            c_.box((xa + 0.1 + i * 0.16, y + 0.06, z), (0.13, 0.12 + 0.04 * ((i + lv) % 3), 0.2), cols[(i + lv) % 6])
    chiller(c, -w / 2 + 0.05, w / 2 - 0.05, 0.93, 2.1, -0.22, -D + 0.08, 4, fill)
    c.box((0, 2.3, -D + 0.35), (w, 0.2, 0.74), "Turquoise")
    c.box((0, 2.42, -D + 0.35), (w + 0.04, 0.03, 0.76), "Gold")
    c.box((w / 4, TOP + 0.12, -0.1), (0.35, 0.24, 0.3), "Metal")
    c.box((w / 4, TOP + 0.3, -0.05), (0.3, 0.12, 0.02), "LedBlue")
    c.box((-w / 4, TOP + 0.04, -0.1), (0.4, 0.06, 0.25), "Metal")


def kebab(c, w):
    base(c, w, 0.84, top=False)
    c.box((0, 0.88, -0.45), (w - 0.4, 0.3, 0.6), "CastIron")
    c.box((0, 1.04, -0.45), (w - 0.5, 0.03, 0.5), "Orange")
    c.box((0, 0.7, 0.006), (w - 0.1, 0.1, 0.012), "Terracotta")
    frame(c, w, 2.3, "Terracotta", bunting=False)
    pts = [(-w / 2, 1.9, -D - 0.05), (w / 2, 1.9, -D - 0.05), (w / 2 - 0.2, 1.65, -0.15), (-w / 2 + 0.2, 1.65, -0.15)]
    c.two(pts, "Silver", (0, 1, 1))
    c.cyl((0.4, 1.9, -D + 0.1), 0.12, 0.4, 8, "Metal")
    if not c.f:
        return
    for k in range(int((w - 0.7) // 0.2)):
        x = -w / 2 + 0.4 + k * 0.2
        c.box((x, 1.1, -0.45), (0.014, 0.014, 0.8), "Silver")
        for q in range(4):
            c.box((x, 1.12, -0.7 + q * 0.14), (0.06, 0.05, 0.1), ("Pomegranate", "Bordo", "Cream", "Orange")[(k + q) % 4])
    for k in range(5):
        c.box((-w / 2 + 0.3 + k * 0.1, 1.0, -0.95), (0.014, 0.014, 0.4), "Silver")


def tubs(c, w):
    base(c, w)
    backwall(c, w, 1.2)
    frame(c, w, 2.4, "Pomegranate")
    c.box((0, 1.02, -0.62), (w - 0.3, 0.2, 0.5), "Silver")
    c.box((0, 1.14, -0.88), (w - 0.3, 0.2, 0.3), "Silver")
    hook_rail(c, w, 1.95, -D + 0.2, 0.55, drop=0.25)
    if not c.f:
        return
    kinds = ("Bordo", "Sand", "Pomegranate", "RosePink", "Bordo")
    for k in range(5):
        x = -w / 2 + 0.35 + k * 0.6
        mound(c, x, 1.12, -0.62, 0.2, 0.09, kinds[k], 8)
        mound(c, x, 1.24, -0.88, 0.17, 0.08, kinds[(k + 2) % 5], 8)
        c.box((x, 1.2, -0.37), (0.45, 0.06, 0.02), "WoodLight")
        c.cyl((-w / 2 + 0.3 + k * 0.55, 1.68, -D + 0.2), 0.045, 0.1, 8, ("Bordo", "Pomegranate")[k % 2], top=0.06)
        c.cyl((-w / 2 + 0.3 + k * 0.55, 1.78, -D + 0.2), 0.06, 0.1, 8, "Cream", top=0.025)


TYPES = {"Meat": meat, "Butcher": butcher, "Sausage": sausage, "Poultry": poultry, "Fish": fish_t, "MilkFridge": milk_fridge,
         "DairyChest": dairy_chest, "Cheese": cheese, "Churns": churns, "Eggs": eggs, "Honey": honey, "NonRack": nonrack,
         "Freezer": freezer, "Island": island, "Kebab": kebab, "Tubs": tubs}


def clutter(c, w, kind):
    """21.12: жизнь вокруг стола — ценники у кромки, ящики, мешки и вёдра по краям, задние ящики за спиной продавца.
    Только LOD0 (~150 треугольников). Продавец стоит по центру за задней стенкой (|x| < 0.7): ящики по краям."""
    if not c.f:
        return
    for i, x in enumerate((-w * 0.32, 0.0, w * 0.32)):                                  # ценники-«меловые» дощечки
        c.box((x, TOP + 0.1, 0.08), (0.26, 0.15, 0.02), "BoardDark", yaw=0.0)
        TX.put(c.m.face, TX.price_for(x, kind), (x, TOP + 0.1, 0.092), 0.06, 0.22, key("ClothWhite"))
        c.box((x, TOP + 0.02, 0.07), (0.03, 0.03, 0.03), "Silver")
    c.cyl((w * 0.45, TOP + 0.02, -0.15), 0.1, 0.03, 8, "Silver")                           # настольные весы: чаша и стойка
    c.box((w * 0.45, TOP + 0.12, -0.3), (0.04, 0.2, 0.04), "Silver")
    wet = kind in ("Meat", "Butcher", "Poultry", "Fish", "Sausage", "Kebab", "Freezer")
    for sx in (-1, 1):
        x = sx * (w / 2 - 0.12)
        if wet:
            c.cyl((x, 0.0, 0.3), 0.16, 0.34, 8, "Metal", top=0.19)                        # ведро для отходов у ноги стола
            c.box((x - sx * 0.38, 0.0 + 0.11, 0.3), (0.3, 0.22, 0.4), "CrateGreen")
        else:
            c.box((x, 0.11, 0.3), (0.4, 0.22, 0.34), "WoodLight")                          # пустой ящик у ноги
            c.box((x, 0.33, 0.3), (0.36, 0.22, 0.3), "WoodMid", yaw=0.15)
        bx = sx * (w / 2 - 0.2)
        for i in range(3):                                                                 # штабель ящиков за спиной
            c.box((bx, 0.11 + 0.22 * i, -D - 0.45), (0.46, 0.2, 0.36), "CrateGreen" if wet else "WoodLight",
                  yaw=0.1 * i * sx)
        c.cyl((bx - sx * 0.5, 0.0, -D - 0.4), 0.2, 0.5, 8, "Burlap", top=0.12)            # мешок


def build_counter(col, kind, lod=0, w=3.0):
    del _K[:]
    c = C(lod == 0)
    c.label = kind
    TYPES[kind](c, w)
    clutter(c, w, kind)
    return AR.finish_textured(c.m, f"SM_HallCounter_{kind}_LOD{lod}", col, list(_K), H.HALL_RULES, tex=lod == 0)


if __name__ == "__main__":
    import bpy
    import posht_lib as L
    bpy.ops.wm.read_factory_settings(use_empty=True)
    cl = L.reset_collection("HV")
    for k in TYPES:
        for lod in (0, 1):
            o = build_counter(cl, k, lod)
            o.data.calc_loop_triangles()
            print("TRIS_HV", k, lod, len(o.data.loop_triangles))
