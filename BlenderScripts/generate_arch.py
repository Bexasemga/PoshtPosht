"""Общий шаг «палитровые грани -> текстурные» (этап 6): палатки, зал/галерея Чорсу, модули фасадов.

Билдеры по-прежнему пишут грани ключами палитры (MB.face/box/cyl). Перед finish() правила `rules`
(ключ палитры -> Spec) переносят нужные грани в TB (текстурные TEX_<группа>) с плоской проекцией по оси нормали:
метры мира / тайл. Остальное остаётся палитрой. Раньше эта логика жила внутри Stall (generate_market).
"""
import random

import bmesh
import bpy
from mathutils import Vector

from posht_tex import TB, enc, slice_of


class Spec:
    """Куда уходит грань: группа/слой текстуры, тайл в метрах (u, v), как ложится узор.

    long_u  — u вдоль длинной стороны грани (волокна дерева, плетение);
    centered — узор по центру грани (медальон сюзане на подзоре стола);
    wind    — функция точки Unity -> 0..1 (качание ткани ветром); None — не качается (в помещении);
    jitter  — случайный сдвиг узора на каждой грани (доски, ткань: соседи разные). False — общая мировая сетка
              у всех граней одной плоскости: плитка, мрамор, майолика на полу из клиньев 5–10° без швов узора."""

    __slots__ = ("group", "layer", "tile", "long_u", "centered", "wind", "jitter", "mat")

    def __init__(self, group, layer, tile, long_u=False, centered=False, wind=None, jitter=True, mat=None):
        self.group, self.layer, self.tile = group, layer, tile
        self.mat = mat or group      # материал группы или её тонированный вариант (posht_tex.VARIANTS)
        self.long_u, self.centered, self.wind, self.jitter = long_u, centered, wind, jitter


def face_uvs(pts, nrm, spec):
    """UV грани (формат enc) по плоской проекции вдоль доминирующей оси нормали; метры / тайл.
    Оси — как у точек: для Unity-координат вертикаль Y, для Blender (персонажи) — Z; из двух оставшихся осей
    u — первая по номеру, v — вторая (в Blender получается v = вертикаль, полосы ткани вертикальны)."""
    kx = max(range(3), key=lambda i: abs(nrm[i]))
    pa_, pb_ = [i for i in range(3) if i != kx]
    c = sum(pts, Vector()) / len(pts)
    rs = random.Random("%.2f,%.2f,%.2f" % (c.x, c.y, c.z))  # детерминированный сдвиг узора на грани
    off = (rs.random(), rs.random()) if spec.jitter else (0.0, 0.0)
    if spec.long_u:
        ext = [max(p[i] for p in pts) - min(p[i] for p in pts) for i in (pa_, pb_)]
        if ext[1] > ext[0]:
            pa_, pb_ = pb_, pa_
    sl = slice_of(spec.group, spec.layer)
    tile = spec.tile
    uvs = []
    for p in pts:
        if spec.centered:
            u, v = (p[pa_] - c[pa_]) / tile[0] + 0.5, (p[pb_] - c[pb_]) / tile[1] + 0.5
        else:
            u, v = p[pa_] / tile[0] + off[0], p[pb_] / tile[1] + off[1]
        uvs.append(enc(u, v, sl, spec.wind(p) if spec.wind else 0.0))
    return uvs


def project_face(tb, pts, nrm, spec):
    """Грань (точки Unity, нормаль Unity) -> TB: плоская проекция по доминирующей оси нормали."""
    tb.face(pts, "TEX_" + spec.mat, face_uvs(pts, nrm, spec), out=nrm)


def texture_in_place(ob, rules, group="Wood"):
    """Текстура прямо в меше (для рига и скиннинга: части, pivot'ы и веса остаются как были).
    rules: ключ палитры -> Spec; грани слота PAL_<ключ> получают UV (face_uvs) и уходят в слот TEX_<группа>.
    Вызывать до переноса pivot'а, пока вершины ещё в локальных координатах построителя."""
    me = ob.data
    names = [m.name if m else "" for m in me.materials]
    hit = {i: rules[n[4:]] for i, n in enumerate(names) if n.startswith("PAL_") and n[4:] in rules}
    if not hit:
        return 0
    import posht_tex as T
    tm = T.material_for("TEX_" + group)
    if tm.name in names:
        ti = names.index(tm.name)
    else:
        me.materials.append(tm)
        ti = len(me.materials) - 1
    uv = me.uv_layers.get("UVMap") or me.uv_layers.new(name="UVMap")
    n = 0
    for p in me.polygons:
        sp = hit.get(p.material_index)
        if sp is None:
            continue
        uvs = face_uvs([me.vertices[v].co.copy() for v in p.vertices], p.normal, sp)
        for li, t in zip(p.loop_indices, uvs):
            uv.data[li].uv = t
        p.material_index = ti
        n += 1
    return n


