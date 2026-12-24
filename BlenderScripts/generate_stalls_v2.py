"""Палатки v2: 15 новых видов к шести базовым (generate_market.py). Blender -b -P generate_stalls_v2.py

Соглашения те же, что у generate_market: оси Unity, ширина по X (2.2 — ряды, 3.0 — кольца под куполом),
лицом к покупателю +Z, pivot — на земле по центру передней кромки; глубина ≈ +0.75 … −1.35 м,
по X ничего не выходит за ±W/2 (кроме навеса ~0.12 м). Перед «столом» (z 0…0.8, h ≤ 0.9) —
зона нижней выкладки (ChorsuArtDresser.AddFrontCollider).
У каждого вида своя форма: тандыр, очаг с казаном, айван, стеллаж-горка, рама с сюзане, верёвки с отрезами,
витрина-киоск, зонт на консоли, крытый прилавок с плиткой, стена с подносами, гора дынь без стола и т.д.
LOD0 ≤ ~6k треугольников, LOD1 — без мелочи, LOD2 ≤ ~800 (силуэт + массы).
Имена: SM_Stall_<Тип>_W22|W30_LOD0..2 (экспорт: export_assets.py -- market).
"""
import math
import os
import random
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import bpy  # noqa: E402
from mathutils import Matrix, Vector  # noqa: E402

import generate_goods_v2 as G  # noqa: E402
import generate_market as M  # noqa: E402
import generate_products as P  # noqa: E402
import posht_lib as L  # noqa: E402
import posht_text as TX  # noqa: E402
from generate_chorsu import UP  # noqa: E402
from generate_goods_v2 import (FACE_FWD, I3, arc_pts, ball, bowl, chain, gem, jar, lathe, plane_ngon,  # noqa: E402
                               plane_poly, plane_ring, plane_slab, rod, rx, ry, rz, seg)

TABLE_H, DEPTH = M.TABLE_H, M.DEPTH
FZ, BZ = 0.2, -1.25  # z передних и задних стоек


def V(x, y, z):
    return Vector((x, y, z))


def xs_even(W, n, margin):
    """n позиций по ширине с отступом margin от краёв."""
    if n == 1:
        return [0.0]
    a = -W / 2 + margin
    return [a + (W - 2 * margin) * i / (n - 1) for i in range(n)]


# ===================================================================== общий каркас
def posts(st, W, lod, fz=FZ, bz=BZ, fh=2.35, bh=2.75, beam=True):
    for x in (-W / 2 + 0.035, W / 2 - 0.035):
        st.obox((x, fh / 2, fz), (0.07, fh, 0.07), "WoodDark")
        st.obox((x, bh / 2, bz), (0.07, bh, 0.07), "WoodDark")
        if beam and lod < 2:
            st.obox((x, 2.3, (fz + bz) / 2), (0.05, 0.05, fz - bz), "WoodMid")


def canopy(st, W, cloth, lod, back=(2.75, BZ - 0.1), front=(2.2, FZ + 0.45), fest=True):
    """Полосатый тент с фестонами (как у базовых прилавков)."""
    stripes = 2 if lod == 2 else (8 if W < 2.6 else 10)
    for i in range(stripes):
        x0 = -W / 2 - 0.12 + i * (W + 0.24) / stripes
        x1 = x0 + (W + 0.24) / stripes
        key = M.awn_key(cloth[i % 2] if lod < 2 else cloth[0], lod)
        top = [V(x0, *back), V(x1, *back), V(x1, *front), V(x0, *front)]
        st.m.face(top, st.k(key), out=(0, 1, 0.3))
        st.m.face([p - UP * 0.01 for p in top], st.k(key), out=(0, -1, -0.3))
        if fest and lod < 2:
            xm = (x0 + x1) / 2
            tri = [V(x0, *front), V(x1, *front), V(xm, front[0] - 0.2, front[1] + 0.01)]
            st.m.face(tri, st.k(key), out=(0, 0, 1))
            st.m.face([p - V(0, 0, 0.01) for p in tri], st.k(key), out=(0, 0, -1))


def table(st, x0, x1, lod, y=TABLE_H, zf=0.0, d=DEPTH, drape=None):
    """Стол: столешница, передние доски (или ткань drape), задняя стенка, нижняя полка."""
    w, xc = x1 - x0, (x0 + x1) / 2
    st.obox((xc, y - 0.03, zf - d / 2), (w, 0.06, d), "WoodMid")
    if drape:
        st.obox((xc, (y - 0.06) / 2 + 0.03, zf - 0.02), (w, y - 0.06, 0.02), drape[0])
        if lod < 2:
            st.obox((xc, y - 0.12, zf - 0.005), (w + 0.01, 0.08, 0.015), drape[1])
            st.obox((xc, 0.08, zf - 0.005), (w + 0.01, 0.04, 0.015), drape[1])
    else:  # подзор — сюзане (на LOD2 цвет палитры)
        st.obox((xc, (y - 0.06) / 2, zf - 0.02), (w, y - 0.06, 0.03), M.skirt_key(int(abs(x0) * 10 + w * 3), lod))
    st.obox((xc, (y - 0.06) / 2, zf - d + 0.03), (w, y - 0.06, 0.03), "WoodMid")
    if lod == 0:
        st.obox((xc, 0.04, zf - d / 2), (w - 0.1, 0.04, d - 0.1), "WoodDark")


def sign(st, W, lod, key, y=2.98, z=BZ, legs=False):
    # текст только на лице: у прилавков спина к спине щиты совпадают, и надпись с изнанки ложится на чужую вывеску
    if lod == 2:
        return
    sw = min(W - 0.2, 1.6)
    st.obox((0, y, z), (sw, 0.34, 0.04), "Cream")
    board = {"Honey": "WoodDark", "Copper": "WoodDark", "RishtanTurq": "TealDeep"}.get(key, key)
    st.obox((0, y, z + 0.022), (sw - 0.06, 0.28, 0.01), board)
    if getattr(st, "label", None):   # и на LOD1: с дороги вывеска не должна быть пустой
        TX.put(st.m.face, st.label, (0, y, z + 0.031), 0.17, sw - 0.2, st.k("ClothWhite"))
    for x in (-0.5, 0.5):
        st.obox((x * sw, y - 0.12, z), (0.03, 0.2, 0.03), "WoodDark")
        if legs:                     # навеса нет — вывеска стоит на своих стойках
            st.obox((x * sw, (y - 0.1) / 2, z), (0.05, y - 0.1, 0.05), "WoodDark")


def bulb(st, x, y, z, lod):
    if lod:
        return
    st.m.cyl((x, y + 0.05, z), 0.004, 0.4, 4, st.k("Rubber"))
    st.m.cyl((x, y, z), 0.018, 0.07, 6, st.k("Metal"), top_radius=0.025)
    st.m.cyl((x, y - 0.07, z), 0.035, 0.07, 6, st.k("BulbGlow"), top_radius=0.03)


def price(st, x, y, z, lod):
    if lod:
        return
    st.obox((x, y + 0.15, z), (0.012, 0.3, 0.012), "WoodMid")
    st.obox((x, y + 0.32, z + 0.01), (0.16, 0.11, 0.012), "BoardDark")
    TX.put(st.m.face, TX.price_for(x, y, z), (x, y + 0.32, z + 0.019), 0.05, 0.145, st.k("ClothWhite"))


def chalk_board(st, c, lod, strokes=4):
    """Доска-вывеска на ножке у земли (мелом — «цена»)."""
    c = Vector(c)
    rod(st, c, c + UP * 0.75, 0.015, 4, "WoodMid")
    st.obox(c + UP * 0.75, (0.36, 0.26, 0.025), "BoardDark")
    if lod == 0:
        TX.put(st.m.face, TX.price_for(c.x, c.z, strokes), c + V(0, 0.79, 0.015), 0.08, 0.3, st.k("ClothWhite"))
        TX.put(st.m.face, "SO'M", c + V(0, 0.68, 0.015), 0.045, 0.2, st.k("Honey"))


def plate(st, c, r, key, segs, h=0.02):
    lathe(st, c, [(r * 0.6, 0), (r, h), (r * 0.9, h), (0, h * 0.5)], segs, key)


def riser(st, x0, x1, z0, z1, h, lod, key="WoodLight", top="Cream"):
    st.obox(((x0 + x1) / 2, TABLE_H + h / 2, (z0 + z1) / 2), (x1 - x0, h, abs(z1 - z0)), key)
    if lod < 2 and top:
        st.obox(((x0 + x1) / 2, TABLE_H + h + 0.004, (z0 + z1) / 2), (x1 - x0 + 0.01, 0.008, abs(z1 - z0) + 0.01), top)


# ===================================================================== 1 Sweets
def b_sweets(st, col, W, lod, rnd):
    posts(st, W, lod)
    canopy(st, W, ("ClothRed", "Cream"), lod)
    sign(st, W, lod, "ClothRed")
    table(st, -W / 2 + 0.03, W / 2 - 0.03, lod, drape=("ClothRed", "Gold"))
    sg = seg(10, lod, 5)
    n = 4 if W < 2.6 else 5
    xs = xs_even(W, n, 0.38)
    # горка-ступени в глубине стола: нишалда / новвот / парварда в банках
    for k in range(3):
        h, z = 0.1 * (k + 1), -0.6 - k * 0.17
        riser(st, -W / 2 + 0.12, W / 2 - 0.12, z + 0.085, z - 0.085, h, lod, "WoodLight", ("Cream", "ClothRed", "Cream")[k])
        if lod == 2:
            continue
        for i, x in enumerate(xs):
            c = V(x + (0.05 if k == 1 else 0), TABLE_H + h + 0.008, z)
            if k == 0:
                bowl(st, c, 0.11, 0.06, ("Cobalt", "RishtanTurq")[i % 2], "Porcelain", fill="Cream", fill_h=0.1, segs=sg)
            elif k == 1:
                plate(st, c, 0.12, "Gold", sg)
                if lod == 0:
                    G.crystal_cluster(st, c + UP * 0.01, 2.0, rnd, 7)
                else:
                    gem(st, c + UP * 0.09, 0.09, "Navvot", scale=(1, 1.3, 1))
            else:
                jar(st, c, 0.07, 0.2, seg(8, lod, 5), "Cream", ("Gold", "ClothRed")[i % 2], label="ClothRed" if lod == 0 else None)
    # передний ряд: халва брусками / чак-чак горкой / парварда / ещё халва
    fx = xs_even(W, n - 1, 0.5)
    for i, x in enumerate(fx):
        c = V(x, TABLE_H, -0.28)
        kind = ("halva", "chak", "parvarda", "chak", "halva")[i % 5]
        if kind == "halva":
            st.obox(c + UP * 0.015, (0.5, 0.03, 0.32), "WoodMid")
            for j in range(3 if lod < 2 else 1):
                bx = (j - 1) * 0.16 if lod < 2 else 0
                st.obox(c + V(bx, 0.03 + 0.06, -0.02), (0.15 if lod < 2 else 0.46, 0.12, 0.24), "Halva")
                if lod == 0:
                    for q in range(4):
                        st.obox(c + V(bx - 0.045 + q * 0.03, 0.152, rnd.uniform(-0.08, 0.06)), (0.022, 0.006, 0.022), "Pistachio")
            if lod == 0:  # отрезанные ломтики
                for q in range(2):
                    st.obox(c + V(-0.1 + q * 0.12, 0.06, 0.13), (0.1, 0.035, 0.05), "Halva", ry(15 - 30 * q))
        elif kind == "chak":
            plate(st, c, 0.25, "Gold", sg)
            M.mound_round(st, c + UP * 0.012, 0.21, 0.28, "Honey", 0.015, rnd, segs=sg, rings=3 if lod < 2 else 2)
            if lod == 0:
                for q in range(14):
                    a, rr = rnd.uniform(0, 6.28), rnd.uniform(0.02, 0.17)
                    yy = 0.28 * math.sin(math.pi / 2 * (1 - rr / 0.21))
                    gem(st, c + V(math.cos(a) * rr, yy + 0.012, math.sin(a) * rr), 0.022, ("Honey", "Navvot")[q % 4 == 0], scale=(1, 0.6, 1.4))
        else:
            plate(st, c, 0.24, "Cobalt", sg)
            M.mound_round(st, c + UP * 0.012, 0.2, 0.16, "Cream", 0.02, rnd, segs=sg, rings=2)
            if lod == 0:
                for q in range(12):
                    a, rr = rnd.uniform(0, 6.28), rnd.uniform(0.02, 0.16)
                    st.obox(c + V(math.cos(a) * rr, 0.17 - rr * 0.7, math.sin(a) * rr), (0.05, 0.022, 0.035), "Cream", ry(rnd.uniform(0, 90)))
        price(st, x + 0.17, TABLE_H, 0.03, lod)
    # весы-чашки (левый передний угол)
    if lod < 2:
        sx, sz = -W / 2 + 0.2, -0.12
        st.obox((sx, TABLE_H + 0.02, sz), (0.14, 0.04, 0.1), "Gold")
        rod(st, V(sx, TABLE_H + 0.04, sz), V(sx, TABLE_H + 0.36, sz), 0.01, 4, "Gold")
        rod(st, V(sx - 0.14, TABLE_H + 0.35, sz), V(sx + 0.14, TABLE_H + 0.35, sz), 0.007, 4, "Gold")
        for s_ in (-1, 1):
            px = sx + s_ * 0.13
            lathe(st, V(px, TABLE_H + 0.13, sz), [(0.02, 0), (0.07, 0.025), (0.065, 0.028), (0, 0.01)], seg(8, lod, 5), "Gold")
            if lod == 0:
                for a in (0, 120, 240):
                    d = V(math.cos(math.radians(a)) * 0.06, 0, math.sin(math.radians(a)) * 0.06)
                    rod(st, V(px, TABLE_H + 0.155, sz) + d, V(px, TABLE_H + 0.35, sz), 0.002, 3, "Metal", cap=False)
            else:
                rod(st, V(px, TABLE_H + 0.15, sz), V(px, TABLE_H + 0.35, sz), 0.003, 3, "Metal", cap=False)
    # нижняя выкладка: коробка новвота, мешок парварды
    if lod < 2:
        M.crate(st, V(-W * 0.24, 0, 0.42), (0.7, 0.2, 0.5), I3, wood="WoodLight", lod=min(lod, 1))
        M.mound_rect(st, V(-W * 0.24, 0.09, 0.42), I3, 0.66, 0.46, 0.14, "Navvot", 0.03, rnd)
        if lod == 0:
            for q in range(5):
                G.crystal_cluster(st, V(-W * 0.24 + rnd.uniform(-0.25, 0.25), 0.16, 0.42 + rnd.uniform(-0.15, 0.15)), 1.0, rnd, 4)
        G.sack(st, V(W * 0.25, 0, 0.42), 0.2, 0.38, seg(10, lod, 6), "Cream")
    else:
        st.obox((-W * 0.24, 0.12, 0.42), (0.7, 0.24, 0.5), "WoodLight")
        st.m.cyl((W * 0.25, 0, 0.42), 0.2, 0.44, 6, st.k("Burlap"))
    bulb(st, 0.2, 2.05, -0.4, lod)
    return []


