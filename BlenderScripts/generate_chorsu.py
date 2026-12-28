"""Архитектура Чорсу: купол с барабаном и порталами, павильон метро, модули городских домов, деревья.

Запуск: Blender -b -P generate_chorsu.py  (только строит сцену и сохраняет Blender/Chorsu.blend;
экспорт — export_assets.py).

ВАЖНО: всё, что на уровне человека/тачки (барабан, пилоны порталов, стены павильона), повторяет
коллайдеры greybox из ChorsuGreyboxBuilder.cs один в один. Арт только визуальный: если поменяли
числа там — поменяйте константы здесь, иначе тачка упрётся в невидимую стену.
Координаты строим в системе Unity (x вправо, y вверх, z вперёд) и переводим через L.U().
"""
import math
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import bmesh  # noqa: E402
import bpy  # noqa: E402
from mathutils import Vector  # noqa: E402

import generate_arch as AR  # noqa: E402
import posht_lib as L  # noqa: E402
import posht_text as TX  # noqa: E402

# ---- ChorsuGreyboxBuilder.cs (BuildDome) ----
DOME_R = 36.0            # DomeRadius: центр стены барабана
DOME_WALL_H = 9.0        # DomeWallHeight
DOME_H = 20.0            # DomeHeight
DOME_MESH_R = DOME_R + 0.6   # ChorsuSceneGenerator: DomeMeshFactory.Create(DomeRadius + 0.6, ...)
DRUM_SEGS = 64           # segs
DRUM_T = 1.2             # толщина сегмента стены
DRUM_CHORD = 2 * math.pi * DOME_R / DRUM_SEGS + 0.2
DRUM_GAP_DEG = math.degrees(4.5 / DOME_R)
PORTAL_C = DOME_R + 1.0  # центр портала по радиусу
PORTAL_PIER_U = 5.25     # центр пилона вбок
PORTAL_PIER_W, PORTAL_H, PORTAL_D = 2.5, 13.0, 3.0
PORTAL_TOP_Y0 = 10.0     # низ перемычки (коллайдер)
LANTERN_Y0, LANTERN_R, LANTERN_H = DOME_WALL_H + DOME_H - 1.5, 5.0, 3.0
# ---- BuildMetro ----
METRO_C = (25.0, 0.0, 105.0)

# Визуальная арка портала ниже коллайдерного проёма (10 м): вершина 9 м, пята 4.2 м у самого пилона —
# в полуметре от пилона дуга уже на 6.3 м, человеку (1.75) и тачке не мешает.
ARCH_SPRING, ARCH_APEX = 4.2, 9.0
OPEN_U = PORTAL_PIER_U - PORTAL_PIER_W / 2  # 4.0 — внутренняя грань пилона


# ===================================================================== геометрия в координатах Unity
def dir_(a):
    r = math.radians(a)
    return Vector((math.sin(r), 0.0, math.cos(r)))


def right_(a):
    r = math.radians(a)
    return Vector((math.cos(r), 0.0, -math.sin(r)))


UP = Vector((0.0, 1.0, 0.0))


class MB:
    """Накопитель меша: грани в координатах Unity, ориентация по заданному направлению «наружу»."""

    def __init__(self):
        self.bm = bmesh.new()

    def face(self, pts, mi, out=None):
        vs = [self.bm.verts.new(L.U(*p)) for p in pts]
        try:
            f = self.bm.faces.new(vs)
        except ValueError:
            return None
        f.material_index = mi
        if out is not None:
            f.normal_update()
            if f.normal.dot(Vector(L.U(*out))) < 0:
                f.normal_flip()
        return f

    def box(self, center, size, mi, yaw=0.0):
        """Коробка как в Unity: центр, размер, поворот по Y (градусы)."""
        c = Vector(center)
        ax = [right_(yaw) * (size[0] / 2), UP * (size[1] / 2), dir_(yaw) * (size[2] / 2)]
        for i in range(3):
            for s in (-1, 1):
                n = ax[i] * s
                a, b = ax[(i + 1) % 3], ax[(i + 2) % 3]
                q = [c + n + a + b, c + n - a + b, c + n - a - b, c + n + a - b]
                self.face(q, mi, out=n)

    def prism(self, poly2, frame, d0, d1, mi_front, mi_side=None, sides=True):
        """Полигон в плоскости (u, y) портала, выдавленный по радиусу от d0 до d1.
        frame(u, y, d) -> Vector. Лицевая грань на d1 (наружу по +d), задняя на d0."""
        mi_side = mi_front if mi_side is None else mi_side
        front = [frame(u, y, d1) for u, y in poly2]
        back = [frame(u, y, d0) for u, y in poly2]
        nrm = frame(0, 0, 1) - frame(0, 0, 0)
        self.face(front, mi_front, out=nrm)
        self.face(back, mi_front, out=-nrm)
        if sides:
            n = len(poly2)
            # наружная нормаль ребра по обходу контура (центроид врёт у вогнутой дуги арки)
            area = sum(poly2[i][0] * poly2[(i + 1) % n][1] - poly2[(i + 1) % n][0] * poly2[i][1] for i in range(n))
            o = frame(0, 0, 0)
            for i in range(n):
                j = (i + 1) % n
                du, dy = poly2[j][0] - poly2[i][0], poly2[j][1] - poly2[i][1]
                nu, ny = (dy, -du) if area > 0 else (-dy, du)
                q = [front[i], front[j], back[j], back[i]]
                self.face(q, mi_side, out=frame(nu, ny, 0) - o)

    def strip(self, inner, outer, mi, out):
        for i in range(len(inner) - 1):
            self.face([inner[i], inner[i + 1], outer[i + 1], outer[i]], mi, out=out)

    def cyl(self, base, radius, height, segs, mi_side, mi_cap=None, top_radius=None, cap=True):
        tr = radius if top_radius is None else top_radius
        b = Vector(base)
        ring0 = [b + Vector((radius * math.sin(2 * math.pi * i / segs), 0, radius * math.cos(2 * math.pi * i / segs)))
                 for i in range(segs)]
        ring1 = [b + Vector((tr * math.sin(2 * math.pi * i / segs), height, tr * math.cos(2 * math.pi * i / segs)))
                 for i in range(segs)]
        for i in range(segs):
            j = (i + 1) % segs
            mid = (ring0[i] + ring0[j]) / 2
            self.face([ring0[i], ring0[j], ring1[j], ring1[i]], mi_side, out=mid - b)
        if cap:
            if tr > 1e-4:
                self.face(ring1, mi_cap if mi_cap is not None else mi_side, out=(0, 1, 0))
            self.face(ring0, mi_cap if mi_cap is not None else mi_side, out=(0, -1, 0))

    def finish(self, name, col, keys):
        bm = self.bm
        bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-4)
        bmesh.ops.triangulate(bm, faces=bm.faces[:], quad_method="BEAUTY", ngon_method="EAR_CLIP")
        me = bpy.data.meshes.new(name)
        bm.to_mesh(me)
        bm.free()
        ob = bpy.data.objects.new(name, me)
        col.objects.link(ob)
        for k in keys:
            me.materials.append(L.mat(k))
        L.shade(ob, 46)      # круглое — гладкое, коробки — с рёбрами (22.12: без «гранёных» кувшинов, тыкв и труб)
        return ob


