"""Этап 6, проба текстур: дыня, штабель ящиков, палатка сюзане с атласным навесом.

Blender -b -P generate_probe.py -- textures        # только PNG-массивы (Wood, Cloth, Goods)
Blender -b -P generate_probe.py -- render          # текстуры + рендер «до/после» в Docs/textures_probe/
Экспорт в Unity: Blender -b -P export_assets.py -- probe   (перезаписывает SM_Melon_V0/V1, SM_Prop_crate_stack,
SM_Stall_Suzani_W22/W30; GUID сохраняются).

Те же соглашения, что у generate_market / generate_stalls_v2: оси Unity, pivot на земле, лицом к +Z.
Размеры дыни прежние (физику задаёт CargoFactory, ArtImportCheck ждёт ≈0.24×0.24×0.32).
"""
import math
import os
import random
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import bpy  # noqa: E402
from mathutils import Matrix, Vector  # noqa: E402

import generate_market as M  # noqa: E402
import posht_lib as L  # noqa: E402
import posht_tex as T  # noqa: E402
from posht_tex import TB, enc, slice_of  # noqa: E402

WOOD, CLOTH, GOODS = "TEX_Wood", "TEX_Cloth", "TEX_Goods"
W_PINE, W_DARK, W_GREEN, W_BLUE = (slice_of("Wood", n) for n in ("PineRaw", "DarkOld", "PaintGreen", "PaintBlue"))
IKAT = [slice_of("Cloth", n) for n in ("IkatA", "IkatB", "IkatC")]
SUZ = [slice_of("Cloth", n) for n in ("SuzaniA", "SuzaniB", "SuzaniC")]
C_CARPET, C_CANVAS = slice_of("Cloth", "Carpet"), slice_of("Cloth", "Canvas")
IKAT_TILE = (0.6, 0.9)  # м: поперёк × вдоль основы


def ry(deg):
    return Matrix.Rotation(math.radians(deg), 3, "Y")


# ======================================================================== дыня
def build_melon_tex(col, variant=0, lod=0):
    """Дыня с кожурой-текстурой: V0 — «гуляби» (оранжево-жёлтая, частая сетка), V1 — «торпеда» (бледная,
    крупная светлая сетка). Гладкий силуэт, 10 долек, лёгкие бугры. LOD0 ≈1.5k, LOD1 ≈300, LOD2 ≈120 треугольников."""
    segs, rings = (36, 16, 10)[lod], (22, 10, 6)[lod]
    # гуляби — почти шар, торпеда — длиннее, но с тупыми концами (не «лимон»)
    R, Lz, ex = 0.118 / 1.03, (0.132, 0.17)[variant % 2], (0.78, 0.7)[variant % 2]
    rnd = random.Random(300 + variant)
    ph = rnd.uniform(0, 6.28)
    sl = slice_of("Goods", ("MelonGulyabi", "MelonTorpedo")[variant % 2])
    tb = TB()

    def pos(i, j):
        t = j / rings
        a = 2 * math.pi * i / segs
        s = math.sin(math.pi * t)
        z = -Lz * math.cos(math.pi * t)
        rib = 1 + 0.03 * math.cos(10 * a) * min(1.0, s * 2.5)
        bump = 1 + 0.012 * math.sin(3 * a + ph) * math.sin(2 * math.pi * t * 1.5 + ph)
        r = R * (s ** ex) * rib * bump
        return (r * math.cos(a), r * math.sin(a), z)
    idx = [[tb.vert(pos(i, j)) for j in range(rings + 1)] for i in range(segs + 1)]
    # обход наружу: проверяем по ячейке на экваторе
    i0, j0 = 0, rings // 2
    a_, b_, c_ = (Vector(pos(i0, j0)), Vector(pos(i0 + 1, j0)), Vector(pos(i0, j0 + 1)))
    flip = (b_ - a_).cross(c_ - a_).dot(a_) < 0
    for i in range(segs):
        for j in range(rings):
            cells = [(i, j), (i + 1, j), (i + 1, j + 1), (i, j + 1)]
            if flip:
                cells = cells[::-1]
            tb.face_idx([idx[p][q] for p, q in cells], GOODS, [enc(p / segs, q / rings, sl) for p, q in cells])
    if lod < 2:  # хвостик
        tb.cyl((0, 0, Lz - 0.006), (0, 0.012, Lz + 0.028), 0.011, 6, "Stem", 0, r1=0.007)
    return tb.finish(f"SM_Melon_V{variant}_LOD{lod}", col, smooth_angle=70)


