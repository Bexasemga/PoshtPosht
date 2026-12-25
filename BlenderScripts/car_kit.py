"""Детальные легковые машины: хэтч, седан, микровэн — один параметрический конструктор.

Силуэты узнаваемо «ташкентские» (маленький высокий городской хэтчбек, трёхобъёмный седан, микровэн-«буханка»),
но без марок, эмблем и названий моделей: на решётке — пустой круглый значок, номера выдуманные (текст номера
ставит Unity). Имена в игре: «Шаҳар» (хэтч), «Ипак» (седан), «Карвон» (микровэн).

Координаты — Unity (x вправо, y вверх, +z вперёд), pivot на земле в середине между осями. Руль слева.
Каждая машина — набор частей (pivot в шарнире), как ишак в generate_transport:
  body      кузов снаружи + внутренние стенки дверей и потолок (видно и снаружи, и из салона)
  glass     все стёкла (Unity подменяет материал на прозрачный)
  cabin     дешёвый салон-силуэт для 3-го лица (в 1-м лице прячется)
  interior  подробный салон для 1-го лица (только LOD0)
  wheel_FL/FR/BL/BR, steer, wiper_L/R, plush (плюшевый ишак на зеркале)
  lamp_head/lamp_tail/lamp_blinkL/lamp_blinkR/lamp_rev — стёкла фар (Unity включает эмиссию)
  needle_speed/rpm/fuel/temp, dials (шкалы, подсветка), tell_L/R/beam/brake, odo, radio
Параметры для Unity (оси, шкалы, коллайдеры, места) пишутся в SM_<Name>.rig.json рядом с FBX.
"""
import json
import math
from types import SimpleNamespace as NS

from mathutils import Vector

UPV = Vector((0, 1, 0))


# ===================================================================== утилиты
def cr(tab, z):
    """Сглаженная (Catmull-Rom) табличная функция; tab — [(z, v)] в любом порядке."""
    p = sorted(tab)
    if z <= p[0][0]:
        return p[0][1]
    if z >= p[-1][0]:
        return p[-1][1]
    for i in range(len(p) - 1):
        z0, v0 = p[i]
        z1, v1 = p[i + 1]
        if z0 <= z <= z1:
            t = (z - z0) / (z1 - z0)
            vm = p[i - 1][1] if i > 0 else v0 - (v1 - v0)
            vp = p[i + 2][1] if i + 2 < len(p) else v1 + (v1 - v0)
            # монотонная обрезка: без «перелётов» между узлами
            m0 = (v1 - vm) / 2
            m1 = (vp - v0) / 2
            if (v1 - v0) * m0 <= 0:
                m0 = 0.0
            if (v1 - v0) * m1 <= 0:
                m1 = 0.0
            t2, t3 = t * t, t * t * t
            v = (2 * t3 - 3 * t2 + 1) * v0 + (t3 - 2 * t2 + t) * m0 + (-2 * t3 + 3 * t2) * v1 + (t3 - t2) * m1
            lo, hi = min(v0, v1), max(v0, v1)
            return min(hi, max(lo, v))
    return p[-1][1]


def V(*a):
    return Vector(a[0]) if len(a) == 1 else Vector(a)


def basis(n, up=UPV):
    """Ортонормированный (u вправо, v вверх) в плоскости с нормалью n."""
    n = Vector(n).normalized()
    u = up.cross(n)
    if u.length < 1e-5:
        u = Vector((1, 0, 0))
    u.normalize()
    v = n.cross(u).normalized()
    return u, v, n


def quad(d, pts, key, out=None):
    return d.face([Vector(p) for p in pts], d.k(key), out=None if out is None else Vector(out))


def disc(d, c, n, r, key, segs=12, th=0.006):
    c, n = Vector(c), Vector(n).normalized()
    d.tb(c - n * th / 2, c + n * th / 2, r, segs, key)


def revolve(d, c, axis, prof, segs, keys, cap_out=None):
    """Тело вращения вокруг оси axis через c. prof — [(смещение по оси, радиус)]; keys — ключ на каждый пояс."""
    c, a = Vector(c), Vector(axis).normalized()
    u, v, _ = basis(a, Vector((0, 1, 0)) if abs(a.y) < 0.9 else Vector((1, 0, 0)))
    rings = []
    for off, r in prof:
        rings.append([c + a * off + (u * math.cos(2 * math.pi * i / segs) + v * math.sin(2 * math.pi * i / segs)) * r
                      for i in range(segs)])
    for k in range(len(rings) - 1):
        key = keys[min(k, len(keys) - 1)]
        for i in range(segs):
            j = (i + 1) % segs
            q = [rings[k][i], rings[k][j], rings[k + 1][j], rings[k + 1][i]]
            mid = sum(q, Vector()) / 4
            ax = c + a * a.dot(mid - c)
            out = mid - ax
            if out.length < 1e-6:
                out = a * (1 if k == len(rings) - 2 else -1)
            quad(d, q, key, out)
    if cap_out is not None:
        off, r = prof[-1]
        quad(d, rings[-1], cap_out, a)
    return rings


def extrude_x(d, prof, x0, x1, key, key_side=None):
    """Контур в боковой проекции [(z, y)], выдавленный по x от x0 до x1."""
    ks = key_side or key
    n = len(prof)
    area = sum(prof[i][0] * prof[(i + 1) % n][1] - prof[(i + 1) % n][0] * prof[i][1] for i in range(n))
    quad(d, [(x1, y, z) for z, y in prof], key, (1, 0, 0))
    quad(d, [(x0, y, z) for z, y in prof], key, (-1, 0, 0))
    for i in range(n):
        j = (i + 1) % n
        dz, dy = prof[j][0] - prof[i][0], prof[j][1] - prof[i][1]
        nz, ny = (dy, -dz) if area > 0 else (-dy, dz)
        quad(d, [(x0, prof[i][1], prof[i][0]), (x1, prof[i][1], prof[i][0]), (x1, prof[j][1], prof[j][0]),
                 (x0, prof[j][1], prof[j][0])], ks, (0, ny, nz))


def flip_check(faces, ref_face, expect):
    if ref_face is None:
        return
    ref_face.normal_update()
    import posht_lib as L
    if ref_face.normal.dot(Vector(L.U(*expect))) < 0:
        for f in faces:
            if f is not None:
                f.normal_flip()


def loft(d, rings, keyf, closed, ref_j, expect):
    """Поверхность через сечения. keyf(j) — ключ палитры для пояса j. ref_j/expect — пояс-эталон для ориентации."""
    faces, ref = [], None
    m = len(rings[0])
    nj = m if closed else m - 1
    for i in range(len(rings) - 1):
        a, b = rings[i], rings[i + 1]
        for j in range(nj):
            jj = (j + 1) % m
            f = d.face([a[j], a[jj], b[jj], b[j]], d.k(keyf(j)))
            faces.append(f)
            if j == ref_j and i == (len(rings) - 1) // 2:
                ref = f
    flip_check(faces, ref, expect)
    return faces


# ===================================================================== спецификации
def _spec_hatch():
    s = NS(name="Hatch", title="Шаҳар", paint="Turquoise", seat_key="CapGrey", seat_ins="Denim",
           zf=1.75, zr=-1.76, r=0.27, tw=0.155, wx=0.645, wz=1.17,
           top=[(1.75, 0.56), (1.70, 0.70), (1.58, 0.79), (1.35, 0.86), (1.12, 0.90), (0.98, 0.92),
                (0.0, 0.94), (-1.0, 0.96), (-1.58, 0.97), (-1.68, 0.96), (-1.76, 0.93)],
           bot=[(1.75, 0.27), (1.55, 0.22), (0.0, 0.2), (-1.5, 0.22), (-1.76, 0.30)],
           halfw=[(1.75, 0.62), (1.66, 0.70), (1.45, 0.735), (0.5, 0.745), (-1.45, 0.74), (-1.68, 0.72), (-1.76, 0.68)],
           crown=0.06, cowl=0.98, rear=-1.58,
           rf=0.12, rr=-1.28, roof=[(0.12, 1.445), (-0.55, 1.485), (-1.28, 1.43)], wr=0.6,
           opens=[((0.84, 0.06), (-0.02, -0.02)), ((-0.10, -0.10), (-0.80, -0.80)), ((-0.88, -0.88), (-1.40, -1.16))],
           seams=[0.80, -0.06, -0.84], doors=[(0.80, -0.06), (-0.06, -0.84)], handles=[-0.02 - 0.16, -0.84 - 0.14],
           head="round", grille="small", tail="tall",
           floor=0.32, cushion=0.55, seat_z=-0.18, eye=(-0.36, 1.16, -0.26), seat_x=0.36,
           steer=(-0.36, 0.93, 0.38), steer_axis=(0.0, 0.48, -0.88), steer_r=0.175,
           cluster=(-0.36, 1.0, 0.60), dash_rear=0.52, rear_seat_z=-0.98, shelf=True,
           speed_max=160, rpm_max=7, crank=True, trim="TrimGrey")
    return s


