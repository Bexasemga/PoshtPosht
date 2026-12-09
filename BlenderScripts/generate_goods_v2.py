"""Товары и реквизит палаток v2 (generate_stalls_v2.py): посуда, сладости, самса, ножи, шапки, ткани...

Все функции рисуют прямо в накопитель прилавка `st` (generate_market.Stall: st.m — MB, st.k(key) — индекс
материала, st.obox — коробка с поворотом). Координаты — Unity-метры (локально прилавка), цвета — ключи
posht_lib.PALETTE. Отдельные FBX товаров не нужны (это декор палатки), поэтому в generate_products.BUILDERS
ничего не регистрируется.

Базовые инструменты: lathe (тело вращения — кувшины, чайники, казан, тандыр, пиалы), rod (стержень между
точками), plane_poly / plane_ngon / plane_slab (плоские фигуры и пластины в произвольной плоскости R).
"""
import math
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from mathutils import Matrix, Vector  # noqa: E402

import generate_goods as GG  # noqa: E402
from generate_chorsu import UP  # noqa: E402

I3 = Matrix.Identity(3)
X = Vector((1, 0, 0))
Z = Vector((0, 0, 1))


def rx(deg):
    return Matrix.Rotation(math.radians(deg), 3, "X")


def ry(deg):
    return Matrix.Rotation(math.radians(deg), 3, "Y")


def rz(deg):
    return Matrix.Rotation(math.radians(deg), 3, "Z")


FACE_FWD = rx(90)  # локальная ось Y (ось lathe) -> +Z: тарелка «смотрит» на покупателя


def seg(n, lod, lo=3):
    return max(lo, int(round(n * (1.0, 0.6, 0.4)[lod])))


# ===================================================================== базовые формы
def lathe(st, base, prof, segs, key, R=None, mi_fn=None, phase=0.0, cap_bottom=True, cap_top=True):
    """Тело вращения вокруг локальной оси Y. prof — [(радиус, высота)] снизу снаружи -> (через край) внутрь.
    key — ключ или список ключей по поясам; mi_fn(пояс, сегмент) -> ключ|None (узоры)."""
    base, R = Vector(base), R or I3
    keys = [key] if isinstance(key, str) else list(key)

    def P(r, y, a):
        return base + R @ Vector((r * math.sin(a), y, r * math.cos(a)))

    for b in range(len(prof) - 1):
        (r0, y0), (r1, y1) = prof[b], prof[b + 1]
        dr, dy = r1 - r0, y1 - y0
        if abs(dr) < 1e-7 and abs(dy) < 1e-7:
            continue
        for i in range(segs):
            a0 = phase + 2 * math.pi * i / segs
            a1 = phase + 2 * math.pi * (i + 1) / segs
            am = (a0 + a1) / 2
            k = mi_fn(b, i) if mi_fn else None
            k = k or keys[min(b, len(keys) - 1)]
            out = R @ (Vector((math.sin(am), 0, math.cos(am))) * dy + UP * (-dr))
            if r0 < 1e-6:
                q = [P(0, y0, 0), P(r1, y1, a1), P(r1, y1, a0)]
            elif r1 < 1e-6:
                q = [P(r0, y0, a0), P(r0, y0, a1), P(0, y1, 0)]
            else:
                q = [P(r0, y0, a0), P(r0, y0, a1), P(r1, y1, a1), P(r1, y1, a0)]
            st.m.face(q, st.k(k), out=out)
    if cap_bottom and prof[0][0] > 1e-6:
        r, y = prof[0]
        st.m.face([P(r, y, phase + 2 * math.pi * i / segs) for i in range(segs)], st.k(keys[0]), out=R @ -UP)
    if cap_top and prof[-1][0] > 1e-6:
        r, y = prof[-1]
        st.m.face([P(r, y, phase + 2 * math.pi * i / segs) for i in range(segs)], st.k(keys[-1]), out=R @ UP)


