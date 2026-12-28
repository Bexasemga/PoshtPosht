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
    "Wood": ["PineRaw", "DarkOld", "PaintGreen", "PaintBlue", "Burlap",  # Burlap (слой 4) — мешки и тележки, 19.12
             "DonkeyFur", "HorseFur", "Leather", "Blanket", "Kurpacha",  # 5..9 — ишак, лошадь, упряжь (posht_tex_hide.py)
             "CarCarpet", "SeatCloth", "Velour",  # 10..12 — салоны машин
             "Walnut", "Planks"],  # 13, 14 — орех мастерских и дощатый настил (22.12)
    "Cloth": ["IkatA", "IkatB", "IkatC", "SuzaniA", "SuzaniB", "SuzaniC", "Carpet", "Canvas",
              # одежда (этап 6, люди, 19.12): адрас ×5, тюбетейка, деним, белый хлопок — posht_tex_wear.py
              "AdrasPink", "AdrasPurple", "AdrasRed", "AdrasBlue", "AdrasGreen", "Doppi", "Denim", "CottonWhite"],
    # 29.12: новые узоры — Cloth упёрлась в 16384 px. Сюзане и ковры-панно: длинная сторона по v, 1:1.85; Kilim — тайл по v; Kurak — тайл
    "Cloth2": ["SuzaniPalak", "SuzaniBukhara", "SuzaniAnor", "SuzaniBodom", "CarpetTeke", "CarpetXiva", "Kilim", "Kurak"],
    "Goods": ["MelonGulyabi", "MelonTorpedo",
              # кожура товаров (этап 6, раскатка 17.12)
              "Watermelon", "Tomato", "AppleRed", "AppleGreen", "Pomegranate", "Cucumber", "PepperRed", "PepperYellow",
              "NonTop",
              # «россыпи» для горок на прилавках: плотно уложенные плоды/сухофрукты/специи (вид сверху, тайл)
              "PileTomato", "PileApple", "PilePomegranate", "PileGrapes", "PileCucumber", "PilePepper", "PileMelon",
              "PileWatermelon", "PileKuraga", "PileRaisin", "PileWalnut", "PileAlmond", "PileDate", "PileKurt",
              "SpiceRed", "SpiceYellow", "Zira", "PileGrapesDark"],
    # здания и интерьер (этап 6, 18.12): плитка зала, мрамор, майолика, ганч, резное дерево, мешковина (слой 1024, ≤16 слоёв)
    "Arch": ["WallTile", "FloorTile", "FloorTileDark", "Marble", "Majolica", "Ganch", "CarvedWood", "Burlap",
             "Travertine", "TravertineWorn",   # 22.12: плиты крестовых проходов зала (слои 8, 9)
             "Adobe", "AdobeWhite", "BrickPave",   # 22.12: махалля и мастерские — глина с соломой, побелка, жжёный кирпич (10..12)
             "Rishtan",   # 13 — четыре расписных лягана 2×2
             "GanchCarve"],   # 14 — резной ганч (29.12): v 0..0.5 фриз, 0.5..1 гирих для столбов (posht_tex_craft.py)
}
# Размер слоя по группе. Строка PNG = слоёв × размер; импорт Unity ограничен 16384 px -> у Goods слой 512 (до 32 слоёв).
GROUP_SLICE = {"Goods": 512}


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

    def __init__(self, albedo, height, smooth, metal=0.0, bump=6.0, ao=1.0, hp=1 / 256, aomap=None):
        """bump — в единицах слоя 1024 px (на других размерах пересчитывается); hp — сигма фильтра «только мелкий
        рельеф» в долях слоя (крупные формы обычно даёт геометрия; у «россыпей» шарики — это и есть рельеф);
        aomap — готовая карта затенения (щели между плодами), умножается на полостную."""
        self.albedo, self.height, self.smooth, self.metal, self.bump, self.ao = albedo, height, smooth, metal, bump, ao
        self.hp, self.aomap = hp, aomap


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


def _mean_to(col, target):
    """Средний цвет слоя = цвет палитры дальнего LOD: при подходе тон не прыгает."""
    return np.clip(col * (hexc(target) / col.reshape(-1, 3).mean(0))[None, None, :], 0, 1)