def _spec_sedan():
    s = NS(name="Sedan", title="Ипак", paint="Silver", seat_key="Bordo", seat_ins="Velvet",
           zf=2.20, zr=-2.28, r=0.31, tw=0.185, wx=0.74, wz=1.31,
           top=[(2.20, 0.70), (2.13, 0.79), (1.98, 0.84), (1.62, 0.89), (1.25, 0.93), (1.10, 0.95),
                (0.0, 0.99), (-1.0, 1.03), (-1.50, 1.07), (-1.9, 1.09), (-2.14, 1.075),
                (-2.23, 1.03), (-2.28, 0.95)],
           bot=[(2.20, 0.30), (2.0, 0.23), (0.0, 0.21), (-2.0, 0.25), (-2.28, 0.33)],
           halfw=[(2.20, 0.76), (2.12, 0.82), (1.88, 0.855), (1.0, 0.865), (-1.6, 0.865), (-2.05, 0.84),
                  (-2.22, 0.79), (-2.28, 0.74)],
           crown=0.05, cowl=1.10, rear=-1.55, roof_crown=0.06,
           rf=0.12, rr=-0.92, roof=[(0.12, 1.43), (-0.15, 1.50), (-0.45, 1.515), (-0.92, 1.44)], wr=0.63,
           opens=[((1.0, 0.06), (-0.08, -0.08)), ((-0.18, -0.18), (-1.12, -0.80))],
           seams=[0.93, -0.13, -0.95], doors=[(0.93, -0.13), (-0.13, -0.95)], handles=[-0.13 - 0.16, -0.95 - 0.14],
           head="swept", grille="split", tail="wide",
           floor=0.30, cushion=0.53, seat_z=-0.10, eye=(-0.40, 1.15, -0.20), seat_x=0.40,
           steer=(-0.40, 0.90, 0.44), steer_axis=(0.0, 0.42, -0.91), steer_r=0.185,
           cluster=(-0.40, 1.01, 0.68), dash_rear=0.60, rear_seat_z=-0.84, shelf=True,
           speed_max=220, rpm_max=8, crank=False, trim="TrimBeige")
    return s


def _spec_van():
    """Микровэн: форма и салон — в car_van.py; здесь размеры, которые нужны Unity и общим деталям (приборы, дворники, зеркало)."""
    s = NS(name="Minivan", title="Карвон", paint="CarPaint", seat_key="TrimBeige", seat_ins="CapGrey",
           zf=1.72, zr=-1.72, r=0.27, tw=0.17, wx=0.6, wz=1.06,
           top=[(1.72, 1.0), (1.60, 1.02), (0.0, 1.02), (-1.66, 1.02), (-1.72, 1.0)],
           bot=[(1.72, 0.40), (1.6, 0.37), (0.0, 0.36), (-1.6, 0.37), (-1.72, 0.40)],
           halfw=[(1.72, 0.64), (1.66, 0.69), (-1.66, 0.69), (-1.72, 0.65)],
           crown=0.015, cowl=1.60, rear=-1.70,
           rf=1.27, rr=-1.62, roof=[(1.27, 1.80), (1.0, 1.862), (0.0, 1.89), (-1.62, 1.86)], wr=0.61,
           opens=[], seams=[], doors=[], handles=[], head="van2", grille="van", tail="van2",
           floor=0.47, cushion=0.68, seat_z=0.42, eye=(-0.33, 1.50, 0.42), seat_x=0.33,
           steer=(-0.33, 1.10, 1.12), steer_axis=(0.0, 0.5, -0.866), steer_r=0.175,
           cluster=(-0.33, 1.15, 1.36), dash_rear=1.245, rear_seat_z=-0.50, shelf=False,
           speed_max=140, rpm_max=7, crank=True, trim="TrimBeige")
    return s


SPECS = {s.name: s for s in (_spec_hatch(), _spec_sedan(), _spec_van())}


# ===================================================================== сечения кузова
def w_at(s, z):
    return cr(s.halfw, z)


def top_at(s, z):
    return cr(s.top, z)


def bot_at(s, z):
    return cr(s.bot, z)


def arch_y(s, z):
    ra = s.r + 0.065
    best = None
    for zw in (s.wz, -s.wz):
        dz = z - zw
        if abs(dz) < ra:
            y = s.r + math.sqrt(ra * ra - dz * dz)
            best = y if best is None else max(best, y)
    return best


def side_pts(s, z, lod):
    """Правая сторона сечения снизу вверх: [(x, y)] от центра низа до пояса s4."""
    w, yt, yb = w_at(s, z), top_at(s, z), bot_at(s, z)
    ya = arch_y(s, z)
    yw = max(yb + 0.02, ya if ya is not None else 0.0)
    xi = s.wx - s.tw / 2 - 0.045
    h = yt - yb
    pts = [(0.0, yb), (xi, yb), (xi, yw), (w * 0.95, yw)]
    side = [(w, yw + 0.06), (w, yb + 0.5 * h), (w * 0.985, yt - 0.11), (w * 0.93, yt - 0.015)]
    if lod > 0:
        side = [side[1], side[3]]
    last = yw
    for x, y in side:
        y = max(y, last + 0.012)
        pts.append((x, y))
        last = y
    return pts


def ring(s, z, lod, closed):
    R = side_pts(s, z, lod)
    yt = top_at(s, z)
    w = w_at(s, z)
    if closed:
        R = R + ([(w * 0.6, yt + s.crown * 0.75)] if lod == 0 else []) + [(0.0, yt + s.crown)]
        Lf = [(-x, y) for x, y in reversed(R[1:-1])]
        pts = R + Lf
    else:
        Lf = [(-x, y) for x, y in reversed(R[1:])]
        pts = Lf + R
    return [Vector((x, y, z)) for x, y in pts]


def zs_between(s, z0, z1, lod):
    """z от z0 (перед) к z1 (зад), гуще у арок."""
    step = (0.18, 0.4)[lod]
    fine = (0.07, 0.14)[lod]
    out = [z0]
    z = z0
    while z - 1e-6 > z1:
        near = arch_y(s, z - fine / 2) is not None or arch_y(s, z - fine) is not None
        z -= fine if near else step
        if z > z1 + 0.02:
            out.append(z)
    out.append(z1)
    return out


def body_keys(s, closed, lod):
    """Ключ палитры по поясу сечения: днище и арки — тёмные."""
    nR = len(side_pts(s, 0.0, lod))
    if closed:
        nside = nR + (2 if lod == 0 else 1)  # + s5 + верх
        m = 2 * nside - 2  # число точек кольца

        def kf(j):
            # пояса: 0 (центр->xi низ), 1 (xi стенка), 2 (потолок арки) и зеркальные
            if j in (0, 1, 2) or j in (m - 1, m - 2, m - 3):
                return "CarPlastic"
            return s.paint
        return kf
    # открытое: L (nR-1 точек, зеркально без центра) + R (nR точек)
    nl = nR - 1

    def kf2(j):
        if nl - 3 <= j <= nl + 2:
            return "CarPlastic"
        return s.paint
    return kf2


# ===================================================================== кузов
def build_body(d, s, lod):
    segs = [(s.zf, s.cowl, True), (s.cowl, s.rear, False), (s.rear, s.zr, True)]
    for z0, z1, closed in segs:
        zs = zs_between(s, z0, z1, lod)
        rings = [ring(s, z, lod, closed) for z in zs]
        kf = body_keys(s, closed, lod)
        if closed:
            top_j = len(side_pts(s, 0.0, lod)) + (1 if lod == 0 else 0) - 1
            loft(d, rings, kf, True, top_j, (0, 1, 0))
            quad(d, rings[0], s.paint, (0, 0, 1))
            quad(d, rings[-1], s.paint, (0, 0, -1))
        else:
            nl = len(side_pts(s, 0.0, lod)) - 1
            loft(d, rings, kf, False, nl, (0, -1, 0))
            # внутренние стенки дверей (видны из салона и сквозь стекло) + торец-«подоконник»
            for sx in (-1, 1):
                inner = []
                for z in zs:
                    sp = side_pts(s, z, lod)[3:]
                    inner.append([Vector((sx * (x - 0.05), y, z)) for x, y in sp])
                    outer_top = Vector((sx * sp[-1][0], sp[-1][1], z))
                    inner[-1].append(outer_top)
                for i in range(len(inner) - 1):
                    a, b = inner[i], inner[i + 1]
                    for j in range(len(a) - 1):
                        key = (s.trim if j >= 1 else "CarPlastic") if j < len(a) - 2 else s.paint
                        out = (-sx, 0, 0) if j < len(a) - 2 else (0, 1, 0)
                        quad(d, [a[j], a[j + 1], b[j + 1], b[j]], key, out)
    if lod == 0:
        # чёрная окантовка арок
        for zw in (s.wz, -s.wz):
            ra = s.r + 0.065
            n = 10
            for sx in (-1, 1):
                prev = None
                for i in range(n + 1):
                    t = math.pi * i / n
                    z = zw + ra * math.cos(t)
                    y = s.r + ra * math.sin(t)
                    x = sx * (w_at(s, z) * 0.95 + 0.012)
                    p = Vector((x, max(y, bot_at(s, z) + 0.02), z))
                    if prev is not None:
                        d.beam(prev, p, 0.035, 0.03, "CarPlastic")
                    prev = p


