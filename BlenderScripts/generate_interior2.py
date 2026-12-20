"""Интерьер Чорсу, ч.2 (2026-12-20): служебные «подвальные» ворота под галереей и 7 малых куполов-башенок.

Служебные ворота — кованая решётка в стрельчатом проёме, за ней видно сводчатый коридор (трубы, лампа, тёмный конец).
Спуска в настоящий подвал нет: земля в игре — сплошной коллайдер, поэтому коридор читается как ход вниз к служебным
помещениям, но остаётся закрытым (модуль — сплошной объём с коллайдером-коробкой в Unity).
Башенка — консоль на стене барабана, цилиндр с 12 окнами, ребристый бирюзовый купол с золотым шпилем.

Координаты Unity (x вправо, y вверх, z вперёд). Ворота: pivot — центр лицевой грани на полу, лицо к +Z, глубина уходит в -Z.
Башенка: pivot — ось на земле (y абсолютный), +Z = наружу от центра купола; стена барабана на z = -TURRET_OFF.
"""
import math
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from mathutils import Vector  # noqa: E402

import generate_arch as AR  # noqa: E402
import generate_chorsu as G  # noqa: E402

# ------------------------------------------------------------------ служебные ворота
K_GATE = ["Cream", "Concrete", "ConcreteDark", "Turquoise", "Metal", "Gold", "MarketBlue", "BulbAmber", "WoodDark"]
CRM, CON, CDK, TUR, MET, GLD, BLU, BULB, WDK = range(9)
GATE_RULES = {
    "Cream": AR.Spec("Arch", "Marble", (2.0, 2.0), jitter=False),       # пилястры и карниз
    "Turquoise": AR.Spec("Arch", "Majolica", (0.5, 0.5), jitter=False),  # пояс майолики
}
HW, SPR, APX = 1.05, 2.35, 3.2    # проём: полуширина, пята арки, вершина
GATE_HALF, GATE_H, GATE_DEPTH = 2.2, 3.5, 2.0
GATE_ANGLES = (22.5, 112.5, 202.5, 292.5)   # середины пролётов между колоннами галереи, вдали от порталов и лестниц
GATE_FRONT_R = 33.3                          # радиус лицевой грани (стена барабана изнутри — 35.3)


def _top(x):
    """Высота стрельчатой арки проёма в точке x."""
    c, r = G._arch(HW, SPR, APX)
    return SPR + math.sqrt(max(0.0, r * r - (abs(x) + c) ** 2))


