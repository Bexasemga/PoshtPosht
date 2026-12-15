"""Живые животные из частей (как ишак в generate_transport): спящая кошка и голубь.
Части экспортируются плоско (все — дети тела, см. generate_transport.build(flat=True)); в Unity цепочки
(уши → голова) собирает AnimalRig, движения — CatAnimator и PigeonFlock (Posht.Gameplay.World).

blender -b --factory-startup --python generate_animals.py -- export|render|stats
Координаты — Unity-стиль (x вправо, y вверх, z вперёд), модель мордой в +Z, pivot на земле.
"""
import math
import os
import sys
import zlib

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import bpy  # noqa: E402,F401

import posht_lib as L  # noqa: E402
from mathutils import Matrix, Vector  # noqa: E402
from generate_props import D, tris, fresh_col  # noqa: E402

OUT_DIR = os.path.join(L.UNITY_MODELS, "Environment", "Props")


def want(d, part):
    return getattr(d, "part", None) in (None, part)


# ===================================================================== кошка
CAT_PIVOTS = {
    "head": ((0.08, 0.065, 0.05), "body"),          # шея
    "ear_L": ((0.095, 0.12, 0.06), "head"),
    "ear_R": ((0.165, 0.12, 0.06), "head"),
    "tail": ((-0.02, 0.036, 0.17), "body"),         # кончик хвоста, лежащий у мордочки
}


def b_cat(d, fur="Orange", belly="Cream", stripe="Terracotta"):
    """Спящая кошка «калачиком» (по умолчанию рыжая с кремовой грудкой): тело, голова, уши, кончик хвоста — отдельно."""
    lod = d.lod
    sg = (8, 6)[lod]
    if want(d, "body"):
        d.sp((0, 0.05, 0), 1.0, fur, segs=sg, rings=5, sc=(0.2, 0.11, 0.15), jit=0.0, floor=0.0)
        tail = [Vector((-0.18, 0.04, -0.05)), Vector((-0.16, 0.036, 0.1)), Vector((-0.02, 0.036, 0.17))]
        for a, b in zip(tail, tail[1:]):
            d.tb(a, b, 0.032, 5 if lod == 0 else 4, fur, r1=0.03)
        if lod == 0:
            d.bl((0.05, 0.04, 0.12), 0.06, belly, sub=0, sc=(1.4, 0.7, 0.6), jit=0.0)  # грудка
            for x in (-0.08, 0.0):  # полоски на спине
                d.bl((x, 0.152, -0.01), 0.03, stripe, sub=0, sc=(0.8, 0.25, 3.0), jit=0.0)
    if want(d, "head"):
        d.sp((0.13, 0.07, 0.08), 0.07, fur, segs=sg, rings=5, sc=(1, 0.85, 1.05), floor=0.0)
        d.sp((0.09, 0.065, 0.055), 0.045, fur, segs=6, rings=4)                      # шея — прячет стык
        d.bl((0.17, 0.05, 0.13), 0.035, belly, sub=0, sc=(1, 0.7, 1), jit=0.0)       # мордочка
        if lod == 0:
            for s in (-1, 1):                                                           # закрытые глаза — щёлки
                d.bx((0.13 + 0.03 * s, 0.085, 0.14), (0.022, 0.005, 0.01), "EyeDark")
    for sn, s in (("L", -1), ("R", 1)):
        if want(d, f"ear_{sn}"):
            base = Vector((0.13 + 0.035 * s, 0.12, 0.06))
            d.tb(base, base + Vector((0.01 * s, 0.05, -0.012)), 0.025, 3 if lod else 4, fur, r1=0.0)
    if want(d, "tail"):
        d.tb(Vector((-0.02, 0.036, 0.17)), Vector((0.08, 0.034, 0.16)), 0.03, 5 if lod == 0 else 4,
             belly if lod == 0 else fur, r1=0.024)


# ===================================================================== голубь
PIGEON_PIVOTS = {
    "head": ((0, 0.1, 0.06), "body"),               # основание шеи: голова «ходит» вперёд-назад
    "leg_L": ((-0.02, 0.042, 0.0), "body"),
    "leg_R": ((0.02, 0.042, 0.0), "body"),
    "wing_L": ((-0.04, 0.105, 0.04), "body"),       # плечо: крыло раскрывается вбок-вверх
    "wing_R": ((0.04, 0.105, 0.04), "body"),
}