# ===================================================================== 2 Samsa
def b_samsa(st, col, W, lod, rnd):
    posts(st, W, lod)
    canopy(st, W, ("ClothWhite", "ClothOrange"), lod)
    sign(st, W, lod, "ClothOrange")
    tx, tz = -W / 2 + 0.5, -0.55
    sg = seg(14, lod, 6)
    # тандыр: кирпичный постамент + глиняный купол с отверстием, топка с жаром
    st.obox((tx, 0.25, tz), (0.9, 0.5, 0.86), "Terracotta")
    if lod < 2:
        st.obox((tx, 0.5, tz), (0.94, 0.04, 0.9), "ClayDark")
        for k in range(3 if lod == 0 else 0):  # кирпичная кладка — швы
            st.obox((tx, 0.12 + k * 0.13, tz + 0.432), (0.9, 0.012, 0.004), "ClayDark")
    prof = [(0.43, 0.5), (0.45, 0.68), (0.4, 0.88), (0.27, 1.06), (0.17, 1.13), (0.16, 1.13), (0.14, 1.05)]
    lathe(st, V(tx, 0, tz), prof, sg, ["Clay", "Clay", "Clay", "Clay", "Cream", "ClayDark"])
    if lod < 2:  # побелка-поясок и чёрная копоть у горла
        lathe(st, V(tx, 0, tz), [(0.452, 0.66), (0.452, 0.72)], sg, "Cream", cap_bottom=False, cap_top=False)
        # топка спереди постамента
        arch = [(-0.13, 0.0), (0.13, 0.0), (0.13, 0.17), (0.07, 0.25), (0, 0.27), (-0.07, 0.25), (-0.13, 0.17)]
        plane_poly(st, arch, V(tx, 0.06, tz + 0.43), I3, "ClayDark", off=0.004)
        plane_poly(st, [(-0.1, 0), (0.1, 0), (0.06, 0.08), (-0.06, 0.08)], V(tx, 0.07, tz + 0.43), I3, "BulbGlow", off=0.008)
    # поддон-лопатка, прислонённая к тандыру
    if lod < 2:
        p0, p1 = V(tx + 0.42, 0.0, tz + 0.36), V(tx + 0.26, 1.45, tz + 0.12)
        rod(st, p0, p1, 0.014, 4, "WoodMid")
        R = rx(-8) @ rz(-6)
        plane_slab(st, [(-0.08, 0), (0.08, 0), (0.07, 0.2), (-0.07, 0.2)], p1 - V(0, 0.02, -0.01), R, "Metal", 0.01)
    # стол с самсой
    x0 = tx + 0.5
    table(st, x0, W / 2 - 0.03, lod)
    tw = W / 2 - 0.03 - x0
    tc = x0 + tw / 2
    if lod < 2:
        # большой медный поднос с пирамидой самсы
        px_ = tc - tw * 0.12
        lathe(st, V(px_, TABLE_H, -0.38), [(0.32, 0), (0.38, 0.03), (0.36, 0.035), (0, 0.015)], sg, "Copper")
        lay = [(4, 3), (3, 2), (2, 1), (1, 1)] if lod == 0 else [(3, 2), (2, 1), (1, 1)]
        sp = 0.17
        for L_, (nx, nz) in enumerate(lay):
            for i in range(nx):
                for j in range(nz):
                    c = V(px_ + (i - (nx - 1) / 2) * sp, TABLE_H + 0.016 + L_ * 0.058, -0.38 + (j - (nz - 1) / 2) * sp * 0.9)
                    G.samsa(st, c, 1.35, rnd.uniform(0, 120) if L_ < 3 else 0, lod)
        # второй поднос — ряд самсы в глубине
        st.obox((tc, TABLE_H + 0.01, -0.82), (tw - 0.1, 0.02, 0.36), "Metal")
        nn = int((tw - 0.2) / 0.19) if lod == 0 else 0
        for i in range(nn):
            for j in range(2):
                G.samsa(st, V(tc - (tw - 0.3) / 2 + i * 0.19, TABLE_H + 0.02, -0.9 + j * 0.17), 1.3, rnd.uniform(0, 120), lod)
        if lod == 1:
            M.mound_rect(st, V(tc, TABLE_H + 0.02, -0.82), I3, tw - 0.14, 0.32, 0.04, "SamsaCrust", 0.05, rnd)
        price(st, tc + tw * 0.3, TABLE_H, 0.03, lod)
    else:
        M.mound_round(st, V(tc - tw * 0.15, TABLE_H, -0.38), 0.27, 0.16, "SamsaCrust", 0.05, rnd, segs=6, rings=1)
    # дрова у тандыра, корзина с самсой
    if lod < 2:
        for k in range(5 if lod == 0 else 2):
            y = 0.05 + (k // 3) * 0.09
            xo = (k % 3 - 1) * 0.1 + (0.05 if k >= 3 else 0)
            rod(st, V(tx + xo - 0.05, y, 0.25), V(tx + xo + 0.05, y, 0.72), 0.045, 5, ("WoodMid", "WoodLight")[k % 2])
        bx = W / 2 - 0.4
        lathe(st, V(bx, 0, 0.42), [(0.17, 0), (0.24, 0.22), (0.22, 0.22), (0.0, 0.03)], seg(10, lod, 6), ["WoodLight", "WoodLight", "WoodMid"])
        if lod == 0:
            for k in range(6):
                a = 2 * math.pi * k / 6
                G.samsa(st, V(bx + math.cos(a) * 0.1, 0.17 + (k % 2) * 0.02, 0.42 + math.sin(a) * 0.1), 0.9, rnd.uniform(0, 120), lod)
            G.samsa(st, V(bx, 0.21, 0.42), 0.9, 30, lod)
        else:
            M.mound_round(st, V(bx, 0.17, 0.42), 0.2, 0.08, "SamsaCrust", 0.05, rnd, segs=6, rings=1)
    else:
        st.obox((tx, 0.12, 0.48), (0.3, 0.24, 0.46), "WoodMid")
    bulb(st, tc, 2.05, -0.4, lod)
    return []


# ===================================================================== 3 Plov
def b_plov(st, col, W, lod, rnd):
    posts(st, W, lod)
    canopy(st, W, ("ClothWhite", "ClothBlue"), lod)
    sign(st, W, lod, "ClothBlue")
    hx, hz = -W / 2 + 0.58, -0.5
    sg = seg(14, lod, 6)
    # очаг (сандал из глины) + огромный казан
    lathe(st, V(hx, 0, hz), [(0.5, 0), (0.52, 0.05), (0.5, 0.5), (0.56, 0.53), (0.56, 0.57), (0.45, 0.57)], sg,
          ["Clay", "Clay", "ClayDark", "ClayDark", "ClayDark"], cap_top=False)
    if lod < 2:
        arch = [(-0.15, 0.0), (0.15, 0.0), (0.15, 0.18), (0.08, 0.26), (0, 0.28), (-0.08, 0.26), (-0.15, 0.18)]
        plane_poly(st, arch, V(hx, 0.05, hz + 0.505), I3, "ClayDark", off=0.004)
        plane_poly(st, [(-0.12, 0), (0.12, 0), (0.07, 0.1), (-0.07, 0.1)], V(hx, 0.06, hz + 0.505), I3, "BulbGlow", off=0.01)
        for k in range(2):
            rod(st, V(hx - 0.06 + k * 0.12, 0.08, hz + 0.3), V(hx - 0.02 + k * 0.04, 0.08, hz + 0.85), 0.035, 5, "WoodMid")
    ky = 0.27
    lathe(st, V(hx, ky, hz), [(0.0, 0), (0.3, 0.05), (0.47, 0.18), (0.53, 0.3), (0.56, 0.33), (0.52, 0.33), (0.49, 0.28)], sg,
          "CastIron", cap_top=False)
    # плов горкой в казане: рис, морковь, мясо, головки чеснока
    lathe(st, V(hx, ky + 0.28, hz), [(0.5, 0), (0.4, 0.07), (0.2, 0.12), (0, 0.13)], sg, "PlovRice", cap_bottom=False)
    if lod < 2:
        for s_ in (-1, 1):  # ручки
            chain(st, arc_pts(V(hx + s_ * 0.55, ky + 0.26, hz), I3, 0.06, -90, 90, 3, sx=s_), 0.012, 4, "CastIron")
    if lod == 0:
        for q in range(16):
            a, rr = rnd.uniform(0, 6.28), rnd.uniform(0.05, 0.42)
            yy = ky + 0.28 + 0.13 * (1 - (rr / 0.5) ** 2) + 0.005
            st.obox(V(hx + math.cos(a) * rr, yy, hz + math.sin(a) * rr), (0.07, 0.012, 0.016), "Carrot", ry(rnd.uniform(0, 180)))
        for q in range(7):
            a, rr = rnd.uniform(0, 6.28), rnd.uniform(0.05, 0.35)
            yy = ky + 0.28 + 0.13 * (1 - (rr / 0.5) ** 2) + 0.012
            st.obox(V(hx + math.cos(a) * rr, yy, hz + math.sin(a) * rr), (0.05, 0.035, 0.045), "Kazy", ry(rnd.uniform(0, 90)))
        for q in range(3):
            a = 2 * math.pi * q / 3 + 0.4
            ball(st, V(hx + math.cos(a) * 0.12, ky + 0.42, hz + math.sin(a) * 0.12), 0.035, 6, 4, "Cream")
        # капкир (шумовка) на краю казана
        p0, p1 = V(hx + 0.2, ky + 0.45, hz + 0.05), V(hx + 0.75, ky + 0.95, hz + 0.2)
        rod(st, p0, p1, 0.012, 4, "Metal")
        lathe(st, p0 - V(0, 0.02, 0), [(0.0, 0), (0.09, 0.015), (0.09, 0.02)], 8, "Metal", cap_top=True)
    # топчан справа: ножки, ковёр с каймой, низкий столик, ляган плова, чайник, курпачи
    x0, x1 = hx + 0.66, W / 2 - 0.05
    z0, z1, py = -0.02, -1.2, 0.45
    xc, zc, w, d = (x0 + x1) / 2, (z0 + z1) / 2, x1 - x0, z0 - z1
    st.obox((xc, py - 0.04, zc), (w, 0.08, d), "WoodMid")
    for x in (x0 + 0.04, x1 - 0.04):
        for z in (z0 - 0.04, z1 + 0.04):
            st.obox((x, (py - 0.08) / 2, z), (0.07, py - 0.08, 0.07), "WoodDark")
    st.obox((xc, py + 0.005, zc), (w - 0.04, 0.01, d - 0.04), "Bordo")
    if lod < 2:
        st.obox((xc, py + 0.012, zc), (w - 0.16, 0.01, d - 0.16), "ClothRed")
        # перила: зад и правый бок
        st.obox((xc, py + 0.35, z1 + 0.02), (w, 0.04, 0.04), "WoodDark")
        st.obox((x1 - 0.02, py + 0.35, zc), (0.04, 0.04, d), "WoodDark")
        nb = int(w / 0.15) if lod == 0 else 2
        for i in range(nb + 1):
            st.obox((x0 + 0.02 + (w - 0.04) * i / max(nb, 1), py + 0.17, z1 + 0.02), (0.025, 0.34, 0.025), "WoodMid")
        for i in range((int(d / 0.15) if lod == 0 else 2) + 1):
            st.obox((x1 - 0.02, py + 0.17, z0 - 0.02 - (d - 0.04) * i / max(int(d / 0.15) if lod == 0 else 2, 1)),
                    (0.025, 0.34, 0.025), "WoodMid")
        # курпачи вдоль перил
        for i in range(2):
            st.obox((xc - w * 0.22 + i * w * 0.44, py + 0.06, z1 + 0.16), (w * 0.4, 0.08, 0.2), ("Gold", "ClothRed")[i])
        # хонтахта
        tw_ = min(0.7, w - 0.25)
        st.obox((xc - 0.05, py + 0.26, zc + 0.05), (tw_, 0.035, 0.5), "WoodDark")
        for sx in (-1, 1):
            for sz in (-1, 1):
                st.obox((xc - 0.05 + sx * (tw_ / 2 - 0.04), py + 0.13, zc + 0.05 + sz * 0.2), (0.04, 0.24, 0.04), "WoodDark")
        ty = py + 0.278
        G.lagan(st, V(xc - 0.12, ty, zc + 0.05), 0.17, I3, sg, food="PlovRice", lod=lod)
        if lod == 0:
            for q in range(6):
                a = rnd.uniform(0, 6.28)
                st.obox(V(xc - 0.12 + math.cos(a) * 0.07, ty + 0.06, zc + 0.05 + math.sin(a) * 0.07), (0.05, 0.01, 0.014), "Carrot",
                        ry(rnd.uniform(0, 180)))
            G.piala(st, V(xc + 0.16, ty, zc + 0.17), 0.045, 8)
            G.piala(st, V(xc + 0.2, ty, zc - 0.05), 0.045, 8)
        G.choynak(st, V(xc + 0.13, ty, zc - 0.12) if lod == 0 else V(xc + 0.15, ty, zc), 1.0, seg(10, lod, 6), lod)
    # нижняя выкладка: мешок риса, ящик моркови, стопка ляганов
    if lod < 2:
        G.sack(st, V(-W / 2 + 0.3, 0, 0.5), 0.17, 0.34, seg(10, lod, 6), "Porcelain")
        cx = W / 2 - 0.42
        M.crate(st, V(cx, 0, 0.45), (0.55, 0.18, 0.4), I3, wood="CrateGreen", lod=min(lod, 1))
        M.mound_rect(st, V(cx, 0.08, 0.45), I3, 0.51, 0.36, 0.1, "Carrot", 0.03, rnd)
        if lod == 0:
            for q in range(8):
                p = V(cx + rnd.uniform(-0.2, 0.2), 0.2, 0.45 + rnd.uniform(-0.12, 0.12))
                rod(st, p, p + ry(rnd.uniform(0, 360)) @ V(0.14, 0.01, 0), 0.018, 5, "Carrot", r1=0.004)
            for k in range(4):
                lathe(st, V(0.02, k * 0.03, 0.5), [(0.12, 0), (0.2, 0.03), (0.0, 0.015)], 10, ("RishtanTurq", "Cobalt")[k % 2])
    else:
        st.obox((W / 2 - 0.42, 0.1, 0.45), (0.55, 0.2, 0.4), "Carrot")
    bulb(st, 0.3, 2.05, -0.5, lod)
    return []


# ===================================================================== 4 Chaikhana
def b_chaikhana(st, col, W, lod, rnd):
    # айван: резные колонны с капителями, плоская крыша с расписным фризом (без тента)
    sgc = (8, 6, 4)[lod]
    for x in (-W / 2 + 0.08, W / 2 - 0.08):
        for z in (0.25, -1.22):
            st.obox((x, 0.06, z), (0.16, 0.12, 0.16), "WoodDark")
            rod(st, V(x, 0.12, z), V(x, 2.3, z), 0.06, sgc, "WoodMid", r1=0.05)
            if lod < 2:
                lathe(st, V(x, 2.18, z), [(0.06, 0), (0.08, 0.05), (0.08, 0.06)], sgc, "Gold", cap_bottom=False)
                st.obox((x, 2.31, z), (0.2, 0.06, 0.2), "Turquoise")
                st.obox((x, 2.37, z), (0.26, 0.06, 0.26), "WoodDark")
            else:
                st.obox((x, 2.34, z), (0.24, 0.12, 0.24), "WoodDark")
    st.obox((0, 2.47, 0.25), (W, 0.14, 0.14), "WoodDark")
    st.obox((0, 2.47, -1.22), (W, 0.14, 0.14), "WoodDark")
    st.obox((0, 2.58, -0.43), (W + 0.2, 0.08, 1.84), "WoodMid")  # крыша-настил
    if lod < 2:
        st.obox((0, 2.58, 0.5), (W + 0.22, 0.14, 0.03), "Turquoise")  # фриз
        st.obox((0, 2.66, 0.51), (W + 0.24, 0.03, 0.03), "Gold")
        st.obox((0, 2.5, 0.51), (W + 0.24, 0.03, 0.03), "Gold")
        if lod == 0:
            for i in range(int(W / 0.25)):
                x = -W / 2 + 0.12 + i * 0.25
                plane_ngon(st, V(x, 2.58, 0.516), 0.04, 4, ("Cream", "ClothRed")[i % 2], off=0.002)
            for i in range(7):  # балки-васса под крышей
                st.obox((-W / 2 + W * (i + 0.5) / 7, 2.51, -0.45), (0.05, 0.05, 1.75), "WoodDark")
    # топчан во всю ширину
    x0, x1, z0, z1, py = -W / 2 + 0.18, W / 2 - 0.18, 0.08, -1.12, 0.42
    xc, zc, w, d = 0, (z0 + z1) / 2, x1 - x0, z0 - z1
    st.obox((xc, py - 0.04, zc), (w, 0.08, d), "WoodMid")
    if lod < 2:
        st.obox((xc, py - 0.16, z0 - 0.01), (w, 0.2, 0.02), "WoodLight")  # фартук топчана
    for x in (x0 + 0.04, x1 - 0.04):
        for z in (z0 - 0.04, z1 + 0.04):
            st.obox((x, (py - 0.08) / 2, z), (0.07, py - 0.08, 0.07), "WoodDark")
    st.obox((xc, py + 0.005, zc), (w - 0.04, 0.01, d - 0.04), "Bordo")
    if lod < 2:
        st.obox((xc, py + 0.012, zc), (w - 0.18, 0.01, d - 0.18), "ClothRed")
        if lod == 0:
            # медальон ковра: золотое кольцо, бордовый центр, 4 ромба-«лепестка»
            plane_ring(st, V(xc, py + 0.018, zc), 0.15, 0.19, 12, "Gold", rx(-90))
            plane_ngon(st, V(xc, py + 0.018, zc), 0.1, 4, "Bordo", rx(-90))
            for q in range(4):
                a_ = math.pi / 2 * q + math.pi / 4
                plane_ngon(st, V(xc + math.cos(a_) * 0.11, py + 0.019, zc + math.sin(a_) * 0.11), 0.045, 4, "Cream", rx(-90))
        # перила (зад + бока) с балясинами
        for (cx, cz, sx, sz) in ((xc, z1 + 0.02, w, 0.04), (x0 + 0.02, zc, 0.04, d), (x1 - 0.02, zc, 0.04, d)):
            st.obox((cx, py + 0.38, cz), (sx, 0.04, sz), "WoodDark")
        if lod == 0:
            for i in range(int(w / 0.14) + 1):
                st.obox((x0 + 0.02 + (w - 0.04) * i / int(w / 0.14), py + 0.19, z1 + 0.02), (0.022, 0.36, 0.022), "WoodMid")
            for side in (x0 + 0.02, x1 - 0.02):
                for i in range(int(d / 0.14) + 1):
                    st.obox((side, py + 0.19, z0 - 0.02 - (d - 0.04) * i / int(d / 0.14)), (0.022, 0.36, 0.022), "WoodMid")
        # курпачи по периметру и подушки
        st.obox((xc, py + 0.05, z1 + 0.17), (w - 0.1, 0.07, 0.24), "Gold")
        for i, x in enumerate(xs_even(W, 3 if W < 2.6 else 4, 0.5)):
            st.obox((x, py + 0.17, z1 + 0.1), (0.36, 0.2, 0.1), ("ClothRed", "Turquoise", "ClothRed", "Turquoise")[i], rx(-12))
            if lod == 0:
                plane_ngon(st, V(x, py + 0.17, z1 + 0.16), 0.05, 6, "Gold", rx(-12), off=0.0)
        # хонтахта с дастарханом
        tw_ = min(1.2, w - 0.5)
        ty = py + 0.3
        st.obox((xc, ty - 0.02, zc + 0.08), (tw_, 0.04, 0.55), "WoodDark")
        for sx in (-1, 1):
            for sz in (-1, 1):
                st.obox((xc + sx * (tw_ / 2 - 0.05), py + 0.14, zc + 0.08 + sz * 0.22), (0.04, 0.26, 0.04), "WoodDark")
        st.obox((xc, ty + 0.003, zc + 0.08), (tw_ - 0.06, 0.006, 0.49), "Cream")
        if lod == 0:
            st.obox((xc, ty + 0.007, zc + 0.08), (tw_ - 0.16, 0.004, 0.39), "ClothRed")
            st.obox((xc, ty + 0.009, zc + 0.08), (tw_ - 0.2, 0.004, 0.35), "Cream")
        ty += 0.01
        G.choynak(st, V(xc - tw_ * 0.3, ty, zc + 0.1), 1.0, seg(10, lod, 6), lod)
        G.choynak(st, V(xc + tw_ * 0.32, ty, zc + 0.02), 1.0, seg(10, lod, 6), lod)
        if lod == 0:
            for i in range(4):
                G.piala(st, V(xc - 0.18 + i * 0.12, ty, zc + 0.27), 0.04, 8)
            bowl(st, V(xc + 0.05, ty, zc + 0.02), 0.09, 0.05, "RishtanTurq", "Porcelain", fill="Kuraga", fill_h=0.05, segs=8)
            G.piala(st, V(xc - 0.12, ty, zc - 0.05), 0.05, 8)
            non = P.BUILDERS["Non"](col, 0, 1)
            non.location = L.U(xc + 0.13, ty + 0.017, zc + 0.24)
            extra = [non]
        else:
            extra = []
    else:
        extra = []
    # самовар на табурете (зона нижней выкладки)
    sx_, sz_ = -W / 2 + 0.42, 0.5
    st.obox((sx_, 0.17, sz_), (0.36, 0.34, 0.36), "WoodMid")
    sgs = seg(12, lod, 6)
    lathe(st, V(sx_, 0.34, sz_), [(0.09, 0), (0.06, 0.05), (0.13, 0.12), (0.14, 0.3), (0.11, 0.36), (0.06, 0.38), (0.05, 0.42),
                                   (0, 0.43)], sgs, ["Gold", "Gold", "Copper", "Copper", "Gold", "Gold", "Gold"])
    if lod < 2:
        rod(st, V(sx_, 0.77, sz_), V(sx_, 0.87, sz_), 0.03, 6, "Metal")
        G.choynak(st, V(sx_, 0.87, sz_), 0.8, seg(8, lod, 5), lod)
        rod(st, V(sx_, 0.48, sz_ + 0.13), V(sx_, 0.46, sz_ + 0.22), 0.012, 4, "Gold")  # краник
        for s_ in (-1, 1):
            chain(st, arc_pts(V(sx_ + s_ * 0.14, 0.62, sz_), I3, 0.05, -90, 90, 3, sx=s_ * 0.8), 0.01, 4, "Gold")
        # стопка пачек чая и ящик у самовара
        for k in range(3):
            st.obox((sx_ + 0.42, 0.06 + k * 0.12, sz_ - 0.05 + (k % 2) * 0.02), (0.3, 0.12, 0.22), ("ClothGreen", "ClothRed", "Gold")[k])
            if lod == 0:
                st.obox((sx_ + 0.42, 0.06 + k * 0.12, sz_ + 0.062 + (k % 2) * 0.02), (0.18, 0.06, 0.004), "Cream")
    # полка с пачками чая и чайниками у задней стены
    if lod < 2:
        st.obox((0, 1.45, -1.2), (W - 0.4, 0.03, 0.18), "WoodMid")
        for i, x in enumerate(xs_even(W, int((W - 0.5) / 0.22), 0.36)):
            if i % 3 == 1:
                G.choynak(st, V(x, 1.465, -1.2), 0.9, seg(8, lod, 5), lod)
            else:
                st.obox((x, 1.465 + 0.08, -1.2), (0.11, 0.16, 0.08), ("ClothGreen", "ClothRed", "Gold", "Turquoise")[i % 4])
    bulb(st, 0.0, 2.1, -0.45, lod)
    return extra


# ===================================================================== 5 Ceramics (Риштан)
def kosa(st, c, r, segs, kind=0):
    """Коса ручной работы: ножка, пузатый бок, отогнутый венчик, поясок росписи снаружи и внутри."""
    body, band, inner = (("RishtanTurq", "Cobalt", "Porcelain"), ("Porcelain", "Cobalt", "Porcelain"), ("Cobalt", "Porcelain", "RishtanTurq"))[kind]
    prof = [(r * .42, 0), (r * .42, r * .09), (r * .56, r * .13), (r * .80, r * .34), (r * .84, r * .40), (r * .91, r * .54), (r * .95, r * .66), (r, r * .74),
            (r * .985, r * .76), (r * .90, r * .66), (r * .84, r * .50), (r * .62, r * .26), (r * .30, r * .16), (0, r * .15)]
    lathe(st, c, prof, segs, [body, body, body, band, body, body, band, band, inner, band, inner, inner, band if kind != 1 else "RishtanTurq"])



def b_ceramics(st, col, W, lod, rnd):
    posts(st, W, lod)
    canopy(st, W, ("ClothBlue", "ClothWhite"), lod)
    sign(st, W, lod, "RishtanTurq")
    # открытый стеллаж-горка: 4 яруса, отступающие назад
    sw = W - 0.2
    tiers = [(0.42, -0.18), (0.82, -0.48), (1.22, -0.78), (1.62, -1.05)]
    for xs in (-sw / 2, sw / 2):
        side = [(-0.02, 0), (1.2, 0), (1.2, 1.66), (0.95, 1.66), (0.02, 0.44)]  # (−z, y)
        plane_slab(st, side, V(xs, 0, 0), ry(90), "WoodDark", 0.04)
    for k, (y, z) in enumerate(tiers):
        st.obox((0, y, z), (sw, 0.035, 0.3), "WoodMid")
        if lod < 2:
            st.obox((0, y + 0.035, z + 0.145), (sw, 0.03, 0.015), "WoodDark")  # бортик-упор
    sg = seg(14, lod, 6)
    if lod < 2:
        # ярусы 3–4: ляганы стоя; 2: кувшины-кумганы; 1: косы-пиалы стопками
        for k, (y, z) in enumerate(tiers):
            n = int(sw / (0.4 if k >= 2 else 0.3))
            for i, x in enumerate(xs_even(sw, n, 0.17)):
                c = V(x, y + 0.02, z + 0.02)
                if k >= 2:
                    r = 0.19 if (i + k) % 2 == 0 else 0.16
                    G.lagan_upright(st, c - V(0, 0, 0.06), r, 0, 14, seg(28, lod, 6), lod, colors=i + k)
                elif k == 1:
                    if i % 2 == 0:
                        G.kumgan(st, c, 1.0, seg(20, lod, 6), lod, key="RishtanTurq", accent="Cobalt")
                    else:
                        lathe(st, c, [(0.05, 0), (0.09, 0.08), (0.07, 0.17), (0.04, 0.2), (0.05, 0.22), (0.035, 0.22)],
                              seg(20, lod, 6), ["Cobalt", "RishtanTurq", "Cobalt", "Porcelain", "Porcelain"])
                else:
                    if lod == 0:                                         # косы и пиалы: круглый венчик, расписной поясок, кольцо-ножка
                        for j in range(3):
                            kosa(st, c + UP * j * 0.032, 0.105 - 0.004 * j, 24, (i + j) % 3)
                    else:
                        bowl(st, c, 0.11, 0.1, ("RishtanTurq", "Cobalt")[i % 2], "Porcelain", segs=10)
    else:
        for k, (y, z) in enumerate(tiers[2:]):
            st.obox((0, y + 0.17, z + 0.02), (sw - 0.2, 0.3, 0.04), "RishtanTurq")
    # нижняя выкладка: хумы, стопка ляганов
    for i, x in enumerate((-W / 2 + 0.35, W / 2 - 0.35)):
        # хум: гладкий бок, поливной пояс с кобальтовыми ободками, толстый венчик
        n = (18, 9, 5)[lod]
        prof, cols = [(0.115, 0)], []
        for k in range(1, n + 1):
            t = k / n
            prof.append((0.105 + 0.135 * math.sin(math.pi * min(1, t * 0.98) ** 0.80) ** 0.9, 0.52 * t))
            cols.append("Terracotta" if t < 0.36 or t > 0.80 else "Cobalt" if t < 0.36 + 1.3 / n or t > 0.80 - 1.3 / n else "RishtanTurq")
        prof += [(0.118, 0.55), (0.142, 0.565), (0.146, 0.585), (0.128, 0.60), (0.10, 0.585), (0.09, 0.50), (0, 0.46)]
        lathe(st, V(x, 0, 0.45), prof, (36, 18, 8)[lod], cols + ["Terracotta", "Cobalt", "Cobalt", "Terracotta", "ClayDark", "ClayDark", "ClayDark"])
    if lod < 2:
        for k in range(5 if lod == 0 else 2):
            lathe(st, V(0, k * 0.035, 0.45), [(0.14, 0), (0.24, 0.035), (0.0, 0.02)], seg(30, lod, 6), ("RishtanTurq", "Cobalt", "Porcelain")[k % 3])
        G.lagan_upright(st, V(0.0, 0.18, 0.35), 0.18, 0, 12, sg, lod, colors=2)
        price(st, W / 2 - 0.65, 0.0, 0.62, lod)
    bulb(st, 0.0, 2.05, -0.3, lod)
    return []


# ===================================================================== 6 Suzani
def suzani_panel(st, c, w, h, lod, variant):
    """Сюзане: полотно с каймой, крупный медальон-«ой» и малые медальоны (красный/бордо по светлому)."""
    base, m1, m2, m3 = [("Cream", "ClothRed", "Bordo", "Gold"), ("Bordo", "Cream", "ClothRed", "Gold"),
                        ("Cream", "Bordo", "ClothRed", "Olive")][variant % 3]
    c = Vector(c)
    plane_slab(st, [(-w / 2, -h), (w / 2, -h), (w / 2, 0), (-w / 2, 0)], c, I3, base, 0.015)
    if lod == 2:
        plane_ngon(st, c + V(0, -h / 2, 0), w * 0.3, 6, m1, off=0.009)
        return
    o = 0.009
    b = 0.05
    for pts in ([(-w / 2, -h), (w / 2, -h), (w / 2, -h + b), (-w / 2, -h + b)], [(-w / 2, -b), (w / 2, -b), (w / 2, 0), (-w / 2, 0)],
                [(-w / 2, -h), (-w / 2 + b, -h), (-w / 2 + b, 0), (-w / 2, 0)], [(w / 2 - b, -h), (w / 2, -h), (w / 2, 0), (w / 2 - b, 0)]):
        plane_poly(st, pts, c, I3, m2, off=o)
    n = 12 if lod == 0 else 8
    cm = c + V(0, -h / 2, 0)
    R0 = min(w, h) * 0.3
    plane_ngon(st, cm, R0, n, m1, off=o)
    plane_ngon(st, cm, R0 * 0.68, n, m3 if lod == 0 else m2, off=o + 0.001)
    plane_ngon(st, cm, R0 * 0.42, n, m2, off=o + 0.002)
    plane_ngon(st, cm, R0 * 0.16, 6, base, off=o + 0.003)
    if lod == 0:
        for k in range(8):  # лепестки вокруг большого медальона
            a = 2 * math.pi * k / 8
            plane_ngon(st, cm + V(math.cos(a) * R0 * 1.18, math.sin(a) * R0 * 1.18, 0), R0 * 0.13, 5, m2 if k % 2 else m3, off=o)
        for sx in (-1, 1):  # малые медальоны сверху/снизу
            for sy in (-1, 1):
                p = cm + V(sx * w * 0.27, sy * h * 0.33, 0)
                plane_ngon(st, p, w * 0.11, 8, m1, off=o)
                plane_ngon(st, p, w * 0.055, 8, m3, off=o + 0.001)
    else:
        for sy in (-1, 1):
            plane_ngon(st, cm + V(0, sy * h * 0.34, 0), w * 0.1, 6, m1, off=o)


def b_suzani(st, col, W, lod, rnd):
    # рама-вешала (без стола): две высокие стойки на ножках-опорах, перекладина, подзор с бахромой
    fz = -0.95
    for x in (-W / 2 + 0.05, W / 2 - 0.05):
        st.obox((x, 1.3, fz), (0.07, 2.6, 0.07), "WoodDark")
        if lod < 2:
            st.obox((x, 0.03, fz), (0.08, 0.06, 0.6), "WoodDark")
            rod(st, V(x, 0.05, fz + 0.28), V(x, 0.7, fz + 0.02), 0.02, 4, "WoodMid")
            rod(st, V(x, 0.05, fz - 0.28), V(x, 0.7, fz - 0.02), 0.02, 4, "WoodMid")
    rod(st, V(-W / 2 + 0.02, 2.5, fz + 0.06), V(W / 2 - 0.02, 2.5, fz + 0.06), 0.025, (6, 6, 4)[lod], "WoodMid")
    st.obox((0, 2.66, fz + 0.06), (W + 0.1, 0.18, 0.03), "ClothRed")
    if lod < 2:
        nf = int((W + 0.1) / 0.12)
        for i in range(nf):
            x0 = -(W + 0.1) / 2 + i * (W + 0.1) / nf
            plane_poly(st, [(x0, 0), (x0 + (W + 0.1) / nf, 0), (x0 + (W + 0.1) / nf / 2, -0.09)], V(0, 2.57, fz + 0.077), I3,
                       ("Gold", "ClothRed")[i % 2])
        st.obox((0, 2.75, fz + 0.06), (W + 0.12, 0.03, 0.05), "Gold")
    n = 2 if W < 2.6 else 3
    pw = (W - 0.2) / n - 0.05
    for i in range(n):
        x = -W / 2 + 0.1 + (i + 0.5) * (W - 0.2) / n
        ph = 1.75 - (i % 2) * 0.12
        suzani_panel(st, V(x, 2.47, fz + 0.06), pw, ph, lod, i + (1 if W > 2.6 else 0))
        if lod == 0:
            for s_ in (-0.4, 0.0, 0.4):
                lathe(st, V(x + s_ * pw, 2.47, fz + 0.06), [(0.03, 0), (0.03, 0.05)], 5, "Gold", cap_bottom=False, cap_top=False)
    # передняя перекладина с перекинутым ковром
    bz = -0.25
    for x in (-W / 2 + 0.25, W / 2 - 0.25):
        st.obox((x, 0.65, bz), (0.06, 1.3, 0.06), "WoodDark")
        st.obox((x, 0.03, bz), (0.3, 0.06, 0.08), "WoodDark")
    rod(st, V(-W / 2 + 0.2, 1.3, bz), V(W / 2 - 0.2, 1.3, bz), 0.03, 6, "WoodMid")
    cw = W - 0.7
    bands = ["Bordo", "MarketBlue", "Bordo", "Cream", "Bordo", "MarketBlue", "Bordo"] if lod < 2 else ["Bordo"]
    for side in (1, -1):
        drop = 0.75 if side > 0 else 0.55
        hb = drop / len(bands)
        for k, key in enumerate(bands):
            st.obox((0, 1.33 - (k + 0.5) * hb, bz + side * 0.04), (cw, hb, 0.015), key)
    if lod == 0:
        for k in range(int(cw / 0.3)):  # гюли на ковре
            plane_ngon(st, V(-cw / 2 + 0.15 + k * 0.3, 1.33 - 0.75 / 7 * 3.5, bz + 0.05), 0.06, 4, "Gold", off=0.0)
        for i in range(int(cw / 0.04)):  # бахрома
            x = -cw / 2 + 0.02 + i * 0.04
            st.obox((x, 1.33 - 0.75 - 0.03, bz + 0.04), (0.012, 0.06, 0.006), "Cream")
    # нижняя выкладка: рулоны ковров пирамидкой, стопка подушек
    rl = 0.95 if W < 2.6 else 1.25
    rx0 = -W / 2 + 0.1 + rl / 2
    sgr = seg(10, lod, 5)
    rolls = [(-0.11, 0.1, 0.42, "Bordo"), (0.11, 0.1, 0.42, "MarketBlue"), (0.0, 0.28, 0.42, "ClothRed")]
    for dx, y, z, key in rolls if lod < 2 else rolls[:2]:
        G.carpet_roll(st, V(rx0 - rl / 2, y, z + dx * 1.9), V(rx0 + rl / 2, y, z + dx * 1.9), 0.1, sgr, key, "Cream", lod)
    px = W / 2 - 0.35
    for k in range(4 if lod < 2 else 1):
        hgt = 0.1 if lod < 2 else 0.4
        y = 0.05 + k * 0.1 if lod < 2 else 0.2
        st.obox((px, y, 0.45), (0.42, hgt, 0.42), ("ClothRed", "Gold", "Turquoise", "Bordo")[k], ry(k * 7 - 10))
        if lod == 0:
            plane_ngon(st, V(px, y + 0.051, 0.45), 0.12, 8, ("Gold", "Bordo", "Cream", "Gold")[k], rx(-90) @ rz(k * 7 - 10))
    return []


# ===================================================================== 7 Adras / Atlas
IKAT = [["AdrasPink", "Gold", "Turquoise", "AdrasPurple", "Cream"], ["ClothRed", "Cream", "Cobalt", "Gold", "AdrasPink"],
        ["AdrasPurple", "Turquoise", "Cream", "ClothRed", "Gold"], ["Turquoise", "AdrasPink", "Gold", "Cobalt", "Cream"]]


def ikat_cut(st, top, w, h, lod, pal, R=I3, off=0.0):
    """Отрез адраса: полосы с зигзаг-границами («пламя» иката)."""
    top = Vector(top)
    nb = 6 if lod == 0 else (3 if lod == 1 else 1)
    zz = 4 if lod == 0 else 2
    hb = h / nb
    for k in range(nb):
        y0, y1 = -k * hb, -(k + 1) * hb
        pts = []
        for i in range(zz + 1):  # верхняя граница слева направо
            pts.append((-w / 2 + w * i / zz, y0 - (0 if k == 0 or i % 2 else hb * 0.35)))
        for i in range(zz, -1, -1):  # нижняя справа налево
            pts.append((-w / 2 + w * i / zz, y1 - (0 if k == nb - 1 or i % 2 else hb * 0.35)))
        plane_poly(st, pts, top, R, pal[k % len(pal)], off=off)
    # обратная сторона — одним цветом
    plane_poly(st, [(w / 2, 0), (-w / 2, 0), (-w / 2, -h), (w / 2, -h)], top, R @ ry(180), pal[0], off=0.004)


def b_adras(st, col, W, lod, rnd):
    posts(st, W, lod)
    canopy(st, W, ("AdrasPink", "Cream"), lod)
    sign(st, W, lod, "AdrasPurple", y=2.4, z=FZ + 0.47)      # на передней кромке: за навесом половину букв закрывала ткань
    # верёвки с перекинутыми отрезами у задних стоек
    for y, z in ((2.1, BZ + 0.06), (1.6, BZ + 0.3)):
        rod(st, V(-W / 2 + 0.04, y, z), V(W / 2 - 0.04, y, z), 0.008, 4, "Rope")
        if y < 2:
            for x in (-W / 2 + 0.035, W / 2 - 0.035):
                st.obox((x, 1.6, BZ + 0.18), (0.03, 0.03, 0.26), "WoodDark")
    n = int((W - 0.2) / 0.3)
    for i in range(n):
        x = -W / 2 + 0.1 + (i + 0.5) * (W - 0.2) / n
        pal = IKAT[i % 4]
        h = 0.95 + (i % 3) * 0.12
        ikat_cut(st, V(x, 2.1, BZ + 0.075), 0.24, h, lod, pal, off=0.0)
        if lod < 2:
            ikat_cut(st, V(x, 2.1, BZ + 0.045), 0.24, h * 0.6, 1, pal[::-1], R=ry(180))
    if lod < 2:
        for i in range(n - 1):
            x = -W / 2 + 0.1 + (i + 1) * (W - 0.2) / n
            ikat_cut(st, V(x, 1.6, BZ + 0.315), 0.22, 0.55, lod, IKAT[(i + 2) % 4], off=0.0)
    # стол: рулоны атласа лёжа рядами
    table(st, -W / 2 + 0.03, W / 2 - 0.03, lod, d=0.95)
    nr = int((W - 0.3) / 0.135)
    for row, (zc, y) in enumerate(((-0.35, 0.0), (-0.68, 0.0), (-0.52, 0.1))):
        if lod == 2 and row:
            break
        cnt = nr if row < 2 else nr - 1
        for i in range(cnt):
            x = -W / 2 + 0.15 + (i + (0.5 if row == 2 else 0)) * 0.135 + 0.06
            key = IKAT[(i + row) % 4][i % 3] if lod < 2 else "AdrasPink"
            r = 0.06
            if lod < 2:
                rod(st, V(x, TABLE_H + r + y, zc + 0.27), V(x, TABLE_H + r + y, zc - 0.27), r, seg(8, lod, 5), key)
                if lod == 0:
                    plane_ring(st, V(x, TABLE_H + r + y, zc + 0.27), 0.015, 0.035, 6, IKAT[(i + row + 1) % 4][0], off=0.002)
        if lod == 2:
            st.obox((0, TABLE_H + 0.06, -0.5), (W - 0.3, 0.12, 0.6), "AdrasPink")
    price(st, -W / 2 + 0.4, TABLE_H, 0.03, lod)
    # нижняя выкладка: короб с рулонами стоймя, манекен с платьем
    bx = -W / 2 + 0.38
    M.crate(st, V(bx, 0, 0.42), (0.5, 0.35, 0.4), I3, wood="WoodMid", lod=min(lod, 1))
    if lod < 2:
        for i in range(6):
            p = V(bx - 0.15 + (i % 3) * 0.15, 0.02, 0.42 - 0.08 + (i // 3) * 0.16)
            rod(st, p, p + V(rnd.uniform(-0.04, 0.04), 0.85 + (i % 2) * 0.1, rnd.uniform(-0.03, 0.03)), 0.05, seg(8, lod, 5),
                IKAT[i % 4][i % 2])
    mx, mz = W / 2 - 0.4, 0.42
    sgm = seg(12, lod, 6)
    lathe(st, V(mx, 0, mz), [(0.18, 0), (0.18, 0.03), (0.0, 0.035)], sgm, "WoodDark")
    rod(st, V(mx, 0.03, mz), V(mx, 0.3, mz), 0.015, 4, "Metal")
    pal = IKAT[0]
    dress = [(0.26, 0.28), (0.21, 0.6), (0.15, 0.92), (0.12, 1.02), (0.15, 1.16), (0.13, 1.3), (0.05, 1.36), (0.0, 1.37)]
    lathe(st, V(mx, 0, mz), dress, sgm, "AdrasPink",
          mi_fn=(lambda b, i: pal[(i + b) % 5] if b < 3 else ("AdrasPurple" if b < 6 else None)) if lod < 2 else None)
    if lod < 2:
        rod(st, V(mx, 1.36, mz), V(mx, 1.45, mz), 0.03, 6, "Sand")
        ball(st, V(mx, 1.53, mz), 0.085, seg(8, lod, 5), 6, "Sand", scale=(0.85, 1.05, 0.9))
        lathe(st, V(mx, 1.5, mz), [(0.095, 0), (0.1, 0.05), (0.07, 0.11), (0, 0.13)], seg(8, lod, 5), "Gold")  # платок
    return []


# ===================================================================== 8 Hats (дўппи, чапаны)
def b_hats(st, col, W, lod, rnd):
    posts(st, W, lod)
    canopy(st, W, ("ClothGreen", "Cream"), lod)
    sign(st, W, lod, "DoppiBlack")
    # штанга с чапанами у задних стоек
    rod(st, V(-W / 2 + 0.04, 2.2, BZ + 0.05), V(W / 2 - 0.04, 2.2, BZ + 0.05), 0.015, 5, "Metal")
    nc = 2 if W < 2.6 else 3
    pals = [("ClothBlue", "Bordo", "ClothGreen", "Gold"), ("Bordo", "Gold", "AdrasPurple", "ClothRed"),
            ("ClothGreen", "Cream", "ClothBlue", "Bordo")]
    for i in range(nc):
        x = -W / 2 + (i + 0.5) * W / nc
        G.chapan(st, V(x, 2.2, BZ + 0.08), 0, 1.0, lod, stripes=pals[i % 3], lining=("ClothRed", "Turquoise", "Gold")[i % 3])
    table(st, -W / 2 + 0.03, W / 2 - 0.03, lod, d=0.95, drape=("ClothGreen", "Gold"))
    # горка-ступени с дўппи
    for k in range(3):
        h, z = 0.08 * (k + 1), -0.38 - k * 0.2
        riser(st, -W / 2 + 0.1, W / 2 - 0.1, z + 0.1, z - 0.1, h, lod, "WoodMid", "Velvet")
        n = int((W - 0.3) / 0.25)
        if lod == 2:
            st.obox((0, TABLE_H + h + 0.05, z), (W - 0.4, 0.1, 0.12), "DoppiBlack")
            continue
        for i, x in enumerate(xs_even(W, n, 0.27)):
            colors = [("DoppiBlack", "Porcelain"), ("DoppiBlack", "Porcelain"), ("Bordo", "Gold"), ("ClothGreen", "Gold")]
            b, m = colors[(i + k) % 4] if (i + k) % 3 == 0 else colors[0]
            G.doppi(st, V(x + (0.06 if k == 1 else 0), TABLE_H + h + 0.008, z), 1.0, rnd.uniform(-12, 12), lod, b, m)
    # передний край: стопки дўппи
    if lod < 2:
        for i, x in enumerate(xs_even(W, 3 if W < 2.6 else 4, 0.35)):
            for j in range(3 if lod == 0 else 1):
                G.doppi(st, V(x, TABLE_H + j * 0.035, -0.14), 1.0, j * 9, lod if j == 2 else 1)
            price(st, x + 0.15, TABLE_H, 0.03, lod)
    # нижняя выкладка: стойка-«ёлка» с дўппи и сундук
    hx, hz = -W / 2 + 0.35, 0.42
    lathe(st, V(hx, 0, hz), [(0.2, 0), (0.2, 0.04), (0, 0.05)], seg(10, lod, 5), "WoodDark")
    rod(st, V(hx, 0.04, hz), V(hx, 1.35, hz), 0.02, 5, "WoodDark")
    for k, (y, rr) in enumerate(((0.55, 0.2), (0.9, 0.15), (1.25, 0.1))):
        lathe(st, V(hx, y, hz), [(rr, 0), (rr, 0.02), (0, 0.02)], seg(10, lod, 5), "WoodMid")
        nd = (4, 3, 1)[k] if lod < 2 else 1
        for i in range(nd):
            a = 2 * math.pi * i / nd + 0.3
            d = rr * 0.55 if nd > 1 else 0
            G.doppi(st, V(hx + math.cos(a) * d, y + 0.02, hz + math.sin(a) * d), 0.9, math.degrees(a), lod,
                    *(("DoppiBlack", "Porcelain") if (i + k) % 3 else ("Bordo", "Gold")))
    cx = W / 2 - 0.42
    st.obox((cx, 0.17, 0.42), (0.6, 0.34, 0.38), "WoodMid")
    if lod < 2:
        st.obox((cx, 0.36, 0.42), (0.62, 0.04, 0.4), "Turquoise")
        for x in (-0.22, 0.22):
            st.obox((cx + x, 0.17, 0.613), (0.05, 0.3, 0.006), "Gold")
        for j in range(3):  # сложенные поясные платки-бельбоги
            st.obox((cx, 0.4 + j * 0.03, 0.42), (0.36 - j * 0.04, 0.03, 0.26), ("ClothRed", "Gold", "ClothGreen")[j])
    return []


# ===================================================================== 9 Jewelry
def b_jewelry(st, col, W, lod, rnd):
    sign(st, W, lod, "AdrasPurple")
    # киоск: боковые стенки, крыша-козырёк, задняя стенка в бархате, витрина «под стеклом»
    zf, zb = 0.15, -1.2
    side = [(zf, 0), (zb, 0), (zb, 2.5), (zf + 0.15, 2.3)]
    for x in (-W / 2 + 0.03, W / 2 - 0.03):
        plane_slab(st, [(-z, y) for z, y in side], V(x, 0, 0), ry(90), "WoodMid", 0.05)
        if lod < 2:
            plane_slab(st, [(-zf - 0.15, 2.3), (-zb, 2.5), (-zb, 2.42), (-zf - 0.15, 2.22)], V(x, 0, 0), ry(90), "Turquoise", 0.07)
    roof_R = rx(math.degrees(math.atan2(0.2, zf + 0.15 - zb)))
    st.obox((0, 2.47, (zf + zb) / 2 + 0.07), (W + 0.1, 0.06, zf - zb + 0.43), "Turquoise", roof_R)
    if lod < 2:
        st.obox((0, 2.27, zf + 0.37), (W + 0.12, 0.14, 0.04), "Gold")
        if lod == 0:
            for i in range(int((W + 0.1) / 0.15)):
                x = -(W + 0.1) / 2 + 0.075 + i * 0.15
                plane_poly(st, [(-0.075, 0), (0.075, 0), (0, -0.07)], V(x, 2.2, zf + 0.393), I3, ("Turquoise", "Gold")[i % 2])
    # задняя стенка: бархат, бусы и серьги на колышках
    st.obox((0, 1.55, zb + 0.02), (W - 0.1, 1.5, 0.04), "WoodDark")
    st.obox((0, 1.55, zb + 0.045), (W - 0.26, 1.36, 0.01), "Velvet")
    beads = [["Gold", "Pomegranate"], ["Turquoise", "Gold"], ["Porcelain"], ["Silver", "Turquoise"], ["Pomegranate", "Gold", "Silver"]]
    if lod < 2:
        for row, y in enumerate((2.05, 1.55)):
            n = int((W - 0.4) / 0.34)
            for i, x in enumerate(xs_even(W, n, 0.36)):
                rod(st, V(x - 0.1, y, zb + 0.05), V(x - 0.1, y, zb + 0.09), 0.006, 3, "Gold")
                rod(st, V(x + 0.1, y, zb + 0.05), V(x + 0.1, y, zb + 0.09), 0.006, 3, "Gold")
                pal = beads[(i + row * 2) % 5]
                if lod == 0:
                    G.necklace(st, V(x, y, zb + 0.065), I3, 0.2, 0.22 + (i % 2) * 0.06, 13, pal, 0.012)
                    G.necklace(st, V(x, y - 0.02, zb + 0.07), I3, 0.16, 0.14, 9, pal[::-1], 0.009)
                    gem(st, V(x, y - 0.27 - (i % 2) * 0.06, zb + 0.07), 0.03, pal[-1], scale=(1, 1.4, 0.6))
                else:
                    chain(st, arc_pts(V(x, y, zb + 0.065), I3, 0.1, 180, 360, 4, sy=2.2), 0.01, 3, pal[0])
        for i, x in enumerate(xs_even(W, int((W - 0.4) / 0.2), 0.3)):  # серьги нижним рядом
            for s_ in (-0.025, 0.025):
                rod(st, V(x + s_, 1.12, zb + 0.06), V(x + s_, 1.07, zb + 0.06), 0.003, 3, "Gold")
                if lod == 0:
                    gem(st, V(x + s_, 1.04, zb + 0.065), 0.016, beads[i % 5][0], scale=(1, 1.6, 0.7))
    # витрина-короб
    vx0, vx1, vz0, vz1, vh = -W / 2 + 0.1, W / 2 - 0.1, 0.05, -0.6, 0.95
    vw, vc = vx1 - vx0, (vz0 + vz1) / 2
    st.obox((0, 0.38, vc), (vw, 0.76, vz0 - vz1), "WoodMid")
    if lod < 2:
        for i in range(int(vw / 0.5)):  # филёнки
            st.obox((vx0 + 0.25 + i * vw / int(vw / 0.5), 0.38, vz0 + 0.005), (vw / int(vw / 0.5) - 0.12, 0.5, 0.01), "WoodDark")
        st.obox((0, 0.06, vz0 + 0.01), (vw + 0.02, 0.12, 0.03), "WoodDark")
    st.obox((0, 0.79, vc), (vw - 0.04, 0.06, vz0 - vz1 - 0.04), "Velvet")
    # рамка стекла + блики (без прозрачности)
    t = 0.025
    for (cx, cz, sx, sz) in ((0, vz0 - t / 2, vw, t), (0, vz1 + t / 2, vw, t), (vx0 + t / 2, vc, t, vz0 - vz1), (vx1 - t / 2, vc, t, vz0 - vz1)):
        st.obox((cx, vh - t / 2, cz), (sx, t, sz), "Gold" if lod < 2 else "WoodDark")  # верхняя рамка стекла
    st.obox((0, 0.775, vc), (vw, 0.03, vz0 - vz1), "WoodDark")  # нижний обвяз
    for x in (vx0 + t / 2, vx1 - t / 2) if lod < 2 else ():
        for z in (vz0 - t / 2, vz1 + t / 2):
            st.obox((x, (vh + 0.79) / 2, z), (t, vh - 0.79, t), "Gold")
    if lod < 2:
        # диагональные блики на «стекле»: параллелограммы, обрезанные по рамке (локальный y = −z Unity)
        gx0, gx1, zf_, zb_ = vx0 + t, vx1 - t, vz0 - t, vz1 + t
        def glint(xf, wdt):
            poly = [(xf, zf_), (xf + wdt, zf_), (xf + wdt - 0.22, zb_), (xf - 0.22, zb_)]
            for lim, sgn in ((gx0, 1), (gx1, -1)):  # отсечение по x (Сазерленд–Ходжмен)
                out = []
                for i in range(len(poly)):
                    p0, p1 = poly[i - 1], poly[i]
                    in0, in1 = sgn * (p0[0] - lim) >= 0, sgn * (p1[0] - lim) >= 0
                    if in0 != in1:
                        k = (lim - p0[0]) / (p1[0] - p0[0])
                        out.append((lim, p0[1] + k * (p1[1] - p0[1])))
                    if in1:
                        out.append(p1)
                poly = out
            if len(poly) >= 3:
                plane_poly(st, [(x_, -z_) for x_, z_ in poly], V(0, vh + 0.002, 0), rx(-90), "Glint")
        x = vx0 + 0.35
        while x < vx1 + 0.1:
            glint(x, 0.06)
            glint(x + 0.1, 0.02)
            x += 0.75
        # блик на передней «стеклянной» стенке
        plane_poly(st, [(vx0 + 0.1, 0.82), (vx1 - 0.1, 0.82), (vx1 - 0.1, 0.835), (vx0 + 0.1, 0.835)], V(0, 0, vz0 + 0.016), I3, "Glint")
    # товар на бархате
    if lod < 2:
        y = 0.825
        nset = int(vw / 0.42)
        for i in range(nset):
            x = vx0 + 0.21 + i * vw / nset
            k = i % 4
            if lod == 1:
                gem(st, V(x, y + 0.01, vc), 0.05, ("Gold", "Silver")[i % 2], scale=(1.5, 0.3, 1))
                continue
            if k == 0:  # кольца
                for j in range(3):
                    p = V(x - 0.1 + j * 0.1, y + 0.012, vc + 0.1)
                    chain(st, arc_pts(p, rx(-90), 0.025, 0, 360, 6), 0.006, 3, ("Silver", "Gold")[j % 2])
                    gem(st, p + V(0, 0.015, -0.025), 0.016, ("Pomegranate", "Turquoise", "Glint")[j])
                G.necklace(st, V(x, y + 0.01, vc - 0.06), rx(-90), 0.3, 0.16, 13, ["Gold", "Pomegranate"], 0.016)
            elif k == 1:  # браслеты
                for j in range(2):
                    chain(st, arc_pts(V(x - 0.09 + j * 0.18, y + 0.015, vc - 0.03), rx(-90), 0.065, 0, 360, 8), 0.011, 4, ("Silver", "Gold")[j])
                G.necklace(st, V(x, y + 0.01, vc + 0.14), rx(-90), 0.28, -0.08, 11, ["Turquoise", "Silver"], 0.015)
            elif k == 2:  # серьги парами
                for j in range(3):
                    for s_ in (-0.02, 0.02):
                        gem(st, V(x - 0.11 + j * 0.11 + s_ * 1.4, y + 0.015, vc + 0.05), 0.022, ("Silver", "Gold", "Turquoise")[j], scale=(1, 0.6, 1.6))
                G.necklace(st, V(x, y + 0.01, vc - 0.08), rx(-90), 0.3, 0.12, 15, ["Porcelain"], 0.015)
            else:  # колье-«зебигардон» на бюсте
                lathe(st, V(x, y, vc - 0.05), [(0.07, 0), (0.05, 0.05), (0.04, 0.14), (0.08, 0.18), (0.09, 0.22), (0, 0.24)],
                      seg(8, lod, 5), "Velvet")
                G.necklace(st, V(x, y + 0.21, vc + 0.04), rx(-25), 0.15, 0.06, 9, ["Gold", "Turquoise"], 0.012)
    bulb(st, -W * 0.2, 2.15, -0.25, lod)
    bulb(st, W * 0.2, 2.15, -0.25, lod)
    return []


# ===================================================================== 10 Knives (Чуст)
def b_knives(st, col, W, lod, rnd):
    sign(st, W, lod, "WoodDark", legs=True)
    # зонт на консоли: стойка сзади, кронштейн, восьмигранный купол
    pz, cz, cy = -1.1, -0.4, 2.35
    rod(st, V(0, 0, pz), V(0, 2.6, pz), 0.03, 6, "Metal")
    st.obox((0, 0.03, pz), (0.5, 0.06, 0.48), "WoodDark")
    rod(st, V(0, 2.6, pz), V(0, 2.78, cz), 0.022, 5, "Metal")
    if lod < 2:
        rod(st, V(0, 2.1, pz), V(0, 2.6, pz + 0.5), 0.015, 4, "Metal")
    nseg = (8, 8, 6)[lod]
    rxu, rzu = W / 2 + 0.06, 0.95
    apex = V(0, 2.78, cz)
    ring = [V(math.cos(2 * math.pi * (i + 0.5) / nseg) * rxu, cy, cz + math.sin(2 * math.pi * (i + 0.5) / nseg) * rzu) for i in range(nseg)]
    for i in range(nseg):
        j = (i + 1) % nseg
        key = ("ClothRed", "Cream")[i % 2]
        st.m.face([ring[i], ring[j], apex], st.k(key), out=(0, 1, 0))
        st.m.face([ring[i] - UP * 0.01, ring[j] - UP * 0.01, apex - UP * 0.01], st.k(key), out=(0, -1, 0))
        if lod < 2:
            mid = (ring[i] + ring[j]) / 2
            tri = [ring[i], ring[j], mid - UP * 0.12]
            st.m.face(tri, st.k(("Cream", "ClothRed")[i % 2]), out=mid - apex)
            st.m.face(tri, st.k(("Cream", "ClothRed")[i % 2]), out=apex - mid)
    # наклонная доска-мольберт с ножами веером
    R = rx(-16)
    bw, bh = W - 0.5, 1.0
    bc = V(0, 1.5, -0.95)
    st.obox(bc, (bw, bh, 0.04), "WoodDark", R)
    st.obox(bc + R @ V(0, 0, 0.022), (bw - 0.08, bh - 0.08, 0.006), "Velvet", R)
    for x in (-bw / 2 + 0.1, bw / 2 - 0.1):
        rod(st, V(x, 0, -0.75), bc + R @ V(x, bh / 2 - 0.05, 0.0) - V(0, 0, 0.0), 0.025, 4, "WoodMid")
        if lod < 2:
            rod(st, V(x, 0, -1.25), V(x, 1.55, -1.02), 0.025, 4, "WoodMid")
    nk = (9 if W < 2.6 else 11) if lod < 2 else 0
    piv = bc + R @ V(0, -bh / 2 + 0.1, 0.03)
    handles = ["DoppiBlack", "Bordo", "WoodLight", "Porcelain", "Turquoise", "Leather"]
    for k in range(nk):
        ang = -68 + 136 * k / (nk - 1)
        Rk = R @ rz(ang)
        G.knife(st, piv + Rk @ V(0, 0.06, 0), Rk, 2.4 if k % 2 == 0 else 2.0, lod, handle=handles[k % len(handles)])
    if lod < 2:
        ball(st, piv + R @ V(0, 0, 0.01), 0.04, 6, 4, "Gold")
        for s_ in (-1, 1):  # ножны по краям доски
            for j in range(2):
                p = bc + R @ V(s_ * (bw / 2 - 0.1 - j * 0.11), 0.4, 0.03)
                plane_slab(st, [(-0.035, 0), (0.035, 0), (0.042, -0.34), (0.0, -0.46), (-0.042, -0.34)], p, R, "Leather", 0.03)
                if lod == 0:
                    plane_poly(st, [(-0.008, -0.03), (0.008, -0.03), (0.008, -0.4), (-0.008, -0.4)], p, R, "Gold", off=0.016)
                    plane_slab(st, [(-0.02, 0), (0.02, 0), (0.02, 0.14), (-0.02, 0.14)], p, R, handles[j], 0.03)
    else:
        st.obox(bc + R @ V(0, 0, 0.03), (bw * 0.6, bh * 0.4, 0.02), "Silver", R)
    # низкий столик: брусок-точило, ножи на сукне, ножны стопкой
    table(st, -W / 2 + 0.1, W / 2 - 0.1, lod, y=0.78, d=0.62)
    ty = 0.78
    if lod < 2:
        st.obox((0, ty + 0.005, -0.31), (W - 0.3, 0.01, 0.5), "Velvet")
        st.obox((-W / 2 + 0.4, ty + 0.03, -0.3), (0.26, 0.05, 0.1), "WoodDark")
        st.obox((-W / 2 + 0.4, ty + 0.075, -0.3), (0.22, 0.04, 0.07), "Stone")
        nf = int((W - 1.1) / 0.14) if lod == 0 else 0
        for i in range(nf):
            G.knife(st, V(-W / 2 + 0.78 + i * 0.14, ty + 0.014, -0.06), rx(-90), 1.6, lod, handle=handles[i % 5])
        for j in range(3 if lod == 0 else 1):
            st.obox((W / 2 - 0.42, ty + 0.025 + j * 0.03, -0.3), (0.32, 0.028, 0.06), "Leather", ry(10 * j - 10))
        price(st, W / 2 - 0.65, ty, 0.03, lod)
    # нижняя выкладка: точильный круг на станине
    gx, gz = -W / 2 + 0.38, 0.42
    for s_ in (-1, 1):
        rod(st, V(gx - 0.17, 0, gz + s_ * 0.08), V(gx, 0.55, gz + s_ * 0.08), 0.025, 4, "WoodMid")
        rod(st, V(gx + 0.17, 0, gz + s_ * 0.08), V(gx, 0.55, gz + s_ * 0.08), 0.025, 4, "WoodMid")
    rod(st, V(gx, 0.55, gz - 0.13), V(gx, 0.55, gz + 0.13), 0.015, 4, "Metal")
    lathe(st, V(gx, 0.55, gz - 0.04), [(0.22, 0), (0.22, 0.08)], seg(14, lod, 6), "Stone", R=FACE_FWD)
    if lod < 2:
        plane_ring(st, V(gx, 0.55, gz + 0.04), 0.05, 0.08, seg(14, lod, 6), "WoodDark", off=0.002)
    if lod < 2:
        st.obox((W / 2 - 0.4, 0.2, 0.42), (0.36, 0.4, 0.36), "WoodMid")  # табурет
        st.obox((W / 2 - 0.4, 0.41, 0.42), (0.4, 0.03, 0.4), "WoodDark")
    return []


# ===================================================================== 11 Dairy
def b_dairy(st, col, W, lod, rnd):
    sign(st, W, lod, "ClothBlue")
    # крытый прилавок: стойки, сплошная скатная крыша, кремовая задняя стенка, крюки с казы
    posts(st, W, lod, beam=False)
    R = rx(math.degrees(math.atan2(0.4, 1.95)))
    st.obox((0, 2.55, -0.39), (W + 0.16, 0.07, 1.9), "MarketBlue", R)
    if lod < 2:
        st.obox((0, 2.38, 0.56), (W + 0.18, 0.16, 0.04), "Cream")
        if lod == 0:
            n = int((W + 0.18) / 0.16)
            for i in range(n):
                x = -(W + 0.18) / 2 + (i + 0.5) * (W + 0.18) / n
                plane_poly(st, [(-0.08, 0), (0.08, 0), (0, -0.07)], V(x, 2.3, 0.582), I3, ("ClothWhite", "MarketBlue")[i % 2])
    st.obox((0, 1.75, BZ + 0.03), (W - 0.08, 1.6, 0.03), "Cream")
    if lod < 2:
        rod(st, V(-W / 2 + 0.1, 2.08, BZ + 0.15), V(W / 2 - 0.1, 2.08, BZ + 0.15), 0.012, 4, "Metal")
        nk = int((W - 0.3) / 0.16)
        for i in range(nk):
            x = -W / 2 + 0.2 + i * (W - 0.4) / max(nk - 1, 1)
            ln = 0.42 + (i % 3) * 0.08
            top = V(x, 2.06, BZ + 0.15)
            rod(st, top, top - UP * 0.08, 0.003, 3, "Rope", cap=False)
            if i % 4 == 3 and lod == 0:  # казы кольцом
                chain(st, arc_pts(top - UP * 0.2, I3, 0.12, 90, 450, 8), 0.025, 5, "Kazy")
            else:
                pts = [top - UP * 0.08, top - UP * (0.08 + ln * 0.5) + V(0.02, 0, 0), top - UP * (0.08 + ln) + V(-0.01, 0, 0.02)]
                if lod == 0:
                    chain(st, pts, 0.028, 6, "Kazy")
                    ball(st, pts[-1], 0.028, 6, 3, "Kazy")
                else:
                    rod(st, pts[0], pts[-1], 0.028, 4, "Kazy")
    # прилавок с плиткой «бело-бирюза» и мраморной столешницей
    cw, cd, ch = W - 0.12, 0.85, 0.92
    st.obox((0, ch / 2, -cd / 2), (cw, ch, cd), "WoodMid")
    st.obox((0, ch + 0.02, -cd / 2 + 0.02), (cw + 0.06, 0.04, cd + 0.06), "Porcelain")
    if lod == 0:
        nx, ny = int(cw / 0.16), 5
        for i in range(nx):
            for j in range(ny):
                x0 = -cw / 2 + cw * i / nx
                y0 = 0.08 + (ch - 0.14) * j / ny
                plane_poly(st, [(x0 + 0.005, y0 + 0.005), (x0 + cw / nx - 0.005, y0 + 0.005), (x0 + cw / nx - 0.005, y0 + (ch - 0.14) / ny - 0.005),
                                (x0 + 0.005, y0 + (ch - 0.14) / ny - 0.005)], V(0, 0, 0.002), I3, ("Porcelain", "Turquoise")[(i + j) % 2])
    elif lod == 1:
        st.obox((0, ch / 2, 0.003), (cw - 0.04, ch - 0.14, 0.006), "Porcelain")
        st.obox((0, ch * 0.7, 0.006), (cw - 0.04, 0.12, 0.006), "Turquoise")
    ty = ch + 0.04
    sg = seg(10, lod, 6)
    if lod < 2:
        # весы с циферблатом
        sx = -W / 2 + 0.3
        st.obox((sx, ty + 0.06, -0.3), (0.24, 0.12, 0.2), "Porcelain")
        st.obox((sx, ty + 0.18, -0.36), (0.16, 0.16, 0.06), "Porcelain")
        plane_ngon(st, V(sx, ty + 0.19, -0.33), 0.06, 10, "Cream", off=0.001)
        plane_poly(st, [(-0.003, 0), (0.003, 0), (0.002, 0.05), (-0.002, 0.05)], V(sx, ty + 0.19, -0.327), rz(-25), "ClothRed")
        lathe(st, V(sx, ty + 0.12, -0.27), [(0.05, 0), (0.12, 0.02), (0.11, 0.022), (0, 0.008)], sg, "Silver")
        # банки каймака, миски сюзьмы, поднос курта
        items = ["jar", "bowl", "kurt", "jar", "bowl", "jar"][: max(3, int((W - 0.7) / 0.3))]
        for i, kind in enumerate(items):
            x = -W / 2 + 0.65 + i * (W - 0.85) / max(len(items) - 1, 1)
            z = -0.3 if i % 2 == 0 else -0.55
            c = V(x, ty, z)
            if kind == "jar":
                for j in range(2 if lod == 0 else 1):
                    jar(st, c + V(j * 0.15 - 0.07, 0, (j % 2) * 0.08), 0.07, 0.18, seg(8, lod, 5), "Porcelain", "Cobalt",
                        label="Cream" if lod == 0 else None)
            elif kind == "bowl":
                bowl(st, c, 0.16, 0.09, "RishtanTurq", "Porcelain", fill="Kurt", fill_h=0.1, segs=sg)
                if lod == 0:
                    lathe(st, c + V(0.0, 0.13, 0.0), [(0.06, 0), (0.0, 0.05)], 6, "Cream", cap_bottom=False)
            else:
                st.obox(c + UP * 0.015, (0.42, 0.03, 0.32), "WoodMid")
                M.mound_rect(st, c + UP * 0.03, I3, 0.38, 0.28, 0.09, "Kurt", 0.02, rnd, pile=M.pile_of("Kurt"))
                if lod == 0:
                    for q in range(10):
                        ball(st, c + V(rnd.uniform(-0.14, 0.14), 0.1, rnd.uniform(-0.09, 0.09)), 0.028, 6, 4, "Kurt")
            price(st, x + 0.12, ty, 0.03, lod)
    else:
        st.obox((0, ty + 0.06, -0.4), (W - 0.6, 0.12, 0.3), "Porcelain")
    # нижняя выкладка: бидоны
    for i, x in enumerate((-W / 2 + 0.35, -W / 2 + 0.72)):
        prof = [(0.13, 0), (0.14, 0.04), (0.14, 0.4), (0.08, 0.5), (0.07, 0.58), (0.09, 0.6), (0.0, 0.62)]
        lathe(st, V(x, 0, 0.42 - i * 0.05), prof, seg(10, lod, 6), ["Silver", "Silver", "Silver", "Metal", "Metal", "Metal"])
    if lod < 2:
        M.crate(st, V(W / 2 - 0.4, 0, 0.42), (0.55, 0.2, 0.4), I3, wood="WoodLight", lod=min(lod, 1))
        M.mound_rect(st, V(W / 2 - 0.4, 0.09, 0.42), I3, 0.5, 0.36, 0.08, "Kurt", 0.018, rnd, pile=M.pile_of("Kurt"))
    bulb(st, 0.0, 2.05, -0.45, lod)
    return []


# ===================================================================== 12 Honey & nuts
def comb_frame(st, c, w, h, lod, yaw=0):
    R = ry(yaw)
    c = Vector(c)
    st.obox(c, (w, h, 0.03), "WoodLight", R)
    plane_poly(st, [(-w / 2 + 0.02, -h / 2 + 0.02), (w / 2 - 0.02, -h / 2 + 0.02), (w / 2 - 0.02, h / 2 - 0.02), (-w / 2 + 0.02, h / 2 - 0.02)],
               c, R, "Navvot", off=0.017)
    if lod == 0:
        r = 0.02
        for j in range(int((h - 0.06) / (r * 1.75))):
            for i in range(int((w - 0.06) / (r * 2))):
                x = -w / 2 + 0.04 + i * r * 2 + (r if j % 2 else 0)
                y = -h / 2 + 0.04 + j * r * 1.75
                if x < w / 2 - 0.03:
                    plane_ngon(st, c + R @ V(x, y, 0), r * 0.8, 6, "Honey", R, off=0.019, phase=math.pi / 6)


def b_honey(st, col, W, lod, rnd):
    posts(st, W, lod)
    canopy(st, W, ("ClothYellow", "ClothOrange"), lod)
    sign(st, W, lod, "Honey")
    table(st, -W / 2 + 0.03, W / 2 - 0.03, lod, drape=("ClothYellow", "ClothOrange"))
    sg = seg(10, lod, 6)
    # ступенька в глубине: большие банки; спереди пирамида малых
    riser(st, -W / 2 + 0.1, W / 2 - 0.1, -0.65, -1.0, 0.16, lod, "WoodMid", "ClothOrange")
    nb = int((W - 0.3) / 0.2)
    for i, x in enumerate(xs_even(W, nb, 0.25)):
        if lod == 2:
            break
        jar(st, V(x, TABLE_H + 0.168, -0.83), 0.075, 0.2, sg, "Honey", ("Gold", "ClothRed", "Cream")[i % 3], label="Cream" if lod == 0 else None)
    if lod == 2:
        st.obox((0, TABLE_H + 0.27, -0.83), (W - 0.4, 0.2, 0.15), "Honey")
    # пирамида банок
    px = -W / 2 + 0.55 if W < 2.6 else -W / 2 + 0.7
    if lod < 2:
        for lay, n in enumerate((4, 3, 2, 1) if lod == 0 else (3, 2, 1)):
            for i in range(n):
                c = V(px + (i - (n - 1) / 2) * 0.1, TABLE_H + lay * 0.115, -0.3 - (0 if lay == 0 else 0.0))
                jar(st, c, 0.045, 0.1, seg(8, lod, 5), "Honey", ("Gold", "ClothRed")[(i + lay) % 2])
            if lay < 3:
                st.obox((px, TABLE_H + lay * 0.115 + 0.112, -0.3), (n * 0.1 - 0.05, 0.006, 0.12), "WoodLight")
        # рамки сот стоймя и кусок сот на тарелке
        comb_frame(st, V(0.1 if W < 2.6 else 0.0, TABLE_H + 0.16, -0.45), 0.36, 0.3, lod, yaw=-8)
        if W > 2.6:
            comb_frame(st, V(0.45, TABLE_H + 0.16, -0.47), 0.36, 0.3, lod, yaw=10)
        cx = W / 2 - 0.45
        plate(st, V(cx, TABLE_H, -0.3), 0.18, "Porcelain", sg)
        st.obox((cx, TABLE_H + 0.05, -0.3), (0.2, 0.08, 0.14), "Navvot", ry(15))
        if lod == 0:
            for j in range(2):
                for i in range(4):
                    plane_ngon(st, V(cx, TABLE_H + 0.05, -0.3) + ry(15) @ V(-0.075 + i * 0.05 + j * 0.025, -0.02 + j * 0.04, 0.071), 0.018, 6,
                               "Honey", ry(15))
            # ложка-веретено для мёда
            p0 = V(cx + 0.1, TABLE_H + 0.02, -0.2)
            rod(st, p0, p0 + V(0.12, 0.08, 0.06), 0.006, 4, "WoodLight")
            for k in range(3):
                lathe(st, p0 - V(0.01 * k, 0.004 * k, 0.004 * k), [(0.0, -0.01), (0.018, 0.0), (0.0, 0.01)], 6, "Honey", R=rz(-60))
        price(st, px + 0.25, TABLE_H, 0.03, lod)
        price(st, cx + 0.15, TABLE_H, 0.03, lod)
    # нижняя выкладка: мешки фундука, фисташек, семечек
    goods = [("Hazelnut", "Hazelnut"), ("Pistachio", "Pistachio"), ("Seeds", "Seeds")]
    for i, (key, item) in enumerate(goods):
        x = (i - 1) * (0.5 if W < 2.6 else 0.7)
        G.sack(st, V(x, 0, 0.45), 0.17, 0.34, seg(10, lod, 6), key)
        if lod == 0:
            for q in range(9):
                a, rr = rnd.uniform(0, 6.28), rnd.uniform(0, 0.1)
                p = V(x + math.cos(a) * rr, 0.36 + 0.07 * (1 - rr / 0.16) + 0.01, 0.45 + math.sin(a) * rr)
                if key == "Seeds":
                    gem(st, p, 0.012, "Seeds" if q % 3 else "Cream", scale=(0.7, 0.5, 1.4))
                elif key == "Pistachio":
                    gem(st, p, 0.014, "Pistachio" if q % 2 else "Sand", scale=(1, 0.8, 1.3))
                else:
                    ball(st, p, 0.016, 5, 3, "Hazelnut")
            st.obox((x, 0.2, 0.45 + 0.185), (0.14, 0.09, 0.005), "Cream")  # бирка
    bulb(st, 0.0, 2.05, -0.4, lod)
    return []


# ===================================================================== 13 Copper
def copper_tray(st, c, r, lod, R=FACE_FWD, key="Copper"):
    segs = seg(16, lod, 6)
    c = Vector(c)
    lathe(st, c, [(r * 0.85, 0), (r, 0.012), (r * 0.98, 0.016), (r * 0.9, 0.01), (0, 0.008)], segs, key, R=R)
    if lod < 2:
        Rf = R @ rx(-90)
        n = c + R @ (UP * 0.011)
        plane_ring(st, n, r * 0.6, r * 0.72, segs, "Gold", Rf)
        plane_ngon(st, n, r * 0.25, segs, "Gold", Rf, off=0.001)
        if lod == 0:
            for k in range(8):  # чеканка: «миндалины» между кольцами
                a = 2 * math.pi * k / 8
                plane_ngon(st, n + Rf @ V(math.cos(a) * r * 0.45, math.sin(a) * r * 0.45, 0), r * 0.07, 4, "Gold", Rf,
                           off=0.001, phase=a)


def mortar(st, c, s, lod, key="Gold"):
    c = Vector(c)
    lathe(st, c, [(0.06 * s, 0), (0.05 * s, 0.03 * s), (0.065 * s, 0.11 * s), (0.075 * s, 0.13 * s), (0.06 * s, 0.13 * s), (0.04 * s, 0.03 * s)],
          seg(10, lod, 5), key)
    rod(st, c + V(0, 0.06 * s, 0), c + V(0.04 * s, 0.22 * s, -0.02 * s), 0.012 * s, 5, key, r1=0.018 * s)


def b_copper(st, col, W, lod, rnd):
    posts(st, W, lod)
    canopy(st, W, ("ClothOrange", "Cream"), lod)
    sign(st, W, lod, "Copper")
    # стена из досок с чеканными подносами
    wz = BZ + 0.06
    st.obox((0, 1.65, wz), (W - 0.08, 1.5, 0.04), "WoodMid")
    if lod == 0:
        n = int((W - 0.1) / 0.18)
        for i in range(n):
            st.obox((-W / 2 + 0.05 + (i + 0.5) * (W - 0.1) / n, 1.65, wz + 0.021), ((W - 0.1) / n - 0.012, 1.5, 0.004),
                    ("WoodLight", "WoodMid")[i % 2])
    trays = [(0, 1.98, 0.27), (-0.62, 2.1, 0.17), (0.62, 2.1, 0.17), (-0.66, 1.72, 0.12), (0.66, 1.72, 0.12)]
    if W > 2.6:
        trays += [(-1.12, 1.95, 0.2), (1.12, 1.95, 0.2)]
    for i, (x, y, r) in enumerate(trays if lod < 2 else trays[:3]):
        copper_tray(st, V(x, y, wz + 0.03), r, lod, key=("Copper", "Gold")[i % 3 == 2])
        if lod < 2:
            rod(st, V(x, y + r + 0.02, wz + 0.02), V(x, y + r + 0.02, wz + 0.06), 0.006, 3, "Metal")
    # полка с кумганами и ступками
    sy = 1.32
    st.obox((0, sy, wz + 0.14), (W - 0.2, 0.03, 0.24), "WoodDark")
    if lod < 2:
        for x in (-W / 2 + 0.2, W / 2 - 0.2):
            plane_slab(st, [(0, 0), (0.2, 0), (0, -0.18)], V(x, sy - 0.015, wz + 0.02), ry(-90), "WoodDark", 0.03)
        n = int((W - 0.3) / 0.3)
        for i, x in enumerate(xs_even(W, n, 0.28)):
            if i % 2 == 0:
                G.kumgan(st, V(x, sy + 0.015, wz + 0.14), 0.95, seg(10, lod, 6), lod, key=("Copper", "Gold")[(i // 2) % 2])
            else:
                mortar(st, V(x, sy + 0.015, wz + 0.14), 1.2, lod, key=("Gold", "Copper")[(i // 2) % 2])
    # стол: стопки подносов, наковальня, молоток, ступка, кумган
    table(st, -W / 2 + 0.03, W / 2 - 0.03, lod, y=0.8, d=0.85)
    ty = 0.8
    if lod < 2:
        for j in range(4 if lod == 0 else 1):
            copper_tray(st, V(-W / 2 + 0.38, ty + j * 0.02, -0.35), 0.24 - j * 0.02, 1 if j < 3 else lod, R=I3)
        ax = -0.05 if W < 2.6 else -0.2
        st.obox((ax, ty + 0.06, -0.3), (0.16, 0.12, 0.16), "WoodDark")  # чурбак
        st.obox((ax, ty + 0.15, -0.3), (0.2, 0.06, 0.08), "CastIron")
        if lod == 0:
            rod(st, V(ax + 0.1, ty + 0.18, -0.3), V(ax + 0.16, ty + 0.2, -0.3), 0.025, 4, "CastIron", r1=0.008)
        rod(st, V(ax + 0.05, ty + 0.012, -0.12), V(ax + 0.28, ty + 0.012, -0.07), 0.01, 4, "WoodLight")
        st.obox((ax + 0.05, ty + 0.025, -0.12), (0.03, 0.05, 0.08), "Metal", ry(12))
        mortar(st, V(W / 2 - 0.65, ty, -0.32), 1.3, lod)
        G.kumgan(st, V(W / 2 - 0.3, ty, -0.4), 1.25, seg(10, lod, 6), lod)
        if W > 2.6:
            G.kumgan(st, V(0.35, ty, -0.5), 1.1, seg(10, lod, 6), lod, key="Gold", accent="Copper")
        price(st, -W / 2 + 0.55, ty, 0.03, lod)
    else:
        st.obox((0, ty + 0.1, -0.35), (W - 0.6, 0.2, 0.3), "Copper")
    # нижняя выкладка: таз-лаган и высокий кувшин
    lathe(st, V(-W / 2 + 0.42, 0, 0.42), [(0.16, 0), (0.26, 0.1), (0.3, 0.18), (0.33, 0.2), (0.29, 0.19), (0.0, 0.03)], seg(14, lod, 6),
          ["Copper", "Copper", "Gold", "Gold", "Copper"])
    G.kumgan(st, V(W / 2 - 0.4, 0, 0.42), 2.2, seg(12, lod, 6), lod)
    if lod < 2:
        G.kumgan(st, V(W / 2 - 0.7, 0, 0.5), 1.6, seg(10, lod, 6), lod, key="Gold", accent="Copper")
    bulb(st, 0.0, 2.05, -0.35, lod)
    return []


# ===================================================================== 14 MelonPile (без стола)
def b_melonpile(st, col, W, lod, rnd):
    sign(st, W, lod, "ClothGreen", legs=True)
    objs = []
    # мешковина на земле
    n = 14
    pts = []
    for i in range(n):
        a = 2 * math.pi * i / n
        pts.append((math.cos(a) * (W / 2 - 0.08) * rnd.uniform(0.92, 1.0), math.sin(a) * 0.85 * rnd.uniform(0.9, 1.0)))
    plane_slab(st, pts, V(0, 0.006, -0.2), rx(-90), "Burlap", 0.012)
    # гора дынь: холм + настоящие дыни/арбузы/тыквы
    mw, md = W - 0.5, 1.15
    mh = 0.34
    base = V(0, 0.012, -0.25)
    M.mound_rect(st, base, I3, mw, md, mh, "MelonYellow", 0.05, rnd, nx=6 if lod < 2 else 3, nz=5 if lod < 2 else 2, pile=M.pile_of("Melon"))

    def hgt(u, v):
        return mh * max(0.0, 1 - 0.55 * u * u - 0.55 * v * v)
    if lod == 0:
        spots = []
        nm = 6 if W < 2.6 else 8
        for j in range(4):
            for i in range(nm - j % 2):
                u = -0.9 + 1.8 * (i + 0.5 * (j % 2)) / (nm - 1) + rnd.uniform(-0.03, 0.03)
                spots.append((u, -0.82 + 0.55 * j + rnd.uniform(-0.05, 0.05)))
        for k, (u, v) in enumerate(spots):
            kind = "Watermelon" if k % 5 == 1 else "Melon"
            ob = P.BUILDERS[kind](col, k % 2, 1)
            rr = 0.15 if kind == "Watermelon" else 0.12
            ob.location = L.U(u * mw / 2, base.y + hgt(u, v) + rr * 0.55, base.z + v * md / 2)
            ob.rotation_euler = (rnd.uniform(-0.2, 0.2), rnd.uniform(-0.2, 0.2), rnd.uniform(0, 6.28))
            objs.append(ob)
        for k in range(4):  # верх горы
            ob = P.BUILDERS["Melon"](col, k, 1)
            ob.location = L.U((k - 1.5) * 0.3, base.y + mh + 0.2, base.z + 0.05 * (k % 2))
            ob.rotation_euler = (0.1, 0, rnd.uniform(0, 6.28))
            objs.append(ob)
    # тыквы по краю
    for k, (x, z) in enumerate(((-W / 2 + 0.3, 0.45), (W / 2 - 0.32, 0.42), (-W / 2 + 0.55, 0.55), (0.1, 0.5))):
        if lod == 2 and k > 1:
            break
        pr = 0.15 + 0.03 * (k % 2)
        G.pumpkin(st, V(x, 0.012, z), pr, seg(12, lod, 6), ("Orange", "Orange", "MelonYellow", "Orange")[k],
                  ("Kuraga", "Kuraga", "MelonNet", "Kuraga")[k], lod)
    if lod == 1:
        for k in range(6):
            u, v = -0.6 + 0.24 * k, (-0.3, 0.3)[k % 2]
            ball(st, V(u * mw / 2, base.y + hgt(u, v) + 0.06, base.z + v * md / 2), 0.12, 8, 5,
                 ("MelonYellow", "WatermelonDark", "MelonNet")[k % 3], scale=(1, 1, 1.3))
    # стойка-«гамак» сзади: А-рамы, перекладина, провисшая сетка с дынями
    fz = -1.1
    for x in (-W / 2 + 0.06, W / 2 - 0.06):
        rod(st, V(x, 0, fz + 0.22), V(x, 1.75, fz), 0.03, (5, 4, 4)[lod], "WoodDark")
        rod(st, V(x, 0, fz - 0.21), V(x, 1.75, fz), 0.03, (5, 4, 4)[lod], "WoodDark")
    rod(st, V(-W / 2 + 0.04, 1.72, fz), V(W / 2 - 0.04, 1.72, fz), 0.03, (6, 4, 4)[lod], "WoodMid")
    nh = 2
    hw = (W - 0.3) / nh
    for h in range(nh):
        x0 = -W / 2 + 0.15 + h * hw + 0.04
        x1 = x0 + hw - 0.08
        nx, nzs = (6, 4) if lod == 0 else ((4, 2) if lod == 1 else (2, 1))
        grid = {}
        for i in range(nx + 1):
            t = i / nx
            sag = 0.32 * (1 - (2 * t - 1) ** 2)
            for j in range(nzs + 1):
                s = j / nzs * 2 - 1
                y = 1.42 - sag - 0.1 * (1 - s * s)
                grid[i, j] = V(x0 + (x1 - x0) * t, y, fz + s * 0.2)
        for i in range(nx):
            for j in range(nzs):
                q = [grid[i, j], grid[i + 1, j], grid[i + 1, j + 1], grid[i, j + 1]]
                key = "Rope" if (i + j) % 2 == 0 or lod == 2 else "Burlap"
                st.m.face(q, st.k(key), out=(0, 1, 0))
                st.m.face([p - UP * 0.008 for p in q], st.k(key), out=(0, -1, 0))
        if lod < 2:
            for (xe, je) in ((x0, 0), (x0, nzs), (x1, 0), (x1, nzs)):
                p = grid[0 if xe == x0 else nx, je]
                rod(st, p, V(xe, 1.7, fz), 0.006, 3, "Rope", cap=False)
        if lod == 0:
            for k in range(3):
                t = 0.25 + 0.25 * k
                sag = 0.32 * (1 - (2 * t - 1) ** 2)
                ob = P.BUILDERS["Melon"](col, (k + h) % 2, 1)
                ob.location = L.U(x0 + (x1 - x0) * t, 1.42 - sag - 0.1 + 0.1, fz)
                ob.rotation_euler = (0, 0, math.radians(90 + rnd.uniform(-10, 10)))
                objs.append(ob)
        elif lod == 1:
            for k in range(2):
                ball(st, V(x0 + (x1 - x0) * (0.33 + 0.34 * k), 1.22, fz), 0.12, 8, 5, "MelonYellow", scale=(1.3, 1, 1))
    # тент-полотно на двух шестах
    if lod < 2:
        for x in (-W / 2 + 0.05, W / 2 - 0.05):
            rod(st, V(x, 0, 0.62), V(x, 2.15, 0.62), 0.025, 4, "WoodDark")
            rod(st, V(x, 1.75, fz), V(x, 2.45, fz), 0.03, 4, "WoodDark")
    tg = {}
    ny_ = 4 if lod < 2 else 1
    for j in range(ny_ + 1):
        s = j / ny_
        for i in range(2):
            x = (-W / 2 - 0.05) if i == 0 else (W / 2 + 0.05)
            tg[i, j] = V(x, 2.45 + (2.15 - 2.45) * s - 0.12 * math.sin(math.pi * s), fz + (0.7 - fz) * s)
    for j in range(ny_):
        q = [tg[0, j], tg[1, j], tg[1, j + 1], tg[0, j + 1]]
        key = ("ClothBlue", "ClothWhite")[j % 2] if lod < 2 else "ClothBlue"
        st.m.face(q, st.k(key), out=(0, 1, 0.2))
        st.m.face([p - UP * 0.01 for p in q], st.k(key), out=(0, -1, -0.2))
    # доска-ценник «Қовун»
    if lod < 2:
        chalk_board(st, V(W / 2 - 0.25, 0, 0.7), lod)
    return objs


# ===================================================================== 15 Flowers
def bucket(st, c, r, h, segs, key):
    lathe(st, c, [(r * 0.75, 0), (r, h), (r * 0.94, h), (r * 0.7, 0.01)], segs, key)


def b_flowers(st, col, W, lod, rnd):
    posts(st, W, lod)
    canopy(st, W, ("ClothGreen", "ClothWhite"), lod)
    sign(st, W, lod, "RosePink")
    heads = [["RoseRed", "RosePink"], ["Porcelain", "PepperYellow"], ["FlowerPurple", "Porcelain"], ["RosePink", "Cream"],
             ["PepperYellow", "Orange"], ["RoseRed"]]
    # ступенчатый стеллаж из трёх ярусов
    sw = W - 0.16
    for k in range(3):
        h, z = 0.32 * (k + 1), -0.15 - k * 0.36
        st.obox((0, h / 2, z), (sw, h, 0.34), ("WoodLight", "CrateGreen", "WoodMid")[k])
        if lod == 0:
            st.obox((0, h - 0.015, z + 0.172), (sw, 0.03, 0.006), "WoodDark")
        n = int((sw - 0.1) / 0.36)
        for i, x in enumerate(xs_even(sw, n, 0.2)):
            c = V(x, h, z)
            if lod == 2:
                gem(st, c + UP * 0.25, 0.16, heads[(i + k) % 6][0], scale=(1, 0.9, 1))
                continue
            if k == 0 and i % 2 == 1:  # рассада в горшочках
                for j in range(4 if lod == 0 else 1):
                    p = c + V((j % 2 - 0.5) * 0.11, 0, (j // 2 - 0.5) * 0.11) if lod == 0 else c
                    lathe(st, p, [(0.035, 0), (0.05, 0.08), (0.045, 0.08), (0.0, 0.06)], seg(8, lod, 5), "Terracotta")
                    gem(st, p + UP * 0.12, 0.055, "LeafBright", scale=(1, 0.9, 1))
                    if lod == 0:
                        gem(st, p + UP * 0.17, 0.02, heads[(i + j) % 6][0])
                continue
            bucket(st, c, 0.11, 0.2, seg(8, lod, 6), ("Metal", "Turquoise", "Silver")[(i + k) % 3])
            G.flower_bunch(st, c + UP * 0.12, 1.15, 5 if lod == 0 else 4, rnd, heads[(i + k) % 6], lod)
    # подвесные кашпо под передней балкой
    if lod < 2:
        for i, x in enumerate(xs_even(W, 2 if W < 2.6 else 3, 0.45)):
            top, pot = V(x, 2.22, 0.45), V(x, 1.72, 0.45)
            for a in (0, 120, 240):
                d = V(math.cos(math.radians(a)) * 0.08, 0.1, math.sin(math.radians(a)) * 0.08)
                rod(st, pot + d, top, 0.003, 3, "Rope", cap=False)
            lathe(st, pot, [(0.05, 0), (0.1, 0.12), (0.095, 0.12), (0, 0.1)], seg(8, lod, 5), "Terracotta")
            gem(st, pot + UP * 0.15, 0.1, "LeafBright", scale=(1.1, 0.6, 1.1))
            if lod == 0:
                for k in range(5):  # свисающие плети
                    a = 2 * math.pi * k / 5
                    p = pot + V(math.cos(a) * 0.09, 0.1, math.sin(a) * 0.09)
                    chain(st, [p, p + V(math.cos(a) * 0.04, -0.15, math.sin(a) * 0.04), p + V(math.cos(a) * 0.05, -0.32, math.sin(a) * 0.05)],
                          0.01, 3, "Leaf")
                    gem(st, p + V(math.cos(a) * 0.05, -0.33, math.sin(a) * 0.05), 0.022, heads[(i + k) % 6][0])
    # нижняя выкладка: корзина с букетом, мешочки семян, лейка
    if lod < 2:
        bx = -W / 2 + 0.38
        lathe(st, V(bx, 0, 0.45), [(0.15, 0), (0.22, 0.2), (0.2, 0.2), (0.0, 0.02)], seg(10, lod, 6), ["WoodLight", "WoodLight", "WoodMid"])
        G.flower_bunch(st, V(bx, 0.12, 0.45), 1.2, 9 if lod == 0 else 4, rnd, ["RoseRed", "RosePink", "Porcelain"], lod)
        for j in range(5 if lod == 0 else 2):
            p = V(-0.15 + j * 0.13 if lod == 0 else -0.1 + j * 0.2, 0, 0.5 + (j % 2) * 0.08)
            lathe(st, p, [(0.045, 0), (0.055, 0.1), (0.04, 0.14), (0.0, 0.15)], seg(6, lod, 4), "Burlap")
            if lod == 0:
                st.obox(p + V(0, 0.07, 0.054), (0.05, 0.05, 0.004), ("RoseRed", "PepperYellow", "FlowerPurple", "LeafBright", "RosePink")[j])
        wx = W / 2 - 0.38
        lathe(st, V(wx, 0, 0.45), [(0.11, 0), (0.12, 0.2), (0.07, 0.24), (0.0, 0.24)], seg(10, lod, 6), "Turquoise")
        rod(st, V(wx, 0.08, 0.55), V(wx, 0.3, 0.72), 0.018, 4, "Turquoise", r1=0.012)
        chain(st, arc_pts(V(wx, 0.24, 0.45), ry(90), 0.1, 0, 180, 4), 0.01, 3, "Turquoise")
        price(st, W / 2 - 0.65, 0.0, 0.62, lod)
    bulb(st, 0.0, 2.05, -0.35, lod)
    return []


# ===================================================================== реестр
TYPES_V2 = {
    "Sweets": b_sweets, "Samsa": b_samsa, "Plov": b_plov, "Chaikhana": b_chaikhana, "Ceramics": b_ceramics,
    "Suzani": b_suzani, "Adras": b_adras, "Hats": b_hats, "Jewelry": b_jewelry, "Knives": b_knives,
    "Dairy": b_dairy, "Honey": b_honey, "Copper": b_copper, "MelonPile": b_melonpile, "Flowers": b_flowers,
}
SEEDS = {n: 40 + i for i, n in enumerate(TYPES_V2)}


def build_stall_v2(col, tname, W=2.2, lod=0):
    rnd = random.Random(SEEDS[tname] * 100 + int(W * 10) + lod)
    st = M.Stall()
    st.label = TX.STALLS[tname]
    objs = TYPES_V2[tname](st, col, W, lod, rnd) or []
    name = f"SM_Stall_{tname}_W{int(round(W * 10))}_LOD{lod}"
    body = st.finish_body(name, col, lod)
    objs = list(objs) + st.finish_tex(name, col)
    if objs:
        body = M.join([body] + objs, name)
    return body


if __name__ == "__main__":
    bpy.ops.wm.read_factory_settings(use_empty=True)
    col = L.reset_collection("StallsV2")
    x = 0
    for tname in TYPES_V2:
        for W in (2.2, 3.0):
            for lod in range(3):
                ob = build_stall_v2(col, tname, W, lod)
                ob.location = L.U(x, 0, lod * 4)
                print("TRIS", ob.name, M.tris(ob))
            x += W + 1
    L.purge_orphans()
    L.save_blend("StallsV2")