def build_service_gate(col, lod=0):
    m = G.MB()
    n = (6, 3)[min(lod, 1)]
    left = G.arch_left(HW, SPR, APX, n)                       # от пяты (-HW, SPR) до вершины (0, APX)
    F = lambda pts, k: m.face([(u, y, 0.0) for u, y in pts], k, out=(0, 0, 1))      # noqa: E731
    # лицевая стена вокруг проёма
    F([(-GATE_HALF, 0), (-HW, 0), (-HW, GATE_H), (-GATE_HALF, GATE_H)], CRM)
    F([(HW, 0), (GATE_HALF, 0), (GATE_HALF, GATE_H), (HW, GATE_H)], CRM)
    F([(-HW, APX), (HW, APX), (HW, GATE_H), (-HW, GATE_H)], CRM)
    F([(-HW, APX)] + left, CRM)
    F([(HW, APX)] + [(-u, y) for u, y in reversed(left)], CRM)
    # откосы и тоннель: контур проёма, выдавленный вглубь
    poly = G.arch_poly(HW, 0.03, SPR, APX, n)
    cen = (0.0, SPR * 0.6)
    k_ = len(poly)
    z0 = -0.3
    for i in range(1, k_):                                     # ребро 0 — пол, ему отдельный цвет
        (u0, v0), (u1, v1) = poly[i], poly[(i + 1) % k_]
        mid = ((u0 + u1) / 2, (v0 + v1) / 2)
        out = (cen[0] - mid[0], cen[1] - mid[1], 0.0)
        m.face([(u0, v0, 0.0), (u1, v1, 0.0), (u1, v1, z0), (u0, v0, z0)], CRM, out=out)
        m.face([(u0, v0, z0), (u1, v1, z0), (u1, v1, -GATE_DEPTH), (u0, v0, -GATE_DEPTH)], CON, out=out)
    m.face([(-HW, 0.03, 0.0), (HW, 0.03, 0.0), (HW, 0.03, -GATE_DEPTH), (-HW, 0.03, -GATE_DEPTH)], CDK, out=(0, 1, 0))
    m.face([(u, v, -GATE_DEPTH) for u, v in poly], WDK, out=(0, 0, 1))                # глубина — тёмный торец
    # бока модуля (видны сбоку из зала)
    for sx in (-1, 1):
        m.face([(sx * GATE_HALF, 0, 0), (sx * GATE_HALF, 0, -GATE_DEPTH), (sx * GATE_HALF, GATE_H, -GATE_DEPTH),
                (sx * GATE_HALF, GATE_H, 0)], CON, out=(sx, 0, 0))
    # пилястры, пояс майолики, карниз
    for sx in (-1, 1):
        m.box((sx * (HW + 0.18), GATE_H / 2, 0.04), (0.28, GATE_H, 0.08), CRM)
        m.box((sx * (HW + 0.18), 0.14, 0.07), (0.34, 0.28, 0.14), CON)
        m.box((sx * (HW + 0.58), 2.4, 0.03), (0.5, 0.16, 0.06), TUR)
    m.box((0, GATE_H - 0.06, 0.07), (GATE_HALF * 2 + 0.12, 0.12, 0.14), CRM)
    m.box((0, GATE_H - 0.15, 0.03), (GATE_HALF * 2, 0.06, 0.06), GLD)
    # решётка: прутья до арки, две перекладины, центральный стык створок, накладной замок
    zg = -0.12
    step = (0.105, 0.26)[min(lod, 1)]
    x = -HW + 0.09
    while x < HW - 0.05:
        top = _top(x) - 0.06
        m.box((x, top / 2 + 0.03, zg), (0.024, top - 0.03, 0.024), MET)
        x += step
    m.box((0, 0.35, zg + 0.012), (HW * 2, 0.05, 0.04), MET)
    m.box((0, 1.55, zg + 0.012), (HW * 2, 0.05, 0.04), MET)
    m.box((0, 2.35, zg + 0.012), (HW * 2, 0.04, 0.04), MET)
    m.box((0, 1.4, zg + 0.02), (0.06, 2.5, 0.05), MET)
    m.box((0.12, 1.0, zg + 0.04), (0.14, 0.18, 0.05), GLD)
    if lod == 0:                                               # коридор за решёткой: лампа, трубы, кабель-лоток
        for sx in (-1, 1):
            m.box((sx * 0.82, 2.35, -1.2), (0.08, 0.08, 1.6), MET)
            m.box((sx * 0.82, 2.35, -0.9), (0.14, 0.14, 0.05), MET)
        m.box((0, 2.8, -1.0), (0.01, 0.4, 0.01), CDK)
        m.cyl((0, 2.52, -1.0), 0.06, 0.11, 8, BULB)
        m.box((0.55, 2.9, -1.2), (0.3, 0.04, 1.5), CDK)
        for k in range(3):                                      # ящики у стены — безымянный «склад»
            m.box((-0.65, 0.2 + 0.4 * k, -1.5), (0.5, 0.36, 0.6), WDK)
    return AR.finish_textured(m, f"SM_ChorsuServiceGate_LOD{lod}", col, K_GATE, GATE_RULES, tex=lod == 0)


# ------------------------------------------------------------------ малые купола-башенки
K_TUR = ["Sand", "Cream", "Turquoise", "MarketBlue", "Gold", "Concrete"]
SND, CRT, TRQ, MBL, GOLD, CNC = range(6)
TURRET_OFF = 2.4                 # башенка стоит на 2.4 м наружу от внешней грани стены барабана
TURRET_BASE_Y = 9.0              # верх стены барабана
TURRET_R = 2.1
TURRET_COUNT_ANGLES = (22.5, 67.5, 112.5, 157.5, 202.5, 247.5, 337.5)   # 7 штук; 292.5 пропущен


