"""Утро и закрытие базара (2026-12-24): полные ящики и мешок в руках грузчиков, тележка дворника, ящики у машины.

Запуск: Blender -b -P generate_shift.py -- stats | export | render
Начало «Load_*» — середина дна: ящик держат перед собой (PorterWalker, дочерний «Load»).
"""
import math
import os
import random
import sys
import zlib

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from mathutils import Vector  # noqa: E402

import generate_feast as FE  # noqa: E402
import generate_metro as MM  # noqa: E402
import generate_props as P  # noqa: E402

PI2 = 2 * math.pi


def build(col, name, lod):
    d = MM.MT(lod=lod, seed=zlib.crc32(name.encode()))
    ASSETS[name][0](d)
    return d.finish_obj(f"SM_{name}_LOD{lod}", col)


def box(d, W=.54, H=.26, D=.38, wood="WoodLight"):
    """Реечный ящик: щели между досками, угловые бруски, верёвочные ручки."""
    lod = d.lod
    if lod == 2:
        d.bx((0, H / 2, 0), (W, H, D), wood)
        return
    for x in (-1, 1):
        for z in (-1, 1):
            d.bx((x * (W / 2 - .022), H / 2 + .008, z * (D / 2 - .022)), (.034, H + .016, .034), "WoodMid")
    n = 3
    for i in range(n):
        y = .045 + i * (H - .07) / (n - 1) * .98
        h = H / n - .018
        for z in (-1, 1):
            d.bx((0, y, z * D / 2), (W, h, .012), wood, yaw=(i - 1) * .35 * z)
        for x in (-1, 1):
            d.bx((x * W / 2, y, 0), (.012, h, D - .01), wood)
    for i in range(5):
        d.bx((-W / 2 + .06 + i * (W - .12) / 4, .008, 0), (.09, .014, D - .01), wood)
    if lod == 0:
        for x in (-1, 1):
            pts = [Vector((x * (W / 2 + .010 + .030 * math.sin(math.pi * t / 8)), H - .055 - .055 * math.sin(math.pi * t / 8), -.075 + .15 * t / 8)) for t in range(9)]
            for a, b in zip(pts, pts[1:]):
                d.tb(tuple(a), tuple(b), .008, 6, "Rope", cap=False)


def heap(d, keys, r, W=.50, D=.34, y0=.13, top=.13, sc=(1, 1, 1), stem=None):
    """Горкой: сетка со сдвигом, к середине выше."""
    rng = random.Random(d.lod * 0 + 7)
    lod = d.lod
    if lod == 2:
        d.sp((0, y0 + .06, 0), .18, keys[0], segs=8, rings=5, sc=(W / .36, .75, D / .36))
        return
    layers = 3 if lod == 0 else 1
    for L_ in range(layers):
        w, dd = W - 2 * r - L_ * r * 1.5, D - 2 * r - L_ * r * 1.5
        nx, nz = max(1, int(w / (2 * r)) + 1), max(1, int(dd / (2 * r)) + 1)
        for i in range(nx):
            for j in range(nz):
                x = (-w / 2 + w * i / max(1, nx - 1)) + rng.uniform(-.2, .2) * r
                z = (-dd / 2 + dd * j / max(1, nz - 1)) + rng.uniform(-.2, .2) * r
                y = y0 + .05 + L_ * r * 1.45 + rng.uniform(-.12, .12) * r + top * .25 * (1 - (x / W * 2) ** 2)
                k, q = rng.choice(keys), r * rng.uniform(.92, 1.08)
                d.sp((x, y, z), q, k, segs=(12, 8)[lod], rings=(8, 5)[lod], sc=sc)
                if lod == 0 and stem:
                    if stem == "star":                                         # плодоножка помидора
                        for a in range(5):
                            an = PI2 * a / 5 + i
                            d.face([Vector((x, y + q * .97 * sc[1], z)), Vector((x + math.cos(an - .3) * q * .22, y + q * .97 * sc[1], z + math.sin(an - .3) * q * .22)), Vector((x + math.cos(an) * q * .55, y + q * .86 * sc[1] + .003, z + math.sin(an) * q * .55)), Vector((x + math.cos(an + .3) * q * .22, y + q * .97 * sc[1], z + math.sin(an + .3) * q * .22))], d.k("Leaf"), out=Vector((0, 1, 0)))
                    else:
                        d.tb((x, y + q * .8 * sc[1], z), (x + .006, y + q * 1.22 * sc[1], z + .004), .003, 4, "Stem")


