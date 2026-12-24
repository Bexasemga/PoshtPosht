"""Одежда по сезону поверх готовых людей: зимой ватные чапаны, стёганые куртки, пальто, меховые шапки, пуховые платки; летом соломенные шляпы; зонты.

Blender -b -P generate_wear.py -- export [Имя…]   -> Assets/_Project/Art/Models/Wear/WN_<Имя>.fbx (скелет + SM_<Имя>_Winter_LOD0/1, SM_<Имя>_Summer), SM_Umbrella_Sun/Rain.fbx
Blender -b -P generate_wear.py -- render <файл.png> winter|summer Имя…

Скелет тот же, что у SK_<Имя>, поэтому в игре вещь надевается на кости человека по именам (App/SeasonWear). Мерки берутся у Figure:
вещь строится теми же кольцами с бОльшим отступом, веса те же — ткань не расходится с телом ни в одной позе.
"""
import math
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import bpy  # noqa: E402
from mathutils import Vector  # noqa: E402

import generate_characters as Ch  # noqa: E402
import posht_lib as L  # noqa: E402
import posht_people as PP  # noqa: E402
from posht_people import lerp, se, sm, wmix  # noqa: E402

H = {"Head": 1.0}
# верх, стиль, головной убор, цвет меха/убора, шарф
WINTER = {
    "Hero": ("Olive", "puffer", "hood", "Olive", "ClothRed"),
    "SaidAka": ("MarketBlue", "chapan", "telpak", "DoppiBlack", None),
    "FruitSeller": ("WoodDark", "puffer", "ushanka", "HairBrown", None),
    "SpiceSeller": ("Bordo", "puffer", "knit", "CapGrey", "Burlap"),
    "Opa": ("Bordo", "coat", "shawl", "ClothWhite", None),
    "Student": ("Cobalt", "puffer", "knit", "ClothRed", "ClothRed"),
    "Tourist": ("Orange", "puffer", None, None, "ClothBlue"),
    "Restaurateur": ("CapGrey", "coat", "telpak", "HairGrey", None),
    "BuyerM": ("ShoeDark", "puffer", "hood", "ShoeDark", "CapGrey"),
    "BuyerF": ("Terracotta", "coat", "knit", "Cream", "Cream"),
    "Porter": ("ClothBlue", "puffer", "hood", "ClothBlue", None),
    "Elder": ("AdrasPurple", "chapan", "telpak", "HairBrown", None),
    "Kelin": ("ClothWhite", "coat", "shawl", "RosePink", None),
    "Aka": ("VestBrown", "coat", "ushanka", "DoppiBlack", None),
    "Boy": ("ClothBlue", "puffer", "knit", "Orange", "Orange"),
    "Girl": ("RoseRed", "puffer", "knit", "ClothWhite", "ClothWhite"),
    "Granny": ("Velvet", "coat", "shawl", "HairGrey", None),
    "Granny2": ("WoodDark", "coat", "shawl", "Cream", None),
    "Businessman": ("CapGrey", "coat", "ushanka", "DoppiBlack", "Bordo"),
    "Youth": ("DoppiBlack", "puffer", "hood", "DoppiBlack", None),
    "YoungWoman": ("Cream", "coat", "knit", "Terracotta", "Terracotta"),
    "ElderWhite": ("ClothGreen", "chapan", "telpak", "HairGrey", None),
    "Uncle": ("WoodMid", "puffer", "ushanka", "HairBrown", None),
    "Worker": ("Orange", "puffer", "hood", "Orange", None),
    "Hipster": ("Olive", "coat", "knit", "ClothYellow", "ClothYellow"),
    "Vendor2": ("ClothGreen", "puffer", "shawl", "ClothWhite", None),
    "Dorvoz": ("ClothRed", "chapan", None, None, None),
    "Smith": ("WoodDark", "puffer", "ushanka", "DoppiBlack", None),
    "Boy2": ("Bordo", "puffer", "knit", "CapGrey", "CapGrey"),
}
STRAW = ("Student", "BuyerF", "YoungWoman", "Girl", "Boy", "Hipster", "Businessman", "Uncle", "Restaurateur")