def belt_pt(s, z, sx):
    sp = side_pts(s, z, 0)[-1]
    return Vector((sx * sp[0], sp[1], z))


def roof_y(s, z):
    return cr(s.roof, z)


def top_pt(s, z, sx):
    return Vector((sx * s.wr, roof_y(s, z), z))


def build_greenhouse(d, s, lod):
    """Стойки (снаружи краска, внутри обивка) + крыша с потолком. Проёмы окон — пустые (там стекло)."""
    # граница по поясу и по крыше: cowl -> проёмы -> rear
    edges = [(s.cowl, s.rf)]
    for (bf, tf), (br, tr) in s.opens:
        edges += [(bf, tf), (br, tr)]
    edges.append((s.rear, s.rr))
    th = 0.035
    for sx in (-1, 1):
        for k in range(0, len(edges), 2):  # стойки: пары (edges[k] -> edges[k+1])
            (b0, t0), (b1, t1) = edges[k], edges[k + 1]
            p = [belt_pt(s, b0, sx), top_pt(s, t0, sx), top_pt(s, t1, sx), belt_pt(s, b1, sx)]
            quad(d, p, s.paint, (sx, 0.35, 0))
            pi = [q + Vector((-sx * th, 0, 0)) for q in p]
            quad(d, pi, "Headliner", (-sx, -0.2, 0))
            for a, b in ((0, 1), (2, 3)):  # торцы к проёмам
                quad(d, [p[a], p[b], pi[b], pi[a]], "CarPlastic",
                     ((p[a] + p[b]) / 2 - (p[0] + p[2]) / 2))
    # крыша: решётка поперёк (5 точек) x вдоль
    nz = (6, 3)[lod]
    xs = [-1, -0.5, 0, 0.5, 1]
    grid = []
    for i in range(nz + 1):
        z = s.rf + (s.rr - s.rf) * i / nz
        y0 = roof_y(s, z)
        grid.append([Vector((x * (s.wr + 0.012), y0 + getattr(s, "roof_crown", 0.03) * (1 - x * x), z)) for x in xs])
    for i in range(nz):
        for j in range(len(xs) - 1):
            a, b = grid[i], grid[i + 1]
            quad(d, [a[j], a[j + 1], b[j + 1], b[j]], s.paint, (0, 1, 0))
            quad(d, [q - Vector((0, 0.04, 0)) for q in (a[j], a[j + 1], b[j + 1], b[j])], "Headliner", (0, -1, 0))
    for j in (0, len(xs) - 1):  # бока крыши (водосток)
        sx = -1 if j == 0 else 1
        for i in range(nz):
            a, b = grid[i][j], grid[i + 1][j]
            quad(d, [a, b, b - Vector((0, 0.045, 0)), a - Vector((0, 0.045, 0))], s.paint, (sx, 0, 0))
    for i, out in ((0, (0, 0, 1)), (nz, (0, 0, -1))):
        row = grid[i]
        for j in range(len(xs) - 1):
            quad(d, [row[j], row[j + 1], row[j + 1] - Vector((0, 0.045, 0)), row[j] - Vector((0, 0.045, 0))], s.paint, out)


def build_glass(d, s):
    # лобовое: две половины с выгибом вперёд
    def wind(zb, zt, fwd):
        bl, br = belt_pt(s, zb, -1), belt_pt(s, zb, 1)
        tl, tr = top_pt(s, zt, -1), top_pt(s, zt, 1)
        bc = Vector((0, top_at(s, zb) + s.crown * 0.6, zb + 0.0))
        tc = Vector((0, roof_y(s, zt) + 0.02, zt))
        bc.z += fwd * 0.02
        tc.z += fwd * 0.015
        d.card([bl, bc, tc, tl], "GlassDark")
        d.card([bc, br, tr, tc], "GlassDark")
    wind(s.cowl, s.rf, 1)
    wind(s.rear, s.rr, -1)
    for (bf, tf), (br, tr) in s.opens:
        for sx in (-1, 1):
            off = Vector((-sx * 0.017, 0, 0))
            p = [belt_pt(s, bf, sx), top_pt(s, tf, sx), top_pt(s, tr, sx), belt_pt(s, br, sx)]
            d.card([q + off for q in p], "GlassDark")


def side_surface(s, z, y, sx):
    """Точка на боковине (для швов/ручек): x по профилю сечения."""
    pts = side_pts(s, z, 0)[3:]
    for (x0, y0), (x1, y1) in zip(pts, pts[1:]):
        if y0 <= y <= y1:
            t = (y - y0) / max(1e-5, y1 - y0)
            return Vector((sx * (x0 + (x1 - x0) * t), y, z))
    x, yy = pts[-1] if y > pts[-1][1] else pts[0]
    return Vector((sx * x, y, z))


