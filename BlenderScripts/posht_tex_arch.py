"""Слои группы Arch (этап 6, «здания и купол», 2026-12-18): интерьерная плитка, мрамор, майолика, ганч, резное дерево.

Дом и купол снаружи уже рисует процедурный шейдер Posht/Surface (штукатурка, кирпич, майолика-гирих, глазурь),
поэтому здесь только то, до чего шейдер не дотягивается: зал, прилавки зала, резьба и майолика на мелких деталях.
Все слои тайлятся; размер тайла в метрах задаётся в generate_arch.py (ARCH_TILE).
"""
import numpy as np

from posht_tex import (Tex, _grid, _wood_base, aa, blur, fbm, fill, hexc, mix, paint, sstep, vnoise, worley)


def _tiles(n, k, gw, seed, base, tint, grout, rough_tile, rough_grout, speck=0.0, wear=0.0, bevel=0.05):
    """Плитка k×k на тайл: цвет с вариацией на каждую плитку, шов, фаска, сколы и пятна износа."""
    x, y = _grid(n)
    fx, fy = x * k, y * k
    ix, iy = np.floor(fx).astype(int) % k, np.floor(fy).astype(int) % k
    rg = np.random.default_rng(seed)
    tone = rg.random((k, k))
    shift = (tone[iy, ix] - 0.5)
    ux, uy = fx - np.floor(fx), fy - np.floor(fy)
    d = np.minimum(np.minimum(ux, 1 - ux), np.minimum(uy, 1 - uy))      # расстояние до края плитки, доли плитки
    px = k / n
    seam = 1 - aa(d - gw, px * 1.2)                                     # 1 на плитке, 0 в шве
    col = fill(n, base)
    col = col * (1 + tint * shift)[..., None]
    if speck > 0:                                                       # гранитная крошка
        sp = vnoise(n, 220, 220, seed + 3)
        col = col * (1 - speck * sstep(0.7, 0.9, sp))[..., None] * (1 + 0.4 * speck * sstep(0.1, 0.3, 1 - sp))[..., None]
    if wear > 0:
        w = sstep(0.45, 0.75, fbm(n, 4, 4, seed + 5))
        col = col * (1 - wear * w)[..., None]
    gcol = hexc(grout)[None, None, :] * (0.9 + 0.2 * vnoise(n, 160, 160, seed + 6))[..., None]
    dirt = 1 - sstep(gw, gw + 0.12, d)                                  # грязь вдоль шва
    col = col * (1 - 0.14 * dirt)[..., None]
    col = mix(gcol, col, seam)
    h = seam * (0.5 + 0.3 * sstep(gw, gw + bevel, d))
    smooth = rough_tile * seam + rough_grout * (1 - seam)
    return col, h, smooth


def wall_tile(n, seed=101):
    """Белая глазурованная плитка 15 см (мясной зал): блеск, паутинка трещин глазури, грязь по швам. Тайл 1.2 м."""
    col, h, sm = _tiles(n, 8, 0.026, seed, "#F0EDE3", 0.04, "#CDC8BA", 0.82, 0.18, wear=0.05)
    f1, f2 = worley(n, 24, 24, seed + 9)                                # волосяные трещины глазури
    cr = 1 - sstep(0.0, 0.035, f2 - f1)
    mask = sstep(0.6, 0.85, fbm(n, 5, 5, seed + 10))
    col = col * (1 - 0.1 * (cr * mask))[..., None]
    return Tex(np.clip(col, 0, 1), h, sm, bump=3.0, hp=1 / 128)


def floor_tile(n, seed=111, base="#C6AB86", grout="#8A7C6B", speck=0.18):
    """Керамогранит 30 см, светлый бежево-песочный, с «крошкой». Тайл 1.2 м."""
    col, h, sm = _tiles(n, 4, 0.02, seed, base, 0.07, grout, 0.45, 0.1, speck=speck, wear=0.1)
    return Tex(np.clip(col, 0, 1), h, sm, bump=3.5, hp=1 / 128)