def rod(st, p0, p1, r, segs, key, r1=None, cap=True):
    """Стержень/конус между двумя точками (Unity)."""
    p0, p1 = Vector(p0), Vector(p1)
    d = p1 - p0
    ln = d.length
    if ln < 1e-6:
        return
    d /= ln
    a = X if abs(d.x) < 0.9 else Z
    u = d.cross(a).normalized()
    v = d.cross(u)
    r1 = r if r1 is None else r1
    ts = [2 * math.pi * i / segs for i in range(segs)]
    ring0 = [p0 + (u * math.cos(t) + v * math.sin(t)) * r for t in ts]
    ring1 = [p1 + (u * math.cos(t) + v * math.sin(t)) * r1 for t in ts]
    for i in range(segs):
        j = (i + 1) % segs
        tm = 2 * math.pi * (i + 0.5) / segs
        st.m.face([ring0[i], ring0[j], ring1[j], ring1[i]], st.k(key), out=u * math.cos(tm) + v * math.sin(tm))
    if cap:
        st.m.face(ring0, st.k(key), out=-d)
        if r1 > 1e-5:
            st.m.face(ring1, st.k(key), out=d)


def chain(st, pts, r, segs, key):
    for a, b in zip(pts, pts[1:]):
        rod(st, a, b, r, segs, key, cap=False)


def arc_pts(c, R, radius, a0, a1, n, sx=1.0, sy=1.0):
    """Точки дуги в локальной плоскости XY (R), углы в градусах от +X против часовой."""
    c = Vector(c)
    out = []
    for k in range(n + 1):
        a = math.radians(a0 + (a1 - a0) * k / n)
        out.append(c + R @ Vector((math.cos(a) * radius * sx, math.sin(a) * radius * sy, 0)))
    return out


def plane_poly(st, pts2, c, R, key, off=0.0):
    """Плоский многоугольник: точки (x, y) в локальной плоскости XY поворота R, лицом к R@+Z."""
    c = Vector(c)
    st.m.face([c + R @ Vector((x, y, off)) for x, y in pts2], st.k(key), out=R @ Z)


def plane_ngon(st, c, r, n, key, R=I3, off=0.0, phase=0.0, sx=1.0, sy=1.0):
    pts = [(r * sx * math.cos(phase + 2 * math.pi * i / n), r * sy * math.sin(phase + 2 * math.pi * i / n)) for i in range(n)]
    plane_poly(st, pts, c, R, key, off)


def plane_ring(st, c, r0, r1, n, key, R=I3, off=0.0, phase=0.0):
    """Кольцо (полоса между радиусами) в плоскости R."""
    c = Vector(c)
    for i in range(n):
        a0, a1 = phase + 2 * math.pi * i / n, phase + 2 * math.pi * (i + 1) / n
        q = [(r0 * math.cos(a0), r0 * math.sin(a0)), (r1 * math.cos(a0), r1 * math.sin(a0)),
             (r1 * math.cos(a1), r1 * math.sin(a1)), (r0 * math.cos(a1), r0 * math.sin(a1))]
        plane_poly(st, q, c, R, key, off)


def plane_slab(st, pts2, c, R, key, t, side_key=None, back_key=None):
    """Пластина толщиной t из контура (x, y) в плоскости R (лицо — R@+Z)."""
    c = Vector(c)
    n = len(pts2)
    front = [c + R @ Vector((x, y, t / 2)) for x, y in pts2]
    back = [c + R @ Vector((x, y, -t / 2)) for x, y in pts2]
    st.m.face(front, st.k(key), out=R @ Z)
    st.m.face(back, st.k(back_key or key), out=R @ -Z)
    area = sum(pts2[i][0] * pts2[(i + 1) % n][1] - pts2[(i + 1) % n][0] * pts2[i][1] for i in range(n))
    for i in range(n):
        j = (i + 1) % n
        dx, dy = pts2[j][0] - pts2[i][0], pts2[j][1] - pts2[i][1]
        nx, ny = (dy, -dx) if area > 0 else (-dy, dx)
        st.m.face([front[i], front[j], back[j], back[i]], st.k(side_key or key), out=R @ Vector((nx, ny, 0)))


def ball(st, c, r, segs, rings, key, scale=(1, 1, 1)):
    GG.sphere(st.m, c, r, segs, rings, st.k(key), scale=scale)


