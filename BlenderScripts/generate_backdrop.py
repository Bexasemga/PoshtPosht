"""Задний план Чорсу: ташкентские панельки и башни за краем карты, ворота в проулках.

Ставятся снаружи границы карты (ChorsuBackdropDresser): без коллайдеров, видны только фасадом внутрь.
Поэтому детали только на лицевой стороне (+Z) и торцах, тыл — гладкий.

Запуск (headless):
  Blender -b -P generate_backdrop.py                -- stats
  Blender -b -P generate_backdrop.py -- export       (FBX -> Assets/_Project/Art/Models/Environment/Backdrop/)
  Blender -b -P generate_backdrop.py -- render       (превью -> Blender/Renders/backdrop/)

Соглашения — как в generate_props: координаты Unity, фасад смотрит в +Z, pivot на земле в центре основания,
цвета — существующие ключи палитры, LOD0..LOD2, SM_<Имя>_LOD<n>.
"""
import math
import os
import random
import sys
import zlib

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import posht_lib as L  # noqa: E402
from generate_props import D, tris, min_y, fresh_col  # noqa: E402

OUT_DIR = os.path.join(L.UNITY_MODELS, "Environment", "Backdrop")
RENDER_SUB = "backdrop"


def _block(d, W, H, Dp, floors, bay, wall, accent, seed, loggia_rate=0.35, mosaic=False, shops=False):
    """Панельный дом: коробка, межпанельные швы, сетка окон с лоджиями, лестничная клетка, парапет, крыша."""
    lod = d.lod
    rng = random.Random(seed)
    lit = random.Random(seed * 7 + 1)   # какие окна горят ночью — свой генератор, раскладка дома не меняется
    tone = random.Random(seed * 13 + 5)  # оттенок горящего окна — тоже отдельно
    look = random.Random(seed * 17 + 3)  # износ, техника на фасаде, вывески — отдельно: раскладка окон не сдвигается
    wear = 0.25 + look.random() * 0.75    # у каждого дома своя степень «заживости»
    ac_rate = 0.10 + look.random() * 0.22

    def lit_key():
        t = tone.random()
        return "WindowLit" if t < 0.5 else "WindowLitDim" if t < 0.72 else "WindowLitWhite" if t < 0.88 else "WindowLitTV"

    def win(p=0.38):
        return lit_key() if lit.random() < p else "WindowDay"
    hz = Dp / 2
    fh = (H - 0.8) / floors
    d.bx((0, 0.4, 0), (W + 0.1, 0.8, Dp + 0.1), "ConcreteDark")            # цоколь
    d.bx((0, 0.8 + (H - 0.8) / 2, 0), (W, H - 0.8, Dp), wall)              # коробка
    d.bx((0, H + 0.35, 0), (W + 0.2, 0.7, Dp + 0.2), "Concrete")           # парапет
    if lod < 2:
        d.bx((0, H + 0.68, 0), (W + 0.26, 0.1, Dp + 0.26), accent)           # цветная кромка парапета
        d.bx((0, 0.95, 0), (W + 0.02, 0.5, Dp + 0.02), "SaltPale" if look.random() < 0.5 else "StainDark")  # забрызганный низ
    cols = int(W / bay)
    x0 = -(cols - 1) * bay / 2
    core = cols // 2                                                         # лестничная клетка по центру
    if lod == 2:
        # дальний LOD: только полосы окон по этажам
        # дальний LOD: окна парами — часть горит вечером (WindowLit), остальные тёмные; полосы целиком горели «стеной»
        for f in range(floors):
            y = 0.8 + f * fh + fh * 0.55
            for k in range(0, cols, 2):
                n = min(2, cols - k)
                x = x0 + (k + (n - 1) / 2) * bay
                d.bx((x, y, hz + 0.02), (n * bay - 0.7, fh * 0.42, 0.04), lit_key() if lit.random() < 0.3 else "WindowFar")
                d.bx((x, y, -hz - 0.02), (n * bay - 0.9, fh * 0.4, 0.04), lit_key() if lit.random() < 0.3 else "WindowFar")
        return
    for f in range(floors):
        y = 0.8 + f * fh
        if lod == 0 and f > 0:
            d.bx((0, y, hz + 0.015), (W, 0.06, 0.03), "ConcreteDark")       # горизонтальный шов
        for k in range(cols):
            x = x0 + k * bay
            if k == core:
                d.bx((x, y + fh * 0.5, hz + 0.03), (0.9, fh * 0.35, 0.06), win(0.8))  # окно лестницы
                continue
            ground_shop = shops and f == 0
            if ground_shop:
                d.bx((x, y + 1.3, hz + 0.03), (bay - 0.6, 2.2, 0.06), win(0.75))   # витрина магазина
                if lod == 0:
                    d.bx((x, y + 2.7, hz + 0.2), (bay - 0.3, 0.12, 0.45), rng.choice(("MarketBlue", "ClothRed", "ClothGreen", "Orange")))
                    # вывеска: светящаяся полоса над витриной (неон розовый/синий или тёплая лампа)
                    d.bx((x, y + 2.95, hz + 0.42), (bay - 0.9, 0.08, 0.05), look.choice(("LedRose", "LedBlue", "BulbAmber", "LedGlow")))
                continue
            loggia = f > 0 and rng.random() < loggia_rate
            if loggia:
                # лоджия: плита, экран, частично застеклена или с бельём
                d.bx((x, y + 0.08, hz + 0.6), (bay - 0.4, 0.16, 1.2), "Concrete")
                d.bx((x, y + 0.6, hz + 1.18), (bay - 0.4, 1.0, 0.06), accent if rng.random() < 0.5 else "Concrete")
                d.bx((x, y + fh * 0.55, hz + 0.02), (bay - 0.9, fh * 0.55, 0.04), win())
                if lod == 0:
                    if rng.random() < 0.5:
                        d.bx((x, y + 1.45, hz + 1.17), (bay - 0.45, 0.7, 0.03), "GlassDark")  # застеклили
                    elif rng.random() < 0.6:
                        cl = rng.choice(("ClothWhite", "ClothBlue", "ClothRed", "ClothYellow"))
                        d.bx((x - 0.3, y + 1.35, hz + 1.0), (0.5, 0.4, 0.02), cl)          # бельё
            else:
                ww = bay * 0.48
                d.bx((x, y + fh * 0.55, hz + 0.02), (ww, fh * 0.5, 0.04), win())
                if lod == 0:
                    d.bx((x, y + fh * 0.28, hz + 0.08), (ww + 0.2, 0.08, 0.16), "Concrete")  # подоконник
                    if look.random() < wear * 0.7:                                          # потёк под окном
                        sh = look.uniform(0.6, 1.6)
                        d.bx((x + look.uniform(-0.3, 0.3), y + fh * 0.28 - sh / 2, hz + 0.045), (look.uniform(0.18, 0.4), sh, 0.01), look.choice(("StainDark", "StainDark", "RustStreak")))
                    if f > 0 and rng.random() < ac_rate:                                       # кондиционер
                        d.bx((x + ww / 2 + 0.35, y + fh * 0.45, hz + 0.22), (0.7, 0.45, 0.4), "ClothWhite")
    # задний фасад (кухни): простая сетка окон, часть горит вечером — с базара многие дома видны со спины
    for f in range(1, floors):
        y = 0.8 + f * fh
        for k in range(cols):
            d.bx((x0 + k * bay, y + fh * 0.55, -hz - 0.02), (bay * 0.42, fh * 0.48, 0.04), win(0.34))
    # лестничная клетка: выступ по всей высоте + козырёк подъезда
    xc = x0 + core * bay
    d.bx((xc, 0.8 + (H - 0.8) / 2, hz + 0.25), (bay * 0.55, H - 0.8, 0.5), accent)
    if not shops:
        d.bx((xc, 1.5, hz + 0.51), (1.3, 2.1, 0.04), "WoodDark")           # дверь
        d.bx((xc, 2.75, hz + 1.0), (2.4, 0.15, 1.6), "Concrete")            # козырёк
    if mosaic:
        # торец-мозаика: абстрактный орнамент из плиток (как ташкентские панно 70-х), без надписей
        tiles = ("Turquoise", "Cobalt", "Gold", "Cream", "RishtanTurq")
        side = W / 2 + 0.03
        n = 6 if lod == 0 else 3
        span = (Dp - 2.0) / n
        for i in range(n):
            for j in range(n * 2):
                key = tiles[(i * 3 + j * 2 + (i * j) % 3) % len(tiles)]
                zz = -Dp / 2 + 1.0 + (i + 0.5) * span
                yy = H * 0.3 + (j + 0.5) * (H * 0.6 / (n * 2))
                d.bx((side, yy, zz), (0.04, H * 0.6 / (n * 2) - 0.05, span - 0.05), key)
    if lod == 0:
        # потёки копоти под парапетом
        for i in range(int(4 + wear * 8)):
            xs = look.uniform(-W / 2 + 1, W / 2 - 1)
            sh = look.uniform(1.0, 4.0)
            d.bx((xs, H - sh / 2, hz + 0.045), (look.uniform(0.3, 0.9), sh, 0.01), "SootDark")
        # дверь подъезда: лампа над ней горит вечером
        d.bx((xc, 2.55 + (0 if not shops else 1.0), hz + 0.56), (0.22, 0.14, 0.12), "BulbGlow")
        # крыша: будки выхода, антенны, бак
        d.bx((W * 0.25, H + 1.4, -1.0), (2.4, 2.0, 2.4), "Concrete")
        d.bx((-W * 0.3, H + 1.2, 0.5), (1.6, 1.4, 1.6), "Concrete")
        for i in range(3):
            xa = rng.uniform(-W / 2 + 2, W / 2 - 2)
            d.beam((xa, H + 0.7, rng.uniform(-2, 2)), (xa, H + 2.8, 0), 0.05, 0.05, "CastIron")
        for i in range(look.randint(2, 6)):                                  # спутниковые тарелки: на крыше и торце, разные
            xa = look.uniform(-W / 2 + 3, W / 2 - 3)
            r = look.uniform(0.3, 0.55)
            d.cyl_y((xa, H + 1.0 + look.uniform(0, 0.4), hz - look.uniform(0.4, 1.2)), r, 0.07, 10, look.choice(("ClothWhite", "Concrete", "ClothWhite")), r1=r * 0.7)
            d.beam((xa, H + 0.7, hz - 0.8), (xa, H + 1.05, hz - 0.8), 0.03, 0.03, "CastIron")
        if look.random() < 0.7:                                              # водонапорный бак на ножках
            xt = look.uniform(-W / 2 + 4, W / 2 - 4)
            d.cyl_y((xt, H + 1.6, -hz + 2.2), 0.9, 1.1, 10, look.choice(("RustStreak", "CastIron", "Concrete")), r1=0.9)
            for sx in (-0.6, 0.6):
                d.beam((xt + sx, H + 0.7, -hz + 2.2), (xt + sx, H + 1.6, -hz + 2.2), 0.05, 0.05, "CastIron")
        if look.random() < 0.5:                                              # ряд солнечных панелей/ящиков вентиляции
            xv = look.uniform(-W / 2 + 4, W / 2 - 6)
            d.bx((xv, H + 1.0, hz - 2.0), (look.uniform(2.0, 4.0), 0.6, 0.9), "ConcreteDark")


