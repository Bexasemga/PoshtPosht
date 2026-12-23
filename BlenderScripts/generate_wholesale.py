"""Оптовка Чорсу: склад, погрузочная платформа, «Дамасы», грузовики, паллеты с грузом, будки поставщиков.

Модели заменяют серые блоки greybox (ChorsuGreyboxBuilder.BuildWholesale) один в один по габаритам:
коллайдеры остаются у greybox, у моделей коллайдеров нет — поэтому габариты здесь совпадают с размерами коробок.

Запуск (headless):
  Blender -b -P generate_wholesale.py                -- stats
  Blender -b -P generate_wholesale.py -- export       (FBX -> Assets/_Project/Art/Models/Environment/Wholesale/)
  Blender -b -P generate_wholesale.py -- render       (превью -> Blender/Renders/wholesale/)

Соглашения — как в generate_props: координаты Unity, «лицо» модели смотрит в +Z, pivot на земле в центре основания,
цвета — существующие ключи палитры (новых ключей нет, атлас не меняется), LOD0..LOD2, SM_<Имя>_LOD<n>.
"""
import math
import os
import sys
import zlib

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import posht_lib as L  # noqa: E402
import posht_text as TX  # noqa: E402
from generate_props import D, tris, min_y, fresh_col  # noqa: E402

OUT_DIR = os.path.join(L.UNITY_MODELS, "Environment", "Wholesale")
RENDER_SUB = "wholesale"


# ===================================================================== склад 34 × 8 × 8
def b_warehouse(d):
    """Склад: цоколь, стены с рёбрами, три рольставни на уровне платформы (1.2 м), козырёк, ленточные окна, вывеска."""
    lod = d.lod
    W, H, Dp = 34.0, 8.0, 8.0
    hz = Dp / 2
    d.bx((0, 0.3, 0), (W, 0.6, Dp), "ConcreteDark")                     # цоколь
    d.bx((0, 0.6 + (H - 0.9) / 2, 0), (W - 0.1, H - 0.9, Dp - 0.1), "Cream")  # стены
    d.bx((0, H - 0.15, 0), (W + 0.5, 0.3, Dp + 0.5), "ConcreteDark")     # карниз/крыша
    if lod < 2:
        d.bx((0, H + 0.05, 0), (W - 0.6, 0.12, Dp - 0.6), "Concrete")    # кровля
        # пояс над воротами и по торцам
        d.bx((0, 5.6, hz - 0.02), (W - 0.1, 0.25, 0.08), "Terracotta")
    doors = (-11.0, 0.0, 11.0)
    for x in doors:
        d.bx((x, 1.2 + 1.8, hz + 0.01), (4.0, 3.6, 0.06), "Metal")       # рольставня
        d.bx((x, 1.2 + 3.7, hz + 0.05), (4.4, 0.25, 0.12), "Orange")     # притолока
        for s in (-1, 1):
            d.bx((x + s * 2.1, 1.2 + 1.8, hz + 0.05), (0.2, 3.6, 0.12), "Orange")
        if lod == 0:
            for k in range(1, 12):
                d.bx((x, 1.2 + k * 0.3, hz + 0.045), (3.9, 0.025, 0.02), "CastIron")  # ламели
            d.bx((x, 1.2 + 0.12, hz + 0.05), (3.9, 0.06, 0.04), "ChalkYellow")
        # козырёк над воротами
        if lod < 2:
            d.bx((x, 5.15, hz + 0.9), (5.2, 0.12, 1.8), "MarketBlue")
            for s in (-1, 1):
                d.beam((x + s * 2.4, 4.85, hz + 0.02), (x + s * 2.4, 5.1, hz + 1.7), 0.06, 0.06, "CastIron")
    # ленточные окна между воротами и на торцах
    for x0, x1 in ((-16.2, -13.6), (-8.4, -2.6), (2.6, 8.4), (13.6, 16.2)):
        d.bx(((x0 + x1) / 2, 6.6, hz + 0.02), (x1 - x0, 0.9, 0.06), "GlassDark")
        if lod == 0:
            n = max(1, int((x1 - x0) / 1.2))
            for k in range(1, n):
                d.bx((x0 + (x1 - x0) * k / n, 6.6, hz + 0.05), (0.06, 0.9, 0.04), "Cream")
    # вывеска без текста
    d.bx((0, 7.15, hz + 0.08), (9.0, 0.9, 0.12), "ClothWhite")
    if lod < 2:
        d.bx((0, 7.15, hz + 0.05), (9.3, 1.1, 0.06), "Turquoise")
    if lod == 0:
        TX.put(d.face, "ULGURJI SAVDO", (0, 7.15, hz + 0.145), 0.6, 8.4, d.k("ClothBlue"))
    # вертикальные рёбра «профнастила» на фасаде и торцах
    if lod == 0:
        for i in range(-16, 17, 2):
            if any(abs(i - x) < 2.4 for x in doors):
                continue
            d.bx((i, 3.2, hz + 0.02), (0.08, 4.6, 0.04), "Sand")
        for s in (-1, 1):
            for z in range(-3, 4, 2):
                d.bx((s * (W / 2 + 0.0), 4.0, z), (0.04, 6.6, 0.08), "Sand")
        # водостоки
        for x in (-16.6, 16.6):
            d.tb((x, 0.6, hz + 0.1), (x, H - 0.3, hz + 0.1), 0.07, 6, "Metal")
        # кондиционеры и фонари над воротами
        for x in doors:
            d.bx((x, 5.45, hz - 0.01), (0.25, 0.12, 0.25), "BulbGlow")
        d.bx((-14.5, 3.6, hz + 0.25), (0.9, 0.6, 0.45), "ClothWhite")
        d.bx((14.5, 3.6, hz + 0.25), (0.9, 0.6, 0.45), "ClothWhite")