def b_tomato(d):
    box(d); heap(d, ["Tomato", "Tomato", "PepperRed"], .040, stem="star", sc=(1, .86, 1))


def b_apple(d):
    box(d, wood="WoodMid"); heap(d, ["AppleRed", "AppleRed", "AppleGreen"], .042, stem="stem", sc=(1, .92, 1))


def b_greens(d):
    """Зелень пучками, стоймя: стебли в перевязке, сверху облако листьев."""
    box(d)
    rng = random.Random(3)
    nx, nz = ((5, 3), (4, 2), (2, 1))[d.lod]
    for i in range(nx):
        for j in range(nz):
            x, z = -.20 + .40 * i / max(1, nx - 1), (-.12 + .24 * j / max(1, nz - 1)) if nz > 1 else 0
            lx, lz = x * .25 + rng.uniform(-.02, .02), z * .4
            for k in range((7, 3, 1)[d.lod]):
                a = PI2 * k / 7
                d.tb((x + math.cos(a) * .014, .10, z + math.sin(a) * .014), (x + lx + math.cos(a) * .05, .33, z + lz + math.sin(a) * .05), .005, 4, "CucumberLight", cap=False)
            if d.lod == 0:
                d.ring((x, .20, z), .020, .006, 8, "ClothRed", axis="y")
            for k in range((9, 4, 2)[d.lod]):
                a, q = rng.uniform(0, PI2), rng.uniform(0, .055)
                d.bl((x + lx + math.cos(a) * q, .36 + rng.uniform(-.03, .05), z + lz + math.sin(a) * q), rng.uniform(.034, .052), rng.choice(["LeafBright", "Leaf", "LeafDeep"]), sub=1, jit=.30)


def b_non(d):
    """Лоток с лепёшками, поставленными внахлёст."""
    box(d, H=.16)
    n = (9, 5, 3)[d.lod]
    for i in range(n):
        x = -.21 + .42 * i / (n - 1)
        with d.at((x, .19, 0), 90):
            segs = d.seg(28)
            R = [(0, .010), (.045, .008), (.058, .016), (.10, .026), (.132, .022), (.142, .004), (.128, -.012), (0, -.014)]
            for k in range(segs):
                a0, a1 = PI2 * k / segs, PI2 * (k + 1) / segs
                for (r0, h0), (r1, h1) in zip(R, R[1:]):
                    q = [Vector((math.cos(a) * r, .055 + math.sin(a) * r, h)) for a, r, h in ((a0, r0, h0), (a1, r0, h0), (a1, r1, h1), (a0, r1, h1))]
                    if r0 == 0:
                        q = q[1:]
                    if r1 == 0:
                        q = q[:3]
                    d.face(q, d.k("NonCenter" if r1 < .06 and h0 > 0 else "NonCrust"), out=Vector((0, 0, h0 + h1 + .001)))


def b_sack(d):
    """Мешок муки: перетянутое горло, складки."""
    n = d.seg(20)
    H = (12, 7, 4)[d.lod]
    def at(k, j):
        t, a = j / H, PI2 * k / n
        r = .19 * (math.sin(math.pi * min(1, t * .9 + .10)) ** .42) if t < .86 else .055 + .05 * (t - .86) / .14
        fold = 1 + .05 * math.sin(a * 5 + t * 6) * t + (.10 * math.sin(a * 9) if t > .72 else 0)
        return Vector((math.cos(a) * r * 1.25 * fold, .52 * t, math.sin(a) * r * .82 * fold))
    for j in range(H):
        for k in range(n):
            q = [at(k, j), at(k + 1, j), at(k + 1, j + 1), at(k, j + 1)]
            m = sum(q, Vector()) / 4
            d.face(q, d.k("Burlap" if j > 1 or d.lod else "ClothWhite"), out=Vector((m.x, .02, m.z)))
    d.ring((0, .445, 0), .066, .012, n, "Rope", axis="y")
    d.bx((0, .24, -.155), (.20, .11, .012), "ClothBlue")