def b_panel9(d):
    """Девятиэтажка 36 м: молочная, глубокие бирюзовые лоджии, мозаика на торце."""
    _block(d, 36.0, 28.0, 12.0, 9, 3.0, "MilkWall", "TealDeep", 11, mosaic=True)


def b_panel9b(d):
    """Девятиэтажка 36 м: глиняная, выгоревший терракот лоджий, магазины на первом этаже."""
    _block(d, 36.0, 28.0, 12.0, 9, 3.0, "ClayWall", "SunBrick", 23, loggia_rate=0.5, shops=True)


def b_panel5(d):
    """Пятиэтажка 40 м: выгоревший терракот с молочными лоджиями."""
    _block(d, 40.0, 15.5, 12.0, 5, 3.2, "SunBrick", "MilkWall", 37, loggia_rate=0.45)


def b_panel5b(d):
    """Пятиэтажка 30 м: охристая, кобальтовая кромка, магазины внизу, мозаика."""
    _block(d, 30.0, 15.5, 12.0, 5, 3.0, "OchreWall", "CobaltMaj", 41, shops=True, mosaic=True)


def b_tower(d):
    """Башня 16 этажей 18 м: для силуэта горизонта, ставится во второй ряд."""
    _block(d, 18.0, 46.0, 16.0, 16, 3.0, "ClayWall", "TealDeep", 53, loggia_rate=0.25)
    if d.lod < 2:
        d.bx((0, 47.6, 0), (6.0, 2.5, 6.0), "Concrete")                    # машинное отделение лифта