# ===================================================================== погрузочная платформа 30 × 1.2 × 6
def b_dock(d):
    """Бетонная рампа: металлический уголок по краю, жёлто-чёрная разметка, резиновые отбойники, лестница-ступени."""
    lod = d.lod
    W, H, Dp = 30.0, 1.2, 6.0
    hz = Dp / 2
    d.bx((0, H / 2, 0), (W, H, Dp), "Concrete")
    d.bx((0, H - 0.03, hz - 0.03), (W, 0.06, 0.06), "Metal")             # уголок
    if lod < 2:
        d.bx((0, H + 0.005, hz - 0.2), (W - 0.2, 0.01, 0.3), "ChalkYellow")  # полоса
        if lod == 0:
            for i in range(30):
                d.bx((-W / 2 + 0.5 + i, H + 0.012, hz - 0.2), (0.35, 0.01, 0.3), "Rubber", yaw=35)
        for x in range(-13, 14, 3):
            d.bx((x, 0.75, hz + 0.08), (0.5, 0.35, 0.16), "Rubber")       # отбойники
        d.bx((0, 0.04, hz + 0.02), (W, 0.08, 0.05), "ConcreteDark")       # затёртый низ
    if lod == 0:
        # потёки и швы
        for x in range(-12, 13, 6):
            d.bx((x, H / 2, hz + 0.005), (0.04, H - 0.1, 0.01), "ConcreteDark")


def b_dockramp(d):
    """Пандус платформы: бетонный клин 8.8 x 1.2 x 4 м (верх у x = 0, спуск к +X), борозды от скольжения, уголок по краям."""
    lod = d.lod
    L_, H, hz = 8.8, 1.2, 2.0
    y = lambda x: H * (1 - x / L_)
    k = d.k("Concrete")
    d.face([(0, H, -hz), (0, H, hz), (L_, 0, hz), (L_, 0, -hz)], k, out=(0, 1, 0))
    for s in (-1, 1):
        d.face([(0, 0, s * hz), (L_, 0, s * hz), (0, H, s * hz)], k, out=(0, 0, s))
        d.beam((0.3, y(0.3) + 0.03, s * (hz - 0.06)), (L_ - 0.1, y(L_ - 0.1) + 0.03, s * (hz - 0.06)), 0.12, 0.06, "ConcreteDark")
    d.face([(0, 0, -hz), (0, 0, hz), (0, H, hz), (0, H, -hz)], k, out=(-1, 0, 0))
    if lod < 2:
        for i in range((26, 9)[lod]):
            x = 0.55 + i * (L_ - 0.9) / (26, 9)[lod]
            d.beam((x, y(x) + 0.002, -hz + 0.2), (x, y(x) + 0.002, hz - 0.2), 0.035, 0.008, "ConcreteDark")


