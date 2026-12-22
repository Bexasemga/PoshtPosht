"""Подвал Чорсу (2026-12-20): два спуска (север/юг), кольцевой сводчатый коридор под залом и 6 кладовых-ниш с товаром.

Координаты Unity. Пол подвала y = -3.4, потолок — низ земли (-0.55). Кольцо r 15.5..18.5, углы — как Dir в Unity (0° = +Z).
Лестница: проём x ±1.5, z 9.0..14.2 (север) и зеркально на юг; 20 ступеней по 0.17 × 0.26 м. Внизу площадка и вход в кольцо.
Один меш (LOD0) с MeshCollider в Unity: стены, пол, ступени, потолок. Палитра + текстуры Arch (плитка стен/пола).
"""
import math
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from mathutils import Vector  # noqa: E402

import generate_arch as AR  # noqa: E402
import generate_chorsu as G  # noqa: E402
import generate_hall as H  # noqa: E402

K = ["PaveDark", "ConcreteDark", "Concrete", "Porcelain", "Turquoise", "Metal", "Silver", "BulbAmber", "WoodMid", "WoodDark",
     "Sand", "ClothRed", "Terracotta", "Cream", "Olive", "Gold", "Stone"]
PVD, CDK, CON, POR, TUR, MET, SIL, BULB, WDM, WDK, SND, RED, TER, CRM, OLV, GLD, STO = range(17)
RULES = {
    "Porcelain": AR.Spec("Arch", "WallTile", (1.2, 1.2), jitter=False),
    "ConcreteDark": AR.Spec("Arch", "FloorTileDark", (1.2, 1.2), jitter=False),
}
FLOOR_Y, CEIL_Y = -3.4, -0.55
R0, R1 = 15.5, 18.5
EDGES = [  # ((r0, y0), (r1, y1), ключ, зона): f пол, i внутренняя стена, o внешняя стена, v свод
    ((R0, FLOOR_Y), (R1, FLOOR_Y), CDK, "f"),
    ((R1, FLOOR_Y), (R1, -1.9), POR, "o"), ((R1, -1.9), (R1, -1.8), TUR, "o"), ((R1, -1.8), (R1, -1.4), CON, "o"),
    ((R1, -1.4), (18.0, -0.9), CON, "v"), ((18.0, -0.9), (17.0, CEIL_Y), CON, "v"),
    ((17.0, CEIL_Y), (16.0, -0.9), CON, "v"), ((16.0, -0.9), (R0, -1.4), CON, "v"),
    ((R0, -1.4), (R0, -1.8), CON, "i"), ((R0, -1.8), (R0, -1.9), TUR, "i"), ((R0, -1.9), (R0, FLOOR_Y), POR, "i"),
]
STAIR_HALF_DEG = math.degrees(math.asin(H.STAIR_X / R0)) + 0.4          # проём во внутренней стене у спусков
ALCOVES = (36.0, 72.0, 108.0, 252.0, 288.0, 324.0)                      # кладовые: углы входов
ALC_U, ALC_D = 1.6, 3.2                                                  # полуширина, глубина (r 18.5..21.7)
ALC_HALF_DEG = math.degrees(math.asin(ALC_U / R1)) + 0.1


def dirp(r, a, y):
    t = math.radians(a)
    return Vector((r * math.sin(t), y, r * math.cos(t)))


def P(a, r, u, y):
    """Точка в системе ниши: угол оси, радиус вдоль оси, смещение вбок, высота."""
    t = math.radians(a)
    return Vector((r * math.sin(t) + u * math.cos(t), y, r * math.cos(t) - u * math.sin(t)))


def in_window(a, centers, half):
    return any(abs((a - c + 180) % 360 - 180) < half for c in centers)


def ring(m, step=5.0):
    n = int(360 / step)
    cr, cy = (R0 + R1) / 2, (FLOOR_Y + CEIL_Y) / 2
    for k in range(n):
        a0, a1 = k * step, (k + 1) * step
        am = (a0 + a1) / 2
        for (ra, ya), (rb, yb), key, zone in EDGES:
            if zone == "i" and in_window(am, (0.0, 180.0), STAIR_HALF_DEG):
                continue
            if zone == "o" and in_window(am, ALCOVES, ALC_HALF_DEG):
                continue
            nrm = dirp(cr - (ra + rb) / 2, am, cy - (ya + yb) / 2)                    # внутрь коридора
            m.face([dirp(ra, a0, ya), dirp(ra, a1, ya), dirp(rb, a1, yb), dirp(rb, a0, yb)], key, out=nrm)
    for k in range(30):                                                               # лампы под сводом
        a = 6.0 + k * 12.0
        m.box(tuple(dirp(17.0, a, -0.75)), (0.16, 0.12, 0.16), BULB, yaw=a)
        m.box(tuple(dirp(17.0, a, -0.66)), (0.05, 0.08, 0.05), MET, yaw=a)
    G.sector(m, 18.25, 18.48, 0, 360, -1.3, -1.2, MET, MET, 6.0, ends=False)         # кабельный лоток по внешней стене
    G.sector(m, 15.52, 15.62, 0, 360, -1.05, -0.95, SIL, SIL, 12.0, ends=False)      # труба по внутренней


