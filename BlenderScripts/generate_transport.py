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
import posht_organic as O  # noqa: E402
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


def _leg(d, zn, z, x, k, top_y, joint, stifle, S, part_leg, part_shin, fur, sock, w):
    """Нога копытного. S — масштаб толщин, w — воксель."""
    lod = d.lod
    jy, jz = joint[zn]
    rt = (0.5, 0.2)[lod]
    if want(d, part_leg):
        if zn == "F":
            pr = [("e", (x * 0.92, top_y - 0.02 * S, z - 0.02 * S), (0.085 * S, 0.17 * S, 0.12 * S)),
                  ("c", (x, top_y - 0.08 * S, z), (x, (top_y + jy) / 2, z + jz * 0.5), 0.072 * S * k, 0.055 * S * k),
                  ("c", (x, (top_y + jy) / 2, z + jz * 0.5), (x, jy, z + jz), 0.055 * S * k, 0.041 * S)]
        else:
            sy, sz = stifle
            pr = [("e", (x * 0.85, top_y + 0.0 * S, z - 0.01), (0.1 * S, 0.2 * S, 0.17 * S)),
                  ("c", (x, top_y - 0.06 * S, z), (x, sy, z + sz * 0.8), 0.105 * S, 0.082 * S),
                  ("c", (x, sy, z + sz * 0.8), (x, (sy + jy) / 2, z + (sz + jz) / 2), 0.08 * S, 0.056 * S),
                  ("c", (x, (sy + jy) / 2, z + (sz + jz) / 2), (x, jy, z + jz), 0.056 * S, 0.04 * S),
                  ("e", (x, jy + 0.03 * S, z + jz - 0.02 * S), (0.032 * S, 0.05 * S, 0.034 * S))]
        O.skin(d, pr, lambda p, n: fur, w, 5, rt)
    if want(d, part_shin):
        hz = z + (0.03 if zn == "F" else -0.04) * S
        pr = [("e", (x, jy, z + jz), (0.044 * S, 0.056 * S, 0.047 * S)),
              ("c", (x, jy, z + jz), (x, 0.12 * S, hz - 0.01 * S), 0.034 * S, 0.029 * S),
              ("e", (x, 0.115 * S, hz - 0.012 * S), (0.036 * S, 0.034 * S, 0.042 * S)),
              ("c", (x, 0.11 * S, hz - 0.01 * S), (x, 0.05 * S, hz + 0.012 * S), 0.031 * S, 0.04 * S)]
        O.skin(d, pr, lambda p, n: sock, w * 0.8, 3, (0.6, 0.22)[lod])
        d.tb((x, 0.058 * S, hz + 0.012 * S), (x, 0.0, hz + 0.024 * S), 0.043 * S, (12, 6)[lod], "ShoeDark", r1=0.056 * S)
        if lod == 0:
            d.tb((x, 0.062 * S, hz + 0.011 * S), (x, 0.052 * S, hz + 0.013 * S), 0.045 * S, 12, "Stone" if sock == "Stone" else sock)