# ===================================================================== «Дамас» 1.5 × 1.9 × 3.5
def b_damas(d, body="ClothWhite"):
    """Микроавтобус-«Дамас» (без марки): короткий капот, высокая крыша, сдвижная дверь, багажник на крыше."""
    lod = d.lod
    ws = (10, 8, 6)[lod]
    R = 0.25
    d.bx((0, 0.42, 0), (1.42, 0.22, 3.3), "Rubber")                       # пороги/днище
    d.bx((0, 1.05, -0.25), (1.46, 1.1, 2.9), body)                       # кузов
    d.bx((0, 0.78, 1.45), (1.44, 0.56, 0.6), body)                        # «нос»
    # лобовое стекло — наклонная плита
    d.obox((0, 1.35, 1.38), [(0.71, 0, 0), (0, 0.27, -0.12), (0, 0.02, 0.04)], "GlassDark")
    d.bx((0, 1.62, -0.25), (1.44, 0.05, 2.9), body)                       # крыша
    # окна по бортам и сзади
    for s in (-1, 1):
        d.bx((s * 0.735, 1.32, -0.2), (0.02, 0.42, 2.4), "GlassDark")
    d.bx((0, 1.3, -1.705), (1.2, 0.5, 0.02), "GlassDark")
    if lod < 2:
        d.bx((0, 0.62, 1.76), (1.44, 0.14, 0.08), "Metal")                # бампер
        d.bx((0, 0.62, -1.72), (1.44, 0.14, 0.08), "Metal")
        for s in (-1, 1):
            d.bx((s * 0.55, 0.88, 1.755), (0.22, 0.14, 0.03), "Cream")    # фары
            d.bx((s * 0.62, 0.95, -1.71), (0.12, 0.22, 0.03), "ClothRed") # фонари
        d.bx((0, 0.78, 1.755), (0.5, 0.12, 0.02), "CastIron")             # решётка
        # багажник на крыше
        for x in (-0.55, 0.55):
            d.bx((x, 1.72, -0.3), (0.04, 0.04, 2.2), "CastIron")
        for z in (-1.3, -0.3, 0.7):
            d.bx((0, 1.72, z), (1.14, 0.04, 0.04), "CastIron")
    if lod == 0:
        d.bx((0.735, 0.95, 0.1), (0.02, 0.02, 1.0), "CastIron")           # полоз сдвижной двери
        d.bx((0.74, 0.9, 0.4), (0.02, 0.03, 0.12), "Metal")               # ручка
        for s in (-1, 1):
            d.bx((s * 0.79, 1.22, 1.15), (0.04, 0.12, 0.08), "CastIron")  # зеркала
        # мешок и коробки на багажнике
        d.bx((-0.15, 1.86, -0.6), (0.6, 0.24, 0.5), "Burlap")
        d.bx((0.3, 1.84, 0.2), (0.4, 0.2, 0.4), "Sand")
        d.bx((0, 0.62, -1.765), (0.36, 0.1, 0.01), "ClothWhite")          # номер без текста
    for z in (1.1, -1.15):
        for s in (-1, 1):
            d.wheel((s * 0.64, R, z), R, 0.17, ws, "Rubber", "Metal" if lod < 2 else None, hub_r=0.11)


def b_damas_a(d):
    b_damas(d, "ClothWhite")


def b_damas_b(d):
    b_damas(d, "Cream")


