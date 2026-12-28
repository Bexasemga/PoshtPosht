"""Общая библиотека Blender-генераторов POSHT-POSHT! Chorsu.

Соглашения:
- 1 unit = 1 м. Модели авторим так, чтобы в Unity «вперёд» был +Z:
  Unity (x, y, z)  <->  Blender (-x, -z, y). Хелпер U() переводит координаты Unity в Blender.
- Материалы — общая палитра: материал Blender "PAL_<ключ>" = один общий материал Unity "M_PAL_<ключ>"
  (подмена при импорте). Новые цвета добавляем только сюда.
- Генераторы идемпотентны: каждый объект живёт в своей коллекции, коллекция очищается перед сборкой.
"""
import math
import os
import random

import bmesh
import bpy
from mathutils import Matrix, Vector

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
BLEND_DIR = os.path.join(ROOT, "Blender")
UNITY_MODELS = os.path.join(ROOT, "Assets", "_Project", "Art", "Models")
RENDER_DIR = os.path.join(ROOT, "Blender", "Renders")

# ---------------------------------------------------------------- палитра
# (цвет sRGB hex, roughness, metallic, emission)
PALETTE = {
    # базовая палитра брифа
    "Turquoise": ("#168C91", 0.55, 0.0, 0.0),
    "Sand": ("#D5B98C", 0.9, 0.0, 0.0),
    "Terracotta": ("#B96C42", 0.85, 0.0, 0.0),
    "Gold": ("#E7C64B", 0.4, 0.6, 0.0),
    "Olive": ("#657B4D", 0.8, 0.0, 0.0),
    "Cream": ("#F0E7D5", 0.85, 0.0, 0.0),
    "WoodDark": ("#493426", 0.8, 0.0, 0.0),
    "MarketBlue": ("#397D9B", 0.75, 0.0, 0.0),
    "Orange": ("#D88735", 0.75, 0.0, 0.0),
    # дерево
    "WoodMid": ("#7A5434", 0.8, 0.0, 0.0),
    "WoodLight": ("#A87B4F", 0.8, 0.0, 0.0),
    "CrateGreen": ("#4F6B3A", 0.8, 0.0, 0.0),
    "Metal": ("#5A5A5C", 0.45, 0.8, 0.0),
    "Rubber": ("#2B2826", 0.9, 0.0, 0.0),
    # ткани навесов
    "ClothWhite": ("#EDE4D0", 0.9, 0.0, 0.0),
    "ClothYellow": ("#E3B53C", 0.9, 0.0, 0.0),
    "ClothGreen": ("#5E8F45", 0.9, 0.0, 0.0),
    "ClothRed": ("#C2492F", 0.9, 0.0, 0.0),
    "ClothBlue": ("#2F5F9E", 0.9, 0.0, 0.0),
    "ClothOrange": ("#DE7A2C", 0.9, 0.0, 0.0),
    # товары
    "MelonYellow": ("#E2B947", 0.7, 0.0, 0.0),
    "MelonNet": ("#C9A04A", 0.8, 0.0, 0.0),
    "WatermelonDark": ("#2E5A23", 0.55, 0.0, 0.0),
    "WatermelonLight": ("#6E9A3E", 0.55, 0.0, 0.0),
    "Pomegranate": ("#A3222A", 0.45, 0.0, 0.0),
    "PomegranateDark": ("#6E1820", 0.5, 0.0, 0.0),
    "Tomato": ("#D23B26", 0.35, 0.0, 0.0),
    "AppleRed": ("#B8302A", 0.4, 0.0, 0.0),
    "AppleGreen": ("#9DB840", 0.45, 0.0, 0.0),
    "Stem": ("#5B4A2A", 0.8, 0.0, 0.0),
    "Leaf": ("#4E7F32", 0.7, 0.0, 0.0),
    # товары этапа 3
    "Cucumber": ("#3E6B2F", 0.5, 0.0, 0.0),
    "CucumberLight": ("#7FA04A", 0.6, 0.0, 0.0),
    "GrapeGreen": ("#A9C25A", 0.35, 0.0, 0.0),
    "GrapeDark": ("#4B2A4F", 0.35, 0.0, 0.0),
    "PepperRed": ("#C8321E", 0.3, 0.0, 0.0),
    "PepperYellow": ("#E9B42C", 0.3, 0.0, 0.0),
    "Kuraga": ("#E08A2E", 0.6, 0.0, 0.0),
    "Raisin": ("#5A3A22", 0.6, 0.0, 0.0),
    "RaisinGold": ("#B98A3A", 0.6, 0.0, 0.0),
    "Walnut": ("#9A7148", 0.85, 0.0, 0.0),
    "Almond": ("#C49A6C", 0.8, 0.0, 0.0),
    "Date": ("#6B3A1E", 0.45, 0.0, 0.0),
    "NonCrust": ("#C98B45", 0.8, 0.0, 0.0),
    "NonCenter": ("#E8C68E", 0.85, 0.0, 0.0),
    "Kurt": ("#EFE9DA", 0.9, 0.0, 0.0),
    "SpiceRed": ("#B8401F", 0.95, 0.0, 0.0),
    "SpiceYellow": ("#D9A21B", 0.95, 0.0, 0.0),
    "Zira": ("#8A6A3E", 0.95, 0.0, 0.0),
    # персонажи
    "Skin": ("#DDA880", 0.7, 0.0, 0.0),
    "SkinShadow": ("#C48C67", 0.7, 0.0, 0.0),
    "Hair": ("#231A15", 0.8, 0.0, 0.0),
    "ShirtCream": ("#E8DCC2", 0.9, 0.0, 0.0),
    "VestBrown": ("#5C3D2A", 0.85, 0.0, 0.0),
    "Denim": ("#2D4A63", 0.85, 0.0, 0.0),
    "CapGrey": ("#3B3B3D", 0.85, 0.0, 0.0),
    "ShoeDark": ("#2A211C", 0.7, 0.0, 0.0),
    "EyeDark": ("#1A1412", 0.5, 0.0, 0.0),
    "HairGrey": ("#C9C4BA", 0.85, 0.0, 0.0),
    "HairBrown": ("#5A3A26", 0.8, 0.0, 0.0),
    "SkinLight": ("#EDC3A2", 0.7, 0.0, 0.0),
    "SkinDark": ("#B9845F", 0.7, 0.0, 0.0),
    # окружение и UI-элементы в мире
    "PaveLight": ("#B89878", 0.9, 0.0, 0.0),
    "PaveDark": ("#957A60", 0.9, 0.0, 0.0),
    "Travertine": ("#D5C39F", 0.5, 0.0, 0.0),          # плиты крестовых проходов зала (текстура Arch/Travertine)
    "TravertineWorn": ("#C3AE88", 0.5, 0.0, 0.0),      # протоптанная средняя полоса прохода
    "BoardDark": ("#3A2614", 0.85, 0.0, 0.0),
    "ChalkYellow": ("#F2C94C", 0.8, 0.0, 0.0),
    "BulbGlow": ("#FFD28A", 0.3, 0.0, 6.0),
    # фонари 2026-12-17: оранжевая лампа накаливания, белый светодиод, синяя подсветка опор hi-tech
    "BulbAmber": ("#FFA24A", 0.3, 0.0, 6.0),
    "LedGlow": ("#EEF4FF", 0.3, 0.0, 6.0),
    "LedBlue": ("#3D7BFF", 0.3, 0.0, 5.0),
    "Burlap": ("#B79567", 0.95, 0.0, 0.0),
    # --- декор (generate_props.py): сочная зелень, цветы, бетон арыка, вода, чугун, стекло, голуби
    "LeafBright": ("#74A83C", 0.7, 0.0, 0.0),
    "LeafDeep": ("#2F5A2A", 0.75, 0.0, 0.0),
    "Soil": ("#5A4230", 0.95, 0.0, 0.0),
    "RoseRed": ("#C42A3C", 0.6, 0.0, 0.0),
    "RosePink": ("#E57F98", 0.6, 0.0, 0.0),
    "Concrete": ("#B3AA9B", 0.9, 0.0, 0.0),
    "ConcreteDark": ("#8A8173", 0.9, 0.0, 0.0),
    "AryqWater": ("#3E8C8E", 0.1, 0.0, 0.0),
    "CastIron": ("#2F3336", 0.55, 0.5, 0.0),
    "GlassDark": ("#3B5866", 0.15, 0.0, 0.0),
    "PigeonGrey": ("#8D949E", 0.85, 0.0, 0.0),
    # --- палатки v2 (generate_stalls_v2.py; товары ярче архитектуры; CastIron/RoseRed/RosePink/LeafBright — из блока декора)
    "Navvot": ("#EBCB7E", 0.25, 0.0, 0.0),
    "Halva": ("#C9A67C", 0.85, 0.0, 0.0),
    "Honey": ("#E09B1E", 0.25, 0.0, 0.0),
    "Clay": ("#C4946A", 0.95, 0.0, 0.0),
    "ClayDark": ("#7C4F35", 0.95, 0.0, 0.0),
    "SamsaCrust": ("#D9A24F", 0.7, 0.0, 0.0),
    "PlovRice": ("#E3BD72", 0.8, 0.0, 0.0),
    "Carrot": ("#E46F24", 0.6, 0.0, 0.0),
    "Copper": ("#B8683C", 0.35, 0.7, 0.0),
    "Porcelain": ("#F5F2EA", 0.3, 0.0, 0.0),
    "Cobalt": ("#24479A", 0.3, 0.0, 0.0),
    "Bordo": ("#7D1F2C", 0.85, 0.0, 0.0),
    "RishtanTurq": ("#1FA3AE", 0.3, 0.0, 0.0),
    "AdrasPink": ("#D8457E", 0.6, 0.0, 0.0),
    "AdrasPurple": ("#6E3D8E", 0.6, 0.0, 0.0),
    "DoppiBlack": ("#1D1B1E", 0.8, 0.0, 0.0),
    "Silver": ("#C8CCD2", 0.3, 0.9, 0.0),
    "Velvet": ("#5E1222", 0.95, 0.0, 0.0),
    "Glint": ("#E4F3F5", 0.1, 0.0, 0.0),
    "Leather": ("#6E3D24", 0.7, 0.0, 0.0),
    "Stone": ("#8A8780", 0.9, 0.0, 0.0),
    "Kazy": ("#74372A", 0.55, 0.0, 0.0),
    "Pistachio": ("#9DB65A", 0.75, 0.0, 0.0),
    "Hazelnut": ("#8B5A33", 0.7, 0.0, 0.0),
    "Seeds": ("#3B3836", 0.8, 0.0, 0.0),
    "FlowerPurple": ("#8E56B8", 0.7, 0.0, 0.0),
    # --- растения v2 (generate_props.py): голубая ель, туя, сирень, бархатцы, петунии
    "SpruceBlue": ("#6F9896", 0.8, 0.0, 0.0),
    "SpruceDeep": ("#3F6A66", 0.8, 0.0, 0.0),
    "ThujaGreen": ("#3E6B34", 0.8, 0.0, 0.0),
    "Lilac": ("#B89ADB", 0.7, 0.0, 0.0),
    "Marigold": ("#EE9121", 0.7, 0.0, 0.0),
    "PetuniaWhite": ("#F6F1F4", 0.7, 0.0, 0.0),
    "Rope": ("#C8AE7C", 0.9, 0.0, 0.0),
    # машины (детальные хэтч/седан/микровэн)
    "CarPlastic": ("#2C2D30", 0.75, 0.0, 0.0),
    "LensClear": ("#DCE4E8", 0.1, 0.2, 0.0),
    "LensRed": ("#9E1B22", 0.2, 0.0, 0.0),
    "LensAmber": ("#E08A1C", 0.25, 0.0, 0.0),
    "Plush": ("#8C8073", 0.95, 0.0, 0.0),
    "Headliner": ("#CFC6B6", 0.95, 0.0, 0.0),
    "Carpet": ("#3A3634", 0.95, 0.0, 0.0),
    # салон: двухцветная отделка (верх торпедо тёмный, низ и двери светлые — как у ташкентских хэтча и седана)
    "TrimGrey": ("#76777A", 0.85, 0.0, 0.0),
    "TrimBeige": ("#A89E8C", 0.85, 0.0, 0.0),
    "PianoBlack": ("#121314", 0.25, 0.0, 0.0),
    # ночь: окна домов, которые зажигаются в сумерках (днём — как GlassDark; эмиссию ведёт NightLights по времени суток)
    "WindowLit": ("#3B5866", 0.15, 0.0, 0.01),
    "WindowFar": ("#3B5866", 0.15, 0.0, 0.01),
    # фасады 2026-12-21 («тёплый самарканд»): глина, охра, выгоревший терракот, молочный; глубокая бирюза и кобальт майолики
    "ClayWall": ("#CDA77E", 0.9, 0.0, 0.0),
    "OchreWall": ("#D8B466", 0.9, 0.0, 0.0),
    "SunBrick": ("#BE805C", 0.9, 0.0, 0.0),
    "MilkWall": ("#F0E6CF", 0.88, 0.0, 0.0),
    "TealDeep": ("#1F6B78", 0.7, 0.0, 0.0),
    "CobaltMaj": ("#2B4C9B", 0.6, 0.0, 0.0),
    # следы времени на фасадах: потёки, копоть, ржавчина, выцветшая соль
    "StainDark": ("#7A6A58", 0.95, 0.0, 0.0),
    "SootDark": ("#5F5649", 0.95, 0.0, 0.0),
    "RustStreak": ("#8B5A3C", 0.95, 0.0, 0.0),
    "SaltPale": ("#E4DCC8", 0.95, 0.0, 0.0),
    # окна по вечерам: тусклое тёплое, белое (лампа дневного света), синеватый отсвет телевизора — эмиссию ведёт NightLights
    "WindowLitDim": ("#3B5866", 0.15, 0.0, 0.01),
    "WindowLitWhite": ("#3B5866", 0.15, 0.0, 0.01),
    "WindowLitTV": ("#3B5866", 0.15, 0.0, 0.01),
    # неоновая вывеска (розовая) — к LedBlue/BulbAmber для магазинов первого этажа
    "LedRose": ("#FF5A7A", 0.3, 0.0, 3.0),
    "TileGreen": ("#2F6B4F", 0.6, 0.0, 0.0),                # зелёная глазурованная черепица и изразец (свесы, рамки)
    "LeafOlive": ("#7C8F3A", 0.7, 0.0, 0.0),                # флора востока (generate_flora.py)
    "LeafSilver": ("#A3B07E", 0.7, 0.0, 0.0),
    "BarkGrey": ("#8A8173", 0.85, 0.0, 0.0),
    "FlowerYellow": ("#F2C230", 0.6, 0.0, 0.0),
    "PoppyRed": ("#E0342A", 0.6, 0.0, 0.0),
    "Lavender": ("#9C84C8", 0.65, 0.0, 0.0),
    # лица людей v4 (posht_people.py); новые цвета — только в конец: номер ключа = клетка атласа
    "Lip": ("#A65A48", 0.55, 0.0, 0.0),
    "LipRose": ("#B8454C", 0.5, 0.0, 0.0),
    "EyeWhite": ("#F0EAE0", 0.25, 0.0, 0.0),
    "IrisBrown": ("#4A2C18", 0.2, 0.0, 0.0),
    # окно, где вечером темно (шейдер Posht/Window: комната за стеклом), и прозрачное стекло остановок и витрин
    "WindowDay": ("#3B5866", 0.15, 0.0, 0.01),
    "GlassClear": ("#A9C4C8", 0.05, 0.0, 0.01),
    # раскалённое железо и угли: светится и днём (BulbAmber днём гаснет вместе с лампами)
    "Ember": ("#FF5A1C", 0.7, 0.0, 4.0),
    # метро: лампы и окна поезда горят круглые сутки (LedGlow и WindowLit днём гаснут вместе с улицей)
    "MetroGlow": ("#FFE6BE", 0.5, 0.0, 3.0),
    "TrainGlow": ("#FFE9C4", 0.3, 0.0, 1.1),
    # мясной ряд: спокойные живые тона вместо граната и розового
    "MeatRed": ("#8C2F2B", 0.42, 0.0, 0.0),
    "MeatPink": ("#B96A5C", 0.5, 0.0, 0.0),
    "MeatFat": ("#E9D3BC", 0.55, 0.0, 0.0),
    # лак кузова: свой материал (шейдер Posht/CarPaint), поэтому не в атласе — для этого и крошечная эмиссия
    "CarPaint": ("#EDEFEA", 0.22, 0.0, 0.01),
    "CarGlass": ("#1A2929", 0.05, 0.0, 0.01),
    "VanLeather": ("#D6CAB4", 0.55, 0.0, 0.0),
}


