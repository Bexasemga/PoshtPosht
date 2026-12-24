"""Декор вокруг базара Чорсу: растения, арык, уличная мебель, гирлянды, ярмарка, оптовка, транспорт/жизнь.

Запуск (headless, Blender 4.x):
  Blender -b -P generate_props.py                -- stats   (по умолчанию: сборка + таблица треугольников)
  Blender -b -P generate_props.py -- export       (FBX -> Assets/_Project/Art/Models/Environment/Props/)
  Blender -b -P generate_props.py -- render       (превью -> Blender/Renders/props/)
  Blender -b -P generate_props.py -- export Bench Bin   (только перечисленные модели)

Соглашения (как в generate_chorsu / generate_market):
- Строим в координатах Unity (x вправо, y вверх, z вперёд = «лицо» модели), в Blender — через L.U().
- Pivot — на земле в центре основания (y = 0). Исключения: гирлянды — pivot в левой точке подвеса,
  верёвка идёт по +X на 8 м и провисает вниз (y < 0); арык — модуль 4 м по Z (z = -2..+2), стыкуется торцами.
- Цвета — только ключи posht_lib.PALETTE (новые — блок «# --- декор»); при экспорте palettize -> атлас.
- LOD0/LOD1 у всех, LOD2 у крупных. Объекты в FBX: SM_<Имя>_LOD<n>.
- Идемпотентно: каждый FBX собирается в чистой сцене (read_factory_settings), имена без .001.
Зависит только от posht_lib и MB из generate_chorsu (export_assets.py не импортируем).
"""
import math
import os
import random
import sys
import zlib
from contextlib import contextmanager

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import bmesh  # noqa: E402
import bpy  # noqa: E402
from mathutils import Vector  # noqa: E402

import posht_foliage as FO  # noqa: E402
import posht_lib as L  # noqa: E402
import posht_text as TX  # noqa: E402
from generate_chorsu import MB, UP, dir_, right_  # noqa: E402

OUT_DIR = os.path.join(L.UNITY_MODELS, "Environment", "Props")
RENDER_SUB = "props"