class Wear(PP.Figure):
    def __init__(self, spec, q, maps):
        super().__init__(spec, q, Ch.J, maps)
        self.trim = None

    def fur(self, a, z, k=.006):
        """Пушистость: мелкие волны, чтобы мех не был гладкой трубой."""
        return k * (math.sin(11 * a + 40 * z) * .5 + math.sin(17 * a - 63 * z) * .35 + math.sin(29 * a + 90 * z) * .25)

    def coat(self, color, style):
        b, sp = self.b, self.sp
        lay = self.ADRAS if style == "chapan" else {}
        col, tile = self.wear(color, lay)
        chap, dress = bool(sp.chapan), bool(self.fem and sp.dress)
        base = .044 if chap else (.026 if dress else (.036 if (sp.vest or sp.apron) else .026))
        if sp.apron or sp.backpack or sp.camera:                            # лямки и завязки фартука остаются под вещью
            base = max(base, .046)
        self.base = base
        step = .062 if style == "puffer" else (.10 if style == "chapan" else 0)
        puff = {"puffer": .013, "chapan": .005}.get(style, 0)
        quilt = lambda z: puff * (abs(math.sin(math.pi * z / step)) ** .6 - .5) if step else 0.0
        soft = lambda a: .0025 * math.sin(5 * a + .7)
        rows = 26 if step else 12
        self.shell(1.0, 1.432, lambda z: base * (1 - .45 * sm(1.36, 1.43, z)) + quilt(z), col, tile, rows=rows, fold=soft, lip=False)
        # полы: у платья и чапана — та же форма, что у них, но шире; у остальных — до середины бедра
        top = 1.03
        bot = (.385 if chap else (.45 if self.child else .40)) if self.robe else (.60 if style != "puffer" else .72)
        ref = .40 if chap else (.43 if self.child else .36)
        folds = 7 if chap else 11
        seg, zr = b.n(40, 12), b.n(22 if step else 12, 5)
        t0 = 1.03 if chap else 1.05

        def pt(a, t, off=0.0):
            z = lerp(top, bot, t)
            wt, dt, ct = self.torso_at(max(z, .88))
            if self.robe:
                q = max(0.0, min(1.05, (t0 - z) / (t0 - ref)))
                wb, db = (.50, .37) if chap else (.56, .46)
                k = .86 if self.child else 1.0
                e = sm(0, 1, q) ** .8 if chap else q ** .75
                w = lerp(wt + .03, max(wt + .03, wb * k + self.bel), e)
                d = lerp(dt + .03, max(dt + .03, db * k + self.bel * 1.4), e)
                amp = (.010 if chap else .020) * q ** 1.2
                f = amp * math.sin(folds * a + 1.3 * math.sin(a)) + amp * .35 * math.sin((folds * 2 + 1) * a) + lerp(base, .026, sm(0, .3, t))
            else:
                w, d = lerp(wt, .43 * self.bw + self.bel, t ** .8), lerp(dt, .33 + self.bel * 1.5, t ** .8)
                f = base + .006 * t * math.sin(6 * a + .6)
            f += quilt(z) + off
            x, y = se(a, w + 2 * f, d + 2 * f, 2.3)
            return Vector((x, y + lerp(ct, .010, t), z))

        def wt_(p):
            t = max(0.0, min(1.0, (t0 - p.z) / (t0 - ref)))
            lw = .72 * t ** 1.15
            sl = sm(-.13, .13, p.x)
            kn = sm(.55, .36, p.z) * .22
            return wmix(("Hips", 1 - lw), ("LeftUpLeg", lw * sl * (1 - kn)), ("LeftLeg", lw * sl * kn), ("RightUpLeg", lw * (1 - sl) * (1 - kn)), ("RightLeg", lw * (1 - sl) * kn))
        an = [2 * math.pi * j / seg for j in range(seg)]
        b.loft([[pt(a, i / zr) for a in an] for i in range(zr + 1)], wt_, col, tile=tile)
        b.loft([[pt(a, 1.0) for a in an], [pt(a, 1.0, -.016) for a in an], [pt(a, .8, -.014) for a in an]], wt_, b.key("ShoeDark"), flip=False)
        # борт: широкая планка по центру, пуговицы или молния; у чапана — тесьма
        edge = b.key({"puffer": "ShoeDark", "chapan": sp.sash or "Gold"}.get(style, color))
        hw = {"puffer": .012, "chapan": .030}.get(style, .045)
        r = []
        zs = [lerp(1.425, 1.03, i / 10) for i in range(11)]
        for z in zs:
            w, d, _ = self.torso_at(z)
            o = base * (1 - .45 * sm(1.36, 1.43, z)) + (quilt(z) if style != "puffer" else .004)
            r.append([self.ring(z, o + e, seg=1, a0=x / (w * .5), a1=x / (w * .5) + .001)[0] for x, e in ((-hw, -.004), (-hw * .85, .007), (hw * .85, .007), (hw, -.004))])
        for i in range(1, 9):
            t = i / 8 * .99
            r.append([pt(x / .22, t, e) for x, e in ((-hw, -.004), (-hw * .85, .007), (hw * .85, .007), (hw, -.004))])
        b.loft(r, lambda p: self.torso_w(p) if p.z > 1.03 else wt_(p), edge, closed=False, two=True)
        if style == "coat" and b.q > .5:
            for z in (1.33, 1.22, 1.11, 1.0, .89):
                p = self.ring(z, base + .010, seg=1, a0=.10, a1=.101)[0] if z >= 1.03 else pt(.10, (top - z) / (top - bot), .010)
                b.ellipsoid(p, (.012, .006, .012), self.torso_w(p) if z > 1.03 else wt_(p), b.key("Leather" if color != "WoodDark" else "Gold"), 8, 4)
        if style == "chapan":                                               # пояс-платок
            self.belbog("ClothRed" if color != "AdrasPurple" else "Gold", base + .012)
        elif style == "coat" and self.fem:
            k = b.key("ShoeDark" if color not in ("WoodDark", "Velvet") else "HairBrown")
            self.shell(1.058, 1.090, base + .008, k, rows=3)
        if style != "chapan" and b.q > .5:                                  # карманы
            for sd in (1, -1):
                p = [[pt(sd * a, t, o) for a in (.62, .74, .86, .98)] for t, o in ((.12, .001), (.13, .008), (.20, .008), (.21, .001))]
                b.loft(p, wt_, col, closed=False, two=True)

    def sleeves(self, color, style, side):
        b, sp, J = self.b, self.sp, self.J
        col, tile = self.wear(color, self.ADRAS if style == "chapan" else {})
        P = "Left" if side > 0 else "Right"
        k = .86 if self.fem else 1.0
        k *= .92 if self.child else (self.bw if self.bw > 1 else 1.0)
        js = [Vector((J[n][0] * side, J[n][1], J[n][2])) for n in ("Arm", "ForeArm", "Hand")]
        dx = .034 if (self.fem or self.child) else .026
        js[0] = js[0] + Vector((-side * dx, 0, -.006))
        js[1] = js[1] + Vector((-side * dx * .55, 0, 0))
        L1 = (js[1] - js[0]).length
        LT = L1 + (js[2] - js[1]).length

        def w(t):
            e = sm(L1 - .05, L1 + .05, t)
            h = sm(LT - .03, LT + .012, t) * .7
            sh = sm(.03, -.05, t) * .55
            return wmix((P + "Shoulder", sh), (P + "Arm", (1 - e) * (1 - sh)), (P + "ForeArm", e * (1 - h)), (P + "Hand", e * h))
        big = 1.18 if sp.chapan else 1.0
        up = [(-.044, .020), (-.034, .046), (-.018, .062), (.004, .070), (.03, .073)]
        n = 22 if style == "puffer" else 10
        end = LT - .004
        up += [(lerp(.05, end - .02, i / n), lerp(.074, .064, i / n)) for i in range(n + 1)]
        rad = []
        for t, r in up:
            g = r * k * lerp(1.0, big, sm(0, .1, t))
            if style == "puffer" and t > .03:
                g += .009 * (abs(math.sin(math.pi * t / .062)) ** .6 - .5)
            else:
                g *= 1 + .035 * math.sin(t * 80) * sm(.05, .12, t)
            rad.append((g * (.95 if t < .05 else 1), g * 1.03))
        pts = [self.path(js, max(t, 0.0)) + Vector((-side * .055 * sm(.03, -.044, t), 0, -min(t, 0.0) * .72)) for t, _ in up]
        self.limb(pts, rad, [w(t) for t, _ in up], col, tile, n=16, cap0=True)
        re = rad[-1][0]
        cuff = b.key({"puffer": "ShoeDark", "chapan": sp.sash or "Gold"}.get(style, self.trim or color))
        ts = (end - .034, end - .028, end + .004, end + .006, end - .01)
        self.limb([self.path(js, t) for t in ts], [(re - .004,) * 2, (re + .006,) * 2, (re + .006,) * 2, (re - .016,) * 2, (re - .022,) * 2], [w(t) for t in ts], cuff, n=16)

    def around_neck(self, key, rows, amp=.0, fold=.004):
        """Кольцо вокруг шеи: (z, ширина, глубина, сдвиг)."""
        b = self.b
        n = b.n(64 if amp else 30, 12)
        rr, ws = [], []
        for z, w_, d_, y in rows:
            r = []
            for j in range(n):
                a = 2 * math.pi * j / n
                f = self.fur(a, z, amp) if amp else fold * math.sin(3 * a + z * 90)
                x_, y_ = se(a, w_ + 2 * f, d_ + 2 * f, 2.1)
                r.append(Vector((x_, y_ + y, z + (fold * math.sin(2 * a + z * 50) if not amp else 0) - .012 * math.cos(a))))
            rr.append(r)
            t = sm(1.40, 1.48, z)
            ws.append(wmix(("Spine1", 1 - t), ("Neck", t)))
        b.loft(rr, ws, key)

    def scarf_wool(self, color):
        b = self.b
        k = b.key(color)
        self.around_neck(k, ((1.400, .24, .22, .006), (1.405, .268, .252, .004), (1.425, .282, .268, .002), (1.448, .272, .262, .002), (1.462, .250, .240, .002), (1.470, .262, .254, .000),
                             (1.488, .262, .256, .000), (1.500, .238, .232, .002), (1.498, .20, .20, .004)))
        for x0, ln, a in ((.045, .27, .10), (.075, .21, .24)):              # концы на груди
            r = []
            for i in range(8):
                t = i / 7
                z = 1.42 - ln * t
                p = self.ring(z, self.base + .024 + .006 * math.sin(6 * t), seg=1, a0=a, a1=a + .001)[0]
                r.append([p + Vector((dx, dy, 0)) for dx, dy in ((-.030, .008), (-.024, -.004), (.024, -.004), (.030, .008))])
            b.loft(r, self.torso_w, k, closed=False, two=True)

    def head_ring(self, z, w_, d_, tilt=-.06, y=.008, pw=2.15, fur=0.0, n=34, fn=None):
        out = []
        n = self.b.n(72 if fur else n, 12)
        for j in range(n):
            a = 2 * math.pi * j / n
            f = self.fur(a, z, fur) if fur else 0.0
            x_, y_ = se(a, w_ + 2 * f, d_ + 2 * f, pw)
            out.append(Vector((x_, y + y_, z + tilt * y_ + (fn(a) if fn else 0.0))))
        return out

    def hood_shell(self, key, off, a_top, a_low, edge=None, drop=0.0):
        """Капюшон или платок: оболочка с полюсом «вперёд», край огибает лицо."""
        b = self.b
        seg, rows = b.n(34, 12), b.n(12, 5)
        r = []
        C = self.C + Vector((0, .006, .004))
        for i in range(rows + 1):
            t = i / rows
            row = []
            for j in range(seg):
                a = 2 * math.pi * j / seg
                ph = lerp(math.radians(a_top if math.cos(a) > 0 else a_low), math.pi - .02, t)
                u = Vector((math.sin(ph) * math.sin(a), -math.cos(ph), math.sin(ph) * math.cos(a)))
                p = C + (self.head_pt(u) - self.C)
                p += (p - C).normalized() * (off + .003 * math.sin(5 * a + 4 * t) * sm(.1, .4, t) - .012 * sm(.05, 0, t))
                dn = sm(-.35, -.95, math.cos(a)) * sm(0, .5, t)
                p.z -= (.045 + drop) * dn * math.sin(math.pi * min(1, t * 1.2))
                row.append(p)
            r.append(row)
        b.loft(r, lambda p: wmix(("Head", 1 - .6 * sm(1.50, 1.44, p.z)), ("Neck", .6 * sm(1.50, 1.44, p.z))), key, cap1=True)
        if edge is not None:
            pts = [r[1][j % seg] * .6 + r[0][j % seg] * .4 + Vector((0, -.006, 0)) for j in range(seg + 1)]
            b.tube(pts, [.015 + self.fur(j, .3, .004) for j in range(seg + 1)], H, edge, seg=7, cap=False)

    def shawl(self, color):
        """Пуховый платок: на голове поверх румола и углом на плечах, с бахромой."""
        b = self.b
        k = b.key(color)
        self.hood_shell(k, .031, 60, 64, drop=.01)
        self.around_neck(k, ((1.40, .24, .22, .006), (1.415, .270, .256, .004), (1.445, .262, .252, .002), (1.475, .232, .236, .004), (1.495, .205, .215, .006)), fold=.005)
        low = lambda a: -.085 * sm(.35, -1, math.cos(a)) - .02 * math.cos(2 * a)
        off = lambda z: lerp(max(.088, self.base + .040), max(.050, self.base * .6 + .026), sm(1.25, 1.42, z))
        self.shell(1.255, 1.438, off, k, rows=8, fold=lambda a: .006 * math.sin(7 * a), zf0=low)
        if b.q > .5:                                                          # бахрома
            n = 54
            for i in range(n):
                a = 2 * math.pi * i / n
                p = self.ring(1.257, off(1.257), seg=1, a0=a, a1=a + .001, zf=low)[0]
                b.tube([p, p + Vector((0, 0, -.022)), p + Vector((.004 * math.sin(i * 2.1), .003, -.045))], [.0032, .0028, .0012], self.torso_w(p), k, seg=4)

    def headwear(self, kind, color):
        b = self.b
        if kind == "shawl":
            return self.shawl(color)
        if kind == "hood":
            return self.hood_shell(b.key(color), .040, 66, 70, edge=b.key("HairBrown" if color != "Orange" else "HairGrey"))
        k, R = b.key(color), self.head_ring
        if kind == "telpak":                                                # высокая меховая шапка
            b.loft([R(1.676, .236, .256, fur=1e-9), R(1.672, .286, .306, fur=.007), R(1.700, .300, .318, fur=.008), R(1.745, .300, .316, fur=.008), R(1.790, .290, .304, fur=.008), R(1.822, .262, .274, fur=.008),
                    R(1.842, .19, .20, fur=.006), R(1.846, .08, .09, fur=1e-9)], [H] * 8, k, cap1=True)
        elif kind == "ushanka":
            top = b.key("Leather" if color == "HairBrown" else "ShoeDark")
            b.loft([R(1.700, .270, .290), R(1.755, .272, .290), R(1.800, .252, .266), R(1.826, .19, .20), R(1.834, .08, .09)], [H] * 5, top, cap1=True)
            b.loft([R(1.668, .236, .256, fur=1e-9), R(1.664, .284, .304, fur=.007), R(1.690, .298, .318, fur=.008), R(1.722, .296, .314, fur=.008), R(1.738, .268, .286, fur=1e-9)], [H] * 5, k)
            for sd in (1, -1):                                               # опущенные уши
                r = []
                for i in range(7):
                    t = i / 6
                    hw = .052 * (1 - .45 * sm(.55, 1, t))
                    z = 1.690 - .175 * t
                    x = .134 + .004 * math.sin(math.pi * t) - .012 * sm(.6, 1, t)
                    r.append([Vector((sd * (x + dx + self.fur(ay * 40 + z * 9, z, .003)), .012 + ay * (hw / .05), z)) for dx, ay in ((-.010, -.046), (.004, -.052), (.016, -.03), (.019, 0), (.016, .03), (.004, .052), (-.010, .046))])
                b.loft(r, [H] * 7, k, cap0=True, cap1=True)
        elif kind == "knit":
            n = 40

            def K(z, w_, d_, amp):
                out = self.head_ring(z, w_, d_, n=n)
                return [p + Vector((p.x, p.y - .008, 0)).normalized() * (amp * (1 if j % 2 else -1)) for j, p in enumerate(out)]
            am = .0022 if b.q > .5 else 0
            b.loft([K(1.668, .240, .260, 0), K(1.664, .272, .292, am), K(1.672, .286, .306, am), K(1.712, .286, .306, am), K(1.720, .272, .290, am)], [H] * 5, k)
            b.loft([K(1.712, .270, .288, am), K(1.760, .268, .284, am), K(1.800, .238, .250, am), K(1.828, .17, .18, am), K(1.840, .07, .075, 0)], [H] * 5, k, cap1=True)
            if self.child or self.fem:
                c = Vector((0, .008, 1.866))
                b.ellipsoid(c, (.036, .036, .034), H, b.key("ClothWhite" if color != "ClothWhite" else "RosePink"), 12, 8, fn=lambda u, p: p * (1 + .10 * math.sin(13 * u.x + 5) * math.sin(15 * u.y + 3) * math.cos(12 * u.z)))

    def winter(self):
        color, style, hat, hc, scarf = WINTER[self.sp.name]
        self.trim = "HairBrown" if style == "coat" and self.fem and color != "WoodDark" else None
        self.coat(color, style)
        for s in (1, -1):
            self.sleeves(color, style, s)
        if scarf:
            self.scarf_wool(scarf)
        elif hat != "shawl":                                                # меховой ворот
            self.around_neck(self.b.key(hc or "HairBrown") if hat != "hood" else self.b.key("HairBrown"),
                             ((1.385, .25, .21, .012), (1.392, .300, .262, .012), (1.415, .318, .282, .012), (1.445, .300, .272, .014), (1.462, .262, .244, .016), (1.458, .21, .20, .014)), amp=.007)
        if hat:
            self.headwear(hat, hc)
        return self.b

    def summer(self):
        b, R = self.b, self.head_ring
        k = b.key("Burlap")
        wv = lambda a: .012 * math.cos(2 * a) + .004 * math.sin(3 * a)
        big = 1.18 if self.fem else 1.0
        b.loft([R(1.690, .244, .264), R(1.694, .272, .292), R(1.735, .270, .288), R(1.782, .250, .264), R(1.806, .20, .21), R(1.802, .10, .115)], [H] * 6, k, cap1=True)
        b.loft([R(1.698, .264, .284), R(1.696, .36 * big, .39 * big, fn=wv), R(1.684, .455 * big, .485 * big, fn=wv), R(1.679, .455 * big, .485 * big, fn=wv), R(1.689, .36 * big, .39 * big, fn=wv), R(1.692, .25, .27)], [H] * 6, k)
        b.loft([R(1.700, .270, .290), R(1.702, .278, .298), R(1.730, .277, .296), R(1.732, .268, .288)], [H] * 4, b.key("ClothRed" if self.fem else "WoodDark"))
        return b