def wood_walnut(n, seed=51):
    """Орех мастерских: тёплый средний тон, шёлковый блеск там, где трогают руками, — верстаки, двери, колонны."""
    col, h, crack = _wood_base(n, seed, "#9A6C43", "#573721", rings=20)
    worn = sstep(0.5, 0.75, fbm(n, 2, 5, seed + 30))
    col = mix(col, col * 1.16, worn * 0.5)
    return Tex(_mean_to(col, "#7A5434"), h * 0.8, 0.24 + 0.16 * worn, bump=5.0)


def wood_planks(n, seed=61, boards=3):
    """Настил: доски поперёк тайла, у каждой свой тон, сдвиг волокон и стык; щели, шляпки гвоздей. Тайл 1.0 × 0.5 м."""
    col, h, crack = _wood_base(n, seed, "#BE9262", "#7C5836", rings=16)
    x, y = _grid(n)
    r = np.random.default_rng(seed + 7)
    b = np.floor(y * boards).astype(int)
    out, hh, gap, nail = col.copy(), h.copy(), np.zeros((n, n)), np.zeros((n, n))
    for i in range(boards):
        m = b == i
        sh = int(r.random() * n)
        tone = r.uniform(0.84, 1.14) * np.array([1.0, r.uniform(0.97, 1.02), r.uniform(0.92, 1.03)])
        out[m] = (np.roll(col, sh, 1) * tone[None, None, :])[m]
        hh[m] = np.roll(h, sh, 1)[m]
        jx = r.random()                                          # стык досок по длине
        dx = np.abs((x - jx + 0.5) % 1 - 0.5)
        gap = np.maximum(gap, m * (1 - sstep(0.0015, 0.0035, dx)))
        fy = y * boards - i
        for sx in (-0.03, 0.03):
            for ny in (0.22, 0.78):
                ddx = (x - jx - sx + 0.5) % 1 - 0.5
                d = np.hypot(ddx / 0.0042, (fy - ny) / boards / 0.0084)
                nail = np.maximum(nail, m * (1 - sstep(0.8, 1.1, d)))
    fy = (y * boards) % 1
    edge = np.minimum(fy, 1 - fy) / boards
    gap = np.maximum(gap, 1 - sstep(0.004, 0.011, edge))
    out = out * (1 - 0.72 * gap)[..., None]
    out = mix(out, np.array([0.2, 0.17, 0.15]), nail * 0.75)
    return Tex(_mean_to(out, "#A87B4F"), hh * 0.5 - 1.1 * gap + 0.25 * nail, 0.2, bump=6.0, hp=1 / 24)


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


# ======================================================================== слои: товары (кожура и «россыпи»)
# Сетка: x — u (вокруг оси плода, тайлится), y — строка картинки сверху; V = 1 - y (0 — низ/хвостик, 1 — верх/носик).
def worley_id(n, cx, cy, seed, jit=0.5):
    """Как worley(), плюс случайное число ближайшей клетки (0..1) и смещение пикселя от её точки (в клетках).
    jit < 1 — точки ближе к центрам клеток: укладка ровнее, как у плодов в ящике."""
    r = np.random.default_rng(seed)
    jx, jy, hid = r.random((cy, cx)), r.random((cy, cx)), r.random((cy, cx))
    x, y = _grid(n)
    gx, gy = x * cx, y * cy
    ix, iy = np.floor(gx).astype(int), np.floor(gy).astype(int)
    f1, f2 = np.full((n, n), 9.0), np.full((n, n), 9.0)
    cid, ox, oy = np.zeros((n, n)), np.zeros((n, n)), np.zeros((n, n))
    o = (1 - jit) / 2
    for dy in (-1, 0, 1):
        for dx in (-1, 0, 1):
            cxi, cyi = ix + dx, iy + dy
            px = cxi + o + jit * jx[cyi % cy, cxi % cx]
            py = cyi + o + jit * jy[cyi % cy, cxi % cx]
            d = np.sqrt((gx - px) ** 2 + (gy - py) ** 2)
            c = d < f1
            f2 = np.where(c, f1, np.minimum(f2, d))
            cid = np.where(c, hid[cyi % cy, cxi % cx], cid)
            ox, oy = np.where(c, gx - px, ox), np.where(c, gy - py, oy)
            f1 = np.minimum(f1, d)
    return f1, f2, cid, ox, oy