def gem(st, c, r, key, scale=(1, 1, 1)):
    """Октаэдр (кристалл, бусина, камень)."""
    GG.sphere(st.m, c, r, 4, 2, st.k(key), scale=scale)


# ===================================================================== посуда
def bowl(st, c, r, h, key, inner=None, fill=None, fill_h=0.0, segs=10):
    """Миска/пиала: снаружи key, внутри inner; fill — горка содержимого."""
    t = max(0.006, r * 0.08)
    prof = [(r * 0.5, 0), (r * 0.85, h * 0.35), (r, h), (r - t, h), (r * 0.5 - t, t)]
    lathe(st, c, prof, segs, [key, key, key, inner or key])
    if fill:
        c = Vector(c)
        lathe(st, c + UP * (h * 0.75), [(r - t, 0), (r * 0.6, fill_h * 0.75), (0, fill_h)], segs, fill, cap_bottom=False)


def piala(st, c, r, segs, key="Porcelain", band="Cobalt"):
    h = r * 0.9
    prof = [(r * 0.45, 0), (r * 0.5, 0.01), (r * 0.9, h * 0.6), (r, h), (r * 0.9, h), (r * 0.4, 0.012)]
    lathe(st, c, prof, segs, [key, band, key, key, key])


def lagan(st, c, r, R, segs, rim="RishtanTurq", face="Porcelain", ring="Cobalt", lod=0, food=None):
    """Блюдо-ляган. R — ориентация (локальная Y = нормаль лица). food — ключ горки (плов) или None (узор)."""
    c = Vector(c)
    h = r * 0.16
    prof = [(r * 0.45, 0), (r * 0.5, h * 0.3), (r, h), (r * 0.97, h * 1.05), (r * 0.82, h * 0.7), (0.0, h * 0.5)]
    lathe(st, c, prof, segs, [rim, rim, rim, rim, face], R=R)
    if food:
        y = h * 0.5
        lathe(st, c, [(r * 0.8, y), (r * 0.62, y + r * 0.22), (r * 0.28, y + r * 0.36), (0, y + r * 0.38)], segs, food, R=R,
              cap_bottom=False)
        return
    if lod < 2:
        y = h * 0.5 + 0.002
        n = segs
        Rf = R @ rx(-90)  # плоскость XY -> лицо по локальной Y
        plane_ring(st, c + R @ (UP * y), r * 0.42, r * 0.56, n, ring, Rf)
        plane_ngon(st, c + R @ (UP * (y + 0.0005)), r * 0.2, 8 if lod == 0 else 6, rim, Rf)
        if lod == 0 and r > 0.15:  # лепестки-«миндалины» вокруг центра
            for k in range(6):
                a = 2 * math.pi * k / 6
                p = Vector((math.cos(a) * r * 0.32, math.sin(a) * r * 0.32))
                d = Vector((math.cos(a), math.sin(a))) * r * 0.08  # ромб по радиусу
                q = [(p.x - d.x, p.y - d.y), (p.x - d.y * 0.4, p.y + d.x * 0.4), (p.x + d.x, p.y + d.y), (p.x + d.y * 0.4, p.y - d.x * 0.4)]
                plane_poly(st, q, c + R @ (UP * (y + 0.0008)), Rf, ring if k % 2 else rim)


def lagan_upright(st, c, r, yaw, lean, segs, lod, colors=0):
    """Ляган стоя на ребре (c — точка опоры внизу), лицом к +Z, откинут назад на lean градусов."""
    R = ry(yaw) @ rx(90 - lean)
    cc = Vector(c) + ry(yaw) @ rx(-lean) @ Vector((0, r, 0))
    sets = [("RishtanTurq", "Porcelain", "Cobalt"), ("Cobalt", "Porcelain", "RishtanTurq"),
            ("RishtanTurq", "Cream", "Cobalt"), ("MarketBlue", "Porcelain", "Gold")]
    rim, face, ring = sets[colors % len(sets)]
    lagan(st, cc - R @ (UP * (r * 0.08)), r, R, segs, rim, face, ring, lod)