def hex_to_linear(h):
    h = h.lstrip("#")
    out = []
    for i in (0, 2, 4):
        c = int(h[i:i + 2], 16) / 255.0
        out.append(c / 12.92 if c <= 0.04045 else ((c + 0.055) / 1.055) ** 2.4)
    return (*out, 1.0)


def mat(key):
    """Общий материал палитры (создаётся один раз)."""
    name = "PAL_" + key
    m = bpy.data.materials.get(name)
    if m:
        return m
    hexc, rough, metal, emit = PALETTE[key]
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    bsdf = m.node_tree.nodes.get("Principled BSDF")
    col = hex_to_linear(hexc)
    bsdf.inputs["Base Color"].default_value = col
    bsdf.inputs["Roughness"].default_value = rough
    bsdf.inputs["Metallic"].default_value = metal
    if emit:
        bsdf.inputs["Emission Color"].default_value = col
        bsdf.inputs["Emission Strength"].default_value = emit
    m.diffuse_color = col
    return m


# ---------------------------------------------------------------- координаты
def U(x, y, z):
    """Координаты Unity -> Blender."""
    return Vector((-x, -z, y))


# ---------------------------------------------------------------- коллекции
def reset_collection(name, parent=None):
    """Пустая коллекция с этим именем (идемпотентность генераторов)."""
    col = bpy.data.collections.get(name)
    if col:
        for ob in list(col.all_objects):
            bpy.data.objects.remove(ob, do_unlink=True)
        for child in list(col.children_recursive):
            bpy.data.collections.remove(child)
    else:
        col = bpy.data.collections.new(name)
        (parent or bpy.context.scene.collection).children.link(col)
    return col


