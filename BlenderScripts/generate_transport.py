"""Транспорт базара: ишак с аравой (две загрузки), мотоцикл, мотоцикл с коляской, грузовой мото-трицикл,
велосипед с грузом (лепёшки и мешок).

Все модели стилизованные и без марок/логотипов. Соглашения — как в generate_props: координаты Unity,
«перед» модели смотрит в +Z, pivot на земле в центре следа, только существующие ключи палитры, LOD0..LOD1.
FBX кладутся в Environment/Props (рядом с велосипедом и мопедом), их расставляет ChorsuPropsDresser.

Запуск (headless):
  Blender -b -P generate_transport.py                -- stats
  Blender -b -P generate_transport.py -- export
  Blender -b -P generate_transport.py -- render      (превью -> Blender/Renders/transport/)
"""
import math
import os
import sys
import zlib

import bpy

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import posht_lib as L  # noqa: E402
from mathutils import Matrix, Vector  # noqa: E402
from generate_props import D, tris, min_y, fresh_col, _sack, b_bicycle  # noqa: E402
import car_kit as CK  # noqa: E402

OUT_DIR = os.path.join(L.UNITY_MODELS, "Environment", "Props")
RENDER_SUB = "transport"


# ===================================================================== ишак (по частям для оживления)
# Модель собирается из частей: body (туловище, шея, сбруя, повозка) + head (с ушами ear_L/ear_R) + tail
# + ноги leg_FL/FR/BL/BR + колёса wheel_L/wheel_R. У каждой части pivot в шарнире — Unity-скрипт
# DonkeyAnimator крутит их вокруг осей. L = −X (левый бок), F = передние ноги.
def want(d, part):
    return getattr(d, "part", None) in (None, part)


def donkey_pivots(z0):
    """Шарниры частей ишака (Unity-координаты модели) и родитель каждой части."""
    pv = {
        "head": ((0, 1.2, z0 + 0.62), "body"),
        "ear_L": ((-0.05, 1.32, z0 + 0.72), "head"),
        "ear_R": ((0.05, 1.32, z0 + 0.72), "head"),
        "tail": ((0, 0.96, z0 - 0.56), "body"),
    }
    for zn, z in (("F", 0.36), ("B", -0.36)):
        for sn, sx in (("L", -1), ("R", 1)):
            pv[f"leg_{zn}{sn}"] = ((sx * 0.1, 0.76, z0 + z), "body")
            # нижний шарнир: запястье («колено») у передних, скакательный сустав у задних
            jy, jz = JOINT[zn]
            pv[f"shin_{zn}{sn}"] = ((sx * 0.1, jy, z0 + z + jz), f"leg_{zn}{sn}")
    return pv


# Анатомия ног (высота, сдвиг по Z от точки крепления ноги). Передняя — почти прямая колонна:
# предплечье до запястья, пясть, бабка чуть вперёд. Задняя — зигзаг: бедро вперёд-вниз до коленной чашки (stifle),
# голень назад-вниз до скакательного сустава (торчит назад, выше запястья), плюсна вниз к копыту.
JOINT = {"F": (0.34, 0.01), "B": (0.42, -0.09)}
STIFLE = (0.57, 0.07)


def _donkey(d, z0=0.0):
    """Ишак стоя, мордой в +Z; z0 — сдвиг всей фигуры по Z. Серый, светлое брюхо и морда, тёмная грива."""
    lod = d.lod
    sg = (10, 7)[lod]
    G, Lt, Dk = "Stone", "HairGrey", "Hair"
    with d.at((0, 0, z0)):
        if want(d, "body"):
            d.sp((0, 0.82, 0), 1.0, G, segs=sg, rings=6, sc=(0.21, 0.24, 0.52))          # туловище
            d.sp((0, 0.74, 0.02), 1.0, Lt, segs=sg, rings=5, sc=(0.17, 0.16, 0.42))      # светлое брюхо
            d.sp((0, 0.86, -0.38), 1.0, G, segs=sg, rings=5, sc=(0.2, 0.22, 0.2))        # круп
            d.sp((0, 0.88, 0.36), 1.0, G, segs=sg, rings=5, sc=(0.18, 0.22, 0.2))        # плечи
            d.tb((0, 0.92, 0.42), (0, 1.22, 0.66), 0.13, 7, G, r1=0.085)                 # шея
            d.beam((0, 1.3, 0.66), (0, 1.0, 0.36), 0.04, 0.09, Dk)                        # грива щёткой
            if lod == 0:
                d.beam((0, 1.065, 0.3), (0, 1.075, -0.3), 0.03, 0.012, Dk)               # тёмный «ремень» по спине
        # ноги: передние у z=+0.36, задние у z=-0.36 (бедро у самого туловища — шарнир внутри)
        for zn, z, k in (("F", 0.36, 1.0), ("B", -0.36, 1.08)):
            for sn, s in (("L", -1), ("R", 1)):
                x = s * 0.1
                jy, jz = JOINT[zn]
                if want(d, f"leg_{zn}{sn}"):
                    if zn == "F":                                                         # предплечье до запястья
                        d.tb((x, 0.8, z), (x, jy, z + jz), 0.07 * k, 6, G, r1=0.05)
                    else:                                                                 # бедро и голень
                        sy, sz = STIFLE
                        d.tb((x, 0.82, z - 0.02), (x, sy, z + sz), 0.1, 6, G, r1=0.075)
                        d.sp((x, sy, z + sz), 1.0, G, segs=6, rings=4, sc=(0.07, 0.07, 0.07))
                        d.tb((x, sy, z + sz), (x, jy, z + jz), 0.068, 6, G, r1=0.042)
                if want(d, f"shin_{zn}{sn}"):                                             # пясть/плюсна с копытом
                    d.sp((x, jy, z + jz), 1.0, G, segs=6, rings=4, sc=(0.05, 0.055, 0.05))  # сустав прячет стык
                    hz = z + (0.03 if zn == "F" else -0.04)                               # копыто под суставом
                    d.tb((x, jy, z + jz), (x, 0.09, hz - 0.01), 0.04, 6, G, r1=0.036)
                    d.tb((x, 0.09, hz - 0.01), (x, 0.05, hz + 0.01), 0.04, 5, G, r1=0.045)  # бабка
                    d.tb((x, 0.06, hz + 0.01), (x, 0.0, hz + 0.02), 0.05, 6, "ShoeDark")  # копыто
        if want(d, "head"):
            d.sp((0, 1.24, 0.74), 1.0, G, segs=sg, rings=5, sc=(0.1, 0.12, 0.13))        # затылок/лоб
            d.sp((0, 1.2, 0.66), 1.0, G, segs=sg, rings=5, sc=(0.085, 0.09, 0.09))       # «шарнир» — прячет стык с шеей
            d.tb((0, 1.2, 0.76), (0, 1.06, 0.96), 0.09, 7, G, r1=0.075)                  # переносица
            d.sp((0, 1.04, 0.98), 1.0, Lt, segs=sg, rings=5, sc=(0.085, 0.08, 0.09))     # светлая морда
            if lod == 0:
                for s in (-1, 1):
                    d.bx((s * 0.085, 1.2, 0.84), (0.02, 0.03, 0.035), "EyeDark")         # глаза
                    d.bx((s * 0.035, 1.0, 1.06), (0.015, 0.02, 0.01), "EyeDark")         # ноздри
                d.tb((-0.09, 1.1, 0.88), (0.09, 1.1, 0.88), 0.012, 4, "Leather")        # недоуздок
                for s in (-1, 1):
                    d.tb((s * 0.09, 1.1, 0.88), (s * 0.08, 1.28, 0.74), 0.01, 3, "Leather")
        for sn, s in (("L", -1), ("R", 1)):
            if not want(d, f"ear_{sn}"):
                continue
            d.tb((s * 0.05, 1.3, 0.72), (s * 0.13, 1.6, 0.66), 0.04, 5, G, r1=0.012)       # длинные уши
            if lod == 0:
                d.tb((s * 0.055, 1.35, 0.73), (s * 0.12, 1.56, 0.68), 0.022, 4, Dk, r1=0.006)  # тёмные кончики
        if want(d, "tail"):
            d.tb((0, 0.97, -0.54), (0, 0.5, -0.62), 0.024, 4, G)
            d.sp((0, 0.48, -0.62), 1.0, Dk, segs=6, rings=4, sc=(0.04, 0.09, 0.04))