def floor_tile_dark(n, seed=121):
    """Тёмный керамогранит дорожек под рядами: графитово-серый без фиолетового оттенка, светлый шов (читается плитка)."""
    return floor_tile(n, seed, base="#55524D", grout="#9A9285", speck=0.1)


def marble(n, seed=131):
    """Серо-белый мрамор типа «Каррара» (столешницы, подоконники), полированный. Тайл 2 м.
    20.12: крупные мягкие облака и широкие серые прожилки двух направлений; без мелкой «крошки» (на расстоянии
    давала белый шум) и с лёгким рельефом."""
    x, y = _grid(n)
    warp = fbm(n, 2, 2, seed, octaves=5) * 1.8 + fbm(n, 5, 5, seed + 1) * 0.5
    v1 = np.abs(np.sin((x * 2 + y * 1 + warp) * np.pi))
    v2 = np.abs(np.sin((x * 1 - y * 2 + warp * 1.3 + 0.3) * np.pi))
    v3 = np.abs(np.sin((x * 3 + y * 1 + warp * 2.1 + 0.7) * np.pi))
    vein1 = 1 - sstep(0.0, 0.16, v1)                                   # широкие размытые
    vein2 = (1 - sstep(0.0, 0.07, v2)) * sstep(0.25, 0.6, fbm(n, 2, 2, seed + 2))
    vein3 = (1 - sstep(0.0, 0.03, v3)) * sstep(0.45, 0.75, fbm(n, 3, 3, seed + 6))   # редкие тонкие
    cloud = fbm(n, 3, 3, seed + 3)
    base = mix(hexc("#ECEAE5"), hexc("#CFCCC4"), np.clip(cloud * 1.2, 0, 1))
    vein = np.clip(vein1 * 0.5 + vein2 * 0.6 + vein3 * 0.6, 0, 1)
    col = mix(base, np.broadcast_to(hexc("#7C7A77"), base.shape), vein * 0.7)
    col = np.clip(col * (0.985 + 0.03 * vnoise(n, 40, 40, seed + 4))[..., None], 0, 1)
    return Tex(col, fbm(n, 4, 4, seed + 5) * 0.05, 0.8, bump=0.35, hp=1 / 32)


def majolica(n, seed=141):
    """Майолика: изразцы 20 см (5×5 на тайл 1 м), на каждой — восьмиконечная звезда-гирих, шахматка
    бирюзы и кобальта, белая кайма, глазурь с «паутинкой». Тайл 1 м."""
    x, y = _grid(n)
    k = 5
    fx, fy = x * k, y * k
    ix, iy = np.floor(fx).astype(int), np.floor(fy).astype(int)
    odd = ((ix + iy) % 2 == 1)
    ux, uy = fx - ix - 0.5, fy - iy - 0.5
    px = k / n
    TQ, CB, WH, GD = hexc("#16A3A5"), hexc("#1B46A0"), hexc("#F1EAD7"), hexc("#D9A93A")
    sq1 = np.maximum(np.abs(ux), np.abs(uy))
    sq2 = np.maximum(np.abs(ux + uy), np.abs(ux - uy)) * 0.7071
    star = np.minimum(sq1, sq2)                                         # восьмиконечная звезда = объединение двух квадратов
    field = np.where(odd[..., None], CB, TQ)
    ink = np.where(odd[..., None], TQ, CB)
    img = field * np.ones((n, n, 3))
    img = paint(img, aa(star - 0.36, px * 1.5), WH)                     # белая кайма звезды
    img = paint(img, aa(star - 0.31, px * 1.5), ink)
    r = np.sqrt(ux * ux + uy * uy)
    img = paint(img, aa(r - 0.19, px * 1.5), WH)
    img = paint(img, aa(r - 0.15, px * 1.5), field)
    img = paint(img, aa(r - 0.06, px * 1.5), GD)
    d = np.minimum(np.minimum(ux + 0.5, 0.5 - ux), np.minimum(uy + 0.5, 0.5 - uy))
    seam = aa(d - 0.018, px * 1.2)
    img = paint(img, seam, hexc("#E4DDC8"))
    f1, f2 = worley(n, 40, 40, seed + 1)
    cr = (1 - sstep(0.0, 0.03, f2 - f1)) * sstep(0.55, 0.8, fbm(n, 6, 6, seed + 2))
    img = img * (1 - 0.12 * cr)[..., None] * (0.94 + 0.1 * fbm(n, 8, 8, seed + 3))[..., None]
    h = (1 - seam) * 0.5 + 0.12 * aa(star - 0.36, px * 3)
    return Tex(np.clip(img, 0, 1), h, 0.86 - 0.6 * seam, bump=2.5, hp=1 / 96)