def build_details(d, s, lod):
    paint = s.paint
    zf, zr = s.zf, s.zr
    yb_f, yt_f = bot_at(s, zf), top_at(s, zf)
    yb_r, yt_r = bot_at(s, zr), top_at(s, zr)
    wf, wrr = w_at(s, zf), w_at(s, zr)
    # бамперы: тёмная нижняя губа, молдинг
    d.bx((0, yb_f + 0.07, zf + 0.012), (wf * 1.7, 0.1, 0.03), "CarPlastic")
    d.bx((0, yb_r + 0.07, zr - 0.012), (wrr * 1.7, 0.1, 0.03), "CarPlastic")
    # решётка и пустой круглый значок (без марки)
    if s.grille == "small":  # хэтч: овальная решётка-«улыбка» с хромовой планкой + широкий низ в бампере
        g = Vector((0, yt_f - 0.075, zf - 0.005))
        d.sp(g, 0.1, "CarPlastic", 12, 6, sc=(2.3, 0.5, 0.35))
        d.sp(g + Vector((0, 0.005, 0.02)), 0.1, "Silver", 12, 6, sc=(2.15, 0.1, 0.3))
        disc(d, g + Vector((0, 0.005, 0.05)), (0, 0, 1), 0.032, "Silver", 12)
        d.sp((0, yb_f + 0.15, zf - 0.005), 0.1, "CarPlastic", 12, 6, sc=(3.4, 0.55, 0.35))
        for sx in (-1, 1):  # противотуманки
            disc(d, (sx * 0.5, yb_f + 0.15, zf + 0.0), (0, 0, 1), 0.04, "LensClear", 10, th=0.02)
    elif s.grille == "split":  # седан: узкая верхняя решётка + толстая хромовая планка со значком, большой нижний «рот»
        yg = yt_f - 0.075
        d.bx((0, yg, zf + 0.0), (0.82, 0.13, 0.04), "CarPlastic")
        d.bx((0, yg + 0.005, zf + 0.022), (0.86, 0.05, 0.02), "Silver")
        d.bx((0, yg + 0.005, zf + 0.034), (0.14, 0.06, 0.012), "Silver")                 # пустой значок-«бабочка»
        d.bx((0, yb_f + 0.18, zf + 0.0), (1.04, 0.22, 0.04), "CarPlastic")
        d.bx((0, yb_f + 0.255, zf + 0.0), (0.84, 0.012, 0.045), "Silver")
        for k in range(3 if lod == 0 else 0):
            d.bx((0, yb_f + 0.13 + k * 0.035, zf + 0.022), (0.94, 0.01, 0.01), "CastIron")
        for sx in (-1, 1):  # противотуманки в углах бампера
            d.bx((sx * 0.62, yb_f + 0.15, zf - 0.03), (0.16, 0.1, 0.04), "CarPlastic")
            disc(d, (sx * 0.62, yb_f + 0.15, zf - 0.005), (0, 0, 1), 0.04, "LensClear", 10, th=0.02)
        # хромовая полоса на крышке багажника
        d.bx((0, yb_r + 0.47, zr - 0.02), (0.9, 0.035, 0.02), "Silver")
    else:  # van
        d.bx((0, 0.80, zf + 0.012), (0.55, 0.16, 0.02), "CarPlastic")
        for k in range(4 if lod == 0 else 0):
            d.bx((0, 0.75 + k * 0.035, zf + 0.024), (0.53, 0.01, 0.01), "Silver")
        disc(d, (0, 0.80, zf + 0.03), (0, 0, 1), 0.03, "Silver", 10)
    # номерные рамки (текст — Unity)
    for z, y, n in ((zf + 0.026, yb_f + 0.12 if s.grille != "van" else 0.55, 1), (zr - 0.02, yb_r + 0.33, -1)):
        d.bx((0, y, z), (0.56, 0.14, 0.012), "CarPlastic")
        d.bx((0, y, z + n * 0.008), (0.52, 0.112, 0.006), "Cream")
        if lod == 0:
            d.bx((-0.26 + 0.1, y, z + n * 0.012), (0.006, 0.1, 0.004), "DoppiBlack")       # разделитель кода региона
            for k, key in enumerate(("Cobalt", "Cream", "ClothGreen")):                    # флажок справа
                d.bx((0.215, y + 0.03 - k * 0.014, z + n * 0.012), (0.04, 0.012, 0.004), key)
    if lod == 0:
        # швы дверей
        for zz in s.seams:
            for sx in (-1, 1):
                pts = side_pts(s, zz, 0)[3:]
                prev = None
                for x, y in pts:
                    p = Vector((sx * (x + 0.004), y, zz))
                    if prev is not None:
                        d.beam(prev, p, 0.008, 0.008, "CastIron")
                    prev = p
        # ручки дверей
        for zz in s.handles:
            for sx in (-1, 1):
                y = top_at(s, zz) - 0.085
                p = side_surface(s, zz, y, sx) + Vector((sx * 0.012, 0, 0))
                d.bx(p, (0.022, 0.03, 0.13), "CarPlastic" if s.paint != "Silver" else "Silver")
        # зеркала
        zm = s.cowl - (0.14 if s.name != "Minivan" else 0.08)
        for sx in (-1, 1):
            base = belt_pt(s, zm, sx) + Vector((0, 0.03, 0))
            hp = base + Vector((sx * 0.13, 0.06, -0.02))
            d.beam(base, hp, 0.03, 0.03, "CarPlastic")
            d.sp(hp, 0.06, paint, 8, 5, sc=(1.05, 0.8, 0.55))
            d.card([hp + Vector((sx * -0.05, -0.04, -0.034)), hp + Vector((sx * 0.055, -0.04, -0.034)),
                    hp + Vector((sx * 0.055, 0.04, -0.034)), hp + Vector((sx * -0.05, 0.04, -0.034))], "Silver")
        # молдинги на дверях
        for sx in (-1, 1):
            z0, z1 = s.seams[0], s.seams[-1]
            p0 = side_surface(s, z0 - 0.03, bot_at(s, 0) + 0.28, sx) + Vector((sx * 0.01, 0, 0))
            p1 = side_surface(s, z1 + 0.03, bot_at(s, 0) + 0.28, sx) + Vector((sx * 0.01, 0, 0))
            d.beam(p0, p1, 0.02, 0.035, "CarPlastic")
        # антенна
        d.tb((0.3, roof_y(s, s.rr + 0.15) + 0.03, s.rr + 0.15), (0.3, roof_y(s, s.rr + 0.15) + 0.26, s.rr + 0.05), 0.004, 3,
             "CarPlastic")
        # выхлоп
        d.tb((-0.45, yb_r + 0.02, zr + 0.25), (-0.45, yb_r + 0.02, zr - 0.04), 0.025, 6, "CastIron")
    # подсветка/корпуса фар (тёмные «чаши») в теле
    for part, p, nrm, size in lamp_list(s):
        if part in ("lamp_head", "lamp_tail"):
            c = Vector(p) - Vector(nrm) * 0.012
            if s.head == "round" and part == "lamp_head":
                disc(d, c, nrm, size[0] * 1.15, "Silver", (14, 8)[lod], th=0.02)
                d.sp(c - Vector(nrm) * 0.11, size[0] * 1.25, s.paint, (12, 8)[lod], (6, 4)[lod], sc=(1.0, 0.85, 0.9))  # выпуклая «бровь» фары
            else:
                u, v, n = basis(nrm)
                d.obox(c, [u * (size[0] / 2 + 0.03), v * (size[1] / 2 + 0.03), n * 0.012], "CarPlastic")
                if s.head == "swept" and part == "lamp_head":
                    sx = 1 if p[0] > 0 else -1
                    q = Vector(p) + Vector((sx * 0.22, 0.08, -0.2)) - Vector(nrm) * 0.012
                    u2, v2, n2 = basis(Vector((sx * 0.9, 0.3, 0.3)).normalized())
                    d.obox(q, [u2 * 0.2, v2 * 0.08, n2 * 0.012], "CarPlastic")


def lamp_list(s):
    """[(часть, центр, нормаль, (ширина, высота))] — по паре слева/справа."""
    out = []
    if s.name == "Minivan":  # стёкла строит car_van.lamps, здесь — центры для pivot и света фар
        for sx in (-1, 1):
            b = "lamp_blinkL" if sx < 0 else "lamp_blinkR"
            out += [("lamp_head", (sx * .425, .838, 1.68), (0, 0, 1), (.11, .11)), (b, (sx * .553, .835, 1.66), (0, 0, 1), (.07, .11)),
                    ("lamp_tail", (sx * .65, .90, -1.70), (0, 0, -1), (.08, .2)), ("lamp_rev", (sx * .65, .69, -1.70), (0, 0, -1), (.08, .06))]
        return out
    zf, zr = s.zf, s.zr
    for sx in (-1, 1):
        if s.head == "round":
            out.append(("lamp_head", (sx * 0.47, 0.765, 1.63), (sx * 0.28, 0.45, 0.85), (0.15, 0.15)))
            out.append((f"lamp_blink{'L' if sx < 0 else 'R'}", (sx * 0.60, 0.55, 1.715), (sx * 0.35, 0.0, 0.94), (0.1, 0.04)))
        elif s.head == "swept":
            out.append(("lamp_head", (sx * 0.52, 0.66, 2.215), (sx * 0.35, 0.2, 0.92), (0.40, 0.17)))
            out.append((f"lamp_blink{'L' if sx < 0 else 'R'}", (sx * 0.77, 0.73, 1.98), (sx * 0.85, 0.15, 0.5), (0.09, 0.05)))
        else:
            out.append(("lamp_head", (sx * 0.46, 0.84, zf + 0.03), (0, 0, 1), (0.22, 0.13)))
            out.append((f"lamp_blink{'L' if sx < 0 else 'R'}", (sx * 0.46, 0.72, zf + 0.025), (0, 0, 1), (0.16, 0.05)))
        if s.tail == "tall":
            out.append(("lamp_tail", (sx * 0.6, 0.83, zr - 0.008), (sx * 0.12, 0, -0.99), (0.11, 0.30)))
            out.append((f"lamp_blink{'L' if sx < 0 else 'R'}", (sx * 0.6, 0.62, zr - 0.008), (sx * 0.12, 0, -0.99), (0.09, 0.07)))
            out.append(("lamp_rev", (sx * 0.6, 0.535, zr - 0.008), (sx * 0.12, 0, -0.99), (0.09, 0.05)))
        elif s.tail == "wide":
            out.append(("lamp_tail", (sx * 0.6, 0.87, zr - 0.012), (sx * 0.35, 0, -0.94), (0.34, 0.15)))
            out.append((f"lamp_blink{'L' if sx < 0 else 'R'}", (sx * 0.58, 0.785, zr - 0.012), (sx * 0.2, 0, -0.98), (0.26, 0.04)))
            out.append(("lamp_rev", (sx * 0.38, 0.80, zr - 0.012), (0, 0, -1), (0.1, 0.05)))
        else:
            out.append(("lamp_tail", (sx * 0.53, 0.88, zr - 0.012), (0, 0, -1), (0.13, 0.2)))
            out.append((f"lamp_blink{'L' if sx < 0 else 'R'}", (sx * 0.53, 0.74, zr - 0.012), (0, 0, -1), (0.13, 0.07)))
            out.append(("lamp_rev", (sx * 0.53, 0.66, zr - 0.012), (0, 0, -1), (0.13, 0.06)))
    return out


LAMP_KEY = {"lamp_head": "LensClear", "lamp_tail": "LensRed", "lamp_blinkL": "LensAmber", "lamp_blinkR": "LensAmber",
            "lamp_rev": "LensClear"}