def _harness(d, z0, shaft_x):
    """Хомут, попона, постромки к оглоблям (всё — часть body)."""
    if not want(d, "body"):
        return
    lod = d.lod
    with d.at((0, 0, z0)):
        d.ring((0, 1.0, 0.46), 0.15, 0.04, (10, 7)[lod], "Leather", sides=4, axis="z")
        if lod == 0:
            d.ring((0, 1.0, 0.46), 0.15, 0.018, 10, "Gold", sides=3, axis="z")          # медные бляхи
        d.bx((0, 1.07, -0.05), (0.46, 0.03, 0.5), "Bordo")                              # попона с бахромой
        for s in (-1, 1):
            d.bx((s * 0.215, 0.92, -0.05), (0.02, 0.3, 0.5), "Bordo")
            if lod == 0:
                d.bx((s * 0.225, 0.78, -0.05), (0.01, 0.04, 0.5), "Gold")
                d.bx((s * 0.22, 0.95, -0.05), (0.012, 0.06, 0.12), "Turquoise")        # вышитый ромбик
        if lod == 0:
            d.bx((0, 0.82, 0.12), (0.47, 0.5, 0.05), "Leather")                          # подпруга
        for s in (-1, 1):
            d.tb((s * 0.15, 0.98, 0.44), (s * shaft_x, 0.86, 0.32), 0.015, 4, "Leather")


# ===================================================================== арава (двухколёсная повозка)
ARAVA_R, ARAVA_AY = 0.52, 0.52


def _arava(d, z_front, load, shaft_x=0.29, shaft_len=0.75, shaft_y=0.86):
    """Кузов от z_front-1.9 до z_front, ось посередине, оглобли вперёд к хомуту ишака. Колёса — wheel_L/R."""
    lod = d.lod
    R, ay = ARAVA_R, ARAVA_AY
    zc = z_front - 0.95
    for sn, s in (("L", -1), ("R", 1)):
        if not want(d, f"wheel_{sn}"):
            continue
        x = s * 0.74
        if lod == 0:
            d.ring((x, ay, zc), R - 0.04, 0.04, 12, "WoodDark", sides=4, axis="x")
            d.ring((x, ay, zc), R - 0.005, 0.012, 12, "CastIron", sides=3, axis="x")  # железный обод
            for i in range(5):
                a = math.pi * i / 5
                p = Vector((0, math.sin(a), math.cos(a))) * (R - 0.05)
                d.beam(Vector((x, ay, zc)) - p, Vector((x, ay, zc)) + p, 0.03, 0.03, "WoodMid", up=(1, 0, 0))
        else:
            d.wheel((x, ay, zc), R, 0.07, 8, "WoodDark")
            d.bx((x, ay, zc), (0.075, 0.06, R * 1.6), "WoodMid")                          # спица — видно вращение
        d.tb((x - 0.07, ay, zc), (x + 0.07, ay, zc), 0.075, 6, "WoodMid")
    if not want(d, "body"):
        return shaft_x
    d.tb((-0.8, ay, zc), (0.8, ay, zc), 0.03, 5, "CastIron")
    by = 0.66
    d.bx((0, by, zc), (1.24, 0.05, 1.9), "WoodLight")                                 # настил
    for s in (-1, 1):
        d.bx((s * 0.6, by + 0.15, zc), (0.04, 0.26, 1.9), "WoodMid")                  # борта
    d.bx((0, by + 0.15, z_front - 1.9 + 0.02), (1.24, 0.26, 0.04), "WoodMid")
    d.bx((0, by + 0.15, z_front - 0.02), (1.24, 0.26, 0.04), "WoodMid")
    for s in (-1, 1):  # оглобли: от передних углов кузова к хомуту
        d.beam((s * 0.45, by - 0.04, zc - 0.5), (s * 0.45, by - 0.04, z_front), 0.06, 0.06, "WoodDark")
        d.beam((s * 0.45, by - 0.04, z_front), (s * shaft_x, shaft_y, z_front + shaft_len), 0.055, 0.055, "WoodDark")
    if lod == 0:
        for s in (-1, 1):
            for z in (z_front - 1.6, z_front - 0.95, z_front - 0.3):
                d.bx((s * 0.62, by + 0.15, z), (0.02, 0.3, 0.04), "WoodDark")         # стойки бортов
        d.bx((0, by + 0.31, z_front - 0.15), (1.0, 0.06, 0.3), "Bordo")               # сиденье-курпача возницы
        d.bx((0, by + 0.345, z_front - 0.15), (0.96, 0.01, 0.26), "Gold")
    top = by + 0.03
    if load == "melons":
        spots = [(-0.3, -0.55), (0.28, -0.6), (-0.02, -0.95), (-0.32, -1.3), (0.3, -1.25), (0.0, -1.6),
                 (-0.05, -1.25), (0.15, -0.9)]
        for i, (x, z) in enumerate(spots[: (8, 5)[lod]]):
            water = i % 3 != 1
            r = 0.17 if water else 0.14
            y = top + r * 0.85 + (0.18 if i >= 6 else 0.0)
            d.sp((x, y, z_front + z), 1.0, "WatermelonDark" if water else "MelonYellow", segs=(8, 6)[lod], rings=5,
                 sc=(r, r * 0.9, r * (1.2 if water else 1.35)))
            if lod == 0 and water:
                d.sp((x, y + 0.005, z_front + z), 1.0, "WatermelonLight", segs=8, rings=5,
                     sc=(r * 0.5, r * 0.93, r * 1.22))                                 # светлые полосы
    elif load == "hay":  # тюки сена в два яруса
        for i, (x, z, y) in enumerate([(-0.28, -0.5, 0), (0.28, -0.5, 0), (-0.28, -1.0, 0), (0.28, -1.0, 0),
                                       (-0.28, -1.5, 0), (0.28, -1.5, 0), (0.0, -0.75, 1), (0.0, -1.3, 1)]):
            if lod and i % 2:
                continue
            d.bx((x, top + 0.17 + y * 0.33, z_front + z), (0.52, 0.33, 0.48), "ChalkYellow")
            if lod == 0:
                for k in (-0.12, 0.12):                                                 # обвязка
                    d.bx((x, top + 0.17 + y * 0.33, z_front + z + k), (0.535, 0.345, 0.02), "Rope")
    else:  # мешки и ящик
        _sack(d, (-0.25, top, z_front - 1.3), (0.26, 0.11, 0.38), "Burlap", 10)
        _sack(d, (0.25, top, z_front - 1.35), (0.26, 0.11, 0.38), "Cream", -8)
        _sack(d, (0.0, top + 0.2, z_front - 1.3), (0.24, 0.1, 0.36), "Burlap", 85)
        d.bx((0.2, top + 0.13, z_front - 0.65), (0.45, 0.26, 0.35), "CrateGreen")
        if lod == 0:
            for x in (0.06, 0.2, 0.34):
                for z in (-0.73, -0.57):
                    d.sp((x, top + 0.29, z_front + z), 0.07, "Carrot" if z < -0.6 else "Tomato", segs=6, rings=4)
            _sack(d, (-0.28, top, z_front - 0.62), (0.2, 0.09, 0.26), "Burlap", 30)
    return shaft_x