def _donkey(d, z0=0.0):
    """Ишак стоя, мордой в +Z; z0 — сдвиг фигуры по Z. Гладкая шкура (posht_organic): серый, светлые брюхо, морда и очки у глаз,
    стоячая грива щёткой, тёмный ремень по спине с крестом на плечах, длинные уши-листья."""
    lod = d.lod
    G, Lt, Dk = "Stone", "HairGrey", "Hair"
    w, rt = (0.02, 0.03)[lod], (0.42, 0.2)[lod]
    with d.at((0, 0, z0)):
        if want(d, "body"):
            pr = [("e", (0, 0.83, 0.02), (0.205, 0.225, 0.44)), ("e", (0, 0.79, -0.05), (0.215, 0.2, 0.3)),      # бочка и живот
                  ("e", (0, 0.88, -0.36), (0.19, 0.2, 0.22)), ("e", (0, 0.84, -0.44), (0.17, 0.2, 0.15)),         # круп
                  ("e", (0, 0.87, 0.34), (0.17, 0.23, 0.2)), ("e", (0, 0.8, 0.44), (0.12, 0.15, 0.13)),           # плечи и грудь
                  ("e", (0, 1.0, 0.26), (0.085, 0.09, 0.17)),                                                     # холка
                  ("c", (0, 0.94, 0.4), (0, 1.1, 0.55), 0.145, 0.108), ("c", (0, 1.1, 0.55), (0, 1.22, 0.655), 0.108, 0.088)]

            def coat(p, n):
                if n.y < -0.55 and p.y < 0.76 and abs(p.z) < 0.42:
                    return Lt
                if lod == 0 and n.y > 0.55 and abs(p.x) < 0.022 and -0.55 < p.z < 0.42:
                    return Dk
                return G
            O.skin(d, pr, coat, w, 7, rt)
            for i in range((13, 5)[lod]):                                                                         # грива щёткой
                t = i / (12.0, 4.0)[lod]
                b = Vector((0, 1.305, 0.61)).lerp(Vector((0, 1.075, 0.32)), t)
                O.tuft(d, b, b + Vector((0, 0.068 - 0.02 * t, -0.052)), 0.018, Dk, n=(4, 2)[lod], spread=0.022, segs=(5, 3)[lod])
        for zn, z in (("F", 0.36), ("B", -0.36)):
            for sn, s in (("L", -1), ("R", 1)):
                _leg(d, zn, z, s * 0.1, 1.0, 0.78, JOINT, STIFLE, 1.0, f"leg_{zn}{sn}", f"shin_{zn}{sn}", G, G, (0.014, 0.024)[lod])
        if want(d, "head"):
            pr = [("e", (0, 1.2, 0.665), (0.084, 0.09, 0.09)), ("e", (0, 1.245, 0.75), (0.092, 0.105, 0.115)),    # затылок, лоб
                  ("e", (0, 1.165, 0.775), (0.074, 0.095, 0.085)),                                                 # ганаши (щёки)
                  ("c", (0, 1.21, 0.8), (0, 1.075, 0.965), 0.076, 0.058), ("e", (0, 1.05, 0.985), (0.066, 0.062, 0.072)),
                  ("e", (0, 1.015, 0.985), (0.05, 0.04, 0.055)),                                                   # губа
                  ("e", (-0.055, 1.235, 0.83), (0.03, 0.034, 0.04)), ("e", (0.055, 1.235, 0.83), (0.03, 0.034, 0.04))]   # надбровья

            def face(p, n):
                if p.z > 0.945 and p.y < 1.13:
                    return Lt
                return G
            O.skin(d, pr, face, (0.012, 0.022)[lod], 5, (0.45, 0.22)[lod])
            for s in (-1, 1):
                if lod == 0:
                    O.eye(d, (s * 0.07, 1.215, 0.846), 0.0215, s)
                    d.sp((s * 0.03, 1.062, 1.048), 1.0, "EyeDark", segs=8, rings=5, sc=(0.012, 0.016, 0.009))     # ноздри
                else:
                    d.sp((s * 0.074, 1.215, 0.846), 0.022, "EyeDark", segs=6, rings=4)
            if lod == 0:
                d.tb((-0.045, 1.022, 1.034), (0.045, 1.022, 1.034), 0.0035, 5, Dk)                                # линия рта
                d.ring((0, 1.12, 0.905), 0.079, 0.0085, 18, "Leather", sides=5, axis="z")                         # недоуздок
                for s in (-1, 1):
                    d.beam((s * 0.079, 1.12, 0.905), (s * 0.088, 1.3, 0.735), 0.02, 0.006, "Leather")
                    d.sp((s * 0.082, 1.12, 0.905), 0.012, "Gold", segs=7, rings=5)
                d.beam((-0.088, 1.3, 0.735), (0.088, 1.3, 0.735), 0.02, 0.006, "Leather")
                O.tuft(d, (0, 1.33, 0.73), (0, 1.29, 0.835), 0.018, Dk, n=6, spread=0.024)                        # чёлка
        for sn, s in (("L", -1), ("R", 1)):
            if want(d, f"ear_{sn}"):
                O.ear(d, (s * 0.05, 1.3, 0.715), (s * 0.13, 1.61, 0.665), 0.052, G, Dk, (s * 0.45, 0, 1))
        if want(d, "tail"):
            O.skin(d, [("c", (0, 0.97, -0.55), (0, 0.78, -0.625), 0.028, 0.02), ("c", (0, 0.78, -0.625), (0, 0.55, -0.635), 0.02, 0.015)],
                   lambda p, n: G, 0.012, 3, (0.5, 0.25)[lod])
            O.tuft(d, (0, 0.58, -0.635), (0, 0.34, -0.65), 0.02, Dk, n=(9, 3)[lod], spread=0.035)


