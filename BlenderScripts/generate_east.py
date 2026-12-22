"""Восточные дома Чорсу (2026-12-21): низкие дома во дворовом стиле — штукатурка или песочный кирпич, стрельчатые окна с деревянной
решёткой в рамках из изразца, резные эркеры, зелёный черепичный свес на кронштейнах, портал с фонарями, верхняя лоджия и беседка.
Высота 1–5 этажей. Образцы: персидские дворцовые павильоны и дворики-риады.

Дома стоят по краю базара (ChorsuArtDresser.DressBuilding, глубина 10 м) и фоном за ним (ChorsuBackdropDresser).
Фасад смотрит в +Z, pivot — на земле в центре основания, без коллайдеров. Имена: SM_East_<ширина>_<этажи>.fbx, LOD0..LOD2.

Запуск:
  Blender -b -P generate_east.py -- stats
  Blender -b -P generate_east.py -- export      (FBX -> Assets/_Project/Art/Models/Environment/East/)
"""
import os
import random
import sys
import zlib

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import posht_lib as L  # noqa: E402
import posht_text as TX  # noqa: E402
from generate_props import D, tris, min_y, fresh_col  # noqa: E402

OUT_DIR = os.path.join(L.UNITY_MODELS, "Environment", "East")
DEPTH = 10.0
FH = 3.5                                   # высота этажа
WIDTHS = (11, 14, 17, 20, 23)
STYLES = 4                                 # 0 — иван-портал, 1 — аркада-галерея, 2 — пештак с минаретами и куполом, 3 — бадгиры и решётчатый парапет
# (ширина, этажи) для периметра 1–3 этажа; для заднего плана ещё 4–5
SETS = [(w, f, v) for w in WIDTHS for f in (1, 2, 3) for v in range(STYLES)] + \
       [(w, f, v) for (w, f) in ((14, 4), (14, 5), (20, 4), (20, 5), (17, 4)) for v in range(STYLES)]
WALLS = ("ClayWall", "MilkWall", "OchreWall", "ClayWall", "MilkWall", "OchreWall")
TILES = ("TealDeep", "TileGreen", "CobaltMaj", "Turquoise")
BAND = ("Turquoise", "Cobalt", "Gold", "Cream", "RishtanTurq")


def arch_win(d, x, y0, w, h, key, z, lod, lattice=True):
    """Стрельчатое окно: прямоугольник + ступени сужения, поверх — деревянная решётка (ромбы из двух перекладин)."""
    body = h * 0.66
    d.bx((x, y0 + body / 2, z), (w, body, 0.04), key)
    step = h * 0.11
    for i, k in enumerate((0.86, 0.6, 0.3) if lod == 0 else (0.6,)):
        d.bx((x, y0 + body + step * (i + 0.5), z), (w * k, step, 0.04), key)
    if lod == 0 and lattice:
        d.bx((x, y0 + h * 0.5, z + 0.03), (0.05, h * 0.95, 0.03), "WoodDark")
        d.bx((x, y0 + body * 0.55, z + 0.03), (w * 0.95, 0.05, 0.03), "WoodDark")
        d.bx((x - w * 0.25, y0 + body * 0.5, z + 0.03), (0.03, body * 0.9, 0.03), "WoodDark")
        d.bx((x + w * 0.25, y0 + body * 0.5, z + 0.03), (0.03, body * 0.9, 0.03), "WoodDark")


def lantern(d, x, y, z):
    d.bx((x, y + 0.34, z), (0.2, 0.06, 0.2), "Gold")
    d.bx((x, y + 0.17, z), (0.16, 0.3, 0.16), "BulbAmber")
    d.bx((x, y - 0.02, z), (0.18, 0.05, 0.18), "Gold")


