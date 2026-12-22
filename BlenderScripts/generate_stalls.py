"""Прилавки (Этап 1: тестовый фруктовый прилавок + общие пропсы). Blender -b -P generate_stalls.py

Локальные оси прилавка (Unity): ширина по X (2.2 м), лицом к покупателю +Z, pivot — на земле по центру
передней кромки стола. Стол 0.9 м (как в greybox), глубина 1.1 м. Навес выше роста (низ фестонов ≥ 2.05 м).
Вариативность — StallStyle: цвета навеса, товары по ящикам, seed для мелкой случайности.
"""
import math
import os
import sys
from dataclasses import dataclass, field

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from mathutils import Matrix, Vector  # noqa: E402

import posht_lib as L  # noqa: E402
from posht_lib import U  # noqa: E402

WIDTH, DEPTH, TABLE_H = 2.2, 1.1, 0.9


@dataclass
class StallStyle:
    seed: int = 1
    cloth: tuple = ("ClothYellow", "ClothGreen")
    top_goods: list = field(default_factory=lambda: ["Pomegranate", "Apple", "Tomato"])
    ground_goods: list = field(default_factory=lambda: ["Watermelon", "Melon"])
    crate_wood: str = "WoodLight"
    ground_crate: str = "CrateGreen"
    bulb: bool = True
    sign: bool = True


def ubox(bm, c, s, mi, bevel=0.0, rot=None):
    L.bm_box(bm, U(*c), (s[0], s[2], s[1]), mi, bevel=bevel, rot=rot)


def crate(bm, c, size, mi_wood, mi_dark, tilt_deg=0.0):
    """Реечный ящик без крышки (Unity-координаты, c — центр дна). tilt — наклон к покупателю."""
    w, h, d = size
    rot = Matrix.Rotation(math.radians(tilt_deg), 3, "X")  # Blender X = ось ширины; + = перед ниже
    base = U(*c)

    def part(lc, ls, mi):
        # lc — локально в Unity-осях относительно центра дна
        p = rot @ U(*lc)
        L.bm_box(bm, base + p, (ls[0], ls[2], ls[1]), mi, rot=rot)

    part((0, 0.01, 0), (w, 0.02, d), mi_dark)
    for side in (-1, 1):  # торцы
        part((side * (w / 2 - 0.01), h / 2, 0), (0.02, h, d), mi_wood)
    for side in (-1, 1):  # продольные рейки
        for k, yy in enumerate((0.06, h - 0.05)):
            part((0, yy, side * (d / 2 - 0.01)), (w, 0.06, 0.02), mi_wood)
    return rot, base


def pile(col, goods, center, rot, area, layers=3, lod=1, seed=0):
    """Пирамида товара внутри ящика. center/rot — от crate(); area — (w, d) внутри."""
    import generate_products as P
    r = L.rng(seed)
    radius = {"Watermelon": 0.15, "Melon": 0.12, "Pomegranate": 0.047, "Apple": 0.038, "Tomato": 0.036}[goods]
    sp = radius * 1.9
    out = []
    w, d = area
    nx, nz = max(1, round(w / sp)), max(1, round(d / sp))
    for layer in range(layers):
        cx, cz = nx - layer, max(1, nz - layer)
        if cx < 1 or (layer > 0 and nz - layer < 1 and cx < 2):
            break
        for i in range(cx):
            for j in range(cz):
                lx = (i - (cx - 1) / 2) * sp + r.uniform(-0.01, 0.01) * sp
                lz = (j - (cz - 1) / 2) * sp + r.uniform(-0.01, 0.01) * sp
                ly = 0.02 + radius * (0.95 + layer * 1.45) + r.uniform(0, 0.15) * radius
                ob = P.BUILDERS[goods](col, r.randint(0, 1), lod)
                ob.location = center + rot @ U(lx, ly, lz)
                ob.rotation_euler = (r.uniform(-0.3, 0.3), r.uniform(-0.3, 0.3), r.uniform(0, 6.28))
                out.append(ob)
    return out


