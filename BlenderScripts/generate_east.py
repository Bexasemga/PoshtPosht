"""Восточные дома Чорсу, v2 (2026-12-22): низкие дома во дворовом стиле — штукатурка трёх-четырёх тонов, утопленные
стрельчатые окна с «солнцем» в верхушке, портал с нишей и резной дверью, фриз из майолики, деревянный потолок свеса
на балках. Высота 1–5 этажей, четыре вида: 0 — портал, 1 — айван-галерея, 2 — пештак с гульдаста и куполом, 3 — бадгиры.

Стена — не коробка, а оболочка из панелей между пилястрами: проёмы и ниши настоящие, рисунок штукатурки у каждой
панели сдвинут по-своему (повтор не виден), швы закрыты пилястрами и карнизами.
Дома стоят по краю базара (ChorsuArtDresser.DressBuilding, глубина 10 м) и фоном за ним (ChorsuBackdropDresser).
Фасад смотрит в +Z, pivot — на земле в центре основания, без коллайдеров (плоскость стены — z = 5, как у коробки
greybox). Имена: SM_East_<ширина>_<этажи>_<вид>.fbx, LOD0–2.

Запуск:
  Blender -b -P generate_east.py -- stats [все]
  Blender -b -P generate_east.py -- export [RowShop | 11_3_2 …]   (FBX -> Art/Models/Environment/East/)
  Blender -b -P generate_east.py -- render 11_3_2 20_2_1 …         (превью -> Blender/Renders/east/)
"""
import math
import os
import random
import sys
import zlib

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from mathutils import Vector  # noqa: E402

import generate_places as PL  # noqa: E402
import posht_lib as L  # noqa: E402
import posht_text as TX  # noqa: E402
from generate_arch import Spec  # noqa: E402
from generate_props import tris, min_y, fresh_col, two_center_arch  # noqa: E402

OUT_DIR = os.path.join(L.UNITY_MODELS, "Environment", "East")
DEPTH = 10.0
FH = 3.5                                   # высота этажа
BASE = 0.5                                 # цоколь
OVER = 1.0                                 # вынос свеса
WIDTHS = (11, 14, 17, 20, 23)
STYLES = 4
# (ширина, этажи) для периметра 1–3 этажа; для заднего плана ещё 4–5
SETS = [(w, f, v) for w in WIDTHS for f in (1, 2, 3) for v in range(STYLES)] + \
       [(w, f, v) for (w, f) in ((14, 4), (14, 5), (20, 4), (20, 5), (17, 4)) for v in range(STYLES)]

_W = (2.6, 2.6)
_WD = (1.0, 0.5)
WALLS = ("ClayWall", "MilkWall", "~ochre", "~rose", "MilkWall", "ClayWall")
PAINT = ("WoodDark", "WoodMid", "~pblue", "~pgreen", "WoodDark", "Cream")
TRIM = {"MilkWall": "ClayWall"}            # белый дом — глиняные наличники, остальные — белые


def _awn(p):
    """Маркиза над лавкой: у стены не качается, край — полностью."""
    return max(0.0, min(1.0, (p.z - DEPTH / 2 - 0.2) / 0.9))


class DE(PL.DT):
    """Построитель с рисунками домов: штукатурка крупнее, дерево рам — трёх красок."""
    tex = {
        "ClayWall": Spec("Arch", "Adobe", _W), "MilkWall": Spec("Arch", "AdobeWhite", _W), "Cream": Spec("Arch", "AdobeWhite", (1.7, 1.7)),
        "WoodLight": Spec("Wood", "PineRaw", _WD, long_u=True), "WoodMid": Spec("Wood", "Walnut", _WD, long_u=True),
        "WoodDark": Spec("Wood", "DarkOld", _WD, long_u=True), "Travertine": Spec("Arch", "TravertineWorn", (1.0, 1.0), jitter=False),
    }
    soft = {
        "~ochre": (Spec("Arch", "AdobeWhite", _W, mat="ArchOchre"), "Sand"), "~rose": (Spec("Arch", "AdobeWhite", _W, mat="ArchRose"), "Skin"),
        "~pblue": (Spec("Wood", "PaintBlue", _WD, long_u=True), "SpruceBlue"), "~pgreen": (Spec("Wood", "PaintGreen", _WD, long_u=True), "Olive"),
        "~planks": (Spec("Wood", "Planks", _WD, long_u=True), "WoodLight"), "~carve": (Spec("Arch", "CarvedWood", (0.7, 0.7), jitter=False), "WoodDark"),
        "~carveS": (Spec("Arch", "CarvedWood", (0.36, 0.36), jitter=False), "WoodDark"),
        "~awnA": (Spec("Cloth", "AdrasRed", (0.6, 0.9), wind=_awn), "ClothRed"), "~awnB": (Spec("Cloth", "AdrasGreen", (0.6, 0.9), wind=_awn), "ClothGreen"),
        "~awnC": (Spec("Cloth", "AdrasBlue", (0.6, 0.9), wind=_awn), "ClothBlue"), "~awnD": (Spec("Cloth", "IkatA", (0.6, 0.9), wind=_awn), "Turquoise"),
    }

    def spec(self, key):
        return self.soft[key][0] if key.startswith("~") else self.tex.get(key)

    def skin(self, pts, key, off=(0.0, 0.0), out=(0, 0, 1)):
        """Грань фасада (плоскость XY): рисунок общий для всей панели — сдвиг off один на все её куски."""
        sp = self.spec(key)
        if sp is None or self.lod > 1:
            self.face(pts, self.k(key), out=out)
            return
        uv = [(p[0] / sp.tile[0] + off[0], p[1] / sp.tile[1] + off[1]) for p in pts]
        self.poly(pts, (sp.group, sp.layer, sp.mat), uv, out)

    def fr(self, x0, x1, y0, y1, z, key, off=(0.0, 0.0)):
        """Прямоугольник лицом в +Z."""
        if x1 - x0 > 1e-4 and y1 - y0 > 1e-4:
            self.skin([(x0, y0, z), (x1, y0, z), (x1, y1, z), (x0, y1, z)], key, off)

    def tiles(self, x0, x1, y0, y1, z, size, layer="Majolica", cells=5, fb="Turquoise", out=(0, 0, 1)):
        """Изразцы без обрезанных рисунков: целое число клеток по обеим сторонам. size — желаемая клетка, м."""
        if self.lod > 1:
            self.face([(x0, y0, z), (x1, y0, z), (x1, y1, z), (x0, y1, z)], self.k(fb), out=out)
            return
        nu, nv = max(1, round((x1 - x0) / size)) / cells, max(1, round((y1 - y0) / size)) / cells
        self.poly([(x0, y0, z), (x1, y0, z), (x1, y1, z), (x0, y1, z)], ("Arch", layer), [(0, 0), (nu, 0), (nu, nv), (0, nv)], out)

    def bar(self, p0, p1, w, t, key):
        """Планка переплёта в плоскости XY: лицо и две кромки (торцы и изнанка не видны). t — выступ вперёд от z точек."""
        a, b = Vector(p0), Vector(p1)
        s = Vector((-(b - a).y, (b - a).x, 0)).normalized() * (w / 2)
        f = Vector((0, 0, t))
        mi = self.k(key)
        self.face([a - s + f, b - s + f, b + s + f, a + s + f], mi, out=(0, 0, 1))
        if self.lod == 0:
            self.face([a - s, b - s, b - s + f, a - s + f], mi, out=-s)
            self.face([a + s, b + s, b + s + f, a + s + f], mi, out=s)

    def ledge(self, x0, x1, y0, y1, z0, z1, key):
        """Полка/карниз на стене: коробка без задней грани."""
        mi = self.k(key)
        self.face([(x0, y0, z1), (x1, y0, z1), (x1, y1, z1), (x0, y1, z1)], mi, out=(0, 0, 1))
        self.face([(x0, y1, z0), (x1, y1, z0), (x1, y1, z1), (x0, y1, z1)], mi, out=(0, 1, 0))
        self.face([(x0, y0, z0), (x1, y0, z0), (x1, y0, z1), (x0, y0, z1)], mi, out=(0, -1, 0))
        for x, s in ((x0, -1), (x1, 1)):
            self.face([(x, y0, z0), (x, y1, z0), (x, y1, z1), (x, y0, z1)], mi, out=(s, 0, 0))


# ===================================================================== проёмы
def arc(w, y0, h, n, rise=0.56):
    """Стрельчатая арка проёма шириной w: точки слева -> вершина -> справа; низ y0, вершина y0 + h."""
    r, hw = min(w * rise, h * 0.62), w / 2
    c = hw * 0.35
    return two_center_arch(hw, c, y0 + h - r, n, r / math.sqrt(hw * hw + 2 * hw * c))


def outline(w, y0, h, n, rise=0.56):
    """Контур проёма снизу слева по арке вниз направо (низ не замкнут)."""
    return [(-w / 2, y0)] + arc(w, y0, h, n, rise) + [(w / 2, y0)]


def segs(d):
    return (5, 3, 2)[d.lod]


def wall(d, x0, x1, y0, y1, z, key, hole=None, rise=0.56):
    """Панель стены; hole = (cx, yb, w, h) — стрельчатый проём."""
    off = (d.r.random(), d.r.random())
    if hole is None:
        d.fr(x0, x1, y0, y1, z, key, off)
        return
    cx, yb, w, h = hole
    d.fr(x0, x1, y0, yb, z, key, off)
    d.fr(x0, cx - w / 2, yb, y1, z, key, off)
    d.fr(cx + w / 2, x1, yb, y1, z, key, off)
    pts = arc(w, yb, h, segs(d), rise)
    for (ua, va), (ub, vb) in zip(pts, pts[1:]):
        d.skin([(cx + ua, va, z), (cx + ub, vb, z), (cx + ub, y1, z), (cx + ua, y1, z)], key, off)


def reveal(d, cx, w, y0, h, z0, z1, key, rise=0.56, sill=True):
    """Откосы проёма от z0 (внутри) до z1 (снаружи)."""
    pts = outline(w, y0, h, segs(d), rise)
    mi = d.k(key)
    for (ua, va), (ub, vb) in zip(pts, pts[1:]):
        d.face([(cx + ua, va, z0), (cx + ub, vb, z0), (cx + ub, vb, z1), (cx + ua, va, z1)], mi, out=(-(ua + ub) / 2, (y0 + h * 0.4) - (va + vb) / 2, 0))
    if sill:
        d.face([(cx - w / 2, y0, z0), (cx + w / 2, y0, z0), (cx + w / 2, y0, z1), (cx - w / 2, y0, z1)], mi, out=(0, 1, 0))


