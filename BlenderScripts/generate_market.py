"""Торговая среда (этап 3): 5 типов прилавков × ширина 2.2 м (уличные ряды) и 3.0 м (кольца под куполом),
с LOD0/1/2, плюс реквизит (корзина, мешок, штабель ящиков). Blender -b -P generate_market.py

Локальные оси (Unity): ширина по X, лицом к покупателю +Z, pivot — на земле по центру передней кромки стола.
Стол 0.9 м, глубина 1.1 м (как greybox). Навес: низ фестонов ≥ 2.0 м.
Перед столом (z 0..+0.75) стоит «нижняя выкладка» — ChorsuArtDresser даёт ей коллайдер.

Бюджет (бриф: оптимизированная геометрия): груда товара = бугристый «холм» цвета товара + несколько
настоящих плодов сверху (LOD0). Так прилавок ≈ 3–4 тыс. треугольников вместо 42 тыс. у прототипа этапа 1.
LOD1 — каркас попроще и только холмы; LOD2 — коробки.
"""
import math
import os
import random
import sys
from dataclasses import dataclass, field

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import bmesh  # noqa: E402
import bpy  # noqa: E402
from mathutils import Matrix, Vector  # noqa: E402

import generate_products as P  # noqa: E402
import posht_lib as L  # noqa: E402
import posht_text as TX  # noqa: E402
from generate_chorsu import MB, UP  # noqa: E402
from generate_arch import Spec, join, project_face  # noqa: E402
from posht_tex import TB, enc, slice_of  # noqa: E402

TABLE_H, DEPTH = 0.9, 1.1

# товар -> (радиус «плода» для холма, цвета холма, вариантов цвета)
GOODS = {
    "Tomato": (0.036, ["Tomato"]), "Cucumber": (0.025, ["Cucumber"]), "Pepper": (0.04, ["PepperRed", "PepperYellow"]),
    "Apple": (0.038, ["AppleRed", "AppleGreen"]), "Pomegranate": (0.047, ["Pomegranate"]),
    "Grapes": (0.04, ["GrapeGreen", "GrapeDark"]), "Melon": (0.12, ["MelonYellow"]), "Watermelon": (0.15, ["WatermelonDark"]),
    "Kuraga": (0.016, ["Kuraga"]), "Raisin": (0.008, ["Raisin", "RaisinGold"]), "Walnut": (0.016, ["Walnut"]),
    "Almond": (0.012, ["Almond"]), "Date": (0.016, ["Date"]), "Kurt": (0.018, ["Kurt"]),
    "SpiceRed": (0.004, ["SpiceRed"]), "SpiceYellow": (0.004, ["SpiceYellow"]), "Zira": (0.004, ["Zira"]),
}


# Этап 6: горки товара — текстура-«россыпь» (слой Goods, тайл в метрах ≈ клеток × диаметр плода), UV — проекция сверху.
# Ключ — товар; для винограда слой выбирается по цвету (ключ палитры горки).
PILE = {
    "Tomato": ("PileTomato", 0.5), "Apple": ("PileApple", 0.53), "Pomegranate": ("PilePomegranate", 0.56),
    "Grapes": ("PileGrapes", 0.45), "GrapeDark": ("PileGrapesDark", 0.45), "Cucumber": ("PileCucumber", 0.6),
    "Pepper": ("PilePepper", 0.56), "Melon": ("PileMelon", 0.72), "Watermelon": ("PileWatermelon", 0.9),
    "Kuraga": ("PileKuraga", 0.42), "Raisin": ("PileRaisin", 0.42), "Walnut": ("PileWalnut", 0.32),
    "Almond": ("PileAlmond", 0.3), "Date": ("PileDate", 0.3), "Kurt": ("PileKurt", 0.36),
    "SpiceRed": ("SpiceRed", 0.3), "SpiceYellow": ("SpiceYellow", 0.3), "Zira": ("Zira", 0.2),
}


def pile_of(goods, key=None):
    """(слой, тайл м) для горки товара или None (палитра)."""
    if key == "GrapeDark":
        goods = "GrapeDark"
    p = PILE.get(goods)
    return (slice_of("Goods", p[0]), p[1] * 0.75) if p else None  # ×0.75: проекция сверху растягивает на склонах


# Товары, у которых на горке лежат настоящие плоды (весь видимый слой, а не рисунок на плоскости):
# goods -> (полуось по полюсу, поперёк, [(кожура, вес)], шаг укладки м, сегменты, кольца)
COVER = {
    "Tomato": (0.028, 0.036, [("Tomato", 1)], 0.062, 6, 4),
    "Apple": (0.036, 0.038, [("AppleRed", 4), ("AppleGreen", 1)], 0.066, 6, 4),
    "Pomegranate": (0.043, 0.045, [("Pomegranate", 1)], 0.08, 6, 4),
    "Pepper": (0.04, 0.034, [("PepperRed", 1), ("PepperYellow", 1)], 0.06, 6, 4),
}
BERRY = {"GrapeGreen": "PileGrapes", "GrapeDark": "PileGrapesDark"}