def build_stall(col, style: StallStyle, name="Stall"):
    r = L.rng(style.seed)
    root = L.empty(name, col)
    keys = ["WoodDark", "WoodMid", "WoodLight", style.cloth[0], style.cloth[1], "Metal", "BoardDark",
            "ChalkYellow", "BulbGlow", style.ground_crate, "Rubber"]
    K = {k: i for i, k in enumerate(keys)}
    bm = L.bm_begin()

    # --- каркас: стойки (задние выше — скат навеса к покупателю)
    back_z, front_z = -DEPTH - 0.15, 0.25
    front_h, back_h = 2.35, 2.75
    for x in (-WIDTH / 2, WIDTH / 2):
        ubox(bm, (x, front_h / 2, front_z), (0.07, front_h, 0.07), K["WoodDark"], 0.01)
        ubox(bm, (x, back_h / 2, back_z), (0.07, back_h, 0.07), K["WoodDark"], 0.01)
        ubox(bm, (x, 2.3, (front_z + back_z) / 2), (0.05, 0.05, front_z - back_z), K["WoodMid"])
    # --- стол
    ubox(bm, (0, TABLE_H - 0.03, -DEPTH / 2), (WIDTH, 0.06, DEPTH), K["WoodMid"], 0.008)
    n = 6
    for i in range(n):  # передняя обшивка вертикальными досками
        x = -WIDTH / 2 + (i + 0.5) * WIDTH / n
        ubox(bm, (x, (TABLE_H - 0.06) / 2, -0.02), (WIDTH / n - 0.015, TABLE_H - 0.06, 0.03),
             K[["WoodLight", "WoodMid"][i % 2]], 0.004)
    for x in (-WIDTH / 2 + 0.05, WIDTH / 2 - 0.05):
        ubox(bm, (x, (TABLE_H - 0.06) / 2, -DEPTH + 0.05), (0.06, TABLE_H - 0.06, 0.06), K["WoodDark"])

    # --- ящики на столе (наклонены к покупателю)
    top = []
    cw = (WIDTH - 0.1) / 3
    for i, goods in enumerate(style.top_goods[:3]):
        x = -WIDTH / 2 + 0.05 + cw * (i + 0.5)
        c = (x, TABLE_H + 0.1, -0.45)
        rot, base = crate(bm, c, (cw - 0.04, 0.16, 0.7), K[style.crate_wood], K["WoodDark"], tilt_deg=14)
        ubox(bm, (x, TABLE_H + 0.05, -0.78), (cw - 0.06, 0.1, 0.06), K["WoodDark"])  # подпорка сзади
        top.append((goods, base, rot, (cw - 0.1, 0.62)))
    # --- ящики на земле перед прилавком (крупный товар)
    ground = []
    for i, goods in enumerate(style.ground_goods[:2]):
        x = (-0.55 if i == 0 else 0.55) + r.uniform(-0.04, 0.04)
        c = (x, 0.0, 0.45)
        rot, base = crate(bm, c, (0.95, 0.28, 0.6), K[style.ground_crate], K["WoodDark"], tilt_deg=0)
        ground.append((goods, base, rot, (0.85, 0.5)))

    # --- навес: полосы ткани от задней перекладины к передней + фестоны
    stripes = 8
    a_back, a_front = (2.75, back_z - 0.1), (2.2, front_z + 0.45)
    for i in range(stripes):
        x0 = -WIDTH / 2 - 0.12 + i * (WIDTH + 0.24) / stripes
        x1 = x0 + (WIDTH + 0.24) / stripes
        sag = 0.04
        pts = [U(x0, a_back[0], a_back[1]), U(x1, a_back[0], a_back[1]),
               U(x1, a_front[0] - sag, a_front[1]), U(x0, a_front[0] - sag, a_front[1])]
        mi = K[style.cloth[0]] if i % 2 == 0 else K[style.cloth[1]]
        L.bm_poly(bm, pts, mi)
        L.bm_poly(bm, list(reversed(pts)), mi)  # двусторонняя ткань (низ виден из-под навеса)
        # фестон-треугольник
        xm = (x0 + x1) / 2
        tri = [U(x0, a_front[0] - sag, a_front[1]), U(x1, a_front[0] - sag, a_front[1]),
               U(xm, a_front[0] - 0.2, a_front[1] + 0.01)]
        L.bm_poly(bm, tri, mi)
        L.bm_poly(bm, list(reversed(tri)), mi)
    # --- лампочка на шнуре
    if style.bulb:
        bx = r.uniform(-0.3, 0.3)
        L.bm_cyl(bm, U(bx, 2.45, -0.3), U(bx, 2.05, -0.3), 0.004, 4, mat_index=K["Rubber"])
        L.bm_cyl(bm, U(bx, 2.07, -0.3), U(bx, 2.0, -0.3), 0.025, 6, mat_index=K["Metal"], radius1=0.018)
        L.bm_ico(bm, U(bx, 1.96, -0.3), 0.04, 1, mat_index=K["BulbGlow"])
    body = L.new_object(f"SM_{name}", bm, col, keys)
    L.shade(body, 46)
    body.parent = root

    # --- ценник на колышке (текст — только для превью; в игре — TextMeshPro поверх доски)
    if style.sign:
        sb = L.bm_begin()
        sx = WIDTH / 2 - 0.25
        L.bm_cyl(sb, U(sx, TABLE_H, 0.12), U(sx, TABLE_H + 0.38, 0.12), 0.012, 5, mat_index=1)
        L.bm_box(sb, U(sx, TABLE_H + 0.42, 0.13), (0.36, 0.02, 0.24), 0, bevel=0.006)
        sign = L.new_object(f"SM_{name}_PriceBoard", sb, col, ["BoardDark", "WoodMid"])
        L.shade(sign)
        sign.parent = root

    goods_objs = []
    for goods, base, rot, area in top:
        goods_objs += pile(col, goods, base, rot, area, layers=4, seed=r.randint(0, 9999))
    for goods, base, rot, area in ground:
        goods_objs += pile(col, goods, base, rot, area, layers=2, seed=r.randint(0, 9999))
    for g in goods_objs:
        g.parent = root
    return root


def price_text(col, text, loc_u, size=0.07, parent=None, yaw_deg=0.0):
    """Мелом по доске (превью). Текст в Unity будет TextMeshPro."""
    import bpy
    cu = bpy.data.curves.new("TXT_" + text, "FONT")
    cu.body = text
    cu.size = size
    cu.align_x = "CENTER"
    cu.align_y = "CENTER"
    cu.extrude = 0.002
    ob = bpy.data.objects.new("TXT_" + text, cu)
    col.objects.link(ob)
    ob.data.materials.append(L.mat("ChalkYellow"))
    ob.location = U(*loc_u)
    ob.rotation_euler = (math.radians(90), 0, math.radians(yaw_deg))
    if parent:
        ob.parent = parent
    return ob


if __name__ == "__main__":
    col = L.reset_collection("Stalls")
    build_stall(col, StallStyle())
    L.purge_orphans()
    print("STALLS_OK")