def _arch(h, spring, apex):
    """Стрельчатая арка из двух дуг с центрами на линии пят. Нужно apex - spring > h."""
    rise = apex - spring
    c = (rise * rise - h * h) / (2 * h)  # центр левой дуги (правее оси при c > 0)
    return c, c + h


def arch_left(h, spring, apex, n, off=0.0):
    """Левая половина: от пяты (-h - off, spring) до вершины на оси (0, ...)."""
    c, r = _arch(h, spring, apex)
    R = r + off
    t0, t1 = math.pi, math.acos(-c / R)
    return [(c + R * math.cos(t0 + (t1 - t0) * i / n), spring + R * math.sin(t0 + (t1 - t0) * i / n))
            for i in range(n + 1)]


def arch_poly(hw, y0, spring, apex, n):
    """Замкнутый контур стрельчатой ниши: низ y0, пяты spring, вершина apex."""
    left = arch_left(hw, spring, apex, n)
    return [(-hw, y0), (hw, y0)] + [(-u, y) for u, y in left] + list(reversed(left))[1:]


# ===================================================================== купол
K_DOME = ["Sand", "Cream", "Turquoise", "MarketBlue", "Gold", "Terracotta", "WoodDark", "Olive", "~ganch", "~carve", "DoppiBlack"]
SAND, CREAM, TURQ, BLUE, GOLD, TERRA, WOOD, OLIVE, GANCH, CARVE, INK = range(11)
# Резьба порталов (LOD0, этап 6): ганч на пилонах, резное дерево на стенках проезда; на LOD1–2 — Cream / WoodDark
DOME_RULES = {
    "~ganch": AR.Spec("Arch", "Ganch", (1.2, 1.2), centered=True, jitter=False),
    "~carve": AR.Spec("Arch", "CarvedWood", (0.8, 0.8)),
}
DOME_FALLBACK = {"~ganch": "Cream", "~carve": "WoodDark"}


def kept_segments():
    out = []
    for i in range(DRUM_SEGS):
        a = (i + 0.5) * 360.0 / DRUM_SEGS
        near = any(abs((a - k * 90 + 180) % 360 - 180) < DRUM_GAP_DEG for k in range(4))
        out.append((i, a, not near))
    return out


def drum_runs():
    """Непрерывные дуги стены между входами: список списков углов сегментов."""
    segs = kept_segments()
    # начинаем с первого сегмента после северного проёма
    start = next(k for k in range(DRUM_SEGS) if segs[k][2] and not segs[k - 1][2])
    runs, cur = [], []
    for s in range(DRUM_SEGS):
        i, a, keep = segs[(start + s) % DRUM_SEGS]
        if keep:
            cur.append(a)
        elif cur:
            runs.append(cur)
            cur = []
    if cur:
        runs.append(cur)
    return runs


def drum_profile(run, r_face):
    """Точки грани барабана (на высоте 0) вдоль дуги: стыки на границах сегментов (грань ровно на r_face),
    концы — ровно по торцу крайней коробки greybox."""
    step = 360.0 / DRUM_SEGS
    half_step = math.radians(step / 2)
    rv = r_face / math.cos(half_step)
    a_first, a_last = run[0], run[-1]
    pts = [dir_(a_first) * r_face - right_(a_first) * (DRUM_CHORD / 2)]
    for a in run[:-1]:
        pts.append(dir_(a + step / 2) * rv)
    pts.append(dir_(a_last) * r_face + right_(a_last) * (DRUM_CHORD / 2))
    return pts


def _h(p, y):
    return p + UP * y


def build_drum(m, lod):
    r_out, r_in = DOME_R + DRUM_T / 2, DOME_R - DRUM_T / 2
    for run in drum_runs():
        po, pi = drum_profile(run, r_out), drum_profile(run, r_in)
        n = len(po)
        for k in range(n - 1):
            mid = (po[k] + po[k + 1]) / 2
            nrm = Vector((mid.x, 0, mid.z))
            # наружная и внутренняя стены
            if lod == 0:
                outer_wall_niched(m, run[k], po[k], po[k + 1], r_out)
            else:
                m.face([_h(po[k], 0), _h(po[k + 1], 0), _h(po[k + 1], DOME_WALL_H), _h(po[k], DOME_WALL_H)],
                       SAND, out=nrm)
            m.face([_h(pi[k], 0), _h(pi[k + 1], 0), _h(pi[k + 1], DOME_WALL_H), _h(pi[k], DOME_WALL_H)],
                   CREAM, out=-nrm)
            m.face([_h(po[k], DOME_WALL_H), _h(po[k + 1], DOME_WALL_H), _h(pi[k + 1], DOME_WALL_H),
                    _h(pi[k], DOME_WALL_H)], SAND, out=(0, 1, 0))
            # пояса: цоколь (терракота) и карниз (бирюза) — снаружи; изнутри — бирюзовый пояс
            if lod <= 1:
                o = 0.04
                po_o = [p + Vector((p.x, 0, p.z)).normalized() * o for p in (po[k], po[k + 1])]
                pi_o = [p - Vector((p.x, 0, p.z)).normalized() * o for p in (pi[k], pi[k + 1])]
                for (y0, y1, mi) in ((0.0, 0.7, TERRA), (8.1, 9.0, TURQ)):
                    m.face([po_o[0] + UP * y0, po_o[1] + UP * y0, po_o[1] + UP * y1, po_o[0] + UP * y1], mi, out=nrm)
                for (y0, y1, mi) in ((0.0, 0.5, TERRA), (7.62, 8.92, TURQ)):
                    m.face([pi_o[0] + UP * y0, pi_o[1] + UP * y0, pi_o[1] + UP * y1, pi_o[0] + UP * y1], mi, out=-nrm)
            if lod == 0:                                     # ганч: пояс арочек под сводом (7 на сегмент), по обе стороны окошка — панно из звёзд
                n_in = -nrm.normalized()
                a, b = pi[k] + n_in * 0.075, pi[k + 1] + n_in * 0.075
                nar = max(1, round((b - a).length / 0.5))
                AR.carve_frieze(m, a, b, 7.72, 8.82, 0.0, 0.25 * nar, n_in)
                c, rt = dir_(run[k]) * (r_in - 0.07), right_(run[k])
                for s in (-1, 1):
                    if abs((pi[k] - c).dot(rt)) < 1.7 or abs((pi[k + 1] - c).dot(rt)) < 1.7:
                        continue
                    P = lambda u, y, d=0.0: c + rt * (s * u) + UP * y + n_in * d   # noqa: E731, B023
                    m.face([P(0.60, 5.68, -0.012), P(1.67, 5.68, -0.012), P(1.67, 7.50, -0.012), P(0.60, 7.50, -0.012)], TURQ, out=n_in)
                    AR.carve_quad(m, [P(0.66, 5.74), P(1.61, 5.74), P(1.61, 7.44), P(0.66, 7.44)], [(0, 0.5), (0, 0.875), (0.625, 0.875), (0.625, 0.5)], n_in)
        # торцы дуги (в проёмах)
        for (p_o, p_i, a) in ((po[0], pi[0], run[0]), (po[-1], pi[-1], run[-1])):
            m.face([p_o, p_i, p_i + UP * DOME_WALL_H, p_o + UP * DOME_WALL_H], SAND)
    if lod == 0:
        drum_arcades(m, r_in - 0.06, -1)
        wall_rugs(m, r_in - 0.10)