# ===================================================================== грузовик 2.3 × 3 × 6.5
def b_truck_cargo(d):
    """Средний грузовик: кабина, рама, кузов под тентом, двускатные задние колёса."""
    lod = d.lod
    ws = (12, 8, 6)[lod]
    R = 0.47
    L0 = 6.5
    d.bx((0, 0.72, -0.1), (1.0, 0.25, L0 - 0.4), "Rubber")                # рама
    # кабина
    d.bx((0, 1.55, 2.35), (2.25, 1.55, 1.7), "MarketBlue")
    d.bx((0, 2.45, 2.4), (2.2, 0.25, 1.55), "MarketBlue")
    d.bx((0, 1.0, 3.18), (2.3, 0.35, 0.15), "Metal")                      # бампер
    d.obox((0, 2.0, 3.215), [(1.0, 0, 0), (0, 0.38, -0.05), (0, 0, 0.02)], "GlassDark")
    for s in (-1, 1):
        d.bx((s * 1.13, 2.0, 2.45), (0.02, 0.55, 0.9), "GlassDark")
    if lod < 2:
        d.bx((0, 1.35, 3.22), (1.3, 0.35, 0.03), "CastIron")              # решётка
        for s in (-1, 1):
            d.bx((s * 0.85, 1.35, 3.23), (0.28, 0.2, 0.03), "Cream")
            d.bx((s * 1.22, 2.0, 3.0), (0.05, 0.35, 0.1), "CastIron")     # зеркала
            d.bx((s * 1.16, 1.1, 2.3), (0.1, 0.35, 0.4), "Metal")         # бак/ступенька
        d.bx((0, 2.62, 2.6), (1.4, 0.08, 0.5), "ClothWhite")              # обтекатель-козырёк
    # кузов с тентом
    bz, bl = -0.85, 4.6
    d.bx((0, 1.05, bz), (2.3, 0.18, bl), "WoodMid")                       # пол
    d.bx((0, 1.4, bz), (2.3, 0.55, bl), "WoodDark")                       # борта
    d.bx((0, 2.35, bz), (2.24, 1.35, bl - 0.06), "ClothGreen")            # тент
    if lod < 2:
        d.bx((0, 3.0, bz), (2.3, 0.04, bl), "ClothGreen")                 # верх тента (до 3.0 м)
        for z in (bz - bl / 2 + 0.05, bz + bl / 2 - 0.05):
            d.bx((0, 2.35, z), (2.1, 1.25, 0.03), "Olive")
        for s in (-1, 1):
            d.bx((s * 1.16, 1.4, bz), (0.02, 0.1, bl), "Metal")           # полоса по борту
            d.bx((s * 0.9, 0.95, bz - bl / 2 - 0.02), (0.18, 0.1, 0.03), "ClothRed")
    if lod == 0:
        for z in (bz - 1.5, bz, bz + 1.5):
            for s in (-1, 1):
                d.bx((s * 1.125, 2.35, z), (0.02, 1.2, 0.05), "Rope")     # стяжки тента
        d.bx((0, 1.15, bz - bl / 2 - 0.06), (0.6, 0.18, 0.02), "ClothWhite")  # номер
    for z, dual in ((2.2, False), (-1.6, True), (-2.6, True)):
        for s in (-1, 1):
            x = s * (0.82 if not dual else 0.78)
            w = 0.3 if not dual else 0.5
            d.wheel((x, R, z), R, w, ws, "Rubber", "Metal" if lod < 2 else None, hub_r=0.2)


# ===================================================================== паллеты 1.2 × h × 1.2
def _pallet(d):
    lod = d.lod
    d.bx((0, 0.13, 0), (1.2, 0.03, 1.2), "WoodLight")                     # настил
    if lod < 2:
        for x in (-0.5, 0.0, 0.5):
            d.bx((x, 0.06, 0), (0.12, 0.12, 1.2), "WoodMid")               # бруски
    else:
        d.bx((0, 0.06, 0), (1.2, 0.12, 1.2), "WoodMid")