def build(col, name, kind, q):
    spec = Ch.ROSTER[name]
    f = Wear(spec, q, (Ch.ADRAS, Ch.SHIRT_TEX, Ch.PANTS_TEX))
    getattr(f, kind)()
    return f.b.build(col, f"SM_{name}_{kind.capitalize()}", spec.height / 1.75)


def umbrella(col, rain):
    """Зонт: купол из 8 клиньев с провисом между спиц, трость, ручка. Начало — в ладони."""
    b = PP.Body(1.0)
    c1, c2 = (("Cobalt", "Cobalt") if rain else ("ClothWhite", "RosePink"))
    n, top, R = 48, 1.02, .52
    k1, k2 = b.key(c1), b.key(c2)

    def pt(a, t, o=0.0):
        s = abs(math.sin(4 * a))
        r = R * math.sin(t * 1.25) / math.sin(1.25) * (1 - .055 * s * t * t)
        z = top - .25 * (1 - math.cos(t * 1.25)) / (1 - math.cos(1.25)) + .022 * s * t * t + o
        return Vector((r * math.cos(a), r * math.sin(a), z))
    rings = [[pt(2 * math.pi * j / n, max(.02, i / 9)) for j in range(n)] for i in range(10)]
    b.loft(rings, ["r"] * 10, lambda i, j: k1 if (j // 6) % 2 else k2, two=True, cap0=True)
    if not rain:
        b.loft([[pt(2 * math.pi * j / n, 1, o) for j in range(n)] for o in (.002, -.022)], ["r"] * 2, b.key("Gold"), two=True)
    m = b.key("Metal")
    b.tube([(0, 0, -.10), (0, 0, top - .01)], .0055, "r", m, seg=8)
    b.tube([(0, 0, top - .01), (0, 0, top + .05)], [.006, .003], "r", m, seg=8)
    for i in range(8):
        a = math.pi / 4 * i
        b.tube([pt(a, t, -.006) for t in (.05, .35, .7, 1.0)], .0028, "r", m, seg=5)
        b.tube([Vector((0, 0, top - .30)), pt(a, .5, -.008)], .0024, "r", m, seg=5)
    w = b.key("WoodDark")
    b.tube([(0, 0, .04), (0, 0, -.10), (0, -.012, -.135), (0, -.035, -.145), (0, -.052, -.128), (0, -.054, -.105)], .011, "r", w, seg=9)
    ob = b.build(col, "SM_Umbrella_" + ("Rain" if rain else "Sun"), 1.0)
    ob.vertex_groups.clear()
    return ob


def export(only):
    import export_assets as X
    for name in Ch.ROSTER:
        if only and name not in only:
            continue
        col = X.fresh_col("Wear")
        rig = Ch.build_armature(col, Ch.ROSTER[name], Ch.ROSTER[name].height / 1.75)
        objs = [rig]
        for kind, q, lod in (("winter", .85, "_LOD0"), ("winter", .36, "_LOD1")) + ((("summer", .7, ""),) if name in STRAW else ()):
            ob = build(col, name, kind, q)
            ob.name = ob.data.name = f"SM_{name}_{kind.capitalize()}{lod}"
            ob.parent = rig
            ob.modifiers.new("Armature", "ARMATURE").object = rig
            objs.append(ob)
        X.export(objs, f"Wear/WN_{name}.fbx")
        print("WEAR", name, [len(o.data.polygons) for o in objs[1:]])
    if not only:
        for rain in (False, True):
            col = X.fresh_col("Wear")
            X.export([umbrella(col, rain)], f"Wear/SM_Umbrella_{'Rain' if rain else 'Sun'}.fbx")


def render(path, kind, names):
    import render_previews as R
    bpy.ops.wm.read_factory_settings(use_empty=True)
    col = L.reset_collection("Wear")
    for i, n in enumerate(names):
        root, rig, body = Ch.build_character(col, Ch.ROSTER[n])
        ob = build(col, n, kind, .85) if (kind == "winter" or n in STRAW) else None
        x = (i - (len(names) - 1) / 2) * .8
        root.location = (x, 0, 0)
        if ob:
            ob.location = (x, 0, 0)
    sc = bpy.context.scene
    sc.render.engine = "BLENDER_EEVEE" if "BLENDER_EEVEE" in {e.identifier for e in bpy.types.RenderSettings.bl_rna.properties["engine"].enum_items} else "BLENDER_EEVEE_NEXT"
    w = bpy.data.worlds.new("W")
    w.use_nodes = True
    w.node_tree.nodes["Background"].inputs[0].default_value = (.75, .82, .9, 1)
    w.node_tree.nodes["Background"].inputs[1].default_value = .55
    sc.world = w
    sun = bpy.data.objects.new("Sun", bpy.data.lights.new("Sun", "SUN"))
    sun.data.energy = 3
    sun.rotation_euler = (math.radians(50), 0, math.radians(-35))
    col.objects.link(sun)
    cam = bpy.data.objects.new("Cam", bpy.data.cameras.new("Cam"))
    col.objects.link(cam)
    cam.data.lens = 60
    dist = max(3.6, .8 * len(names) * 1.75)
    cam.location = (dist * .28, -dist, 1.45)
    cam.rotation_euler = (Vector((0, 0, .98)) - Vector(cam.location)).to_track_quat("-Z", "Y").to_euler()
    sc.camera = cam
    sc.render.resolution_x, sc.render.resolution_y = 1800, 900
    sc.view_settings.view_transform = "Standard"
    sc.render.filepath = path
    bpy.ops.render.render(write_still=True)


if __name__ == "__main__":
    av = sys.argv[sys.argv.index("--") + 1:]
    if av[0] == "export":
        export(av[1:])
    else:
        render(av[1], av[2], av[3:])
