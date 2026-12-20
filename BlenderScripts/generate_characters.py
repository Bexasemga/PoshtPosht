"""Персонажи (Этап 1: тестовый герой). Blender -b -P generate_characters.py

Стиль — угловатый low-poly (скошенные блоки), рост 1.75 м (= капсула игрока), лицом к Blender -Y (= Unity +Z).
Скелет с именами костей в стиле Mixamo (Hips, Spine, LeftArm, ...) — Unity Humanoid распознаёт их автоматически,
значит потом подойдут и свои, и сторонние (CC0) анимации. Скиннинг жёсткий: каждая деталь целиком на одной кости
(для блочного стиля это естественно; суставы прикрыты перекрытием деталей).

Внешность задаёт CharacterSpec — из него же на Этапе 4 соберём систему вариаций.
"""
import math
import os
import sys
from dataclasses import dataclass

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import bmesh  # noqa: E402
import bpy  # noqa: E402
from mathutils import Matrix, Vector  # noqa: E402

import generate_arch as AR  # noqa: E402
import posht_lib as L  # noqa: E402
import posht_tex as T  # noqa: E402

# --- текстуры одежды (этап 6, люди): слои Cloth 8..15 по РОЛИ вещи, а не по цвету (ClothWhite бывает и рубашкой, и пакетом)
ADRAS = {"AdrasPink": "AdrasPink", "AdrasPurple": "AdrasPurple", "ClothRed": "AdrasRed", "MarketBlue": "AdrasBlue",
         "ClothGreen": "AdrasGreen"}                                      # цвет чапана/платья -> слой адраса
SHIRT_TEX = {"ClothWhite": "CottonWhite", "ShirtCream": "CottonWhite", "Cream": "CottonWhite"}
PANTS_TEX = {"Denim": "Denim"}
WEAR_TILE = {"AdrasPink": (0.35, 0.35), "AdrasPurple": (0.35, 0.35), "AdrasRed": (0.35, 0.35), "AdrasBlue": (0.35, 0.35),
             "AdrasGreen": (0.35, 0.35), "Doppi": (0.3, 0.3), "Denim": (0.3, 0.3), "CottonWhite": (0.3, 0.3)}


@dataclass
class CharacterSpec:
    name: str = "Hero"
    height: float = 1.75
    skin: str = "Skin"
    shirt: str = "ShirtCream"
    vest: str = "VestBrown"      # None — без жилета
    pants: str = "Denim"
    shoes: str = "ShoeDark"
    hair: str = "Hair"
    hat: str = "cap"             # cap | doppi | none
    hat_color: str = "CapGrey"
    mustache: bool = False
    belly: float = 0.0           # 0..1
    rolled_sleeves: bool = True
    # --- этап 4: вариации (бриф, раздел 7)
    female: bool = False         # уже плечи, шире бёдра, платье (kuylak) до колена поверх штанов-лозим
    dress: str = None            # цвет платья (female)
    dress_trim: str = "Gold"     # кайма платья
    hair_style: str = "short"    # short | bald | long
    beard: str = None            # цвет бороды
    glasses: bool = False
    scarf: str = None            # платок-румол (цвет)
    chapan: str = None           # халат-чапан (цвет) + пояс-белбог
    sash: str = "Gold"
    apron: str = None            # фартук продавца (цвет)
    backpack: str = None         # рюкзак (цвет)
    camera: bool = False         # фотоаппарат на шее (турист)
    build: float = 1.0           # ширина торса (носильщик крепче)
    bag: str = None              # покупки в правой руке: avoska (сетка с овощами) | plastic (пакет) | basket (корзинка с зеленью)


# --- суставы (м, для роста 1.75; масштабируются по height). Blender: X — вправо от зрителя, -Y — вперёд, Z — вверх
J = {
    # стилизация: крупная голова (~1/6 роста), короткая шея, плотный торс, ноги чуть короче реальных
    "Hips": (0, 0, 0.92), "Spine": (0, 0, 1.02), "Spine1": (0, 0, 1.20), "Neck": (0, 0, 1.40), "Head": (0, 0, 1.47),
    "HeadTop": (0, 0, 1.75),
    "Shoulder": (0.09, 0, 1.37), "Arm": (0.225, 0, 1.37), "ForeArm": (0.25, 0.0, 1.12), "Hand": (0.262, -0.01, 0.90),
    "HandEnd": (0.268, -0.02, 0.80),
    "UpLeg": (0.1, 0, 0.89), "Leg": (0.1, -0.01, 0.49), "Foot": (0.1, 0.02, 0.09), "Toe": (0.1, -0.1, 0.03),
    "ToeEnd": (0.1, -0.17, 0.03),
}


