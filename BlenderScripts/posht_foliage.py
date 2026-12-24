"""Листва v4: карточки с нарисованными листьями вместо гранёных шаров.

Одна текстура Art/Textures/Foliage/T_Foliage.png (4×2 клетки по 512 px, альфа — вырез листа) и один материал TEX_Foliage
(Unity: M_TEX_Foliage, шейдер Posht/Foliage — ветер, просвет на солнце, вырез по альфе).
Форму кроны дают нормали «от центра кроны» (custom normals), оттенок и затенение внутри кроны — цвет вершины
(rgb — оттенок листа, a — открытость 0..1). Геометрия — квады, вставляются в меш в D.finish_obj.

  Blender -b -P posht_foliage.py            — нарисовать текстуру
"""
import math
import os
import random
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import bpy  # noqa: E402
import numpy as np  # noqa: E402
from mathutils import Vector  # noqa: E402

import posht_lib as L  # noqa: E402

MAT = "TEX_Foliage"
TEX = os.path.join(L.ROOT, "Assets", "_Project", "Art", "Textures", "Foliage", "T_Foliage.png")
CELLS = ["broad", "chinar", "small", "blossom", "willow", "needle", "thuja", "grape"]   # 4 столбца × 2 строки, строка 0 — верх
COLS, ROWS, CELL = 4, 2, 512

KEY_CELL = {"Leaf": "broad", "LeafBright": "broad", "LeafDeep": "broad", "LeafOlive": "broad", "Olive": "broad",
            "LeafSilver": "small", "ThujaGreen": "thuja", "SpruceBlue": "needle", "SpruceDeep": "needle"}
BLOSSOM = {"RosePink", "Cream", "FlowerPurple", "RoseRed", "Lilac", "LilacDeep", "Lavender", "AdrasPink", "PetuniaWhite", "Marigold"}
MIN_R = 0.14                                                                   # мельче — ягоды и бутоны, остаются геометрией


# ======================================================================== текстура
class _Canvas:
    def __init__(self, n, fill):
        self.n = n
        self.rgb = np.ones((n, n, 3), np.float32) * np.array(fill, np.float32)
        self.a = np.zeros((n, n), np.float32)

    def stamp(self, cx, cy, ang, ln, width, col, vein=0.16, side=0.1):
        """Лист: основание (cx, cy), угол, длина в px; width(u) — полуширина в долях длины (u 0..1)."""
        n = self.n
        pad = ln * 1.15 + 3
        ex, ey = cx + math.cos(ang) * ln, cy + math.sin(ang) * ln
        x0, x1 = int(max(0, min(cx, ex) - pad * 0.7)), int(min(n, max(cx, ex) + pad * 0.7))
        y0, y1 = int(max(0, min(cy, ey) - pad * 0.7)), int(min(n, max(cy, ey) + pad * 0.7))
        if x1 <= x0 or y1 <= y0:
            return
        yy, xx = np.mgrid[y0:y1, x0:x1].astype(np.float32)
        dx, dy = xx - cx, yy - cy
        u = (dx * math.cos(ang) + dy * math.sin(ang)) / ln
        v = (-dx * math.sin(ang) + dy * math.cos(ang)) / ln
        uc = np.clip(u, 0, 1)
        w = width(uc)
        d = np.minimum((w - np.abs(v)) * ln, np.minimum(u, 1 - u) * ln)
        cov = np.clip(d + 0.5, 0, 1)
        edge = np.clip(d / (ln * 0.07), 0, 1)
        shade = 0.82 + 0.18 * edge
        shade = shade * (1 - side * (v < 0)) * (0.92 + 0.14 * uc)
        mid = np.clip(1 - np.abs(v) * ln / max(1.0, ln * 0.018), 0, 1)
        ribs = np.clip(1 - np.abs(((u - np.abs(v) * 0.8) * 7) % 1 - 0.5) * 9, 0, 1) * 0.45
        shade = shade * (1 + vein * np.maximum(mid, ribs))
        c = np.array(col, np.float32)[None, None] * shade[..., None]
        sl = (slice(y0, y1), slice(x0, x1))
        # тонкая тень под листом — листья читаются по отдельности
        sh = np.clip((d + ln * 0.06) / (ln * 0.06), 0, 1) * 0.35
        self.rgb[sl] = self.rgb[sl] * (1 - sh[..., None] * (1 - cov[..., None]))
        self.rgb[sl] = self.rgb[sl] * (1 - cov[..., None]) + c * cov[..., None]
        self.a[sl] = np.maximum(self.a[sl], cov)

    def line(self, x0, y0, x1, y1, r, col):
        ln = math.hypot(x1 - x0, y1 - y0)
        if ln < 1:
            return
        self.stamp(x0, y0, math.atan2(y1 - y0, x1 - x0), ln, lambda u: np.full_like(u, r / ln), col, vein=0.0, side=0.25)