def purge_orphans():
    for coll in (bpy.data.meshes, bpy.data.armatures, bpy.data.curves):
        for d in list(coll):
            if d.users == 0:
                coll.remove(d)


def new_object(name, bm, col, material_keys, parent=None):
    """Объект из bmesh. material_keys — список ключей палитры по индексам материалов граней."""
    me = bpy.data.meshes.new(name)
    bm.to_mesh(me)
    bm.free()
    for k in material_keys:
        me.materials.append(mat(k))
    ob = bpy.data.objects.new(name, me)
    col.objects.link(ob)
    if parent:
        ob.parent = parent
    return ob


def empty(name, col, parent=None, loc=(0, 0, 0)):
    ob = bpy.data.objects.new(name, None)
    ob.empty_display_size = 0.2
    ob.location = loc
    col.objects.link(ob)
    if parent:
        ob.parent = parent
    return ob


# ---------------------------------------------------------------- примитивы bmesh
# Каждый примитив строится во временном bmesh (все операции — над всей его геометрией),
# затем добавляется в общий bm. Так фаски/повороты никогда не задевают чужие вершины.
_TMP_MESH = "__posht_tmp"


def _commit(bm, t, mat_index):
    for f in t.faces:
        f.material_index = mat_index
    me = bpy.data.meshes.get(_TMP_MESH) or bpy.data.meshes.new(_TMP_MESH)
    t.to_mesh(me)
    t.free()
    bm.from_mesh(me)