def bm_prism(bm, p0, p1, w0, d0, w1, d1, mi, bevel=0.0, twist=0.0):
    """Скошенный брусок от p0 к p1: сечение (w0×d0) у p0 и (w1×d1) у p1. Ширина — по X, глубина — по Y."""
    p0, p1 = Vector(p0), Vector(p1)
    t = bmesh.new()
    ln = (p1 - p0).length
    vs = []
    for z, w, d in ((0.0, w0, d0), (ln, w1, d1)):
        for (sx, sy) in ((-1, -1), (1, -1), (1, 1), (-1, 1)):
            vs.append(t.verts.new((sx * w / 2, sy * d / 2, z)))
    for q in ((0, 3, 2, 1), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)):
        t.faces.new([vs[i] for i in q])
    if bevel > 0:
        bmesh.ops.bevel(t, geom=list(t.edges), offset=bevel, segments=1, affect="EDGES", profile=0.5)
    if twist:
        bmesh.ops.rotate(t, cent=Vector((0, 0, 0)), matrix=Matrix.Rotation(twist, 3, "Z"), verts=t.verts)
    d = (p1 - p0).normalized()
    # выравниваем локальный +Z по отрезку, сохраняя «перед» (-Y) максимально неизменным
    q = Vector((0, 0, 1)).rotation_difference(d)
    bmesh.ops.rotate(t, cent=Vector((0, 0, 0)), matrix=q.to_matrix(), verts=t.verts)
    bmesh.ops.translate(t, vec=p0, verts=t.verts)
    L._commit(bm, t, mi)


class PartBuilder:
    """Собирает детали по костям: bone -> bmesh. В конце — один меш с группами вершин."""

    def __init__(self, spec):
        self.spec = spec
        self.keys = []
        self.parts = {}
        self.tex = {}      # имя «~слой:цвет» -> слой Cloth (грань получит UV и материал TEX_Cloth, веса костей не трогаем)

    def m(self, key):
        if key not in self.keys:
            self.keys.append(key)
        return self.keys.index(key)

    def t(self, key, layer):
        """Цвет key, но с текстурой слоя layer группы Cloth (layer None — просто палитра)."""
        if layer is None:
            return self.m(key)
        name = f"~{layer}:{key}"
        if name not in self.keys:
            self.keys.append(name)
            self.tex[name] = layer
        return self.keys.index(name)

    def bm(self, bone):
        if bone not in self.parts:
            self.parts[bone] = bmesh.new()
        return self.parts[bone]

    def build_object(self, col, name):
        me = bpy.data.meshes.new(name)
        big = bmesh.new()
        dl = big.verts.layers.deform.verify()
        bones = list(self.parts.keys())
        for bi, bone in enumerate(bones):
            t = self.parts[bone]
            tmp = bpy.data.meshes.new("__part")
            t.to_mesh(tmp)
            t.free()
            before = len(big.verts)
            big.from_mesh(tmp)
            big.verts.ensure_lookup_table()
            dl = big.verts.layers.deform.verify()
            for v in big.verts[before:]:
                v[dl][bi] = 1.0
            bpy.data.meshes.remove(tmp)
        big.to_mesh(me)
        big.free()
        for k in self.keys:
            me.materials.append(T.material_for("TEX_Cloth") if k in self.tex else L.mat(k))
        ob = bpy.data.objects.new(name, me)
        col.objects.link(ob)
        for bone in bones:
            ob.vertex_groups.new(name=bone)
        L.recalc_normals(ob)
        if self.tex:  # UV прямо в меше: вершины и группы весов остаются как есть (в отличие от переноса граней в TB)
            uv = me.uv_layers.new(name="UVMap")
            specs = {i: AR.Spec("Cloth", self.tex[k], WEAR_TILE[self.tex[k]], jitter=False)
                     for i, k in enumerate(self.keys) if k in self.tex}
            for p in me.polygons:
                sp = specs.get(p.material_index)
                if sp is None:
                    continue
                uvs = AR.face_uvs([me.vertices[v].co.copy() for v in p.vertices], p.normal, sp)
                for li, t in zip(p.loop_indices, uvs):
                    uv.data[li].uv = t
        L.shade(ob)
        return ob


def _j(name, side=1, s=1.0):
    x, y, z = J[name]
    return Vector((x * side, y, z)) * s


