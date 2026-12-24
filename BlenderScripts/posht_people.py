"""Люди v4: гладкие стилизованные тела со скиннингом «кольцами», лица с мимикой, пальцы, одежда со складками.

Устройство: каждая деталь — «лофт» (кольца точек вдоль кости). Вес кольца плавно переходит от одной кости к другой,
поэтому локоть и колено гнутся, а не ломаются. Скелет прежний (generate_characters.J) — все клипы подходят.
Мимика — формы лица (shape keys): Blink, Smile, Angry, Surprise, Sad, Talk, взгляд LookL/R/U/D, брови BrowUp, губы трубочкой Round. Управляет ими FaceAnimator в Unity.
Координаты Blender для роста 1.75: X — левая сторона персонажа, -Y — вперёд, Z — вверх. Масштаб s — при выдаче.
q — качество: 1.0 (LOD0), 0.6 (LOD1), 0.34 (LOD2, без пальцев и мимики).
"""
import math

import bpy
from mathutils import Matrix, Vector
from mathutils.bvhtree import BVHTree

import generate_arch as AR
import posht_lib as L
import posht_tex as T

SHAPES = ("Blink", "Smile", "Angry", "Surprise", "Sad", "Talk", "LookL", "LookR", "LookU", "LookD", "BrowUp", "Round", "NoBag")
GAZE = {"LookL": (.0052, 0.0), "LookR": (-.0052, 0.0), "LookU": (0.0, .0036), "LookD": (0.0, -.0046)}   # сдвиг радужки по яблоку, м (L — влево от персонажа)


def sm(a, b, x):
    if a == b:
        return 1.0 if x >= b else 0.0
    t = max(0.0, min(1.0, (x - a) / (b - a)))
    return t * t * (3 - 2 * t)


def lerp(a, b, t):
    return a + (b - a) * t


def table(rows, t):
    """Линейная таблица [(t, v1, v2, ...)] со сглаживанием (Катмулл — Ром по соседям)."""
    if t <= rows[0][0]:
        return rows[0][1:]
    for i in range(len(rows) - 1):
        a, b = rows[i], rows[i + 1]
        if t <= b[0]:
            u = (t - a[0]) / (b[0] - a[0])
            p, n = rows[max(0, i - 1)], rows[min(len(rows) - 1, i + 2)]
            out = []
            for k in range(1, len(a)):
                m0 = (b[k] - p[k]) / max(1e-6, b[0] - p[0]) * (b[0] - a[0])
                m1 = (n[k] - a[k]) / max(1e-6, n[0] - a[0]) * (b[0] - a[0])
                u2, u3 = u * u, u * u * u
                out.append((2 * u3 - 3 * u2 + 1) * a[k] + (u3 - 2 * u2 + u) * m0 + (-2 * u3 + 3 * u2) * b[k] + (u3 - u2) * m1)
            return tuple(out)
    return rows[-1][1:]


def se(a, w, d, n=2.0):
    """Точка суперэллипса (n=2 — эллипс, больше — квадратнее). a=0 — перед (-Y), растёт к левой стороне (+X)."""
    c, s_ = math.sin(a), -math.cos(a)
    e = 2.0 / n
    return (w / 2 * math.copysign(abs(c) ** e, c), d / 2 * math.copysign(abs(s_) ** e, s_))


class Body:
    """Накопитель меша с весами, цветами и формами лица."""

    def __init__(self, q=1.0):
        self.q = q
        self.co, self.w, self.faces, self.shapes = [], [], [], {k: {} for k in SHAPES}
        self.keys, self.tex = [], {}
        self.tint = {}                                                       # вершина -> (румянец, тень, щетина/ободок), 0..1

    def n(self, k, lo=5):
        return max(lo, int(round(k * self.q)))

    # --- материалы
    def key(self, name, layer=None):
        k = name if layer is None else f"~{layer}:{name}"
        if k not in self.keys:
            self.keys.append(k)
            if layer:
                self.tex[k] = layer
        return self.keys.index(k)

    def vert(self, p, w):
        self.co.append(Vector(p))
        self.w.append(dict(w) if isinstance(w, dict) else {w: 1.0})
        return len(self.co) - 1

    def face(self, idx, key, uv=None):
        self.faces.append((tuple(idx), key, uv))

    def shape(self, name, i, d):
        if self.q >= 0.5 and d.length > 1e-6:
            self.shapes[name][i] = self.shapes[name].get(i, Vector()) + d

    # --- раскраска кожи: шейдер Posht/Skin читает цвет вершин; белый — чистая кожа
    def paint_skin(self, sp, fem, child):
        """Румянец на щеках, носу, ушах и пальцах; тени в глазницах, под носом, губой и подбородком; щетина у мужчин."""
        old = sp.hair == "HairGrey" or sp.name.startswith(("Granny", "Opa", "Elder"))
        g = lambda v, c, s_: math.exp(-(((v[0] - c[0]) / s_[0]) ** 2 + ((v[1] - c[1]) / s_[1]) ** 2))
        for i, (p, w) in enumerate(zip(self.co, self.w)):
            if i in self.tint:
                continue
            top = max(w, key=w.get)
            red = ao = beard = 0.0
            if top in ("Head", "Neck"):
                v, front = (abs(p.x), p.z), sm(.01, -.05, p.y)
                red = front * ((.75 if child or fem else .5) * g(v, (.055, 1.560), (.026, .022)) + .55 * g(v, (0, 1.568), (.017, .017)) + .22 * g(v, (0, 1.492), (.022, .014)))
                red += .6 * sm(.098, .112, abs(p.x)) * sm(1.55, 1.57, p.z) * sm(1.65, 1.63, p.z)
                ao = front * (.62 * g(v, (.0445, 1.622), (.027, .017)) * (1.25 if old else 1.0) + .5 * g(v, (0, 1.549), (.018, .007)) + .35 * g(v, (0, 1.512), (.022, .006)))
                ao += .28 * front * math.exp(-(((abs(p.x) - (.026 + (1.565 - p.z) * .55)) / .007) ** 2)) * sm(1.575, 1.560, p.z) * sm(1.525, 1.540, p.z) * (1.6 if old else .7)   # носогубная складка
                ao += .32 * sm(1.492, 1.470, p.z) * sm(1.425, 1.462, p.z) * sm(.06, -.02, p.y)
                if not fem and not child:
                    beard = sm(1.560, 1.535, p.z) * sm(1.478, 1.500, p.z) * sm(.045, .0, p.y) * (1 - .8 * g(v, (0, 1.531), (.026, .010)))
                    beard = max(beard, .8 * front * g(v, (0, 1.548), (.028, .007))) * (.35 if sp.name in ("Student", "Youth", "Hipster", "Yigit1") else .8)
            elif top.endswith("Hand"):
                red = .35 * sm(.0, .09, (p - Vector((math.copysign(.70, p.x), 0, 1.39))).length)
            self.tint[i] = (min(1, red), min(1, ao), min(1, beard))

    # --- лофт
    def loft(self, rings, weights, key, closed=True, cap0=False, cap1=False, flip=False, tile=None, two=False):
        """rings: список колец (одинаковой длины). weights: список весов по кольцам, либо функция(точка) -> веса.
        key — число или функция(i кольца, j столбца). tile=(u, v) м — UV для ткани; two — двусторонняя полоса."""
        n = len(rings[0])
        ids = [[self.vert(p, weights(Vector(p)) if callable(weights) else weights[i]) for p in r] for i, r in enumerate(rings)]
        tex = tile is not None
        if tex:
            per = max(sum((Vector(r[(j + 1) % n]) - Vector(r[j])).length for j in range(n if closed else n - 1)) for r in rings)
            nu = max(1, round(per / tile[0])) if closed else per / tile[0]
            vs, acc = [0.0], 0.0
            for i in range(1, len(rings)):
                acc += sum((Vector(rings[i][j]) - Vector(rings[i - 1][j])).length for j in range(n)) / n
                vs.append(acc)
        # ориентация: наружу от оси кольца
        s = 0.0
        m = n if closed else n - 1
        cen = [sum((Vector(p) for p in r), Vector()) / n for r in rings]
        for i in range(len(rings) - 1):
            c = (cen[i] + cen[i + 1]) / 2
            for j in range(m):
                a, b, d = Vector(rings[i][j]), Vector(rings[i][(j + 1) % n]), Vector(rings[i + 1][j])
                s += (b - a).cross(d - a).dot((a + b + d) / 3 - c)
        out = (s >= 0) != flip
        cols = m
        for i in range(len(rings) - 1):
            for j in range(cols):
                j1 = (j + 1) % n
                f = [ids[i][j], ids[i][j1], ids[i + 1][j1], ids[i + 1][j]]
                uv = None
                k = key(i, j) if callable(key) else key
                if tex:
                    u0, u1 = nu * j / cols, nu * (j + 1) / cols
                    v0, v1 = vs[i] / tile[1], vs[i + 1] / tile[1]
                    uv = [(u0, -v0), (u1, -v0), (u1, -v1), (u0, -v1)]
                if not out:
                    f.reverse()
                    uv = uv[::-1] if uv else None
                self.face(f, k, uv)
                if two:
                    self.face(f[::-1], k, uv[::-1] if uv else None)
        for cap, ring, c, ri in ((cap0, ids[0], cen[0], 0), (cap1, ids[-1], cen[-1], -1)):
            if not cap:
                continue
            ci = self.vert(c if cap is True else cap, self.w[ring[0]] if not callable(weights) else weights(c))
            k = key(0 if ri == 0 else len(rings) - 2, 0) if callable(key) else key
            for j in range(m):
                j1 = (j + 1) % n
                f = [ring[j], ring[j1], ci]
                if (ri == 0) == out:
                    f.reverse()
                self.face(f, k, [(0.5, 0.5)] * 3 if tex else None)
        return ids

    def ellipsoid(self, c, r, w, key, seg=10, rows=6, rot=None, fn=None):
        """Эллипсоид; fn(единичный вектор) -> множитель/сдвиг точки (Vector -> Vector)."""
        seg, rows = self.n(seg, 5), self.n(rows, 4)
        c = Vector(c)
        rings = []
        for i in range(1, rows):
            ph = math.pi * i / rows
            ring = []
            for j in range(seg):
                a = 2 * math.pi * j / seg
                u = Vector((math.sin(ph) * math.sin(a), -math.sin(ph) * math.cos(a), math.cos(ph)))
                p = Vector((u.x * r[0], u.y * r[1], u.z * r[2]))
                if fn:
                    p = fn(u, p)
                ring.append(c + (rot @ p if rot else p))
            rings.append(ring)
        top, bot = Vector((0, 0, r[2])), Vector((0, 0, -r[2]))
        if fn:
            top, bot = fn(Vector((0, 0, 1)), top), fn(Vector((0, 0, -1)), bot)
        return self.loft(rings, [w] * len(rings), key, cap0=c + (rot @ top if rot else top), cap1=c + (rot @ bot if rot else bot))

    def box(self, c, size, w, key, n=4.0, seg=12, rot=None, taper=1.0):
        """Мягкий брусок: суперэллипс по кругу и скруглённые края сверху/снизу."""
        c = Vector(c)
        sx, sy, sz = size
        rings = []
        for t, k in ((-0.5, 0.72), (-0.46, 0.92), (-0.36, 1.0), (0.36, 1.0), (0.46, 0.92), (0.5, 0.72)):
            f = lerp(1.0, taper, t + 0.5) * k
            r = []
            for j in range(self.n(seg, 8)):
                x, y = se(2 * math.pi * j / self.n(seg, 8), sx * f, sy * f, n)
                p = Vector((x, y, t * sz))
                r.append(c + (rot @ p if rot else p))
            rings.append(r)
        self.loft(rings, [w] * 6, key, cap0=True, cap1=True)

    def tube(self, pts, rad, w, key, seg=6, cap=True, flat=1.0):
        """Трубка по точкам; rad — число или список; w — вес или список; flat — сплющивание по второй оси."""
        pts = [Vector(p) for p in pts]
        n = self.n(seg, 4)
        rings, ws = [], []
        up = None
        for i, p in enumerate(pts):
            d = (pts[min(i + 1, len(pts) - 1)] - pts[max(i - 1, 0)]).normalized()
            if up is None:
                up = Vector((0, -1, 0)) if abs(d.y) < 0.8 else Vector((0, 0, 1))
            ex = d.cross(up).normalized()
            up = ex.cross(d).normalized()
            r = rad[i] if isinstance(rad, (list, tuple)) else rad
            rings.append([p + ex * (r * math.cos(2 * math.pi * k / n)) + up * (r * flat * math.sin(2 * math.pi * k / n)) for k in range(n)])
            ws.append(w[i] if isinstance(w, list) else w)
        self.loft(rings, ws, key, cap0=cap, cap1=cap)
        return rings

    # --- сборка
    @staticmethod
    def big_head(p, w):
        """Стилизация: голова на 9% крупнее анатомической (масштаб от основания черепа по весу кости Head)."""
        k = 1 + .09 * w.get("Head", 0.0)
        o = Vector((0, .006, 1.462))
        return o + (p - o) * k

    def build(self, col, name, s, angle=52):
        me = bpy.data.meshes.new(name)
        me.from_pydata([tuple(self.big_head(p, w) * s) for p, w in zip(self.co, self.w)], [], [f[0] for f in self.faces])
        for k in self.keys:
            me.materials.append(T.material_for("TEX_Cloth") if k in self.tex else L.mat(k))
        for p, f in zip(me.polygons, self.faces):
            p.material_index = f[1]
        if self.tex:
            uv = me.uv_layers.new(name="UVMap")
            sl = {self.keys.index(k): AR.slice_of("Cloth", v) for k, v in self.tex.items()}
            for p, f in zip(me.polygons, self.faces):
                if f[1] in sl:
                    for li, t in zip(p.loop_indices, f[2] or [(0.5, 0.5)] * len(f[0])):
                        uv.data[li].uv = AR.enc(t[0], t[1], sl[f[1]], 0.0)
        ob = bpy.data.objects.new(name, me)
        col.objects.link(ob)
        bones = sorted({b for w in self.w for b in w})
        vg = {b: ob.vertex_groups.new(name=b) for b in bones}
        for i, w in enumerate(self.w):
            top = sorted(w.items(), key=lambda t: -t[1])[:4]
            tot = sum(v for _, v in top) or 1.0
            for b, v in top:
                if v > 0.004:
                    vg[b].add([i], v / tot, "REPLACE")
        ca = me.color_attributes.new(name="Col", type="BYTE_COLOR", domain="CORNER")   # белый — «ничего»: так же выглядят модели без цвета вершин
        for lp, cd in zip(me.loops, ca.data):
            t = self.tint.get(lp.vertex_index, (0, 0, 0))
            cd.color = (1 - t[0], 1 - t[1], 1 - t[2], 1)
        L.shade(ob, angle)
        if any(self.shapes.values()):
            ob.shape_key_add(name="Basis", from_mix=False)
            for k in SHAPES:
                if self.q < 0.5 and not self.shapes[k]:
                    continue                                                 # вдали мимики нет, а ноша прячется и там
                kb = ob.shape_key_add(name=k, from_mix=False)
                for i, d in self.shapes[k].items():
                    kb.data[i].co = self.big_head(self.co[i] + d, self.w[i]) * s
                kb.value = 0.0
        return ob