def stairs(m, sgn):
    X = H.STAIR_X
    z0, z1 = H.STAIR_Z0, H.STAIR_Z1
    n, rise, run = 20, 0.17, (z1 - z0) / 20
    zz = lambda z: sgn * z                                            # noqa: E731
    for k in range(n):
        ya, yb = -rise * k, -rise * (k + 1)
        za, zb = z0 + run * k, z0 + run * (k + 1)
        m.face([(-X, yb, zz(za)), (X, yb, zz(za)), (X, yb, zz(zb)), (-X, yb, zz(zb))], CDK if k % 2 else PVD, out=(0, 1, 0))      # проступь
        m.face([(-X, ya, zz(za)), (X, ya, zz(za)), (X, yb, zz(za)), (-X, yb, zz(za))], CRM, out=(0, 0, sgn))                      # подступёнок
        for sx in (-1, 1):                                                                                                    # стены шахты до земли
            m.face([(sx * X, yb, zz(za)), (sx * X, yb, zz(zb)), (sx * X, 0.0, zz(zb)), (sx * X, 0.0, zz(za))], POR, out=(-sx, 0, 0))
    # площадка и вход в кольцо
    zl = math.sqrt(R0 * R0 - X * X) + 0.2
    m.face([(-X, FLOOR_Y, zz(z1)), (X, FLOOR_Y, zz(z1)), (X, FLOOR_Y, zz(zl)), (-X, FLOOR_Y, zz(zl))], CDK, out=(0, 1, 0))
    m.face([(-X, CEIL_Y, zz(z1)), (X, CEIL_Y, zz(z1)), (X, CEIL_Y, zz(zl)), (-X, CEIL_Y, zz(zl))], CON, out=(0, -1, 0))
    for sx in (-1, 1):
        m.face([(sx * X, FLOOR_Y, zz(z1)), (sx * X, FLOOR_Y, zz(zl)), (sx * X, CEIL_Y, zz(zl)), (sx * X, CEIL_Y, zz(z1))], POR, out=(-sx, 0, 0))
    # перила вдоль ступеней: поручень и стойки
    for sx in (-1, 1):
        for k in range(0, n, 4):
            za = z0 + run * k
            m.box((sx * (X - 0.06), -rise * k + 0.45, zz(za)), (0.04, 0.9, 0.04), MET)
        m.box((sx * (X - 0.06), -rise * n / 2 + 0.9, zz((z0 + z1) / 2)), (0.05, 0.05, 1.0 * (z1 - z0)), MET)
    for sx in (-1, 1):                                                                    # бра на стенах шахты: проём открыт, под потолок не повесить
        m.box((sx * (X - 0.03), -1.35, zz(12.6)), (0.06, 0.3, 0.16), MET)
        m.box((sx * (X - 0.1), -1.35, zz(12.6)), (0.1, 0.2, 0.12), BULB)


