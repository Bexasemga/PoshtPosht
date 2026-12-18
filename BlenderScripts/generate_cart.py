"""Деревянная тачка (Этап 1). Blender -b -P generate_cart.py

Визуал строго поверх физики CartRigFactory (координаты в Unity-метрах, pivot — земля между колёсами):
платформа 0.8×1.3 на высоте 0.5, решётчатые борта 0.26 + откидной задний борт, колёса R0.25 на x=±0.48, z=0.1; ручки к хвату (y 0.85, z -1.22);
ножки (±0.3, 0.2..0.48, -0.55). Колесо — отдельный меш с pivot в центре оси (его вращает CartPhysics).
Апгрейды (заготовки): высокие борта SM_Cart_Up_Rails.
"""
import math
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from mathutils import Matrix, Vector  # noqa: E402

import posht_lib as L  # noqa: E402
from posht_lib import U  # noqa: E402

PLATFORM_Y = 0.5
WHEEL_R = 0.25
WHEEL_X = 0.48
WHEEL_Z = 0.1

# индексы материалов тела
W_MID, W_DARK, W_LIGHT, METAL, BURLAP = 0, 1, 2, 3, 4
BODY_KEYS = ["WoodMid", "WoodDark", "WoodLight", "Metal", "Burlap"]


def tex_rules():
    """Дерево и мешковина тележки героя -> группа Wood (металл остаётся палитрой)."""
    from generate_arch import Spec
    wood = (1.0, 0.5)
    return {"WoodMid": Spec("Wood", "PineRaw", wood, long_u=True), "WoodLight": Spec("Wood", "PineRaw", wood, long_u=True),
            "WoodDark": Spec("Wood", "DarkOld", wood, long_u=True), "Burlap": Spec("Wood", "Burlap", (0.5, 0.5))}


def ubox(bm, center, size, mi, bevel=0.006, rot=None):
    """Коробка в координатах Unity (size тоже в Unity-осях)."""
    c = U(*center)
    s = (size[0], size[2], size[1])
    return L.bm_box(bm, c, s, mi, bevel=bevel, rot=rot)