def _harness(d, z0, shaft_x):
    """Хомут, попона, постромки к оглоблям (всё — часть body)."""
    if not want(d, "body"):
        return
    lod = d.lod
    with d.at((0, 0, z0)):
        d.ring((0, 1.0, 0.46), 0.15, 0.04, (10, 7)[lod], "Leather", sides=4, axis="z")
        if lod == 0:
            d.ring((0, 1.0, 0.46), 0.15, 0.018, 10, "Gold", sides=3, axis="z")          # медные бляхи
        _blanket(d, (0, 0.84), 0.232, 0.232, -0.3, 0.2, 95, "Bordo", "Gold")            # попона с бахромой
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
            c = (x, top + 0.17 + y * 0.32, z_front + z)
            if lod == 0:                                                                # мятый тюк: скруглён, торчат соломины, перетянут верёвкой
                O.skin(d, [("e", (c[0] + a * 0.16, c[1] + b * 0.07, c[2] + e * 0.13), (0.115, 0.1, 0.115)) for a in (-1, 0, 1) for b in (-1, 1) for e in (-1, 0, 1)],
                       lambda p, n: "ChalkYellow", 0.022, 3, 0.35)
                for k in (-0.12, 0.12):                                                 # обвязка
                    q = [(-0.275, -0.12), (-0.24, 0.165), (0.24, 0.165), (0.275, -0.12)]
                    for (x0, y0), (x1, y1) in zip(q, q[1:]):
                        d.tb((c[0] + x0, c[1] + y0, c[2] + k), (c[0] + x1, c[1] + y1, c[2] + k), 0.009, 5, "Rope")
                for k in range(26):
                    b0 = Vector((c[0] + d.r.uniform(-0.25, 0.25), c[1] + 0.16, c[2] + d.r.uniform(-0.22, 0.22)))
                    d.tb(b0, b0 + Vector((d.r.uniform(-0.09, 0.09), d.r.uniform(0.0, 0.06), d.r.uniform(-0.09, 0.09))), 0.004, 3, "RaisinGold" if k % 3 == 0 else "ChalkYellow", r1=0.002)
            else:
                d.bx(c, (0.52, 0.33, 0.48), "ChalkYellow")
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


def _blanket(d, c, rx, ry, z0, z1, ang, key, hem):
    """Попона: лист по дуге спины (эллипс rx × ry с центром c) от −ang до +ang градусов, кайма и бахрома."""
    n = (22, 10)[d.lod]
    pt = lambda i, k: (c[0] + (rx + k) * math.sin(math.radians(-ang + 2 * ang * i / n)), c[1] + (ry + k) * math.cos(math.radians(-ang + 2 * ang * i / n)))  # noqa: E731
    for i in range(n):
        (x0, y0), (x1, y1) = pt(i, 0.0), pt(i + 1, 0.0)
        out = Vector((x0 + x1 - 2 * c[0], y0 + y1 - 2 * c[1], 0))
        edge = i in (0, n - 1)
        for za, zb, kk in ((z0, z0 + 0.035, hem), (z0 + 0.035, z1 - 0.035, hem if edge else key), (z1 - 0.035, z1, hem)):
            d.face([(x0, y0, za), (x1, y1, za), (x1, y1, zb), (x0, y0, zb)], d.k(kk), out=out)
            d.face([(x0, y0, za), (x1, y1, za), (x1, y1, zb), (x0, y0, zb)], d.k(key), out=-out)
    if d.lod == 0:
        for i in (0, n):
            x, y = pt(i, 0.0)
            for k in range(13):
                z = z0 + 0.015 + (z1 - z0 - 0.03) * k / 12
                d.tb((x, y, z), (x * 1.01, y - 0.05, z), 0.006, 4, hem, r1=0.009)