def build_lamps(d, s, part, lod):
    for pt, p, nrm, size in lamp_list(s):
        if pt != part:
            continue
        if s.head == "round" and pt == "lamp_head":
            disc(d, p, nrm, size[0], LAMP_KEY[pt], (14, 8)[lod], th=0.025)
        else:
            u, v, n = basis(nrm)
            d.obox(Vector(p), [u * size[0] / 2, v * size[1] / 2, n * 0.01], LAMP_KEY[pt])
            if s.head == "swept" and pt == "lamp_head":  # «хвост» фары уходит назад по крылу к капоту
                sx = 1 if p[0] > 0 else -1
                q = Vector(p) + Vector((sx * 0.22, 0.08, -0.2))
                u2, v2, n2 = basis(Vector((sx * 0.9, 0.3, 0.3)).normalized())
                d.obox(q, [u2 * 0.17, v2 * 0.055, n2 * 0.01], LAMP_KEY[pt])


# ===================================================================== колёса, руль, дворники
def build_wheel(d, s, c, sx, lod):
    r, w = s.r, s.tw
    a = Vector((sx, 0, 0))
    segs = (16, 9)[lod]
    rim = r * 0.62
    if lod == 0:
        prof = [(-w / 2, rim), (-w / 2, r * 0.9), (-w / 2 + 0.025, r), (w / 2 - 0.025, r), (w / 2, r * 0.9), (w / 2, rim),
                (w / 2 - 0.03, rim * 0.96)]
        revolve(d, c, a, prof, segs, ["Rubber"] * 5 + ["Silver"])
        cdisc = Vector(c) + a * (w / 2 - 0.04)
        disc(d, cdisc, a, rim * 0.97, "CastIron", segs, th=0.01)
        if s.name == "Sedan":  # литьё, 5 спиц
            u, v, _ = basis(a, Vector((0, 1, 0)))
            for k in range(5):
                t = 2 * math.pi * k / 5
                dirv = u * math.cos(t) + v * math.sin(t)
                d.beam(cdisc + a * 0.012 + dirv * 0.05, cdisc + a * 0.012 + dirv * rim * 0.95, 0.04, 0.02, "Silver",
                       up=a)
            disc(d, cdisc + a * 0.02, a, 0.055, "Silver", 10, th=0.02)
        else:  # штамповка с колпаком
            disc(d, cdisc + a * 0.012, a, rim * 0.85, "Silver", segs, th=0.012)
            disc(d, cdisc + a * 0.022, a, 0.05, "CastIron", 8, th=0.008)
    else:
        d.tb(Vector(c) - a * w / 2, Vector(c) + a * w / 2, r, segs, "Rubber")
        disc(d, Vector(c) + a * (w / 2 + 0.005), a, rim, "Silver", 6, th=0.01)


def steer_frame(s):
    ax = Vector(s.steer_axis).normalized()
    u, v, _ = basis(ax)
    return Vector(s.steer), ax, u, v


def build_steer(d, s, lod):
    c, ax, u, v = steer_frame(s)
    R = s.steer_r
    n = (18, 10)[lod]
    pts = [c + (u * math.cos(2 * math.pi * i / n) + v * math.sin(2 * math.pi * i / n)) * R for i in range(n)]
    for i in range(n):
        d.tb(pts[i], pts[(i + 1) % n], 0.016, 5, "CarPlastic", cap=False)
    for ang in (-90, 20, 160):
        t = math.radians(ang)
        dv = u * math.cos(t) + v * math.sin(t)
        d.beam(c + dv * 0.05, c + dv * (R - 0.01), 0.035, 0.014, "CarPlastic", up=ax)
    d.tb(c - ax * 0.02, c + ax * 0.035, 0.06, 10, "CarPlastic")
    disc(d, c + ax * 0.037, ax, 0.022, "Silver", 8, th=0.004)    # пустой значок


def windshield_frame(s):
    if s.name == "Minivan":
        import car_van as VN
        bl, br = VN.front(-.55, 1.09)[0], VN.front(.55, 1.09)[0]
        along = (VN.front(-.50, 1.70)[0] - bl).normalized()
        across = (br - bl).normalized()
        along = (along - across * along.dot(across)).normalized()
        n = across.cross(along).normalized()
        return bl, br, along, across, n if n.z > 0 else -n
    bl, br = belt_pt(s, s.cowl, -1), belt_pt(s, s.cowl, 1)
    tl = top_pt(s, s.rf, -1)
    along = (tl - bl).normalized()
    across = (br - bl).normalized()
    n = across.cross(along).normalized()
    if n.z < 0:
        n = -n
    return bl, br, along, across, n


def wiper_pivots(s):
    bl, br, along, across, n = windshield_frame(s)
    width = (br - bl).length
    lp = bl + across * width * 0.22 + along * 0.05 + n * 0.012
    rp = bl + across * width * 0.62 + along * 0.05 + n * 0.012
    if s.name == "Minivan":  # стекло выгнуто: точки поводков — на самой поверхности
        import car_van as VN
        lp = VN.front(-.30, 1.055)[0] + n * .012
        rp = VN.front(.12, 1.055)[0] + n * .012
    return lp, rp, across, along, n, width


def build_wiper(d, s, which):
    lp, rp, across, along, n, width = wiper_pivots(s)
    p = lp if which == "L" else rp
    ln = width * (0.42 if which == "L" else 0.36)
    tip = p + across * ln + along * 0.02
    d.beam(p, tip, 0.012, 0.01, "CarPlastic", up=n)
    d.beam(tip - across * ln * 0.85 + n * 0.008, tip + n * 0.008 + across * 0.02, 0.016, 0.012, "Rubber", up=n)
    d.tb(p - n * 0.01, p + n * 0.02, 0.016, 6, "CarPlastic")


# ===================================================================== салон
def cluster_frame(s):
    c = Vector(s.cluster)
    n = (Vector(s.eye) - c).normalized()
    u, v, _ = basis(n)
    return c, n, -u, v  # u — вправо, как видит водитель (basis даёт вправо для взгляда навстречу нормали)


GAUGES = {  # имя: (смещение u, смещение v, радиус, угол мин, угол макс) — углы от «вверх», по часовой, градусы
    "rpm": (-0.072, 0.004, 0.058, -125, 125),
    "speed": (0.072, 0.004, 0.058, -125, 125),
    "fuel": (-0.152, -0.012, 0.028, -60, 60),
    "temp": (0.152, -0.012, 0.028, -60, 60),
}


def gauge_center(s, g):
    c, n, u, v = cluster_frame(s)
    du, dv, r, a0, a1 = GAUGES[g]
    return c + u * du + v * dv + n * 0.004, r


def gauge_dir(s, ang):
    _, n, u, v = cluster_frame(s)
    t = math.radians(ang)
    return u * math.sin(t) + v * math.cos(t)


