"""Новые места на улице (2026-12-22): канатоходцы, ряд ремесленников, блошиный рынок, двор махалли.

Запуск:
  Blender -b -P generate_places.py -- stats
  Blender -b -P generate_places.py -- export [имена]   (FBX -> Assets/_Project/Art/Models/Environment/Props/)
  Blender -b -P generate_places.py -- render [группы]  (превью -> Blender/Renders/places/)

Соглашения — как в generate_props: координаты Unity, лицо в +Z, pivot на земле. Расставляет ChorsuPlacesBuilder.
Размеры каната (ROPE_Y, ROPE_X, SAG) продублированы в App/RopeWalker — менять вместе.
"""
import math
import os
import sys
import zlib

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from mathutils import Vector  # noqa: E402

import generate_arch as GA  # noqa: E402
import posht_foliage as FO  # noqa: E402
import posht_lib as L  # noqa: E402
import posht_tex as T  # noqa: E402
import posht_text as TX  # noqa: E402
import generate_props as P  # noqa: E402
from generate_arch import Spec  # noqa: E402
from generate_props import D, two_center_arch  # noqa: E402

OUT_DIR = P.OUT_DIR
ROPE_Y, ROPE_X, SAG = 6.2, 8.6, 0.2
PI2 = 2 * math.pi


# ===================================================================== рисунки поверхностей
# Билдеры пишут грани ключами палитры; на LOD0–1 грани из таблиц уходят в текстурные группы (generate_arch.convert_faces),
# дальний LOD остаётся палитровым. «~ключ» — поверхность со своим рисунком: (рисунок, цвет палитры для дали).
_WT, _WALL = (1.0, 0.5), (2.0, 2.0)
_ADOBE, _LIME = Spec("Arch", "Adobe", _WALL, jitter=False), Spec("Arch", "AdobeWhite", _WALL, jitter=False)
TEX = {
    "WoodLight": Spec("Wood", "PineRaw", _WT, long_u=True), "WoodMid": Spec("Wood", "Walnut", _WT, long_u=True),
    "WoodDark": Spec("Wood", "DarkOld", _WT, long_u=True), "Burlap": Spec("Wood", "Burlap", (0.5, 0.5)),
    "Leather": Spec("Wood", "Leather", (0.8, 0.8)), "SunBrick": Spec("Arch", "BrickPave", (0.54, 0.54), jitter=False),
    "ClayWall": _ADOBE, "OchreWall": _ADOBE, "MilkWall": _LIME,
}


def _awn(p):
    """Ветер на маркизе мастерской: у стены — ноль, у края — полный."""
    return max(0.0, min(1.0, (p.z - 2.42) / 0.42))


def _dry(p):
    """Ветер на белье: у верёвки — ноль, у подола — полный."""
    return max(0.0, min(0.85, (2.02 - p.y) / 1.05))


def _cl(layer, tile=(0.6, 0.9), wind=None, **kw):
    return Spec("Cloth", layer, tile, wind=wind, **kw)


SOFT = {
    "~pave": (Spec("Arch", "BrickPave", (1.08, 1.08), jitter=False), "SunBrick"),
    "~planks": (Spec("Wood", "Planks", _WT, long_u=True), "WoodLight"),
    "~carve": (Spec("Arch", "CarvedWood", (0.62, 0.62), jitter=False), "WoodDark"),
    "~carveS": (Spec("Arch", "CarvedWood", (0.34, 0.34), jitter=False), "WoodDark"),
    "~majol": (Spec("Arch", "Majolica", (0.52, 0.52), jitter=False), "Turquoise"),
    "~ganch": (Spec("Arch", "Ganch", (0.36, 0.36), centered=True), "TealDeep"),
    "~awnRed": (_cl("IkatB", wind=_awn), "ClothRed"), "~awnBlue": (_cl("IkatA", wind=_awn), "Turquoise"),
    "~awnGreen": (_cl("AdrasGreen", wind=_awn), "ClothGreen"), "~awnPink": (_cl("AdrasPink", wind=_awn), "AdrasPink"),
    "~awnWhite": (_cl("Canvas", (0.5, 0.5), wind=_awn), "ClothWhite"),
    "~linen": (_cl("CottonWhite", (0.5, 0.5), wind=_dry), "ClothWhite"), "~denim": (_cl("Denim", (0.5, 0.5), wind=_dry), "Denim"),
    "~dryA": (_cl("AdrasBlue", wind=_dry), "ClothBlue"), "~dryB": (_cl("AdrasRed", wind=_dry), "ClothRed"), "~dryC": (_cl("AdrasPink", wind=_dry), "AdrasPink"),
    # курпачи и отрезы
    "~q0": (_cl("AdrasPink"), "AdrasPink"), "~q1": (_cl("IkatB"), "ClothRed"), "~q2": (Spec("Wood", "Kurpacha", (0.5, 0.5)), "AdrasPurple"),
    "~q3": (_cl("AdrasGreen"), "ClothGreen"), "~q4": (_cl("IkatA"), "Turquoise"), "~q5": (_cl("AdrasBlue"), "Cobalt"), "~q6": (_cl("IkatC"), "AdrasPurple"),
    "~q7": (_cl("AdrasRed"), "ClothRed"), "~q8": (_cl("AdrasPurple"), "AdrasPurple"),
}


class DT(D):
    """Построитель generate_props с текстурами: ключи «~…», плюс tgrid — гнутая поверхность с точной раскладкой рисунка."""

    tex, soft = TEX, SOFT                    # таблицы рисунков; у домов востока — свои (generate_east.DE)

    def __init__(self, lod=0, seed=0):
        super().__init__(lod=lod, seed=seed)
        self.quads = []

    def k(self, key):
        if key.startswith("~"):
            if key not in self.soft:
                raise KeyError(key)
            if key not in self.keys:
                self.keys.append(key)
            return self.keys.index(key)
        return super().k(key)

    def tgrid(self, nu, nv, pos, tex, uv, fb, out, wind=None):
        """Сетка nu×nv: pos(a, b) -> точка, uv(a, b) -> координаты рисунка (a, b — 0..1). tex = (группа, слой); вдали — цвет fb."""
        o = self._rot(out, self._xf[-1][1])
        for i in range(nu):
            for j in range(nv):
                ab = [(i / nu, j / nv), ((i + 1) / nu, j / nv), ((i + 1) / nu, (j + 1) / nv), (i / nu, (j + 1) / nv)]
                pts = [Vector(pos(a, b)) for a, b in ab]
                if self.lod > 1:
                    self.face(pts, self.k(fb), out=out)
                else:
                    self.quads.append(([self.P(q) for q in pts], tex, [uv(a, b) for a, b in ab], [wind(a, b) if wind else 0.0 for a, b in ab], o))

    def poly(self, pts, tex, uvs, out):
        """Один многоугольник с точной раскладкой рисунка (LOD0–1)."""
        self.quads.append(([self.P(q) for q in pts], tex, uvs, [0.0] * len(pts), self._rot(out, self._xf[-1][1])))

    def finish_obj(self, name, col):
        tb = T.TB()
        if self.lod < 2:
            rules = {k: self.soft[k][0] if k.startswith("~") else self.tex.get(k) for k in self.keys}
            GA.convert_faces(self, self.keys, tb, {k: v for k, v in rules.items() if v})
            for pts, (group, layer, *mat), uvs, w, o in self.quads:
                sl = T.slice_of(group, layer)
                tb.face(pts, "TEX_" + (mat[0] if mat else group), [T.enc(u, v, sl, q) for (u, v), q in zip(uvs, w)], out=o)
        ob = self.finish(name, col, [self.soft[k][1] if k.startswith("~") else k for k in self.keys])
        if tb.faces:
            ob = GA.join([ob, tb.finish(name + "_tex", col, smooth_angle=46)], name)
        return FO.attach(ob, self.fol) if self.fol else ob


def build(col, name, lod):
    d = DT(lod=lod, seed=zlib.crc32(name.encode()))
    ASSETS[name][0](d)
    return d.finish_obj(f"SM_{name}_LOD{lod}", col)


