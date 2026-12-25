# -*- coding: utf-8 -*-
"""Микровэн «Карвон» (25.12.2026): гладкий кузов, настоящие проёмы и подробный салон.

Кузов — одна оболочка: скруглённый ящик, который деформируют профили (наклон лобового, завал бортов внутрь, выгиб носа и крыши).
Из неё булевыми операциями вырезаны салон, окна, арки, ниши фар и зазоры дверей; стёкла, уплотнители, молдинги и бамперы — та же
оболочка со сдвигом наружу или внутрь (shell(o)), поэтому точно повторяют изгиб. Марок и эмблем нет.
Имена частей, pivot'ы и rig.json — общие с car_kit (Unity их знает): body, glass, cabin, interior, wheel_*, steer, wiper_*, lamp_*,
needle_*, dials, tell_*, odo, radio, plush, dome. Координаты — Unity (x вправо, y вверх, +z вперёд).
"""
import math

import bmesh
import bpy
from mathutils import Vector
from mathutils.bvhtree import BVHTree

import posht_lib as L

PI = math.pi
Y0, Y1, ZL, W = 0.335, 1.885, 1.72, 0.69     # низ, верх, полудлина, полуширина оболочки
FLOOR = 0.47
ARCH_R = 0.335
V = Vector


def cr(tab, z):
    import car_kit
    return car_kit.cr(tab, z)


def sstep(a, b, x):
    t = min(1.0, max(0.0, (x - a) / (b - a)))
    return t * t * (3 - 2 * t)


# ===================================================================== сетки: (вершины, грани, ключи)
def rounded(hx, hy, hz, r, n, step):
    """Скруглённый ящик с центром в нуле: плоские части — шагом step, скругления — n звеньев на 45°."""
    def axis(h):
        rr = min(r, h * 0.999)
        f = h - rr
        k = max(1, int(round(2 * f / step))) if f > 1e-6 else 1
        flat = [-f + 2 * f * i / k for i in range(k + 1)] if f > 1e-4 else [0.0]
        co = [f + rr * math.tan(PI / 4 * i / n) for i in range(1, n + 1)]
        return [-c for c in reversed(co)] + flat + co
    ax = [axis(h) for h in (hx, hy, hz)]
    H = (hx, hy, hz)
    vs, idx, fs = [], {}, []

    def vert(p):
        key = tuple(round(c, 6) for c in p)
        if key not in idx:
            inner = V([max(-(H[i] - min(r, H[i] * .999)), min(H[i] - min(r, H[i] * .999), p[i])) for i in range(3)])
            dv = V(p) - inner
            idx[key] = len(vs)
            vs.append(inner + dv.normalized() * r if dv.length > 1e-9 else inner)
        return idx[key]
    for a in range(3):
        b, c = (a + 1) % 3, (a + 2) % 3
        for sg in (-1, 1):
            for i in range(len(ax[b]) - 1):
                for j in range(len(ax[c]) - 1):
                    q = []
                    for u, w in ((i, j), (i + 1, j), (i + 1, j + 1), (i, j + 1)):
                        p = [0, 0, 0]
                        p[a], p[b], p[c] = sg * H[a], ax[b][u], ax[c][w]
                        q.append(vert(p))
                    fs.append(q if sg > 0 else q[::-1])
    return vs, fs


WPROF = [(0.335, .650), (0.45, .682), (0.62, .690), (0.90, .690), (0.985, .684), (1.03, .674), (1.35, .652), (1.70, .622), (1.885, .606)]
FRONT = [(0.335, 1.690), (0.56, 1.725), (0.80, 1.712), (0.98, 1.668), (1.05, 1.632), (1.30, 1.512), (1.60, 1.362), (1.80, 1.250), (1.885, 1.195)]
REAR = [(0.335, 1.690), (0.60, 1.725), (0.95, 1.720), (1.30, 1.690), (1.70, 1.640), (1.885, 1.600)]


def form(p):
    """Деформация скруглённого ящика в кузов."""
    x, y, z = p
    fw = sstep(0.05, 1.72, z)
    bw = sstep(0.4, 1.72, -z)
    nx = x * cr(WPROF, y) / W
    nx *= 1 - 0.055 * sstep(1.0, 1.72, z) - 0.03 * sstep(1.2, 1.72, -z)
    nz = z + (cr(FRONT, y) - ZL) * fw - (cr(REAR, y) - ZL) * bw
    u = (x / W) ** 2
    nz += -0.045 * u * fw + 0.022 * u * bw
    top = sstep(1.55, 1.885, y)
    ny = y + (0.035 * (1 - u) - 0.028 * (z / 1.72) ** 2) * top
    return V((nx, ny, nz))


_SH = {}


def shell(o=0.0, lod=0):
    """Кузов, сдвинутый по нормали на o."""
    k = (round(o, 5), lod)
    if k in _SH:
        return _SH[k]
    vs, fs = rounded(W, (Y1 - Y0) / 2, ZL, 0.15, (5, 2)[lod], (0.075, 0.3)[lod])
    c = V((0, (Y0 + Y1) / 2, 0))
    vs = [form(p + c) for p in vs]
    if o:
        nr = [V((0, 0, 0)) for _ in vs]
        for f in fs:
            n = (vs[f[1]] - vs[f[0]]).cross(vs[f[2]] - vs[f[0]]) + (vs[f[2]] - vs[f[0]]).cross(vs[f[3]] - vs[f[0]])
            for i in f:
                nr[i] += n
        vs = [p + n.normalized() * o for p, n in zip(vs, nr)]
    _SH[k] = (vs, fs)
    return _SH[k]


def rp(pts, r, n=4):
    """Многоугольник со скруглёнными углами. r — число или список по углам."""
    out, m = [], len(pts)
    for i in range(m):
        a, b, c = V(pts[i - 1]), V(pts[i]), V(pts[(i + 1) % m])
        ri = r[i] if isinstance(r, (list, tuple)) else r
        u, w = (a - b), (c - b)
        ang = u.angle(w)
        t = min(ri / math.tan(ang / 2), u.length * .48, w.length * .48)
        if ri <= 0 or n < 1:
            out.append(tuple(b))
            continue
        u, w = u.normalized(), w.normalized()
        rr = t * math.tan(ang / 2)
        ctr = b + (u + w).normalized() * (rr / math.sin(ang / 2))
        p0, p1 = b + u * t - ctr, b + w * t - ctr
        full = p0.angle_signed(p1)
        for k in range(n + 1):
            q = p0.copy()
            q.rotate(__import__("mathutils").Matrix.Rotation(-full * k / n, 2))
            out.append(tuple(ctr + q))
    return out


def grow(poly, o):
    """Контур, раздвинутый на o (отрицательное — сжатый)."""
    m = len(poly)
    area = sum(poly[i][0] * poly[(i + 1) % m][1] - poly[(i + 1) % m][0] * poly[i][1] for i in range(m))
    s = 1 if area > 0 else -1
    out = []
    for i in range(m):
        a, b, c = V(poly[i - 1]), V(poly[i]), V(poly[(i + 1) % m])
        e0, e1 = (b - a), (c - b)
        if e0.length < 1e-7 or e1.length < 1e-7:
            out.append(tuple(b)); continue
        n0, n1 = V((e0.y, -e0.x)).normalized() * s, V((e1.y, -e1.x)).normalized() * s
        n = n0 + n1
        n = n / max(0.35, n.length_squared / 2) if n.length > 1e-6 else n0
        out.append(tuple(b + n * o))
    return out


SIDE = (V((0, 0, 1)), V((0, 1, 0)), V((1, 0, 0)))     # контур (z, y), выдавливание по x
FACE = (V((1, 0, 0)), V((0, 1, 0)), V((0, 0, 1)))     # контур (x, y), выдавливание по z
PLAN = (V((1, 0, 0)), V((0, 0, 1)), V((0, 1, 0)))     # контур (x, z), выдавливание по y


def prism(poly, d0, d1, fr=SIDE, o=V((0, 0, 0))):
    u, v, w = fr
    n = len(poly)
    vs = [o + u * a + v * b + w * d0 for a, b in poly] + [o + u * a + v * b + w * d1 for a, b in poly]
    fs = [list(range(n))[::-1], list(range(n, 2 * n))] + [[i, (i + 1) % n, n + (i + 1) % n, n + i] for i in range(n)]
    return vs, fs


def ringp(poly, a, b, d0, d1, fr=SIDE, o=V((0, 0, 0))):
    """Рамка вокруг контура: наружу на a, внутрь на b."""
    u, v, w = fr
    P, Q, n = grow(poly, a), grow(poly, -b), len(poly)
    vs = []
    for ring, dd in ((P, d0), (Q, d0), (Q, d1), (P, d1)):
        vs += [o + u * x + v * y + w * dd for x, y in ring]
    fs = [[k * n + i, k * n + (i + 1) % n, ((k + 1) % 4) * n + (i + 1) % n, ((k + 1) % 4) * n + i] for k in range(4) for i in range(n)]
    return vs, fs


def cyl(c, ax, r, d0, d1, n=40):
    ax = V(ax).normalized()
    u = ax.orthogonal().normalized()
    v = ax.cross(u)
    return prism([(r * math.cos(2 * PI * i / n), r * math.sin(2 * PI * i / n)) for i in range(n)], d0, d1, (u, v, ax), V(c))


def boxm(x0, x1, y0, y1, z0, z1):
    return prism([(z0, y0), (z1, y0), (z1, y1), (z0, y1)], x0, x1)