def build_body(col, lod=0):
    r = L.rng(7)
    bm = L.bm_begin()
    bv = 0.006 if lod == 0 else 0.0
    # --- доски платформы (поперёк, с зазорами и лёгкой неровностью)
    n = 9 if lod == 0 else 5
    pl = 1.3 / n
    for i in range(n):
        z = -0.65 + pl * (i + 0.5)
        mi = [W_MID, W_LIGHT, W_MID][i % 3]
        ubox(bm, (r.uniform(-0.004, 0.004), PLATFORM_Y - 0.02, z), (0.74, 0.04, pl - 0.012), mi, bv)
    # --- продольные балки рамы, переходящие в ручки
    for x in (-0.33, 0.33):
        ubox(bm, (x, PLATFORM_Y - 0.065, 0.0), (0.06, 0.05, 1.34), W_DARK, bv)
        a, b = Vector((x, PLATFORM_Y - 0.04, -0.62)), Vector((x, 0.85, -1.22))
        d = b - a
        mid = (a + b) / 2
        # ручка: брусок, повёрнутый вдоль отрезка
        q = Vector((0, 0, 1)).rotation_difference(Vector((d.x, d.y, d.z)).normalized())
        # брусок вдоль Unity Z, повёрнутый по отрезку (матрица Unity-осей -> Blender-оси)
        conv = Matrix(((-1, 0, 0), (0, 0, -1), (0, 1, 0)))  # Unity -> Blender
        rot = conv @ q.to_matrix() @ conv.inverted()
        L.bm_box(bm, L.U(*mid), (0.05, d.length, 0.05), W_DARK, bevel=bv, rot=rot)
    # хват — цилиндр
    L.bm_cyl(bm, U(-0.38, 0.852, -1.225), U(0.38, 0.852, -1.225), 0.021, 8, mat_index=W_LIGHT)
    # поперечина между ручками
    ubox(bm, (0, 0.7, -0.98), (0.66, 0.04, 0.04), W_DARK, bv)
    # --- решётчатые борта высотой 0.26 (= CartRigFactory.BoardHeight): нижняя доска, рейки-балясины, поручень
    BH = 0.26
    for side in (-1, 1):
        x = side * 0.385
        ubox(bm, (x, PLATFORM_Y + 0.04, 0), (0.035, 0.07, 1.3), W_MID, bv)            # нижняя доска
        ubox(bm, (x, PLATFORM_Y + BH - 0.015, 0), (0.04, 0.03, 1.32), W_LIGHT, bv)    # поручень
        ubox(bm, (x, PLATFORM_Y + 0.155, 0), (0.03, 0.022, 1.3), W_MID, bv)          # средняя рейка
        n_bal = 9 if lod == 0 else 5
        for i in range(n_bal):
            z = -0.6 + 1.2 * i / (n_bal - 1)
            ubox(bm, (x, PLATFORM_Y + BH / 2 + 0.02, z), (0.028, BH - 0.06, 0.028), W_DARK, bv)
    # передний борт — сплошной щит (за ним ничего не скатывается вперёд)
    ubox(bm, (0, PLATFORM_Y + BH / 2, 0.635), (0.8, BH, 0.035), W_MID, bv)
    ubox(bm, (0, PLATFORM_Y + BH - 0.015, 0.645), (0.82, 0.03, 0.04), W_LIGHT, bv)
    # задний откидной борт — решётка на петлях (откидывается для выгрузки)
    ubox(bm, (0, PLATFORM_Y + 0.04, -0.635), (0.8, 0.07, 0.035), W_MID, bv)
    ubox(bm, (0, PLATFORM_Y + BH - 0.015, -0.635), (0.8, 0.03, 0.035), W_LIGHT, bv)
    for xx in (-0.27, -0.09, 0.09, 0.27):
        ubox(bm, (xx, PLATFORM_Y + BH / 2 + 0.02, -0.635), (0.028, BH - 0.06, 0.028), W_DARK, bv)
    for xx in (-0.3, 0.3):  # петли
        L.bm_cyl(bm, U(xx - 0.04, PLATFORM_Y + 0.01, -0.655), U(xx + 0.04, PLATFORM_Y + 0.01, -0.655), 0.014, 6, mat_index=METAL)
    for xx in (-0.39, 0.39):  # щеколды
        ubox(bm, (xx, PLATFORM_Y + BH - 0.05, -0.62), (0.02, 0.05, 0.06), METAL, 0)
    # мешковина на дне: «подушка» для дынь (на физике — трение PM_CartPlatform)
    ubox(bm, (0, PLATFORM_Y + 0.004, 0), (0.72, 0.008, 1.2), BURLAP, 0)
    ubox(bm, (0.12, PLATFORM_Y + 0.009, -0.25), (0.3, 0.006, 0.4), BURLAP, 0)
    # --- металлические уголки по углам и стяжки
    for sx in (-1, 1):
        for sz in (-1, 1):
            ubox(bm, (sx * 0.39, PLATFORM_Y + 0.13, sz * 0.64), (0.05, 0.26, 0.05), METAL, 0)
    for z in (-0.4, 0.4):
        for sx in (-1, 1):
            ubox(bm, (sx * 0.33, PLATFORM_Y - 0.065, z), (0.07, 0.06, 0.03), METAL, 0)
    # --- ось колёс и кронштейны
    L.bm_cyl(bm, U(-0.5, WHEEL_R, WHEEL_Z), U(0.5, WHEEL_R, WHEEL_Z), 0.018, 6, mat_index=METAL)
    for x in (-0.33, 0.33):
        ubox(bm, (x, (WHEEL_R + PLATFORM_Y - 0.09) / 2, WHEEL_Z), (0.04, PLATFORM_Y - 0.09 - WHEEL_R + 0.03, 0.06), METAL, 0)
    # --- задние ножки и передний упор
    for x in (-0.3, 0.3):
        ubox(bm, (x, 0.34, -0.55), (0.05, 0.28, 0.05), W_DARK, bv)
        ubox(bm, (x, 0.205, -0.55), (0.06, 0.02, 0.06), METAL, 0)
    ubox(bm, (0, 0.40, 0.62), (0.6, 0.16, 0.04), W_DARK, bv)
    ob = L.new_object(f"SM_Cart_Body_LOD{lod}", bm, col, BODY_KEYS)
    L.recalc_normals(ob)
    L.shade(ob)
    return ob