def cover_fruit(st, base, R, w, d, h, goods, key, rnd, rad):
    """Выкладывает плоды по всей поверхности холма (как у mound_rect: высота h в центре) — настоящая геометрия."""
    import generate_goods_tex as GT
    if goods == "Cucumber":  # огурцы лежат вдоль ящика рядами
        for j in range(int((d - 0.05) / 0.048) + 1):
            for i in range(int((w - 0.1) / 0.12) + 1):
                u = (i - (int((w - 0.1) / 0.12)) / 2) * 0.12 + rnd.uniform(-0.03, 0.03)
                v = (j - (int((d - 0.05) / 0.048)) / 2) * 0.048 + rnd.uniform(-0.008, 0.008)
                dome = max(0.0, 1 - 0.55 * (u / (w / 2)) ** 2 - 0.55 * (v / (d / 2)) ** 2)
                GT.fruit_ball(st.tb, base + R @ Vector((u, h * dome + 0.02 + rnd.uniform(0, 0.012), v)),
                              0.07, 0.021, "Cucumber", 6, rnd, up=False, yaw=rnd.uniform(-0.45, 0.45))
        return True
    if goods == "Grapes":
        step, berry = 0.034, BERRY.get(key, "PileGrapes")
    elif goods in COVER:
        rp, rq, skins, step, sg, rg = COVER[goods]
    else:
        return False
    nx, nz = int((w - step) / step) + 1, int((d - step) / step) + 1
    for i in range(nx):
        for j in range(nz):
            u = (i - (nx - 1) / 2) * step + rnd.uniform(-0.25, 0.25) * step
            v = (j - (nz - 1) / 2) * step + rnd.uniform(-0.25, 0.25) * step
            dome = max(0.0, 1 - 0.55 * (u / (w / 2)) ** 2 - 0.55 * (v / (d / 2)) ** 2)
            y = h * dome + (0.016 if goods == "Grapes" else rq * 0.55) + rnd.uniform(0, 0.01)
            p = base + R @ Vector((u, y, v))
            if goods == "Grapes":
                GT.blob(st.tb, p, (0.019,) * 3, 5, 3, berry, rnd, 0.02)
            else:
                skin = rnd.choices([k for k, _ in skins], [wt for _, wt in skins])[0]
                GT.fruit_ball(st.tb, p, rp, rq, skin, sg, rnd, rings=rg)
    return True


@dataclass
class StallType:
    name: str
    cloth: tuple
    top: list            # (вид, товар) по слотам стола: crate | tray | cone | stack | atlas
    ground: list         # (вид, товар) перед столом: crate | sack | basket
    shelf: list = field(default_factory=list)   # товар на задней полке (мелкие миски)
    seed: int = 1


TYPES = {
    "Vegetable": StallType("Vegetable", ("ClothGreen", "ClothWhite"),
                           [("crate", "Tomato"), ("crate", "Cucumber"), ("crate", "Pepper"), ("crate", "Tomato")],
                           [("crate", "Pepper"), ("basket", "Cucumber")], ["Tomato", "Pepper", "Cucumber"], 11),
    "Fruit": StallType("Fruit", ("ClothYellow", "ClothGreen"),
                       [("crate", "Pomegranate"), ("crate", "Apple"), ("crate", "Grapes"), ("crate", "Apple")],
                       [("crate", "Melon"), ("crate", "Watermelon")], ["Pomegranate", "Grapes", "Apple"], 12),
    "DriedFruit": StallType("DriedFruit", ("ClothRed", "ClothWhite"),
                            [("tray", "Kuraga"), ("tray", "Raisin"), ("tray", "Walnut"), ("tray", "Almond"), ("tray", "Date")],
                            [("sack", "Walnut"), ("basket", "Kuraga")], ["Date", "Raisin", "Almond"], 13),
    "Spice": StallType("Spice", ("ClothBlue", "ClothWhite"),
                       [("cone", "SpiceRed"), ("cone", "SpiceYellow"), ("cone", "Zira"), ("tray", "Kurt"), ("cone", "SpiceRed")],
                       [("sack", "SpiceYellow"), ("sack", "SpiceRed")], ["Zira", "Kurt", "SpiceYellow"], 14),
    "Textile": StallType("Textile", ("ClothRed", "Cream"),
                         [("atlas", "Atlas"), ("atlas", "Atlas"), ("atlas", "Atlas")],
                         [("atlas_crate", "Atlas"), ("atlas_crate", "Atlas")], [], 16),
    "Bread": StallType("Bread", ("ClothOrange", "ClothWhite"),
                       [("lean", "Non"), ("stack", "Non"), ("lean", "Non"), ("stack", "Non")],
                       [("basket", "Non"), ("sack", "Zira")], ["Kurt", "Kurt", "Kurt"], 15),
}

