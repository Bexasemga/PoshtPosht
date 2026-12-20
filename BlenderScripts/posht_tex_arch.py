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


def arch_slices(n):
    """Слои Arch в порядке GROUPS['Arch']."""
    return [wall_tile(n), floor_tile(n), floor_tile_dark(n), marble(n), majolica(n), ganch(n), carved_wood(n), burlap(n),
            travertine(n), travertine(n, seed=171, worn=True)]