CART_Z_FRONT = 0.05
CART_Z0 = CART_Z_FRONT + 0.75 + 0.18      # центр ишака: хомут (z0+0.46) чуть впереди концов оглобель


def b_donkey_cart(d, load):
    shaft_x = _arava(d, CART_Z_FRONT, load)
    _donkey(d, CART_Z0)
    _harness(d, CART_Z0, shaft_x)


def cart_pivots():
    pv = donkey_pivots(CART_Z0)
    zc = CART_Z_FRONT - 0.95
    pv["wheel_L"] = ((-0.74, ARAVA_AY, zc), "body")
    pv["wheel_R"] = ((0.74, ARAVA_AY, zc), "body")
    return pv


def b_donkey_cart_melons(d): b_donkey_cart(d, "melons")
def b_donkey_cart_sacks(d): b_donkey_cart(d, "sacks")


def b_donkey(d):
    """Отдельный ишак, привязанный (без повозки) — с перемётными сумами-хурджунами."""
    _donkey(d, 0.0)
    if not want(d, "body"):
        return
    lod = d.lod
    d.bx((0, 1.07, -0.05), (0.44, 0.03, 0.46), "AdrasPurple")
    for s in (-1, 1):
        d.bx((s * 0.27, 0.86, -0.05), (0.12, 0.34, 0.4), "Bordo" if s < 0 else "AdrasPink")   # хурджуны
        if lod == 0:
            d.bx((s * 0.335, 0.86, -0.05), (0.01, 0.2, 0.26), "Gold")
            d.bx((s * 0.21, 1.0, -0.05), (0.02, 0.12, 0.42), "AdrasPurple")


# ===================================================================== лошадь (те же части, что у ишака: работает DonkeyAnimator)
# Гнедая: корпус рыже-бурый, грива, хвост и ноги ниже запястья — чёрные, белая звёздочка на лбу.
# Холка ~1.5 м (ишак ~1.05). Шарниры ног на высоте HORSE_HIP — длина ноги для DonkeyAnimator.legLength.
HORSE_HIP = 1.12
HJOINT = {"F": (0.5, 0.01), "B": (0.62, -0.13)}
HSTIFLE = (0.86, 0.1)
HLEG_Z = 0.52


def horse_pivots(z0):
    pv = {
        "head": ((0, 1.78, z0 + 0.98), "body"),
        "ear_L": ((-0.06, 1.9, z0 + 1.02), "head"),
        "ear_R": ((0.06, 1.9, z0 + 1.02), "head"),
        "tail": ((0, 1.36, z0 - 0.8), "body"),
    }
    for zn, z in (("F", HLEG_Z), ("B", -HLEG_Z)):
        for sn, sx in (("L", -1), ("R", 1)):
            pv[f"leg_{zn}{sn}"] = ((sx * 0.15, HORSE_HIP, z0 + z), "body")
            jy, jz = HJOINT[zn]
            pv[f"shin_{zn}{sn}"] = ((sx * 0.15, jy, z0 + z + jz), f"leg_{zn}{sn}")
    return pv


def _horse(d, z0=0.0):
    lod = d.lod
    sg = (10, 7)[lod]
    B, Dk, W = "HairBrown", "Hair", "Cream"
    with d.at((0, 0, z0)):
        if want(d, "body"):
            d.sp((0, 1.22, 0), 1.0, B, segs=sg, rings=6, sc=(0.31, 0.36, 0.74))             # туловище
            d.sp((0, 1.26, -0.5), 1.0, B, segs=sg, rings=5, sc=(0.32, 0.33, 0.32))             # круп
            d.sp((0, 1.28, 0.48), 1.0, B, segs=sg, rings=5, sc=(0.29, 0.35, 0.32))            # грудь и плечи
            d.tb((0, 1.36, 0.56), (0, 1.8, 0.96), 0.17, 7, B, r1=0.11)                       # шея — высоко и гордо
            d.beam((0, 1.92, 0.92), (0, 1.5, 0.5), 0.05, 0.12, Dk)                           # грива
            if lod == 0:
                d.beam((0, 1.6, 0.68), (0, 1.32, 0.44), 0.04, 0.12, Dk)                      # грива ниспадает к холке
        for zn, z in (("F", HLEG_Z), ("B", -HLEG_Z)):
            for sn, s in (("L", -1), ("R", 1)):
                x = s * 0.15
                jy, jz = HJOINT[zn]
                if want(d, f"leg_{zn}{sn}"):
                    if zn == "F":                                                             # предплечье до запястья
                        d.tb((x, 1.18, z), (x, jy, z + jz), 0.1, 6, B, r1=0.065)
                    else:                                                                     # бедро и голень
                        sy, sz = HSTIFLE
                        d.tb((x, 1.22, z - 0.03), (x, sy, z + sz), 0.15, 6, B, r1=0.1)
                        d.sp((x, sy, z + sz), 1.0, B, segs=6, rings=4, sc=(0.095, 0.095, 0.095))
                        d.tb((x, sy, z + sz), (x, jy, z + jz), 0.09, 6, B, r1=0.055)
                if want(d, f"shin_{zn}{sn}"):                                                 # пясть/плюсна — чёрные «чулки»
                    d.sp((x, jy, z + jz), 1.0, Dk, segs=6, rings=4, sc=(0.065, 0.07, 0.065))
                    hz = z + (0.04 if zn == "F" else -0.05)
                    d.tb((x, jy, z + jz), (x, 0.14, hz - 0.01), 0.05, 6, Dk, r1=0.045)
                    d.tb((x, 0.14, hz - 0.01), (x, 0.07, hz + 0.02), 0.05, 5, Dk, r1=0.058)  # бабка
                    d.tb((x, 0.08, hz + 0.02), (x, 0.0, hz + 0.03), 0.068, 6, "ShoeDark")    # копыто
        if want(d, "head"):
            d.sp((0, 1.8, 1.0), 1.0, B, segs=sg, rings=5, sc=(0.1, 0.12, 0.12))              # шарнир/затылок
            d.tb((0, 1.82, 1.04), (0, 1.46, 1.34), 0.11, 7, B, r1=0.075)                     # длинная морда
            d.sp((0, 1.44, 1.36), 1.0, B, segs=sg, rings=5, sc=(0.08, 0.08, 0.09))           # храп
            if lod == 0:
                d.bx((0, 1.74, 1.16), (0.05, 0.07, 0.015), W)                          # звёздочка
                for s in (-1, 1):
                    d.bx((s * 0.095, 1.74, 1.08), (0.02, 0.035, 0.04), "EyeDark")
                    d.bx((s * 0.04, 1.42, 1.43), (0.015, 0.025, 0.012), "EyeDark")
                d.tb((-0.1, 1.56, 1.22), (0.1, 1.56, 1.22), 0.014, 4, "Leather")             # уздечка
                for s in (-1, 1):
                    d.tb((s * 0.1, 1.56, 1.22), (s * 0.09, 1.86, 1.0), 0.012, 3, "Leather")
            d.beam((0, 1.9, 1.06), (0, 1.76, 1.14), 0.02, 0.08, Dk)                          # чёлка
        for sn, s in (("L", -1), ("R", 1)):
            if want(d, f"ear_{sn}"):
                d.tb((s * 0.06, 1.88, 1.02), (s * 0.08, 2.04, 1.04), 0.035, 5, B, r1=0.008)  # короткие уши
        if want(d, "tail"):
            d.tb((0, 1.38, -0.8), (0, 1.1, -0.92), 0.06, 5, Dk, r1=0.07)
            d.tb((0, 1.1, -0.92), (0, 0.62, -0.95), 0.07, 5, Dk, r1=0.04)                    # пышный хвост до скакательных