def _load(d, h, seed):
    """Груз на паллете до высоты h: ящики (картон/зелёные) или мешки, слоями по 0.4 м."""
    lod = d.lod
    _pallet(d)
    y = 0.15
    layers = max(1, int(round((h - 0.15) / 0.4 + 0.25)))
    lh = (h - 0.15) / layers
    for li in range(layers):
        kind = (seed + li) % 3
        if lod == 2:
            d.bx((0, y + lh / 2, 0), (1.16, lh - 0.01, 1.16), ("Sand", "CrateGreen", "Burlap")[kind])
        elif kind == 0:   # картонные коробки 2×2
            for x in (-0.29, 0.29):
                for z in (-0.29, 0.29):
                    d.bx((x, y + lh / 2, z), (0.56, lh - 0.02, 0.56), "Sand")
                    if lod == 0:
                        d.bx((x, y + lh - 0.01, z), (0.57, 0.012, 0.08), "ChalkYellow")  # скотч
        elif kind == 1:   # пластиковые ящики с овощами
            for x in (-0.3, 0.3):
                d.bx((x, y + lh / 2, 0), (0.58, lh - 0.02, 1.16), "CrateGreen")
                if lod == 0:
                    d.bx((x, y + lh - 0.04, 0), (0.5, 0.04, 1.06), ("Tomato", "Carrot", "AppleGreen", "PepperYellow")[(seed + li + int(x > 0)) % 4])
        else:             # мешки
            for x in (-0.3, 0.3):
                d.sp((x, y + lh / 2, 0), 0.5, "Burlap", segs=(8, 6)[lod], rings=(5, 4)[lod],
                     sc=(0.58, lh / 0.5 * 0.48, 1.1), floor=y, ceil=y + lh)
        y += lh


def b_pallet_1(d): _load(d, 0.4, 0)
def b_pallet_2(d): _load(d, 0.8, 1)
def b_pallet_3(d): _load(d, 1.2, 2)
def b_pallet_4(d): _load(d, 1.6, 3)


