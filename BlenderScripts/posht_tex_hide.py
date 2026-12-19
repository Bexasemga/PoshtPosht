"""Слои шерсти, кожи и попон (этап 7б, 19.12): ишак, лошадь, упряжь. Дописаны в КОНЕЦ группы Wood (слои 5..9).
Шерсть изотропная (направление ворса задавать нечем — проекция плоская), поэтому упор на мелкую «рябь» и пятна."""
import numpy as np

from posht_tex import Tex, _grid, _weave, aa, blur, fbm, fill, hexc, mix, paint, sstep, vnoise


def fur(n, seed, base, dark, light, speck=0.55):
    """Короткая шерсть: мелкий ворс (пара частот), крупные пятна тона, редкие светлые волоски. Тайл 0.5 м."""
    hair = 0.5 * vnoise(n, 380, 380, seed) + 0.5 * vnoise(n, 170, 170, seed + 1)
    patch = fbm(n, 4, 4, seed + 2, octaves=4)
    tone = mix(hexc(dark), hexc(light), sstep(0.3, 0.7, patch) * 0.8)
    img = mix(hexc(base), tone, 0.55)
    img = img * (0.78 + 0.4 * hair)[..., None]
    fine = vnoise(n, 520, 520, seed + 3)
    img = paint(img, sstep(0.82, 0.95, fine) * speck * 0.6, hexc(light))
    return Tex(np.clip(img, 0, 1), hair * 0.6, 0.12, bump=2.0, hp=1 / 128)


def leather(n, seed=411):
    """Кожа упряжи: мелкая зернистость, потёртости светлее, тёмные заломы. Тайл 0.5 м."""
    grain = vnoise(n, 220, 220, seed)
    wear = sstep(0.5, 0.75, fbm(n, 3, 3, seed + 1))
    crease = sstep(0.72, 0.9, fbm(n, 5, 2, seed + 2))
    img = mix(hexc("#6E3D24"), hexc("#8A5A3A"), wear * 0.7)
    img = img * (0.86 + 0.24 * grain)[..., None] * (1 - 0.35 * crease)[..., None]
    return Tex(np.clip(img, 0, 1), grain * 0.5 - crease * 0.4, 0.3 + 0.2 * wear, bump=3.0, hp=1 / 128)


def blanket(n, seed=421):
    """Шерстяная попона цвета «бордо»: плетение + светлые и золотые полосы по краю тайла. Тайл 0.5 м."""
    x, y = _grid(n)
    weave, wh = _weave(n, seed, 0.12, 0.09)
    img = fill(n, "#7D1F2C") * (0.9 + 0.2 * fbm(n, 6, 6, seed))[..., None]
    for c, h, w in (("#E8C98A", 0.15, 0.025), ("#E8C98A", 0.85, 0.025), ("#1D1A33", 0.2, 0.012), ("#1D1A33", 0.8, 0.012)):
        img = paint(img, aa(np.abs(y - h) - w, 1.0 / n * 2), hexc(c))
    return Tex(np.clip(img * weave[..., None], 0, 1), wh * 0.5, 0.15, bump=2.5)


def kurpacha(n, seed=431):
    """Курпача — стёганое одеяло цвета адрас-пурпур: ромбовидная стёжка. Тайл 0.5 м."""
    x, y = _grid(n)
    k = 6
    u, v = (x * k) % 1.0, (y * k) % 1.0
    d = np.abs(np.abs(u - 0.5) + np.abs(v - 0.5) - 0.5)       # расстояние до линий ромба
    seam = aa(d - 0.025, k / n * 2)
    puff = 1.0 - np.clip((np.abs(u - 0.5) + np.abs(v - 0.5)) * 1.6, 0, 1)
    base = mix(hexc("#5E2F80"), hexc("#7E4AA0"), fbm(n, 8, 8, seed) * 0.6)
    img = base * (0.8 + 0.3 * puff)[..., None]
    img = paint(img, seam * 0.9, hexc("#E7B83B"))        # золотая стёжка
    weave, wh = _weave(n, seed + 1, 0.06, 0.05)
    return Tex(np.clip(img * weave[..., None], 0, 1), puff * 0.5 + wh * 0.2, 0.25, bump=3.0)


def car_carpet(n, seed=441):
    """Автомобильный ковролин: плотный короткий ворс, вытертые пятна от обуви и пыль. Тайл 0.25 м."""
    pile = 0.5 * vnoise(n, 300, 300, seed) + 0.5 * vnoise(n, 140, 140, seed + 1)
    wear = sstep(0.55, 0.8, fbm(n, 3, 3, seed + 2))
    img = mix(hexc("#3A3634"), hexc("#5A524B"), wear * 0.6)
    img = img * (0.75 + 0.5 * pile)[..., None]
    return Tex(np.clip(img, 0, 1), pile * 0.7, 0.05, bump=2.5, hp=1 / 128)


def seat_cloth(n, seed=451):
    """Серая обивочная ткань сидений: крупное полотняное плетение с «крапом». Тайл 0.25 м."""
    weave, wh = _weave(n, seed, 0.28, 0.2)
    fleck = sstep(0.7, 0.9, vnoise(n, 200, 200, seed + 1))
    img = mix(hexc("#3B3B3D"), hexc("#6A6A6C"), fleck * 0.6) * weave[..., None] * 1.15
    return Tex(np.clip(img, 0, 1), wh * 0.7, 0.08, bump=3.5)


def velour(n, seed=461):
    """Велюр цвета бордо: короткий ворс с «заломом» по направлению, лёгкий блеск на ворсе. Тайл 0.25 м."""
    nap = 0.6 * vnoise(n, 260, 260, seed) + 0.4 * vnoise(n, 90, 90, seed + 1)
    shade = fbm(n, 3, 3, seed + 2)
    img = mix(hexc("#6A1826"), hexc("#8E2A3A"), shade * 0.7) * (0.82 + 0.34 * nap)[..., None]
    return Tex(np.clip(img, 0, 1), nap * 0.5, 0.3, bump=2.0, hp=1 / 128)


def hide_slices(n):
    """Слои Wood 5..9 в порядке GROUPS['Wood']."""
    return [fur(n, 401, "#8A8780", "#6F6C66", "#B1ADA4"),     # DonkeyFur  (Stone)
            fur(n, 402, "#5A3A26", "#3E2517", "#7B5136"),     # HorseFur   (HairBrown)
            leather(n), blanket(n), kurpacha(n),
            car_carpet(n), seat_cloth(n), velour(n)]  # 10..12 — салоны машин