def bm_begin():
    return bmesh.new()


def bm_box(bm, center, size, mat_index=0, bevel=0.0, rot=None):
    """Коробка (координаты Blender). bevel — фаска в метрах (1 сегмент). rot — 3x3 матрица поворота."""
    t = bmesh.new()
    bmesh.ops.create_cube(t, size=1.0)
    bmesh.ops.scale(t, vec=Vector(size), verts=t.verts)
    if bevel > 0:
        bmesh.ops.bevel(t, geom=list(t.edges), offset=bevel, segments=1, affect="EDGES", profile=0.5)
    if rot is not None:
        bmesh.ops.rotate(t, cent=Vector((0, 0, 0)), matrix=rot, verts=t.verts)
    bmesh.ops.translate(t, vec=Vector(center), verts=t.verts)
    _commit(bm, t, mat_index)


def bm_cyl(bm, p0, p1, radius, segments=8, mat_index=0, radius1=None, cap=True):
    """Цилиндр/конус между точками p0 и p1 (Blender). radius — у p0, radius1 — у p1."""
    p0, p1 = Vector(p0), Vector(p1)
    d = p1 - p0
    t = bmesh.new()
    bmesh.ops.create_cone(t, cap_ends=cap, cap_tris=False, segments=segments,
                          radius1=radius, radius2=radius if radius1 is None else radius1, depth=d.length)
    q = Vector((0, 0, 1)).rotation_difference(d.normalized())
    bmesh.ops.rotate(t, cent=Vector((0, 0, 0)), matrix=q.to_matrix(), verts=t.verts)
    bmesh.ops.translate(t, vec=(p0 + p1) / 2, verts=t.verts)
    _commit(bm, t, mat_index)


