"""Текстуры v1 (этап 6, проба 17.12): процедурные текстуры в numpy + геометрия с настоящими UV.

Идея:
- Текстуры рисуются кодом (numpy), без скачивания и без запекания Cycles: цвет (sRGB), высота -> нормали и AO.
  Каждая группа (Wood, Cloth, Goods) — один «массив» квадратных слоёв SLICE×SLICE, склеенных в ОДНУ строку PNG:
  T_TEX_<группа>_A.png (цвет), _N.png (нормали, OpenGL), _M.png (R AO, G гладкость, B металл).
  Unity импортирует строку как Texture2DArray (TexArrayPostprocessor: столбцов = ширина / высота).
- Материал Blender "TEX_<группа>" -> в Unity общий "M_TEX_<группа>" (шейдер Posht/Textured): одна группа = 1 draw call.
- Номер слоя и сила ветра кодируются в UV0 (иначе пришлось бы переписывать проходы URP Lit):
  U = u + 32 + 64*слой,  V = v + 32 + 64*ветер(0..7).  u, v — обычные тайлящиеся координаты (|u|,|v| < 30).
  Слой постоянен в пределах грани (раскодирует фрагментный шейдер); ветер меняется от вершины к вершине,
  поэтому его снимает ВЕРШИННЫЙ шейдер до интерполяции (иначе v «размажется» между уровнями).
  Превью-материал Blender ветер не видит (PREVIEW = True). Вторичные UV (лайтмапы) Unity строит сам — их не трогаем.
- palettize() оставляет UV граней с TEX_-материалами, остальным граням меша даёт клетку палитры как раньше.
"""
import math
import os
import struct
import zlib

import bmesh
import bpy
import numpy as np
from mathutils import Matrix, Vector

import posht_lib as L

TEX_DIR = os.path.join(L.ROOT, "Assets", "_Project", "Art", "Textures", "Tex")
SLICE = 1024
ENC = 64.0
WIND_LEVELS = 7
PREVIEW = False  # рендер в Blender: без кода ветра (его снимает только вершинный шейдер Unity)

# Слои групп. Порядок = индекс слоя в массиве; новые слои — только в конец.
GROUPS = {
    "Wood": ["PineRaw", "DarkOld", "PaintGreen", "PaintBlue"],
    "Cloth": ["IkatA", "IkatB", "IkatC", "SuzaniA", "SuzaniB", "SuzaniC", "Carpet", "Canvas"],
    "Goods": ["MelonGulyabi", "MelonTorpedo"],
}


def slice_of(group, name):
    return GROUPS[group].index(name)


# ======================================================================== numpy: шум и фильтры (всё тайлится)
def _grid(n):
    y, x = np.mgrid[0:n, 0:n].astype(np.float64) / n
    return x, y


def vnoise(n, cx, cy, seed):
    """Тайлящийся value-noise n×n из cx×cy клеток (cx — по горизонтали/u, cy — по вертикали)."""
    g = np.random.default_rng(seed).random((cy, cx))
    x = np.arange(n) * cx / n
    y = np.arange(n) * cy / n
    x0 = np.floor(x).astype(int)
    y0 = np.floor(y).astype(int)
    fx = x - x0
    fy = y - y0
    fx = fx * fx * (3 - 2 * fx)
    fy = fy * fy * (3 - 2 * fy)
    x1 = (x0 + 1) % cx
    y1 = (y0 + 1) % cy
    top = g[y0][:, x0] + (g[y0][:, x1] - g[y0][:, x0]) * fx
    bot = g[y1][:, x0] + (g[y1][:, x1] - g[y1][:, x0]) * fx
    return top + (bot - top) * fy[:, None]


def fbm(n, cx, cy, seed, octaves=4):
    out = np.zeros((n, n))
    amp, tot = 1.0, 0.0
    for o in range(octaves):
        out += vnoise(n, cx << o, cy << o, seed + 17 * o) * amp
        tot += amp
        amp *= 0.5
    return out / tot


def worley(n, cx, cy, seed):
    """F1, F2 (в долях клетки) тайлящегося шума Ворлея."""
    r = np.random.default_rng(seed)
    jx = r.random((cy, cx))
    jy = r.random((cy, cx))
    x, y = _grid(n)
    gx, gy = x * cx, y * cy
    ix, iy = np.floor(gx).astype(int), np.floor(gy).astype(int)
    f1 = np.full((n, n), 9.0)
    f2 = np.full((n, n), 9.0)
    for dy in (-1, 0, 1):
        for dx in (-1, 0, 1):
            cxi, cyi = ix + dx, iy + dy
            px = cxi + jx[cyi % cy, cxi % cx]
            py = cyi + jy[cyi % cy, cxi % cx]
            d = np.sqrt((gx - px) ** 2 + (gy - py) ** 2)
            f2 = np.where(d < f1, f1, np.minimum(f2, d))
            f1 = np.minimum(f1, d)
    return f1, f2