def _fr(a, k):
    return (a * k) % 1.0


def sphere_pack(n, cells, seed, size, elong=1.0, jit=0.5):
    """Укладка плодов сверху как z-буфер: две решётки шаров (верхний слой и нижний, сдвинутый на полклетки),
    в каждом пикселе побеждает самый высокий шар. Плоды перекрываются, щели — только где не достал ни один.
    Возвращает высоту, купол победителя (0..1), его id и локальные оси (a — вдоль плода, b — поперёк)."""
    x, y = _grid(n)
    gx, gy = x * cells, y * cells
    H = np.full((n, n), -0.6)
    dome, cid, A, B = np.zeros((n, n)), np.zeros((n, n)), np.zeros((n, n)), np.zeros((n, n))
    o = (1 - jit) / 2
    for layer, (sh, z0) in enumerate(((0.0, 0.0), (0.5, -0.32))):
        r = np.random.default_rng(seed + 101 * layer)
        jx, jy, hid, rr, zz = (r.random((cells, cells)) for _ in range(5))
        lx, ly = gx - sh, gy - sh
        ix, iy = np.floor(lx).astype(int), np.floor(ly).astype(int)
        for dy in (-1, 0, 1, 2):
            for dx in (-1, 0, 1, 2):
                cx_, cy_ = (ix + dx) % cells, (iy + dy) % cells
                ox = lx - (ix + dx + o + jit * jx[cy_, cx_])
                oy = ly - (iy + dy + o + jit * jy[cy_, cx_])
                h_ = hid[cy_, cx_]
                th = _fr(h_, 7.31) * np.pi
                c, s_ = np.cos(th), np.sin(th)
                a, b = ox * c + oy * s_, -ox * s_ + oy * c
                ri = size * (0.85 + 0.3 * rr[cy_, cx_])
                ea, eb = ri * math.sqrt(elong), ri / math.sqrt(elong)
                d2 = (a / ea) ** 2 + (b / eb) ** 2
                dm = np.sqrt(np.clip(1 - d2, 0, 1))
                hh = np.where(d2 < 1, z0 + 0.35 * size * zz[cy_, cx_] + dm * eb, -9.0)  # разная высота — контуры круглые, не «соты»
                win = hh > H
                H = np.where(win, hh, H)
                dome, cid = np.where(win, dm, dome), np.where(win, h_ + layer * 0.5, cid)
                A, B = np.where(win, a / ea, A), np.where(win, b / eb, B)
    return H, dome, cid % 1.0, A, B