def b_tv_tower(d):
    """Телебашня на горизонте (образ, не копия): ствол, три наклонные опоры, площадки-«тарелки», красно-белая антенна. Высота 130 м."""
    n = (16, 10, 6)[d.lod]
    def shaft(y0, y1, r0, r1, key):
        d.cyl_y((0, y0, 0), r0, y1 - y0, n, key, r1=r1)
    d.cyl_y((0, 0, 0), 15.0, 1.6, n, "Concrete", r1=14.0)
    d.cyl_y((0, 1.6, 0), 9.0, 5.0, n, "GlassClear" if d.lod == 0 else "TealDeep", r1=8.4)
    d.cyl_y((0, 6.6, 0), 9.6, 0.8, n, "Concrete")
    shaft(7.0, 74.0, 3.4, 2.2, "Concrete")
    for k in range(3):
        a = math.radians(30 + 120 * k)
        p0, p1 = (math.sin(a) * 24, 0, math.cos(a) * 24), (math.sin(a) * 1.8, 50, math.cos(a) * 1.8)
        d.tb(p0, p1, 1.7, max(6, n // 2), "Concrete", r1=1.0)
        d.bx((p0[0], 0.6, p0[2]), (5.0, 1.2, 5.0), "Concrete", math.degrees(a))
        if d.lod == 0:                                              # распорки опоры к стволу
            for t in (0.35, 0.65):
                q = [p0[i] + (p1[i] - p0[i]) * t for i in range(3)]
                d.tb(q, (0, q[1], 0), 0.45, 5, "Metal")
    for y, r in ((38.0, 5.2), (43.5, 7.4), (47.5, 6.0), (72.0, 4.6)):      # площадки
        d.cyl_y((0, y - 1.2, 0), r * 0.72, 1.2, n, "Concrete", r1=r)
        d.cyl_y((0, y, 0), r, 1.7, n, "WindowLitWhite", r1=r)
        d.cyl_y((0, y + 1.7, 0), r + 0.3, 0.5, n, "TealDeep", r1=r * 0.8)
    y, r = 74.0, 1.9
    for i in range(8):                                             # антенна: красно-белые пояса
        h = 7.0
        shaft(y, y + h, r, r * 0.8, "ClothRed" if i % 2 == 0 else "Porcelain")
        y, r = y + h, r * 0.8
    if d.lod < 2:
        for yy in (74.5, 102.0, y):
            d.bl((0, yy, 0), 0.9, "Ember", sub=1)                    # заградительные огни


def b_alley_gate(d):
    """Ворота в тупике проулка 3 м: кирпичная стена, железная калитка, виноград сверху."""
    lod = d.lod
    W, H = 3.4, 4.6
    d.bx((0, H / 2, 0), (W, H, 0.4), "Terracotta")
    d.bx((0, H + 0.1, 0), (W + 0.1, 0.2, 0.5), "Concrete")
    d.bx((0, 1.1, 0.21), (1.2, 2.2, 0.04), "MarketBlue")                    # калитка
    if lod == 0:
        for k in range(5):
            d.bx((-0.5 + k * 0.25, 1.1, 0.24), (0.04, 2.1, 0.03), "CastIron")
        d.bx((0.45, 1.1, 0.25), (0.06, 0.12, 0.05), "Gold")                # ручка
        for y in (0.6, 1.4, 2.2, 3.0, 3.8):                                 # кирпичные пояса
            d.bx((0, y, 0.205), (W, 0.04, 0.02), "ClayDark")
    # виноград по верху стены
    rng = random.Random(7)
    n = 7 if lod == 0 else 3
    for i in range(n):
        d.bl((-W / 2 + (i + 0.5) * W / n, H + 0.35, rng.uniform(-0.1, 0.3)), 0.45, "Leaf" if i % 2 else "LeafDeep", sub=1 if lod == 0 else 0)


# ===================================================================== реестр
ASSETS = {
    "Backdrop_Panel9": (b_panel9, 3),
    "Backdrop_Panel9B": (b_panel9b, 3),
    "Backdrop_Panel5": (b_panel5, 3),
    "Backdrop_Panel5B": (b_panel5b, 3),
    "Backdrop_TvTower": (b_tv_tower, 3),
    "Backdrop_Tower": (b_tower, 3),
    "Alley_Gate": (b_alley_gate, 2),
}


def build(col, name, lod):
    d = D(lod=lod, seed=zlib.crc32(name.encode()))
    ASSETS[name][0](d)
    return d.finish_obj(f"SM_{name}_LOD{lod}", col)


def stats(names=None):
    print(f"{'asset':24s} {'LOD0':>6s} {'LOD1':>6s} {'LOD2':>6s}  minY")
    for name in names or ASSETS:
        col = fresh_col("Backdrop")
        objs = [build(col, name, lod) for lod in range(ASSETS[name][1])]
        t = [tris(o) for o in objs]
        my = min(min_y(o) for o in objs)
        flag = "" if abs(my) < 0.01 else "  <-- minY!"
        print(f"{name:24s} " + " ".join(f"{x:6d}" for x in t + [0] * (3 - len(t))) + f"  {my:+.3f}{flag}")


def export_all(names=None):
    written = []
    for name in names or ASSETS:
        col = fresh_col("Backdrop")
        objs = [build(col, name, lod) for lod in range(ASSETS[name][1])]
        path = os.path.join(OUT_DIR, f"SM_{name}.fbx")
        L.export_fbx(objs, path)
        written.append((os.path.relpath(path, L.ROOT), [tris(o) for o in objs]))
    print("EXPORTED", len(written))
    for p, t in written:
        print("  ", p, t)


def render():
    import render_previews as RP
    RP.fresh()
    col = L.reset_collection("Preview")
    RP.studio(col, 90.0)
    items = [("Backdrop_Panel9", -40, 0), ("Backdrop_Panel5", 0, 0), ("Backdrop_Panel9B", 40, 0),
             ("Backdrop_Tower", -20, -22), ("Backdrop_Panel5B", 20, -22), ("Alley_Gate", 0, 14)]
    for i, (name, x, z) in enumerate(items):
        ob = build(col, name, 0)
        ob.name = f"{name}_{i}"
        ob.location = L.U(x, 0, z)
    return RP.shoot(f"{RENDER_SUB}/01_blocks", L.U(25, 22, 75), L.U(0, 14, -5), lens=28, res=(1400, 900), clay=False)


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