def blur(a, sigma):
    """Гауссово размытие с заворотом краёв (FFT)."""
    if sigma <= 0:
        return a
    fy = np.fft.fftfreq(a.shape[0])[:, None]
    fx = np.fft.rfftfreq(a.shape[1])[None, :]
    k = np.exp(-2 * (np.pi * sigma) ** 2 * (fx ** 2 + fy ** 2))
    return np.fft.irfft2(np.fft.rfft2(a) * k, s=a.shape)


def sstep(e0, e1, x):
    t = np.clip((x - e0) / (e1 - e0), 0, 1)
    return t * t * (3 - 2 * t)


def hexc(h):
    h = h.lstrip("#")
    return np.array([int(h[i:i + 2], 16) / 255.0 for i in (0, 2, 4)])


def mix(a, b, t):
    """a, b — цвет (3,) или картинка (n,n,3); t — (n,n) или число."""
    t = np.asarray(t)
    if t.ndim == 2:
        t = t[..., None]
    return a + (b - a) * t


def paint(img, mask, col):
    """Залить цвет по маске (0..1) поверх картинки."""
    return mix(img, np.broadcast_to(col, img.shape), mask)


def fill(n, col):
    return np.broadcast_to(hexc(col) if isinstance(col, str) else col, (n, n, 3)).copy()


def aa(d, px):
    """Мягкая маска «d < 0» шириной в пиксель (d — знаковое расстояние в тех же единицах, что px)."""
    return np.clip(0.5 - d / px, 0, 1)


class Tex:
    """Слой: цвет sRGB (n,n,3), высота (n,n, условные единицы ~0..1), гладкость, металл, сила рельефа."""

    def __init__(self, albedo, height, smooth, metal=0.0, bump=6.0, ao=1.0):
        self.albedo, self.height, self.smooth, self.metal, self.bump, self.ao = albedo, height, smooth, metal, bump, ao


# ======================================================================== слои: дерево
def _wood_base(n, seed, light, dark, rings=22):
    """Волокна вдоль u (горизонталь). Тайл = 1.0 м вдоль волокон × 0.5 м поперёк."""
    x, y = _grid(n)
    warp = fbm(n, 2, 5, seed) * 3.0 + fbm(n, 4, 12, seed + 1) * 0.8
    # сучки: годичные кольца огибают их
    r = np.random.default_rng(seed + 9)
    knot = np.zeros((n, n))
    for _ in range(2):
        kx, ky = r.random(), r.random()
        dx = (x - kx + 0.5) % 1 - 0.5
        dy = (y - ky + 0.5) % 1 - 0.5
        d = np.sqrt((dx / 0.035) ** 2 + (dy / 0.05) ** 2)
        knot = np.maximum(knot, np.exp(-d * d * 0.5))
        warp += 1.6 * np.exp(-d * 0.35) * np.sign(dy + 1e-6)
    ring = 0.5 + 0.5 * np.sin((y * rings + warp) * 2 * np.pi)
    ring = blur(ring ** 1.6, 1.0)
    fibre = vnoise(n, 6, 300, seed + 2) * 0.6 + vnoise(n, 12, 600, seed + 3) * 0.4
    broad = fbm(n, 3, 4, seed + 6)
    t = np.clip(0.3 * (1 - ring) + 0.3 * fibre + 0.4 * broad - knot * 0.7, 0, 1)
    col = mix(hexc(dark), hexc(light), t)
    # трещинки вдоль волокон
    cr = np.abs(fbm(n, 3, 40, seed + 4) - 0.5)
    crack = 1 - sstep(0.004, 0.012, cr)
    crack *= sstep(0.55, 0.7, fbm(n, 2, 3, seed + 5))
    col = col * (1 - 0.55 * crack[..., None])
    h = 0.35 * fibre + 0.25 * (1 - ring) - 0.9 * crack - 0.2 * knot
    return col, h, crack


def wood_pine(n, seed=1):
    """Сырая сосна ящиков: светлая, местами посеревшая, пятна от фруктов и рук."""
    col, h, crack = _wood_base(n, seed, "#C9A777", "#8E6A44", rings=18)
    grey = sstep(0.5, 0.72, fbm(n, 3, 5, seed + 20))
    col = mix(col, col.mean(axis=2, keepdims=True) * np.array([1.0, 0.98, 0.95]) * 0.95, grey * 0.55)
    dirt = sstep(0.55, 0.8, fbm(n, 4, 4, seed + 21))
    col = col * (1 - 0.25 * dirt[..., None])
    sm = 0.16 + 0.06 * dirt
    return Tex(col, h, sm, bump=7.0)


def wood_dark(n, seed=2):
    """Тёмная морёная древесина стоек: затёрта руками (светлее и глаже посередине вдоль волокон)."""
    col, h, crack = _wood_base(n, seed, "#6B4B33", "#2F2018", rings=26)
    x, y = _grid(n)
    worn = sstep(0.45, 0.7, fbm(n, 2, 6, seed + 30))
    col = mix(col, col * 1.35 + 0.03, worn * 0.6)
    sm = 0.22 + 0.25 * worn
    return Tex(col, h * 0.8, sm, bump=5.0)


