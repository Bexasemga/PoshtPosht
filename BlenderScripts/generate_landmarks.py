"""Памятники (2026-12-22): медресе Кукельдаш (портал, лоджии, двор с худжрами) и мечеть Ходжа Ахрор Вали (айван, купола).

  Blender -b -P generate_landmarks.py -- stats
  Blender -b -P generate_landmarks.py -- export [Kukeldash Mosque]     -> Art/Models/Environment/Landmarks/SM_<Имя>.fbx

Pivot — центр здания на земле, «лицо» +Z (к базару). Габариты — как у коллайдеров ChorsuGreyboxBuilder.BuildKukeldash/BuildMosque:
меняя размеры здесь, менять и там. Орнамент только геометрический: ни надписей, ни подражания письму на религиозных зданиях.
Рисунок майолики и кирпича даёт шейдер Posht/Surface по ключу палитры, поэтому UV не нужны.
"""
import math
import os
import sys
import zlib

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from mathutils import Vector  # noqa: E402

import generate_props as P  # noqa: E402
import posht_lib as L  # noqa: E402
from generate_chorsu import UP, arch_left, dir_, right_  # noqa: E402

OUT_DIR = os.path.join(L.UNITY_MODELS, "Environment", "Landmarks")
WALL, TRIM, PLASTER = "SunBrick", "Travertine", "Sand"


def frame(origin, yaw):
    """Плоскость фасада: u вправо (если смотреть ИЗ здания), y вверх, w наружу."""
    o, r, n = Vector(origin), right_(yaw), dir_(yaw)
    return lambda u, y, w=0.0: o + r * u + UP * y + n * w


def nrm(F):
    return F(0, 0, 1) - F(0, 0, 0)


def quad(d, F, u0, u1, y0, y1, w, key):
    d.face([F(u0, y0, w), F(u1, y0, w), F(u1, y1, w), F(u0, y1, w)], d.k(key), out=nrm(F))


def bar(d, F, u0, u1, y0, y1, w0, w1, key):
    """Брусок на фасаде (без задней грани)."""
    n, k = nrm(F), d.k(key)
    ru, up = F(1, 0) - F(0, 0), Vector((0, 1, 0))
    d.face([F(u0, y0, w1), F(u1, y0, w1), F(u1, y1, w1), F(u0, y1, w1)], k, out=n)
    d.face([F(u0, y0, w0), F(u0, y0, w1), F(u0, y1, w1), F(u0, y1, w0)], k, out=-ru)
    d.face([F(u1, y0, w0), F(u1, y0, w1), F(u1, y1, w1), F(u1, y1, w0)], k, out=ru)
    d.face([F(u0, y1, w0), F(u1, y1, w0), F(u1, y1, w1), F(u0, y1, w1)], k, out=up)
    d.face([F(u0, y0, w0), F(u1, y0, w0), F(u1, y0, w1), F(u0, y0, w1)], k, out=-up)


def border(d, F, u0, u1, y0, y1, b, w0, w1, key, bottom=False):
    """П-образная рамка шириной b внутрь от габарита."""
    bar(d, F, u0, u0 + b, y0, y1, w0, w1, key)
    bar(d, F, u1 - b, u1, y0, y1, w0, w1, key)
    bar(d, F, u0 + b, u1 - b, y1 - b, y1, w0, w1, key)
    if bottom:
        bar(d, F, u0 + b, u1 - b, y0, y0 + b, w0, w1, key)


def star8(d, F, u, y, r, w, key, key2=None):
    """Восьмиконечная звезда из двух квадратов (чуть на разной глубине)."""
    for i, rot in enumerate((0.0, math.pi / 4)):
        pts = [F(u + r * math.cos(rot + k * math.pi / 2), y + r * math.sin(rot + k * math.pi / 2), w + 0.004 * i) for k in range(4)]
        d.face(pts, d.k(key), out=nrm(F))
    if key2:
        pts = [F(u + r * 0.42 * math.cos(k * math.pi / 4), y + r * 0.42 * math.sin(k * math.pi / 4), w + 0.009) for k in range(8)]
        d.face(pts, d.k(key2), out=nrm(F))


def arch_wall(d, F, u0, u1, y0, y1, uc, hw, spring, apex, depth, key, key_in, key_back=None, w=0.0):
    """Стена с проёмом-аркой: плоскость, откос на глубину depth, задняя стенка ниши (key_back; None — сквозной проём)."""
    n = (10, 5, 3)[d.lod]
    left = [(uc + u, y) for u, y in arch_left(hw, spring, apex, n)]              # от пяты к вершине
    right = [(2 * uc - u, y) for u, y in left]
    k, nn = d.k(key), nrm(F)
    for side, ue in ((left, u0), (right, u1)):
        us = side[0][0]
        d.face([F(ue, y0, w), F(us, y0, w)] + [F(u, y, w) for u, y in side] + [F(uc, y1, w), F(ue, y1, w)], k, out=nn)
    contour = [(left[0][0], y0)] + left + list(reversed(right))[1:] + [(right[0][0], y0)]
    mid = F(uc, (y0 + spring) / 2, w)
    ki = d.k(key_in)
    for (ua, ya), (ub, yb) in zip(contour, contour[1:]):
        c = (F(ua, ya, w) + F(ub, yb, w)) / 2
        d.face([F(ua, ya, w), F(ub, yb, w), F(ub, yb, w - depth), F(ua, ya, w - depth)], ki, out=mid - c)
    if key_back:
        d.face([F(u, y, w - depth) for u, y in contour], d.k(key_back), out=nn)
    return left, right