# палитра прилавка: каркас + ткани + реквизит; товары добавляются по ключам GOODS
BASE_KEYS = ["WoodDark", "WoodMid", "WoodLight", "Metal", "BoardDark", "ChalkYellow", "BulbGlow", "Rubber",
             "Burlap", "CrateGreen", "Cream", "Gold", "ClothWhite", "ClothYellow", "ClothGreen", "ClothRed",
             "ClothBlue", "ClothOrange", "Turquoise", "NonCrust", "NonCenter"]


# --- раскатка текстур на каркас (этап 6, палатки/прилавки): дерево, навесы-икат, сюзане-подзор.
# Билдеры по-прежнему пишут грани палитровыми ключами; «псевдоключи» с ~ (навес, подзор стола) и ключи дерева
# переводятся в текстурные грани перед finish() — см. Stall.finish_body. На LOD2 остаётся палитра.
AWN, SUZ = "~awn:", "~suz:"
WOOD_MAP = {"WoodDark": "DarkOld", "WoodMid": "PineRaw", "WoodLight": "PineRaw", "CrateGreen": "PaintGreen"}
AWN_MAP = {"ClothRed": "IkatB", "ClothOrange": "IkatC", "ClothYellow": "IkatC", "ClothGreen": "IkatA",
           "ClothBlue": "IkatA", "ClothWhite": "Canvas", "Cream": "Canvas", "AdrasPink": "IkatA", "AdrasPurple": "IkatC"}
# подзоры столов (29.12): слой, группа, как ложится — "along" полотно лежит на боку во всю ширину стола, "tile" — тайл в метрах; цвет для LOD2
SKIRTS = (("SuzaniPalak", "Cloth2", "along", "ClothRed"), ("SuzaniB", "Cloth", "crop", "ClothRed"), ("Kurak", "Cloth2", "tile", "ClothOrange"),
          ("SuzaniBukhara", "Cloth2", "along", "ClothWhite"), ("Kilim", "Cloth2", "stripe", "ClothRed"), ("SuzaniC", "Cloth", "crop", "ClothWhite"),
          ("SuzaniBodom", "Cloth2", "along", "ClothYellow"))
AWN_TILE, CANVAS_TILE, WOOD_TILE, SUZ_TILE = (0.6, 0.9), (0.5, 0.5), (1.0, 0.5), (1.0, 1.75)


def awn_key(key, lod):
    """Ключ полосы навеса: на LOD0/1 — под текстуру (икат/холст), на LOD2 — цвет палитры."""
    return key if lod >= 2 else AWN + key


def skirt_key(n, lod):
    """Ключ подзора стола: сюзане №n (LOD0/1) либо цвет палитры (LOD2)."""
    n %= len(SKIRTS)
    return SKIRTS[n][3] if lod >= 2 else SUZ + str(n)


class Stall:
    """Накопитель меша прилавка с картой материалов «ключ палитры -> индекс»."""

    def __init__(self):
        self.m = MB()
        self.keys = list(BASE_KEYS)
        self.tb = TB()  # текстурные грани (горки-«россыпи»), приклеиваются к прилавку в конце

    def finish_tex(self, name, col):
        """Текстурные грани отдельным объектом (для join) или []."""
        return [self.tb.finish(name + "_tex", col, smooth_angle=60)] if self.tb.faces else []

    def finish_body(self, name, col, lod):
        """Палитровый каркас в меш. Грани дерева/навеса/подзора (LOD0–1) уходят в текстурные TEX_Wood/TEX_Cloth."""
        bm = self.m.bm
        dead = []
        if lod < 2:
            bm.faces.ensure_lookup_table()
            for f in bm.faces:
                key = self.keys[f.material_index]
                if key not in WOOD_MAP and not key.startswith(AWN) and not key.startswith(SUZ):
                    continue
                pts = [Vector((-v.co.x, v.co.z, -v.co.y)) for v in f.verts]  # Blender -> Unity
                nrm = Vector((-f.normal.x, f.normal.z, -f.normal.y))
                self._tex_face(pts, nrm, key)
                dead.append(f)
            if dead:
                bmesh.ops.delete(bm, geom=dead, context="FACES")
        keys = [k if not k.startswith("~") else "Cream" for k in self.keys]
        return self.m.finish(name, col, keys)

    def _tex_face(self, pts, nrm, key):
        """Грань в TB по ключу дерева/навеса/подзора (проекция — в generate_arch.project_face)."""
        if key in WOOD_MAP:
            spec = Spec("Wood", WOOD_MAP[key], WOOD_TILE, long_u=True)
        elif key.startswith(SUZ):
            layer, group, how, _ = SKIRTS[int(key[len(SUZ):])]
            if how == "crop" or abs(nrm.z) < 0.5:
                spec = Spec(group, layer, SUZ_TILE, centered=True)
            elif how == "tile":
                spec = Spec(group, layer, (0.72, 0.72), jitter=False)
            else:                                             # длинная сторона рисунка (v) — вдоль стола
                x0, x1 = min(p.x for p in pts), max(p.x for p in pts)
                y0, y1 = min(p.y for p in pts), max(p.y for p in pts)
                wd, sl = x1 - x0, slice_of(group, layer)
                if how == "stripe":
                    uv = lambda p: ((p.y - y0) / (y1 - y0), p.x / 0.9)   # noqa: E731
                else:
                    uv = lambda p: (0.5 + (p.y - (y0 + y1) / 2) * 1.85 / wd, (p.x - x0) / wd)   # noqa: E731
                self.tb.face(pts, "TEX_" + group, [enc(*uv(p), sl) for p in pts], out=nrm)
                return
        else:  # навес качается ветром: сильнее к передней кромке
            nm = AWN_MAP.get(key[len(AWN):], "IkatB")
            spec = Spec("Cloth", nm, CANVAS_TILE if nm == "Canvas" else AWN_TILE,
                        wind=lambda p: max(0.0, min(1.0, (p.z + 1.25) / 1.8)))
        project_face(self.tb, pts, nrm, spec)

    def mound_face(self, pts, key, out, pile, uvo=(0.0, 0.0)):
        """Грань горки: с pile — текстура (проекция сверху, тайл pile[1] м), иначе цвет палитры key."""
        if pile:
            sl, tile = pile
            self.tb.face(pts, "TEX_Goods", [enc(p.x / tile + uvo[0], p.z / tile + uvo[1], sl) for p in pts], out=out)
        else:
            self.m.face(pts, self.k(key), out=out)

    def k(self, key):
        if key not in self.keys:
            self.keys.append(key)
        return self.keys.index(key)

    def obox(self, c, size, key, R=None):
        """Коробка с произвольным поворотом R (Matrix 3x3 в осях Unity)."""
        R = R or Matrix.Identity(3)
        c = Vector(c)
        ax = [R @ Vector((size[0] / 2, 0, 0)), R @ Vector((0, size[1] / 2, 0)), R @ Vector((0, 0, size[2] / 2))]
        for i in range(3):
            for s in (-1, 1):
                n = ax[i] * s
                a, b = ax[(i + 1) % 3], ax[(i + 2) % 3]
                self.m.face([c + n + a + b, c + n - a + b, c + n - a - b, c + n + a - b], self.k(key), out=n)