def bm_uvsphere(bm, center, radius, segs=12, rings=8, scale=(1, 1, 1), mat_index=0, pole_axis="Z"):
    t = bmesh.new()
    bmesh.ops.create_uvsphere(t, u_segments=segs, v_segments=rings, radius=radius)
    if pole_axis == "Y":  # полюса вдоль Y (продолговатые плоды лежат вдоль Unity Z)
        bmesh.ops.rotate(t, cent=Vector((0, 0, 0)), matrix=Matrix.Rotation(math.radians(90), 3, "X"), verts=t.verts)
    bmesh.ops.scale(t, vec=Vector(scale), verts=t.verts)
    bmesh.ops.translate(t, vec=Vector(center), verts=t.verts)
    _commit(bm, t, mat_index)


def bm_ico(bm, center, radius, subdiv=1, scale=(1, 1, 1), mat_index=0):
    t = bmesh.new()
    bmesh.ops.create_icosphere(t, subdivisions=subdiv, radius=radius)
    bmesh.ops.scale(t, vec=Vector(scale), verts=t.verts)
    bmesh.ops.translate(t, vec=Vector(center), verts=t.verts)
    _commit(bm, t, mat_index)


def bm_poly(bm, pts, mat_index=0):
    t = bmesh.new()
    t.faces.new([t.verts.new(Vector(p)) for p in pts])
    _commit(bm, t, mat_index)