def spandrels(d, F, left, right, u0, u1, y1, w, key):
    """Тимпаны над аркой: майолика между дугой и рамкой."""
    k, nn = d.k(key), nrm(F)
    uc = (left[-1][0])
    for side, ue in ((left, u0), (right, u1)):
        d.face([F(ue, side[0][1], w)] + [F(u, y, w) for u, y in side] + [F(uc, y1, w), F(ue, y1, w)], k, out=nn)


def lattice(d, F, u0, u1, y0, y1, w, key="WoodDark", nu=5, ny=6):
    """Панджара: решётка из диагональных реек перед тёплым окном."""
    quad(d, F, u0, u1, y0, y1, w, "WindowLit")
    border(d, F, u0 - 0.08, u1 + 0.08, y0 - 0.08, y1 + 0.08, 0.1, w, w + 0.07, "WoodDark", bottom=True)
    if d.lod:
        return
    for i in range(1, nu):
        u = u0 + (u1 - u0) * i / nu
        bar(d, F, u - 0.02, u + 0.02, y0, y1, w, w + 0.035, key)
    for j in range(1, ny):
        y = y0 + (y1 - y0) * j / ny
        bar(d, F, u0, u1, y - 0.02, y + 0.02, w, w + 0.04, key)
    for i in range(nu):
        for j in range(ny):
            star8(d, F, u0 + (u1 - u0) * (i + 0.5) / nu, y0 + (y1 - y0) * (j + 0.5) / ny, 0.075, w + 0.03, key)


def door(d, F, u, y0, w2, h, w):
    """Резная двустворчатая дверь."""
    quad(d, F, u - w2, u + w2, y0, y0 + h, w, "WoodDark")
    border(d, F, u - w2 - 0.12, u + w2 + 0.12, y0, y0 + h + 0.14, 0.14, w, w + 0.09, "WoodMid")
    if d.lod:
        return
    bar(d, F, u - 0.025, u + 0.025, y0, y0 + h, w, w + 0.05, "WoodMid")
    for s in (-1, 1):
        for j in range(3):
            yc = y0 + h * (j + 0.5) / 3
            border(d, F, u + s * w2 / 2 - w2 * 0.36, u + s * w2 / 2 + w2 * 0.36, yc - h * 0.13, yc + h * 0.13, 0.035, w, w + 0.03, "WoodMid", bottom=True)
            star8(d, F, u + s * w2 / 2, yc, w2 * 0.22, w + 0.012, "WoodMid", "WoodDark")
        d.sp(tuple(F(u + s * 0.1, y0 + h * 0.5, w + 0.06)), 0.035, "Gold", segs=8, rings=5)


def dome(d, c, r, h, key, ribs=0, drum=0.0, drum_key="Cobalt"):
    """Купол тимуридского профиля (лёгкая «луковка») на барабане с майоликой; ribs — число рёбер-гофров."""
    x, y, z = c
    segs = max(16, (ribs * 2 if d.lod == 0 else ribs) or (32, 20, 12)[d.lod])
    rows = (16, 9, 5)[d.lod]
    if drum > 0:
        d.cyl_y((x, y, z), r * 0.97, drum, segs, WALL, cap=False)
        bands = ((0.12, 0.2, "Turquoise"), (0.3, 0.72, drum_key), (0.8, 0.9, "Turquoise"))
        for a, b, k in bands:
            d.cyl_y((x, y + drum * a, z), r * 0.985, drum * (b - a), segs, k, cap=False)
        d.cyl_y((x, y + drum - 0.02, z), r * 1.05, 0.22, segs, TRIM)
        if d.lod == 0:
            for i in range(24):                                                  # восьмиконечные звёзды по барабану
                a = i * 15.0
                F = frame(Vector((x, y, z)) + dir_(a) * (r * 0.99), a)
                star8(d, F, 0, drum * 0.51, drum * 0.13, 0.02, "ClothWhite", "Honey")
        y += drum + 0.2
    prof = []
    for i in range(rows + 1):
        t = i / rows
        a = t * math.pi / 2
        rr = r * (math.cos(a) ** 0.82) * (1 + 0.07 * math.sin(min(1.0, t * 2.4) * math.pi))
        prof.append((rr if i < rows else 0.0, h * (math.sin(a) ** 1.08) + (0.05 * h * t ** 6)))
    k = d.k(key)

    def ring(rr, yy):
        out = []
        for j in range(segs):
            f = 1.0 + (0.028 if (ribs and d.lod == 0 and j % 2 == 0) else 0.0)
            a = 2 * math.pi * j / segs
            out.append(Vector((x + rr * f * math.sin(a), y + yy, z + rr * f * math.cos(a))))
        return out
    rs = [ring(*p) for p in prof[:-1]]
    top = Vector((x, y + prof[-1][1], z))
    for i in range(len(rs)):
        for j in range(segs):
            j2 = (j + 1) % segs
            m = (rs[i][j] + rs[i][j2]) / 2 - Vector((x, y - h * 0.1, z))
            if i + 1 < len(rs):
                d.face([rs[i][j], rs[i][j2], rs[i + 1][j2], rs[i + 1][j]], k, out=m)
            else:
                d.face([rs[i][j], rs[i][j2], top], k, out=m)
    d.cyl_y((x, top.y - 0.1, z), 0.09, 0.9, 8, "Gold", r1=0.04)                  # куббa — золочёное навершие
    if d.lod < 2:
        for dy, rr in ((0.35, 0.22), (0.72, 0.15), (0.98, 0.09)):
            d.sp((x, top.y + dy, z), rr, "Gold", segs=d.seg(12), rings=(8, 5, 4)[d.lod])