# ниши снаружи — утоплены в стену на NICHE_D (внутрь, коллайдер барабана их покрывает): (полуширина, низ, пята, вершина)
NICHE_D = 0.32
OUTER_TIERS = [(0.95, 1.2, 4.1, 5.4), (0.5, 5.9, 7.0, 7.7)]


WALL_RUGS = ("SuzaniPalak", "CarpetXiva", "SuzaniAnor", "CarpetTeke", "SuzaniBukhara", "SuzaniBodom")
GATE_A = (22.5, 112.5, 202.5, 292.5)                                # служебные ворота (ChorsuArtDresser)


def wall_rugs(m, r):
    """29.12: через одну глухую нишу под галереей висит сюзане или ковёр на деревянной штанге. Где лестница и ворота — пусто."""
    from posht_tex import enc, slice_of
    n = 0
    for i, a, keep in kept_segments():
        if not keep or i % 2 or any(_in_stair(a + q) for q in (-4, 0, 4)) or min(abs((a - g + 180) % 360 - 180) for g in GATE_A) < 7:
            continue
        c, rt, inn = dir_(a) * r, right_(a), -dir_(a)
        layer = WALL_RUGS[n % len(WALL_RUGS)]
        n += 1
        w, y0, y1, N = 1.6, 1.0, 3.86, 6
        P = lambda u, y, d=0.0: c + rt * u + UP * y + inn * d        # noqa: E731, B023
        fold = lambda u: 0.022 * math.sin(u * 17.0)                  # noqa: E731
        if not hasattr(m, "tex_faces"):
            m.tex_faces = []
        for k in range(N):
            s0, s1 = k / N, (k + 1) / N
            u0, u1 = (s0 - 0.5) * w, (s1 - 0.5) * w
            m.tex_faces.append(([P(u0, y0, fold(s0)), P(u1, y0, fold(s1)), P(u1, y1, 0.0), P(u0, y1, 0.0)], "TEX_Cloth2",
                                [enc(s0, 0, slice_of("Cloth2", layer)), enc(s1, 0, slice_of("Cloth2", layer)), enc(s1, 1, slice_of("Cloth2", layer)), enc(s0, 1, slice_of("Cloth2", layer))], inn))
        m.box(tuple(P(0, y1 + 0.02, 0.01)), (w + 0.2, 0.05, 0.05), WOOD, yaw=a)
        m.box(tuple(P(0, y0 - 0.04, 0.0)), (w, 0.08, 0.008), CREAM, yaw=a)
    print("[dome] ковров на стенах зала:", n)


def outer_wall_niched(m, a, p0, p1, r_out):
    """Наружная грань сегмента барабана с двумя стрельчатыми нишами-проёмами: стена вокруг, откосы, изразцовое дно."""
    c, rt, d = dir_(a) * r_out, right_(a), dir_(a)

    def P(u, y, dd=0.0):
        return c + rt * u + UP * y + d * dd
    ul, ur = (p0 - c).dot(rt), (p1 - c).dot(rt)
    if ul > ur:
        ul, ur = ur, ul
    W = lambda pts: m.face([P(u, y) for u, y in pts], SAND, out=d)  # noqa: E731
    y_prev = 0.0
    for hw, y0, spring, apex in OUTER_TIERS:
        W([(ul, y_prev), (ur, y_prev), (ur, y0), (ul, y0)])          # полоса под нишей
        W([(ul, y0), (-hw, y0), (-hw, apex), (ul, apex)])             # слева
        W([(hw, y0), (ur, y0), (ur, apex), (hw, apex)])               # справа
        left = arch_left(hw, spring, apex, 4)
        W([(-hw, apex)] + left)                                       # пазухи над дугой
        W([(hw, apex)] + [(-u, y) for u, y in reversed(left)])
        poly = arch_poly(hw, y0, spring, apex, 4)
        n = len(poly)
        for i in range(n):                                            # откосы и подоконник
            (u0, v0), (u1, v1) = poly[i], poly[(i + 1) % n]
            q = [P(u0, v0), P(u1, v1), P(u1, v1, -NICHE_D), P(u0, v0, -NICHE_D)]
            cu, cv = (u0 + u1) / 2, (v0 + v1) / 2
            m.face(q, CREAM, out=(rt * (-cu) + UP * ((spring - 0.6) - cv)))
        m.face([P(u, y, -NICHE_D) for u, y in poly], BLUE, out=d)
        y_prev = apex
    W([(ul, y_prev), (ur, y_prev), (ur, DOME_WALL_H), (ul, DOME_WALL_H)])


def drum_arcades(m, r_face, sign):
    """Глухие стрельчатые ниши (ярус 1) и окошки (ярус 2) на каждом сегменте."""
    for i, a, keep in kept_segments():
        if not keep:
            continue
        c = dir_(a) * r_face
        rt = right_(a)
        out = dir_(a) * sign

        def P(u, y):
            return c + rt * u + UP * y

        if sign > 0:
            tiers = [(0.95, 1.2, 4.1, 5.4, BLUE), (0.5, 5.9, 7.0, 7.7, BLUE)]
        else:
            tiers = [(1.0, 0.9, 4.0, 5.3, SAND), (0.45, 5.8, 6.9, 7.5, TURQ)]
        for hw, y0, spring, apex, mi in tiers:
            m.face([P(u, y) for u, y in arch_poly(hw, y0, spring, apex, 3)], mi, out=out)


def dome_point(phi, th, rx, ry, base_y):
    r = rx * math.cos(phi)
    return Vector((r * math.sin(th), base_y + ry * math.sin(phi), r * math.cos(th)))


def build_shell(m, lod):
    segs = (48, 32, 16)[lod]
    rings = (12, 8, 5)[lod]
    phi_top = math.acos(LANTERN_R / DOME_MESH_R)
    base_y = DOME_WALL_H
    for (rx, ry, mi, sgn) in ((DOME_MESH_R, DOME_H, TURQ, 1), (DOME_MESH_R - 0.5, DOME_H - 0.5, CREAM, -1)):
        if lod == 2 and sgn < 0:
            continue
        for j in range(rings):
            p0, p1 = phi_top * j / rings, phi_top * (j + 1) / rings
            for i in range(segs):
                t0, t1 = 2 * math.pi * i / segs, 2 * math.pi * (i + 1) / segs
                q = [dome_point(p0, t0, rx, ry, base_y), dome_point(p0, t1, rx, ry, base_y),
                     dome_point(p1, t1, rx, ry, base_y), dome_point(p1, t0, rx, ry, base_y)]
                ctr = sum(q, Vector()) / 4
                nrm = Vector((ctr.x / rx ** 2, (ctr.y - base_y) / ry ** 2, ctr.z / rx ** 2)) * sgn
                # нижний пояс купола — синий (как изразцовый фриз)
                face_mi = mi
                if sgn > 0 and j == 0 and lod < 2:
                    face_mi = BLUE
                if sgn < 0 and j == 0:
                    face_mi = TURQ
                m.face(q, face_mi, out=nrm)
    if lod == 0:  # световые окна видны только изнутри; снаружи узор рисует шейдер Posht/Surface (DomePattern)
        windows(m, 16, math.radians(50), 0.95, 11.25, outside=False)
        # изнутри — треугольная решётка белого бетона, как в настоящем Чорсу (2026-12-17): кессоны-треугольники
        lattice(m, phi_top - math.radians(1.0), mi=CREAM)
    elif lod == 1:
        lattice(m, phi_top - math.radians(1.0), mi=CREAM, coarse=True)