# ===================================================================== будка поставщика 3 × 2.5 × 3
def b_booth(d):
    """Будка поставщика: стены, окно-прилавок на +Z с откидным козырьком, дверь сбоку, весы и тетрадь на прилавке."""
    lod = d.lod
    S, H = 3.0, 2.5
    d.bx((0, 0.05, 0), (S, 0.1, S), "ConcreteDark")
    d.bx((0, 1.25, -0.15), (S - 0.1, 2.3, S - 0.4), "Turquoise")          # корпус
    d.bx((0, 0.45, S / 2 - 0.2), (S - 0.1, 0.9, 0.2), "Turquoise")        # под прилавком
    d.bx((0, 2.05, S / 2 - 0.2), (S - 0.1, 0.7, 0.2), "Turquoise")        # над окном
    for s in (-1, 1):
        d.bx((s * (S / 2 - 0.15), 1.25, S / 2 - 0.2), (0.2, 2.3, 0.2), "Turquoise")
    d.bx((0, 1.3, S / 2 - 0.25), (S - 0.4, 0.8, 0.02), "GlassDark")      # проём (тёмный интерьер)
    d.bx((0, 0.93, S / 2), (S - 0.1, 0.06, 0.4), "WoodLight")            # прилавок
    d.bx((0, H - 0.05, 0), (S + 0.2, 0.1, S + 0.2), "ConcreteDark")       # крыша
    if lod < 2:
        d.obox((0, 1.95, S / 2 + 0.45), [(S / 2, 0, 0), (0, -0.12, 0.45), (0, 0.03, 0.0)], "ClothRed")  # козырёк
        d.bx((0, 2.27, S / 2 + 0.02), (2.2, 0.35, 0.05), "ClothWhite")
        if lod == 0:
            TX.put(d.face, "OZIQ-OVQAT", (0, 2.27, S / 2 + 0.047), 0.2, 2.0, d.k("ClothRed"))
        d.bx((S / 2 + 0.01, 1.0, -0.4), (0.02, 1.95, 0.85), "WoodDark")   # дверь
    if lod == 0:
        d.bx((S / 2 + 0.03, 1.0, -0.1), (0.03, 0.05, 0.12), "Metal")
        d.bx((-0.8, 1.02, S / 2), (0.32, 0.1, 0.26), "Metal")             # весы
        d.bx((-0.8, 1.08, S / 2), (0.26, 0.015, 0.2), "Silver")
        d.bx((0.6, 0.97, S / 2 + 0.05), (0.3, 0.02, 0.22), "ClothWhite")  # тетрадь
        d.bx((0.2, 1.06, S / 2 - 0.05), (0.3, 0.2, 0.25), "Sand")         # коробка
        d.bx((0, 1.75, S / 2 - 0.22), (0.18, 0.18, 0.04), "BulbGlow")     # лампа внутри
        d.bx((0, H + 0.1, -0.8), (0.7, 0.4, 0.5), "ClothWhite")           # кондиционер
        for s in (-1, 1):
            d.sp((s * 1.0, 0.25, S / 2 + 0.55), 0.3, "Burlap", segs=6, rings=4, sc=(1, 0.85, 0.8), floor=0.0)
    # --- задняя и боковые стенки (видны с дороги); всё в пределах коллайдера greybox (|x|, |z| <= 1.5)
    zb = -0.15 - (S - 0.4) / 2           # задняя стена корпуса (-1.45)
    d.bx((0, 0.25, zb - 0.01), (S - 0.1, 0.3, 0.02), "ConcreteDark")     # цокольная полоса
    for s in (-1, 1):
        d.bx((s * (S / 2 - 0.04), 0.25, -0.15), (0.02, 0.3, S - 0.4), "ConcreteDark")
    d.bx((-0.45, 1.55, zb - 0.02), (0.8, 0.6, 0.03), "WoodLight")        # окошко: рама
    d.bx((-0.45, 1.55, zb - 0.035), (0.68, 0.48, 0.01), "GlassDark")
    if lod < 2:
        d.bx((0.6, 1.95, zb - 0.03), (0.7, 0.45, 0.05), "ClothWhite")     # внешний блок кондиционера
        d.tb((-1.2, 0.4, zb - 0.04), (-1.2, H + 0.45, zb - 0.04), 0.05, 6, "Metal")  # труба буржуйки
        d.bx((0.95, 1.2, zb - 0.03), (0.3, 0.4, 0.05), "Metal")           # электрощиток
    if lod == 0:
        d.bx((-0.45, 1.23, zb - 0.05), (0.9, 0.05, 0.08), "WoodLight")    # подоконник
        for k in range(5):                                               # решётка кондиционера
            d.bx((0.6, 1.79 + k * 0.08, zb - 0.06), (0.62, 0.015, 0.01), "Metal")
        d.bx((-1.2, H + 0.5, zb - 0.04), (0.2, 0.05, 0.2), "CastIron")    # колпак трубы
        d.tb((0.95, 1.4, zb - 0.06), (0.95, H - 0.1, zb - 0.06), 0.012, 3, "Rubber")  # кабель
        d.bx((0.95, 1.2, zb - 0.06), (0.12, 0.12, 0.01), "ChalkYellow")   # знак на щитке
        for s in (-1, 1):                                                # плакаты на боках без текста
            d.bx((s * (S / 2 - 0.035), 1.5, 0.6 if s > 0 else 0.3), (0.01, 0.7, 0.5), "ClothYellow" if s < 0 else "ClothBlue")


# ===================================================================== реестр
ASSETS = {
    # имя: (строитель, число LOD, группа превью)
    "Wholesale_Warehouse": (b_warehouse, 3, "big"),
    "Wholesale_Dock": (b_dock, 3, "big"),
    "Wholesale_DockRamp": (b_dockramp, 3, "big"),
    "Damas_A": (b_damas_a, 3, "vehicles"),
    "Damas_B": (b_damas_b, 3, "vehicles"),
    "Truck_Cargo": (b_truck_cargo, 3, "vehicles"),
    "Pallet_Load_1": (b_pallet_1, 3, "small"),
    "Pallet_Load_2": (b_pallet_2, 3, "small"),
    "Pallet_Load_3": (b_pallet_3, 3, "small"),
    "Pallet_Load_4": (b_pallet_4, 3, "small"),
    "SupplierBooth": (b_booth, 3, "small"),
}


def build(col, name, lod):
    d = D(lod=lod, seed=zlib.crc32(name.encode()))
    ASSETS[name][0](d)
    return d.finish_obj(f"SM_{name}_LOD{lod}", col)