# ===================================================================== мелочь
def jug(d, c, s, key, band="Cream", spout=True, paint=None, yaw=0.0):
    """Кумган/кувшин: пузатое тело, горло, ручка, носик. s — высота. paint — роспись Rishtan медальонами спереди и сзади (0..3)."""
    x, y, z = c
    n = d.seg(12)
    prof = ((0.0, 0.165), (0.09, 0.235), (0.21, 0.275), (0.35, 0.272), (0.5, 0.2), (0.66, 0.1))
    painted = paint is not None and d.lod < 2
    if painted:
        cu, cv = 0.25 + 0.5 * (paint % 2), 0.25 + 0.5 * (paint // 2 % 2)
        nv = (5, 3)[d.lod]
        pick = prof if d.lod == 0 else (prof[0], prof[2], prof[3], prof[5])
        for half in (0, 1):
            def pos(a, b, h=half):
                q, (hy, r) = math.radians(yaw) + (h + a - 0.5) * math.pi, pick[round(b * nv)]
                return x + math.sin(q) * r * s, y + hy * s, z + math.cos(q) * r * s
            q0 = math.radians(yaw) + half * math.pi
            nu = (8, 4)[d.lod]
            for i in range(nu):                                              # наружу — своя сторона у каждой полосы
                for k in range(nv):
                    ab = [(i / nu, k / nv), ((i + 1) / nu, k / nv), ((i + 1) / nu, (k + 1) / nv), (i / nu, (k + 1) / nv)]
                    q = q0 + ((i + 0.5) / nu - 0.5) * math.pi
                    d.poly([Vector(pos(a, b)) for a, b in ab], ("Arch", "Rishtan"), [(cu + 0.236 * (2 * a - 1), cv + 0.236 * (2 * b - 1)) for a, b in ab],
                           Vector((math.sin(q), 0.0, math.cos(q))))
    for r0, r1, y0, y1 in ((0.17, 0.27, 0.0, 0.18), (0.27, 0.27, 0.18, 0.4), (0.27, 0.1, 0.4, 0.66), (0.1, 0.085, 0.66, 0.86), (0.085, 0.13, 0.86, 1.0)):
        if painted and y1 <= 0.66:
            continue
        d.tb((x, y + y0 * s, z), (x, y + y1 * s, z), r0 * s, n, key, r1=r1 * s, cap=y1 == 1.0 or y0 == 0.0)
    if d.lod == 0:
        if painted:
            d.tb((x, y + 0.645 * s, z), (x, y + 0.675 * s, z), 0.112 * s, n, "Gold")
        else:
            d.tb((x, y + 0.28 * s, z), (x, y + 0.33 * s, z), 0.278 * s, n, band)
        cq, sq = math.cos(math.radians(yaw)), math.sin(math.radians(yaw))
        side = lambda k: (x + k * s * cq, z - k * s * sq)
        pts = [(side(k)[0], y + h * s, side(k)[1]) for k, h in ((-0.1, 0.86), (-0.3, 0.8), (-0.34, 0.6), (-0.24, 0.42))]
        for a, b in zip(pts, pts[1:]):
            d.tb(a, b, 0.025 * s, 5, key)
        if spout:
            (xa, za), (xb, zb) = side(0.22), side(0.42)
            d.tb((xa, y + 0.42 * s, za), (xb, y + 0.78 * s, zb), 0.05 * s, 6, key, r1=0.025 * s)


def bowl(d, c, r, key, inner="Porcelain"):
    x, y, z = c
    d.tb((x, y, z), (x, y + r * 0.62, z), r * 0.42, d.seg(12), key, r1=r, cap=False)
    d.cyl_y((x, y + r * 0.5, z), r * 0.88, 0.003, d.seg(12), inner)


def lyagan_up(d, c, r, cell=0, lean=15.0):
    """Расписной ляган на ребре, лицом к +Z, откинут назад на lean градусов. cell — роспись из слоя Rishtan (0 гранаты, 1 гирих, 2 бодом, 3 солнце)."""
    x, y, z = c
    t = math.radians(lean)
    N, V = Vector((0, math.sin(t), math.cos(t))), Vector((0, math.cos(t), -math.sin(t)))
    o = Vector((x, y + r * math.cos(t), z))
    rim = ("Cobalt", "RishtanTurq", "Porcelain", "Cobalt")[cell % 4]
    n = (24, 12, 8)[d.lod]
    d.tb(o, o + N * (r * 0.17), r * 0.5, n, rim, r1=r, cap=False)
    if d.lod == 2:
        d.tb(o + N * (r * 0.16), o + N * (r * 0.17), r, n, rim)
        d.tb(o + N * (r * 0.17), o + N * (r * 0.19), r * 0.82, n, ("Porcelain", "Turquoise", "Cobalt", "Porcelain")[cell % 4])
        return
    cu, cv = 0.25 + 0.5 * (cell % 2), 0.25 + 0.5 * (cell // 2 % 2)
    ring = lambda k, h: [(o + Vector((math.cos(q), 0, 0)) * (k * r) + V * (k * r * math.sin(q)) + N * (h * r), (cu + 0.246 * k * math.cos(q), cv + 0.246 * k * math.sin(q)))
                         for q in (PI2 * i / n for i in range(n))]
    loops = [ring(1.0, 0.17), ring(0.95, 0.185), ring(0.80, 0.115)] if d.lod == 0 else [ring(1.0, 0.17)]      # борт, скат, дно
    for a, b in zip(loops, loops[1:]):
        for i in range(n):
            q = [a[i], a[(i + 1) % n], b[(i + 1) % n], b[i]]
            d.poly([p for p, _ in q], ("Arch", "Rishtan"), [uv for _, uv in q], N)
    d.poly([p for p, _ in loops[-1]], ("Arch", "Rishtan"), [uv for _, uv in loops[-1]], N)


def teapot(d, c, r, key, trim="Gold"):
    x, y, z = c
    d.sp((x, y + r, z), r, key, segs=d.seg(14), rings=(8, 5, 4)[d.lod], sc=(1, 0.9, 1), floor=y)
    if d.lod < 2:
        d.cyl_y((x, y + r * 1.82, z), r * 0.42, r * 0.2, 8, trim, r1=r * 0.2)
        d.tb((x + r * 0.8, y + r * 0.8, z), (x + r * 1.75, y + r * 1.65, z), r * 0.2, 6, key, r1=r * 0.11)
    if d.lod == 0:
        d.ring((x - r * 1.05, y + r, z), r * 0.5, r * 0.09, 8, key, sides=4, axis="z")


def stool(d, c, key="WoodMid", h=0.4):
    x, y, z = c
    d.cyl_y((x, y + h - 0.05, z), 0.2, 0.05, d.seg(12), key)
    for i in range(4):
        a = math.pi / 4 + i * math.pi / 2
        d.tb((x + 0.17 * math.cos(a), y, z + 0.17 * math.sin(a)), (x + 0.12 * math.cos(a), y + h - 0.05, z + 0.12 * math.sin(a)), 0.018, 5, "WoodDark")


# Ковёр: u — поперёк (кайма у обоих краёв), v — вдоль; один повтор рисунка вдоль = 0.57 ширины. Сюзане — цельное панно 0..1.
CARPET, KILIM = ("Cloth", "Carpet"), ("Wood", "Blanket")
CARPET_EDGE = 0.085                      # доля ширины, занятая каймой


def carpet(d, c, L_, W_, tex=CARPET, fb="Bordo", nu=6, nv=3, bump=0.0, fringe=True, reps=None):
    """Ковёр на земле: длина L_ по X, ширина W_ по Z. bump — высота мягких складок. c — центр низа."""
    x0, y0, z0 = c
    nu, nv = (nu, nv) if d.lod == 0 else (max(2, nu // 2), max(1, nv // 2))
    ph = d.r.uniform(0, 6)

    def pos(a, b):
        e = min(a, 1 - a, b, 1 - b) * 4                          # край прижат к земле
        y = 0.014 + bump * min(1.0, e) * (0.5 + 0.5 * math.sin(a * 11 + ph) * math.sin(b * 7 + ph * 1.7))
        return (x0 + (a - 0.5) * L_ + 0.012 * math.sin(b * 9 + ph), y0 + y, z0 + (b - 0.5) * W_ + 0.012 * math.sin(a * 13 + ph))
    if tex == CARPET:
        r = reps or max(1, round((L_ - 2 * CARPET_EDGE * W_) / (0.57 * W_)))
        k = CARPET_EDGE * W_ / L_                                # торцевая кайма — той же полосой рисунка, повёрнутой
        d.tgrid(nu, nv, lambda a, b: pos(k + a * (1 - 2 * k), b), tex, lambda a, b: (b, a * r), fb, (0, 1, 0))
        for s in (0, 1):
            d.tgrid(1, nv, lambda a, b: pos(a * k if s == 0 else 1 - a * k, b), tex, lambda a, b: (a * CARPET_EDGE, b * 1.75), fb, (0, 1, 0))
    elif tex[1].startswith("Suzani") or tex[0] == "Cloth2" and tex[1].startswith("Carpet"):                            # в слое полотно вытянуто 1:1.85 — длинная сторона по v
        d.tgrid(nu, nv, pos, tex, (lambda a, b: (b, a)) if L_ > W_ else (lambda a, b: (a, b)), fb, (0, 1, 0))
    else:
        d.tgrid(nu, nv, pos, tex, lambda a, b: (a * L_ / 0.9, b), fb, (0, 1, 0))
    d.bx((x0, y0 + 0.006, z0), (L_ - 0.02, 0.012, W_ - 0.02), fb)
    if fringe and d.lod == 0:
        n = int(W_ / 0.07)
        for i in range(n):
            for s in (-1, 1):
                z = z0 - W_ / 2 + (i + 0.5) * W_ / n
                d.bx((x0 + s * (L_ / 2 + 0.04), y0 + 0.006, z), (0.09, 0.006, 0.022), "Cream", yaw=d.r.uniform(-8, 8))


def carpet_wall(d, c, w, h, tex=CARPET, fb="Bordo", sag=0.02):
    """Вертикальный ковёр лицом +Z: лёгкие складки, изнанка, бахрома снизу."""
    x, y, z = c
    nu, nv = (6, 5) if d.lod == 0 else (3, 2)
    pos = lambda a, b: (x + (a - 0.5) * w, y + (b - 0.5) * h, z + sag * math.sin(a * 9.4 + 0.6) * (1.1 - b))
    if tex == CARPET:
        k, r = CARPET_EDGE * w / h, max(1, round((h - 2 * CARPET_EDGE * w) / (0.57 * w)))
        d.tgrid(nu, nv, lambda a, b: pos(a, k + b * (1 - 2 * k)), tex, lambda a, b: (a, b * r), fb, (0, 0, 1))
        for s in (0, 1):
            d.tgrid(nu, 1, lambda a, b: pos(a, b * k if s == 0 else 1 - b * k), tex, lambda a, b: (b * CARPET_EDGE, a * 1.75), fb, (0, 0, 1))
    else:
        d.tgrid(nu, nv, pos, tex, lambda a, b: (a, b), fb, (0, 0, 1))
    d.face([(x - w / 2, y - h / 2, z - 0.02), (x + w / 2, y - h / 2, z - 0.02), (x + w / 2, y + h / 2, z - 0.02), (x - w / 2, y + h / 2, z - 0.02)], d.k(fb), out=(0, 0, -1))
    if d.lod == 0:
        n = int(w / 0.06)
        for i in range(n):
            d.bx((x - w / 2 + (i + 0.5) * w / n, y - h / 2 - 0.04, z), (0.02, 0.09, 0.008), "Cream")


def carpet_roll(d, p0, p1, r, tex=CARPET, fb="Bordo", rep=2.0):
    """Свёрнутый ковёр: рисунок идёт вокруг рулона, на торцах — спираль."""
    p0, p1 = Vector(p0), Vector(p1)
    ax = (p1 - p0).normalized()
    side = ax.cross(Vector((0, 1, 0))).normalized()
    up = side.cross(ax)
    n = d.seg(14)
    for i in range(n):
        q = [PI2 * (i + t) / n for t in (0, 1)]
        rad = [side * math.cos(a) + up * math.sin(a) for a in q]
        d.tgrid(1, 1, lambda a, b: (p0 + (p1 - p0) * a) + (rad[0] * (1 - b) + rad[1] * b) * r, tex, lambda a, b: (a, (i + b) / n * rep), fb, (rad[0] + rad[1]))
    for e, o in ((p0, -ax), (p1, ax)):
        for k, key in ((1.0, fb), (0.72, "Cream"), (0.5, fb), (0.24, "Cream")):
            d.tb(e, e + o * (0.004 * (1.4 - k)), r * k, n, key)


def cushion(d, c, size, key):
    """Курпача: сложенное одеяло с округлыми боками. Рисунок огибает профиль без разрыва: полосы сходят с верха на бок."""
    x, y, z = c
    w, h, t = size
    e = min(h * 0.42, 0.045)
    prof = [(t / 2 - e, -h / 2), (t / 2, -h * 0.12), (t / 2, h * 0.12), (t / 2 - e, h / 2), (-t / 2 + e, h / 2), (-t / 2, h * 0.12), (-t / 2, -h * 0.12), (-t / 2 + e, -h / 2)]
    spec, fb = SOFT[key]
    ou, ov, acc = d.r.random(), d.r.random(), 0.0
    for (z0, y0), (z1, y1) in zip(prof, prof[1:]):
        ln = math.hypot(z1 - z0, y1 - y0)
        d.tgrid(1, 1, lambda a, b: (x + (a - 0.5) * w, y + y0 + (y1 - y0) * b, z + z0 + (z1 - z0) * b), (spec.group, spec.layer),
                lambda a, b: (ou + a * w / spec.tile[0], ov + (acc + b * ln) / spec.tile[1]), fb, (0, (y0 + y1) if abs(z1 - z0) > e else 0, z0 + z1))
        acc += ln
    k = d.k(fb)
    for sx in (-1, 1):
        d.face([(x + sx * w / 2, y + b, z + a) for a, b in prof], k, out=(sx, 0, 0))


def niche(d, x, y0, w, h, z, back, frame="Cream"):
    """Токча: стрельчатая ниша. Рама с аркой выступает от стены z на 6 см, внутри — расписная доска."""
    t, W, top = 0.06, w / 2 + 0.07, y0 + h + 0.08
    n = (6, 3)[min(d.lod, 1)]
    arc = two_center_arch(w / 2, w * 0.22, y0 + h * 0.58, n, 0.42 * h / math.sqrt((w * 0.72) ** 2 - (w * 0.22) ** 2))
    f, zf = d.k(frame), z + t
    d.face([(-w / 2 + x, y0, z + 0.004), (w / 2 + x, y0, z + 0.004), (w / 2 + x, y0 + h, z + 0.004), (-w / 2 + x, y0 + h, z + 0.004)], d.k(back), out=(0, 0, 1))
    for (u0, v0), (u1, v1) in zip(arc, arc[1:]):
        d.face([(x + u0, v0, zf), (x + u1, v1, zf), (x + u1, top, zf), (x + u0, top, zf)], f, out=(0, 0, 1))
        d.face([(x + u0, v0, z), (x + u1, v1, z), (x + u1, v1, zf), (x + u0, v0, zf)], f, out=(-(u0 + u1), -0.4, 0))
    for s in (-1, 1):
        d.face([(x + s * w / 2, y0, zf), (x + s * W, y0, zf), (x + s * W, top, zf), (x + s * w / 2, top, zf)], f, out=(0, 0, 1))
        d.face([(x + s * w / 2, y0, z), (x + s * w / 2, y0, zf), (x + s * w / 2, y0 + h * 0.58, zf), (x + s * w / 2, y0 + h * 0.58, z)], f, out=(-s, 0, 0))
        d.face([(x + s * W, y0, z), (x + s * W, y0, zf), (x + s * W, top, zf), (x + s * W, top, z)], f, out=(s, 0, 0))
    d.face([(x - W, top, z), (x + W, top, z), (x + W, top, zf), (x - W, top, zf)], f, out=(0, 1, 0))


# ===================================================================== канатоходцы
def rope_y(x):
    return ROPE_Y - SAG * (1.0 - (x / ROPE_X) ** 2)


def b_dorvoz_rig(d):
    """Дор: две пары скрещённых мачт с площадками, канат 17 м, наклонные канаты с флажками к кольям, ковёр."""
    lod = d.lod
    flags = ("ClothRed", "ClothYellow", "ClothBlue", "ClothWhite", "ClothGreen", "AdrasPink")
    bands = ("ClothRed", "ClothWhite", "MarketBlue", "ClothWhite")
    for sx in (-1, 1):
        X = sx * (ROPE_X + 0.35)
        for sz in (-1, 1):                                    # скрещённые мачты в поперечной плоскости
            foot, top = (X, 0.0, sz * 1.9), (X, ROPE_Y + 1.15, -sz * 0.5)
            m = (12, 6, 1)[lod]
            for i in range(m):
                t0, t1 = i / m, (i + 1) / m
                p = [tuple(a + (b - a) * t for a, b in zip(foot, top)) for t in (t0, t1)]
                d.tb(p[0], p[1], 0.1 - 0.035 * t0, (9, 6, 4)[lod], bands[i % 4] if i > 1 and lod < 2 else "WoodMid", r1=0.1 - 0.035 * t1, cap=i in (0, m - 1))
            d.tb((top[0], top[1], top[2]), (top[0], top[1] + 0.5, top[2] - sz * 0.05), 0.02, 4, "WoodDark")
            d.card([(top[0], top[1] + 0.5, top[2]), (top[0], top[1] + 0.18, top[2]), (top[0] - sx * 0.62, top[1] + 0.34, top[2] + 0.06)], flags[(sz + sx) % 6])
            if lod < 2:
                d.cyl_y((X, 0, sz * 1.9), 0.24, 0.1, 8, "Stone")
                d.tb((X, 0, -sz * 1.9), (X, 0.04, -sz * 1.9), 0.3, 8, "Soil", r1=0.2)
        P0 = X - sx * 0.29                                                    # площадка вынесена к канату: артист отдыхает и поворачивает на ней (x 8.1)
        d.bx((P0, ROPE_Y - 0.06, 0), (1.32, 0.07, 1.0), "WoodLight")
        d.bx((X, ROPE_Y - 0.13, 0), (0.12, 0.09, 1.7), "WoodDark")
        for zz in (-0.42, 0.42):                                             # подкосы под вынос
            d.beam((X - sx * 0.88, ROPE_Y - 0.1, zz), (X - sx * 0.03, ROPE_Y - 1.0, zz * 0.45), 0.05, 0.05, "WoodDark")
        if lod < 2:
            d.tb((X, 2.6, -1.12), (X, 2.6, 1.12), 0.05, 6, "WoodMid")          # распорка
            for zz in (-0.5, 0.5):
                d.bx((P0, ROPE_Y - 0.3, zz), (1.28, 0.38, 0.02), flags[int(zz > 0) + (sx > 0) * 2])   # полотнища под площадкой
        # верёвочная лестница
        lx = X + sx * 0.36
        for zz in (-0.2, 0.2):
            d.tb((lx, 0.02, zz), (lx, ROPE_Y - 0.05, zz), 0.012, 4, "Rope")
        for i in range((17, 9, 0)[lod]):
            y = 0.35 + i * 5.7 / ((17, 9, 1)[lod] - 1)
            d.tb((lx, y, -0.21), (lx, y, 0.21), 0.016, 5 if lod == 0 else 3, "WoodLight")
        # наклонный канат к колу и флажки на нём
        a, b = (X, ROPE_Y, 0.0), (sx * (ROPE_X + 6.2), 0.12, 0.0)
        d.tb(a, b, 0.022, 5 if lod == 0 else 3, "Rope")
        d.tb((b[0] - sx * 0.05, -0.0, 0), (b[0] + sx * 0.12, 0.5, 0), 0.05, 6, "WoodDark")
        for zz in (-1, 1):                                    # боковые оттяжки
            e = (X + sx * 1.4, 0.1, zz * 4.3)
            d.tb((X, ROPE_Y - 0.1, zz * 0.05), e, 0.014, 4 if lod == 0 else 3, "Rope")
            d.tb((e[0], 0, e[2]), (e[0] + sx * 0.05, 0.38, e[2] + zz * 0.05), 0.035, 5, "WoodDark")
        for i in range((13, 7, 4)[lod]):
            t = (i + 0.7) / (13.5, 7.5, 4.5)[lod]
            p = tuple(u + (v - u) * t for u, v in zip(a, b))
            w = (0.17, 0.3, 0.42)[lod]
            d.card([(p[0] - w, p[1] + w * (ROPE_Y / 5.85), 0), (p[0] + w, p[1] - w * (ROPE_Y / 5.85), 0), (p[0] - sx * 0.12, p[1] - 0.52, 0.05 * (i % 3 - 1))]
                   if sx > 0 else [(p[0] - w, p[1] - w * (ROPE_Y / 5.85), 0), (p[0] + w, p[1] + w * (ROPE_Y / 5.85), 0), (p[0] - sx * 0.12, p[1] - 0.52, 0.05 * (i % 3 - 1))], flags[i % 6])
    n = (16, 8, 2)[lod]                                      # рабочий канат с провисом
    for i in range(n):
        x0, x1 = -ROPE_X + 2 * ROPE_X * i / n, -ROPE_X + 2 * ROPE_X * (i + 1) / n
        d.tb((x0, rope_y(x0) - 0.025, 0), (x1, rope_y(x1) - 0.025, 0), 0.025, (6, 4, 3)[lod], "Rope", cap=False)
    # арена: ковёр с медальонами и круг из белёных камней
    carpet(d, (0, 0.0, 0), 6.4, 3.4, nu=12, nv=6, bump=0.012)
    if lod < 2:
        m = (44, 22)[lod]
        for i in range(m):
            a = PI2 * i / m
            x, z = 7.6 * math.cos(a), 5.0 * math.sin(a)
            d.sp((x, 0.04, z), 0.13, "Cream" if i % 2 else "ClothRed", segs=6, rings=4, sc=(1, 0.7, 1), floor=0.0)


def star8(d, c, r, key):
    """Плоская восьмиконечная звезда лицом +Z: два квадрата."""
    x, y, z = c
    for k in (0, 1):
        q = [(x + r * math.cos(PI2 * (i / 4 + k / 8 + 0.125)), y + r * math.sin(PI2 * (i / 4 + k / 8 + 0.125)), z + 0.002 * k) for i in range(4)]
        d.face(q, d.k(key), out=(0, 0, 1))


def b_show_backdrop(d):
    """Задник арены 10.3x4.8: пять сюзане в адрасной кайме на крашеных столбах, карниз с резьбой, вывеска, флажки.
    Лицо +Z; сзади — полосатый холст и подпорки."""
    lod = d.lod
    flags = ("ClothRed", "ClothYellow", "ClothBlue", "ClothGreen", "AdrasPink", "ClothWhite")
    bands = ("ClothRed", "ClothWhite", "MarketBlue", "ClothWhite")
    N, P = 5, 1.96                                                                     # полотен и шаг столбов: сюзане в слое вытянуто 1:1.85
    X = [(i - N / 2) * P for i in range(N + 1)]
    for i, x in enumerate(X):
        d.bx((x, 0.12, 0), (0.46, 0.24, 0.46), "Stone")
        m = (8, 4, 1)[lod]
        for k in range(m):
            d.tb((x, 0.24 + 3.2 * k / m, 0), (x, 0.24 + 3.2 * (k + 1) / m, 0), 0.085, d.seg(12), bands[(k + i) % 4] if lod < 2 else "WoodMid", cap=False)
        d.tb((x, 3.44, 0), (x, 3.62, 0), 0.075, d.seg(12), "WoodDark", r1=0.18)
        if lod < 2 and abs(x) > 2.4:                                                   # над средними столбами — вывеска
            d.sp((x, 4.0, 0), 0.12, "Gold", segs=d.seg(12), rings=(8, 5, 4)[lod])
        if i in (0, N):
            d.tb((x, 4.1, 0), (x, 4.95, 0), 0.016, 5, "WoodDark")
            d.card([(x, 4.93, 0), (x, 4.55, 0), (x + 0.62, 4.74, 0.05)], flags[i % 6])
        if abs(x) > 2.4:
            d.beam((x, 2.7, -0.08), (x, 0.05, -1.25), 0.08, 0.1, "WoodDark")            # подпорка
    W = N * P + 0.5
    d.bx((0, 3.71, 0), (W, 0.2, 0.26), "WoodDark")
    d.bx((0, 3.86, 0), (W + 0.24, 0.08, 0.42), "WoodMid")
    d.bx((0, 0.42, 0), (N * P, 0.1, 0.1), "WoodMid")
    if lod < 2:
        for q in (-1, 1):
            d.bx((0, 3.71, q * 0.134), (W - 0.06, 0.14, 0.014), "~carveS")
        for yy in (3.622, 3.798):
            d.bx((0, yy, 0), (W + 0.05, 0.022, 0.3), "Gold")
    # полотна: середина — сюзане целиком, по краю — кайма из адраса
    w, h, cy, e = P - 0.24, 3.0, 2.06, 0.13
    nu, nv = ((6, 8), (3, 4), (1, 1))[lod]
    kinds = {"A": ("SuzaniA", "Cream", "AdrasRed", "ClothRed"), "B": ("SuzaniB", "Bordo", "IkatA", "Turquoise"), "C": ("SuzaniC", "ClothWhite", "AdrasBlue", "Cobalt")}
    for i, (layer, fb, edge, efb) in enumerate(kinds[k] for k in "ABCBA"):
        cx = (i - (N - 1) / 2) * P

        def pos(a, b, cx=cx, i=i):
            return (cx + (a - 0.5) * w, cy + (b - 0.5) * h, 0.03 + 0.05 * math.sin(a * math.pi) * math.sin(b * math.pi) + 0.012 * math.sin(a * 19 + i * 2) * (1.15 - b))
        ka, kb = e / w, e / h
        d.tgrid(nu, nv, lambda a, b: pos(ka + a * (1 - 2 * ka), kb + b * (1 - 2 * kb)), ("Cloth", layer), lambda a, b: (a, b), fb, (0, 0, 1))
        for q in (0, 1):
            d.tgrid(1, nv, lambda a, b: pos(a * ka if q == 0 else 1 - a * ka, b), ("Cloth", edge), lambda a, b: (a * e / 0.6, b * h / 0.9), efb, (0, 0, 1))
            d.tgrid(nu, 1, lambda a, b: pos(ka + a * (1 - 2 * ka), b * kb if q == 0 else 1 - b * kb), ("Cloth", edge), lambda a, b: (b * e / 0.6, a * (w - 2 * e) / 0.9), efb, (0, 0, 1))
        if lod == 0:
            for k in range(6):                                                         # петли
                d.bx((cx + (k / 5 - 0.5) * (w - 0.12), 3.6, 0.03), (0.06, 0.12, 0.05), "Gold" if k % 2 else efb)
            for k in range(18):                                                        # бахрома
                d.bx((cx + (k + 0.5) / 18 * w - w / 2, 0.51, 0.03), (0.045, 0.11, 0.008), "Gold" if k % 2 else "Cream")
        for k in range((3, 3, 1)[lod]):                                                # изнанка: полосатый холст
            n = (3, 3, 1)[lod]
            x0, x1 = cx - w / 2 + w * k / n, cx - w / 2 + w * (k + 1) / n
            d.face([(x0, cy - h / 2, -0.03), (x1, cy - h / 2, -0.03), (x1, cy + h / 2, -0.03), (x0, cy + h / 2, -0.03)], d.k("~awnRed" if (k + i) % 2 else "~awnWhite"), out=(0, 0, -1))
    # вывеска на карнизе
    d.bx((0, 4.27, 0), (4.5, 0.76, 0.1), "WoodDark")
    d.bx((0, 4.27, 0.052), (4.34, 0.62, 0.02), "Turquoise")
    if lod < 2:
        d.bx((0, 4.27, 0.066), (4.1, 0.46, 0.012), "Cream")
        d.bx((0, 4.68, 0), (4.62, 0.05, 0.16), "Gold")
        for q in (-1, 1):
            star8(d, (q * 1.86, 4.27, 0.074), 0.16, "Gold")
            star8(d, (q * 1.86, 4.27, 0.078), 0.09, "ClothRed")
            for k in range((7, 4)[lod]):                                               # флажки от вывески к крайним столбам
                n = (7, 4)[lod]
                t0, t1 = (k + 0.12) / n, (k + 0.88) / n
                at = lambda t: (q * (2.3 + 2.55 * t), 4.62 + 0.26 * t - 0.45 * t * (1 - t), 0.0)
                a, b = at(t0), at(t1)
                d.card([a, b, ((a[0] + b[0]) / 2, (a[1] + b[1]) / 2 - 0.27, 0.02)] if q > 0 else [b, a, ((a[0] + b[0]) / 2, (a[1] + b[1]) / 2 - 0.27, 0.02)], flags[(k + (q > 0)) % 6])
        TX.put(d.face, "DORVOZLAR", (0, 4.27, 0.075), 0.27, 3.2, d.k("Bordo"))


def b_show_props(d):
    """Реквизит полвонов: сундук с тканями, гири-«тош», обруч, булавы, бухта каната."""
    lod = d.lod
    with d.at((0, 0, 0), 0.0):
        d.bx((0, 0.27, 0), (1.15, 0.46, 0.58), "WoodMid")
        d.bx((0, 0.03, 0), (1.2, 0.06, 0.63), "WoodDark")
        d.obox((0, 0.74, -0.33), ((0.575, 0, 0), (0, 0.27, -0.1), (0, 0.012, 0.03)), "WoodMid")          # откинутая крышка
        if lod < 2:
            d.bx((0, 0.27, 0.293), (1.03, 0.36, 0.016), "~carveS")
            for x in (-0.45, 0.0, 0.45):
                d.bx((x, 0.27, 0), (0.05, 0.475, 0.6), "Gold")
            for i, (x, key) in enumerate(((-0.33, "~q1"), (0.02, "~q4"), (0.36, "~q3"))):                  # ткани через край
                d.tgrid(3, 5, lambda a, b, x=x: (x + (a - 0.5) * 0.3, 0.505 + 0.07 * math.sin(min(1.0, b / 0.6) * math.pi) - max(0.0, b - 0.6) * 0.62,
                                                 -0.18 + min(b, 0.6) * 0.84 + max(0.0, b - 0.6) * 0.06 + 0.012 * math.sin(a * 9)),
                        ("Cloth", ("IkatB", "IkatA", "AdrasGreen")[i]), lambda a, b: (a * 0.5, b * 0.6), ("ClothRed", "Turquoise", "ClothGreen")[i], (0, 1, 0.4))
    for x, z, r, key in ((1.0, 0.25, 0.17, "CastIron"), (1.42, 0.05, 0.14, "ClothRed"), (1.32, 0.48, 0.12, "CastIron")):    # гири
        d.sp((x, r * 0.92, z), r, key, segs=d.seg(14), rings=(9, 6, 4)[lod], floor=0.0)
        if lod < 2:
            pts = [(x + r * 0.62 * math.cos(math.pi * k / 6), r * 1.6 + r * 0.72 * math.sin(math.pi * k / 6), z) for k in range(7)]
            for a, b in zip(pts, pts[1:]):
                d.tb(a, b, r * 0.15, 6, "CastIron")
            d.bx((x, r * 0.95, z + r * 0.97), (r * 0.7, r * 0.5, 0.012), "Cream")
    n = d.seg(20)                                                                      # обруч прислонён к сундуку
    c, R = Vector((-0.95, 0.47, 0.1)), 0.46
    for k in range(n):
        q = [PI2 * (k + t) / n for t in (0, 1)]
        a, b = [c + Vector((0.28 * math.sin(t) * R / 0.46 * 0.6, R * math.sin(t), R * math.cos(t))) for t in q]
        d.tb(a, b, 0.018, 5 if lod == 0 else 3, "Gold" if k // 2 % 2 else "ClothRed", cap=False)
    if lod < 2:
        for i, x in enumerate((-0.35, -0.12, 0.13)):                                   # булавы
            p0 = Vector((x, 0.0, 0.62 + 0.05 * i))
            u = Vector((0.25 - 0.2 * i, 0.03, 1)).normalized()
            q = p0 + Vector((0, 0.045, 0))
            d.tb(q, q + u * 0.2, 0.018, 7, "WoodLight", r1=0.016)
            d.tb(q + u * 0.2, q + u * 0.36, 0.016, 8, ("ClothRed", "ClothYellow", "MarketBlue")[i], r1=0.045)
            d.tb(q + u * 0.36, q + u * 0.46, 0.045, 8, "Cream", r1=0.03)
        for k in range(3):                                                             # бухта каната
            d.ring((1.75, 0.03 + 0.045 * k, 0.75), 0.26 - 0.012 * k, 0.026, 14, "Rope", sides=5, axis="y")


def b_show_hat(d):
    """Тюбетейка для монет на платке — зрители бросают деньги."""
    d.tgrid(4, 4, lambda a, b: ((a - 0.5) * 0.85, 0.012 + 0.012 * math.sin(a * 11) * math.sin(b * 8), (b - 0.5) * 0.85), ("Cloth", "IkatC"), lambda a, b: (a * 1.1, b * 1.1), "AdrasPurple", (0, 1, 0))
    n = d.seg(14)
    d.tb((0, 0.015, 0), (0, 0.12, 0), 0.075, n, "DoppiBlack", r1=0.1, cap=False)
    d.tb((0, 0.118, 0), (0, 0.02, 0), 0.094, n, "ClothRed", r1=0.07, cap=False)
    d.cyl_y((0, 0.07, 0), 0.085, 0.004, n, "Silver")
    if d.lod < 2:
        for i in range((22, 8)[d.lod]):
            a, r = d.r.uniform(0, PI2), 0.09 * d.r.uniform(0, 1) ** 0.5 if i < 13 else d.r.uniform(0.14, 0.38)
            y = 0.078 + 0.02 * d.r.uniform(0, 1) if i < 13 else 0.026
            d.cyl_y((r * math.cos(a), y, r * math.sin(a)), 0.02, 0.005, 8, "Gold" if i % 3 else "Silver")


def b_foot_light(d):
    """Рампа: низкий ящик со светом у задника, светит вверх и назад (−Z локально вперёд нельзя: лицо +Z)."""
    d.bx((0, 0.05, 0), (0.44, 0.1, 0.2), "CastIron")
    d.obox((0, 0.15, -0.02), ((0.22, 0, 0), (0, 0.07, -0.05), (0, 0.02, 0.028)), "TealDeep")
    d.face([(-0.19, 0.105, 0.045), (0.19, 0.105, 0.045), (0.19, 0.205, -0.025), (-0.19, 0.205, -0.025)], d.k("BulbGlow"), out=(0, 0.55, 0.8))


def b_dorvoz_pole(d):
    """Шест канатоходца 5.2 м вдоль X, pivot в середине; на концах кисти."""
    n = (18, 7)[d.lod]
    for i in range(n):
        x0, x1 = -2.6 + 5.2 * i / n, -2.6 + 5.2 * (i + 1) / n
        y = lambda x: -0.035 * x * x
        d.tb((x0, y(x0), 0), (x1, y(x1), 0), 0.021, 6 if d.lod == 0 else 4, ("ClothRed", "ClothWhite", "ClothBlue")[i % 3] if abs(x0 + x1) > 1.6 else "WoodLight", cap=i in (0, n - 1))
    for sx in (-1, 1):
        for k in range((7, 3)[d.lod]):
            a = PI2 * k / 7
            d.tb((sx * 2.6, -0.235, 0), (sx * 2.6 + 0.05 * math.cos(a), -0.62, 0.05 * math.sin(a)), 0.012, 4, ("ClothYellow", "ClothRed", "AdrasPink")[k % 3], r1=0.02)
        d.sp((sx * 2.6, -0.235, 0), 0.04, "Gold", segs=8, rings=5)


# ===================================================================== ряд ремесленников
BW, BD, BH = 6.0, 3.8, 2.75


def booth(d, sign, tile, cloth, wall="ClayWall", backs=("~ganch",) * 4):
    """Павильон мастера 6x3.8: глинобитная стена с нишами-токча и майоликовым фризом, резные колонны, балка, навес, вывеска."""
    lod = d.lod
    zb, zf = -BD / 2 + 0.12, BD / 2 - 0.15
    d.bx((0, 0.05, 0), (BW + 0.2, 0.1, BD + 0.2), "~pave")
    d.bx((0, 0.1 + BH / 2, zb), (BW, BH, 0.24), wall)
    if lod < 2:                                                # фриз под потолком и цветная черта над цоколем
        d.bx((0, 2.64, zb + 0.125), (BW - 0.4, 0.26, 0.03), "~majol")
        for yy in (2.49, 2.79):
            d.bx((0, yy, zb + 0.13), (BW - 0.4, 0.035, 0.05), "Cream")
    for sx in (-1, 1):
        d.bx((sx * (BW / 2 - 0.1), 0.1 + BH / 2, zb + 0.75), (0.2, BH, 1.5), wall)
        d.bx((sx * (BW / 2 - 0.1), 0.6, zb + 2.0), (0.2, 1.0, 1.1), wall)
        d.bx((sx * (BW / 2 - 0.1), 1.13, zb + 2.0), (0.26, 0.07, 1.16), "Cream")
        # резная колонна: каменная пята, «кузаги», ствол, капитель-чаша
        x = sx * (BW / 2 - 0.2)
        d.bx((x, 0.22, zf), (0.32, 0.24, 0.32), "Stone")
        n = d.seg(12)
        d.tb((x, 0.34, zf), (x, 0.52, zf), 0.075, n, "WoodDark", r1=0.14)
        d.tb((x, 0.52, zf), (x, 0.74, zf), 0.14, n, "WoodMid", r1=0.075)
        d.tb((x, 0.74, zf), (x, 2.45, zf), 0.085, n, "WoodMid", r1=0.065)
        d.tb((x, 2.45, zf), (x, 2.7, zf), 0.07, n, "WoodDark", r1=0.19)
        if lod == 0:
            for y in (0.8, 1.5, 2.3):
                d.tb((x, y, zf), (x, y + 0.05, zf), 0.1, n, "Gold" if y == 1.5 else "WoodLight")
            for k in range(10):
                a = PI2 * k / 10
                d.tb((x + 0.082 * math.cos(a), 0.9, zf + 0.082 * math.sin(a)), (x + 0.07 * math.cos(a), 2.25, zf + 0.07 * math.sin(a)), 0.012, 4, "WoodDark", cap=False)
    y = 2.8
    d.bx((0, y, zf), (BW + 0.3, 0.2, 0.22), "WoodDark")
    d.bx((0, 0.1 + BH, zb), (BW + 0.1, 0.12, 0.34), "Cream")
    if lod < 2:
        d.bx((0, y, zf + 0.112), (BW, 0.14, 0.014), "~carveS")   # резьба по балке, снизу и сверху — золочёные рейки
        for yy in (y - 0.085, y + 0.085):
            d.bx((0, yy, zf + 0.115), (BW + 0.1, 0.018, 0.024), "Gold")
        for i in range((9, 5)[lod]):                           # концы балок потолка
            x = -BW / 2 + 0.3 + i * (BW - 0.6) / ((9, 5)[lod] - 1)
            d.beam((x, y + 0.18, zb - 0.1), (x, y + 0.14, zf + 0.55), 0.09, 0.11, "WoodMid")
    # навес: настил, полотно в полоску, черепичная кромка
    d.obox((0, y + 0.29, 0.15), ((BW / 2 + 0.35, 0, 0), (0, 0.035, 0), (0, -0.03, BD / 2 + 0.5)), "~planks")
    d.obox((0, y + 0.36, 0.0), ((BW / 2 + 0.3, 0, 0), (0, 0.035, 0), (0, -0.03, BD / 2 + 0.3)), tile)
    k = (14, 7, 4)[lod]
    for i in range(k):                                         # маркиза с фестонами
        w = (BW + 0.6) / k
        x = -(BW + 0.6) / 2 + (i + 0.5) * w
        key = cloth if i % 2 else "~awnWhite"
        d.card([(x - w / 2, y + 0.3, zf + 0.72), (x + w / 2, y + 0.3, zf + 0.72), (x + w / 2, y - 0.05, zf + 1.1), (x - w / 2, y - 0.05, zf + 1.1)], key)
        if lod < 2:
            d.card([(x - w / 2, y - 0.05, zf + 1.1), (x + w / 2, y - 0.05, zf + 1.1), (x + w * 0.3, y - 0.24, zf + 1.11), (x - w * 0.3, y - 0.24, zf + 1.11)], key)
    # вывеска
    d.bx((0, y + 0.62, zf + 0.3), (2.7, 0.56, 0.08), "WoodDark")
    d.bx((0, y + 0.62, zf + 0.345), (2.56, 0.44, 0.02), tile)
    if lod == 0:
        d.bx((0, y + 0.62, zf + 0.358), (2.36, 0.32, 0.01), "Cream")
        TX.put(d.face, sign, (0, y + 0.62, zf + 0.366), 0.2, 2.1, d.k("DoppiBlack"))
    # ниши-токча в задней стене
    if lod < 2:
        for x, back in zip((-2.0, -0.75, 0.75, 2.0), backs):
            niche(d, x, 1.57, 0.72, 0.76, zb + 0.12, back)
            d.bx((x, 1.55, zb + 0.2), (0.86, 0.04, 0.2), "WoodMid")
    return zb, zf


def b_craft_smith(d):
    """Кузница: горн с углями и вытяжкой, мехи, наковальня на колоде, бочка, кетмени и подковы на стене."""
    lod = d.lod
    zb, zf = booth(d, "TEMIRCHI", "TealDeep", "~awnRed", "OchreWall", ("WoodDark", "WoodDark", "~ganch", "~ganch"))
    # горн
    x, z = 1.75, -0.95
    d.bx((x, 0.5, z), (1.5, 0.8, 1.0), "SunBrick")
    d.bx((x, 0.92, z), (1.6, 0.08, 1.1), "Stone")
    d.bx((x, 0.975, z), (1.0, 0.05, 0.66), "SootDark")
    if lod < 2:
        for i in range((26, 9)[lod]):
            a = d.r.uniform(0, PI2)
            r = d.r.uniform(0, 1) ** 0.6
            d.bl((x + 0.42 * r * math.cos(a), 1.01 + 0.05 * (1 - r), z + 0.27 * r * math.sin(a)), d.r.uniform(0.04, 0.075), "Ember" if r < 0.62 else "SootDark" if i % 2 else "Carrot", sub=0, jit=0.25)
        d.bx((x, 0.42, z + 0.505), (0.5, 0.4, 0.012), "SootDark")
    d.obox((x, 2.05, z - 0.12), ((0.7, 0, 0), (0, 0.04, 0), (0, 0, 0.42)), "CastIron")
    d.tb((x, 2.05, z - 0.12), (x, 2.75, z - 0.12), 0.62, 4 if lod else 8, "CastIron", r1=0.2)
    d.tb((x, 2.7, z - 0.12), (x, 4.1, z - 0.12), 0.19, d.seg(10), "SootDark", r1=0.17)
    d.cyl_y((x, 4.1, z - 0.12), 0.26, 0.09, d.seg(10), "CastIron", r1=0.05)
    # мехи
    bx = 0.45
    for i in range((6, 3, 1)[lod]):
        t = i / 6
        d.bx((bx, 0.62 + t * 0.5, z - 0.1), (0.62, 0.06, 0.5) if i % 2 == 0 else (0.52, 0.06, 0.42), "Leather" if i % 2 else "WoodDark")
    d.bx((bx, 0.3, z - 0.1), (0.5, 0.55, 0.4), "WoodMid")
    d.tb((bx + 0.3, 0.7, z), (x - 0.7, 0.86, z), 0.05, 6, "CastIron", r1=0.035)
    d.beam((bx, 1.18, z - 0.1), (bx - 0.75, 1.42, z + 0.1), 0.04, 0.05, "WoodLight")
    # наковальня на колоде
    ax, az = 0.0, 1.0
    d.cyl_y((ax, 0.1, az), 0.29, 0.44, d.seg(12), "WoodMid", r1=0.26)
    if lod == 0:
        d.tb((ax, 0.42, az), (ax, 0.47, az), 0.285, 12, "CastIron")
    d.bx((ax, 0.58, az), (0.36, 0.08, 0.24), "CastIron")
    d.bx((ax, 0.66, az), (0.2, 0.1, 0.15), "CastIron")
    d.bx((ax, 0.75, az), (0.46, 0.1, 0.17), "Metal")
    d.tb((ax + 0.23, 0.76, az), (ax + 0.5, 0.78, az), 0.075, d.seg(8), "Metal", r1=0.012)
    d.bx((ax - 0.02, 0.812, az), (0.3, 0.022, 0.04), "Ember")                            # раскалённая полоса
    d.bx((ax - 0.27, 0.812, az), (0.2, 0.02, 0.036), "SootDark")                         # остывший хвост
    if lod < 2:                                                                          # клещи: их держит левая рука кузнеца
        for s in (-1, 1):
            d.tb((ax - 0.34, 0.812 + s * 0.016, az - 0.01), (ax - 0.345, 0.85 + s * 0.012, az - 0.14), 0.011, 5, "CastIron")
            d.tb((ax - 0.345, 0.85 - s * 0.012, az - 0.14), (ax - 0.335 + s * 0.018, 0.965, az - 0.32), 0.010, 5, "CastIron")
    # бочка с водой
    d.tb((-1.05, 0.1, 0.3), (-1.05, 0.42, 0.3), 0.24, d.seg(12), "WoodMid", r1=0.29)
    d.tb((-1.05, 0.42, 0.3), (-1.05, 0.76, 0.3), 0.29, d.seg(12), "WoodMid", r1=0.24)
    if lod < 2:
        for y in (0.2, 0.62):
            d.tb((-1.05, y, 0.3), (-1.05, y + 0.05, 0.3), 0.285, d.seg(12), "CastIron")
        d.cyl_y((-1.05, 0.72, 0.3), 0.225, 0.045, d.seg(12), "AryqWater")
    # верстак с готовым: кетмени, ножи, казан
    d.bx((-2.15, 0.82, 0.35), (1.05, 0.07, 1.9), "WoodLight")
    for zz in (-0.5, 1.2):
        d.bx((-2.15, 0.45, zz), (0.95, 0.7, 0.08), "WoodDark")
    if lod < 2:
        for i in range((6, 3)[lod]):
            zz = -0.4 + i * 0.28
            d.bx((-2.2, 0.87, zz), (0.36, 0.014, 0.045), "Silver")
            d.bx((-1.95, 0.875, zz), (0.16, 0.026, 0.035), "WoodDark" if i % 2 else "Bordo")
        d.tb((-2.2, 0.86, 1.05), (-2.2, 1.0, 1.05), 0.12, d.seg(12), "CastIron", r1=0.24)
        for i in range((5, 3)[lod]):                           # кетмени у стены
            xx = -1.5 + i * 0.26
            d.tb((xx, 0.1, zb + 0.55), (xx + 0.03, 1.5, zb + 0.17), 0.018, 5, "WoodLight")
            d.cyl_y((xx + 0.02, 0.98, zb + 0.32), 0.1, 0.02, 8, "Metal", r1=0.1)
        for i in range((8, 4)[lod]):                           # подковы в нишах
            xx = -2.25 + (i % 4) * 0.17 if i < 4 else -0.98 + (i % 4) * 0.17
            for a0 in range(5 if lod == 0 else 3):
                a, b = math.pi * (0.1 + a0 * 0.2), math.pi * (0.1 + (a0 + 1) * 0.2)
                d.tb((xx + 0.065 * math.cos(a), 1.98 - 0.07 * math.sin(a), zb + 0.16), (xx + 0.065 * math.cos(b), 1.98 - 0.07 * math.sin(b), zb + 0.16), 0.013, 4, "Metal")


def b_craft_potter(d):
    """Гончарня: полки с ляганами и кувшинами, станок с ножным кругом (сам круг — Potter_Wheel), сырые горшки на доске."""
    lod = d.lod
    zb, zf = booth(d, "KULOL", "Cobalt", "~awnBlue", "MilkWall", ("TealDeep",) * 4)
    for k, y in enumerate((0.55, 1.15)):
        d.bx((0, y, zb + 0.36), (5.3, 0.05, 0.46), "WoodLight")
        for x in (-2.6, -0.9, 0.9, 2.6):
            d.bx((x, y - 0.28, zb + 0.36), (0.06, 0.52, 0.4), "WoodDark")
        n = (11, 7, 4)[lod]
        for i in range(n):
            x = -2.4 + i * 4.8 / (n - 1)
            if (i + k) % 3 == 2:
                cell = (0, 2, 1)[(i // 3 + k) % 3]
                jug(d, (x, y + 0.025, zb + 0.38), 0.42, ("Cobalt", "RishtanTurq", "Porcelain")[cell], paint=cell)
            else:
                lyagan_up(d, (x, y + 0.025, zb + 0.3), 0.22, (i + 2 * k) % 4)
    for i, x in enumerate((-2.0, -0.75, 0.75, 2.0)):                         # большие блюда в нишах и на простенках
        lyagan_up(d, (x, 1.59, zb + 0.16), 0.31, (0, 3, 1, 2)[i], 8.0)
    if lod < 2:
        for x, y, r, cell in ((0.0, 1.62, 0.33, 0), (-1.375, 1.72, 0.2, 1), (1.375, 1.72, 0.2, 3)):
            lyagan_up(d, (x, y, zb + 0.125), r, cell, 4.0)
    # станок
    for x in (-0.48, 0.48):
        d.bx((x, 0.36, 1.0), (0.08, 0.52, 0.8), "WoodDark")
    d.bx((0, 0.6, 1.28), (1.05, 0.05, 0.22), "WoodMid")
    d.bx((0.42, 0.62, 0.98), (0.22, 0.05, 0.75), "WoodMid")
    d.tb((0, 0.1, 1.0), (0, 0.66, 1.0), 0.035, 8, "CastIron")
    d.tb((0, 0.18, 1.0), (0, 0.25, 1.0), 0.4, d.seg(18), "WoodMid")
    bowl(d, (0.42, 0.65, 0.78), 0.09, "Terracotta", "AryqWater")
    stool(d, (0, 0.1, 0.38), h=0.36)
    # доска сырых горшков и готовые у входа
    d.bx((-1.75, 0.42, 0.75), (1.3, 0.05, 0.5), "WoodLight")
    for x in (-2.25, -1.25):
        d.bx((x, 0.25, 0.75), (0.06, 0.32, 0.42), "WoodDark")
    for i in range((6, 4, 2)[lod]):
        x, z = -2.2 + (i % 3) * 0.44, 0.63 + (i // 3) * 0.26
        key, n = "Clay" if i % 2 else "ClayDark", (14, 9, 6)[lod]
        prof = ((0, 0.07), (0.05, 0.102), (0.11, 0.118), (0.165, 0.104), (0.205, 0.076), (0.225, 0.088)) if lod == 0 else ((0, 0.07), (0.11, 0.118), (0.215, 0.08))
        for (y0, r0), (y1, r1) in zip(prof, prof[1:]):
            d.tb((x, 0.445 + y0, z), (x, 0.445 + y1, z), r0, n, key, r1=r1, cap=False)
        d.cyl_y((x, 0.445 + prof[-1][0] - 0.03, z), prof[-2][1], 0.004, n, "SootDark")                              # тёмное нутро
    for i, (x, z, s, key, cell, yaw) in enumerate(((1.6, 1.25, 0.72, "Cobalt", 0, -20), (2.15, 1.05, 0.9, "RishtanTurq", 1, 12), (2.3, 1.55, 0.55, "Terracotta", None, 30),
                                                   (1.75, 0.65, 0.6, "Clay", None, 0), (-2.5, 1.5, 0.66, "Porcelain", 2, 15))):
        if lod == 2 and i in (2, 3):
            continue
        jug(d, (x, 0.1, z), s, key, "Cream", spout=i % 2 == 0, paint=cell, yaw=yaw)


def b_potter_wheel(d):
    """Крутящийся диск с сырым горшком; pivot — центр диска, ось Y."""
    n = d.seg(20)
    d.cyl_y((0, 0, 0), 0.2, 0.03, n, "WoodLight")
    prof = ((0.0, 0.085), (0.05, 0.13), (0.12, 0.15), (0.19, 0.115), (0.235, 0.085), (0.27, 0.105))
    for (y0, r0), (y1, r1) in zip(prof, prof[1:]):
        d.tb((0, 0.03 + y0, 0), (0, 0.03 + y1, 0), r0, n, "ClayDark", r1=r1, cap=False)
    d.cyl_y((0, 0.27, 0), 0.075, 0.004, n, "SootDark")
    if d.lod == 0:
        for y in (0.09, 0.15, 0.21):
            d.tb((0.0, 0.03 + y, 0), (0.0, 0.036 + y, 0), 0.152 - abs(y - 0.12) * 0.35, n, "Clay")
        d.bl((0.15, 0.04, 0.05), 0.03, "ClayDark", sub=0)


def carved_panel(d, c, w, h, frame="WoodMid", rows=2, key="~carve"):
    """Резная створка лицом +Z: рама, поперечины, поля с резьбой; на LOD0 — выпуклые розетки в центре полей."""
    x, y, z = c
    d.bx((x, y, z), (w - 0.02, h - 0.02, 0.04), key)
    if d.lod == 2:
        return
    r = 0.075
    for s_ in (-1, 1):
        d.bx((x + s_ * (w - r) / 2, y, z + 0.008), (r, h, 0.056), frame)
    for i in range(rows + 1):
        d.bx((x, y - h / 2 + r / 2 + i * (h - r) / rows, z + 0.007), (w - 0.02, r, 0.054), frame)
    if d.lod == 0:
        for i in range(rows):
            cy = y - h / 2 + r / 2 + (i + 0.5) * (h - r) / rows
            for rr, t, k in ((0.13, 0.03, frame), (0.095, 0.04, "WoodLight"), (0.045, 0.05, frame)):
                d.tb((x, cy, z + 0.01), (x, cy, z + 0.01 + t), rr * min(1, w / 0.8), 8 if rr > 0.05 else 10, k)


def b_craft_carver(d):
    """Резчик по дереву: верстак с панелью в работе, готовые двери и колонны, сундук, стружка, стамески."""
    lod = d.lod
    zb, zf = booth(d, "O'YMAKOR", "TileGreen", "~awnGreen", "ClayWall", ("~ganch", "WoodDark", "~ganch", "~ganch"))
    d.bx((0, 0.78, 1.0), (1.9, 0.09, 0.72), "WoodLight")
    for x in (-0.8, 0.8):
        for z in (0.75, 1.25):
            d.bx((x, 0.42, z), (0.1, 0.65, 0.1), "WoodDark")
    if lod < 2:
        d.bx((0, 0.32, 1.0), (1.6, 0.04, 0.5), "WoodMid")
        d.bx((0, 0.85, 0.98), (1.0, 0.05, 0.5), "~carveS")            # панель на верстаке: резьба ещё в раме
        for sx in (-1, 1):
            d.bx((sx * 0.47, 0.862, 0.98), (0.06, 0.05, 0.5), "WoodMid")
            d.bx((0, 0.862, 0.98 + sx * 0.22), (1.0, 0.05, 0.06), "WoodMid")
        for i in range((6, 3)[lod]):
            d.tb((0.62 + i * 0.05, 0.84, 0.9), (0.64 + i * 0.05, 0.85, 1.16), 0.011, 5, "Honey" if i % 2 else "Bordo")
            d.bx((0.65 + i * 0.05, 0.85, 1.2), (0.018, 0.006, 0.1), "Silver")
    for i, x in enumerate((-2.3, -1.42)):                              # створки дверей у стены
        carved_panel(d, (x, 1.05, zb + 0.3), 0.84, 1.9, "WoodMid", 3)
    carved_panel(d, (1.15, 0.85, zb + 0.32), 1.1, 1.5, "WoodLight", 2)
    for i, x in enumerate((2.05, 2.42)):                              # колонны
        n = d.seg(10)
        for y0, y1, r0, r1 in ((0.1, 0.3, 0.13, 0.13), (0.3, 0.5, 0.07, 0.13), (0.5, 0.72, 0.13, 0.07), (0.72, 2.2, 0.08, 0.06), (2.2, 2.4, 0.06, 0.15)):
            d.tb((x, y0, zb + 0.45 + i * 0.3), (x, y1, zb + 0.45 + i * 0.3), r0, n, "WoodMid" if i else "WoodLight", r1=r1)
    # сундук и шкатулки
    d.bx((-1.9, 0.42, 0.85), (1.1, 0.6, 0.6), "WoodMid")
    d.bx((-1.9, 0.77, 0.85), (1.16, 0.1, 0.66), "WoodDark")
    if lod < 2:
        for x in (-2.3, -1.9, -1.5):
            d.bx((x, 0.42, 1.158), (0.3, 0.46, 0.016), "~carveS")
            for s_ in (-1, 1):                                         # рамка филёнки
                d.bx((x + s_ * 0.15, 0.42, 1.165), (0.022, 0.48, 0.022), "WoodDark")
                d.bx((x, 0.42 + s_ * 0.235, 1.165), (0.32, 0.022, 0.022), "WoodDark")
        d.bx((-2.1, 0.87, 0.85), (0.3, 0.1, 0.2), "Bordo")
        d.bx((-1.7, 0.89, 0.8), (0.24, 0.14, 0.18), "WoodLight")
        for i in range((34, 10)[lod]):                                 # стружка
            a, r = d.r.uniform(0, PI2), d.r.uniform(0.2, 1.1)
            p = (0.1 + r * math.cos(a), 0.115, 1.15 + r * 0.55 * math.sin(a))
            q, rr = d.r.uniform(0, PI2), d.r.uniform(0.014, 0.026)       # завиток: лента, скрученная на 3/4 оборота
            u = Vector((math.cos(q), 0, math.sin(q)))
            w = Vector((-u.z, 0, u.x)) * d.r.uniform(0.008, 0.014)
            pt = [Vector((p[0], 0.102 + rr, p[2])) + (u * math.sin(g) - Vector((0, math.cos(g), 0))) * rr for g in (0.0, 1.2, 2.4, 3.6, 4.7)]
            for g0, g1 in zip(pt, pt[1:]):
                d.card([g0 - w, g0 + w, g1 + w, g1 - w], "WoodLight" if i % 3 else "Honey", th=0.001)
        for i in range((7, 3)[lod]):                                   # инструмент в нишах
            d.bx((-0.98 + i * 0.075, 1.98, zb + 0.16), (0.022, 0.32, 0.02), "Silver" if i % 2 else "WoodDark")
            d.bx((-0.98 + i * 0.075, 1.8, zb + 0.165), (0.034, 0.14, 0.034), "Honey")


def b_beshik(d):
    """Бешик — расписная колыбель на полозьях, накрытая адрасом. Длинная ось X, качается вокруг неё; pivot — у пола."""
    lod = d.lod
    ring = ("ClothRed", "ClothYellow", "ClothGreen", "ClothBlue")
    for sx in (-1, 1):
        X = sx * 0.5
        m = (7, 4)[min(lod, 1)]
        for i in range(m):                                             # полоз-дуга
            a, b = -0.55 + 1.1 * i / m, -0.55 + 1.1 * (i + 1) / m
            d.tb((X, 0.62 - 0.6 * math.cos(a), 0.6 * math.sin(a)), (X, 0.62 - 0.6 * math.cos(b), 0.6 * math.sin(b)), 0.022, 5, "ClothRed")
        for i in range(m + 1):                                         # дуга-спинка
            if i == m:
                break
            a, b = math.pi * i / m, math.pi * (i + 1) / m
            d.tb((X, 0.32 + 0.44 * math.sin(a), 0.26 * math.cos(a)), (X, 0.32 + 0.44 * math.sin(b), 0.26 * math.cos(b)), 0.026, 6 if lod == 0 else 4, ring[i % 4])
        for sz in (-1, 1):
            d.tb((X, 0.08, sz * 0.25), (X, 0.34, sz * 0.26), 0.026, 6 if lod == 0 else 4, "ClothYellow")
        if lod == 0:
            for k in range(-2, 3):
                d.tb((X, 0.3, k * 0.09), (X, 0.68 - abs(k) * 0.05, k * 0.09), 0.012, 5, ring[(k + 2) % 4])
    n = (9, 4)[min(lod, 1)]
    for i in range(n):                                                 # точёная ручка сверху
        x0, x1 = -0.62 + 1.24 * i / n, -0.62 + 1.24 * (i + 1) / n
        d.tb((x0, 0.77, 0), (x1, 0.77, 0), 0.024 if i % 2 else 0.032, 7 if lod == 0 else 4, ring[i % 4])
    for sx in (-1, 1):
        d.sp((sx * 0.64, 0.77, 0), 0.045, "Gold", segs=8, rings=5)
    for sz in (-1, 1):
        d.tb((-0.5, 0.33, sz * 0.26), (0.5, 0.33, sz * 0.26), 0.022, 5, "ClothRed")
    d.bx((0, 0.3, 0), (0.98, 0.09, 0.46), "ClothWhite")
    d.bx((0, 0.37, 0), (0.7, 0.06, 0.4), "AdrasPink")
    k, m = (10, 4) if lod == 0 else (4, 2)                             # полог из адраса мягкими складками
    for sz in (-1, 1):
        for inner in (0, 1):
            def pos(a, b, o=inner * 0.006):
                z = (0.02 + 0.36 * b ** 0.8 + 0.022 * b * math.sin(a * 25)) - o
                return (-0.3 + 0.78 * a, 0.805 - 0.57 * b - o * 0.5, sz * z)
            d.tgrid(k, m, pos, ("Cloth", "AdrasPink"), lambda a, b: (a * 0.78 / 0.6, b * 0.7), "AdrasPink", (0, 0.5 * (1 - 2 * inner), sz * (1 - 2 * inner)))


def b_craft_beshik(d):
    """Лавка бешиков: расписные колыбели на полке, погремушки, курпачи стопками, отрезы адраса."""
    lod = d.lod
    zb, zf = booth(d, "BESHIKLAR", "Turquoise", "~awnPink", "MilkWall", ("WoodDark",) * 4)
    d.bx((0, 0.7, zb + 0.55), (5.3, 0.06, 0.95), "WoodLight")
    for x in (-2.6, -0.9, 0.9, 2.6):
        d.bx((x, 0.4, zb + 0.55), (0.08, 0.6, 0.85), "WoodDark")
    for x in (-1.75, 0.0, 1.75):
        with d.at((x, 0.73, zb + 0.6)):
            b_beshik(d)
    # курпачи под полкой
    keys = tuple(f"~q{i}" for i in range(7))
    fold = ("~q0", "~q2", "~q5", "~q7", "~q3", "~q2", "~q8")              # на узких боках стопки ромбы иката рябят — только полосы и стёжка
    for s, x in enumerate((-1.75, 0.0, 1.75)):
        for i in range((5, 3, 1)[lod]):
            cushion(d, (x + 0.02 * (i % 2), 0.16 + i * 0.1 * 5 / (5, 3, 1)[lod] * 0.98, zb + 0.6), (1.2, 0.098 * 5 / (5, 3, 1)[lod], 0.7), fold[(i * 2 + s) % 7])
    if lod < 2:
        for i, x in enumerate((-2.0, -0.75, 0.75, 2.0)):               # отрезы ткани в нишах
            for j in range((4, 2)[lod]):
                d.card([(x - 0.3 + j * 0.16, 2.28, zb + 0.17), (x - 0.16 + j * 0.16, 2.28, zb + 0.17), (x - 0.16 + j * 0.16, 1.62, zb + 0.2), (x - 0.3 + j * 0.16, 1.62, zb + 0.2)], keys[(i + j) % 7])
        # стойка с погремушками и низкий стол красок
        d.bx((-1.9, 0.5, 1.0), (1.0, 0.05, 0.6), "WoodMid")
        for x in (-2.3, -1.5):
            d.bx((x, 0.3, 1.0), (0.06, 0.4, 0.5), "WoodDark")
        for i in range(6):
            d.cyl_y((-2.25 + i * 0.14, 0.525, 0.85), 0.045, 0.08, 8, "Porcelain")
            d.cyl_y((-2.25 + i * 0.14, 0.6, 0.85), 0.038, 0.006, 8, ("ClothRed", "ClothYellow", "ClothBlue", "ClothGreen", "AdrasPink", "ClothWhite")[i])
        for i in range((5, 3)[lod]):
            x = -2.2 + i * 0.16
            d.tb((x, 0.53, 1.12), (x, 0.65, 1.12), 0.012, 5, "ClothYellow")
            d.sp((x, 0.69, 1.12), 0.045, ("ClothRed", "ClothBlue", "ClothGreen")[i % 3], segs=8, rings=5)
    stool(d, (0.05, 0.1, 0.62), h=0.36)


def b_smith_hammer(d):
    """Молот кузнеца: pivot — хват, рукоять по +Z, боёк на конце."""
    d.tb((0, 0, -0.1), (0, 0, 0.3), 0.016, 7, "WoodLight", r1=0.014)
    d.bx((0, 0, 0.32), (0.07, 0.17, 0.075), "CastIron")
    d.bx((0, -0.09, 0.32), (0.06, 0.02, 0.065), "Silver")


def b_carver_mallet(d):
    """Киянка резчика: pivot — хват, рукоять по +Z."""
    d.tb((0, 0, -0.08), (0, 0, 0.2), 0.015, 7, "WoodLight")
    d.tb((0, -0.09, 0.23), (0, 0.09, 0.23), 0.05, 10, "WoodMid", r1=0.055)


# ===================================================================== блошиный рынок
SPREADS = {"suzani": (("Cloth2", "SuzaniPalak"), "Bordo"), "cream": (("Cloth2", "SuzaniBukhara"), "Cream"), "blue": (("Cloth2", "SuzaniAnor"), "CobaltMaj"),
           "carpet": (CARPET, "Bordo"), "quilt": (("Wood", "Kurpacha"), "AdrasPurple"), "sack": (("Wood", "Burlap"), "Burlap")}


def cloth(d, W, Z, kind):
    """Подстилка под товар: ковёр, сюзане, курпача или мешковина — с узором и мягкими складками."""
    tex, fb = SPREADS[kind]
    if kind in ("quilt", "sack"):
        r = 0.62 if kind == "quilt" else 0.5
        ph = d.r.uniform(0, 6)
        nu, nv = ((8, 5), (4, 2), (1, 1))[d.lod]
        pos = lambda a, b: ((a - 0.5) * W + 0.02 * math.sin(b * 8 + ph), 0.014 + 0.012 * min(1.0, min(a, 1 - a, b, 1 - b) * 5) * (0.5 + 0.5 * math.sin(a * 12 + ph) * math.sin(b * 8)),
                            (b - 0.5) * Z + 0.02 * math.sin(a * 11 + ph))
        d.tgrid(nu, nv, pos, tex, lambda a, b: (a * W / r, b * Z / r), fb, (0, 1, 0))
        d.bx((0, 0.006, 0), (W - 0.05, 0.012, Z - 0.05), fb)
    else:
        carpet(d, (0, 0, 0), W, Z, tex, fb, nu=8, nv=5, bump=0.01, fringe=kind == "carpet")


def samovar(d, c, s, key="Gold", trim="Copper"):
    x, y, z = c
    n = d.seg(14)
    d.bx((x, y + 0.03 * s, z), (0.3 * s, 0.05 * s, 0.3 * s), key)
    for y0, y1, r0, r1, k in ((0.055, 0.16, 0.09, 0.055, trim), (0.16, 0.24, 0.07, 0.17, key), (0.24, 0.55, 0.17, 0.2, key), (0.55, 0.62, 0.21, 0.19, trim), (0.62, 0.68, 0.19, 0.08, key), (0.68, 0.78, 0.07, 0.09, key)):
        d.tb((x, y + y0 * s, z), (x, y + y1 * s, z), r0 * s, n, k, r1=r1 * s)
    if d.lod < 2:
        d.tb((x, y + 0.3 * s, z + 0.17 * s), (x, y + 0.3 * s, z + 0.3 * s), 0.022 * s, 6, trim)
        d.tb((x, y + 0.3 * s, z + 0.27 * s), (x, y + 0.24 * s, z + 0.28 * s), 0.018 * s, 6, trim)
        d.bx((x, y + 0.36 * s, z + 0.24 * s), (0.08 * s, 0.03 * s, 0.015 * s), trim)
        for sx in (-1, 1):
            d.tb((x + sx * 0.19 * s, y + 0.45 * s, z), (x + sx * 0.29 * s, y + 0.5 * s, z), 0.016 * s, 5, key)
            d.tb((x + sx * 0.28 * s, y + 0.5 * s, z - 0.06 * s), (x + sx * 0.28 * s, y + 0.5 * s, z + 0.06 * s), 0.026 * s, 6, "WoodDark")
    teapot(d, (x, y + 0.78 * s, z), 0.075 * s, "Porcelain", "Bordo")


def radio(d, c, w, yaw=0.0, wood="WoodMid"):
    with d.at(c, yaw):
        h, t = w * 0.62, w * 0.42
        d.bx((0, h / 2, 0), (w, h, t), wood)
        d.bx((-w * 0.12, h * 0.56, t / 2 + 0.004), (w * 0.62, h * 0.62, 0.01), "Burlap")
        d.bx((w * 0.35, h * 0.62, t / 2 + 0.004), (w * 0.2, h * 0.4, 0.012), "BulbAmber")
        if d.lod == 0:
            for i in range(6):
                d.bx((-w * 0.4 + i * w * 0.112, h * 0.56, t / 2 + 0.012), (0.008, h * 0.6, 0.008), "Gold")
            for x in (-w * 0.36, w * 0.28, w * 0.42):
                d.tb((x, h * 0.15, t / 2), (x, h * 0.15, t / 2 + 0.03), 0.026, 10, "Cream")


def b_flea_samovar(d):
    """Посуда: самовары, чайники, пиалы стопками, поднос, медные кувшины."""
    cloth(d, 3.0, 1.9, "suzani")
    y = 0.03
    samovar(d, (-1.0, y, -0.45), 1.0)
    samovar(d, (-0.35, y, -0.5), 0.8, "Copper", "Gold")
    samovar(d, (0.25, y, -0.45), 0.62, "Silver", "Metal")
    jug(d, (0.85, y, -0.5), 0.5, "Copper", "Gold")
    jug(d, (1.2, y, -0.35), 0.38, "Gold", "Copper")
    d.cyl_y((-0.75, y, 0.35), 0.3, 0.02, d.seg(20), "Copper", r1=0.32)
    d.cyl_y((-0.75, y + 0.02, 0.35), 0.22, 0.006, d.seg(20), "Gold")
    for i, (x, z, k) in enumerate(((-0.1, 0.2, "Cobalt"), (0.25, 0.4, "RishtanTurq"), (0.6, 0.2, "Porcelain"))):
        teapot(d, (x, y, z), 0.095, k)
    for i in range((9, 5, 2)[d.lod]):
        x, z = 0.75 + (i % 3) * 0.2, 0.32 + (i // 3) * 0.19
        for j in range(1 + (i * 2) % 3):
            bowl(d, (x, y + j * 0.02, z), 0.062, ("Cobalt", "Porcelain", "RishtanTurq")[i % 3])
    if d.lod < 2:
        for i in range(6):
            d.bx((-0.95 + i * 0.07, y + 0.035, 0.35), (0.018, 0.006, 0.26), "Silver", yaw=6 * (i - 3))
    stool(d, (0.3, 0, -1.35))


def b_flea_radio(d):
    """Техника: ламповые радиолы, телевизор на ножках, патефон, телефон, фотоаппараты, пластинки, швейная машинка."""
    cloth(d, 3.0, 1.9, "blue")
    y = 0.03
    # телевизор
    d.bx((-1.05, y + 0.33, -0.5), (0.62, 0.46, 0.4), "WoodMid")
    d.bx((-1.13, y + 0.35, -0.295), (0.4, 0.34, 0.02), "GlassDark")
    d.bx((-0.83, y + 0.33, -0.295), (0.12, 0.38, 0.014), "Cream")
    for sx in (-1, 1):
        for sz in (-1, 1):
            d.tb((-1.05 + sx * 0.27, y, -0.5 + sz * 0.16), (-1.05 + sx * 0.23, y + 0.12, -0.5 + sz * 0.13), 0.014, 5, "WoodDark")
        d.tb((-1.05, y + 0.56, -0.5), (-1.05 + sx * 0.24, y + 0.95, -0.52), 0.006, 4, "Silver")
    radio(d, (-0.35, y, -0.5), 0.55)
    radio(d, (0.22, y, -0.42), 0.4, -14, "Bordo")
    radio(d, (-1.1, y, 0.25), 0.3, 18, "Cream")
    # патефон с трубой
    x, z = 0.95, -0.4
    d.bx((x, y + 0.1, z), (0.42, 0.2, 0.42), "WoodDark")
    d.cyl_y((x, y + 0.2, z), 0.17, 0.012, d.seg(18), "DoppiBlack")
    d.cyl_y((x, y + 0.212, z), 0.05, 0.004, 10, "Bordo")
    d.tb((x + 0.17, y + 0.2, z - 0.17), (x + 0.12, y + 0.5, z - 0.12), 0.018, 6, "Gold")
    pr = ((0.0, 0.02), (0.14, 0.05), (0.26, 0.1), (0.35, 0.19), (0.39, 0.27))
    p = lambda t: (x + 0.12 - t * 0.35, y + 0.5 + t * 0.62, z - 0.12 + t * 0.7)
    for (t0, r0), (t1, r1) in zip(pr, pr[1:]):
        d.tb(p(t0), p(t1), r0, d.seg(14), "Gold", r1=r1, cap=False)
        ax = (Vector(p(1.0)) - Vector(p(0.0))).normalized()               # нутро раструба: грани смотрят к оси
        e1 = ax.cross(Vector((0, 1, 0))).normalized()
        e2 = ax.cross(e1)
        m = d.seg(14)
        ri = lambda r, q: (e1 * math.cos(q) + e2 * math.sin(q)) * max(0.004, r - 0.005)
        for q in range(m):
            q0, q1 = PI2 * q / m, PI2 * (q + 1) / m
            c0, c1 = Vector(p(t0)), Vector(p(t1))
            d.face([c0 + ri(r0, q0), c0 + ri(r0, q1), c1 + ri(r1, q1), c1 + ri(r1, q0)], d.k("Bordo"), out=tuple(-ri(1.0, (q0 + q1) / 2)))
    # телефон
    d.bx((-0.45, y + 0.05, 0.3), (0.22, 0.1, 0.2), "DoppiBlack")
    d.cyl_y((-0.45, y + 0.1, 0.33), 0.065, 0.014, d.seg(14), "Cream")
    d.tb((-0.58, y + 0.15, 0.24), (-0.32, y + 0.15, 0.24), 0.02, 6, "DoppiBlack")
    for sx in (-1, 1):
        d.cyl_y((-0.45 + sx * 0.12, y + 0.11, 0.24), 0.034, 0.045, 8, "DoppiBlack")
    # швейная машинка
    d.bx((0.2, y + 0.03, 0.3), (0.46, 0.06, 0.22), "WoodMid")
    d.bx((0.36, y + 0.16, 0.3), (0.08, 0.22, 0.09), "DoppiBlack")
    d.bx((0.2, y + 0.26, 0.3), (0.38, 0.07, 0.08), "DoppiBlack")
    d.bx((0.04, y + 0.17, 0.3), (0.06, 0.16, 0.07), "DoppiBlack")
    d.ring((0.43, y + 0.22, 0.3), 0.075, 0.011, d.seg(12), "Silver", sides=4, axis="x")
    if d.lod < 2:
        for i in range(3):                                            # фотоаппараты
            cx, cz = 0.72 + i * 0.22, 0.42 - 0.08 * (i % 2)
            d.bx((cx, y + 0.045, cz), (0.14, 0.09, 0.05), "DoppiBlack" if i != 1 else "Leather")
            d.bx((cx, y + 0.095, cz), (0.14, 0.02, 0.05), "Silver")
            d.tb((cx, y + 0.045, cz + 0.02), (cx, y + 0.045, cz + 0.07), 0.034, 10, "Silver")
            d.tb((cx, y + 0.045, cz + 0.07), (cx, y + 0.045, cz + 0.072), 0.026, 10, "GlassDark")
        for i in range(4):                                            # пластинки в конвертах
            d.bx((-0.98 + i * 0.13, y + 0.006 + i * 0.006, 0.62), (0.3, 0.006, 0.3), ("ClothYellow", "ClothRed", "Cream", "Cobalt")[i], yaw=8 * i - 12)
    stool(d, (0.0, 0, -1.35))


def b_flea_books(d):
    """Книги стопками, глобус, шахматы, значки и монеты на бархате, открытки."""
    cloth(d, 3.0, 1.9, "quilt")
    y = 0.03
    keys = ("Bordo", "TealDeep", "Honey", "ClothBlue", "WoodDark", "ClothGreen", "Cream", "Leather")
    n = (6, 6, 4)[d.lod]
    for s in range(n):
        x, z = -1.2 + s * 0.3, -0.55 + 0.1 * (s % 2)
        h = 0.0
        for i in range((5 + s % 4, 3, 1)[d.lod]):
            t = d.r.uniform(0.025, 0.05) * (1, 1.9, 6)[d.lod]
            yw = d.r.uniform(-12, 12)
            d.bx((x, y + h + t / 2, z), (0.16, t, 0.23), keys[(i * 3 + s) % 8], yaw=yw)
            if d.lod == 0:
                d.bx((x + 0.006, y + h + t / 2, z), (0.156, t * 0.7, 0.236), "PetuniaWhite", yaw=yw)
            h += t
    # глобус
    x, z = 0.85, -0.45
    d.cyl_y((x, y, z), 0.1, 0.03, 10, "WoodDark")
    d.tb((x, y + 0.03, z), (x, y + 0.13, z), 0.014, 6, "Gold")
    d.sp((x, y + 0.29, z), 0.15, "Cobalt", segs=d.seg(16), rings=(10, 6, 4)[d.lod])
    if d.lod == 0:
        for a, b, r in ((0.4, 0.3, 0.07), (1.6, 0.1, 0.09), (2.7, -0.3, 0.06), (0.9, -0.5, 0.05), (3.6, 0.45, 0.07)):
            q = (x + 0.105 * math.cos(a) * math.cos(b), y + 0.29 + 0.105 * math.sin(b), z + 0.105 * math.sin(a) * math.cos(b))
            d.sp(q, r, "Honey" if r > 0.06 else "Leaf", segs=8, rings=5)
        d.ring((x, y + 0.29, z), 0.17, 0.007, 16, "Gold", sides=4, axis="z")
    # шахматы
    d.bx((-0.75, y + 0.02, 0.35), (0.46, 0.04, 0.46), "WoodDark")
    if d.lod < 2:
        for i in range(8):
            for j in range(8):
                if (i + j) % 2 == 0 and (d.lod == 0 or i % 2 == 0):
                    d.bx((-0.75 - 0.182 + i * 0.052, y + 0.042, 0.35 - 0.182 + j * 0.052), (0.052, 0.003, 0.052), "Cream")
        for i in range((14, 6)[d.lod]):
            px, pz = -0.75 - 0.182 + (i % 7) * 0.052, 0.35 + (-0.182 if i < 7 else 0.182)
            d.tb((px, y + 0.043, pz), (px, y + 0.1, pz), 0.018, 6, "PetuniaWhite" if i < 7 else "DoppiBlack", r1=0.007)
            d.sp((px, y + 0.105, pz), 0.012, "PetuniaWhite" if i < 7 else "DoppiBlack", segs=6, rings=4)
    # бархат со значками
    d.obox((0.15, y + 0.06, 0.35), ((0.42, 0, 0), (0, 0.012, 0), (0, -0.05, 0.27)), "Velvet")
    if d.lod < 2:
        for i in range((32, 12)[d.lod]):
            px, t = 0.15 - 0.36 + (i % 8) * 0.103, -0.8 + (i // 8) * 0.52
            c = (px, y + 0.074 - 0.05 * t, 0.35 + 0.27 * t)
            d.cyl_y(c, 0.024 if i % 3 else 0.03, 0.007, (8, 5, 6)[i % 3], ("Gold", "Silver", "ClothRed", "Gold", "Cobalt")[i % 5])
        for i in range(8):                                            # открытки
            d.bx((0.8 + (i % 4) * 0.17, y + 0.005, 0.22 + (i // 4) * 0.22), (0.14, 0.004, 0.1), ("Turquoise", "Honey", "RosePink", "LeafBright")[i % 4], yaw=(i * 37) % 24 - 12)
    stool(d, (-0.2, 0, -1.35))


def b_flea_tools(d):
    """Железки: замки, ключи, тиски, пила, керосиновые лампы, угольный утюг, весы, фляги, велосипедное колесо."""
    cloth(d, 3.0, 1.9, "sack")
    y = 0.03
    for i, x in enumerate((-1.2, -0.92)):                             # керосиновые лампы
        k = ("ClothGreen", "Copper")[i]
        d.tb((x, y, -0.55), (x, y + 0.1, -0.55), 0.09, d.seg(10), k, r1=0.06)
        d.tb((x, y + 0.1, -0.55), (x, y + 0.2, -0.55), 0.045, d.seg(10), "LensClear", r1=0.06)
        d.tb((x, y + 0.2, -0.55), (x, y + 0.32, -0.55), 0.06, d.seg(10), "LensClear", r1=0.035)
        d.ring((x, y + 0.24, -0.55), 0.13, 0.006, d.seg(12), "Metal", sides=3, axis="z")
    d.bx((-0.5, y + 0.07, -0.5), (0.3, 0.12, 0.15), "CastIron")        # угольный утюг
    d.bx((-0.5, y + 0.15, -0.5), (0.26, 0.05, 0.12), "SootDark")
    d.tb((-0.62, y + 0.26, -0.5), (-0.38, y + 0.26, -0.5), 0.022, 6, "WoodMid")
    for sx in (-1, 1):
        d.tb((-0.5 + sx * 0.1, y + 0.16, -0.5), (-0.5 + sx * 0.1, y + 0.26, -0.5), 0.01, 4, "CastIron")
    d.bx((0.1, y + 0.05, -0.5), (0.5, 0.1, 0.22), "ClothBlue")         # весы с чашами
    d.tb((0.1, y + 0.1, -0.5), (0.1, y + 0.24, -0.5), 0.02, 6, "Metal")
    d.bx((0.1, y + 0.24, -0.5), (0.52, 0.02, 0.03), "Metal")
    for sx in (-1, 1):
        d.tb((0.1 + sx * 0.24, y + 0.26, -0.5), (0.1 + sx * 0.24, y + 0.3, -0.5), 0.05, d.seg(12), "Gold", r1=0.13)
    d.ring((1.0, y + 0.33, -0.62), 0.32, 0.018, d.seg(22), "Rubber", sides=5, axis="z")   # колесо
    d.ring((1.0, y + 0.33, -0.62), 0.29, 0.008, d.seg(22), "Silver", sides=3, axis="z")
    if d.lod == 0:
        for i in range(12):
            a = PI2 * i / 12
            d.tb((1.0, y + 0.33, -0.62), (1.0 + 0.29 * math.cos(a), y + 0.33 + 0.29 * math.sin(a), -0.62), 0.003, 3, "Silver", cap=False)
    if d.lod < 2:
        for i in range((12, 6)[d.lod]):                                # замки
            x, z = -1.2 + (i % 6) * 0.17, 0.15 + (i // 6) * 0.22
            k = ("Gold", "CastIron", "Metal")[i % 3]
            d.bx((x, y + 0.02, z), (0.1, 0.035, 0.085), k)
            d.ring((x, y + 0.02, z - 0.055), 0.035, 0.008, 8, "Silver", sides=4, axis="y")
        for i in range((14, 5)[d.lod]):                                # ключи
            x, z = -1.22 + i * 0.075, 0.62 + 0.03 * (i % 3)
            d.bx((x, y + 0.006, z), (0.012, 0.008, 0.1), "Gold" if i % 2 else "Metal")
            d.cyl_y((x, y + 0.002, z - 0.06), 0.02, 0.008, 6, "Gold" if i % 2 else "Metal")
        for i in range((7, 4)[d.lod]):                                 # гаечные ключи и отвёртки
            z = 0.12 + i * 0.09
            d.bx((0.3, y + 0.01, z), (0.3 - i * 0.02, 0.014, 0.03), "Metal" if i % 2 else "Silver")
            d.cyl_y((0.3 - (0.15 - i * 0.01), y + 0.003, z), 0.03, 0.016, 6, "Metal" if i % 2 else "Silver")
        d.bx((0.85, y + 0.012, 0.3), (0.55, 0.006, 0.13), "Silver", yaw=12)   # ножовка
        d.bx((1.13, y + 0.03, 0.36), (0.14, 0.035, 0.12), "WoodMid", yaw=12)
        for i in range(5):                                             # банки с гвоздями
            d.cyl_y((0.62 + i * 0.16, y, 0.62), 0.055, 0.09, 8, ("ClothRed", "Silver", "ClothYellow", "Metal", "TealDeep")[i])
            d.cyl_y((0.62 + i * 0.16, y + 0.085, 0.62), 0.047, 0.006, 8, "CastIron")
    stool(d, (0.4, 0, -1.35))


def b_flea_carpet(d):
    """Ковры: два на раме, стопка, рулоны, сюзане на земле, медный таз."""
    lod = d.lod
    for x in (-1.45, 0.0, 1.45):
        d.tb((x, 0, -0.75), (x, 2.05, -0.75), 0.035, 6, "WoodDark")
        d.tb((x, 0, -1.25), (x, 1.5, -0.77), 0.028, 5, "WoodMid")
    d.tb((-1.6, 2.02, -0.75), (1.6, 2.02, -0.75), 0.032, 6, "WoodMid")
    carpet_wall(d, (-0.73, 1.05, -0.7), 1.05, 1.88, ("Cloth2", "CarpetXiva"), "TealDeep")
    carpet_wall(d, (0.73, 1.05, -0.7), 1.05, 1.88, ("Cloth2", "SuzaniBodom"), "Honey")
    keys = ("~q7", "~q2", "~q5", "~q8", "~q3", "~q7")
    n = (6, 3, 1)[lod]
    for i in range(n):                                                 # стопка: сложенные ковры и сюзане, верхний — рисунком наружу
        h = 0.3 / n
        cushion(d, (-0.8 + 0.012 * (i % 2), h * (i + 0.5), 0.25 + 0.01 * (i % 3)), (1.2, h, 0.8), keys[i])
    carpet(d, (-0.8, 0.29, 0.25), 1.16, 0.74, ("Cloth2", "CarpetTeke"), nu=4, nv=3, fringe=False)
    for i, (x, y, k) in enumerate(((0.25, 0.12, "Bordo"), (0.52, 0.12, "TealDeep"), (0.79, 0.12, "CobaltMaj"), (0.385, 0.34, "Honey"), (0.655, 0.34, "Bordo"))):
        tex = {"Bordo": ("Cloth2", "CarpetTeke"), "TealDeep": ("Cloth2", "CarpetXiva"), "CobaltMaj": ("Cloth2", "SuzaniAnor"), "Honey": ("Cloth2", "Kilim")}[k]
        carpet_roll(d, (x, y, -0.3), (x, y, 0.75), 0.13, tex, k, 1.0)
    d.tb((1.25, 0, 0.35), (1.25, 0.16, 0.35), 0.2, d.seg(16), "Copper", r1=0.27, cap=False)
    d.cyl_y((1.25, 0.03, 0.35), 0.21, 0.01, d.seg(16), "Gold")
    stool(d, (1.3, 0, -0.35))


# ===================================================================== двор махалли
def b_duval(d):
    """Низкий глинобитный дувал 4 м: оплывший гребень, волны от ладони, побелённый цоколь, места, где осыпалась глина.
    Волны с периодом 4 м — соседние модули сходятся без шва."""
    lod = d.lod
    if lod == 2:
        d.bx((0, 0.6, 0), (4.0, 1.2, 0.36), "ClayWall")
        d.bx((0, 1.2, 0), (4.0, 0.14, 0.42), "ClayWall")
        d.bx((0, 0.14, 0), (4.0, 0.28, 0.44), "MilkWall")
        return
    n = (20, 8)[lod]
    w1, w2 = (lambda x, k, f: math.sin(PI2 * x / 4.0 * k + f)), (lambda y, k: math.sin(y * k))
    top = lambda x: 1.13 + 0.028 * w1(x, 2, 0.7) + 0.014 * w1(x, 5, 2.1)

    def prof(x, s_):
        """Точки (z, y, ключ отрезка до следующей) от земли к гребню на стороне s_."""
        t = top(x)
        k = 0.012 * w1(x, 3, s_) + 0.008 * w1(x, 7, 2.0 * s_)
        return [(0.232, 0.0, "MilkWall"), (0.226, 0.27 + 0.012 * w1(x, 4, 1.0), "MilkWall"), (0.203 + k * 0.5, 0.29 + 0.012 * w1(x, 4, 1.0), "ClayWall"),
                (0.186 + k, 0.62, "ClayWall"), (0.168 + k, 0.92, "ClayWall"), (0.165, t - 0.09, "ClayWall"), (0.232 + k * 0.6, t - 0.05, "ClayWall"),
                (0.226 + k * 0.6, t + 0.02, "ClayWall"), (0.13, t + 0.09, "ClayWall"), (0.0, t + 0.12, "ClayWall")]
    for s_ in (-1, 1):
        rows = [(x, prof(x, s_)) for x in (-2.0 + 4.0 * i / n for i in range(n + 1))]
        for (x0, p0), (x1, p1) in zip(rows, rows[1:]):
            for j in range(len(p0) - 1):
                (za, ya, key), (zb, yb, _) = p0[j], p0[j + 1]
                (zc, yc, _), (zd, yd, _) = p1[j], p1[j + 1]
                d.face([(x0, ya, s_ * za), (x1, yc, s_ * zc), (x1, yd, s_ * zd), (x0, yb, s_ * zb)], d.k(key), out=(0, max(0.05, yb - ya) * 0.2 + (za - zb), s_ * (yb - ya + 0.02)))
        for x, o in ((rows[0][0], -1), (rows[-1][0], 1)):              # торцы
            pr = prof(x, s_)
            for (za, ya, key), (zb, yb, _) in zip(pr, pr[1:]):
                d.face([(x, ya, 0), (x, ya, s_ * za), (x, yb, s_ * zb), (x, yb, 0)], d.k(key), out=(o, 0, 0))
    if lod == 0:
        for x, y0 in ((-1.25, 0.5), (0.35, 0.66), (1.5, 0.42)):        # глина осыпалась — видна кладка
            for s_ in (-1, 1):
                for r in range(3):
                    for j in range(2 + (r + int(x * 3)) % 2):
                        d.bx((x + (j - 0.6) * 0.145 + 0.07 * (r % 2), y0 + r * 0.082, s_ * (0.188 - 0.008 * r)), (0.132, 0.068, 0.022), "ClayDark" if (r + j) % 3 else "Clay", yaw=0)
        for i in range(7):                                             # былинки на гребне
            x = d.r.uniform(-1.9, 1.9)
            t = top(x) + 0.1
            for j in range(3):
                d.card([(x - 0.012, t, 0), (x + 0.012, t, 0), (x + d.r.uniform(-0.07, 0.07), t + d.r.uniform(0.1, 0.2), d.r.uniform(-0.05, 0.05))], "Olive" if i % 2 else "Honey", th=0.001)


def b_yard_gate(d):
    """Ворота двора: столбы, резные створки (распахнуты внутрь), козырёк с черепицей, кольца. Проём 1.9 м по X."""
    lod = d.lod
    for sx in (-1, 1):
        d.bx((sx * 1.2, 1.25, 0), (0.46, 2.5, 0.5), "ClayWall")
        d.bx((sx * 1.2, 0.2, 0), (0.52, 0.4, 0.56), "MilkWall")
        if lod < 2:
            for sz in (-1, 1):                                          # майоликовое панно в побелённой раме
                d.bx((sx * 1.2, 1.4, sz * 0.252), (0.36, 1.66, 0.02), "Cream")
                d.bx((sx * 1.2, 1.4, sz * 0.262), (0.26, 1.56, 0.02), "~majol")
            d.bx((sx * 1.2, 2.36, 0), (0.54, 0.1, 0.58), "Cream")
        with d.at((sx * 0.95, 0, -0.1), 78 * sx):                       # створка
            carved_panel(d, (-sx * 0.46, 1.08, 0), 0.92, 2.06, "WoodMid", 3)
            if lod == 0:
                d.ring((-sx * 0.8, 1.05, 0.07), 0.06, 0.01, 10, "Gold", sides=4, axis="z")
    d.bx((0, 2.34, 0), (2.1, 0.22, 0.3), "WoodDark")
    d.bx((0, 2.56, 0), (3.1, 0.14, 0.7), "WoodMid")
    for sz in (-1, 1):
        d.obox((0, 2.78, sz * 0.32), ((1.65, 0, 0), (0, 0.03, 0), (0, -0.13 * sz, 0.4)), "TileGreen")
        for i in range((15, 7, 0)[lod]):                                # желобчатая черепица
            x = -1.57 + i * 3.14 / ((15, 7, 1)[lod] - 1)
            d.tb((x, 2.965, sz * 0.02), (x, 2.67, sz * 0.75), (0.066, 0.11, 0)[lod], (6, 5, 3)[lod], "TileGreen" if i % 4 else "TealDeep")
    d.tb((-1.68, 2.97, 0), (1.68, 2.97, 0), 0.075, d.seg(8), "TealDeep")
    if lod < 2:
        d.bx((0, 2.34, 0.156), (2.06, 0.15, 0.014), "~carveS")          # резьба по перемычке
        d.bx((0, 2.34, -0.156), (2.06, 0.15, 0.014), "~carveS")


def b_nardy(d):
    """Столик с нардами: раскрытая доска с резьбой, фишки, зары, две пиалы."""
    d.bx((0, 0.5, 0), (0.95, 0.05, 0.75), "WoodMid")
    for sx in (-1, 1):
        for sz in (-1, 1):
            d.tb((sx * 0.4, 0, sz * 0.3), (sx * 0.36, 0.48, sz * 0.27), 0.03, 6, "WoodDark")
    d.bx((0, 0.545, 0), (0.72, 0.04, 0.5), "WoodDark")
    d.bx((0, 0.567, 0), (0.67, 0.004, 0.45), "Honey")
    d.bx((0, 0.575, 0), (0.022, 0.02, 0.5), "WoodDark")
    if d.lod == 0:
        for i in range(12):
            x = -0.3 + i * 0.05 + (0.02 if i > 5 else -0.0)
            for sz in (-1, 1):
                a = [(x - 0.02, 0.5705, sz * 0.222), (x + 0.02, 0.5705, sz * 0.222), (x, 0.5705, sz * 0.05)]
                d.card(a if sz < 0 else a[::-1], "Bordo" if i % 2 else "WoodDark", th=0.001)
        for i, (c, n) in enumerate(((0, 4), (3, 2), (5, 3), (7, 5), (10, 2), (11, 3))):
            for sz in (-1, 1):
                for j in range(n - (sz > 0 and n > 3)):
                    x = -0.3 + c * 0.05 + (0.02 if c > 5 else 0)
                    d.cyl_y((x, 0.571, sz * (0.2 - j * 0.04)), 0.019, 0.01, 10, "Cream" if (i + (sz > 0)) % 2 else "DoppiBlack")
        for x, z in ((0.12, 0.02), (0.17, -0.03)):
            d.bx((x, 0.58, z), (0.018, 0.018, 0.018), "PetuniaWhite", yaw=25)
    for x in (-0.42, 0.42):
        bowl(d, (x, 0.525, 0.25 * (1 if x > 0 else -1)), 0.05, "Cobalt", "Honey")


def b_laundry(d):
    """Бельевая верёвка 4.4 м между двумя столбами: рубашка, атласное платье, полотенца, штаны, детское."""
    lod = d.lod
    for sx in (-1, 1):
        d.tb((sx * 2.2, 0, 0), (sx * 2.2, 2.15, 0), 0.05, d.seg(8), "WoodMid", r1=0.04)
        d.bx((sx * 2.2, 2.05, 0), (0.05, 0.05, 0.6), "WoodDark")
    line = lambda x, z: (x, 2.05 - 0.12 * (1 - (x / 2.2) ** 2), z)
    n = (8, 4, 2)[lod]
    for z in (-0.25, 0.25):
        for i in range(n):
            d.tb(line(-2.2 + 4.4 * i / n, z), line(-2.2 + 4.4 * (i + 1) / n, z), 0.007, 3, "Rope", cap=False)

    def sheet(x, w, h, key, z, sway=0.05, stripes=None):
        y = line(x, z)[1]
        k = (6, 3, 1)[lod] if not stripes else (len(stripes) if lod < 2 else 1)
        for i in range(k):
            x0, x1 = x - w / 2 + w * i / k, x - w / 2 + w * (i + 1) / k
            o0, o1 = sway * math.sin(i * 1.7), sway * math.sin((i + 1) * 1.7)
            d.card([(x0, y, z), (x1, y, z), (x1, y - h * 0.5, z + o1 * 0.6), (x0, y - h * 0.5, z + o0 * 0.6)], stripes[i] if stripes else key)
            d.card([(x0, y - h * 0.5, z + o0 * 0.6), (x1, y - h * 0.5, z + o1 * 0.6), (x1, y - h, z + o1), (x0, y - h, z + o0)], stripes[i] if stripes else key)
        if lod == 0:
            for sx in (-1, 1):
                d.bx((x + sx * w * 0.42, y + 0.01, z), (0.018, 0.07, 0.025), "WoodLight")

    sheet(-1.55, 0.8, 1.05, "~linen", -0.25)
    sheet(-0.35, 0.95, 1.2, "~dryA", -0.25)
    sheet(1.2, 1.3, 0.9, "~linen", -0.25, 0.07)
    # рубашка
    sheet(-1.4, 0.5, 0.68, "~linen", 0.25)
    for sx in (-1, 1):
        y = line(-1.4, 0.25)[1]
        d.card([(-1.4 + sx * 0.25, y, 0.25), (-1.4 + sx * 0.44, y - 0.38, 0.27), (-1.4 + sx * 0.34, y - 0.44, 0.27), (-1.4 + sx * 0.25, y - 0.24, 0.25)][::-sx], "~linen")
    # атласное платье: расширяется к подолу
    st = ("~dryC",) * 8
    y = line(-0.4, 0.25)[1]
    for i, k in enumerate(st):
        t0, t1 = i / 8 - 0.5, (i + 1) / 8 - 0.5
        d.card([(-0.4 + t0 * 0.42, y, 0.25), (-0.4 + t1 * 0.42, y, 0.25), (-0.4 + t1 * 0.86, y - 1.05, 0.25 + 0.06 * math.sin(i)), (-0.4 + t0 * 0.86, y - 1.05, 0.25 + 0.06 * math.sin(i - 1))], k)
    for sx in (-1, 1):                                                   # рукава платья
        d.card([(-0.4 + sx * 0.21, y, 0.25), (-0.4 + sx * 0.44, y - 0.3, 0.27), (-0.4 + sx * 0.33, y - 0.38, 0.27), (-0.4 + sx * 0.23, y - 0.22, 0.25)][::-sx], "~dryC")
    # штаны
    y = line(0.55, 0.25)[1]
    d.bx((0.55, y - 0.09, 0.25), (0.42, 0.18, 0.03), "~denim")
    for sx in (-1, 1):
        d.bx((0.55 + sx * 0.115, y - 0.55, 0.25), (0.17, 0.78, 0.03), "~denim")
    for i in range(3):                                                  # детские майки
        sheet(1.2 + i * 0.36, 0.26, 0.32, ("~dryB", "~linen", "~dryA")[i], 0.25, 0.02)
    # таз под верёвкой
    d.tb((0.3, 0, 0), (0.3, 0.2, 0), 0.22, d.seg(14), "ClothBlue", r1=0.3, cap=False)
    d.cyl_y((0.3, 0.12, 0), 0.25, 0.01, d.seg(14), "ClothWhite")


def b_ball(d):
    """Детский мяч r 0.13: pivot в центре."""
    n = d.seg(14)
    d.sp((0, 0, 0), 0.13, "ClothRed", segs=n, rings=8)
    d.tb((0, -0.022, 0), (0, 0.022, 0), 0.1325, n, "ClothWhite", cap=False)
    d.tb((-0.022, 0, 0), (0.022, 0, 0), 0.1325, n, "ClothBlue", cap=False)


def b_yard_tandir(d):
    """Дворовый тандыр: глиняный купол на кирпичной тумбе, лепёшки на столике, дрова."""
    lod = d.lod
    d.bx((0, 0.25, 0), (1.3, 0.5, 1.2), "SunBrick")
    n = d.seg(16)
    prof = ((0.5, 0.56), (0.75, 0.56), (0.98, 0.47), (1.12, 0.33))
    for (y0, r0), (y1, r1) in zip(prof, prof[1:]):
        d.tb((0, y0, 0), (0, y1, 0), r0, n, "ClayWall", r1=r1, cap=False)
    d.tb((0, 1.1, 0), (0, 1.17, 0), 0.35, n, "ClayDark", r1=0.33, cap=False)
    d.cyl_y((0, 1.1, 0), 0.3, 0.012, n, "SootDark")
    if lod < 2:
        d.bx((0, 0.62, 0.55), (0.26, 0.2, 0.03), "SootDark")
        for i in range((9, 4)[lod]):
            d.tb((-1.15 + 0.13 * (i % 3), 0.08 + 0.13 * (i // 3), -0.4), (-1.15 + 0.13 * (i % 3), 0.08 + 0.13 * (i // 3), 0.45), 0.06, 6, "WoodMid" if i % 2 else "BarkGrey")
    d.bx((1.2, 0.55, 0.1), (0.75, 0.05, 0.6), "WoodLight")
    for sx in (-1, 1):
        d.bx((1.2 + sx * 0.32, 0.27, 0.1), (0.06, 0.52, 0.5), "WoodDark")
    for i in range((6, 4, 2)[lod]):
        x, z = 1.02 + (i % 2) * 0.33, -0.05 + (i // 2 % 2) * 0.28
        yy = 0.578 + 0.035 * (i // 4)
        d.cyl_y((x, yy, z), 0.14, 0.03, d.seg(14), "NonCrust", r1=0.135)
        if lod == 0:
            d.cyl_y((x, yy + 0.028, z), 0.07, 0.005, 12, "NonCenter")


# ===================================================================== мостик и свет
# Мостик: ход вдоль X. Размеры продублированы в ChorsuPlacesBuilder.Bridge (коллайдеры) — менять вместе.
BR_W, BR_X0, BR_X1, BR_TOP = 2.1, 0.66, 1.9, 0.46


def b_yard_bridge(d):
    """Мостик через арык 0.9 м: дощатый настил, пологие сходни (19°) — проедут тачка и ишак, резные перила с шарами."""
    lod = d.lod
    a = math.atan2(BR_TOP - 0.03, BR_X1 - BR_X0)
    ca, sa = math.cos(a), math.sin(a)
    ln = (BR_X1 - BR_X0) / ca
    for z in (-BR_W / 2 + 0.09, 0.0, BR_W / 2 - 0.09):                   # прогоны
        d.bx((0, BR_TOP - 0.092, z), (2 * BR_X0 + 0.04, 0.085, 0.09), "WoodDark")
        for s_ in (-1, 1):
            d.beam((s_ * BR_X0, BR_TOP - 0.095, z), (s_ * (BR_X1 - 0.1), 0.012, z), 0.09, 0.07, "WoodDark")
    n, m = ((8, 8), (4, 4), (1, 1))[lod]
    r = lambda k: d.r.uniform(-k, k) if lod == 0 else 0.0
    for i in range(n):                                                    # настил: доски поперёк хода
        w = 2 * BR_X0 / n
        d.bx((-BR_X0 + (i + 0.5) * w, BR_TOP - 0.025 + r(0.004), r(0.02)), (w - (0.014 if lod == 0 else 0), 0.05, BR_W + r(0.03)), "WoodLight" if (i * 5) % 7 != 2 else "WoodMid")
    for s_ in (-1, 1):
        for i in range(m):
            t = (i + 0.5) / m * ln
            c = (s_ * (BR_X0 + t * ca), BR_TOP - 0.025 - t * sa, r(0.02))
            hw = ln / m / 2 - (0.007 if lod == 0 else 0)
            d.obox(c, ((s_ * hw * ca, -hw * sa, 0), (s_ * 0.025 * sa, 0.025 * ca, 0), (0, 0, BR_W / 2 + r(0.015))), "WoodLight" if (i * 3) % 5 != 1 else "WoodMid")
    # перила: резные столбики, дуга поручня, решётка
    xs = (-0.78, 0.0, 0.78)
    ry = lambda x: BR_TOP + 0.80 + 0.1 * (1 - (x / 0.78) ** 2)
    for sz in (-1, 1):
        z = sz * (BR_W / 2 - 0.05)
        for x in xs:
            y0 = BR_TOP - 0.02 if abs(x) < 0.7 else BR_TOP - 0.06
            if lod < 2:
                d.bx((x, y0 + 0.13, z), (0.1, 0.26, 0.1), "WoodMid")
                d.tb((x, y0 + 0.26, z), (x, y0 + 0.42, z), 0.045, d.seg(8), "WoodMid", r1=0.03)
                d.tb((x, y0 + 0.42, z), (x, ry(x) - 0.06, z), 0.03, d.seg(8), "WoodMid", r1=0.045)
                d.bx((x, ry(x) + 0.01, z), (0.1, 0.12, 0.1), "WoodMid")
                d.sp((x, ry(x) + 0.12, z), 0.055, "Turquoise", segs=d.seg(10), rings=(6, 4)[lod])
            else:
                d.bx((x, (y0 + ry(x)) / 2, z), (0.08, ry(x) - y0, 0.08), "WoodMid")
        k = (8, 4, 2)[lod]
        for i in range(k):
            x0, x1 = -0.78 + 1.56 * i / k, -0.78 + 1.56 * (i + 1) / k
            d.beam((x0, ry(x0), z), (x1, ry(x1), z), 0.075, 0.05, "WoodMid")
        if lod < 2:
            d.bx((0, BR_TOP + 0.2, z), (1.5, 0.045, 0.05), "WoodMid")
            for x0, x1 in ((-0.74, -0.04), (0.04, 0.74)):
                q = (3, 2)[lod]
                for i in range(q):
                    u0, u1 = x0 + (x1 - x0) * i / q, x0 + (x1 - x0) * (i + 1) / q
                    d.beam((u0, BR_TOP + 0.22, z + 0.008), (u1, BR_TOP + 0.76, z + 0.008), 0.018, 0.03, "WoodLight")
                    d.beam((u1, BR_TOP + 0.22, z - 0.008), (u0, BR_TOP + 0.76, z - 0.008), 0.018, 0.03, "WoodLight")


def b_sign_lamp(d):
    """Лампа-«гусь» над вывеской: крепится за верх щита, светит вниз на буквы. Лицо вывески — +Z."""
    s = d.seg(8)
    pts = ((0, -0.04, 0), (0, 0.16, 0.0), (0, 0.27, 0.08), (0, 0.3, 0.22), (0, 0.26, 0.34))
    d.bx((0, -0.02, 0), (0.09, 0.1, 0.04), "CastIron")
    for a, b in zip(pts, pts[1:]):
        d.tb(a, b, 0.014, 5, "CastIron")
    d.tb((0, 0.275, 0.35), (0, 0.175, 0.29), 0.035, s, "TealDeep", r1=0.12, cap=False)      # отражатель смотрит на буквы
    d.tb((0, 0.177, 0.291), (0, 0.273, 0.349), 0.112, s, "Cream", r1=0.03, cap=False)
    d.sp((0, 0.195, 0.302), 0.04, "BulbGlow", segs=8, rings=5)


def b_show_flood(d):
    """Прожектор арены на скобе: крепится под площадкой канатоходца, светит вперёд-вниз (+Z)."""
    s = d.seg(12)
    d.bx((0, -0.02, 0), (0.12, 0.04, 0.12), "CastIron")
    for sx in (-1, 1):
        d.beam((sx * 0.05, -0.03, 0), (sx * 0.15, -0.2, 0.03), 0.02, 0.035, "CastIron")
    a, b = Vector((0, -0.13, -0.08)), Vector((0, -0.31, 0.16))
    d.tb(a, b, 0.09, s, "TealDeep", r1=0.14)
    n = (b - a).normalized()
    d.tb(b, b + n * 0.03, 0.15, s, "CastIron", r1=0.155)
    d.tb(b + n * 0.03, b + n * 0.034, 0.125, s, "BulbGlow")


def b_kerosene_lamp(d):
    """Керосиновый фонарь «летучая мышь»: стоит у подстилок блошиного рынка, вечером горит."""
    s = d.seg(10)
    d.tb((0, 0.0, 0), (0, 0.015, 0), 0.085, s, "CastIron")
    d.tb((0, 0.015, 0), (0, 0.07, 0), 0.085, s, "ClothGreen", r1=0.07)
    d.tb((0, 0.07, 0), (0, 0.1, 0), 0.05, s, "CastIron", r1=0.045)
    d.sp((0, 0.17, 0), 0.062, "BulbAmber", segs=s, rings=6, sc=(1, 1.25, 1))
    d.tb((0, 0.24, 0), (0, 0.29, 0), 0.05, s, "CastIron", r1=0.03)
    d.tb((0, 0.29, 0), (0, 0.31, 0), 0.05, s, "ClothGreen", r1=0.02)
    for sx in (-1, 1):                                                   # трубки по бокам
        d.tb((sx * 0.075, 0.05, 0), (sx * 0.085, 0.16, 0), 0.008, 5, "CastIron")
        d.tb((sx * 0.085, 0.16, 0), (sx * 0.04, 0.27, 0), 0.008, 5, "CastIron")
    n = 7                                                                # дужка
    pts = [(0.09 * math.cos(math.pi * i / n), 0.27 + 0.14 * math.sin(math.pi * i / n), 0.0) for i in range(n + 1)]
    for a, b in zip(pts, pts[1:]):
        d.tb(a, b, 0.004, 4, "Metal")


def b_follow_stand(d):
    """Тренога прожектора: три ноги, стойка, вилка. Ось головы — y 1.42 (Follow_Spot), её поворачивает App/PlaceGlow."""
    for i in range(3):
        a = PI2 * i / 3 + 0.4
        foot = (0.46 * math.sin(a), 0.02, 0.46 * math.cos(a))
        d.tb((0.03 * math.sin(a), 1.0, 0.03 * math.cos(a)), foot, 0.022, 6, "CastIron")
        d.tb((foot[0], 0.0, foot[2]), (foot[0], 0.03, foot[2]), 0.05, 8, "Rubber")
        d.tb((0, 0.5, 0), (0.24 * math.sin(a), 0.5, 0.24 * math.cos(a)), 0.01, 4, "CastIron")
    d.tb((0, 0.42, 0), (0, 1.22, 0), 0.032, d.seg(8), "CastIron")
    d.tb((0, 1.0, 0), (0, 1.06, 0), 0.055, d.seg(8), "ClothRed")
    d.bx((0, 1.22, 0), (0.44, 0.03, 0.06), "CastIron")
    for sx in (-1, 1):
        d.bx((sx * 0.21, 1.33, 0), (0.02, 0.24, 0.06), "CastIron")
        d.tb((sx * 0.2, 1.42, 0), (sx * 0.25, 1.42, 0), 0.03, d.seg(8), "Gold")


def b_follow_spot(d):
    """Голова прожектора: светит в +Z, pivot — на оси вилки."""
    s = d.seg(14)
    d.tb((0, 0, -0.3), (0, 0, 0.22), 0.13, s, "TealDeep", r1=0.165)
    d.tb((0, 0, 0.22), (0, 0, 0.3), 0.18, s, "CastIron", r1=0.19)
    d.tb((0, 0, -0.33), (0, 0, -0.3), 0.1, s, "CastIron", r1=0.13)
    d.tb((0, 0, 0.3), (0, 0, 0.306), 0.16, s, "BulbGlow")
    for z in (-0.2, -0.12, -0.04):
        d.bx((0, 0.15, z), (0.14, 0.05, 0.03), "CastIron")
    d.tb((-0.05, 0.02, -0.33), (-0.05, 0.02, -0.46), 0.014, 5, "WoodDark"); d.tb((0.05, 0.02, -0.33), (0.05, 0.02, -0.46), 0.014, 5, "WoodDark")
    d.tb((0, 0, 0.17), (0, 0, 0.19), 0.172, s, "ClothRed", r1=0.176)


def b_gate_lamp(d):
    """Настенный фонарь у ворот: кованый кронштейн-завиток и гранёный фанус. Pivot — на стене, лицо +Z."""
    d.bx((0, 0, 0.012), (0.09, 0.3, 0.024), "CastIron")
    pts = [(0, 0.1 + 0.05 * math.sin(math.pi * i / 6), 0.02 + 0.3 * i / 6) for i in range(7)]
    for a, b in zip(pts, pts[1:]):
        d.tb(a, b, 0.012, 5, "CastIron")
    d.tb((0, -0.1, 0.02), (0, 0.1, 0.2), 0.009, 5, "CastIron")
    d.tb((0, 0.1, 0.32), (0, 0.03, 0.32), 0.006, 4, "Gold")
    P._fanus(d, 0, 0.04, 0.32, k=0.8, finial=False)
    d.tb((0, -0.45, 0.32), (0, -0.52, 0.32), 0.014, 5, "Gold")
    d.sp((0, -0.535, 0.32), 0.026, "Gold", segs=8, rings=5)


ASSETS = {
    "Yard_Bridge": (b_yard_bridge, 3, "yard"), "Sign_Lamp": (b_sign_lamp, 1, "craft"), "Show_Flood": (b_show_flood, 1, "dor"), "Follow_Stand": (b_follow_stand, 1, "dor"), "Follow_Spot": (b_follow_spot, 1, "dor"), "Gate_Lamp": (b_gate_lamp, 2, "yard"), "Kerosene_Lamp": (b_kerosene_lamp, 1, "flea"),
    "Dorvoz_Rig": (b_dorvoz_rig, 3, "dor"), "Dorvoz_Pole": (b_dorvoz_pole, 2, "dor"),
    "Show_Backdrop": (b_show_backdrop, 3, "dor"), "Show_Props": (b_show_props, 3, "dor"), "Show_Hat": (b_show_hat, 2, "dor"), "Foot_Light": (b_foot_light, 1, "dor"),
    "Craft_Smith": (b_craft_smith, 3, "craft"), "Craft_Potter": (b_craft_potter, 3, "craft"),
    "Craft_Carver": (b_craft_carver, 3, "craft"), "Craft_Beshik": (b_craft_beshik, 3, "craft"),
    "Potter_Wheel": (b_potter_wheel, 2, "craft"), "Beshik": (b_beshik, 2, "craft"),
    "Smith_Hammer": (b_smith_hammer, 1, "craft"), "Carver_Mallet": (b_carver_mallet, 1, "craft"),
    "Flea_Samovar": (b_flea_samovar, 3, "flea"), "Flea_Radio": (b_flea_radio, 3, "flea"), "Flea_Books": (b_flea_books, 3, "flea"),
    "Flea_Tools": (b_flea_tools, 3, "flea"), "Flea_Carpet": (b_flea_carpet, 3, "flea"),
    "Duval_4m": (b_duval, 3, "yard"), "Yard_Gate": (b_yard_gate, 3, "yard"), "Nardy": (b_nardy, 2, "yard"),
    "Laundry_4m": (b_laundry, 3, "yard"), "Ball": (b_ball, 2, "yard"), "Yard_Tandir": (b_yard_tandir, 3, "yard"),
}
LAYOUTS = {
    "stage": ([("Show_Backdrop", 0, 0, 0), ("Show_Props", -3.4, 1.6, 10), ("Show_Hat", 1.6, 2.6, 0), ("Foot_Light", -3.1, 1.35, 180), ("Foot_Light", 0, 1.35, 180), ("Foot_Light", 3.1, 1.35, 180)],
              ((2.2, 2.1, 10.5), (0.0, 2.1, 0.0)), 32, 20.0),
    "dor": ([("Dorvoz_Rig", 0, 0, 0), ("Dorvoz_Pole", 0, 0, 0, 7.1), ("Show_Backdrop", 0, -8.7, 0), ("Show_Props", -5.4, -7.0, 0)], ((7.0, 4.0, 23.0), (0.0, 3.2, 0.0)), 28, 40.0),
    "craft1": ([("Craft_Smith", -3.4, 0, 0), ("Craft_Potter", 3.4, 0, 0), ("Potter_Wheel", 3.4, 1.0, 0, 0.66)], ((0.5, 2.3, 9.5), (0.0, 1.5, 0.0)), 26, 24.0),
    "craft2": ([("Craft_Carver", -3.4, 0, 0), ("Craft_Beshik", 3.4, 0, 0), ("Beshik", 3.9, 1.3, 20, 0.1)], ((0.5, 2.3, 9.5), (0.0, 1.5, 0.0)), 26, 24.0),
    "flea1": ([("Flea_Samovar", -1.8, 0, 0), ("Flea_Radio", 1.8, 0, 0)], ((0.2, 2.2, 4.4), (0.0, 0.2, -0.2)), 30, 14.0),
    "flea2": ([("Flea_Books", -3.4, 0, 0), ("Flea_Tools", 0, 0, 0), ("Flea_Carpet", 3.4, 0, 0)], ((0.2, 2.6, 6.2), (0.0, 0.4, -0.2)), 30, 16.0),
    "potter": ([("Craft_Potter", 0, 0, 0)], ((2.0, 1.75, 4.6), (0.2, 1.15, -1.0)), 34, 12.0),
    "mast": ([("Dorvoz_Rig", 0, 0, 0), ("Show_Flood", -8.2, -0.22, 90, 6.1), ("Show_Flood", -8.2, 0.22, 90, 6.1)], ((-4.6, 6.6, 3.4), (-8.6, 5.9, 0.0)), 34, 14.0),
    "bridge": ([("Yard_Bridge", 0.0, 0.0, 25)], ((1.6, 1.9, 4.6), (0.0, 0.45, 0.0)), 34, 8.0),
    "light": ([("Sign_Lamp", -1.0, 0.0, 30, 1.0), ("Show_Flood", -0.45, 0.0, 30, 1.2), ("Gate_Lamp", 0.1, 0.0, 30, 1.2), ("Kerosene_Lamp", 0.3, 0.9, 30, 0.6), ("Follow_Stand", 0.9, 0.0, 0), ("Follow_Spot", 0.9, 0.0, 35, 1.42)], ((0.2, 1.3, 3.0), (0.0, 0.85, 0.0)), 40, 5.0),
    "yard": ([("Duval_4m", -3.6, -2.0, 0), ("Yard_Gate", -0.1, -2.0, 0), ("Duval_4m", 3.4, -2.0, 0), ("Nardy", -2.6, 0.9, 10), ("Laundry_4m", 2.6, 0.2, 0), ("Yard_Tandir", -0.4, 0.8, 0), ("Ball", 0.6, 2.2, 0, 0.13)],
             ((0.5, 2.6, 8.0), (0.0, 0.9, -0.4)), 30, 16.0),
}


def _hook():
    """Сборка/экспорт/превью — из generate_props, с этим реестром."""
    P.ASSETS, P.LAYOUTS, P.RENDER_SUB, P.build = ASSETS, LAYOUTS, "places", build
    P.HANGING = {"Dorvoz_Pole", "Smith_Hammer", "Carver_Mallet", "Ball", "Sign_Lamp", "Show_Flood", "Gate_Lamp", "Follow_Spot"}


if __name__ == "__main__":
    _hook()
    args = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    cmd, rest = (args[0] if args else "stats"), (args[1:] or None)
    if cmd == "export":
        P.export_all(rest)
    elif cmd == "render":
        print("RENDERS", P.render(rest))
    else:
        P.stats(rest)