def tower(d, x, z, r, h, yaw_open=None):
    """Угловая башня-гульдаста: сужается, пояса майолики спиралью ромбов, фонарь с куполком."""
    s = d.seg(24)
    d.cyl_y((x, 0, z), r * 1.12, 0.8, s, "Stone", r1=r * 1.04)
    d.cyl_y((x, 0.8, z), r, h - 0.8, s, WALL, r1=r * 0.84, cap=False)
    for a, b, k in ((0.10, 0.13, "Turquoise"), (0.40, 0.43, "Turquoise"), (0.46, 0.56, "Cobalt"), (0.59, 0.62, "Turquoise"), (0.88, 0.96, "RishtanTurq")):
        rr = r * (1 - 0.16 * a) + 0.03
        d.cyl_y((x, h * a, z), rr, h * (b - a), s, k, r1=r * (1 - 0.16 * b) + 0.03, cap=False)
    if d.lod == 0:
        n = 12
        for i in range(n):                                                       # ромбы между поясами, со сдвигом по рядам
            for j, t in enumerate((0.18, 0.25, 0.32, 0.68, 0.75, 0.82)):
                a = (i + (j % 2) * 0.5) * 360.0 / n
                rr = r * (1 - 0.16 * t) + 0.02
                F = frame(Vector((x, 0, z)) + dir_(a) * rr, a)
                star8(d, F, 0, h * t, 0.3, 0.015, ("Turquoise", "Cobalt", "ClothWhite")[(i + j) % 3], "Honey")
    top = h
    d.cyl_y((x, top, z), r * 0.98, 0.3, s, TRIM)
    if d.lod == 0:                                                               # сталактитовый карниз
        for j, (ro, yy) in enumerate(((0.88, -0.45), (0.94, -0.22))):
            for i in range(20):
                a = (i + j * 0.5) * 18.0
                p = Vector((x, top + yy, z)) + dir_(a) * (r * ro)
                d.bx(tuple(p), (0.3, 0.24, 0.24), "Cream" if (i + j) % 2 else "Turquoise", yaw=a)
    with d.at((x, 0, z)):
        pass
    if d.lod < 2:
        for i in range(8):
            p = Vector((x, top + 0.3, z)) + dir_(i * 45.0) * (r * 0.62)
            d.cyl_y(tuple(p), 0.12, 1.5, d.seg(8), TRIM)
    else:
        d.cyl_y((x, top + 0.3, z), r * 0.6, 1.5, s, TRIM)
    d.cyl_y((x, top + 1.8, z), r * 0.78, 0.2, s, TRIM)
    dome(d, (x, top + 2.0, z), r * 0.66, r * 0.8, "Turquoise", ribs=16)


def roof(d, x0, x1, z0, z1, y, key="Sand"):
    d.face([(x0, y, z0), (x1, y, z0), (x1, y, z1), (x0, y, z1)], d.k(key), out=(0, 1, 0))


def parapet(d, F, u0, u1, y, key=WALL):
    bar(d, F, u0, u1, y, y + 0.55, -0.45, 0.0, key)
    bar(d, F, u0, u1, y + 0.55, y + 0.68, -0.5, 0.07, TRIM)