def ganch(n, seed=151):
    """Резной ганч: рельефный островной узор (розетка, листья, виток) кремовым по бирюзовому фону, как на
    портале. Тайл 1 м, 2×2 розетки."""
    x, y = _grid(n)
    k = 2
    fx, fy = (x * k) % 1.0 - 0.5, (y * k) % 1.0 - 0.5
    px = k / n
    r = np.sqrt(fx * fx + fy * fy)
    th = np.arctan2(fy, fx)
    petal = 0.07 + 0.2 * (0.55 + 0.45 * np.abs(np.cos(4 * th)))         # 8 лепестков
    rose = aa(r - petal, px * 1.5) * (r > 0.035)
    ring = aa(np.abs(r - 0.34) - 0.018, px * 1.5)
    # листья по диагоналям — эллипсы, повёрнутые вдоль диагоналей
    dx, dy = np.abs(fx) - 0.5, np.abs(fy) - 0.5
    leafd = np.sqrt((dx + dy) ** 2 / 0.16 + (dx - dy) ** 2 / 0.012)
    leaf = aa(leafd - 0.5, px * 6)
    stem = aa(np.abs(np.abs(fx) - np.abs(fy)) * 0.7071 - 0.015, px * 1.5) * (1 - aa(r - 0.45, px * 3)) * (r < 0.62)
    mask = np.clip(rose + ring + leaf + stem, 0, 1)
    mask = blur(mask, 0.6)
    CREAM, TQ = hexc("#EFE6D0"), hexc("#17808A")
    img = mix(np.broadcast_to(TQ, (n, n, 3)), np.broadcast_to(CREAM, (n, n, 3)), mask)
    img = img * (0.93 + 0.12 * fbm(n, 6, 6, seed))[..., None]
    chip = sstep(0.7, 0.85, fbm(n, 14, 14, seed + 1))                     # сколы краски до штукатурки
    img = mix(img, np.broadcast_to(hexc("#D9CDB0"), img.shape), chip * 0.3 * (1 - mask))
    h = blur(mask, 1.2) * 0.8 + vnoise(n, 200, 200, seed + 2) * 0.05
    return Tex(np.clip(img, 0, 1), h, 0.28, bump=9.0, hp=1 / 64)


def carved_wood(n, seed=161):
    """Тёмный орех с резной решёткой-панджара: ромбы вложенные, розетка в центре каждого. Тайл 1 м, 4×4 ромба."""
    col, hw, crack = _wood_base(n, seed, "#7A5233", "#35231A", rings=24)
    x, y = _grid(n)
    k = 4
    fx, fy = (x * k) % 1.0 - 0.5, (y * k) % 1.0 - 0.5
    px = k / n
    dd = np.abs(fx) + np.abs(fy)
    groove = aa(np.abs(dd - 0.5) - 0.025, px * 1.5) + aa(np.abs(dd - 0.34) - 0.02, px * 1.5)
    r = np.sqrt(fx * fx + fy * fy)
    groove = groove + aa(np.abs(r - 0.12) - 0.022, px * 1.5) + aa(r - 0.04, px * 1.5)
    groove = np.clip(groove, 0, 1)
    col = col * (1 - 0.5 * groove)[..., None]
    worn = sstep(0.45, 0.7, fbm(n, 3, 3, seed + 7))
    col = mix(col, col * 1.3 + 0.02, worn * 0.4 * (1 - groove))
    h = hw * 0.4 - groove * 0.9
    return Tex(np.clip(col, 0, 1), h, 0.3 + 0.15 * worn, bump=9.0, hp=1 / 64)