def build_armature(col, spec, s):
    arm = bpy.data.armatures.new(spec.name + "_Rig")
    rig = bpy.data.objects.new(spec.name + "_Rig", arm)
    col.objects.link(rig)
    bpy.context.view_layer.objects.active = rig
    bpy.ops.object.mode_set(mode="EDIT")
    eb = arm.edit_bones

    def bone(name, head, tail, parent=None):
        b = eb.new(name)
        b.head, b.tail = head, tail
        if parent:
            b.parent = eb[parent]
            b.use_connect = False
        return b

    bone("Hips", _j("Hips", s=s), _j("Spine", s=s))
    bone("Spine", _j("Spine", s=s), _j("Spine1", s=s), "Hips")
    bone("Spine1", _j("Spine1", s=s), _j("Neck", s=s), "Spine")
    bone("Neck", _j("Neck", s=s), _j("Head", s=s), "Spine1")
    bone("Head", _j("Head", s=s), _j("HeadTop", s=s), "Neck")
    for side, P in ((1, "Left"), (-1, "Right")):
        # Left — левая рука персонажа. Персонаж смотрит в -Y, значит его левая сторона — +X
        bone(P + "Shoulder", _j("Shoulder", side, s), _j("Arm", side, s), "Spine1")
        bone(P + "Arm", _j("Arm", side, s), _j("ForeArm", side, s), P + "Shoulder")
        bone(P + "ForeArm", _j("ForeArm", side, s), _j("Hand", side, s), P + "Arm")
        bone(P + "Hand", _j("Hand", side, s), _j("HandEnd", side, s), P + "ForeArm")
        bone(P + "UpLeg", _j("UpLeg", side, s), _j("Leg", side, s), "Hips")
        bone(P + "Leg", _j("Leg", side, s), _j("Foot", side, s), P + "UpLeg")
        bone(P + "Foot", _j("Foot", side, s), _j("Toe", side, s), P + "Leg")
        bone(P + "ToeBase", _j("Toe", side, s), _j("ToeEnd", side, s), P + "Foot")
    # единый «ролл»: ось Z кости смотрит вперёд (-Y) — предсказуемые повороты в позах
    for b in eb:
        b.align_roll(Vector((0, -1, 0)) if abs(b.vector.normalized().y) < 0.9 else Vector((0, 0, 1)))
    bpy.ops.object.mode_set(mode="OBJECT")
    return rig