# ===================================================================== кит: примитивы в координатах Unity
class D(MB):
    """Накопитель меша с ключами палитры по имени, локальными трансформами (at) и уровнем LOD."""

    def __init__(self, lod=0, seed=0):
        super().__init__()
        self.lod = lod
        self.keys = []
        self.r = random.Random(seed)
        self._xf = [(Vector((0, 0, 0)), 0.0)]
        self.fol = []             # карточки листвы (posht_foliage) — добавляются в меш в finish_obj
        self.leaf_cell = None     # рисунок листа для всех облаков модели (None — по ключу палитры)
        self.crown = None         # центр общей кроны: нормали облаков тянутся от него

    # --- служебное
    def k(self, key):
        if key not in L.PALETTE:
            raise KeyError(f"нет ключа палитры {key}")
        if key not in self.keys:
            self.keys.append(key)
        return self.keys.index(key)

    def seg(self, n):
        return max(3, int(round(n * (1.0, 0.6, 0.45)[self.lod])))

    @staticmethod
    def _rot(v, yaw):
        v = Vector(v)
        return right_(yaw) * v.x + UP * v.y + dir_(yaw) * v.z

    def P(self, p):
        o, y = self._xf[-1]
        return o + self._rot(p, y)

    @contextmanager
    def at(self, origin=(0, 0, 0), yaw=0.0):
        o0, y0 = self._xf[-1]
        self._xf.append((o0 + self._rot(origin, y0), y0 + yaw))
        try:
            yield self
        finally:
            self._xf.pop()

    def face(self, pts, mi, out=None):  # все MB-примитивы идут через face -> трансформ применяется здесь
        y = self._xf[-1][1]
        return MB.face(self, [self.P(p) for p in pts], mi, None if out is None else self._rot(out, y))

    # --- примитивы (key — ключ палитры)
    def bx(self, c, s, key, yaw=0.0):
        self.box(Vector(c), s, self.k(key), yaw)

    def obox(self, c, axes, key):
        c = Vector(c)
        ax = [Vector(a) for a in axes]
        mi = self.k(key)
        for i in range(3):
            for s in (-1, 1):
                n = ax[i] * s
                a, b = ax[(i + 1) % 3], ax[(i + 2) % 3]
                self.face([c + n + a + b, c + n - a + b, c + n - a - b, c + n + a - b], mi, out=n)

    def beam(self, p0, p1, w, h, key, up=(0, 1, 0)):
        """Брус p0->p1 сечением w (вбок) x h (вверх)."""
        p0, p1 = Vector(p0), Vector(p1)
        d = p1 - p0
        side = d.cross(Vector(up))
        if side.length < 1e-6:
            side = d.cross(Vector((1, 0, 0)))
        side = side.normalized() * (w / 2)
        upv = side.cross(d).normalized() * (h / 2)
        self.obox((p0 + p1) / 2, [d / 2, upv, side], key)

    def tb(self, p0, p1, r, segs, key, r1=None, cap=True):
        """Труба/конус p0->p1 (радиус r у p0, r1 у p1)."""
        L.bm_cyl(self.bm, L.U(*self.P(p0)), L.U(*self.P(p1)), r, segs, self.k(key), radius1=r1, cap=cap)

    def tb_in(self, p0, p1, r, segs, key, r1=None):
        """Внутренняя стенка трубы: грани смотрят внутрь (у tb они всегда наружу — раструб изнутри был бы прозрачным)."""
        n = len(self.bm.faces)
        self.tb(p0, p1, r, segs, key, r1=r1, cap=False)
        self.bm.faces.ensure_lookup_table()
        bmesh.ops.reverse_faces(self.bm, faces=[self.bm.faces[i] for i in range(n, len(self.bm.faces))])

    def cyl_y(self, base, r, h, segs, key, r1=None, cap=True):
        b = Vector(base)
        self.tb(b, b + Vector((0, h, 0)), r, segs, key, r1=r1, cap=cap)

    def _place(self, t, c, r, sc, jit, floor, key, ceil=None):
        c = Vector(c)
        for v in t.verts:
            a = Vector((v.co.x, v.co.z, v.co.y))  # swap y<->z: полюс по Unity Y (+ компенсирует зеркало U)
            f = 1.0 + (self.r.uniform(-jit, jit) if jit else 0.0)
            p = c + Vector((a.x * sc[0], a.y * sc[1], a.z * sc[2])) * (r * f)
            if floor is not None and p.y < floor:
                p.y = floor
            if ceil is not None and p.y > ceil:
                p.y = ceil
            v.co = L.U(*self.P(p))
        L._commit(self.bm, t, self.k(key))

    def bl(self, c, r, key, sub=1, sc=(1, 1, 1), jit=0.12, floor=None):
        """«Облако» листвы: карточки с листьями (posht_foliage); мелочь и не-листва — икосфера с шумом радиуса."""
        if key in FO.KEY_CELL and r * max(sc) >= FO.MIN_R:
            FO.ball(self, c, r, key, sc, floor, crown=self.crown)
            return
        t = bmesh.new()
        bmesh.ops.create_icosphere(t, subdivisions=sub + 1, radius=1.0)  # в bmesh 1 = голый икосаэдр (20)
        self._place(t, c, r, sc, jit, floor, key)

    def bloom(self, c, r, key, kind="ball", eye="Marigold"):
        """Головка цветка: ball — шапка мелких цветков (герань, роза), tulip — бокал из лепестков, star — раскрытый цветок. Вдали — комочек."""
        c = Vector(c)
        if self.lod:
            t = bmesh.new()
            bmesh.ops.create_icosphere(t, subdivisions=1, radius=1.0)
            self._place(t, c, r, (1, 1.35, 1) if kind == "tulip" else (1, 0.85, 1), 0.08, None, key)
            return
        q0 = self.r.uniform(0, 6.28)
        mi = self.k(key)
        if kind == "tulip":
            for row, (n, rr) in enumerate(((3, 0.78), (3, 0.95))):
                for i in range(n):
                    a = q0 + 2 * math.pi * (i + 0.5 * row) / n
                    d, s = Vector((math.cos(a), 0, math.sin(a))), Vector((-math.sin(a), 0, math.cos(a)))
                    rows = [(0.0, 0.15, 0.2), (0.75, 0.62, rr), (1.5, 0.5, rr * 0.92), (2.1, 0.02, rr * 0.75)]   # высота, полуширина, вылет
                    P = [(c + Vector((0, (h - 0.9) * r, 0)) + d * (o * r) - s * (w * r), c + Vector((0, (h - 0.9) * r, 0)) + d * ((o + 0.12) * r) , c + Vector((0, (h - 0.9) * r, 0)) + d * (o * r) + s * (w * r)) for h, w, o in rows]
                    for A, B in zip(P, P[1:]):
                        for k in (0, 1):
                            f = [A[k], A[k + 1], B[k + 1], B[k]]
                            self.face(f, mi, out=d)
                            self.face([p - d * (0.05 * r) for p in f], mi, out=-d)
            return
        m = 9 if kind == "ball" else 1
        for j in range(m):
            t = (j + 0.5) / m
            y = 1 - 1.25 * t if m > 1 else 1.0
            a = q0 + j * 2.4
            N = Vector((math.sqrt(max(0.0, 1 - y * y)) * math.cos(a), y, math.sqrt(max(0.0, 1 - y * y)) * math.sin(a))) if m > 1 else Vector((0.25 * math.cos(q0), 1, 0.25 * math.sin(q0))).normalized()
            U = N.cross(Vector((0.3, 0.2, 0.9))).normalized(); V = U.cross(N)
            o, pr = c + N * (r * (0.72 if m > 1 else 0.1)), r * (0.62 if m > 1 else 1.15)
            for i in range(5):
                b0 = q0 * j + 2 * math.pi * i / 5
                e = lambda q, k, up: o + (U * math.cos(q) + V * math.sin(q)) * (pr * k) + N * (pr * up)
                f = [o, e(b0 - 0.5, 0.68, 0.18), e(b0, 1.0, 0.3), e(b0 + 0.5, 0.68, 0.18)]
                self.face(f, mi, out=N)
                self.face([p - N * (0.03 * r) for p in f], mi, out=-N)
            self.face([o + N * (0.05 * pr) + (U * math.cos(q) + V * math.sin(q)) * (0.2 * pr) for q in (0, 1.26, 2.51, 3.77, 5.03)], self.k(eye if m == 1 else "FlowerYellow"), out=N)
        if m > 1:
            t = bmesh.new()
            bmesh.ops.create_icosphere(t, subdivisions=1, radius=1.0)
            self._place(t, c, r * 0.7, (1, 0.9, 1), 0.05, None, key)

    def sp(self, c, r, key, segs=8, rings=5, sc=(1, 1, 1), jit=0.0, floor=None, ceil=None):
        t = bmesh.new()
        bmesh.ops.create_uvsphere(t, u_segments=segs, v_segments=rings, radius=1.0)
        self._place(t, c, r, sc, jit, floor, key, ceil)

    def card(self, pts, key, th=0.004):
        """Двусторонний полигон (флажки, ткань): лицо + оборот со сдвигом th."""
        P = [Vector(p) for p in pts]
        n = (P[1] - P[0]).cross(P[2] - P[0]).normalized()
        mi = self.k(key)
        self.face(P, mi, out=n)
        self.face([p - n * th for p in reversed(P)], mi, out=-n)

    def slab(self, poly2, z0, z1, key, key_side=None):
        """Плоский контур (x, y), выдавленный по z от z0 до z1."""
        self.prism(poly2, lambda u, y, d: Vector((u, y, d)), z0, z1, self.k(key),
                   None if key_side is None else self.k(key_side))

    def ring(self, c, r, tr, n, key, sides=3, axis="x"):
        """Обод (колесо) из коротких труб; axis — ось вращения."""
        c = Vector(c)
        pts = []
        for i in range(n):
            a = 2 * math.pi * i / n
            s, co = r * math.sin(a), r * math.cos(a)
            pts.append(c + (Vector((0, s, co)) if axis == "x" else Vector((s, co, 0)) if axis == "z" else Vector((s, 0, co))))
        for i in range(n):
            self.tb(pts[i], pts[(i + 1) % n], tr, sides, key, cap=False)

    def wheel(self, c, r, w, segs, key, hub_key=None, hub_r=None, axis="x"):
        """Сплошное колесо-цилиндр + колпак."""
        c = Vector(c)
        a = Vector((1, 0, 0)) if axis == "x" else Vector((0, 0, 1))
        self.tb(c - a * (w / 2), c + a * (w / 2), r, segs, key)
        if hub_key:
            hr = hub_r or r * 0.45
            self.tb(c - a * (w / 2 + 0.012), c + a * (w / 2 + 0.012), hr, max(4, segs // 2), hub_key)

    def finish_obj(self, name, col):
        ob = self.finish(name, col, self.keys)
        return FO.attach(ob, self.fol) if self.fol else ob


def parab(t, sag):
    """Провис гирлянды/верёвки: 0 на концах, -sag в середине."""
    return -sag * 4.0 * t * (1.0 - t)


def two_center_arch(w, c, spring, n, k=1.0):
    """Стрельчатая арка (два центра ±c) полушириной w: точки слева -> вершина -> справа. k — сжатие подъёма."""
    R = w + c
    phimax = math.acos(c / R)
    left = [(c - R * math.cos(phimax * i / n), spring + k * R * math.sin(phimax * i / n)) for i in range(n + 1)]
    left[-1] = (0.0, left[-1][1])
    right = [(-x, y) for x, y in reversed(left[:-1])]
    return left + right


# ===================================================================== растения
def b_mulberry(d):
    """Тутовник (шелковица): короткий побелённый ствол с «кулаком» обрезки, широкая округлая крона, ягоды."""
    lod = d.lod
    sg = (7, 5, 4)[lod]
    d.tb((0, 0, 0), (0.04, 1.0, 0.02), 0.3, sg, "Cream", r1=0.25)          # побелка ствола — примета улиц
    d.tb((0.04, 1.0, 0.02), (0.14, 2.05, -0.02), 0.25, sg, "WoodMid", r1=0.21)
    if lod < 2:
        d.bl((0.14, 2.1, -0.02), 0.3, "WoodMid", sub=0, sc=(1, 0.75, 1), jit=0.15)
        d.tb((0.0, 0.14, 0.0), (0.42, 0.08, 0.18), 0.11, 4, "WoodMid", r1=0.04)  # корни
        d.tb((0.0, 0.14, 0.0), (-0.35, 0.08, -0.3), 0.1, 4, "WoodMid", r1=0.04)
    branches = [(1.45, 3.25, 0.5), (-1.35, 3.35, -0.35), (0.25, 3.5, -1.35), (-0.35, 3.45, 1.3), (0.8, 3.9, -0.5)]
    for b in branches[:(5, 3, 0)[lod]]:
        d.tb((0.14, 2.05, -0.02), b, 0.11, (5, 4, 3)[lod], "WoodMid", r1=0.05)
    d.crown = (0.1, 3.4, 0.0)
    crown = [((0.1, 3.7, 0.0), 1.45, "Leaf"), ((1.35, 3.25, 0.5), 1.05, "LeafBright"),
             ((-1.3, 3.35, -0.3), 1.1, "LeafBright"), ((0.25, 3.45, -1.3), 1.0, "LeafDeep"),
             ((-0.35, 3.4, 1.3), 1.0, "Leaf"), ((0.65, 4.35, -0.2), 0.95, "LeafBright"),
             ((-0.65, 4.25, 0.45), 0.9, "Leaf"), ((1.05, 3.0, -0.95), 0.78, "LeafDeep"),
             ((-1.05, 2.95, 0.95), 0.78, "LeafDeep"), ((1.0, 3.3, 1.1), 0.7, "LeafBright")]
    n = (10, 6, 3)[lod]
    for i, (c, r, key) in enumerate(crown[:n]):
        d.bl(c, r * (1.0 if lod < 2 else 1.15), key, sub=1 if lod == 0 or (lod == 1 and i < 3) else 0, sc=(1, 0.8, 1), jit=0.14)
    if lod == 0:  # ягоды-«капли» на нижней стороне кроны
        for i in range(12):
            c, r, _ = crown[1 + i % 6]
            a = d.r.uniform(0, 2 * math.pi)
            p = Vector(c) + Vector((math.cos(a) * r * 0.85, -r * 0.45, math.sin(a) * r * 0.85))
            d.bl(p, 0.075, "GrapeDark" if i % 3 else "RosePink", sub=0, sc=(1, 1.3, 1), jit=0.1)


def b_aivan(d):
    """Виноградный айван-навес 4x3 м, высота 2.6: столбы, балки, решётка, лоза, листва, гроздья."""
    lod = d.lod
    H = 2.6
    posts = [(-1.9, -1.4), (0.0, -1.4), (1.9, -1.4), (-1.9, 1.4), (0.0, 1.4), (1.9, 1.4)]
    if lod == 2:
        posts = [p for p in posts if p[0] != 0.0]
    for x, z in posts:
        d.bx((x, H / 2, z), (0.14, H, 0.14), "WoodMid")
        if lod == 0:
            d.bx((x, 0.06, z), (0.22, 0.12, 0.22), "Concrete")          # бетонная пятка
    for z in (-1.4, 1.4):
        d.bx((0, H + 0.08, z), (4.2, 0.16, 0.12), "WoodDark")
    if lod < 2:
        for x in (-1.9, -0.95, 0.0, 0.95, 1.9):
            d.bx((x, H + 0.2, 0), (0.08, 0.08, 3.3), "WoodDark")
    if lod == 0:
        for i in range(7):
            d.bx((0, H + 0.27, -1.5 + i * 0.5), (4.3, 0.04, 0.04), "WoodLight")
        # лоза: штамб вьётся по двум столбам и уходит на решётку
        for (x, z), sgn in (((-1.9, 1.4), 1), ((1.9, -1.4), -1)):
            pts = [Vector((x + 0.1 * math.cos(i * 1.6) * sgn, 0.06 + i * (H - 0.06) / 5, z + 0.1 * math.sin(i * 1.6))) for i in range(6)]
            pts.append(Vector((x + sgn * 0.7, H + 0.32, z - sgn * 0.4)))
            pts.append(Vector((x + sgn * 1.6, H + 0.34, z - sgn * 0.7)))
            for a, b in zip(pts, pts[1:]):
                d.tb(a, b, 0.055, 5, "WoodMid", r1=0.045)
    # листва — плоские облака поверх решётки + свесы по краям
    sub = 1 if lod == 0 else 0
    rr = random.Random(5)
    nx, nz = ((5, 4), (4, 3), (2, 2))[lod]
    for i in range(nx):
        for j in range(nz):
            if lod == 0 and rr.random() < 0.18:
                continue
            x = -1.75 + 3.5 * i / max(1, nx - 1) + rr.uniform(-0.15, 0.15)
            z = -1.2 + 2.4 * j / max(1, nz - 1) + rr.uniform(-0.15, 0.15)
            r = (0.62, 0.85, 1.3)[lod] * rr.uniform(0.9, 1.1)
            d.bl((x, H + 0.3 + rr.uniform(0.0, 0.25), z), r, rr.choice(["Leaf", "LeafBright", "LeafBright", "LeafDeep"]),
                 sub=sub, sc=(1, rr.uniform(0.4, 0.6), 1), jit=0.2)
    if lod < 2:
        for x, z in ((-2.0, 1.45), (2.0, -1.45), (-0.95, -1.5), (1.0, 1.5))[:(4, 2)[lod]]:
            d.bl((x, H - 0.05, z), 0.42, "LeafDeep", sub=sub, sc=(1, 0.9, 0.6), jit=0.18)
    # гроздья висят под решёткой
    n = (14, 6, 0)[lod]
    for i in range(n):
        x = -1.6 + (i % 7) * 0.53 + rr.uniform(-0.1, 0.1)
        z = (-0.75 if i < 7 else 0.65) + rr.uniform(-0.25, 0.25)
        key = "GrapeGreen" if i % 2 == 0 else "GrapeDark"
        d.bl((x, H + 0.02, z), 0.14, key, sub=0, sc=(0.85, 1.2, 0.85), jit=0.12)
        if lod == 0:
            d.bl((x, H - 0.2, z), 0.095, key, sub=0, sc=(0.8, 1.3, 0.8), jit=0.12)
            d.bx((x, H + 0.17, z), (0.015, 0.1, 0.015), "Stem")


def b_flowerbed(d):
    """Клумба с розами 2.4x1.2: бетонный бордюр с побелкой, земля, 5 кустов."""
    lod = d.lod
    W, Dp, h = 2.4, 1.2, 0.26
    for z in (-Dp / 2 + 0.06, Dp / 2 - 0.06):
        d.bx((0, h / 2, z), (W, h, 0.12), "Concrete")
    for x in (-W / 2 + 0.06, W / 2 - 0.06):
        d.bx((x, h / 2, 0), (0.12, h, Dp - 0.24), "Concrete")
    if lod == 0:  # побелённый верх бордюра
        d.bx((0, h + 0.01, Dp / 2 - 0.06), (W + 0.004, 0.02, 0.124), "Cream")
        d.bx((0, h + 0.01, -Dp / 2 + 0.06), (W + 0.004, 0.02, 0.124), "Cream")
    d.bx((0, h - 0.04, 0), (W - 0.24, 0.08, Dp - 0.24), "Soil")
    bushes = [(-0.8, 0.15), (-0.3, -0.2), (0.25, 0.18), (0.75, -0.15), (-0.75, -0.25)]
    roses = ["RoseRed", "RosePink", "RoseRed", "Cream", "RosePink"]
    for i, (x, z) in enumerate(bushes[:(5, 4)[lod]]):
        r = 0.27 + 0.03 * (i % 2)
        d.bl((x, h + 0.2, z), r, "LeafDeep" if i % 2 else "Leaf", sub=1 if lod == 0 else 0, sc=(1, 0.85, 1),
             jit=0.15, floor=h)
        for j in range((3, 2)[lod]):
            a = j * 2.2 + i
            p = (x + math.cos(a) * r * 0.7, h + 0.2 + r * 0.62 + 0.03 * (j % 2), z + math.sin(a) * r * 0.7)
            d.bloom(p, 0.06, roses[(i + j) % 5])


def _pot_flowers(d, top, spread, colors, n_fl, sub):
    d.bl((0, top + 0.1, 0), spread, "Leaf", sub=sub, sc=(1.15, 0.7, 1.15), jit=0.15, floor=top)
    if d.lod == 0:
        d.bl((spread * 0.6, top + 0.08, -spread * 0.4), spread * 0.55, "LeafBright", sub=0, jit=0.15, floor=top)
        d.bl((-spread * 0.55, top + 0.07, spread * 0.45), spread * 0.5, "LeafDeep", sub=0, jit=0.15, floor=top)
    for i in range(n_fl):
        a = i * 2.4
        rr = spread * (0.55 if i % 2 else 0.2)
        d.tb((rr * 0.5 * math.cos(a), top + 0.12, rr * 0.5 * math.sin(a)),
             (rr * math.cos(a), top + 0.24, rr * math.sin(a)), 0.008, 3, "Stem") if d.lod == 0 else None
        d.bloom((rr * math.cos(a), top + spread * 0.55 + 0.08, rr * math.sin(a)), 0.068, colors[i % len(colors)])


def b_pot_a(d):
    """Герань в терракотовом горшке."""
    s = d.seg(10)
    d.cyl_y((0, 0, 0), 0.13, 0.24, s, "Terracotta", r1=0.165)
    d.cyl_y((0, 0.22, 0), 0.18, 0.06, s, "Terracotta")
    d.cyl_y((0, 0.27, 0), 0.16, 0.005, s, "Soil")
    _pot_flowers(d, 0.27, 0.2, ["ClothRed", "RoseRed"], (5, 3)[d.lod], 1 if d.lod == 0 else 0)


def b_pot_b(d):
    """Герань в глазурованной бирюзовой куза-вазе (риштанская керамика)."""
    s = d.seg(10)
    d.cyl_y((0, 0, 0), 0.11, 0.03, s, "Turquoise")
    d.cyl_y((0, 0.03, 0), 0.12, 0.13, s, "Turquoise", r1=0.18)
    d.cyl_y((0, 0.16, 0), 0.18, 0.16, s, "Turquoise", r1=0.13)
    if d.lod == 0:
        d.cyl_y((0, 0.155, 0), 0.183, 0.03, s, "Gold")
    d.cyl_y((0, 0.32, 0), 0.14, 0.04, s, "MarketBlue")
    d.cyl_y((0, 0.355, 0), 0.125, 0.005, s, "Soil")
    _pot_flowers(d, 0.36, 0.18, ["RosePink", "Cream"], (5, 3)[d.lod], 1 if d.lod == 0 else 0)


def b_pot_c(d):
    """Герань в крашеном ведре (как на махаллинских подоконниках) с дужкой."""
    s = d.seg(10)
    d.cyl_y((0, 0, 0), 0.14, 0.28, s, "MarketBlue", r1=0.17)
    d.cyl_y((0, 0.27, 0), 0.175, 0.025, s, "Metal")
    d.cyl_y((0, 0.29, 0), 0.165, 0.004, s, "Soil")
    if d.lod == 0:
        pts = [Vector((-0.17 * math.cos(math.pi * i / 6), 0.26 + 0.17 * math.sin(math.pi * i / 6) * 0.6, 0)) for i in range(7)]
        for a, b in zip(pts, pts[1:]):
            d.tb(a, b, 0.006, 3, "Metal", cap=False)
    _pot_flowers(d, 0.29, 0.21, ["RoseRed", "Cream", "ClothRed"], (6, 3)[d.lod], 1 if d.lod == 0 else 0)


def b_boxwood(d):
    """Стриженый шар самшита ~0.9 м."""
    d.bl((0, 0.42, 0), 0.5, "LeafDeep", sub=1, sc=(1, 0.86, 1), jit=0.07, floor=0.0)
    if d.lod == 0:
        for i in range(6):
            a = i * 1.05
            yy = 0.42 + 0.3 * math.sin(i * 1.7)
            rr = math.sqrt(max(0.0, 0.5 ** 2 - (yy - 0.42) ** 2 / 0.74))
            d.bl((rr * math.cos(a) * 0.92, yy, rr * math.sin(a) * 0.92), 0.17, "Leaf" if i % 2 else "LeafBright",
                 sub=0, jit=0.1, floor=0.0)


def b_oleander(d):
    """Олеандр в деревянной кадке с обручами."""
    lod = d.lod
    s = d.seg(10)
    d.cyl_y((0, 0, 0), 0.23, 0.25, s, "WoodMid", r1=0.27)
    d.cyl_y((0, 0.25, 0), 0.27, 0.25, s, "WoodMid", r1=0.25)
    for y in (0.07, 0.43):
        d.cyl_y((0, y, 0), 0.258 + (0.012 if y < 0.2 else 0.005), 0.035, s, "CastIron", cap=False)
    d.cyl_y((0, 0.47, 0), 0.24, 0.005, s, "Soil")
    tips = [(0.25, 1.35, 0.1), (-0.22, 1.45, -0.12), (0.05, 1.6, 0.2), (-0.1, 1.3, 0.28), (0.18, 1.25, -0.28)]
    for t in tips[:(5, 3)[lod]]:
        d.tb((t[0] * 0.2, 0.47, t[2] * 0.2), t, 0.022, 4, "WoodMid", r1=0.012)
    leaves = ["LeafDeep", "Leaf", "LeafDeep", "Olive", "Leaf"]
    for i, t in enumerate(tips[:(5, 3)[lod]]):
        d.bl((t[0], t[1] - 0.12, t[2]), 0.26, leaves[i], sub=0, sc=(0.85, 1.25, 0.85), jit=0.2)
        for j in range((3, 1)[lod]):
            a = j * 2.1 + i
            d.bl((t[0] + 0.15 * math.cos(a), t[1] + 0.05 + 0.04 * j, t[2] + 0.15 * math.sin(a)), 0.07,
                 "RosePink" if (i + j) % 3 else "Cream", sub=0, sc=(1, 0.75, 1), jit=0.1)


# ===================================================================== растения v2
def b_spruce(d):
    """Голубая ель ~5.5 м (как у ташкентских учреждений и в скверах): ярусы свисающих лап, ствол внизу, шишки."""
    d.tb((0, 0, 0), (0, 1.2, 0), 0.16, (7, 5, 4)[d.lod], "WoodMid", r1=0.12)
    if d.lod < 2:
        d.tb((0, 1.2, 0), (0, 5.0, 0), 0.12, 5, "WoodDark", r1=0.02, cap=False)
    FO.spruce(d)
    if d.lod == 0:
        for i in range(8):
            a = i * 2.39
            y = 2.6 + (i % 4) * 0.5
            r = 0.95 - (i % 4) * 0.17
            d.sp((math.cos(a) * r, y, math.sin(a) * r), 0.06, "WoodMid", segs=6, rings=4, sc=(0.8, 1.8, 0.8))


def b_thuja(d):
    """Колонновидная туя ~3.2 м: плотная «свеча» из вытянутых облаков."""
    lod = d.lod
    d.tb((0, 0, 0), (0, 0.35, 0), 0.08, 5, "WoodMid", r1=0.07)
    parts = [(0.75, 0.5), (1.35, 0.52), (1.95, 0.46), (2.5, 0.37), (2.95, 0.25)]
    sub = 1 if lod == 0 else 0
    for i, (y, r) in enumerate(parts[:(5, 5, 3)[lod]]):
        d.bl((d.r.uniform(-0.04, 0.04), y, d.r.uniform(-0.04, 0.04)), r * (1.0 if lod < 2 else 1.2),
             "ThujaGreen" if i % 2 == 0 else "LeafDeep", sub=sub, sc=(1, 1.45, 1), jit=0.1, floor=0.25)
    if lod == 0:
        for i in range(6):
            a = i * 1.05
            y = 0.9 + i * 0.35
            r = 0.42 - i * 0.04
            d.bl((math.cos(a) * r, y, math.sin(a) * r), 0.16, "Olive" if i % 2 else "ThujaGreen", sub=0, sc=(1, 1.3, 1), jit=0.12)


def b_lilac(d):
    """Куст сирени ~2 м: несколько облаков листвы и метёлки соцветий."""
    lod = d.lod
    for a in (0.0, 2.1, 4.2)[:(3, 2)[lod]]:
        d.tb((0, 0.016, 0), (math.cos(a) * 0.3, 0.9, math.sin(a) * 0.3), 0.05, 4, "WoodMid", r1=0.03)
    blobs = [((0, 1.25, 0), 0.75, "Leaf"), ((0.55, 1.0, 0.2), 0.55, "LeafDeep"), ((-0.5, 1.05, -0.25), 0.55, "LeafBright"),
             ((0.1, 1.75, -0.3), 0.5, "Leaf"), ((-0.2, 0.75, 0.45), 0.45, "LeafDeep")]
    for c, r, key in blobs[:(5, 3)[lod]]:
        d.bl(c, r, key, sub=1 if lod == 0 else 0, sc=(1, 0.85, 1), jit=0.15, floor=0.05)
    n = (16, 8)[lod]
    for i in range(n):
        c, r, _ = blobs[i % 4]
        a = i * 2.39 + 0.4
        up = 0.35 + 0.35 * ((i * 7) % 5) / 5
        p = Vector(c) + Vector((math.cos(a) * r * 0.75, r * up, math.sin(a) * r * 0.75))
        key = "Lilac" if i % 3 else "FlowerPurple"
        d.bl(p + Vector((0, 0.06, 0)), 0.13, key, sub=0, sc=(0.8, 1.0, 0.8), jit=0.2)
        if lod == 0:
            d.bl(p + Vector((0, 0.24, 0)), 0.08, key, sub=0, sc=(0.8, 1.2, 0.8), jit=0.2)


def b_pot_marigold(d):
    """Бархатцы в большом терракотовом горшке на ножке (цветник у входа)."""
    s = d.seg(12)
    d.cyl_y((0, 0, 0), 0.2, 0.08, s, "Terracotta")
    d.cyl_y((0, 0.08, 0), 0.1, 0.12, s, "Terracotta", r1=0.08)
    d.cyl_y((0, 0.2, 0), 0.16, 0.34, s, "Terracotta", r1=0.3)
    d.cyl_y((0, 0.52, 0), 0.32, 0.06, s, "Terracotta")
    if d.lod == 0:
        d.cyl_y((0, 0.35, 0), 0.245, 0.03, s, "Cream", cap=False)
    d.cyl_y((0, 0.575, 0), 0.29, 0.005, s, "Soil")
    top = 0.58
    d.bl((0, top + 0.1, 0), 0.3, "LeafDeep", sub=1 if d.lod == 0 else 0, sc=(1.1, 0.55, 1.1), jit=0.15, floor=top)
    n = (14, 7)[d.lod]
    for i in range(n):
        a = i * 2.39
        rr = 0.24 * math.sqrt((i + 0.5) / n)
        y = top + 0.1 + 0.165 * math.sqrt(max(0.0, 1 - (rr / 0.33) ** 2)) + 0.03
        d.bl((rr * math.cos(a), y, rr * math.sin(a)), 0.075, "Marigold" if i % 3 else "ClothYellow",
             sub=0, sc=(1, 0.7, 1), jit=0.12)


def b_planter_long(d):
    """Бетонный вазон 1.6 м с петуниями, часть свисает через край."""
    lod = d.lod
    W, Dp, H = 1.6, 0.5, 0.42
    d.bx((0, H / 2, 0), (W, H, Dp), "Concrete")
    d.bx((0, 0.03, 0), (W + 0.06, 0.06, Dp + 0.06), "ConcreteDark")
    if lod == 0:
        d.bx((0, H + 0.015, Dp / 2 - 0.04), (W + 0.02, 0.03, 0.09), "Cream")
        d.bx((0, H + 0.015, -Dp / 2 + 0.04), (W + 0.02, 0.03, 0.09), "Cream")
        d.bx((0, H * 0.5, Dp / 2 + 0.003), (W - 0.2, 0.06, 0.006), "Turquoise")
        d.bx((0, H * 0.5, -Dp / 2 - 0.003), (W - 0.2, 0.06, 0.006), "Turquoise")
    d.bx((0, H + 0.005, 0), (W - 0.1, 0.01, Dp - 0.1), "Soil")
    cols = ["RosePink", "FlowerPurple", "PetuniaWhite", "RosePink", "Lilac"]
    nb = (6, 3)[lod]
    for i in range(nb):
        x = -W / 2 + 0.17 + i * (W - 0.34) / max(1, nb - 1)
        d.bl((x, H + 0.1, d.r.uniform(-0.05, 0.05)), 0.2 if lod == 0 else 0.3, "Leaf" if i % 2 else "LeafBright",
             sub=0, sc=(1.1, 0.6, 1.2), jit=0.15, floor=H)
    n = (22, 9)[lod]
    for i in range(n):
        x = -W / 2 + 0.1 + (i * 0.618 % 1.0) * (W - 0.2)
        side = 1 if i % 2 else -1
        hang = i % 4 == 0 and lod == 0
        z = side * (Dp / 2 + 0.02) if hang else d.r.uniform(-0.17, 0.17)
        y = H - 0.08 if hang else H + 0.24 + d.r.uniform(-0.02, 0.04)
        d.bloom((x, y, z), 0.075, cols[i % len(cols)])


def b_fountain_big(d):
    """Декоративный фонтан: восьмигранная чаша 5 м с бирюзовым изразцовым поясом, постамент и верхняя чаша.
    Вода — отдельными поверхностями в Unity (Posht/Water): в бассейне y=0.42 r~2.2, в верхней чаше y=1.31 r~0.9."""
    lod = d.lod
    R, H, T = 2.5, 0.5, 0.25
    ap = R - T / 2
    side = 2 * R * math.tan(math.pi / 8) + 0.06
    for i in range(8):
        a = i * math.pi / 4
        c = (math.sin(a) * ap, H / 2, math.cos(a) * ap)
        yaw = math.degrees(a)
        d.bx(c, (side - T * 0.8, H, T), "Cream", yaw=yaw)
        d.bx((math.sin(a) * ap, H + 0.04, math.cos(a) * ap), (side, 0.08, T + 0.08), "Concrete", yaw=yaw)
        if lod == 0:
            d.bx((math.sin(a) * (R + 0.004), 0.26, math.cos(a) * (R + 0.004)), (side - 0.35, 0.13, 0.01), "Turquoise", yaw=yaw)
            d.bx((math.sin(a) * (R + 0.006), 0.26, math.cos(a) * (R + 0.006)), (0.09, 0.09, 0.01), "Gold", yaw=yaw + 45)
    d.cyl_y((0, 0, 0), R - T + 0.02, 0.06, 8, "Turquoise")                      # дно бассейна — бирюза
    d.cyl_y((0, 0.06, 0), 0.5, 0.12, d.seg(12), "Cream")                        # постамент
    d.cyl_y((0, 0.18, 0), 0.3, 0.82, d.seg(12), "Cream", r1=0.22)
    if lod < 2:
        d.cyl_y((0, 0.55, 0), 0.27, 0.06, d.seg(12), "Turquoise")
    d.tb((0, 1.0, 0), (0, 1.3, 0), 0.24, d.seg(14), "Cream", r1=0.95)           # верхняя чаша
    d.cyl_y((0, 1.28, 0), 0.97, 0.05, d.seg(14), "Concrete", cap=False)
    d.cyl_y((0, 1.3, 0), 0.07, 0.22, d.seg(6), "Gold", r1=0.04)                 # сопло
    if lod == 0:
        d.bl((0, 1.55, 0), 0.06, "Gold", sub=0)


# ===================================================================== вода
ARYQ_LEN, ARYQ_W, ARYQ_WALL, ARYQ_H, WATER_Y = 4.0, 0.9, 0.15, 0.32, 0.2


def b_aryq(d):
    """Участок арыка: бетонный лоток на земле (стенки 0.32 м), вода; модуль 4 м по Z (z -2..+2), торцы открыты."""
    lod = d.lod
    Lh = ARYQ_LEN
    xw = ARYQ_W / 2 - ARYQ_WALL / 2
    for s in (-1, 1):
        d.bx((s * xw, ARYQ_H / 2, 0), (ARYQ_WALL, ARYQ_H, Lh), "Concrete")
    d.bx((0, 0.03, 0), (ARYQ_W - 2 * ARYQ_WALL + 0.002, 0.06, Lh), "ConcreteDark")
    xi = ARYQ_W / 2 - ARYQ_WALL
    # Зеркало воды ставит Unity (ChorsuAtmosphereDresser.BuildWater, y 0.207). Своей плоскости под ним быть не должно:
    # шейдер считает глубину до неё (7 мм) и заливает арык пеной.
    if lod == 0:
        for s in (-1, 1):  # мокрая полоса над водой
            x = s * (xi - 0.002)
            d.face([(x, 0.06, -Lh / 2), (x, WATER_Y + 0.05, -Lh / 2), (x, WATER_Y + 0.05, Lh / 2), (x, 0.06, Lh / 2)],
                   d.k("ConcreteDark"), out=(-s, 0, 0))
            d.bx((s * xw, ARYQ_H + 0.002, 0), (ARYQ_WALL + 0.004, 0.004, 0.03), "ConcreteDark")  # деформационный шов
        for i, (x, z) in enumerate(((-0.5, -1.4), (0.52, -0.3), (-0.5, 0.9), (0.5, 1.6), (-0.52, 0.1))):
            for j in range(9):                                             # пучок травы у стенки: узкие гнутые травинки
                a = j * 2.4 + i
                bx, bz = x + 0.035 * math.cos(a) * (j / 9), z + 0.09 * math.sin(a)
                h, lean = d.r.uniform(0.1, 0.24), d.r.uniform(0.03, 0.1)
                tip = (bx + lean * math.cos(a), h, bz + lean * math.sin(a))
                wx, wz = -0.008 * math.sin(a), 0.008 * math.cos(a)
                d.card([(bx - wx, 0.0, bz - wz), (bx + wx, 0.0, bz + wz), tip], ("LeafBright", "Leaf", "Olive")[j % 3], th=0.001)


def b_aryq_bridge(d):
    """Мостик через арык: дощатый настил 1.1 м шириной, пандусы, крашеные перила."""
    lod = d.lod
    deck_y = ARYQ_H + 0.07
    for s in (-1, 1):
        d.bx((s * 0.62, ARYQ_H / 2 + 0.02, 0), (0.28, ARYQ_H + 0.04, 1.2), "Concrete")
    n = (5, 3)[lod]
    for i in range(n):
        z = -0.5 + (1.0 / (n - 1)) * i if n > 1 else 0
        w = 1.0 / n - 0.025
        d.bx((0, deck_y, z * (0.5 / 0.5)), (1.45, 0.05, w if lod == 0 else 1.0 / n), "WoodMid" if i % 2 else "WoodLight")
    for s in (-1, 1):  # пандусы
        d.beam((s * 0.72, deck_y, 0), (s * 1.08, 0.025, 0), 1.1, 0.05, "WoodMid")
    rail = "MarketBlue"
    for zs in (-1, 1):
        z = zs * 0.53
        for x in (-0.6, 0.6) + ((0.0,) if lod == 0 else ()):
            d.tb((x, deck_y, z), (x, deck_y + 0.62, z), 0.025, d.seg(6), "CastIron")
        d.tb((-0.68, deck_y + 0.62, z), (0.68, deck_y + 0.62, z), 0.03, d.seg(6), rail)
        if lod == 0:
            d.tb((-0.6, deck_y + 0.32, z), (0.6, deck_y + 0.32, z), 0.015, 4, rail)


# ===================================================================== уличная мебель
def b_bench(d):
    """Скамейка 1.8 м: чугунные боковины, деревянные рейки сиденья и спинки."""
    lod = d.lod
    for x in (-0.75, 0.75):
        d.beam((x, 0.02, 0.24), (x, 0.43, 0.2), 0.05, 0.05, "CastIron")          # передняя нога
        d.beam((x, 0.02, -0.26), (x, 0.43, -0.19), 0.05, 0.05, "CastIron")       # задняя нога
        d.beam((x, 0.43, -0.19), (x, 0.88, -0.31), 0.05, 0.05, "CastIron")    # стойка спинки
        d.beam((x, 0.41, 0.25), (x, 0.41, -0.22), 0.05, 0.05, "CastIron")     # опора сиденья
        if lod == 0:
            d.beam((x, 0.43, 0.2), (x, 0.64, 0.22), 0.045, 0.045, "CastIron")  # подлокотник
            d.beam((x, 0.64, 0.27), (x, 0.66, -0.17), 0.06, 0.04, "CastIron")
            d.bx((x, 0.02, 0.24), (0.08, 0.04, 0.1), "CastIron")
            d.bx((x, 0.02, -0.26), (0.08, 0.04, 0.1), "CastIron")
    for i, z in enumerate((0.19, 0.08, -0.03, -0.14)[:(4, 3)[lod]]):
        d.bx((0, 0.455, z if lod == 0 else z + 0.02), (1.9, 0.04, 0.095 if lod == 0 else 0.13), "WoodLight")
    up = Vector((0, 0.45, -0.12)).normalized()
    for t in (0.35, 0.62, 0.9)[:(3, 2)[lod]]:
        p = Vector((0, 0.43 + 0.45 * t, -0.19 - 0.12 * t - 0.035))
        d.beam(p - Vector((0.95, 0, 0)), p + Vector((0.95, 0, 0)), 0.03, 0.1, "WoodLight", up=tuple(up))


def b_bin(d):
    """Урна: деревянные рейки по кругу на чугунных обручах, тёмный вкладыш."""
    lod = d.lod
    n = (10, 6)[lod]
    R = 0.2
    for i in range(n):
        a = 360.0 * i / n
        p = dir_(a) * R
        d.bx((p.x, 0.36, p.z), (0.075 if lod == 0 else 0.12, 0.62, 0.025), "WoodLight", yaw=a)
    s = d.seg(10)
    for y in (0.1, 0.56):
        d.cyl_y((0, y, 0), R + 0.02, 0.04, s, "CastIron", cap=False)
    d.cyl_y((0, 0.0, 0), R - 0.01, 0.62, s, "Rubber")
    if lod == 0:
        for a in (45, 135, 225, 315):  # ножки
            p = dir_(a) * (R - 0.02)
            d.bx((p.x, 0.03, p.z), (0.04, 0.06, 0.04), "CastIron", yaw=a)


def b_fountain(d):
    """Питьевой фонтанчик: ступень, восьмигранная тумба с бирюзовым изразцовым поясом, металлическая чаша."""
    lod = d.lod
    d.bx((0, 0.05, 0), (0.62, 0.1, 0.62), "Concrete")
    d.cyl_y((0, 0.1, 0), 0.17, 0.78, 8, "Cream", r1=0.15)
    d.cyl_y((0, 0.52, 0), 0.172, 0.16, 8, "Turquoise", cap=False)
    if lod == 0:
        d.cyl_y((0, 0.5, 0), 0.175, 0.02, 8, "Gold", cap=False)
        d.cyl_y((0, 0.68, 0), 0.172, 0.02, 8, "Gold", cap=False)
        d.bx((0, 0.105, 0.2), (0.2, 0.012, 0.14), "CastIron")              # решётка слива
    d.cyl_y((0, 0.86, 0), 0.13, 0.08, d.seg(12), "Metal", r1=0.24)
    d.cyl_y((0, 0.94, 0), 0.24, 0.02, d.seg(12), "Metal", cap=False)
    d.cyl_y((0, 0.93, 0), 0.215, 0.003, d.seg(12), "AryqWater")
    d.tb((0, 0.93, -0.03), (0, 1.04, 0.0), 0.018, 5, "Metal")
    if lod == 0:
        d.tb((0, 1.04, 0.0), (0, 1.03, 0.06), 0.014, 5, "Metal")
        d.bx((0, 0.8, 0.165), (0.06, 0.06, 0.03), "MarketBlue")           # кнопка


def b_lamp(d):
    """Фонарный столб 4.2 м: чугунный ствол с базой и кольцами, кронштейн, фонарь-плафон (BulbGlow)."""
    lod = d.lod
    s = (8, 6, 4)[lod]
    d.cyl_y((0, 0, 0), 0.2, 0.5, s, "CastIron", r1=0.13)
    if lod < 2:
        d.cyl_y((0, 0.5, 0), 0.16, 0.07, s, "CastIron")
        d.cyl_y((0, 3.55, 0), 0.11, 0.07, s, "CastIron")
    d.cyl_y((0, 0.5, 0), 0.085, 3.25, s, "CastIron", r1=0.06)
    d.tb((0, 3.75, 0), (0, 3.9, 0), 0.06, s, "CastIron", r1=0.0) if lod < 2 else None
    # кронштейн: изогнутая рука к фонарю
    arm = [Vector((0, 3.45, 0)), Vector((0.25, 3.68, 0)), Vector((0.55, 3.8, 0)), Vector((0.8, 3.8, 0))]
    for a, b in zip(arm, arm[1:]) if lod < 2 else [(arm[0], arm[-1])]:
        d.tb(a, b, 0.03, (6, 4, 3)[lod], "CastIron")
    if lod == 0:
        d.ring((0.17, 3.53, 0), 0.1, 0.012, 8, "CastIron", sides=3, axis="z")      # завиток
        d.bx((-0.09, 3.2, 0), (0.06, 0.06, 0.06), "CastIron")                    # крюк под гирлянду
    X = 0.8
    gl = (6, 6, 4)[lod]
    d.tb((X, 3.8, 0), (X, 3.68, 0), 0.015, 4, "CastIron")
    d.cyl_y((X, 3.52, 0), 0.22, 0.16, gl, "CastIron", r1=0.04)                 # крышка
    d.cyl_y((X, 3.18, 0), 0.12, 0.34, gl, "BulbGlow", r1=0.17)                 # плафон (эмиссия)
    d.cyl_y((X, 3.08, 0), 0.03, 0.1, gl, "CastIron", r1=0.125)                # поддон
    if lod == 0:
        for i in range(6):
            a = 360.0 * i / 6 + 30
            p0, p1 = dir_(a) * 0.125, dir_(a) * 0.175
            d.tb((X + p0.x, 3.18, p0.z), (X + p1.x, 3.52, p1.z), 0.01, 3, "CastIron", cap=False)


def b_signpost(d):
    """Стойка-указатель: столб, три стрелки (цветные, с кремовой плашкой без текста)."""
    lod = d.lod
    d.bx((0, 0.06, 0), (0.24, 0.12, 0.24), "Concrete")
    d.cyl_y((0, 0.12, 0), 0.045, 2.55, d.seg(8), "Metal")
    d.bl((0, 2.7, 0), 0.07, "Gold", sub=0, jit=0.0)
    arrows = [(2.42, 0.0, "MarketBlue"), (2.12, 140.0, "Turquoise"), (1.82, -60.0, "Olive")]
    for y, yaw, key in arrows[:(3, 2)[lod]]:
        poly = [(0.06, -0.1), (0.62, -0.1), (0.74, 0.0), (0.62, 0.1), (0.06, 0.1)]
        with d.at((0, y, 0), yaw - 90):  # стрелка направлена по +X локали -> поворачиваем
            d.slab(poly, -0.016, 0.016, key)
            if lod == 0:
                for zz in (0.018, -0.018):
                    d.face([(0.12, -0.05, zz), (0.56, -0.05, zz), (0.56, 0.05, zz), (0.12, 0.05, zz)], d.k("Cream"),
                           out=(0, 0, zz))



# ===================================================================== город v3: остановка, столбики, опоры, знаки
def b_bus_stop(d):
    """Остановка 4×1.6 м: стальной каркас, задняя стенка и бока из тёмного стекла, крыша-козырёк, скамья. Табличек с текстом нет."""
    lod = d.lod
    for x in (-1.9, 1.9):
        for z in (-0.7, 0.55):
            d.beam((x, 0.0, z), (x, 2.45, z), 0.08, 0.08, "TrimGrey")
    d.bx((0, 2.5, -0.05), (4.3, 0.1, 1.9), "Turquoise")                       # крыша
    d.bx((0, 2.44, -0.05), (4.2, 0.04, 1.8), "Cream")
    d.bx((0, 1.3, -0.7), (3.7, 2.1, 0.03), "GlassClear")                       # задняя стенка
    for x in (-1.9, 1.9):
        d.bx((x, 1.4, -0.1), (0.03, 1.8, 1.0), "GlassClear")
        d.bx((x, 0.48, -0.08), (0.05, 0.05, 1.25), "TrimGrey")
        d.bx((x, 2.32, -0.08), (0.05, 0.05, 1.25), "TrimGrey")
    for y in (0.24, 2.36):
        d.bx((0, y, -0.7), (3.8, 0.05, 0.05), "TrimGrey")
    d.bx((0, 1.3, -0.7), (0.05, 2.1, 0.05), "TrimGrey")
    d.bx((0, 0.46, -0.45), (3.2, 0.05, 0.38), "WoodLight")                     # скамья
    for x in (-1.3, 0, 1.3):
        d.bx((x, 0.23, -0.45), (0.06, 0.44, 0.3), "TrimGrey")
    if lod == 0:
        d.bx((0, 2.58, 0.88), (4.3, 0.08, 0.06), "Gold")                       # кант
        d.bx((-1.2, 1.7, -0.68), (0.9, 1.25, 0.02), "Cream")                   # карта маршрутов (без текста)
        for i in range(5):
            d.bx((-1.2, 1.25 + i * 0.22, -0.665), (0.75, 0.03, 0.01), ("MarketBlue", "Olive", "Terracotta", "Turquoise", "Gold")[i])
        d.bx((0, 0.02, -0.08), (4.1, 0.04, 1.75), "Concrete")                  # площадка


def b_bollard(d):
    """Столбик-ограничитель 0.9 м: чугун с латунным пояском."""
    s = d.seg(12)
    d.cyl_y((0, 0, 0), 0.085, 0.8, s, "CastIron", r1=0.075)
    d.cyl_y((0, 0.8, 0), 0.075, 0.08, s, "CastIron", r1=0.04)
    if d.lod == 0:
        d.cyl_y((0, 0.62, 0), 0.083, 0.05, s, "Gold")
        d.cyl_y((0, 0, 0), 0.11, 0.06, s, "CastIron")


def b_utility_pole(d):
    """Бетонная опора 8.5 м с траверсой и изоляторами. Провода между опорами строит генератор (провисающая цепочка)."""
    s = d.seg(8)
    d.cyl_y((0, 0, 0), 0.14, 8.5, s, "Concrete", r1=0.09)
    d.bx((0, 8.0, 0), (1.6, 0.1, 0.1), "Metal")                               # траверса (вдоль X)
    for x in (-0.7, -0.25, 0.25, 0.7):
        d.cyl_y((x, 8.05, 0), 0.035, 0.12, d.seg(6), "Porcelain")
    if d.lod == 0:
        d.beam((0, 7.4, 0), (-0.6, 7.98, 0), 0.04, 0.04, "Metal")              # подкосы
        d.beam((0, 7.4, 0), (0.6, 7.98, 0), 0.04, 0.04, "Metal")
        d.bx((0, 2.6, 0.17), (0.3, 0.45, 0.16), "TrimGrey")                    # щиток
        d.cyl_y((0, 6.2, 0.2), 0.18, 0.45, d.seg(10), "ConcreteDark")         # трансформаторный бочонок
    # уличный светильник «кобра» над проезжей частью (+X — к дороге; ночью горит BulbGlow, свет ставит генератор)
    arm = [(0, 7.0, 0), (0.6, 7.25, 0), (1.3, 7.35, 0), (1.75, 7.35, 0)]
    for p0, p1 in (zip(arm, arm[1:]) if d.lod == 0 else [(arm[0], arm[-1])]):
        d.tb(p0, p1, 0.035, d.seg(6), "Metal")
    d.bx((1.95, 7.35, 0), (0.55, 0.09, 0.24), "Metal")                         # корпус
    d.bx((1.97, 7.29, 0), (0.42, 0.03, 0.17), "BulbGlow")                      # рассеиватель снизу


def b_road_sign(d):
    """Дорожный знак на стойке: круглый синий «объезд справа» с белой каймой и треугольный предупреждающий. Без надписей."""
    lod = d.lod
    d.cyl_y((0, 0, 0), 0.04, 2.7, d.seg(8), "Silver")
    s = d.seg(20)
    with d.at((0, 2.35, 0)):
        d.tb((0, 0, 0.0), (0, 0, 0.004), 0.33, s, "Metal")                     # изнанка — голый металл
        d.tb((0, 0, 0.004), (0, 0, 0.025), 0.33, s, "PetuniaWhite")
        d.tb((0, 0, 0.025), (0, 0, 0.03), 0.29, s, "MarketBlue")
        if lod == 0:
            # «объезд справа»: белая стрелка вниз-вправо
            arrow = [(-0.04, 0.2), (0.04, 0.2), (0.04, -0.06), (0.11, -0.06), (0.0, -0.2), (-0.11, -0.06), (-0.04, -0.06)]
            c, sn = math.cos(math.radians(45)), math.sin(math.radians(45))
            d.slab([(x * c - y * sn, x * sn + y * c) for x, y in arrow], 0.03, 0.034, "PetuniaWhite")
    with d.at((0, 1.75, 0)):
        tri = [(-0.34, -0.2), (0.34, -0.2), (0.0, 0.39)]
        d.slab(tri, 0.004, 0.025, "PetuniaWhite")
        d.slab(tri, 0.0, 0.004, "Metal")                                      # изнанка — голый металл
        if lod == 0:
            inner = [(-0.27, -0.16), (0.27, -0.16), (0.0, 0.31)]
            d.slab([(x, y) for x, y in inner], 0.025, 0.03, "PepperRed")
            d.slab([(x * 0.68, y * 0.68 - 0.02) for x, y in inner], 0.03, 0.034, "PetuniaWhite")


def b_bike_rack(d):
    """Велопарковка: четыре стальные дуги на общей полосе."""
    s = d.seg(6)
    n = 10
    for x in (-0.9, -0.3, 0.3, 0.9):
        pts = [Vector((x, 0.0, -0.35))] + [Vector((x, 0.55 + 0.25 * math.sin(math.pi * i / n), -0.35 + 0.7 * i / n)) for i in range(n + 1)] + [Vector((x, 0.0, 0.35))]
        if d.lod:
            pts = [pts[0], pts[1], pts[len(pts) // 2], pts[-2], pts[-1]]
        for a, b in zip(pts, pts[1:]):
            d.tb(a, b, 0.024, s, "Silver", cap=False)
    d.bx((0, 0.01, 0), (2.2, 0.02, 0.12), "TrimGrey")


def b_info_board(d):
    """Информационный стенд с картой базара: рама, навес, цветные плашки вместо текста."""
    lod = d.lod
    for x in (-0.65, 0.65):
        d.beam((x, 0, 0), (x, 2.3, 0), 0.08, 0.08, "WoodDark")
    d.bx((0, 2.35, 0), (1.6, 0.07, 0.45), "Terracotta")
    d.bx((0, 1.4, 0), (1.25, 1.1, 0.05), "Cream")
    if lod == 0:
        d.bx((0, 1.4, 0.03), (1.0, 0.85, 0.01), "PaveLight")                  # «карта»
        for (x, y, w, h, k) in [(-0.25, 1.55, 0.35, 0.25, "Turquoise"), (0.18, 1.6, 0.3, 0.3, "Olive"),
                                (-0.1, 1.2, 0.55, 0.12, "MarketBlue"), (0.3, 1.18, 0.12, 0.12, "Gold")]:
            d.bx((x, y, 0.04), (w, h, 0.01), k)
        d.bx((0, 2.0, 0.035), (1.0, 0.1, 0.01), "Bordo")


def b_ac_unit(d):
    """Внешний блок кондиционера 0.8×0.55 м на кронштейнах (pivot — точка на стене, блок торчит по +Z)."""
    lod = d.lod
    for x in (-0.3, 0.3):
        d.beam((x, 0, 0), (x, 0, 0.42), 0.03, 0.03, "Metal")
    d.bx((0, 0.29, 0.23), (0.82, 0.56, 0.3), "Porcelain")
    if lod == 0:
        d.tb((0.12, 0.3, 0.38), (0.12, 0.3, 0.385), 0.2, d.seg(16), "TrimGrey")
        d.tb((0.12, 0.3, 0.385), (0.12, 0.3, 0.39), 0.05, d.seg(8), "CastIron")
        for i in range(5):
            d.bx((-0.27, 0.12 + i * 0.08, 0.385), (0.18, 0.02, 0.01), "TrimGrey")
        d.tb((-0.36, 0.1, 0.1), (-0.36, -0.6, 0.06), 0.012, 4, "Rubber", cap=False)   # трубка конденсата

# ===================================================================== гирлянды (pivot — левая точка подвеса)
GARL_LEN, GARL_SAG = 8.0, 0.55


def _rope(d, n, r, key):
    pts = [Vector((GARL_LEN * i / n, parab(i / n, GARL_SAG), 0)) for i in range(n + 1)]
    for a, b in zip(pts, pts[1:]):
        d.tb(a, b, r, 4 if d.lod == 0 else 3, key, cap=False)
    if d.lod == 0:
        for x in (0.0, GARL_LEN):
            d.ring((x, 0, 0), 0.035, 0.008, 6, "Metal", sides=3, axis="z")


def b_garland_flags(d):
    """Гирлянда флажков 8 м: провисающая верёвка, треугольные флажки семи цветов."""
    _rope(d, (16, 8)[d.lod], 0.01, "Cream")
    cols = ["ClothRed", "ClothYellow", "ClothGreen", "ClothBlue", "ClothOrange", "ClothWhite", "Turquoise"]
    n = 20
    for i in range(n):
        t = (i + 0.5) / n
        x = GARL_LEN * t
        hw = 0.14
        a = Vector((x - hw, parab((x - hw) / GARL_LEN, GARL_SAG), 0))
        b = Vector((x + hw, parab((x + hw) / GARL_LEN, GARL_SAG), 0))
        tip = Vector((x, parab(t, GARL_SAG) - 0.3, 0.04 * math.sin(i * 1.9)))
        d.card([a, b, tip], cols[i % len(cols)], th=0.003)


def b_garland_bulbs(d):
    """Гирлянда лампочек 8 м: провод и 12 тёплых лампочек (BulbGlow) на патронах."""
    _rope(d, (12, 6)[d.lod], 0.008, "Rubber")
    n = 12
    for i in range(n):
        t = (i + 0.5) / n
        x = GARL_LEN * t
        y = parab(t, GARL_SAG)
        d.cyl_y((x, y - 0.05, 0), 0.016, 0.05, (5, 4)[d.lod], "Rubber")
        d.bl((x, y - 0.085, 0), 0.04, "BulbGlow", sub=0, sc=(1, 1.25, 1), jit=0.0)


# ===================================================================== ярмарка
def b_navruz_arch(d):
    """Арка «Навруз»: колонны с изразцовыми поясами, стрельчатая арка, баннер с пустой плашкой, тюльпаны."""
    lod = d.lod
    X = 2.3
    for s in (-1, 1):
        x = s * X
        d.bx((x, 0.17, 0), (0.72, 0.34, 0.72), "Sand")
        d.bx((x, 1.8, 0), (0.5, 2.95, 0.5), "Cream")
        d.bx((x, 3.33, 0), (0.64, 0.14, 0.64), "Gold")
        if lod < 2:
            for y in (1.2, 2.5):
                d.bx((x, y, 0), (0.54, 0.3, 0.54), "Turquoise")
        if lod == 0:
            for y in (1.04, 1.36, 2.34, 2.66):
                d.bx((x, y, 0), (0.56, 0.03, 0.56), "Gold")
    spring = 3.4
    n = (8, 5, 3)[lod]
    K = 0.6  # пологая «пештак»-арка, а не готика
    outer = two_center_arch(X + 0.3, 0.45, spring, n, K)
    inner = two_center_arch(X - 0.25, 0.45, spring, n, K * 0.93)
    d.slab(outer + list(reversed(inner)), -0.2, 0.2, "Turquoise", "Cream")
    if lod < 2:
        ins = two_center_arch(X - 0.25, 0.45, spring, n, K * 0.93)
        ins2 = two_center_arch(X - 0.05, 0.45, spring, n, K * 0.96)
        for z0, z1 in ((0.2, 0.23), (-0.23, -0.2)):
            d.slab(ins2 + list(reversed(ins)), z0, z1, "Gold")
    apex = outer[n][1]
    d.tb((0, apex + 0.15, -0.24), (0, apex + 0.15, 0.24), 0.36, d.seg(12), "Gold")      # солнце-медальон
    d.tb((0, apex + 0.15, -0.27), (0, apex + 0.15, 0.27), 0.25, d.seg(12), "ClothRed")
    # баннер между колоннами: ткань, золотые кромки, пустая кремовая плашка
    d.bx((0, 2.95, 0), (2 * X - 0.5, 0.62, 0.03), "ClothRed")
    d.bx((0, 3.28, 0), (2 * X - 0.48, 0.06, 0.05), "Gold")
    d.bx((0, 2.62, 0), (2 * X - 0.48, 0.05, 0.05), "Gold")
    d.bx((0, 2.95, 0), (1.7, 0.32, 0.05), "Cream")
    if lod == 0:
        for sd in (1, -1):
            TX.put(d.face, "BAYRAM", (0, 2.95, sd * 0.027), 0.2, 1.5, d.k("ClothRed"), side=sd)     # «праздник»: и Навруз, и свадьба
        cols = ["ClothYellow", "ClothGreen", "Turquoise", "ClothOrange"]
        for i in range(12):  # фестоны под баннером
            x0 = -(X - 0.25) + i * (2 * X - 0.5) / 12
            x1 = x0 + (2 * X - 0.5) / 12
            d.card([(x0, 2.6, 0.03), (x1, 2.6, 0.03), ((x0 + x1) / 2, 2.42, 0.035)], cols[i % 4])
    # тюльпаны у подножия колонн (Навруз — весна)
    if lod < 2:
        for s in (-1, 1):
            cx = s * X
            d.bx((cx, 0.36, 0.5), (0.7, 0.14, 0.3), "Terracotta")
            d.bl((cx, 0.48, 0.5), 0.28, "LeafBright", sub=0 if lod else 1, sc=(1.2, 0.5, 0.6), jit=0.15, floor=0.43)
            if lod == 0:
                for j in range(7):
                    x = cx - 0.27 + j * 0.09
                    d.tb((x, 0.45, 0.5), (x, 0.62 + 0.03 * (j % 2), 0.5 + 0.03 * math.sin(j)), 0.008, 3, "Leaf")
                    d.bl((x, 0.66 + 0.03 * (j % 2), 0.5 + 0.03 * math.sin(j)), 0.04,
                         ["RoseRed", "ChalkYellow", "RosePink"][j % 3], sub=0, sc=(0.8, 1.3, 0.8), jit=0.0)


def b_craft_tent(d):
    """Павильон-шатёр ярмарки ремёсел 3x3 м: полосатая пирамидальная крыша, фестоны, стол с керамикой, сюзане."""
    lod = d.lod
    E, Ey, Ay = 1.55, 2.3, 3.25
    for x in (-1.5, 1.5):
        for z in (-1.5, 1.5):
            d.cyl_y((x, 0, z), 0.05, Ey + 0.05, (6, 5, 4)[lod], "WoodLight")
            if lod == 0:
                d.cyl_y((x, 0, z), 0.08, 0.06, 6, "CastIron")
    corners = [Vector((-E, Ey, -E)), Vector((E, Ey, -E)), Vector((E, Ey, E)), Vector((-E, Ey, E))]
    T = Vector((0, Ay, 0))
    stripes = (3, 2, 1)[lod]
    for i in range(4):
        A, B = corners[i], corners[(i + 1) % 4]
        for j in range(stripes):
            p0 = A + (B - A) * (j / stripes)
            p1 = A + (B - A) * ((j + 1) / stripes)
            d.card([p1, p0, T], "Turquoise" if (j + i * stripes) % 2 == 0 else "ClothWhite", th=0.006)
        if lod < 2:  # фестоны-треугольники по свесу
            nv = (6, 3)[lod]
            out = (A + B) / 2
            out = Vector((out.x, 0, out.z)).normalized() * 0.01
            for j in range(nv):
                p0 = A + (B - A) * (j / nv) + out
                p1 = A + (B - A) * ((j + 1) / nv) + out
                m = (p0 + p1) / 2 - Vector((0, 0.24, 0))
                d.card([p0, p1, m], "ClothWhite" if j % 2 else "Gold", th=0.004)
    d.bl(T + Vector((0, 0.07, 0)), 0.09, "Gold", sub=0, jit=0.0)
    if lod < 2:
        # сюзане на задней стенке: красное полотно, синяя кайма, золотые медальоны
        d.bx((0, 1.35, -1.5), (2.7, 1.7, 0.03), "ClothRed")
        d.bx((0, 2.15, -1.48), (2.7, 0.1, 0.03), "MarketBlue")
        d.bx((0, 0.55, -1.48), (2.7, 0.1, 0.03), "MarketBlue")
        for x in ((-0.8, 0.0, 0.8) if lod == 0 else (0.0,)):
            d.tb((x, 1.35, -1.49), (x, 1.35, -1.46), 0.28, d.seg(10), "Gold")
            if lod == 0:
                d.tb((x, 1.35, -1.47), (x, 1.35, -1.445), 0.15, 8, "ClothRed")
        # стол-витрина: сюзане-скатерть + ремесло
        d.bx((0, 0.78, 0.55), (2.3, 0.05, 0.75), "WoodMid")
        for x in (-1.05, 1.05):
            for z in (0.25, 0.85):
                d.bx((x, 0.38, z), (0.06, 0.76, 0.06), "WoodMid")
        d.bx((0, 0.7, 0.93), (2.34, 0.22, 0.012), "Cream")
        if lod == 0:
            d.bx((0, 0.66, 0.94), (2.34, 0.05, 0.012), "MarketBlue")
        # ляганы (блюда), кувшины, тюбетейки
        for i, (x, key) in enumerate(((-0.85, "Turquoise"), (-0.4, "MarketBlue"), (0.55, "Turquoise"))):
            d.cyl_y((x, 0.805, 0.6), 0.17, 0.025, d.seg(12), key, r1=0.19)
            if lod == 0:
                d.cyl_y((x, 0.83, 0.6), 0.08, 0.002, 8, "Cream")
        for x in (0.05, 0.22):
            d.cyl_y((x, 0.805, 0.45), 0.07, 0.16, d.seg(8), "Terracotta", r1=0.09)
            d.cyl_y((x, 0.965, 0.45), 0.09, 0.08, d.seg(8), "Terracotta", r1=0.04)
            if lod == 0:
                d.cyl_y((x, 1.045, 0.45), 0.04, 0.05, 6, "Terracotta", r1=0.055)
        if lod == 0:
            for j, x in enumerate((0.85, 1.0)):
                d.bx((x, 0.84, 0.75 - j * 0.15), (0.14, 0.07, 0.14), "EyeDark", yaw=20 * j)
                d.bx((x, 0.876, 0.75 - j * 0.15), (0.12, 0.004, 0.12), "Cream", yaw=20 * j)
            # стойка с большими блюдами у задней стены
            d.bx((-1.0, 0.5, -1.2), (0.8, 1.0, 0.05), "WoodMid")
            for j, key in enumerate(("Turquoise", "MarketBlue")):
                d.tb((-1.2 + j * 0.42, 0.75, -1.16), (-1.2 + j * 0.42, 0.75 + 0.03, -1.12), 0.19, 12, key)
                d.tb((-1.2 + j * 0.42, 0.75, -1.15), (-1.2 + j * 0.42, 0.75 + 0.03, -1.11), 0.09, 8, "Gold")


def b_tasting_table(d):
    """Дегустационный стол с зонтом: скатерть, тарелки с курагой/изюмом/орехами, чайник и пиалы."""
    lod = d.lod
    Ht = 0.78
    for x in (-0.72, 0.72):
        for z in (-0.32, 0.32):
            d.bx((x, Ht / 2, z), (0.05, Ht, 0.05), "WoodMid")
    d.bx((0, Ht, 0), (1.6, 0.04, 0.8), "WoodLight")
    d.bx((0, Ht - 0.06, 0.41), (1.62, 0.16, 0.012), "Cream")
    d.bx((0, Ht - 0.06, -0.41), (1.62, 0.16, 0.012), "Cream")
    d.bx((0, Ht + 0.022, 0), (1.62, 0.004, 0.82), "Cream")
    if lod == 0:
        d.bx((0, Ht - 0.12, 0.416), (1.62, 0.03, 0.004), "ClothRed")
    # зонт
    d.cyl_y((0, 0, 0), 0.03, 2.35, d.seg(6), "Metal")
    d.cyl_y((0, 0, 0), 0.22, 0.05, d.seg(10), "CastIron", r1=0.18)
    n = (8, 8)[lod]
    R, ry, apex = 1.3, 2.0, 2.45
    rim = [Vector((R * math.sin(2 * math.pi * i / n), ry, R * math.cos(2 * math.pi * i / n))) for i in range(n)]
    for i in range(n):
        d.card([rim[i], rim[(i + 1) % n], Vector((0, apex, 0))], "ClothYellow" if i % 2 == 0 else "ClothWhite",
               th=0.006)
        if lod == 0:
            m = (rim[i] + rim[(i + 1) % n]) / 2
            d.card([rim[(i + 1) % n], rim[i], m - Vector((0, 0.14, 0))], "Orange", th=0.004)
    d.bl((0, apex + 0.04, 0), 0.05, "Gold", sub=0, jit=0.0)
    # угощение
    goods = [(-0.55, 0.12, "Kuraga"), (-0.2, -0.15, "Raisin"), (0.42, 0.16, "Walnut"), (0.62, -0.18, "Almond")]
    for x, z, key in goods[:(4, 2)[lod]]:
        d.cyl_y((x, Ht + 0.024, z), 0.13, 0.02, d.seg(10), "Cream", r1=0.15)
        d.bl((x, Ht + 0.045, z), 0.11, key, sub=0 if lod else 1, sc=(1, 0.45, 1), jit=0.2, floor=Ht + 0.044)
    if lod == 0:
        d.sp((0.15, Ht + 0.1, 0.05), 0.08, "Turquoise", segs=8, rings=5, sc=(1, 0.85, 1), floor=Ht + 0.025)
        d.tb((0.22, Ht + 0.08, 0.05), (0.3, Ht + 0.14, 0.05), 0.016, 4, "Turquoise", r1=0.01)
        d.cyl_y((0.15, Ht + 0.165, 0.05), 0.03, 0.03, 6, "Gold", r1=0.01)
        for j in range(4):
            x, z = -0.1 + 0.11 * (j % 2), 0.22 - 0.1 * (j // 2) + 0.05
            d.cyl_y((x, Ht + 0.024, z), 0.025, 0.045, 6, "Cream", r1=0.042)
            d.cyl_y((x, Ht + 0.046, z), 0.034, 0.012, 6, "MarketBlue", cap=False)


# ===================================================================== оптовка
def _crate(d, c, size, wood, yaw=0.0):
    """Пустой реечный ящик: стойки, по 2 рейки на длинных стенках, по 1 на коротких, дно."""
    W, H, Dp = size
    with d.at(c, yaw):
        for x in (-W / 2 + 0.02, W / 2 - 0.02):
            for z in (-Dp / 2 + 0.02, Dp / 2 - 0.02):
                d.bx((x, H / 2, z), (0.04, H, 0.04), "WoodMid" if wood != "WoodMid" else "WoodDark")
        for y in ((0.07, H - 0.07) if d.lod == 0 else (H / 2,)):
            hh = 0.08 if d.lod == 0 else H - 0.04
            for z in (-Dp / 2 + 0.006, Dp / 2 - 0.006):
                d.bx((0, y, z), (W, hh, 0.012), wood)
            if d.lod == 0 and y > 0.1:
                continue
            for x in (-W / 2 + 0.006, W / 2 - 0.006):
                d.bx((x, y if d.lod else H - 0.07, 0), (0.012, hh, Dp - 0.02), wood)
        d.bx((0, 0.01, 0), (W - 0.02, 0.02, Dp - 0.02), wood)


def b_crates_a(d):
    """Штабель пустых деревянных ящиков (вариант A): 2 внизу, 1 сверху наискосок, 1 рядом на ребре."""
    sz = (0.55, 0.3, 0.38)
    _crate(d, (-0.3, 0, 0), sz, "WoodLight", 3)
    _crate(d, (0.3, 0, 0.02), sz, "CrateGreen", -4)
    _crate(d, (0.02, 0.3, 0.0), sz, "WoodMid", 12)
    if d.lod == 0:
        _crate(d, (0.95, 0, 0.25), sz, "WoodLight", 70)


def _pcrate(d, c, key, yaw=0.0):
    """Пластиковый ящик: дно, 4 стенки, ручки-прорези (тёмные вставки)."""
    W, H, Dp, t = 0.6, 0.28, 0.4, 0.02
    with d.at(c, yaw):
        d.bx((0, t / 2, 0), (W, t, Dp), key)
        for z in (-Dp / 2 + t / 2, Dp / 2 - t / 2):
            d.bx((0, H / 2, z), (W, H, t), key)
        for x in (-W / 2 + t / 2, W / 2 - t / 2):
            d.bx((x, H / 2, 0), (t, H, Dp - 2 * t), key)
        if d.lod == 0:
            for x in (-W / 2 - 0.001, W / 2 + 0.001):
                d.bx((x, H - 0.06, 0), (0.004, 0.045, 0.14), "Rubber")


def b_crates_b(d):
    """Штабель пустых пластиковых ящиков (вариант B): синие/красные/зелёные, слегка вразнобой."""
    keys = ["MarketBlue", "ClothRed", "CrateGreen", "MarketBlue", "ClothRed", "CrateGreen"]
    spots = [(-0.32, 0.0, 0, 2), (0.32, 0.0, 0.0, -3), (-0.3, 0.28, 0.02, -6), (0.33, 0.28, -0.01, 5),
             (0.0, 0.56, 0.0, 9), (0.95, 0.0, 0.3, 75)]
    for i, (x, y, z, yaw) in enumerate(spots[:(6, 5)[d.lod]]):
        _pcrate(d, (x, y, z), keys[i], yaw)


def b_floor_scale(d):
    """Напольные товарные весы: платформа, колонка с циферблатом, коромысло с гирями."""
    lod = d.lod
    d.bx((0, 0.055, 0.05), (0.68, 0.11, 0.85), "MarketBlue")
    d.bx((0, 0.125, 0.05), (0.62, 0.03, 0.8), "Metal")
    if lod == 0:
        for z in (-0.2, 0.05, 0.3):
            d.bx((0, 0.142, z), (0.6, 0.006, 0.02), "CastIron")
        for x in (-0.3, 0.3):
            d.wheel((x, 0.04, -0.36), 0.04, 0.03, 6, "Rubber")
    d.bx((0, 0.6, -0.36), (0.1, 1.0, 0.08), "MarketBlue")
    d.tb((0, 1.18, -0.42), (0, 1.18, -0.3), 0.17, d.seg(12), "CastIron")
    d.tb((0, 1.18, -0.3), (0, 1.18, -0.29), 0.145, d.seg(12), "Cream")
    if lod == 0:
        d.beam((0, 1.18, -0.285), (0.06, 1.28, -0.285), 0.012, 0.006, "ClothRed")   # стрелка
        d.bx((0, 1.18, -0.287), (0.03, 0.03, 0.004), "Rubber")
    # коромысло и гири
    d.bx((0.22, 0.98, -0.36), (0.45, 0.035, 0.035), "Metal")
    d.tb((0.43, 0.98, -0.36), (0.43, 0.68, -0.36), 0.008, 3, "Metal")
    for j in range((3, 1)[lod]):
        d.cyl_y((0.43, 0.6 + j * 0.035, -0.36), 0.06 - j * 0.01, 0.03, d.seg(8), "CastIron")
    if lod == 0:  # ручка для перевозки
        d.tb((-0.25, 0.95, -0.4), (-0.25, 0.95, -0.55), 0.015, 4, "CastIron")
        d.tb((0.25, 0.95, -0.4), (0.25, 0.95, -0.55), 0.015, 4, "CastIron")
        d.tb((-0.27, 0.95, -0.55), (0.27, 0.95, -0.55), 0.02, 5, "Rubber")


def _sack(d, c, sc, key, yaw=0.0, ear=True):
    with d.at(c, yaw):
        # мешок-«подушка»: сфера со срезанными низом и верхом
        d.sp((0, sc[1] * 0.8, 0), 1.0, key, segs=(8, 6)[d.lod], rings=5, sc=(sc[0], sc[1] * 1.3, sc[2]), jit=0.04,
             floor=0.0, ceil=sc[1] * 1.75)
        if d.lod == 0 and ear:  # завязанное «ушко»
            d.bl((sc[0] * 1.0, sc[1] * 0.9, 0), 0.055, key, sub=0, sc=(1.5, 0.8, 1), jit=0.1)


def b_pallet_sacks(d):
    """Поддон 1.2x0.8 с мешками (джут и белые п/п мешки с мукой)."""
    lod = d.lod
    for z in (-0.35, 0.0, 0.35):
        d.bx((0, 0.011, z), (1.2, 0.022, 0.1), "WoodLight")
        for x in (-0.55, 0.0, 0.55):
            d.bx((x, 0.06, z), (0.1, 0.076, 0.1), "WoodMid")
    for i, z in enumerate((-0.35, -0.12, 0.12, 0.35) if lod == 0 else (-0.25, 0.25)):
        d.bx((0, 0.11, z), (1.2, 0.022, 0.12 if lod == 0 else 0.3), "WoodLight")
    top = 0.121
    lay1 = [(-0.38, 0.0, "Burlap", 4), (0.0, 0.0, "Cream", -3), (0.38, 0.0, "Burlap", 2)]
    for x, z, key, yaw in lay1:
        with d.at((x, top, z), 90 + yaw):
            _sack(d, (0, 0, 0), (0.36, 0.12, 0.19), key, ear=False)
    for x, key, yaw in ((-0.2, "Cream", 4), (0.2, "Burlap", -7)):
        _sack(d, (x, top + 0.2, 0.02), (0.36, 0.11, 0.19), key, yaw + 90)


def b_truck(d):
    """Грузовичок-«малыш» (бескапотник, без брендов): кремовая кабина с синей полосой, бортовой кузов."""
    lod = d.lod
    ws = (12, 8, 6)[lod]
    Wh = 0.27
    # шасси
    d.bx((0, 0.38, -0.05), (1.1, 0.16, 3.2), "Rubber")
    # кабина: профиль (z, y) выдавлен по X
    prof = [(0.62, 0.42), (1.74, 0.42), (1.76, 1.02), (1.56, 1.7), (0.64, 1.72)]
    d.prism(prof, lambda u, y, dd: Vector((dd, y, u)), -0.7, 0.7, d.k("Cream"))
    if lod < 2:
        d.bx((0, 1.73, 1.12), (1.34, 0.04, 0.82), "Cream")                         # крыша-накладка
        # лобовое стекло (на наклонной грани), боковые окна
        sl0, sl1 = Vector((1.76, 1.08, 0)), Vector((1.565, 1.66, 0))
        nrm = Vector((0.58, 0.2, 0)).normalized() * 0.006
        def wpt(t, x):
            p = sl0 + (sl1 - sl0) * t
            return (x, p.y + nrm.y, p.x + nrm.x)
        d.face([wpt(0.05, -0.6), wpt(0.05, 0.6), wpt(0.95, 0.6), wpt(0.95, -0.6)], d.k("GlassDark"), out=(0, 0.3, 1))
        for s in (-1, 1):
            x = s * 0.705
            d.face([(x, 1.1, 0.95), (x, 1.1, 1.62), (x, 1.62, 1.5), (x, 1.62, 0.95)], d.k("GlassDark"), out=(s, 0, 0))
            d.face([(x, 0.78, 0.64), (x, 0.78, 1.76), (x, 0.88, 1.76), (x, 0.88, 0.64)], d.k("MarketBlue"), out=(s, 0, 0))
    # передок: решётка, фары, бампер, номер без текста
    d.bx((0, 0.5, 1.8), (1.46, 0.14, 0.1), "Metal")
    if lod < 2:
        d.bx((0, 0.78, 1.765), (0.6, 0.16, 0.02), "Rubber")
        for s in (-1, 1):
            d.bx((s * 0.52, 0.8, 1.77), (0.2, 0.13, 0.03), "Cream")
            if lod == 0:
                d.bx((s * 0.52, 0.8, 1.786), (0.16, 0.09, 0.004), "ChalkYellow")
                d.bx((s * 0.66, 0.66, 1.77), (0.08, 0.06, 0.03), "Orange")
        d.bx((0, 0.5, 1.856), (0.4, 0.1, 0.01), "Cream")
    if lod == 0:
        for s in (-1, 1):  # зеркала и ручки дверей
            d.tb((s * 0.7, 1.3, 1.5), (s * 0.86, 1.36, 1.58), 0.012, 4, "CastIron")
            d.bx((s * 0.88, 1.3, 1.58), (0.04, 0.16, 0.09), "CastIron")
            d.bx((s * 0.705, 1.0, 0.82), (0.02, 0.03, 0.1), "Metal")
        d.bx((0, 1.05, 1.7), (0.5, 0.04, 0.02), "Metal")                         # «дворник»
    # кузов
    bed_y = 0.62
    d.bx((0, bed_y - 0.07, -0.6), (1.42, 0.1, 2.3), "WoodMid")
    if lod < 2:
        for s in (-1, 1):
            d.bx((s * 0.69, bed_y + 0.17, -0.6), (0.04, 0.36, 2.3), "MarketBlue")
        d.bx((0, bed_y + 0.17, -1.73), (1.42, 0.36, 0.04), "MarketBlue")
        d.bx((0, bed_y + 0.3, 0.53), (1.42, 0.62, 0.05), "MarketBlue")           # передний борт
        if lod == 0:
            for s in (-1, 1):
                for z in (-1.15, -0.6, -0.05):
                    d.bx((s * 0.712, bed_y + 0.17, z), (0.01, 0.34, 0.04), "Cream")  # стойки бортов
            for x in (-0.45, 0.0, 0.45):
                d.bx((x, bed_y + 0.85, 0.53), (0.04, 0.5, 0.04), "Metal")        # решётка кабины
            d.bx((0, bed_y + 1.09, 0.53), (1.3, 0.04, 0.04), "Metal")
            for s in (-1, 1):
                d.bx((s * 0.55, bed_y + 0.05, -1.76), (0.12, 0.08, 0.02), "ClothRed")  # стоп-сигналы
    else:
        d.bx((0, bed_y + 0.17, -0.6), (1.42, 0.36, 2.3), "MarketBlue")
    # крылья и колёса
    for z in (1.15, -1.05):
        for s in (-1, 1):
            d.wheel((s * 0.6, Wh if lod < 2 else Wh * math.cos(math.pi / ws), z), Wh, 0.18, ws, "Rubber", "Metal" if lod < 2 else None, hub_r=0.12)
        if lod < 2 and z < 0:
            d.bx((0, 0.6, z), (1.46, 0.04, 0.6), "Rubber")


def b_arba(d):
    """Чужая тележка-арба: два больших колеса со спицами, дощатый кузов с решётчатыми бортами, оглобли на подпорке."""
    lod = d.lod
    R, axle_y = 0.5, 0.5
    for s in (-1, 1):
        x = s * 0.72
        if lod == 0:
            d.ring((x, axle_y, 0), R - 0.045, 0.045, 12, "WoodDark", sides=4, axis="x")
            for i in range(4):
                a = math.pi * i / 4
                p = Vector((0, math.sin(a), math.cos(a))) * (R - 0.05)
                d.beam(Vector((x, axle_y, 0)) - p, Vector((x, axle_y, 0)) + p, 0.035, 0.035, "WoodMid",
                       up=(1, 0, 0))
        else:
            d.wheel((x, axle_y, 0), R, 0.07, 8, "WoodDark")
        d.tb((x - 0.08, axle_y, 0), (x + 0.08, axle_y, 0), 0.08, 6, "CastIron")
    d.tb((-0.8, axle_y, 0), (0.8, axle_y, 0), 0.035, 5, "CastIron")
    by = 0.62
    d.bx((0, by, 0.1), (1.2, 0.05, 1.7), "WoodMid")
    for s in (-1, 1):  # оглобли продолжают продольные брусья
        d.bx((s * 0.4, by - 0.06, 0.6), (0.07, 0.07, 2.9), "WoodDark")
    d.tb((0, by - 0.1, 1.85), (0, 0.03, 1.95), 0.03, 4, "WoodDark")              # подпорка
    d.bx((0, by - 0.1, 1.85), (0.85, 0.05, 0.05), "WoodDark")
    if lod == 0:
        for s in (-1, 1):  # решётчатые борта
            x = s * 0.58
            d.bx((x, by + 0.38, 0.1), (0.04, 0.04, 1.7), "WoodLight")
            for i in range(6):
                d.bx((x, by + 0.2, -0.7 + i * 0.32), (0.03, 0.36, 0.03), "WoodLight")
        d.bx((0, by + 0.38, -0.74), (1.2, 0.04, 0.04), "WoodLight")
        for x in (-0.4, 0.0, 0.4):
            d.bx((x, by + 0.2, -0.74), (0.03, 0.36, 0.03), "WoodLight")
        _sack(d, (-0.15, by + 0.025, -0.2), (0.32, 0.12, 0.18), "Burlap", 80)
        _sack(d, (0.25, by + 0.025, 0.25), (0.3, 0.11, 0.17), "Cream", 100)
    else:
        for s in (-1, 1):
            d.bx((s * 0.58, by + 0.2, 0.1), (0.04, 0.36, 1.7), "WoodLight")


# ===================================================================== транспорт / жизнь
def b_bicycle(d):
    """Велосипед (стилизованный, без брендов): красная рама, багажник, корзинка, подножка."""
    lod = d.lod
    Wr = 0.33
    for z in (-0.52, 0.52):
        if lod == 0:
            d.ring((0, Wr, z), Wr - 0.022, 0.022, 12, "Rubber", sides=3, axis="x")
            for a in (0, 60, 120):
                p = Vector((0, math.sin(math.radians(a)), math.cos(math.radians(a)))) * (Wr - 0.04)
                d.tb(Vector((0, Wr, z)) - p, Vector((0, Wr, z)) + p, 0.004, 3, "Metal", cap=False)
        else:
            d.ring((0, Wr, z), Wr - 0.025, 0.025, 8, "Rubber", sides=3, axis="x")
        d.tb((-0.04, Wr, z), (0.04, Wr, z), 0.03, 4, "Metal")
    BB, ST, HT, HB = Vector((0, 0.3, 0.0)), Vector((0, 0.82, -0.12)), Vector((0, 0.88, 0.37)), Vector((0, 0.72, 0.41))
    RA, FA = Vector((0, Wr, -0.52)), Vector((0, Wr, 0.52))
    rs = (5, 4)[lod]
    fr = "ClothRed"
    for a, b in ((BB, ST), (BB, HB), (ST, HT), (HT, HB)):
        d.tb(a, b, 0.02, rs, fr)
    for s in (-1, 1):
        o = Vector((s * 0.035, 0, 0))
        d.tb(BB + o, RA + o, 0.013, 4, fr)
        d.tb(ST + o * 0.5, RA + o, 0.012, 4, fr)
        d.tb(HB + o * 0.6, FA + o, 0.014, 4, "Metal")
    d.tb(HT, HT + Vector((0, 0.1, -0.02)), 0.016, 4, "Metal")
    hb = HT + Vector((0, 0.1, -0.02))
    d.tb(hb + Vector((-0.27, 0, -0.05)), hb + Vector((0.27, 0, -0.05)), 0.012, 4, "CastIron")
    for s in (-1, 1):
        d.tb(hb + Vector((s * 0.2, 0, -0.05)), hb + Vector((s * 0.29, 0, -0.06)), 0.018, 5, "Rubber")
    d.tb(ST, ST + Vector((0, 0.07, -0.02)), 0.013, 4, "Metal")
    d.bl(ST + Vector((0, 0.1, -0.03)), 0.1, "Rubber", sub=0, sc=(0.6, 0.35, 1.0), jit=0.0)
    # кривошип и педали
    d.tb(BB + Vector((-0.05, 0, 0)), BB + Vector((0.05, 0, 0)), 0.06, (8, 5)[lod], "Metal")
    if lod == 0:
        for s, sgn in ((1, 1), (-1, -1)):
            p = BB + Vector((s * 0.07, sgn * 0.12, sgn * 0.08))
            d.tb(BB + Vector((s * 0.07, 0, 0)), p, 0.008, 3, "Metal", cap=False)  # шатун
            d.beam(p, p + Vector((s * 0.09, 0, 0)), 0.05, 0.02, "Rubber")  # педаль
        # багажник над задним колесом и корзинка спереди
        d.bx((0, 0.72, -0.44), (0.14, 0.015, 0.34), "Metal")
        d.tb((0.06, 0.72, -0.3), (0.035, Wr, -0.52), 0.007, 3, "Metal")
        d.tb((-0.06, 0.72, -0.3), (-0.035, Wr, -0.52), 0.007, 3, "Metal")
        bc = (0, 0.86, 0.58)
        d.bx((bc[0], bc[1] - 0.09, bc[2]), (0.3, 0.012, 0.22), "WoodLight")
        for s in (-1, 1):
            d.bx((s * 0.15, bc[1], bc[2]), (0.012, 0.18, 0.22), "WoodLight")
            d.bx((0, bc[1], bc[2] + s * 0.11), (0.3, 0.18, 0.012), "WoodLight")
        d.tb((0, 0.8, 0.55), (0, 0.84, 0.42), 0.01, 3, "Metal")
        d.tb(BB + Vector((0.05, 0, -0.08)), Vector((0.18, 0.01, -0.2)), 0.01, 3, "Metal")       # подножка


def b_moped(d):
    """Мопед-скутер (стилизованный, без брендов): бирюзовый кузов, кремовый передок, ящик для доставки."""
    lod = d.lod
    Wr = 0.22
    ws = (10, 7)[lod]
    for z in (-0.62, 0.62):
        d.wheel((0, Wr, z), Wr, 0.1, ws, "Rubber", "Metal", hub_r=0.1)
    d.bx((0, 0.3, 0.12), (0.34, 0.06, 0.62), "Turquoise")                         # подножка-пол
    prof = [(-0.86, 0.36), (-0.12, 0.28), (-0.08, 0.5), (-0.3, 0.72), (-0.78, 0.74), (-0.9, 0.6)]
    d.prism(prof, lambda u, y, dd: Vector((dd, y, u)), -0.19, 0.19, d.k("Turquoise"))
    d.bx((0, 0.78, -0.5), (0.3, 0.09, 0.58), "Rubber")                            # сиденье
    shield = [(0.36, 0.3), (0.46, 0.3), (0.56, 0.92), (0.48, 0.92)]
    d.prism(shield, lambda u, y, dd: Vector((dd, y, u)), -0.16, 0.16, d.k("Turquoise"))
    d.bx((0, 0.62, 0.53), (0.1, 0.5, 0.03), "Cream")                              # кремовая полоса щита
    d.tb((0, 0.98, 0.54), (0, Wr, 0.62), 0.025, 5, "Metal")                       # вилка
    d.bx((0, 1.03, 0.56), (0.2, 0.12, 0.14), "Cream")                             # голова руля
    d.tb((-0.32, 1.06, 0.52), (0.32, 1.06, 0.52), 0.014, 4, "CastIron")
    for s in (-1, 1):
        d.tb((s * 0.24, 1.06, 0.52), (s * 0.34, 1.06, 0.52), 0.02, 5, "Rubber")
    if lod == 0:
        d.bx((0, 1.03, 0.635), (0.12, 0.07, 0.01), "ChalkYellow")                 # фара
        d.beam((0, Wr + 0.2, 0.48), (0, Wr + 0.17, 0.78), 0.13, 0.03, "Turquoise")   # переднее крыло
        for s in (-1, 1):
            d.bx((s * 0.12, 1.12, 0.48), (0.05, 0.08, 0.02), "CastIron")          # зеркала
            d.tb((s * 0.12, 1.06, 0.5), (s * 0.12, 1.08, 0.48), 0.006, 3, "CastIron")
        d.bx((0, 0.5, -0.95), (0.14, 0.05, 0.02), "ClothRed")                     # стоп
        d.tb((0.1, 0.25, -0.3), (0.2, 0.012, -0.2), 0.012, 3, "Metal")              # боковая подножка
        d.tb((0.09, 0.3, -0.75), (0.12, 0.26, -0.95), 0.03, 5, "Metal")            # глушитель
    # багажник с ящиком доставки
    d.bx((0, 0.8, -0.95), (0.3, 0.02, 0.3), "Metal")
    d.bx((0, 0.96, -0.95), (0.34, 0.3, 0.32), "Orange")
    if lod == 0:
        d.bx((0, 1.115, -0.95), (0.36, 0.02, 0.34), "Cream")


def b_cat(d):
    """Спящая кошка «калачиком» (рыжая с кремовой грудкой)."""
    lod = d.lod
    sg = (8, 6)[lod]
    d.sp((0, 0.05, 0), 1.0, "Orange", segs=sg, rings=5, sc=(0.2, 0.11, 0.15), jit=0.0, floor=0.0)
    d.sp((0.13, 0.07, 0.08), 0.07, "Orange", segs=sg, rings=5, sc=(1, 0.85, 1.05), floor=0.0)
    d.bl((0.17, 0.05, 0.13), 0.035, "Cream", sub=0, sc=(1, 0.7, 1), jit=0.0)       # мордочка
    for s in (-1, 1):
        base = Vector((0.13 + 0.035 * s, 0.12, 0.06))
        d.tb(base, base + Vector((0.01 * s, 0.05, -0.012)), 0.025, 3 if lod else 4, "Orange", r1=0.0)
    tail = [Vector((-0.18, 0.04, -0.05)), Vector((-0.16, 0.036, 0.1)), Vector((-0.02, 0.036, 0.17)),
            Vector((0.08, 0.034, 0.16))]
    for i, (a, b) in enumerate(zip(tail, tail[1:])):
        d.tb(a, b, 0.032, 5 if lod == 0 else 4, "Cream" if i == 2 and lod == 0 else "Orange", r1=0.028)
    if lod == 0:
        d.bl((0.05, 0.04, 0.12), 0.06, "Cream", sub=0, sc=(1.4, 0.7, 0.6), jit=0.0)  # грудка
        for x in (-0.08, 0.0):  # полоски на спине
            d.bl((x, 0.152, -0.01), 0.03, "Terracotta", sub=0, sc=(0.8, 0.25, 3.0), jit=0.0)


def _pigeon(d, x, z, yaw, peck, lod):
    with d.at((x, 0, z), yaw):
        d.sp((0, 0.075, 0), 1.0, "PigeonGrey", segs=(6, 5)[lod], rings=4, sc=(0.055, 0.055, 0.1))
        hy, hz = (0.045, 0.13) if peck else (0.15, 0.08)
        d.bl((0, (0.075 + hy) / 2 + 0.01, (hz + 0.02) / 2 + 0.02), 0.04, "Turquoise" if lod == 0 else "PigeonGrey",
             sub=0, sc=(0.8, 1.0, 0.8), jit=0.0)                           # переливчатая шея
        d.bl((0, hy, hz), 0.03, "CapGrey", sub=0, jit=0.0)                  # голова
        d.tb((0, hy - 0.003, hz + 0.025), (0, hy - 0.01, hz + 0.05), 0.008, 3, "Rubber", r1=0.0)
        d.beam((0, 0.08, -0.07), (0, 0.06, -0.17), 0.07, 0.014, "CapGrey")  # хвост
        if lod == 0:
            for s in (-1, 1):
                d.tb((s * 0.02, 0.035, 0.0), (s * 0.022, 0.0, 0.01), 0.005, 3, "RosePink", cap=False)


def b_pigeons(d):
    """Голуби — стайка из 5 (двое клюют)."""
    flock = [(0.0, 0.0, 10, False), (0.35, 0.2, -40, True), (-0.3, 0.3, 150, False), (0.15, -0.35, 80, True),
             (-0.4, -0.25, -110, False)]
    for x, z, yaw, peck in flock[:(5, 4)[d.lod]]:
        _pigeon(d, x, z, yaw, peck, d.lod)


# ===================================================================== фонари (2026-12-17)
# Прилавочные — пивот в точке подвеса (под навесом), модель свисает вниз; свет ставит DressNight по имени модели.
# Уличные — по мотивам ташкентских: классический двурогий с подвесными фонарями, hi-tech с синей полосой,
# «ромашка» на площадях, консольный светодиодный вдоль дорог.
def b_stall_bulb(d):
    """Голая лампа накаливания на шнуре (оранжевый свет)."""
    d.cyl_y((0, -0.02, 0), 0.03, 0.02, d.seg(8), "PianoBlack")                 # розетка под навесом
    d.cyl_y((0, -0.33, 0), 0.005, 0.31, 4, "Rubber")                           # шнур
    d.cyl_y((0, -0.37, 0), 0.018, 0.05, d.seg(8), "PianoBlack", r1=0.02)      # патрон
    d.sp((0, -0.42, 0), 0.04, "BulbAmber", segs=8, rings=6, sc=(1, 1.3, 1))


def b_stall_shade(d):
    """Эмалированный абажур-колпак на шнуре, снизу светится (тёплый свет)."""
    s = d.seg(12)
    d.cyl_y((0, -0.02, 0), 0.03, 0.02, d.seg(8), "PianoBlack")
    d.cyl_y((0, -0.27, 0), 0.005, 0.25, 4, "Rubber")
    d.cyl_y((0, -0.30, 0), 0.03, 0.03, d.seg(8), "Metal")
    d.cyl_y((0, -0.40, 0), 0.2, 0.1, s, "Turquoise", r1=0.05)                  # колпак
    d.cyl_y((0, -0.405, 0), 0.19, 0.006, s, "Porcelain")                       # белая эмаль изнутри
    d.cyl_y((0, -0.41, 0), 0.12, 0.004, s, "BulbGlow")                         # свечение снизу
    d.sp((0, -0.43, 0), 0.035, "BulbGlow", segs=8, rings=5, sc=(1, 1.2, 1))


def b_stall_tube(d):
    """Светодиодная лампа-линейка 1.2 м на цепочках (холодный белый)."""
    for x in (-0.5, 0.5):
        d.tb((x, 0, 0), (x, -0.18, 0), 0.004, 4, "Metal")
    d.bx((0, -0.2, 0), (1.24, 0.04, 0.07), "TrimGrey")
    d.bx((0, -0.224, 0), (1.2, 0.012, 0.055), "LedGlow")


def b_stall_lantern(d):
    """Восточный латунный фонарь-шестигранник на цепочке (оранжевый)."""
    s = 6
    d.tb((0, 0, 0), (0, -0.25, 0), 0.006, 4, "Gold")
    d.cyl_y((0, -0.33, 0), 0.115, 0.08, s, "Gold", r1=0.02)                     # купол-крышка
    d.cyl_y((0, -0.6, 0), 0.095, 0.27, s, "BulbAmber", r1=0.1)                 # светящиеся стёкла
    for i in range(s):
        p = dir_(60.0 * i) * 0.103
        d.tb((p.x, -0.6, p.z), (p.x, -0.33, p.z), 0.008, 3, "Gold", cap=False)
    d.cyl_y((0, -0.66, 0), 0.03, 0.06, s, "Gold", r1=0.1)
    d.bl((0, -0.69, 0), 0.025, "Gold", sub=0, jit=0.0)


def b_stall_clamp(d):
    """Прожектор-«банка» на хомуте стойки прилавка, смотрит вперёд-вниз (+Z) — холодный белый."""
    d.cyl_y((0, -0.05, 0), 0.05, 0.1, d.seg(8), "PianoBlack")                  # хомут вокруг стойки
    d.beam((0, 0, 0.04), (0, 0, 0.17), 0.03, 0.03, "PianoBlack")
    d.tb((0, 0.04, 0.15), (0, -0.05, 0.29), 0.07, d.seg(10), "PianoBlack")
    d.tb((0, -0.05, 0.29), (0, -0.054, 0.296), 0.06, d.seg(10), "LedGlow")


def _fanus(d, x, ytop, z, k=1.0, glass="BulbAmber", frame="Gold", sides=8, finial=True):
    """Тело восточного фонаря-«фануса»: крышка-конус, расширяющееся к верху стекло, рёбра, поддон. ytop — точка подвеса, тело идёт вниз (≈0.7·k)."""
    s = d.seg(sides)
    d.cyl_y((x, ytop - 0.16 * k, z), 0.17 * k, 0.14 * k, s, frame, r1=0.025 * k)           # крышка
    d.cyl_y((x, ytop - 0.19 * k, z), 0.15 * k, 0.035 * k, s, frame)                         # венчик
    d.cyl_y((x, ytop - 0.56 * k, z), 0.12 * k, 0.37 * k, s, glass, r1=0.15 * k)             # светящиеся стёкла
    if d.lod == 0:
        for i in range(sides):
            p0, p1 = dir_(360.0 / sides * i) * 0.125 * k, dir_(360.0 / sides * i) * 0.155 * k
            d.tb((x + p0.x, ytop - 0.56 * k, z + p0.z), (x + p1.x, ytop - 0.19 * k, z + p1.z), 0.008 * k, 3, frame, cap=False)
    d.cyl_y((x, ytop - 0.62 * k, z), 0.04 * k, 0.06 * k, s, frame, r1=0.13 * k)             # поддон
    if finial:
        d.bl((x, ytop - 0.70 * k, z), 0.028 * k, frame, sub=0, jit=0.0)


def b_lantern_fanus(d):
    """Подвесной латунный фонарь-фанус на цепи, тёплый янтарь. Пивот — точка крепления к потолку."""
    d.tb((0, 0, 0), (0, -0.35, 0), 0.006, 4, "Gold")
    _fanus(d, 0, -0.35, 0)


def b_lantern_onion(d):
    """Подвесной фонарь с луковичным куполом: бирюзовая «луковка», светящийся бочонок, шнурок с кисточкой."""
    s = d.seg(10)
    d.tb((0, 0, 0), (0, -0.3, 0), 0.006, 4, "Gold")
    d.sp((0, -0.46, 0), 0.13, "Turquoise", segs=s, rings=5, sc=(1, 1.35, 1))
    d.tb((0, -0.3, 0), (0, -0.34, 0), 0.012, 4, "Gold")
    d.cyl_y((0, -0.86, 0), 0.1, 0.32, s, "BulbGlow", r1=0.12)
    d.cyl_y((0, -0.89, 0), 0.115, 0.04, s, "Gold")
    d.cyl_y((0, -0.545, 0), 0.125, 0.03, s, "Gold")
    d.tb((0, -0.89, 0), (0, -1.08, 0), 0.016, 4, "Rope")


def b_lantern_chandelier(d):
    """Люстра из фонарей: кольцо на трёх цепях, большой фанус в центре и шесть малых по кругу."""
    for i in range(3):
        p = dir_(120.0 * i) * 0.55
        d.tb((0, 0, 0), (p.x, -0.55, p.z), 0.006, 4, "Gold")
    n = 12
    for i in range(n):
        a, b = dir_(360.0 / n * i) * 0.55, dir_(360.0 / n * (i + 1)) * 0.55
        d.tb((a.x, -0.55, a.z), (b.x, -0.55, b.z), 0.015, 4, "Gold")
    _fanus(d, 0, -0.55, 0, k=1.0)
    for i in range(6):
        p = dir_(60.0 * i + 30) * 0.55
        _fanus(d, p.x, -0.55, p.z, k=0.5, sides=6)


def b_lantern_pole(d):
    """Напольный столб-светильник 3.1 м в восточном стиле: чугунное основание, золотые кольца, фанус на капители."""
    s = d.seg(10)
    d.cyl_y((0, 0, 0), 0.22, 0.25, s, "CastIron", r1=0.14)
    d.cyl_y((0, 0.25, 0), 0.1, 0.15, s, "Gold", r1=0.08)
    d.cyl_y((0, 0.4, 0), 0.075, 1.9, s, "CastIron", r1=0.055)
    if d.lod == 0:
        for y in (1.1, 2.0):
            d.cyl_y((0, y, 0), 0.095, 0.05, s, "Gold")
    d.cyl_y((0, 2.3, 0), 0.055, 0.1, s, "Gold", r1=0.14)
    _fanus(d, 0, 2.4 + 0.62, 0, k=1.0, finial=False)
    d.bl((0, 2.4 + 0.62 + 0.04, 0), 0.03, "Gold", sub=0, jit=0.0)


def b_lantern_sconce(d):
    """Настенное бра: пластина, изогнутая консоль, подвесной малый фонарь. Пивот — на стене, выступ вперёд (+Z)."""
    d.bx((0, 0, -0.02), (0.12, 0.34, 0.04), "CastIron")
    d.tb((0, 0.04, 0), (0, 0.1, 0.3), 0.018, d.seg(6), "Gold")
    d.tb((0, 0.1, 0.3), (0, 0.06, 0.34), 0.016, d.seg(6), "Gold")
    d.tb((0, 0.06, 0.34), (0, 0.0, 0.34), 0.006, 4, "Gold")
    _fanus(d, 0, 0.0, 0.34, k=0.65, sides=6)


def b_lantern_kerb(d):
    """Низкий фонарик на бортик лестницы 1 м: чугунная стойка, квадратный фонарь с пирамидальной крышей."""
    d.bx((0, 0.05, 0), (0.18, 0.1, 0.18), "CastIron")
    d.tb((0, 0.1, 0), (0, 0.5, 0), 0.03, d.seg(6), "CastIron")
    d.bx((0, 0.68, 0), (0.19, 0.3, 0.19), "BulbAmber")
    for sx in (-1, 1):
        for sz in (-1, 1):
            d.tb((sx * 0.1, 0.53, sz * 0.1), (sx * 0.1, 0.83, sz * 0.1), 0.012, 3, "Gold")
    d.cyl_y((0, 0.83, 0), 0.19, 0.14, 4, "Gold", r1=0.01)
    d.bl((0, 0.99, 0), 0.025, "Gold", sub=0, jit=0.0)


def _lantern_hang(d, x, y):
    """Подвесной фонарь классического столба: крышка, стёкла (BulbGlow), каркас, поддон. y — верх крюка."""
    s = d.seg(8)
    d.tb((x, y, 0), (x, y - 0.12, 0), 0.012, 4, "CastIron")
    d.cyl_y((x, y - 0.27, 0), 0.2, 0.15, s, "CastIron", r1=0.03)
    d.cyl_y((x, y - 0.62, 0), 0.11, 0.35, s, "BulbGlow", r1=0.15)
    if d.lod == 0:
        for i in range(6):
            p0, p1 = dir_(60.0 * i + 30) * 0.11, dir_(60.0 * i + 30) * 0.155
            d.tb((x + p0.x, y - 0.62, p0.z), (x + p1.x, y - 0.27, p1.z), 0.009, 3, "CastIron", cap=False)
    d.cyl_y((x, y - 0.72, 0), 0.03, 0.1, s, "CastIron", r1=0.11)


def b_lamp_classic2(d):
    """Классический двурогий столб 4.3 м (скверы и площади Ташкента): чугун с золотыми кольцами, два подвесных фонаря."""
    lod = d.lod
    s = d.seg(10)
    d.cyl_y((0, 0, 0), 0.24, 0.55, s, "CastIron", r1=0.15)
    d.cyl_y((0, 0.55, 0), 0.08, 3.2, s, "CastIron", r1=0.055)
    if lod == 0:
        for y in (0.55, 1.6, 3.3):
            d.cyl_y((0, y, 0), 0.1, 0.05, s, "Gold")
    d.cyl_y((0, 3.75, 0), 0.07, 0.35, s, "CastIron", r1=0.0)                   # шпиль
    d.bl((0, 4.18, 0), 0.05, "Gold", sub=0, jit=0.0)
    for sx in (-1, 1):
        arm = [(0, 3.45, 0), (sx * 0.25, 3.72, 0), (sx * 0.55, 3.85, 0), (sx * 0.78, 3.82, 0)]
        for a, b in (zip(arm, arm[1:]) if lod == 0 else [(arm[0], arm[-1])]):
            d.tb(a, b, 0.028, d.seg(6), "CastIron")
        if lod == 0:
            d.ring((sx * 0.3, 3.5, 0), 0.09, 0.011, 8, "CastIron", sides=3, axis="z")   # завиток
        _lantern_hang(d, sx * 0.78, 3.82)


def b_lamp_hitech(d):
    """Hi-tech опора 5 м: квадратная, с изломом наверху, синяя светодиодная полоса по стволу, плоская белая голова (+X)."""
    d.bx((0, 0.03, 0), (0.36, 0.06, 0.36), "Concrete")
    d.beam((0, 0.06, 0), (0, 4.6, 0), 0.13, 0.13, "TrimGrey", up=(0, 0, 1))
    d.beam((0, 4.55, 0), (0.95, 5.0, 0), 0.11, 0.11, "TrimGrey", up=(0, 0, 1))
    d.bx((1.15, 5.0, 0), (0.55, 0.07, 0.17), "TrimGrey")
    d.bx((1.17, 4.96, 0), (0.46, 0.015, 0.12), "LedGlow")
    d.bx((0, 2.3, 0.068), (0.03, 4.0, 0.012), "LedBlue")                       # полоса по стволу
    if d.lod == 0:
        d.bx((0, 2.3, -0.068), (0.03, 4.0, 0.012), "LedBlue")


def b_lamp_daisy(d):
    """«Ромашка» 9 м: конический ствол и пять рожков с плоскими светодиодными головами (площади, проспекты)."""
    s = d.seg(12)
    d.cyl_y((0, 0, 0), 0.26, 0.4, s, "Metal", r1=0.2)
    d.cyl_y((0, 0.4, 0), 0.16, 8.3, s, "Silver", r1=0.075)
    d.cyl_y((0, 8.7, 0), 0.12, 0.25, s, "Metal", r1=0.06)
    for i in range(5):
        yaw = 72.0 * i + 18.0
        with d.at((0, 0, 0), yaw):
            d.tb((0, 8.8, 0.05), (0, 9.15, 1.25), 0.035, d.seg(6), "Silver")
            d.bx((0, 9.17, 1.45), (0.2, 0.06, 0.5), "TrimGrey")
            d.bx((0, 9.135, 1.45), (0.15, 0.012, 0.42), "LedGlow")


def b_lamp_console(d):
    """Консольный светодиодный светильник 8 м вдоль дороги (+X — к проезжей части), холодный белый."""
    s = d.seg(8)
    d.cyl_y((0, 0, 0), 0.13, 7.7, s, "Metal", r1=0.065)
    d.tb((0, 7.55, 0), (1.55, 8.0, 0), 0.04, d.seg(6), "Metal")
    d.bx((1.85, 8.0, 0), (0.66, 0.08, 0.26), "TrimGrey")
    d.bx((1.87, 7.955, 0), (0.56, 0.015, 0.2), "LedGlow")
    if d.lod == 0:
        d.bx((0, 2.4, 0.11), (0.18, 0.4, 0.08), "TrimGrey")                    # лючок


def b_broom(d):
    """Метла дворника (для кат-сцен трейлера): берёзовая ручка, сноп соломы, перевязь. Пивот — низ снопа."""
    s = d.seg(8)
    d.cyl_y((0, 0.0, 0), 0.12, 0.38, s, "Rope", r1=0.035)       # сноп расширяется к земле
    d.cyl_y((0, 0.3, 0), 0.042, 0.05, s, "Rubber")              # перевязь
    d.cyl_y((0, 0.33, 0), 0.016, 1.0, d.seg(6), "WoodLight")    # ручка


def b_bucket(d):
    """Оцинкованное ведро с водой и дужкой (кат-сцена «полить перед прилавком»)."""
    s = d.seg(12)
    d.cyl_y((0, 0.0, 0), 0.12, 0.27, s, "Silver", r1=0.15)
    d.cyl_y((0, 0.235, 0), 0.142, 0.012, s, "AryqWater")
    d.cyl_y((0, 0.262, 0), 0.153, 0.014, s, "Metal")            # ободок
    d.beam((-0.15, 0.26, 0), (0, 0.4, 0), 0.012, 0.012, "Metal")
    d.beam((0, 0.4, 0), (0.15, 0.26, 0), 0.012, 0.012, "Metal")


def b_hay(d):
    """Охапка сена у ишака: несколько приплюснутых «облаков» соломы, пара клочков вокруг."""
    for c, r, sc in (((0, 0.16, 0), 0.42, (1.0, 0.45, 0.8)), ((0.25, 0.12, 0.18), 0.3, (1.0, 0.45, 0.9)),
                     ((-0.28, 0.1, -0.1), 0.28, (1.0, 0.4, 1.0)), ((0.55, 0.03, -0.3), 0.14, (1.2, 0.3, 0.8))):
        d.bl(c, r, "Rope", sub=1, sc=sc, jit=0.25, floor=0.0)


# ===================================================================== сквер (2026-12-22)
HAUZ_R, HAUZ_WATER = 6.0, 0.30


def b_hauz(d):
    """Хауз: восьмигранный каменный водоём 12 м, борт 0.5 м, две ступени снаружи, пояс майолики, вазы по углам.
    Вода — в Unity (Posht/Water): y=0.30, вписанный круг r 5.3."""
    lod = d.lod
    t8 = math.tan(math.pi / 8)

    def ring(ap, w, y0, y1, key, gap=0.0):
        for i in range(8):
            a = i * math.pi / 4
            side = 2 * (ap + w / 2) * t8 - gap
            d.bx((math.sin(a) * ap, (y0 + y1) / 2, math.cos(a) * ap), (side, y1 - y0, w), key, yaw=math.degrees(a))
    ring(HAUZ_R - 0.05, 0.5, 0.0, 0.14, "Stone")                                 # нижняя ступень
    ring(HAUZ_R - 0.35, 0.34, 0.0, 0.46, "Sand")                                 # борт
    ring(HAUZ_R - 0.35, 0.46, 0.46, 0.54, "Travertine")                          # полированная крышка — на ней сидят
    d.cyl_y((0, 0, 0), HAUZ_R - 0.5, 0.03, 8, "RishtanTurq")                     # дно
    for i in range(8):
        a = i * math.pi / 4
        yaw = math.degrees(a)
        n = Vector((math.sin(a), 0, math.cos(a)))
        u = Vector((math.cos(a), 0, -math.sin(a)))
        ap = HAUZ_R - 0.18 + 0.004
        L8 = 2 * ap * t8
        if lod < 2:
            d.bx(tuple(n * ap + Vector((0, 0.3, 0))), (L8 - 0.3, 0.2, 0.012), "MarketBlue", yaw=yaw)
        if lod == 0:
            m = 8
            for j in range(m):                                                   # ромбы-звёзды по поясу
                c = n * (ap + 0.008) + u * ((j + 0.5) / m - 0.5) * (L8 - 0.4) + Vector((0, 0.3, 0))
                r = 0.075
                for rot in (0.0, math.pi / 4):
                    pts = [c + (u * math.cos(rot + k * math.pi / 2) + Vector((0, 1, 0)) * math.sin(rot + k * math.pi / 2)) * r for k in range(4)]
                    d.face([tuple(q + n * 0.002 * (rot > 0)) for q in pts], d.k("Honey" if j % 2 else "ClothWhite"), out=tuple(n))
        # ваза на угловой тумбе
        b = a + math.pi / 8
        R = (HAUZ_R - 0.35) / math.cos(math.pi / 8)
        cx, cz = math.sin(b) * R, math.cos(b) * R
        d.bx((cx, 0.36, cz), (0.62, 0.72, 0.62), "Sand", yaw=math.degrees(b))
        d.bx((cx, 0.75, cz), (0.72, 0.07, 0.72), "Travertine", yaw=math.degrees(b))
        if i % 2 == 0:
            d.tb((cx, 0.78, cz), (cx, 1.12, cz), 0.15, d.seg(12), "Terracotta", r1=0.27)
            d.cyl_y((cx, 1.10, cz), 0.29, 0.05, d.seg(12), "Terracotta")
            if lod < 2:
                for k in range((6, 3)[lod]):
                    q = 2 * math.pi * k / (6, 3)[lod]
                    d.bl((cx + 0.14 * math.cos(q), 1.27, cz + 0.14 * math.sin(q)), 0.2, ("PetuniaWhite", "RosePink", "Leaf")[k % 3], sub=1, sc=(1, 0.8, 1))
        else:
            d.cyl_y((cx, 0.78, cz), 0.16, 0.06, d.seg(12), "Travertine")
            d.sp((cx, 0.99, cz), 0.19, "RishtanTurq", segs=d.seg(14), rings=(9, 6, 4)[lod])
    d.cyl_y((0, 0.03, 0), 0.55, 0.42, 8, "Sand", r1=0.42)                        # остров с соплом фонтана
    d.cyl_y((0, 0.45, 0), 0.5, 0.05, 8, "Travertine")
    d.cyl_y((0, 0.5, 0), 0.07, 0.2, d.seg(8), "Gold", r1=0.04)


def b_pergola(d):
    """Ишком — виноградная галерея: секция 4 м вдоль Z, пролёт 3.6 м, арочные рёбра. Секции ставятся встык."""
    lod = d.lod
    HX, H, L4 = 1.8, 2.35, 4.0
    na = (9, 5, 3)[lod]
    arc = [(-HX * math.cos(math.pi * i / (na - 1)), H + 0.75 * math.sin(math.pi * i / (na - 1))) for i in range(na)]
    for z in ((-2.0, 0.0, 2.0) if lod < 2 else (-2.0, 2.0)):
        for sx in (-1, 1):
            d.bx((sx * HX, H / 2, z), (0.1, H, 0.1), "TealDeep")
            if lod == 0:
                d.bx((sx * HX, 0.1, z), (0.2, 0.2, 0.2), "Stone")
                d.bx((sx * HX, H - 0.05, z), (0.16, 0.05, 0.16), "Gold")
        for p, q in zip(arc, arc[1:]):
            d.beam((p[0], p[1], z), (q[0], q[1], z), 0.07, 0.07, "TealDeep")
    for p in (arc if lod == 0 else arc[::2]):                                    # продольные прутья
        d.beam((p[0], p[1], -L4 / 2), (p[0], p[1], L4 / 2), 0.035, 0.035, "TealDeep")
    r = random.Random(17)
    if lod == 0:                                                                 # штамбы лозы у столбов
        for sx, z in ((-1, -2.0), (1, 0.0), (-1, 2.0)):
            pts = [Vector((sx * (HX - 0.1) + 0.07 * math.cos(i * 1.7), i * H / 5, z + 0.12 + 0.07 * math.sin(i * 1.7))) for i in range(6)]
            for a, b in zip(pts, pts[1:]):
                d.tb(tuple(a), tuple(b), 0.045, 5, "WoodMid", r1=0.038)
    d.leaf_cell = "grape"
    n = (30, 14, 7)[lod]
    for i in range(n):
        t = r.uniform(0.0, 1.0)
        a = math.pi * t
        z = -L4 / 2 + L4 * (i + 0.5) / n + r.uniform(-0.2, 0.2)
        c = (-(HX + 0.05) * math.cos(a), H + 0.82 * math.sin(a), z)
        d.bl(c, (0.46, 0.66, 0.95)[lod] * r.uniform(0.85, 1.15), r.choice(["Leaf", "LeafBright", "LeafBright", "LeafDeep"]), sub=1, sc=(1, 0.5, 1))
    for i in range((8, 4, 2)[lod]):                                              # плети по бокам
        sx = -1 if i % 2 else 1
        d.bl((sx * HX, r.uniform(1.1, 2.1), r.uniform(-1.9, 1.9)), (0.4, 0.5, 0.7)[lod], r.choice(["Leaf", "LeafDeep"]), sub=1, sc=(0.45, 1.2, 0.9))
    d.leaf_cell = None
    for i in range((14, 6, 0)[lod]):                                             # гроздья
        a = math.pi * r.uniform(0.2, 0.8)
        x, z = -(HX - 0.12) * math.cos(a), r.uniform(-1.8, 1.8)
        y = H + 0.7 * math.sin(a) - 0.2
        key = "GrapeGreen" if i % 2 else "GrapeDark"
        for k, (dy, rr) in enumerate(((0.0, 0.1), (-0.1, 0.085), (-0.2, 0.055))[:3 if lod == 0 else 1]):
            for q in range((4, 3, 1)[k] if lod == 0 else 1):
                w = 2 * math.pi * q / 4 + k
                off = rr * 0.55 if lod == 0 else 0
                d.sp((x + off * math.cos(w), y + dy, z + off * math.sin(w)), 0.05 if lod == 0 else 0.11, key, segs=6, rings=4)


def b_tapchan(d):
    """Тапчан 2.4x2.0 м: помост с резной спинкой с трёх сторон, курпачи, подушки, хонтахта с чайником, пиалами и лепёшкой."""
    lod = d.lod
    W, D2, H = 2.4, 2.0, 0.5
    for sx in (-1, 1):
        for sz in (-1, 1):
            x, z = sx * (W / 2 - 0.07), sz * (D2 / 2 - 0.07)
            top = 1.0 if sz < 0 or lod == 0 else 1.0
            d.bx((x, top / 2, z), (0.11, top, 0.11), "WoodDark")
            if lod == 0:
                d.sp((x, top + 0.06, z), 0.07, "WoodDark", segs=10, rings=6)
    d.bx((0, H - 0.05, 0), (W, 0.1, D2), "WoodMid")
    d.bx((0, H - 0.14, D2 / 2 - 0.03), (W - 0.2, 0.12, 0.04), "WoodDark")
    # спинка: перила и балясины сзади и по бокам
    rails = [((-W / 2 + 0.07, -D2 / 2 + 0.07), (W / 2 - 0.07, -D2 / 2 + 0.07)), ((-W / 2 + 0.07, -D2 / 2 + 0.07), (-W / 2 + 0.07, D2 / 2 - 0.07)),
             ((W / 2 - 0.07, -D2 / 2 + 0.07), (W / 2 - 0.07, D2 / 2 - 0.07))]
    for (x0, z0), (x1, z1) in rails:
        d.beam((x0, 0.94, z0), (x1, 0.94, z1), 0.06, 0.07, "WoodDark")
        if lod < 2:
            m = (11, 5)[lod]
            for i in range(1, m):
                t = i / m
                x, z = x0 + (x1 - x0) * t, z0 + (z1 - z0) * t
                if lod == 0:
                    d.tb((x, H, z), (x, 0.7, z), 0.016, 6, "WoodMid", r1=0.028)
                    d.tb((x, 0.7, z), (x, 0.92, z), 0.028, 6, "WoodMid", r1=0.016)
                else:
                    d.bx((x, 0.71, z), (0.04, 0.42, 0.04), "WoodMid")
    # курпачи буквой П
    y = H + 0.045
    d.bx((0, H + 0.006, 0), (W - 0.24, 0.012, D2 - 0.2), "Bordo")
    for c, s, key in (((0, y, -0.66), (W - 0.3, 0.09, 0.5), "AdrasPink"), ((-0.88, y, 0.2), (0.46, 0.09, 1.2), "Cobalt"), ((0.88, y, 0.2), (0.46, 0.09, 1.2), "AdrasPurple")):
        d.bx(c, s, key)
        if lod == 0:                                                             # полосы адраса
            long_x = s[0] > s[2]
            m = 7
            for i in range(m):
                t = (i + 0.5) / m - 0.5
                q = (c[0] + t * s[0], c[1] + 0.046, c[2]) if long_x else (c[0], c[1] + 0.046, c[2] + t * s[2])
                d.bx(q, (0.07, 0.004, s[2] * 0.96) if long_x else (s[0] * 0.96, 0.004, 0.07), "Honey" if i % 2 else "ClothWhite")
    if lod < 2:
        for x, key in ((-0.75, "ClothRed"), (0.0, "Honey"), (0.75, "TealDeep")):
            d.sp((x, H + 0.24, -0.82), 0.2, key, segs=d.seg(12), rings=6, sc=(1.35, 0.85, 0.5))
    # хонтахта
    d.bx((0, H + 0.26, 0.2), (0.86, 0.045, 0.7), "WoodLight")
    for sx in (-1, 1):
        for sz in (-1, 1):
            d.bx((sx * 0.36, H + 0.13, 0.2 + sz * 0.28), (0.05, 0.24, 0.05), "WoodDark")
    ty = H + 0.285
    d.bx((0, ty, 0.2), (0.62, 0.006, 0.5), "ClothWhite")
    d.sp((0.18, ty + 0.085, 0.12), 0.085, "Cobalt", segs=d.seg(14), rings=(8, 5, 4)[lod], sc=(1, 0.92, 1))
    if lod == 0:
        d.sp((0.18, ty + 0.17, 0.12), 0.022, "Gold", segs=8, rings=5)
        d.tb((0.25, ty + 0.08, 0.12), (0.34, ty + 0.14, 0.12), 0.02, 8, "Cobalt", r1=0.011)
        for x, z in ((0.0, 0.34), (0.2, 0.34), (-0.22, 0.02)):
            d.tb((x, ty, z), (x, ty + 0.05, z), 0.024, 12, "Porcelain", r1=0.05)
            d.cyl_y((x, ty + 0.045, z), 0.043, 0.002, 12, "Honey")
    d.sp((-0.18, ty + 0.03, 0.22), 0.13, "NonCrust", segs=d.seg(16), rings=(7, 5, 4)[lod], sc=(1, 0.28, 1))
    if lod == 0:
        d.cyl_y((-0.18, ty + 0.058, 0.22), 0.06, 0.008, 12, "NonCenter")


def b_flower_star(d):
    """Круглая клумба 5 м: каменный бортик, восьмиконечная звезда из цветов (два цвета), в центре — куст роз."""
    lod = d.lod
    n = (32, 20, 12)[lod]
    R = 2.4
    for i in range(n):
        a = 2 * math.pi * (i + 0.5) / n
        d.bx((R * math.sin(a), 0.13, R * math.cos(a)), (2 * R * math.pi / n * 0.96, 0.26, 0.2), "Stone", yaw=math.degrees(a))
    d.cyl_y((0, 0, 0), R - 0.08, 0.17, n, "Soil")
    r = random.Random(41)
    star = lambda x, z: min(max(abs(x), abs(z)), (abs(x) + abs(z)) * 0.7071) - 1.45
    step = (0.23, 0.36, 0.6)[lod]
    m = int(2.2 / step)
    for i in range(-m, m + 1):
        for j in range(-m, m + 1):
            x, z = i * step + r.uniform(-0.05, 0.05), (j + (i % 2) * 0.5) * step + r.uniform(-0.05, 0.05)
            q = math.hypot(x, z)
            if q > 2.1 or q < 0.55:
                continue
            s = star(x, z)
            key = "FlowerYellow" if s < -0.75 else "PoppyRed" if s < -0.12 else "Leaf" if s < 0.1 else "PetuniaWhite" if (i + j) % 3 else "Lavender"
            d.bl((x, 0.25 + (0.05 if s < 0 else 0.0), z), step * (0.62 if lod == 0 else 0.7), key, sub=0, sc=(1, 0.75, 1), floor=0.17)
    for k in range((7, 4, 2)[lod]):
        a = 2 * math.pi * k / (7, 4, 2)[lod]
        d.bl((0.25 * math.cos(a), 0.55 + 0.12 * (k % 2), 0.25 * math.sin(a)), (0.32, 0.4, 0.5)[lod], ("LeafDeep", "RoseRed", "Leaf")[k % 3], sub=1, floor=0.2)


# ===================================================================== праздники и своя лавка (2026-12-22)
def b_karnay(d):
    """Карнай: прямая медная труба 2.1 м с раструбом. Pivot — мундштук, труба идёт по +Z."""
    s = d.seg(12)
    d.tb((0, 0, 0), (0, 0, 0.05), 0.026, s, "Gold", r1=0.014)
    d.tb((0, 0, 0.05), (0, 0, 1.55), 0.015, s, "Copper", r1=0.026)
    for z in (0.35, 0.8, 1.25):
        d.tb((0, 0, z), (0, 0, z + 0.05), 0.03, s, "Gold")
    prof = [(1.55, 0.026), (1.72, 0.036), (1.86, 0.058), (1.97, 0.095), (2.05, 0.15), (2.09, 0.2)]
    for (z0, r0), (z1, r1) in zip(prof, prof[1:]):
        d.tb((0, 0, z0), (0, 0, z1), r0, s + 4, "Copper", r1=r1, cap=False)
        d.tb_in((0, 0, z0), (0, 0, z1), r0 - 0.004, s + 4, "Gold", r1=r1 - 0.004)
    if d.lod == 0:
        d.ring((0, 0, 2.09), 0.2, 0.008, 20, "Gold", sides=5, axis="z")


def b_surnay(d):
    """Сурнай: деревянная дудка 0.5 м с раструбом. Pivot — трость, по +Z."""
    s = d.seg(10)
    d.tb((0, 0, 0), (0, 0, 0.05), 0.005, 5, "Rope")
    d.tb((0, 0, 0.05), (0, 0, 0.38), 0.014, s, "WoodDark", r1=0.02)
    d.tb((0, 0, 0.38), (0, 0, 0.5), 0.02, s, "WoodDark", r1=0.048)
    d.tb((0, 0, 0.36), (0, 0, 0.385), 0.024, s, "Gold")


def b_doira(d):
    """Дойра: обечайка, кожа и кольца внутри. Pivot — центр, кожа смотрит в +Z."""
    n = d.seg(28)
    d.tb((0, 0, -0.03), (0, 0, 0.03), 0.225, n, "WoodDark", cap=False)
    d.tb_in((0, 0, -0.03), (0, 0, 0.03), 0.213, n, "WoodMid")
    d.tb((0, 0, 0.026), (0, 0, 0.032), 0.222, n, "Cream")
    d.ring((0, 0, 0.03), 0.222, 0.007, n, "Bordo", sides=4, axis="z")
    if d.lod == 0:
        for i in range(24):
            a = 2 * math.pi * i / 24
            d.ring((0.198 * math.cos(a), 0.198 * math.sin(a), -0.012), 0.012, 0.0025, 6, "Silver", sides=3, axis="z")


def b_rubab(d):
    """Рубаб: корпус-луковица, длинный гриф, колки. Pivot — центр корпуса, гриф по +X вверх."""
    s = d.seg(14)
    d.sp((0, 0, 0), 0.15, "WoodDark", segs=s, rings=8, sc=(1.25, 1.0, 0.75))
    d.tb((0, 0, 0.095), (0, 0, 0.112), 0.118, s, "Cream")
    d.beam((0.14, 0.02, 0.05), (0.85, 0.16, 0.05), 0.035, 0.03, "WoodMid", up=(0, 0, 1))
    d.beam((0.83, 0.155, 0.05), (0.98, 0.2, 0.02), 0.045, 0.04, "WoodDark", up=(0, 0, 1))
    if d.lod == 0:
        for i in range(5):
            x = 0.86 + 0.026 * i
            d.tb((x, 0.12 + 0.008 * i, 0.04), (x - 0.01, 0.23 + 0.008 * i, 0.04), 0.006, 5, "Cream")
        for i in range(6):
            x = 0.22 + i * 0.1
            d.beam((x, 0.02 + x * 0.16, 0.068), (x + 0.006, 0.055 + x * 0.16, 0.068), 0.004, 0.004, "Gold", up=(0, 0, 1))


def _kazan(d, y, R, fill, bump):
    """Чугунный казан: чаша, борт, ушки; внутри — еда с бугорками."""
    s = d.seg(24)
    prof = [(0.0, 0.28), (0.1, 0.55), (0.26, 0.8), (0.45, 0.95), (0.62, 1.0)]
    for (h0, r0), (h1, r1) in zip(prof, prof[1:]):
        d.tb((0, y + h0 * R, 0), (0, y + h1 * R, 0), r0 * R, s, "CastIron", r1=r1 * R, cap=h0 == 0)
        d.tb((0, y + h1 * R, 0), (0, y + h0 * R, 0), r1 * R - 0.015, s, "SootDark", r1=r0 * R - 0.015, cap=False)
    d.ring((0, y + 0.62 * R, 0), R, 0.018, s, "CastIron", sides=6, axis="y")
    for k in range(4):
        with d.at((0, 0, 0), 90 * k + 45):
            d.bx((0, y + 0.56 * R, R + 0.03), (0.16, 0.03, 0.08), "CastIron")
    d.cyl_y((0, y + 0.44 * R, 0), 0.94 * R, 0.02, s, fill)
    if bump and d.lod == 0:
        for i in range(70):
            a, q = d.r.uniform(0, 6.283), math.sqrt(d.r.random()) * 0.85 * R
            d.bl((q * math.cos(a), y + 0.47 * R + 0.05 * (1 - q / R), q * math.sin(a)), d.r.uniform(0.025, 0.05),
                 bump[i % len(bump)], sub=0, sc=(1.2, 0.7, 1.2), jit=0.2)


def _hearth(d, R, h):
    """Очаг: кольцо сырцового кирпича с топкой, дрова и огонь."""
    n = d.seg(18)
    for row in range(3 if d.lod == 0 else 1):
        hh = h / (3 if d.lod == 0 else 1)
        for i in range(n):
            a = 360.0 * (i + 0.5 * (row % 2)) / n
            if min(a % 360, 360 - a % 360) < 22 and row < 2:
                continue
            with d.at((0, 0, 0), a):
                d.bx((0, hh * (row + 0.5), R), (2 * math.pi * R / n * 0.94, hh * 0.92, 0.14), ("SunBrick", "Clay", "SunBrick")[(i + row) % 3])
    for k in range(5):
        d.tb((-0.12 + 0.06 * k, 0.05 + 0.02 * (k % 2), R * 0.4), (-0.1 + 0.05 * k, 0.05, R + 0.5), 0.032, 6, "BarkGrey" if k % 2 else "WoodDark")
    for k in range(6 if d.lod == 0 else 2):
        d.bl((-0.16 + 0.065 * k, 0.1 + 0.03 * (k % 3), R * 0.7), 0.055, "BulbAmber", sub=0, sc=(0.8, 1.5, 0.8), jit=0.3)


def b_kazan_plov(d):
    """Праздничный плов: казан 1.3 м на очаге, рис с морковью и нутом, шумовка."""
    _hearth(d, 0.66, 0.5)
    _kazan(d, 0.38, 0.72, "PlovRice", ("PlovRice", "Carrot", "PlovRice", "Kazy", "NonCrust"))
    d.beam((0.2, 0.75, 0.1), (0.75, 1.25, 0.35), 0.025, 0.02, "WoodLight")
    d.cyl_y((0.16, 0.71, 0.08), 0.1, 0.012, d.seg(10), "Metal")


def b_kazan_sumalak(d):
    """Сумаляк: казан тёмно-медовой массы, длинное деревянное весло."""
    _hearth(d, 0.6, 0.46)
    _kazan(d, 0.35, 0.64, "Date", None)
    if d.lod == 0:
        for k in range(3):
            d.ring((0.1 * k - 0.1, 0.655, 0.05), 0.12 + 0.12 * k, 0.012, 18, "Raisin", sides=4, axis="y")
    d.beam((0.1, 0.55, 0.0), (0.95, 1.45, 0.0), 0.045, 0.035, "WoodLight")
    d.beam((-0.03, 0.42, 0.0), (0.14, 0.6, 0.0), 0.13, 0.025, "WoodLight")


def _lyagan(d, x, y, z, R, heap):
    s = d.seg(16)
    d.cyl_y((x, y, z), R * 0.6, 0.012, s, "Porcelain", r1=R * 0.7)
    d.cyl_y((x, y + 0.012, z), R * 0.7, 0.028, s, "CobaltMaj", r1=R, cap=False)
    d.cyl_y((x, y + 0.03, z), R * 0.9, 0.006, s, "Porcelain")
    if heap:
        for i in range(12 if d.lod == 0 else 4):
            a = i * 2.4
            q = R * 0.55 * math.sqrt(i / 12.0)
            d.bl((x + q * math.cos(a), y + 0.055 + 0.05 * (1 - q / R), z + q * math.sin(a)), R * 0.26, heap[i % len(heap)], sub=0, sc=(1, 0.8, 1), jit=0.15)


def b_wedding_table(d):
    """Свадебный стол 3 м: белая скатерть с золотой каймой, лепёшки стопками, ляганы, фрукты, чайники, цветы."""
    H = 0.76
    d.bx((0, H, 0), (3.0, 0.04, 0.9), "ClothWhite")
    for z in (-0.455, 0.455):
        d.bx((0, H - 0.3, z), (3.02, 0.6, 0.012), "ClothWhite")
        d.bx((0, H - 0.56, z * 1.004), (3.02, 0.05, 0.016), "Gold")
    for x in (-1.505, 1.505):
        d.bx((x, H - 0.3, 0), (0.012, 0.6, 0.92), "ClothWhite")
        d.bx((x * 1.002, H - 0.56, 0), (0.016, 0.05, 0.92), "Gold")
    if d.lod == 0:
        for k in range(9):
            x = -1.32 + k * 0.33
            for z in (-0.462, 0.462):
                d.tb((x, H - 0.28, z), (x, H - 0.28, z * 1.012), 0.07, 8, "Bordo" if k % 2 else "CobaltMaj")
    y = H + 0.022
    _lyagan(d, 0, y, 0.0, 0.27, ("PlovRice", "Carrot", "PlovRice"))
    _lyagan(d, -0.85, y, 0.12, 0.2, ("GrapeGreen", "AppleRed", "Pomegranate"))
    _lyagan(d, 0.85, y, 0.12, 0.2, ("SamsaCrust", "SamsaCrust"))
    for sx in (-1.25, 1.25):
        for k in range(4):
            d.cyl_y((sx, y + 0.035 * k, -0.12), 0.15, 0.03, d.seg(16), "NonCrust", r1=0.145)
            if k == 3:
                d.cyl_y((sx, y + 0.035 * k + 0.03, -0.12), 0.085, 0.004, d.seg(12), "NonCenter")
    for sx in (-0.42, 0.42):
        d.sp((sx, y + 0.085, -0.2), 0.085, "CobaltMaj", segs=d.seg(14), rings=8, sc=(1, 0.9, 1), floor=y)
        d.cyl_y((sx, y + 0.155, -0.2), 0.035, 0.02, 8, "Gold", r1=0.02)
        d.tb((sx + 0.07, y + 0.07, -0.2), (sx + 0.155, y + 0.14, -0.2), 0.016, 6, "CobaltMaj", r1=0.01)
        if d.lod == 0:
            for j in range(4):
                d.cyl_y((sx - 0.13 + 0.09 * j, y, 0.24), 0.024, 0.045, 8, "Porcelain", r1=0.042)
    for sx in (-0.62, 0.62):
        d.cyl_y((sx, y, -0.28), 0.05, 0.14, d.seg(10), "RishtanTurq", r1=0.065)
        for k in range(7 if d.lod == 0 else 3):
            a = k * 0.9
            d.bl((sx + 0.07 * math.cos(a), y + 0.22 + 0.04 * (k % 3), -0.28 + 0.07 * math.sin(a)), 0.055, ("RoseRed", "PetuniaWhite", "RosePink")[k % 3], sub=0, jit=0.2)


def b_dastarkhan(d):
    """Дастархан на земле: ковёр с каймой, скатерть, лепёшки, ляганы, чайник, курпачи по краям."""
    d.bx((0, 0.012, 0), (3.6, 0.024, 2.8), "Bordo")
    d.bx((0, 0.018, 0), (3.3, 0.024, 2.5), "Gold")
    d.bx((0, 0.022, 0), (3.2, 0.024, 2.4), "CobaltMaj")
    if d.lod == 0:
        for k in range(8):
            for z in (-1.32, 1.32):
                d.bx((-1.55 + k * 0.443, 0.026, z), (0.16, 0.004, 0.09), "Cream", yaw=45)
    d.bx((0, 0.04, 0), (2.3, 0.02, 1.0), "ClothWhite")
    for z, key in ((-0.92, "AdrasPink"), (0.92, "AdrasPurple")):
        for x in (-0.8, 0.8):
            d.obox((x, 0.075, z), ((0.74, 0, 0), (0, 0.045, 0), (0, 0, 0.3)), key)
    y = 0.052
    _lyagan(d, -0.05, y, 0, 0.27, ("PlovRice", "Carrot", "PlovRice"))
    _lyagan(d, 0.75, y, 0.12, 0.18, ("GrapeGreen", "AppleRed", "Pomegranate"))
    for k in range(3):
        d.cyl_y((-0.75, y + 0.032 * k, 0.05), 0.15, 0.028, d.seg(16), "NonCrust", r1=0.145)
    d.sp((0.42, y + 0.085, -0.25), 0.085, "CobaltMaj", segs=d.seg(14), rings=8, sc=(1, 0.9, 1), floor=y)
    d.cyl_y((0.42, y + 0.155, -0.25), 0.035, 0.02, 8, "Gold", r1=0.02)
    if d.lod == 0:
        for j in range(6):
            d.cyl_y((-0.95 + 0.38 * j, y, 0.36 if j % 2 else -0.36), 0.024, 0.045, 8, "Porcelain", r1=0.042)


# ===================================================================== реестр
# Имя -> (билдер, число LOD, группа рендера)
ASSETS = {
    "Tree_Mulberry": (b_mulberry, 3, "plants"),
    "Aivan_Grape": (b_aivan, 3, "plants"),
    "Flowerbed_Roses": (b_flowerbed, 2, "plants"),
    "Pot_Geranium_A": (b_pot_a, 2, "plants"),
    "Pot_Geranium_B": (b_pot_b, 2, "plants"),
    "Pot_Geranium_C": (b_pot_c, 2, "plants"),
    "Bush_Boxwood": (b_boxwood, 2, "plants"),
    "Tub_Oleander": (b_oleander, 2, "plants"),
    "Tree_Spruce": (b_spruce, 3, "plants2"),
    "Tree_Thuja": (b_thuja, 3, "plants2"),
    "Bush_Lilac": (b_lilac, 2, "plants2"),
    "Pot_Marigold": (b_pot_marigold, 2, "plants2"),
    "Planter_Long": (b_planter_long, 2, "plants2"),
    "Fountain_Big": (b_fountain_big, 3, "street"),
    "Hauz": (b_hauz, 3, "park"),
    "Pergola_4m": (b_pergola, 3, "park"),
    "Tapchan": (b_tapchan, 3, "park"),
    "Flowerbed_Star": (b_flower_star, 3, "park"),
    "Aryq_4m": (b_aryq, 2, "street"),
    "Aryq_Bridge": (b_aryq_bridge, 2, "street"),
    "Bench": (b_bench, 2, "street"),
    "Bin": (b_bin, 2, "street"),
    "DrinkFountain": (b_fountain, 2, "street"),
    "StreetLamp": (b_lamp, 3, "street"),
    "Signpost": (b_signpost, 2, "street"),
    "BusStop": (b_bus_stop, 2, "city"),
    "Bollard": (b_bollard, 2, "city"),
    "UtilityPole": (b_utility_pole, 2, "city"),
    "RoadSign": (b_road_sign, 2, "city"),
    "BikeRack": (b_bike_rack, 2, "city"),
    "InfoBoard": (b_info_board, 2, "city"),
    "AC_Unit": (b_ac_unit, 2, "city"),
    "Garland_Flags_8m": (b_garland_flags, 2, "fair"),
    "Garland_Bulbs_8m": (b_garland_bulbs, 2, "fair"),
    "Fair_NavruzArch": (b_navruz_arch, 3, "fair"),
    "Fair_CraftTent": (b_craft_tent, 3, "fair"),
    "Fair_TastingTable": (b_tasting_table, 2, "fair"),
    "Crates_Empty_A": (b_crates_a, 2, "wholesale"),
    "Crates_Empty_B": (b_crates_b, 2, "wholesale"),
    "FloorScale": (b_floor_scale, 2, "wholesale"),
    "Pallet_Sacks": (b_pallet_sacks, 2, "wholesale"),
    "Truck_Small": (b_truck, 3, "wholesale"),
    "Arba_Cart": (b_arba, 2, "wholesale"),
    "Bicycle": (b_bicycle, 2, "life"),
    "Moped": (b_moped, 2, "life"),
    "Broom": (b_broom, 1, "life"),
    "Bucket": (b_bucket, 1, "life"),
    "Hay": (b_hay, 1, "life"),
    "StallLamp_Bulb": (b_stall_bulb, 1, "lamps"),
    "StallLamp_Shade": (b_stall_shade, 2, "lamps"),
    "StallLamp_Tube": (b_stall_tube, 1, "lamps"),
    "StallLamp_Lantern": (b_stall_lantern, 2, "lamps"),
    "StallLamp_Clamp": (b_stall_clamp, 1, "lamps"),
    "Lamp_Classic2": (b_lamp_classic2, 2, "lamps"),
    "Lamp_HiTech": (b_lamp_hitech, 2, "lamps"),
    "Lamp_Daisy": (b_lamp_daisy, 2, "lamps"),
    "Lamp_Console": (b_lamp_console, 2, "lamps"),
    "Lantern_Fanus": (b_lantern_fanus, 2, "lamps"),
    "Lantern_Onion": (b_lantern_onion, 2, "lamps"),
    "Lantern_Chandelier": (b_lantern_chandelier, 2, "lamps"),
    "Lantern_Pole": (b_lantern_pole, 2, "lamps"),
    "Lantern_Sconce": (b_lantern_sconce, 2, "lamps"),
    "Lantern_Kerb": (b_lantern_kerb, 2, "lamps"),
    "Karnay": (b_karnay, 2, "feast"),
    "Surnay": (b_surnay, 2, "feast"),
    "Doira": (b_doira, 2, "feast"),
    "Rubab": (b_rubab, 2, "feast"),
    "Kazan_Plov": (b_kazan_plov, 2, "feast"),
    "Kazan_Sumalak": (b_kazan_sumalak, 2, "feast"),
    "Wedding_Table": (b_wedding_table, 2, "feast"),
    "Dastarkhan": (b_dastarkhan, 2, "feast"),
    # Cat_Sleeping и голуби — живые, из частей: generate_animals.py
}
# pivot не на земле (подвес) — не проверяем minY
HANGING = {"Garland_Flags_8m", "Garland_Bulbs_8m", "AC_Unit", "StallLamp_Bulb", "StallLamp_Shade", "StallLamp_Tube",
           "StallLamp_Lantern", "StallLamp_Clamp", "Lantern_Fanus", "Lantern_Onion", "Lantern_Chandelier", "Lantern_Sconce", "Karnay", "Surnay", "Doira", "Rubab"}


def build(col, name, lod):
    fn = ASSETS[name][0]
    d = D(lod=lod, seed=zlib.crc32(name.encode()))
    fn(d)
    return d.finish_obj(f"SM_{name}_LOD{lod}", col)


def tris(ob):
    ob.data.calc_loop_triangles()
    return len(ob.data.loop_triangles)


def min_y(ob):
    return min(v.co.z for v in ob.data.vertices)  # Blender Z = Unity Y


def fresh_col(name="Props"):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    return L.reset_collection(name)


def stats(names=None):
    print(f"{'asset':24s} {'LOD0':>6s} {'LOD1':>6s} {'LOD2':>6s}  minY")
    rows = []
    for name in names or ASSETS:
        col = fresh_col()
        objs = [build(col, name, lod) for lod in range(ASSETS[name][1])]
        t = [tris(o) for o in objs]
        my = min(min_y(o) for o in objs)
        flag = "" if name in HANGING or abs(my) < 0.01 else "  <-- minY!"
        print(f"{name:24s} " + " ".join(f"{x:6d}" for x in t + [0] * (3 - len(t))) + f"  {my:+.3f}{flag}")
        rows.append((name, t, my))
    return rows


def export_all(names=None):
    """FBX на каждую модель: SM_<Имя>.fbx с объектами SM_<Имя>_LOD0..n."""
    written = []
    for name in names or ASSETS:
        col = fresh_col()
        objs = [build(col, name, lod) for lod in range(ASSETS[name][1])]
        t = [tris(o) for o in objs]
        path = os.path.join(OUT_DIR, f"SM_{name}.fbx")
        L.export_fbx(objs, path)
        written.append((os.path.relpath(path, L.ROOT), t))
    print("EXPORTED", len(written))
    for p, t in written:
        print("  ", p, t)
    return written


# ===================================================================== превью
LAYOUTS = {
    # группа: [(имя, x, z, yaw)], камера (pos, look), lens, размер плитки
    "plants": ([("Tree_Mulberry", -4.2, -1.5, 0), ("Aivan_Grape", 2.2, -2.2, 15), ("Flowerbed_Roses", -1.0, 2.0, 0),
                ("Pot_Geranium_A", 1.2, 2.6, 0), ("Pot_Geranium_B", 1.7, 2.75, 0), ("Pot_Geranium_C", 2.25, 2.6, 0),
                ("Bush_Boxwood", 3.4, 2.4, 0), ("Tub_Oleander", 4.6, 2.0, 0)],
               ((1.0, 3.6, 10.5), (0.3, 1.3, 0.0)), 30, 14.0),
    "lamps": ([("Lamp_Classic2", -4.5, -1.0, 0), ("Lamp_HiTech", -1.8, -1.2, 0), ("Lamp_Daisy", 1.6, -2.6, 0),
               ("Lamp_Console", 4.2, -1.0, 0), ("StallLamp_Bulb", -2.2, 2.4, 0, 2.3), ("StallLamp_Shade", -1.1, 2.4, 0, 2.3),
               ("StallLamp_Tube", 0.5, 2.4, 0, 2.3), ("StallLamp_Lantern", 2.0, 2.4, 0, 2.3), ("StallLamp_Clamp", 3.0, 2.4, 0, 2.0)],
              ((0.0, 4.5, 15.0), (0.0, 3.6, 0.0)), 32, 16.0),
    "plants2": ([("Tree_Spruce", -3.2, -1.0, 0), ("Tree_Thuja", -1.2, -0.6, 0), ("Bush_Lilac", 0.6, -0.4, 0),
                 ("Pot_Marigold", 2.0, 1.4, 0), ("Planter_Long", 0.4, 1.7, 0), ("Fountain_Big", 3.8, -2.5, 0)],
                ((1.0, 3.4, 11.0), (0.3, 1.4, -0.6)), 30, 14.0),
    "street": ([("Aryq_4m", -3.0, -2.0, 0), ("Aryq_4m", -3.0, 2.0, 0), ("Aryq_Bridge", -3.0, 0.4, 0),
                ("Bench", -0.6, -0.6, 90), ("Bin", -0.6, 0.7, 0), ("DrinkFountain", 1.2, 1.2, -20),
                ("StreetLamp", 0.9, -1.6, 0), ("Signpost", 3.0, 0.4, 0)],
               ((5.0, 3.2, 7.5), (-0.6, 1.0, -0.2)), 30, 12.0),
    "fair": ([("Fair_NavruzArch", 0.0, -1.0, 0), ("Fair_CraftTent", -5.0, -0.5, 25), ("Fair_TastingTable", 4.6, 0.5, -15),
              ("Garland_Flags_8m", -4.0, 2.2, 0, 3.4), ("Garland_Bulbs_8m", -4.0, 3.2, 0, 3.1)],
             ((1.0, 3.4, 12.0), (0.0, 1.8, 0.0)), 30, 16.0),
    "wholesale": ([("Truck_Small", -2.6, -0.6, 120), ("Arba_Cart", 1.5, -1.6, -30), ("Crates_Empty_A", 0.8, 1.4, 0),
                   ("Crates_Empty_B", 2.7, 0.9, -15), ("FloorScale", -0.6, 1.9, 20), ("Pallet_Sacks", 3.6, -1.4, 10)],
                  ((2.5, 3.0, 7.5), (0.4, 0.6, -0.3)), 32, 12.0),
    "city": ([("BusStop", -1.5, -1.2, 0), ("Bollard", 1.4, 0.8, 0), ("Bollard", 1.9, 0.8, 0), ("UtilityPole", 3.6, -1.5, 0),
              ("RoadSign", 2.6, 0.3, 0), ("BikeRack", -1.2, 1.4, 0), ("InfoBoard", 1.0, -1.2, -10)],
             ((1.0, 3.0, 11.0), (0.6, 1.6, -0.4)), 30, 14.0),
    "feast": ([("Kazan_Plov", -2.6, -0.8, 20), ("Kazan_Sumalak", -0.6, -1.2, -10), ("Wedding_Table", 2.2, -1.0, -10), ("Dastarkhan", 0.2, 1.8, 5),
               ("Karnay", -3.4, 1.0, 70, 0.6), ("Doira", 3.0, 1.2, 0, 0.5), ("Rubab", -2.4, 1.9, 0, 0.4), ("Surnay", 3.5, 1.4, 60, 0.6)],
              ((0.6, 3.4, 7.4), (0.0, 0.4, 0.0)), 32, 12.0),
    "life": ([("Bicycle", -1.1, 0.0, 70), ("Moped", 0.3, -0.3, 100), ("Bench", 0.2, -1.5, 0)],
             ((1.2, 1.5, 3.6), (0.4, 0.4, -0.2)), 34, 6.0),
}


def render(groups=None):
    import render_previews as RP
    out = []
    for i, (g, (items, (cam, look), lens, size)) in enumerate(LAYOUTS.items()):
        if groups and g not in groups:
            continue
        RP.fresh()
        col = L.reset_collection("Preview")
        RP.studio(col, size)
        for it in items:
            name, x, z, yaw = it[:4]
            yy = it[4] if len(it) > 4 else 0.0
            ob = build(col, name, 0)
            ob.name = f"{name}_{x}_{z}"
            ob.location = L.U(x, yy, z)
            ob.rotation_euler = (0, 0, math.radians(-yaw))
        if g == "fair":  # столбы под гирлянды для наглядности
            for x in (-4.0, 4.0):
                lp = build(col, "StreetLamp", 0)
                lp.location = L.U(x, 0, 2.7)
                lp.rotation_euler = (0, 0, math.radians(90 if x < 0 else -90))
        out += RP.shoot(f"{RENDER_SUB}/{i + 1:02d}_{g}", L.U(*cam), L.U(*look), lens=lens, res=(1400, 900), clay=False)
    return out


if __name__ == "__main__":
    args = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    cmd = args[0] if args else "stats"
    rest = args[1:] or None
    if cmd == "export":
        stats(rest)
        export_all(rest)
    elif cmd == "render":
        print("RENDERS", render(rest))
    else:
        stats(rest)