def _horse_harness(d, z0, shaft_x):
    if not want(d, "body"):
        return
    lod = d.lod
    with d.at((0, 0, z0)):
        d.ring((0, 1.44, 0.66), 0.21, 0.055, (10, 7)[lod], "Leather", sides=4, axis="z")   # хомут
        d.tb((0, 1.62, 0.62), (0, 2.0, 0.5), 0.03, 4, "WoodDark")                           # дуга
        if lod == 0:
            d.ring((0, 1.44, 0.66), 0.21, 0.024, 10, "Gold", sides=3, axis="z")
            d.sp((0, 2.0, 0.5), 0.04, "Gold", segs=6, rings=4)                              # колокольчик на дуге
        d.bx((0, 1.53, 0.12), (0.5, 0.04, 0.4), "Bordo")                                    # седёлка
        for s in (-1, 1):
            d.bx((s * 0.27, 1.35, 0.12), (0.02, 0.36, 0.4), "Bordo")
            if lod == 0:
                d.bx((s * 0.28, 1.2, 0.12), (0.012, 0.05, 0.4), "Gold")
            d.tb((s * 0.2, 1.4, 0.64), (s * shaft_x, 1.08, 0.4), 0.02, 4, "Leather")      # гужи к оглоблям
            d.tb((s * shaft_x, 1.08, 0.4), (s * 0.27, 1.25, 0.12), 0.015, 4, "Leather")


HCART_Z_FRONT = 0.05
HCART_Z0 = HCART_Z_FRONT + 1.15


def b_horse_cart(d):
    shaft_x = 0.42
    _arava(d, HCART_Z_FRONT, "hay", shaft_x=shaft_x, shaft_len=HCART_Z0 - HCART_Z_FRONT + 0.4, shaft_y=1.08)
    _horse(d, HCART_Z0)
    _horse_harness(d, HCART_Z0, shaft_x)


def horse_cart_pivots():
    pv = horse_pivots(HCART_Z0)
    zc = HCART_Z_FRONT - 0.95
    pv["wheel_L"] = ((-0.74, ARAVA_AY, zc), "body")
    pv["wheel_R"] = ((0.74, ARAVA_AY, zc), "body")
    return pv


def b_horse(d):
    """Лошадь под седлом-курпачой, привязана."""
    _horse(d, 0.0)
    if not want(d, "body"):
        return
    lod = d.lod
    d.bx((0, 1.55, 0.05), (0.56, 0.05, 0.5), "AdrasPurple")                                # попона-курпача
    for s in (-1, 1):
        d.bx((s * 0.29, 1.36, 0.05), (0.02, 0.36, 0.5), "AdrasPurple")
        if lod == 0:
            d.bx((s * 0.3, 1.19, 0.05), (0.012, 0.04, 0.5), "Gold")
    d.bx((0, 1.62, 0.05), (0.34, 0.1, 0.36), "Leather")                                    # седло
    if lod == 0:
        for s in (-1, 1):
            d.tb((s * 0.2, 1.6, 0.05), (s * 0.24, 1.0, 0.05), 0.01, 3, "Leather")         # путлище
            d.bx((s * 0.25, 0.98, 0.05), (0.04, 0.02, 0.1), "CastIron")                    # стремя


# ===================================================================== мотоцикл
def _moto(d, body):
    """Классический дорожный мотоцикл (без марки): бак, седло, двигатель, хромированные глушители."""
    lod = d.lod
    R = 0.32
    ws = (12, 8)[lod]
    for z in (-0.68, 0.7):
        d.wheel((0, R, z), R, 0.11, ws, "Rubber", "Metal", hub_r=0.12)
        d.beam((0, R + 0.2, z - 0.25), (0, R + 0.24, z + 0.2), 0.15, 0.025, body)   # крыло (плоский щиток)
        if lod == 0:
            d.beam((0, R + 0.24, z + 0.2), (0, R + 0.08, z + 0.32), 0.15, 0.025, body)
            d.beam((0, R + 0.2, z - 0.25), (0, R + 0.06, z - 0.34), 0.15, 0.025, body)
    d.tb((0, 0.62, -0.62), (0, 0.6, 0.48), 0.03, 5, "CastIron")                      # хребет рамы
    d.bx((0, 0.45, 0.02), (0.28, 0.28, 0.42), "CastIron")                           # блок двигателя
    for s in (-1, 1):
        d.tb((s * 0.14, 0.5, 0.15), (s * 0.27, 0.56, 0.18), 0.07, (8, 5)[lod], "Metal")  # оппозитные цилиндры
        if lod == 0:
            for k in range(3):
                d.tb((s * (0.17 + k * 0.035), 0.53, 0.165), (s * (0.18 + k * 0.035), 0.535, 0.167), 0.085, 8, "Metal")
        d.tb((s * 0.12, 0.3, 0.0), (s * 0.15, 0.32, -0.85), 0.04, (8, 5)[lod], "Silver")  # глушители
    d.sp((0, 0.8, 0.22), 1.0, body, segs=(10, 7)[lod], rings=5, sc=(0.15, 0.1, 0.27))  # бак
    d.bx((0, 0.78, -0.32), (0.24, 0.08, 0.55), "Rubber")                              # седло
    d.bx((0, 0.7, -0.6), (0.2, 0.1, 0.25), body)                                       # хвост
    d.tb((0, 1.0, 0.5), (0, R, 0.7), 0.022, 5, "Metal")                               # вилка
    d.tb((0, 0.92, 0.56), (0, 0.92, 0.7), 0.09, (10, 6)[lod], body)                   # фара
    d.tb((-0.34, 1.03, 0.45), (0.34, 1.03, 0.45), 0.013, 4, "Silver")                 # руль
    for s in (-1, 1):
        d.tb((s * 0.26, 1.03, 0.45), (s * 0.36, 1.03, 0.45), 0.02, 5, "Rubber")
    if lod == 0:
        d.tb((0, 0.92, 0.7), (0, 0.92, 0.705), 0.075, 10, "ChalkYellow")             # стекло фары
        d.bx((0, 0.72, -0.73), (0.1, 0.05, 0.02), "ClothRed")                          # стоп
        d.bx((0, 0.86, 0.22), (0.02, 0.012, 0.42), "Cream")                           # полоса на баке
        for s in (-1, 1):
            d.tb((s * 0.12, 1.03, 0.45), (s * 0.13, 1.13, 0.47), 0.006, 3, "CastIron")   # зеркала
            d.bx((s * 0.13, 1.15, 0.47), (0.06, 0.04, 0.01), "CastIron")
            d.beam((s * 0.18, 0.3, -0.1), (s * 0.28, 0.3, -0.1), 0.04, 0.02, "Rubber")  # подножки
        d.tb((0.1, 0.28, -0.1), (0.25, 0.01, 0.0), 0.012, 3, "Metal")                 # боковая подножка
        d.bx((0, 0.86, -0.72), (0.26, 0.02, 0.24), "Metal")                           # багажник
    return R


