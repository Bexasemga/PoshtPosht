"""Дальний город за дорогой (29.12): плоские двойники домов. Фасады и торцы настоящих моделей (generate_backdrop, generate_east)
снимаются ортокамерой в один атлас T_FarCity.png (цвет + затенение, в альфе — окна), а в игру идут коробки по 20–40 треугольников.

Почему коробки, а не щиты-билборды: игрок не выходит за кольцо домов, фасад всегда смотрит внутрь, а торец виден наискосок.

Запуск: Blender -b -P generate_farcity.py            (атлас + FBX -> Environment/Backdrop/SM_Far_*.fbx)
UV0 — атлас; UV1 — номер комнаты (столбец, этаж): по нему шейдер Posht/FarCity зажигает окна вразнобой.
Ставит и склеивает ChorsuBackdropDresser.FarCity (один меш на сторону карты).
"""
import math
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import bmesh  # noqa: E402
import bpy  # noqa: E402
import numpy as np  # noqa: E402
from mathutils import Vector  # noqa: E402

import generate_backdrop as BD  # noqa: E402
import generate_east as E  # noqa: E402
import posht_lib as L  # noqa: E402
import posht_tex as T  # noqa: E402

PPM = 12.0                       # пикселей на метр
AW, AH = 2048, 1024
PAD = 4
OUT_TEX = os.path.join(L.ROOT, "Assets/_Project/Art/Textures/Atmos/T_FarCity.png")
OUT_DIR = BD.OUT_DIR
WINDOWS = ("WindowDay", "WindowLit", "WindowLitDim", "WindowLitWhite", "WindowLitTV", "WindowFar", "GlassDark")

# имя: (построить, ширина, высота коробки, глубина, шаг окон, низ первого этажа, высота этажа, надстройки на крыше)
_b = lambda n: (lambda c: BD.build(c, "Backdrop_" + n, 0))      # noqa: E731
_e = lambda n: (lambda c: E.build(c, E.parse(n), 0))                      # noqa: E731
SRC = {
    "Panel9": (_b("Panel9"), 36.0, 28.7, 12.0, 3.0, 0.8, 27.2 / 9, ((9, -1, 2.4, 2.0, 2.4), (-10.8, 0.5, 1.6, 1.4, 1.6), (3, -3, 1.8, 1.7, 1.8))),
    "Panel9B": (_b("Panel9B"), 36.0, 28.7, 12.0, 3.0, 0.8, 27.2 / 9, ((-9, -1, 2.4, 2.2, 2.4), (10.8, 0.5, 1.6, 1.4, 1.6))),
    "Panel5": (_b("Panel5"), 40.0, 16.2, 12.0, 3.2, 0.8, 14.7 / 5, ((10, -1, 2.4, 2.0, 2.4), (-6, 1, 1.6, 1.3, 1.6))),
    "Panel5B": (_b("Panel5B"), 30.0, 16.2, 12.0, 3.0, 0.8, 14.7 / 5, ((-7, -1, 2.4, 2.0, 2.4),)),
    "Tower": (_b("Tower"), 18.0, 46.7, 16.0, 3.0, 0.8, 45.2 / 16, ((0, 0, 6.0, 2.5, 6.0), (4, 3, 0.25, 6.0, 0.25))),
    "East20": (_e("20_5_0"), 20.0, None, None, 2.5, 0.0, 3.3, ()),
    "East14": (_e("14_4_1"), 14.0, None, None, 2.33, 0.0, 3.3, ()),
    "East17": (_e("17_3_2"), 17.0, None, None, 2.43, 0.0, 3.3, ()),
    "East23": (_e("23_3_1"), 23.0, None, None, 2.55, 0.0, 3.3, ()),
}


def flat_materials(ob, mask):
    """Все материалы — самосвечение: цвет × затенение (AO) либо маска окон 1/0."""
    for m in ob.data.materials:
        nt = m.node_tree
        out = next(n for n in nt.nodes if n.type == "OUTPUT_MATERIAL")
        bs = next((n for n in nt.nodes if n.type == "BSDF_PRINCIPLED"), None)
        em = nt.nodes.get("FAR") or nt.nodes.new("ShaderNodeEmission")
        em.name = "FAR"
        for l in list(em.inputs[0].links):
            nt.links.remove(l)
        if mask:
            v = 1.0 if m.name[4:] in WINDOWS else 0.0
            em.inputs[0].default_value = (v, v, v, 1)
        else:
            ao = nt.nodes.new("ShaderNodeAmbientOcclusion")
            ao.inputs["Distance"].default_value = 1.6
            src = bs.inputs["Base Color"] if bs else None
            if src and src.is_linked:
                nt.links.new(src.links[0].from_socket, ao.inputs["Color"])
            else:
                ao.inputs["Color"].default_value = src.default_value if src else (.5, .5, .5, 1)
            nt.links.new(ao.outputs["Color"], em.inputs[0])
        nt.links.new(em.outputs[0], out.inputs[0])