def bay(d, F, uc, w2, y0, y1, depth, kind, tint):
    """Ячейка аркады: ниша с рамкой, тимпаном и дверью (hujra) или панджарой (window)."""
    u0, u1 = uc - w2, uc + w2
    H = y1 - y0
    hw = w2 - 0.62
    spring, apex = y0 + H * 0.52, y0 + H * 0.52 + hw * 1.22
    left, right = arch_wall(d, F, u0, u1, y0, y1, uc, hw, spring, apex, depth, WALL, PLASTER, "Cream")
    top = min(y1 - 0.42, apex + 0.28)
    if d.lod < 2:
        spandrels(d, F, left, right, uc - hw - 0.02, uc + hw + 0.02, top, 0.015, tint)
        border(d, F, uc - hw - 0.24, uc + hw + 0.24, y0, top + 0.22, 0.22, 0.0, 0.06, "Turquoise")
    if d.lod == 0:
        yy = (apex + top) / 2
        for s in (-1, 1):
            star8(d, F, uc + s * hw * 0.68, spring + (apex - spring) * 0.92, 0.26, 0.022, "Honey", "ClothWhite")
    B = lambda u, y, w=0.0: F(u, y, w - depth)
    if kind == "hujra":
        door(d, B, uc, y0 + 0.12, 0.55, 1.95, 0.012)
        lattice(d, B, uc - 0.42, uc + 0.42, y0 + 2.45, min(apex - 0.55, y0 + 3.3), 0.012, nu=3, ny=3)
    else:
        lattice(d, B, uc - hw * 0.55, uc + hw * 0.55, y0 + 0.75, spring + 0.25, 0.012, nu=4, ny=6)
        bar(d, F, uc - hw, uc + hw, y0 + 0.0, y0 + 0.08, -depth, 0.03, TRIM)
        for i in range((9, 5, 0)[d.lod]):                                        # перила лоджии
            u = uc - hw + 2 * hw * (i + 0.5) / (9, 5, 1)[d.lod]
            bar(d, F, u - 0.03, u + 0.03, y0 + 0.08, y0 + 0.85, -0.1, -0.04, "TealDeep")
        if d.lod < 2:
            bar(d, F, uc - hw, uc + hw, y0 + 0.85, y0 + 0.93, -0.13, -0.01, "TealDeep")


def pishtaq(d, F, W, H, hw, spring, apex, depth, back, passage):
    """Портал: плита 2W×H, большая арка со звёздным полукуполом, рамы майолики. passage=(полуширина, пята, вершина) — проход."""
    left, right = arch_wall(d, F, -W, W, 0, H, 0, hw, spring, apex, depth, WALL, PLASTER, None)
    # внешняя рама: три пояса
    border(d, F, -W + 0.25, W - 0.25, 0.9, H - 0.5, 0.3, 0.0, 0.1, "Turquoise")
    border(d, F, -W + 0.75, W - 0.75, 0.9, H - 1.0, 1.5, 0.0, 0.05, "Cobalt")
    border(d, F, -W + 2.45, W - 2.45, 0.9, H - 2.7, 0.3, 0.0, 0.1, "Turquoise")
    spandrels(d, F, left, right, -hw - 0.05, hw + 0.05, min(H - 3.05, apex + 1.0), 0.03, "MarketBlue")
    bar(d, F, -W, W, 0.0, 0.9, 0.0, 0.14, "Stone")
    if d.lod == 0:                                                               # гирих по широкому поясу
        for s in (-1, 1):
            m = int((H - 3.4) / 1.25)
            for j in range(m):
                y = 1.7 + j * (H - 3.9) / (m - 1)
                star8(d, F, s * (W - 1.5), y, 0.52, 0.06, ("ClothWhite", "RishtanTurq")[j % 2], "Honey")
                if j < m - 1:
                    star8(d, F, s * (W - 1.5), y + 0.5 * (H - 3.9) / (m - 1), 0.17, 0.058, "Honey")
        m = int(2 * (W - 2.4) / 1.25)
        for i in range(m):
            u = -(W - 2.75) + i * 2 * (W - 2.75) / (m - 1)
            star8(d, F, u, H - 1.75, 0.52, 0.06, ("RishtanTurq", "ClothWhite")[i % 2], "Honey")
        for s in (-1, 1):                                                        # солнца в тимпанах — розетки, без ликов
            u, y = s * hw * 0.74, spring + (apex - spring) * 0.92
            star8(d, F, u, y, 0.95, 0.036, "Honey", "Cobalt")
            star8(d, F, u, y, 0.36, 0.05, "ClothWhite", "PepperRed")
        n = 40                                                                   # витой жгут по арке
        big = [(u, y) for u, y in arch_left(hw, spring, apex, 14)]
        path = [(-hw, 0.9)] + big + [(-u, y) for u, y in reversed(big)][1:] + [(hw, 0.9)]
        for (ua, ya), (ub, yb) in zip(path, path[1:]):
            d.tb(tuple(F(ua, ya, 0.06)), tuple(F(ub, yb, 0.06)), 0.12, 8, "Turquoise")
    # задняя стенка ниши с проходом и окном-панджарой
    B = lambda u, y, w=0.0: F(u, y, w - depth)
    n = (10, 5, 3)[d.lod]
    pw, ps, pa = passage
    yt = pa + 1.0
    pl, pr = arch_wall(d, B, -hw, hw, 0, yt, 0, pw, ps, pa, back, PLASTER, "Cream", None)
    spandrels(d, B, pl, pr, -pw - 0.05, pw + 0.05, pa + 0.35, 0.02, "RishtanTurq")
    border(d, B, -pw - 0.35, pw + 0.35, 0, pa + 0.7, 0.3, 0.0, 0.08, "Turquoise")
    cont = [(-hw, yt), (hw, yt), (hw, spring)] + [(-u, y) for u, y in arch_left(hw, spring, apex, n)] + list(reversed(arch_left(hw, spring, apex, n)))[1:]
    if yt < spring:
        d.face([B(u, y) for u, y in cont], d.k("Cream"), out=nrm(F))
    lattice(d, B, -1.5, 1.5, yt + 0.7, yt + 3.3, 0.02, nu=6, ny=5)
    for s in (-1, 1):
        lattice(d, B, s * (hw - 1.35) - 0.55, s * (hw - 1.35) + 0.55, 1.4, 3.6, 0.02, nu=3, ny=5)
    # сталактиты (мукарнас) в верху ниши: ярусы выступающих граней
    if d.lod < 2:
        tiers = (7, 3)[d.lod]
        c0, rr = None, None
        for t in range(tiers):
            y = spring + (apex - spring) * (0.08 + 0.8 * t / tiers)
            # полуширина арки на этой высоте
            pts = arch_left(hw, spring, apex, 30)
            ua = min(pts, key=lambda q: abs(q[1] - y))[0]
            cnt = max(4, int(abs(ua) * 2 / 0.75))
            out = depth * (0.12 + 0.62 * t / tiers)
            for i in range(cnt):
                u0 = ua + 2 * abs(ua) * i / cnt
                u1 = ua + 2 * abs(ua) * (i + 1) / cnt
                um = (u0 + u1) / 2
                hh = (apex - spring) * 0.86 / tiers
                key = ("Cream", "RishtanTurq", "ClothWhite", "Turquoise")[(i + t) % 4]
                a, b, c = B(u0, y + hh, out), B(u1, y + hh, out), B(um, y, max(0.02, out - 0.3))
                tip = B(um, y + hh, out + 0.28)
                k = d.k(key)
                d.face([a, tip, c], k, out=nrm(F) - (F(1, 0) - F(0, 0)) * 0.6)
                d.face([tip, b, c], k, out=nrm(F) + (F(1, 0) - F(0, 0)) * 0.6)
                d.face([a, b, tip], k, out=(0, 1, 0))
                d.face([a, b, B(um, y + hh, max(0.02, out - 0.3)), ], k, out=(0, -1, 0))
    return left, right