def _ovate(k=0.33):
    return lambda u: k * np.clip(np.sin(np.pi * np.power(u, 0.72)), 0, 1) ** 0.9 * (1 - 0.15 * u)


def _lance(k=0.12):
    return lambda u: k * np.clip(np.sin(np.pi * np.power(u, 0.8)), 0, 1)


def _round(k=0.46):
    return lambda u: k * np.sqrt(np.clip(1 - (2 * u - 1) ** 2, 0, 1)) * (1 - 0.25 * u ** 3)


def _palm(cv, x, y, ang, ln, col, lobes=5, spread=2.0, k=0.24):
    """Лопастной лист (чинара, виноград): веер ланцетных долей из одной точки + сердцевина."""
    for i in sorted(range(lobes), key=lambda i: -abs(i - (lobes - 1) / 2)):
        t = i / (lobes - 1) - 0.5
        cv.stamp(x, y, ang + t * spread, ln * (1 - 0.42 * abs(t) * 2), _ovate(k), col, vein=0.14, side=0.06)
    cv.stamp(x - math.cos(ang) * ln * 0.05, y - math.sin(ang) * ln * 0.05, ang, ln * 0.4, _ovate(0.5), col, vein=0.1, side=0.05)


def _tone(r, base, dv=0.14, dh=0.05):
    k = 1 + r.uniform(-dv, dv)
    return [min(1.0, base[0] * k * (1 + r.uniform(-dh, dh * 2))), min(1.0, base[1] * k), min(1.0, base[2] * k * (1 - r.uniform(0, dh * 2)))]


WOODY = (0.42, 0.33, 0.22)
GREEN = (0.80, 0.90, 0.62)