def pile(n, seed, cols, cells, elong=1.0, size=0.62, smooth=0.55, wrinkle=0.0, wr_cells=48, dot=None, dot_r=0.16,
         gap="#3E2C1E", var=0.18, stripes=None, net=0.0, flat=1.0):
    """Плотная укладка плодов сверху (тайл, см. sphere_pack): купола перекрываются, нижний слой виден в просветах.
    elong — вытянутость (огурцы, финики, миндаль, зира), повёрнуты случайно; wrinkle — морщинки (курага, изюм,
    орехи); dot — хвостик/чашечка (цвет), stripes — (цвет, число) полосы вдоль плода (арбуз); net — сетка дыни."""
    H, dome, cid, a, b = sphere_pack(n, cells, seed, size, elong, jit=0.85 if cells <= 8 else 0.6)
    ea = eb = 1.0  # a, b уже нормированы на полуоси
    pal = np.array([hexc(q) for q in cols])
    k = np.minimum((_fr(cid, 13.7) * len(cols)).astype(int), len(cols) - 1)
    col = pal[k] * (1 - var / 2 + var * _fr(cid, 71.3))[..., None]
    mott = fbm(n, cells * 3, cells * 3, seed + 5, 3)
    col = col * (0.9 + 0.2 * mott)[..., None]
    lo = H > -0.5
    hn = np.clip((H + 0.35) / (size * 1.2 + 0.35), 0, 1)  # 0 — дно щели, 1 — макушка верхнего плода
    h = hn * flat + mott * 0.05
    if stripes:
        st = 1 - sstep(0.18, 0.3, np.abs(((b / eb + 1) * stripes[1] / 2 + (mott - 0.5) * 0.6) % 1.0 - 0.5))
        col = mix(col, hexc(stripes[0]) * (0.85 + 0.3 * mott[..., None]), st * 0.85)
    if net:
        g1, g2 = worley(n, cells * 9, cells * 9, seed + 9)
        nm = (1 - sstep(0.04, 0.1, g2 - g1)) * net
        col = mix(col, col * 0.8 + 0.12, nm)
        h = h + nm * 0.08
    if wrinkle:
        wr = 1 - np.abs(fbm(n, wr_cells, wr_cells, seed + 7, 3) * 2 - 1)
        h = h + wrinkle * 0.25 * wr * dome
        col = col * (1 - 0.3 * wrinkle * (1 - wr) * dome)[..., None]
    if dot:
        dd = np.sqrt((a - _fr(cid, 3.3) * 0.3 + 0.15) ** 2 + (b - _fr(cid, 5.9) * 0.3 + 0.15) ** 2)
        dm = aa(dd - dot_r * (0.8 + 0.4 * _fr(cid, 9.1)), 0.04) * (dome > 0.3)
        col = mix(col, hexc(dot) * (0.8 + 0.3 * mott[..., None]), dm)
        h = h + dm * 0.05
    shade = np.clip(0.35 + 0.65 * hn, 0, 1) * (0.55 + 0.45 * sstep(0.0, 0.4, dome))  # нижний слой и края в тени
    col = col * (0.7 + 0.3 * np.sqrt(dome))[..., None]  # к краю плода темнее: круглое читается и без света
    col = mix(hexc(gap), col, lo * sstep(0.0, 0.12, dome))
    sm = (smooth * (0.4 + 0.6 * shade)).astype(np.float64)
    return Tex(np.clip(col, 0, 1), h, sm, bump=3.0 * cells * flat, hp=1 / 8, aomap=0.25 + 0.75 * shade)