def b_motorcycle(d):
    _moto(d, "Bordo")
    if d.lod == 0:   # на багажнике привязан мешок
        _sack(d, (0, 0.87, -0.72), (0.2, 0.08, 0.16), "Burlap", 90)


def b_motorcycle_sidecar(d):
    """Тот же мотоцикл в тёмно-зелёном цвете с люлькой справа (+X), в люльке ящик с зеленью."""
    lod = d.lod
    _moto(d, "Olive")
    cx = 0.78
    d.bx((cx, 0.53, -0.15), (0.56, 0.38, 1.0), "Olive")                              # люлька-корыто
    d.beam((cx, 0.53, 0.35), (cx, 0.62, 0.7), 0.56, 0.2, "Olive")                      # скошенный нос
    d.bx((cx, 0.36, -0.15), (0.5, 0.06, 0.96), "CastIron")                             # днище
    d.bx((cx, 0.72, -0.2), (0.46, 0.02, 0.6), "Rubber")                                # чёрный проём/тент
    d.wheel((cx + 0.06, 0.3, -0.1), 0.3, 0.1, (10, 7)[lod], "Rubber", "Metal", hub_r=0.1)
    for z in (-0.45, 0.25):
        d.tb((0.05, 0.6, z), (cx - 0.28, 0.5, z), 0.018, 4, "CastIron")              # крепления
    if lod == 0:
        d.card([(cx - 0.18, 0.74, 0.12), (cx + 0.18, 0.74, 0.12), (cx + 0.16, 0.92, 0.06), (cx - 0.16, 0.92, 0.06)],
               "GlassDark")                                                                 # ветровое стекло
        d.bx((cx, 0.82, -0.45), (0.36, 0.2, 0.28), "CrateGreen")
        for x in (-0.1, 0.0, 0.1):
            d.bl((cx + x, 0.95, -0.45), 0.07, "LeafBright", sub=0, sc=(1, 0.6, 1.4), jit=0.1)   # пучки зелени
        d.tb((cx, 0.72, 0.62), (cx, 0.73, 0.66), 0.05, 8, "Cream")                     # фара люльки


# ===================================================================== грузовой мото-трицикл
def b_trike_cargo(d):
    """Трёхколёсный грузовой мотороллер (без марки): передок-скутер, двухколёсный кузов с ящиками помидоров."""
    lod = d.lod
    Rf, Rr = 0.24, 0.26
    ws = (10, 7)[lod]
    body = "MarketBlue"
    zf = 0.95
    d.wheel((0, Rf, zf), Rf, 0.1, ws, "Rubber", "Metal", hub_r=0.1)
    for s in (-1, 1):
        d.wheel((s * 0.58, Rr, -0.75), Rr, 0.13, ws, "Rubber", "Metal", hub_r=0.1)
    d.tb((-0.62, Rr, -0.75), (0.62, Rr, -0.75), 0.03, 5, "CastIron")
    # передок
    d.bx((0, 0.3, 0.45), (0.38, 0.06, 0.6), body)                                      # пол
    shield = [(0.7, 0.3), (0.82, 0.3), (0.92, 1.0), (0.82, 1.0)]
    d.prism(shield, lambda u, y, dd: Vector((dd, y, u)), -0.2, 0.2, d.k(body))
    d.tb((0, 1.08, 0.88), (0, Rf, zf), 0.025, 5, "Metal")
    d.bx((0, 1.12, 0.9), (0.22, 0.12, 0.14), "Cream")
    d.tb((-0.34, 1.14, 0.86), (0.34, 1.14, 0.86), 0.014, 4, "CastIron")
    for s in (-1, 1):
        d.tb((s * 0.26, 1.14, 0.86), (s * 0.36, 1.14, 0.86), 0.02, 5, "Rubber")
    d.beam((0, Rf + 0.18, zf - 0.18), (0, Rf + 0.16, zf + 0.15), 0.14, 0.03, body)      # крыло
    # сиденье над моторным отсеком
    d.bx((0, 0.5, 0.0), (0.44, 0.4, 0.36), body)
    d.bx((0, 0.74, 0.0), (0.36, 0.08, 0.34), "Rubber")
    # кузов
    by = 0.6
    d.bx((0, by, -0.85), (1.3, 0.06, 1.15), "WoodMid")
    for s in (-1, 1):
        d.bx((s * 0.63, by + 0.18, -0.85), (0.04, 0.32, 1.15), body)
    d.bx((0, by + 0.18, -1.41), (1.3, 0.32, 0.04), body)
    d.bx((0, by + 0.18, -0.29), (1.3, 0.32, 0.04), body)
    d.tb((0, 0.4, -0.25), (0, 0.42, -0.6), 0.04, 5, "CastIron")                        # рама к кузову
    top = by + 0.03
    for i, (x, z) in enumerate(((-0.3, -0.58), (0.3, -0.58), (-0.3, -1.1), (0.3, -1.1))):
        d.bx((x, top + 0.14, z), (0.52, 0.28, 0.42), "CrateGreen")
        if lod == 0:
            d.bx((x, top + 0.27, z), (0.46, 0.04, 0.36), ("Tomato", "PepperRed", "Tomato", "Cucumber")[i])
    d.bx((0.0, top + 0.42, -0.84), (0.52, 0.28, 0.42), "CrateGreen")
    if lod == 0:
        d.bx((0.0, top + 0.55, -0.84), (0.46, 0.04, 0.36), "AppleRed")
        d.bx((0, 1.12, 0.975), (0.12, 0.07, 0.01), "ChalkYellow")                     # фара
        for s in (-1, 1):
            d.bx((s * 0.5, by + 0.14, -1.435), (0.1, 0.06, 0.01), "ClothRed")         # стопы
            d.bx((s * 0.13, 1.22, 0.84), (0.05, 0.08, 0.02), "CastIron")              # зеркала
        d.bx((0, by + 0.1, -1.435), (0.3, 0.1, 0.01), "ClothWhite")                   # номер без текста
        d.tb((0.15, 0.3, -0.2), (0.2, 0.28, -0.55), 0.03, 5, "Metal")                # глушитель


