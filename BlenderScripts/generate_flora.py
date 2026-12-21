"""Флора востока для двориков и улиц Чорсу (2026-12-21): деревья и цветочные пятна. Листва — россыпь мелких «кустиков»
(у каждого свой оттенок и наклон), а не один шар; у ив — свисающие пряди; у абрикоса и церциса — цветущие кроны.

  Blender -b -P generate_flora.py -- export   (FBX -> Assets/_Project/Art/Models/Environment/Flora/SM_Flora_<имя>.fbx, LOD0..2)
Pivot — на земле в центре. Цвета — только PALETTE.
"""
import math
import os
import sys
import zlib

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import posht_lib as L  # noqa: E402
from generate_props import D, tris, fresh_col  # noqa: E402

OUT_DIR = os.path.join(L.UNITY_MODELS, "Environment", "Flora")
GREENS = ("Leaf", "LeafBright", "LeafDeep", "LeafOlive")


def crown(d, c, rx, ry, rz, n, keys, size, flat=0.75, lift=0.0, sub=1):
    """Крона из n листовых «кустиков» внутри эллипсоида; на нижней границе — реже, сверху — плотнее."""
    n = max(3, int(n * (1.0, 0.4, 0.14)[d.lod]))
    sz = size * (1.0, 1.5, 2.3)[d.lod]
    for i in range(n):
        for _ in range(8):
            x, y, z = d.r.uniform(-1, 1), d.r.uniform(-0.55, 1), d.r.uniform(-1, 1)
            if x * x + y * y + z * z <= 1.0:
                break
        p = (c[0] + x * rx, c[1] + ry * (y + lift), c[2] + z * rz)
        key = keys[d.r.randrange(len(keys))]
        d.bl(p, sz * d.r.uniform(0.7, 1.25), key, sub=sub if d.lod == 0 else 0, sc=(1, flat, 1), jit=0.2)


def trunk(d, h, r, key, bend=(0.0, 0.0), branches=()):
    sg = (8, 6, 4)[d.lod]
    top = (bend[0], h, bend[1])
    d.tb((0, 0, 0), (bend[0] * 0.4, h * 0.5, bend[1] * 0.4), r, sg, key, r1=r * 0.82)
    d.tb((bend[0] * 0.4, h * 0.5, bend[1] * 0.4), top, r * 0.82, sg, key, r1=r * 0.6)
    if d.lod < 2:
        for b in branches[:(len(branches), 3, 0)[d.lod]]:
            d.tb(top, b, r * 0.45, max(4, sg - 3), key, r1=r * 0.18)
        d.tb((0, 0.1, 0), (r * 2.2, 0.05, r * 0.8), r * 0.35, 4, key, r1=0.04)   # корневые лапы
        d.tb((0, 0.1, 0), (-r * 1.8, 0.05, -r * 1.3), r * 0.3, 4, key, r1=0.04)


def mulberry(d):
    trunk(d, 1.9, 0.26, "BarkGrey", (0.15, 0.0), [(1.4, 3.0, 0.5), (-1.2, 3.1, -0.4), (0.2, 3.2, -1.3)])
    crown(d, (0.1, 3.4, 0), 2.3, 1.5, 2.3, 55, GREENS, 0.5, lift=0.2)
    if d.lod == 0:
        for i in range(16):                                                  # ягоды
            a = d.r.uniform(0, 6.28)
            d.bl((math.cos(a) * 1.8, 2.5 + d.r.uniform(0, 0.8), math.sin(a) * 1.8), 0.06, "GrapeDark", sub=0)


def chinar(d):
    trunk(d, 3.4, 0.42, "BarkGrey", (0.2, 0.1), [(2.0, 5.2, 0.6), (-1.8, 5.0, -0.5), (0.3, 5.6, -1.9), (-0.4, 5.3, 1.8)])
    if d.lod == 0:
        for i in range(5):                                                   # светлые пятна отслоившейся коры
            d.bx((d.r.uniform(-0.2, 0.2), 0.7 + i * 0.6, 0.38 - i * 0.01), (0.22, 0.3, 0.05), "Cream")
    crown(d, (0.2, 5.4, 0.1), 3.4, 2.3, 3.4, 80, ("Leaf", "LeafBright", "LeafOlive", "Leaf"), 0.6, lift=0.1)


def apricot(d):
    trunk(d, 1.5, 0.2, "WoodDark", (0.25, 0.0), [(1.3, 2.6, 0.3), (-1.0, 2.5, -0.5), (0.2, 2.8, 1.1)])
    crown(d, (0.2, 2.9, 0), 2.0, 1.2, 2.0, 60, ("RosePink", "Cream", "RosePink", "Cream", "LeafBright", "Leaf"), 0.38, lift=0.2)


def willow(d):
    trunk(d, 2.4, 0.3, "BarkGrey", (0.0, 0.0), [(1.8, 3.6, 0.0), (-1.6, 3.5, 0.4), (0.2, 3.7, -1.7)])
    crown(d, (0, 4.0, 0), 2.2, 0.9, 2.2, 30, ("LeafOlive", "LeafSilver"), 0.5)
    n = (36, 14, 6)[d.lod]
    for i in range(n):                                                       # свисающие пряди
        a = 6.28 * i / n + d.r.uniform(-0.1, 0.1)
        rr = d.r.uniform(1.4, 2.5)
        ln = d.r.uniform(1.8, 3.0)
        d.bx((math.cos(a) * rr, 3.9 - ln / 2, math.sin(a) * rr), (0.09, ln, 0.09), d.r.choice(("LeafOlive", "LeafSilver", "LeafBright")))