def build_body(spec, pb: PartBuilder, s):
    """Геометрия тела по костям."""
    sk, sh, pa, shoe = pb.m(spec.skin), pb.t(spec.shirt, SHIRT_TEX.get(spec.shirt)), pb.t(spec.pants, PANTS_TEX.get(spec.pants)), pb.m(spec.shoes)
    hair, eye, skd = pb.m(spec.hair), pb.m("EyeDark"), pb.m("SkinShadow")
    bel = spec.belly * 0.05
    V = lambda x, y, z: Vector((x, y, z)) * s  # noqa: E731

    # --- таз и торс
    bm_prism(pb.bm("Hips"), V(0, 0, 0.83), V(0, 0, 1.03), 0.36, 0.22 + bel, 0.35, 0.22 + bel, pa, 0.015)
    bm_prism(pb.bm("Hips"), V(0, 0, 0.97), V(0, 0, 1.02), 0.365, 0.225 + bel, 0.365, 0.225 + bel, pb.m("WoodDark"), 0.005)  # ремень
    bw = spec.build
    top_w = (0.39 if spec.female else 0.44) * bw
    if spec.chapan:
        sh = pb.t(spec.chapan, ADRAS.get(spec.chapan))
    elif spec.female and spec.dress:
        sh = pb.t(spec.dress, ADRAS.get(spec.dress))
    bm_prism(pb.bm("Spine"), V(0, 0, 1.01), V(0, 0, 1.22), 0.35 * bw, 0.22 + bel * 1.4, 0.37 * bw if spec.female else 0.39 * bw, 0.23 + bel, sh, 0.02)
    bm_prism(pb.bm("Spine1"), V(0, 0, 1.2), V(0, 0, 1.43), 0.41 * bw if not spec.female else 0.38, 0.23 + bel * 0.5 + (0.02 if spec.female else 0), top_w, 0.22, sh, 0.03)
    if spec.vest:
        ve = pb.m(spec.vest)
        # жилет: две полы (каждая обёрнута вокруг бока), спереди — щель с рубашкой
        for side in (-1, 1):
            bm_prism(pb.bm("Spine"), V(side * 0.1, 0.0, 0.97), V(side * 0.107, 0.0, 1.23), 0.16, 0.236 + bel * 1.4, 0.185, 0.243 + bel, ve, 0.012)
            bm_prism(pb.bm("Spine1"), V(side * 0.12, 0.0, 1.21), V(side * 0.135, 0.004, 1.42), 0.175, 0.243 + bel * 0.5, 0.165, 0.232, ve, 0.012)
    # --- платье / чапан: юбка-полы от пояса до колена на кости Hips (ноги ниже — штаны)
    if (spec.female and spec.dress) or spec.chapan:
        col_ = pb.t(spec.chapan or spec.dress, ADRAS.get(spec.chapan or spec.dress))
        bot = 0.40 if spec.chapan else 0.47
        bm_prism(pb.bm("Hips"), V(0, 0, 1.04), V(0, 0, bot), 0.38 + bel * 0.4, 0.25 + bel, 0.5, 0.33, col_, 0.02)
        bm_prism(pb.bm("Hips"), V(0, 0, bot + 0.07), V(0, 0, bot - 0.005), 0.505, 0.335, 0.51, 0.34,
                 pb.m(spec.dress_trim if not spec.chapan else spec.sash), 0.005)  # кайма
        if spec.chapan:
            bm_prism(pb.bm("Spine"), V(0, 0, 1.0), V(0, 0, 1.08), 0.37 + bel * 0.3, 0.25 + bel * 1.4, 0.37 + bel * 0.3, 0.25 + bel * 1.3,
                     pb.m(spec.sash), 0.008)  # пояс-белбог
            bm_prism(pb.bm("Spine1"), V(0, -0.115, 1.2), V(0, -0.118, 1.42), 0.06, 0.012, 0.05, 0.012, pb.m(spec.sash), 0.002)  # борт
    if spec.apron:
        ap = pb.m(spec.apron)
        bm_prism(pb.bm("Spine1"), V(0, -0.118 - bel * 0.015, 1.18), V(0, -0.116, 1.36), 0.26, 0.012, 0.22, 0.012, ap, 0.003)
        bm_prism(pb.bm("Hips"), V(0, -0.125 - bel * 0.03, 1.02), V(0, -0.13 - bel * 0.03, 0.58), 0.34, 0.014, 0.36, 0.014, ap, 0.003)
    if spec.backpack:
        bp = pb.m(spec.backpack)
        L.bm_box(pb.bm("Spine1"), V(0, 0.175, 1.22), Vector((0.3, 0.13, 0.36)) * s, bp, bevel=0.02)
        L.bm_box(pb.bm("Spine1"), V(0, 0.245, 1.17), Vector((0.22, 0.04, 0.16)) * s, bp, bevel=0.01)
        for side in (-1, 1):
            bm_prism(pb.bm("Spine1"), V(side * 0.1, -0.118, 1.42), V(side * 0.11, -0.118, 1.2), 0.04, 0.01, 0.04, 0.01, pb.m("Rubber"), 0.0)
    if spec.camera:
        L.bm_box(pb.bm("Spine1"), V(0.04, -0.14, 1.24), Vector((0.11, 0.05, 0.07)) * s, pb.m("Rubber"), bevel=0.008)
        L.bm_box(pb.bm("Spine1"), V(0.04, -0.17, 1.24), Vector((0.04, 0.03, 0.04)) * s, pb.m("Metal"))
    # шея и голова
    bm_prism(pb.bm("Neck"), V(0, 0.005, 1.39), V(0, 0.005, 1.49), 0.13, 0.13, 0.12, 0.12, sk, 0.01)
    H = pb.bm("Head")
    bm_prism(H, V(0, 0, 1.465), V(0, 0, 1.745), 0.25, 0.25, 0.245, 0.245, sk, 0.035)
    bm_prism(H, V(0, -0.122, 1.545), V(0, -0.155, 1.6), 0.045, 0.04, 0.04, 0.035, skd, 0.008)  # нос
    for side in (-1, 1):
        L.bm_box(H, V(side * 0.058, -0.125, 1.618), Vector((0.036, 0.012, 0.034)) * s, eye)        # глаза
        L.bm_box(H, V(side * 0.058, -0.127, 1.662), Vector((0.064, 0.014, 0.018)) * s, hair)       # брови
        L.bm_box(H, V(side * 0.128, 0.0, 1.6), Vector((0.022, 0.055, 0.065)) * s, skd)             # уши
    L.bm_box(H, V(0, -0.125, 1.512), Vector((0.06, 0.01, 0.012)) * s, skd)                         # рот
    if spec.mustache:
        L.bm_box(H, V(0, -0.13, 1.535), Vector((0.12, 0.022, 0.03)) * s, hair, bevel=0.004)
    if spec.hair_style != "bald":
        L.bm_box(H, V(0, 0.025, 1.705), Vector((0.26, 0.215, 0.08)) * s, hair, bevel=0.012)              # волосы
    L.bm_box(H, V(0, 0.11, 1.62), Vector((0.25, 0.045, 0.15)) * s, hair, bevel=0.012)               # затылок
    for side in (-1, 1):
        L.bm_box(H, V(side * 0.127, -0.02, 1.665), Vector((0.012, 0.09, 0.07)) * s, hair)             # виски
    if spec.hair_style == "long":
        L.bm_box(H, V(0, 0.105, 1.5), Vector((0.24, 0.05, 0.2)) * s, hair, bevel=0.012)               # длинные до плеч
        for side in (-1, 1):
            L.bm_box(H, V(side * 0.13, 0.02, 1.56), Vector((0.02, 0.12, 0.2)) * s, hair)
    if spec.beard:
        bd = pb.m(spec.beard)
        L.bm_box(H, V(0, -0.105, 1.485), Vector((0.2, 0.08, 0.1)) * s, bd, bevel=0.015)
        L.bm_box(H, V(0, -0.13, 1.535), Vector((0.13, 0.025, 0.03)) * s, bd, bevel=0.005)          # усы в цвет бороды
        for side in (-1, 1):
            L.bm_box(H, V(side * 0.11, -0.06, 1.53), Vector((0.03, 0.08, 0.1)) * s, bd)
    if spec.glasses:
        gl = pb.m("EyeDark")
        for side in (-1, 1):
            L.bm_box(H, V(side * 0.058, -0.138, 1.618), Vector((0.062, 0.008, 0.05)) * s, gl)
            L.bm_box(H, V(side * 0.058, -0.143, 1.618), Vector((0.044, 0.004, 0.032)) * s, pb.m("Cream"))  # блик стекла
        L.bm_box(H, V(0, -0.138, 1.625), Vector((0.06, 0.008, 0.01)) * s, gl)
    if spec.scarf:
        sc = pb.m(spec.scarf)
        bm_prism(H, V(0, 0.02, 1.55), V(0, 0.015, 1.78), 0.285, 0.285, 0.27, 0.27, sc, 0.03)
        bm_prism(H, V(0, 0.1, 1.6), V(0, 0.12, 1.4), 0.27, 0.08, 0.3, 0.06, sc, 0.015)               # конец платка на спине
    if spec.hat == "cap":
        hc = pb.m(spec.hat_color)
        bm_prism(H, V(0, 0.01, 1.715), V(0, 0.0, 1.80), 0.275, 0.285, 0.26, 0.265, hc, 0.025)          # тулья
        bm_prism(H, V(0, -0.16, 1.715), V(0, -0.165, 1.735), 0.24, 0.12, 0.22, 0.1, hc, 0.006)          # козырёк
    elif spec.hat == "doppi":
        hc = pb.t(spec.hat_color, "Doppi")  # узор «бадом» — теперь в текстуре (белые коробочки-«перцы» убраны)
        bm_prism(H, V(0, 0.01, 1.7), V(0, 0.01, 1.8), 0.265, 0.265, 0.22, 0.22, hc, 0.012)
    elif spec.hat == "panama":
        hc = pb.m(spec.hat_color)
        bm_prism(H, V(0, 0.01, 1.71), V(0, 0.01, 1.73), 0.42, 0.42, 0.42, 0.42, hc, 0.01)
        bm_prism(H, V(0, 0.01, 1.72), V(0, 0.01, 1.82), 0.27, 0.27, 0.24, 0.24, hc, 0.02)
        bm_prism(H, V(0, 0.01, 1.73), V(0, 0.01, 1.76), 0.275, 0.275, 0.275, 0.275, pb.m("ClothBlue"), 0.004)

    # --- руки
    for side, P in ((1, "Left"), (-1, "Right")):
        A, F, Hn = _j("Arm", side, s), _j("ForeArm", side, s), _j("Hand", side, s)
        sh_c = A + Vector((side * -0.03, 0, 0.01)) * s
        aw = 0.15 if spec.chapan else 0.13
        bm_prism(pb.bm(P + "Arm"), sh_c, F + Vector((0, 0, -0.02)) * s, aw, aw, aw - 0.025, aw - 0.025, sh, 0.018)
        if spec.rolled_sleeves:
            bm_prism(pb.bm(P + "ForeArm"), F, F + (Hn - F) * 0.25, 0.115, 0.115, 0.11, 0.11, sh, 0.012)  # закатанный рукав
            bm_prism(pb.bm(P + "ForeArm"), F + (Hn - F) * 0.2, Hn, 0.085, 0.085, 0.075, 0.075, sk, 0.01)
        else:
            bm_prism(pb.bm(P + "ForeArm"), F, Hn, 0.09, 0.09, 0.08, 0.08, sh, 0.012)
        he = _j("HandEnd", side, s)
        bm_prism(pb.bm(P + "Hand"), Hn, he, 0.09, 0.06, 0.085, 0.055, sk, 0.014)

    # --- покупки в правой руке (висят от кисти: ручки → тело сумки ниже кисти, снаружи от бедра)
    if spec.bag:
        side, P = -1, "Right"
        he = _j("HandEnd", side, s)
        hb = pb.bm(P + "Hand")
        x = he.x + side * 0.02 * s
        top, bot = he.z - 0.07 * s, he.z - 0.36 * s
        if spec.bag == "plastic":
            bag_c = pb.m("ClothWhite")
            for dy in (-0.05, 0.05):  # ручки-петли
                bm_prism(hb, Vector((x, he.y + dy * s, he.z + 0.01 * s)), Vector((x, he.y + dy * s, top)), 0.018, 0.018, 0.018, 0.018, bag_c, 0.004)
            bm_prism(hb, Vector((x, he.y, top)), Vector((x, he.y, bot)), 0.07, 0.2, 0.12, 0.26, bag_c, 0.03)          # раздутый низ
            L.bm_box(hb, Vector((side * 0.035 * s + x, he.y, (top + bot) / 2)), Vector((0.006, 0.09, 0.08)) * s, pb.m("ClothBlue"), bevel=0.002)  # надпись-полоса
            L.bm_box(hb, Vector((x, he.y - 0.03 * s, top + 0.02 * s)), Vector((0.06, 0.06, 0.07)) * s, pb.m("NonCrust"), bevel=0.02)  # лепёшка торчит
        elif spec.bag == "avoska":
            net = pb.m("MelonNet")
            bm_prism(hb, Vector((x, he.y, he.z + 0.01 * s)), Vector((x, he.y, top)), 0.02, 0.09, 0.02, 0.09, net, 0.004)
            bm_prism(hb, Vector((x, he.y, top)), Vector((x, he.y, bot)), 0.1, 0.18, 0.13, 0.2, net, 0.03)              # сетка
            for (dy, dz, col) in ((-0.05, 0.08, "Tomato"), (0.05, 0.1, "Tomato"), (0.0, 0.2, "Cucumber"), (-0.04, 0.22, "Carrot"), (0.05, 0.2, "AppleGreen")):
                L.bm_box(hb, Vector((x + side * 0.03 * s, he.y + dy * s, bot + dz * s)), Vector((0.07, 0.07, 0.07)) * s, pb.m(col), bevel=0.025)
        else:  # basket
            wick = pb.m("Burlap")
            bm_prism(hb, Vector((x, he.y - 0.1 * s, he.z + 0.01 * s)), Vector((x, he.y + 0.1 * s, he.z + 0.01 * s)), 0.02, 0.02, 0.02, 0.02, wick, 0.005)  # дужка
            for dy in (-0.1, 0.1):
                bm_prism(hb, Vector((x, he.y + dy * s, he.z + 0.01 * s)), Vector((x, he.y + dy * s, top - 0.05 * s)), 0.02, 0.02, 0.02, 0.02, wick, 0.005)
            bm_prism(hb, Vector((x, he.y, top - 0.05 * s)), Vector((x, he.y, bot + 0.04 * s)), 0.16, 0.26, 0.12, 0.2, wick, 0.02)
            L.bm_box(hb, Vector((x, he.y, top - 0.04 * s)), Vector((0.13, 0.22, 0.05)) * s, pb.m("LeafBright"), bevel=0.02)  # зелень сверху
            L.bm_box(hb, Vector((x, he.y + 0.06 * s, top - 0.01 * s)), Vector((0.06, 0.06, 0.07)) * s, pb.m("Pomegranate"), bevel=0.025)

    # --- ноги
    for side, P in ((1, "Left"), (-1, "Right")):
        U_, K_, F_ = _j("UpLeg", side, s), _j("Leg", side, s), _j("Foot", side, s)
        bm_prism(pb.bm(P + "UpLeg"), U_ + Vector((0, 0, 0.06)) * s, K_, 0.17, 0.18, 0.14, 0.15, pa, 0.015)
        bm_prism(pb.bm(P + "Leg"), K_ + Vector((0, 0, 0.03)) * s, F_ + Vector((0, 0, 0.02)) * s, 0.14, 0.15, 0.125, 0.13, pa, 0.012)
        # стопа: подошва на z=0 (сечение бруска вертикально ±0.065 -> ось стопы на высоте 0.065)
        bm_prism(pb.bm(P + "Foot"), Vector((F_.x, F_.y + 0.03 * s, 0.065 * s)), Vector((F_.x, _j("Toe", side, s).y, 0.06 * s)),
                 0.12, 0.13, 0.115, 0.12, shoe, 0.012)
        L.bm_box(pb.bm(P + "ToeBase"), _j("Toe", side, s) + Vector((0, -0.03, 0.003)) * s, Vector((0.115, 0.1, 0.065)) * s, shoe, bevel=0.012)