# ======================================================================== ящики
def crate_tex(tb, c, size, R, sl, lod, rnd):
    """Реечный ящик из досок с фасками: дно из 3 досок, торцы из 2, рейки по бокам с щелями, уголки."""
    w, h, d = size
    c = Vector(c)
    t = 0.013
    bev = 0.0025 if lod == 0 else 0.0

    def part(lc, ls, s=sl):
        tb.box(c + R @ Vector(lc), ls, WOOD, s, R=R, bevel=bev, uvoff=(rnd.random() * 4, rnd.random() * 2))
    for k in range(3):
        part((0, 0.006, -d / 2 + d / 6 + k * d / 3), (w - 0.004, 0.012, d / 3 - 0.012))
    for s_ in (-1, 1):
        for k in range(2):
            part((s_ * (w / 2 - t / 2), h * (0.25 + 0.5 * k), 0), (t, h / 2 - 0.006, d))
    ns = 3 if lod == 0 else 2
    for s_ in (-1, 1):
        for k in range(ns):
            y = 0.045 + k * (h - 0.09) / (ns - 1)
            part((0, y, s_ * (d / 2 - 0.006)), (w - 2 * t, 0.058, 0.011))
    if lod == 0:
        for sx in (-1, 1):
            for sz in (-1, 1):
                part((sx * (w / 2 - t - 0.012), h / 2, sz * (d / 2 - 0.024)), (0.024, h - 0.02, 0.024), W_DARK)


def build_crate_stack_tex(col, lod=0):
    """Тот же штабель, что generate_market.build_prop('crate_stack'): 3 ящика, сверху яблоки (палитра)."""
    rnd = random.Random(21)
    tb = TB()
    st = M.Stall()
    for i, (x, y, z) in enumerate([(-0.3, 0, 0), (0.32, 0, 0.02), (0.0, 0.3, 0.0)]):
        R = ry(rnd.uniform(-6, 6))
        crate_tex(tb, (x, y, z), (0.58, 0.3, 0.42), R, (W_PINE, W_GREEN, W_PINE)[i], min(lod, 1), rnd)
        if i == 2 and lod < 2:
            M.mound_rect(st, Vector((x, y + 0.14, z)), R, 0.54, 0.38, 0.1, "AppleRed", 0.038, rnd)
    name = f"SM_Prop_crate_stack_LOD{lod}"
    body = tb.finish(name, col, smooth_angle=30)
    if lod < 2:
        apples = st.m.finish(name + "_apples", col, st.keys)
        body = M.join([body, apples], name)
    return body