def band(d, cx, a, b, z0, z1, key, inner=True, outer=True):
    """Кольцо между контурами a (внутри) и b (снаружи): лицо на z1, кромки до z0."""
    mi = d.k(key)
    for i in range(len(a) - 1):
        (ua, va), (ub, vb), (pa, qa), (pb, qb) = a[i], a[i + 1], b[i], b[i + 1]
        d.face([(cx + ua, va, z1), (cx + ub, vb, z1), (cx + pb, qb, z1), (cx + pa, qa, z1)], mi, out=(0, 0, 1))
        m = Vector(((pa + pb - ua - ub) / 2, (qa + qb - va - vb) / 2, 0))
        if outer:
            d.face([(cx + pa, qa, z0), (cx + pb, qb, z0), (cx + pb, qb, z1), (cx + pa, qa, z1)], mi, out=m)
        if inner:
            d.face([(cx + ua, va, z0), (cx + ub, vb, z0), (cx + ub, vb, z1), (cx + ua, va, z1)], mi, out=-m)


def fan(d, cx, w, y0, h, z, key, rise=0.56, mull=True):
    """Переплёт: перекладина на пятах арки, «солнце» над ней, внизу средник и поперечина."""
    r = min(w * rise, h * 0.62)
    ys, hw = y0 + h - r, w / 2
    t = 0.045 if d.lod == 0 else 0.06
    d.bar((cx - hw, ys, z), (cx + hw, ys, z), t * 1.3, 0.04, key)
    if mull:
        d.bar((cx, y0, z), (cx, ys, z), t, 0.035, key)
    if d.lod:
        return
    if mull and ys - y0 > 1.0:
        for s in (-1, 1):                                                     # решётка-панджара в нижней трети
            d.bar((cx + s * hw * 0.5, y0, z), (cx + s * hw * 0.5, ys, z), t * 0.7, 0.03, key)
        d.bar((cx - hw, y0 + (ys - y0) * 0.55, z), (cx + hw, y0 + (ys - y0) * 0.55, z), t, 0.032, key)
    pts = arc(w, y0, h, 5, rise)
    k = 0.3
    ring = [(cx + u * k, ys + (v - ys) * k, z) for u, v in (pts[0], pts[2], pts[5], pts[8], pts[10])]
    for a, b in zip(ring, ring[1:]):
        d.bar(a, b, t * 0.8, 0.03, key)
    for i in (3, 5, 7):
        u, v = pts[i]
        d.bar((cx + u * k, ys + (v - ys) * k, z), (cx + u * 0.97, ys + (v - ys) * 0.97, z), t * 0.8, 0.03, key)


def window(d, cx, y0, w, h, z, glass, wood, trim, tile=None, dep=0.16, top=None, sill=True, rise=0.56):
    """Утопленное стрельчатое окно: откос, рама, стекло, переплёт, наличник; tile — изразцовые «пазухи» над аркой до top."""
    n = segs(d)
    t = 0.075
    zg = z - dep
    reveal(d, cx, w, y0, h, zg, z, "Cream", rise)
    a, b = outline(w - 2 * t, y0 + t, h - 2.2 * t, n, rise), outline(w, y0, h, n, rise)
    band(d, cx, a, b, zg, zg + 0.06, wood, inner=d.lod == 0, outer=False)
    if d.lod == 0:
        d.bar((cx - w / 2, y0 + t / 2, zg), (cx + w / 2, y0 + t / 2, zg), t, 0.06, wood)
    g = outline(w, y0, h, n, rise)
    d.face([(cx + u, v, zg) for u, v in g], d.k(glass), out=(0, 0, 1))
    fan(d, cx, w - 2 * t, y0 + t, h - 2.2 * t, zg + 0.004, wood, rise)
    m = 0.13
    o = outline(w + 2 * m, y0, h + 1.25 * m, n, rise)
    band(d, cx, b, o, z, z + 0.06, trim, inner=False, outer=d.lod == 0)
    if tile and top:
        hw = w / 2 + m + 0.12
        d.lod < 2 and spandrel(d, cx, o[1:-1], hw, top, z + 0.012, tile)
        for s in (-1, 1):
            d.bar((cx + s * hw, o[1][1], z), (cx + s * hw, top, z), 0.07, 0.05, trim)
        d.bar((cx - hw - 0.035, top, z), (cx + hw + 0.035, top, z), 0.07, 0.05, trim)
    if sill:
        d.ledge(cx - w / 2 - 0.22, cx + w / 2 + 0.22, y0 - 0.1, y0, z, z + 0.2, "Travertine")


def spandrel(d, cx, pts, hw, top, z, tile):
    """Изразцы между аркой и прямоугольной рамой. tile = (слой, клетка м, клеток в слое)."""
    layer, size, cells = tile
    ys = pts[0][1]
    q = lambda x, y: ((x + hw) / size / cells, (y - top) / size / cells)
    up = lambda a, b, c, e: d.poly([(cx + p[0], p[1], z) for p in (a, b, c, e)], ("Arch", layer), [q(*p) for p in (a, b, c, e)], (0, 0, 1))
    up((-hw, ys), pts[0], (pts[0][0], top), (-hw, top))
    up(pts[-1], (hw, ys), (hw, top), (pts[-1][0], top))
    for a, b in zip(pts, pts[1:]):
        up(a, b, (b[0], top), (a[0], top))


def door(d, cx, y0, w, h, z, glass, wood="~carve", rise=0.56, frame="WoodDark"):
    """Резная двустворчатая дверь во всю арку: створки до пят, над ними «солнце» со стеклом. z — плоскость полотна."""
    n = segs(d)
    r = min(w * rise, h * 0.62)
    ys = y0 + h - r
    g = arc(w, y0, h, n, rise)
    d.face([(cx + u, v, z) for u, v in g], d.k(glass), out=(0, 0, 1))
    fan(d, cx, w, y0, h, z, frame, rise, mull=False)
    for s in (-1, 1):
        x0, x1 = (cx - w / 2, cx) if s < 0 else (cx, cx + w / 2)
        d.fr(x0, x1, y0, ys, z + 0.02, frame)
        if d.lod < 2:
            m = 0.07
            kx, ky = max(1, round((w / 2 - 2 * m) / 0.35)), max(2, round((ys - y0 - 2 * m) / 0.35))
            half = (ys - y0) * 0.36
            for ya, yb in ((y0 + m, y0 + half), (y0 + half + m, ys - m)):      # филёнки: низ и верх
                kv = max(1, round((yb - ya) / 0.35))
                d.poly([(x0 + m, ya, z + 0.045), (x1 - m, ya, z + 0.045), (x1 - m, yb, z + 0.045), (x0 + m, yb, z + 0.045)],
                       ("Arch", "CarvedWood"), [(0, 0), (kx / 2, 0), (kx / 2, kv / 2), (0, kv / 2)], (0, 0, 1))
        if d.lod == 0:
            d.tb((cx + s * 0.09, y0 + 1.05, z + 0.03), (cx + s * 0.09, y0 + 1.05, z + 0.09), 0.035, 6, "Gold")
            d.ring((cx + s * 0.09, y0 + 0.98, z + 0.085), 0.06, 0.009, 7, "Gold", sides=3, axis="z")
    d.bar((cx, y0, z + 0.03), (cx, ys, z + 0.03), 0.06, 0.035, frame)


# ===================================================================== части дома
def lantern(d, x, y, z):
    """Фонарь на кронштейне: гранёный стакан под колпаком."""
    d.cyl_y((x, y + 0.02, z), 0.075, 0.3, 6, "BulbAmber", r1=0.1, cap=False)
    d.cyl_y((x, y + 0.32, z), 0.14, 0.12, 6, "CastIron", r1=0.03)
    d.cyl_y((x, y - 0.03, z), 0.05, 0.05, 6, "CastIron", r1=0.085)


def pot(d, x, y, z, r, h, key):
    """Горшок с отворотом."""
    d.cyl_y((x, y, z), r * 0.7, h * 0.82, 10, key, r1=r * 0.95)
    d.cyl_y((x, y + h * 0.8, z), r * 1.08, h * 0.2, 10, key, r1=r * 1.08)


def ac(d, x, y, z):
    """Кондиционер: корпус, решётка вентилятора, шланг."""
    d.bx((x, y, z + 0.17), (0.78, 0.52, 0.3), "Kurt")
    d.tb((x - 0.12, y, z + 0.32), (x - 0.12, y, z + 0.33), 0.2, 12, "CapGrey")
    for i in range(3):
        d.bx((x + 0.27, y + 0.12 - i * 0.1, z + 0.325), (0.18, 0.03, 0.01), "PigeonGrey")
    d.tb((x + 0.36, y - 0.2, z + 0.1), (x + 0.36, y - 0.95, z + 0.05), 0.018, 4, "CapGrey")


def eave(d, A, H, tile, cut=None):
    """Свес одной стороны в своей системе (стена — z = 0, длина ±A): дощатый потолок на балках, резная доска, черепица."""
    o, y0, y1, y2 = OVER, H, H + 0.17, H + 0.52
    runs = [(-A, A, True, True)] if cut is None else [(-A, -cut, True, False), (cut, A, False, True)]
    for a, b, ma, mb in runs:
        ao, bo = a - o * ma, b + o * mb
        d.face([(a, y0, 0), (b, y0, 0), (bo, y0, o), (ao, y0, o)], d.k("~planks"), out=(0, -1, 0))
        d.face([(a, y2, 0), (b, y2, 0), (bo, y1, o), (ao, y1, o)], d.k(tile), out=(0, 1, 0.3))
        n = max(1, round((bo - ao) / 0.36))
        if d.lod < 2:
            d.poly([(ao, y0, o), (bo, y0, o), (bo, y1, o), (ao, y1, o)], ("Arch", "CarvedWood"), [(0, 0), (n / 2, 0), (n / 2, 0.25), (0, 0.25)], (0, 0, 1))
        else:
            d.face([(ao, y0, o), (bo, y0, o), (bo, y1, o), (ao, y1, o)], d.k("WoodDark"), out=(0, 0, 1))
        for x, m, s in ((a, ma, -1), (b, mb, 1)):
            if not m:
                d.face([(x, y0, 0), (x, y0, o), (x, y1, o), (x, y2, 0)], d.k("Cream"), out=(s, 0, 0))
        if d.lod == 0:
            m = max(1, int((b - a) / 0.86))                                    # балки
            for i in range(m + 1):
                x = a + 0.12 + (b - a - 0.24) * i / m
                mi = d.k("WoodDark")
                q = lambda u, v, z: (x + u * 0.05, y0 - 0.15 * v, z)
                d.face([q(-1, 1, 0), q(1, 1, 0), q(1, 0.55, 0.9), q(-1, 0.55, 0.9)], mi, out=(0, -1, 0))
                d.face([q(-1, 0, 0.9), q(1, 0, 0.9), q(1, 0.55, 0.9), q(-1, 0.55, 0.9)], mi, out=(0, 0, 1))
                for s in (-1, 1):
                    d.face([q(s, 0, 0), q(s, 1, 0), q(s, 0.55, 0.9), q(s, 0, 0.9)], mi, out=(s, 0, 0))
            m = max(1, int((bo - ao) / 0.34))                                  # торцы черепицы — «чешуя» по краю
            st, ti = (bo - ao) / m, d.k(tile)
            for i in range(m):
                x = ao + st * (i + 0.5)
                d.face([(x - st / 2, y1 - 0.02, o + 0.012)] + [(x - st / 2 * math.cos(q), y1 - 0.02 - 0.1 * math.sin(q), o + 0.012) for q in (0.8, 1.57, 2.34)]
                       + [(x + st / 2, y1 - 0.02, o + 0.012), (x + st / 2, y1 + 0.03, o + 0.012), (x - st / 2, y1 + 0.03, o + 0.012)], ti, out=(0, 0, 1))