def b_cart(d):
    """Тележка дворника: два бака, совок, метла в держателе, ведро, тряпка на ручке."""
    for x in (-.24, .24):
        FE.lathe(d, (x, .20, 0), [(.17, 0), (.20, .05), (.215, .55), (.235, .57), (.235, .60), (.20, .60), (.19, .55), (0, .50)], ["CrateGreen" if x < 0 else "Orange"] * 5 + ["Rubber", "Rubber"], d.seg(24))
        if d.lod == 0:
            for i in range(8):
                a = PI2 * i / 8
                d.tb((x + math.cos(a) * .206, .27, math.sin(a) * .206), (x + math.cos(a) * .217, .72, math.sin(a) * .217), .008, 5, "Leaf" if x < 0 else "ClothOrange", cap=False)
    d.bx((0, .185, 0), (1.0, .03, .46), "Metal")
    for x in (-.40, .40):
        d.wheel((x * 1.32, .16, -.10), .16, .04, d.seg(18), "Rubber", hub_key="Silver", hub_r=.05)
    d.tb((-.54, .16, -.10), (.54, .16, -.10), .014, 8, "Silver")
    for x in (-.42, .42):
        d.tb((x, .19, .20), (x, .95, .42), .016, 8, "Silver"); d.tb((x, .19, .20), (x, .02, .20), .016, 6, "Silver")
    d.tb((-.42, .95, .42), (.42, .95, .42), .018, 8, "Rubber")
    for i in range(6):                                                         # мусор: листья и бумага горкой
        a = i * 1.1
        d.bl((-.24 + math.cos(a) * .09, .80, math.sin(a) * .09), .07, ("Leaf", "Kuraga", "PaveLight")[i % 3], sub=1, jit=.3)
    d.tb((.10, .10, .27), (.16, 1.42, .33), .012, 6, "WoodLight"); d.cyl_y((.095, .02, .265), .10, .28, d.seg(10), "Rope", r1=.03)
    d.bx((-.12, .30, .27), (.30, .22, .02), "ClothRed"); d.tb((-.12, .40, .28), (-.12, 1.02, .33), .010, 6, "WoodMid")
    if d.lod < 2:
        d.bx((.20, .86, .432), (.22, .20, .012), "ClothYellow")


def b_van_load(d):
    """Выгруженное у машины: штабель полных ящиков и мешки (стоит на земле)."""
    for (x, y, z, yaw, f) in ((-.62, 0, 0, 3, b_tomato), (-.60, .29, .01, -4, b_tomato), (0, 0, .02, -2, b_apple), (.02, .30, 0, 6, b_greens), (.62, 0, -.02, 4, b_greens), (-.58, .59, 0, 2, b_apple), (.25, 0, .52, 14, b_non)):
        with d.at((x, y, z), yaw):
            f(d)
    for (x, z, yaw) in ((1.15, .02, 10), (1.22, .42, -30)):
        with d.at((x, 0, z), yaw):
            b_sack(d)


ASSETS = {"Load_Tomato": (b_tomato, 3, "shift"), "Load_Apple": (b_apple, 3, "shift"), "Load_Greens": (b_greens, 3, "shift"), "Load_Non": (b_non, 3, "shift"),
          "Load_Sack": (b_sack, 3, "shift"), "Sweeper_Cart": (b_cart, 3, "shift"), "Van_Load": (b_van_load, 3, "shift")}
LAYOUTS = {"shift": ([("Load_Tomato", -1.3, 0, 12), ("Load_Apple", -.5, 0, -8), ("Load_Greens", .3, 0, 6), ("Load_Non", 1.1, 0, -14), ("Load_Sack", 1.75, 0, 0), ("Sweeper_Cart", -1.6, -1.4, 150), ("Van_Load", .6, -1.3, 0)],
                     ((.4, 1.8, 3.6), (0, .3, -.4)), 32, 12.0)}


def _hook():
    P.ASSETS, P.LAYOUTS, P.RENDER_SUB, P.build = ASSETS, LAYOUTS, "shift", build


if __name__ == "__main__":
    _hook()
    args = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    cmd, rest = (args[0] if args else "stats"), (args[1:] or None)
    if cmd == "export":
        P.export_all(rest)
    elif cmd == "render":
        print("RENDERS", P.render(rest))
    else:
        P.stats(rest)