def lattice(m, phi_top, mi, coarse=False, w=0.34, h=0.5):
    """Треугольная решётка свода изнутри: кольца узлов (каждое следующее сдвинуто на полшага), рёбра —
    по кольцам и диагонали к соседнему кольцу. Число узлов в кольце уменьшается к вершине (48 → 24 → 12),
    чтобы треугольники оставались примерно одного размера (~4 м)."""
    rx, ry, by = DOME_MESH_R - 0.5, DOME_H - 0.5, DOME_WALL_H
    levels = 7 if coarse else 11
    rings = []
    for j in range(levels + 1):
        phi = math.radians(2.5) + (phi_top - math.radians(2.5)) * j / levels
        circ = 2 * math.pi * rx * math.cos(phi)
        n = 48
        while n > 12 and circ / n < (5.5 if coarse else 3.6):
            n //= 2
        if coarse:
            n = max(12, n // 2)
        off = 0.5 * (j % 2)
        rings.append([(phi, 2 * math.pi * (i + off) / n) for i in range(n)])

    def P(node):
        return dome_point(node[0], node[1], rx, ry, by)

    def beam(a, b):
        pa, pb = P(a), P(b)
        mid = (pa + pb) / 2
        nrm = Vector((mid.x / rx ** 2, (mid.y - by) / ry ** 2, mid.z / rx ** 2)).normalized()
        d = pb - pa
        side = d.cross(nrm).normalized() * (w / 2)
        inn = -nrm * h
        q0 = [pa - side, pa - side + inn, pa + side + inn, pa + side]
        q1 = [pb - side, pb - side + inn, pb + side + inn, pb + side]
        for e in range(3):
            q = [q0[e], q1[e], q1[e + 1], q0[e + 1]]
            c = sum(q, Vector()) / 4
            m.face(q, mi, out=c - mid + inn * 0.01)

    for j, ring in enumerate(rings):
        n = len(ring)
        for i in range(n):
            beam(ring[i], ring[(i + 1) % n])
        if j + 1 < len(rings):
            nxt = rings[j + 1]
            for i in range(n):
                th = ring[i][1]
                # две ближайшие по углу вершины следующего кольца
                best = sorted(nxt, key=lambda q: abs(math.atan2(math.sin(q[1] - th), math.cos(q[1] - th))))[:2]
                for q in best:
                    beam(ring[i], q)


def ribs(m, n, phi_top, w=0.45, h=0.22, steps=12, inner=False, mi=GOLD, phi0=6, off_deg=0.0):
    """Рёбра свода. inner — изнутри (по внутренней оболочке, выступают внутрь)."""
    rx, ry, by = DOME_MESH_R, DOME_H, DOME_WALL_H
    if inner:
        rx, ry, h = rx - 0.5, ry - 0.5, -h
    for k in range(n):
        th = 2 * math.pi * k / n + math.radians(off_deg)
        prev = None
        for s in range(steps + 1):
            phi = math.radians(phi0) + (phi_top - math.radians(phi0)) * s / steps
            p = dome_point(phi, th, rx, ry, by)
            nrm = Vector((p.x / rx ** 2, (p.y - by) / ry ** 2, p.z / rx ** 2)).normalized()
            side = Vector((math.cos(th), 0, -math.sin(th))) * (w / 2)
            cur = [p - side, p - side + nrm * h, p + side + nrm * h, p + side]
            if prev:
                for e in range(3):
                    q = [prev[e], cur[e], cur[e + 1], prev[e + 1]]
                    mid = sum(q, Vector()) / 4
                    m.face(q, mi, out=(mid - dome_point(phi, th, rx, ry, by)) * (1 if h > 0 else -1) * (-1 if inner else 1))
            prev = cur


def windows(m, n, phi, radius, offset_deg, sides=8, outside=True):
    rx, ry, by = DOME_MESH_R, DOME_H, DOME_WALL_H
    for k in range(n):
        th = math.radians(offset_deg + 360.0 * k / n)
        p = dome_point(phi, th, rx, ry, by)
        nrm = Vector((p.x / rx ** 2, (p.y - by) / ry ** 2, p.z / rx ** 2)).normalized()
        t1 = Vector((math.cos(th), 0, -math.sin(th)))
        t2 = nrm.cross(t1).normalized()
        for (rad, off, mi) in (((radius + 0.25, 0.05, CREAM), (radius, 0.09, BLUE)) if outside else ()):
            ring = [p + nrm * off + (t1 * math.cos(2 * math.pi * s / sides) + t2 * math.sin(2 * math.pi * s / sides)) * rad
                    for s in range(sides)]
            m.face(ring, mi, out=nrm)
        # изнутри — светлые «окна»
        pin = dome_point(phi, th, rx - 0.5, ry - 0.5, by)
        ring = [pin - nrm * 0.15 + (t1 * math.cos(2 * math.pi * s / sides) + t2 * math.sin(2 * math.pi * s / sides)) * radius
                for s in range(sides)]
        m.face(ring, GOLD, out=-nrm)


def build_lantern(m, lod):
    segs = (16, 12, 8)[lod]
    y0 = LANTERN_Y0
    m.cyl((0, y0, 0), LANTERN_R, LANTERN_H, segs, CREAM, CREAM)  # снизу виден изнутри купола — светлый
    if lod == 0:  # окна фонаря
        for i in range(segs):
            th = 2 * math.pi * (i + 0.5) / segs
            d = Vector((math.sin(th), 0, math.cos(th)))
            t = Vector((math.cos(th), 0, -math.sin(th)))
            c = d * (LANTERN_R * math.cos(math.pi / segs) + 0.04) + UP * (y0 + 1.6)
            m.face([c - t * 0.35 - UP * 0.8, c + t * 0.35 - UP * 0.8, c + t * 0.35 + UP * 0.6, c - t * 0.35 + UP * 0.6],
                   BLUE, out=d)
    # маленький купол + золотой навершие
    cap_y = y0 + LANTERN_H
    cr, ch = LANTERN_R + 0.3, 3.2
    rings = (5, 3, 2)[lod]
    for j in range(rings):
        p0, p1 = (math.pi / 2) * j / rings, (math.pi / 2) * (j + 1) / rings
        for i in range(segs):
            t0, t1 = 2 * math.pi * i / segs, 2 * math.pi * (i + 1) / segs
            q = [dome_point(p0, t0, cr, ch, cap_y), dome_point(p0, t1, cr, ch, cap_y),
                 dome_point(p1, t1, cr, ch, cap_y), dome_point(p1, t0, cr, ch, cap_y)]
            ctr = sum(q, Vector()) / 4
            m.face(q[:3] if j == rings - 1 else q, TURQ, out=ctr - Vector((0, cap_y, 0)))
            if j == rings - 1:
                pass
    m.cyl((0, cap_y - 0.1, 0), cr + 0.15, 0.35, segs, GOLD)
    fy = cap_y + ch
    m.cyl((0, fy - 0.2, 0), 0.25, 1.0, 6, GOLD)
    m.cyl((0, fy + 0.8, 0), 0.55, 0.5, 8, GOLD, top_radius=0.55)
    m.cyl((0, fy + 1.3, 0), 0.55, 2.2, 8, GOLD, top_radius=0.0, cap=True)


def portal_frame(a):
    d, rt = dir_(a), right_(a)

    def F(u, y, r):
        return d * r + rt * u + UP * y
    return F


def build_portal(m, a, lod):
    F = portal_frame(a)
    d0, d1 = PORTAL_C - PORTAL_D / 2, PORTAL_C + PORTAL_D / 2
    W = PORTAL_PIER_U + PORTAL_PIER_W / 2  # 6.5
    # пилоны и перемычка — ровно коллайдеры greybox
    for s in (-1, 1):
        m.prism([(s * OPEN_U, 0), (s * W, 0), (s * W, PORTAL_H), (s * OPEN_U, PORTAL_H)], F, d0, d1, CREAM)
    m.prism([(-OPEN_U, PORTAL_TOP_Y0), (OPEN_U, PORTAL_TOP_Y0), (OPEN_U, PORTAL_H), (-OPEN_U, PORTAL_H)], F, d0, d1, CREAM)
    # стрельчатая арка — заполнение между дугой и перемычкой (визуально; у пилона начинается с 4.2 м)
    n = (8, 4, 3)[lod]
    left = arch_left(OPEN_U, ARCH_SPRING, ARCH_APEX, n)
    poly_l = left + [(0, PORTAL_TOP_Y0), (-OPEN_U, PORTAL_TOP_Y0)]
    m.prism(poly_l, F, d0, d1, CREAM)
    m.prism([(-u, y) for u, y in poly_l], F, d0, d1, CREAM)
    if lod == 2:
        return
    if lod == 0:  # резные деревянные панели на внутренних стенках проезда (по ходу видны с тачки)
        for s_ in (-1, 1):
            u = s_ * (OPEN_U - 0.04)
            for y0, y1 in ((0.5, 2.1), (2.2, 3.8)):
                m.face([F(u, y0, d0 + 0.3), F(u, y0, d1 - 0.3), F(u, y1, d1 - 0.3), F(u, y1, d0 + 0.3)], CARVE,
                       out=F(-s_, 0, 0) - F(0, 0, 0))
    for sgn, dd in ((1, d1), (-1, d0)):
        decorate_face(m, F, dd, sgn, lod)
    # гульдасты (башенки) и зубцы по верху
    if lod == 0:
        for s in (-1, 1):
            base = F(s * (W - 0.45), PORTAL_H, d1 - 0.45)
            m.cyl(base, 0.42, 2.2, 8, TURQ, GOLD)
            m.cyl(base + UP * 2.2, 0.5, 0.9, 8, GOLD, top_radius=0.0)
        k = 9
        for i in range(k):
            u = -W + 0.7 + (2 * W - 1.4) * (i + 0.5) / k
            if abs(u) > W - 1.0:
                continue
            c = F(u, PORTAL_H + 0.3, PORTAL_C)
            m.box(c, (0.55, 0.6, PORTAL_D - 0.4), SAND, yaw=a)


def decorate_face(m, F, dd, sgn, lod):
    """Изразцовое обрамление: синие панели, бирюзовая рамка арки, золотой пояс."""
    W = PORTAL_PIER_U + PORTAL_PIER_W / 2

    def at(off):
        return lambda u, y: F(u, y, dd + sgn * off)
    nrm = (F(0, 0, 1) - F(0, 0, 0)) * sgn
    n = (8, 4, 3)[lod]
    left = arch_left(OPEN_U, ARCH_SPRING, ARCH_APEX, n)
    # синие панели (левая и правая половины, вырез под проём)
    P = at(0.03)
    y_top = PORTAL_H - 1.9
    pan_l = [(-W + 0.5, 0.7), (-OPEN_U, 0.7)] + left + [(0, y_top), (-W + 0.5, y_top)]
    m.face([P(u, y) for u, y in pan_l], BLUE, out=nrm)
    pan_r = [(-u, y) for u, y in pan_l]
    m.face([P(u, y) for u, y in pan_r], BLUE, out=nrm)
    # бирюзовая рамка вокруг проёма
    Q = at(0.06)
    outer = arch_left(OPEN_U, ARCH_SPRING, ARCH_APEX, n, off=0.45)
    inner = left
    for s in (1, -1):
        mi = [(s * u, y) for u, y in inner]
        mo = [(s * u, y) for u, y in outer]
        for i in range(len(mi) - 1):
            m.face([Q(*mi[i]), Q(*mi[i + 1]), Q(*mo[i + 1]), Q(*mo[i])], TURQ, out=nrm)
        m.face([Q(s * OPEN_U, 0.7), Q(s * (OPEN_U + 0.45), 0.7), Q(s * (OPEN_U + 0.45), ARCH_SPRING),
                Q(s * OPEN_U, ARCH_SPRING)], TURQ, out=nrm)
    if lod == 0:
        # золотой «каллиграфический» пояс и бирюзовые рамки по краю
        R = at(0.06)
        m.face([R(-W + 0.7, y_top + 0.25), R(W - 0.7, y_top + 0.25), R(W - 0.7, y_top + 1.25),
                R(-W + 0.7, y_top + 1.25)], GOLD, out=nrm)
        S = at(0.09)
        # надпись на поясе; зеркалить нечего — u растёт вправо для зрителя снаружи (sgn=+1), внутри — наоборот
        fl = -1 if (F(1, 0, 0) - F(0, 0, 0)).cross(UP).dot(nrm) > 0 else 1
        TX.put(m.face, "CHORSU  BOZORI", (0, y_top + 0.75), 0.56, 2 * W - 3.2, INK, at=lambda u, y: S(fl * u, y), out=nrm)
        for s in (-1, 1):  # ромбы по краям надписи
            q = s * (W - 1.15)
            m.face([S(q - 0.22, y_top + 0.75), S(q, y_top + 0.47), S(q + 0.22, y_top + 0.75), S(q, y_top + 1.03)], INK, out=nrm)
        for s in (-1, 1):  # вертикальные бирюзовые бордюры пилонов
            m.face([R(s * (W - 0.5), 0.7), R(s * (W - 0.25), 0.7), R(s * (W - 0.25), y_top + 1.5),
                    R(s * (W - 0.5), y_top + 1.5)], TURQ, out=nrm)
            # розетка-звезда в пазухе арки
            cu, cy = s * (OPEN_U * 0.62), ARCH_APEX + 0.95
            star = []
            for k in range(16):
                rr = 0.55 if k % 2 == 0 else 0.28
                ang = math.pi * 2 * k / 16
                star.append(S(cu + rr * math.cos(ang), cy + rr * math.sin(ang)))
            m.face(star, GOLD, out=nrm)
        # ганчевые панели на пилонах: золотая подложка-рамка + резной ганч (3 по высоте, свободная полоса u 4.55..6.0)
        G0, G1 = at(0.07), at(0.085)
        for s in (-1, 1):
            u0, u1 = OPEN_U + 0.7, OPEN_U + 1.9
            for y0 in (0.9, 4.3, 7.7):
                y1 = y0 + 3.0
                m.face([G0(s * (u0 - 0.08), y0 - 0.08), G0(s * (u1 + 0.08), y0 - 0.08), G0(s * (u1 + 0.08), y1 + 0.08),
                        G0(s * (u0 - 0.08), y1 + 0.08)], GOLD, out=nrm)
                m.face([G1(s * u0, y0), G1(s * u1, y0), G1(s * u1, y1), G1(s * u0, y1)], GANCH, out=nrm)


def build_dome(col, lod):
    m = MB()
    build_drum(m, lod)
    build_shell(m, lod)
    build_lantern(m, lod)
    for a in (0, 90, 180, 270):
        build_portal(m, a, lod)
    return AR.finish_textured(m, f"SM_ChorsuDome_LOD{lod}", col, K_DOME, DOME_RULES, tex=lod == 0, fallback=DOME_FALLBACK)


# ===================================================================== галерея второго этажа (2026-12-17)
# Как в настоящем Чорсу: по кругу вдоль стены барабана — бетонная галерея на колоннах с парапетом,
# наверху лавки (сухофрукты, специи). Четыре лестницы вдоль стены. Коллайдер — MeshCollider по LOD0 (ChorsuArtDresser).
GAL_Y = 4.5                       # верх настила
GAL_T = 0.35                      # толщина плиты
GAL_R0 = 31.4                     # внутренний край (парапет)
GAL_R1 = DOME_R - DRUM_T / 2      # внутренняя грань стены барабана (35.4)
GAL_STRIP = 32.8                  # над лестницей остаётся проход r GAL_R0..GAL_STRIP
STAIR_R0, STAIR_R1 = 33.0, GAL_R1 - 0.15
STAIR_STEPS = 25                  # ступени 0.18 м
STAIR_SPAN = math.degrees(10.0 / ((STAIR_R0 + STAIR_R1) / 2))   # марш 10 м по дуге
STAIR_A = (45.0, 135.0, 225.0, 315.0)                           # начало марша (градусы, против часовой — вверх)
K_GALLERY = ["Concrete", "Cream", "Metal", "PaveLight", "Turquoise", "MarketBlue"]


def _dirp(r, a_deg, y):
    a = math.radians(a_deg)
    return Vector((r * math.sin(a), y, r * math.cos(a)))


def sector(m, r0, r1, a0, a1, y0, y1, mi_top, mi_side, step_deg=2.5, ends=True, bottom=True):
    """Кольцевой сектор-призма (углы в градусах, по часовой как Dir в Unity)."""
    n = max(1, int(math.ceil(abs(a1 - a0) / step_deg)))
    angs = [a0 + (a1 - a0) * k / n for k in range(n + 1)]
    for k in range(n):
        u0, u1 = angs[k], angs[k + 1]
        m.face([_dirp(r0, u0, y1), _dirp(r1, u0, y1), _dirp(r1, u1, y1), _dirp(r0, u1, y1)], mi_top, out=(0, 1, 0))
        if bottom:
            m.face([_dirp(r0, u0, y0), _dirp(r1, u0, y0), _dirp(r1, u1, y0), _dirp(r0, u1, y0)], mi_side, out=(0, -1, 0))
        for r, sg in ((r0, -1), (r1, 1)):
            c = _dirp(r, (u0 + u1) / 2, 0)
            m.face([_dirp(r, u0, y0), _dirp(r, u1, y0), _dirp(r, u1, y1), _dirp(r, u0, y1)], mi_side, out=c * sg)
    if ends:
        for u, sg in ((a0, -1), (a1, 1)):
            t = math.radians(u)
            tang = Vector((math.cos(t), 0, -math.sin(t))) * sg
            m.face([_dirp(r0, u, y0), _dirp(r1, u, y0), _dirp(r1, u, y1), _dirp(r0, u, y1)], mi_side, out=tang)


def _in_stair(a, pad=0.0):
    for s in STAIR_A:
        d = (a - s) % 360.0
        if -pad <= d <= STAIR_SPAN + pad or d >= 360.0 - pad:
            return True
    return False


def build_gallery(col, lod):
    CON, CRM, MET, PAV, TUR, BLU = range(6)
    m = MB()
    y0, y1 = GAL_Y - GAL_T, GAL_Y
    step = (2.5, 5.0)[lod]
    # настил: полные секторы между лестницами, над лестницами — только внутренняя полоса
    cuts = sorted(STAIR_A)
    for i, s in enumerate(cuts):
        e = s + STAIR_SPAN
        nxt = cuts[(i + 1) % len(cuts)] + (360.0 if i + 1 == len(cuts) else 0.0)
        sector(m, GAL_R0, GAL_STRIP, s, e, y0, y1, PAV, CON, step)           # проход над маршем
        sector(m, GAL_R0, GAL_R1, e, nxt, y0, y1, PAV, CON, step)            # полная ширина
    # парапет по внутреннему краю (бетон, сверху поручень-полка), бирюзовая полоса снаружи
    sector(m, GAL_R0, GAL_R0 + 0.2, 0, 360, y1, y1 + 1.0, CRM, CON, step, ends=False, bottom=False)
    if lod == 0:
        sector(m, GAL_R0 - 0.06, GAL_R0 + 0.22, 0, 360, y1 + 1.0, y1 + 1.06, CRM, CRM, step, ends=False)
        sector(m, GAL_R0 - 0.05, GAL_R0, 0, 360, y1 - 0.02, y1 + 0.02, TUR, TUR, step, ends=False)
        for k in range(144):                                 # ганч: парапет — арочки (3 на шаг 1.37 м), торец плиты — ряд звёзд
            a0, a1 = 2.5 * k, 2.5 * (k + 1)
            p0, p1 = _dirp(GAL_R0 - 0.03, a0, 0), _dirp(GAL_R0 - 0.03, a1, 0)
            out = -_dirp(1, (a0 + a1) / 2, 0)
            AR.carve_frieze(m, p0, p1, y1 + 0.02, y1 + 1.0, 0.0, 0.75, out)
            AR.carve_frieze(m, p0, p1, y0, y1 - 0.02, 0.0, 0.5, out, stars=True)
    # колонны под внутренним краем: через 7.5°, у порталов проход свободен
    for k in range(48):
        a = 3.75 + 7.5 * k
        if min(abs((a - c + 180) % 360 - 180) for c in (0, 90, 180, 270)) < 9.0:
            continue
        b = _dirp(31.85, a, 0)
        m.cyl(tuple(b), 0.3, 0.25, (12, 8)[lod], CON)                       # база
        if lod == 0:                                         # ганч: низ гладкий, верх ствола и капитель — в звёздах, между ними пояски
            m.cyl(tuple(b + Vector((0, 0.25, 0))), 0.22, 1.25, 12, CRM, cap=False)
            m.cyl(tuple(b + Vector((0, 1.5, 0))), 0.255, 0.09, 12, TUR)
            AR.carve_cyl(m, b + Vector((0, 1.59, 0)), 0.225, y0 - 0.65 - 1.59, 12)
            m.cyl(tuple(b + Vector((0, y0 - 0.65, 0))), 0.26, 0.07, 12, CRM)
            AR.carve_cyl(m, b + Vector((0, y0 - 0.58, 0)), 0.23, 0.5, 12, r1=0.45)
            m.cyl(tuple(b + Vector((0, y0 - 0.08, 0))), 0.47, 0.08, 12, CRM)
        else:
            m.cyl(tuple(b + Vector((0, 0.25, 0))), 0.22, y0 - 0.85, 8, CRM)
            m.cyl(tuple(b + Vector((0, y0 - 0.6, 0))), 0.22, 0.6, 8, CON, top_radius=0.45)   # капитель-«чаша»
        if lod == 0:   # балка под плитой — к стене
            sector(m, 31.6, GAL_R1, a - 0.35, a + 0.35, y0 - 0.4, y0, CON, CON, 1.0)
    # лестницы: ступени-бетон от пола, перила по внутреннему краю, проём ограждён перилами со стороны прохода
    for s in STAIR_A:
        da = STAIR_SPAN / STAIR_STEPS
        for k in range(STAIR_STEPS):
            top = GAL_Y * (k + 1) / STAIR_STEPS
            sector(m, STAIR_R0, STAIR_R1, s + da * k, s + da * (k + 1), 0.0, top, PAV, CON, 5.0,
                   ends=True, bottom=False)
        if lod == 0:
            # поручень вдоль марша и над проёмом
            pts = [(_dirp(STAIR_R0 + 0.05, s + STAIR_SPAN * t / 8, GAL_Y * t / 8 + 0.95)) for t in range(9)]
            for p0, p1 in zip(pts, pts[1:]):
                L.bm_cyl(m.bm, L.U(*p0), L.U(*p1), 0.03, 6, MET)
            for t in range(0, 9, 2):
                p = pts[t]
                L.bm_cyl(m.bm, L.U(*(p - Vector((0, 0.95, 0)))), L.U(*p), 0.02, 6, MET)
            rail = [_dirp(GAL_STRIP - 0.05, s + STAIR_SPAN * t / 8, GAL_Y + 1.0) for t in range(9)]
            for p0, p1 in zip(rail, rail[1:]):
                L.bm_cyl(m.bm, L.U(*p0), L.U(*p1), 0.03, 6, MET)
            for p in rail[::2]:
                L.bm_cyl(m.bm, L.U(*(p - Vector((0, 1.0, 0)))), L.U(*p), 0.02, 6, MET)
    return AR.finish_textured(m, f"SM_ChorsuGallery_LOD{lod}", col, K_GALLERY, None, tex=False)


# ===================================================================== метро
K_METRO = ["Cream", "Sand", "Turquoise", "MarketBlue", "Gold", "PaveDark", "Metal", "WoodDark", "ClothRed"]


def build_metro(col, lod=0):
    """Павильон «Чорсу» в локальных координатах (pivot = центр павильона на земле, вход на -Z)."""
    CR, SA, TU, BL, GO, PD, ME, WD, RED = range(9)
    m = MB()
    # стены и крыша — как коллайдеры greybox
    m.box((0, 2, 4.6), (8, 4, 0.4), CR)
    m.box((-3.8, 2, 0), (0.4, 4, 9.6), CR)
    m.box((3.8, 2, 0), (0.4, 4, 9.6), CR)
    m.box((0, 4.2, 0), (9, 0.4, 10.5), TU)
    m.box((0, 3.85, 0), (8.6, 0.3, 10.1), CR)  # потолок под карнизом
    # спуск вниз — generate_metro.py (лестница, парапет, перила)
    if lod == 0:
        # изразцовые панели на стенах: синие ромбы-полосы
        for s in (-1, 1):
            x = s * (3.8 + 0.21)
            for k in range(4):
                z = -3.6 + k * 2.4
                m.face([(x, 0.6, z - 0.9), (x, 0.6, z + 0.9), (x, 3.2, z + 0.9), (x, 3.2, z - 0.9)], BL, out=(s, 0, 0))
                xx = x + s * 0.02
                m.face([(xx, 1.9, z - 0.6), (xx, 2.6, z), (xx, 1.9, z + 0.6), (xx, 1.2, z)], TU, out=(s, 0, 0))
        m.face([(-3.6, 0.6, 4.39), (3.6, 0.6, 4.39), (3.6, 3.4, 4.39), (-3.6, 3.4, 4.39)], BL, out=(0, 0, -1))
        # колонны у входа — в толще боковых стен (не в проходе)
        for s in (-1, 1):
            m.cyl((s * 3.8, 0, -4.75), 0.25, 3.8, 8, SA)
    # фриз с надписью — золотая полоса на торце крыши
    m.box((0, 4.2, -5.27), (9, 0.5, 0.06), GO)
    # знак «M» стоит на крыше (стойка до земли была бы препятствием без коллайдера)
    m.cyl((0, 4.4, -4.6), 0.08, 1.0, 8, ME)
    disc_c = Vector((0, 6.1, -4.6))
    segs = 20 if lod == 0 else 10
    ring_f = [disc_c + Vector((0.8 * math.cos(2 * math.pi * i / segs), 0.8 * math.sin(2 * math.pi * i / segs), -0.1))
              for i in range(segs)]
    ring_b = [p + Vector((0, 0, 0.2)) for p in ring_f]
    m.face(ring_f, BL, out=(0, 0, -1))
    m.face(ring_b, BL, out=(0, 0, 1))
    for i in range(segs):
        j = (i + 1) % segs
        mid = (ring_f[i] + ring_f[j]) / 2
        m.face([ring_f[i], ring_f[j], ring_b[j], ring_b[i]], BL, out=mid - disc_c)
    # буква M (лицом на -Z и на +Z)
    M = [(-0.45, -0.4), (-0.3, -0.4), (-0.3, 0.12), (0, -0.15), (0.3, 0.12), (0.3, -0.4), (0.45, -0.4),
         (0.45, 0.42), (0.3, 0.42), (0, 0.12), (-0.3, 0.42), (-0.45, 0.42)]
    for zz, nz in ((-0.12, -1), (0.12, 1)):
        m.face([disc_c + Vector((-x * nz, y, zz)) for x, y in M], CR, out=(0, 0, nz))
    return m.finish(f"SM_Metro_Pavilion_LOD{lod}", col, K_METRO)


def build_metro_text(col):
    """Надпись CHORSU на фризе (только LOD0, отдельный объект): тёмная по золоту, без майоликового рисунка."""
    m = MB()
    TX.put(m.face, "CHORSU", (0, 4.2, -5.31), 0.36, 6.0, 0, side=-1)
    TX.put(m.face, "METRO", (-3.4, 4.2, -5.31), 0.2, 1.6, 0, side=-1)
    TX.put(m.face, "METRO", (3.4, 4.2, -5.31), 0.2, 1.6, 0, side=-1)
    return m.finish("SM_Metro_Sign_Text", col, ["DoppiBlack"])


# ===================================================================== модули домов
# Модуль: 3 м ширины × 3 м высоты, задняя плоскость на z=0 (прижата к стене дома), фасад смотрит на -Z.
# Цвет стены даёт сам дом (материал коробки greybox меняет ChorsuArtDresser) — модули несут только детали.
K_FACADE = ["Cream", "MarketBlue", "Turquoise", "WoodDark", "Metal", "ClothRed", "ClothYellow", "Sand", "Olive",
            "ClothBlue", "ClothGreen", "WindowLit"]   # WindowLit — стекло, вечером тёплый свет (NightLights)
# ткань маркиз и белья на LOD0 — икат (этап 6): +1 подмеш на дом, зато «узбекская» улица; стены даёт Posht/Surface
_IK = {"ClothRed": "IkatB", "ClothYellow": "IkatC", "ClothBlue": "IkatA", "ClothGreen": "IkatA"}
FACADE_RULES = {k: AR.Spec("Cloth", v, (0.6, 0.9)) for k, v in _IK.items()}


def window(m, cx, y0, w, h, shutters, lod, frame=0, glass=1):
    m.box((cx, y0 + h / 2, -0.06), (w + 0.24, h + 0.24, 0.12), frame)            # наличник
    m.face([(cx - w / 2, y0, -0.125), (cx + w / 2, y0, -0.125), (cx + w / 2, y0 + h, -0.125),
            (cx - w / 2, y0 + h, -0.125)], glass, out=(0, 0, -1))
    if lod == 0:
        m.box((cx, y0 - 0.08, -0.12), (w + 0.4, 0.08, 0.24), frame)             # подоконник
        m.box((cx, y0 + h / 2, -0.14), (0.05, h, 0.03), frame)                   # импост
        if shutters is not None:
            for s in (-1, 1):
                m.box((cx + s * (w / 2 + 0.25), y0 + h / 2, -0.08), (0.36, h, 0.06), shutters)


def build_facade(col, kind, lod):
    """kind: window_a, window_b, balcony, shop_a, shop_b, roof."""
    CR, BL, TU, WD, ME, RED, YEL, SA, OL, CB, CG, WL = range(12)
    m = MB()
    if kind == "window_a":
        window(m, 0, 0.9, 1.2, 1.5, TU, lod, glass=WL)
    elif kind == "window_b":
        window(m, -0.7, 1.0, 0.7, 1.4, None, lod, glass=BL)
        window(m, 0.7, 1.0, 0.7, 1.4, None, lod, glass=BL)
        if lod == 0:
            m.box((0, 2.75, -0.05), (2.9, 0.12, 0.1), CR)  # поясок
    elif kind == "balcony":
        window(m, -0.6, 0.15, 0.9, 2.1, None, lod, glass=WL)  # балконная дверь: вечером светится
        window(m, 0.75, 0.9, 0.9, 1.35, None, lod, glass=BL)
        m.box((0, 0.06, -0.45), (2.6, 0.12, 0.9), CR)        # плита
        if lod == 0:
            m.box((0, 0.95, -0.88), (2.6, 0.06, 0.06), ME)
            m.box((-1.28, 0.95 / 2 + 0.06, -0.45), (0.05, 0.83, 0.9), ME)
            m.box((1.28, 0.95 / 2 + 0.06, -0.45), (0.05, 0.83, 0.9), ME)
            for i in range(11):
                m.box((-1.25 + 2.5 * i / 10, 0.53, -0.88), (0.03, 0.83, 0.03), ME)
            # бельё на верёвке — оживляет фасад
            m.box((0, 2.3, -0.75), (2.4, 0.02, 0.02), ME)
            for i, c in enumerate((RED, YEL, CB, CG)):
                m.box((-0.8 + i * 0.5, 1.95, -0.75), (0.36, 0.6, 0.02), c)
    elif kind in ("shop_a", "shop_b"):
        cloth = RED if kind == "shop_a" else CB
        m.box((0, 1.25, -0.04), (2.5, 2.5, 0.08), WD)              # рама витрины
        m.face([(-1.0, 0.2, -0.085), (1.0, 0.2, -0.085), (1.0, 2.3, -0.085), (-1.0, 2.3, -0.085)], BL, out=(0, 0, -1))
        m.box((0, 2.75, -0.08), (2.8, 0.45, 0.16), CR)             # вывеска
        if lod == 0:
            m.box((0, 2.75, -0.17), (2.6, 0.36, 0.02), cloth)
            TX.put(m.face, "DO'KON" if kind == "shop_a" else "OZIQ-OVQAT", (0, 2.75, -0.185), 0.2, 2.3, YEL, side=-1)
            # маркиза: наклонная полоса 0.9 м
            for i in range(6):
                x0 = -1.4 + i * 2.8 / 6
                mi = cloth if i % 2 == 0 else CR
                m.face([(x0, 2.45, 0 - 0.1), (x0 + 2.8 / 6, 2.45, -0.1), (x0 + 2.8 / 6, 2.15, -0.95), (x0, 2.15, -0.95)],
                       mi, out=(0, 1, -0.4))
                m.face([(x0, 2.43, -0.1), (x0 + 2.8 / 6, 2.43, -0.1), (x0 + 2.8 / 6, 2.13, -0.95), (x0, 2.13, -0.95)],
                       mi, out=(0, -1, 0.4))
            m.box((0, 0.15, -0.3), (2.0, 0.3, 0.6), SA)            # ступень-прилавок у входа (низкая)
    elif kind == "roof":
        m.box((0, 0.2, -0.08), (3.0, 0.4, 0.16), CR)               # карниз
        if lod == 0:
            m.box((0, 0.45, -0.04), (3.0, 0.1, 0.08), TU)
    return AR.finish_textured(m, f"SM_Facade_{kind}_LOD{lod}", col, K_FACADE, FACADE_RULES, tex=lod == 0)


def build_roof_props(col, lod=0):
    """Крышный хлам: бак, кондиционеры, антенна. Pivot — центр, стоит на y=0."""
    CR, BL, TU, WD, ME, RED, YEL, SA, OL, CB, CG = range(11)
    m = MB()
    m.cyl((-1.2, 0, 0.5), 0.6, 1.4, 10, ME, ME)
    m.box((-1.2, 0.0, 0.5), (1.5, 0.1, 1.5), ME)
    m.box((0.6, 0.35, -0.3), (0.8, 0.7, 0.5), CR)
    m.box((1.6, 0.35, 0.4), (0.8, 0.7, 0.5), CR)
    if lod == 0:
        m.cyl((0.6, 0.35, -0.56), 0.25, 0.02, 8, ME)
        m.cyl((2.3, 0, -0.6), 0.03, 1.6, 4, ME)
        m.box((2.3, 1.6, -0.6), (0.8, 0.03, 0.03), ME)
    return m.finish(f"SM_Roof_Props_LOD{lod}", col, K_FACADE)


# ===================================================================== деревья
K_TREE = ["WoodMid", "Olive", "Leaf", "WoodDark"]


def build_tree(col, kind, lod):
    """chinar — раскидистый платан; poplar — пирамидальный тополь. Pivot у основания ствола."""
    import generate_flora as FL   # там кит деревьев; импорт здесь — flora сама импортирует этот модуль
    from generate_props import D
    d = D(lod=lod, seed={"chinar": 11, "poplar": 23}[kind])
    {"chinar": FL.chinar, "poplar": FL.poplar}[kind](d)
    return d.finish_obj(f"SM_Tree_{kind}_LOD{lod}", col)


# ===================================================================== сборка .blend
def build_all():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    root = L.reset_collection("Chorsu")
    out = {}
    out["dome"] = [build_dome(root, lod) for lod in range(3)]
    out["metro"] = [build_metro(root, lod) for lod in range(2)] + [build_metro_text(root)]
    kinds = ["window_a", "window_b", "balcony", "shop_a", "shop_b", "roof"]
    out["facades"] = {k: [build_facade(root, k, lod) for lod in range(2)] for k in kinds}
    out["roof"] = [build_roof_props(root, lod) for lod in range(1)]
    out["trees"] = {k: [build_tree(root, k, lod) for lod in range(3)] for k in ("chinar", "poplar")}
    return out


def stats(objs):
    tot = 0
    for o in objs:
        me = o.data
        me.calc_loop_triangles()
        tot += len(me.loop_triangles)
    return tot


if __name__ == "__main__":
    res = build_all()
    for o in res["dome"]:
        print(o.name, stats([o]), "tris")
    print("metro", [stats([o]) for o in res["metro"]])
    print("facades", {k: [stats([o]) for o in v] for k, v in res["facades"].items()})
    print("trees", {k: [stats([o]) for o in v] for k, v in res["trees"].items()})
    L.save_blend("Chorsu")