def tilt(deg):
    """Наклон к покупателю: передний край (+Z) ниже."""
    return Matrix.Rotation(math.radians(deg), 3, "X")


# ===================================================================== холмы товара
def mound_rect(st, base, R, w, d, h, key, radius, rnd, nx=None, nz=None, pile=None):
    """Бугристая груда в прямоугольнике w×d (локально над base по R). Высота h в центре."""
    nx = nx or max(3, min(10, int(w / max(radius * 1.8, 0.05))))
    nz = nz or max(3, min(8, int(d / max(radius * 1.8, 0.05))))
    pts = {}
    for i in range(nx + 1):
        for j in range(nz + 1):
            u, v = i / nx * 2 - 1, j / nz * 2 - 1
            edge = (i in (0, nx)) or (j in (0, nz))
            dome = max(0.0, 1 - 0.55 * u * u - 0.55 * v * v)
            # шахматные бугры размером с плод: при гладком затенении читаются как сложенные шарики
            bump = (0.55 if (i + j) % 2 == 0 else -0.2) * radius + rnd.uniform(-0.12, 0.12) * radius
            y = 0.0 if edge else h * dome + bump
            pts[i, j] = base + R @ Vector((u * w / 2, max(0.0, y), v * d / 2))
    up = R @ UP
    uvo = ((base.x * 1.7) % 1.0, (base.z * 2.3 + base.y) % 1.0)  # соседние горки — разные куски тайла
    for i in range(nx):
        for j in range(nz):
            st.mound_face([pts[i, j], pts[i + 1, j], pts[i + 1, j + 1], pts[i, j + 1]], key, up, pile, uvo)


def mound_round(st, base, r, h, key, radius, rnd, segs=10, rings=3, pile=None):
    """Круглая горка (корзина, мешок, миска)."""
    grid = []
    for j in range(rings + 1):
        rr = r * (1 - j / rings)
        y = h * math.sin(math.pi / 2 * j / rings)
        row = []
        for i in range(segs):
            a = 2 * math.pi * i / segs
            jit = rnd.uniform(-0.3, 0.3) * radius if 0 < j < rings else 0
            row.append(Vector(base) + Vector((rr * math.cos(a), y + jit, rr * math.sin(a))))
        grid.append(row)
    uvo = ((base[0] * 1.7) % 1.0, (base[2] * 2.3 + base[1]) % 1.0)
    for j in range(rings):
        for i in range(segs):
            k = (i + 1) % segs
            q = [grid[j][i], grid[j][k], grid[j + 1][k], grid[j + 1][i]] if j < rings - 1 else [grid[j][i], grid[j][k], grid[j + 1][0]]
            st.mound_face(q, key, (0, 1, 0), pile, uvo)