def build_wheel(col, lod=0):
    """Колесо со спицами, ось вдоль Unity X, pivot в центре."""
    bm = L.bm_begin()
    segs = 16 if lod == 0 else 10
    R, w = WHEEL_R, 0.05
    # обод из сегментов-брусков
    for i in range(segs):
        a0 = i / segs * 2 * math.pi
        a1 = (i + 1) / segs * 2 * math.pi
        for (r_in, r_out, mi, ww) in ((R - 0.045, R - 0.012, 0, w), (R - 0.012, R, 2, w + 0.008)):
            pts = []
            for a in (a0, a1):
                for rr in (r_in, r_out):
                    pts.append((math.sin(a) * rr, math.cos(a) * rr))
            # 8 вершин сегмента: ось колеса — Blender X (Unity -X, симметрично)
            vs = []
            for x in (-ww / 2, ww / 2):
                for (zy, zz) in pts:
                    vs.append(bm.verts.new((x, zy, zz)))
            # грани: (a0 in, a0 out, a1 in, a1 out) x2
            idx = [(0, 1, 3, 2), (4, 6, 7, 5), (0, 4, 5, 1), (2, 3, 7, 6), (1, 5, 7, 3), (0, 2, 6, 4)]
            for q in idx:
                f = bm.faces.new([vs[k] for k in q])
                f.material_index = mi
    # ступица
    L.bm_cyl(bm, (-0.045, 0, 0), (0.045, 0, 0), 0.045, 8, mat_index=1)
    L.bm_cyl(bm, (-0.05, 0, 0), (0.05, 0, 0), 0.022, 6, mat_index=2)
    # спицы
    n_sp = 8 if lod == 0 else 6
    for i in range(n_sp):
        a = i / n_sp * 2 * math.pi
        L.bm_cyl(bm, (0, math.sin(a) * 0.04, math.cos(a) * 0.04),
                 (0, math.sin(a) * (R - 0.04), math.cos(a) * (R - 0.04)), 0.011, 5, mat_index=1)
    L.bm_merge_dupes(bm, 1e-5)
    ob = L.new_object(f"SM_Cart_Wheel_LOD{lod}", bm, col, ["WoodMid", "WoodDark", "Metal"])
    L.recalc_normals(ob)
    L.shade(ob)
    return ob


def build_upgrade_rails(col):
    """Апгрейд «высокие борта» (решётка как на референсе). Пока только визуал-заготовка."""
    bm = L.bm_begin()
    for side in (-1, 1):
        x = side * 0.385
        ubox(bm, (x, PLATFORM_Y + 0.33, 0), (0.03, 0.03, 1.3), 0, 0.005)
        for z in [-0.62 + i * 0.155 for i in range(9)]:
            ubox(bm, (x, PLATFORM_Y + 0.22, z), (0.03, 0.2, 0.03), 1, 0.004)
    ob = L.new_object("SM_Cart_Up_Rails", bm, col, ["WoodLight", "WoodDark"])
    L.shade(ob)
    return ob


def build_cart(col, lod=0, with_wheels=True):
    """Сборка для превью: тело + 2 колеса на своих местах (корень — пустышка)."""
    root = L.empty("Cart", col)
    body = build_body(col, lod)
    body.parent = root
    if with_wheels:
        for side, name in ((-1, "L"), (1, "R")):
            w = build_wheel(col, lod)
            w.name = f"Wheel_{name}"
            w.parent = root
            w.location = U(side * WHEEL_X, WHEEL_R, WHEEL_Z)
    return root


if __name__ == "__main__":
    col = L.reset_collection("Cart")
    build_cart(col)
    L.purge_orphans()
    print("CART_OK")