def house(d, W, F, seed, style=0):
    lod = d.lod
    rng = random.Random(seed)
    lit = random.Random(seed * 7 + 1)
    tone = random.Random(seed * 13 + 5)
    look = random.Random(seed * 17 + 3)
    wall = WALLS[(seed + style * 2) % len(WALLS)]
    tile = TILES[(seed // 3) % len(TILES)]
    loggia = F >= 2 and look.random() < 0.55          # верхняя лоджия с арками
    belv = F >= 2 and look.random() < 0.5             # беседка на крыше
    wear = 0.2 + look.random() * 0.6

    def lit_key():
        t = tone.random()
        return "WindowLit" if t < 0.5 else "WindowLitDim" if t < 0.72 else "WindowLitWhite" if t < 0.88 else "WindowLitTV"

    def win(p=0.4):
        return lit_key() if lit.random() < p else "WindowDay"

    hz = DEPTH / 2
    H = 0.5 + F * FH
    cols = max(3, round(W / 3.4))
    if cols % 2 == 0:
        cols += 1
    bay = (W - 1.6) / cols
    x0 = -(cols - 1) * bay / 2
    core = cols // 2
    d.bx((0, 0.25, 0), (W + 0.1, 0.5, DEPTH + 0.1), "ConcreteDark")                   # цоколь
    d.bx((0, 0.5 + (H - 0.5) / 2, 0), (W, H - 0.5, DEPTH), wall)                       # стены
    d.bx((0, H + 0.1, 0), (W + 2.0, 0.2, DEPTH + 2.0), "TileGreen")                    # зелёный черепичный свес
    d.bx((0, H + 0.38, 0), (W + 0.7, 0.36, DEPTH + 0.7), wall)                         # низкий парапет
    d.bx((0, H + 0.6, 0), (W + 0.9, 0.1, DEPTH + 0.9), "Concrete")
    if lod == 2:
        for f in range(F):
            y = 0.5 + f * FH + FH * 0.55
            for k in range(0, cols, 2):
                n = min(2, cols - k)
                x = x0 + (k + (n - 1) / 2) * bay
                d.bx((x, y, hz + 0.02), (n * bay - 0.6, FH * 0.42, 0.04), lit_key() if lit.random() < 0.35 else "WindowFar")
        d.bx((0, 1.8, hz + 0.1), (3.0, 3.2, 0.2), tile)
        return
    # угловые пилястры из изразца
    for sx in (-1, 1):
        d.bx((sx * (W / 2 - 0.3), 0.5 + (H - 0.5) / 2, hz - 0.2), (0.6, H - 0.5, 0.5), "Cream")
    # пояс майолики под свесом
    n = max(4, int((W - 1.5) / (1.1 if lod == 0 else 2.2)))
    for i in range(n):
        x = -(W - 1.6) / 2 + (i + 0.5) * ((W - 1.6) / n)
        d.bx((x, H - 0.4, hz + 0.03), ((W - 1.6) / n - 0.06, 0.45, 0.04), BAND[(i + seed) % len(BAND)])
    if lod == 0:
        for i in range(int((W - 1.6) / 0.32)):                                           # мукарнас: два ряда сосулек под карнизом
            x = -(W - 1.6) / 2 + 0.2 + i * 0.32
            d.bx((x, H - 0.72, hz + 0.1), (0.22, 0.2, 0.14), "Cream")
            if i % 2 == 0:
                d.bx((x + 0.16, H - 0.9, hz + 0.1), (0.2, 0.18, 0.12), wall)
        d.bx((0, 0.85, hz + 0.04), (W - 0.2, 0.7, 0.06), "Terracotta")                   # терракотовый пояс цоколя
        d.bx((0, 1.25, hz + 0.06), (W - 0.2, 0.08, 0.08), "Gold")
        for i in range(int(W / 0.5)):                                                    # рельеф пояса: ромбы
            d.bx((-W / 2 + 0.3 + i * 0.5, 0.85, hz + 0.08), (0.18, 0.18, 0.03), "Cream" if i % 2 else "RustStreak")
        for i in range(int((W - 1) / 1.7)):                                              # кронштейны под свесом
            x = -(W - 1.0) / 2 + 0.5 + i * 1.7
            d.bx((x, H - 0.8, hz + 0.4), (0.16, 0.2, 0.8), "WoodDark")
            d.bx((x, H - 0.62, hz + 0.9), (0.12, 0.12, 0.14), "WoodDark")
    # окна по этажам: высокие арочные окна в деревянной раме с решёткой, пилястры, бирюзовые панели над арками (как на образцах)
    top = F - 1
    for f in range(F):
        y = 0.5 + f * FH
        for k in range(cols):
            x = x0 + k * bay
            if f == 0 and k == core:
                continue
            if style == 1 and f == 0:
                continue                                                                # аркада — ниже
            if style == 2 and abs(k - core) <= 1:
                continue                                                                # здесь пештак
            ww = min(1.7, bay * 0.58)
            wh = FH * 0.7
            wy = y + FH * 0.12
            if f == top and loggia and abs(k - core) <= 1 and F >= 2:
                continue                                                                # здесь лоджия
            if lod == 0:
                d.bx((x - bay / 2, y + FH / 2, hz + 0.09), (0.3, FH, 0.18), "Cream")    # пилястра
            if f > 0 and look.random() < 0.12 and abs(k - core) >= 1:                  # деревянный резной эркер
                d.bx((x, wy + wh * 0.4, hz + 0.3), (ww + 0.3, wh * 0.78, 0.5), "WoodMid")
                d.bx((x, wy + wh * 0.45, hz + 0.56), (ww * 0.8, wh * 0.45, 0.03), win())
                d.bx((x, wy + wh * 0.8 + 0.06, hz + 0.32), (ww + 0.5, 0.1, 0.7), "TileGreen")
                if lod == 0:
                    for i in range(5):
                        d.bx((x - ww * 0.36 + i * ww * 0.18, wy + wh * 0.45, hz + 0.58), (0.03, wh * 0.45, 0.03), "WoodLight")
                continue
            if lod <= 1:
                arch_win(d, x, wy - 0.06, ww + 0.76, wh + 0.2, "Cream", hz + 0.03, lod, lattice=False)   # лепной наличник вокруг арки
            arch_win(d, x, wy, ww + 0.34, wh, "WoodDark", hz + 0.05, lod, lattice=False)     # рама
            if lod == 0:
                flora = ("RosePink", "RoseRed", "FlowerPurple", "Marigold", "LeafBright")
                if look.random() < 0.6:                                                     # терракотовые горшки с цветами на подоконнике
                    for sx in (-0.4, 0.4):
                        px = x + sx * ww
                        d.cyl_y((px, wy - 0.02, hz + 0.28), 0.13, 0.22, 8, "Terracotta", r1=0.1)
                        d.bl((px, wy + 0.32, hz + 0.28), 0.2, look.choice(flora), sub=0, sc=(1, 0.9, 1))
                        d.bl((px + 0.05, wy + 0.24, hz + 0.3), 0.16, "LeafBright", sub=0)
                if f > 0 and look.random() < 0.55:                                          # кованый балкончик
                    d.bx((x, wy + 0.5, hz + 0.45), (ww + 0.5, 0.05, 0.05), "CastIron")
                    d.bx((x, wy + 0.05, hz + 0.45), (ww + 0.5, 0.05, 0.05), "CastIron")
                    for sx in (-1, 1):
                        d.bx((x + sx * (ww + 0.45) / 2, wy + 0.27, hz + 0.45), (0.05, 0.5, 0.05), "CastIron")
                        d.bx((x + sx * (ww + 0.45) / 2, wy + 0.27, hz + 0.25), (0.05, 0.5, 0.05), "CastIron")
                    for i in range(int((ww + 0.4) / 0.16)):
                        d.bx((x - (ww + 0.4) / 2 + 0.08 + i * 0.16, wy + 0.27, hz + 0.47), (0.025, 0.45, 0.025), "CastIron")
                    d.bx((x, wy - 0.03, hz + 0.3), (ww + 0.55, 0.08, 0.4), "Cream")
                if look.random() < 0.15:                                                    # плющ по стене
                    for j in range(4):
                        d.bl((x + look.uniform(-0.6, 0.6), wy + wh - j * 0.5, hz + 0.1), look.uniform(0.18, 0.3), look.choice(("Leaf", "LeafDeep", "LeafBright")), sub=0)
            arch_win(d, x, wy + 0.12, ww, wh - 0.2, win(), hz + 0.09, lod)                  # стекло и решётка
            if lod == 0:
                d.bx((x, wy - 0.05, hz + 0.14), (ww + 0.6, 0.1, 0.28), "Cream")             # подоконник
                for i in range(3):                                                          # бирюзовая панель-тимпан над аркой
                    for j in range(2):
                        d.bx((x - (ww + 0.2) / 2 + (i + 0.5) * (ww + 0.2) / 3, y + FH - 0.3 + j * 0.0, hz + 0.05),
                             ((ww + 0.2) / 3 - 0.03, 0.32, 0.05), ("Turquoise", "Cobalt", "RishtanTurq")[(i + j + k) % 3])
                if look.random() < wear * 0.4:
                    sh = look.uniform(0.4, 1.1)
                    d.bx((x + look.uniform(-0.3, 0.3), wy - sh / 2, hz + 0.05), (look.uniform(0.15, 0.3), sh, 0.01), look.choice(("StainDark", "RustStreak")))
        if lod == 0:
            d.bx((cols * bay / 2 + x0 - bay / 2 + bay, y + FH / 2, hz + 0.09), (0.3, FH, 0.18), "Cream")   # крайняя пилястра
        d.bx((0, y + FH - 0.02, hz + 0.08), (W - 0.2, 0.12, 0.2), "Cream")                                # межэтажный карниз
    # верхняя лоджия с арками
    belv = F >= 2 and look.random() < 0.5             # беседка на крыше
    wear = 0.2 + look.random() * 0.6

    def lit_key():
        t = tone.random()
        return "WindowLit" if t < 0.5 else "WindowLitDim" if t < 0.72 else "WindowLitWhite" if t < 0.88 else "WindowLitTV"

    def win(p=0.4):
        return lit_key() if lit.random() < p else "WindowDay"

    hz = DEPTH / 2
    H = 0.5 + F * FH
    cols = max(3, round(W / 3.4))
    if cols % 2 == 0:
        cols += 1
    bay = (W - 1.6) / cols
    x0 = -(cols - 1) * bay / 2
    core = cols // 2
    d.bx((0, 0.25, 0), (W + 0.1, 0.5, DEPTH + 0.1), "ConcreteDark")                   # цоколь
    d.bx((0, 0.5 + (H - 0.5) / 2, 0), (W, H - 0.5, DEPTH), wall)                       # стены
    d.bx((0, H + 0.1, 0), (W + 2.0, 0.2, DEPTH + 2.0), "TileGreen")                    # зелёный черепичный свес
    d.bx((0, H + 0.38, 0), (W + 0.7, 0.36, DEPTH + 0.7), wall)                         # низкий парапет
    d.bx((0, H + 0.6, 0), (W + 0.9, 0.1, DEPTH + 0.9), "Concrete")
    if lod == 2:
        for f in range(F):
            y = 0.5 + f * FH + FH * 0.55
            for k in range(0, cols, 2):
                n = min(2, cols - k)
                x = x0 + (k + (n - 1) / 2) * bay
                d.bx((x, y, hz + 0.02), (n * bay - 0.6, FH * 0.42, 0.04), lit_key() if lit.random() < 0.35 else "WindowFar")
        d.bx((0, 1.8, hz + 0.1), (3.0, 3.2, 0.2), tile)
        return
    # угловые пилястры из изразца
    for sx in (-1, 1):
        d.bx((sx * (W / 2 - 0.3), 0.5 + (H - 0.5) / 2, hz - 0.2), (0.6, H - 0.5, 0.5), "Cream")
    # пояс майолики под свесом
    n = max(4, int((W - 1.5) / (1.1 if lod == 0 else 2.2)))
    for i in range(n):
        x = -(W - 1.6) / 2 + (i + 0.5) * ((W - 1.6) / n)
        d.bx((x, H - 0.4, hz + 0.03), ((W - 1.6) / n - 0.06, 0.45, 0.04), BAND[(i + seed) % len(BAND)])
    if lod == 0:
        for i in range(int((W - 1.6) / 0.32)):                                           # мукарнас: два ряда сосулек под карнизом
            x = -(W - 1.6) / 2 + 0.2 + i * 0.32
            d.bx((x, H - 0.72, hz + 0.1), (0.22, 0.2, 0.14), "Cream")
            if i % 2 == 0:
                d.bx((x + 0.16, H - 0.9, hz + 0.1), (0.2, 0.18, 0.12), wall)
        d.bx((0, 0.85, hz + 0.04), (W - 0.2, 0.7, 0.06), "Terracotta")                   # терракотовый пояс цоколя
        d.bx((0, 1.25, hz + 0.06), (W - 0.2, 0.08, 0.08), "Gold")
        for i in range(int(W / 0.5)):                                                    # рельеф пояса: ромбы
            d.bx((-W / 2 + 0.3 + i * 0.5, 0.85, hz + 0.08), (0.18, 0.18, 0.03), "Cream" if i % 2 else "RustStreak")
        for i in range(int((W - 1) / 1.7)):                                              # кронштейны под свесом
            x = -(W - 1.0) / 2 + 0.5 + i * 1.7
            d.bx((x, H - 0.8, hz + 0.4), (0.16, 0.2, 0.8), "WoodDark")
            d.bx((x, H - 0.62, hz + 0.9), (0.12, 0.12, 0.14), "WoodDark")
    # окна по этажам
    top = F - 1
    for f in range(F):
        y = 0.5 + f * FH
        for k in range(cols):
            x = x0 + k * bay
            if f == 0 and k == core:
                continue
            ww = min(1.3, bay * 0.42)
            h = FH * 0.62
            wy = y + FH * 0.2
            if f == top and loggia and abs(k - core) <= 1 and F >= 2:
                continue                                                                # здесь лоджия
            if lod == 0:
                d.bx((x, wy + h / 2 + 0.05, hz + 0.015), (ww + 0.7, h + 0.35, 0.03), "Cream" if (f + k) % 2 else tile)   # рамка-изразец/ганч
            if f > 0 and look.random() < 0.12 and abs(k - core) >= 1:                  # деревянный резной эркер
                d.bx((x, wy + h * 0.45, hz + 0.4), (ww + 0.4, h * 0.9, 0.7), "WoodDark")
                d.bx((x, wy + h * 0.5, hz + 0.77), (ww * 0.8, h * 0.5, 0.03), win())
                d.bx((x, wy + h * 0.95 + 0.06, hz + 0.45), (ww + 0.8, 0.1, 0.95), "TileGreen")
                if lod == 0:
                    for i in range(4):
                        d.bx((x - ww * 0.3 + i * ww * 0.2, wy + h * 0.5, hz + 0.78), (0.03, h * 0.7, 0.03), "Gold")
            else:
                arch_win(d, x, wy, ww, h, win(), hz + 0.04, lod)
                if lod == 0:
                    d.bx((x, wy - 0.03, hz + 0.1), (ww + 0.3, 0.08, 0.16), "Concrete")
                    if look.random() < wear * 0.4:
                        sh = look.uniform(0.4, 1.1)
                        d.bx((x + look.uniform(-0.3, 0.3), wy - sh / 2, hz + 0.045), (look.uniform(0.15, 0.3), sh, 0.01), look.choice(("StainDark", "RustStreak")))
    # верхняя лоджия: открытая арка из трёх проёмов, колонны, деревянные перила
    if loggia:
        y = 0.5 + top * FH + 0.3
        xc = 0.0
        w3 = bay * 3 - 0.4
        d.bx((xc, y + FH * 0.38, hz - 0.25), (w3, FH * 0.76, 0.5), "BoardDark")
        for i in range(3):
            arch_win(d, xc + (i - 1) * bay, y + 0.05, bay * 0.7, FH * 0.7, "GlassDark" if i != 1 else win(0.7), hz + 0.02, lod, lattice=False)
        if lod == 0:
            for i in (-1.5, -0.5, 0.5, 1.5):
                d.bx((xc + i * bay, y + FH * 0.4, hz + 0.1), (0.2, FH * 0.8, 0.2), "Cream")
            d.bx((xc, y + 0.45, hz + 0.18), (w3, 0.08, 0.06), "WoodDark")
            for i in range(int(w3 / 0.35)):
                d.bx((xc - w3 / 2 + 0.2 + i * 0.35, y + 0.25, hz + 0.18), (0.04, 0.4, 0.04), "WoodDark")
    if lod == 0:
        for k in range(cols):
            if k == core or look.random() < 0.45:
                continue
            x = x0 + k * bay + bay / 2
            style = look.randint(0, 3)
            key = look.choice(("BulbAmber", "BulbGlow", "LedGlow"))
            if style == 0:                                                               # бра-стакан
                d.bx((x, 2.4, hz + 0.3), (0.14, 0.34, 0.14), key)
                d.bx((x, 2.62, hz + 0.3), (0.2, 0.06, 0.2), "CastIron")
                d.beam((x, 2.4, hz + 0.2), (x, 2.4, hz + 0.32), 0.04, 0.04, "CastIron")
            elif style == 1:                                                             # шар на кронштейне
                d.beam((x, 2.6, hz + 0.18), (x, 2.6, hz + 0.55), 0.04, 0.04, "CastIron")
                d.sp((x, 2.45, hz + 0.55), 0.16, key, 8, 5)
            elif style == 2:                                                             # подвесной фонарь на цепи
                d.beam((x, 3.0, hz + 0.1), (x, 3.0, hz + 0.45), 0.04, 0.04, "CastIron")
                lantern(d, x, 2.4, hz + 0.45)
                d.bx((x, 2.85, hz + 0.45), (0.02, 0.35, 0.02), "CastIron")
            else:                                                                        # высокий восьмигранный
                d.cyl_y((x, 2.1, hz + 0.3), 0.1, 0.5, 8, key, r1=0.14)
                d.cyl_y((x, 2.6, hz + 0.3), 0.15, 0.08, 8, "CastIron", r1=0.04)
    # портал: высокая рамка из изразца, стрельчатая ниша, зелёная дверь, фонари
    ph = min(FH * 0.78, 3.3) if style != 2 else min(H * 0.82, FH * 2.5)
    d.bx((0, 0.5 + (ph + 1.2) / 2, hz + 0.05), (bay * (0.9 if style != 2 else 1.7) + 1.0, ph + 1.2, 0.1), tile)
    d.bx((0, 0.5 + (ph + 0.5) / 2, hz + 0.1), (bay * 0.9 + 0.35, ph + 0.5, 0.06), "Cream")
    arch_win(d, 0, 0.5, bay * 0.9, ph, "BoardDark", hz + 0.16, lod, lattice=False)
    if lod == 0:
        d.bx((0, 0.5 + ph * 0.34, hz + 0.2), (bay * 0.8, ph * 0.68, 0.05), "TileGreen")
        for i in range(3):
            d.bx((0, 0.5 + ph * 0.34, hz + 0.24), (0.04, ph * 0.66, 0.03), "WoodDark")
        for gy in (0.35, 0.65):
            d.bx((0, 0.5 + ph * gy, hz + 0.24), (bay * 0.78, 0.04, 0.03), "WoodDark")
        # резная ганч-панель над дверью: ряды мелких выступов
        pw, py = bay * 0.9 + 0.6, 0.5 + ph + 0.15
        d.bx((0, py + 0.35, hz + 0.12), (pw, 0.6, 0.04), "SaltPale")
        for i in range(int(pw / 0.2)):
            d.bx((-pw / 2 + 0.12 + i * 0.2, py + 0.35, hz + 0.16), (0.1, 0.4, 0.03), "Cream" if i % 2 else wall)
        for sx in (-1, 1):
            lantern(d, sx * (bay * 0.9 / 2 + 0.7), 0.5 + ph * 0.75, hz + 0.3)
            d.beam((sx * (bay * 0.9 / 2 + 0.7), 0.5 + ph * 0.75 + 0.5, hz + 0.3), (sx * (bay * 0.9 / 2 + 0.7), 0.5 + ph * 0.75 + 0.9, hz + 0.1), 0.04, 0.04, "CastIron")
            # кадки с зеленью у входа
            d.cyl_y((sx * (bay * 0.9 / 2 + 1.4), 0.5, hz + 0.7), 0.3, 0.45, 8, "Terracotta", r1=0.24)
            d.bl((sx * (bay * 0.9 / 2 + 1.4), 1.35, hz + 0.7), 0.55, "LeafBright" if sx > 0 else "LeafDeep", sub=1, sc=(1, 1.2, 1))
    # ставни на соседних окнах первого этажа и вывеска лавки у части домов
    if lod == 0 and look.random() < 0.3:
        d.bx((x0 + (core - 1) * bay, 0.5 + FH * 0.2 + FH * 0.62 + 0.4, hz + 0.3), (bay * 0.7, 0.08, 0.05), look.choice(("LedRose", "LedBlue", "BulbAmber", "LedGlow")))
    # вывеска над первым этажом: у половины домов лавка (кроме аркады — там навес)
    if lod == 0 and style != 1 and cols >= 5:
        shop = random.Random(seed * 19 + 7)
        for k in (core - 2, core + 2):
            if not 0 <= k < cols or shop.random() < 0.35:
                continue
            bg, ink = shop.choice((("WoodDark", "Honey"), ("ClothGreen", "ClothWhite"), ("Bordo", "ClothWhite"), ("ClothBlue", "ClothWhite"), ("MilkWall", "DoppiBlack")))
            sx, sy, sz = x0 + k * bay, 0.5 + FH - 0.28, hz + 0.2
            d.bx((sx, sy, sz), (bay * 0.86, 0.5, 0.08), bg)
            for s in (-1, 1):
                d.bx((sx, sy + s * 0.24, sz + 0.045), (bay * 0.86, 0.03, 0.02), "Gold")
            TX.put(d.face, shop.choice(TX.SHOPS), (sx, sy, sz + 0.046), 0.27, bay * 0.74, d.k(ink))
    # беседка на крыше: открытый павильон с тремя арками и деревянной кровлей (как верх башни на образце-павильоне)
    if belv:
        bw, bd, bh = min(W * 0.4, 7.0), DEPTH * 0.4, 3.4
        d.bx((0, H + 0.7 + bh / 2, -DEPTH * 0.12), (bw, bh, bd), wall)
        for i in range(3):
            arch_win(d, (i - 1) * bw * 0.3, H + 1.2, bw * 0.22, 2.4, "BoardDark", -DEPTH * 0.12 + bd / 2 + 0.02, lod, lattice=False)
        d.bx((0, H + 0.7 + bh + 0.2, -DEPTH * 0.12), (bw + 1.2, 0.3, bd + 1.2), "WoodDark")
        d.bx((0, H + 0.7 + bh + 0.45, -DEPTH * 0.12), (bw + 0.6, 0.14, bd + 0.6), "TileGreen")
    if style == 1 and lod <= 1:                                                         # аркада: резные деревянные колонны, балка, тёмная ниша
        d.bx((0, 1.9, hz - 0.35), (W - 1.2, 2.8, 0.5), "BoardDark")
        for k in range(cols + 1):
            xx = x0 + (k - 0.5) * bay
            d.cyl_y((xx, 0.5, hz + 0.95), 0.14, 2.6, 8, "WoodMid", r1=0.12)
            d.bx((xx, 3.15, hz + 0.95), (0.42, 0.22, 0.42), "WoodLight")                 # капитель-«чаша»
            d.bx((xx, 0.55, hz + 0.95), (0.3, 0.12, 0.3), "Concrete")
        d.bx((0, 3.4, hz + 0.95), (W - 0.8, 0.26, 0.6), "WoodDark")                      # балка
        for k in range(cols):
            if lod == 0:
                d.bx((x0 + k * bay, 3.05, hz + 0.95), (bay - 0.4, 0.16, 0.08), "WoodLight")   # резной фриз между колоннами
        d.bx((0, 0.62, hz + 0.6), (W - 1.0, 0.1, 1.2), "Concrete")                        # пол галереи
        d.bx((0, 3.62, hz + 0.9), (W - 0.6, 0.1, 1.5), "TileGreen")                       # козырёк над галереей
        for k in range(1, cols, 2):
            d.bx((x0 + k * bay, 1.5, hz - 0.1), (bay * 0.6, 2.1, 0.05), "WoodMid")        # двери в нише
    if style == 2:                                                                       # пештак: минареты по краям портала и купол
        for sx in (-1, 1):
            mx = sx * (bay * 1.35 + 1.0)
            d.cyl_y((mx, H - 0.3, hz - 0.5), 0.55, 4.6, 12 if lod == 0 else 8, "Cream", r1=0.45)
            for yy in (H + 1.0, H + 2.4, H + 3.8):
                d.cyl_y((mx, yy, hz - 0.5), 0.6, 0.18, 12 if lod == 0 else 8, tile, r1=0.6)
            d.cyl_y((mx, H + 4.3, hz - 0.5), 0.7, 0.25, 12 if lod == 0 else 8, "Cream", r1=0.7)
            d.cyl_y((mx, H + 4.55, hz - 0.5), 0.55, 1.0, 12 if lod == 0 else 8, "TealDeep", r1=0.05)
            d.sp((mx, H + 5.7, hz - 0.5), 0.12, "Gold", 6, 4)
        d.cyl_y((0, H + 0.7, -DEPTH * 0.1), 2.3, 1.3, 16 if lod == 0 else 10, wall, r1=2.3)
        d.sp((0, H + 2.0, -DEPTH * 0.1), 2.5, "TealDeep" if tile != "TealDeep" else "Turquoise", 16 if lod == 0 else 10, 8 if lod == 0 else 5, sc=(1, 0.85, 1), ceil=None)
        d.cyl_y((0, H + 4.1, -DEPTH * 0.1), 0.06, 0.8, 6, "Gold", r1=0.03)
    if style == 3:                                                                       # бадгиры (башни-ловцы ветра) и решётчатый парапет
        for sx in (-0.28, 0.3):
            d.bx((W * sx, H + 2.0, -1.0), (1.3, 3.2, 1.3), wall)
            d.bx((W * sx, H + 3.7, -1.0), (1.6, 0.25, 1.6), "TileGreen")
            if lod == 0:
                for i in range(4):
                    d.bx((W * sx - 0.45 + i * 0.3, H + 2.6, -0.34), (0.13, 1.1, 0.04), "GlassDark")   # щели-вентиляция
        for i in range(int((W - 1.0) / (0.28 if lod == 0 else 0.7))):
            d.bx((-(W - 1) / 2 + i * (0.28 if lod == 0 else 0.7), H + 0.85, hz + 0.3), (0.06, 0.5, 0.06), "CastIron")   # решётка парапета
        d.bx((0, H + 1.12, hz + 0.3), (W - 0.9, 0.06, 0.08), "CastIron")
    # торцы: пилястры, пояса, арочные окна в рамах со ставнями, газовая труба, кондиционер — не голая стена (2026-12-22)
    trim = random.Random(seed * 23 + 9)
    for sx in (-1, 1):
        X = sx * W / 2
        for zz in (-hz + 0.35, 0.0, hz - 0.35):
            d.bx((X + sx * 0.05, 0.5 + (H - 0.5) / 2, zz), (0.14, H - 0.5, 0.5), "Cream")
        d.bx((X + sx * 0.04, H - 0.4, 0), (0.1, 0.4, DEPTH - 0.4), tile)
        d.bx((X + sx * 0.04, 0.85, 0), (0.1, 0.7, DEPTH), "Terracotta")
        if lod == 0:
            d.bx((X + sx * 0.06, 1.24, 0), (0.12, 0.08, DEPTH), "Gold")
        for f in range(F):
            y = 0.5 + f * FH + 0.75
            if f > 0:
                d.bx((X + sx * 0.05, 0.5 + f * FH, 0), (0.12, 0.18, DEPTH), "Cream")
            for zz in (-2.55, 2.55):
                key = win(0.3)
                d.bx((X + sx * 0.02, y + 0.85, zz), (0.06, 1.7, 1.15), key)
                if lod <= 1:
                    d.bx((X + sx * 0.02, y + 1.83, zz), (0.06, 0.26, 0.85), key)
                    d.bx((X + sx * 0.02, y + 2.05, zz), (0.06, 0.18, 0.45), key)
                    for s in (-1, 1):
                        d.bx((X + sx * 0.07, y + 0.9, zz + s * 0.65), (0.12, 1.95, 0.14), "WoodMid")
                    d.bx((X + sx * 0.12, y - 0.06, zz), (0.26, 0.1, 1.5), "Cream")
                    d.bx((X + sx * 0.07, y + 2.24, zz), (0.12, 0.14, 1.3), tile)
                if lod == 0:
                    d.bx((X + sx * 0.06, y + 0.85, zz), (0.05, 1.7, 0.05), "WoodMid")
                    d.bx((X + sx * 0.06, y + 1.1, zz), (0.05, 0.05, 1.15), "WoodMid")
                    for s in (-1, 1):                                                    # распахнутые ставни
                        d.bx((X + sx * 0.09, y + 0.85, zz + s * 1.02), (0.05, 1.7, 0.56), "TealDeep" if tile != "TealDeep" else "WoodLight")
                        for j in range(5):
                            d.bx((X + sx * 0.125, y + 0.25 + j * 0.3, zz + s * 1.02), (0.02, 0.05, 0.46), "Cream")
                    if trim.random() < 0.35:                                             # кондиционер под окном
                        d.bx((X + sx * 0.3, y - 0.42, zz + 0.2), (0.34, 0.5, 0.75), "MilkWall")
                        d.bx((X + sx * 0.48, y - 0.42, zz + 0.1), (0.02, 0.38, 0.4), "CastIron")
                    elif trim.random() < 0.45:                                           # ящик с цветами
                        d.bx((X + sx * 0.25, y - 0.14, zz), (0.26, 0.2, 1.1), "WoodDark")
                        for j in range(6):
                            d.sp((X + sx * 0.25, y + 0.03, zz - 0.45 + j * 0.18), 0.11, ("Leaf", "ClothRed", "Leaf", "AdrasPink")[j % 4], 6, 4)
        if lod == 0:                                                                     # газовая труба и ниша с кирпичной кладкой
            d.bx((X + sx * 0.16, 3.0, 0.42), (0.05, 5.0 if F > 1 else 1.6, 0.05), "Honey")
            for i in range(int((H - 2.2) / 0.62)):
                for j in range(3):
                    if (i + j) % 2 == 0:
                        d.bx((X + sx * 0.03, 1.6 + i * 0.62, -0.5 + j * 0.5), (0.08, 0.16, 0.34), "SunBrick")
    for f in range(F):
        y = 0.5 + f * FH + FH * 0.2
        for k in range(0, cols):
            d.bx((x0 + k * bay, y + FH * 0.3, -hz - 0.02), (bay * 0.35, FH * 0.5, 0.04), win(0.3))


def row_shop(d):
    """Ряд лавок 20x8 м, 2 этажа, оба длинных фасада одинаковые (узкий проход у рядов тканей; раньше — белые коробки).
    Внизу лавки: двери-ставни, витрина, маркиза и вывеска; наверху стрельчатые окна с балконами. Высота стен 6 м — как коллайдер."""
    lod = d.lod
    W, Dp, H, n = 20.0, 8.0, 6.0, 5
    hz, bay = Dp / 2 - 0.12, W / 5
    lit = random.Random(77)
    d.bx((0, 0.2, 0), (W, 0.4, Dp - 0.1), "ConcreteDark")
    d.bx((0, H / 2 + 0.2, 0), (W - 0.2, H - 0.4, Dp - 0.24), "ClayWall")
    d.bx((0, H + 0.1, 0), (W + 0.7, 0.2, Dp + 0.6), "TileGreen")
    d.bx((0, H + 0.36, 0), (W - 0.1, 0.36, Dp - 0.2), "MilkWall")
    for i in range(3):                                                                   # крыша: купольные фонари, как у крытых рядов
        x = (i - 1) * 6.4
        d.cyl_y((x, H + 0.3, 0), 1.75, 0.7, d.seg(20), "MilkWall")
        d.cyl_y((x, H + 0.9, 0), 1.85, 0.12, d.seg(20), "Turquoise")
        d.sp((x, H + 1.0, 0), 1.7, ("TealDeep", "Turquoise", "TealDeep")[i], d.seg(20), d.seg(10), sc=(1, 0.85, 1))
        d.cyl_y((x, H + 2.4, 0), 0.05, 0.6, 6, "Gold", r1=0.02)
    for side in (-1, 1):
        Z = side * hz
        for i in range(n + 1):
            d.bx((-W / 2 + 0.3 + i * (W - 0.6) / n, H / 2 + 0.2, Z + side * 0.05), (0.44, H - 0.4, 0.14), "Cream")
        d.bx((0, 3.3, Z + side * 0.05), (W - 0.2, 0.2, 0.14), "TealDeep")
        d.bx((0, H - 0.22, Z + side * 0.05), (W - 0.2, 0.36, 0.12), "CobaltMaj")
        for i in range(n):
            x = -W / 2 + (i + 0.5) * bay
            key = "WindowLit" if lit.random() < 0.4 else "WindowLitWhite" if lit.random() < 0.4 else "WindowDay"
            d.bx((x - 0.72, 1.55, Z + side * 0.02), (1.5, 1.9, 0.06), key)                # витрина
            d.bx((x + 0.85, 1.4, Z + side * 0.03), (1.1, 2.0, 0.08), "WoodMid")           # дверь
            for s in (-0.55, 0.55):
                w = "WindowLit" if lit.random() < 0.4 else "WindowDay"
                d.bx((x + s * 1.5, 4.45, Z + side * 0.02), (1.0, 1.4, 0.06), w)
                d.bx((x + s * 1.5, 5.24, Z + side * 0.02), (0.62, 0.22, 0.06), w)
            if lod < 2:
                bg, ink = (("Bordo", "ClothWhite"), ("ClothGreen", "ClothWhite"), ("WoodDark", "Honey"), ("ClothBlue", "ClothWhite"), ("MilkWall", "DoppiBlack"))[(i + (side > 0) * 2) % 5]
                d.bx((x, 2.88, Z + side * 0.1), (bay - 0.7, 0.46, 0.1), bg)
                TX.put(d.face, TX.SHOPS[(i * 2 + (side > 0) * 5) % len(TX.SHOPS)], (x, 2.88, Z + side * 0.151), 0.27, bay * 0.7, d.k(ink), side=side)
                for s in (-0.55, 0.55):
                    d.bx((x + s * 1.5, 3.68, Z + side * 0.1), (1.3, 0.1, 0.2), "Cream")
                    d.bx((x + s * 1.5, 5.44, Z + side * 0.06), (1.2, 0.14, 0.12), "Turquoise")
                    for q in (-1, 1):
                        d.bx((x + s * 1.5 + q * 0.56, 4.5, Z + side * 0.05), (0.12, 1.7, 0.1), "WoodMid")
            if lod == 0:
                for k in range(4):
                    d.bx((x + 0.45 + k * 0.27, 1.4, Z + side * 0.08), (0.03, 1.9, 0.03), "WoodDark")
                d.bx((x - 0.72, 1.55, Z + side * 0.06), (0.05, 1.9, 0.05), "WoodDark")
                d.bx((x - 0.72, 0.56, Z + side * 0.1), (1.6, 0.1, 0.2), "WoodDark")
                d.bx((x + 1.25, 1.6, Z + side * 0.08), (0.06, 0.06, 0.06), "Gold")
                for k in range(8):                                                        # полосатая маркиза-козырёк, неглубокая: проход узкий
                    d.bx((x - (bay - 0.7) / 2 + (k + 0.5) * (bay - 0.7) / 8, 2.56, Z + side * 0.2), ((bay - 0.7) / 8, 0.12, 0.3), "ClothRed" if k % 2 else "ClothWhite")
    for sx in (-1, 1):                                                                    # торцы: пештак с нишей и окном
        X = sx * (W / 2 - 0.1)
        d.bx((X + sx * 0.05, 2.6, 0), (0.14, 4.6, 3.6), "CobaltMaj")
        d.bx((X + sx * 0.09, 2.4, 0), (0.14, 4.1, 2.9), "MilkWall")
        d.bx((X + sx * 0.13, 1.6, 0), (0.12, 2.5, 1.9), "WoodMid")
        d.bx((X + sx * 0.13, 3.3, 0), (0.12, 0.7, 1.5), "WindowLit")
        d.bx((X + sx * 0.13, 3.8, 0), (0.12, 0.3, 0.9), "WindowLit")
        for s in (-1, 1):
            d.bx((X + sx * 0.04, 3.2, s * 2.9), (0.08, 2.2, 1.1), "WindowDay")
            d.bx((X + sx * 0.08, 3.2, s * 2.9), (0.06, 2.2, 0.06), "WoodMid")
            d.bx((X + sx * 0.06, 2.02, s * 2.9), (0.2, 0.1, 1.4), "Cream")
        if lod == 0:
            for k in range(9):
                d.bx((X + sx * 0.12, 4.65, -1.6 + k * 0.4), (0.06, 0.24, 0.24), "Turquoise" if k % 2 else "Gold")


def build(col, name, lod):
    if name == "RowShop":
        d = D(lod=lod, seed=5)
        row_shop(d)
        return d.finish_obj(f"SM_East_RowShop_LOD{lod}", col)
    w, f, v = name
    key = zlib.crc32(f"East_{w}_{f}_{v}".encode())
    d = D(lod=lod, seed=key)
    house(d, w, f, key % 10007, v)
    return d.finish_obj(f"SM_East_{w}_{f}_{v}_LOD{lod}", col)


def export_all(items=None):
    written = []
    for it in items or SETS + ["RowShop"]:
        col = fresh_col("East")
        objs = [build(col, it, lod) for lod in range(3)]
        path = os.path.join(OUT_DIR, "SM_East_RowShop.fbx" if it == "RowShop" else f"SM_East_{it[0]}_{it[1]}_{it[2]}.fbx")
        L.export_fbx(objs, path)
        written.append((os.path.relpath(path, L.ROOT), [tris(o) for o in objs]))
    print("EXPORTED", len(written))
    for p, t in written:
        print("  ", p, t)


if __name__ == "__main__":
    args = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    cmd = args[0] if args else "stats"
    if cmd == "export":
        export_all(["RowShop"] if args[1:] == ["RowShop"] else None)
    else:
        for it in SETS[:3]:
            col = fresh_col("East")
            objs = [build(col, it, lod) for lod in range(3)]
            print(it, [tris(o) for o in objs], f"minY {min(min_y(o) for o in objs):+.3f}")