def b_pigeon(d):
    """Сизый голубь: тело с хвостом, голова с переливчатой шеей, лапки, сложенные крылья."""
    lod = d.lod
    if want(d, "body"):
        d.sp((0, 0.075, 0), 1.0, "PigeonGrey", segs=(6, 5)[lod], rings=4, sc=(0.055, 0.055, 0.1))
        d.beam((0, 0.08, -0.07), (0, 0.06, -0.17), 0.07, 0.014, "CapGrey")              # хвост
    if want(d, "head"):
        d.bl((0, 0.115, 0.07), 0.04, "Turquoise" if lod == 0 else "PigeonGrey", sub=0, sc=(0.8, 1.0, 0.8), jit=0.0)
        d.bl((0, 0.15, 0.08), 0.03, "CapGrey", sub=0, jit=0.0)                          # голова
        d.tb((0, 0.147, 0.105), (0, 0.14, 0.13), 0.008, 3, "Rubber", r1=0.0)            # клюв
        if lod == 0:
            for s in (-1, 1):
                d.bx((s * 0.022, 0.155, 0.088), (0.006, 0.008, 0.008), "Orange")        # глаз
    for sn, s in (("L", -1), ("R", 1)):
        if want(d, f"leg_{sn}"):
            d.tb((s * 0.02, 0.042, 0.0), (s * 0.022, 0.0, 0.01), 0.005, 3, "RosePink", cap=False)
            if lod == 0:
                d.tb((s * 0.022, 0.003, 0.01), (s * 0.024, 0.003, 0.035), 0.004, 3, "RosePink", cap=False)
        if want(d, f"wing_{sn}"):
            d.sp((s * 0.05, 0.09, -0.03), 1.0, "PigeonGrey", segs=(6, 4)[lod], rings=3, sc=(0.014, 0.035, 0.085))
            if lod == 0:
                for k in (0, 1):                                                         # тёмные полосы на крыле
                    d.bx((s * 0.063, 0.09, -0.05 - 0.03 * k), (0.004, 0.04, 0.012), "CapGrey")


# ===================================================================== сборка/экспорт
ASSETS = {
    "Cat_Sleeping": (b_cat, 2, CAT_PIVOTS),
    # окрасы базарных кошек у прилавков (та же поза и части — тот же CatAnimator)
    "Cat_Sleeping_Grey": (lambda d: b_cat(d, "PigeonGrey", "ClothWhite", "CapGrey"), 2, CAT_PIVOTS),
    "Cat_Sleeping_Tuxedo": (lambda d: b_cat(d, "EyeDark", "ClothWhite", "EyeDark"), 2, CAT_PIVOTS),
    "Pigeon": (b_pigeon, 2, PIGEON_PIVOTS),
}


def build(col, name, lod, flat=True):
    fn, _, pv = ASSETS[name]
    objs = {}
    for part in ["body"] + list(pv):
        d = D(lod=lod, seed=zlib.crc32(name.encode()))
        d.part = part
        fn(d)
        objs[part] = d.finish_obj(f"SM_{name}_LOD{lod}" if part == "body" else f"{part}_LOD{lod}", col)
    for part, (p, parent) in pv.items():
        ob = objs[part]
        pp = Vector(p)
        if flat:
            parent = "body"
        par = Vector((0, 0, 0)) if parent == "body" else Vector(pv[parent][0])
        ob.data.transform(Matrix.Translation(-L.U(*pp)))
        ob.parent = objs[parent]
        ob.location = L.U(*(pp - par))
    return objs["body"]


def all_objs(root):
    return [root] + list(root.children_recursive)


def export_all():
    for name, (fn, nl, pv) in ASSETS.items():
        col = fresh_col("Animals")
        objs = [build(col, name, lod) for lod in range(nl)]
        print(name, [sum(tris(c) for c in all_objs(o)) for o in objs])
        L.export_fbx([c for o in objs for c in all_objs(o)], os.path.join(OUT_DIR, f"SM_{name}.fbx"))
    print("EXPORTED", len(ASSETS))


def render():
    import render_previews as RP
    RP.fresh()
    col = L.reset_collection("Preview")
    RP.studio(col, 3.0)
    cat = build(col, "Cat_Sleeping", 0, flat=False)
    cat.location = L.U(-0.25, 0, 0)
    for i, (x, z) in enumerate([(0.2, 0.1), (0.42, -0.1)]):
        p = build(col, "Pigeon", 0, flat=False)
        p.location = L.U(x, 0, z)
        p.rotation_euler = (0, 0, math.radians(-60 - 40 * i))
    return RP.shoot("animals/01_cat_pigeons", L.U(0.0, 0.55, 1.2), L.U(0.05, 0.06, 0), lens=45, res=(1200, 800), clay=False)


if __name__ == "__main__":
    args = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    cmd = args[0] if args else "stats"
    if cmd == "export":
        export_all()
    elif cmd == "render":
        print("RENDERS", render())