def shoot(path, center, look, w, h):
    s = bpy.context.scene
    cam = s.camera
    cam.data.type = "ORTHO"
    pw, ph = max(4, round(w * PPM)), max(4, round(h * PPM))
    s.render.resolution_x, s.render.resolution_y = pw, ph
    cam.data.ortho_scale = max(w, h)
    cam.location = Vector(L.U(*center)) - Vector(L.U(*look)) * 60
    cam.rotation_euler = Vector(L.U(*look)).to_track_quat("-Z", "Y").to_euler()
    s.render.filepath = path
    bpy.ops.render.render(write_still=True)
    im = bpy.data.images.load(path)
    a = np.array(im.pixels[:], np.float32).reshape(im.size[1], im.size[0], im.channels)[::-1]
    bpy.data.images.remove(im)
    return a[..., :3]


def setup():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    s = bpy.context.scene
    s.render.engine = "CYCLES"
    s.cycles.samples = 24
    s.cycles.use_denoising = False
    s.view_settings.view_transform = "Standard"
    s.render.image_settings.file_format = "PNG"
    s.render.film_transparent = False
    s.world = bpy.data.worlds.new("w")
    s.world.use_nodes = True
    s.world.node_tree.nodes["Background"].inputs[0].default_value = (0, 0, 0, 1)
    c = bpy.data.objects.new("cam", bpy.data.cameras.new("cam"))
    c.data.clip_end = 500
    s.collection.objects.link(c)
    s.camera = c


def bake():
    """Возвращает {имя: (W, H, D, прямоугольник фасада, прямоугольник торца)}, прямоугольники — в пикселях атласа."""
    tmp = os.path.join(bpy.app.tempdir, "far.png")
    tiles, dims = [], {}
    T.PREVIEW = True
    for name, (mk, W, H, Dp, *_rest) in SRC.items():
        setup()
        col = L.reset_collection("far")
        ob = mk(col)
        vs = [Vector((-v.co.x, v.co.z, -v.co.y)) for v in ob.data.vertices]
        if H is None:                                               # восточные дома: по стенам, без куполков и башенок
            H = E_height(vs)
            Dp = E.DEPTH
        dims[name] = (W, H, Dp)
        shots = []
        for mask in (False, True):
            flat_materials(ob, mask)
            shots.append((shoot(tmp, (0, H / 2, 0), (0, 0, -1), W, H), shoot(tmp, (0, H / 2, 0), (-1, 0, 0), Dp, H)))
        for k, side in enumerate("FS"):
            tiles.append((name, side, np.concatenate([shots[0][k], shots[1][k][..., :1]], -1)))
        print("[far]", name, "%.1f x %.1f x %.1f" % (W, H, Dp), "окна %.2f" % shots[1][0][..., 0].mean())
    atlas = np.zeros((AH, AW, 4), np.float32)
    atlas[..., :3] = 0.45
    atlas[:32, :32, :3] = L_srgb("Concrete")                       # образец крыши
    atlas[:32, 32:64, :3] = L_srgb("ConcreteDark")
    rects, x, y, row = {}, 64, 0, 0
    for name, side, a in sorted(tiles, key=lambda t: -t[2].shape[0]):
        a = np.pad(a, ((PAD, PAD), (PAD, PAD), (0, 0)), "edge")
        h, w = a.shape[:2]
        if x + w > AW:
            x, y, row = 0, y + row, 0
        assert y + h <= AH, "атлас мал"
        atlas[y:y + h, x:x + w] = a
        rects[name, side] = (x + PAD, y + PAD, w - 2 * PAD, h - 2 * PAD)
        x, row = x + w, max(row, h)
    print("[far] атлас занят до строки", y + row, "из", AH)
    T.write_png(OUT_TEX, T._u8(atlas))
    return {n: (*dims[n], rects[n, "F"], rects[n, "S"]) for n in SRC}


def L_srgb(key):
    h = L.PALETTE[key][0].lstrip("#")
    return [int(h[i:i + 2], 16) / 255 for i in (0, 2, 4)]