# ===================================================================== выкладки
def items_on(col, goods, base, R, area, n, rnd, y_of, lod=2):
    """n настоящих плодов поверх холма (отдельные объекты, потом присоединяются к прилавку)."""
    out = []
    if goods not in P.BUILDERS or goods in ("Zira",):  # зира — сама горка-текстура, поверх мини-мешки не нужны
        return out
    w, d = area
    for k in range(n):
        u, v = rnd.uniform(-0.35, 0.35) * w, rnd.uniform(-0.3, 0.3) * d
        ob = P.BUILDERS[goods](col, rnd.randint(0, 1), lod)
        p = base + R @ Vector((u, y_of(u / (w / 2), v / (d / 2)), v))
        ob.location = L.U(*p)
        ob.rotation_euler = (rnd.uniform(-0.4, 0.4), rnd.uniform(-0.4, 0.4), rnd.uniform(0, 6.28))
        out.append(ob)
    return out


def crate(st, c, size, R, wood="WoodLight", lod=0):
    """Реечный ящик (c — центр дна)."""
    w, h, d = size
    c = Vector(c)

    def part(lc, ls, key):
        st.obox(c + R @ Vector(lc), ls, key, R)
    part((0, 0.01, 0), (w, 0.02, d), "WoodDark")
    for s in (-1, 1):
        part((s * (w / 2 - 0.01), h / 2, 0), (0.02, h, d), wood)
    if lod == 0:
        for s in (-1, 1):
            for y in (0.05, h - 0.04):
                part((0, y, s * (d / 2 - 0.01)), (w, 0.05, 0.02), wood)
    else:
        for s in (-1, 1):
            part((0, h / 2, s * (d / 2 - 0.01)), (w, h, 0.02), wood)