def _sprig(n, r, leaf, count, twigs=6, reach=0.46):
    """Пучок: веточки из центра веером во все стороны, листья вдоль них; ближние поверх дальних."""
    cv = _Canvas(n, [c * 0.72 for c in GREEN])
    pts = []
    for i in range(twigs):
        a = 2 * math.pi * i / twigs + r.uniform(-0.3, 0.3)
        ln = n * reach * r.uniform(0.72, 0.95)
        ex, ey = n / 2 + math.cos(a) * ln, n / 2 + math.sin(a) * ln
        cv.line(n / 2, n / 2, ex, ey, n * 0.005, WOODY)
        for j in range(count // twigs):
            t = (j + 1) / (count // twigs)
            jx, jy = r.gauss(0, 0.032) * n, r.gauss(0, 0.032) * n
            pts.append((t, a, n / 2 + math.cos(a) * ln * t + jx, n / 2 + math.sin(a) * ln * t + jy, 1 if j % 2 else -1))
    pts.sort(key=lambda p: -p[0])
    for t, a, x, y, s in pts:
        leaf(cv, r, x, y, a + s * r.uniform(0.35, 1.0), t)
    return cv


def cell_broad(n, r):
    return _sprig(n, r, lambda cv, r, x, y, a, t: cv.stamp(x, y, a, n * r.uniform(0.1, 0.145), _ovate(0.34), _tone(r, GREEN)), 99, 9, 0.4)


def cell_small(n, r):
    return _sprig(n, r, lambda cv, r, x, y, a, t: cv.stamp(x, y, a, n * r.uniform(0.065, 0.092), _round(0.4), _tone(r, GREEN, 0.18)), 190, 10, 0.44)


def cell_chinar(n, r):
    return _sprig(n, r, lambda cv, r, x, y, a, t: _palm(cv, x, y, a, n * r.uniform(0.13, 0.185), _tone(r, GREEN), 5, 2.4, 0.19), 45, 9, 0.36)


def cell_grape(n, r):
    return _sprig(n, r, lambda cv, r, x, y, a, t: _palm(cv, x, y, a, n * r.uniform(0.15, 0.2), _tone(r, GREEN, 0.1), 5, 2.9, 0.3), 32, 8, 0.34)


def cell_blossom(n, r):
    def flower(cv, r, x, y, a, t):
        if r.random() < 0.13:
            cv.stamp(x, y, a, n * 0.1, _ovate(0.34), (0.55, 0.72, 0.36))
            return
        ln = n * r.uniform(0.05, 0.068)
        c = _tone(r, (0.97, 0.95, 0.94), 0.06, 0.02)
        for i in range(5):
            cv.stamp(x, y, a + i * 2 * math.pi / 5, ln, _round(0.44), c, vein=-0.06, side=0.0)
        cv.stamp(x - ln * 0.24, y, 0, ln * 0.48, _round(0.5), (0.93, 0.74, 0.42), vein=0, side=0)
    return _sprig(n, r, flower, 170, 10, 0.44)


def cell_willow(n, r):
    """Свисающие пряди: сверху вниз (верх клетки — точка подвеса)."""
    cv = _Canvas(n, [c * 0.72 for c in GREEN])
    for s in range(8):
        x = n * (0.09 + 0.117 * s) + r.uniform(-6, 6)
        ln = n * r.uniform(0.75, 0.96)
        px, py = x, n * 0.01
        steps = 24
        for j in range(steps):
            t = (j + 1) / steps
            nx, ny = x + math.sin(t * 2.6 + s) * n * 0.025, n * 0.01 + ln * t
            cv.line(px, py, nx, ny, n * 0.0035, (0.62, 0.62, 0.4))
            for sd in (-1, 1):
                cv.stamp(nx, ny - r.uniform(0, 8), math.pi / 2 + sd * r.uniform(0.3, 0.6), n * r.uniform(0.075, 0.105), _lance(0.13), _tone(r, GREEN))
            px, py = nx, ny
    return cv


def cell_needle(n, r):
    """Еловая лапа: основание слева, конец справа; боковые веточки и густая хвоя."""
    cv = _Canvas(n, (0.5, 0.58, 0.5))

    def twig(x0, y0, a, ln, dens, nl):
        x1, y1 = x0 + math.cos(a) * ln, y0 + math.sin(a) * ln
        cv.line(x0, y0, x1, y1, n * 0.007, WOODY)
        k = max(6, int(ln / n * dens))
        for i in range(k):
            t = i / k
            for sd in (-1, 1):
                cv.stamp(x0 + (x1 - x0) * t, y0 + (y1 - y0) * t, a + sd * r.uniform(0.45, 0.95), nl * r.uniform(0.8, 1.1), _lance(0.1),
                         _tone(r, (0.84, 0.92, 0.84), 0.2), vein=0.0)
        cv.stamp(x1 - math.cos(a) * nl * 0.3, y1 - math.sin(a) * nl * 0.3, a, nl, _lance(0.09), (0.95, 1.0, 0.92), vein=0.0)
    mid = n * 0.5
    for i in range(10):                                                        # боковые: длинные у основания, короткие к концу
        t = 0.06 + i * 0.085
        ln = n * 0.5 * (1 - t * 0.78)
        for sd in (-1, 1):
            twig(n * t, mid, sd * r.uniform(0.72, 0.95), ln, 80, n * 0.062)
    twig(n * 0.01, mid, 0.0, n * 0.92, 90, n * 0.065)
    return cv


def cell_thuja(n, r):
    """Плоские веточки туи/кипариса, растут вверх веером."""
    cv = _Canvas(n, [c * 0.66 for c in GREEN])

    def fan(x, y, a, ln, d):
        x1, y1 = x + math.cos(a) * ln, y + math.sin(a) * ln
        cv.stamp(x, y, a, ln * 1.1, lambda u: np.full_like(u, 0.018 + 0.03 * (2 - d)) * (1.1 - 0.5 * u), _tone(r, GREEN, 0.16), vein=0.0)
        if d <= 0:
            return
        for i in range(5):
            t = 0.25 + i * 0.17
            for sd in (-1, 1):
                fan(x + (x1 - x) * t, y + (y1 - y) * t, a + sd * r.uniform(0.45, 0.7), ln * 0.45 * (1.1 - 0.5 * t), d - 1)
    for i in range(9):
        t = i / 8 - 0.5
        fan(n * (0.5 + t * 0.62), n * (0.97 - 0.12 * r.random()), -math.pi / 2 + t * 0.9 + r.uniform(-0.1, 0.1), n * r.uniform(0.36, 0.5), 2)
        fan(n * (0.5 + t * 0.5), n * (0.62 - 0.1 * r.random()), -math.pi / 2 + t * 1.0 + r.uniform(-0.1, 0.1), n * r.uniform(0.3, 0.4), 2)
    return cv


def bake():
    import posht_tex as T
    img = np.zeros((ROWS * CELL, COLS * CELL, 4), np.float32)
    for i, name in enumerate(CELLS):
        cv = globals()["cell_" + name](CELL, random.Random(100 + i))
        y, x = (i // COLS) * CELL, (i % COLS) * CELL
        a = cv.a.copy()
        a[:3], a[-3:], a[:, :3], a[:, -3:] = 0, 0, 0, 0                         # чистая кромка клетки — мипы не тянут соседей
        img[y:y + CELL, x:x + CELL, :3] = np.clip(cv.rgb, 0, 1)
        img[y:y + CELL, x:x + CELL, 3] = a
        print("CELL", name, "покрытие", round(float((a > 0.5).mean()), 3))
    T.write_png(TEX, (img * 255 + 0.5).astype(np.uint8))
    print("FOLIAGE_TEX", TEX)


# ======================================================================== голые ветки (зима, поздняя осень)
TEX_BARE = os.path.join(L.ROOT, "Assets", "_Project", "Art", "Textures", "Foliage", "T_FoliageBare.png")
BARK = (0.50, 0.43, 0.36)


def _twigs(n, r, reach, first, depth, down=False):
    """Ветвление из центра (или сверху вниз у ивы): толщина падает к концам, развилки под живым углом, на концах почки."""
    cv = _Canvas(n, [c * 0.8 for c in BARK])

    def grow(x, y, a, ln, w, d):
        k = 5                                                                   # ветка из коротких звеньев — чуть кривая
        for i in range(k):
            a += r.uniform(-0.16, 0.16)
            if down:
                a += (math.pi / 2 - a) * 0.12
            x1, y1 = x + math.cos(a) * ln / k, y + math.sin(a) * ln / k
            ww = w * (1 - 0.5 * i / k)
            cv.line(x, y, x1, y1, max(1.1, ww), _tone(r, BARK, 0.16, 0.03))
            if d > 0 and i > 0:
                for sd in ((-1, 1) if r.random() < 0.45 else (r.choice((-1, 1)),)):
                    grow(x1, y1, a + sd * r.uniform(0.42, 0.85), ln * r.uniform(0.42, 0.6), ww * 0.62, d - 1)
            x, y = x1, y1
        cv.stamp(x, y, a, n * 0.013, _ovate(0.42), (0.46, 0.27, 0.2), vein=0.0)
    if down:
        for s in range(9):
            grow(n * (0.07 + 0.107 * s) + r.uniform(-8, 8), n * 0.01, math.pi / 2 + r.uniform(-0.1, 0.1), n * r.uniform(0.7, 0.92), n * 0.006, 1)
    else:
        for i in range(first):
            grow(n / 2, n / 2, 2 * math.pi * i / first + r.uniform(-0.3, 0.3), n * reach * r.uniform(0.8, 1.0), n * 0.011, depth)
    return cv


def bake_bare():
    import posht_tex as T
    img = np.zeros((ROWS * CELL, COLS * CELL, 4), np.float32)
    for i, name in enumerate(CELLS):
        r = random.Random(300 + i)
        cv = (globals()["cell_" + name](CELL, random.Random(100 + i)) if name in ("needle", "thuja")
              else _twigs(CELL, r, 0.46, 9, 1, down=True) if name == "willow"
              else _twigs(CELL, r, 0.45, {"small": 8, "grape": 5}.get(name, 7), 2))
        y, x = (i // COLS) * CELL, (i % COLS) * CELL
        a = cv.a.copy()
        a[:3], a[-3:], a[:, :3], a[:, -3:] = 0, 0, 0, 0
        img[y:y + CELL, x:x + CELL, :3] = np.clip(cv.rgb, 0, 1)
        img[y:y + CELL, x:x + CELL, 3] = a
        print("BARE", name, "покрытие", round(float((a > 0.5).mean()), 3))
    T.write_png(TEX_BARE, (img * 255 + 0.5).astype(np.uint8))


# ======================================================================== геометрия
def cell_uv(cell):
    """Прямоугольник клетки (u0, v0, u1, v1); v снизу вверх. Отступ 1.5% — от протекания соседей."""
    i = CELLS.index(cell)
    e = 0.015
    c, r = i % COLS, i // COLS
    return (c + e) / COLS, 1 - (r + 1 - e) / ROWS, (c + 1 - e) / COLS, 1 - (r + e) / ROWS


def tint(key, r=None, gain=1.35, dv=0.13):
    c = L.hex_to_linear(L.PALETTE[key][0])[:3]
    if key in KEY_CELL:                                                          # зелень спокойнее палитры, тёмная — светлее
        lum = c[0] * 0.3 + c[1] * 0.59 + c[2] * 0.11
        c = [x + (lum - x) * 0.18 for x in c]
        gain *= {"LeafDeep": 1.9, "ThujaGreen": 1.6, "SpruceDeep": 1.25}.get(key, 1.0)
    k = gain * (1 + (r.uniform(-dv, dv) if r else 0))
    warm = r.uniform(-0.08, 0.12) if r else 0.0
    return (min(1.0, c[0] * k * (1 + warm)), min(1.0, c[1] * k), min(1.0, c[2] * k * (1 - warm)))


def _unit(r):
    z = r.uniform(-1, 1)
    a = r.uniform(0, 2 * math.pi)
    s = math.sqrt(1 - z * z)
    return Vector((s * math.cos(a), z, s * math.sin(a)))


def quad(d, center, ax, ay, cell, col, normals, ao, flip=False):
    """Квад center ± ax ± ay (локальные координаты D); uv: u вдоль ax, v вдоль ay. normals — 4 нормали или одна."""
    u0, v0, u1, v1 = cell_uv(cell)
    if flip:
        u0, u1 = u1, u0
    pts = [center - ax - ay, center + ax - ay, center + ax + ay, center - ax + ay]
    if not isinstance(normals, (list, tuple)):
        normals = [normals] * 4
    if not isinstance(ao, (list, tuple)):
        ao = [ao] * 4
    yaw = d._xf[-1][1]
    d.fol.append(([d.P(p) for p in pts], [(u0, v0), (u1, v0), (u1, v1), (u0, v1)],
                  [d._rot(n, yaw) for n in normals], [(*col, a) for a in ao]))


def ball(d, c, r, key, sc=(1, 1, 1), floor=None, cell=None, density=1.0, crown=None, size=None):
    """«Облако» листвы радиуса r: карточки по эллипсоиду, нормали — от центра облака (и кроны, если задана)."""
    rn = d.r
    cell = cell or d.leaf_cell or KEY_CELL.get(key) or ("blossom" if key in BLOSSOM else "broad")
    lod = d.lod
    s = size or min(1.3 * r, 0.42 + 0.42 * r)                                   # сторона карточки
    s *= (1.0, 1.4, 2.0)[lod]
    ell = Vector((r * sc[0], r * sc[1], r * sc[2]))
    area = 4 * math.pi * ((ell.x * ell.y) ** 1.6 / 3 + (ell.x * ell.z) ** 1.6 / 3 + (ell.y * ell.z) ** 1.6 / 3) ** (1 / 1.6)
    n = max((5, 3, 2)[lod], int(round((2.0, 1.5, 1.25)[lod] * density * area / (s * s))))
    c = Vector(c)
    cc = Vector(crown) if crown is not None else c
    for i in range(n):
        o = _unit(rn)
        rho = rn.uniform(0.45, 0.92) ** 0.8
        p = c + Vector((o.x * ell.x, o.y * ell.y, o.z * ell.z)) * rho
        if floor is not None and p.y - s * 0.3 < floor:
            p.y = floor + s * rn.uniform(0.3, 0.45)
        face = (o + _unit(rn) * 0.9).normalized()
        up = Vector((0, 1, 0)) if abs(face.y) < 0.95 else Vector((1, 0, 0))
        ax = up.cross(face).normalized()
        ay = face.cross(ax)
        if cell not in ("willow", "thuja"):                                     # у направленных рисунков верх остаётся верхом
            t = rn.uniform(0, 2 * math.pi)
            ax, ay = ax * math.cos(t) + ay * math.sin(t), ay * math.cos(t) - ax * math.sin(t)
        h = s * 0.5 * rn.uniform(0.85, 1.15)
        ax, ay = ax * h, ay * h
        nr = []
        ao = []
        for q in (p - ax - ay, p + ax - ay, p + ax + ay, p - ax + ay):
            v = (q - c) * 0.6 + (q - cc) * 0.4 + Vector((0, 0.18 * r, 0))
            nr.append(v.normalized() if v.length > 1e-4 else Vector((0, 1, 0)))
            e = (q - cc)
            up_k = max(0.0, min(1.0, 0.5 + 0.5 * e.y / max(0.2, ell.y * (1 if crown is None else 1.8))))
            ao.append(max(0.25, min(1.0, (0.45 + 0.55 * rho) * (0.62 + 0.38 * up_k))))
        quad(d, p, ax, ay, cell, tint(key, rn), nr, ao, rn.random() < 0.5)


def spruce(d, h=5.5, r0=1.35, y0=0.5, keys=("SpruceBlue", "SpruceDeep")):
    """Ель: ярусы свисающих лап вокруг ствола."""
    rn = d.r
    tiers = (22, 11, 6)[d.lod]
    for i in range(tiers):
        t = i / (tiers - 1)
        y = y0 + (h - 0.55 - y0) * t
        r = (r0 * (1 - t) ** 0.85 + 0.16) * rn.uniform(0.92, 1.08)
        n = max(4, int(round((13, 9, 6)[d.lod] * (1 - 0.4 * t))))
        for j in range(n):
            a = 2 * math.pi * j / n + i * 0.61 + rn.uniform(-0.12, 0.12)
            out = Vector((math.cos(a), 0, math.sin(a)))
            side = Vector((-math.sin(a), 0, math.cos(a)))
            droop = 0.42 - 0.75 * t + rn.uniform(-0.08, 0.08)                   # низ свисает, верх смотрит вверх
            dr = (out * math.cos(droop) - Vector((0, math.sin(droop), 0))).normalized()
            roll = rn.uniform(-0.35, 0.35)
            nn = side.cross(dr).normalized()
            if nn.y < 0:
                nn = -nn
            sd = (side * math.cos(roll) + nn * math.sin(roll)).normalized()
            w = r * (0.62, 0.8, 1.1)[d.lod] * (1 + 0.35 * t)
            cn = Vector((0, y, 0)) + dr * r * 0.52
            col = tint(keys[(i + j) % 2], rn, 1.5)
            nrm = (out * 0.75 + Vector((0, 0.65, 0))).normalized()
            quad(d, cn, dr * r * 0.52, sd * w * 0.5, "needle", col, nrm, [0.42, 1.0, 1.0, 0.42], False)
    for k in range(3 if d.lod < 2 else 2):                                      # макушка
        a = k * math.pi / 3
        sd = Vector((math.cos(a), 0, math.sin(a)))
        quad(d, Vector((0, h - 0.4, 0)), Vector((0, 0.45, 0)), sd * 0.2, "needle", tint(keys[0], rn, 1.6), Vector((0, 1, 0)), 1.0)


def strands(d, c, rx, n, ln0, ln1, keys, w=0.85):
    """Плакучие пряди ивы по кругу радиуса rx вокруг c."""
    rn = d.r
    n = max(5, int(n * (1.0, 0.55, 0.3)[d.lod]))
    w *= (1.0, 1.4, 2.0)[d.lod]
    c = Vector(c)
    for i in range(n):
        a = 2 * math.pi * i / n + rn.uniform(-0.15, 0.15)
        rr = rx * rn.uniform(0.6, 1.0)
        ln = rn.uniform(ln0, ln1)
        out = Vector((math.cos(a), 0, math.sin(a)))
        yaw = a + math.pi / 2 + rn.uniform(-0.7, 0.7)
        sd = Vector((math.cos(yaw), 0, math.sin(yaw)))
        p = c + out * rr - Vector((0, ln / 2 - 0.3, 0))
        quad(d, p, sd * w * 0.5, Vector((0, ln / 2, 0)) - out * 0.12, "willow", tint(rn.choice(keys), rn),
             (out + Vector((0, 0.45, 0))).normalized(), [0.7, 0.7, 0.95, 0.95], rn.random() < 0.5)


def attach(ob, fol):
    """Дописать карточки в готовый меш: общий меш с UVMap, цветом вершин и своими нормалями."""
    me = ob.data
    verts = [tuple(v.co) for v in me.vertices]
    faces = [tuple(p.vertices) for p in me.polygons]
    midx = [p.material_index for p in me.polygons]
    base_n = [[tuple(me.corner_normals[i].vector) for i in p.loop_indices] for p in me.polygons]   # сглаживание ствола сохраняется
    mats = list(me.materials)
    slot = len(mats)
    corners_uv, corners_c, corners_n = [], [], []
    uv0 = me.uv_layers.get("UVMap")                       # у моделей с текстурами рисунок уже разложен — не терять
    for p, nn in zip(me.polygons, base_n):
        for k in range(len(p.vertices)):
            corners_uv.append(tuple(uv0.data[p.loop_indices[k]].uv) if uv0 else (0.0, 0.0))
            corners_c.append((1.0, 1.0, 1.0, 1.0))
            corners_n.append(nn[k])
    for pts, uvs, nrm, cols in fol:
        i0 = len(verts)
        verts.extend(tuple(L.U(*p)) for p in pts)
        faces.append((i0, i0 + 1, i0 + 2, i0 + 3))
        midx.append(slot)
        corners_uv.extend(uvs)
        corners_c.extend(cols)
        corners_n.extend(tuple(L.U(*n)) for n in nrm)
    name = me.name
    m2 = bpy.data.meshes.new(name + "_f")
    m2.from_pydata(verts, [], faces)
    for m in mats:
        m2.materials.append(m)
    fm = bpy.data.materials.get(MAT) or bpy.data.materials.new(MAT)
    m2.materials.append(fm)
    uv = m2.uv_layers.new(name="UVMap")
    ca = m2.color_attributes.new(name="Col", type="FLOAT_COLOR", domain="CORNER")
    uv.data.foreach_set("uv", [x for t in corners_uv for x in t])
    ca.data.foreach_set("color", [x for t in corners_c for x in t])
    m2.polygons.foreach_set("material_index", midx)
    m2.polygons.foreach_set("use_smooth", [True] * len(faces))
    m2.update()
    m2.normals_split_custom_set(corners_n)
    ob.data = m2
    bpy.data.meshes.remove(me)
    m2.name = name
    return ob


if __name__ == "__main__":
    bake()
