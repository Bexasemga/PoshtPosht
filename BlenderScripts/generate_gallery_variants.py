"""7 типов лавок галереи Чорсу (2026-12-21): раньше все лавки наверху были одинаковые («забор»).
Размер 2.2 м, глубина 1.1 м, pivot — центр передней кромки на полу, лицо к +Z (как у generate_hall.build_gallery_counter).
Типы: Spice (старая, специи/орехи), Carpet, Fabric, Ceramics, DriedFruit, Tea, Hats.
LOD0 несёт товар, LOD1 — стол, стойки и задник. Ключи палитры регистрируются на лету (key()).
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
TOPY = 0.85
_K = []


def key(name):
    if name not in _K:
        _K.append(name)
    return _K.index(name)


class C:
    def __init__(self, full):
        self.m = G.MB()
        self.full = full

    def box(self, c, s, k, yaw=0.0):
        self.m.box(c, s, key(k), yaw)

    def cyl(self, c, r, h, segs, k, top=None, cap=True):
        self.m.cyl(c, r, h, segs, key(k), top_radius=top, cap=cap)


def shell(c, w, back="CARVE", canopy=("ClothWhite", "Turquoise"), sign=None):
    """Общая основа: стол, столешница, стойки, задник, козырёк; sign — (цвет, ширина) вывеска над лавкой."""
    c.box((0, 0.4, -D / 2), (w, 0.8, D), "WoodMid")
    c.box((0, 0.82, -D / 2), (w + 0.08, 0.05, D + 0.08), "WoodLight")
    c.box((0, 0.35, 0.01), (w - 0.1, 0.5, 0.02), "WoodDark")
    c.box((0, 1.0, -D - 0.03), (w, 2.0, 0.05), "~carve" if back == "CARVE" else back)
    for sx in (-w / 2, w / 2):
        c.box((sx, 1.15, -D), (0.07, 2.3, 0.07), "WoodDark")
        c.box((sx, 1.15, -0.02), (0.07, 2.3, 0.07), "WoodDark")
    c.box((0, 2.27, -D / 2), (w + 0.1, 0.06, D + 0.1), "WoodDark")                    # верхняя перекладина
    if c.full:
        nf = int(w // 0.25)
        for j in range(nf):
            c.box((-w / 2 + 0.125 + j * 0.25, 2.2 - (j % 2) * 0.03, -D / 2 - 0.15), (0.24, 0.03, D + 0.55),
                  canopy[j % 2])
        if sign:
            c.box((0, 2.42, 0.02), (w * 0.7, 0.22, 0.03), sign)                       # вывеска цвета товара
            c.box((0, 2.52, 0.04), (w * 0.7, 0.02, 0.01), "Gold")
            c.box((0, 2.32, 0.04), (w * 0.7, 0.02, 0.01), "Gold")
            TX.put(c.m.face, TX.STALLS.get(c.label, ""), (0, 2.42, 0.037), 0.12, w * 0.6, key("DoppiBlack" if sign == "Kuraga" else "ClothWhite"))


def shelves(c, w, ys=(1.25, 1.6, 1.95), depth=0.26):
    for yy in ys:
        c.box((0, yy, -D + 0.12), (w - 0.1, 0.04, depth), "WoodLight")


# ------------------------------------------------------------------- типы
def spice(c, w):
    shell(c, w, sign="SpiceRed")
    nb = int(w // 0.55)
    bw = (w - 0.1) / nb
    goods = ("SpiceRed", "SpiceYellow", "Zira", "Pistachio", "Walnut", "Almond", "Raisin", "Kuraga")
    for i in range(nb):
        cx = -w / 2 + 0.05 + bw * (i + 0.5)
        c.box((cx, 0.98, -0.4), (bw - 0.06, 0.26, 0.6), "WoodLight")
        c.box((cx, 1.09, -0.4), (bw - 0.1, 0.06, 0.52), "Burlap")
        if c.full:
            c.cyl((cx, 1.12, -0.4), min(0.24, bw / 2 - 0.06), 0.2, 8, goods[(i * 3) % 8], top=0.07)
    shelves(c, w)
    if c.full:
        for yy in (1.25, 1.6, 1.95):
            for j in range(int(w // 0.3)):
                c.cyl((-w / 2 + 0.2 + j * 0.3, yy + 0.02, -D + 0.12), 0.08, 0.17 + 0.03 * (j % 2), 8,
                      goods[(j + int(yy * 10)) % 8])


def carpet(c, w):
    shell(c, w, back="WoodDark", canopy=("ClothRed", "Gold"), sign="ClothRed")
    c.box((0, 0.88, -0.55), (w - 0.2, 0.01, 0.9), "ClothRed")                        # скатерть-ковёр на столе
    cols = ("ClothRed", "Cobalt", "Terracotta", "Gold", "AdrasPurple", "Turquoise")
    n = int(w // 0.55)
    for i in range(n):                                                                # ковры на задней стене
        cx = -w / 2 + 0.3 + i * (w - 0.6) / max(1, n - 1)
        c.box((cx, 1.45, -D + 0.01), (0.5, 1.2, 0.03), cols[i % 6])
        if c.full:
            c.box((cx, 1.45, -D + 0.03), (0.38, 1.0, 0.01), cols[(i + 2) % 6])
            c.box((cx, 1.45, -D + 0.035), (0.16, 0.5, 0.01), "Cream")
            c.box((cx, 0.82 + 0.0, -D + 0.01), (0.5, 0.06, 0.03), "Cream")           # бахрома
    if c.full:
        for i in range(5):                                                            # стопка сложенных сюзане на столе
            c.box((-w / 2 + 0.45, 0.91 + i * 0.07, -0.5), (0.7, 0.06, 0.55), cols[(i * 2) % 6], yaw=0.05 * i)
        for i in range(4):
            c.box((w / 2 - 0.4, 0.91 + i * 0.08, -0.45), (0.6, 0.07, 0.5), cols[(i + 1) % 6], yaw=-0.04 * i)
        for i in range(3):                                                            # скатанные ковры стоймя у стола
            c.cyl((-w / 2 + 0.15 + i * 0.22, 0.0, 0.18), 0.1, 1.05, 8, cols[(i * 2 + 1) % 6])


def fabric(c, w):
    shell(c, w, back="Cream", canopy=("AdrasPink", "ClothYellow"), sign="AdrasPurple")
    shelves(c, w, ys=(1.0, 1.4, 1.8), depth=0.3)
    cols = ("AdrasPink", "AdrasPurple", "ClothYellow", "ClothGreen", "Cobalt", "ClothRed", "ClothOrange", "Turquoise")
    for r, yy in enumerate((1.0, 1.4, 1.8) if c.full else (1.4,)):
        for j in range(int(w // 0.26)):
            x = -w / 2 + 0.2 + j * 0.26
            c.cyl((x, yy + 0.02, -D + 0.12), 0.1, 0.32, 8 if c.full else 5, cols[(j * 3 + r) % 8])
    if c.full:
        for j in range(6):                                                            # отрезы адраса, свисающие спереди
            x = -w / 2 + 0.2 + j * (w - 0.4) / 5
            c.box((x, 1.95, -0.1), (0.3, 0.6, 0.02), cols[(j * 2) % 8])
            c.box((x, 1.95, -0.09), (0.18, 0.55, 0.01), cols[(j * 2 + 3) % 8])
        for j in range(4):                                                            # тюки на столе
            c.box((-w / 2 + 0.35 + j * 0.5, 0.95, -0.5), (0.42, 0.2, 0.45), cols[(j + 1) % 8])


def ceramics(c, w):
    shell(c, w, back="Cream", canopy=("RishtanTurq", "Cobalt"), sign="Cobalt")
    shelves(c, w, ys=(1.1, 1.5, 1.9), depth=0.3)
    cols = ("RishtanTurq", "Cobalt", "Cream", "Turquoise")
    for r, yy in enumerate((1.1, 1.5, 1.9)):
        for j in range(int(w // 0.28)):
            x = -w / 2 + 0.2 + j * 0.28
            if c.full:
                c.box((x, yy + 0.14, -D + 0.22), (0.2, 0.2, 0.025), cols[(j + r) % 4], yaw=0.0)    # тарелка стоймя
                c.box((x, yy + 0.14, -D + 0.205), (0.12, 0.12, 0.01), cols[(j + r + 2) % 4])
            else:
                c.box((x, yy + 0.14, -D + 0.22), (0.2, 0.2, 0.025), cols[(j + r) % 4])
    if c.full:
        for j in range(int(w // 0.34)):                                               # кувшины и стопки пиал на столе
            x = -w / 2 + 0.25 + j * 0.34
            if j % 2 == 0:
                c.cyl((x, 0.85, -0.5), 0.12, 0.3, 8, cols[j % 4], top=0.06)
                c.cyl((x, 1.15, -0.5), 0.05, 0.06, 8, cols[(j + 1) % 4])
            else:
                for s in range(4):
                    c.cyl((x, 0.85 + s * 0.06, -0.35), 0.11, 0.06, 8, cols[(s + j) % 4], top=0.08)


def dried(c, w):
    shell(c, w, back="WoodDark", canopy=("Burlap", "Gold"), sign="Kuraga")
    goods = ("Kuraga", "Raisin", "RaisinGold", "Date", "Walnut", "Almond", "Pistachio", "Hazelnut")
    nb = int(w // 0.7)
    for i in range(nb):                                                               # открытые мешки с горкой на столе
        cx = -w / 2 + 0.45 + i * (w - 0.9) / max(1, nb - 1)
        c.cyl((cx, 0.85, -0.55), 0.26, 0.34, 8 if c.full else 6, "Burlap", top=0.3, cap=False)
        c.cyl((cx, 1.17, -0.55), 0.3, 0.12 if c.full else 0.05, 8, goods[(i * 2) % 8], top=0.08)
    if c.full:
        for i in range(int(w // 0.3)):                                                # мелкие лотки впереди с ценниками
            cx = -w / 2 + 0.25 + i * 0.3
            c.box((cx, 0.9, -0.1), (0.26, 0.06, 0.2), "WoodLight")
            c.cyl((cx, 0.93, -0.1), 0.1, 0.07, 7, goods[(i * 3 + 1) % 8], top=0.03)
            c.box((cx, 0.97, 0.0), (0.1, 0.07, 0.01), "Cream")
        for i in range(3):                                                            # мешки на полу сбоку
            c.cyl((w / 2 + 0.2, 0.0, -0.2 - i * 0.2), 0.18, 0.5, 8, "Burlap", top=0.12)
        for j in range(int(w // 0.2)):                                                # связки кураги и перца сверху
            c.cyl((-w / 2 + 0.15 + j * 0.2, 1.65, -0.05), 0.04, 0.4, 5, ("Kuraga", "PepperRed")[j % 2], top=0.02, cap=False)


def tea(c, w):
    shell(c, w, back="WoodDark", canopy=("ClothGreen", "Gold"), sign="ClothGreen")
    shelves(c, w, ys=(1.3, 1.7), depth=0.28)
    cols = ("ClothGreen", "ClothRed", "Gold", "Metal", "Cobalt")
    for r, yy in enumerate((1.3, 1.7) if c.full else (1.5,)):
        for j in range(int(w // 0.28)):
            c.cyl((-w / 2 + 0.2 + j * 0.28, yy + 0.02, -D + 0.12), 0.09, 0.2 + 0.03 * (j % 2), 8 if c.full else 4, cols[(j + r) % 5])
    if c.full:
        c.cyl((-w / 2 + 0.35, 0.85, -0.5), 0.17, 0.4, 10, "Copper", top=0.14)         # самовар
        c.cyl((-w / 2 + 0.35, 1.25, -0.5), 0.08, 0.12, 8, "Copper", top=0.04)
        c.cyl((-w / 2 + 0.35, 1.37, -0.5), 0.05, 0.05, 8, "Gold")
        for j in range(6):
            c.cyl((0.0 + j * 0.16, 0.85, -0.3), 0.05, 0.05, 8, ("RishtanTurq", "Cobalt")[j % 2], top=0.065)
        for j in range(2):
            c.cyl((0.1 + j * 0.45, 0.85, -0.7), 0.13, 0.18, 8, "Metal", top=0.09)     # чайники
            c.cyl((0.1 + j * 0.45, 1.03, -0.7), 0.04, 0.05, 6, "Gold")
        for j in range(5):                                                            # сахарные головы, леденцы
            c.cyl((w / 2 - 0.3 + 0.0, 0.85 + j * 0.0, -0.3 - j * 0.14), 0.06, 0.14, 6, "Cream", top=0.015)


def hats(c, w):
    shell(c, w, back="Cream", canopy=("Cobalt", "Gold"), sign="DoppiBlack")
    cols = ("DoppiBlack", "Cobalt", "ClothGreen", "ClothRed")
    for r, yy in enumerate((1.05, 1.45, 1.85) if c.full else (1.45,)):                # ряды тюбетеек на подставках
        for j in range(int(w // 0.24)):
            x = -w / 2 + 0.17 + j * 0.24
            c.cyl((x, yy, -D + 0.1), 0.012, 0.1, 4, "WoodDark")
            c.cyl((x, yy + 0.1, -D + 0.1), 0.09, 0.07, 6 if c.full else 4, cols[(j + r) % 4], top=0.07)
            if c.full:
                c.cyl((x, yy + 0.115, -D + 0.1), 0.095, 0.012, 6, "Gold", top=0.093)
    if c.full:
        for j in range(5):                                                            # халаты-чапаны на плечиках
            x = -w / 2 + 0.25 + j * 0.42
            c.box((x, 1.5, -0.2), (0.34, 0.6, 0.04), ("AdrasPurple", "AdrasPink", "Cobalt", "ClothRed", "Gold")[j])
            c.box((x, 1.5, -0.18), (0.08, 0.6, 0.01), "Gold")
        for j in range(5):                                                            # сувенирные куклы и шкатулки на столе
            c.box((-w / 2 + 0.25 + j * 0.4, 0.93, -0.4), (0.22, 0.14, 0.16), ("Terracotta", "WoodMid", "Cobalt")[j % 3])
            c.cyl((-w / 2 + 0.25 + j * 0.4, 1.0, -0.4), 0.07, 0.1, 8, "Skin", top=0.05)


TYPES = {"Spice": spice, "Carpet": carpet, "Fabric": fabric, "Ceramics": ceramics, "DriedFruit": dried,
         "Tea": tea, "Hats": hats}


def build_gallery_counter(col, kind, lod=0, w=2.2):
    del _K[:]
    c = C(lod == 0)
    c.label = kind
    TYPES[kind](c, w)
    return AR.finish_textured(c.m, f"SM_GalleryCounter_{kind}_LOD{lod}", col, list(_K), H.GAL_RULES,
                              tex=lod == 0, fallback={"~carve": "WoodDark"})


if __name__ == "__main__":
    import bpy
    import posht_lib as L
    bpy.ops.wm.read_factory_settings(use_empty=True)
    cl = L.reset_collection("GV")
    for k in TYPES:
        for lod in (0, 1):
            o = build_gallery_counter(cl, k, lod)
            o.data.calc_loop_triangles()
            print("TRIS_GV", k, lod, len(o.data.loop_triangles))