def display(st, col, kind, goods, c, w, d, rnd, lod, tilt_deg=12):
    """Одна выкладка на столе или земле. c — центр основания (Unity, локально прилавка)."""
    objs = []
    c = Vector(c)
    rad, cols = GOODS.get(goods, (0.03, ["Burlap"]))
    key = cols[rnd.randint(0, len(cols) - 1)]
    if kind == "crate":
        R = tilt(tilt_deg)
        h = 0.16 if rad < 0.1 else 0.28
        crate(st, c, (w, h, d), R, wood=rnd.choice(["WoodLight", "WoodMid", "CrateGreen"]), lod=min(lod, 1))
        mh = h * 0.55 + rad * 1.2
        if lod < 2:
            mound_rect(st, c + R @ Vector((0, h * 0.45, 0)), R, w - 0.04, d - 0.04, mh, key, rad, rnd,
                       pile=pile_of(goods, key))
        covered = lod == 0 and cover_fruit(st, c + R @ Vector((0, h * 0.45, 0)), R, w - 0.06, d - 0.06, mh, goods, key, rnd, rad)
        if lod == 0 and rad < 0.1 and not covered:
            objs += items_on(col, goods, c + R @ Vector((0, h * 0.45, 0)), R, (w, d), 8, rnd,
                             lambda u, v: mh * max(0.0, 1 - 0.55 * u * u - 0.55 * v * v) + rad * 0.6)
        elif lod == 0:  # крупные (дыни/арбузы) — несколько штук целиком сверху
            objs += items_on(col, goods, c + R @ Vector((0, h * 0.45, 0)), R, (w, d), 3, rnd,
                             lambda u, v: mh * 0.6 + rad * 0.5, lod=1)
    elif kind == "tray":
        R = tilt(tilt_deg)
        st.obox(c + R @ Vector((0, 0.02, 0)), (w, 0.04, d), "WoodMid", R)
        for s in (-1, 1):
            st.obox(c + R @ Vector((0, 0.05, s * (d / 2 - 0.01))), (w, 0.06, 0.02), "WoodDark", R)
            st.obox(c + R @ Vector((s * (w / 2 - 0.01), 0.05, 0)), (0.02, 0.06, d), "WoodDark", R)
        if lod < 2:
            mh = 0.07 + rad * 2
            mound_rect(st, c + R @ Vector((0, 0.04, 0)), R, w - 0.05, d - 0.05, mh, key, max(rad, 0.012), rnd,
                       nx=5 if lod else max(6, int((w - 0.05) / 0.035)), nz=4 if lod else max(5, int((d - 0.05) / 0.035)),
                       pile=pile_of(goods, key))
            if lod == 0:
                objs += items_on(col, goods, c + R @ Vector((0, 0.04, 0)), R, (w, d), 6, rnd,
                                 lambda u, v: mh * max(0.0, 1 - 0.55 * u * u - 0.55 * v * v) + rad, lod=0 if rad < 0.02 else 1)
    elif kind == "cone":  # специи горкой на медном блюде
        rr = min(w, d) * 0.42
        segs = (10, 8, 6)[lod]
        st.m.cyl(c, rr, 0.03, segs, st.k("Gold"), top_radius=rr * 1.12)
        mound_round(st, c + UP * 0.03, rr, rr * 0.95, key, 0.004, rnd, segs=segs, rings=2, pile=pile_of(goods, key))
    elif kind == "stack":  # стопки лепёшек
        n_st = 2 if w > 0.5 else 1
        for s in range(n_st):
            x = (s - (n_st - 1) / 2) * 0.28
            st.obox(c + Vector((x, 0.01, 0)), (0.3, 0.02, 0.3), "ClothWhite")
            for k in range(4 if lod == 0 else 3):
                px, pz = x + rnd.uniform(-0.02, 0.02), rnd.uniform(-0.02, 0.02)
                if lod == 0:
                    ob = P.BUILDERS["Non"](col, rnd.randint(0, 1), 1 if k < 3 else 0)
                    ob.location = L.U(*(c + Vector((px, 0.02 + 0.016 + k * 0.034, pz))))
                    ob.rotation_euler = (rnd.uniform(-0.05, 0.05), rnd.uniform(-0.05, 0.05), rnd.uniform(0, 6.28))
                    objs.append(ob)
                else:
                    st.m.cyl(c + Vector((px, 0.02 + k * 0.045, pz)), 0.125, 0.036, 8, st.k("NonCrust"), top_radius=0.115)
            if lod:
                st.m.cyl(c + Vector((x, 0.02 + 0.127, 0)), 0.085, 0.004, 8, st.k("NonCenter"))
    elif kind == "lean":  # лепёшки на ребре: наклонная доска, лица к покупателю
        R = Matrix.Rotation(math.radians(58), 3, "X")               # +Y доски смотрит вперёд-вверх
        n_x = max(1, int(w / 0.28))
        o = c + Vector((0, 0.13, 0.02))
        st.obox(o - R @ Vector((0, 0.02, 0)), (w, 0.02, 0.3), "WoodMid", R)
        st.obox(c + Vector((0, 0.02, 0.12)), (w, 0.04, 0.03), "WoodDark")
        for i in range(n_x):
            p = o + R @ Vector(((i + 0.5) * w / n_x - w / 2, 0.018, 0.0))
            if lod < 2:
                ob = P.BUILDERS["Non"](col, i % 2, lod)
                ob.location = L.U(*p)
                ob.rotation_euler = (math.radians(58), 0, 0)
                objs.append(ob)
            else:
                st.obox(p, (0.22, 0.03, 0.22), "NonCenter", R)
    elif kind in ("atlas", "atlas_crate"):  # стопки сложенного атласа (икат)
        if kind == "atlas_crate":
            crate(st, c, (w, 0.2, d), Matrix.Identity(3), wood="WoodMid", lod=min(lod, 1))
            c = c + UP * 0.2
        n_piles = 2 if w > 0.55 else 1
        for s_ in range(n_piles):
            x = (s_ - (n_piles - 1) / 2) * 0.26 * (w / 0.6)
            for k in range(4 if lod == 0 else 1):
                if lod == 0:
                    ob = P.BUILDERS["Atlas"](col, (k + s_) % 2, 1)
                    ob.scale = (0.5, 0.5, 1.0)  # отрез 25×15 см на столе
                    ob.location = L.U(*(c + Vector((x + rnd.uniform(-0.01, 0.01), 0.04 + k * 0.08, 0))))
                    ob.rotation_euler = (0, 0, rnd.uniform(-0.15, 0.15))
                    objs.append(ob)
                else:
                    st.obox(c + Vector((x, 0.16, 0)), (0.25, 0.32, 0.15), rnd.choice(["Turquoise", "ClothRed", "Gold"]))
    elif kind == "sack":
        segs = (10, 8, 6)[lod]
        r, h = min(w, d) * 0.42, 0.42
        st.m.cyl(c, r * 0.9, h, segs, st.k("Burlap"), top_radius=r)
        st.m.cyl(c + UP * h, r * 1.08, 0.05, segs, st.k("Burlap"))
        mound_round(st, c + UP * (h + 0.03), r, 0.08, key, rad, rnd, segs=segs, rings=2, pile=pile_of(goods, key))
        if lod == 0:
            objs += items_on(col, goods, c + UP * (h + 0.03), Matrix.Identity(3), (r * 1.2, r * 1.2), 4, rnd,
                             lambda u, v: 0.06, lod=1)
    elif kind == "basket":
        segs = (12, 8, 6)[lod]
        r, h = min(w, d) * 0.45, 0.24
        st.m.cyl(c, r * 0.8, h, segs, st.k("WoodLight"), top_radius=r)
        if lod == 0:
            for k in range(3):  # плетёные пояски
                y = 0.05 + k * 0.07
                rr = r * (0.8 + 0.2 * y / h) + 0.005
                st.m.cyl(c + UP * y, rr, 0.02, segs, st.k("WoodMid"), cap=False)
            # ручка
            for k in range(6):
                a0, a1 = math.pi * k / 6, math.pi * (k + 1) / 6
                p0 = c + Vector((math.cos(a0) * r * 0.9, h + math.sin(a0) * 0.18, 0))
                p1 = c + Vector((math.cos(a1) * r * 0.9, h + math.sin(a1) * 0.18, 0))
                mid = (p0 + p1) / 2
                st.obox(mid, ((p1 - p0).length + 0.01, 0.02, 0.02), "WoodMid",
                        Matrix.Rotation(math.atan2(p1.y - p0.y, p1.x - p0.x), 3, "Z"))
        if goods == "Non":
            if lod == 0:
                for k in range(3):
                    ob = P.BUILDERS["Non"](col, k % 2, 1)
                    ob.location = L.U(*(c + Vector((0, h - 0.02 + k * 0.03, 0))))
                    ob.rotation_euler = (rnd.uniform(-0.2, 0.2), rnd.uniform(-0.2, 0.2), 0)
                    objs.append(ob)
            else:
                st.m.cyl(c + UP * (h - 0.02), r * 0.9, 0.08, segs, st.k("NonCrust"))
        else:
            mound_round(st, c + UP * (h - 0.03), r * 0.95, 0.09, key, rad, rnd, segs=segs, rings=2, pile=pile_of(goods, key))
            if lod == 0:
                objs += items_on(col, goods, c + UP * (h - 0.03), Matrix.Identity(3), (r * 1.2, r * 1.2), 4, rnd,
                                 lambda u, v: 0.07, lod=1)
    return objs


