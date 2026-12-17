"""Товары: дыня, арбуз, гранат, помидор, яблоко (Этап 1). Запуск: Blender -b -P generate_products.py

Каждый товар — функция build_<id>(col, variant, lod) -> Object. Pivot в центре (как у физического коллайдера).
Размеры дыни совпадают с капсулой CargoFactory (длина 0.32 вдоль Unity Z, радиус 0.12).
"""
import math
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import bmesh  # noqa: E402
import bpy  # noqa: E402
from mathutils import Vector  # noqa: E402

import posht_lib as L  # noqa: E402

LOD_SEGS = {0: 1.0, 1: 0.6, 2: 0.4}


def _seg(n, lod, mult=1):
    v = max(5, int(round(n * LOD_SEGS[lod])))
    return max(mult * 2, (v // mult) * mult) if mult > 1 else v


def _faces_by_angle(bm, axis="Y"):
    """Для каждой грани: (угол вокруг оси 0..1, высота вдоль оси -1..1)."""
    out = []
    for f in bm.faces:
        c = f.calc_center_median()
        if axis == "Y":
            a = math.atan2(c.z, c.x)
            h = c.y
        else:
            a = math.atan2(c.y, c.x)
            h = c.z
        out.append((f, (a / (2 * math.pi)) % 1.0, h))
    return out


def build_melon(col, variant=0, lod=0):
    """Узбекская дыня-«торпеда»: вытянутая, слегка рёбристая, пятнистая сетка, хвостик."""
    r = L.rng(100 + variant)
    segs, rings = _seg(16, lod, 4), _seg(10, lod)
    bm = L.bm_begin()
    L.bm_uvsphere(bm, (0, 0, 0), 1.0, segs, rings, scale=(0.118, 0.16, 0.118), mat_index=0, pole_axis="Y")
    # рёбра: каждая вторая долька чуть выпуклее
    for v in bm.verts:
        a = math.atan2(v.co.z, v.co.x)
        k = 1.0 + 0.035 * math.cos(a * segs / 2)
        v.co.x *= k
        v.co.z *= k
    # бороздки между дольками (светлые продольные линии, как на референсе) + редкие пятна сетки
    for f, a, h in _faces_by_angle(bm):
        s = int(a * segs)
        if s % 4 == 0:
            f.material_index = 1
    if lod < 2:
        L.bm_cyl(bm, L.U(0, 0, 0.155), L.U(0, 0.01, 0.19), 0.012, 5, mat_index=2, radius1=0.008)
    keys = [["MelonYellow", "MelonNet", "Stem"], ["MelonNet", "MelonYellow", "Stem"]][variant % 2]
    ob = L.new_object(f"SM_Melon_V{variant}_LOD{lod}", bm, col, keys)
    L.shade(ob, smooth_angle=50)
    return ob


def build_watermelon(col, variant=0, lod=0):
    """Арбуз: почти шар, тёмные «рваные» продольные полосы."""
    r = L.rng(200 + variant)
    segs, rings = _seg(24, lod, 4), _seg(12, lod)
    bm = L.bm_begin()
    L.bm_uvsphere(bm, (0, 0, 0), 1.0, segs, rings, scale=(0.15, 0.17, 0.15), mat_index=0, pole_axis="Y")
    # чистые продольные полосы (от полюса к полюсу) с редкими «рваными» краями
    for f, a, h in _faces_by_angle(bm):
        s = int(a * segs)
        if (s % 4) in (0, 1):
            f.material_index = 1
    if lod < 2:
        L.bm_cyl(bm, L.U(0, 0, 0.165), L.U(0, 0.0, 0.19), 0.01, 5, mat_index=2, radius1=0.007)
    keys = [["WatermelonLight", "WatermelonDark", "Stem"], ["WatermelonDark", "WatermelonLight", "Stem"]][variant % 2]
    ob = L.new_object(f"SM_Watermelon_V{variant}_LOD{lod}", bm, col, keys)
    L.shade(ob, smooth_angle=55)
    return ob


def build_pomegranate(col, variant=0, lod=0):
    """Гранат: слегка гранёный приплюснутый шар + корона из 6 зубцов."""
    r = L.rng(300 + variant)
    segs, rings = _seg(10, lod), _seg(8, lod)
    R = 0.047
    bm = L.bm_begin()
    L.bm_uvsphere(bm, (0, 0, 0), 1.0, segs, rings, scale=(R, R, R * 0.92), mat_index=0)
    for v in bm.verts:  # лёгкая угловатость
        v.co *= 1.0 + r.uniform(-0.04, 0.04)
    for f in bm.faces:
        if f.calc_center_median().z < -0.01 and r.random() < 0.5:
            f.material_index = 1
    if lod < 2:
        top = R * 0.88
        L.bm_cyl(bm, (0, 0, top - 0.004), (0, 0, top + 0.012), 0.012, 6, mat_index=1, radius1=0.014)
        for i in range(6):  # зубцы короны
            a = i / 6 * 2 * math.pi
            base = Vector((math.cos(a) * 0.012, math.sin(a) * 0.012, top + 0.012))
            tip = Vector((math.cos(a) * 0.017, math.sin(a) * 0.017, top + 0.026))
            side = Vector((-math.sin(a), math.cos(a), 0)) * 0.005
            L.bm_poly(bm, [base - side, base + side, tip], mat_index=1)
            L.bm_poly(bm, [tip, base + side, base - side], mat_index=1)
    keys = [["Pomegranate", "PomegranateDark"], ["PomegranateDark", "Pomegranate"]][variant % 2]
    ob = L.new_object(f"SM_Pomegranate_V{variant}_LOD{lod}", bm, col, keys)
    L.shade(ob, smooth_angle=40)
    return ob


def build_tomato(col, variant=0, lod=0):
    segs, rings = _seg(12, lod), _seg(8, lod)
    R = 0.036
    bm = L.bm_begin()
    L.bm_uvsphere(bm, (0, 0, 0), 1.0, segs, rings, scale=(R, R, R * 0.78), mat_index=0)
    for v in bm.verts:
        a = math.atan2(v.co.y, v.co.x)
        k = 1.0 + 0.05 * math.cos(a * 5)
        v.co.x *= k
        v.co.y *= k
    if lod < 2:
        top = R * 0.78
        for i in range(5):  # звёздочка-чашелистик
            a = i / 5 * 2 * math.pi
            tip = Vector((math.cos(a) * 0.02, math.sin(a) * 0.02, top - 0.002))
            side = Vector((-math.sin(a), math.cos(a), 0)) * 0.004
            c = Vector((0, 0, top + 0.003))
            L.bm_poly(bm, [c - side, c + side, tip], mat_index=1)
            L.bm_poly(bm, [tip, c + side, c - side], mat_index=1)
    ob = L.new_object(f"SM_Tomato_V{variant}_LOD{lod}", bm, col, ["Tomato", "Leaf"])
    L.shade(ob, smooth_angle=50)
    return ob


def build_apple(col, variant=0, lod=0):
    segs, rings = _seg(12, lod), _seg(8, lod)
    R = 0.038
    bm = L.bm_begin()
    L.bm_uvsphere(bm, (0, 0, 0), 1.0, segs, rings, scale=(R, R, R * 0.9), mat_index=0)
    for v in bm.verts:  # ямка сверху и сужение книзу
        if v.co.z > R * 0.75 and abs(v.co.x) < R * 0.35 and abs(v.co.y) < R * 0.35:
            v.co.z -= R * 0.25
        if v.co.z < 0:
            v.co.x *= 0.9
            v.co.y *= 0.9
    if lod < 2:
        L.bm_cyl(bm, (0, 0, R * 0.6), (0.003, 0, R * 1.15), 0.003, 4, mat_index=1)
    keys = [["AppleRed", "Stem"], ["AppleGreen", "Stem"]][variant % 2]
    ob = L.new_object(f"SM_Apple_V{variant}_LOD{lod}", bm, col, keys)
    L.shade(ob, smooth_angle=50)
    return ob


BUILDERS = {
    "Melon": build_melon,
    "Watermelon": build_watermelon,
    "Pomegranate": build_pomegranate,
    "Tomato": build_tomato,
    "Apple": build_apple,
}

# Товары этапа 3 (generate_goods.py) — та же сигнатура build(col, variant, lod)
from generate_goods import NEW_BUILDERS  # noqa: E402
BUILDERS.update(NEW_BUILDERS)
# Этап 6 (17.12): текстурные модели (UV + TEX_Goods / TEX_Cloth) поверх палитровых; старые build_* остаются для рендера «до»
from generate_goods_tex import TEX_BUILDERS  # noqa: E402
BUILDERS.update(TEX_BUILDERS)


def build_all(col):
    """Все товары, варианты и LOD в ряд (для .blend и экспорта)."""
    objs = {}
    x = 0.0
    for name, fn in BUILDERS.items():
        for v in range(2):
            for lod in range(3):
                ob = fn(col, v, lod)
                ob.location = (x, lod * 0.5, 0.3)
                objs[ob.name] = ob
            x += 0.45
    return objs


if __name__ == "__main__":
    col = L.reset_collection("Products")
    build_all(col)
    L.purge_orphans()
    print("PRODUCTS_OK", len(col.objects))