def wood_paint(n, seed, paint_hex):
    """Выцветшая краска по дереву со сколами (зелёные ящики, синие рамы)."""
    col, h, crack = _wood_base(n, seed, "#B08A5E", "#6E5136", rings=20)
    chip = fbm(n, 6, 10, seed + 40, octaves=5)
    keep = sstep(0.34, 0.37, chip)  # 1 = краска на месте
    pc = hexc(paint_hex)
    fade = fbm(n, 2, 3, seed + 41)
    streak = vnoise(n, 3, 220, seed + 42)
    pcol = pc[None, None, :] * (0.9 + 0.12 * streak[..., None])
    pcol = mix(pcol, np.array([0.86, 0.85, 0.8]), 0.18 + 0.25 * fade)  # выгорание на солнце
    col = mix(col, pcol, keep)
    h = h * (1 - keep) * 0.6 + keep * (0.55 + 0.05 * streak) - crack * 0.6
    sm = 0.15 + 0.22 * keep
    return Tex(col, h, sm, bump=8.0)


# ======================================================================== слои: ткани
def _weave(n, seed, warp_k=0.06, weft_k=0.04):
    """Фактура ткани: нити основы (вертикальные) и утка — едва заметно (ниже пикселя на дистанции)."""
    a = vnoise(n, 512, 3, seed)  # тонкие вертикальные нити (основа)
    b = vnoise(n, 4, 384, seed + 1)
    return 1 + warp_k * (a - 0.5) * 2 + weft_k * (b - 0.5) * 2, a * 0.6 + b * 0.4