# ======================================================================== медресе Кукельдаш
K_X, K_Z, K_H, K_WING = 30.0, 16.0, 12.0, 6.0        # полугабариты, высота фасада, глубина крыла
K_YARD_H = 6.0                                       # высота дворовых крыльев
PASS = (1.9, 3.0, 5.0)                               # проход: полуширина, пята, вершина


def kukeldash(d):
    lod = d.lod
    # --- главный фасад +Z: два яруса лоджий по 5 ячеек с каждой стороны портала
    F = frame((0, 0, K_Z), 0)
    for s in (-1, 1):
        n, u0, u1 = 5, 9.0, 28.0
        w2 = (u1 - u0) / n / 2
        for i in range(n):
            uc = s * (u0 + w2 * (2 * i + 1))
            bay(d, F, uc, w2, 0.6, 6.0, 1.5, "hujra", ("MarketBlue", "Cobalt")[i % 2])
            bay(d, F, uc, w2, 6.4, 11.6, 1.5, "window", ("Cobalt", "MarketBlue")[i % 2])
        a, b = (s * u0, s * K_X) if s > 0 else (s * K_X, s * u0)
        bar(d, F, a, b, 0.0, 0.6, -0.2, 0.12, "Stone")
        bar(d, F, a, b, 6.0, 6.4, -0.05, 0.08, "RishtanTurq")
        bar(d, F, a, b, 11.6, K_H, -0.05, 0.08, "RishtanTurq")
        quad(d, F, *((28.0, 30.0) if s > 0 else (-30.0, -28.0)), 0.6, 11.6, 0.0, WALL)
        parapet(d, F, a, b, K_H)
    # портал: плита вынесена на 3 м вперёд
    PF = frame((0, 0, K_Z + 3.0), 0)
    pishtaq(d, PF, 9.0, 22.0, 5.6, 9.5, 17.0, 3.6, 0.6, PASS)
    for s in (-1, 1):                                                            # бока и тыл портала
        G = frame((s * 9.0, 0, K_Z + 1.0), 90.0 * s)
        quad(d, G, -2.0, 2.0, 0, 22.0, 0.0, WALL)
        for y in (6.5, 13.0, 18.0):
            if lod < 2:
                border(d, G, -1.5, 1.5, y - 4.6, y, 0.2, 0, 0.05, "Turquoise", bottom=True)
        d.cyl_y((s * 9.0, 0, K_Z + 3.0), 0.42, 22.6, d.seg(12), "RishtanTurq", r1=0.36)
        d.cyl_y((s * 9.0, 22.6, K_Z + 3.0), 0.55, 0.25, d.seg(12), TRIM)
        dome(d, (s * 9.0, 22.85, K_Z + 3.0), 0.5, 0.65, "Turquoise")
    BK = frame((0, 0, K_Z - 1.0), 180)
    quad(d, BK, -9.0, 9.0, K_H, 22.0, 0.0, WALL)
    bar(d, PF, -9.0, 9.0, 22.0, 22.5, -4.0, 0.12, TRIM)
    # --- наружные стены: глухие, с нишами и поясом
    for yaw, half, dist in ((90.0, K_Z, K_X), (270.0, K_Z, K_X), (180.0, K_X, K_Z)):
        S = frame(dir_(yaw) * dist, yaw)
        h = K_YARD_H + 1.0
        n = int(half * 2 / 4.6)
        w2 = (half * 2 - 5.0) / n / 2
        for i in range(n):
            uc = -half + 2.5 + w2 * (2 * i + 1)
            if lod < 2:
                l_, r_ = arch_wall(d, S, uc - w2, uc + w2, 0.5, h, uc, w2 - 0.7, 3.6, 5.4, 0.45, WALL, WALL, PLASTER)
                border(d, S, uc - w2 + 0.4, uc + w2 - 0.4, 0.5, 6.0, 0.14, 0, 0.04, "Turquoise")
            else:
                quad(d, S, uc - w2, uc + w2, 0.5, h, 0.0, WALL)
        for a, b in ((-half, -half + 2.5), (half - 2.5, half)):
            quad(d, S, a, b, 0.5, h, 0.0, WALL)
        bar(d, S, -half, half, 0, 0.5, -0.2, 0.1, "Stone")
        parapet(d, S, -half, half, h)
    # --- двор: худжры по периметру, в середине каждой стороны — айван
    ix, iz0, iz1 = K_X - K_WING, -(K_Z - K_WING), K_Z - K_WING                   # 24 × (−10..10)
    for yaw, half, org in ((180.0, ix, (0, 0, iz1)), (0.0, ix, (0, 0, iz0)), (270.0, iz1, (ix, 0, 0)), (90.0, iz1, (-ix, 0, 0))):
        Y = frame(org, yaw)
        ai = 3.2                                                                 # полуширина айвана
        n = int((half - ai) / 4.0)
        w2 = (half - ai) / n / 2
        front = yaw == 180.0
        for s in (-1, 1):
            for i in range(n):
                bay(d, Y, s * (ai + w2 * (2 * i + 1)), w2, 0.35, K_YARD_H, 1.3, "hujra", ("MarketBlue", "Cobalt", "RishtanTurq")[i % 3])
            a, b = (ai, half) if s > 0 else (-half, -ai)
            bar(d, Y, a, b, 0, 0.35, -0.2, 0.35, "Stone")
            parapet(d, Y, a, b, K_YARD_H)
        hh = 8.6
        if front:                                                                # проход из портала
            l_, r_ = arch_wall(d, Y, -ai, ai, 0, hh, 0, PASS[0], PASS[1], PASS[2], 0.6, WALL, "Cream", None)
        else:
            l_, r_ = arch_wall(d, Y, -ai, ai, 0, hh, 0, ai - 0.8, 4.0, 6.6, 3.0, WALL, PLASTER, "Cream")
            door(d, lambda u, y, w=0.0, Y=Y: Y(u, y, w - 3.0), 0, 0.02, 0.8, 2.5, 0.012)
            lattice(d, lambda u, y, w=0.0, Y=Y: Y(u, y, w - 3.0), -0.8, 0.8, 3.2, 4.9, 0.012, nu=4, ny=4)
        spandrels(d, Y, l_, r_, -(PASS[0] if front else ai - 0.8) - 0.03, (PASS[0] if front else ai - 0.8) + 0.03, (5.6 if front else 7.0), 0.015, "Cobalt")
        border(d, Y, -ai + 0.15, ai - 0.15, 0.3, hh - 0.4, 0.35, 0, 0.07, "Turquoise")
        bar(d, Y, -ai, ai, hh, hh + 0.3, -1.0, 0.1, TRIM)
        for s in (-1, 1):
            G = lambda u, y, w=0.0, Y=Y, s=s: Y(s * (ai + w), y, -0.5 - u * s)
            quad(d, G, -0.5, 0.5, K_YARD_H, hh, 0.0, WALL)
        Z = lambda u, y, w=0.0, Y=Y: Y(-u, y, -1.0 - w)
        quad(d, Z, -ai, ai, K_YARD_H, hh, 0.0, WALL)
    # проход: стены и свод между порталом и двором
    z0, z1 = iz1 - 0.6, K_Z - 0.6 - 0.6
    pts = [(-PASS[0], 0.0)] + arch_left(*PASS, (8, 5, 3)[lod]) + [(-u, y) for u, y in reversed(arch_left(*PASS, (8, 5, 3)[lod]))][1:] + [(PASS[0], 0.0)]
    for (ua, ya), (ub, yb) in zip(pts, pts[1:]):
        c = Vector(((ua + ub) / 2, (ya + yb) / 2, 0))
        d.face([(ua, ya, iz1 + 0.6), (ub, yb, iz1 + 0.6), (ub, yb, z1 + 0.6), (ua, ya, z1 + 0.6)], d.k("Cream"), out=Vector((0, 2.0, 0)) - c)
    # --- кровли
    y2 = K_YARD_H + 1.0
    roof(d, -K_X, K_X, K_Z - K_WING, K_Z, K_H, "Clay")
    BF = frame((0, 0, K_Z - K_WING), 180)                                        # тыл высокого фасада над двором
    quad(d, BF, -K_X, K_X, K_YARD_H, K_H, 0.0, WALL)
    parapet(d, BF, -K_X, K_X, K_H)
    for yaw in (90.0, 270.0):
        S = frame(dir_(yaw) * K_X + Vector((0, 0, 13.0)), yaw)
        quad(d, S, -3.0, 3.0, y2, K_H, 0.0, WALL)
        parapet(d, S, -3.0, 3.0, K_H)
    roof(d, -K_X, K_X, -K_Z, iz0, K_YARD_H, "Clay")
    roof(d, -K_X, -ix, iz0, iz1, K_YARD_H, "Clay")
    roof(d, ix, K_X, iz0, iz1, K_YARD_H, "Clay")
    if lod == 0:                                                                 # куполки над худжрами
        for x in [i * 4.0 - 22 for i in range(12)]:
            dome(d, (x, K_YARD_H - 0.1, -13.0), 1.35, 0.95, "Clay")
        for z in (-7, -3, 3, 7):
            for s in (-1, 1):
                dome(d, (s * 27.0, K_YARD_H - 0.1, z), 1.35, 0.95, "Clay")
    # --- башни и два бирюзовых купола над угловыми залами
    for sx in (-1, 1):
        for sz in (-1, 1):
            tower(d, sx * K_X, sz * K_Z, 2.5 if sz > 0 else 2.1, 15.0 if sz > 0 else 9.0)
        dome(d, (sx * 18.0, K_H, 13.0), 3.0, 3.7, "Turquoise", ribs=32, drum=2.2)