# ===================================================================== прилавок
def build_stall(col, t: StallType, width=2.2, lod=0):
    rnd = random.Random(t.seed * 100 + int(width * 10) + lod)
    st = Stall()
    W = width
    front_z, back_z = 0.2, -DEPTH - 0.15
    front_h, back_h = 2.35, 2.75
    # --- каркас
    for x in (-W / 2, W / 2):
        st.obox((x, front_h / 2, front_z), (0.07, front_h, 0.07), "WoodDark")
        st.obox((x, back_h / 2, back_z), (0.07, back_h, 0.07), "WoodDark")
        if lod < 2:
            st.obox((x, 2.3, (front_z + back_z) / 2), (0.05, 0.05, front_z - back_z), "WoodMid")
    # --- стол
    st.obox((0, TABLE_H - 0.03, -DEPTH / 2), (W, 0.06, DEPTH), "WoodMid")
    if lod == 0:
        st.obox((0, 0.04, -DEPTH / 2), (W - 0.1, 0.04, DEPTH - 0.1), "WoodDark")  # нижняя полка
    # подзор стола — сюзане (у соседних типов разное)
    st.obox((0, (TABLE_H - 0.06) / 2, -0.02), (W, TABLE_H - 0.06, 0.03), skirt_key(t.seed, lod))
    st.obox((0, (TABLE_H - 0.06) / 2, -DEPTH + 0.03), (W, TABLE_H - 0.06, 0.03), "WoodMid")
    # --- задняя полка (2 яруса для мелкого товара в мисках)
    if lod < 2:
        for y in (1.25, 1.6):
            st.obox((0, y, back_z + 0.12), (W - 0.1, 0.03, 0.24), "WoodMid")
        if lod == 0:
            for i, g in enumerate(t.shelf * 2):
                x = -W / 2 + 0.2 + (i % 3) * (W - 0.4) / 2
                y = 1.265 if i < 3 else 1.615
                bc = Vector((x, y, back_z + 0.12))
                st.m.cyl(bc, 0.08, 0.05, 8, st.k("Gold" if i % 2 else "Turquoise"), top_radius=0.1)
                rad, cols = GOODS.get(g, (0.02, ["Burlap"]))
                mound_round(st, bc + UP * 0.05, 0.09, 0.06, cols[0], rad, rnd, segs=8, rings=2, pile=pile_of(g, cols[0]))
    # --- выкладки на столе
    n_top = 3 if W < 2.6 else 4
    if t.top[0][0] in ("tray", "cone"):
        n_top = 4 if W < 2.6 else 5
    cw = (W - 0.08) / n_top
    objs = []
    for i in range(n_top):
        kind, goods = t.top[i % len(t.top)]
        x = -W / 2 + 0.04 + cw * (i + 0.5)
        objs += display(st, col, kind, goods, (x, TABLE_H, -0.42), cw - 0.04, 0.68, rnd, lod)
        if lod == 0:  # ценник на колышке
            px = x + cw * 0.3
            st.obox((px, TABLE_H + 0.15, 0.03), (0.012, 0.3, 0.012), "WoodMid")
            st.obox((px, TABLE_H + 0.32, 0.04), (0.16, 0.11, 0.012), "BoardDark")
            TX.put(st.m.face, TX.price_for(px, t.name), (px, TABLE_H + 0.32, 0.049), 0.05, 0.145, st.k("ClothWhite"))
    # --- нижняя выкладка перед столом
    for i, (kind, goods) in enumerate(t.ground):
        x = (-0.25 if i == 0 else 0.25) * W
        size = (0.9, 0.55) if kind == "crate" else (0.6, 0.6)
        objs += display(st, col, kind, goods, (x, 0.0, 0.42), size[0], size[1], rnd, lod, tilt_deg=0)
    # --- навес
    stripes = 8 if W < 2.6 else 10
    a_back, a_front = (2.75, back_z - 0.1), (2.2, front_z + 0.45)
    if lod == 2:
        stripes = 2
    for i in range(stripes):
        x0 = -W / 2 - 0.12 + i * (W + 0.24) / stripes
        x1 = x0 + (W + 0.24) / stripes
        key = awn_key(t.cloth[i % 2], lod)
        top = [Vector((x0, a_back[0], a_back[1])), Vector((x1, a_back[0], a_back[1])),
               Vector((x1, a_front[0], a_front[1])), Vector((x0, a_front[0], a_front[1]))]
        st.m.face(top, st.k(key), out=(0, 1, 0.3))
        st.m.face([p - UP * 0.01 for p in top], st.k(key), out=(0, -1, -0.3))
        if lod < 2:
            xm = (x0 + x1) / 2
            tri = [Vector((x0, a_front[0], a_front[1])), Vector((x1, a_front[0], a_front[1])), Vector((xm, a_front[0] - 0.2, a_front[1] + 0.01))]
            st.m.face(tri, st.k(key), out=(0, 0, 1))
            st.m.face([p - Vector((0, 0, 0.01)) for p in tri], st.k(key), out=(0, 0, -1))
    # --- вывеска над задней стойкой и лампочка
    if lod < 2:
        # «ATLAS» — на передней кромке: сзади половину букв закрывал навес соседнего ряда
        sy, sz = (a_front[0] + 0.2, a_front[1] + 0.02) if t.name == "Textile" else (2.98, back_z)
        st.obox((0, sy, sz), (min(W - 0.2, 1.6), 0.34, 0.04), "Cream")
        sw = min(W - 0.2, 1.6)
        board = t.cloth[0] if t.cloth[0] != "ClothYellow" else "ClothGreen"
        st.obox((0, sy, sz + 0.022), (sw - 0.06, 0.28, 0.01), board)
        TX.put(st.m.face, TX.STALLS[t.name], (0, sy, sz + 0.031), 0.17, sw - 0.2, st.k("ClothWhite"))
        for x in (-0.5, 0.5):
            st.obox((x * min(W - 0.2, 1.6), 2.86, back_z), (0.03, 0.2, 0.03), "WoodDark")
    if lod == 0:
        bx = rnd.uniform(-0.3, 0.3)
        st.m.cyl((bx, 2.05, -0.35), 0.004, 0.4, 4, st.k("Rubber"))
        st.m.cyl((bx, 2.0, -0.35), 0.018, 0.07, 6, st.k("Metal"), top_radius=0.025)
        st.m.cyl((bx, 1.93, -0.35), 0.035, 0.07, 6, st.k("BulbGlow"), top_radius=0.03)

    name = f"SM_Stall_{t.name}_W{int(round(W * 10))}_LOD{lod}"
    body = st.finish_body(name, col, lod)
    objs += st.finish_tex(name, col)
    if objs:
        body = join([body] + objs, name)
    return body