# ===================================================================== велосипед с грузом
def b_bicycle_loaded(d):
    """Велосипед торговца лепёшками: стопка нонов в корзинке, мешок на багажнике."""
    b_bicycle(d)
    lod = d.lod
    for k in range(3):
        d.cyl_y((0, 0.79 + k * 0.035, 0.58), 0.12, 0.035, (10, 6)[lod], "NonCrust")
        if lod == 0:
            d.cyl_y((0, 0.8 + k * 0.035, 0.58), 0.06, 0.03, 8, "NonCenter")
    if lod == 0:
        d.card([(-0.15, 0.9, 0.47), (0.15, 0.9, 0.47), (0.15, 0.9, 0.69), (-0.15, 0.9, 0.69)], "ClothWhite")  # платок
    _sack(d, (0, 0.73, -0.44), (0.17, 0.09, 0.22), "Burlap", 0)
    d.tb((-0.09, 0.8, -0.44), (0.09, 0.8, -0.44), 0.008, 3, "Rope")


# ===================================================================== микровэн (езда, Фаза 5)
# Белый леворульный (как в Узбекистане) микровэн без марки — силуэт «маршрутки»: короткий нос,
# большое лобовое стекло, сдвижная дверь справа. Части: body, колёса wheel_FL/FR/BL/BR,
# руль steer (pivot в центре руля, ось руля — VAN_STEER_AXIS), стёкла glass (в Unity — прозрачный материал).
VAN_W, VAN_L, VAN_R, VAN_ZW, VAN_XW = 1.36, 3.4, 0.27, 1.06, 0.6
VAN_BELT, VAN_ROOF = 1.02, 1.9
VAN_STEER = (-0.33, 1.1, 1.12)
VAN_STEER_AXIS = (0.0, 0.5, -0.866)   # от центра руля к водителю (Unity)


def minivan_pivots():
    pv = {"steer": (VAN_STEER, "body"), "glass": ((0, 1.45, 0), "body")}
    for zn, z in (("F", VAN_ZW), ("B", -VAN_ZW)):
        for sn, sx in (("L", -1), ("R", 1)):
            pv[f"wheel_{zn}{sn}"] = ((sx * VAN_XW, VAN_R, z), "body")
    return pv


def b_minivan(d):
    lod = d.lod
    W, Lh = VAN_W, VAN_L / 2
    body, dark, trim = "Porcelain", "CastIron", "Rubber"
    if want(d, "body"):
        d.bx((0, 0.42, 0), (W, 0.1, VAN_L), dark)                                          # пол/днище
        for s in (-1, 1):
            d.bx((s * W / 2, 0.73, 0), (0.05, 0.6, VAN_L), body)                           # борта до пояса
            d.bx((s * (W / 2 + 0.01), 0.44, 0), (0.04, 0.12, VAN_L - 0.2), trim)            # порог
            for z in (VAN_ZW, -VAN_ZW):
                d.bx((s * (W / 2 + 0.015), 0.5, z), (0.03, 0.14, 0.72), dark)               # арки
            d.tb((s * (W / 2 - 0.03), VAN_BELT, Lh - 0.05), (s * (W / 2 - 0.05), VAN_ROOF, Lh - 0.42), 0.035, 4, body)
            for z in (0.55, -0.5, -Lh + 0.04):
                d.bx((s * (W / 2 - 0.02), (VAN_BELT + VAN_ROOF) / 2, z), (0.05, VAN_ROOF - VAN_BELT, 0.07), body)
            d.bx((s * (W / 2 - 0.02), VAN_BELT + 0.02, 0), (0.06, 0.05, VAN_L), body)      # пояс под окнами
            d.bx((s * (W / 2 - 0.02), VAN_ROOF - 0.04, -0.1), (0.06, 0.06, VAN_L - 0.6), body)
            d.bx((s * 0.46, 0.84, Lh + 0.03), (0.24, 0.14, 0.02), "ChalkYellow")           # фары
            d.bx((s * 0.52, 0.86, -Lh - 0.03), (0.14, 0.24, 0.02), "ClothRed")              # фонари
            if lod == 0:
                d.bx((s * (W / 2 + 0.07), 1.12, Lh - 0.12), (0.04, 0.12, 0.08), dark)       # зеркала
                d.tb((s * (W / 2), 1.08, Lh - 0.1), (s * (W / 2 + 0.06), 1.1, Lh - 0.12), 0.01, 3, dark)
        d.bx((0, 0.73, Lh), (W, 0.6, 0.05), body)                                          # нос
        d.bx((0, VAN_BELT + 0.02, Lh - 0.02), (W, 0.05, 0.08), body)
        d.bx((0, 0.73, -Lh), (W, 0.6, 0.05), body)                                         # корма
        d.bx((0, 0.8, Lh + 0.035), (0.5, 0.16, 0.02), dark)                               # решётка
        d.bx((0, 0.42, Lh + 0.06), (W + 0.04, 0.14, 0.1), trim)                            # бамперы
        d.bx((0, 0.42, -Lh - 0.06), (W + 0.04, 0.14, 0.1), trim)
        d.bx((0, VAN_ROOF, -0.12), (W, 0.06, VAN_L - 0.5), body)                           # крыша
        if lod == 0:
            d.bx((W / 2 + 0.012, 0.75, 0.0), (0.01, 0.5, 0.01), dark)                      # шов сдвижной двери
            d.bx((W / 2 + 0.012, 0.75, 0.62), (0.01, 0.5, 0.01), dark)
            d.bx((W / 2 + 0.03, 0.82, 0.08), (0.02, 0.03, 0.14), dark)                     # ручка
            d.bx((0, 0.62, -Lh - 0.035), (0.34, 0.11, 0.01), "Cream")                       # место номера (пустое)
        # салон: торпедо, сиденья, рулевая колонка
        d.bx((0, 0.98, Lh - 0.25), (W - 0.1, 0.16, 0.36), trim)                           # торпедо
        d.bx((-0.33, 1.07, Lh - 0.3), (0.34, 0.05, 0.14), dark)                            # щиток приборов
        d.tb((-0.33, 0.9, Lh - 0.2), VAN_STEER, 0.025, 5, dark)                            # рулевая колонка
        for x in (-0.33, 0.33):
            d.bx((x, 0.62, 0.42), (0.46, 0.12, 0.46), "Leather")                           # сиденье
            d.bx((x, 0.95, 0.17), (0.46, 0.6, 0.09), "Leather")                            # спинка
        d.bx((0, 0.62, -0.75), (W - 0.12, 0.12, 0.46), "Leather")                          # задний диван
        d.bx((0, 0.95, -1.0), (W - 0.12, 0.6, 0.09), "Leather")
    if want(d, "glass"):
        d.card([(-W / 2 + 0.03, VAN_BELT + 0.04, Lh - 0.04), (W / 2 - 0.03, VAN_BELT + 0.04, Lh - 0.04),
                (W / 2 - 0.05, VAN_ROOF - 0.02, Lh - 0.4), (-W / 2 + 0.05, VAN_ROOF - 0.02, Lh - 0.4)], "GlassDark")
        for s in (-1, 1):
            for z0, z1 in ((0.6, Lh - 0.45), (-0.45, 0.5), (-Lh + 0.1, -0.55)):
                x = s * (W / 2 - 0.02)
                d.card([(x, VAN_BELT + 0.05, z0), (x, VAN_BELT + 0.05, z1), (x, VAN_ROOF - 0.08, z1), (x, VAN_ROOF - 0.08, z0)],
                       "GlassDark")
        d.card([(-W / 2 + 0.06, VAN_BELT + 0.05, -Lh - 0.004), (W / 2 - 0.06, VAN_BELT + 0.05, -Lh - 0.004),
                (W / 2 - 0.06, VAN_ROOF - 0.08, -Lh - 0.004), (-W / 2 + 0.06, VAN_ROOF - 0.08, -Lh - 0.004)], "GlassDark")
    if want(d, "steer"):
        ax = Vector(VAN_STEER_AXIS)
        c = Vector(VAN_STEER)
        d.tb(c - ax * 0.012, c + ax * 0.012, 0.175, (14, 10)[lod], "Rubber")                # обод (диск)
        d.tb(c - ax * 0.02, c + ax * 0.02, 0.05, 8, "CastIron")                            # ступица
        d.bx((VAN_STEER[0], VAN_STEER[1], VAN_STEER[2]), (0.3, 0.03, 0.03), "CastIron")    # спица (видно вращение)
    for zn, z in (("F", VAN_ZW), ("B", -VAN_ZW)):
        for sn, sx in (("L", -1), ("R", 1)):
            if want(d, f"wheel_{zn}{sn}"):
                d.wheel((sx * VAN_XW, VAN_R, z), VAN_R, 0.17, (14, 9)[lod], "Rubber", "Silver", hub_r=0.13)