def burlap(n, seed=171):
    """Мешковина: крупное полотняное плетение, ворсинки. Тайл 0.5 м."""
    x, y = _grid(n)
    cell = 48
    a = np.abs(np.sin(x * cell * np.pi)) ** 0.6
    b = np.abs(np.sin(y * cell * np.pi)) ** 0.6
    over = ((np.floor(x * cell) + np.floor(y * cell)) % 2 == 0)
    thread = np.where(over, a, b)
    base = mix(hexc("#A8884F"), hexc("#C9A872"), fbm(n, 6, 6, seed))
    col = base * (0.62 + 0.45 * thread)[..., None] * (0.92 + 0.16 * vnoise(n, 260, 260, seed + 1))[..., None]
    return Tex(np.clip(col, 0, 1), thread * 0.8, 0.06, bump=6.0, hp=1 / 64)


def travertine(n, seed=161, worn=False):
    """Травертин 60×60 см: тёплый бежевый, тон у каждой плиты свой, тонкий шов, горизонтальные поры и полосы, лёгкая полировка.
    worn=True — протоптанная полоса: темнее, больше царапин и потёртостей. Тайл 1.2 м (2×2 плиты)."""
    base, grout = ("#C9B58E", "#8E7F68") if worn else ("#D9C9A6", "#9B8E78")
    col, h, sm = _tiles(n, 2, 0.011, seed, base, 0.07, grout, 0.52 if not worn else 0.4, 0.12, speck=0.0, wear=0.10 if worn else 0.05, bevel=0.03)
    band = fbm(n, 2, 26, seed + 9)                                      # полосы травертина вдоль плиты
    col = col * (0.96 + 0.08 * band)[..., None]
    pore = sstep(0.8, 0.92, vnoise(n, 14, 120, seed + 7)) * sstep(0.25, 0.65, fbm(n, 3, 3, seed + 8))
    col = col * (1 - 0.22 * pore)[..., None]                            # поры — тёмные горизонтальные чёрточки
    if worn:
        scuff = sstep(0.62, 0.8, fbm(n, 9, 9, seed + 11)) * (0.5 + 0.5 * vnoise(n, 90, 90, seed + 12))
        col = col * (1 - 0.12 * scuff)[..., None]
        sm = sm * (1 - 0.25 * scuff)
    return Tex(np.clip(col, 0, 1), h - 0.04 * pore, sm, bump=2.5, hp=1 / 96)


def _strokes(n, count, seed, lmin, lmax, w):
    """Короткие изогнутые штрихи (соломины) в случайных направлениях: маска 0..1, тайлится. Длины и ширина — доли тайла."""
    rg = np.random.default_rng(seed)
    m = np.zeros((n, n))
    for _ in range(count):
        cx, cy, a = rg.random() * n, rg.random() * n, rg.random() * np.pi
        half, hw = rg.uniform(lmin, lmax) * n / 2, w * n * rg.uniform(0.7, 1.4)
        r = int(half * 1.3 + 3)
        ys, xs = np.mgrid[-r:r + 1, -r:r + 1]
        u = xs * np.cos(a) + ys * np.sin(a)
        v = -xs * np.sin(a) + ys * np.cos(a) + rg.uniform(-0.25, 0.25) * u * u / max(half, 1.0)
        d = np.hypot(np.maximum(np.abs(u) - half, 0), v) - hw
        k = np.clip(0.5 - d, 0, 1) * rg.uniform(0.5, 1.0)
        iy, ix = (ys + int(cy)) % n, (xs + int(cx)) % n
        m[iy, ix] = np.maximum(m[iy, ix], k)
    return m