def frieze(d, x0, x1, H, z, kind):
    """Пояс под свесом: изразцы между двумя полками и ряд стрельчатых «сот» под ними."""
    y0, y1 = H - 0.72, H - 0.17
    layer, size, cells = kind
    d.tiles(x0, x1, y0 + 0.06, y1, z + 0.03, size, layer, cells)
    for y in (y0, y1):
        d.ledge(x0, x1, y, y + 0.07, z, z + 0.09, "Cream")
    if d.lod == 0:
        n = max(2, round((x1 - x0) / 0.34))
        st, mi = (x1 - x0) / n, d.k("Cream")
        for i in range(n):
            x = x0 + st * (i + 0.5)
            a, ya, yb = st * 0.5, y0, y0 - 0.2
            for s in (-1, 1):                                                  # два ската, сходящиеся к капле внизу
                d.face([(x + s * a, ya, z), (x, ya, z + 0.12), (x, yb, z + 0.012)], mi, out=(s * 0.6, -0.2, 1))


def brick_patch(d, x, y, r, z):
    """Обвалившаяся штукатурка: рваное пятно кирпича."""
    n = 9
    pts = [(x + math.cos(i * 6.283 / n) * r * d.r.uniform(0.6, 1.1), y + math.sin(i * 6.283 / n) * r * d.r.uniform(0.45, 0.8), z + 0.006) for i in range(n)]
    d.face(pts, d.k("Terracotta"), out=(0, 0, 1))


def portal(d, W, top, z, proj, dep, glass, look, big=False, star=0.26, tile2=("Ganch", 0.3, 2)):
    """Портал: рама из изразцов вокруг стрельчатой ниши. W — ширина рамы, top — её верх, proj — выступ от стены z, dep — глубина ниши."""
    zf, zb = z + proj, z - dep
    b, m = (0.46 if big else 0.27), 0.07
    y0 = BASE
    hw = W / 2
    a = hw - b - 2 * m                                                         # полуширина поля внутри рамы
    yt = top - b - 2 * m
    w = 2 * (a - (0.3 if big else 0.12))
    h = yt - y0 - (0.4 if big else 0.16)
    # изразцовая рама и белые валики по обе её стороны
    d.tiles(-hw + m, -hw + m + b, y0 + 0.5, top - m, zf, star)
    d.tiles(hw - m - b, hw - m, y0 + 0.5, top - m, zf, star)
    d.tiles(-hw + m + b, hw - m - b, top - m - b, top - m, zf, star)
    for s in (-1, 1):
        d.ledge(min(s * (hw - m), s * hw), max(s * (hw - m), s * hw), y0, top, zf - 0.02, zf + 0.04, "Cream")
        d.ledge(min(s * a, s * (a + m)), max(s * a, s * (a + m)), y0, yt + m, zf - 0.02, zf + 0.03, "Cream")
        d.ledge(min(s * (a + m), s * (hw - m)), max(s * (a + m), s * (hw - m)), y0, y0 + 0.5, zf - 0.02, zf + 0.05, "Travertine")   # база рамы
        d.fr(min(s * w / 2, s * a), max(s * w / 2, s * a), y0, y0 + h * 0.4, zf, "Cream")
    d.ledge(-hw, hw, top - m, top, zf - 0.02, zf + 0.04, "Cream")
    d.ledge(-a, a, yt, yt + m, zf - 0.02, zf + 0.03, "Cream")
    pts = arc(w, y0, h, segs(d) + (2 if big and d.lod == 0 else 0))
    ys = pts[0][1]
    for s in (-1, 1):                                                          # белые столбы до пят арки
        d.fr(min(s * w / 2, s * a), max(s * w / 2, s * a), y0 + h * 0.4, ys, zf, "Cream")
    if d.lod < 2:
        spandrel(d, 0, pts, a, yt, zf, tile2)
    else:
        for p, q in zip(pts, pts[1:]):
            d.face([(p[0], p[1], zf), (q[0], q[1], zf), (q[0], yt, zf), (p[0], yt, zf)], d.k("TealDeep"), out=(0, 0, 1))
        for s in (-1, 1):
            d.fr(min(s * w / 2, s * a), max(s * w / 2, s * a), ys, yt, zf, "Cream")
    ol = [(-w / 2, y0)] + pts + [(w / 2, y0)]
    if d.lod == 0:                                                             # жгут по кромке арки
        band(d, 0, ol, [(u * 1.0 + (0.07 if u > 0 else -0.07 if u < 0 else 0), v + (0.08 if 0 < i < len(ol) - 1 else 0)) for i, (u, v) in enumerate(ol)],
             zf, zf + 0.05, "Turquoise" if not big else "Cream", inner=False)
    mi = d.k("Cream")
    for (ua, va), (ub, vb) in zip(ol, ol[1:]):                                 # откос ниши
        d.face([(ua, va, zb), (ub, vb, zb), (ub, vb, zf), (ua, va, zf)], mi, out=(-(ua + ub) / 2, (y0 + h * 0.4) - (va + vb) / 2, 0))
    d.face([(-w / 2, y0, zb), (w / 2, y0, zb), (w / 2, y0, zf), (-w / 2, y0, zf)], d.k("Travertine"), out=(0, 1, 0))
    # бока и верх рамы
    zi = z - (0.45 if big else 0.02)
    for s in (-1, 1):
        d.face([(s * hw, y0, zi), (s * hw, y0, zf), (s * hw, top, zf), (s * hw, top, zi)], mi, out=(s, 0, 0))
    d.bx((0, top + 0.05, (zi + zf) / 2 + 0.04), (W + 0.16, 0.1, zf - zi + 0.12), "Cream")
    if big:
        d.face([(-hw, top - 1.0, zi), (hw, top - 1.0, zi), (hw, top, zi), (-hw, top, zi)], mi, out=(0, 0, -1))   # тыл рамы — только над крышей: ниже ниша глубже
        n = max(3, round(W / 0.5))                                             # зубцы по верху пештака
        if d.lod < 2:
            for i in range(n):
                x = -hw + W * (i + 0.5) / n
                d.face([(x - 0.17, top + 0.1, zf - 0.1), (x + 0.17, top + 0.1, zf - 0.1), (x + 0.17, top + 0.3, zf - 0.1), (x, top + 0.48, zf - 0.1), (x - 0.17, top + 0.3, zf - 0.1)], d.k("Turquoise"), out=(0, 0, 1))
                d.face([(x - 0.17, top + 0.1, zf - 0.22), (x + 0.17, top + 0.1, zf - 0.22), (x + 0.17, top + 0.3, zf - 0.22), (x, top + 0.48, zf - 0.22), (x - 0.17, top + 0.3, zf - 0.22)], d.k("Turquoise"), out=(0, 0, -1))
    # задняя стенка ниши
    if not big:
        door(d, 0, y0, w, h, zb, glass)
    else:
        wallkey = "Cream"
        d.skin([(u, v, zb) for u, v in ol], wallkey, (0.3, 0.1))
        dw, dh = min(2.0, w * 0.5), min(2.9, h * 0.5)
        if d.lod < 2:
            side = (w - dw - 0.5) / 2
            if side > 0.25:
                for s in (-1, 1):                                              # изразцовая панель по обе стороны двери
                    x0, x1 = sorted((s * (dw / 2 + 0.2), s * (w / 2 - 0.05)))
                    d.tiles(x0, x1, y0 + 0.15, y0 + 1.45, zb + 0.015, 0.3)
                    d.ledge(x0, x1, y0 + 1.45, y0 + 1.53, zb, zb + 0.05, "Turquoise")
        ob = outline(dw + 0.32, y0, dh + 0.22, segs(d))
        band(d, 0, outline(dw, y0, dh, segs(d)), ob, zb, zb + 0.12, "Turquoise", outer=d.lod == 0)
        door(d, 0, y0, dw, dh, zb + 0.03, glass)
        wh = min(1.9, h - dh - 1.35)
        if wh > 0.9:                                                           # окно второго света над дверью и балкончик
            ww, wy = wh * 0.72, y0 + dh + 0.75
            o1, o2 = outline(ww, wy, wh, segs(d)), outline(ww + 0.26, wy, wh + 0.16, segs(d))
            band(d, 0, o1, o2, zb, zb + 0.1, "Cream", outer=d.lod == 0)
            d.face([(u, v, zb + 0.03) for u, v in o1], d.k(glass), out=(0, 0, 1))
            fan(d, 0, ww, wy, wh, zb + 0.032, "WoodDark")
            if d.lod == 0:
                balcony(d, 0, wy - 0.04, ww + 0.5, zb, 0.45)
    # ступени
    for i in range(3 if d.lod < 2 else 1):
        d.ledge(-w / 2 - 0.25 - 0.12 * i, w / 2 + 0.25 + 0.12 * i, 0.0, BASE - 0.005 - i * 0.165, z, zf + 0.3 * (i + 1), "Travertine")
    return w, h, zf