def build_character(col, spec: CharacterSpec):
    s = spec.height / 1.75
    root = L.empty(spec.name, col)
    rig = build_armature(col, spec, s)
    rig.parent = root
    pb = PartBuilder(spec)
    build_body(spec, pb, s)
    body = pb.build_object(col, f"SM_{spec.name}_Body")
    body.parent = rig
    mod = body.modifiers.new("Armature", "ARMATURE")
    mod.object = rig
    return root, rig, body


# ---------------------------------------------------------------- позы (для превью; анимации — Этап 4)
def pose_bone_rot(rig, bone, x=0.0, y=0.0, z=0.0):
    pb = rig.pose.bones[bone]
    pb.rotation_mode = "XYZ"
    pb.rotation_euler = (math.radians(x), math.radians(y), math.radians(z))


def pose_push_cart(rig, col, grip_l, grip_r, stride=1.0):
    """Поза «толкает тачку»: наклон корпуса, руки IK к ручкам тачки, шаг."""
    pose_bone_rot(rig, "Spine", x=12)
    pose_bone_rot(rig, "Spine1", x=6)
    pose_bone_rot(rig, "Head", x=-14)
    pose_bone_rot(rig, "LeftUpLeg", x=-28 * stride)
    pose_bone_rot(rig, "LeftLeg", x=30 * stride)
    pose_bone_rot(rig, "RightUpLeg", x=18 * stride)
    pose_bone_rot(rig, "RightLeg", x=12 * stride)
    pose_bone_rot(rig, "RightFoot", x=-20 * stride)
    for P, g in (("Left", grip_l), ("Right", grip_r)):
        t = L.empty(f"IK_{P}", col, loc=g)
        pole = L.empty(f"Pole_{P}", col, loc=(g[0] * 1.8, g[1] + 0.6, g[2] + 0.2))
        c = rig.pose.bones[P + "ForeArm"].constraints.new("IK")
        c.target = t
        c.pole_target = pole
        c.pole_angle = math.radians(-90)
        c.chain_count = 2
        pose_bone_rot(rig, P + "Hand", x=-30)