def choynak(st, c, s, segs, lod, body="Porcelain", pat="Cobalt"):
    """Чайник «пахта»: белый, кобальтовый пояс-узор (коробочки хлопка), носик, ручка-дуга, крышка."""
    c = Vector(c)
    prof = [(0.045 * s, 0), (0.07 * s, 0.03 * s), (0.075 * s, 0.06 * s), (0.06 * s, 0.09 * s), (0.035 * s, 0.1 * s),
            (0.03 * s, 0.11 * s), (0.0, 0.115 * s)]

    def mi(b, i):
        if lod < 2 and b == 1 and i % 2 == 0:
            return pat
        if b in (3, 5):
            return pat
        return None
    lathe(st, c, prof, segs, body, mi_fn=mi)
    if lod < 2:
        ball(st, c + UP * 0.12 * s, 0.01 * s, 4, 3, pat)
    rod(st, c + Vector((0, 0.04 * s, 0.06 * s)), c + Vector((0, 0.095 * s, 0.11 * s)), 0.012 * s, 4, body, r1=0.006 * s)
    if lod < 2:
        chain(st, arc_pts(c + Vector((0, 0.06 * s, -0.06 * s)), ry(90), 0.035 * s, -70, 90, 4), 0.006 * s, 4, pat)


def kumgan(st, c, s, segs, lod, key="Copper", accent="Gold"):
    """Кумган: груша на ножке, длинная шея, носик, ручка."""
    c = Vector(c)
    prof = [(0.05 * s, 0), (0.04 * s, 0.03 * s), (0.08 * s, 0.09 * s), (0.085 * s, 0.14 * s), (0.05 * s, 0.2 * s),
            (0.025 * s, 0.27 * s), (0.035 * s, 0.31 * s), (0.0, 0.32 * s)]
    lathe(st, c, prof, segs, [key, key, accent, key, key, key, accent])
    rod(st, c + Vector((0, 0.11 * s, 0.07 * s)), c + Vector((0, 0.27 * s, 0.15 * s)), 0.012 * s, 4, key, r1=0.006 * s)
    if lod < 2:
        chain(st, arc_pts(c + Vector((0, 0.2 * s, -0.06 * s)), ry(90), 0.07 * s, -80, 90, 5, sx=0.6), 0.007 * s, 4, key)


def jar(st, c, r, h, segs, body, lid="Gold", label=None, fill=None):
    """Банка: тело body, крышка lid, поясок-этикетка label."""
    prof = [(r * 0.95, 0), (r, h * 0.1), (r, h * 0.85), (r * 0.75, h * 0.95), (r * 0.78, h * 0.97), (r * 0.78, h * 1.08),
            (0, h * 1.1)]
    keys = [body, body, body, lid, lid, lid]

    def mi(b, i):
        return label if (label and b == 1 and i % 3 != 0) else None
    lathe(st, c, prof, segs, keys, mi_fn=mi if label else None)


def samsa(st, c, s, yaw, lod):
    """Самса-треугольник: трёхгранная «подушка» с гребнем."""
    prof = [(0.07 * s, 0), (0.075 * s, 0.012 * s), (0.06 * s, 0.03 * s), (0.02 * s, 0.042 * s), (0, 0.044 * s)]
    lathe(st, c, prof, 3, ["SamsaCrust", "SamsaCrust", "NonCrust", "NonCrust"], R=ry(yaw))
    if lod == 0:
        ball(st, Vector(c) + UP * 0.045 * s, 0.006 * s, 3, 2, "Cream")


def pumpkin(st, c, r, segs, key="Orange", rib="Kuraga", lod=0):
    c = Vector(c)
    prof = [(0.0, 0), (r * 0.6, r * 0.12), (r, r * 0.55), (r * 0.85, r * 1.05), (r * 0.3, r * 1.2), (0, r * 1.15)]
    lathe(st, c, prof, segs, key, mi_fn=lambda b, i: rib if i % 2 else None)
    if lod < 2:
        rod(st, c + UP * r * 1.1, c + UP * r * 1.35 + X * r * 0.08, r * 0.08, 4, "Stem")