def bm_merge_dupes(bm, dist=1e-5):
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=dist)


# ---------------------------------------------------------------- шейдинг
def shade(ob, smooth_angle=None):
    """Плоский low-poly шейдинг; smooth_angle (градусы) — сглаживание по углу (фрукты)."""
    me = ob.data
    if smooth_angle is None:
        for p in me.polygons:
            p.use_smooth = False
        return
    for p in me.polygons:
        p.use_smooth = True
    try:
        me.set_sharp_from_angle(angle=math.radians(smooth_angle))
    except AttributeError:
        pass


def recalc_normals(ob):
    bm = bmesh.new()
    bm.from_mesh(ob.data)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bm.to_mesh(ob.data)
    bm.free()


def apply_transforms(ob):
    mw = ob.matrix_basis.copy()
    if ob.type == "MESH":
        ob.data.transform(mw)
    ob.matrix_basis = Matrix.Identity(4)


def rng(seed):
    return random.Random(seed)


# ---------------------------------------------------------------- рендер-превью
def setup_render(res=(1600, 900), samples=32):
    s = bpy.context.scene
    s.render.engine = "BLENDER_EEVEE"
    s.render.resolution_x, s.render.resolution_y = res
    s.render.resolution_percentage = 100
    s.eevee.taa_render_samples = samples
    s.eevee.use_shadows = True
    try:
        s.eevee.use_raytracing = True
        s.eevee.use_fast_gi = True
    except AttributeError:
        pass
    s.view_settings.view_transform = "Khronos PBR Neutral"
    s.view_settings.exposure = 0.0
    s.render.film_transparent = False


def sky_world(top="#5DA7E5", horizon="#CFE0E8", ground="#9C8670", strength=1.0):
    w = bpy.data.worlds.get("W_Posht") or bpy.data.worlds.new("W_Posht")
    bpy.context.scene.world = w
    w.use_nodes = True
    nt = w.node_tree
    nt.nodes.clear()
    out = nt.nodes.new("ShaderNodeOutputWorld")
    bg = nt.nodes.new("ShaderNodeBackground")
    ramp = nt.nodes.new("ShaderNodeValToRGB")
    sep = nt.nodes.new("ShaderNodeSeparateXYZ")
    tc = nt.nodes.new("ShaderNodeTexCoord")
    nt.links.new(tc.outputs["Generated"], sep.inputs[0])
    nt.links.new(sep.outputs["Z"], ramp.inputs[0])
    cr = ramp.color_ramp
    cr.elements[0].position = 0.45
    cr.elements[0].color = hex_to_linear(ground)
    cr.elements[1].position = 1.0
    cr.elements[1].color = hex_to_linear(top)
    e = cr.elements.new(0.52)
    e.color = hex_to_linear(horizon)
    nt.links.new(ramp.outputs[0], bg.inputs["Color"])
    bg.inputs["Strength"].default_value = strength
    nt.links.new(bg.outputs[0], out.inputs[0])
    # Generated у мира — направление; Z от 0 (низ) до 1 (верх) после ремапа
    mp = nt.nodes.new("ShaderNodeMapping")
    mp.inputs["Location"].default_value = (0.5, 0.5, 0.5)
    mp.inputs["Scale"].default_value = (0.5, 0.5, 0.5)
    nt.links.remove(nt.links[0])
    nt.links.new(tc.outputs["Generated"], mp.inputs[0])
    nt.links.new(mp.outputs[0], sep.inputs[0])
    return w