def build_turret(col, lod=0):
    m = G.MB()
    segs = (16, 12, 8)[lod]
    R = TURRET_R
    # консоль: клин от стены + чаша под цилиндром
    prof = [(-TURRET_OFF - 0.05, 6.9), (-TURRET_OFF - 0.05, TURRET_BASE_Y + 0.05), (-0.8, TURRET_BASE_Y + 0.05), (-0.15, 8.0)]
    cz = sum(p[0] for p in prof) / 4
    cy = sum(p[1] for p in prof) / 4
    for sx in (-1, 1):
        m.face([(sx * 0.85, y, z) for z, y in prof], SND, out=(sx, 0, 0))
    for i in range(4):
        (z0, y0), (z1, y1) = prof[i], prof[(i + 1) % 4]
        m.face([(-0.85, y0, z0), (0.85, y0, z0), (0.85, y1, z1), (-0.85, y1, z1)], SND, out=(0, (y0 + y1) / 2 - cy, (z0 + z1) / 2 - cz))
    m.cyl((0, 7.8, 0), 1.1, 1.25, segs, SND, top_radius=R + 0.05, cap=False)
    # цилиндр и карниз
    m.cyl((0, TURRET_BASE_Y, 0), R, 1.7, segs, CRT)
    m.cyl((0, TURRET_BASE_Y + 1.7, 0), R + 0.2, 0.16, segs, CRT)
    m.cyl((0, TURRET_BASE_Y + 1.86, 0), R + 0.12, 0.05, segs, GOLD)
    if lod < 2:                                                # окна: тёмно-синий стрельчатый просвет в светлой рамке
        for i in range(segs):
            if i % 2:
                continue
            a = 2 * math.pi * (i + 0.5) / segs
            d = Vector((math.sin(a), 0, math.cos(a)))
            t = Vector((math.cos(a), 0, -math.sin(a)))
            for k, (hw, rad, mi) in enumerate(((0.33, R + 0.012, CRT), (0.27, R + 0.024, MBL))):
                pts = [(-hw, 9.4), (hw, 9.4), (hw, 10.0), (0, 10.45 if k == 0 else 10.35), (-hw, 10.0)] if hw > 0.3 else \
                      [(-hw, 9.46), (hw, 9.46), (hw, 10.0), (0, 10.3), (-hw, 10.0)]
                m.face([d * rad + t * u + Vector((0, y, 0)) for u, y in pts], mi, out=d)
    # ребристый купол
    y0 = TURRET_BASE_Y + 1.91
    Rd, Hd = R + 0.12, 2.9
    nr = (6, 4, 3)[lod]
    ring = lambda k, rr=0.0: (  # noqa: E731
        (Rd * math.sin(math.pi / 2 * (1 - k / nr)) * (1 + 0.1 * math.sin(math.pi * (1 - k / nr))) + rr),
        y0 + Hd * math.cos(math.pi / 2 * (1 - k / nr)))
    P = lambda r, y, a: Vector((r * math.sin(a), y, r * math.cos(a)))   # noqa: E731
    for i in range(segs):
        a0, a1 = 2 * math.pi * i / segs, 2 * math.pi * (i + 1) / segs
        for k in range(nr):
            (r0, ya), (r1, yb) = ring(k), ring(k + 1)
            out = P((r0 + r1) / 2, (ya + yb) / 2, (a0 + a1) / 2) - Vector((0, y0, 0))
            if k == nr - 1:
                m.face([P(r0, ya, a0), P(r0, ya, a1), P(0, yb, 0)], TRQ, out=out)
            else:
                m.face([P(r0, ya, a0), P(r0, ya, a1), P(r1, yb, a1), P(r1, yb, a0)], TRQ, out=out)
    if lod < 2:                                                # рёбра: узкие кремовые полосы чуть выше поверхности
        da = 0.045
        for i in range(segs):
            a = 2 * math.pi * i / segs
            for k in range(nr - 1):
                (r0, ya), (r1, yb) = ring(k, 0.035), ring(k + 1, 0.035)
                out = P((r0 + r1) / 2, (ya + yb) / 2, a) - Vector((0, y0, 0))
                m.face([P(r0, ya, a - da), P(r0, ya, a + da), P(r1, yb, a + da), P(r1, yb, a - da)], CRT, out=out)
    ytop = y0 + Hd
    m.cyl((0, ytop - 0.08, 0), 0.16, 0.18, 8 if lod == 0 else 6, GOLD, top_radius=0.12)
    m.cyl((0, ytop + 0.1, 0), 0.07, 0.6, 6, GOLD, top_radius=0.02)
    return m.finish(f"SM_ChorsuTurret_LOD{lod}", col, K_TUR)


if __name__ == "__main__":
    import bpy
    import posht_lib as L
    bpy.ops.wm.read_factory_settings(use_empty=True)
    c = L.reset_collection("In2")
    for o in (build_service_gate(c, 0), build_service_gate(c, 1), build_turret(c, 0), build_turret(c, 1), build_turret(c, 2)):
        o.data.calc_loop_triangles()
        print("TRIS_IN2", o.name, len(o.data.loop_triangles))
