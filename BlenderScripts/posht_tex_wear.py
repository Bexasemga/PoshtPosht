"""Слои одежды (этап 6, «люди», 2026-12-19): адрас-чапаны и платья, тюбетейка, деним, белый хлопок.
Дописаны в КОНЕЦ группы Cloth (слои 8..15; слои 0..7 прежние). Все тайлятся.
Полосы адраса идут вдоль v (вертикально на фигуре), поэтому u — поперёк ткани."""
import numpy as np

from posht_tex import Tex, _grid, _weave, aa, blur, fbm, fill, hexc, mix, paint, sstep, vnoise


def adras(n, seed, pal):
    """Шёлковый адрас с икатной «размытостью»: вертикальные полосы разной ширины из 5 цветов, края плывут по v,
    тонкие светлые рантики между группами полос, лёгкий блеск шёлка. Тайл 0.35 м."""
    x, y = _grid(n)
    cols = [hexc(c) for c in pal]
    rg = np.random.default_rng(seed)
    nstr = 16
    widths = rg.uniform(0.5, 1.6, nstr)
    edges = np.concatenate([[0], np.cumsum(widths) / widths.sum()])
    pick = rg.integers(0, len(cols), nstr)
    for i in range(1, nstr):                      # соседние полосы разного цвета
        if pick[i] == pick[i - 1]:
            pick[i] = (pick[i] + 1) % len(cols)
    warp = 0.006 * np.sin(2 * np.pi * (y * 5 + rg.random())) + 0.01 * (fbm(n, 2, 6, seed + 1) - 0.5)
    xw = (x + warp) % 1.0
    idx = np.clip(np.searchsorted(edges, xw, side="right") - 1, 0, nstr - 1)
    base = np.stack([np.array([cols[pick[i]] for i in range(nstr)])[idx][..., c] for c in range(3)], -1)
    # размытие границ полос — икат: соседние цвета перетекают
    soft = np.stack([blur(base[..., c], 6.0) for c in range(3)], -1)
    img = mix(base, soft, 0.65)
    # светлые рантики по границам группы полос
    d = np.min(np.abs(xw[..., None] - edges[None, None, ::4]), axis=-1)
    img = paint(img, aa(d - 0.004, 1.0 / n * 2.0) * 0.8, np.array([0.95, 0.9, 0.78]))
    weave, wh = _weave(n, seed + 2, 0.09, 0.06)
    sheen = 0.9 + 0.2 * fbm(n, 2, 8, seed + 3)
    img = img * weave[..., None] * sheen[..., None]
    return Tex(np.clip(img, 0, 1), wh * 0.4, 0.5, bump=2.0)


def doppi(n, seed=201):
    """Тюбетейка: чёрный бархат, белые «бадом» (миндаль) в 4×4, зелёные стебельки и красные точки. Тайл 0.3 м."""
    x, y = _grid(n)
    k = 4
    fx, fy = (x * k) % 1.0 - 0.5, (y * k) % 1.0 - 0.5
    px = k / n
    img = fill(n, "#16120F")
    # миндаль: линза, острая вверху; ширина сужается к концам
    t = (fy + 0.36) / 0.72
    lens = np.abs(fx) - 0.17 * np.sin(np.pi * np.clip(t, 0, 1)) * (1 - 0.25 * t)
    inside = (t > 0) & (t < 1)
    almond = aa(lens, px * 1.5) * inside
    img = paint(img, almond, hexc("#F1ECE0"))
    img = paint(img, aa(lens + 0.06, px * 1.5) * inside * 0.9, hexc("#16120F"))
    img = paint(img, aa(np.abs(fx) - 0.012, px * 1.5) * ((fy > -0.1) & (fy < 0.25)), hexc("#C8362B"))
    r2 = np.sqrt((fx - 0.0) ** 2 + (fy + 0.43) ** 2)
    img = paint(img, aa(r2 - 0.035, px * 1.5), hexc("#C8362B"))
    img = paint(img, aa(np.abs(np.abs(fx) - 0.3) - 0.01, px * 1.5) * (np.abs(fy) < 0.25), hexc("#3E8E4D"))
    nap = vnoise(n, 260, 260, seed)
    img = img * (0.9 + 0.2 * nap)[..., None]
    return Tex(np.clip(img, 0, 1), nap * 0.3, 0.1, bump=2.5)


def denim(n, seed=211):
    """Индиго-деним: диагональный саржевый рубчик, пятна выцветания. Тайл 0.3 м."""
    x, y = _grid(n)
    tw = np.sin((x + y) * 2 * np.pi * 90)
    tw = 0.5 + 0.5 * tw
    fade = sstep(0.4, 0.8, fbm(n, 3, 3, seed))
    base = mix(hexc("#243B63"), hexc("#3F5E8C"), fade * 0.5)
    img = base * (0.8 + 0.28 * tw)[..., None] * (0.92 + 0.16 * vnoise(n, 300, 300, seed + 1))[..., None]
    return Tex(np.clip(img, 0, 1), tw * 0.6, 0.12, bump=4.0)


def cotton_white(n, seed=221):
    """Белый хлопок рубашки: тонкое полотняное плетение, лёгкая желтизна и складочный шум. Тайл 0.3 м."""
    weave, wh = _weave(n, seed, 0.045, 0.035)
    fold = fbm(n, 4, 4, seed + 1)
    base = mix(hexc("#F2EEE2"), hexc("#E3DCC8"), fold * 0.8)
    img = base * weave[..., None]
    return Tex(np.clip(img, 0, 1), wh * 0.5 + fold * 0.15, 0.1, bump=2.5)


def wear_slices(n):
    """Слои 8..15 группы Cloth в порядке GROUPS['Cloth']."""
    return [adras(n, 301, ("#D8336F", "#F2A7C3", "#F3E7CF", "#17808A", "#F0B52A")),    # AdrasPink
            adras(n, 302, ("#5E2F80", "#E7B83B", "#22A3A1", "#F3E7CF", "#C23A5C")),    # AdrasPurple
            adras(n, 303, ("#B8282E", "#F3E7CF", "#E8BE45", "#1D1A33", "#24479A")),    # AdrasRed
            adras(n, 304, ("#24479A", "#F3E7CF", "#17A0A8", "#E8BE45", "#1D1A33")),    # AdrasBlue
            adras(n, 305, ("#2F7D46", "#F3E7CF", "#E8BE45", "#17808A", "#D8336F")),    # AdrasGreen
            doppi(n), denim(n), cotton_white(n)]
