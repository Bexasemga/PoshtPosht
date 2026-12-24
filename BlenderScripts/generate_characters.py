"""Персонажи (Этап 1: тестовый герой). Blender -b -P generate_characters.py

Стиль — мягкая стилизация (тела строит posht_people.py), рост 1.75 м (= капсула игрока), лицом к Blender -Y (= Unity +Z).
Скелет с именами костей в стиле Mixamo (Hips, Spine, LeftArm, ...) — Unity Humanoid распознаёт их автоматически,
значит потом подойдут и свои, и сторонние (CC0) анимации. Скиннинг плавный: веса колец переходят от кости к кости.

Внешность задаёт CharacterSpec — из него же на Этапе 4 соберём систему вариаций.
"""
import math
import os
import sys
from dataclasses import dataclass

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import bpy  # noqa: E402
from mathutils import Vector  # noqa: E402

import posht_lib as L  # noqa: E402
import posht_people as PP  # noqa: E402

# --- текстуры одежды (этап 6, люди): слои Cloth 8..15 по РОЛИ вещи, а не по цвету (ClothWhite бывает и рубашкой, и пакетом)
ADRAS = {"AdrasPink": "AdrasPink", "AdrasPurple": "AdrasPurple", "ClothRed": "AdrasRed", "MarketBlue": "AdrasBlue",
         "ClothGreen": "AdrasGreen"}                                      # цвет чапана/платья -> слой адраса
SHIRT_TEX = {"ClothWhite": "CottonWhite", "ShirtCream": "CottonWhite", "Cream": "CottonWhite"}
PANTS_TEX = {"Denim": "Denim"}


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
    belt: str = None             # пояс-белбог поверх рубахи (без чапана)
    apron: str = None            # фартук продавца (цвет)
    backpack: str = None         # рюкзак (цвет)
    camera: bool = False         # фотоаппарат на шее (турист)
    build: float = 1.0           # ширина торса (носильщик крепче)
    bag: str = None              # покупки в правой руке: avoska (сетка с овощами) | plastic (пакет) | basket (корзинка с зеленью)
    braids: int = 0              # узбекские косы: сколько (0 — по старому списку имён)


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


def build_character(col, spec: CharacterSpec, q=1.0, lods=()):
    """Скелет + меш (posht_people.Figure). lods — качество дополнительных уровней: дети с именами ..._LOD1, ..._LOD2."""
    s = spec.height / 1.75
    root = L.empty(spec.name, col)
    rig = build_armature(col, spec, s)
    rig.parent = root
    maps = (ADRAS, SHIRT_TEX, PANTS_TEX)
    bodies = []
    for i, k in enumerate((q,) + tuple(lods)):
        body = PP.build(col, spec, k, J, maps, f"SM_{spec.name}_Body" + (f"_LOD{i}" if lods else ""))
        body.parent = rig
        mod = body.modifiers.new("Armature", "ARMATURE")
        mod.object = rig
        bodies.append(body)
    return root, rig, (bodies if lods else bodies[0])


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
    # новые места на улице: канатоходец (дорвоз), кузнец в кожаном фартуке, второй мальчик
    "Dorvoz": CharacterSpec(name="Dorvoz", height=1.74, shirt="ClothWhite", vest="ClothRed", belt="Gold", hat="doppi", hat_color="DoppiBlack",
                            pants="Cobalt", shoes="Bordo", hair="Hair", skin="Skin", rolled_sleeves=False),
    "Smith": CharacterSpec(name="Smith", height=1.79, shirt="Bordo", vest=None, apron="Leather", hat="doppi", hat_color="DoppiBlack",
                           beard="Hair", belly=0.35, build=1.14, pants="WoodDark", skin="SkinDark", rolled_sleeves=True),
    "Boy2": CharacterSpec(name="Boy2", height=1.36, shirt="ClothBlue", vest=None, hat="doppi", hat_color="DoppiBlack", pants="Olive",
                          hair="Hair", skin="SkinShadow", rolled_sleeves=True, shoes="ShoeDark"),
}

# Праздничный состав (22.12.2026): танцовщицы в адрасе и тюбетейках с косами, жених и невеста — руки свободны, без покупок.
# В ростер прохожих не входят: export_assets.py -- cast; в сборку их кладёт TrailerBuild (Resources/Trailer).
CAST = {
    "Raqqosa1": CharacterSpec(name="Raqqosa1", height=1.67, female=True, dress="AdrasPink", dress_trim="Gold", hair_style="long", hair="Hair",
                              vest=None, hat="doppi", hat_color="DoppiBlack", pants="Turquoise", skin="Skin", rolled_sleeves=False, braids=8),
    "Raqqosa2": CharacterSpec(name="Raqqosa2", height=1.65, female=True, dress="MarketBlue", dress_trim="Gold", hair_style="long", hair="Hair",
                              vest=None, hat="doppi", hat_color="DoppiBlack", pants="Bordo", skin="SkinLight", rolled_sleeves=False, braids=8),
    "Raqqosa3": CharacterSpec(name="Raqqosa3", height=1.69, female=True, dress="ClothRed", dress_trim="Gold", hair_style="long", hair="HairBrown",
                              vest=None, hat="doppi", hat_color="DoppiBlack", pants="Gold", skin="Skin", rolled_sleeves=False, braids=8),
    "Yigit1": CharacterSpec(name="Yigit1", height=1.77, shirt="ClothWhite", vest=None, chapan="ClothGreen", sash="ClothRed", hat="doppi",
                            hat_color="DoppiBlack", mustache=True, pants="WoodDark", skin="SkinDark", rolled_sleeves=False),
    "KelinOq": CharacterSpec(name="KelinOq", height=1.64, female=True, dress="ClothWhite", dress_trim="Gold", scarf="ClothWhite", vest=None,
                             hat="none", hair_style="long", pants="ClothWhite", skin="SkinLight", rolled_sleeves=False),
    "Kuyov": CharacterSpec(name="Kuyov", height=1.78, shirt="ClothWhite", vest=None, chapan="MarketBlue", sash="Gold", hat="doppi",
                           hat_color="DoppiBlack", pants="WoodDark", skin="Skin", rolled_sleeves=False),
}


if __name__ == "__main__":
    col = L.reset_collection("Characters")
    build_character(col, CharacterSpec())
    L.purge_orphans()
    print("CHARACTERS_OK")