class M:
    """Тело для булевых операций: грани с ключами палитры."""

    def __init__(self, vf=None, key="CarPaint", data=None):
        if data:
            self.v, self.f, self.k = data
        else:
            self.v, self.f = [V(p) for p in vf[0]], [list(f) for f in vf[1]]
            self.k = [key] * len(self.f)
            vol = sum(self.v[f[0]].dot(self.v[f[i]].cross(self.v[f[i + 1]])) for f in self.f for i in range(1, len(f) - 1))
            if vol > 0:                      # U() зеркалит: наружу в Blender — это «внутрь» в координатах Unity
                self.f = [f[::-1] for f in self.f]

    def ob(self):
        me = bpy.data.meshes.new("t")
        me.from_pydata([L.U(*p) for p in self.v], [], self.f)
        ks = sorted(set(self.k))
        for k in ks:
            me.materials.append(L.mat(k))
        for p, k in zip(me.polygons, self.k):
            p.material_index = ks.index(k)
        ob = bpy.data.objects.new("t", me)
        bpy.context.scene.collection.objects.link(ob)
        return ob

    def op(self, other, kind):
        if not self.f or not other.f:
            return self if kind != "INTERSECT" else M(data=([], [], []))
        a, b = self.ob(), other.ob()
        m = a.modifiers.new("b", "BOOLEAN")
        m.operation, m.object, m.solver = kind, b, "EXACT"
        m.material_mode = "TRANSFER"
        m.use_hole_tolerant = False
        dg = bpy.context.evaluated_depsgraph_get()
        me = bpy.data.meshes.new_from_object(a.evaluated_get(dg))
        r = M(data=([V((-c.co.x, c.co.z, -c.co.y)) for c in me.vertices], [list(p.vertices) for p in me.polygons],
                    [me.materials[p.material_index].name[4:] for p in me.polygons]))
        for o in (a, b):
            d = o.data; bpy.data.objects.remove(o); bpy.data.meshes.remove(d)
        bpy.data.meshes.remove(me)
        return r

    def __sub__(self, o): return self.op(o, "DIFFERENCE")
    def __and__(self, o): return self.op(o, "INTERSECT")

    def __add__(self, o):          # просто сложить рядом, без слияния
        n = len(self.v)
        return M(data=(self.v + o.v, self.f + [[i + n for i in f] for f in o.f], self.k + o.k))

    def key(self, fn):
        """fn(центр, нормаль, ключ) -> новый ключ."""
        for i, f in enumerate(self.f):
            c = sum((self.v[j] for j in f), V((0, 0, 0))) / len(f)
            n = V((0, 0, 0))
            for a, b in zip(f, f[1:] + f[:1]):
                n += self.v[a].cross(self.v[b])
            self.k[i] = fn(c, n.normalized() if n.length > 0 else n, self.k[i])
        return self

    def bevel(self, w=0.006, seg=2, ang=50):
        """Снять острые края (бамперы, молдинги)."""
        if not self.f:
            return self
        ob = self.ob()
        m = ob.modifiers.new("d", "DECIMATE"); m.decimate_type = "DISSOLVE"; m.angle_limit = math.radians(1.2); m.delimit = {"MATERIAL"}
        m = ob.modifiers.new("b", "BEVEL"); m.width, m.segments, m.limit_method, m.angle_limit = w, seg, "ANGLE", math.radians(ang)
        dg = bpy.context.evaluated_depsgraph_get()
        me = bpy.data.meshes.new_from_object(ob.evaluated_get(dg))
        r = M(data=([V((-c.co.x, c.co.z, -c.co.y)) for c in me.vertices], [list(p.vertices) for p in me.polygons],
                    [me.materials[p.material_index].name[4:] for p in me.polygons]))
        d = ob.data; bpy.data.objects.remove(ob); bpy.data.meshes.remove(d); bpy.data.meshes.remove(me)
        return r


def emit(d, m):
    vs = [d.bm.verts.new(L.U(*d.P(p))) for p in m.v]
    for f, k in zip(m.f, m.k):
        try:
            g = d.bm.faces.new([vs[i] for i in f])
        except ValueError:
            continue
        g.material_index = d.k(k)


def skin(o1, o0, key, lod=0):
    """Слой между двумя сдвигами оболочки."""
    return M(shell(o1, lod), key) - M(shell(o0, lod), key)


_BVH = {}


def hit(o, dr, off=0.0):
    """Точка и нормаль на оболочке: луч из o по dr."""
    if off not in _BVH:
        vs, fs = shell(off)
        _BVH[off] = BVHTree.FromPolygons(vs, fs)
    p, n, _, _ = _BVH[off].ray_cast(V(o), V(dr))
    return p, (n if n.dot(V(dr)) < 0 else -n)


def front(x, y): return hit((x, y, 4), (0, 0, -1))
def back(x, y): return hit((x, y, -4), (0, 0, 1))
def side(z, y, sx): return hit((sx * 4, y, z), (-sx, 0, 0))


def frame(n, up=V((0, 1, 0))):
    """(вправо, вверх, наружу) для взгляда на поверхность с нормалью n."""
    n = V(n).normalized()
    u = up.cross(n).normalized()
    return u, n.cross(u).normalized(), n


# ===================================================================== мягкие формы напрямую в построитель
def rb(d, c, half, key, r=0.02, fr=None, n=2, step=9.0, bend=None):
    """Скруглённая подушка/коробка. fr — три единичных оси; bend(p) — деформация в локальных осях."""
    vs, fs = rounded(*half, min(r, min(half) * .98), n if d.lod == 0 else 1, step)
    a = fr or (V((1, 0, 0)), V((0, 1, 0)), V((0, 0, 1)))
    c = V(c)
    flip = a[0].cross(a[1]).dot(a[2]) < 0
    if bend:
        vs = [V(bend(p)) for p in vs]
    vs = [c + a[0] * p.x + a[1] * p.y + a[2] * p.z for p in vs]
    bv = [d.bm.verts.new(L.U(*d.P(p))) for p in vs]
    mi = d.k(key)
    for f in fs:
        # U() зеркалит ось x, поэтому порядок обхода меняется
        q = [bv[i] for i in (f if flip else f)]
        g = d.bm.faces.new(q)
        g.material_index = mi