def b_donkey(d):
    """Отдельный ишак, привязанный (без повозки) — с перемётными сумами-хурджунами."""
    _donkey(d, 0.0)
    if not want(d, "body"):
        return
    lod = d.lod
    _blanket(d, (0, 0.84), 0.232, 0.232, -0.3, 0.2, 100, "AdrasPurple", "Gold")
    for s in (-1, 1):                                                                         # хурджуны: набитые ковровые сумы
        body, trim = ("Bordo", "Gold") if s < 0 else ("AdrasPink", "Cream")
        O.skin(d, [("e", (s * 0.27, 0.82, -0.05 + z), (0.085, 0.15, 0.1)) for z in (-0.12, 0.0, 0.12)] + [("e", (s * 0.255, 0.95, -0.05), (0.05, 0.08, 0.19))],
               lambda p, n: trim if lod == 0 and (abs((p.y * 100) % 9 - 4.5) < 1.1) and 0.7 < p.y < 0.93 else body, (0.012, 0.024)[lod], 3, (0.5, 0.25)[lod])
        if lod == 0:
            for k in range(9):                                                                # кисти понизу
                z = -0.05 - 0.17 + k * 0.0425
                d.tb((s * 0.275, 0.7, z), (s * 0.282, 0.615, z), 0.009, 5, trim, r1=0.014)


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
    """Гнедая лошадь: гладкая шкура (posht_organic), чёрные грива, хвост и «чулки», звезда на лбу, уздечка с бляхами."""
    lod = d.lod
    B, Dk, W = "HairBrown", "Hair", "Cream"
    w, rt = (0.026, 0.042)[lod], (0.42, 0.2)[lod]
    with d.at((0, 0, z0)):
        if want(d, "body"):
            pr = [("e", (0, 1.24, 0.02), (0.29, 0.31, 0.62)), ("e", (0, 1.2, -0.05), (0.3, 0.28, 0.42)),
                  ("e", (0, 1.3, -0.5), (0.28, 0.28, 0.33)), ("e", (0, 1.22, -0.62), (0.25, 0.27, 0.2)),
                  ("e", (0, 1.28, 0.48), (0.25, 0.33, 0.29)), ("e", (0, 1.2, 0.64), (0.19, 0.22, 0.17)),
                  ("e", (0, 1.49, 0.36), (0.11, 0.11, 0.26)),
                  ("c", (0, 1.36, 0.56), (0, 1.6, 0.78), 0.215, 0.155), ("c", (0, 1.6, 0.78), (0, 1.79, 0.95), 0.155, 0.115)]
            O.skin(d, pr, lambda p, n: B, w, 7, rt)
            for i in range((17, 6)[lod]):                                                                         # грива на левую сторону
                t = i / (16.0, 5.0)[lod]
                b = Vector((0, 1.9, 0.9)).lerp(Vector((0, 1.56, 0.45)), t)
                O.tuft(d, b, b + Vector((-0.12 - 0.02 * (i % 3), -0.2 - 0.05 * math.sin(t * 3.1), 0.03)), 0.03, Dk, n=(4, 2)[lod], spread=0.04, segs=(5, 3)[lod])
        for zn, z in (("F", HLEG_Z), ("B", -HLEG_Z)):
            for sn, s in (("L", -1), ("R", 1)):
                _leg(d, zn, z, s * 0.15, 1.0, 1.14, HJOINT, HSTIFLE, 1.42, f"leg_{zn}{sn}", f"shin_{zn}{sn}", B, Dk, (0.02, 0.034)[lod])
        if want(d, "head"):
            pr = [("e", (0, 1.8, 0.99), (0.1, 0.12, 0.12)), ("e", (0, 1.8, 1.07), (0.098, 0.11, 0.11)),
                  ("e", (0, 1.69, 1.09), (0.082, 0.12, 0.1)),
                  ("c", (0, 1.77, 1.12), (0, 1.53, 1.3), 0.088, 0.064), ("e", (0, 1.475, 1.345), (0.068, 0.072, 0.075)),
                  ("e", (0, 1.43, 1.335), (0.052, 0.045, 0.06)),
                  ("e", (-0.066, 1.76, 1.135), (0.032, 0.036, 0.044)), ("e", (0.066, 1.76, 1.135), (0.032, 0.036, 0.044))]

            def face(p, n):
                if p.y < 1.47 and p.z > 1.3:
                    return Dk
                if lod == 0 and abs(p.x) < 0.03 - abs(p.y - 1.75) * 0.35 and n.z > 0.2 and 1.66 < p.y < 1.83:
                    return W
                return B
            O.skin(d, pr, face, (0.014, 0.026)[lod], 5, (0.45, 0.22)[lod])
            for s in (-1, 1):
                if lod == 0:
                    O.eye(d, (s * 0.083, 1.742, 1.15), 0.025, s)
                    d.sp((s * 0.034, 1.48, 1.412), 1.0, "EyeDark", segs=8, rings=5, sc=(0.014, 0.02, 0.01))
                else:
                    d.sp((s * 0.088, 1.742, 1.15), 0.026, "EyeDark", segs=6, rings=4)
            if lod == 0:
                d.tb((-0.05, 1.436, 1.392), (0.05, 1.436, 1.392), 0.004, 5, "ShoeDark")
                d.ring((0, 1.58, 1.235), 0.09, 0.01, 18, "Leather", sides=5, axis="z")
                for s in (-1, 1):
                    d.beam((s * 0.09, 1.58, 1.235), (s * 0.1, 1.88, 1.0), 0.024, 0.007, "Leather")
                    d.sp((s * 0.094, 1.58, 1.235), 0.015, "Gold", segs=8, rings=5)
                    d.tb((s * 0.09, 1.56, 1.25), (s * 0.16, 1.62, 0.6), 0.007, 5, "Leather")                      # повод
                d.beam((-0.1, 1.86, 1.03), (0.1, 1.86, 1.03), 0.024, 0.007, "Leather")
                O.tuft(d, (0, 1.92, 1.02), (0.01, 1.76, 1.17), 0.024, Dk, n=8, spread=0.034)
        for sn, s in (("L", -1), ("R", 1)):
            if want(d, f"ear_{sn}"):
                O.ear(d, (s * 0.055, 1.87, 1.0), (s * 0.085, 2.055, 1.02), 0.042, B, Dk, (s * 0.35, 0, 1))
        if want(d, "tail"):
            O.tuft(d, (0, 1.4, -0.8), (0, 1.05, -0.96), 0.045, Dk, n=(8, 3)[lod], spread=0.03, segs=(6, 4)[lod])
            O.tuft(d, (0, 1.12, -0.93), (0, 0.5, -0.97), 0.045, Dk, n=(16, 4)[lod], spread=0.075, segs=(6, 4)[lod])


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
        _blanket(d, (0, 1.25), 0.325, 0.33, -0.08, 0.32, 100, "Bordo", "Gold")                # седёлка по спине
        for s in (-1, 1):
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
    _blanket(d, (0, 1.25), 0.325, 0.33, -0.24, 0.34, 108, "AdrasPurple", "Gold")             # попона-курпача по спине
    O.skin(d, [("e", (0, 1.585, 0.05), (0.17, 0.05, 0.2)), ("e", (0, 1.62, 0.21), (0.08, 0.075, 0.05)), ("e", (0, 1.63, -0.13), (0.16, 0.07, 0.05)),
               ("e", (-0.17, 1.5, 0.05), (0.05, 0.1, 0.14)), ("e", (0.17, 1.5, 0.05), (0.05, 0.1, 0.14))],
           lambda p, n: "Leather", (0.016, 0.03)[lod], 5, (0.5, 0.3)[lod])                     # седло с лукой и задником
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
            r["CapGrey"] = sp("SeatCloth")
            r["Leather"] = sp("Leather")
            r["WoodDark"] = Spec("Wood", "Walnut", (0.5, 0.25), long_u=True)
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
            if name == "Car_Van":
                import car_van
                car_van.smooth(ob)
            else:
                L.shade(ob, 32)
    elif name != "Minivan":  # животные: шкура гладкая, попона и сбруя — с рёбрами
        for ob in objs.values():
            L.shade(ob, 48)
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
    out += RP.shoot(f"{RENDER_SUB}/05_faces", L.U(5.4, 1.75, 6.6), L.U(3.4, 1.25, 1.9), lens=52, res=(1400, 900), clay=False)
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