# ---------------------------------------------------------------- состав (бриф, раздел 7)
ROSTER = {
    "Hero": CharacterSpec(name="Hero"),
    "SaidAka": CharacterSpec(name="SaidAka", height=1.70, hair="HairGrey", beard="HairGrey", glasses=True, hat="doppi",
                             hat_color="Hair", chapan="MarketBlue", sash="Gold", vest=None, belly=0.6, rolled_sleeves=False,
                             pants="WoodDark", skin="SkinShadow"),
    "FruitSeller": CharacterSpec(name="FruitSeller", height=1.72, shirt="ClothWhite", vest=None, apron="ClothGreen",
                                 hat="doppi", hat_color="Hair", mustache=True, belly=0.8, pants="WoodDark"),
    "SpiceSeller": CharacterSpec(name="SpiceSeller", height=1.76, shirt="Orange", vest="VestBrown", apron="Burlap",
                                 hat="none", hair_style="bald", mustache=True, belly=0.3, pants="Denim", skin="SkinDark"),
    "Opa": CharacterSpec(name="Opa", height=1.60, female=True, dress="ClothRed", dress_trim="Gold", scarf="ClothYellow",
                         vest=None, hat="none", pants="Turquoise", belly=0.5, rolled_sleeves=False, shoes="ShoeDark",
                         bag="basket"),
    "Student": CharacterSpec(name="Student", height=1.78, shirt="MarketBlue", vest=None, hat="none", glasses=True,
                             backpack="ClothOrange", pants="Denim", hair="HairBrown", skin="SkinLight", rolled_sleeves=False),
    "Tourist": CharacterSpec(name="Tourist", height=1.80, shirt="ClothWhite", vest=None, hat="panama", hat_color="Cream",
                             backpack="ClothGreen", camera=True, pants="Sand", hair="HairBrown", skin="SkinLight"),
    "Restaurateur": CharacterSpec(name="Restaurateur", height=1.74, shirt="ClothWhite", vest="Rubber", apron="Cream",
                                  hat="none", mustache=True, belly=0.9, pants="Rubber"),
    "BuyerM": CharacterSpec(name="BuyerM", height=1.73, shirt="ClothBlue", vest=None, hat="cap", hat_color="Olive",
                            pants="WoodMid", rolled_sleeves=False, bag="plastic"),
    "BuyerF": CharacterSpec(name="BuyerF", height=1.63, female=True, dress="ClothGreen", dress_trim="Cream", hair_style="long",
                            hair="HairBrown", vest=None, hat="none", pants="Rubber", skin="SkinLight", rolled_sleeves=False,
                            bag="avoska"),
    "Porter": CharacterSpec(name="Porter", height=1.77, shirt="Sand", vest=None, hat="cap", hat_color="ClothRed",
                            pants="Olive", build=1.1, skin="SkinDark"),
    # прохожие в национальном: аксакал в тюбетейке и чапане с корзинкой, молодая женщина в платке с пакетом,
    # мужчина в тюбетейке с авоськой
    "Elder": CharacterSpec(name="Elder", height=1.68, hair="HairGrey", beard="HairGrey", hat="doppi", hat_color="DoppiBlack",
                           chapan="AdrasPurple", sash="ClothGreen", vest=None, belly=0.3, rolled_sleeves=False, pants="WoodDark",
                           skin="SkinShadow", bag="basket"),
    "Kelin": CharacterSpec(name="Kelin", height=1.62, female=True, dress="AdrasPink", dress_trim="Gold", scarf="ClothWhite",
                           vest=None, hat="none", hair_style="long", pants="Bordo", skin="Skin", rolled_sleeves=False, bag="plastic"),
    "Aka": CharacterSpec(name="Aka", height=1.75, shirt="ClothWhite", vest="VestBrown", hat="doppi", hat_color="DoppiBlack",
                           mustache=True, pants="Denim", skin="SkinDark", rolled_sleeves=False, bag="avoska"),
    # 22.12: больше разных людей — дети, бабушки, горожане, рабочие (ростер для покупателей и прохожих)
    "Boy": CharacterSpec(name="Boy", height=1.28, shirt="Orange", vest=None, hat="none", pants="Denim", hair="HairBrown", skin="Skin",
                         rolled_sleeves=False, shoes="ShoeDark"),
    "Girl": CharacterSpec(name="Girl", height=1.22, female=True, dress="AdrasPink", dress_trim="Cream", hair_style="long", hair="Hair",
                          vest=None, hat="none", pants="ClothWhite", skin="Skin", rolled_sleeves=False),
    "Granny": CharacterSpec(name="Granny", height=1.54, female=True, dress="AdrasPurple", dress_trim="Gold", scarf="ClothGreen",
                            vest=None, hat="none", pants="Bordo", belly=0.6, skin="SkinShadow", rolled_sleeves=False, bag="basket"),
    "Granny2": CharacterSpec(name="Granny2", height=1.58, female=True, dress="ClothGreen", dress_trim="Cream", scarf="ClothWhite",
                             vest=None, hat="none", pants="Rubber", belly=0.8, skin="Skin", rolled_sleeves=False, bag="avoska"),
    "Businessman": CharacterSpec(name="Businessman", height=1.83, shirt="ClothWhite", vest="Rubber", hat="none", glasses=True,
                                 pants="Rubber", hair="HairGrey", skin="SkinLight", rolled_sleeves=False, shoes="ShoeDark"),
    "Youth": CharacterSpec(name="Youth", height=1.77, shirt="ClothRed", vest=None, hat="cap", hat_color="Olive", pants="Denim",
                           hair="HairBrown", skin="SkinLight", backpack="Rubber", rolled_sleeves=False),
    "YoungWoman": CharacterSpec(name="YoungWoman", height=1.68, female=True, dress="MarketBlue", dress_trim="Gold", hair_style="long",
                                hair="Hair", vest=None, hat="none", pants="Turquoise", skin="Skin", rolled_sleeves=False, bag="plastic"),
    "ElderWhite": CharacterSpec(name="ElderWhite", height=1.69, hair="HairGrey", beard="HairGrey", hat="doppi", hat_color="DoppiBlack",
                                chapan="ClothWhite", sash="Gold", vest=None, belly=0.4, rolled_sleeves=False, pants="WoodDark",
                                skin="SkinDark"),
    "Uncle": CharacterSpec(name="Uncle", height=1.71, shirt="ClothBlue", vest="VestBrown", hat="doppi", hat_color="DoppiBlack",
                           mustache=True, belly=1.0, pants="WoodMid", skin="Skin", rolled_sleeves=True, bag="plastic"),
    "Worker": CharacterSpec(name="Worker", height=1.74, shirt="Orange", vest=None, hat="cap", hat_color="ClothYellow", pants="Olive",
                            build=1.08, skin="SkinDark", mustache=True),
    "Hipster": CharacterSpec(name="Hipster", height=1.79, shirt="ClothRed", vest=None, hat="none", hair_style="long", hair="HairBrown",
                             beard="HairBrown", glasses=True, pants="Denim", skin="SkinLight", rolled_sleeves=True, backpack="ClothGreen"),
    "Vendor2": CharacterSpec(name="Vendor2", height=1.66, female=True, dress="ClothRed", dress_trim="Gold", scarf="ClothYellow",
                             apron="Cream", vest=None, hat="none", pants="Bordo", belly=0.7, skin="Skin", rolled_sleeves=False),
}


if __name__ == "__main__":
    col = L.reset_collection("Characters")
    build_character(col, CharacterSpec())
    L.purge_orphans()
    print("CHARACTERS_OK")