# ======================================================================== мечеть Ходжа Ахрор Вали
M_X, M_Z, M_H, M_AIV = 18.0, 13.0, 10.0, 3.6


def column(d, x, z, y0, y1):
    """Резная деревянная колонна айвана: мраморная база, «кувшин», ствол, сталактитовая капитель."""
    h = y1 - y0
    d.cyl_y((x, y0, z), 0.36, 0.3, 8, "Travertine", r1=0.28)
    d.sp((x, y0 + 0.62, z), 0.27, "WoodDark", segs=d.seg(14), rings=(9, 6, 4)[d.lod], sc=(1, 1.35, 1))
    d.cyl_y((x, y0 + 0.9, z), 0.17, h - 1.9, d.seg(14), "WoodMid", r1=0.125)
    if d.lod == 0:
        for t in (0.0, 0.3, 0.6, 0.98):
            d.cyl_y((x, y0 + 0.9 + (h - 1.95) * t, z), 0.2 - 0.045 * t, 0.07, 14, "WoodDark")
    for j in range(4 if d.lod < 2 else 1):
        w = 0.34 + 0.16 * j if d.lod < 2 else 0.8
        d.bx((x, y1 - 1.0 + (0.25 * (j + 0.5) if d.lod < 2 else 0.5), z), (w, 0.25 if d.lod < 2 else 1.0, w), ("WoodMid", "WoodDark")[j % 2], yaw=45.0 * (j % 2) if d.lod == 0 else 0)