def ikat(n, seed, pal, cols=3, rows=2):
    """Икат/адрас: ряды ромбов-«миндалин» с гребёнками, растёкшиеся по основе края.
    pal = (фон, A, B, C, D). Тайл ≈ 0.6 м поперёк × 0.9 м вдоль основы (v)."""
    bg, A, B, C, D = [hexc(p) for p in pal]
    x, y = _grid(n)
    r = np.random.default_rng(seed)
    # сдвиг пучков основы: у каждого пучка (~5 px) свой вертикальный сдвиг -> зубчатые «растёкшиеся» края
    bw = max(2, n // 200)
    nb = n // bw + 1
    jit = r.normal(0, 1, nb)
    jit = np.convolve(np.concatenate([jit[-3:], jit, jit[:3]]), np.ones(3) / 3, "same")[3:-3]
    off = jit[(np.arange(n) // bw) % nb] * 0.011 + (vnoise(n, 24, 1, seed + 1)[0] - 0.5) * 0.02
    yy = (y + off[None, :]) % 1.0
    cy = yy * rows
    row = np.floor(cy)
    fy = cy - row - 0.5
    cx = x * cols + 0.5 * (row % 2)
    col_i = np.floor(cx)
    fx = cx - col_i - 0.5
    d = np.abs(fx) / 0.48 + np.abs(fy) / 0.5
    alt = ((col_i + row) % 2)[..., None]  # соседние столбцы меняют пары цветов
    cA = np.where(alt > 0, A, B)
    cB = np.where(alt > 0, B, A)
    img = fill(n, bg)
    ring = (d < 1.0)
    comb = (d > 0.84) & (((fy * 14) % 1.0) < 0.45)  # гребёнка по краю ромба
    img = np.where((ring & ~comb)[..., None], cA, img)
    img = np.where((d < 0.68)[..., None], C, img)
    img = np.where((d < 0.5)[..., None], cB, img)
    img = np.where((d < 0.26)[..., None], D, img)
    img = np.where((d < 0.1)[..., None], C, img)
    # «гребни» между ромбами: зигзаг-полоса цветом C
    zig = np.abs(np.abs(fx) - 0.5) < (0.05 + 0.03 * np.abs(((fy * 6) % 1.0) - 0.5))
    img = np.where((zig & (d > 1.05))[..., None], C, img)
    # пятнышки-«капли» на фоне
    dot = (np.abs(fy) > 0.38) & (np.abs(fx) < 0.06)
    img = np.where((dot & (d > 1.0))[..., None], D, img)
    weave, wh = _weave(n, seed + 3)
    tone = 0.93 + 0.1 * fbm(n, 3, 2, seed + 4)
    img = img * (weave * tone)[..., None]
    lum = img.mean(-1, keepdims=True)
    img = lum + (img - lum) * 1.2  # атлас насыщенный, не «застиранный»
    # атлас — шёлк: блеск сильнее, переливы по основе
    sm = 0.4 + 0.1 * vnoise(n, 40, 2, seed + 5)
    h = wh * 0.25
    return Tex(np.clip(img, 0, 1), h, sm, bump=2.0)


def canvas(n, seed=7, base="#E9DFC8"):
    img = fill(n, base)
    weave, wh = _weave(n, seed, 0.08, 0.08)
    stain = sstep(0.55, 0.8, fbm(n, 3, 3, seed + 1))
    img = img * weave[..., None] * (1 - 0.12 * stain[..., None])
    return Tex(np.clip(img, 0, 1), wh * 0.4, 0.12, bump=2.0)


def suzani(n, seed, base, m1, m2, m3, leaf, aspect=1.85):
    """Сюзане: льняное полотно, кайма с розетками, центральный медальон-«ой» с лепестками, малые медальоны,
    лозы с листьями. Вышивка приподнята (высота) и с косыми стежками. Слой = всё полотно (не тайлится):
    u — по ширине (0..1), v — по высоте (1 сверху). Рисуем в метрах полотна шириной 1 и высотой aspect."""
    x, y = _grid(n)
    X, Y = x, y * aspect  # «метры» полотна (Y сверху вниз)
    px = 1.0 / n
    B, M1, M2, M3, LF = [hexc(c) for c in (base, m1, m2, m3, leaf)]
    img = fill(n, B)
    emb = np.zeros((n, n))  # маска вышивки

    def put(mask, col):
        nonlocal img, emb
        img = paint(img, mask, col)
        emb = np.maximum(emb, mask)

    def rosette(cx_, cy_, R, petals, cols):
        dx, dy = X - cx_, Y - cy_
        rr = np.sqrt(dx * dx + dy * dy)
        th = np.arctan2(dy, dx)
        put(aa(rr - R * (0.8 + 0.2 * np.cos(petals * th)), px), cols[0])
        put(aa(rr - R * 0.62, px), cols[1])
        put(aa(rr - R * (0.42 + 0.06 * np.cos(petals * th + np.pi)), px), cols[2])
        put(aa(rr - R * 0.2, px), cols[3])
        put(aa(rr - R * 0.08, px), cols[1])

    # кайма
    b = 0.085
    edge = np.minimum(np.minimum(X, 1 - X), np.minimum(Y, aspect - Y))
    put(aa(edge - b, px) * (1 - aa(edge - 0.012, px)), M2)
    put(aa(np.abs(edge - b + 0.006) - 0.004, px), M3)
    # розетки в кайме
    step = 0.16
    for t in np.arange(step / 2, 1, step):
        for (cx_, cy_) in ((t, b / 2 + 0.004), (t, aspect - b / 2 - 0.004)):
            dx, dy = X - cx_, Y - cy_
            put(aa(np.sqrt(dx * dx + dy * dy) - 0.026, px), M1)
            put(aa(np.sqrt(dx * dx + dy * dy) - 0.011, px), M3)
    for t in np.arange(step / 2, aspect, step):
        for cx_ in (b / 2 + 0.004, 1 - b / 2 - 0.004):
            dx, dy = X - cx_, Y - t
            put(aa(np.sqrt(dx * dx + dy * dy) - 0.026, px), M1)
            put(aa(np.sqrt(dx * dx + dy * dy) - 0.011, px), M3)
    # лозы: синусоиды от центра к малым медальонам, листья — эллипсы вдоль лозы
    r = np.random.default_rng(seed)
    for side in (-1, 1):
        for k in range(3):
            y0 = aspect * (0.22 + 0.28 * k)
            vy = y0 + 0.05 * np.sin((X - 0.5) * 9 * side + k)
            put(aa(np.abs(Y - vy) - 0.006, px) * (np.abs(X - 0.5) > 0.12) * (np.abs(X - 0.5) < 0.38), LF)
        for _ in range(10):
            lx, ly = 0.15 + r.random() * 0.7, 0.15 + r.random() * (aspect - 0.3)
            a = r.random() * np.pi
            dx, dy = X - lx, Y - ly
            u = dx * np.cos(a) + dy * np.sin(a)
            v = -dx * np.sin(a) + dy * np.cos(a)
            put(aa(np.sqrt((u / 0.035) ** 2 + (v / 0.014) ** 2) - 1, px * 30), LF)
    # малые медальоны
    for sx in (-1, 1):
        for sy in (-1, 1):
            rosette(0.5 + sx * 0.25, aspect / 2 + sy * aspect * 0.3, 0.11, 8, (M1, M3, M2, M1))
    # центральный медальон с венком лепестков
    cxm, cym = 0.5, aspect / 2
    R0 = 0.27
    for k in range(10):
        a = 2 * np.pi * k / 10
        dx, dy = X - (cxm + np.cos(a) * R0 * 1.22), Y - (cym + np.sin(a) * R0 * 1.22)
        put(aa(np.sqrt(dx * dx + dy * dy) - 0.04, px), (M3 if k % 2 else M2))
    rosette(cxm, cym, R0, 12, (M1, M3, M2, M1))
    # стежки: косые нитки по вышивке, лён — полотняное переплетение
    stitch = 0.5 + 0.5 * np.sin((x + y) * 2 * np.pi * n / 5.0)
    weave, wh = _weave(n, seed + 1, 0.07, 0.07)
    shade = 1 - 0.1 * emb * stitch
    age = sstep(0.5, 0.85, fbm(n, 3, 5, seed + 2))
    img = mix(img * weave[..., None], img * np.array([0.93, 0.88, 0.78]), age * 0.5) * shade[..., None]
    h = blur(emb, 1.2) * 0.9 + emb * stitch * 0.25 + wh * 0.2
    sm = 0.14 + 0.2 * emb  # шёлковая нить блестит сильнее льна
    return Tex(np.clip(img, 0, 1), h, sm, bump=5.0)


def carpet(n, seed=11):
    """Ковёр (перекинут через жердь, рулоны): бордовое поле, «гёли» по сетке, кайма по краям u.
    u — поперёк ковра (0..1, кайма у краёв), v — вдоль (тайлится)."""
    x, y = _grid(n)
    px = 1.0 / n
    F, D, W, Bl, G = [hexc(c) for c in ("#7D1F2C", "#3A1018", "#E9DCC0", "#22406E", "#C9963A")]
    img = fill(n, F)
    # гёли: восьмиугольники 3 в ряд
    cx = x * 3
    cy = y * 2
    fx = cx - np.floor(cx) - 0.5
    fy = cy - np.floor(cy) - 0.5
    oct_ = np.maximum(np.maximum(np.abs(fx), np.abs(fy)), (np.abs(fx) + np.abs(fy)) * 0.72)
    img = paint(img, aa(oct_ - 0.36, px * 3), D)
    img = paint(img, aa(oct_ - 0.3, px * 3), W)
    img = paint(img, aa(oct_ - 0.26, px * 3), F)
    quad = ((fx > 0) ^ (fy > 0))
    img = paint(img, aa(oct_ - 0.22, px * 3) * quad, Bl)
    img = paint(img, aa(oct_ - 0.22, px * 3) * (~quad), G)
    img = paint(img, aa(np.abs(fx) + np.abs(fy) - 0.07, px * 3), D)
    # кайма по краям (u)
    e = np.minimum(x, 1 - x)
    img = paint(img, (e < 0.1).astype(float), D)
    zz = np.abs(((y * 16) % 1.0) - 0.5)
    img = paint(img, ((e > 0.025) & (e < 0.075) & (np.abs(e - 0.05) < zz * 0.05)).astype(float), W)
    img = paint(img, ((e > 0.095) & (e < 0.105)).astype(float), G)
    # узелки ворса
    knots = vnoise(n, 340, 340, seed)
    img = img * (0.88 + 0.2 * knots)[..., None] * (0.92 + 0.1 * fbm(n, 2, 4, seed + 1))[..., None]
    return Tex(np.clip(img, 0, 1), knots * 0.5, 0.08, bump=3.0)


# ======================================================================== слои: товары
def melon(n, seed, skin, skin2, net, net_density=(26, 15), net_w=0.1, cover=0.75):
    """Кожура дыни: u — вокруг оси (тайлится), v — от хвостика (0) до носика (1).
    Сетка — трещины Ворлея (выпуклые), пятнистая; продольные «швы» долек светлее."""
    x, y = _grid(n)
    f1, f2 = worley(n, net_density[0], net_density[1], seed)
    e = f2 - f1
    netm = 1 - sstep(net_w * 0.5, net_w, e)
    f1b, f2b = worley(n, net_density[0] * 2, net_density[1] * 2, seed + 1)
    netm = np.maximum(netm * 0.85, (1 - sstep(net_w * 0.3, net_w * 0.7, f2b - f1b)) * 0.35)
    cov = sstep(1 - cover - 0.15, 1 - cover + 0.15, fbm(n, 5, 3, seed + 2))
    netm *= cov
    mott = fbm(n, 8, 5, seed + 3)
    col = mix(hexc(skin2), hexc(skin), sstep(0.3, 0.7, mott))
    # швы долек (10 вокруг)
    seam = 1 - sstep(0.0, 0.025, np.abs(((x * 10) % 1.0) - 0.5) - 0.47)
    col = mix(col, col * 1.12 + 0.03, seam * 0.6)
    # у хвостика/носика — зеленовато и темнее
    pole = np.maximum(sstep(0.1, 0.0, y), sstep(0.9, 1.0, y))
    col = mix(col, col * np.array([0.78, 0.82, 0.6]), pole * 0.3)
    col = mix(col, hexc(net) * (0.9 + 0.2 * mott[..., None]), netm * 0.8)
    # редкие тёмные пятнышки
    sp = sstep(0.9, 0.96, vnoise(n, 60, 36, seed + 4))
    col = col * (1 - 0.12 * sp[..., None])
    h = netm * 1.0 + mott * 0.15 - seam * 0.2
    sm = 0.45 - 0.3 * netm
    return Tex(np.clip(col, 0, 1), h, sm, bump=6.0)


def build_slices(group, n=SLICE):
    if group == "Wood":
        return [wood_pine(n, 1), wood_dark(n, 2), wood_paint(n, 3, "#4E7A45"), wood_paint(n, 4, "#3E7FA6")]
    if group == "Cloth":
        return [ikat(n, 21, ("#17808A", "#D8336F", "#F0B52A", "#F3E7CF", "#4A1F63")),
                ikat(n, 22, ("#B8282E", "#F3E7CF", "#24479A", "#E8BE45", "#1D1A33")),
                ikat(n, 23, ("#5E2F80", "#E7B83B", "#22A3A1", "#F3E7CF", "#C23A5C")),
                suzani(n, 31, "#EEE3CC", "#B82C2C", "#6E1A26", "#D9A13C", "#5E7044"),
                suzani(n, 32, "#7A1E2A", "#EADBB8", "#C3412F", "#D8A43E", "#3E5A3A"),
                suzani(n, 33, "#E9DFC6", "#7D1F2C", "#B6402E", "#2C4F7C", "#6A7A3E"),
                carpet(n, 11), canvas(n, 7)]
    if group == "Goods":
        return [melon(n, 51, "#E4B444", "#CF9A33", "#B08A55", (64, 36), 0.09, 0.62),
                melon(n, 52, "#EBD478", "#DCC35A", "#F2E9CC", (52, 30), 0.1, 0.8)]
    raise KeyError(group)


# ======================================================================== запись PNG (без Blender-конверсий цвета)
def write_png(path, img):
    """img — uint8 (h, w, ch), первая строка — верх картинки."""
    h, w, ch = img.shape
    raw = np.zeros((h, w * ch + 1), np.uint8)
    raw[:, 1:] = img.reshape(h, w * ch)

    def chunk(t, d):
        c = struct.pack(">I", len(d)) + t + d
        return c + struct.pack(">I", zlib.crc32(t + d) & 0xFFFFFFFF)
    ct = {3: 2, 4: 6}[ch]
    data = b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", struct.pack(">IIBBBBB", w, h, 8, ct, 0, 0, 0))
    data += chunk(b"IDAT", zlib.compress(raw.tobytes(), 6)) + chunk(b"IEND", b"")
    os.makedirs(os.path.dirname(path), exist_ok=True)
    with open(path, "wb") as f:
        f.write(data)


def _u8(a):
    return (np.clip(a, 0, 1) * 255 + 0.5).astype(np.uint8)


def bake_group(group, n=SLICE):
    """Рисует слои группы и пишет три PNG-строки. Возвращает пути."""
    sl = build_slices(group, n)
    A, N, M = [], [], []
    for t in sl:
        A.append(_u8(t.albedo))
        h = t.height - blur(t.height, n / 256)  # только мелкий рельеф (крупные формы — геометрия)
        h = h / (np.abs(h).max() + 1e-6)
        dx = (np.roll(h, -1, 1) - np.roll(h, 1, 1)) * 0.5 * t.bump
        dy = (np.roll(h, -1, 0) - np.roll(h, 1, 0)) * 0.5 * t.bump
        nn = np.stack([-dx, dy, np.ones_like(h)], -1)
        nn /= np.linalg.norm(nn, axis=-1, keepdims=True)
        N.append(_u8(nn * 0.5 + 0.5))
        cav = np.clip((blur(h, 3) - h) * 1.6, 0, 1)
        ao = np.clip(1 - cav * t.ao, 0.35, 1)
        sm = np.broadcast_to(t.smooth, h.shape)
        met = np.broadcast_to(t.metal, h.shape)
        M.append(_u8(np.stack([ao, sm, met], -1)))
    paths = []
    for suf, arr in (("A", A), ("N", N), ("M", M)):
        p = os.path.join(TEX_DIR, f"T_TEX_{group}_{suf}.png")
        write_png(p, np.concatenate(arr, axis=1))
        paths.append(p)
    print(f"[tex] {group}: {len(sl)} слоёв {n}px -> {os.path.relpath(paths[0], L.ROOT)}")
    return paths


# ======================================================================== материал Blender (превью + имя для Unity)
def tex_mat(group):
    """Материал TEX_<группа>: для рендера раскодирует слой из UV и берёт клетку из PNG-строки."""
    name = "TEX_" + group
    m = bpy.data.materials.get(name)
    if m:
        return m
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    nt = m.node_tree
    nd, ln = nt.nodes, nt.links
    bsdf = nd.get("Principled BSDF")
    nslices = len(GROUPS[group])
    uvn = nd.new("ShaderNodeUVMap")
    sep = nd.new("ShaderNodeSeparateXYZ")
    ln.new(uvn.outputs["UV"], sep.inputs[0])

    def op(kind, a, b=None):
        n_ = nd.new("ShaderNodeMath")
        n_.operation = kind
        for i, v in enumerate((a, b)):
            if v is None:
                continue
            if isinstance(v, (int, float)):
                n_.inputs[i].default_value = v
            else:
                ln.new(v, n_.inputs[i])
        return n_.outputs[0]
    U, V = sep.outputs[0], sep.outputs[1]
    sl = op("FLOOR", op("DIVIDE", U, ENC))
    u = op("FRACT", op("SUBTRACT", U, op("MULTIPLY", sl, ENC)))
    v = op("FRACT", V)
    uc = op("DIVIDE", op("ADD", sl, u), float(nslices))
    comb = nd.new("ShaderNodeCombineXYZ")
    ln.new(uc, comb.inputs[0])
    ln.new(v, comb.inputs[1])

    def img(suf, data):
        p = os.path.join(TEX_DIR, f"T_TEX_{group}_{suf}.png")
        im = bpy.data.images.load(p, check_existing=True)
        im.colorspace_settings.name = "Non-Color" if data else "sRGB"
        t = nd.new("ShaderNodeTexImage")
        t.image = im
        t.interpolation = "Linear"
        ln.new(comb.outputs[0], t.inputs[0])
        return t
    ta, tn, tm = img("A", False), img("N", True), img("M", True)
    sepm = nd.new("ShaderNodeSeparateColor")
    ln.new(tm.outputs[0], sepm.inputs[0])
    mul = nd.new("ShaderNodeMix")
    mul.data_type = "RGBA"
    mul.blend_type = "MULTIPLY"
    mul.inputs[0].default_value = 1.0
    ln.new(ta.outputs[0], mul.inputs[6])
    ln.new(sepm.outputs[0], mul.inputs[7])
    ln.new(mul.outputs[2], bsdf.inputs["Base Color"])
    ln.new(op("SUBTRACT", 1.0, sepm.outputs[1]), bsdf.inputs["Roughness"])
    ln.new(sepm.outputs[2], bsdf.inputs["Metallic"])
    nm = nd.new("ShaderNodeNormalMap")
    nm.uv_map = "UVMap"
    ln.new(tn.outputs[0], nm.inputs[1])
    ln.new(nm.outputs[0], bsdf.inputs["Normal"])
    m.diffuse_color = (0.6, 0.5, 0.4, 1)
    return m


def material_for(key):
    return tex_mat(key[4:]) if key.startswith("TEX_") else L.mat(key)


# ======================================================================== геометрия с UV (координаты Unity)
_M = Matrix(((-1, 0, 0), (0, 0, -1), (0, 1, 0)))  # Unity -> Blender (отражение: порядок обхода переворачиваем)


def enc(u, v, sl, wind=0.0):
    k = 0 if PREVIEW else int(round(max(0.0, min(1.0, wind)) * WIND_LEVELS))
    return (u + 32.0 + ENC * sl, v + 32.0 + ENC * k)


class TB:
    """Накопитель меша: вершины (Unity), грани с материалом и UV на каждый угол."""

    def __init__(self):
        self.verts, self.faces, self.fmat, self.fuv, self.keys = [], [], [], [], []

    def k(self, key):
        if key not in self.keys:
            self.keys.append(key)
        return self.keys.index(key)

    def vert(self, p):
        self.verts.append(Vector(p))
        return len(self.verts) - 1

    def face_idx(self, idx, key, uvs):
        """Грань по индексам (обход — против часовой, если смотреть снаружи, в осях Unity)."""
        self.faces.append(list(idx))
        self.fmat.append(self.k(key))
        self.fuv.append(list(uvs))

    def face(self, pts, key, uvs, out=None):
        pts = [Vector(p) for p in pts]
        if out is not None:
            n = Vector((0, 0, 0))
            for i in range(len(pts)):
                a, b = pts[i], pts[(i + 1) % len(pts)]
                n += Vector(((a.y - b.y) * (a.z + b.z), (a.z - b.z) * (a.x + b.x), (a.x - b.x) * (a.y + b.y)))
            if n.dot(Vector(out)) < 0:
                pts, uvs = pts[::-1], list(uvs)[::-1]
        self.face_idx([self.vert(p) for p in pts], key, uvs)

    # --- коробка с фаской: UV по осям коробки, u — вдоль самой длинной оси (волокна дерева)
    def box(self, c, size, key, sl, R=None, bevel=0.0, tile=(1.0, 0.5), uvoff=(0.0, 0.0), wind=0.0, long_axis=None):
        R = R or Matrix.Identity(3)
        t = bmesh.new()
        bmesh.ops.create_cube(t, size=1.0)
        bmesh.ops.scale(t, vec=Vector(size), verts=t.verts)
        if bevel > 0:
            bmesh.ops.bevel(t, geom=list(t.edges), offset=min(bevel, min(size) * 0.45), segments=1,
                            affect="EDGES", profile=0.5)
        la = long_axis if long_axis is not None else max(range(3), key=lambda i: size[i])
        c = Vector(c)
        for f in t.faces:
            nrm = f.normal
            kx = max(range(3), key=lambda i: abs(nrm[i]))
            plane = [i for i in range(3) if i != kx]
            if la in plane:
                ua, va = la, [i for i in plane if i != la][0]
            else:
                ua, va = plane
            pts, uvs = [], []
            for lp in f.verts:
                p = lp.co
                pts.append(c + R @ p)
                uvs.append(enc(p[ua] / tile[0] + uvoff[0], p[va] / tile[1] + uvoff[1], sl, wind))
            # create_cube даёт обход «наружу» в числах Unity — как и всё в TB (отражение учитывает finish)
            self.face_idx([self.vert(p) for p in pts], key, uvs)
        t.free()

    # --- цилиндр: u — вдоль оси, v — по окружности (в метрах / tile)
    def cyl(self, p0, p1, r, segs, key, sl, tile=(1.0, 0.5), uvoff=(0.0, 0.0), cap=True, r1=None, wind=0.0):
        p0, p1 = Vector(p0), Vector(p1)
        d = p1 - p0
        L_ = d.length
        ax = d.normalized()
        a1 = ax.orthogonal().normalized()
        a2 = ax.cross(a1)
        r1 = r if r1 is None else r1
        ring = []
        for e, (pc, rr) in enumerate(((p0, r), (p1, r1))):
            row = []
            for i in range(segs + 1):
                a = 2 * math.pi * i / segs
                row.append(pc + (a1 * math.cos(a) + a2 * math.sin(a)) * rr)
            ring.append(row)
        rm = (r + r1) / 2
        for i in range(segs):
            q = [ring[0][i], ring[0][i + 1], ring[1][i + 1], ring[1][i]]
            v0 = 2 * math.pi * rm * i / segs / tile[1] + uvoff[1]
            v1 = 2 * math.pi * rm * (i + 1) / segs / tile[1] + uvoff[1]
            u0, u1 = uvoff[0], L_ / tile[0] + uvoff[0]
            uvs = [enc(u0, v0, sl, wind), enc(u0, v1, sl, wind), enc(u1, v1, sl, wind), enc(u1, v0, sl, wind)]
            mid = (q[0] + q[2]) / 2
            self.face(q, key, uvs, out=mid - (p0 + ax * ax.dot(mid - p0)))
        if cap:
            for e, (pc, rr, sgn) in enumerate(((p0, r, -1), (p1, r1, 1))):
                pts = ring[e][:segs]
                uvs = [enc((q - pc).dot(a1) / tile[0] + uvoff[0], (q - pc).dot(a2) / tile[1] + uvoff[1], sl, wind)
                       for q in pts]
                self.face(pts, key, uvs, out=ax * sgn)

    # --- сетка (ткань): pos(i, j) и uv(i, j) — функции; двусторонняя с толщиной
    def grid(self, nx, ny, pos, uv, key, sl, out, wind=None, back_key=None, back_sl=None, thick=0.008, back=True):
        P = [[Vector(pos(i, j)) for j in range(ny + 1)] for i in range(nx + 1)]
        W = [[(wind(i, j) if wind else 0.0) for j in range(ny + 1)] for i in range(nx + 1)]
        idx = [[self.vert(P[i][j]) for j in range(ny + 1)] for i in range(nx + 1)]
        # направление «наружу» по первой ячейке
        a, b, c_ = P[0][0], P[1][0], P[0][1]
        n0 = (b - a).cross(c_ - a)
        o = Vector(out)
        flip = n0.dot(o) < 0
        for i in range(nx):
            for j in range(ny):
                cells = [(i, j), (i + 1, j), (i + 1, j + 1), (i, j + 1)]
                if flip:
                    cells = cells[::-1]
                self.face_idx([idx[p][q] for p, q in cells], key, [enc(*uv(p, q), sl, W[p][q]) for p, q in cells])
        if not back:
            return
        # обратная сторона: смещение против нормали ячеек
        nrm = [[Vector((0, 0, 0)) for _ in range(ny + 1)] for _ in range(nx + 1)]
        for i in range(nx + 1):
            for j in range(ny + 1):
                du = P[min(i + 1, nx)][j] - P[max(i - 1, 0)][j]
                dv = P[i][min(j + 1, ny)] - P[i][max(j - 1, 0)]
                nn = du.cross(dv)
                if nn.length > 1e-9:
                    nn.normalize()
                if flip:
                    nn = -nn
                nrm[i][j] = nn
        idb = [[self.vert(P[i][j] - nrm[i][j] * thick) for j in range(ny + 1)] for i in range(nx + 1)]
        bk, bs = back_key or key, (sl if back_sl is None else back_sl)
        for i in range(nx):
            for j in range(ny):
                cells = [(i, j), (i, j + 1), (i + 1, j + 1), (i + 1, j)]
                if flip:
                    cells = cells[::-1]
                self.face_idx([idb[p][q] for p, q in cells], bk, [enc(*uv(p, q), bs, W[p][q]) for p, q in cells])

    def finish(self, name, col, smooth_angle=35, merge=True):
        me = bpy.data.meshes.new(name)
        vb = [tuple(_M @ v) for v in self.verts]
        me.from_pydata(vb, [], [f[::-1] for f in self.faces])  # отражение осей -> обход назад
        uvl = me.uv_layers.new(name="UVMap")
        for p, uvs in zip(me.polygons, self.fuv):
            uvs = uvs[::-1]
            for k_, loop in enumerate(p.loop_indices):
                uvl.data[loop].uv = uvs[k_]
        for p, mi in zip(me.polygons, self.fmat):
            p.material_index = mi
        for k_ in self.keys:
            me.materials.append(material_for(k_))
        if merge:
            bm = bmesh.new()
            bm.from_mesh(me)
            bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-5)
            bm.to_mesh(me)
            bm.free()
        me.validate()
        ob = bpy.data.objects.new(name, me)
        col.objects.link(ob)
        L.shade(ob, smooth_angle=smooth_angle)
        return ob


def tris(ob):
    return sum(len(p.vertices) - 2 for p in ob.data.polygons)