def balcony(d, x, y, w, z, dep):
    """Кованый балкончик: плита на двух кронштейнах, прутья с поручнем."""
    d.ledge(x - w / 2, x + w / 2, y - 0.09, y, z, z + dep, "Travertine")
    hr = 0.62
    f = z + dep - 0.04
    n = max(4, int(w / 0.13))
    for i in range(n + 1):
        u = x - w / 2 + 0.03 + (w - 0.06) * i / n
        d.bar((u, y, f), (u, y + hr, f), 0.02, 0.02, "CastIron")
    d.bar((x - w / 2, y + hr, f), (x + w / 2, y + hr, f), 0.045, 0.045, "CastIron")
    for i in range(n // 2):                                                    # кольца орнамента под поручнем
        u = x - w / 2 + 0.03 + (w - 0.06) * (2 * i + 1) / n
        d.ring((u, y + hr - 0.1, f + 0.012), 0.05, 0.007, 6, "CastIron", sides=3, axis="z")
    for s in (-1, 1):
        d.beam((x + s * w / 2, y + hr, z), (x + s * w / 2, y + hr, f), 0.03, 0.03, "CastIron")
        d.beam((x + s * w / 2, y + hr / 2, z), (x + s * w / 2, y + hr / 2, f), 0.02, 0.02, "CastIron")
        d.beam((x + s * w * 0.36, y - 0.42, z + 0.02), (x + s * w * 0.36, y - 0.09, z + dep * 0.8), 0.06, 0.06, "CastIron")


def column(d, x, y0, h, z, r=0.13):
    """Резная деревянная колонна айвана: база, «кувшин», сужающийся ствол, капитель-чаша с подбалкой."""
    n = (10, 6, 4)[d.lod]
    d.bx((x, y0 + 0.08, z), (r * 2.9, 0.16, r * 2.9), "Travertine")
    prof = ((0.16, 0.8), (0.3, 1.35), (0.46, 1.42), (0.62, 0.95), (0.72, 0.85), (0.78, 1.12), (h - 0.55, 0.82), (h - 0.5, 1.05), (h - 0.18, 1.75)) if d.lod == 0 \
        else ((0.16, 1.1), (0.46, 1.35), (0.72, 0.9), (h - 0.5, 0.85), (h - 0.18, 1.7))
    for (ya, ra), (yb, rb) in zip(prof, prof[1:]):
        d.tb((x, y0 + ya, z), (x, y0 + yb, z), r * ra, n, "WoodMid", r1=r * rb, cap=False)
    d.bx((x, y0 + h - 0.12, z), (r * 4.2, 0.13, r * 3.4), "WoodDark")
    d.bx((x, y0 + h - 0.03, z), (0.95, 0.1, r * 2.4), "WoodMid")


def rail(d, x0, x1, y, z, h=0.8, step=0.2):
    """Деревянные перила с балясинами."""
    d.bx(((x0 + x1) / 2, y + h, z), (x1 - x0, 0.07, 0.1), "WoodDark")
    d.bx(((x0 + x1) / 2, y + 0.08, z), (x1 - x0, 0.06, 0.07), "WoodDark")
    if d.lod == 0:
        n = max(2, round((x1 - x0) / step))
        for i in range(1, n):
            x = x0 + (x1 - x0) * i / n
            d.tb((x, y + 0.1, z), (x, y + h * 0.5, z), 0.018, 5, "WoodMid", r1=0.036, cap=False)
            d.tb((x, y + h * 0.5, z), (x, y + h, z), 0.036, 5, "WoodMid", r1=0.018, cap=False)


def dome(d, x, y, z, r, drum, ribs=True):
    """Купол на барабане: ребристая бирюзовая глазурь, пояс изразцов, навершие."""
    n = (32, 14, 8)[d.lod]
    d.cyl_y((x, y, z), r, drum, n, "Cream", cap=False)
    if d.lod < 2:
        m = max(4, round(2 * math.pi * r / 0.42))
        tube_tex(d, x, y + drum * 0.35, z, r + 0.02, drum * 0.55, (24, 12)[d.lod], ("Arch", "Ganch"), m / 2, 0.5)
    d.cyl_y((x, y + drum, z), r + 0.12, 0.12, n, "Cream")
    prof = [(1.02, 0.0), (1.06, 0.18), (1.0, 0.45), (0.84, 0.75), (0.58, 1.0), (0.3, 1.16), (0.0, 1.27)]
    if d.lod == 2:
        prof = [prof[0], prof[2], prof[4], prof[6]]
    k = 48 if d.lod == 0 and ribs else n
    mi = d.k("Turquoise")

    def P(i, j):
        rr, hh = prof[j]
        q = 6.28318 * i / k
        f = 1.0 + (0.035 if (i % 2 == 0) else -0.03) * (1 if k == 48 else 0) * min(1.0, rr * 1.4)
        return (x + math.sin(q) * r * rr * f, y + drum + 0.1 + hh * r, z + math.cos(q) * r * rr * f)
    for j in range(len(prof) - 1):
        for i in range(k):
            q = 6.28318 * (i + 0.5) / k
            pts = [P(i, j), P(i + 1, j), P(i + 1, j + 1), P(i, j + 1)]
            if prof[j + 1][0] == 0.0:
                pts = pts[:3]
            d.face(pts, mi, out=(math.sin(q), 0.3, math.cos(q)))
    yt = y + drum + 0.1 + 1.27 * r
    d.cyl_y((x, yt - 0.05, z), 0.05, 0.65, 5, "Gold", r1=0.015)
    if d.lod < 2:
        d.sp((x, yt + 0.18, z), 0.12, "Gold", 8, 5)


def tube_tex(d, x, y, z, r, h, n, tex, nu, nv, fb="Turquoise", r1=None):
    """Цилиндр с рисунком по развёртке: nu повторов по кругу, nv — по высоте."""
    r1 = r if r1 is None else r1
    if d.lod > 1:
        d.cyl_y((x, y, z), r, h, max(4, n // 2), fb, r1=r1, cap=False)
        return
    for i in range(n):
        q0, q1 = 6.28318 * i / n, 6.28318 * (i + 1) / n
        qm = (q0 + q1) / 2
        d.poly([(x + math.sin(q0) * r, y, z + math.cos(q0) * r), (x + math.sin(q1) * r, y, z + math.cos(q1) * r),
                (x + math.sin(q1) * r1, y + h, z + math.cos(q1) * r1), (x + math.sin(q0) * r1, y + h, z + math.cos(q0) * r1)],
               tex, [(nu * i / n, 0), (nu * (i + 1) / n, 0), (nu * (i + 1) / n, nv), (nu * i / n, nv)], (math.sin(qm), 0, math.cos(qm)))


def guldasta(d, x, y0, y1, z, r=0.27):
    """Угловая башенка пештака: ствол в изразцах, пояса, фонарик и маленький купол."""
    n = (12, 8, 5)[d.lod]
    d.cyl_y((x, y0, z), r * 1.35, 0.7, n, "Travertine", r1=r * 1.2)
    h = y1 - y0 - 0.7
    m = max(1, round(6.283 * r / 0.24))
    tube_tex(d, x, y0 + 0.7, z, r, h, n, ("Arch", "Majolica"), m / 5, round(h / 0.24) / 5)
    for k in (0.33, 0.66, 1.0):
        d.cyl_y((x, y0 + 0.7 + h * k - 0.14, z), r * 1.12, 0.14, n, "Cream", r1=r * (1.55 if k == 1.0 else 1.12))
    d.cyl_y((x, y1, z), r * 1.6, 0.1, n, "Cream")
    if d.lod < 2:
        for i in range(6):                                                     # фонарик: столбики
            q = i * math.pi / 3
            d.tb((x + math.sin(q) * r, y1 + 0.1, z + math.cos(q) * r), (x + math.sin(q) * r, y1 + 0.65, z + math.cos(q) * r), 0.04, 4, "Cream", cap=False)
    d.cyl_y((x, y1 + (0.65 if d.lod < 2 else 0.1), z), r * 1.3, 0.09 if d.lod < 2 else 0.64, n, "Cream")
    y = y1 + 0.74
    for (ra, ha), (rb, hb) in zip(((1.2, 0), (1.25, 0.12), (0.95, 0.34), (0.4, 0.56)), ((1.25, 0.12), (0.95, 0.34), (0.4, 0.56), (0.0, 0.68))):
        d.tb((x, y + ha, z), (x, y + hb, z), r * ra, n, "Turquoise", r1=r * rb, cap=False)
    d.cyl_y((x, y + 0.64, z), 0.025, 0.35, 4, "Gold", r1=0.008)


def hip_roof(d, x, y, z, w, dp, over, h, tile):
    """Вальмовая крыша беседки: дощатый низ, резная доска, четыре ската."""
    A, B = w / 2 + over, dp / 2 + over
    q = [(-A, -B), (A, -B), (A, B), (-A, B)]
    d.face([(x + u, y, z + v) for u, v in q], d.k("~planks"), out=(0, -1, 0))
    for i in range(4):
        (ua, va), (ub, vb) = q[i], q[(i + 1) % 4]
        o = ((ua + ub) / 2, 0, (va + vb) / 2)
        d.face([(x + ua, y, z + va), (x + ub, y, z + vb), (x + ub, y + 0.16, z + vb), (x + ua, y + 0.16, z + va)], d.k("~carveS" if d.lod < 2 else "WoodDark"), out=o)
        d.face([(x + ua, y + 0.16, z + va), (x + ub, y + 0.16, z + vb), (x + (0.5 if ub > 0 else -0.5), y + h, z), (x + (0.5 if ua > 0 else -0.5), y + h, z)], d.k(tile), out=(o[0], 3, o[2]))


def belvedere(d, H, W, tile, wallkey, glass):
    """Болохона: открытая надстройка на крыше — задняя стена с окнами, резные колонны, перила, вальмовая крыша."""
    w, dp, y, z, h = min(W * 0.42, 7.0), 3.6, H + 0.62, -1.2, 2.5
    d.bx((0, y + 0.06, z), (w + 0.5, 0.16, dp + 0.5), "WoodDark")
    zb = z - dp / 2 + 0.1
    n = 3 if w > 5 else 2
    st = w / n
    for i in range(n):
        x = -w / 2 + st * (i + 0.5)
        if d.lod < 2:
            wall(d, x - st / 2, x + st / 2, y + 0.1, y + h, zb, wallkey, (x, y + 0.45, 0.95, 1.65))
            window(d, x, y + 0.45, 0.95, 1.65, zb, glass, "WoodDark", "Cream", sill=False)
        else:
            d.fr(x - st / 2, x + st / 2, y, y + h, zb, wallkey)
    d.fr(-w / 2, w / 2, y, y + h, zb, wallkey) if d.lod == 2 else None
    with d.at((0, 0, 0), 180):
        wall(d, -w / 2, w / 2, y, y + h, -zb + 0.12, wallkey)
    for s in (-1, 1):
        for zz in (z + dp / 2 - 0.15,) + ((z - dp / 2 + 0.35,) if d.lod < 2 else ()):
            column(d, s * (w / 2 - 0.15), y + 0.14, h - 0.14, zz, 0.1)
    if d.lod < 2:
        for i in range(1, n):
            column(d, -w / 2 + st * i, y + 0.14, h - 0.14, z + dp / 2 - 0.15, 0.1)
        rail(d, -w / 2 + 0.1, w / 2 - 0.1, y + 0.14, z + dp / 2 - 0.15, 0.75, 0.22)
        for s in (-1, 1):
            with d.at((s * (w / 2 - 0.15), 0, z), 90 * s):
                rail(d, -dp / 2 + 0.2, dp / 2 - 0.2, y + 0.14, 0.0, 0.75, 0.3)
    hip_roof(d, 0, y + h, z, w, dp, 0.6, 1.0, tile)


def badgir(d, x, H, z, wallkey, tile):
    """Башня-ловец ветра: ствол, стрельчатые продухи, пояса, шапка."""
    y, a, h = H + 0.55, 1.25, 3.0
    for i in range(4):
        with d.at((x, 0, z), 90 * i):
            wall(d, -a / 2, a / 2, y, y + h, a / 2, wallkey)
            if d.lod < 2:
                for k in range(3):
                    cx = -0.36 + k * 0.36
                    g = outline(0.22, y + 1.35, 1.15, 2)
                    d.face([(cx + u, v, a / 2 + 0.008) for u, v in g], d.k("BoardDark"), out=(0, 0, 1))
                    if d.lod == 0:
                        band(d, cx, g, outline(0.3, y + 1.35, 1.2, 2), a / 2, a / 2 + 0.04, "Cream", inner=False)
                d.tiles(-a / 2, a / 2, y + 0.8, y + 1.1, a / 2 + 0.01, 0.3)
            d.ledge(-a / 2 - 0.05, a / 2 + 0.05, y + 1.14, y + 1.22, a / 2 - 0.02, a / 2 + 0.06, "Cream")
    d.bx((x, y + h + 0.06, z), (a + 0.3, 0.12, a + 0.3), "Cream")
    hip_roof(d, x, y + h + 0.12, z, a, a, 0.2, 0.55, tile)


def shutters(d, cx, y0, w, h, z, key):
    """Распахнутые ставни из досок с поперечинами."""
    sw = w * 0.5
    for s in (-1, 1):
        x = cx + s * (w / 2 + 0.16 + sw / 2)
        d.ledge(x - sw / 2, x + sw / 2, y0, y0 + h * 0.8, z + 0.02, z + 0.06, key)
        if d.lod == 0:
            for k in (0.16, 0.5, 0.84):
                d.bar((x - sw / 2, y0 + h * 0.8 * k, z + 0.06), (x + sw / 2, y0 + h * 0.8 * k, z + 0.06), 0.07, 0.025, "WoodDark")


def awning(d, x, y, w, z, key):
    """Маркиза над лавкой: полотно, фестоны, два подкоса."""
    o = 0.95
    mi = d.k(key)
    d.face([(x - w / 2, y, z), (x + w / 2, y, z), (x + w / 2, y - 0.42, z + o), (x - w / 2, y - 0.42, z + o)], mi, out=(0, 1, 0.4))
    d.face([(x - w / 2, y - 0.015, z), (x + w / 2, y - 0.015, z), (x + w / 2, y - 0.435, z + o), (x - w / 2, y - 0.435, z + o)], mi, out=(0, -1, -0.4))
    n = max(3, round(w / 0.3))
    for i in range(n):
        a, b = x - w / 2 + w * i / n, x - w / 2 + w * (i + 1) / n
        q = [(a, y - 0.42, z + o), (b, y - 0.42, z + o), (b, y - 0.55, z + o), ((a + b) / 2, y - 0.62, z + o), (a, y - 0.55, z + o)]
        d.face(q, mi, out=(0, 0, 1))
        d.face([(p[0], p[1], p[2] - 0.004) for p in q], mi, out=(0, 0, -1))
    for s in (-1, 1):
        d.tb((x + s * w * 0.48, y - 0.75, z), (x + s * w * 0.48, y - 0.42, z + o - 0.03), 0.014, 4, "CastIron", cap=False)


# ===================================================================== дом
def house(d, W, F, seed, style=0):
    lod = d.lod
    lit, tone, look = random.Random(seed * 7 + 1), random.Random(seed * 13 + 5), random.Random(seed * 17 + 3)
    wk = WALLS[(seed + style * 2) % len(WALLS)]
    trim = TRIM.get(wk, "Cream") if look.random() < 0.5 else "Cream"
    wood = PAINT[(seed // 5) % len(PAINT)]
    if wood == trim:
        wood = "WoodMid"
    tile = "TileGreen" if look.random() < 0.6 else "Turquoise"                 # черепица свеса и крыш
    kinds = (("Majolica", 0.275, 5), ("Ganch", 0.275, 2))
    fr_kind = kinds[look.randrange(2)]
    sp_kind = (None, ("Majolica", 0.2, 5), ("Ganch", 0.26, 2), None)[look.randrange(4)]
    loggia = F >= 2 and style != 2 and look.random() < 0.55
    belv = F >= 2 and style in (0, 1) and look.random() < 0.6
    hz, H = DEPTH / 2, BASE + F * FH
    cols = max(3, round(W / 3.4))
    cols += cols % 2 == 0
    bay = (W - 1.6) / cols
    x0, core = -(cols - 1) * bay / 2, cols // 2

    def lit_key():
        t = tone.random()
        return "WindowLit" if t < 0.5 else "WindowLitDim" if t < 0.72 else "WindowLitWhite" if t < 0.88 else "WindowLitTV"

    def win(p=0.4):
        return lit_key() if lit.random() < p else "WindowDay"

    if lod == 2:
        house_far(d, W, F, style, wk, tile, belv, cols, bay, x0, H, hz, lit, lit_key)
        return

    big_w = min(bay * 1.9, 6.2)                                                # ширина пештака
    big_top = H + 0.95
    ww, wh = min(1.5, bay * 0.48), 2.0
    # ---- цоколь, крыша, парапет
    d.bx((0, BASE / 2, 0), (W + 0.12, BASE, DEPTH + 0.12), "Travertine")
    pw = W + 0.1
    for yaw, A, o in ((0, pw / 2, hz + 0.05), (90, hz + 0.05, pw / 2), (180, pw / 2, hz + 0.05), (270, hz + 0.05, pw / 2)):
        with d.at((0, 0, 0), yaw):
            wall(d, -A, A, H + 0.45, H + 0.86, o, wk)
    d.bx((0, H + 0.9, 0), (W + 0.3, 0.1, DEPTH + 0.3), "Travertine")
    # ---- свес по четырём сторонам
    for yaw, A, o in ((0, W / 2, hz), (90, hz, W / 2), (180, W / 2, hz), (270, hz, W / 2)):
        with d.at((0, 0, 0), yaw), d.at((0, 0, o)):
            eave(d, A, H, tile, big_w / 2 if style == 2 and yaw == 0 else None)
    # ---- угловые столбы
    for sx in (-1, 1):
        for sz in (-1, 1):
            d.bx((sx * (W / 2 - 0.27), BASE + (H - BASE) / 2, sz * (hz - 0.27)), (0.7, H - BASE, 0.7), trim)
            if sz > 0:
                d.bx((sx * (W / 2 - 0.27), BASE + 0.28, sz * (hz - 0.27)), (0.8, 0.56, 0.8), "Travertine")
                d.bx((sx * (W / 2 - 0.27), H - 0.86, sz * (hz - 0.27)), (0.82, 0.12, 0.82), "Cream")

    # ---- фасад
    top = F - 1
    xl, xr = -W / 2, W / 2
    fronts = [(xl, x0 - bay / 2)] + [(x0 + (k - 0.5) * bay, x0 + (k + 0.5) * bay) for k in range(cols)] + [(x0 + (cols - 0.5) * bay, xr)]
    shop = random.Random(seed * 19 + 7)
    signs = {}
    if style != 1 and cols >= 5:
        for k in (core - 2, core + 2):
            if 0 <= k < cols and shop.random() >= 0.35:
                signs[k] = (shop.choice((("WoodDark", "Honey"), ("ClothGreen", "ClothWhite"), ("Bordo", "ClothWhite"), ("ClothBlue", "ClothWhite"), ("MilkWall", "DoppiBlack"))),
                            shop.choice(TX.SHOPS), shop.choice(("~awnA", "~awnB", "~awnC", "~awnD")))
    flora = ("RosePink", "RoseRed", "FlowerPurple", "Marigold", "PetuniaWhite")
    pots = ("RustStreak", "TealDeep", "CobaltMaj", "RustStreak")
    for f in range(F):
        y, yt = BASE + f * FH, BASE + (f + 1) * FH
        for i, (a, b) in enumerate(fronts):
            k = i - 1
            if not 0 <= k < cols:
                wall(d, a, b, y, yt, hz, wk)
                continue
            x = (a + b) / 2
            glass = win()
            if style == 2 and abs(k - core) <= 1:                              # пештак и узкие окна рядом с ним
                if k == core:
                    continue
                s = 1 if k > core else -1
                e = s * big_w / 2
                pa, pb = sorted((e, b if s > 0 else a))
                nw = min(0.8, (pb - pa) - 0.7)
                cx = (pa + pb) / 2
                if nw > 0.35:
                    wall(d, pa, pb, y, yt, hz, wk, (cx, y + 0.56, nw, wh))
                    window(d, cx, y + 0.56, nw, wh, hz, glass, wood, trim, sill=True)
                else:
                    wall(d, pa, pb, y, yt, hz, wk)
                continue
            if f == 0 and k == core:                                           # стена вокруг портала
                pt = portal_top(style, H)
                sw = min(bay * 0.94, 3.0)
                wall(d, a, -sw / 2 + 0.03, y, yt, hz, wk)
                wall(d, sw / 2 - 0.03, b, y, yt, hz, wk)
                wall(d, -sw / 2 + 0.03, sw / 2 - 0.03, pt - 0.03, yt, hz, wk)
                continue
            if loggia and f == top and abs(k - core) <= 1:
                continue
            hole = (x, y + 0.56, ww, wh)
            wall(d, a, b, y, yt, hz, wk, hole)
            shopw = f == 0 and k in signs
            window(d, x, y + 0.56, ww, wh, hz, glass if not shopw else "WindowLit", wood, trim, None if shopw else sp_kind, top=y + 2.82)
            if lod == 0:
                facade_life(d, look, x, y, ww, wh, hz, f, flora, pots, shopw)
            if shopw:
                (bg, ink), text, aw = signs[k]
                sy, sz = y + 3.06, hz + 0.02
                d.ledge(x - bay * 0.42, x + bay * 0.42, sy - 0.25, sy + 0.25, hz, sz + 0.06, bg)
                if lod == 0:
                    for s in (-1, 1):
                        d.bar((x - bay * 0.42, sy + s * 0.235, sz + 0.06), (x + bay * 0.42, sy + s * 0.235, sz + 0.06), 0.03, 0.015, "Gold")
                TX.put(d.face, text, (x, sy, sz + 0.066), 0.26, bay * 0.72, d.k(ink))
                awning(d, x, y + 2.76, ww + 0.75, hz + 0.06, aw)
        # пилястры и карниз этажа
        for k in range(cols + 1):
            px = x0 + (k - 0.5) * bay
            if style == 2 and abs(px) < big_w / 2 + 0.3:
                continue
            if loggia and f == top and abs(px) < bay * 1.4:
                continue
            d.ledge(px - 0.13, px + 0.13, y, yt, hz, hz + 0.12, trim)
            if lod == 0:
                d.ledge(px - 0.19, px + 0.19, yt - (0.86 if f == top else 0.22), yt - (0.74 if f == top else 0.1), hz, hz + 0.18, "Cream")
        if f:
            for a, b in cut_runs(xl, xr, big_w / 2 if style == 2 else None):
                d.ledge(a, b, y - 0.1, y + 0.05, hz, hz + 0.17, "Cream")
                if lod == 0:
                    d.ledge(a, b, y - 0.19, y - 0.1, hz, hz + 0.09, trim)
    skip = big_w / 2 if style == 2 else min(bay * 0.94, 3.0) / 2
    for a, b in cut_runs(xl, xr, skip):                                        # кирпичный пояс и глазурованный бортик
        d.ledge(a, b, BASE, BASE + 0.46, hz, hz + 0.05, "Terracotta")
        d.ledge(a, b, BASE + 0.46, BASE + 0.52, hz, hz + 0.08, "Turquoise")
    for a, b in cut_runs(-W / 2 + 0.6, W / 2 - 0.6, big_w / 2 if style == 2 else None):
        frieze(d, a, b, H, hz, fr_kind)

    # ---- вход
    if style == 2:
        w, h, zf = portal(d, big_w, big_top, hz, 0.6, 0.75, win(0.7), look, big=True, star=0.23, tile2=("Majolica", 0.36, 5))
        for s in (-1, 1):
            guldasta(d, s * (big_w / 2 + 0.12), BASE, big_top + 0.55, hz + 0.36)
        dome(d, 0, H + 0.6, -1.6, 2.1, 1.25)
    else:
        sw = min(bay * 0.94, 3.0)
        w, h, zf = portal(d, sw, portal_top(style, H), hz, 0.2, 0.5, win(0.7), look)
    if lod == 0:
        for s in (-1, 1):
            lx = s * ((big_w if style == 2 else min(bay * 0.94, 3.0)) / 2 + (0.62 if style == 2 else 0.3))
            ly = 2.75 if style != 1 else 2.45
            d.beam((lx, ly + 0.5, hz + 0.05), (lx, ly + 0.5, hz + 0.42), 0.03, 0.03, "CastIron")
            d.beam((lx, ly + 0.2, hz + 0.05), (lx, ly + 0.5, hz + 0.3), 0.025, 0.025, "CastIron")
            lantern(d, lx, ly, hz + 0.42)
            if style != 1:                                                     # кадки с зеленью у входа
                px, pz = s * (w / 2 + 0.75 + (0.5 if style == 2 else 0)), zf + 0.75
                pot(d, px, 0, pz, 0.32, 0.5, pots[look.randrange(4)])
                d.bl((px, 0.95, pz), 0.46, "LeafBright" if s > 0 else "LeafDeep", sub=1, sc=(1, 1.15, 1))
    if style == 1:
        gallery(d, W, cols, bay, x0, hz, tile)
    if loggia:
        upper_loggia(d, bay, BASE + top * FH, hz, wk, wood, win, trim, look)
    if belv:
        belvedere(d, H, W, tile, wk, win(0.6))
    if style == 3:
        for sx in (-0.29, 0.3):
            badgir(d, W * sx, H, -1.3, wk, tile)
        n = int((W - 1.0) / (0.3 if lod == 0 else 0.9))                        # кованая решётка парапета
        for i in range(n + 1):
            x = -(W - 1) / 2 + (W - 1) * i / n
            d.bar((x, H + 0.95, hz - 0.1), (x, H + 1.45, hz - 0.1), 0.025 if lod == 0 else 0.05, 0.025, "CastIron")
        for yy in (1.05, 1.45):
            d.bx((0, H + yy, hz - 0.09), (W - 0.9, 0.04, 0.04), "CastIron")

    # ---- бра между окнами
    if lod == 0 and style != 1:
        for k in range(cols - 1):
            px = x0 + (k + 0.5) * bay
            if look.random() < 0.5 or abs(px) < skip + 0.8:
                continue
            key = look.choice(("BulbAmber", "BulbGlow", "LedGlow"))
            d.beam((px, 2.72, hz + 0.1), (px, 2.72, hz + 0.36), 0.03, 0.03, "CastIron")
            if look.random() < 0.5:
                d.sp((px, 2.52, hz + 0.36), 0.13, key, 8, 6)
                d.cyl_y((px, 2.62, hz + 0.36), 0.08, 0.08, 6, "CastIron", r1=0.02)
            else:
                d.cyl_y((px, 2.36, hz + 0.36), 0.07, 0.28, 6, key, r1=0.1, cap=False)
                d.cyl_y((px, 2.64, hz + 0.36), 0.13, 0.08, 6, "CastIron", r1=0.02)

    # ---- торцы
    side = random.Random(seed * 23 + 9)
    shut = side.choice(("WoodMid", "~pblue", "~pgreen", "WoodMid"))
    for sx in (-1, 1):
        with d.at((sx * W / 2, 0, 0), 90 * sx):
            for f in range(F):
                y, yt = BASE + f * FH, BASE + (f + 1) * FH
                for s in (-1, 1):
                    a, b = (-hz, 0.0) if s < 0 else (0.0, hz)
                    cx, sw, sh = s * 2.35, 1.05, 1.8
                    wall(d, a, b, y, yt, 0, wk, (cx, y + 0.7, sw, sh))
                    window(d, cx, y + 0.7, sw, sh, 0, win(0.3), wood, trim)
                    if side.random() < 0.75:
                        shutters(d, cx, y + 0.7, sw + 0.26, sh, 0, shut)
                    if lod == 0:
                        if side.random() < 0.3:
                            ac(d, cx + 0.3, y + 0.2 if f else y + 2.95, 0)
                        elif side.random() < 0.45:
                            flowerbox(d, cx, y + 0.62, sw, 0.1, side.choice(flora))
                        if side.random() < 0.3:
                            brick_patch(d, s * side.uniform(0.7, 1.2), y + side.uniform(0.9, 2.6), side.uniform(0.3, 0.55), 0)
                d.ledge(-0.16, 0.16, y, yt, 0, 0.12, trim)
                if f:
                    d.ledge(-hz, hz, y - 0.1, y + 0.05, 0, 0.17, "Cream")
            d.ledge(-hz, hz, BASE, BASE + 0.46, 0, 0.05, "Terracotta")
            d.ledge(-hz, hz, BASE + 0.46, BASE + 0.52, 0, 0.08, "Turquoise")
            frieze(d, -hz + 0.6, hz - 0.6, H, 0, fr_kind)
            if lod == 0:                                                       # жёлтая газовая труба вдоль торца — примета улиц
                gy = 3.05
                d.tb((-hz + 0.2, gy, 0.22), (hz - 0.2, gy, 0.22), 0.028, 5, "Honey")
                for u in (-4.2, -1.2, 1.2, 4.2):
                    d.bx((u, gy - 0.02, 0.11), (0.04, 0.05, 0.22), "CastIron")
                d.tb((hz - 0.9, 0.5, 0.22), (hz - 0.9, gy, 0.22), 0.028, 5, "Honey")
    if lod == 0:                                                               # водосточные трубы на фасаде
        for sx in (-1, 1):
            px = sx * (W / 2 - 0.82)
            d.tb((px, 0.35, hz + 0.13), (px, H - 0.8, hz + 0.13), 0.055, 6, "Silver", cap=False)
            d.tb((px, H - 0.8, hz + 0.13), (px, H - 0.02, hz + 0.6), 0.055, 6, "Silver", cap=False)
            d.tb((px, 0.35, hz + 0.13), (px, 0.2, hz + 0.32), 0.055, 6, "Silver", cap=False)
    # ---- тыл: глухая штукатурка с простыми окнами
    with d.at((0, 0, 0), 180):
        for f in range(F):
            y = BASE + f * FH
            for a, b in fronts:
                wall(d, a, b, y, y + FH, hz, wk)
            for k in range(cols):
                g = outline(ww * 0.8, y + 0.8, 1.7, segs(d))
                x = x0 + k * bay
                d.face([(x + u, v, hz + 0.02) for u, v in g], d.k(win(0.3)), out=(0, 0, 1))
                band(d, x, g, outline(ww * 0.8 + 0.24, y + 0.8, 1.85, segs(d)), hz, hz + 0.06, "Cream", outer=False)


def portal_top(style, H):
    return min(BASE + FH - 0.12, H - 0.95) if style != 1 else 3.05


def cut_runs(a, b, c):
    return [(a, b)] if c is None else [(a, -c), (c, b)]


def bloom(d, x, y, z, r, key):
    """Кустик: листва и россыпь мелких соцветий поверх."""
    d.bl((x, y, z), r, "LeafBright", sub=0)
    if d.lod == 0:
        seed = [d.r.uniform(0, 1) for _ in range(10)]          # ровно 10 чисел, как раньше: остальной фасад не меняется
        c, mi, eye = Vector((x, y + r * 0.1, z)), d.k(key), d.k("FlowerYellow")
        for i in range(8):                                     # пятилепестковые цветки по куполу кустика
            t = (i + 0.5) / 8
            q, up = i * 2.4 + seed[i % 10], 1 - 0.95 * t
            h = math.sqrt(max(0.0, 1 - up * up))
            N = Vector((h * math.cos(q), up, h * math.sin(q)))
            U = N.cross(Vector((0.31, 0.2, 0.93))).normalized()
            V, o, pr = U.cross(N), c + N * (r * 0.98), r * (0.33 + 0.1 * seed[(i * 3) % 10])
            e = lambda a, k, lift: o + (U * math.cos(a) + V * math.sin(a)) * (pr * k) + N * (pr * lift)
            for j in range(5):
                a = q + j * 1.2566
                d.face([o, e(a - 0.52, 0.7, 0.2), e(a, 1.0, 0.32), e(a + 0.52, 0.7, 0.2)], mi, out=N)
            d.face([e(a, 0.2, 0.1) for a in (0, 1.2566, 2.5133, 3.7699, 5.0265)], eye, out=N)


def flowerbox(d, x, y, w, z, key):
    d.ledge(x - w / 2, x + w / 2, y, y + 0.17, z, z + 0.24, "WoodDark")
    n = max(3, int(w / 0.24))
    for j in range(n):
        u = x - w / 2 + w * (j + 0.5) / n
        bloom(d, u, y + 0.24, z + 0.13, 0.17, key)


def facade_life(d, look, x, y, w, h, z, f, flora, pots, shopw):
    """Быт на фасаде: горшки, балкончик, ящик с цветами, кондиционер, плющ, пятно кирпича."""
    r = look.random()
    if f and r < 0.34:
        balcony(d, x, y + 0.5, w + 0.6, z, 0.5)
        for s in (-1, 1):
            if look.random() < 0.7:
                pot(d, x + s * (w / 2 + 0.08), y + 0.5, z + 0.26, 0.11, 0.2, look.choice(pots))
                bloom(d, x + s * (w / 2 + 0.08), y + 0.84, z + 0.27, 0.2, look.choice(flora))
    elif not shopw and r < 0.62:
        flowerbox(d, x, y + 0.54, w * 0.9, z + 0.18, look.choice(flora))
    elif not shopw and r < 0.8:
        for s in (-0.33, 0.33):
            pot(d, x + s * w, y + 0.56, z + 0.1, 0.09, 0.17, look.choice(pots))
            bloom(d, x + s * w, y + 0.84, z + 0.12, 0.17, look.choice(flora))
    if look.random() < 0.13:
        ac(d, x + w / 2 + 0.05, y + 2.93, z)
    if look.random() < 0.16:
        for j in range(6):
            d.bl((x - w / 2 - 0.42 + look.uniform(-0.16, 0.16), y + 0.4 + j * 0.42, z + 0.12), look.uniform(0.2, 0.32), look.choice(("Leaf", "LeafDeep", "LeafBright")), sub=0)
    if look.random() < 0.2:
        brick_patch(d, x + look.choice((-1, 1)) * (w / 2 + 0.36), y + look.uniform(0.75, 2.4), look.uniform(0.18, 0.3), z)


def gallery(d, W, cols, bay, x0, hz, tile):
    """Айван вдоль первого этажа: помост, резные колонны, балка с резьбой, дощатый потолок под черепицей."""
    A, zc, yb = (W - 1.6) / 2 + 0.25, hz + 1.55, 3.1
    for a, b in ((-A, -1.1), (1.1, A)):
        d.ledge(a, b, 0, BASE - 0.01, hz, zc + 0.3, "Travertine")
    d.ledge(-1.1, 1.1, 0, BASE - 0.01, hz, zc - 0.55, "Travertine")
    for i in range(2):
        d.ledge(-1.1, 1.1, 0, BASE - 0.17 * (i + 1), hz, zc - 0.25 + 0.3 * i, "Travertine")
    for k in range(cols + 1):
        column(d, x0 + (k - 0.5) * bay, BASE, yb - BASE, zc)
    d.bx((0, yb + 0.12, zc), (2 * A + 0.3, 0.24, 0.2), "WoodDark")
    n = round((2 * A + 0.3) / 0.4)
    d.poly([(-A - 0.15, yb + 0.02, zc + 0.104), (A + 0.15, yb + 0.02, zc + 0.104), (A + 0.15, yb + 0.22, zc + 0.104), (-A - 0.15, yb + 0.22, zc + 0.104)],
           ("Arch", "CarvedWood"), [(0, 0), (n / 2, 0), (n / 2, 0.25), (0, 0.25)], (0, 0, 1))
    d.face([(-A - 0.2, yb + 0.24, hz), (A + 0.2, yb + 0.24, hz), (A + 0.2, yb + 0.24, zc + 0.45), (-A - 0.2, yb + 0.24, zc + 0.45)], d.k("~planks"), out=(0, -1, 0))
    zo, yo, yi = zc + 0.45, yb + 0.36, yb + 0.72
    d.face([(-A - 0.2, yi, hz), (A + 0.2, yi, hz), (A + 0.2, yo, zo), (-A - 0.2, yo, zo)], d.k(tile), out=(0, 1, 0.3))
    d.face([(-A - 0.2, yb + 0.24, zo), (A + 0.2, yb + 0.24, zo), (A + 0.2, yo, zo), (-A - 0.2, yo, zo)], d.k("WoodDark"), out=(0, 0, 1))
    for s in (-1, 1):
        x = s * (A + 0.2)
        d.face([(x, yb + 0.24, hz), (x, yb + 0.24, zo), (x, yo, zo), (x, yi, hz)], d.k("WoodDark"), out=(s, 0, 0))
    if d.lod == 0:
        m = max(2, int(2 * A / 0.7))
        for i in range(m + 1):                                                 # балки потолка
            x = -A + 2 * A * i / m
            d.bx((x, yb + 0.18, (hz + zc) / 2 + 0.15), (0.09, 0.12, zc - hz + 0.5), "WoodDark")
        for k in range(cols):                                                  # стрельчатый подзор между колоннами
            xa, xb = x0 + (k - 0.5) * bay + 0.12, x0 + (k + 0.5) * bay - 0.12
            w = xb - xa
            pts = arc(w, yb - 0.62, 0.6, 5, 0.3)
            for a, b in zip(pts, pts[1:]):
                q = [((xa + xb) / 2 + a[0], a[1], zc), ((xa + xb) / 2 + b[0], b[1], zc), ((xa + xb) / 2 + b[0], yb, zc), ((xa + xb) / 2 + a[0], yb, zc)]
                for zz, o in ((0.03, 1), (-0.03, -1)):
                    d.poly([(p[0], p[1], p[2] + zz) for p in q], ("Arch", "CarvedWood"), [(p[0] / 0.4, p[1] / 0.4) for p in q], (0, 0, o))
                d.face([(q[0][0], q[0][1], zc - 0.03), (q[1][0], q[1][1], zc - 0.03), (q[1][0], q[1][1], zc + 0.03), (q[0][0], q[0][1], zc + 0.03)], d.k("WoodDark"), out=(0, -1, 0))
    for k in range(1, cols, 1):
        if d.lod == 0 and k % 2 == 1:                                          # топчан-лавка под окном
            x = x0 + (k if k <= cols // 2 else k) * bay
            if abs(x) > 1.4:
                d.bx((x, BASE + 0.4, hz + 0.42), (bay * 0.6, 0.06, 0.45), "WoodLight")
                for s in (-1, 1):
                    d.bx((x + s * bay * 0.27, BASE + 0.19, hz + 0.42), (0.07, 0.38, 0.4), "WoodDark")


def upper_loggia(d, bay, y, z, wk, wood, win, trim, look):
    """Лоджия верхнего этажа на три пролёта: настоящая глубина 1.1 м, колонны с подзором, перила, ковёр на перилах."""
    A, dep, y1 = bay * 1.5 - 0.14, 1.1, y + FH
    yt = y1 - 0.95
    zb = z - dep
    off = (d.r.random(), d.r.random())
    d.fr(-bay * 1.5, bay * 1.5, yt, y1, z, wk, off)
    for s in (-1, 1):
        x0, x1 = sorted((s * A, s * bay * 1.5))
        d.fr(x0, x1, y, yt, z, wk, off)
        d.face([(s * A, y, zb), (s * A, y, z), (s * A, yt, z), (s * A, yt, zb)], d.k("Cream"), out=(-s, 0, 0))
    d.face([(-A, y + 0.05, zb), (A, y + 0.05, zb), (A, y + 0.05, z), (-A, y + 0.05, z)], d.k("~planks"), out=(0, 1, 0))
    d.face([(-A, yt, zb), (A, yt, zb), (A, yt, z), (-A, yt, z)], d.k("~planks"), out=(0, -1, 0))
    for i in (-1, 0, 1):
        x = i * bay
        w, h = (1.0, 2.05) if i else (1.15, 2.2)
        xa, xb = max(-A, x - bay / 2), min(A, x + bay / 2)
        yy = y + 0.05
        if i:
            wall(d, xa, xb, yy, yt, zb, "Cream", (x, yy + 0.35, w, h - 0.45))
            window(d, x, yy + 0.35, w, h - 0.45, zb, win(0.6), wood, "ClayWall" if trim == "Cream" else trim, sill=True)
        else:
            wall(d, xa, xb, yy, yt, zb, "Cream", (x, yy, w, h))
            reveal(d, x, w, yy, h, zb - 0.12, zb, "Cream", sill=False)
            door(d, x, yy, w, h, zb - 0.12, win(0.7))
    for i in (-1.5, -0.5, 0.5, 1.5):
        column(d, max(-A + 0.12, min(A - 0.12, i * bay)), y + 0.05, yt - y - 0.05, z - 0.1, 0.1)
    rail(d, -A + 0.05, A - 0.05, y + 0.05, z - 0.06, 0.85, 0.17)
    d.ledge(-bay * 1.5, bay * 1.5, yt - 0.02, yt + 0.12, z, z + 0.08, "WoodDark")
    if d.lod < 2 and look.random() < 0.7:                                      # ковёр проветривается на перилах
        cx, w = look.choice((-1, 1)) * bay * 0.9, 1.15
        tex, u1 = ("Cloth", "Carpet"), 1.0
        ya, yb = y + 0.05 + 0.92, y + 0.05 + 0.92 - 1.25
        d.poly([(cx - w / 2, yb, z + 0.03), (cx + w / 2, yb, z + 0.03), (cx + w / 2, ya, z + 0.015), (cx - w / 2, ya, z + 0.015)], tex, [(0, 0), (u1, 0), (u1, 1.9), (0, 1.9)], (0, 0, 1))
        d.poly([(cx - w / 2, ya, z + 0.015), (cx + w / 2, ya, z + 0.015), (cx + w / 2, ya, z - 0.13), (cx - w / 2, ya, z - 0.13)], tex, [(0, 1.9), (u1, 1.9), (u1, 2.1), (0, 2.1)], (0, 1, 0))
        d.poly([(cx - w / 2, ya - 0.7, z - 0.135), (cx + w / 2, ya - 0.7, z - 0.135), (cx + w / 2, ya, z - 0.13), (cx - w / 2, ya, z - 0.13)], tex, [(0, 3.2), (u1, 3.2), (u1, 2.1), (0, 2.1)], (0, 0, -1))


def house_far(d, W, F, style, wk, tile, belv, cols, bay, x0, H, hz, lit, lit_key):
    """Дальний LOD: коробка, пояса и окна прямоугольниками; силуэт (купол, башни, болохона) сохраняется — без «выпрыгивания»."""
    d.bx((0, H / 2, 0), (W, H, DEPTH), wk)
    d.bx((0, 0.5, 0), (W + 0.1, 1.0, DEPTH + 0.1), "RustStreak")
    d.bx((0, H + 0.16, 0), (W + 2 * OVER, 0.32, DEPTH + 2 * OVER), tile)
    d.bx((0, H + 0.68, 0), (W + 0.1, 0.5, DEPTH + 0.1), wk)
    for sx in (-1, 1):
        d.bx((sx * (W / 2 - 0.25), H / 2 + 0.25, 0), (0.7, H - 0.5, DEPTH + 0.16), "Cream")
    d.fr(-W / 2 + 0.6, W / 2 - 0.6, H - 0.68, H - 0.18, hz + 0.04, "Turquoise")
    for f in range(F):
        y = BASE + f * FH
        for k in range(cols):
            if style == 2 and k == cols // 2:
                continue
            x = x0 + k * bay
            d.fr(x - 0.62, x + 0.62, y + 0.6, y + 2.45, hz + 0.05, lit_key() if lit.random() < 0.35 else "WindowFar")
        if f:
            d.fr(-W / 2, W / 2, y - 0.1, y + 0.08, hz + 0.045, "Cream")
        for sx in (-1, 1):
            with d.at((sx * W / 2, 0, 0), 90 * sx):
                for s in (-2.35, 2.35):
                    d.fr(s - 0.5, s + 0.5, y + 0.7, y + 2.4, 0.03, "WindowFar")
    if style == 2:
        w = min(bay * 1.9, 6.2)
        t = H + 0.95
        d.bx((0, (BASE + t) / 2, hz + 0.1), (w, t - BASE, 1.0), "Turquoise")
        g = outline(w - 1.6, BASE, t - BASE - 1.0, 2)
        d.face([(u, v, hz + 0.61) for u, v in g], d.k("Cream"), out=(0, 0, 1))
        g = outline(1.8, BASE, 2.7, 1)
        d.face([(u, v, hz + 0.62) for u, v in g], d.k("WoodDark"), out=(0, 0, 1))
        for s in (-1, 1):
            guldasta(d, s * (w / 2 + 0.12), BASE, t + 0.55, hz + 0.36)
        dome(d, 0, H + 0.6, -1.6, 2.1, 1.25)
    else:
        pt = portal_top(style, H)
        d.fr(-1.3, 1.3, BASE, pt, hz + 0.2, "Turquoise")
        g = outline(1.7, BASE, pt - BASE - 0.4, 2)
        d.face([(u, v, hz + 0.21) for u, v in g], d.k("WoodDark"), out=(0, 0, 1))
    if style == 1:
        d.bx((0, 3.5, hz + 1.0), (W - 1.2, 0.35, 2.0), tile)
        for k in range(cols + 1):
            d.bx((x0 + (k - 0.5) * bay, 1.75, hz + 1.55), (0.24, 3.0, 0.24), "WoodMid")
        d.bx((0, 0.25, hz + 0.9), (W - 1.2, 0.5, 1.9), "Travertine")
    if belv:
        w = min(W * 0.42, 7.0)
        d.bx((0, H + 1.9, -2.6), (w, 2.5, 0.8), wk)
        for s in (-1, 1):
            d.bx((s * (w / 2 - 0.15), H + 1.9, 0.45), (0.2, 2.5, 0.2), "WoodMid")
        hip_roof(d, 0, H + 3.12, -1.2, w, 3.6, 0.6, 1.0, tile)
    if style == 3:
        for sx in (-0.29, 0.3):
            d.bx((W * sx, H + 2.1, -1.3), (1.25, 3.1, 1.25), wk)
            hip_roof(d, W * sx, H + 3.67, -1.3, 1.25, 1.25, 0.2, 0.55, tile)


# ===================================================================== ряд лавок
def row_shop(d):
    """Ряд лавок 20x8 м, 2 этажа, оба длинных фасада одинаковые (узкий проход у рядов тканей).
    Внизу лавки: резные двери, витрина, маркиза и вывеска; наверху утопленные стрельчатые окна. Высота с крышей 6.4 м."""
    lod = d.lod
    W, Dp, H, n = 20.0, 8.0, 6.0, 5
    hz, bay = Dp / 2 - 0.12, W / 5
    lit = random.Random(77)
    wk = "ClayWall"
    d.bx((0, 0.2, 0), (W, 0.4, Dp - 0.1), "Travertine")
    d.bx((0, H + 0.1, 0), (W + 0.7, 0.2, Dp + 0.6), "TileGreen")
    d.bx((0, H + 0.36, 0), (W - 0.1, 0.36, Dp - 0.2), "MilkWall")
    for i in range(3):                                                         # крыша: купольные фонари, как у крытых рядов
        dome(d, (i - 1) * 6.4, H + 0.35, 0, 1.6, 0.75, ribs=lod == 0)
    inks = (("Bordo", "ClothWhite"), ("ClothGreen", "ClothWhite"), ("WoodDark", "Honey"), ("ClothBlue", "ClothWhite"), ("MilkWall", "DoppiBlack"))
    for side in (0, 1):
        with d.at((0, 0, 0), 180 * side):
            for i in range(n):
                x = -W / 2 + (i + 0.5) * bay
                x0, x1 = x - bay / 2 + (0.1 if i == 0 else 0), x + bay / 2 - (0.1 if i == n - 1 else 0)
                key = "WindowLit" if lit.random() < 0.4 else "WindowLitWhite" if lit.random() < 0.4 else "WindowDay"
                w2 = ["WindowLit" if lit.random() < 0.4 else "WindowDay" for _ in range(2)]
                if lod == 2:
                    d.fr(x0, x1, 0.4, H, hz, wk)
                    d.fr(x - 1.5, x + 0.1, 0.8, 2.5, hz + 0.02, key)
                    d.fr(x + 0.35, x + 1.4, 0.4, 2.5, hz + 0.02, "WoodDark")
                    for s in (-1, 1):
                        d.fr(x + s * 0.85 - 0.5, x + s * 0.85 + 0.5, 3.75, 5.3, hz + 0.02, w2[s > 0])
                    continue
                wall(d, x0, x1, 0.4, 3.3, hz, wk)
                for s in (-1, 1):
                    cx = x + s * 0.88
                    a, b = (x0, x) if s < 0 else (x, x1)
                    wall(d, a, b, 3.3, H, hz, wk, (cx, 3.72, 0.95, 1.6))
                    window(d, cx, 3.72, 0.95, 1.6, hz, w2[s > 0], "WoodDark", "Cream", ("Ganch", 0.24, 2), top=5.52)
                # витрина в деревянной раме и дверь
                d.ledge(x - 1.6, x + 0.12, 0.72, 2.5, hz, hz + 0.05, "WoodDark")
                d.fr(x - 1.52, x + 0.04, 0.8, 2.42, hz + 0.055, key)
                for u in (-1.0, -0.48):
                    d.bar((x + u, 0.8, hz + 0.055), (x + u, 2.42, hz + 0.055), 0.045, 0.03, "WoodMid")
                d.bar((x - 1.52, 2.0, hz + 0.055), (x + 0.04, 2.0, hz + 0.055), 0.045, 0.03, "WoodMid")
                d.ledge(x - 1.7, x + 0.22, 0.62, 0.72, hz, hz + 0.2, "WoodDark")
                d.ledge(x + 0.32, x + 1.46, 0.4, 2.5, hz, hz + 0.05, "WoodDark")
                door(d, x + 0.89, 0.42, 1.0, 2.04, hz + 0.055, "WindowLit" if i % 2 else "WindowDay")
                bg, ink = inks[(i + side * 2) % 5]
                d.ledge(x - (bay - 0.7) / 2, x + (bay - 0.7) / 2, 2.66, 3.1, hz, hz + 0.13, bg)
                TX.put(d.face, TX.SHOPS[(i * 2 + side * 5) % len(TX.SHOPS)], (x, 2.88, hz + 0.136), 0.26, bay * 0.7, d.k(ink))
                if lod == 0:                                                   # полосатый подзор: неглубокий — проход узкий
                    m = 9
                    for k in range(m):
                        a, b = x - (bay - 0.7) / 2 + (bay - 0.7) * k / m, x - (bay - 0.7) / 2 + (bay - 0.7) * (k + 1) / m
                        kk = d.k("ClothRed" if k % 2 else "ClothWhite")
                        d.face([(a, 2.64, hz + 0.05), (b, 2.64, hz + 0.05), (b, 2.5, hz + 0.36), (a, 2.5, hz + 0.36)], kk, out=(0, 1, 0.4))
                        d.face([(a, 2.5, hz + 0.36), (b, 2.5, hz + 0.36), ((a + b) / 2 + (b - a) * 0.3, 2.38, hz + 0.36), ((a + b) / 2 - (b - a) * 0.3, 2.38, hz + 0.36)], kk, out=(0, 0, 1))
            for i in range(n + 1):
                px = -W / 2 + 0.3 + i * (W - 0.6) / n
                d.ledge(px - 0.2, px + 0.2, 0.4, H, hz, hz + 0.12, "Cream")
            if lod < 2:
                d.tiles(-W / 2 + 0.1, W / 2 - 0.1, H - 0.34, H - 0.04, hz + 0.03, 0.3)
            d.ledge(-W / 2 + 0.1, W / 2 - 0.1, 3.22, 3.38, hz, hz + 0.14, "Cream")
            d.ledge(-W / 2 + 0.1, W / 2 - 0.1, H - 0.42, H - 0.34, hz, hz + 0.1, "Cream")
    for sx in (-1, 1):                                                         # торцы: пештак с дверью и два окна
        with d.at((sx * (W / 2 - 0.1), 0, 0), 90 * sx):
            A = Dp / 2 - 0.12
            if lod == 2:
                d.fr(-A, A, 0.4, H, 0, wk)
                d.fr(-1.6, 1.6, 0.4, 4.9, 0.05, "Turquoise")
                d.fr(-0.8, 0.8, 0.4, 3.6, 0.06, "WoodDark")
                continue
            for s in (-1, 1):
                a, b = (-A, -1.6) if s < 0 else (1.6, A)
                wall(d, a, b, 0.4, H, 0, wk, (s * 2.7, 2.1, 1.0, 2.1))
                window(d, s * 2.7, 2.1, 1.0, 2.1, 0, "WindowDay", "WoodDark", "Cream")
            wall(d, -1.6, 1.6, 4.95, H, 0, wk)
            shop_portal(d, 3.3, 5.0)


def shop_portal(d, W, top):
    """Портал в торце ряда лавок: порог ниже, чем у домов."""
    global BASE
    keep, BASE = BASE, 0.4
    try:
        portal(d, W, top, 0, 0.16, 0.45, "WindowLit", random.Random(3))
    finally:
        BASE = keep


# ===================================================================== сборка
def parse(s):
    return "RowShop" if s == "RowShop" else tuple(int(x) for x in s.split("_"))


def build(col, name, lod):
    if name == "RowShop":
        d = DE(lod=lod, seed=5)
        row_shop(d)
        return d.finish_obj(f"SM_East_RowShop_LOD{lod}", col)
    w, f, v = name
    key = zlib.crc32(f"East_{w}_{f}_{v}".encode())
    d = DE(lod=lod, seed=key)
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
    print("TOTAL", [sum(t[i] for _, t in written) for i in range(3)])


def render(items, cam=None):
    import posht_tex as T
    import render_previews as RP
    T.PREVIEW = True
    for it in items:
        lod = 0
        if "@" in it:
            it, lod = it.split("@")[0], int(it.split("@")[1])
        RP.fresh()
        col = L.reset_collection("Preview")
        RP.studio(col, 60.0)
        build(col, parse(it), lod)
        name = parse(it)
        w, H = (20, 6.5) if name == "RowShop" else (name[0], BASE + name[1] * FH)
        RP.shoot(f"east/{it}_{lod}_a", L.U(w * 0.62, 1.9, 5 + max(w, H * 1.6) * 0.72), L.U(-w * 0.06, H * 0.5, 4), lens=24, res=(1500, 1000), clay=False)
        RP.shoot(f"east/{it}_{lod}_b", L.U(2.6, 1.75, 5 + 6.5), L.U(-0.4, 2.7, 5), lens=26, res=(1500, 1000), clay=False)


if __name__ == "__main__":
    args = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    cmd, rest = (args[0] if args else "stats"), args[1:]
    if cmd == "export":
        export_all([parse(a) for a in rest] or None)
    elif cmd == "render":
        render(rest)
    else:
        for it in SETS if rest else [(11, 1, 0), (11, 3, 2), (14, 2, 1), (17, 3, 3), (20, 3, 0), (23, 3, 1), "RowShop"]:
            col = fresh_col("East")
            objs = [build(col, it, lod) for lod in range(3)]
            print(it, [tris(o) for o in objs], f"minY {min(min_y(o) for o in objs):+.3f}")