def _to_mean(col, target):
    """Средний цвет слоя = цвет палитры: дальний LOD палитровый, и при подходе тон не прыгает."""
    return np.clip(col * (hexc(target) / col.reshape(-1, 3).mean(0))[None, None, :], 0, 1)


def adobe(n, seed=201, white=False):
    """Глинобитная стена (саман, «сомон сувоқ»): мазки ладонью, солома, усадочные трещины. Тайл 2 м.
    white=True — побелка поверх той же глины: протёртые места, потёки."""
    big, mid = fbm(n, 3, 3, seed, octaves=5), fbm(n, 9, 7, seed + 1)
    col = fill(n, "#CDA77E") * (0.88 + 0.24 * big)[..., None] * (0.95 + 0.1 * mid)[..., None]
    col = mix(col, fill(n, "#B4875C"), 0.45 * sstep(0.52, 0.78, fbm(n, 4, 4, seed + 2)))
    hand = vnoise(n, 7, 24, seed + 3) * 0.6 + vnoise(n, 13, 40, seed + 9) * 0.4          # следы ладони и гладилки
    light = _strokes(n, 1500, seed + 4, 0.010, 0.028, 0.0010)
    dark = _strokes(n, 600, seed + 5, 0.008, 0.020, 0.0009)
    col = paint(col, light * 0.75, hexc("#EBD5A4"))
    col = paint(col, dark * 0.55, hexc("#83603F"))
    f1, f2 = worley(n, 7, 7, seed + 6)
    yy, xx = np.mgrid[0:n, 0:n]                                                          # изломанные, а не по линейке
    dx, dy = [((fbm(n, 12, 12, seed + s) - 0.5) * 70 + (vnoise(n, 60, 60, seed + s + 1) - 0.5) * 9).astype(int) for s in (30, 40)]
    edge = (f2 - f1)[(yy + dy) % n, (xx + dx) % n]
    crack = (1 - sstep(0.0, 0.02, edge)) * sstep(0.52, 0.72, fbm(n, 4, 4, seed + 7))
    grain = vnoise(n, 300, 300, seed + 8)
    h = 0.3 * big + 0.24 * hand + 0.3 * light + 0.1 * grain - 0.55 * crack
    if white:
        drip = fbm(n, 22, 3, seed + 12)                                                  # потёки сверху вниз
        lime = fill(n, "#F3EAD6") * (0.95 + 0.07 * mid)[..., None] * (0.965 + 0.06 * drip)[..., None]
        bare = sstep(0.6, 0.86, fbm(n, 5, 5, seed + 10)) * sstep(0.35, 0.75, fbm(n, 40, 40, seed + 11))
        col = mix(lime, mix(col, lime, 0.45), np.clip(bare + 0.06 * light, 0, 1))
        h = 0.55 * h + 0.12 * (1 - bare)
    col = col * (1 - (0.22 if white else 0.38) * crack)[..., None] * (0.95 + 0.1 * grain)[..., None]
    return Tex(_to_mean(col, "#F0E6CF" if white else "#CDA77E"), h, 0.07, bump=5.0, hp=1 / 40)


def brick_pave(n, seed=221):
    """Жжёный квадратный кирпич 27 см: широкий шов, у каждого кирпича свой обжиг, ямки и сколы. Тайл 1.08 м (4×4)."""
    k = 4
    col, h, sm = _tiles(n, k, 0.024, seed, "#BE8763", 0.17, "#A8967C", 0.2, 0.05, speck=0.0, wear=0.12, bevel=0.07)
    x, y = _grid(n)
    fire = np.random.default_rng(seed + 20).random((k, k))[np.floor(y * k).astype(int) % k, np.floor(x * k).astype(int) % k] - 0.5
    brick = sstep(0.1, 0.4, h)
    col = col * (1 + brick[..., None] * fire[..., None] * np.array([0.05, -0.02, -0.12])[None, None, :])
    p1, _ = worley(n, 70, 70, seed + 21)
    pit = (1 - sstep(0.1, 0.26, p1)) * sstep(0.45, 0.7, vnoise(n, 30, 30, seed + 23)) * brick
    col = col * (1 - 0.2 * pit)[..., None] * (0.94 + 0.12 * vnoise(n, 240, 240, seed + 22))[..., None]
    return Tex(_to_mean(col, "#BE805C"), h - 0.12 * pit, sm, bump=4.0, hp=1 / 96)