def crystal_cluster(st, c, s, rnd, n, key="Navvot"):
    """Новвот: друза сахарных кристаллов (вытянутые октаэдры веером)."""
    c = Vector(c)
    for k in range(n):
        a = 2 * math.pi * k / n + rnd.uniform(-0.3, 0.3)
        rr = rnd.uniform(0.2, 0.6) * s * 0.06
        hgt = rnd.uniform(0.7, 1.2) * s
        gem(st, c + Vector((math.cos(a) * rr, 0.035 * hgt, math.sin(a) * rr)), 0.02 * s, key, scale=(1, 2.0 * hgt / s, 1))
    gem(st, c + UP * 0.045 * s, 0.025 * s, key, scale=(1, 2.2, 1))


def doppi(st, c, s, yaw, lod, base="DoppiBlack", motif="Porcelain"):
    """Тюбетейка-дўппи: квадратная в плане (4 грани), белые «перчики»-калампир на каждой грани."""
    c = Vector(c)
    h, r = 0.075 * s, 0.11 * s
    prof = [(r, 0), (r, h), (r * 0.8, h * 1.25), (0, h * 1.35)]
    lathe(st, c, prof, 4, base, R=ry(yaw), phase=math.pi / 4)
    if lod == 0:
        for k in range(4):
            Rf = ry(yaw + 90 * k)
            d = r * 0.707 + 0.002  # расстояние до грани квадрата
            for x in (-0.35, 0.35):
                plane_poly(st, [(x * r, 0.015 * s), (x * r + 0.02 * s, 0.045 * s), (x * r, 0.065 * s), (x * r - 0.012 * s, 0.04 * s)],
                           c, Rf, motif, off=d)
            plane_poly(st, [(-r * 0.7, h - 0.006 * s), (r * 0.7, h - 0.006 * s), (r * 0.7, h), (-r * 0.7, h)], c, Rf, motif, off=d)


def chapan(st, top, yaw, s, lod, stripes=("ClothBlue", "Bordo", "ClothGreen", "Gold"), lining="ClothRed"):
    """Чапан на плечиках: полосатый халат (T-силуэт), рукава вниз, окантовка. top — точка крючка."""
    top = Vector(top)
    R = ry(yaw)
    w, h, t = 0.62 * s, 1.05 * s, 0.05 * s
    sh = top - UP * 0.09 * s  # плечи
    n = 8 if lod == 0 else (4 if lod == 1 else 1)
    for i in range(n):
        x0 = -w / 2 + w * i / n
        x1 = x0 + w / n
        flare = 0.06 * s
        pts = [(x0 * (1 + flare * 0) - (flare if i == 0 else 0), -h), (x1 + (flare if i == n - 1 else 0), -h), (x1, 0), (x0, 0)]
        plane_slab(st, pts, sh, R, stripes[i % len(stripes)], t, side_key=lining)
    # рукава
    for sgn in (-1, 1):
        Rs = R @ rz(sgn * 18)
        p = sh + R @ Vector((sgn * (w / 2 + 0.03 * s), -0.02 * s, 0))
        plane_slab(st, [(-0.08 * s, -0.55 * s), (0.08 * s, -0.55 * s), (0.08 * s, 0), (-0.08 * s, 0)], p, Rs,
                   stripes[(1 if sgn > 0 else 2) % len(stripes)], t * 0.9, side_key=lining)
    if lod < 2:  # окантовка по борту и вороту
        plane_poly(st, [(-0.03 * s, -h), (0.03 * s, -h), (0.03 * s, 0), (-0.03 * s, 0)], sh, R, lining, off=t / 2 + 0.002)
        # плечики и крючок
        rod(st, sh + R @ Vector((-w / 2, 0.01, -0.0)), sh + R @ Vector((w / 2, 0.01, 0)), 0.012, 4, "WoodMid")
        chain(st, [sh + UP * 0.01, top, top + R @ Vector((0.03, 0.02, 0))], 0.004, 3, "Metal")