def torus(d, c, ax, R, r, key, n=36, m=10, arc=(0, 2 * PI), sq=1.0):
    ax = V(ax).normalized()
    u, v, _ = frame(ax) if abs(ax.y) < .98 else (V((1, 0, 0)), V((0, 0, 1)), ax)
    if d.lod:
        n, m = max(10, n // 2), 5
    full = abs(arc[1] - arc[0] - 2 * PI) < 1e-6
    mi = d.k(key)
    rings = []
    for i in range(n if full else n + 1):
        t = arc[0] + (arc[1] - arc[0]) * i / n
        dr = u * math.cos(t) + v * math.sin(t)
        rings.append([d.bm.verts.new(L.U(*d.P(V(c) + dr * (R + r * math.cos(2 * PI * j / m)) + ax * (r * sq * math.sin(2 * PI * j / m))))) for j in range(m)])
    for i in range(n if full else n):
        a, b = rings[i], rings[(i + 1) % len(rings)]
        for j in range(m):
            f = d.bm.faces.new([a[j], a[(j + 1) % m], b[(j + 1) % m], b[j]])
            f.material_index = mi


def lathe(d, c, ax, prof, keys, n=24):
    """Тело вращения: prof — [(радиус, смещение по оси)]."""
    c, ax = V(c), V(ax).normalized()
    u, v, _ = frame(ax) if abs(ax.y) < .98 else (V((1, 0, 0)), V((0, 0, 1)), ax)
    n = n if d.lod == 0 else max(10, n // 2)
    ks = keys if isinstance(keys, (list, tuple)) else [keys]
    P = [[c + ax * h + (u * math.cos(2 * PI * i / n) + v * math.sin(2 * PI * i / n)) * r for i in range(n)] for r, h in prof]
    for k in range(len(prof) - 1):
        (r0, h0), (r1, h1) = prof[k], prof[k + 1]
        nr, nh = (h1 - h0), -(r1 - r0)                                     # наружу для профиля, идущего от края к центру спереди
        for i in range(n):
            j = (i + 1) % n
            q = [P[k][i], P[k][j], P[k + 1][j], P[k + 1][i]]
            if r0 < 1e-6:
                q = [P[k][i], P[k + 1][j], P[k + 1][i]]
            elif r1 < 1e-6:
                q = [P[k][i], P[k][j], P[k + 1][i]]
            t = 2 * PI * (i + .5) / n
            out = (u * math.cos(t) + v * math.sin(t)) * nr + ax * nh
            d.face(q, d.k(ks[min(k, len(ks) - 1)]), out=out if out.length > 1e-9 else ax)


def tube(d, pts, r, key, m=8):
    """Гнутая трубка по точкам, со скруглённой линией."""
    P = [V(p) for p in pts]
    Q = []
    for i in range(len(P) - 1):
        a, b, c, e = P[max(0, i - 1)], P[i], P[i + 1], P[min(len(P) - 1, i + 2)]
        k = 4 if d.lod == 0 else 1
        for t in [j / k for j in range(k)]:
            Q.append(.5 * ((2 * b) + (c - a) * t + (2 * a - 5 * b + 4 * c - e) * t * t + (3 * b - a - 3 * c + e) * t ** 3))
    Q.append(P[-1])
    m = m if d.lod == 0 else 4
    mi = d.k(key)
    prev, u = None, None
    for i, p in enumerate(Q):
        t = (Q[min(i + 1, len(Q) - 1)] - Q[max(i - 1, 0)]).normalized()
        u = (u - t * u.dot(t)).normalized() if u else t.orthogonal().normalized()
        w = t.cross(u)
        ring = [d.bm.verts.new(L.U(*d.P(p + (u * math.cos(2 * PI * j / m) + w * math.sin(2 * PI * j / m)) * r))) for j in range(m)]
        if prev:
            for j in range(m):
                f = d.bm.faces.new([prev[j], prev[(j + 1) % m], ring[(j + 1) % m], ring[j]])
                f.material_index = mi
        else:
            d.bm.faces.new(ring[::-1]).material_index = mi
        prev = ring
    d.bm.faces.new(prev).material_index = mi


def text(d, s, c, h, w, key, fr):
    import posht_text as T
    u, v, n = fr
    T.put(d.face, s, (0, 0, 0), h, w, d.k(key), at=lambda a, b: V(c) + u * a + v * b, out=n)


# ===================================================================== раскладка проёмов
def win_front(): return rp([(1.385, 1.06), (1.125, 1.715), (0.25, 1.735), (0.25, 1.06)], [.05, .06, .05, .05])
def win_slide(): return rp([(0.03, 1.06), (0.03, 1.735), (-0.66, 1.73), (-0.66, 1.06)], .055)
def win_quart(): return rp([(-0.83, 1.06), (-0.83, 1.728), (-1.43, 1.70), (-1.515, 1.06)], [.055, .055, .07, .06])
def win_wind(): return rp([(-.572, 1.075), (.572, 1.075), (.508, 1.735), (-.508, 1.735)], [.06, .06, .09, .09], 5)
def win_hatch(): return rp([(-.545, 1.09), (.545, 1.09), (.505, 1.70), (-.505, 1.70)], .075, 5)


DOOR_F = [(1.505, 1.0), (1.17, 1.80), (0.165, 1.815), (0.165, .43), (0.66, .43), (0.70, .60), (0.86, .69), (1.26, .69), (1.42, .60), (1.47, .52)]
DOOR_S = [(0.135, 1.815), (-0.745, 1.805), (-0.745, .64), (-0.67, .54), (-0.64, .43), (0.135, .43)]
HATCH = [(-.555, .60), (.555, .60), (.572, 1.05), (.548, 1.79), (-.548, 1.79), (-.572, 1.05)]

_BODY = {}


def body(lod):
    """Кузов без мелочей; считается один раз на процесс."""
    if lod in _BODY:
        return _BODY[lod]
    B = M(shell(0, lod)).key(lambda c, n, k: "CarPlastic" if n.y < -.6 and c.y < .5 else k)
    cav = (M(shell(-.036, lod), "Headliner") & M(boxm(-2, 2, FLOOR, 3, -3, 3), "Carpet")).key(
        lambda c, n, k: "Carpet" if k == "Carpet" else "Headliner" if c.y > 1.02 else "VanLeather")
    B = B - cav
    sd = [win_front(), win_slide(), win_quart()]
    for w in sd:
        B = B - M(prism(w, -2, 2), "CarPlastic")
    B = B - M(prism(win_wind(), .95, 3, FACE), "CarPlastic")
    B = B - M(prism(win_hatch(), -3, -1.35, FACE), "CarPlastic")
    na = (44, 18)[lod]
    for z in (1.06, -1.06):
        for sx in (-1, 1):
            B = B - M(cyl((0, .27, z), (sx, 0, 0), ARCH_R, .42, 1.2, na), "CarPlastic")
    extra = M(data=([], [], []))
    for z in (1.06, -1.06):                                    # подкрылки: в салоне видны как выступы пола
        for sx in (-1, 1):
            q = M(cyl((0, .27, z), (sx, 0, 0), ARCH_R + .022, .395, 1.0, na), "CarPlastic") - M(cyl((0, .27, z), (sx, 0, 0), ARCH_R, .42, 1.2, na), "CarPlastic")
            extra += (q & M(shell(-.02, lod), "CarPlastic")) & M(boxm(-2, 2, FLOOR - .02, 2, -3, 3), "CarPlastic")
    # ниши фар, фонарей и номера
    for sx in (-1, 1):
        B = B - (M(prism(lamp_poly(sx), 1.2, 3, FACE), "CastIron") - M(shell(-.06, lod), "CastIron"))
        B = B - (M(prism(tail_poly(sx), -3, -1.625, FACE), "CarPlastic") - M(shell(-.03, lod), "CarPlastic"))
    if lod == 0:
        B = B - (M(prism(rp([(-.30, .655), (.30, .655), (.30, .83), (-.30, .83)], .025), -3, -1.2, FACE)) - M(shell(-.018), "CarPaint"))
        gap = skin(.02, -.013, "DoppiBlack")
        G = [M(ringp(rp(DOOR_F, .05, 3), .0042, .0042, -2, 2), "DoppiBlack"), M(ringp(rp(DOOR_S, .05, 3), .0042, .0042, -2, 2), "DoppiBlack"),
             M(ringp(rp(HATCH, .06, 3), .0042, .0042, -3, -1.2, FACE), "DoppiBlack"),
             M(ringp(rp([(-.56, .905), (.56, .905), (.56, 1.005), (-.56, 1.005)], .02, 3), .0025, .0025, 1.2, 3, FACE), "DoppiBlack"),
             M(ringp(rp([(-1.30, .80), (-1.16, .80), (-1.16, .94), (-1.30, .94)], .03, 3), .0025, .0025, -2, 0), "DoppiBlack"),
             M(prism(rp([(-.75, .972), (-1.60, .972), (-1.60, .988), (-.75, .988)], .006, 2), -2, 2), "CastIron")]
        for g in G:
            B = B - (gap & g)
        # молдинг и полоса — с разрывами на дверях
        mold = skin(.013, -.004, "CarPlastic") & M(prism(rp([(1.44, .715), (1.44, .765), (-1.66, .765), (-1.66, .715)], .012, 2), -2, 2), "CarPlastic")
        band = M(data=([], [], []))
        for y0, y1, k in ((.832, .872, "Turquoise"), (.882, .892, "Turquoise")):
            band += skin(.0016, -.003, k) & M(prism([(1.53, y0), (1.53, y1), (-1.60, y1), (-1.60, y0)], -2, 2), k)
        for g in G[:2]:
            mold, band = mold - g, band - g
        band = band - G[4]
        extra += mold.bevel(.004, 2) + band
        # уплотнители стёкол
        rub = skin(.0035, -.030, "Rubber")
        for w in sd:
            extra += rub & M(ringp(w, .011, .003, -2, 2), "Rubber")
        extra += rub & M(ringp(win_wind(), .017, .003, .95, 3, FACE), "Rubber")
        extra += rub & M(ringp(win_hatch(), .015, .003, -3, -1.35, FACE), "Rubber")
        # водосток вдоль крыши и рёбра на крыше
        extra += (skin(.010, -.004, "CarPaint") & M(prism(rp([(1.20, 1.783), (1.16, 1.797), (-1.60, 1.790), (-1.60, 1.776)], .003, 1), -2, 2), "CarPaint"))
        rib = skin(.007, -.004, "CarPaint")
        for x in (-.40, -.20, 0, .20, .40):
            extra += (rib & M(prism(rp([(x - .022, .86), (x + .022, .86), (x + .022, -1.42), (x - .022, -1.42)], .02, 3), 1.5, 3, PLAN), "CarPaint")).bevel(.004, 2, 40)
        # рамки фар и фонарей
        rim = skin(.006, -.055, "CarPlastic")
        for sx in (-1, 1):
            extra += rim & M(ringp(lamp_poly(sx), .012, .002, 1.2, 3, FACE), "CarPlastic")
            extra += (skin(.004, -.028, "CarPlastic")) & M(ringp(tail_poly(sx), .009, .002, -3, -1.616, FACE), "CarPlastic")
    # бамперы: оболочка наружу на 3 см, заходит за углы
    for s, z in ((1, 1.43), (-1, -1.43)):
        q = skin(.032, -.006, "CarPaint", lod) & M(prism(rp([(z, .325), (s * 2.2, .325), (s * 2.2, .575), (z, .575)], .03 if lod == 0 else 0, 2), -2, 2), "CarPaint")
        if lod == 0:
            q = q.bevel(.012, 3)
            if s > 0:
                q = q - (M(prism(rp([(-.36, .385), (.36, .385), (.36, .475), (-.36, .475)], .03), 1.2, 3, FACE), "CarPlastic") - M(shell(.004), "CarPlastic"))
                for sx in (-1, 1):
                    q = q - (M(cyl((sx * .50, .435, 0), (0, 0, 1), .058, 1.2, 3, 28), "CarPlastic") - M(shell(.002), "CarPlastic"))
            else:
                q += (skin(.036, .028, "CarPlastic") & M(prism(rp([(-.50, .50), (.50, .50), (.50, .555), (-.50, .555)], .02, 3), -3, -1.2, FACE), "CarPlastic")).bevel(.003, 1)
        q = q.key(lambda c, n, k: "CarPlastic" if c.y < .345 else k)
        extra += q
    _BODY[lod] = (B, extra)
    return _BODY[lod]


def lamp_poly(sx):
    p = rp([(.315, .765), (.335, .915), (.600, .905), (.612, .765)], [.045, .05, .04, .05], 4)
    return p if sx > 0 else [(-x, y) for x, y in reversed(p)]


def tail_poly(sx):
    p = rp([(.590, .655), (.590, 1.005), (.74, 1.005), (.74, .655)], .02, 3)
    return p if sx > 0 else [(-x, y) for x, y in reversed(p)]


# ===================================================================== мелочи снаружи
def details(d, s):
    lod = d.lod
    # решётка в бампере и под ней
    for k in range(4 if lod == 0 else 0):
        y = .397 + k * .022
        pts = [front(x, y)[0] + V((0, 0, .012)) for x in (-.34, -.17, 0, .17, .34)]
        tube(d, pts, .0045, "CastIron", 6)
    # планка между фарами с пустым круглым значком
    if lod == 0:
        pts = [front(x, .845)[0] + V((0, 0, .004)) for x in (-.27, -.13, 0, .13, .27)]
        for dy, k in ((0, "CarPlastic"), (.0, "Silver")):
            for a, b in zip(pts, pts[1:]):
                d.beam(a + V((0, dy, .002 if k == "CarPlastic" else .006)), b + V((0, dy, .002 if k == "CarPlastic" else .006)), .010, .062 if k == "CarPlastic" else .009, k)
        p, n = front(0, .845)
        lathe(d, p + n * .006, n, [(.036, 0), (.036, .008), (.030, .012), (.026, .008), (0, .010)], ["Silver", "Silver", "Silver", "CarPlastic"], 28)
    # фары: отражатель, линза в кольце, стекло по форме кузова
    for sx in (-1, 1):
        p, n = front(sx * .425, .838)
        ax = V((sx * .05, 0, 1)).normalized()
        c = p - V((0, 0, .040))
        lathe(d, c, ax, [(.072, .022), (.066, .026), (.058, .006), (.052, -.004)], "Silver", 32)
        if lod == 0:
            for dx in (-.052, .098):                                  # габаритные «огоньки» по бокам
                q = front(sx * (.425 + dx), .80 if dx < 0 else .895)[0] - V((0, 0, .038))
                lathe(d, q, ax, [(.013, 0), (.013, .006), (.010, .010), (0, .012)], "Silver", 14)
            # противотуманки
            q, _ = hit((sx * .50, .435, 4), (0, 0, -1), .03)
            lathe(d, q - V((0, 0, .022)), (sx * .12, 0, 1), [(.056, .0), (.050, .012), (.044, .008), (.040, .014), (.020, .019), (0, .020)],
                  ["CarPlastic", "Silver", "LensClear", "LensClear", "LensClear"], 28)
            q, _ = front(sx * .425, .838)
    if lod == 0:
        cov = skin(-.002, -.006, "GlassClear") & (M(prism(grow(lamp_poly(1), -.002), 1.2, 3, FACE), "GlassClear") + M(prism(grow(lamp_poly(-1), -.002), 1.2, 3, FACE), "GlassClear"))
        emit(d, cov)
    # номера: ниша сзади, накладка спереди; текст выдуманный
    for (p, n) in ((hit((0, .435, 4), (0, 0, -1), .03)[0] + V((0, .0, .004)), V((0, 0, 1))), (back(0, .745)[0] + V((0, 0, .012)), V((0, -.02, -1)))):
        fr = frame(n)
        fr = (-fr[0], fr[1], fr[2])                                  # вправо — как видит смотрящий (оси Unity левые)
        rb(d, p, (.262, .058, .006), "CarPlastic", .005, fr)
        rb(d, p + n * .005, (.254, .050, .004), "CarPaint", .003, fr)
        if lod == 0:
            u, v, w = fr
            q = p + n * .0098
            text(d, "01", q - u * .205, .046, .075, "DoppiBlack", fr)
            d.obox(q - u * .152, [u * .0012, v * .044, w * .0004], "DoppiBlack")
            text(d, "K 248 VN", q + u * .035, .056, .30, "DoppiBlack", fr)
            text(d, "UZ", q + u * .222 - v * .022, .020, .04, "DoppiBlack", fr)
            for k, key in enumerate(("Cobalt", "Cream", "ClothGreen")):
                d.obox(q + u * .222 + v * (.026 - k * .010), [u * .018, v * .0045, w * .0004], key)
            for sx in (-1, 1):
                lathe(d, q + u * sx * .243 + v * .0, w, [(.004, 0), (.003, .002), (0, .0025)], "Silver", 10)
    # подсветка номера и ручка двери багажника
    p, n = back(0, .885)
    rb(d, p - V((0, 0, .008)), (.13, .016, .012), "CarPaint", .008)
    if lod == 0:
        rb(d, p - V((0, .012, .012)), (.075, .006, .010), "CarPlastic", .004)
        for sx in (-1, 1):                                           # петли, отражатели, ролик фонаря
            q, _ = back(sx * .36, 1.80)
            rb(d, q + V((0, .010, .010)), (.030, .010, .016), "CarPaint", .006)
            q, _ = hit((sx * .56, .42, -4), (0, 0, 1), .03)
            rb(d, q, (.050, .017, .006), "LensRed", .005, frame((sx * .25, 0, -1)))
        # задний дворник
        a, _ = back(.0, 1.115); a -= V((0, 0, .012))
        b, _ = back(-.36, 1.16); b -= V((0, 0, .016))
        lathe(d, a, (0, 0, -1), [(.018, -.01), (.016, .012), (0, .016)], "CarPlastic", 14)
        d.beam(a, b, .012, .008, "CarPlastic", up=(0, 0, -1)); d.beam(b + V((.16, -.02, .006)), b + V((-.12, .02, .006)), .010, .010, "Rubber", up=(0, 0, -1))
    # ручки дверей: чаша в двери и сама ручка
    if lod == 0:
        for z, sx in ((.255, -1), (.255, 1), (.055, -1), (.055, 1)):
            p, n = side(z, .945, sx)
            u, v, w = frame(n)
            rb(d, p + n * .001, (.066, .022, .004), "CarPlastic", .0035, (u, v, w))
            rb(d, p + n * .014 + v * .004, (.060, .011, .008), "CarPaint", .007, (u, v, w))
            lathe(d, p + n * .004 - v * .034, w, [(.009, 0), (.008, .003), (.003, .003), (0, .001)], ["Silver", "Silver", "DoppiBlack"], 14)
        for z in (1.06, -1.06):                                       # мягкая кромка арок
            for sx in (-1, 1):
                pts = []
                for i in range(19):
                    t = PI * (-.10 + 1.20 * i / 18)
                    y, zz = .27 + (ARCH_R + .004) * math.sin(t), z + (ARCH_R + .004) * math.cos(t)
                    if y < Y0 + .035:
                        continue
                    pts.append(side(zz, y, sx)[0] - V((sx * .004, 0, 0)))
                tube(d, pts, .011, "CarPaint", 8)
    # зеркала: кронштейн, корпус, стекло
    for sx in (-1, 1):
        p, n = side(1.33, 1.10, sx)
        c = p + V((sx * .115, .075, .005))
        d.beam(p, c - V((sx * .03, .03, 0)), .030, .022, "CarPlastic")
        fr = (V((sx, 0, -.12)).normalized(), V((0, 1, 0)), V((sx * .12, 0, 1)).normalized())
        rb(d, c, (.070, .100, .034), "CarPlastic" if lod else "CarPaint", .032, fr, 3,
           bend=lambda q: (q.x * (1 - .12 * q.y / .1), q.y, q.z * (1 if q.z < 0 else 1.25)))
        rb(d, c - fr[2] * .034, (.060, .088, .003), "Silver", .0028, fr)
        if lod == 0:
            rb(d, c - fr[2] * .026, (.067, .096, .010), "CarPlastic", .008, fr)
    if lod:
        return
    # антенна, форсунки, глушитель, брызговики, пороги, крючок
    a, _ = side(1.19, 1.76, -1)
    lathe(d, a, (-.4, 1, 0), [(.012, 0), (.009, .02), (0, .024)], "CarPlastic", 10)
    d.tb(a, a + V((-.05, .36, -.20)), .0028, 5, "CastIron", r1=.0015)
    for sx in (-1, 1):
        q, n = front(sx * .22, 1.035)
        rb(d, q + n * .006, (.010, .005, .010), "CarPlastic", .004)
        for z in (.68, -1.43):
            rb(d, (sx * .60, .27, z), (.080, .085, .004), "Rubber", .003)
    tube(d, [(-.40, .30, -1.25), (-.40, .285, -1.55), (-.40, .275, -1.78)], .021, "CastIron", 12)
    lathe(d, (-.40, .275, -1.78), (0, 0, -1), [(.021, 0), (.0235, .002), (.018, .006), (.016, -.04), (0, -.04)], ["Silver", "Silver", "CastIron", "DoppiBlack"], 16)
    d.bx((0, .30, 0), (.50, .07, 2.7), "CastIron")                       # рама под полом
    for z in (1.06, -1.06):
        d.tb((-.55, .27, z), (.55, .27, z), .028, 10, "CastIron")


def lamps(d, part):
    """Стёкла, которые зажигает Unity."""
    lod = d.lod
    for sx in (-1, 1):
        L_R = "L" if sx < 0 else "R"
        if part == "lamp_head":
            p, _ = front(sx * .425, .838)
            c, ax = p - V((0, 0, .040)), V((sx * .05, 0, 1)).normalized()
            lathe(d, c, ax, [(.056, .0), (.050, .014), (.034, .024), (.016, .029), (0, .030)], "LensClear", 32)
        elif part == "lamp_blink" + L_R:
            p, _ = front(sx * .553, .835)
            rb(d, p - V((0, 0, .030)), (.034, .056, .014), "LensAmber", .012, (V((1, 0, -.18 * sx)).normalized(), V((0, 1, 0)), V((.18 * sx, 0, 1)).normalized()), 3)
            if lod == 0:                                              # повторитель на борту
                q, n = side(1.45, .80, sx)
                rb(d, q + n * .003, (.022, .010, .006), "LensAmber", .005, frame(n))
        part_y = {"lamp_tail": (.795, 1.005), "lamp_blink" + L_R: (.728, .787), "lamp_rev": (.655, .720)}.get(part)
        if part_y:
            key = {"lamp_tail": "LensRed", "lamp_rev": "LensClear"}.get(part, "LensAmber")
            box = M(prism(grow(tail_poly(sx), -.003), -3, -1.628, FACE), key) & M(boxm(-2, 2, part_y[0], part_y[1], -3, 0), key)
            q = (skin(.002, -.024, key, lod) & box)
            emit(d, q.bevel(.004, 2) if lod == 0 else q)


def wheel(d, c, sx):
    """Покрышка с рисунком, штампованный диск с окнами, хромовый колпак, тормозной барабан."""
    lod, r, w = d.lod, .27, .165
    a, c = V((sx, 0, 0)), V(c)
    n = 48
    h = w / 2
    prof = [(.165, -h + .01), (.205, -h - .004), (.245, -h), (.262, -h + .012), (.270, -h + .03)]
    if lod == 0:
        for x in (-.035, 0, .035):
            prof += [(.270, x - .007), (.262, x - .004), (.262, x + .004), (.270, x + .007)]
    prof += [(.270, h - .03), (.262, h - .012), (.245, h), (.232, h + .001), (.228, h + .004), (.205, h + .004), (.165, h - .01)]
    lathe(d, c, a, prof, "Rubber", n)
    if lod == 0:                                                      # поперечные канавки и шашки плеча
        for i in range(64):
            t = 2 * PI * i / 64
            dr = V((0, math.sin(t), math.cos(t)))
            tg = V((0, math.cos(t), -math.sin(t)))
            for s in (-1, 1):
                d.obox(c + dr * .2670 + a * s * (h - .036), [dr * .0045, tg * .0095, a * .014], "Rubber")
    lathe(d, c, a, [(.170, h - .012), (.172, h + .002), (.164, h + .003), (.156, h - .012), (.150, h - .040), (.128, h - .050), (.105, h - .030), (.080, h - .020),
                    (.062, h - .020), (.058, h - .008), (.052, h + .002), (.030, h + .010), (0, h + .012)],
          ["Silver"] * 3 + ["CapGrey" if lod else "Silver"] + ["Silver"] * 8, n)
    lathe(d, c, a, [(.170, -h + .012), (.150, -h + .03), (.12, -h + .05), (0, -h + .05)], "CastIron", 20)
    if lod == 0:
        for i in range(10):                                           # окна диска
            t = 2 * PI * i / 10
            dr, tg = V((0, math.sin(t), math.cos(t))), V((0, math.cos(t), -math.sin(t)))
            ax2 = (a - dr * .55).normalized()
            rb(d, c + dr * .121 + a * (h - .0435), (.021, .013, .003), "DoppiBlack", .0028, (tg, ax2.cross(tg), ax2))
        for i in range(4):
            t = 2 * PI * (i + .5) / 4
            dr = V((0, math.sin(t), math.cos(t)))
            lathe(d, c + dr * .071 + a * (h - .021), a, [(.009, 0), (.008, .010), (0, .012)], "CastIron", 6)
        q = c + V((0, math.sin(.6), math.cos(.6))) * .160 + a * (h - .010)
        d.tb(q, q + a * .022, .003, 6, "Rubber")


def steer(d, s):
    import car_kit as CK
    c, ax, u, v = CK.steer_frame(s)
    R = s.steer_r
    torus(d, c, ax, R, .0145, "CapGrey", 48, 12)
    if d.lod == 0:
        for t in (.5, PI - .5):                                       # утолщения под большие пальцы
            torus(d, c, ax, R, .0168, "Leather", 10, 12, (t - .42, t + .42))
        torus(d, c, ax, R, .0162, "Leather", 14, 12, (-PI / 2 - .6, -PI / 2 + .6))
    for t in (.12, PI - .12, -PI / 2):
        dr = (u * math.cos(t) + v * math.sin(t))
        sd = ax.cross(dr)
        w = .021 if t > -1 else .026
        rb(d, c - ax * .012 + dr * (R * .55), (R * .47, w, .007), "CarPlastic", .006, (dr, sd, ax), 2, .04,
           bend=lambda p: (p.x, p.y * (1 - .25 * p.x / .08), p.z + .012 * max(0, p.x / .08)))
    rb(d, c - ax * .004, (.066, .054, .020), "CarPlastic", .018, (u, v, ax), 3, .03, bend=lambda p: (p.x * (1 + .18 * p.y / .05), p.y, p.z * (1 - 18 * p.x * p.x) if p.z > 0 else p.z))
    lathe(d, c + ax * .016, ax, [(.018, 0), (.017, .002), (.014, .003), (.012, .0015), (0, .002)], ["Silver", "Silver", "Silver", "CapGrey"], 24)
    lathe(d, c - ax * .02, -ax, [(.036, 0), (.040, .03), (.040, .05), (0, .05)], "CarPlastic", 20)


# ===================================================================== салон
def seat(d, x, z, cu, w, bench=False):
    """Кресло: простёганная вставка, боковая поддержка, кант, подголовник; диван — то же пошире."""
    lod, hw = d.lod, w / 2
    main, ins, pipe = "VanLeather", "CapGrey", "Bordo"
    # подушка
    rb(d, (x, cu - .070, z + .01), (hw, .062, .235), main, .045, None, 3, .08, bend=lambda p: (p.x, p.y + .012 * sstep(0, .235, p.z), p.z))
    tl = math.radians(13)
    bk, fw = V((0, math.cos(tl), -math.sin(tl))), V((0, math.sin(tl), math.cos(tl)))
    X = V((1, 0, 0))
    bc = V((x, cu + .275, z - .275))
    rb(d, bc, (hw * .96, .315, .055), main, .045, (X, bk, fw), 3, .08,
       bend=lambda p: (p.x * (1 - .10 * sstep(.05, .32, p.y)), p.y, p.z + .02 * (p.x / hw) ** 2))
    cols = 3 if bench else 1
    cw = (w - .10) / cols
    for i in range(cols):
        cx = x - w / 2 + .05 + cw * (i + .5)
        iw = cw / 2 - (.055 if not bench else .02)
        if lod:                                                       # издали — просто вставка
            rb(d, V((cx, cu + .002, z)), (iw, .010, .19), ins, .008)
            for f in (.052, -.052):
                rb(d, bc + X * (cx - x) - bk * .02 + fw * f, (iw, .235, .010), ins, .008, (X, bk, fw))
            continue
        for k in range(5):                                            # стёжка: валики поперёк
            rb(d, V((cx, cu - .004 + .012 * sstep(0, .235, -.145 + k * .078), z - .145 + k * .078)), (iw, .013, .037), ins, .012, None, 2)
            rb(d, bc + X * (cx - x) + bk * (-.215 + k * .096) + fw * .052, (iw * (1 - .02 * k), .046, .014), ins, .013, (X, bk, fw), 2)
        for sx in (-1, 1):
            tube(d, [V((cx + sx * (iw + .008), cu + .003, z - .19)), V((cx + sx * (iw + .008), cu + .006, z)), V((cx + sx * (iw + .008), cu + .014, z + .19))], .0035, pipe, 6)
            tube(d, [bc + X * (cx - x + sx * (iw + .008)) + bk * t + fw * .061 for t in (-.25, 0, .24)], .0035, pipe, 6)
    if not bench or lod == 0:
        for sx in (-1, 1):                                            # боковая поддержка
            rb(d, (x + sx * (hw - .035), cu - .006, z + .01), (.040, .030, .205), main, .027, None, 3, .07)
            rb(d, bc + X * sx * (hw - .040) + fw * .048 - bk * .03, (.038, .225, .030), main, .027, (X, bk, fw), 3, .07)
    for hx in ([x - hw * .62, x, x + hw * .62] if bench else [x]):
        top = V((hx, bc.y, bc.z)) + bk * .32
        for sx in (-1, 1):
            d.tb(top + X * sx * .055 - bk * .02, top + X * sx * .055 + bk * .055, .006, 8, "Silver")
        rb(d, top + bk * .105, (.115, .070, .042), main, .036, (X, bk, fw), 3, .05, bend=lambda p: (p.x * (1 - .8 * p.y * .6), p.y, p.z + 1.4 * p.x * p.x))
        if lod == 0:
            rb(d, top + bk * .105 + fw * .036, (.080, .048, .010), ins, .009, (X, bk, fw), 2)
    # каркас и салазки
    for sx in (-1, 1):
        d.bx((x + sx * hw * .7, (FLOOR + cu - .13) / 2, z), (.03, cu - .13 - FLOOR + .01, .40), "CastIron")
        if lod == 0 and not bench:
            d.bx((x + sx * hw * .7, FLOOR + .012, z + .02), (.045, .022, .52), "Silver")
    if lod == 0 and not bench:                                        # рычаги и замок ремня
        s = 1 if x > 0 else -1
        d.beam((x - .05, cu - .15, z + .25), (x + .05, cu - .15, z + .25), .012, .012, "CastIron")
        lathe(d, (x + s * (hw + .004), cu - .05, z - .20), (s, 0, 0), [(.028, 0), (.026, .014), (.020, .018), (0, .018)], "CarPlastic", 18)
        rb(d, (x - s * (hw + .012), cu + .015, z - .16), (.012, .045, .018), "CarPlastic", .008)
        rb(d, (x - s * (hw + .012), cu + .057, z - .16), (.008, .006, .012), "ClothRed", .004)


def belt(d, x, z, cu, sx):
    """Ремень на средней стойке: лента, катушка, язычок."""
    a = side(z, 1.62, sx)[0] - V((sx * .060, 0, 0))
    b = side(z, .60, sx)[0] - V((sx * .075, 0, 0))
    m = side(z, 1.00, sx)[0] - V((sx * .070, 0, 0))
    for p, q in ((a, m), (m, b)):
        d.beam(p, q, .046, .0022, "CapGrey", up=(sx, 0, 0))
        d.beam(p - V((sx * .0016, 0, 0)), q - V((sx * .0016, 0, 0)), .006, .0010, "TrimGrey", up=(sx, 0, 0))
    rb(d, a, (.012, .035, .030), "CarPlastic", .010)
    rb(d, b, (.026, .055, .045), "CarPlastic", .012)
    rb(d, m - V((sx * .006, 0, 0)), (.004, .030, .026), "Silver", .003)


def dash_prof():
    """Профиль торпедо сбоку (z, y): мягкий верх, полка, наклонная панель, низ."""
    return rp([(1.66, 1.045), (1.42, 1.060), (1.305, 1.040), (1.268, .985), (1.292, .845), (1.250, .815), (1.262, .775), (1.40, .700), (1.52, .690), (1.70, .72)],
              [.01, .05, .045, .03, .02, .018, .02, .05, .03, .01], 4)


def interior(d, s):
    import car_kit as CK
    lod = d.lod
    X, Y, Z = V((1, 0, 0)), V((0, 1, 0)), V((0, 0, 1))
    inn = M(shell(-.037), "CarPlastic")
    fl, cu = FLOOR, s.cushion
    # ------------------------------------------------ торпедо: верх тёмный мягкий, низ бежевый
    D = (M(prism(dash_prof(), -1, 1), "CarPlastic") & inn).key(lambda c, n, k: "VanLeather" if c.y < .855 else "CarPlastic")
    emit(d, D)
    lo = M(prism(rp([(1.285, .955), (1.262, .955), (1.283, .862), (1.306, .862)], .004, 2), -1, 1), "WoodDark") & inn      # тёплая вставка поперёк
    emit(d, lo)
    for y, z in ((.962, 1.262), (.856, 1.284)):
        d.tb((-.60, y, z), (.60, y, z), .0032, 8, "Silver")
    # бардачок
    fr = frame(V((0, .10, -1)))
    gc = V((.34, .765, 1.262))
    rb(d, gc, (.175, .040, .012), "VanLeather", .010, fr, 3)
    rb(d, gc + V((0, .022, -.013)), (.030, .008, .005), "CarPlastic", .004, fr)
    # дефлекторы: кольцо, жалюзи, флажок
    for xx in (-.545, -.105, .105, .545):
        c = V((xx, 1.005, 1.262))
        n = V((0, .30, -1)).normalized()
        u, v, w = frame(n)
        rb(d, c - n * .010, (.050, .030, .014), "CarPlastic", .012, (u, v, w), 3)
        rb(d, c + n * .001, (.044, .024, .004), "DoppiBlack", .004, (u, v, w))
        for k in range(4):
            d.obox(c + n * .004 + v * (-.016 + k * .0107), [u * .041, v * .0012, w * .004 + v * .002], "TrimGrey")
        d.obox(c + n * .008, [u * .0025, v * .008, w * .003], "Silver")
    # ------------------------------------------------ щиток приборов под козырьком
    c, n, u, v = CK.cluster_frame(s)
    arch = rp([(-.235, -.085), (.235, -.085), (.215, .085), (-.215, .085)], [.02, .02, .075, .075], 6)
    emit(d, M(prism(arch, -.060, -.008, (u, v, n), c), "CarPlastic").bevel(.008, 2))
    emit(d, (M(prism(grow(arch, .010), -.050, .062, (u, v, n), c), "CarPlastic") - M(prism(arch, -.0075, .2, (u, v, n), c), "CarPlastic")).bevel(.004, 2))
    d.obox(c - n * .005, [u * .20, v * .068, n * .002], "DoppiBlack")
    for g in CK.GAUGES:
        gc, r = CK.gauge_center(s, g)
        lathe(d, gc - n * .003, n, [(r * 1.10, 0), (r * 1.08, .006), (r * 1.02, .005), (r, .001), (0, .001)], ["Silver", "Silver", "CastIron", "DoppiBlack"], 48)
    op = CK.odo_pos(s)
    d.obox(op - n * .001, [u * .030, v * .009, n * .0015], "CastIron")
    # рулевая колонка и рычаги
    sc, sax, su, sv = CK.steer_frame(s)
    rb(d, sc - sax * .125, (.050, .046, .080), "CarPlastic", .026, (su, sv, sax), 3)
    d.tb(sc - sax * .16, sc - sax * .36, .030, 12, "CarPlastic")
    for sx in (-1, 1):
        a = sc - sax * .095 + su * sx * .045
        tube(d, [a, a + su * sx * .07 + sv * .010, a + su * sx * .125 + sv * .022 + sax * .012], .0065, "CarPlastic", 8)
        rb(d, a + su * sx * .128 + sv * .023 + sax * .013, (.020, .009, .009), "TrimGrey", .0085, (su, sv, sax))
    lathe(d, sc - sax * .115 + su * .052 - sv * .01, su, [(.015, 0), (.014, .006), (.006, .006), (0, .003)], ["Silver", "Silver", "DoppiBlack"], 16)       # замок зажигания
    tube(d, [sc - sax * .115 + su * .066 - sv * .012, sc - sax * .115 + su * .070 - sv * .05, sc - sax * .112 + su * .070 - sv * .085], .0022, "Silver", 5)
    rb(d, sc - sax * .112 + su * .070 - sv * .10, (.004, .018, .012), "Turquoise", .003, (su, sv, sax))
    # ------------------------------------------------ центральная консоль
    rc, rn = CK.radio_frame(s)
    ru, rv, rw = CK.basis(rn)
    ru = -ru
    fr = (ru, rv, rw)
    rb(d, rc - rn * .040 - rv * .052, (.120, .120, .036), "CarPlastic", .016, fr, 3)
    rb(d, rc - rn * .008 - rv * .052, (.108, .108, .006), "PianoBlack", .006, fr)
    rb(d, rc - rn * .003, (.096, .031, .006), "CarPlastic", .005, fr)                                # магнитола
    emit(d, M(ringp(rp([(-.096, -.031), (.096, -.031), (.096, .031), (-.096, .031)], .006, 2), .0025, 0, -.002, .004, fr, rc), "Silver"))
    for sx in (-1, 1):
        lathe(d, rc + ru * sx * .076 + rn * .002, rn, [(.0165, 0), (.0155, .012), (.013, .0145), (0, .0145)], ["CastIron", "Silver", "TrimGrey"], 24)
        d.obox(rc + ru * sx * .076 + rn * .0172 + rv * .008, [ru * .0009, rv * .004, rn * .0004], "Glint")
    for k in range(6):
        rb(d, rc + ru * (-.046 + k * .0184) - rv * .021 + rn * .004, (.0078, .0046, .003), "TrimGrey", .002, fr)
    d.obox(rc + rv * .023 + rn * .0036, [ru * .046, rv * .0014, rn * .0006], "DoppiBlack")               # щель дисков
    hz = rc - rv * .050
    rb(d, hz + rn * .001, (.015, .010, .005), "ClothRed", .003, fr)
    for sx in (-2, -1, 1, 2):
        rb(d, hz + ru * sx * .036 + rn * .001, (.014, .009, .004), "TrimGrey", .003, fr)
        d.obox(hz + ru * sx * .036 + rn * .0055, [ru * .005, rv * .0008, rn * .0003], "Glint")
    cc = rc - rv * .098
    for k in (-1, 0, 1):                                                                                 # климат
        p = cc + ru * k * .066
        lathe(d, p - rn * .002, rn, [(.026, 0), (.025, .004), (.020, .004), (.0185, .018), (.016, .020), (0, .020)], ["Silver", "TrimGrey", "CarPlastic", "CarPlastic", "TrimGrey"], 28)
        d.obox(p + rn * .0185 + rv * .010, [ru * .0012, rv * .006, rn * .0006], "Glint")
        for j in range(7):
            t = PI * (1.15 - 1.3 * j / 6)
            q = p + (ru * math.cos(t) + rv * math.sin(t)) * .0305 + rn * .0005
            d.obox(q, [ru * .0011, rv * .0011, rn * .0004], "ClothRed" if k == 0 and j > 4 else "ClothBlue" if k == 0 and j < 2 else "Glint")
    # подстаканники и телефон на держателе
    for sx in (-1, 1):
        p = V((sx * .050, .700, 1.205))
        torus(d, p, Y, .036, .005, "CarPlastic", 24, 8); d.tb(p - Y * .045, p, .033, 18, "CarPlastic", cap=True)
    d.bx((0, .690, 1.245), (.20, .030, .10), "CarPlastic")
    tube(d, [(.02, 1.055, 1.36), (.03, 1.10, 1.335), (.035, 1.125, 1.30)], .006, "CarPlastic", 8)
    pf = frame(V((-.45, .22, -1)))
    rb(d, (.035, 1.135, 1.292), (.074, .038, .005), "PianoBlack", .004, pf, 2)
    d.obox(V((.035, 1.135, 1.292)) + pf[2] * .0054, [pf[0] * .068, pf[1] * .033, pf[2] * .0003], "ClothBlue")
    for a, b, k in (((-.05, -.02), (.05, .012), "Glint"), ((-.03, .03), (-.012, -.03), "ChalkYellow"), ((.03, .03), (.045, -.03), "Glint")):
        o = V((.035, 1.135, 1.292)) + pf[2] * .0060
        d.beam(o + pf[0] * a[0] + pf[1] * a[1], o + pf[0] * b[0] + pf[1] * b[1], .004, .0004, k, up=pf[2])
    # коврик-сюзане с кистями и салфетки на торпедо
    d.bx((.31, 1.0615, 1.385), (.40, .004, .13), "Bordo", 0)
    for k in range(5):
        t = .31 - .15 + k * .075
        lathe(d, (t, 1.0637, 1.385), Y, [(.026, 0), (.020, .0008), (.012, .0010), (0, .0012)], ["Gold", "ClothRed", "Turquoise"], 14)
    for k in range(27):
        x = .31 - .195 + k * .015
        d.beam((x, 1.062, 1.32), (x + .002, 1.046, 1.302), .003, .002, "Gold")
    rb(d, (.40, 1.098, 1.44), (.100, .034, .052), "Turquoise", .008, (V((.97, 0, .24)), Y, V((-.24, 0, .97))))
    rb(d, (.40, 1.133, 1.44), (.050, .0015, .016), "Cream", .001, (V((.97, 0, .24)), Y, V((-.24, 0, .97))))
    rb(d, (.40, 1.143, 1.44), (.034, .014, .003), "Cream", .0025, (V((.97, 0, .24)), Y, V((-.24, 0, .97))), bend=lambda p: (p.x, p.y, p.z + .01 * math.sin(p.x * 90)))
    # ------------------------------------------------ пол, коврики, педали
    emit(d, M(prism([(-1.66, fl - .004), (1.52, fl - .004), (1.52, fl + .014), (-1.66, fl + .014)], -1, 1), "Carpet") & inn)
    for sx in (-1, 1):
        rb(d, (sx * .345, fl + .020, .86), (.155, .008, .17), "Rubber", .007, None, 2)
        for k in range(9):
            d.bx((sx * .345, fl + .030, .74 + k * .030), (.27, .005, .010), "Rubber")
    emit(d, M(prism(rp([(1.52, fl), (1.58, .60), (1.60, .75), (1.56, .75), (1.48, .60), (1.40, fl)], .02, 3), -.60, .60), "Carpet") & inn)
    px = s.eye[0]
    for k, dx in enumerate((-.13, -.015, .10)):
        p = V((px + dx, fl + .115, 1.335))
        pfr = frame(V((0, .45, -1)))
        rb(d, p, (.034 if k < 2 else .022, .028 if k < 2 else .055, .006), "Rubber", .005, pfr)
        for j in range(4 if k < 2 else 7):
            d.obox(p + pfr[2] * .0066 + pfr[1] * ((-.018 + j * .012) if k < 2 else (-.045 + j * .015)), [pfr[0] * (.028 if k < 2 else .017), pfr[1] * .002, pfr[2] * .0012], "TrimGrey")
        tube(d, [p - pfr[2] * .004, p + V((0, .07, .05)), p + V((0, .20, .09))], .0065, "CastIron", 6)
    # ------------------------------------------------ тоннель, рычаг, ручник
    rb(d, (0, fl + .055, .62), (.085, .060, .44), "CarPlastic", .030, None, 3)
    rb(d, (0, fl + .112, .88), (.055, .006, .075), "TrimGrey", .005, None, 2)
    for k in range(5):
        torus(d, (0, fl + .120 + k * .012, .885), Y, .040 - k * .0062, .0085, "Leather", 20, 8)
    tube(d, [(0, fl + .15, .885), (0, fl + .27, .872), (.0, fl + .355, .845)], .0065, "Silver", 10)
    lathe(d, (0, fl + .350, .846), (0, 1, -.2), [(.010, 0), (.020, .012), (.0245, .030), (.021, .048), (.010, .055), (0, .056)], ["CarPlastic"] * 4 + ["Silver"], 22)
    hb = V((0, fl + .118, .43))
    rb(d, hb, (.026, .010, .09), "TrimGrey", .008)
    tube(d, [hb + V((0, .008, .06)), hb + V((0, .035, -.02)), hb + V((0, .075, -.10))], .012, "CarPlastic", 10)
    lathe(d, hb + V((0, .078, -.106)), (0, .45, -1), [(.0085, 0), (.0075, .008), (0, .010)], "ClothRed", 12)
    # ------------------------------------------------ кресла и диваны
    for sx in (-1, 1):
        seat(d, sx * s.seat_x, s.seat_z, cu, .46)
        belt(d, sx * s.seat_x, .135, cu, sx)
        belt(d, sx * .4, -.745, cu, sx)
    seat(d, .0, -.50, cu - .01, 1.13, True)
    seat(d, .0, -1.27, cu - .01, 1.08, True)
    kc = V((-.36, cu + .055, -.47))                                                                     # подушка на заднем диване
    rb(d, kc + V((0, .10, -.05)), (.17, .16, .05), "ClothRed", .048, (X, V((0, .95, -.30)), V((0, .30, .95))), 3, .06, bend=lambda p: (p.x * (1 - 3 * (p.y * p.y)), p.y * (1 - 2.6 * p.x * p.x), p.z * (1.1 - 14 * max(abs(p.x), abs(p.y)) ** 2)))
    lathe(d, kc + V((0, .115, .002)), (0, .30, .95), [(.062, -.004), (.045, .0035), (.028, .0045), (.012, .005), (0, .0055)], ["Gold", "Turquoise", "Cream", "Gold"], 24)
    # ------------------------------------------------ обшивки дверей
    pan = skin(-.034, -.052, "VanLeather")
    for zz0, zz1, wf in ((1.40, .205, 1), (.095, -.70, 0), (-.80, -1.60, 2)):
        card = pan & M(prism(rp([(zz0, .53 if wf else .55), (zz1, .53), (zz1, 1.035), (zz0 - (.02 if wf == 1 else 0), 1.035)], .04, 4), -2, 2), "VanLeather")
        card = card - M(cyl((0, .27, 1.06 if wf == 1 else -1.06), (1, 0, 0), ARCH_R + .03, -2, 2, 40), "VanLeather")
        ins = skin(-.050, -.056, "CapGrey") & M(prism(rp([(zz0 - .10, .80), (zz1 + .06, .80), (zz1 + .06, .955), (zz0 - .12, .955)], .035, 4), -2, 2), "CapGrey")
        emit(d, card); emit(d, ins.bevel(.002, 1))
        zc, ln = (zz0 + zz1) / 2, zz0 - zz1
        for sx in (-1, 1):
            at = lambda z, y, o: side(z, y, sx)[0] - V((sx * o, 0, 0))  # noqa: E731
            d.beam(at(zz0 - .08, 1.010, .056), at(zz1 + .05, 1.010, .056), .008, .008, "Silver")
            if wf == 2:
                rb(d, at(zc, .99, .070), (.020, .012, .10), "CarPlastic", .008)
                continue
            ar = at(zc - .06, .775, .080)
            rb(d, ar, (.030, .020, ln * .27), "CarPlastic", .018, None, 3, .08)                          # подлокотник
            hp = at(zz0 - .24 if wf else zz1 + .16, .895, .060)
            rb(d, hp, (.004, .022, .046), "CarPlastic", .003); rb(d, hp - V((sx * .008, 0, 0)), (.004, .008, .034), "Silver", .0035)  # ручка открывания
            kp = at(zc - .20 if wf else zc, .715, .056)                                                  # крутилка стекла
            lathe(d, kp, (-sx, 0, 0), [(.020, 0), (.018, .010), (0, .012)], "Silver", 18)
            d.beam(kp - V((sx * .012, 0, 0)), kp + V((-sx * .018, -.055, .045)), .013, .006, "Silver", up=(sx, 0, 0))
            lathe(d, kp + V((-sx * .016, -.055, .045)), (-sx, 0, 0), [(.008, 0), (.010, .012), (.009, .026), (0, .028)], "CarPlastic", 12)
            if wf:
                sp = at(.40, .615, .054)                                                                 # динамик и карман с бутылкой
                lathe(d, sp, (-sx, 0, 0), [(.066, 0), (.064, .006), (.056, .007), (.052, .003), (.018, .004), (0, .008)], ["CarPlastic", "CarPlastic", "CarPlastic", "CastIron", "TrimGrey"], 32)
                for a in range(3):
                    for j in range(6 + a * 6):
                        t = 2 * PI * j / (6 + a * 6)
                        lathe(d, sp + V((-sx * .0052, math.sin(t) * (.022 + a * .012), math.cos(t) * (.022 + a * .012))), (-sx, 0, 0), [(.0032, 0), (0, .0006)], "DoppiBlack", 6)
                if sx > 0:
                    bt = at(.62, .60, .090)
                    lathe(d, bt - Y * .07, Y, [(0, 0), (.027, .004), (.029, .02), (.029, .10), (.024, .125), (.011, .15), (.011, .162)], "GlassClear", 18)
                    lathe(d, bt + Y * .090, Y, [(.013, 0), (.013, .014), (0, .016)], "ClothBlue", 12)
                    rb(d, bt - V((-.020, .045, 0)) - X * .05, (.004, .040, .085), "VanLeather", .003)
            lathe(d, at(zz0 - .10 if wf else zz1 + .09, 1.042, .052), Y, [(.007, 0), (.006, .024), (0, .027)], "CarPlastic", 10)
    # ------------------------------------------------ потолок: дуги, козырьки, ручки, плафон, зеркало
    ceil = lambda x, z: hit((x, 1.2, z), (0, 1, 0), -.036)[0]  # noqa: E731
    for z in (.14, -.74):
        pts = [ceil(x, z) - Y * .003 for x in (-.50, -.25, 0, .25, .50)]
        for a, b in zip(pts, pts[1:]):
            d.beam(a, b, .030, .010, "VanLeather")
    for sx in (-1, 1):
        p = ceil(sx * .30, 1.06) - Y * .022
        vf = (X, V((0, .30, -.95)).normalized(), V((0, .95, .30)).normalized())
        rb(d, p, (.165, .075, .008), "VanLeather", .007, vf, 2)
        d.tb(p + V((-.15, .018, .068)), p + V((.15, .018, .068)), .0045, 8, "TrimGrey")
        for z in (.55, -.25):
            a = side(z, 1.765, sx)[0] - V((sx * .055, .015, 0))
            tube(d, [a + V((0, .008, .075)), a + V((-sx * .028, -.014, .055)), a + V((-sx * .032, -.018, 0)), a + V((-sx * .028, -.014, -.055)), a + V((0, .008, -.075))], .0085, "VanLeather", 10)
        # воздуховод и динамики сзади
    dm = CK.dome_pos(s)
    rb(d, dm + Y * .010, (.105, .014, .060), "VanLeather", .010, None, 3)
    rb(d, dm + V((.088, -.002, 0)), (.007, .005, .012), "CarPlastic", .003)
    tc, bd, _ = CK.mirror_frame(s)
    look = (V(s.eye) - bd).normalized()
    mu, mv, mw = CK.basis(look)
    tube(d, [tc + V((0, .02, .015)), (tc + bd) / 2 + V((0, .004, .012)), bd - look * .012], .0065, "CarPlastic", 8)
    rb(d, bd - look * .006, (.122, .036, .016), "CarPlastic", .014, (mu, mv, mw), 3, .04, bend=lambda p: (p.x, p.y * (1 - 9 * p.x * p.x), p.z))
    rb(d, bd + look * .0095, (.113, .029, .002), "Silver", .0018, (mu, mv, mw), 2, .04, bend=lambda p: (p.x, p.y * (1 - 9 * p.x * p.x), p.z))


def cabin(d, s):
    """Салон для взгляда снаружи: те же формы, но без мелочей."""
    lod, d.lod = d.lod, 1
    inn = M(shell(-.037, 1), "CarPlastic")
    emit(d, M(prism(dash_prof()[::3], -1, 1), "CarPlastic") & inn)
    for sx in (-1, 1):
        seat(d, sx * s.seat_x, s.seat_z, s.cushion, .46)
    seat(d, 0, -.50, s.cushion - .01, 1.13, True)
    seat(d, 0, -1.27, s.cushion - .01, 1.08, True)
    d.lod = lod


def plush(d, s):
    """Плюшевый ишак на нитке: гладкие лапы, уши, попонка. Pivot — точка подвеса (Unity качает)."""
    import car_kit as CK
    h = CK.mirror_frame(s)[2]
    X, Y, Z = V((1, 0, 0)), V((0, 1, 0)), V((0, 0, 1))
    d.tb(h, h - Y * .072, .0012, 5, "Rope", cap=False)
    torus(d, h - Y * .074, X, .004, .0012, "Gold", 14, 6)
    b = h - Y * .112
    d.sp(b, .030, "Plush", 20, 14, sc=(.82, .84, 1.15))
    hd = b + V((0, .036, .036))
    tube(d, [b + V((0, .012, .020)), b + V((0, .024, .028)), hd], .0145, "Plush", 14)
    d.sp(hd, .021, "Plush", 20, 14, sc=(.88, .92, 1.1))
    d.sp(hd + V((0, -.007, .019)), .0135, "Cream", 18, 12, sc=(1, .82, .95))
    for sx in (-1, 1):
        tube(d, [hd + V((sx * .010, .012, -.004)), hd + V((sx * .017, .034, -.008)), hd + V((sx * .021, .053, -.004))], .0052, "Plush", 10)
        d.sp(hd + V((sx * .0212, .054, -.004)), .0052, "Plush", 10, 8)
        d.sp(hd + V((sx * .0142, .0065, .0135)), .0036, "DoppiBlack", 12, 8)
        d.sp(hd + V((sx * .0150, .0078, .0162)), .0010, "Glint", 6, 5)
        d.sp(hd + V((sx * .0045, -.004, .0315)), .0013, "DoppiBlack", 6, 5)
        for zz in (.021, -.021):
            a = b + V((sx * .014, -.012, zz))
            tube(d, [a, a + V((sx * .004, -.016, zz * .15)), a + V((sx * .006, -.032, zz * .3))], .0078, "Plush", 12)
            d.sp(a + V((sx * .006, -.034, zz * .3)), .0088, "Cream", 12, 8, sc=(1, .8, 1.1))
    tube(d, [b + V((0, .006, -.032)), b + V((0, -.004, -.044)), b + V((0, -.020, -.047))], .0022, "Plush", 8)
    d.sp(b + V((0, -.024, -.047)), .0052, "DoppiBlack", 10, 8)
    d.sp(b + V((0, .003, 0)), .0305, "ClothRed", 20, 14, sc=(.84, .86, .62))
    for zz in (-.0165, .0165):
        torus(d, b + V((0, .003, zz)), Z, .0232, .0012, "Gold", 28, 6, (-.35, PI + .35))


def glass(d):
    lod = d.lod
    g = skin(-.012, -.016, "CarGlass", lod)
    for w in (win_front(), win_slide(), win_quart()):
        emit(d, g & M(prism(grow(w, .003), -2, 2), "CarGlass"))
    emit(d, g & M(prism(grow(win_wind(), .003), .95, 3, FACE), "CarGlass"))
    emit(d, g & M(prism(grow(win_hatch(), .003), -3, -1.35, FACE), "CarGlass"))


def dials_text(d, s):
    """Цифры на шкалах — вместе с рисками подсвечиваются ночью."""
    import car_kit as CK
    _, n, u, v = CK.cluster_frame(s)
    for g, vals, top in (("speed", range(0, s.speed_max + 1, 20), s.speed_max), ("rpm", range(0, s.rpm_max + 1), s.rpm_max)):
        c, r = CK.gauge_center(s, g)
        a0, a1 = CK.GAUGES[g][3:5]
        for x in vals:
            text(d, str(x), c + CK.gauge_dir(s, a0 + (a1 - a0) * x / top) * r * .60 + n * .0025, .0068, .02, "Glint", (u, v, n))
    for g, a, b in (("fuel", "E", "F"), ("temp", "C", "H")):
        c, r = CK.gauge_center(s, g)
        for t, ch in ((-60, a), (60, b)):
            text(d, ch, c + CK.gauge_dir(s, t) * r * .55 + n * .0025, .0055, .01, "Glint", (u, v, n))


def build(d, s):
    import car_kit as CK
    part, lod = getattr(d, "part", None), d.lod

    def want(p): return part in (None, p)
    if want("body"):
        B, extra = body(lod)
        emit(d, B); emit(d, extra)
        details(d, s)
    if want("glass"): glass(d)
    if want("cabin"): cabin(d, s)
    for n, sx, sz in CK.WHEELS:
        if want(n): wheel(d, (sx * s.wx, s.r, sz * s.wz), sx)
    for lp in CK.LAMP_PARTS:
        if want(lp): lamps(d, lp)
    if lod:
        return
    if want("steer"): steer(d, s)
    if want("interior"): interior(d, s)
    for w in "LR":
        if want("wiper_" + w): CK.build_wiper(d, s, w)
    if want("plush"): plush(d, s)
    if want("dials"):
        CK.build_dials(d, s); dials_text(d, s)
    for g in CK.NEEDLES:
        if want("needle_" + g): CK.build_needle(d, s, g)
    for t in CK.TELLS:
        if want(t): CK.build_tell(d, s, t)
    if want("odo"):
        d.obox(CK.odo_pos(s), [CK.cluster_frame(s)[2] * .028, CK.cluster_frame(s)[3] * .007, CK.cluster_frame(s)[1] * .001], "DoppiBlack")
    if want("radio"): CK.build_radio_screen(d, s)
    if want("dome"): rb(d, CK.dome_pos(s) - V((0, .004, 0)), (.078, .007, .042), "LensClear", .006, None, 3)


def smooth(ob, angle=34):
    """Нормали: замкнутые куски — наружу, рёбра острее angle — резкие, крупные грани тянут нормаль к себе (плоскости не «плывут»)."""
    bm = bmesh.new(); bm.from_mesh(ob.data)
    bmesh.ops.dissolve_degenerate(bm, dist=2e-5, edges=bm.edges)
    seen, bad = set(), []
    for f0 in bm.faces:                      # замкнутый кусок с отрицательным объёмом вывернут — перевернуть
        if f0 in seen:
            continue
        isl, st, closed = [], [f0], True
        seen.add(f0)
        while st:
            f = st.pop(); isl.append(f)
            for e in f.edges:
                closed &= len(e.link_faces) > 1
                for g in e.link_faces:
                    if g not in seen:
                        seen.add(g); st.append(g)
        o = isl[0].verts[0].co
        if closed and sum((f.verts[0].co - o).dot((f.verts[i].co - o).cross(f.verts[i + 1].co - o)) for f in isl for i in range(1, len(f.verts) - 1)) < 0:
            bad += isl
    if bad:
        print(f"[car_van] {ob.name}: перевёрнуто граней {len(bad)}")
        bmesh.ops.reverse_faces(bm, faces=bad)
    bm.to_mesh(ob.data); bm.free()
    L.shade(ob, angle)
    m = ob.modifiers.new("wn", "WEIGHTED_NORMAL"); m.keep_sharp = True; m.weight = 60