# ===================================================================== реестр
ASSETS = {
    "DonkeyCart_Melons": (b_donkey_cart_melons, 2, "donkey"),
    "DonkeyCart_Sacks": (b_donkey_cart_sacks, 2, "donkey"),
    "Donkey_Khurjun": (b_donkey, 2, "donkey"),
    "HorseCart_Hay": (b_horse_cart, 2, "donkey"),
    "Horse_Saddled": (b_horse, 2, "donkey"),
    "Motorcycle": (b_motorcycle, 2, "moto"),
    "Motorcycle_Sidecar": (b_motorcycle_sidecar, 2, "moto"),
    "Trike_Cargo": (b_trike_cargo, 2, "moto"),
    "Bicycle_Loaded": (b_bicycle_loaded, 2, "moto"),
    "Minivan": (b_minivan, 2, "car"),
    # детальные машины (car_kit): хэтч «Шаҳар», седан «Ипак», микровэн «Карвон»
    "Car_Hatch": (lambda d: CK.build(d, CK.SPECS["Hatch"]), 2, "car"),
    "Car_Sedan": (lambda d: CK.build(d, CK.SPECS["Sedan"]), 2, "car"),
    "Car_Van": (lambda d: CK.build(d, CK.SPECS["Minivan"]), 2, "car"),
}
def _tex_rules(name, part=None, lod=0):
    """Арбы, ишак и лошадь: дерево/мешковина/шерсть/кожа/попоны -> Wood (этап 7, LOD0). Остальные ассеты — палитра."""
    from generate_arch import Spec
    wood = (1.0, 0.5)
    carts = ("DonkeyCart_Melons", "DonkeyCart_Sacks", "HorseCart_Hay")
    if name in CAR_SPEC:  # машины: только детальный салон (часть interior, LOD0): ковролин и обивка. Кузов, стёкла, лампы, колёса — палитра
        if part != "interior" or lod != 0:
            return None
        sp = lambda layer: Spec("Wood", layer, (0.25, 0.25))  # noqa: E731
        r = {"Carpet": sp("CarCarpet")}
        if name == "Car_Hatch":
            r["CapGrey"] = sp("SeatCloth")
        elif name == "Car_Sedan":
            r["Bordo"] = sp("Velour")
        else:
            r["Leather"] = sp("Leather")
            r["WoodDark"] = Spec("Wood", "DarkOld", (0.5, 0.25), long_u=True)
        return r
    r = {}
    if name in carts:
        r.update({"WoodMid": Spec("Wood", "PineRaw", wood, long_u=True), "WoodLight": Spec("Wood", "PineRaw", wood, long_u=True),
                  "WoodDark": Spec("Wood", "DarkOld", wood, long_u=True), "CrateGreen": Spec("Wood", "PaintGreen", wood, long_u=True),
                  "Burlap": Spec("Wood", "Burlap", (0.5, 0.5))})
    fur_d = Spec("Wood", "DonkeyFur", (0.5, 0.5), jitter=False)
    fur_h = Spec("Wood", "HorseFur", (0.5, 0.5), jitter=False)
    lea = Spec("Wood", "Leather", (0.5, 0.5))
    if name in ("DonkeyCart_Melons", "DonkeyCart_Sacks", "Donkey_Khurjun"):
        r.update({"Stone": fur_d, "Leather": lea, "Bordo": Spec("Wood", "Blanket", (0.5, 0.5))})
    elif name == "HorseCart_Hay":
        r.update({"HairBrown": fur_h, "Leather": lea, "Bordo": Spec("Wood", "Blanket", (0.5, 0.5))})
    elif name == "Horse_Saddled":
        r.update({"HairBrown": fur_h, "Leather": lea, "AdrasPurple": Spec("Wood", "Kurpacha", (0.5, 0.5))})
    return r or None


CAR_SPEC = {"Car_Hatch": "Hatch", "Car_Sedan": "Sedan", "Car_Van": "Minivan"}


RIGS = {
    "DonkeyCart_Melons": cart_pivots,
    "DonkeyCart_Sacks": cart_pivots,
    "Donkey_Khurjun": lambda: donkey_pivots(0.0),
    "HorseCart_Hay": horse_cart_pivots,
    "Horse_Saddled": lambda: horse_pivots(0.0),
    "Minivan": minivan_pivots,
    "Car_Hatch": None, "Car_Sedan": None, "Car_Van": None,   # pivot'ы зависят от LOD: car_kit.pivots
}