# ---------------------------------------------------------------- риштанские ляганы: четыре росписи в одном слое (2×2)
_RI = {"milk": "#F4EEDC", "cobalt": "#1B3F96", "turq": "#1799A6", "aqua": "#7CC7C4", "mang": "#3A2A35", "ochre": "#D79A3A", "leaf": "#3F8C6A", "rust": "#A9472E"}


def _fold(th, k, off=0.0):
    """Угол внутри своей доли из k (−π/k..π/k) и номер доли."""
    w = 2 * np.pi / k
    t = (th - off) / w
    i = np.floor(t + 0.5)
    return (t - i) * w, i.astype(int) % k


def _plate(n, kind, seed):
    """Роспись блюда в круге r < 1 (клетка n×n): кайма, поле, медальон; контур марганцевый, мазок неровный — рука, не печать."""
    yy, xx = np.mgrid[0:n, 0:n].astype(np.float64)
    x, y = (xx + 0.5) / n * 2 - 1, 1 - (yy + 0.5) / n * 2
    x = x + (fbm(n, 5, 5, seed) - 0.5) * 0.022                               # дрожь руки
    y = y + (fbm(n, 5, 5, seed + 1) - 0.5) * 0.022
    r, th = np.hypot(x, y), np.arctan2(y, x)
    px = 2.6 / n
    C = {k: hexc(v) for k, v in _RI.items()}
    img = fill(n, C["milk"])
    relief = np.zeros((n, n))

    def put(d, col, line=0.012):
        """Мазок: контур и заливка по знаковому расстоянию d."""
        nonlocal img, relief
        if line > 0:
            img = paint(img, aa(d - line, px), C["mang"])
        m = aa(d, px)
        img = paint(img, m, C[col])
        relief = np.maximum(relief, m)

    def local(k, off=0.0):
        a, i = _fold(th, k, off)
        return r * np.cos(a), r * np.sin(a), i

    def ell(u, v, cu, cv, a, b):
        return (np.sqrt(((u - cu) / a) ** 2 + ((v - cv) / b) ** 2) - 1) * min(a, b)

    def almond(u, v, u0, u1, w):
        """Лист-миндалина между u0 и u1 по лучу, полуширина w."""
        c, h = (u0 + u1) / 2, (u1 - u0) / 2
        R = (h * h + w * w) / (2 * w)
        return np.maximum(np.hypot(u - c, v - (w - R)), np.hypot(u - c, v + (w - R))) - R

    def ringband(r0, r1):
        return np.maximum(r0 - r, r - r1)

    if kind == 0:                                                              # «анор»: гранаты по кругу
        put(ringband(0.84, 1.3), "cobalt")
        u, v, _ = local(36)
        put(ell(u, v, 0.915, 0, 0.05, 0.03), "milk", 0)
        put(ringband(0.765, 0.80), "turq", 0.008)
        u, v, _ = local(8, np.pi / 8)
        put(np.abs(r - (0.5 + 0.09 * np.cos(8 * th))) - 0.008, "leaf", 0)      # лоза
        put(almond(u, v, 0.33, 0.68, 0.062), "leaf")
        put(almond(u, v, 0.40, 0.61, 0.022), "aqua", 0)
        u, v, _ = local(8)
        for dv in (-0.045, 0.0, 0.045):
            put(almond(u, v - dv * (u - 0.55) * 9, 0.60, 0.735, 0.020), "rust", 0.008)
        put(ell(u, v, 0.50, 0, 0.125, 0.118), "rust")
        put(ell(u, v, 0.49, 0, 0.072, 0.066), "milk", 0.006)
        for du, dv in ((0.03, 0), (-0.03, 0), (0, 0.03), (0, -0.03), (0, 0)):
            put(np.hypot(u - 0.49 - du, v - dv) - 0.0135, "cobalt", 0)
        put(r - 0.235, "cobalt")
        u, v, _ = local(8)
        put(almond(u, v, 0.045, 0.215, 0.05), "milk", 0)
        put(almond(u, v, 0.085, 0.18, 0.022), "turq", 0)
        put(r - 0.055, "ochre")
    elif kind == 1:                                                            # «гирих»: двенадцатилучевая звезда из прямых
        put(ringband(0.84, 1.3), "turq")
        a, _ = _fold(th, 28)
        zig = np.abs(r - 0.92 - 0.045 * (np.abs(a) / (np.pi / 28) * 2 - 1)) - 0.013
        put(np.maximum(zig, ringband(0.845, 1.3)), "milk", 0)
        cnt = np.zeros((n, n), int)
        lines = np.full((n, n), 9.0)
        for i in range(12):
            f = i * np.pi / 6
            d = x * np.cos(f) + y * np.sin(f) - 0.40
            cnt += d > 0
            lines = np.minimum(lines, np.abs(d))
        cols = ["milk", "cobalt", "milk", "turq", "ochre", "cobalt", "turq"]
        inside = aa(r - 0.80, px)
        for k, c in enumerate(cols):
            img = paint(img, inside * (cnt == k), C[c])
        img = paint(img, inside * aa(lines - 0.0135, px), C["mang"])
        img = paint(img, inside * aa(lines - 0.0065, px), C["milk"])
        relief = np.maximum(relief, inside * aa(lines - 0.013, px))
        put(ringband(0.79, 0.825), "cobalt", 0.006)
        u, v, _ = local(12, np.pi / 12)
        put(almond(u, v, 0.09, 0.335, 0.042), "turq", 0.009)
        put(almond(u, v, 0.15, 0.28, 0.016), "milk", 0)
        u, v, _ = local(12)
        put(almond(u, v, 0.05, 0.20, 0.030), "cobalt", 0.007)
        put(r - 0.065, "ochre", 0.01)
    elif kind == 2:                                                            # «бодом»: хвостатые миндалины на кобальте
        put(ringband(0.0, 1.3), "cobalt", 0)
        put(ringband(0.83, 1.3), "milk")
        u, v, i = local(24)
        put(ell(u, v, 0.915, 0, 0.055, 0.052), "turq", 0.009)
        put(np.hypot(u - 0.915, v) - 0.02, "milk", 0)
        u, v, _ = local(24, np.pi / 24)
        put(almond(u, v, 0.86, 0.985, 0.018), "rust", 0)
        for j, (off, col, c2) in enumerate(((0.0, "milk", "turq"), (np.pi / 6, "aqua", "rust"))):
            u, v, _ = local(6, off)
            best = np.full((n, n), 9.0)
            inner = np.full((n, n), 9.0)
            size = 1.0 if j == 0 else 0.66
            cu, cv = (0.50, -0.03) if j == 0 else (0.655, 0.0)
            for q in range(18):
                t = q / 17
                ang = -2.2 + t * 3.1
                R = 0.115 * (0.25 + t)
                pu, pv = cu + size * (0.02 + R * np.cos(ang) + 0.10 * t), cv + size * (R * np.sin(ang))
                rad = size * 0.098 * (1 - t) ** 0.85 + 0.006
                best = np.minimum(best, np.hypot(u - pu, v - pv) - rad)
                inner = np.minimum(inner, np.hypot(u - pu, v - pv) - rad * 0.55)
            put(best, col, 0.010)
            put(inner, c2, 0)
            put(np.hypot(u - cu + 0.02 * size, v - cv + 0.02) - 0.024 * size, "ochre", 0.006)
        put(ringband(0.265, 0.285), "aqua", 0)
        put(r - 0.235, "milk")
        u, v, _ = local(10)
        put(almond(u, v, 0.06, 0.215, 0.04), "turq", 0.008)
        put(r - 0.06, "rust", 0.01)
    else:                                                                      # «куёш»: закрученные лепестки солнца
        put(ringband(0.85, 1.3), "cobalt")
        u, v, _ = local(30)
        put(np.hypot(u - 0.925, v) - 0.042, "milk", 0)
        put(np.hypot(u - 0.925, v) - 0.02, "turq", 0)
        cols = ("turq", "milk", "cobalt", "milk", "ochre", "milk", "cobalt", "milk")
        a, i = _fold(th + 1.15 * (r - 0.3), 24)
        w = np.pi / 24
        d = (np.abs(a) - w * 0.93) * r
        petal = np.maximum(d, np.maximum(0.30 - r, r - (0.79 - 0.09 * (np.abs(a) / w) ** 2)))
        for k in range(8):
            m = (i % 8) == k
            img = paint(img, aa(petal - 0.010, px) * m, C["mang"])
            img = paint(img, aa(petal, px) * m, C[cols[k]])
        relief = np.maximum(relief, aa(petal, px))
        vein = np.maximum(np.abs(a) * r - 0.006, np.maximum(0.36 - r, r - 0.68))
        img = paint(img, aa(vein, px), C["aqua"])
        put(r - 0.30, "milk")
        u, v, _ = local(12)
        put(almond(u, v, 0.10, 0.275, 0.036), "cobalt", 0.007)
        u, v, _ = local(12, np.pi / 12)
        put(np.hypot(u - 0.225, v) - 0.016, "rust", 0)
        put(r - 0.095, "turq", 0.01)
        put(r - 0.045, "ochre", 0.008)
    # глазурь: где гуще, где жиже; мелкий кракелюр; кромка потёрта до черепка
    glaze = fbm(n, 9, 9, seed + 2)
    img = img * (0.90 + 0.19 * glaze)[..., None]
    f1, f2 = worley(n, 34, 34, seed + 3)
    crack = (1 - sstep(0.0, 0.035, f2 - f1)) * sstep(0.5, 0.75, fbm(n, 4, 4, seed + 4))
    img = img * (1 - 0.10 * crack)[..., None]
    worn = sstep(0.975, 1.0, r) * (1 - sstep(1.02, 1.05, r)) * sstep(0.45, 0.6, fbm(n, 16, 16, seed + 5))      # углы клетки чистые: ими расписаны бока кувшинов
    img = mix(img, fill(n, "#B98A63"), 0.65 * worn)
    return np.clip(img, 0, 1), blur(relief, 1.2) * 0.4 - 0.1 * crack, 0.88 - 0.35 * worn


def rishtan(n, seed=301):
    """Четыре расписных блюда в одном слое; клетка 0 — слева внизу (v снизу вверх), дальше вправо и вверх."""
    h = n // 2
    cells = [_plate(h, k, seed + 40 * k) for k in range(4)]
    join = lambda j: np.concatenate([np.concatenate([cells[2][j], cells[3][j]], 1), np.concatenate([cells[0][j], cells[1][j]], 1)], 0)
    return Tex(join(0), join(1), join(2), bump=2.0, hp=1 / 128)


def arch_slices(n):
    """Слои Arch в порядке GROUPS['Arch']."""
    from posht_tex_craft import ganch_carve
    return [wall_tile(n), floor_tile(n), floor_tile_dark(n), marble(n), majolica(n), ganch(n), carved_wood(n), burlap(n),
            travertine(n), travertine(n, seed=171, worn=True), adobe(n), adobe(n, seed=241, white=True), brick_pave(n), rishtan(n), ganch_carve(n)]