def wmix(*pairs):
    out = {}
    for b, v in pairs:
        if v > 0:
            out[b] = out.get(b, 0) + v
    return out


# ======================================================================== фигура
class Figure:
    """Мерки персонажа и построение частей (рост 1.75, масштаб снаружи)."""

    def __init__(self, spec, q, J, maps):
        self.sp, self.b, self.J = spec, Body(q), J
        self.ADRAS, self.SHIRT, self.PANTS = maps
        self.fem = spec.female
        self.child = spec.height < 1.4
        self.bel = spec.belly * (0.045 if self.fem else 0.06)
        self.bw = spec.build
        self.robe = bool(spec.chapan) or bool(self.fem and spec.dress)

    def wear(self, color, table_):
        lay = table_.get(color)
        return self.b.key(color, lay), ((0.35, 0.35) if lay else None)

    # --- торс: ширина, глубина, сдвиг вперёд, квадратность по высоте
    def torso_at(self, z):
        if self.fem:
            rows = [(0.80, .300, .205, .004), (0.90, .372, .238, .010), (1.00, .335, .212, .004), (1.08, .300, .190, 0), (1.17, .318, .205, -.006),
                    (1.26, .345, .238, -.014), (1.33, .356, .212, -.006), (1.38, .332, .172, 0), (1.415, .220, .140, .003), (1.445, .125, .122, .005)]
        else:
            rows = [(0.80, .296, .200, .002), (0.90, .345, .228, .004), (1.00, .338, .214, 0), (1.08, .345, .212, -.002), (1.18, .368, .226, -.004),
                    (1.28, .392, .238, -.004), (1.34, .396, .220, 0), (1.385, .362, .184, .003), (1.42, .240, .150, .005), (1.45, .135, .128, .005)]
        w, d, cy = table(rows, z)
        k = math.exp(-((z - 1.05) / 0.13) ** 2) * self.bel
        w = w * (self.bw if z < 1.40 else 1.0) + k * 0.9
        return w, d + k * 1.9, cy - k * 0.75

    def torso_w(self, p):
        z = p.z
        a, b, c = sm(0.93, 1.09, z), sm(1.12, 1.28, z), sm(1.405, 1.46, z)
        side = sm(0.13, 0.20, abs(p.x)) * sm(1.28, 1.36, z) * 0.45     # плечо чуть едет за ключицей
        P = "Left" if p.x > 0 else "Right"
        leg = sm(0.93, 0.80, z) * 0.45
        return wmix(("Hips", (1 - a) * (1 - leg)), (P + "UpLeg", (1 - a) * leg), ("Spine", a * (1 - b)),
                    ("Spine1", b * (1 - c) * (1 - side)), (P + "Shoulder", b * (1 - c) * side), ("Neck", c))

    def ring(self, z, off=0.0, n=2.5, seg=None, a0=0.0, a1=None, fold=None, zf=None):
        """Кольцо торса на высоте z с отступом наружу off. a0..a1 — дуга (открытая полоса)."""
        w, d, cy = self.torso_at(z)
        seg = seg or self.b.n(22, 9)
        pts = []
        for j in range(seg if a1 is None else seg + 1):
            a = 2 * math.pi * j / seg if a1 is None else lerp(a0, a1, j / seg)
            f = off + (fold(a) if fold else 0.0)
            x, y = se(a, w + 2 * f, d + 2 * f, n)
            pts.append(Vector((x, y + cy, z + (zf(a) if zf else 0.0))))
        return pts

    def shell(self, z0, z1, off, key, tile=None, rows=8, a0=None, a1=None, fold=None, lip=True, zf0=None, zf1=None):
        """Слой одежды поверх торса от z0 (низ) до z1 (верх)."""
        rows = self.b.n(rows, 3)
        rings = []
        for i in range(rows + 1):
            t = i / rows
            z = lerp(z0, z1, t)
            zf = (lambda a, t=t: (zf0(a) if zf0 else 0.0) * (1 - t) + (zf1(a) if zf1 else 0.0) * t) if (zf0 or zf1) else None
            rings.append(self.ring(z, off(z) if callable(off) else off, a0=a0 or 0.0, a1=a1, fold=fold, zf=zf))
        if lip:                                                             # подворот нижнего края — у ткани есть толщина
            rings.insert(0, self.ring(z0 + 0.004, (off(z0) if callable(off) else off) - 0.012, a0=a0 or 0.0, a1=a1, zf=(lambda a: zf0(a)) if zf0 else None))
        return self.b.loft(rings, self.torso_w, key, closed=a1 is None, tile=tile)

    # ---------------------------------------------------------------- тело
    def torso(self):
        b, sp = self.b, self.sp
        shade = b.key(sp.skin)
        if self.robe:
            col, tile = self.wear(sp.chapan or sp.dress, self.ADRAS)
            self.shell(1.0, 1.425, 0.014 if sp.chapan else 0.004, col, tile, rows=11, lip=False)
        else:
            col, tile = self.wear(sp.shirt, self.SHIRT)
            hem = lambda a: 0.018 * math.cos(2 * a)                        # подол рубахи длиннее спереди и сзади
            self.shell(0.885, 1.43, lambda z: 0.006 + 0.010 * sm(1.0, 0.89, z), col, tile, rows=13,
                       fold=lambda a: 0.0022 * math.sin(5 * a + 0.7), zf0=lambda a: -hem(a))
        if not self.fem and not sp.chapan:                                  # воротник рубахи: стойка с отворотами
            c = col
            for z0, z1, r0, r1 in ((1.424, 1.462, .152, .150), (1.462, 1.430, .152, .178)):
                rr = []
                for z, d in ((z0, r0), (z1, r1)):
                    rr.append([Vector((se(lerp(0.22, 2 * math.pi - 0.22, j / b.n(14, 7)), d, d * 0.98)[0],
                                       se(lerp(0.22, 2 * math.pi - 0.22, j / b.n(14, 7)), d, d * 0.98)[1] + 0.004,
                                       z - 0.016 * abs(math.cos(lerp(0.22, 2 * math.pi - 0.22, j / b.n(14, 7)) / 2)) ** 6)) for j in range(b.n(14, 7) + 1)])
                b.loft(rr, [{"Neck": 0.5, "Spine1": 0.5}] * 2, c, closed=False, two=True, tile=tile)
            if b.q > 0.5 and not sp.apron:                                   # планка и пуговицы
                for z in (1.38, 1.31, 1.24, 1.17, 1.10, 1.03):
                    w, d, cy = self.torso_at(z)
                    b.ellipsoid((0.0, cy - d / 2 - 0.008, z), (.0062, .003, .0062), self.torso_w(Vector((0, 0, z))), b.key("Porcelain"), 6, 4)
        # шея
        nr = [(1.385, .128, .124), (1.42, .112, .112), (1.46, .102, .106), (1.50, .104, .112)]
        if self.fem or self.child:
            nr = [(z, w * .86, d * .88) for z, w, d in nr]
        b.loft([[Vector((se(2 * math.pi * j / b.n(14, 7), w, d)[0], se(2 * math.pi * j / b.n(14, 7), w, d)[1] + 0.006, z)) for j in range(b.n(14, 7))] for z, w, d in nr],
               [{"Spine1": .6, "Neck": .4}, {"Neck": 1}, {"Neck": .8, "Head": .2}, {"Head": 1}], shade)

    def limb(self, pts, rad, ws, key, tile=None, n=12, cap0=False, cap1=False, flat=None):
        """Рука/нога: точки оси, радиусы (rx, ry) и веса на каждом кольце."""
        b = self.b
        n = b.n(n, 6)
        rings = []
        for i, p in enumerate(pts):
            d = (Vector(pts[min(i + 1, len(pts) - 1)]) - Vector(pts[max(i - 1, 0)])).normalized()
            ex = Vector((1, 0, 0)) - d * d.x
            ex.normalize()
            ey = d.cross(ex)
            rx, ry = rad[i]
            rings.append([Vector(p) + ex * rx * math.sin(2 * math.pi * k / n) + ey * ry * math.cos(2 * math.pi * k / n) for k in range(n)])
        return b.loft(rings, ws, key, tile=tile, cap0=cap0, cap1=cap1)

    def path(self, joints, t):
        """Точка ломаной по расстоянию t от первого сустава (t<0 — выше него)."""
        a = Vector(joints[0])
        for i in range(len(joints) - 1):
            p, q = Vector(joints[i]), Vector(joints[i + 1])
            ln = (q - p).length
            if t <= ln or i == len(joints) - 2:
                return p + (q - p) * (t / ln)
            t -= ln
        return a

    def arm(self, side):
        b, sp, J = self.b, self.sp, self.J
        P = "Left" if side > 0 else "Right"
        k = 0.86 if self.fem else 1.0
        k *= 0.92 if self.child else (self.bw if self.bw > 1 else 1.0)
        js = [Vector((J[n][0] * side, J[n][1], J[n][2])) for n in ("Arm", "ForeArm", "Hand")]
        dx = .034 if (self.fem or self.child) else .026                     # плечи уже: ось меша ближе к телу, к кисти сходится с костью
        js[0] = js[0] + Vector((-side * dx, 0, -.006))
        js[1] = js[1] + Vector((-side * dx * .55, 0, 0))
        L1 = (js[1] - js[0]).length
        LT = L1 + (js[2] - js[1]).length

        def w(t):
            e = sm(L1 - 0.05, L1 + 0.05, t)
            h = sm(LT - 0.03, LT + 0.012, t) * 0.7
            sh = sm(0.03, -0.05, t) * 0.55
            return wmix((P + "Shoulder", sh), (P + "Arm", (1 - e) * (1 - sh)), (P + "ForeArm", e * (1 - h)), (P + "Hand", e * h))
        wide = 1.18 if sp.chapan else 1.0
        sleeve = [(-.044, .014), (-.036, .034), (-.020, .049), (.004, .057), (.04, .060), (.09, .059), (.16, .057), (L1 - .035, .054), (L1, .055), (L1 + .035, .052)]
        col, tile = self.wear(sp.chapan or (sp.dress if self.fem else None) or sp.shirt, self.ADRAS if self.robe else self.SHIRT)
        full = not sp.rolled_sleeves
        dress = self.fem and sp.dress
        end = LT - 0.012 if full else L1 + 0.052
        if dress and not sp.chapan:
            end = LT - 0.06
        rows = list(sleeve)
        for t in (L1 + .08, L1 + .13, LT - 0.02):
            if L1 + .05 < t < end - 0.015:
                rows.append((t, lerp(.053, .046 if not dress else .056, (t - L1) / (LT - L1))))
        rows = [r for r in rows if r[0] < end - 0.008]
        rows.append((end, .045 if (full and not dress and not sp.chapan) else (.058 if sp.chapan or dress else .056)))
        rad = []
        for t, r in rows:
            f = 1 + 0.045 * math.sin(t * 95) * sm(0.05, 0.12, t)              # складки рукава
            g = r * k * (lerp(1.0, wide, sm(0, .1, t)))
            rad.append((g * f * (0.94 if t < 0.05 else 1), g * f * 1.04))
        pts = []
        for t, _ in rows:                                                   # верх рукава уходит внутрь плеча — плавный скат вместо «фонарика»
            c = self.path(js, max(t, 0.0)) + Vector((-side * .055 * sm(.03, -.044, t), 0, -min(t, 0.0) * .72))
            pts.append(c)
        self.limb(pts, rad, [w(t) for t, _ in rows], col, tile, n=14, cap0=True)
        trim = sp.dress_trim if dress else sp.sash
        re = rad[-1][0]
        if dress or sp.chapan:                                              # тесьма-жияк по краю рукава
            tk = b.key(trim)
            ts = (end - .018, end - .014, end + .002, end + .003)
            self.limb([self.path(js, t) for t in ts], [(re + .001,) * 2, (re + .004,) * 2, (re + .004,) * 2, (re - .012,) * 2], [w(t) for t in ts], tk, n=14)
        elif not full:                                                      # подвёрнутый рукав
            ts = (end - .040, end - .036, end - .004, end + .002, end + .002)
            self.limb([self.path(js, t) for t in ts], [(re + .000,) * 2, (re + .0075,) * 2, (re + .0085,) * 2, (re + .003,) * 2, (re - .014,) * 2], [w(t) for t in ts], col, tile, n=14)
        else:                                                               # манжета
            ts = (end - .034, end - .031, end - .002, end + .001)
            self.limb([self.path(js, t) for t in ts], [(re + .0,) * 2, (re + .004,) * 2, (re + .004,) * 2, (re - .012,) * 2], [w(t) for t in ts], col, tile, n=14)
        # предплечье (кожа)
        sk = b.key(sp.skin)
        t0 = end - 0.03
        ts = [t0 + (LT + .006 - t0) * i / 4 for i in range(5)] if t0 < LT - .06 else [t0, LT + .006]
        self.limb([self.path(js, t) for t in ts], [(lerp(.043, .028, sm(L1, LT, t)) * k, lerp(.046, .034, sm(L1, LT, t)) * k) for t in ts], [w(t) for t in ts], sk, n=12)
        self.hand(side, js[2], k)

    def hand(self, side, H, k):
        """Кисть: ладонь + 4 пальца + большой. Ладонь смотрит к бедру, большой палец — вперёд."""
        b, J = self.b, self.J
        P = ("Left" if side > 0 else "Right") + "Hand"
        sk = b.key(self.sp.skin)
        he = Vector((J["HandEnd"][0] * side, J["HandEnd"][1], J["HandEnd"][2]))
        d = (he - Vector((J["Hand"][0] * side, J["Hand"][1], J["Hand"][2]))).normalized()
        k = 0.9 * k if self.child else k * 1.04
        fwd = Vector((0, -1, 0)) - d * d.dot(Vector((0, -1, 0)))
        fwd.normalize()
        inn = d.cross(fwd).normalized()
        if inn.x * side > 0:
            inn = -inn                                                       # внутрь, к бедру
        grip = bool(self.sp.bag) and side < 0

        def ring(t, w, th, n, c=0.0):
            return [H + d * t * k + fwd * (w / 2 * k * math.cos(a) + c * k) + inn * (th / 2 * k * math.sin(a)) for a in [2 * math.pi * j / n for j in range(n)]]
        n = b.n(12, 6)
        if b.q < 0.5:                                                        # вдали — варежка
            b.loft([ring(-.005, .055, .046, n), ring(.04, .08, .04, n), ring(.10, .076, .034, n), ring(.15, .05, .024, n)], [P] * 4, sk, cap1=True)
            return
        b.loft([ring(-.006, .058, .048, n), ring(.012, .062, .042, n), ring(.035, .076, .040, n, .002), ring(.062, .083, .038, n), ring(.082, .080, .032, n), ring(.090, .066, .020, n)],
               [P] * 6, sk, cap1=True)
        curl = (22, 34, 28) if not grip else (62, 72, 40)
        for off, ln, r in ((.029, .066, .0108), (.0098, .073, .0114), (-.0098, .070, .0110), (-.028, .056, .0098)):
            p = H + d * .079 * k + fwd * off * k
            ang = 0.0
            pts, rr = [p - d * .008 * k], [r * k * 1.02]
            for seg_, ca in zip((.42, .32, .26), curl):
                ang += math.radians(ca * (1.0 if off > -.02 else 1.15)) * 0.62
                v = d * math.cos(ang) + inn * math.sin(ang) + fwd * off * 1.2
                p2 = p + v.normalized() * ln * seg_ * k
                pts += [p * .35 + p2 * .65, p2]
                rr += [r * k, r * k * .93]
                p = p2
            pts = [pts[0], pts[1], pts[2], pts[4], pts[6]]
            rr = [rr[0], rr[1], rr[2], rr[4] * .97, rr[6] * .60]
            b.tube(pts, rr, P, sk, seg=7)
        base = H + d * .018 * k + fwd * .026 * k + inn * .004 * k
        v1 = (d * .62 + fwd * .66 + inn * .30).normalized()
        v2 = (d * .88 + fwd * .22 + inn * .40).normalized()
        b.tube([base - v1 * .012 * k, base + v1 * .022 * k, base + v1 * .040 * k, base + v1 * .040 * k + v2 * .020 * k, base + v1 * .040 * k + v2 * .034 * k],
               [.0135 * k, .0150 * k, .0125 * k, .0118 * k, .0070 * k], P, sk, seg=7)

    def legs(self):
        b, sp, J = self.b, self.sp, self.J
        pa, tile = self.wear(sp.pants, self.PANTS)
        slim = self.fem or self.child
        # таз
        self.b.loft([self.ring(z, o, n=2.4) for z, o in ((1.0, -.004), (.93, 0.0), (.875, .0), (.835, -.012), (.81, -.045))], self.torso_w, pa, tile=tile, cap1=True)
        for side in (1, -1):
            P = "Left" if side > 0 else "Right"
            js = [Vector((J[n][0] * side, J[n][1], J[n][2])) for n in ("UpLeg", "Leg", "Foot")]
            L1 = (js[1] - js[0]).length
            LT = L1 + (js[2] - js[1]).length
            hem = LT + (.012 if not self.fem else -.02)
            rows = [(-.06, .070, .085), (-.02, .083, .098), (.04, .086, .098), (.13, .080, .089), (.24, .071, .078), (L1 - .05, .063, .068), (L1, .062, .067),
                    (L1 + .05, .061, .067), (L1 + .13, .061, .069), (L1 + .24, .057, .063), (L1 + .33, .056, .061), (hem, .058, .064)]
            if self.fem:
                rows = rows[:-3] + [(L1 + .24, .055, .060), (L1 + .32, .050, .055), (hem, .046, .052)]

            def w(t):
                e, h = sm(L1 - .07, L1 + .06, t), sm(LT - .02, LT + .05, t) * .25
                hp = sm(.06, -.08, t) * .85
                return wmix(("Hips", hp), (P + "UpLeg", (1 - e) * (1 - hp)), (P + "Leg", e * (1 - h)), (P + "Foot", e * h))
            pts, rad = [], []
            for t, rx, ry in rows:
                f = 1 + .035 * math.sin(t * 60 + side) * sm(L1 + .1, LT, t) + .022 * math.sin(t * 70) * math.exp(-((t - L1) / .07) ** 2)
                m = .93 if slim else (1.0 + (self.bw - 1) * .6)
                c = self.path(js, t)
                c.x -= side * .006 * sm(.05, 0, t)
                pts.append(c)
                rad.append((rx * f * m, ry * f * m))
            pts.append(self.path(js, hem - .004))
            rad.append((rad[-1][0] - .016, rad[-1][1] - .016))
            ts = [r[0] for r in rows] + [hem]
            self.limb(pts, rad, [w(t) for t in ts], pa, tile, n=14)
            if self.fem and sp.dress:                                       # тесьма по низу лозима
                tk = b.key(sp.dress_trim)
                r0 = rad[-2]
                tt = (hem - .022, hem - .018, hem + .001, hem + .002)
                self.limb([self.path(js, t) for t in tt], [(r0[0] + .001, r0[1] + .001), (r0[0] + .004, r0[1] + .004), (r0[0] + .004, r0[1] + .004), (r0[0] - .012, r0[1] - .012)], [w(t) for t in tt], tk, n=14)
            # щиколотка
            self.limb([self.path(js, t) for t in (LT - .05, LT + .03)], [(.036, .042), (.034, .042)], [w(LT - .05), {P + "Foot": 1}], b.key(sp.skin if self.fem else sp.shoes), n=8)
            self.shoe(side, P, js[2])

    def shoe(self, side, P, F):
        b, sp = self.b, self.sp
        m = .90 if (self.fem or self.child) else 1.0
        up, sole = b.key(sp.shoes), b.key("Rubber" if sp.shoes != "Rubber" else "CarPlastic")
        #        y     ширина  верх   сдвиг наружу
        prof = [(.082, .040, .050, 0), (.074, .062, .078, 0), (.050, .078, .094, 0), (.015, .082, .098, 0), (-.030, .082, .086, .001), (-.070, .089, .066, .003),
                (-.110, .092, .054, .005), (-.145, .080, .046, .004), (-.172, .056, .038, .001), (-.186, .024, .028, -.002)]
        n = b.n(12, 7)

        def rings(grow, z0, zt):
            out = []
            for y, w, h, dx in prof:
                r = []
                for j in range(n):
                    a = 2 * math.pi * j / n
                    x, z = se(a, w * m + grow, 2.0, 2.6)
                    zz = (z / 2 + .5)                                        # 0 низ .. 1 верх (a=0 — низ)
                    top = zt if zt is not None else h
                    r.append(Vector((F.x + side * dx + x * (1.0 if zz < .5 else lerp(1, .78, (zz - .5) * 2)), F.y - .02 + .02 + y * m, z0 + (top - z0) * zz)))
                out.append(r)
            return out

        def w(p):
            t = sm(-.075, -.115, p.y - F.y + .02)
            return wmix((P + "Foot", 1 - t), (P + "ToeBase", t))
        b.loft(rings(0, .010, None), w, up, cap0=True, cap1=True)
        if b.q > .5:
            b.loft(rings(.008, 0.0, .018), w, sole, cap0=True, cap1=True)

    # ---------------------------------------------------------------- юбка / полы халата
    def skirt(self):
        sp, b = self.sp, self.b
        if not self.robe:
            return
        chap = bool(sp.chapan)
        col, tile = self.wear(sp.chapan or sp.dress, self.ADRAS)
        bot = .40 if chap else (.43 if self.child else .36)
        top = 1.03 if chap else 1.05
        folds = 7 if chap else 11
        seg = b.n(36, 12)
        z_rows = b.n(12, 5)
        w0, d0, c0 = self.torso_at(top)

        def pt(a, t, off=0.0):
            z = lerp(top, bot, t)
            wt, dt, ct = self.torso_at(max(z, .88))
            fl = sm(0, 1, t)
            wb, db = (.50, .37) if chap else (.56, .46)
            k = .86 if self.child else 1.0
            w = lerp(wt + .03, max(wt + .03, wb * k + self.bel), fl ** .8 if chap else t ** .75)
            d = lerp(dt + .03, max(dt + .03, db * k + self.bel * 1.4), fl ** .8 if chap else t ** .75)
            amp = (.010 if chap else .020) * t ** 1.2
            f = amp * math.sin(folds * a + 1.3 * math.sin(a)) + amp * .35 * math.sin((folds * 2 + 1) * a) + off
            x, y = se(a, w + 2 * f, d + 2 * f, 2.2)
            return Vector((x, y + lerp(ct, .012, t), z + (.012 * math.cos(folds * a) * t if not chap else 0)))

        def w(p):
            t = max(0.0, min(1.0, (top - p.z) / (top - bot)))
            lw = .72 * t ** 1.15
            sl = sm(-.13, .13, p.x)
            kn = sm(.55, .36, p.z) * .22
            return wmix(("Hips", 1 - lw), ("LeftUpLeg", lw * sl * (1 - kn)), ("LeftLeg", lw * sl * kn), ("RightUpLeg", lw * (1 - sl) * (1 - kn)), ("RightLeg", lw * (1 - sl) * kn))
        gap = .075 if chap else None                                       # запах халата: полы чуть расходятся книзу

        def ang(j, t):
            if not chap:
                return 2 * math.pi * j / seg
            g = gap * (.15 + t * 1.6)
            return lerp(g, 2 * math.pi - g, j / seg)
        cnt = seg + 1 if chap else seg
        rings = [[pt(ang(j, i / z_rows), i / z_rows) for j in range(cnt)] for i in range(z_rows + 1)]
        b.loft(rings, w, col, closed=not chap, tile=tile)
        # изнанка — тёмная подкладка (видна снизу и в разрезе)
        inner = [[pt(ang(j, t), t, -.008) for j in range(cnt)] for t in (.45, .75, 1.0)]
        b.loft(inner, w, b.key("Bordo" if chap else sp.dress), closed=not chap, flip=True)
        # кайма
        tk = b.key(sp.sash if chap else sp.dress_trim)
        b.loft([[pt(ang(j, t), t, o) for j in range(cnt)] for t, o in ((.945, .001), (.95, .005), (1.0, .005), (1.002, -.008))], w, tk, closed=not chap)
        if not chap:
            b.loft([[pt(ang(j, t), t, o) for j in range(cnt)] for t, o in ((.905, .001), (.908, .004), (.920, .004), (.923, .001))], w, tk)
        else:
            for sd in (1, -1):                                               # борта халата с тесьмой
                r = []
                for i in range(z_rows + 1):
                    t = i / z_rows
                    g = gap * (.15 + t * 1.6)
                    r.append([pt(sd * (g + da), t, o) for da, o in ((-.012, -.003), (-.008, .006), (.10, .006), (.106, .001))])
                b.loft(r, w, tk, closed=False, two=True)

    def robe_front(self):
        """Верх халата / кокетка платья: борт, ворот, пояс."""
        sp, b = self.sp, self.b
        if sp.chapan:
            tk = b.key(sp.sash)
            sh = b.key("CottonWhite" if False else "ClothWhite")
            zs = [1.03, 1.12, 1.21, 1.30, 1.37, 1.415]
            # белая рубаха в вырезе
            r = []
            for z in zs[2:]:
                h = .02 + .33 * sm(1.18, 1.42, z)
                r.append(self.ring(z, .0165, seg=b.n(8, 4), a0=-h, a1=h))
            b.loft(r, self.torso_w, sh, closed=False)
            for sd in (1, -1):
                r = []
                for z in zs:
                    h = .02 + .33 * sm(1.18, 1.42, z)
                    a = [self.ring(z, o, seg=1, a0=sd * x, a1=sd * (x + .001))[0] for x, o in ((h - .02, .015), (h, .024), (h + .15, .024), (h + .17, .014))]
                    r.append(a)
                b.loft(r, self.torso_w, tk, closed=False, two=True)
            # ворот сзади
            r = [[Vector((se(lerp(.9, 2 * math.pi - .9, j / b.n(12, 6)), wd, wd * .95)[0], se(lerp(.9, 2 * math.pi - .9, j / b.n(12, 6)), wd, wd * .95)[1] + .006, z))
                  for j in range(b.n(12, 6) + 1)] for z, wd in ((1.405, .175), (1.44, .152), (1.445, .140), (1.40, .13))]
            b.loft(r, [{"Spine1": .5, "Neck": .5}] * 4, tk, closed=False, two=True)
            self.belbog("ClothRed" if sp.sash != "ClothRed" else "Gold", .030)
        elif getattr(sp, "belt", None):
            self.belbog(sp.belt, .024)
        elif self.fem and sp.dress:
            tk = b.key(sp.dress_trim)
            # ворот с вышитой планкой до груди
            b.loft([self.ring(z, o, seg=b.n(18, 9)) for z, o in ((1.405, .006), (1.412, .010), (1.428, .009), (1.434, .002))], self.torso_w, tk)
            if b.q > .5:
                r = []
                for z in (1.41, 1.36, 1.31, 1.26, 1.215):
                    r.append([self.ring(z, o, seg=1, a0=a, a1=a + .001)[0] for a, o in ((-.13, .004), (-.115, .010), (.115, .010), (.13, .004))])
                b.loft(r, self.torso_w, tk, closed=False)
                for z in (1.375, 1.325, 1.275):
                    p = self.ring(z, .012, seg=1, a0=0, a1=.001)[0]
                    b.ellipsoid(p, (.007, .004, .007), self.torso_w(p), b.key("ClothRed" if sp.dress != "ClothRed" else "Turquoise"), 6, 4)

    def belbog(self, color, off):
        """Белбог: платок-пояс с узлом и концами. off — отступ от тела (поверх халата, рубахи или жилета)."""
        b = self.b
        sk_ = b.key(color)
        self.shell(.995, 1.058, off, sk_, rows=4, fold=lambda a: .003 * math.sin(9 * a), lip=True)
        w_, d_, cy = self.torso_at(1.02)
        y = cy - d_ / 2 - off - .004
        b.ellipsoid((.05, y, 1.026), (.026, .020, .022), "Hips", sk_, 8, 6)
        for x0, x1, ln in ((.045, .030, .20), (.060, .085, .16)):
            hw = {"Hips": .75, "LeftUpLeg": .25}
            b.loft([[Vector((lerp(x0, x1, t) + dx * (1 + t * .9), y - .004 - .022 * t + dy, 1.02 - ln * t)) for dx, dy in ((-.016, 0), (0, -.007), (.016, 0), (0, .005))] for t in (0, .35, .7, 1)],
                   ["Hips", "Hips", hw, hw], sk_, cap1=True)

    def vest(self):
        sp, b = self.sp, self.b
        if not sp.vest or self.robe:
            return
        key = b.key(sp.vest)
        a0 = .20
        rows = b.n(9, 4)
        seg = b.n(24, 10)
        r = []
        for i in range(rows + 1):
            z = lerp(.945, 1.405, i / rows)
            g = a0 + .42 * sm(1.20, 1.41, z) + .10 * sm(1.0, .945, z)
            o = .018 if z < 1.36 else .012
            ring = self.ring(z, o, seg=seg, a0=g, a1=2 * math.pi - g)
            edge0, edge1 = self.ring(z, .004, seg=1, a0=g - .02, a1=g)[0], self.ring(z, .004, seg=1, a0=2 * math.pi - g + .02, a1=2 * math.pi)[0]
            r.append([edge0] + ring + [edge1])
        r.insert(0, [p * 1 + Vector((0, 0, .003)) for p in ([r[0][0]] + self.ring(.945, .004, seg=seg, a0=a0 + .1, a1=2 * math.pi - a0 - .1) + [r[0][-1]])])
        b.loft(r, self.torso_w, key, closed=False)
        if b.q > .5:
            for sd in (1, -1):                                               # карманы
                p = [self.ring(z, .020, seg=3, a0=sd * .62, a1=sd * 1.0) for z in (1.03, 1.036, 1.052, 1.056)]
                b.loft(p, self.torso_w, b.key("Leather" if sp.vest == "VestBrown" else "CarPlastic"), closed=False, two=True)

    def apron(self):
        sp, b = self.sp, self.b
        if not sp.apron:
            return
        k = b.key(sp.apron)
        off = .030 if sp.vest and not self.robe else (.020 if not self.robe else .022)
        seg = b.n(26, 6)
        top = ((1.345, .52), (1.34, .55), (1.25, .62), (1.15, .78), (1.06, 1.05), (1.02, 1.15))
        if b.q > .5:                                                         # вырез плавной дугой, а не ступенями
            top = [(1.345, .52)] + [(z, .54 + .61 * sm(1.34, 1.02, z) ** 1.35) for z in [lerp(1.34, 1.02, i / 9) for i in range(10)]]
        r = [self.ring(z, off, seg=seg, a0=-h, a1=h) for z, h in top]
        b.loft(r, self.torso_w, k, closed=False)
        r = []
        for i in range(b.n(14, 4) + 1):
            t = i / b.n(14, 4)
            z = lerp(1.04, .56, t)
            w_, d_, cy = self.torso_at(max(z, .9))
            ex = (.06 + .10 * t) if self.robe else (.034 + .035 * t)
            r.append([Vector((se(a, w_ + 2 * ex, d_ + 2 * ex + (.05 * t if self.robe else 0), 2.3)[0] * .98,
                              se(a, w_ + 2 * ex, d_ + 2 * ex + (.05 * t if self.robe else 0), 2.3)[1] + cy - .006 + (.004 * math.sin(a * 9) + .007 * math.sin(a * 5.3 + 1.2)) * t ** 1.5, z)) for a in [lerp(-1.12, 1.12, j / seg) for j in range(seg + 1)]])

        def w(p):
            lw = .55 * sm(.98, .56, p.z)
            sl = sm(-.12, .12, p.x)
            return wmix(("Hips", 1 - lw), ("LeftUpLeg", lw * sl), ("RightUpLeg", lw * (1 - sl)))
        b.loft(r, w, k, closed=False, two=True)
        self.shell(1.012, 1.035, off + .004, k, rows=2)                         # завязка
        if b.q > .5:
            for sd in (1, -1):
                pts = [self.ring(z, off, seg=1, a0=sd * a, a1=sd * a + .001)[0] for z, a in ((1.335, .50), (1.38, .62), (1.415, .95))] + [Vector((sd * .05, .078, 1.445))]
                b.tube(pts, .008, [self.torso_w(p) for p in pts], k, seg=5, flat=.5)
            w_, d_, cy = self.torso_at(.92)
            ex = .06 if self.robe else .036                                      # карман
            rr = [[Vector((x, cy - d_ / 2 - ex - .008 - (0 if abs(x) < .08 else -.012), z)) for x in (-.085, -.08, 0, .08, .085)] for z in (.90, .895, .80, .795)]
            b.loft(rr, w, k, closed=False, two=True)

    def gear(self):
        sp, b = self.sp, self.b
        if sp.backpack:
            k = b.key(sp.backpack)
            b.box((0, .195, 1.20), (.28, .135, .38), "Spine1", k, n=3.2, taper=.86)
            b.box((0, .275, 1.13), (.21, .05, .17), "Spine1", k, n=3.2)
            b.box((0, .27, 1.345), (.12, .02, .03), "Spine1", b.key("Leather"), n=3)
            for sd in (1, -1):
                pts = [Vector((sd * .10, .125, 1.38)), Vector((sd * .115, .06, 1.432)), Vector((sd * .125, -.03, 1.428)), Vector((sd * .125, -.108, 1.37)), Vector((sd * .13, -.128, 1.28)),
                       Vector((sd * .145, -.118, 1.18)), Vector((sd * .19, -.03, 1.08)), Vector((sd * .13, .12, 1.05))]
                b.tube(pts, .018, [self.torso_w(p) for p in pts], b.key("Rubber"), seg=6, flat=.35)
        if sp.camera:
            c = Vector((.0, -.165, 1.20))
            b.box(c, (.105, .045, .066), "Spine1", b.key("Rubber"), n=4)
            b.tube([c + Vector((0, -.015, 0)), c + Vector((0, -.055, 0))], [.027, .025], "Spine1", b.key("CastIron"), seg=12)
            b.tube([c + Vector((0, -.053, 0)), c + Vector((0, -.057, 0))], [.020, .019], "Spine1", b.key("GlassDark"), seg=12)
            for sd in (1, -1):
                pts = [c + Vector((sd * .05, .01, .02)), Vector((sd * .085, -.140, 1.30)), Vector((sd * .085, -.095, 1.405)), Vector((sd * .06, .05, 1.448))]
                b.tube(pts, .007, [self.torso_w(p) for p in pts], b.key("Leather"), seg=5, flat=.5)
        if sp.bag:
            i0 = len(b.co)
            self.bag()
            h = Vector((-self.J["HandEnd"][0] + .004, self.J["HandEnd"][1], self.J["HandEnd"][2] + .015))
            for i in range(i0, len(b.co)):                                   # форма NoBag: ноша стягивается в точку внутри кулака
                b.shapes["NoBag"][i] = h - b.co[i]

    def bag(self):
        sp, b, J = self.sp, self.b, self.J
        P = "RightHand"
        he = Vector((-J["HandEnd"][0], J["HandEnd"][1], J["HandEnd"][2]))
        x, y = he.x - .012, he.y - .004
        hz = he.z - .012
        top, bot = hz - .09, hz - .36
        if self.child:
            bot = hz - .26
        if sp.bag == "plastic":
            c = b.key("ClothWhite")
            n = b.n(16, 8)
            rr = []
            for t, w, d in ((0, .03, .16), (.12, .055, .19), (.35, .095, .225), (.65, .118, .235), (.9, .105, .215), (1.0, .06, .16)):
                rr.append([Vector((x + se(2 * math.pi * j / n, w, d, 2.6)[0] * (1 + .06 * math.sin(5 * j + 9 * t)), y + se(2 * math.pi * j / n, w, d, 2.6)[1], lerp(top, bot, t))) for j in range(n)])
            b.loft(rr, [P] * 6, c, cap1=True)
            for dy in (-.045, .045):
                b.tube([(x, y + dy * 1.4, top + .004), (x, y + dy * .8, top + .06), (x, y, hz + .006)], [.012, .009, .010], P, c, seg=5, flat=.5)
            b.tube([(x, y - .03, top - .03), (x - .005, y - .045, top + .05), (x, y - .05, top + .10)], [.026, .028, .012], P, b.key("NonCrust"), seg=8)
            for dy, dz in ((.03, .02), (.055, .045)):
                b.tube([(x, y + dy, top - .02), (x + .005, y + dy + .01, top + dz + .03)], [.006, .012], P, b.key("LeafBright"), seg=5)
        elif sp.bag == "avoska":
            net = b.key("MelonNet")
            goods = (("Tomato", .036, (0, -.045, .05)), ("Tomato", .035, (.02, .045, .055)), ("AppleGreen", .036, (-.02, .01, .045)), ("Carrot", .032, (.012, -.04, .115)),
                     ("Onion" if "Onion" in L.PALETTE else "OchreWall", .036, (-.012, .045, .12)), ("Tomato", .034, (.0, .0, .165)))
            for k, r, p in goods:
                b.ellipsoid((x + p[0], y + p[1], bot + p[2]), (r, r, r * .92), P, b.key(k), 9, 6)
            m = b.n(9, 5)
            for j in range(m):
                a = 2 * math.pi * j / m
                b.tube([(x + math.cos(a) * r * .62, y + math.sin(a) * r, z) for z, r in ((bot + .002, .03), (bot + .05, .088), (bot + .12, .092), (bot + .19, .058), (top + .01, .022), (hz + .004, .010))],
                       .0028, P, net, seg=3, cap=False)
            for z, r in ((bot + .05, .089), (bot + .12, .093), (bot + .185, .060)):
                b.tube([(x + math.cos(2 * math.pi * j / 12) * r * .62, y + math.sin(2 * math.pi * j / 12) * r, z) for j in range(13)], .0026, P, net, seg=3, cap=False)
        else:
            wk, dk = b.key("Burlap"), b.key("Rope")
            n = b.n(18, 9)
            rr = []
            for i in range(9):
                t = i / 8
                rr.append([Vector((x + math.cos(2 * math.pi * j / n) * lerp(.085, .068, t) * (1 + .03 * (-1) ** (i + j)), y + math.sin(2 * math.pi * j / n) * lerp(.125, .10, t) * (1 + .03 * (-1) ** (i + j)), lerp(top - .06, bot + .06, t))) for j in range(n)])
            b.loft(rr, [P] * 9, wk, cap1=True)
            b.tube([(x + math.cos(2 * math.pi * j / 14) * .087, y + math.sin(2 * math.pi * j / 14) * .128, top - .058) for j in range(15)], .009, P, dk, seg=6, cap=False)
            b.tube([(x, y + math.cos(a) * .122, top - .058 + math.sin(a) * (hz - top + .062)) for a in [math.pi * i / 10 for i in range(11)]], .007, P, dk, seg=6)
            b.ellipsoid((x, y, top - .055), (.074, .112, .030), P, b.key("LeafDeep"), 10, 5)
            for k, r, p in (("Pomegranate", .036, (.01, .05, -.028)), ("Lemon" if "Lemon" in L.PALETTE else "Marigold", .030, (-.03, .01, -.030)), ("Pomegranate", .034, (.02, -.02, -.030)), ("NonCrust", .05, (-.015, -.07, -.030))):
                b.ellipsoid((x + p[0], y + p[1], top + p[2]), (r, r, r * (.92 if k != "NonCrust" else .45)), P, b.key(k), 9, 6)

    # ================================================================ голова
    C = Vector((0, 0.004, 1.603))

    def head_pt(self, u):
        """Единичный вектор -> поверхность головы (без черт)."""
        f = self.fem
        ax, ay, az = (.106, .118, .140) if f else (.110, .121, .143)
        if self.child:
            ax, ay, az = .112, .121, .136
        x, y, z = u.x * ax, u.y * ay, u.z * az
        low = sm(-.05, -.95, u.z)
        jaw = .30 if f else (.17 + .05 * (1 - self.sp.belly))
        if self.child:
            jaw = .22
        x *= 1 - jaw * low
        front = sm(.1, -.8, u.y)
        y *= 1 - .10 * low * (1 - front)                                      # затылок к шее уже
        y -= .012 * front * sm(-.45, -.85, u.z)                                # подбородок
        if u.y > 0:
            y *= 1.0 + .05 * sm(-.1, .5, u.z)
        z -= .011 * sm(.72, 1, u.z)
        x *= 1 + .035 * math.exp(-((u.z + .12) / .22) ** 2) * front * (1.2 if self.sp.belly > .5 else .8)   # скулы и щёки
        return self.C + Vector((x, y, z))

    def head(self):
        b, sp = self.b, self.sp
        sk = b.key(sp.skin)
        seg, rows = b.n(26, 10), b.n(18, 8)
        eye_x, eye_z = .0445, 1.612

        def warp(a):                                                        # гуще спереди
            return a - .35 * math.sin(a)
        rings = []
        for i in range(1, rows):
            ph = math.pi * i / rows
            r = []
            for j in range(seg):
                a = warp(2 * math.pi * j / seg)
                u = Vector((math.sin(ph) * math.sin(a), -math.sin(ph) * math.cos(a), math.cos(ph)))
                p = self.head_pt(u)
                if u.y < 0:                                                   # глазницы, переносица
                    for sd in (1, -1):
                        g = math.exp(-(((p.x - sd * eye_x) / .024) ** 2 + ((p.z - eye_z) / .019) ** 2))
                        p.y += .010 * g
                    p.y -= .004 * math.exp(-((p.z - 1.640) / .010) ** 2) * sm(.075, .05, abs(p.x))
                r.append(p)
            rings.append(r)
        hw = {"Head": 1.0}
        top, bot = self.head_pt(Vector((0, 0, 1))), self.head_pt(Vector((0, 0, -1)))
        ids = b.loft(rings, [hw] * len(rings), sk, cap0=top, cap1=bot)
        # поверхность для посадки черт
        vs = [p for r in rings for p in r] + [top, bot]
        nr = len(rings)
        fs = []
        for i in range(nr - 1):
            for j in range(seg):
                fs.append((i * seg + j, i * seg + (j + 1) % seg, (i + 1) * seg + (j + 1) % seg, (i + 1) * seg + j))
        for j in range(seg):
            fs.append((j, (j + 1) % seg, nr * seg))
            fs.append(((nr - 1) * seg + j, (nr - 1) * seg + (j + 1) % seg, nr * seg + 1))
        self.bvh = BVHTree.FromPolygons(vs, fs)
        for i, r in enumerate(ids):                                          # мимика кожи: щёки, челюсть
            for j, vi in enumerate(r):
                p = b.co[vi]
                if p.y > 0:
                    continue
                ch = math.exp(-(((abs(p.x) - .052) / .022) ** 2 + ((p.z - 1.562) / .020) ** 2))
                b.shape("Smile", vi, Vector((math.copysign(.004, p.x) * ch, -.006 * ch, .006 * ch)))
                jw = sm(1.535, 1.49, p.z) * sm(.02, -.05, p.y)
                b.shape("Talk", vi, Vector((0, .003 * jw, -.010 * jw)))
                b.shape("Surprise", vi, Vector((0, .003 * jw, -.008 * jw)))
        if b.q < .5:
            self.flat_face()
        else:
            self.features(eye_x, eye_z)
        for sd in (1, -1):                                                   # уши
            if sp.scarf:
                break
            rot = Matrix.Rotation(sd * math.radians(-18), 3, "Z") @ Matrix.Rotation(math.radians(-10), 3, "X")
            b.ellipsoid((sd * .1125, .012, 1.598), (.011, .021, .031), hw, sk, 9, 6, rot=rot,
                        fn=lambda u, p: Vector((p.x * (1 - .5 * math.exp(-((u.y) ** 2 + u.z ** 2) * 3)), p.y * (1 + .15 * u.z), p.z)))

    def front(self, x, z, off=0.0):
        h = self.bvh.ray_cast(Vector((x, -1, z)), Vector((0, 1, 0)))
        if h[0] is None:
            return Vector((x, -.05, z)), Vector((0, -1, 0))
        n = h[1] if h[1].y < 0 else -h[1]
        return h[0] + n * off, n

    def flat_face(self):
        b, sp = self.b, self.sp
        for sd in (1, -1):
            p, _ = self.front(sd * .043, 1.612, .002)
            b.ellipsoid(p, (.014, .005, .012), "Head", b.key("EyeDark"), 6, 4)
            p, _ = self.front(sd * .043, 1.645, .001)
            b.ellipsoid(p, (.022, .004, .005), "Head", b.key(self.brow_key()), 6, 4)
        p, _ = self.front(0, 1.578, .004)
        b.ellipsoid(p, (.015, .018, .024), "Head", b.key(sp.skin), 6, 4)
        p, _ = self.front(0, 1.532, .0)
        b.ellipsoid(p, (.022, .003, .005), "Head", b.key("Lip"), 6, 4)

    def brow_key(self):
        sp = self.sp
        return sp.hair if sp.hair != "HairGrey" or sp.beard == "HairGrey" else "HairGrey"

    def features(self, ex, ez):
        b, sp = self.b, self.sp
        sk = b.key(sp.skin)
        H = {"Head": 1.0}
        old = sp.hair == "HairGrey" or sp.name.startswith(("Granny", "Opa", "Elder"))
        # --- глаза
        R = Vector((.0212, .0140, .0182)) if not (self.fem or self.child) else Vector((.0220, .0140, .0198))
        if self.child:
            R *= 1.08
        white, iris, pupil = b.key("EyeWhite"), b.key("IrisBrown"), b.key("EyeDark")
        lash = b.key(sp.hair if sp.hair != "HairGrey" else "SkinShadow")
        for sd in (1, -1):
            p, _ = self.front(sd * ex, ez)
            c = p + Vector((0, .0062, 0))
            tw = Matrix.Rotation(sd * math.radians(13), 3, "Z")               # глаз смотрит вперёд, оболочка огибает лицо
            v0 = len(b.co)
            b.ellipsoid(c, R, H, white, 18, 12, rot=tw)
            for vi in range(v0, len(b.co)):
                q_ = tw.transposed() @ (b.co[vi] - c)
                b.tint[vi] = (.75 * sm(.60, .95, abs(q_.x) / R.x), .55 * sm(.15, .60, q_.z / R.z) + .25 * sm(-.35, -.7, q_.z / R.z), 0)
            fc = c + Vector((-sd * .0008, 0, -.0004))

            def on(x, z, k):                                                  # точка на глазном яблоке
                yy = 1 - (x / R.x) ** 2 - (z / R.z) ** 2
                return fc + tw @ Vector((x, -R.y * k * math.sqrt(max(0.0, yy)), z))
            nj = 24
            for rad, key, k, fs_, dark in ((.0118, iris, 1.035, (1.0, .86, .55), (.85, .25, .0)), (.0058, pupil, 1.06, (1.0, .5), (0, 0))):
                flat_ = [(rad * f * math.sin(a), rad * f * math.cos(a), k + .010 * (1 - f)) for f in fs_ for a in [2 * math.pi * j / nj for j in range(nj)]] + [(0, 0, k + .012)]
                rr = [[on(*flat_[i * nj + j]) for j in range(nj)] for i in range(len(fs_))]
                v0 = len(b.co)
                b.loft(rr, [H] * len(fs_), key, cap1=on(*flat_[-1]))
                for i_, (x_, z_, k_) in enumerate(flat_):
                    ring_ = min(i_ // nj, len(dark) - 1)
                    # ободок радужки темнее, волокна — чередованием, верх в тени века
                    b.tint[v0 + i_] = (0, .35 * sm(.0, .011, z_), min(1, dark[ring_] + (.30 * (i_ % 2) if 0 < i_ // nj < 3 else 0)))
                    for nm, (dx, dz) in GAZE.items():
                        b.shape(nm, v0 + i_, on(x_ + dx, z_ + dz, k_) - on(x_, z_, k_))
            v0 = len(b.co)
            b.ellipsoid(on(.0042, .0050, 1.10), (.0024, .0009, .0024), H, b.key("Glint"), 8, 5)
            for vi in range(v0, len(b.co)):
                for nm, (dx, dz) in GAZE.items():
                    b.shape(nm, vi, (on(.0042 + dx, .0050 + dz, 1.10) - on(.0042, .0050, 1.10)) * .55)    # блик отстаёт: он от света, а не от зрачка
            # --- веки: сетка на оболочке чуть больше яблока; Blink опускает нижний ряд
            m = 13
            K = 1.13
            rest = math.radians(24 if not old else 15)
            low = math.radians(-34)

            def lid(j, t, edge, up=True):
                az = lerp(-math.pi / 2, math.pi / 2, j / (m - 1))
                arch = math.cos(az) ** .7                                     # к уголкам глаз веко сходится
                e = edge * arch + math.radians(-4 * sd * math.sin(az)) if up else edge * arch
                el = lerp(e, math.radians(88 if up else -88), t)
                return c + tw @ Vector((R.x * K * math.cos(el) * math.sin(az), -R.y * K * math.cos(el) * math.cos(az), R.z * K * math.sin(el)))
            ts = (0.0, .10, .35, .68, 1.0)
            rr = [[lid(j, t, rest) for j in range(m)] for t in ts]
            ids = b.loft(rr, [H] * len(ts), lambda i, j: lash if i == 0 else sk, closed=False)
            for i, t in enumerate(ts):
                for j in range(m):
                    b.shape("Blink", ids[i][j], lid(j, t, low) - rr[i][j])
                    b.shape("Smile", ids[i][j], (lid(j, t, math.radians(12)) - rr[i][j]))
                    b.shape("Angry", ids[i][j], (lid(j, t, math.radians(10)) - rr[i][j]))
                    b.shape("Surprise", ids[i][j], (lid(j, t, math.radians(40)) - rr[i][j]))
                    b.shape("Sad", ids[i][j], (lid(j, t, math.radians(14)) - rr[i][j]))
                    b.shape("LookU", ids[i][j], (lid(j, t, rest + math.radians(9)) - rr[i][j]))         # веко идёт за взглядом
                    b.shape("LookD", ids[i][j], (lid(j, t, rest - math.radians(17)) - rr[i][j]))
                    b.shape("BrowUp", ids[i][j], (lid(j, t, rest + math.radians(5)) - rr[i][j]))
            rr = [[lid(j, t, math.radians(-36), up=False) for j in range(m)] for t in (0, .35, 1)]
            ids = b.loft(rr, [H] * 3, sk, closed=False)
            for i, t in enumerate((0, .35, 1)):
                for j in range(m):
                    b.shape("Smile", ids[i][j], lid(j, t, math.radians(-26), up=False) - rr[i][j])
            if self.fem:                                                     # ресницы
                for j in (8, 10, 11) if sd > 0 else (4, 2, 1):
                    a = rr0 = lid(j, 0, rest)
                    d = (a - c)
                    q_ = b.tube([a, a + Vector((d.x * .32, -.004, .0065))], [.0016, .0004], H, lash, seg=3)
                    base = len(b.co) - (2 * b.n(3, 4) + 2)
                    dv = lid(j, 0, low) - rr0
                    for vi in range(base, len(b.co)):
                        b.shape("Blink", vi, dv + Vector((0, 0, -.008 if vi >= base + b.n(3, 4) else 0)))
            # --- бровь
            bk = b.key(self.brow_key())
            th = .0062 if not self.fem else .0038
            if old and not self.fem:
                th = .0075
            pts, rad, tt = [], [], (0, .22, .5, .78, 1.0)
            for t in tt:
                x = lerp(.017, .070, t)
                z = ez + .0345 + .0065 * math.sin(math.pi * min(1, t * 1.15)) - .005 * t * t + (.002 if self.fem else 0)
                q_, n_ = self.front(sd * x, z, .0025)
                pts.append(q_)
                rad.append(th * (.75 if t == 0 else (1.0 if t < .6 else (.75 if t < .9 else .25))))
            v0 = len(b.co)
            b.tube(pts, rad, H, bk, seg=6, flat=.55)
            for vi in range(v0, len(b.co)):
                p_ = b.co[vi]
                t = max(0, min(1, (abs(p_.x) - .017) / .053))
                b.shape("Angry", vi, Vector((-sd * .003 * (1 - t), -.001, -.0095 * (1 - t) ** 1.2 + .003 * t)))
                b.shape("Surprise", vi, Vector((0, 0, .0095)))
                b.shape("Sad", vi, Vector((0, 0, .0070 * (1 - t) - .004 * t)))
                b.shape("Smile", vi, Vector((0, 0, .0025)))
                b.shape("BrowUp", vi, Vector((0, 0, .0062 + .0018 * math.sin(math.pi * t))))
        # --- нос
        pn, _ = self.front(0, 1.586)
        big = 1.12 if (old or sp.belly > .7) and not self.fem else (1.0 if not self.fem else .84)
        if self.child:
            big = .74

        def nose(u, p):
            t = (u.z + 1) / 2                                                 # 0 низ .. 1 переносица
            return Vector((p.x * lerp(1.12, .42, t ** .8), p.y * lerp(1.12, .45, t) - .004 * (1 - t), p.z))
        b.ellipsoid(pn + Vector((0, .0005, .004)), (.0165 * big, .0235 * big, .034 * (1 if not self.child else .8)), H, sk, 12, 8, fn=nose)
        for sd in (1, -1):
            b.ellipsoid(pn + Vector((sd * .0135 * big, -.006 * big, -.0205)), (.0085 * big, .0105 * big, .0080 * big), H, sk, 8, 6)
        # --- рот
        self.mouth(H)

    def mouth(self, H):
        b, sp = self.b, self.sp
        lip = b.key("LipRose" if self.fem else "Lip")
        dark, teeth = b.key("Velvet"), b.key("Porcelain")
        m = 11
        hw = .0245 if not self.child else .020
        zc = 1.530 if not self.child else 1.536
        up, lo = (.0060, .0074) if not self.fem else (.0066, .0084)
        rows = []
        for j in range(m):
            t = lerp(-1, 1, j / (m - 1))
            e = max(0.0, 1 - t * t) ** .62
            cup = .0016 * math.exp(-(t / .16) ** 2)
            x = hw * t
            z0 = zc + .0012 * t * t
            col = []
            for z, off in ((z0 + up * e - cup, .0005), (z0 + up * e * .45, .0030 + .0022 * e), (z0 + .0004, .0016), (z0 + .0002, .0003), (z0 - .0002, .0003), (z0 - .0004, .0016),
                           (z0 - lo * e * .5, .0030 + .0028 * e), (z0 - lo * e, .0005)):
                col.append(self.front(x, z, off)[0])
            rows.append((t, e, col))
        rings = [[rows[j][2][i] for j in range(m)] for i in range(8)]
        ids = b.loft(rings, [H] * 8, lambda i, j: (teeth if i == 2 else dark) if 2 <= i <= 4 else lip, closed=False)
        # лента смотрит вперёд
        f0 = b.faces[-(7 * (m - 1))]
        n = (b.co[f0[0][1]] - b.co[f0[0][0]]).cross(b.co[f0[0][2]] - b.co[f0[0][0]])
        if n.y > 0:
            k = len(b.faces) - 7 * (m - 1)
            b.faces[k:] = [(f[0][::-1], f[1], None) for f in b.faces[k:]]
        for i in range(8):
            for j in range(m):
                t, e, _ = rows[j]
                vi = ids[i][j]
                lowr = 0 if i < 3 else (.42 if i == 3 else 1.0)
                b.shape("Talk", vi, Vector((-.0022 * t, .0012 * lowr, -.0115 * e * lowr + .0010 * (i < 3))))
                b.shape("Round", vi, Vector((-.0100 * t, -.0045 * (1 - .5 * abs(t)), -.0062 * e * lowr + .0014 * e * (i < 3))))
                b.shape("Surprise", vi, Vector((-.0070 * t, .001 * lowr, -.0125 * e * lowr + .0025 * e * (i < 3))))
                b.shape("Smile", vi, Vector((.0080 * t, .0030 * abs(t) - .001, .0095 * abs(t) ** 1.6 - .0018 * (1 - abs(t)) - .0036 * e * lowr)))
                b.shape("Sad", vi, Vector((-.001 * t, 0, -.0070 * abs(t) ** 1.5 + .0022 * (1 - abs(t)))))
                b.shape("Angry", vi, Vector((-.0035 * t, 0, -.0035 * abs(t) ** 1.5 + .0012 * e * (1 if i >= 5 else -1))))

    # ---------------------------------------------------------------- волосы, борода, головные уборы
    def hair_shell(self, key, line, thick, crown=1.0, tuft=0.0, rows=9, lim=None):
        """Волосы: оболочка от макушки до линии роста line(a) (высота z). a: 0 — лоб, ±pi — затылок."""
        b = self.b
        seg, rows = b.n(28, 10), b.n(rows, 4)
        rings = []
        C = self.C
        for i in range(rows + 1):
            t = i / rows
            r = []
            for j in range(seg):
                a = 2 * math.pi * j / seg
                aa = a if a <= math.pi else a - 2 * math.pi
                zl = line(aa)
                # полярный угол до линии роста
                lo, hi = 0.0, math.pi
                for _ in range(14):
                    m = (lo + hi) / 2
                    if self.head_pt(Vector((math.sin(m) * math.sin(a), -math.sin(m) * math.cos(a), math.cos(m)))).z > zl:
                        lo = m
                    else:
                        hi = m
                ph = max(.02, lo * t)
                u = Vector((math.sin(ph) * math.sin(a), -math.sin(ph) * math.cos(a), math.cos(ph)))
                p = self.head_pt(u)
                th = thick(aa, t) if callable(thick) else thick
                th *= 1 - sm(.80, 1.0, t) * .85
                th += tuft * math.sin(9 * a + 3 * t) * sm(.1, .5, t) * (1 - sm(.9, 1, t))
                r.append(p + (p - C).normalized() * th)
            rings.append(r)
        return b.loft(rings, [{"Head": 1.0}] * len(rings), key, cap0=rings[0][0] * .5 + rings[0][seg // 2] * .5)

    def hair(self):
        sp, b = self.sp, self.b
        k = b.key(sp.hair)
        H = {"Head": 1.0}
        covered = sp.hat != "none"

        def line(aa):
            q_ = abs(aa)
            z = lerp(1.692, 1.672, sm(0, .7, q_))
            z = lerp(z, 1.590, sm(1.10, 1.32, q_))                             # виски
            z = lerp(z, 1.640, sm(1.45, 1.62, q_))                             # над ухом
            return lerp(z, 1.535, sm(1.75, 2.3, q_))
        if sp.scarf:
            if self.fem and b.q > .5:                                        # прядь надо лбом под платком
                self.hair_shell(k, lambda aa: lerp(1.684, 1.60, sm(.3, 1.3, abs(aa))), .004, rows=5)
            return
        if sp.hair_style == "bald":
            # венчик волос по бокам и сзади
            seg = b.n(22, 9)
            r = []
            for t, th in ((0, .002), (.2, .008), (.8, .008), (1, .001)):
                row = []
                for j in range(seg + 1):
                    a = lerp(1.12, 2 * math.pi - 1.12, j / seg)
                    aa = a if a <= math.pi else a - 2 * math.pi
                    z = lerp(1.650, line(aa), t)
                    for m_ in range(1):
                        lo, hi = 0.0, math.pi
                        for _ in range(14):
                            m = (lo + hi) / 2
                            if self.head_pt(Vector((math.sin(m) * math.sin(a), -math.sin(m) * math.cos(a), math.cos(m)))).z > z:
                                lo = m
                            else:
                                hi = m
                    p = self.head_pt(Vector((math.sin(lo) * math.sin(a), -math.sin(lo) * math.cos(a), math.cos(lo))))
                    row.append(p + (p - self.C).normalized() * th)
                r.append(row)
            b.loft(r, [H] * 4, k, closed=False)
            return
        long_ = sp.hair_style == "long"
        if long_ and self.fem:
            ln = lambda aa: lerp(lerp(1.704, 1.665, sm(0, .8, abs(aa))), 1.555, sm(.95, 1.5, abs(aa)))
            self.hair_shell(k, ln, lambda aa, t: .012 + .004 * math.cos(aa * 2) - .010 * math.exp(-(aa / .09) ** 2) * sm(.1, .5, t), tuft=.0016)
            braids = sp.braids or sp.name in ("Girl", "YoungWoman", "BuyerF")
            if braids:                                                       # узбекские косы
                n_ = sp.braids or (2 if sp.name != "YoungWoman" else 4)
                for i in range(n_):
                    sx = lerp(-1, 1, i / (n_ - 1))
                    ln_ = (.46 if sp.braids else .34) if not self.child else .30
                    pts, rad, ws = [], [], []
                    beads = b.n(11, 6)
                    for j in range(beads * 2 + 1):
                        t = j / (beads * 2)
                        y = lerp(.105, .125, sm(0, .3, t)) + (.02 if t > .3 else 0) * sm(.3, .6, t)
                        pts.append((sx * lerp(.066, .092, t), y, 1.545 - ln_ * t))
                        rad.append((.0165 if j % 2 else .0125) * lerp(1.0, .62, t))
                        ws.append(wmix(("Head", 1 - sm(.12, .55, t)), ("Spine1", sm(.12, .55, t))))
                    b.tube(pts, rad, ws, k, seg=7)
                    e = pts[-1]
                    b.tube([(e[0], e[1], e[2] + .012), (e[0], e[1], e[2] - .004)], [.0125, .0125], ws[-1], b.key("ClothRed" if sp.dress != "ClothRed" else "Gold"), seg=7)
                    b.tube([(e[0], e[1], e[2]), (e[0], e[1], e[2] - .03)], [.008, .013], ws[-1], k, seg=6)
            else:
                self.back_hair(k, 1.36)
            return
        if long_:                                                            # длинные мужские — хвост
            self.hair_shell(k, line, lambda aa, t: .013 + .006 * math.exp(-(aa / .7) ** 2) * (1 - t), tuft=.002)
            b.ellipsoid((0, .148, 1.650), (.032, .034, .032), H, k, 9, 6)
            return
        vol = .009 if covered else .014
        self.hair_shell(k, line, lambda aa, t: vol * (1.0 - .35 * sm(1.0, 1.5, abs(aa))) + (0 if covered else .013 * math.exp(-(aa / .75) ** 2) * sm(.25, .75, t) + .004 * math.sin(3 * aa + 1)),
                        tuft=0 if covered else .0022)

    def back_hair(self, k, zb):
        b = self.b
        r, ws = [], []
        n = b.n(12, 6)
        for t, w_, d_, y in ((0, .19, .07, .070), (.3, .20, .075, .082), (.65, .19, .065, .092), (1, .13, .04, .094)):
            z = lerp(1.60, zb, t)
            r.append([Vector((se(2 * math.pi * j / n, w_, d_, 2.4)[0], y + se(2 * math.pi * j / n, w_, d_, 2.4)[1], z)) for j in range(n)])
            ws.append(wmix(("Head", 1 - .6 * sm(.3, 1, t)), ("Spine1", .6 * sm(.3, 1, t))))
        b.loft(r, ws, k, cap0=True, cap1=True)

    def beard(self):
        sp, b = self.sp, self.b
        H = {"Head": 1.0}
        if sp.beard:
            k = b.key(sp.beard)
            old = sp.beard == "HairGrey"
            ln = .056 if old else .022
            seg, rows = b.n(18, 9), b.n(6, 4)
            r = []
            for i in range(rows + 1):
                t = i / rows
                row = []
                for j in range(seg + 1):
                    a = lerp(-1.36, 1.36, j / seg)
                    q_ = abs(a) / 1.36
                    zt = lerp(1.519, 1.585, sm(.30, .95, q_)) - .000
                    zb = lerp(1.478, 1.535, sm(.35, 1.0, q_))
                    z = lerp(zt, zb, t)
                    lo, hi = 0.0, math.pi
                    for _ in range(14):
                        m = (lo + hi) / 2
                        if self.head_pt(Vector((math.sin(m) * math.sin(a), -math.sin(m) * math.cos(a), math.cos(m)))).z > z:
                            lo = m
                        else:
                            hi = m
                    p = self.head_pt(Vector((math.sin(lo) * math.sin(a), -math.sin(lo) * math.cos(a), math.cos(lo))))
                    c_ = math.exp(-(a / .92) ** 2)
                    th = (.003 + .014 * math.sin(math.pi * min(1, t * .9 + .08)) * (1 - .55 * q_)) * (1 if old else .75)
                    d = (p - self.C)
                    d.z *= .3
                    p = p + d.normalized() * th
                    p.z -= ln * c_ * t ** 1.4
                    p.y -= .010 * c_ * t * (1 if old else .4)
                    p.x *= 1 - .10 * t * c_
                    p += Vector((0, 0, .0022 * math.sin(11 * a) * t))
                    row.append(p)
                r.append(row)
            r.append([lerp_v(p, Vector((0, -.045, p.z + .02)), .45) for p in r[-1]])
            ids = b.loft(r, [H] * len(r), k, closed=False)
            for i, rr in enumerate(ids):
                for vi in rr:
                    b.shape("Talk", vi, Vector((0, .002, -.009 * sm(.05, .0, abs(b.co[vi].x) - .02))))
                    b.shape("Surprise", vi, Vector((0, .002, -.008 * sm(.05, .0, abs(b.co[vi].x) - .02))))
        if sp.mustache or sp.beard:
            k = b.key(sp.beard or sp.hair)
            for sd in (1, -1):
                pts, rad = [], []
                for t, r_ in ((0, .0058), (.3, .0082), (.65, .0066), (1.0, .0018)):
                    p, _ = self.front(sd * lerp(.002, .037 if not sp.beard else .034, t), 1.5455 - .012 * t ** 1.7, .0035)
                    pts.append(p)
                    rad.append(r_ * (1.0 if b.q > .5 else 1.1))
                v0 = len(b.co)
                b.tube(pts, rad, H, k, seg=7, flat=.75)
                for vi in range(v0, len(b.co)):
                    t = min(1, abs(b.co[vi].x) / .036)
                    b.shape("Smile", vi, Vector((sd * .005 * t, .001 * t, .0062 * t)))

    def glasses(self):
        sp, b = self.sp, self.b
        if not sp.glasses or b.q < .5:
            return
        k = b.key("EyeDark" if sp.hair != "HairGrey" else "Leather")
        for sd in (1, -1):
            c, _ = self.front(sd * .043, 1.610)
            c = Vector((sd * .0435, c.y - .0165, 1.608))
            pts = [c + Vector((se(a, .050, .042, 2.7)[0], .010 * (abs(c.x + se(a, .050, .042, 2.7)[0]) - .02) / .05, se(a, .050, .042, 2.7)[1])) for a in [2 * math.pi * j / 18 for j in range(19)]]
            b.tube(pts, .0024, "Head", k, seg=5, cap=False)
            e = c + Vector((sd * .025, .010, .008))
            b.tube([e, Vector((sd * .101, -.045, 1.617)), Vector((sd * .117, .020, 1.612))], .0024, "Head", k, seg=5)
        c, _ = self.front(0, 1.614)
        b.tube([Vector((-.0195, c.y - .013, 1.612)), Vector((0, c.y - .0165, 1.616)), Vector((.0195, c.y - .013, 1.612))], .0024, "Head", k, seg=5)

    def scarf(self):
        """Румол: оболочка с полюсом «вперёд» — край огибает лицо; низ ложится на шею, сзади треугольный конец."""
        sp, b = self.sp, self.b
        if not sp.scarf:
            return
        k = b.key(sp.scarf)
        seg, rows = b.n(30, 12), b.n(11, 5)
        r = []
        C = self.C + Vector((0, .006, .004))
        for i in range(rows + 1):
            t = i / rows
            row = []
            for j in range(seg):
                a = 2 * math.pi * j / seg                                       # 0 — макушка, pi — подбородок
                ph = lerp(math.radians(56 if math.cos(a) > 0 else 60), math.pi - .02, t)
                u = Vector((math.sin(ph) * math.sin(a), -math.cos(ph), math.sin(ph) * math.cos(a)))
                off = .016 + .006 * sm(0, .15, t) + .003 * math.sin(7 * a + 5 * t) * sm(.1, .4, t) - .014 * sm(.06, 0, t)
                p = C + (self.head_pt(u) - self.C) * 1.0
                p += (p - C).normalized() * off
                dn = sm(-.35, -.95, math.cos(a)) * sm(0, .5, t)
                p.z -= .045 * dn * math.sin(math.pi * min(1, t * 1.2))
                row.append(p)
            r.append(row)
        hw = {"Head": 1.0}
        b.loft(r, lambda p: wmix(("Head", 1 - .6 * sm(1.50, 1.44, p.z)), ("Neck", .6 * sm(1.50, 1.44, p.z))), k, cap1=True)
        tk = b.key("Gold" if sp.scarf != "ClothYellow" else "ClothRed")                    # кромка у лица
        edge = r[1]
        b.tube([edge[j % seg] * .35 + r[0][j % seg] * .65 + Vector((0, -.002, 0)) for j in range(seg + 1)], .0042, hw, tk if b.q > .5 else k, seg=5, cap=False)
        # обмотка шеи
        n = b.n(20, 9)
        rr = []
        for z, w_, d_, y in ((1.485, .150, .165, .012), (1.468, .178, .188, .010), (1.445, .196, .196, .008), (1.420, .205, .196, .006), (1.405, .180, .170, .006)):
            rr.append([Vector((se(2 * math.pi * j / n, w_, d_)[0], y + se(2 * math.pi * j / n, w_, d_)[1], z + .006 * math.sin(3 * 2 * math.pi * j / n + z * 90))) for j in range(n)])
        b.loft(rr, [{"Head": .4, "Neck": .6}, {"Neck": 1}, {"Neck": .7, "Spine1": .3}, {"Neck": .4, "Spine1": .6}, {"Spine1": 1}], k)
        # конец на спине
        rr, ws = [], []
        m = b.n(10, 5)
        for i in range(9):
            t = i / 8
            hw_ = lerp(.062, .128, sm(0, .30, t)) if t < .3 else lerp(.128, .012, ((t - .3) / .7) ** 1.1)
            z = lerp(1.485, 1.17, t)
            y = lerp(.105, .138, sm(0, .35, t))
            rr.append([Vector((lerp(-hw_, hw_, j / m), y + .012 * math.cos(math.pi * 3 * j / m) * (1 - t) - .035 * (abs(j / m - .5) * 2) ** 2 * (1 - t), z)) for j in range(m + 1)])
            ws.append(wmix(("Head", 1 - sm(0, .3, t)), ("Spine1", sm(0, .3, t))))
        b.loft(rr, ws, k, closed=False, two=True)

    def hat(self):
        sp, b = self.sp, self.b
        H = {"Head": 1.0}
        n = b.n(28, 12)

        def ring(z, w_, d_, pw=2.2, y=.008, tilt=0.0, rot=0.0, fn=None):
            out = []
            for j in range(n):
                a = 2 * math.pi * j / n
                x_, y_ = se(a + rot, w_, d_, pw)
                out.append(Vector((x_, y + y_, z + tilt * y_ + (fn(a) if fn else 0))))
            return out
        if sp.hat == "cap":
            k = b.key(sp.hat_color)
            t = -.10
            b.loft([ring(1.684, .232, .252, tilt=t), ring(1.686, .250, .272, tilt=t), ring(1.712, .254, .276, tilt=t), ring(1.745, .246, .264, tilt=t), ring(1.775, .212, .226, tilt=t),
                    ring(1.795, .150, .160, tilt=t), ring(1.803, .07, .075, tilt=t)], [H] * 7, k, cap1=True)
            b.ellipsoid((0, .008, 1.806), (.009, .009, .005), H, k, 6, 4)
            m = b.n(14, 7)
            top, bot = [], []
            for i in range(4):
                s_ = i / 3
                row = []
                for j in range(m + 1):
                    a = lerp(-1.02, 1.02, j / m)
                    ln = .078 * math.cos(a / 1.02 * math.pi / 2) ** .7
                    x_, y_ = se(a, .250, .272, 2.2)
                    row.append(Vector((x_ * (1 - .06 * s_), y_ + .008 - ln * s_, 1.690 + t * y_ * .9 - .018 * s_ - .030 * (a / 1.02) ** 2 * s_)))
                top.append(row)
            b.loft(top, [H] * 4, k, closed=False)
            b.loft([[p - Vector((0, 0, .006)) for p in r] for r in top], [H] * 4, b.key("CarPlastic"), closed=False, flip=True)
            b.loft([top[-1], [p - Vector((0, 0, .006)) for p in top[-1]]], [H] * 2, k, closed=False, two=True)
            # ориентация козырька: верх смотрит вверх, низ — вниз
            self.fix_visor(3 * m)
        elif sp.hat == "doppi":
            k = b.key(sp.hat_color, "Doppi")
            z = 1.690
            b.loft([ring(z - .004, .236, .254, 2.2, tilt=-.05), ring(z, .250, .270, 2.2, tilt=-.05), ring(z + .040, .246, .264, 2.6, tilt=-.05), ring(z + .072, .226, .240, 3.2, tilt=-.05),
                    ring(z + .094, .168, .178, 3.0, tilt=-.05, fn=lambda a: .006 * math.cos(4 * a)), ring(z + .103, .08, .085, 2.4, tilt=-.05, fn=lambda a: .005 * math.cos(4 * a))],
                   [H] * 6, k, cap1=True, tile=(.30, .30))
            b.loft([ring(z - .006, .250, .270, tilt=-.05), ring(z - .004, .256, .276, tilt=-.05), ring(z + .012, .256, .276, tilt=-.05), ring(z + .014, .248, .268, tilt=-.05)], [H] * 4, b.key("DoppiBlack"))
        elif sp.hat == "panama":
            k = b.key(sp.hat_color)
            wv = lambda a: .010 * math.cos(2 * a) + .004 * math.sin(3 * a)
            b.loft([ring(1.684, .232, .252), ring(1.688, .252, .272), ring(1.730, .250, .268), ring(1.775, .228, .240), ring(1.795, .180, .190), ring(1.790, .10, .115)], [H] * 6, k, cap1=True)
            b.loft([ring(1.692, .246, .266), ring(1.690, .33, .36, fn=wv), ring(1.680, .420, .450, fn=wv), ring(1.676, .420, .450, fn=wv), ring(1.684, .33, .36, fn=wv), ring(1.686, .24, .26)], [H] * 6, k)
            b.loft([ring(1.696, .250, .270), ring(1.698, .257, .277), ring(1.722, .256, .276), ring(1.724, .248, .268)], [H] * 4, b.key("ClothBlue"))

    def fix_visor(self, per):
        b = self.b
        for start, up in ((len(b.faces) - 2 * (per // 3) - 2 * per, True), (len(b.faces) - 2 * (per // 3) - per, False)):
            for i in range(start, start + per):
                f = b.faces[i]
                p = [b.co[v] for v in f[0]]
                n = (p[1] - p[0]).cross(p[2] - p[0])
                if (n.z > 0) != up:
                    b.faces[i] = (f[0][::-1], f[1], f[2])

    def all(self):
        self.torso()
        self.legs()
        for s in (1, -1):
            self.arm(s)
        self.skirt()
        self.robe_front()
        self.vest()
        self.apron()
        self.gear()
        self.head()
        self.hair()
        self.beard()
        self.glasses()
        self.scarf()
        self.hat()
        return self.b


def lerp_v(a, b, t):
    return a + (b - a) * t


def build(col, spec, q, J, maps, name):
    s = spec.height / 1.75
    fig = Figure(spec, q, J, maps)
    body = fig.all()
    if q >= .3:
        body.paint_skin(spec, fig.fem, fig.child)
    return body.build(col, name, s)