def cypress(d):
    d.tb((0, 0, 0), (0, 0.5, 0), 0.15, 5, "WoodDark", r1=0.1)
    n = (9, 5, 3)[d.lod]
    for i in range(n):
        t = i / (n - 1)
        r = 0.95 * (1 - t) ** 0.55 + 0.2
        for j in range(3 if d.lod == 0 else 1):
            a = 2.1 * j + i
            d.bl((math.cos(a) * r * 0.3, 0.8 + t * 4.4, math.sin(a) * r * 0.3), r * (0.75 if d.lod == 0 else 1.0), d.r.choice(("LeafDeep", "Leaf")), sub=0, sc=(1, 1.6, 1), jit=0.18)


def pomegranate(d):
    for i in range(5):
        a = i * 1.26
        d.tb((0, 0, 0), (math.cos(a) * 0.5, 1.1, math.sin(a) * 0.5), 0.05, 4, "WoodDark", r1=0.025)
    crown(d, (0, 1.2, 0), 1.2, 0.8, 1.2, 40, ("Leaf", "LeafBright", "LeafDeep"), 0.3, flat=0.7, lift=0.1)
    if d.lod == 0:
        for i in range(14):                                                  # плоды-гранаты и оранжево-красные цветки
            a = d.r.uniform(0, 6.28)
            rr = d.r.uniform(0.5, 1.15)
            d.bl((math.cos(a) * rr, 0.9 + d.r.uniform(0, 0.9), math.sin(a) * rr), 0.09, "RoseRed" if i % 3 else "Marigold", sub=0)


def judas(d):
    trunk(d, 1.7, 0.2, "WoodDark", (-0.2, 0.0), [(1.2, 2.7, 0.4), (-1.3, 2.6, -0.3), (0.0, 2.8, 1.2)])
    crown(d, (-0.1, 3.0, 0), 1.9, 1.2, 1.9, 55, ("FlowerPurple", "RosePink", "FlowerPurple", "Leaf"), 0.36, lift=0.2)


TREES = {"Mulberry": mulberry, "Chinar": chinar, "Apricot": apricot, "Willow": willow, "Cypress": cypress,
         "Pomegranate": pomegranate, "Judas": judas}


def patch(d, n, kinds, rad, stem_h, head_r, head_flat=1.0, stem_key="LeafBright", base=("Leaf", "LeafDeep")):
    """Цветочное пятно: подушка зелени и n стеблей с головками."""
    d.bl((0, 0.12, 0), rad * 0.95, base[0], sub=0, sc=(1, 0.28, 1), jit=0.2)
    if d.lod == 0:
        d.bl((rad * 0.3, 0.1, -rad * 0.2), rad * 0.6, base[1], sub=0, sc=(1, 0.3, 1), jit=0.2)
    n = max(4, int(n * (1.0, 0.5, 0.25)[d.lod]))
    for i in range(n):
        a = d.r.uniform(0, 6.28)
        rr = rad * math.sqrt(d.r.random()) * 0.92
        h = stem_h * d.r.uniform(0.75, 1.15)
        x, z = math.cos(a) * rr, math.sin(a) * rr
        if d.lod == 0:
            d.bx((x, h / 2, z), (0.02, h, 0.02), stem_key)
        d.bl((x, h, z), head_r * d.r.uniform(0.8, 1.2), d.r.choice(kinds), sub=0, sc=(1, head_flat, 1), jit=0.15)


FLOWERS = {
    "Tulips": lambda d: patch(d, 22, ("RoseRed", "FlowerYellow", "Marigold", "RosePink"), 0.6, 0.45, 0.08, 1.5),
    "Iris": lambda d: patch(d, 16, ("FlowerPurple", "Lavender", "FlowerPurple"), 0.6, 0.65, 0.09, 1.2),
    "Poppies": lambda d: patch(d, 22, ("PoppyRed", "PoppyRed", "RoseRed"), 0.65, 0.5, 0.09, 0.7),
    "Hollyhock": lambda d: patch(d, 8, ("RosePink", "Cream", "AdrasPink", "RoseRed"), 0.4, 1.5, 0.1, 1.0, stem_key="Leaf"),
    "Chrysanthemum": lambda d: patch(d, 26, ("FlowerYellow", "Cream", "Marigold"), 0.65, 0.34, 0.11, 0.8),
    "RoseBush": lambda d: patch(d, 22, ("RosePink", "RoseRed", "Cream"), 0.7, 0.7, 0.09, 1.0, stem_key="LeafDeep"),
    "Lavender": lambda d: patch(d, 30, ("Lavender", "FlowerPurple"), 0.6, 0.5, 0.06, 2.2, stem_key="LeafSilver", base=("LeafSilver", "Leaf")),
}


def export_all():
    written = []
    for table in (TREES, FLOWERS):
        for name, fn in table.items():
            col = fresh_col("Flora")
            objs = []
            for lod in range(3):
                d = D(lod=lod, seed=zlib.crc32(f"Flora_{name}".encode()))
                fn(d)
                objs.append(d.finish_obj(f"SM_Flora_{name}_LOD{lod}", col))
            path = os.path.join(OUT_DIR, f"SM_Flora_{name}.fbx")
            L.export_fbx(objs, path)
            written.append((name, [tris(o) for o in objs]))
    print("EXPORTED", len(written))
    for w in written:
        print("  ", w)


if __name__ == "__main__":
    args = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    if args and args[0] == "export":
        export_all()