# ===================================================================== реквизит (для россыпи у рядов)
def build_prop(col, kind, lod=0):
    """crate_stack — штабель ящиков; sack_row — три мешка; basket_pair — корзины с товаром."""
    rnd = random.Random({"crate_stack": 21, "sack_row": 22, "basket_pair": 23}[kind])
    st = Stall()
    objs = []
    if kind == "crate_stack":
        for i, (x, y, z) in enumerate([(-0.3, 0, 0), (0.32, 0, 0.02), (0.0, 0.3, 0.0)]):
            R = Matrix.Rotation(math.radians(rnd.uniform(-6, 6)), 3, "Y")
            crate(st, (x, y, z), (0.58, 0.3, 0.42), R, wood=["WoodLight", "CrateGreen", "WoodMid"][i], lod=min(lod, 1))
            if i == 2 and lod < 2:
                mound_rect(st, Vector((x, y + 0.14, z)), R, 0.54, 0.38, 0.1, "AppleRed", 0.038, rnd, pile=pile_of("Apple"))
    elif kind == "sack_row":
        for i, g in enumerate(["Walnut", "SpiceYellow", "Zira"]):
            objs += display(st, col, "sack", g, ((i - 1) * 0.42, 0, rnd.uniform(-0.05, 0.05)), 0.45, 0.45, rnd, lod)
    else:
        for i, g in enumerate(["Pomegranate", "Non"]):
            objs += display(st, col, "basket", g, ((i - 0.5) * 0.6, 0, 0), 0.55, 0.55, rnd, lod)
    name = f"SM_Prop_{kind}_LOD{lod}"
    body = st.finish_body(name, col, lod)
    objs += st.finish_tex(name, col)
    return join([body] + objs, name) if objs else body


def tris(ob):
    ob.data.calc_loop_triangles()
    return len(ob.data.loop_triangles)


if __name__ == "__main__":
    bpy.ops.wm.read_factory_settings(use_empty=True)
    col = L.reset_collection("Market")
    x = 0
    for tname, t in TYPES.items():
        for W in (2.2, 3.0):
            for lod in range(3):
                ob = build_stall(col, t, W, lod)
                ob.location = L.U(x, 0, lod * 4)
                print(ob.name, tris(ob))
            x += W + 1
    for kind in ("crate_stack", "sack_row", "basket_pair"):
        for lod in range(2):
            print(build_prop(col, kind, lod).name, "ok")
    L.save_blend("Market")