def convert_faces(mb, keys, tb, rules):
    """Грани палитрового накопителя mb, чей ключ есть в rules, -> tb (и удалить из mb). Возвращает число граней."""
    bm = mb.bm
    bm.faces.ensure_lookup_table()
    dead = []
    for f in bm.faces:
        spec = rules.get(keys[f.material_index])
        if spec is None:
            continue
        pts = [Vector((-v.co.x, v.co.z, -v.co.y)) for v in f.verts]  # Blender -> Unity
        nrm = Vector((-f.normal.x, f.normal.z, -f.normal.y))
        project_face(tb, pts, nrm, spec)
        dead.append(f)
    if dead:
        bmesh.ops.delete(bm, geom=dead, context="FACES")
    return len(dead)


# ---------------------------------------------------------------- резной ганч (слой Arch/GanchCarve): развёртка по кругу и по поясу
def carve_quad(mb, pts, uvs, out, layer="GanchCarve"):
    """Грань со своими UV (0..1 слоя): кладётся в текстурную часть меша при finish_textured."""
    if not hasattr(mb, "tex_faces"):
        mb.tex_faces = []
    sl = slice_of("Arch", layer)
    mb.tex_faces.append(([Vector(p) for p in pts], "TEX_Arch", [enc(u, v, sl) for u, v in uvs], Vector(out)))


def carve_cyl(mb, base, r0, h, segs, r1=None, wraps=1):
    """Столб в гирихе: 4 звезды на каждый из wraps оборотов полосы v 0.5..1, высота — вдоль u. segs кратно wraps."""
    import math
    r1 = r0 if r1 is None else r1
    b = Vector(base)
    cell = 2 * math.pi * (r0 + r1) / 2 / (4 * wraps)
    top = max(1, round(h / cell)) / 8.0                          # целое число звёзд по высоте
    per = segs // wraps
    for i in range(segs):
        a0, a1 = 2 * math.pi * i / segs, 2 * math.pi * (i + 1) / segs
        v0 = 0.5 + 0.5 * (i % per) / per
        v1 = v0 + 0.5 / per
        P = lambda a, r, y: b + Vector((math.sin(a) * r, y, math.cos(a) * r))   # noqa: E731
        am = (a0 + a1) / 2
        carve_quad(mb, [P(a0, r0, 0), P(a1, r0, 0), P(a1, r1, h), P(a0, r1, h)], [(0, v0), (0, v1), (top, v1), (top, v0)],
                   (math.sin(am), 0, math.cos(am)))


def carve_frieze(mb, p0, p1, y0, y1, u0, u1, out, stars=False):
    """Пояс от p0 до p1 (точки на высоте 0): арочки с пальметтами (u: 0.25 на арочку) или ряд звёзд (stars: 0.125 на звезду)."""
    up = Vector((0, 1, 0))
    va, vb = (0.5, 0.625) if stars else (0.003, 0.497)
    carve_quad(mb, [p0 + up * y0, p1 + up * y0, p1 + up * y1, p0 + up * y1], [(u0, va), (u1, va), (u1, vb), (u0, vb)], out)


def join(objs, name):
    """Слить меши в один (статика: меньше draw calls). Копии данных — чтобы общие меши не склеивались."""
    meshes = [o for o in objs if o.type == "MESH"]
    for o in meshes:
        o.data = o.data.copy()
    with bpy.context.temp_override(active_object=meshes[0], object=meshes[0], selected_objects=meshes,
                                   selected_editable_objects=meshes):
        bpy.ops.object.join()
    ob = meshes[0]
    ob.name = name
    ob.data.name = name
    return ob


def finish_textured(mb, name, col, keys, rules, tex=True, fallback=None, smooth_angle=60):
    """mb.finish(...) с текстурным шагом. tex=False (дальние LOD) — чистая палитра; ключи с «~» -> fallback[ключ]/Cream."""
    tb = TB()
    if tex and rules:
        convert_faces(mb, keys, tb, rules)
    for pts, key, uvs, out in getattr(mb, "tex_faces", ()):       # грани со своей развёрткой (резьба по кругу и по фризу)
        tb.face(pts, key, uvs, out=out)
    fb = fallback or {}
    keys = [fb.get(k, "Cream") if k.startswith("~") else k for k in keys]
    body = mb.finish(name, col, keys)
    if not tb.faces:
        return body
    return join([body, tb.finish(name + "_tex", col, smooth_angle=smooth_angle)], name)