def stats(names=None):
    print(f"{'asset':24s} {'LOD0':>6s} {'LOD1':>6s} {'LOD2':>6s}  minY")
    for name in names or ASSETS:
        col = fresh_col("Wholesale")
        objs = [build(col, name, lod) for lod in range(ASSETS[name][1])]
        t = [tris(o) for o in objs]
        my = min(min_y(o) for o in objs)
        flag = "" if abs(my) < 0.01 else "  <-- minY!"
        print(f"{name:24s} " + " ".join(f"{x:6d}" for x in t + [0] * (3 - len(t))) + f"  {my:+.3f}{flag}")


def export_all(names=None):
    written = []
    for name in names or ASSETS:
        col = fresh_col("Wholesale")
        objs = [build(col, name, lod) for lod in range(ASSETS[name][1])]
        path = os.path.join(OUT_DIR, f"SM_{name}.fbx")
        L.export_fbx(objs, path)
        written.append((os.path.relpath(path, L.ROOT), [tris(o) for o in objs]))
    print("EXPORTED", len(written))
    for p, t in written:
        print("  ", p, t)


# ===================================================================== превью: кусок оптовки в сборе
def render():
    import render_previews as RP
    out = []
    RP.fresh()
    col = L.reset_collection("Preview")
    RP.studio(col, 60.0)
    items = [("Wholesale_Warehouse", -5, 7, 180), ("Wholesale_Dock", -5, 0, 180),
             ("Damas_A", -18, -10, 0), ("Damas_B", -12, -10, 0), ("Damas_A", -6, -10, 0),
             ("Truck_Cargo", 10, -22, 90),
             ("Pallet_Load_1", -24, -22, 5), ("Pallet_Load_2", -20, -22, -4), ("Pallet_Load_3", -16, -22, 7),
             ("Pallet_Load_4", -12, -22, -2),
             ("SupplierBooth", 22, -15, -90), ("SupplierBooth", 22, -7, -90)]
    for i, (name, x, z, yaw) in enumerate(items):
        ob = build(col, name, 0)
        ob.name = f"{name}_{i}"
        ob.location = L.U(x, 0, z)
        ob.rotation_euler = (0, 0, math.radians(-yaw))
    out += RP.shoot(f"{RENDER_SUB}/01_overview", L.U(22, 16, -48), L.U(-2, 1.5, -6), lens=30, res=(1400, 900), clay=False)
    # крупные планы
    RP.fresh()
    col = L.reset_collection("Preview")
    RP.studio(col, 16.0)
    for i, (name, x, z, yaw) in enumerate([("Damas_A", -3.2, 0, 30), ("Damas_B", -1.2, 1.5, 30), ("Truck_Cargo", 2.6, -1.0, -35),
                                            ("Pallet_Load_2", -3.0, 4.0, 10), ("Pallet_Load_4", -1.2, 4.6, -8),
                                            ("SupplierBooth", 4.6, 4.2, -30)]):
        ob = build(col, name, 0)
        ob.name = f"{name}_{i}"
        ob.location = L.U(x, 0, z)
        ob.rotation_euler = (0, 0, math.radians(-yaw))
    out += RP.shoot(f"{RENDER_SUB}/02_closeup", L.U(1.0, 4.5, 15.0), L.U(0.5, 1.2, 1.5), lens=30, res=(1400, 900), clay=False)
    # будка сзади и сбоку
    RP.fresh()
    col = L.reset_collection("Preview")
    RP.studio(col, 8.0)
    for i, (x, yaw) in enumerate(((-2.0, 180), (2.0, 90))):
        ob = build(col, "SupplierBooth", 0)
        ob.name = f"Booth_{i}"
        ob.location = L.U(x, 0, 0)
        ob.rotation_euler = (0, 0, math.radians(-yaw))
    out += RP.shoot(f"{RENDER_SUB}/03_booth_back", L.U(1.5, 3.2, 9.0), L.U(0, 1.3, 0), lens=35, res=(1200, 800), clay=False)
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
