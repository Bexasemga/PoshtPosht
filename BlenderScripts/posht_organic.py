# -*- coding: utf-8 -*-
"""Живые формы без граней: мышцы-эллипсоиды и капсулы сливаются в одну гладкую кожу (воксельный ремеш + сглаживание + упрощение).
Используется для ишака и лошади (generate_transport). Координаты — Unity-метры построителя D, цвет граней — функция от места."""
import math

import bmesh
import bpy
from mathutils import Vector

import posht_lib as L


def skin(d, prims, key_fn, voxel=0.02, smooth=6, ratio=0.35):
    """prims: ('e', центр, (rx, ry, rz)[, наклон по X, °]) или ('c', p0, p1, r0, r1). key_fn(p, n) -> ключ палитры."""
    bm = bmesh.new()

    def commit(t):
        me = bpy.data.meshes.new("t"); t.to_mesh(me); bm.from_mesh(me); bpy.data.meshes.remove(me); t.free()

    def ball(c, r, pitch=0.0):
        t = bmesh.new()
        bmesh.ops.create_uvsphere(t, u_segments=20, v_segments=14, radius=1.0)
        ca, sa = math.cos(math.radians(pitch)), math.sin(math.radians(pitch))
        for v in t.verts:
            x, y, z = v.co.x * r[0], v.co.z * r[1], v.co.y * r[2]
            y, z = y * ca - z * sa, y * sa + z * ca
            v.co = L.U(*d.P((c[0] + x, c[1] + y, c[2] + z)))
        commit(t)

    for p in prims:
        if p[0] == "e":
            ball(p[1], p[2], p[3] if len(p) > 3 else 0.0)
        else:
            _, a, b, r0, r1 = p
            t = bmesh.new()
            L.bm_cyl(t, L.U(*d.P(a)), L.U(*d.P(b)), r0, 18, 0, radius1=r1, cap=True)
            commit(t)
            ball(a, (r0,) * 3)
            ball(b, (r1,) * 3)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    me = bpy.data.meshes.new("skin_src"); bm.to_mesh(me); bm.free()
    ob = bpy.data.objects.new("skin_src", me)
    bpy.context.scene.collection.objects.link(ob)
    m = ob.modifiers.new("r", "REMESH"); m.mode = "VOXEL"; m.voxel_size = voxel
    m = ob.modifiers.new("s", "SMOOTH"); m.factor = 0.5; m.iterations = smooth
    if ratio < 1.0:
        m = ob.modifiers.new("d", "DECIMATE"); m.ratio = ratio
    dg = bpy.context.evaluated_depsgraph_get()
    res = bpy.data.meshes.new_from_object(ob.evaluated_get(dg))
    o = d.P((0, 0, 0))
    vs = [d.bm.verts.new(v.co) for v in res.vertices]
    for p in res.polygons:
        c, n = p.center, p.normal
        key = key_fn(Vector((-c.x - o.x, c.z - o.y, -c.y - o.z)), Vector((-n.x, n.z, -n.y)))
        try:
            f = d.bm.faces.new([vs[i] for i in p.vertices])
        except ValueError:
            continue
        f.material_index = d.k(key)
        f.smooth = True
    bpy.data.objects.remove(ob); bpy.data.meshes.remove(me); bpy.data.meshes.remove(res)


def tuft(d, base, tip, r, key, n=5, spread=0.03, segs=5):
    """Прядь волос: несколько заострённых локонов веером."""
    b, t = Vector(base), Vector(tip)
    for i in range(n):
        o = Vector((d.r.uniform(-1, 1), d.r.uniform(-0.6, 0.6), d.r.uniform(-1, 1))) * spread
        m = (b + t) / 2 + o * 0.8
        d.tb(b + o * 0.25, m, r, segs, key, r1=r * 0.85, cap=False)
        d.tb(m, t + o, r * 0.85, segs, key, r1=0.003)


def ear(d, base, tip, w, key, inner, out):
    """Ухо-лист: свёрнутое, с тёмной изнанкой. out — куда раскрыто (вектор)."""
    b, t, o = Vector(base), Vector(tip), Vector(out).normalized()
    ax = (t - b)
    side = ax.cross(o).normalized()
    prof = [(0.0, 0.45), (0.18, 0.85), (0.42, 1.0), (0.68, 0.72), (0.88, 0.34), (1.0, 0.02)]
    rows = []
    for u, k in prof:
        c = b + ax * u
        h = w * k
        rows.append([c - side * h + o * h * 0.55, c - side * h * 0.62 - o * h * 0.25, c - o * h * 0.5, c + side * h * 0.62 - o * h * 0.25, c + side * h + o * h * 0.55])
    mk, mi = d.k(key), d.k(inner)
    for r0, r1 in zip(rows, rows[1:]):
        for i in range(4):
            q = [r0[i], r0[i + 1], r1[i + 1], r1[i]]
            nn = -o + side * ((i - 1.5) * 0.7)
            d.face(q, mk, out=nn)
            d.face([p + o * 0.004 for p in q], mi, out=-nn)


def eye(d, c, r, s, iris="IrisBrown"):
    """Глаз: тёмное яблоко с радужкой, бликом и верхним веком. s — сторона."""
    x, y, z = c
    d.sp((x, y, z), r, "EyeDark", segs=10, rings=7)
    d.sp((x + s * r * 0.35, y, z + r * 0.12), r * 0.8, iris, segs=9, rings=6)
    d.sp((x + s * r * 0.72, y, z + r * 0.2), r * 0.52, "EyeDark", segs=8, rings=5)
    d.sp((x + s * r * 0.98, y + r * 0.42, z + r * 0.4), r * 0.2, "EyeWhite", segs=6, rings=4)