# ======================================================================== палатка сюзане
def build_suzani_tex(col, W=2.2, lod=0):
    """Рама-вешала с сюзане (как generate_stalls_v2.b_suzani) + атласный навес из полос иката на стойках,
    фестоны, ковёр через жердь, рулоны ковров, стопка подушек. Всё дерево/ткань — текстуры."""
    rnd = random.Random(4200 + int(W * 10) + lod)
    tb = TB()
    bev = (0.006, 0.004, 0.0)[lod]
    fz = -0.95
    # --- рама-вешала
    for x in (-W / 2 + 0.05, W / 2 - 0.05):
        tb.box((x, 1.3, fz), (0.07, 2.6, 0.07), WOOD, W_DARK, bevel=bev, uvoff=(rnd.random(), rnd.random()))
        if lod < 2:
            tb.box((x, 0.03, fz), (0.08, 0.06, 0.6), WOOD, W_DARK, bevel=bev)
            for s in (1, -1):
                tb.cyl((x, 0.05, fz + 0.28 * s), (x, 0.7, fz + 0.02 * s), 0.02, 5, WOOD, W_BLUE)
    tb.cyl((-W / 2 + 0.02, 2.5, fz + 0.06), (W / 2 - 0.02, 2.5, fz + 0.06), 0.025, (10, 8, 5)[lod], WOOD, W_BLUE)
    # подзор (полоса иката) с бахромой-треугольниками и золотой планкой
    tb.box((0, 2.66, fz + 0.06), (W + 0.1, 0.18, 0.03), CLOTH, IKAT[1], tile=IKAT_TILE)
    if lod < 2:
        nf = int((W + 0.1) / 0.12)
        for i in range(nf):
            x0 = -(W + 0.1) / 2 + i * (W + 0.1) / nf
            x1 = x0 + (W + 0.1) / nf
            tb.face([(x0, 2.57, fz + 0.077), (x1, 2.57, fz + 0.077), ((x0 + x1) / 2, 2.48, fz + 0.077)],
                    ("Gold", "ClothRed")[i % 2], [(0, 0)] * 3, out=(0, 0, 1))
        tb.box((0, 2.75, fz + 0.06), (W + 0.12, 0.03, 0.05), "Gold", 0)
    # --- сюзане на кольцах: висят складками, низ чуть колышется
    n = 2 if W < 2.6 else 3
    pw = (W - 0.2) / n - 0.05
    nx, ny = (10, 6, 1)[lod], (16, 8, 1)[lod]
    for p in range(n):
        xc = -W / 2 + 0.1 + (p + 0.5) * (W - 0.2) / n
        ph_ = 1.75 - (p % 2) * 0.12
        top, x0 = 2.47, xc - pw / 2
        zc = fz + 0.07
        phase = rnd.uniform(0, 6.28)

        def pos(i, j, x0=x0, top=top, ph_=ph_, phase=phase, zc=zc):
            u, v = i / nx, j / ny
            fold = 0.018 * math.sin(2 * math.pi * u * 3.5 + phase) * (0.3 + 0.7 * v) if lod < 2 else 0.0
            return (x0 + pw * u, top - ph_ * v, zc + fold + 0.012 * v * v)
        tb.grid(nx, ny, pos, lambda i, j: (i / nx, 1 - j / ny), CLOTH, SUZ[(p + (1 if W > 2.6 else 0)) % 3],
                out=(0, 0, 1), wind=lambda i, j: 0.15 * j / ny, back_sl=C_CANVAS, thick=0.006)
        if lod == 0:
            for s_ in (-0.4, 0.0, 0.4):
                tb.cyl((xc + s_ * pw, 2.44, zc), (xc + s_ * pw, 2.535, zc), 0.012, 6, "Gold", 0)
    # --- передняя перекладина и ковёр через неё
    bz = -0.25
    for x in (-W / 2 + 0.25, W / 2 - 0.25):
        tb.box((x, 0.65, bz), (0.06, 1.3, 0.06), WOOD, W_DARK, bevel=bev, uvoff=(rnd.random(), 0))
        tb.box((x, 0.03, bz), (0.3, 0.06, 0.08), WOOD, W_DARK, bevel=bev)
    tb.cyl((-W / 2 + 0.2, 1.3, bz), (W / 2 - 0.2, 1.3, bz), 0.03, (10, 8, 5)[lod], WOOD, W_BLUE)
    cw = W - 0.7
    rr = 0.038
    path = []  # (y, z) сзади снизу -> через жердь -> спереди вниз
    nb, na, nfr = (5, 3, 1)[lod], (6, 4, 2)[lod], (7, 5, 1)[lod]
    for k in range(nb + 1):
        path.append((1.3 - 0.55 * (1 - k / nb), bz - rr - 0.004 * (1 - k / nb)))
    for k in range(1, na):
        a = math.pi * (1 - k / na)
        path.append((1.3 + rr * math.sin(a), bz + rr * math.cos(a)))
    for k in range(nfr + 1):
        path.append((1.3 - 0.75 * k / nfr, bz + rr + 0.01 * math.sin(math.pi * k / nfr)))
    sacc = [0.0]
    for k in range(1, len(path)):
        sacc.append(sacc[-1] + math.dist(path[k], path[k - 1]))
    cnx = (14, 6, 1)[lod]

    def cpos(i, j):
        x = -cw / 2 + cw * i / cnx
        y, z = path[j]
        hang = min(1.0, abs(1.3 - y) / 0.4)
        sgn = 1 if z > bz else -1
        return (x, y, z + sgn * 0.012 * math.sin(2 * math.pi * x / 0.24) * hang)
    tb.grid(cnx, len(path) - 1, cpos, lambda i, j: (i / cnx, sacc[j] / cw), CLOTH, C_CARPET, out=(0, 0, -1),
            thick=0.009)
    if lod == 0:
        for i in range(int(cw / 0.04)):  # бахрома
            x = -cw / 2 + 0.02 + i * 0.04
            tb.box((x, 1.3 - 0.75 - 0.03, bz + rr + 0.004), (0.012, 0.06, 0.006), "Cream", 0)
    # --- рулоны ковров и стопка подушек
    rl = 0.95 if W < 2.6 else 1.25
    rx0 = -W / 2 + 0.1 + rl / 2
    rolls = [(-0.11, 0.1, 0.42), (0.11, 0.1, 0.42), (0.0, 0.28, 0.42)]
    for k, (dx, y, z) in enumerate(rolls if lod < 2 else rolls[:2]):
        zz = z + dx * 1.9
        tb.cyl((rx0 - rl / 2, y, zz), (rx0 + rl / 2, y, zz), 0.1, (14, 10, 5)[lod], CLOTH, C_CARPET,
               tile=(rl, rl), uvoff=(0, k * 0.37))
    px_ = W / 2 - 0.35
    for k in range(4 if lod < 2 else 1):
        hgt = 0.1 if lod < 2 else 0.4
        y = 0.05 + k * 0.1 if lod < 2 else 0.2
        tb.box((px_, y, 0.45), (0.42, hgt, 0.42), CLOTH, IKAT[k % 3], R=ry(k * 7 - 10),
               bevel=(0.03, 0.02, 0.0)[lod], tile=IKAT_TILE, uvoff=(k * 0.3, 0))
    # --- атласный навес: стойки, полосы иката (каждая — свой рисунок), фестоны спереди
    for x in (-W / 2 + 0.035, W / 2 - 0.035):
        tb.box((x, 2.95 / 2, -1.3), (0.06, 2.95, 0.06), WOOD, W_DARK, bevel=bev, uvoff=(rnd.random(), 0))
        tb.box((x, 2.37 / 2, 0.2), (0.06, 2.37, 0.06), WOOD, W_DARK, bevel=bev, uvoff=(rnd.random(), 0))
        if lod < 2:
            tb.box((x, 2.37 + (2.95 - 2.37) / 2 - 0.05, -0.55), (0.04, 0.04, 1.6), WOOD, W_BLUE, R=Matrix.Rotation(
                math.atan2(2.95 - 2.37, 1.5), 3, "X"), bevel=bev * 0.5)
    back, front = (2.95, -1.35), (2.2, 0.65)
    span = W + 0.2
    nstrip = max(1, round(span / 0.6)) if lod < 2 else 1
    sw = span / nstrip
    snx, sny = (6, 3, 2)[lod], (14, 7, 1)[lod]
    for s_ in range(nstrip):
        xa = -span / 2 + s_ * sw
        sl_ = IKAT[(s_ + int(W > 2.6)) % 3]

        def cpos2(i, j, xa=xa):
            x = xa + sw * i / snx
            s = j / sny
            t = (x + span / 2) / span
            y = back[0] + (front[0] - back[0]) * s
            z = back[1] + (front[1] - back[1]) * s
            if lod < 2:
                y -= 0.07 * math.sin(math.pi * s) + 0.04 * (1 - (2 * t - 1) ** 2) * math.sin(math.pi * s)
                y += 0.012 * math.sin(2 * math.pi * x / 0.35 + 3 * s) * math.sin(math.pi * s)
            return (x, y, z)

        def cwind(i, j, xa=xa):
            t = (xa + sw * i / snx + span / 2) / span
            return min(1.0, 1.3 * j / sny) * (0.55 + 0.45 * (1 - abs(2 * t - 1)))
        tb.grid(snx, sny, cpos2, lambda i, j, xa=xa: ((xa + sw * i / snx) / IKAT_TILE[0],
                                                      j / sny * 2.12 / IKAT_TILE[1]),
                CLOTH, sl_, out=(0, 1, 0), wind=cwind, thick=0.006)
        if lod < 2:  # фестоны: полоса вниз от передней кромки с волнистым низом
            fy0, fzz = cpos2(0, sny)[1], front[1]

            def fpos(i, j, xa=xa, fy0=fy0, fzz=fzz):
                x = xa + sw * i / snx
                sc = 0.75 + 0.25 * abs(math.cos(math.pi * (x + span / 2) / (sw / 2)))
                return (x, fy0 - 0.2 * sc * j / 2, fzz + 0.004 * j)
            tb.grid(snx, 2, fpos, lambda i, j, xa=xa: ((xa + sw * i / snx) / IKAT_TILE[0], 3 - j * 0.11),
                    CLOTH, IKAT[(s_ + 1) % 3], out=(0, 0, 1), wind=lambda i, j: 1.0, thick=0.005)
    return tb.finish(f"SM_Stall_Suzani_W{int(round(W * 10))}_LOD{lod}", col, smooth_angle=35)