def alcove(m, a, kind):
    """Кладовая за аркой во внешней стене кольца: комната + товар по типу. Эти типы — своя «история»."""
    u, r0, r1 = ALC_U, R1, R1 + ALC_D
    ceil = -0.75
    # комната: пол, потолок, задняя и боковые стены
    m.face([P(a, r0, -u, FLOOR_Y), P(a, r0, u, FLOOR_Y), P(a, r1, u, FLOOR_Y), P(a, r1, -u, FLOOR_Y)], CDK, out=(0, 1, 0))
    m.face([P(a, r0, -u, ceil), P(a, r0, u, ceil), P(a, r1, u, ceil), P(a, r1, -u, ceil)], CON, out=(0, -1, 0))
    m.face([P(a, r1, -u, FLOOR_Y), P(a, r1, u, FLOOR_Y), P(a, r1, u, ceil), P(a, r1, -u, ceil)], POR if kind != 0 else SIL,
           out=-dirp(1, a, 0))
    for sx in (-1, 1):
        m.face([P(a, r0, sx * u, FLOOR_Y), P(a, r1, sx * u, FLOOR_Y), P(a, r1, sx * u, ceil), P(a, r0, sx * u, ceil)],
               POR if kind != 0 else SIL, out=P(a, 0, -sx, 0) - P(a, 0, 0, 0))
    m.box(tuple(P(a, (r0 + r1) / 2, 0, ceil + 0.05)), (0.16, 0.1, 0.16), BULB, yaw=a)
    B = lambda rr, uu, y, sz, key, dy=0.0: m.box(tuple(P(a, rr, uu, y)), sz, key, yaw=a + dy)    # noqa: E731
    if kind == 0:                                                                     # холодная камера: туши на рельсе
        B(r0 + 0.5, 0, -1.15, (2.8, 0.05, 0.05), MET)
        B(r0 + 1.6, 0, -1.15, (2.8, 0.05, 0.05), MET)
        for i in range(5):
            for rr in (r0 + 0.5, r0 + 1.6):
                B(rr, -1.1 + i * 0.55, -1.75, (0.3, 1.1, 0.22), RED)
                B(rr, -1.1 + i * 0.55, -1.78, (0.1, 1.05, 0.24), CRM)
        B(r1 - 0.2, 0, -2.7, (1.6, 1.4, 0.5), SIL)
    elif kind == 1:                                                                   # молочная: ящики с бутылками и бидоны
        for i in range(3):
            for j in range(3):
                B(r1 - 0.6 - i * 0.7, -1.0 + j * 0.8, -3.2, (0.5, 0.35, 0.6), CRM)
                B(r1 - 0.6 - i * 0.7, -1.0 + j * 0.8, -2.85, (0.46, 0.35, 0.56), TUR if (i + j) % 2 else CRM)
        for j in range(3):
            m.cyl(tuple(P(a, r0 + 0.9, -1.0 + j * 0.45, FLOOR_Y)), 0.17, 0.6, 8, SIL)
    elif kind == 2:                                                                   # овощи: ящики стопками
        for i in range(4):
            for j in range(3):
                for h in range(2 if (i + j) % 2 else 1):
                    B(r1 - 0.5 - i * 0.65, -1.0 + j * 0.9, -3.2 + h * 0.3, (0.55, 0.28, 0.75), WDM)
                    B(r1 - 0.5 - i * 0.65, -1.0 + j * 0.9, -3.0 + h * 0.3, (0.5, 0.06, 0.7), (TER, OLV, RED)[(i + j + h) % 3])
    elif kind == 3:                                                                   # сухие товары: мешки
        for i in range(4):
            for j in range(3):
                for h in range(2):
                    m.cyl(tuple(P(a, r1 - 0.55 - i * 0.7, -1.0 + j * 0.9 + 0.1 * h, FLOOR_Y + 0.4 * h)), 0.3, 0.42, 7, SND if (i + h) % 2 else CRM, top_radius=0.22)
    elif kind == 4:                                                                   # бочки
        for i in range(3):
            for j in range(3):
                x_ = P(a, r1 - 0.6 - i * 0.85, -1.0 + j * 0.9, FLOOR_Y)
                m.cyl(tuple(x_), 0.33, 0.9, 10, WDM, top_radius=0.3)
                m.cyl(tuple(x_ + Vector((0, 0.2, 0))), 0.345, 0.06, 10, MET)
                m.cyl(tuple(x_ + Vector((0, 0.62, 0))), 0.335, 0.06, 10, MET)
    else:                                                                             # мука и хлеб: мешки + тележка
        for i in range(3):
            for j in range(3):
                m.cyl(tuple(P(a, r1 - 0.55 - i * 0.7, -1.0 + j * 0.9, FLOOR_Y)), 0.28, 0.75, 7, CRM, top_radius=0.2)
        B(r0 + 0.7, 0.9, -3.0, (0.7, 0.5, 0.5), WDM)
        B(r0 + 0.7, 0.9, -2.55, (0.5, 0.05, 0.9), MET)
        m.cyl(tuple(P(a, r0 + 0.7, 0.55, FLOOR_Y)), 0.17, 0.05, 6, MET)


def build_basement(col, lod=0):
    m = G.MB()
    ring(m, 5.0 if lod == 0 else 10.0)
    stairs(m, 1)
    stairs(m, -1)
    for i, a in enumerate(ALCOVES):
        alcove(m, a, i)
    return AR.finish_textured(m, "SM_ChorsuBasement_LOD%d" % lod, col, K, RULES, tex=lod == 0)


if __name__ == "__main__":
    import bpy
    import posht_lib as L
    bpy.ops.wm.read_factory_settings(use_empty=True)
    c = L.reset_collection("B")
    o = build_basement(c, 0)
    o.data.calc_loop_triangles()
    print("TRIS_BASE", len(o.data.loop_triangles))