def sun(name="Sun", rot_deg=(55, 0, 140), energy=4.0, color="#FFE2B8", col=None):
    ld = bpy.data.lights.get(name) or bpy.data.lights.new(name, "SUN")
    ld.energy = energy
    ld.color = hex_to_linear(color)[:3]
    ld.angle = math.radians(2.0)
    ob = bpy.data.objects.get(name) or bpy.data.objects.new(name, ld)
    if ob.name not in (col or bpy.context.scene.collection).objects:
        (col or bpy.context.scene.collection).objects.link(ob)
    ob.rotation_euler = [math.radians(a) for a in rot_deg]
    return ob


def camera(name, loc, look_at, lens=28, col=None):
    cd = bpy.data.cameras.get(name) or bpy.data.cameras.new(name)
    cd.lens = lens
    cd.clip_end = 2000.0
    ob = bpy.data.objects.get(name) or bpy.data.objects.new(name, cd)
    if ob.name not in (col or bpy.context.scene.collection).objects:
        (col or bpy.context.scene.collection).objects.link(ob)
    ob.location = Vector(loc)
    d = Vector(look_at) - Vector(loc)
    ob.rotation_euler = d.to_track_quat("-Z", "Y").to_euler()
    bpy.context.scene.camera = ob
    return ob


def render(path):
    os.makedirs(os.path.dirname(path), exist_ok=True)
    bpy.context.scene.render.filepath = path
    bpy.ops.render.render(write_still=True)


def clay_override(enable=True):
    """Глиняный режим (только форма) — для демонстрации этапов."""
    vl = bpy.context.view_layer
    if enable:
        m = bpy.data.materials.get("CLAY") or bpy.data.materials.new("CLAY")
        m.use_nodes = True
        m.node_tree.nodes["Principled BSDF"].inputs["Base Color"].default_value = (0.75, 0.73, 0.7, 1)
        m.node_tree.nodes["Principled BSDF"].inputs["Roughness"].default_value = 0.8
        vl.material_override = m
    else:
        vl.material_override = None


def save_blend(name):
    os.makedirs(BLEND_DIR, exist_ok=True)
    path = os.path.join(BLEND_DIR, name + ".blend")
    bpy.ops.wm.save_as_mainfile(filepath=path, compress=True)
    return path


# ---------------------------------------------------------------- экспорт
# Атлас палитры: каждому ключу PALETTE — клетка ATLAS_CELL×ATLAS_CELL px в сетке ATLAS_COLS столбцов.
# Порядок ключей = порядок PALETTE (новые цвета добавлять только в конец!). Unity строит текстуру по palette.json.
ATLAS_CELL = 8
ATLAS_COLS = 16
ATLAS_KEY = "Atlas"
# Светящиеся цвета остаются отдельным материалом (эмиссия не нужна всему атласу).
ATLAS_SEPARATE = {k for k, v in PALETTE.items() if v[3] > 0}


def atlas_size():
    rows = (len(PALETTE) + ATLAS_COLS - 1) // ATLAS_COLS
    h = 1
    while h < rows * ATLAS_CELL:
        h *= 2
    return ATLAS_COLS * ATLAS_CELL, h


def atlas_uv(key):
    """UV центра клетки цвета (v снизу вверх, строка 0 — верх текстуры)."""
    i = list(PALETTE).index(key)
    w, h = atlas_size()
    col, row = i % ATLAS_COLS, i // ATLAS_COLS
    return ((col + 0.5) * ATLAS_CELL / w, 1.0 - (row + 0.5) * ATLAS_CELL / h)


