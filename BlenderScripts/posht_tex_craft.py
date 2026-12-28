"""Рисованные узоры ремёсел (29.12): резной ганч (Arch/GanchCarve) и группа Cloth2 — сюзане, ковры, килим, курак.

Всё рисуется «кистью» Ink: мазок — цепочка кругов переменного радиуса, поэтому листья, завитки и бутоны живые, а не из формул-сеток.
Мотивы — по музейным образцам (ташкентский «палак», бухарская решётка роз, нуратинский куст, миндаль-«бодом», текинский гёль), рисунок свой.
"""
import math

import numpy as np

from posht_tex import Tex, _grid, _weave, aa, blur, fbm, fill, hexc, mix, sstep, vnoise

TAU = 2 * math.pi


class Ink:
    """Холст w×h пикселей на ux×uy единиц; Y сверху вниз. wrap — по каким осям узор замкнут."""

    def __init__(self, w, h, ux, uy, base, wrap=(False, False)):
        self.w, self.h, self.ux, self.uy, self.wrap = w, h, ux, uy, wrap
        self.img = np.zeros((h, w, 3)) + hexc(base)
        self.emb = np.zeros((h, w))
        self.kx, self.ky = w / ux, h / uy
        self.px = 1.0 / min(self.kx, self.ky)
        self.f = None

    def XY(self):
        y, x = np.mgrid[0:self.h, 0:self.w]
        return (x + 0.5) / self.kx, (y + 0.5) / self.ky

    # --- поле расстояний: копим фигуры одного цвета, потом заливаем разом
    def begin(self):
        self.f = np.full((self.h, self.w), 9.0)
        return self

    def dab(self, x, y, r):
        """Круг радиуса r (мазок)."""
        m = r + 2.5 * self.px
        x0, x1 = int((x - m) * self.kx), int((x + m) * self.kx) + 1
        y0, y1 = int((y - m) * self.ky), int((y + m) * self.ky) + 1
        ix, iy = np.arange(x0, x1 + 1), np.arange(y0, y1 + 1)
        jx = ix % self.w if self.wrap[0] else ix
        jy = iy % self.h if self.wrap[1] else iy
        okx, oky = (jx >= 0) & (jx < self.w), (jy >= 0) & (jy < self.h)
        ix, jx, iy, jy = ix[okx], jx[okx], iy[oky], jy[oky]
        if not len(ix) or not len(iy):
            return self
        d = np.hypot(((ix + 0.5) / self.kx - x)[None, :], ((iy + 0.5) / self.ky - y)[:, None]) - r
        w = np.ix_(jy, jx)
        self.f[w] = np.minimum(self.f[w], d)
        return self

    def stroke(self, pts, r0, r1=None, belly=None):
        """Мазок по ломаной; r0->r1 вдоль пути, belly — толщина посередине (лист, бутон)."""
        r1 = r0 if r1 is None else r1
        seg = [math.hypot(b[0] - a[0], b[1] - a[1]) for a, b in zip(pts, pts[1:])]
        total = sum(seg) or 1e-6
        done = 0.0
        for (a, b), L in zip(zip(pts, pts[1:]), seg):
            n = max(1, int(L / max(self.px * 1.2, 0.25 * min(r0, r1, belly or 9)) + 1))
            for i in range(n + 1):
                t = i / n
                s = (done + L * t) / total
                r = r0 + (r1 - r0) * s
                if belly:
                    r += (belly - (r0 + r1) / 2) * math.sin(math.pi * s ** 0.8)
                self.dab(a[0] + (b[0] - a[0]) * t, a[1] + (b[1] - a[1]) * t, r)
            done += L
        return self

    def leaf(self, x, y, ang, L, w, bend=0.4):
        """Лист от точки (x, y) в сторону ang (радианы), изогнутый."""
        pts, a = [(x, y)], ang - bend / 2
        for _ in range(8):
            x, y = x + math.cos(a) * L / 8, y + math.sin(a) * L / 8
            pts.append((x, y))
            a += bend / 8
        return self.stroke(pts, w * 0.16, w * 0.08, belly=w / 2)

    def spiral(self, x, y, ang, R, w, turns=1.3, side=1, r_end=None):
        """Завиток, выходящий из (x, y) по касательной ang и закручивающийся внутрь."""
        cx, cy = x + math.cos(ang + side * math.pi / 2) * R, y + math.sin(ang + side * math.pi / 2) * R
        a0 = math.atan2(y - cy, x - cx)
        n = 30
        pts = [(cx + math.cos(a0 + side * TAU * turns * i / n) * R * (1 - 0.8 * i / n),
                cy + math.sin(a0 + side * TAU * turns * i / n) * R * (1 - 0.8 * i / n)) for i in range(n + 1)]
        return self.stroke(pts, w, r_end or w * 0.6)

    def flower(self, x, y, R, petals, rot=0.0, fat=0.42):
        for k in range(petals):
            a = rot + TAU * k / petals
            self.stroke([(x + math.cos(a) * R * 0.3, y + math.sin(a) * R * 0.3),
                         (x + math.cos(a) * R * (1 - fat * 0.75), y + math.sin(a) * R * (1 - fat * 0.75))], R * 0.12, R * fat * 0.75)
        return self

    def star(self, x, y, R, n=8, inner=0.6):
        pts = [(x + math.sin(TAU * k / (2 * n)) * R * (1 if k % 2 == 0 else inner), y - math.cos(TAU * k / (2 * n)) * R * (1 if k % 2 == 0 else inner)) for k in range(2 * n)]
        return self.poly(pts)

    def poly(self, pts):
        """Залитый многоугольник (чётно-нечётно) с честным расстоянием до рёбер."""
        X, Y = self.XY()
        x0, x1 = min(p[0] for p in pts), max(p[0] for p in pts)
        y0, y1 = min(p[1] for p in pts), max(p[1] for p in pts)
        shifts = [(sx * self.ux, sy * self.uy) for sx in ((-1, 0, 1) if self.wrap[0] else (0,)) for sy in ((-1, 0, 1) if self.wrap[1] else (0,))]
        m = 3 * self.px
        for sx, sy in shifts:
            a = slice(max(0, int((y0 + sy - m) * self.ky)), max(0, min(self.h, int((y1 + sy + m) * self.ky) + 1)))
            b = slice(max(0, int((x0 + sx - m) * self.kx)), max(0, min(self.w, int((x1 + sx + m) * self.kx) + 1)))
            Xs, Ys = X[a, b] - sx, Y[a, b] - sy
            if not Xs.size:
                continue
            d = np.full(Xs.shape, 9.0)
            ins = np.zeros(Xs.shape, bool)
            for (ax, ay), (bx, by) in zip(pts, pts[1:] + pts[:1]):
                ex, ey = bx - ax, by - ay
                t = np.clip(((Xs - ax) * ex + (Ys - ay) * ey) / (ex * ex + ey * ey + 1e-12), 0, 1)
                d = np.minimum(d, np.hypot(Xs - ax - ex * t, Ys - ay - ey * t))
                if abs(ey) > 1e-12:
                    ins ^= ((ay > Ys) != (by > Ys)) & (Xs < ax + ex * (Ys - ay) / ey)
            self.f[a, b] = np.minimum(self.f[a, b], np.where(ins, -d, d))
        return self

    def field(self, d):
        self.f = np.minimum(self.f, d)
        return self

    def fill(self, col, grow=0.0, emb=1.0):
        m = aa(self.f - grow, self.px * 1.2)
        self.img = self.img * (1 - m[..., None]) + hexc(col) * m[..., None]
        self.emb = self.emb * (1 - m) + emb * m
        return self

    def mask(self, grow=0.0):
        return aa(self.f - grow, self.px * 1.2)