def knife(st, base, R, s, lod, handle="DoppiBlack", bolster="Gold"):
    """Нож-пчак (Чуст): рукоять от base вдоль локальной +Y, клинок с подъёмом острия. R — плоскость клинка."""
    base = Vector(base)
    hl, bl = 0.11 * s, 0.17 * s
    plane_slab(st, [(-0.011 * s, 0), (0.011 * s, 0), (0.013 * s, hl), (-0.013 * s, hl)], base, R, handle, 0.016 * s)
    if lod < 2:
        plane_slab(st, [(-0.015 * s, hl), (0.015 * s, hl), (0.015 * s, hl + 0.012 * s), (-0.015 * s, hl + 0.012 * s)],
                   base, R, bolster, 0.02 * s)
    y0 = hl + 0.012 * s
    blade = [(-0.014 * s, y0), (0.016 * s, y0), (0.02 * s, y0 + bl * 0.55), (0.012 * s, y0 + bl * 0.9), (-0.006 * s, y0 + bl),
             (-0.012 * s, y0 + bl * 0.7)]
    plane_slab(st, blade, base, R, "Silver", 0.004 * s)


def necklace(st, c, R, w, drop, n, keys, r):
    """Бусы: n бусин по провисающей дуге в плоскости R (ширина w, провис drop)."""
    c = Vector(c)
    for k in range(n):
        t = k / (n - 1) * 2 - 1
        p = c + R @ Vector((t * w / 2, -drop * (1 - t * t), 0))
        gem(st, p, r, keys[k % len(keys)])


def flower_bunch(st, c, s, n, rnd, heads, lod):
    """Букет: стебли веером + головки (октаэдр/«звезда»)."""
    c = Vector(c)
    for k in range(n):
        a = 2 * math.pi * k / n + rnd.uniform(-0.3, 0.3)
        rr = rnd.uniform(0.3, 1.0) * 0.07 * s
        top = c + Vector((math.cos(a) * rr * 1.6, rnd.uniform(0.32, 0.42) * s, math.sin(a) * rr * 1.6))
        if lod == 0:
            rod(st, c + Vector((math.cos(a) * rr * 0.4, 0, math.sin(a) * rr * 0.4)), top, 0.005 * s, 3, "Leaf", cap=False)
        key = heads[k % len(heads)]
        if lod == 0 and k % 3 == 0:  # «ромашка» — плоская звезда + жёлтый центр
            Rf = rx(-80 + rnd.uniform(-10, 10))
            pts = []
            for i in range(10):
                rad = (0.04 if i % 2 == 0 else 0.018) * s
                ang = math.pi * i / 5
                pts.append((math.cos(ang) * rad, math.sin(ang) * rad))
            plane_slab(st, pts, top, Rf, key, 0.006 * s)
            gem(st, top + UP * 0.006 * s, 0.012 * s, "PepperYellow")
        else:
            gem(st, top, 0.032 * s, key, scale=(1, 0.8, 1))
    if lod < 2:
        gem(st, c + UP * 0.16 * s, 0.07 * s, "LeafBright", scale=(1.1, 1.3, 1.1))


def sack(st, c, r, h, segs, fill, rnd=None, lod=0, top_items=None):
    """Открытый мешок с подвёрнутым краем и горкой содержимого fill."""
    c = Vector(c)
    prof = [(r * 0.85, 0), (r, 0.08), (r * 1.03, h * 0.7), (r * 0.96, h), (r * 1.1, h + 0.04), (r * 0.95, h + 0.02)]
    lathe(st, c, prof, segs, "Burlap", cap_top=False)
    lathe(st, c + UP * (h + 0.02), [(r * 0.95, 0), (r * 0.7, 0.06), (0, 0.09)], segs, fill, cap_bottom=False)


def carpet_roll(st, p0, p1, r, segs, body, edge, lod):
    """Свёрнутый ковёр: цилиндр body, торцы — спираль-кольца edge."""
    rod(st, p0, p1, r, segs, body)
    if lod < 2:
        p0, p1 = Vector(p0), Vector(p1)
        d = (p1 - p0).normalized()
        q = d.to_track_quat("Z", "Y").to_matrix()
        for p, Rq in ((p0, q @ rx(180)), (p1, q)):
            plane_ring(st, p, r * 0.45, r * 0.7, segs, edge, Rq, off=0.002)
            plane_ring(st, p, r * 0.88, r * 0.98, segs, edge, Rq, off=0.002)