def mosque(d):
    lod = d.lod
    zf = M_Z - M_AIV                                                             # задняя стена айвана
    F = frame((0, 0, zf), 0)
    for s in (-1, 1):                                                            # стена под айваном: 3 окна-ниши
        n, u0, u1 = 3, 6.0, M_X
        w2 = (u1 - u0) / n / 2
        for i in range(n):
            uc = s * (u0 + w2 * (2 * i + 1))
            l_, r_ = arch_wall(d, F, uc - w2, uc + w2, 0.6, 8.6, uc, 1.15, 4.6, 6.2, 0.45, "MilkWall", "Cream", "Cream")
            spandrels(d, F, l_, r_, uc - 1.18, uc + 1.18, 6.5, 0.012, "MarketBlue")
            border(d, F, uc - 1.45, uc + 1.45, 0.6, 6.8, 0.26, 0, 0.06, "RishtanTurq")
            lattice(d, lambda u, y, w=0.0: F(u, y, w - 0.45), uc - 0.85, uc + 0.85, 1.5, 4.7, 0.012, nu=5, ny=9)
        a, b = (u0, u1) if s > 0 else (-u1, -u0)
        bar(d, F, a, b, 0, 0.6, -0.1, 0.1, "Stone")
        # пол айвана и потолок с балками
        x0, x1 = min(a, b), max(a, b)
        d.bx(((x0 + x1) / 2, 0.15, zf + M_AIV / 2 + 0.1), (x1 - x0, 0.3, M_AIV + 0.2), "Travertine")
        d.bx(((x0 + x1) / 2, 8.75, zf + M_AIV / 2 + 0.2), (x1 - x0, 0.3, M_AIV + 0.4), "WoodDark")
        for i in range((12, 6, 0)[lod]):
            x = x0 + (x1 - x0) * (i + 0.5) / (12, 6, 1)[lod]
            d.bx((x, 8.5, zf + M_AIV / 2 + 0.1), (0.2, 0.24, M_AIV + 0.6), "WoodMid")
        for x in (s * 8.2, s * 11.4, s * 14.6, s * 17.6):
            column(d, x, M_Z - 0.35, 0.3, 8.4)
        d.bx(((x0 + x1) / 2, 8.5, M_Z - 0.35), (x1 - x0, 0.36, 0.34), "WoodDark")
        T = frame(((x0 + x1) / 2, 0, M_Z + 0.2), 0)
        hw = (x1 - x0) / 2
        bar(d, T, -hw, hw, 8.9, M_H, -0.6, 0.0, "MilkWall")
        bar(d, T, -hw, hw, 9.1, 9.75, 0.0, 0.05, "Cobalt")
        bar(d, T, -hw, hw, M_H, M_H + 0.18, -0.7, 0.12, TRIM)
        if lod == 0:
            m = 14
            for i in range(m):
                star8(d, T, -hw + 2 * hw * (i + 0.5) / m, 9.42, 0.24, 0.06, ("ClothWhite", "Honey")[i % 2], "RishtanTurq")
    # портал 12×16
    PF = frame((0, 0, M_Z + 2.5), 0)
    pishtaq_m(d, PF)
    for s in (-1, 1):
        G = frame((s * 6.0, 0, M_Z + 0.5), 90.0 * s)
        quad(d, G, -2.0, 2.0, 0, 16.0, 0, "MilkWall")
        G2 = frame((s * 6.0, 0, zf + 0.7), 90.0 * s)
        quad(d, G2, -1.0, 2.0, 0, 16.0, 0, "MilkWall")
    quad(d, frame((0, 0, zf), 180), -6.0, 6.0, M_H, 16.0, 0, "MilkWall")
    d.bx((0, 16.15, (M_Z + 2.5 + zf) / 2), (12.3, 0.3, M_Z + 2.7 - zf), TRIM)
    # глухие стены с нишами-окнами
    for yaw, half, dist, off in ((90.0, (zf + M_Z) / 2, M_X, (zf - M_Z) / 2), (270.0, (zf + M_Z) / 2, M_X, (zf - M_Z) / 2), (180.0, M_X, M_Z, 0.0)):
        S = frame(dir_(yaw) * dist + Vector((0, 0, off)), yaw)
        n = 5 if yaw != 180.0 else 7
        w2 = half / n
        for i in range(n):
            uc = -half + w2 * (2 * i + 1)
            l_, r_ = arch_wall(d, S, uc - w2, uc + w2, 0.6, M_H, uc, 1.1, 5.0, 6.6, 0.4, "MilkWall", "Cream", "Cream")
            spandrels(d, S, l_, r_, uc - 1.13, uc + 1.13, 6.9, 0.012, ("MarketBlue", "RishtanTurq")[i % 2])
            border(d, S, uc - 1.4, uc + 1.4, 0.6, 7.2, 0.25, 0, 0.05, "Turquoise")
            lattice(d, lambda u, y, w=0.0, S=S: S(u, y, w - 0.4), uc - 0.8, uc + 0.8, 1.8, 5.0, 0.012, nu=4, ny=8)
        bar(d, S, -half, half, 0, 0.6, -0.1, 0.12, "Stone")
        bar(d, S, -half, half, 8.4, 9.2, 0, 0.05, "Cobalt")
        parapet(d, S, -half, half, M_H, "MilkWall")
    roof(d, -M_X, M_X, -M_Z, M_Z, M_H, "Clay")
    dome(d, (0, M_H, -2.5), 7.2, 8.4, "Turquoise", ribs=40, drum=3.0)
    for s in (-1, 1):
        dome(d, (s * 12.6, M_H, -2.5), 3.2, 3.8, "Turquoise", ribs=28, drum=1.5)