# ======================================================================== резной ганч
def _ganch_frieze(n):
    """Полоса 2×1: стрельчатые арочки с пальметтой внутри, между ними перевёрнутый росток с завитками; сверху бусы, снизу зубчики.
    Возвращает маску рельефа 0..1 и мелкую резьбу-канавки."""
    k = Ink(n, n // 2, 2.0, 1.0, "#000000", (True, False)).begin()
    top, bot, up = 0.17, 0.845, -math.pi / 2
    veins = Ink(n, n // 2, 2.0, 1.0, "#000000", (True, False)).begin()

    def leaf(x, y, a, L, w, bend=0.4):
        k.leaf(x, y, a, L, w, bend)
        veins.leaf(x + math.cos(a) * L * 0.12, y + math.sin(a) * L * 0.12, a, L * 0.68, 0.004, bend * 0.8)
    for q in range(4):
        cx = 0.25 + 0.5 * q
        for d in (-1, 1):                                    # арочка: стойка и стрельчатая дуга, лента из двух нитей
            for off, w in ((0.0, 0.0115), (0.030, 0.006)):
                pts = [(cx + d * (0.226 - off), bot)] + [(cx + d * (0.226 - off) * math.cos(t) ** 0.8, 0.50 - (0.29 - off) * math.sin(t) ** 1.0) for t in [math.pi / 2 * i / 24 for i in range(25)]]
                k.stroke(pts, w)
        k.leaf(cx, 0.222, up, 0.05, 0.03, 0)
        # пальметта: веер листьев из ножки
        base = 0.80
        k.stroke([(cx, bot), (cx, 0.60)], 0.012, 0.008)
        for i, (a, L, w) in enumerate(((0.50, 0.21, 0.040), (0.95, 0.195, 0.044), (1.40, 0.155, 0.042))):
            for d in (-1, 1):
                leaf(cx + d * 0.012, base - 0.055 * (2 - i), up + d * a, L, w, bend=d * 0.95)
        k.flower(cx, 0.475, 0.092, 8, rot=0.39, fat=0.27)
        k.dab(cx, 0.475, 0.017)
        leaf(cx, 0.375, up, 0.095, 0.042, 0)
        for d in (-1, 1):
            leaf(cx + d * 0.035, 0.385, up + d * 0.75, 0.085, 0.034, bend=d * 0.6)
            k.dab(cx + d * 0.115, 0.43, 0.013)
            k.dab(cx + d * 0.155, 0.815, 0.013)
        # между арочками: росток вниз от верхнего пояска
        x = cx + 0.25
        leaf(x, top, -up, 0.20, 0.062, 0)
        for d in (-1, 1):
            leaf(x + d * 0.012, top + 0.012, -up - d * 0.62, 0.155, 0.046, bend=d * 0.55)
            k.spiral(x + d * 0.055, top + 0.012, 0 if d > 0 else math.pi, 0.036, 0.009, 1.15, side=d)
        k.dab(x, top + 0.235, 0.013)
    m = k.mask()
    X, Y = k.XY()
    rails = np.zeros_like(m)
    for a, b in ((0.0, 0.04), (0.125, 0.15), (0.848, 0.872), (0.96, 1.0)):
        rails = np.maximum(rails, aa(np.abs(Y - (a + b) / 2) - (b - a) / 2, k.px * 1.5))
    bx = ((X * 16) % 1.0 - 0.5) / 16
    beads = aa(np.hypot(bx, Y - 0.0825) - 0.0245, k.px * 1.5)
    dart = aa(np.abs(bx) * 1.6 + np.abs(Y - 0.916) - 0.036, k.px * 1.5)
    return np.maximum.reduce([m, rails, beads, dart]), veins.mask() * m


def _ganch_girih(n):
    """Полоса 2×1, замкнутая по обеим осям: восьмиконечные звёзды и кресты, в звёздах розы, в крестах — листья. 4 звезды на единицу."""
    h, w = n // 2, n
    y, x = np.mgrid[0:h, 0:w]
    K = 4
    fx, fy = ((x + 0.5) / h * K) % 1.0 - 0.5, ((y + 0.5) / h * K) % 1.0 - 0.5
    px = K / h
    st = lambda a, b: np.minimum(np.maximum(np.abs(a), np.abs(b)), (np.abs(a) + np.abs(b)) * 0.7071)   # noqa: E731
    s = st(fx, fy)
    R = 0.3536
    m = aa(np.abs(s - R) - 0.034, px * 1.3)                              # лента звезды
    r, th = np.hypot(fx, fy), np.arctan2(fy, fx)
    m = np.maximum(m, aa(r - 0.235 * (0.62 + 0.38 * np.abs(np.cos(4 * th))), px * 1.5) * (r > 0.055))
    m = np.maximum(m, aa(r - 0.035, px * 1.3))
    cx, cy = np.abs(fx) - 0.5, np.abs(fy) - 0.5                          # центр креста — угол клетки
    rc, tc = np.hypot(cx, cy), np.arctan2(cy, cx)
    m = np.maximum(m, aa(rc - 0.30 * np.abs(np.cos(2 * tc)) ** 1.6 - 0.02, px * 1.8) * (s > R + 0.065))
    g = aa(np.abs(s - R) - 0.007, px * 1.3) + aa(np.abs(rc - 0.075) - 0.01, px * 1.3) * (s > R + 0.05)
    return m, np.clip(g, 0, 1)


def ganch_carve(n, seed=311):
    """Резной ганч, белёный алебастр. v 0..0.5 — фриз (u тайлится, лицом вверх), v 0.5..1 — гирих для столбов (тайлится по u, по v — в своей половине)."""
    mg, gg = _ganch_girih(n)
    mf, gf = _ganch_frieze(n)
    m, g = np.concatenate([mg, mf], 0), np.concatenate([gg, gf], 0)
    soft = blur(m, 1.1)
    ground = np.concatenate([fill(n, "#93AFB2")[: n // 2], fill(n, "#88A8AE")[n // 2:]], 0)       # подцветка фона — выцветшая бирюза
    ground = ground * (0.86 + 0.2 * fbm(n, 8, 8, seed))[..., None]
    white = fill(n, "#F1EBDD") * (0.95 + 0.07 * fbm(n, 10, 10, seed + 1))[..., None]
    img = mix(ground, white, soft)
    # тень под рельефом и пыль в резьбе: алебастр копит серое в углублениях
    low = np.clip(blur(m, 5) - m, 0, 1)
    img = img * (1 - 0.42 * low)[..., None]
    img = img * (1 - 0.22 * g * soft)[..., None]
    chip = sstep(0.74, 0.86, fbm(n, 16, 16, seed + 2)) * (1 - soft)
    img = mix(img, fill(n, "#CFC5AE"), chip * 0.35)
    hgt = soft * 0.85 + blur(m, 3.5) * 0.25 - g * 0.3 + vnoise(n, 180, 180, seed + 3) * 0.03
    return Tex(np.clip(img, 0, 1), hgt, 0.22 + 0.08 * soft, bump=10.0, hp=1 / 40, ao=0.9)


# ======================================================================== Cloth2: сюзане, ковры, килим, курак
ASP = 1.85      # сюзане и ковры-панно: ширина 1, высота 1.85 (как у слоёв Suzani*: длинная сторона — по v)


def _thread(k, seed, silk=0.2, age=0.45, weave_k=0.07, bump=5.0):
    """Нить: косой стежок по вышивке, полотняное переплетение, выгоревшие пятна. k.emb — маска вышивки."""
    n = k.w
    x, y = _grid(n)
    e = k.emb
    st = 0.5 + 0.5 * np.sin((x + y * 1.0) * TAU * n / 5.0)
    weave, wh = _weave(n, seed + 1, weave_k, weave_k)
    img = k.img * weave[..., None]
    old = sstep(0.5, 0.85, fbm(n, 3, 5, seed + 2))[..., None]
    img = mix(img, img * np.array([0.94, 0.89, 0.80]), old * age)
    img = img * (1 - 0.10 * e * st)[..., None] * (0.95 + 0.09 * fbm(n, 9, 14, seed + 3))[..., None]
    return Tex(np.clip(img, 0, 1), blur(e, 1.2) * 0.9 + e * st * 0.25 + wh * 0.2, 0.13 + silk * e, bump=bump)


def _border(k, b, ground, line, seed, cols, leaf, step=0.17, W=1.0, H=ASP):
    """Кайма сюзане: лоза-змейка по кругу, в изгибах розетки, два канта."""
    X, Y = k.XY()
    edge = np.minimum(np.minimum(X, W - X), np.minimum(Y, H - Y))
    k.begin().field(-np.minimum(edge - 0.010, b - edge)).fill(ground, emb=0.0)
    for a, w in ((b, 0.0042), (b - 0.011, 0.002), (0.012, 0.003)):
        k.begin().field(np.abs(edge - a) - w).fill(line)
    m = b / 2 + 0.002
    sides = (((m, m), (W - m, m)), ((W - m, m), (W - m, H - m)), ((W - m, H - m), (m, H - m)), ((m, H - m), (m, m)))
    vine, leaves, ros = [], [], []
    for (ax, ay), (bx, by) in sides:
        L = math.hypot(bx - ax, by - ay)
        c = max(2, round(L / step))
        ux, uy = (bx - ax) / L, (by - ay) / L
        vine.append([(ax + ux * L * i / (c * 14) - uy * math.sin(math.pi * i / 14) * b * 0.24, ay + uy * L * i / (c * 14) + ux * math.sin(math.pi * i / 14) * b * 0.24) for i in range(c * 14 + 1)])
        for i in range(c):
            t, s = L * (i + 0.5) / c, 1 if i % 2 == 0 else -1
            ros.append((ax + ux * t + uy * s * b * 0.05, ay + uy * t - ux * s * b * 0.05, i))
            a = math.atan2(uy, ux)
            for q in (-1, 1):
                leaves.append((ax + ux * (t + q * L / c * 0.36), ay + uy * (t + q * L / c * 0.36), a + (0 if q > 0 else math.pi) - q * s * 0.9))
    k.begin()
    for v in vine:
        k.stroke(v, 0.0032)
    for x, y, a in leaves:
        k.leaf(x, y, a, b * 0.36, b * 0.15, 0.5)
    k.fill(leaf)
    for col, r in ((cols[0], 0.27), (cols[1], 0.17), (cols[2], 0.08)):
        k.begin()
        for x, y, i in ros:
            k.flower(x, y, b * r * 1.15, 8, i * 0.4) if r == 0.27 else k.dab(x, y, b * r)
            if r == 0.27:
                k.dab(x, y, b * r * 0.8)
        k.fill(col)


def _curl(k, x, y, a, L, side, w=0.0045):
    k.spiral(x, y, a, L * 0.32, w, 1.25, side)


def suzani_palak(n, seed=401):
    """Ташкентский «палак»: небо из огромных малиновых кругов-«ой» почти без просветов, тонкие чёрно-зелёные обводки, звёздчатые серединки."""
    k = Ink(n, n, 1.0, ASP, "#E8DCC2")
    X, Y = k.XY()
    R, D, GR, OC, PK = "#A3182B", "#2A1218", "#4C6140", "#D9A240", "#C9485A"
    _border(k, 0.105, "#8E1526", D, seed, ("#E9D9B6", R, D), GR)
    pts = [(0.5, ASP / 2, 0.262), (0.5, 0.348, 0.196), (0.5, ASP - 0.348, 0.196)]
    for sx in (-1, 1):
        pts += [(0.5 + sx * 0.262, 0.655 - 0.02, 0.118), (0.5 + sx * 0.262, ASP - 0.635, 0.118), (0.5 + sx * 0.268, 0.235, 0.105), (0.5 + sx * 0.268, ASP - 0.235, 0.105)]
    for col, f in ((D, 1.0), ("#D8C49A", 0.965), (R, 0.93)):
        k.begin()
        for x, y, r in pts:
            k.dab(x, y, r * f)
        k.fill(col)
    # лучи внутри «лун»: лепестки-пламя, затем кольцо и звезда
    for col, r0, r1, wd, off in ((D, 0.60, 0.88, 0.055, 0.0), (PK, 0.62, 0.86, 0.036, 0.0)):
        k.begin()
        for x, y, r in pts:
            m = 16 if r > 0.15 else 10
            for i in range(m):
                a = TAU * i / m + off
                k.stroke([(x + math.cos(a) * r * r0, y + math.sin(a) * r * r0), (x + math.cos(a + 0.10) * r * r1, y + math.sin(a + 0.10) * r * r1)], r * wd * 1.5, r * wd * 0.4)
        k.fill(col)
    for col, f in ((D, 0.56), (OC, 0.525), (R, 0.47), (D, 0.33), ("#E8DCC2", 0.305)):
        k.begin()
        for x, y, r in pts:
            k.dab(x, y, r * f)
        k.fill(col)
    k.begin()
    for x, y, r in pts:
        k.flower(x, y, r * 0.29, 8, 0.2)
    k.fill(R)
    k.begin()
    for x, y, r in pts:
        k.dab(x, y, r * 0.075)
    k.fill(D)
    # просветы: веточки
    k.begin()
    for sx in (-1, 1):
        for y, a in ((0.80, 1.2), (ASP - 0.80, -1.2), (0.44, 0.5), (ASP - 0.44, -0.5)):
            x = 0.5 + sx * 0.335
            aa_ = a if sx > 0 else math.pi - a
            k.stroke([(x, y), (x + math.cos(aa_) * 0.05, y + math.sin(aa_) * 0.05)], 0.004)
            for q in (-0.9, 0, 0.9):
                k.leaf(x, y, aa_ + q, 0.055, 0.021, 0.3)
    k.fill(GR)
    return _thread(k, seed)


def suzani_bukhara(n, seed=411):
    """Бухара: светлый лён, стрельчатая решётка из зубчатых листьев, в каждой клетке роза на веточке — цвета через одну."""
    k = Ink(n, n, 1.0, ASP, "#EFE6D2")
    LF, LD = "#5F7F78", "#35504C"
    _border(k, 0.12, "#EFE6D2", "#7C2233", seed, ("#C0405A", "#EAC9A6", "#7C2233"), LF, 0.19)
    cols, x0, y0 = 3, 0.14, 0.14
    cw, ch = (1 - 2 * x0) / cols, (ASP - 2 * y0) / 6
    P = lambda i, j: (x0 + cw * i / 2, y0 + ch * j)              # noqa: E731  узлы решётки
    k.begin()
    edges = []
    for j in range(6):
        for i in range(2 * cols + 1):
            if (i + j) % 2:
                continue
            for di in (-1, 1):
                if 0 <= i + di <= 2 * cols:
                    (ax, ay), (bx, by) = P(i, j), P(i + di, j + 1)
                    pts = [(ax + (bx - ax) * (0.5 - 0.5 * math.cos(math.pi * t / 14)), ay + (by - ay) * t / 14) for t in range(15)]
                    edges.append(pts)
                    k.stroke(pts, 0.0035)
    for pts in edges:                                             # листики-зубцы по обе стороны дуги
        for t in (2, 5, 8, 11):
            (ax, ay), (bx, by) = pts[t], pts[t + 1]
            a = math.atan2(by - ay, bx - ax)
            for q in (-1, 1):
                k.leaf(ax, ay, a + q * 0.75, 0.036, 0.016, -q * 0.4)
    k.fill(LF)
    k.begin()
    for i in range(2 * cols + 1):
        for j in range(7):
            if (i + j) % 2 == 0:
                k.dab(*P(i, j), 0.011)
    k.fill("#D59A3A")
    heads = [(P(i, j), (i + 3 * j) % 3) for j in range(1, 6) for i in range(1, 2 * cols) if (i + j) % 2]
    sets = (("#B92F47", "#7C2233", "#EFC9A8"), ("#D9793F", "#A8432B", "#F2DDAE"), ("#8D4C7A", "#5B2B55", "#E6BFC8"))
    k.begin()
    for (x, y), c in heads:                                       # веточка
        k.stroke([(x, y + 0.095), (x - 0.006, y + 0.05), (x, y)], 0.0036)
        for q in (-1, 1):
            k.leaf(x, y + 0.075, -math.pi / 2 + q * 1.0, 0.055, 0.022, q * 0.6)
            k.leaf(x, y - 0.03, -math.pi / 2 + q * 0.45, 0.062, 0.017, q * 0.4)
    k.fill(LD)
    for lay in range(3):
        for c in range(3):
            k.begin()
            for (x, y), cc in heads:
                if cc != c:
                    continue
                if lay == 0:
                    k.flower(x, y, 0.052, 9).dab(x, y, 0.038)
                elif lay == 1:
                    k.flower(x, y, 0.033, 7, 0.3).dab(x, y, 0.02)
                else:
                    k.dab(x, y, 0.0135)
            k.fill(sets[c][lay])
    return _thread(k, seed, silk=0.26)


def suzani_anor(n, seed=421):
    """Древо жизни на индиго: ствол из вазы, ветви завитками, спелые гранаты с коронами, птицы у корней."""
    k = Ink(n, n, 1.0, ASP, "#1E2C4F")
    CR, RD, LF, GD, PK = "#EADFC4", "#C0342F", "#7F9A5C", "#DDA640", "#E08A78"
    _border(k, 0.10, "#7A1F2D", GD, seed, (CR, GD, "#7A1F2D"), LF, 0.155)
    up = -math.pi / 2
    k.begin()
    k.stroke([(0.5, 1.60), (0.492, 1.25), (0.508, 0.9), (0.5, 0.38)], 0.014, 0.005)
    fruit, leaves, buds = [(0.5, 0.33, 0.066)], [], []
    for i, y in enumerate((1.42, 1.17, 0.92, 0.68)):
        for s in (-1, 1):
            R = (0.30, 0.31, 0.29, 0.23)[i]
            pts, x_, y_, a = [(0.5, y)], 0.5, y, up + s * 1.25
            for q in range(26):
                x_, y_ = x_ + math.cos(a) * R / 26, y_ + math.sin(a) * R / 26
                a -= s * (0.030 if q < 14 else -0.115)
                pts.append((x_, y_))
                if q in (6, 11, 16, 21):
                    leaves.append((x_, y_, a + s * 1.0, 0.055))
                    leaves.append((x_, y_, a - s * 1.0, 0.05))
            k.stroke(pts, 0.008, 0.0035)
            fruit.append((x_, y_ + 0.045, 0.05 if i < 3 else 0.042))
            buds.append((0.5 + s * R * 0.42, y - 0.155, s))
            if i < 3:                                             # боковой побег вниз и завиток в просвете
                buds.append((0.5 + s * 0.335, y - 0.105 + 0.0 * i, s))
            _curl(k, 0.5 + s * 0.012, y + 0.115, up + s * 0.9, 0.13, -s, 0.0038)
            for q in (0.045, 0.165):
                leaves.append((0.5, y - q, up + s * 0.85, 0.06))
    for s in (-1, 1):
        k.stroke([(0.5, 0.50), (0.5 + s * 0.07, 0.42), (0.5 + s * 0.17, 0.40)], 0.005, 0.0035)
        leaves += [(0.5 + s * 0.07, 0.42, up + s * 0.2, 0.05), (0.5 + s * 0.12, 0.405, math.pi / 2 - s * 0.5, 0.05), (0.5 + s * 0.05, 0.44, math.pi / 2 - s * 0.6, 0.045)]
        fruit.append((0.5 + s * 0.20, 0.42, 0.038))
        buds.append((0.5 + s * 0.27, 0.27, s))
        buds.append((0.5 + s * 0.13, 0.24, s))
    k.fill(GD)
    k.begin()
    for x, y, a, L in leaves:
        k.leaf(x, y, a, L, 0.024, 0.5)
    for x, y, s in buds:
        for q in (-0.9, 0.9):
            k.leaf(x, y + 0.02, up + q, 0.04, 0.016, q * 0.5)
    k.fill(LF)
    for col, g in ((CR, 0.006), (RD, 0.0)):                      # гранат: круг и корона
        k.begin()
        for x, y, r in fruit:
            k.dab(x, y, r)
            for q in (-0.5, 0, 0.5):
                k.leaf(x, y - r * 0.9, up + q, r * 0.62, r * 0.34, 0)
        k.fill(col, grow=g)
    k.begin()
    for x, y, r in fruit:
        k.leaf(x, y + r * 0.62, up, r * 1.2, r * 0.85, 0)
    k.fill(PK)
    k.begin()
    for x, y, r in fruit:                                         # зёрна
        for u, v in ((0, .30), (0, 0), (0, -.28), (-.17, .14), (.17, .14), (-.17, -.14), (.17, -.14)):
            k.dab(x + u * r, y + v * r, r * 0.075)
    k.fill("#7A1420")
    k.begin()
    for x, y, s in buds:
        k.flower(x, y, 0.026, 6)
    k.fill(CR)
    k.begin()
    for x, y, s in buds:
        k.dab(x, y, 0.009)
    k.fill(RD)
    # ваза и две птицы
    k.begin().stroke([(0.5, 1.655), (0.5, 1.60)], 0.055, 0.028).stroke([(0.44, 1.705), (0.56, 1.705)], 0.012).stroke([(0.462, 1.572), (0.538, 1.572)], 0.009)
    k.fill(CR)
    k.begin().stroke([(0.462, 1.645), (0.538, 1.645)], 0.010).flower(0.5, 1.675, 0.02, 6)
    k.fill(RD)
    k.begin()
    for s in (-1, 1):
        bx = 0.5 + s * 0.23
        k.stroke([(bx + s * 0.03, 1.60), (bx - s * 0.035, 1.585)], 0.024, 0.030).dab(bx - s * 0.055, 1.535, 0.018)
        k.stroke([(bx - s * 0.05, 1.575), (bx - s * 0.056, 1.54)], 0.014)
        for q in (0.0, 0.35, 0.7):
            k.leaf(bx + s * 0.04, 1.595, (0 if s > 0 else math.pi) - s * (0.15 + q), 0.105, 0.024, -s * 0.5)
        k.stroke([(bx - s * 0.01, 1.61), (bx - s * 0.012, 1.655)], 0.0035)
    k.fill(PK)
    k.begin()
    for s in (-1, 1):
        bx = 0.5 + s * 0.23
        k.leaf(bx - s * 0.03, 1.585, 0 if s > 0 else math.pi, 0.075, 0.028, s * 0.3)
        k.leaf(bx - s * 0.07, 1.535, math.pi if s > 0 else 0, 0.024, 0.009, 0)
    k.fill(GD)
    return _thread(k, seed, silk=0.24, age=0.25)


def suzani_bodom(n, seed=431):
    """«Бодом» — миндаль-оберег: охристый шёлк, ряды загнутых капель с цветком внутри, соседние ряды смотрят в разные стороны."""
    k = Ink(n, n, 1.0, ASP, "#D8A23C")
    IN, WN, CR, TQ = "#2B2140", "#8A1F33", "#F2E6C8", "#1F7F86"
    _border(k, 0.095, IN, CR, seed, ("#D8A23C", WN, CR), TQ, 0.15)
    rows, cols = 6, 3
    x0, y0 = 0.13, 0.13
    cw, ch = (1 - 2 * x0) / cols, (ASP - 2 * y0) / rows
    items = [(x0 + cw * (i + 0.5), y0 + ch * (j + 0.56), 1 if j % 2 == 0 else -1, (i + j) % 2) for j in range(rows) for i in range(cols)]

    def boteh(x, y, s, f):
        pts, rr = [], []
        for t in range(19):
            q = t / 18
            pts.append((x + s * (0.085 * q ** 2.2 - 0.012 * math.sin(math.pi * q)) * f - s * 0.012, y + (0.05 - 0.150 * q + 0.045 * max(0, q - 0.72) * 6 * q) * f))
            rr.append((0.062 * (1 - q) ** 0.75 + 0.006) * f)
        for (a, ra), (b, rb) in zip(zip(pts, rr), list(zip(pts, rr))[1:]):
            k.stroke([a, b], ra, rb)
    for g, cs in ((0.013, (IN, IN)), (0.007, (CR, CR)), (0.0, (WN, TQ))):
        for c in (0, 1):
            k.begin()
            for x, y, s, cc in items:
                if cc == c:
                    boteh(x, y, s, 1.0)
            k.fill(cs[c], grow=g)
    k.begin()
    for x, y, s, c in items:                                      # точки-«жемчуг» вокруг и цветок внутри
        for i in range(11):
            a = 0.35 + i * 0.47
            k.dab(x - s * 0.012 + math.cos(a) * 0.043, y + 0.05 + math.sin(a) * 0.043, 0.0036)
        k.flower(x - s * 0.012, y + 0.05, 0.030, 8)
        k.stroke([(x - s * 0.008, y + 0.012), (x + s * 0.002, y - 0.035), (x + s * 0.03, y - 0.07)], 0.003, 0.002)
    k.fill(CR)
    k.begin()
    for x, y, s, c in items:
        k.dab(x - s * 0.012, y + 0.05, 0.0105)
        for q in (-1, 1):
            k.leaf(x, y - 0.012, -math.pi / 2 + q * 0.8, 0.026, 0.009, 0.3)
    k.fill("#E7B24A")
    k.begin()                                                      # между миндалями — веточки
    for j in range(rows + 1):
        for i in range(cols + 1):
            x, y = x0 + cw * i, y0 + ch * j
            if 0.12 < x < 0.88 and 0.15 < y < ASP - 0.15:
                k.flower(x, y, 0.017, 5)
                for q in (-1, 1):
                    k.leaf(x, y + 0.012, math.pi / 2 + q * 0.7, 0.045, 0.013, -q * 0.5)
                    k.leaf(x, y - 0.012, -math.pi / 2 + q * 0.7, 0.045, 0.013, q * 0.5)
    k.fill(IN)
    return _thread(k, seed, silk=0.28)


def _pile(k, seed, bump=3.2):
    """Ворс: узелки, полосы-«абраш» (партии пряжи), примятость."""
    n = k.w
    knots = vnoise(n, 300, 340, seed)
    ab = fbm(n, 1, 14, seed + 1)
    img = k.img * (0.87 + 0.2 * knots)[..., None] * (0.90 + 0.18 * ab)[..., None] * (0.95 + 0.08 * fbm(n, 4, 6, seed + 2))[..., None]
    return Tex(np.clip(img, 0, 1), knots * 0.45 + blur(k.emb, 2) * 0.1, 0.09, bump=bump)


def _rug_frame(k, bands, H=ASP):
    """Каймы ковра прямыми полосами: (отступ до, цвет)."""
    X, Y = k.XY()
    e = np.minimum(np.minimum(X, 1 - X), np.minimum(Y, H - Y))
    for a, col in bands:
        k.begin().field(a - e).fill(col, emb=0.0)
    return X, Y, e


def carpet_teke(n, seed=441):
    """Текинский ковёр, каким торгуют на Чорсу: ряды гёлей на винном поле, малые крестовые гёли между ними, кайма со звёздами."""
    k = Ink(n, n, 1.0, ASP, "#2A1016")
    F, DK, CR, IN, OR = "#7E1A24", "#241218", "#E6D6B4", "#1F2D4C", "#B4532E"
    X, Y, e = _rug_frame(k, ((0.012, OR), (0.022, DK), (0.030, CR), (0.036, "#6B1620"), (0.128, CR), (0.134, DK), (0.142, F)))
    m = 0.083                                                      # кайма: восьмиугольники со звездой
    spots = [(m + (1 - 2 * m) * i / 7, yy) for i in range(8) for yy in (m, ASP - m)] + [(xx, m + (ASP - 2 * m) * i / 14) for i in range(1, 14) for xx in (m, 1 - m)]
    octo = lambda x, y, r: [(x + r * math.cos(TAU * (i + .5) / 8), y + r * math.sin(TAU * (i + .5) / 8)) for i in range(8)]   # noqa: E731
    for i, (x, y) in enumerate(spots):
        k.begin().poly(octo(x, y, 0.043)).fill(DK)
        k.begin().poly(octo(x, y, 0.036)).fill((IN, OR)[i % 2])
        k.begin().star(x, y, 0.031, 8, 0.55).fill(CR)
        k.begin().star(x, y, 0.014, 4, 0.5).fill(F)
    cols, rows = 3, 8
    x0, y0 = 0.155, 0.155
    cw, ch = (1 - 2 * x0) / cols, (ASP - 2 * y0) / rows
    fx, fy = (X - x0) / cw, (Y - y0) / ch
    ins = (e > 0.146)
    k.begin().field(np.where(ins, np.minimum(np.abs(fx - np.floor(fx) - 0.5) * cw, np.abs(fy - np.floor(fy) - 0.5) * ch) - 0.0016, 9)).fill(IN)
    for j in range(rows):
        for i in range(cols):
            x, y = x0 + cw * (i + 0.5), y0 + ch * (j + 0.5)
            a, b = cw * 0.40, ch * 0.40
            g = lambda f: [(x + a * f * u, y + b * f * v) for u, v in ((-1, -.38), (-.62, -.62), (-.45, -1), (.45, -1), (.62, -.62), (1, -.38), (1, .38), (.62, .62), (.45, 1), (-.45, 1), (-.62, .62), (-1, .38))]   # noqa: E731
            k.begin().poly(g(1.0)).fill(DK)
            k.begin().poly(g(0.93)).fill(CR)
            for q, (sx, sy) in enumerate(((-1, -1), (1, -1), (1, 1), (-1, 1))):   # четверти двух цветов
                k.begin().field(np.maximum.reduce([np.full_like(X, -9), -(X - x) * sx, -(Y - y) * sy]))
                fq = k.f
                k.begin().poly(g(0.84))
                k.f = np.maximum(k.f, fq)
                k.fill((OR, IN)[q % 2])
            k.begin()
            for sx in (-1, 1):
                for sy in (-1, 1):                                # трилистники в четвертях
                    for dx, dy in ((0.36, 0.52), (0.56, 0.30), (0.62, 0.0) if sy > 0 else (0.36, 0.52)):
                        k.dab(x + sx * a * dx, y + sy * b * dy, 0.0058)
            k.fill(CR)
            k.begin().poly([(x - a * .36, y), (x - a * .2, y - b * .34), (x + a * .2, y - b * .34), (x + a * .36, y), (x + a * .2, y + b * .34), (x - a * .2, y + b * .34)]).fill(CR)
            k.begin().poly([(x - a * .28, y), (x - a * .15, y - b * .26), (x + a * .15, y - b * .26), (x + a * .28, y), (x + a * .15, y + b * .26), (x - a * .15, y + b * .26)]).fill(F)
            k.begin().star(x, y, 0.014, 4, 0.4).fill(CR)
    for j in range(1, rows):
        for i in range(1, cols):
            x, y = x0 + cw * i, y0 + ch * j
            k.begin().poly([(x - .048, y), (x, y - .036), (x + .048, y), (x, y + .036)]).fill(DK)
            k.begin().stroke([(x - .034, y), (x + .034, y)], 0.004).stroke([(x, y - .024), (x, y + .024)], 0.004).fill(CR)
            k.begin().poly([(x - .016, y), (x, y - .012), (x + .016, y), (x, y + .012)]).fill(OR)
    return _pile(k, seed)


def carpet_medallion(n, seed=451):
    """Хивинский медальон: бирюзово-синее поле с россыпью цветов, лопастной медальон, уголки, кремовая кайма с лозой."""
    k = Ink(n, n, 1.0, ASP, "#1D4458")
    BL, CR, RD, GD, NV = "#1D4458", "#E9DEC2", "#9E2B32", "#CFA04A", "#152238"
    X, Y, e = _rug_frame(k, ((0.010, RD), (0.030, GD), (0.036, CR), (0.140, GD), (0.146, NV), (0.160, BL)))
    m = 0.088
    k.begin()
    ros = []
    for ax, ay, bx, by, c in ((m, m, 1 - m, m, 6), (1 - m, m, 1 - m, ASP - m, 12), (1 - m, ASP - m, m, ASP - m, 6), (m, ASP - m, m, m, 12)):
        L = math.hypot(bx - ax, by - ay)
        ux, uy = (bx - ax) / L, (by - ay) / L
        k.stroke([(ax + ux * L * i / 96 - uy * 0.022 * math.sin(math.pi * c * i / 96), ay + uy * L * i / 96 + ux * 0.022 * math.sin(math.pi * c * i / 96)) for i in range(97)], 0.0034)
        for i in range(c):
            t, s = L * (i + 0.5) / c, 1 if i % 2 == 0 else -1
            x, y = ax + ux * t + uy * s * 0.006, ay + uy * t - ux * s * 0.006
            ros.append((x, y, i))
            for q in (-1, 1):
                k.leaf(x + ux * q * 0.028, y + uy * q * 0.028, math.atan2(uy, ux) + (0 if q > 0 else math.pi) + q * s * 0.8, 0.042, 0.017, 0.5)
    k.fill("#3E6B5A")
    for col, r in ((RD, 0.027), (GD, 0.015), (NV, 0.006)):
        k.begin()
        for x, y, i in ros:
            k.flower(x, y, r, 7).dab(x, y, r * 0.7)
        k.fill(col)
    cx, cy = 0.5, ASP / 2
    dx, dy = np.abs(X - cx), np.abs(Y - cy)

    def lobed(sx, sy, rx, ry, p=16, amp=0.05):
        """Лопастной овал — поле расстояний (приближённо)."""
        th = np.arctan2(sy / ry, sx / rx)
        r = np.hypot(sx / rx, sy / ry)
        return (r - 1 + amp * (1 - np.abs(np.cos(p * th / 2)))) * min(rx, ry)
    # россыпь цветов по полю
    r = np.random.default_rng(seed)
    spots = []
    for _ in range(900):
        x, y = 0.19 + r.random() * 0.62, 0.19 + r.random() * (ASP - 0.38)
        if ((x - cx) / 0.33) ** 2 + ((y - cy) / 0.53) ** 2 > 1.0 and all(math.hypot(x - a, y - b) > 0.066 for a, b in spots):
            spots.append((x, y))
    k.begin()
    for i, (x, y) in enumerate(spots):
        a = i * 2.4
        k.stroke([(x, y), (x + math.cos(a) * 0.026, y + math.sin(a) * 0.026)], 0.0022)
        for q in (-0.8, 0.8):
            k.leaf(x + math.cos(a) * 0.01, y + math.sin(a) * 0.01, a + q, 0.027, 0.010, 0.4)
    k.fill("#6E9C86")
    for c, col in ((0, CR), (1, GD), (2, "#C8605A")):
        k.begin()
        for i, (x, y) in enumerate(spots):
            if i % 3 == c:
                k.flower(x, y, 0.0135, 6)
        k.fill(col)
    for (rx, ry), col in (((0.300, 0.500), NV), ((0.290, 0.488), GD), ((0.281, 0.478), RD), ((0.205, 0.345), NV), ((0.198, 0.336), CR), ((0.125, 0.205), NV), ((0.119, 0.198), BL)):
        k.begin().field(lobed(X - cx, Y - cy, rx, ry)).fill(col)
    for s in (-1, 1):                                              # подвески
        k.begin().leaf(cx, cy + s * 0.475, s * math.pi / 2, 0.13, 0.075, 0).fill(GD)
        k.begin().leaf(cx, cy + s * 0.485, s * math.pi / 2, 0.10, 0.045, 0).fill(RD)
    for sx in (0, 1):                                              # уголки
        for sy in (0, ASP):
            for (rx, ry), col in (((0.262, 0.40), GD), ((0.252, 0.388), RD), ((0.17, 0.26), NV), ((0.163, 0.25), CR)):
                k.begin()
                d = lobed(X - (0.16 if sx == 0 else 0.84), Y - (0.16 if sy == 0 else ASP - 0.16), rx, ry, 16)
                k.field(np.maximum(d, 0.162 - e)).fill(col)
    k.begin()
    fl = []
    for t in range(12):                                            # цветы по кольцам медальона
        a = TAU * t / 12 + 0.26
        x, y = cx + 0.240 * math.cos(a), cy + 0.408 * math.sin(a)
        fl.append((x, y))
        for q in (-1, 1):
            k.leaf(x, y, a + q * 1.5, 0.05, 0.017, q * 0.4)
    k.fill(GD)
    k.begin()
    for x, y in fl:
        k.flower(x, y, 0.021, 7)
    k.fill(CR)
    k.begin()
    for t in range(8):
        a = TAU * t / 8
        x, y = cx + 0.158 * math.cos(a), cy + 0.266 * math.sin(a)
        k.flower(x, y, 0.022, 6)
        k.leaf(cx + 0.03 * math.cos(a), cy + 0.05 * math.sin(a), math.atan2(math.sin(a) * 1.6, math.cos(a)), 0.02 + 0.10 * (0.55 + 0.45 * abs(math.sin(a))), 0.024, 0)
    k.fill(RD)
    k.begin().flower(cx, cy, 0.05, 8).fill(CR)
    k.begin().dab(cx, cy, 0.018).fill(GD)
    return _pile(k, seed)


def kilim_julkhirs(n, seed=461):
    """Полосатый килим кочевников: зубчатые полосы, ромбы, «бараньи рога». Тайлится по v; по u — от кромки до кромки."""
    k = Ink(n, n, 1.0, 1.0, "#9C2B2A", (False, True))
    X, Y = k.XY()
    RD, OR, NV, CR, GR, PK = "#9C2B2A", "#D67A2C", "#202A4A", "#EFE2C4", "#3F6B4C", "#C94B66"
    bands = ((0.00, 0.25, RD), (0.25, 0.32, CR), (0.32, 0.50, NV), (0.50, 0.57, OR), (0.57, 0.80, GR), (0.80, 0.87, CR), (0.87, 1.0, OR))
    for a, b, c in bands:
        k.begin().field(np.maximum(a - Y, Y - b)).fill(c, emb=0.0)
    st = lambda v, q: np.floor(v * q) / q                          # noqa: E731  ступенька килимного края
    Xs, Ys = st(X, 128) + 1 / 256, st(Y, 128) + 1 / 256
    for y, c in ((0.25, NV), (0.32, NV), (0.50, CR), (0.57, NV), (0.80, RD), (0.87, RD), (0.0, NV), (1.0, NV)):   # зубчики по стыкам
        tri = np.abs((Xs * 16) % 1.0 - 0.5) / 16
        k.begin().field(np.abs(Ys - y) - 0.006 - 0.5 * np.maximum(0, 0.018 - tri)).fill(c)

    def diamonds(yc, h, cnt, cols, off=0.0):
        q = ((Xs * cnt + off) % 1.0 - 0.5) / cnt
        d = np.abs(q) * cnt * h * 2 + np.abs(Ys - yc) * 1.0
        for f, c in zip((1.0, 0.78, 0.55, 0.30), cols):
            k.begin().field(d - h * f).fill(c)
    diamonds(0.125, 0.105, 5, (NV, CR, OR, NV))
    diamonds(0.41, 0.075, 8, (CR, RD, OR, CR))
    diamonds(0.685, 0.10, 4, (CR, NV, PK, CR))
    k.begin()                                                       # рога между ромбами
    for i in range(5):
        x = i / 4
        for s in (-1, 1):
            for t in (-1, 1):
                k.stroke([(x, 0.685 + t * 0.005), (x, 0.685 + t * 0.055), (x + s * 0.035, 0.685 + t * 0.055), (x + s * 0.035, 0.685 + t * 0.03), (x + s * 0.017, 0.685 + t * 0.03)], 0.0065)
    k.fill(CR)
    q = ((Xs * 20) % 1.0 - 0.5)
    k.begin().field(np.maximum(np.abs(q) - 0.25, 0) * 0.05 + np.abs(np.abs(Ys - 0.285) - 0.0) - 0.008).fill(PK)
    k.begin().field(np.maximum(np.abs(q) - 0.25, 0) * 0.05 + np.abs(Ys - 0.835) - 0.008).fill(GR)
    q2 = np.abs((Xs * 10) % 1.0 - 0.5) / 10
    k.begin().field(np.maximum(q2 - 0.02, np.abs(Ys - 0.935) - 0.02)).fill(NV)
    k.begin().field(np.maximum(q2 - 0.01, np.abs(Ys - 0.935) - 0.01)).fill(CR)
    k.begin().field(np.maximum(q2 - 0.018, np.abs(Ys - 0.535) - 0.012)).fill(NV)
    y = np.arange(n) / n
    rib = 0.5 + 0.5 * np.sin(y * TAU * 160)[:, None]
    warp = vnoise(n, 256, 160, seed)
    img = k.img * (0.84 + 0.14 * rib + 0.12 * warp)[..., None] * (0.92 + 0.14 * fbm(n, 2, 12, seed + 1))[..., None]
    return Tex(np.clip(img, 0, 1), rib * np.ones((1, n)) * 0.5 + warp * 0.4, 0.09, bump=3.2)


def kurak(n, seed=471):
    """Курак — лоскутное одеяло: квадраты из треугольников и «мельницы» из обрезков атласа и ситца, стёжка через край. Тайлится."""
    k = Ink(n, n, 1.0, 1.0, "#EFE4CC", (True, True))
    X, Y = k.XY()
    pal = [hexc(c) for c in ("#B3273A", "#1F6F7A", "#E0A233", "#2C3566", "#D65F7E", "#F0E6CF", "#4F7F4C", "#7A3F86", "#DB6B32")]
    q, r = 8, np.random.default_rng(seed)
    ix, iy = np.floor(X * q).astype(int) % q, np.floor(Y * q).astype(int) % q
    fx, fy = (X * q) % 1.0, (Y * q) % 1.0
    # в клетке — косой шов; направление по «мельнице» 2×2
    diag = ((ix + iy) % 2 == 0)
    side = np.where(diag, fx + fy > 1, fx > fy)
    t = np.zeros((q, q, 2), int)
    for a in range(0, q, 2):
        for b in range(0, q, 2):
            c1, c2, c3 = r.choice(len(pal), 3, replace=False)
            for u, v, s in ((0, 0, 1), (1, 0, 0), (0, 1, 1), (1, 1, 0)):
                t[b + v, a + u, 0], t[b + v, a + u, 1] = (c1, c2) if (u + v) % 2 == 0 else (c2, c3)
    idx = t[iy, ix, side.astype(int)]
    img = np.array(pal)[idx]
    # рисунок лоскута: полоски абра, горох, гладь — по номеру цвета
    ab = 0.5 + 0.5 * np.sin((X * 22 + 0.25 * np.sin(Y * TAU * 9) + idx) * TAU)
    peas = aa(np.hypot((X * 40) % 1.0 - 0.5, (Y * 40) % 1.0 - 0.5) - 0.2, 40 / n * 1.5)
    light = np.array(pal)[(idx + 5) % len(pal)]
    kind = idx % 3
    img = mix(img, light, (sstep(0.62, 0.8, ab) * 0.55 * (kind == 0))[..., None][..., 0])
    img = mix(img, hexc("#F5EBD6"), peas * 0.8 * (kind == 1))
    d1 = np.minimum(np.minimum(fx, 1 - fx), np.minimum(fy, 1 - fy))
    d2 = np.where(diag, np.abs(fx + fy - 1), np.abs(fx - fy)) * 0.7071
    d = np.minimum(d1, d2) / q
    seam = 1 - sstep(0.0, 0.004, d)
    st = aa(np.abs(d - 0.0075) - 0.0011, 1.5 / n) * (np.sin((X + Y) * TAU * 90) > -0.2)
    img = img * (1 - 0.45 * seam)[..., None]
    img = mix(img, hexc("#F3EAD2"), st * 0.8)
    puff = sstep(0.0, 0.03, d)
    weave, wh = _weave(n, seed + 1, 0.06, 0.06)
    img = img * weave[..., None] * (0.93 + 0.12 * fbm(n, 6, 6, seed + 2))[..., None]
    return Tex(np.clip(img, 0, 1), puff * 0.8 + wh * 0.12 - st * 0.2, 0.17, bump=5.0, hp=1 / 40)


def cloth2_slices(n):
    """Слои Cloth2 в порядке posht_tex.GROUPS['Cloth2']."""
    return [suzani_palak(n), suzani_bukhara(n), suzani_anor(n), suzani_bodom(n), carpet_teke(n), carpet_medallion(n), kilim_julkhirs(n), kurak(n)]