def E_height(vs):
    """Верх стен восточного дома: самая высокая отметка, на которой ещё есть вершины у обоих краёв фасада."""
    w = max(v.x for v in vs)
    return max(v.y for v in vs if abs(v.x) > w * 0.93 and v.z > 0)


def mesh(name, W, H, Dp, rf, rs):
    """Коробка: фасад, два торца, тыл (фасад зеркально), крыша; надстройки одним цветом."""
    _mk, _w, _h, _d, bay, y0, fh, tops = SRC[name]
    me = bpy.data.meshes.new(f"SM_Far_{name}")
    bm = bmesh.new()
    ua, ub = bm.loops.layers.uv.new("UVMap"), bm.loops.layers.uv.new("Cell")
    cols = int(W / bay + 0.01)

    def quad(pts, uvs, cells, out):
        vs = [bm.verts.new(L.U(*p)) for p in pts]
        f = bm.faces.new(vs)
        data = list(zip(uvs, cells))
        for lp, (a, c) in zip(f.loops, data):
            lp[ua].uv, lp[ub].uv = a, c
        f.normal_update()
        if f.normal.dot(Vector(L.U(*out))) < 0:
            f.normal_flip()

    def uv(r, u, v):
        x, y, w, h = r
        return ((x + u * w) / AW, 1 - (y + (1 - v) * h) / AH)
    x, z = W / 2, Dp / 2
    cv = lambda y: (y - y0) / fh                                     # noqa: E731
    cu = lambda q: q / bay + cols / 2                                 # noqa: E731
    fq = [(0, 0), (1, 0), (1, 1), (0, 1)]
    quad([(x, 0, z), (-x, 0, z), (-x, H, z), (x, H, z)], [uv(rf, *q) for q in fq], [(cu(-x), cv(0)), (cu(x), cv(0)), (cu(x), cv(H)), (cu(-x), cv(H))], (0, 0, 1))
    quad([(-x, 0, -z), (x, 0, -z), (x, H, -z), (-x, H, -z)], [uv(rf, *q) for q in fq], [(40 + cu(-x), cv(0)), (40 + cu(x), cv(0)), (40 + cu(x), cv(H)), (40 + cu(-x), cv(H))], (0, 0, -1))
    for s in (1, -1):
        quad([(s * x, 0, -z), (s * x, 0, z), (s * x, H, z), (s * x, H, -z)], [uv(rs, *q) for q in fq], [(70 + s * 9 + (0 if q[0] == 0 else Dp / bay), cv(q[1] * H)) for q in fq], (s, 0, 0))
    sw = lambda k: [((16 + 32 * k) / AW, 1 - 16 / AH)] * 4             # noqa: E731
    z4 = [(0, 0)] * 4
    quad([(-x, H - .5, -z), (x, H - .5, -z), (x, H - .5, z), (-x, H - .5, z)], sw(1), z4, (0, 1, 0))
    for tx, tz, w, h, d in tops:
        a, b, c0, c1 = tx - w / 2, tx + w / 2, tz - d / 2, tz + d / 2
        yb, yt = H - 0.5, H + h
        for pts, out in (([(a, yb, c1), (b, yb, c1), (b, yt, c1), (a, yt, c1)], (0, 0, 1)), ([(a, yb, c0), (b, yb, c0), (b, yt, c0), (a, yt, c0)], (0, 0, -1)),
                         ([(b, yb, c0), (b, yb, c1), (b, yt, c1), (b, yt, c0)], (1, 0, 0)), ([(a, yb, c0), (a, yb, c1), (a, yt, c1), (a, yt, c0)], (-1, 0, 0)),
                         ([(a, yt, c0), (b, yt, c0), (b, yt, c1), (a, yt, c1)], (0, 1, 0))):
            quad(pts, sw(0), z4, out)
    bmesh.ops.triangulate(bm, faces=bm.faces[:])
    bm.to_mesh(me)
    bm.free()
    ob = bpy.data.objects.new(me.name, me)
    me.materials.append(bpy.data.materials.new("TEX_FarCity"))   # не палитра: palettize не трогает UV, Unity подставит M_TEX_FarCity
    return ob


def main():
    info = bake()
    T.PREVIEW = False
    for name, v in info.items():
        bpy.ops.wm.read_factory_settings(use_empty=True)
        col = L.reset_collection("far")
        ob = mesh(name, *v)
        col.objects.link(ob)
        L.export_fbx([ob], os.path.join(OUT_DIR, f"SM_Far_{name}.fbx"))
        print("[far] SM_Far_%s: %d тр." % (name, len(ob.data.polygons)))


if __name__ == "__main__":
    main()