def build(col, name, lod, flat=False):
    """Корень SM_<name>_LOD<n> (= часть body). Для ишаков — дочерние части с pivot в шарнирах."""
    if name not in RIGS:
        d = D(lod=lod, seed=zlib.crc32(name.encode()))
        ASSETS[name][0](d)
        return d.finish_obj(f"SM_{name}_LOD{lod}", col)
    pv = CK.pivots(CK.SPECS[CAR_SPEC[name]], lod) if name in CAR_SPEC else RIGS[name]()
    objs = {}
    for part in ["body"] + list(pv):
        d = D(lod=lod, seed=zlib.crc32(name.encode()))
        d.part = part
        ASSETS[name][0](d)
        ob = d.finish_obj(f"SM_{name}_LOD{lod}" if part == "body" else f"{part}_LOD{lod}", col)
        if lod == 0 and _tex_rules(name, part, lod):  # до сдвига к pivot: вершины ещё в координатах построителя
            import generate_arch as AR
            AR.texture_in_place(ob, _tex_rules(name, part, lod))
        objs[part] = ob
    for part, (p, parent) in pv.items():
        ob = objs[part]
        pp = Vector(p)
        # flat: в FBX все части — прямые дети тела. bake_space_transform экспортёра FBX портит узлы 3-го уровня
        # (голень под ногой, ухо под головой) — в Unity их на место вешает DonkeyAnimator.Awake.
        if flat:
            parent = "body"
        par = Vector((0, 0, 0)) if parent == "body" else Vector(pv[parent][0])
        ob.data.transform(Matrix.Translation(-L.U(*pp)))
        ob.parent = objs[parent]
        ob.location = L.U(*(pp - par))
    if name in CAR_SPEC:  # машины: сглаживание по углу — кузов не «гранёный», рёбра остаются острыми
        for ob in objs.values():
            L.shade(ob, 32)
    root = objs["body"]
    root["parts"] = [objs[p] for p in pv]
    return root


def all_objs(root):
    return [root] + list(root.children_recursive)


def stats(names=None):
    print(f"{'asset':24s} {'LOD0':>6s} {'LOD1':>6s}  minY   size(x,y,z)")
    for name in names or ASSETS:
        col = fresh_col("Transport")
        objs = [build(col, name, lod) for lod in range(ASSETS[name][1])]
        t = [sum(tris(c) for c in all_objs(o)) for o in objs]
        bpy.context.view_layer.update()
        my = min(min((c.matrix_world @ v.co).z for c in all_objs(o) for v in c.data.vertices) for o in objs)
        dm = objs[0].dimensions
        print(f"{name:24s} " + " ".join(f"{x:6d}" for x in t) + f"  {my:+.3f}  ({dm.x:.2f},{dm.z:.2f},{dm.y:.2f})")


def export_all(names=None, out_dir=None):
    out_dir = out_dir or OUT_DIR
    for name in names or ASSETS:
        col = fresh_col("Transport")
        objs = [build(col, name, lod, flat=True) for lod in range(ASSETS[name][1])]
        L.export_fbx([c for o in objs for c in all_objs(o)], os.path.join(out_dir, f"SM_{name}.fbx"))
        if name in CAR_SPEC:  # параметры для Unity (оси приборов, коллайдеры, места) — рядом с FBX
            CK.write_rig(CK.SPECS[CAR_SPEC[name]], os.path.join(out_dir, f"SM_{name}.rig.json"))
    print("EXPORTED", len(names or ASSETS))


def render_cars(names=None, sub=None):
    """Превью машин: снаружи 3/4 спереди, 3/4 сзади, салон с места водителя."""
    import render_previews as RP
    out = []
    for name in names or list(CAR_SPEC):
        sp = CK.SPECS[CAR_SPEC[name]]
        for view in ("front", "back", "cabin"):
            RP.fresh()
            col = L.reset_collection("Preview")
            RP.studio(col, 12.0)
            ob = build(col, name, 0, flat=False)
            ob.name = name
            if view == "cabin":  # стекло в превью непрозрачное — убрать; подсветить салон
                for c in list(ob.children_recursive):
                    if c.name.startswith("glass"):
                        bpy.data.objects.remove(c)
                e = sp.eye
                li = bpy.data.lights.new("CabinFill", "POINT")
                li.energy = 60
                lo = bpy.data.objects.new("CabinFill", li)
                col.objects.link(lo)
                lo.location = L.U(e[0] + 0.3, e[1] + 0.1, e[2] + 0.3)
            base = f"{sub or RENDER_SUB}/car_{name}_{view}"
            if view == "front":
                out += RP.shoot(base, L.U(3.4, 1.7, 4.6), L.U(0, 0.75, 0.2), lens=40, res=(1400, 900), clay=False)
            elif view == "back":
                out += RP.shoot(base, L.U(-3.2, 1.9, -4.8), L.U(0, 0.75, -0.3), lens=40, res=(1400, 900), clay=False)
            else:
                e = sp.eye
                out += RP.shoot(base, L.U(e[0], e[1], e[2]), L.U(e[0] + 0.12, e[1] - 0.22, e[2] + 1.0), lens=18,
                                res=(1400, 900), clay=False)
    return out


def render():
    import render_previews as RP
    out = []
    RP.fresh()
    col = L.reset_collection("Preview")
    RP.studio(col, 14.0)
    items = [("DonkeyCart_Melons", -2.2, 0.0, 35), ("DonkeyCart_Sacks", 1.6, -1.0, 35), ("Donkey_Khurjun", 4.2, 1.8, -30)]
    for i, (name, x, z, yaw) in enumerate(items):
        ob = build(col, name, 0)
        ob.name = f"{name}_{i}"
        ob.location = L.U(x, 0, z)
        ob.rotation_euler = (0, 0, math.radians(-yaw))
    out += RP.shoot(f"{RENDER_SUB}/01_donkeys", L.U(3.0, 3.6, 8.5), L.U(0.8, 0.8, 0.2), lens=30, res=(1400, 900), clay=False)
    RP.fresh()
    col = L.reset_collection("Preview")
    RP.studio(col, 10.0)
    items = [("Motorcycle", -2.4, 0.0, 60), ("Motorcycle_Sidecar", -0.6, 0.4, 60), ("Trike_Cargo", 1.6, 0.0, 60),
             ("Bicycle_Loaded", 3.4, 0.6, 60)]
    for i, (name, x, z, yaw) in enumerate(items):
        ob = build(col, name, 0)
        ob.name = f"{name}_{i}"
        ob.location = L.U(x, 0, z)
        ob.rotation_euler = (0, 0, math.radians(-yaw))
    out += RP.shoot(f"{RENDER_SUB}/02_moto", L.U(1.5, 2.6, 6.5), L.U(0.5, 0.6, 0.2), lens=32, res=(1400, 900), clay=False)
    RP.fresh()
    col = L.reset_collection("Preview")
    RP.studio(col, 14.0)
    for i, (name, x, z, yaw) in enumerate([("HorseCart_Hay", -1.4, 0.0, 35), ("Horse_Saddled", 2.4, 0.8, -30),
                                           ("Donkey_Khurjun", 4.0, 2.2, -30)]):
        ob = build(col, name, 0, flat=False)
        ob.name = f"{name}_{i}"
        ob.location = L.U(x, 0, z)
        ob.rotation_euler = (0, 0, math.radians(-yaw))
    out += RP.shoot(f"{RENDER_SUB}/04_horses", L.U(3.0, 3.8, 9.0), L.U(0.8, 1.0, 0.2), lens=30, res=(1400, 900), clay=False)
    return out


if __name__ == "__main__":
    args = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    cmd = args[0] if args else "stats"
    rest = args[1:] or None
    if cmd == "export":
        stats(rest)
        export_all(rest)
    elif cmd == "export_to":      # -- export_to <папка> [имена]: выгрузка вне проекта (проверка)
        export_all(rest[1:] or None, rest[0])
    elif cmd == "render_cars":
        print("RENDERS", render_cars(rest))
    elif cmd == "render":
        print("RENDERS", render())
    else:
        stats(rest)