def build_dials(d, s):
    """Шкалы (риски) — отдельной частью: Unity подсвечивает их ночью."""
    _, n, _, _ = cluster_frame(s)
    for g, (du, dv, r, a0, a1) in GAUGES.items():
        c, _ = gauge_center(s, g)
        if g == "speed":
            marks = [(i / (s.speed_max / 10), i % 2 == 0) for i in range(s.speed_max // 10 + 1)]
        elif g == "rpm":
            marks = [(i / (s.rpm_max * 2), i % 2 == 0) for i in range(s.rpm_max * 2 + 1)]
        else:
            marks = [(0, True), (0.5, False), (1, True)]
        for t, major in marks:
            ang = a0 + (a1 - a0) * t
            dirv = gauge_dir(s, ang)
            r0 = r * (0.74 if major else 0.83)
            d.beam(c + dirv * r0 + n * 0.002, c + dirv * r * 0.95 + n * 0.002, 0.004 if major else 0.0025, 0.002,
                   "Glint", up=n)
        if g in ("rpm",):  # красная зона
            for t in (0.8, 0.87, 0.94, 1.0):
                ang = a0 + (a1 - a0) * t
                dirv = gauge_dir(s, ang)
                d.beam(c + dirv * r * 0.86 + n * 0.0025, c + dirv * r * 0.95 + n * 0.0025, 0.006, 0.002, "ClothRed", up=n)


def build_needle(d, s, g):
    c, r = gauge_center(s, g)
    _, n, _, _ = cluster_frame(s)
    a0 = GAUGES[g][3]
    dirv = gauge_dir(s, a0)
    tip = c + dirv * r * 0.9 + n * 0.006
    base = c - dirv * r * 0.15 + n * 0.006
    side = dirv.cross(n).normalized()
    w = 0.004 if r > 0.04 else 0.003
    quad(d, [base - side * w, base + side * w, tip + side * w * 0.3, tip - side * w * 0.3], "Orange", n)
    quad(d, [base - side * w - n * 0.002, tip - side * w * 0.3 - n * 0.002, tip + side * w * 0.3 - n * 0.002,
             base + side * w - n * 0.002], "Orange", -n)
    disc(d, c + n * 0.008, n, 0.008 if r > 0.04 else 0.005, "CarPlastic", 8, th=0.005)


TELLS = {"tell_L": (-0.02, 0.05, "ClothGreen"), "tell_R": (0.02, 0.05, "ClothGreen"),
         "tell_beam": (0.0, -0.05, "ClothBlue"), "tell_brake": (-0.072, -0.04, "ClothRed")}


def tell_pos(s, t):
    c, n, u, v = cluster_frame(s)
    du, dv, _ = TELLS[t]
    return c + u * du + v * dv + n * 0.005


def build_tell(d, s, t):
    p = tell_pos(s, t)
    c, n, u, v = cluster_frame(s)
    key = TELLS[t][2]
    if t in ("tell_L", "tell_R"):
        sx = -1 if t == "tell_L" else 1
        quad(d, [p + u * sx * 0.012, p - u * sx * 0.004 + v * 0.008, p - u * sx * 0.004 - v * 0.008], key, n)
        quad(d, [p - u * sx * 0.004 + v * 0.003, p - u * sx * 0.012 + v * 0.003, p - u * sx * 0.012 - v * 0.003,
                 p - u * sx * 0.004 - v * 0.003], key, n)
    else:
        d.obox(p, [u * 0.008, v * 0.006, n * 0.001], key)


def dome_pos(s):
    return Vector((0, roof_y(s, s.rf - 0.32) - 0.048, s.rf - 0.32))


def odo_pos(s):
    c, r = gauge_center(s, "speed")
    _, n, u, v = cluster_frame(s)
    return c - v * r * 0.5 + n * 0.004


def radio_frame(s):
    """Центр экрана магнитолы и его нормаль (к водителю-середине)."""
    x0 = 0.0
    y = top_at(s, s.cowl) - 0.09
    z = s.dash_rear - 0.012
    c = Vector((x0, y, z))
    n = (Vector((s.eye[0] * 0.5, s.eye[1], s.eye[2])) - c).normalized()
    if s.name == "Minivan":
        n = Vector((0, 0.24, -1)).normalized()       # консоль смотрит прямо назад
    return c, n


def build_radio_screen(d, s):
    c, n = radio_frame(s)
    u, v, _ = basis(n)
    d.obox(c + n * 0.004, [u * 0.05, v * 0.014, n * 0.002], "DoppiBlack")


def mirror_frame(s):
    """Салонное зеркало: центр корпуса и точка подвеса игрушки."""
    tc = Vector((0, roof_y(s, s.rf) - 0.04, s.rf - 0.04))
    _, _, along, _, n = windshield_frame(s)
    body = tc - along * (0.08 if s.name == "Minivan" else 0.17) - n * 0.02
    hang = body - Vector((0, 0.035, 0)) + Vector((0.03, 0, 0))
    return tc, body, hang


def build_plush(d, s, lod):
    """Плюшевый ишак на верёвочке. Pivot — точка подвеса (Unity качает)."""
    _, _, hang = mirror_frame(s)
    h = hang
    d.tb(h, h - Vector((0, 0.07, 0)), 0.0015, 3, "Rope", cap=False)
    b = h - Vector((0, 0.11, 0))  # центр туловища
    seg = (8, 6)[lod]
    d.sp(b, 0.03, "Plush", seg, 5, sc=(0.8, 0.75, 1.15))
    hd = b + Vector((0, 0.03, 0.035))
    d.sp(hd, 0.02, "Plush", seg, 5, sc=(0.85, 0.9, 1.2))
    d.sp(hd + Vector((0, -0.005, 0.02)), 0.012, "Cream", seg, 4, sc=(1, 0.8, 0.9))       # белая мордочка
    for sx in (-1, 1):
        d.tb(hd + Vector((sx * 0.01, 0.012, -0.005)), hd + Vector((sx * 0.02, 0.05, -0.012)), 0.006, 4, "Plush", r1=0.002)
        d.sp(hd + Vector((sx * 0.012, 0.006, 0.014)), 0.0035, "DoppiBlack", 5, 3)        # глазки-пуговки
        for zz in (0.022, -0.022):
            d.tb(b + Vector((sx * 0.014, -0.015, zz)), b + Vector((sx * 0.016, -0.045, zz)), 0.007, 5, "Plush")
    d.tb(b + Vector((0, 0.005, -0.035)), b + Vector((0, -0.02, -0.05)), 0.003, 3, "Plush")   # хвостик
    d.sp(b + Vector((0, -0.022, -0.052)), 0.005, "DoppiBlack", 4, 3)
    d.bx(b + Vector((0, 0.022, 0.005)), (0.03, 0.006, 0.03), "ClothRed")                   # попонка
    d.bx(b + Vector((0, 0.019, 0.005)), (0.034, 0.004, 0.034), "Gold")


def build_cabin(d, s):
    """Дешёвый силуэт салона для 3-го лица."""
    fl, cu = s.floor, s.cushion
    wi = w_at(s, 0) - 0.1
    d.bx((0, fl - 0.02, (s.cowl + s.rear) / 2), (wi * 2, 0.04, s.cowl - s.rear), "Carpet")
    for sx in (-1, 1):
        x = sx * s.seat_x
        d.bx((x, cu - 0.06, s.seat_z), (0.46, 0.12, 0.48), s.seat_key)
        d.bx((x, cu + 0.27, s.seat_z - 0.28), (0.46, 0.6, 0.1), s.seat_key)
        d.bx((x, cu + 0.63, s.seat_z - 0.3), (0.24, 0.14, 0.08), s.seat_key)
    d.bx((0, cu - 0.06, s.rear_seat_z), (wi * 2 - 0.1, 0.12, 0.46), s.seat_key)
    d.bx((0, cu + 0.25, s.rear_seat_z - 0.27), (wi * 2 - 0.1, 0.56, 0.1), s.seat_key)
    dy = top_at(s, s.cowl)
    d.bx((0, dy - 0.08, (s.cowl + s.dash_rear) / 2), (wi * 2, 0.2, s.cowl - s.dash_rear), "CarPlastic")


def seat(d, s, x, z, cu, w, key, ins, lod, rear=False):
    """Сиденье: подушка с боковинами, наклонная спинка, подголовник на штырях."""
    hw = w / 2
    # подушка
    extrude_x(d, [(z + 0.26, cu - 0.04), (z + 0.25, cu), (z - 0.22, cu + 0.01), (z - 0.24, cu - 0.12), (z + 0.2, cu - 0.14)],
              x - hw, x + hw, key)
    if lod == 0:
        d.bx((x, cu + 0.006, z + 0.01), (w * 0.62, 0.01, 0.4), ins)
        for sx in (-1, 1):
            d.bx((x + sx * (hw - 0.04), cu + 0.03, z + 0.02), (0.08, 0.05, 0.42), key)
    # спинка
    tilt = math.radians(14)
    back = Vector((0, math.cos(tilt), -math.sin(tilt)))
    fwd = Vector((0, math.sin(tilt), math.cos(tilt)))
    bc = Vector((x, cu + 0.3, z - 0.26))
    hgt = 0.56 if not rear else 0.5
    d.obox(bc, [Vector((hw, 0, 0)), back * (hgt / 2), fwd * 0.055], key)
    if lod == 0:
        d.obox(bc + fwd * 0.058, [Vector((hw * 0.62, 0, 0)), back * (hgt * 0.42), fwd * 0.004], ins)
        for sx in (-1, 1):
            d.obox(bc + Vector((sx * (hw - 0.035), 0, 0)) + fwd * 0.04, [Vector((0.035, 0, 0)), back * (hgt * 0.45), fwd * 0.04], key)
    if not rear:
        top = bc + back * (hgt / 2)
        for sx in (-1, 1):
            d.tb(top + Vector((sx * 0.07, 0, 0)), top + Vector((sx * 0.07, 0, 0)) + back * 0.07, 0.006, 4, "Silver")
        d.obox(top + back * 0.13, [Vector((0.13, 0, 0)), back * 0.075, fwd * 0.05], key)


def build_interior(d, s, lod):
    fl, cu = s.floor, s.cushion
    wi = w_at(s, 0) - 0.06
    dy = top_at(s, s.cowl)
    # пол-ковёр, тоннель
    d.bx((0, fl - 0.015, (s.cowl - 0.1 + s.rear) / 2), (wi * 2, 0.03, s.cowl - 0.1 - s.rear), "Carpet")
    if s.name != "Minivan":
        d.bx((0, fl + 0.06, (s.dash_rear + s.rear_seat_z) / 2), (0.2, 0.12, s.dash_rear - s.rear_seat_z), "Carpet")
    else:  # арки передних колёс в кабине
        for sx in (-1, 1):
            d.bx((sx * 0.5, 0.56, s.wz), (0.16, 0.2, 0.62), "CarPlastic")
    # торпедо: профиль сбоку
    zf, zr = s.cowl - 0.04, s.dash_rear
    prof = [(zf, dy + 0.01), (zr + 0.08, dy + 0.045), (zr, dy + 0.02), (zr - 0.01, dy - 0.12), (zr + 0.06, dy - 0.34),
            (zf - 0.15, dy - 0.40)]
    extrude_x(d, prof, -wi, wi, s.trim)
    d.bx((0, dy + 0.02, (zf + zr) / 2), (wi * 2 - 0.02, 0.03, zf - zr), "CarPlastic")       # тёмный верх торпедо (не бликует в стекле)
    # мягкая накладка-полоса по торпедо
    d.bx((0, dy + 0.035, zr + 0.11), (wi * 2 - 0.04, 0.012, 0.16), "CarPlastic")
    # козырёк приборов
    c, n, u, v = cluster_frame(s)
    hb = c + n * 0.03
    d.obox(hb + v * 0.085, [u * 0.21, v * 0.012, n * 0.06], "CarPlastic")
    for sx in (-1, 1):
        d.obox(hb + u * sx * 0.205, [u * 0.012, v * 0.08, n * 0.06], "CarPlastic")
    d.obox(c - n * 0.006, [u * 0.21, v * 0.085, n * 0.004], "DoppiBlack")            # фон щитка
    for g, (du, dv, r, a0, a1) in GAUGES.items():
        gc, _ = gauge_center(s, g)
        disc(d, gc - n * 0.002, n, r * 1.06, "Silver", (24, 12)[lod], th=0.003)
        disc(d, gc, n, r, "DoppiBlack", (24, 12)[lod], th=0.003)
    op = odo_pos(s)
    d.obox(op - n * 0.001, [u * 0.03, v * 0.009, n * 0.002], "CastIron")
    # рулевая колонка
    sc, sax, su, sv = steer_frame(s)
    d.tb(sc - sax * 0.03, sc - sax * 0.32 + Vector((0, -0.02, 0)), 0.04, 8, "CarPlastic")
    d.obox(sc - sax * 0.12, [su * 0.06, sv * 0.05, sax * 0.06], "CarPlastic")               # кожух
    for sx in (-1, 1):                                                                       # подрулевые рычаги
        d.beam(sc - sax * 0.1 + su * sx * 0.05, sc - sax * 0.1 + su * sx * 0.16 + sv * 0.02, 0.012, 0.012, "CarPlastic")
    # центральная консоль с магнитолой
    rc, rn = radio_frame(s)
    ru, rv, _ = basis(rn)
    d.obox(rc - rn * 0.01, [ru * 0.1, rv * 0.035, rn * 0.012], "CarPlastic")                # корпус магнитолы
    d.obox(rc - rn * 0.004, [ru * 0.105, rv * 0.04, rn * 0.004], "Silver")                   # рамка
    d.obox(rc - rn * 0.008 - rv * 0.07, [ru * 0.115, rv * 0.11, rn * 0.004], "PianoBlack")     # глянцевая панель консоли
    for k in range(6):
        d.obox(rc + ru * (-0.075 + k * 0.03) - rv * 0.026 + rn * 0.004, [ru * 0.011, rv * 0.006, rn * 0.004], "CapGrey")
    for sx in (-1, 1):
        d.tb(rc + ru * sx * 0.082 + rn * 0.002, rc + ru * sx * 0.082 + rn * 0.018, 0.012, 10, "CastIron")
    # климат: три ручки
    cc = rc - rv * 0.1 - rn * 0.01
    d.obox(cc - rn * 0.004, [ru * 0.1, rv * 0.03, rn * 0.006], "CarPlastic")
    for k in (-1, 0, 1):
        d.tb(cc + ru * k * 0.06, cc + ru * k * 0.06 + rn * 0.02, 0.016, 10, "CapGrey")
        d.bx(cc + ru * k * 0.06 + rn * 0.021, (0.004, 0.02, 0.003), "Glint")
    # дефлекторы
    for xx in (-wi + 0.1, -0.09, 0.09, wi - 0.1):
        p = Vector((xx, dy - 0.03, zr - 0.003))
        d.bx(p, (0.1, 0.05, 0.012), "CastIron")
        for k in range(3):
            d.bx(p + Vector((0, -0.016 + k * 0.016, -0.007)), (0.09, 0.004, 0.006), "CarPlastic")
    # бардачок
    d.bx((wi * 0.5, dy - 0.2, zr + 0.045), (0.36, 0.006, 0.004), "CastIron")
    d.bx((wi * 0.5, dy - 0.125, zr + 0.04), (0.36, 0.006, 0.004), "CastIron")
    # консоль-тоннель, рычаг КПП, ручник
    if s.name != "Minivan":
        d.bx((0, fl + 0.2, zr - 0.12), (0.18, 0.24, 0.22), s.trim)
        gp = Vector((0, fl + 0.32, zr - 0.2))
    else:
        gp = Vector((-0.05, 0.86, 1.18))
    d.tb(gp - Vector((0, 0.02, 0)), gp + Vector((0, 0.03, 0)), 0.045, 8, "Rubber", r1=0.02)      # чехол
    d.tb(gp, gp + Vector((0, 0.17, -0.03)), 0.008, 6, "Silver")
    d.sp(gp + Vector((0, 0.19, -0.035)), 0.022, "CarPlastic", 8, 5)
    if s.name != "Minivan":
        hp = Vector((0, fl + 0.22, zr - 0.42))
        d.bx(hp, (0.15, 0.08, 0.36), "CarPlastic")
        d.beam(hp + Vector((0, 0.04, 0.06)), hp + Vector((0, 0.1, -0.14)), 0.03, 0.03, "CapGrey")
    # педали
    px = s.eye[0]
    for k, dx in enumerate((-0.12, 0.0, 0.11)):
        pz = s.cowl - 0.42 if s.name != "Minivan" else 1.38
        p = Vector((px + dx + 0.08, fl + 0.12, pz))
        d.obox(p, [Vector((0.035 if k < 2 else 0.025, 0, 0)), Vector((0, 0.045, -0.02)), Vector((0, 0.003, 0.008))], "Rubber")
        d.beam(p + Vector((0, 0.04, 0.02)), p + Vector((0, 0.2, 0.08)), 0.012, 0.012, "CastIron")
    # сиденья
    for sx in (-1, 1):
        seat(d, s, sx * s.seat_x, s.seat_z, cu, 0.48, s.seat_key, s.seat_ins, lod)
    seat(d, s, 0, s.rear_seat_z, cu - 0.02, wi * 2 - 0.12, s.seat_key, s.seat_ins, lod, rear=True)
    if s.name != "Minivan":
        for sx in (-1, 1):
            top = Vector((sx * 0.38, cu + 0.56, s.rear_seat_z - 0.31))
            d.bx(top, (0.22, 0.12, 0.08), s.seat_key)
    # полка за задним сиденьем (на ней — тюбетейка)
    if s.shelf:
        zs = s.rear_seat_z - 0.36
        zend = s.rear + 0.05 if s.name == "Hatch" else s.rear
        sy = top_at(s, zs) - 0.04
        d.bx((0, sy, (zs + zend) / 2), (wi * 2, 0.02, abs(zs - zend)), "CarPlastic")
        dp = Vector((0.3, sy + 0.01, (zs + zend) / 2))
        d.tb(dp, dp + Vector((0, 0.065, 0)), 0.085, 4, "DoppiBlack", r1=0.075)
        for k in range(4):
            t = math.pi / 4 + k * math.pi / 2
            d.bx(dp + Vector((math.cos(t) * 0.071, 0.03, math.sin(t) * 0.071)), (0.03, 0.025, 0.03), "Cream",
                 yaw=-math.degrees(t))
    # обшивки дверей: подлокотник, ручка, динамик, (крутилка стекла)
    for zz0, zz1 in s.doors:
        for sx in (-1, 1):
            zc = (zz0 + zz1) / 2
            x_in = sx * (w_at(s, zc) * 0.93 - 0.075)
            d.bx((x_in, cu + 0.08, zc), (0.06, 0.04, abs(zz0 - zz1) * 0.6), "CarPlastic")              # подлокотник
            d.bx((x_in + sx * 0.03, cu + 0.0, zc), (0.012, 0.16, abs(zz0 - zz1) * 0.75), s.seat_ins)    # тканевая вставка
            d.bx((x_in + sx * 0.012, cu + 0.22, zc + abs(zz0 - zz1) * 0.25), (0.02, 0.03, 0.1), "Silver")  # ручка
            d.tb(Vector((x_in + sx * 0.02, fl + 0.18, zc + 0.1)), Vector((x_in - sx * 0.0, fl + 0.18, zc + 0.1)), 0.07, 12,
                 "CastIron")                                                                                 # динамик
            if s.crank:
                cp = Vector((x_in - sx * 0.005, cu + 0.0, zc - 0.05))
                d.tb(cp + Vector((sx * 0.02, 0, 0)), cp, 0.01, 6, "Silver")
                d.beam(cp, cp + Vector((0, 0.06, -0.03)), 0.012, 0.012, "Silver")
                d.tb(cp + Vector((0, 0.06, -0.03)), cp + Vector((-sx * 0.035, 0.06, -0.03)), 0.009, 6, "CarPlastic")
            d.tb(Vector((sx * (w_at(s, zz0) * 0.93 - 0.06), top_at(s, zz0) - 0.02, zz0 - 0.08)),
                 Vector((sx * (w_at(s, zz0) * 0.93 - 0.06), top_at(s, zz0) + 0.02, zz0 - 0.08)), 0.006, 5, "Silver")   # «пипка» замка
    # солнцезащитные козырьки
    for sx in (-1, 1):
        zz = s.rf - 0.15
        d.obox(Vector((sx * 0.32, roof_y(s, zz) - 0.06, zz)), [Vector((0.17, 0, 0)), Vector((0, 0.008, 0)), Vector((0, 0.0, 0.08))],
               "Headliner")
    # плафон: корпус здесь, стекло — отдельная часть «dome» (Unity зажигает)
    d.bx((0, roof_y(s, s.rf - 0.32) - 0.038, s.rf - 0.32), (0.18, 0.012, 0.1), "CarPlastic")
    # салонное зеркало
    tc, body, hang = mirror_frame(s)
    _, _, along, _, wn = windshield_frame(s)
    d.beam(tc - along * (0.0 if s.name == "Minivan" else 0.09), body, 0.015, 0.015, "CarPlastic")
    look = (Vector(s.eye) - body).normalized()
    mu, mv, _ = basis(look)
    d.obox(body, [mu * 0.115, mv * 0.032, look * 0.018], "CarPlastic")
    d.obox(body + look * 0.019, [mu * 0.108, mv * 0.026, look * 0.002], "Silver")


# ===================================================================== части и pivot'ы
WHEELS = (("wheel_FL", -1, 1), ("wheel_FR", 1, 1), ("wheel_BL", -1, -1), ("wheel_BR", 1, -1))
LAMP_PARTS = ("lamp_head", "lamp_tail", "lamp_blinkL", "lamp_blinkR", "lamp_rev")
NEEDLES = ("speed", "rpm", "fuel", "temp")


def pivots(s, lod):
    pv = {"glass": ((0, 1.2, 0), "body"), "cabin": ((0, 0.6, 0), "body")}
    for n, sx, sz in WHEELS:
        pv[n] = ((sx * s.wx, s.r, sz * s.wz), "body")
    for lp in LAMP_PARTS:
        pts = [Vector(p) for pt, p, _, _ in lamp_list(s) if pt == lp]
        c = sum(pts, Vector()) / len(pts)
        pv[lp] = (tuple(c), "body")
    if lod == 0:
        pv["steer"] = (tuple(s.steer), "body")
        pv["interior"] = ((0, s.cushion, 0), "body")
        lp, rp, *_ = wiper_pivots(s)
        pv["wiper_L"] = (tuple(lp), "body")
        pv["wiper_R"] = (tuple(rp), "body")
        pv["plush"] = (tuple(mirror_frame(s)[2]), "body")
        for g in NEEDLES:
            pv[f"needle_{g}"] = (tuple(gauge_center(s, g)[0]), "body")
        pv["dials"] = (tuple(Vector(s.cluster)), "body")
        for t in TELLS:
            pv[t] = (tuple(tell_pos(s, t)), "body")
        pv["odo"] = (tuple(odo_pos(s)), "body")
        pv["radio"] = (tuple(radio_frame(s)[0]), "body")
        pv["dome"] = (tuple(dome_pos(s)), "body")
    return pv


def build(d, s):
    """Вызывается по разу на часть (d.part), как остальные модели с оживлением."""
    if s.name == "Minivan":
        import car_van
        return car_van.build(d, s)
    part = getattr(d, "part", None)
    lod = d.lod

    def want(p):
        return part in (None, p)
    if want("body"):
        build_body(d, s, lod)
        build_greenhouse(d, s, lod)
        build_details(d, s, lod)
    if want("glass"):
        build_glass(d, s)
    if want("cabin"):
        build_cabin(d, s)
    for n, sx, sz in WHEELS:
        if want(n):
            build_wheel(d, s, (sx * s.wx, s.r, sz * s.wz), sx, lod)
    for lp in LAMP_PARTS:
        if want(lp):
            build_lamps(d, s, lp, lod)
    if lod == 0:
        if want("steer"):
            build_steer(d, s, lod)
        if want("interior"):
            build_interior(d, s, lod)
        if want("wiper_L"):
            build_wiper(d, s, "L")
        if want("wiper_R"):
            build_wiper(d, s, "R")
        if want("plush"):
            build_plush(d, s, lod)
        if want("dials"):
            build_dials(d, s)
        for g in NEEDLES:
            if want(f"needle_{g}"):
                build_needle(d, s, g)
        for t in TELLS:
            if want(t):
                build_tell(d, s, t)
        if want("odo"):
            d.obox(odo_pos(s), [cluster_frame(s)[2] * 0.028, cluster_frame(s)[3] * 0.007, cluster_frame(s)[1] * 0.001],
                   "DoppiBlack")
        if want("radio"):
            build_radio_screen(d, s)
        if want("dome"):
            d.bx(dome_pos(s), (0.15, 0.012, 0.075), "LensClear")


# ===================================================================== данные для Unity
def rig_json(s):
    c, n, u, v = cluster_frame(s)
    rc, rn = radio_frame(s)
    lp, rp, across, along, wn, width = wiper_pivots(s)
    T = lambda p: [round(float(x), 4) for x in p]  # noqa: E731
    yt0 = top_at(s, 0)
    ry = max(v for _, v in s.roof)
    zr0, zr1 = (s.cowl + s.rf) / 2, (s.rear + s.rr) / 2
    data = {
        "name": s.name, "title": s.title,
        "length": round(s.zf - s.zr, 3), "width": round(2 * max(v for _, v in s.halfw), 3),
        "height": round(max(v for _, v in s.roof) + 0.03, 3),
        "wheelRadius": s.r, "wheelX": s.wx, "wheelZFront": s.wz, "wheelZBack": -s.wz,
        "steer": T(s.steer), "steerAxis": T(Vector(s.steer_axis).normalized()),
        "seat": T((-s.seat_x, s.cushion - 0.02, s.seat_z + 0.08)), "eye": T(s.eye),
        "exit": T((-(max(v for _, v in s.halfw) + 0.7), 0.0, s.seat_z)),
        "gaugeAxis": T(-n), "gaugeUp": T(v), "gaugeRight": T(u),
        "gauges": {g: {"pos": T(gauge_center(s, g)[0]), "radius": GAUGES[g][2], "min": GAUGES[g][3], "max": GAUGES[g][4]}
                   for g in NEEDLES},
        "speedMax": s.speed_max, "rpmMax": s.rpm_max,
        "odo": T(odo_pos(s)), "radio": T(rc), "radioNormal": T(rn),
        "wiperAxis": T(wn), "plush": T(mirror_frame(s)[2]),
        "plateFront": T((0, bot_at(s, s.zf) + 0.12 if s.grille != "van" else 0.55, s.zf + 0.036)),
        "plateBack": T((0, bot_at(s, s.zr) + 0.33, s.zr - 0.032)),
        "headlightL": T([p for pt, p, _, _ in lamp_list(s) if pt == "lamp_head"][0]),
        "dome": T(dome_pos(s)), "steerRadius": s.steer_r,
        "wiperAcross": T(across), "wiperAlong": T(along), "wiperL": T(lp), "wiperR": T(rp),
        "dashTop": [round(top_at(s, s.cowl) + 0.045, 4), round(s.cowl - 0.04, 4), round(s.dash_rear, 4)],
        "dashHalfW": round(w_at(s, 0) - 0.06, 4),
        "colliders": [
            {"center": T((0, (bot_at(s, 0) + 0.12 + yt0) / 2, (s.zf + s.zr) / 2)),
             "size": T((2 * w_at(s, 0) - 0.02, yt0 - bot_at(s, 0) - 0.12, s.zf - s.zr - 0.04))},
            {"center": T((0, (yt0 + ry) / 2, (zr0 + zr1) / 2)), "size": T((2 * s.wr, ry - yt0, zr0 - zr1))},
        ],
    }
    return data


def write_rig(s, path):
    with open(path, "w") as f:
        json.dump(rig_json(s), f, ensure_ascii=False, indent=1)