def pishtaq_m(d, F=None):
    pishtaq(d, F, 6.0, 16.0, 3.35, 7.0, 11.6, 2.6, 0.5, (1.3, 2.6, 4.1))
    # резные ворота закрывают проход: внутрь мечети игра не ведёт
    B = lambda u, y, w=0.0: F(u, y, w - 3.1)
    quad(d, B, -1.5, 1.5, 0, 4.3, 0.0, "WoodDark")
    door(d, B, 0, 0.02, 1.25, 3.9, 0.02)


ASSETS = {"Kukeldash": (kukeldash, 3), "Mosque": (mosque, 3)}


def run(names, export):
    os.makedirs(OUT_DIR, exist_ok=True)
    for name in names or ASSETS:
        fn, lods = ASSETS[name]
        col = P.fresh_col("Landmarks")
        objs = []
        for lod in range(lods):
            d = P.D(lod=lod, seed=zlib.crc32(name.encode()))
            fn(d)
            objs.append(d.finish_obj(f"SM_{name}_LOD{lod}", col))
        print("LANDMARK", name, [P.tris(o) for o in objs], "minY", round(min(P.min_y(o) for o in objs), 3))
        if export:
            L.export_fbx(objs, os.path.join(OUT_DIR, f"SM_{name}.fbx"))
            print("EXPORTED", name)


if __name__ == "__main__":
    a = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else ["stats"]
    run(a[1:], a[0] == "export")