# ======================================================================== экспорт и превью
def bake_all():
    for g in T.GROUPS:
        T.bake_group(g)


def export_probe(export):
    """export(objs, rel) — из export_assets. Перезаписывает модели пробы."""
    def fresh(name):
        bpy.ops.wm.read_factory_settings(use_empty=True)
        return L.reset_collection(name)
    for v in range(2):
        col = fresh("Products")
        export([build_melon_tex(col, v, lod) for lod in range(3)], f"Products/SM_Melon_V{v}.fbx")
    col = fresh("Market")
    export([build_crate_stack_tex(col, lod) for lod in range(2)], "Stalls/SM_Prop_crate_stack.fbx")
    for W in (2.2, 3.0):
        col = fresh("Market")
        objs = [build_suzani_tex(col, W, lod) for lod in range(3)]
        print("TRIS_PROBE", objs[0].name[:-5], *[T.tris(o) for o in objs])
        export(objs, f"Stalls/SM_Stall_Suzani_W{int(round(W * 10))}.fbx")


def _place(ob, x, y, z, yaw=0.0):
    ob.location = L.U(x, y, z)
    ob.rotation_euler = (0, 0, math.radians(yaw))
    return ob


def render_before_after():
    """Слева «до» (палитра), справа «после» (текстуры). Общий план + крупные планы, склеенные рядом."""
    import numpy as np
    import generate_products as P
    import generate_stalls_v2 as S2
    T.PREVIEW = True
    bpy.ops.wm.read_factory_settings(use_empty=True)
    col = L.reset_collection("Probe")
    L.setup_render(res=(1600, 900), samples=48)
    L.sky_world()
    L.sun(rot_deg=(50, 0, 150), energy=4.0)
    bpy.ops.mesh.primitive_plane_add(size=30, location=(0, 0, 0))
    bpy.context.active_object.data.materials.append(L.mat("PaveLight"))
    out = os.path.join(L.ROOT, "Docs", "textures_probe")
    os.makedirs(out, exist_ok=True)
    X = {"before": 1.55, "after": -1.55}  # x Unity: камера смотрит на -Z, поэтому +x — слева в кадре
    for side, x0 in X.items():
        old = side == "before"
        st = S2.build_stall_v2(col, "Suzani", 2.2, 0) if old else build_suzani_tex(col, 2.2, 0)
        _place(st, x0, 0, 0)
        cr = M.build_prop(col, "crate_stack", 0) if old else build_crate_stack_tex(col, 0)
        _place(cr, x0 + 0.2, 0, 1.45, 8)
        for k, (dx, dz, yaw) in enumerate(((-0.55, 1.2, 20), (-0.85, 1.35, 70), (-0.7, 1.6, -30))):
            mel = P.build_melon(col, k % 2, 0) if old else build_melon_tex(col, k % 2, 0)
            mel.location = L.U(x0 + dx, 0.118, dz)
            mel.rotation_euler = (0, 0, math.radians(yaw))
    sc = bpy.context.scene
    L.camera("CamWide", L.U(0, 1.7, 6.2), L.U(0, 1.25, -0.2), lens=30, col=col)
    L.render(os.path.join(out, "probe_wide.png"))
    sc.render.resolution_x, sc.render.resolution_y = 900, 800
    halves = []
    for side in ("before", "after"):
        x0 = X[side]
        L.camera("CamClose_" + side, L.U(x0 - 0.25, 1.15, 3.0), L.U(x0 - 0.25, 0.3, 1.4), lens=38, col=col)
        p = os.path.join(out, f"_close_{side}.png")
        L.render(p)
        im = bpy.data.images.load(p)
        a = np.array(im.pixels[:]).reshape(800, 900, 4)[::-1, :, :3]
        halves.append(a)
        bpy.data.images.remove(im)
        os.remove(p)
    T.write_png(os.path.join(out, "probe_close.png"), T._u8(np.concatenate(halves, axis=1)))
    print("[probe] рендеры в", out)


if __name__ == "__main__":
    what = sys.argv[sys.argv.index("--") + 1] if "--" in sys.argv else "render"
    bake_all()
    if what == "render":
        render_before_after()