def powder(n, seed, base, alt, smooth=0.08):
    """Молотая специя горкой: мелкое зерно, лёгкие осыпи и комочки."""
    g = vnoise(n, n // 2, n // 2, seed)
    big = fbm(n, 4, 4, seed + 1)
    lumps = 1 - sstep(0.0, 0.25, worley(n, 18, 18, seed + 2)[0])
    col = mix(hexc(base), hexc(alt), sstep(0.3, 0.7, big)) * (0.86 + 0.26 * g)[..., None]
    col = col * (1 - 0.12 * lumps)[..., None]
    h = big * 0.6 + g * 0.25 + lumps * 0.3
    return Tex(np.clip(col, 0, 1), h, smooth, bump=3.0, hp=1 / 32)


def watermelon(n, seed):
    """Арбуз: светлый фон, тёмные «рваные» полосы вдоль плода, земляное жёлтое пятно с одного бока."""
    x, y = _grid(n)
    jag = (fbm(n, 4, 24, seed) - 0.5) * 0.45 + (vnoise(n, 16, 96, seed + 1) - 0.5) * 0.16
    ph = (x * 16 + jag) % 1.0
    stripe = 1 - sstep(0.22, 0.32, np.abs(ph - 0.5))
    mott = fbm(n, 12, 16, seed + 2)
    base = mix(hexc("#8DBB55"), hexc("#6E9C3E"), sstep(0.3, 0.75, mott))
    veins = 1 - sstep(0.0, 0.06, np.abs(fbm(n, 24, 40, seed + 3, 3) - 0.5))
    dark = hexc("#1E4A22") * (0.85 + 0.3 * mott[..., None])
    col = mix(base, dark, stripe)
    col = mix(col, col * 0.75, veins * (1 - stripe) * 0.5)
    spot = sstep(0.32, 0.12, np.sqrt(((x - 0.62) * 2.2) ** 2 + ((y - 0.5) * 1.1) ** 2) + (fbm(n, 6, 6, seed + 4) - 0.5) * 0.2)
    col = mix(col, hexc("#D9C46C") * (0.9 + 0.2 * mott[..., None]), spot * 0.9)
    pole = np.maximum(sstep(0.08, 0.0, y), sstep(0.92, 1.0, y))
    col = mix(col, col * 0.7, pole * 0.5)
    h = mott * 0.3 + stripe * 0.08
    return Tex(np.clip(col, 0, 1), h, 0.62 - 0.2 * spot, bump=2.5)


def tomato(n, seed):
    """Помидор: глянцевый красный, у плодоножки (V→1) оранжево-зеленоватые плечики и лучики."""
    x, y = _grid(n)
    V = 1 - y
    mott = fbm(n, 6, 4, seed)
    col = mix(hexc("#C9281B"), hexc("#E0471F"), sstep(0.35, 0.7, mott))
    sh = sstep(0.72, 0.95, V)
    rays = 0.5 + 0.5 * np.cos(x * 2 * np.pi * 5)
    col = mix(col, hexc("#D9792A"), sh * (0.35 + 0.25 * rays))
    col = mix(col, hexc("#8C8A2C"), sstep(0.9, 0.99, V) * 0.6)
    sp = sstep(0.9, 0.96, vnoise(n, 90, 60, seed + 1))
    col = col * (1 + 0.08 * sp[..., None])
    h = mott * 0.2 + rays * sh * 0.15
    return Tex(np.clip(col, 0, 1), h, 0.82, bump=1.5)


def apple(n, seed, base, blush, streak, amount):
    """Яблоко: фон, румянец пятном, тонкие продольные штрихи по румянцу, светлые чечевички."""
    x, y = _grid(n)
    V = 1 - y
    bl = sstep(0.3, 0.7, fbm(n, 3, 2, seed + 1)) * amount
    stk = sstep(0.5, 0.85, vnoise(n, 64, 4, seed) * 0.7 + vnoise(n, 128, 6, seed + 3) * 0.3)
    col = mix(hexc(base), hexc(blush), bl)
    col = mix(col, hexc(streak), stk * bl * 0.6)
    dots = sstep(0.94, 0.975, vnoise(n, 96, 64, seed + 2))
    col = mix(col, col * 0.6 + 0.35, dots * 0.7)
    cav = np.maximum(sstep(0.9, 1.0, V), sstep(0.1, 0.0, V))
    col = mix(col, col * np.array([0.7, 0.75, 0.45]), cav * 0.6)
    h = fbm(n, 16, 12, seed + 4, 3) * 0.2 - dots * 0.1
    return Tex(np.clip(col, 0, 1), h, 0.66, bump=1.5)


def pomegranate(n, seed):
    """Гранат: кожистая, красная с тёмными разводами и желтоватыми пятнами, матовая."""
    x, y = _grid(n)
    big = fbm(n, 5, 4, seed)
    col = mix(hexc("#A6222A"), hexc("#C9402F"), sstep(0.3, 0.7, big))
    blot = sstep(0.6, 0.75, fbm(n, 8, 6, seed + 1))
    col = mix(col, hexc("#6E1820"), blot * 0.7)
    yel = sstep(0.68, 0.8, fbm(n, 4, 3, seed + 2))
    col = mix(col, hexc("#C98A4E"), yel * 0.6)
    leather = fbm(n, 64, 64, seed + 3, 3)
    sp = sstep(0.92, 0.97, vnoise(n, 120, 100, seed + 4))
    col = col * (0.92 + 0.12 * leather[..., None]) * (1 - 0.25 * sp[..., None])
    h = leather * 0.5 + blot * 0.1
    return Tex(np.clip(col, 0, 1), h, 0.38, bump=3.0)


def cucumber(n, seed):
    """Огурец: тёмно-зелёный, светлые полосы от носика (V→1), пупырышки со светлыми кончиками."""
    x, y = _grid(n)
    V = 1 - y
    mott = fbm(n, 8, 12, seed)
    col = mix(hexc("#2C5520"), hexc("#3E6A2A"), sstep(0.3, 0.7, mott))
    st = 1 - sstep(0.1, 0.25, np.abs(((x * 10 + (fbm(n, 4, 8, seed + 1) - 0.5) * 0.8) % 1.0) - 0.5))
    col = mix(col, hexc("#8CAE54"), st * sstep(0.25, 0.95, V) * 0.75)
    f1, f2 = worley(n, 22, 30, seed + 2)
    wart = 1 - sstep(0.06, 0.2, f1)
    col = mix(col, hexc("#A9C06A"), wart * 0.5)
    h = wart * 0.9 + mott * 0.15
    return Tex(np.clip(col, 0, 1), h, 0.5, bump=5.0)


def pepper(n, seed, base, alt):
    """Сладкий перец: глянец, вдоль долей чуть светлее, у плодоножки (V→1) складочки."""
    x, y = _grid(n)
    V = 1 - y
    mott = fbm(n, 6, 5, seed)
    col = mix(hexc(base), hexc(alt), sstep(0.35, 0.75, mott))
    lobe = 0.5 + 0.5 * np.cos(x * 2 * np.pi * 4)
    col = col * (0.9 + 0.12 * lobe[..., None])
    fold = (1 - np.abs(fbm(n, 24, 6, seed + 1) * 2 - 1)) * sstep(0.8, 0.97, V)
    col = col * (1 - 0.2 * fold[..., None])
    h = lobe * 0.2 + fold * 0.4
    return Tex(np.clip(col, 0, 1), h, 0.86, bump=2.0)


def non_top(n, seed):
    """Лицо лепёшки нон (вид сверху, не тайлится): румяный бортик (r > 0.35), бледная середина со штампом-чекичем —
    розетка в центре, кольца наколов, восемь «цветков» из точек, кунжут и чернушка."""
    x, y = _grid(n)
    dx, dy = x - 0.5, y - 0.5
    r = np.sqrt(dx * dx + dy * dy)
    a = np.arctan2(dy, dx)
    px = 1.0 / n
    blis = fbm(n, 24, 24, seed, 3)
    mid = mix(hexc("#EBD3A0"), hexc("#E0BF84"), sstep(0.3, 0.8, blis))
    crust = mix(hexc("#DDA251"), hexc("#B8732F"), sstep(0.4, 0.5, r) * 0.55 + (blis - 0.5) * 0.7)
    rim = sstep(0.3, 0.36, r)
    col = mix(mid, crust, rim)
    h = rim * 0.5 + blis * 0.08
    pits = np.zeros((n, n))

    def dot_ring(rr, m, rad, ph=0.0):
        th = np.round((a - ph) / (2 * np.pi) * m) * 2 * np.pi / m + ph
        d = np.sqrt((dx - rr * np.cos(th)) ** 2 + (dy - rr * np.sin(th)) ** 2)
        return aa(d - rad, px * 1.5)
    for rr, m in ((0.085, 12), (0.135, 20), (0.25, 40), (0.285, 46)):
        pits = np.maximum(pits, dot_ring(rr, m, 0.0045))
    # восемь «цветков» на r = 0.195: кольцо из 6 точек вокруг центральной
    for k in range(8):
        t = 2 * np.pi * k / 8 + np.pi / 8
        cx_, cy_ = 0.195 * math.cos(t), 0.195 * math.sin(t)
        ddx, ddy = dx - cx_, dy - cy_
        rl, al = np.sqrt(ddx * ddx + ddy * ddy), np.arctan2(ddy, ddx)
        th = np.round(al / (2 * np.pi) * 6) * 2 * np.pi / 6
        d = np.sqrt((ddx - 0.026 * np.cos(th)) ** 2 + (ddy - 0.026 * np.sin(th)) ** 2)
        pits = np.maximum(pits, np.maximum(aa(d - 0.0045, px * 1.5), aa(rl - 0.006, px * 1.5)))
    # розетка в центре: восьмилепестковая звезда (вдавленный контур)
    petal = r - 0.055 * (0.55 + 0.45 * np.abs(np.cos(4 * a)))
    outline = aa(np.abs(petal) - 0.003, px * 1.5) * (r < 0.07)
    pits = np.maximum(pits, outline)
    pits = np.maximum(pits, aa(r - 0.012, px * 1.5))
    pits *= 1 - rim
    col = mix(col, hexc("#93602D"), pits * 0.9)
    h = h - pits * 0.35
    # кунжут (светлые зёрна) и чернушка по середине и бортику
    f1, f2, cid, ox, oy = worley_id(n, 90, 90, seed + 5, jit=0.9)
    thg = cid * np.pi * 5.1
    ga, gb = ox * np.cos(thg) + oy * np.sin(thg), -ox * np.sin(thg) + oy * np.cos(thg)
    grain = aa(np.sqrt((ga / 0.22) ** 2 + (gb / 0.11) ** 2) - 1, 0.25) * (r < 0.46)
    ses = grain * (cid < 0.12)
    nig = grain * (cid > 0.95)
    col = mix(col, hexc("#F4E7C5"), ses)
    col = mix(col, hexc("#26211E"), nig)
    h = h + (ses + nig) * 0.25
    col = mix(col, hexc("#7A3F18"), sstep(0.47, 0.5, r))
    sm = 0.22 + 0.25 * rim + 0.2 * ses
    return Tex(np.clip(col, 0, 1), h, sm, bump=4.0)


def goods_slices(n):
    """Слои Goods в порядке GROUPS['Goods']."""
    T_ = []
    T_ += [melon(n, 51, "#E4B444", "#CF9A33", "#B08A55", (64, 36), 0.09, 0.62),
           melon(n, 52, "#EBD478", "#DCC35A", "#F2E9CC", (52, 30), 0.1, 0.8)]
    T_ += [watermelon(n, 61), tomato(n, 62),
           apple(n, 63, "#D9C24A", "#B3202A", "#7E1420", 0.85), apple(n, 64, "#9DBE3E", "#C9A23A", "#B5452F", 0.3),
           pomegranate(n, 65), cucumber(n, 66),
           pepper(n, 67, "#C8261E", "#DA3A22"), pepper(n, 68, "#E8B321", "#F0C43A"), non_top(n, 69)]
    T_ += [pile(n, 71, ["#C9281B", "#D7361F", "#B92218", "#E0471F"], 7, dot="#4E6E25", smooth=0.8),
           pile(n, 72, ["#B3202A", "#C8352C", "#A82830", "#B3202A", "#C0392F", "#C9A445"], 7, dot="#5A3A1E", dot_r=0.08, smooth=0.65),
           pile(n, 73, ["#A6222A", "#C0392F", "#8E1C26", "#B5452F"], 6, dot="#5A1A1A", dot_r=0.2, smooth=0.38),
           pile(n, 74, ["#A7B84A", "#B9C45A", "#9AAE40"], 18, smooth=0.3, gap="#2E3018"),
           pile(n, 75, ["#2C5520", "#3E6A2A", "#355F24"], 6, elong=2.4, smooth=0.5, wrinkle=0.3, wr_cells=96),
           pile(n, 76, ["#C8261E", "#E8B321", "#D9411F", "#5E8A2E", "#F0C43A"], 7, dot="#3E6A24", smooth=0.85),
           pile(n, 77, ["#E4B444", "#EBD478", "#D8B04A"], 3, elong=1.3, smooth=0.45, net=0.8),
           pile(n, 78, ["#2E5A28", "#3A6A30"], 3, elong=1.1, smooth=0.6, stripes=("#163A1A", 7)),
           pile(n, 79, ["#E08A2A", "#D27420", "#E9A043"], 13, elong=1.3, smooth=0.5, wrinkle=0.7, flat=0.6),
           pile(n, 80, ["#3A2218", "#4A2A1A", "#6A4022", "#2E1A14"], 22, elong=1.4, smooth=0.45, wrinkle=0.6, wr_cells=120),
           pile(n, 81, ["#9C7448", "#8A6440", "#A8804F"], 10, smooth=0.15, wrinkle=1.0, wr_cells=110),
           pile(n, 82, ["#9A6238", "#A86C3E", "#8C5832"], 12, elong=1.8, smooth=0.2, wrinkle=0.5, wr_cells=200, flat=0.7),
           pile(n, 83, ["#5A2414", "#6E2E18", "#4A1C10"], 9, elong=1.9, smooth=0.6, wrinkle=0.6, wr_cells=120),
           pile(n, 84, ["#EDE6D6", "#E4DAC4", "#F3EEE2"], 10, smooth=0.08, wrinkle=0.4, wr_cells=160, gap="#7A7060", var=0.08),
           powder(n, 85, "#B3261C", "#8E1A14"), powder(n, 86, "#E0A322", "#C98A14"),
           pile(n, 87, ["#6E6038", "#7C6E44", "#5E5230"], 30, elong=3.0, smooth=0.15, gap="#3A3020",
                wrinkle=0.3, wr_cells=240, flat=0.6)]
    T_ += [pile(n, 88, ["#4A2040", "#5A2A4A", "#3E1A36"], 18, smooth=0.35, gap="#1A0E16")]
    return T_


def _wear(n):
    from posht_tex_wear import wear_slices
    return wear_slices(n)


def build_slices(group, n=SLICE):
    if group == "Wood":
        from posht_tex_arch import burlap
        from posht_tex_hide import hide_slices
        return [wood_pine(n, 1), wood_dark(n, 2), wood_paint(n, 3, "#4E7A45"), wood_paint(n, 4, "#3E7FA6"), burlap(n)] + hide_slices(n) + [wood_walnut(n), wood_planks(n)]
    if group == "Cloth":
        return [ikat(n, 21, ("#17808A", "#D8336F", "#F0B52A", "#F3E7CF", "#4A1F63")),
                ikat(n, 22, ("#B8282E", "#F3E7CF", "#24479A", "#E8BE45", "#1D1A33")),
                ikat(n, 23, ("#5E2F80", "#E7B83B", "#22A3A1", "#F3E7CF", "#C23A5C")),
                suzani(n, 31, "#EEE3CC", "#B82C2C", "#6E1A26", "#D9A13C", "#5E7044"),
                suzani(n, 32, "#7A1E2A", "#EADBB8", "#C3412F", "#D8A43E", "#3E5A3A"),
                suzani(n, 33, "#E9DFC6", "#7D1F2C", "#B6402E", "#2C4F7C", "#6A7A3E"),
                carpet(n, 11), canvas(n, 7)] + _wear(n)
    if group == "Cloth2":
        from posht_tex_craft import cloth2_slices
        return cloth2_slices(n)
    if group == "Goods":
        return goods_slices(n)
    if group == "Arch":
        from posht_tex_arch import arch_slices
        return arch_slices(n)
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


def bake_group(group, n=None):
    """Рисует слои группы и пишет три PNG-строки. Возвращает пути."""
    n = n or GROUP_SLICE.get(group, SLICE)
    sl = build_slices(group, n)
    assert len(sl) == len(GROUPS[group]), (group, len(sl), len(GROUPS[group]))
    assert len(sl) * n <= 16384, f"{group}: строка {len(sl) * n} px > 16384 (лимит импорта Unity)"
    A, N, M = [], [], []
    for t in sl:
        A.append(_u8(t.albedo))
        h = t.height - blur(t.height, n * t.hp) if t.hp else t.height  # только мелкий рельеф (крупные формы — геометрия)
        h = h / (np.abs(h).max() + 1e-6)
        k = t.bump * n / SLICE  # тот же уклон в UV при любом размере слоя
        dx = (np.roll(h, -1, 1) - np.roll(h, 1, 1)) * 0.5 * k
        dy = (np.roll(h, -1, 0) - np.roll(h, 1, 0)) * 0.5 * k
        nn = np.stack([-dx, dy, np.ones_like(h)], -1)
        nn /= np.linalg.norm(nn, axis=-1, keepdims=True)
        N.append(_u8(nn * 0.5 + 0.5))
        cav = np.clip((blur(h, 3) - h) * 1.6, 0, 1)
        ao = np.clip(1 - cav * t.ao, 0.35, 1)
        if t.aomap is not None:
            ao = ao * t.aomap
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
# Тонированные варианты группы: те же массивы текстур, другой _BaseColor (в Unity — TexturedMaterials.Variants, менять вместе).
VARIANTS = {"ArchOchre": ("Arch", (0.92, 0.80, 0.62)), "ArchRose": ("Arch", (0.90, 0.72, 0.64))}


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
    group, tint = VARIANTS.get(group, (group, None))
    nslices = len(GROUPS[group])
    uvn = nd.new("ShaderNodeUVMap")
    uvn.uv_map = "UVMap"  # после join у слоя сброшен active_render — без имени превью читало бы пустоту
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
    if tint:
        tn_ = nd.new("ShaderNodeMix")
        tn_.data_type, tn_.blend_type = "RGBA", "MULTIPLY"
        tn_.inputs[0].default_value = 1.0
        tn_.inputs[7].default_value = (*[c ** 2.2 for c in tint], 1.0)
        ln.new(mul.outputs[2], tn_.inputs[6])
        mul = tn_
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