def palettize(objects):
    """Перед экспортом: все цвета палитры меша -> один материал PAL_Atlas + UV в клетку цвета.
    1 draw call на меш вместо одного на каждый цвет. Идемпотентно (общие меши обрабатываются один раз)."""
    atlas = bpy.data.materials.get("PAL_" + ATLAS_KEY) or bpy.data.materials.new("PAL_" + ATLAS_KEY)
    done = set()
    for ob in objects:
        if ob.type != "MESH" or ob.data.name in done:
            continue
        me = ob.data
        done.add(me.name)
        keys = [(m.name[4:] if m and m.name.startswith("PAL_") else
                 (m.name if m and m.name.startswith("TEX_") else None)) for m in me.materials]
        if not keys or all(k == ATLAS_KEY for k in keys):
            continue
        # текстурные грани (TEX_*, этап 6) сохраняют свои UV — палитра пишет только в клетки остальных граней
        tex_keys = sorted({k for k in keys if k and k.startswith("TEX_")})
        src = None
        if tex_keys and me.uv_layers:
            # после join у меша бывает несколько слоёв (палитровые части без UV, плоды с UVMap): берём по имени
            lay = me.uv_layers.get("UVMap") or me.uv_layers[0]
            src = [tuple(d.uv) for d in lay.data]
        # новый список материалов: [Atlas, отдельные (эмиссия)..., текстурные...]
        slots = ["Atlas"] + sorted({k for k in keys if k in ATLAS_SEPARATE}) + tex_keys
        cell = me.uv_layers.get("Cell")                       # второй UV дальних домов: номер комнаты (generate_farcity.py)
        cell = [tuple(d.uv) for d in cell.data] if cell else None
        while me.uv_layers:
            me.uv_layers.remove(me.uv_layers[0])
        uv = me.uv_layers.new(name="UVMap" if tex_keys else "PaletteUV")
        if cell:
            for d, c in zip(me.uv_layers.new(name="Cell").data, cell):
                d.uv = c
            uv = me.uv_layers[0]
            me.uv_layers.active = uv
        remap = []
        for k in keys:
            if k in tex_keys:
                remap.append((slots.index(k), None))
            elif k in ATLAS_SEPARATE:
                remap.append((slots.index(k), (0.5, 0.5)))
            elif k in PALETTE:
                remap.append((0, atlas_uv(k)))
            else:
                remap.append((0, atlas_uv("Sand")))
                print(f"[palettize] {me.name}: материал вне палитры {k} -> Sand")
        new_idx = []
        for poly in me.polygons:
            idx, cell = remap[min(poly.material_index, len(remap) - 1)]
            new_idx.append(idx)
            for li in poly.loop_indices:
                uv.data[li].uv = src[li] if cell is None else cell
        # индексы — ПОСЛЕ пересборки слотов: materials.clear() в Blender 5 обнуляет material_index граней
        # (из-за этого окна WindowLit и другие светящиеся слоты молча уходили в атлас и не горели ночью)
        tex_mats = {k: bpy.data.materials[k] for k in tex_keys}
        me.materials.clear()
        for k in slots:
            me.materials.append(atlas if k == "Atlas" else (tex_mats[k] if k in tex_mats else mat(k)))
        for poly, idx in zip(me.polygons, new_idx):
            poly.material_index = idx
        # без неиспользуемых слотов (меш без «обычных» цветов) Unity не делает лишний submesh
        if all(p.material_index != 0 for p in me.polygons) and len(slots) > 1:
            for p in me.polygons:
                p.material_index -= 1
            me.materials.pop(index=0)


def export_fbx(objects, path):
    """FBX для Unity: метры, +Z вперёд, Y вверх, трансформации запечены."""
    os.makedirs(os.path.dirname(path), exist_ok=True)
    palettize(objects)
    bpy.ops.object.select_all(action="DESELECT")
    for ob in objects:
        ob.select_set(True)
    bpy.context.view_layer.objects.active = objects[0]
    bpy.ops.export_scene.fbx(
        filepath=path, use_selection=True, apply_unit_scale=True, apply_scale_options="FBX_SCALE_UNITS",
        axis_forward="-Z", axis_up="Y", bake_space_transform=True, object_types={"MESH", "ARMATURE", "EMPTY"},
        use_mesh_modifiers=True, mesh_smooth_type="FACE", use_tspace=False, add_leaf_bones=False,
        bake_anim=False, path_mode="STRIP", embed_textures=False)
