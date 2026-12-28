"""Внутреннее пространство Чорсу (2026-12-18): плиточный пол 1-го этажа, центральный павильон,
длинные торговые столы (мясной/молочный зал внизу, деревянные лавки на галерее).
Оснащение рядов товаром — позже; сейчас только архитектура и «голые» прилавки.

Референс: на 1-м этаже под куполом — мясные и молочные ряды (белая плитка, мраморные столешницы,
стальные крюки), на втором — галерея со специями, орехами, сушёной зеленью (деревянные лавки, мешки).
Все размеры в метрах, координаты Unity (x вправо, y вверх, z вперёд), pivot прилавка — центр передней
кромки на полу, лицо к +Z. Палитра + текстуры группы Arch (LOD0): плитка, мрамор, майолика, резное дерево.
"""
import math
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from mathutils import Vector  # noqa: E402

import generate_arch as AR  # noqa: E402
import generate_chorsu as G  # noqa: E402
import posht_lib as L  # noqa: E402

HALL_R = G.GAL_R1 - 0.1        # внутренняя грань стены барабана
FLOOR_Y = 0.03                 # плитка чуть выше greybox-земли, коллайдера нет
PLAT_R, PLAT_H = 8.0, 0.5      # как Center_Platform в ChorsuGreyboxBuilder
RING_R = (14.0, 21.5, 29.0)    # радиусы колец прилавков (greybox)
K_HALL = ["PaveLight", "Cream", "Concrete", "ConcreteDark", "Turquoise", "Porcelain", "Silver", "Metal", "Stone", "Gold", "WoodMid", "LedGlow", "Travertine", "TravertineWorn"]
PAV, CRM, CON, CDK, TUR, POR, SIL, MET, STO, GLD, WDM, LED, TRV, TRW = range(14)

# Текстуры (этап 6, 18.12): плитка и мрамор зала, майолика на бирюзовых кантах, дерево лавок.
_S = AR.Spec
HALL_RULES = {                                                  # jitter=False: плитка/мрамор по общей мировой сетке (клинья пола без швов)
    "PaveLight": _S("Arch", "FloorTile", (1.2, 1.2), jitter=False),          # светлый керамогранит 30 см
    "ConcreteDark": _S("Arch", "FloorTileDark", (1.2, 1.2), jitter=False),   # тёмная дорожка под рядами
    "Cream": _S("Arch", "Marble", (2.0, 2.0), jitter=False),                 # платформа, крестовые проходы, колонны павильона
    "Turquoise": _S("Arch", "Majolica", (0.5, 0.5), jitter=False),           # канты 10 см = изразцы 10 см
    "Porcelain": _S("Arch", "WallTile", (1.2, 1.2), jitter=False),           # белая плитка 15 см на столах и стенках
    "Stone": _S("Arch", "Marble", (2.0, 2.0), jitter=False),                 # мраморная столешница
    "Travertine": _S("Arch", "Travertine", (1.2, 1.2), jitter=False),        # крестовые проходы: плиты 60 см
    "TravertineWorn": _S("Arch", "TravertineWorn", (1.2, 1.2), jitter=False),
}                                                                            # колода (WoodMid) осталась палитрой: иначе +1 подмеш на стол


def build_floor(col, lod=0):
    """Пол зала: светлая плитка, тёмные дорожки под рядами, крестовые проходы, кайма платформы."""
    m = G.MB()
    step = (5.0, 10.0)[lod]
    r_in, r_out = PLAT_R, HALL_R
    sec, y = G.sector, FLOOR_Y
    sec(m, r_in, r_out, 0, 360, y - 0.02, y, PAV, CON, step, ends=False, bottom=False)
    for r in RING_R:                                      # дорожка под рядом (тёмная плитка + бирюзовые кромки)
        sec(m, r - 1.6, r + 2.0, 0, 360, y, y + 0.012, CDK, CDK, step, ends=False, bottom=False)
        sec(m, r - 1.6, r - 1.5, 0, 360, y + 0.012, y + 0.02, TUR, TUR, step, ends=False, bottom=False)
        sec(m, r + 1.9, r + 2.0, 0, 360, y + 0.012, y + 0.02, TUR, TUR, step, ends=False, bottom=False)
    for a in (0, 90, 180, 270):                           # крестовые проходы от порталов (22.12: плиты травертина, кайма, протоптанная середина)
        r0, r1 = r_in + 3, r_out
        sec(m, r0, r1, a - 3.2, a + 3.2, y + 0.012, y + 0.025, TRV, TRV, 2.0, ends=False, bottom=False)
        mid, ln = (r0 + r1) / 2, r1 - r0
        m.box(tuple(G._dirp(mid, a, y + 0.0262)), (1.15, 0.0024, ln), TRW, yaw=a)           # протоптанная полоса посередине
        for sgn in (-1, 1):                                                                   # кайма: тёмный камень + изразцовая вставка по краям клина
            ang = a + sgn * 3.2
            m.box(tuple(G._dirp(mid, ang, y + 0.0295)), (0.06, 0.009, ln), CDK, yaw=ang)
            inner = ang - sgn * 0.45
            m.box(tuple(G._dirp(mid, inner, y + 0.0275)), (0.09, 0.005, ln), TUR, yaw=inner)
    # платформа: плитка сверху, бирюзовая кайма и стальной бортик
    sec(m, 0, PLAT_R - 0.3, 0, 360, PLAT_H, PLAT_H + 0.015, CRM, CRM, step, ends=False, bottom=False)
    sec(m, PLAT_R - 0.7, PLAT_R - 0.3, 0, 360, PLAT_H + 0.015, PLAT_H + 0.03, TUR, TUR, step, ends=False, bottom=False)
    sec(m, 2.0, 2.4, 0, 360, PLAT_H + 0.015, PLAT_H + 0.03, GLD, GLD, step, ends=False, bottom=False)
    cut_holes(m)
    return m


# Спуски в подвал (20.12): два прямоугольных проёма в земле на крестовых проходах (север и юг), x ±1.5, z 9.0..14.2 по модулю.
# Те же числа — в ChorsuGreyboxBuilder (дыра в Ground_Asphalt) и generate_basement.
STAIR_X, STAIR_Z0, STAIR_Z1 = 1.5, 9.0, 14.2
HOLES = ((-STAIR_X, STAIR_X, STAIR_Z0, STAIR_Z1), (-STAIR_X, STAIR_X, -STAIR_Z1, -STAIR_Z0))


def cut_holes(m):
    """Вырезать из пола прямоугольные проёмы: разрезать грани по границам проёма и удалить те, что внутри."""
    import bmesh
    from mathutils import Vector as V
    bm = m.bm
    for (x0, x1, z0, z1) in HOLES:
        for co, no in (((x0, 0, 0), (1, 0, 0)), ((x1, 0, 0), (1, 0, 0)), ((0, 0, z0), (0, 0, 1)), ((0, 0, z1), (0, 0, 1))):
            geom = list(bm.verts) + list(bm.edges) + list(bm.faces)
            bmesh.ops.bisect_plane(bm, geom=geom, dist=1e-5, plane_co=V(L.U(*co)), plane_no=V(L.U(*no)))
        bm.faces.ensure_lookup_table()
        kill = []
        for f in bm.faces:
            c = f.calc_center_median()
            ux, uz = -c.x, -c.y                                # Blender (x, y, z) -> Unity (-x, z, -y)
            if x0 + 1e-4 < ux < x1 - 1e-4 and z0 + 1e-4 < uz < z1 - 1e-4:
                kill.append(f)
        bmesh.ops.delete(bm, geom=kill, context="FACES")


def stair_heads(m, lod=0):
    """Ограждение спуска: мраморные бортики по длинным сторонам, поручень, фонарные стойки и вывеска у верхней ступени."""
    for sgn in (1, -1):
        zc = sgn * (STAIR_Z0 + STAIR_Z1) / 2
        ln = STAIR_Z1 - STAIR_Z0
        for sx in (-1, 1):
            m.box((sx * (STAIR_X + 0.12), 0.5, zc), (0.24, 1.0, ln), STO)
            m.box((sx * (STAIR_X + 0.12), 1.04, zc), (0.3, 0.07, ln + 0.1), CRM)
            if lod == 0:
                m.box((sx * (STAIR_X - 0.05), 0.5 + 0.55, zc), (0.05, 0.05, ln), MET)
        zh = sgn * (STAIR_Z0 - 0.15)
        for sx in (-1, 1):
            m.cyl((sx * (STAIR_X + 0.12), 1.0, zh), 0.07, 1.5, 8 if lod == 0 else 5, MET)
            m.cyl((sx * (STAIR_X + 0.12), 2.5, zh), 0.11, 0.2, 8 if lod == 0 else 5, GLD)
            if lod == 0:
                m.cyl((sx * (STAIR_X + 0.12), 2.45, zh), 0.1, 0.2, 8, LED)
        # 22.12: вывеска-лента над спуском убрана по просьбе (мешала виду на центр); остались стойки с фонарями


def build_pavilion(m, lod=0):
    """Павильон в центре платформы: 8 колонн и кольцо-козырёк (светильники/вывески повесим позже)."""
    n = 8
    top = 4.4
    for i in range(n):
        a = 22.5 + 45 * i
        b = G._dirp(6.6, a, PLAT_H)
        m.cyl(tuple(b), 0.28, 0.25, 10 if lod == 0 else 6, CON)
        if lod == 0:                                        # 29.12: верх ствола и капитель — резной ганч
            y_cap = top - PLAT_H - 0.65
            m.cyl(tuple(b + Vector((0, 0.25, 0))), 0.17, 1.25, 12, CRM, cap=False)
            m.cyl(tuple(b + Vector((0, 1.5, 0))), 0.2, 0.08, 12, TUR)
            AR.carve_cyl(m, b + Vector((0, 1.58, 0)), 0.175, y_cap - 1.64, 12)
            m.cyl(tuple(b + Vector((0, y_cap - 0.06, 0))), 0.205, 0.06, 12, CRM)
            AR.carve_cyl(m, b + Vector((0, y_cap, 0)), 0.18, 0.65, 12, r1=0.42)
        else:
            m.cyl(tuple(b + Vector((0, 0.25, 0))), 0.17, top - PLAT_H - 0.9, 6, CRM)
            m.cyl(tuple(b + Vector((0, top - PLAT_H - 0.65, 0))), 0.17, 0.65, 6, CRM, top_radius=0.42)
    G.sector(m, 5.4, 7.8, 0, 360, top, top + 0.3, SIL, TUR, 5.0 if lod == 0 else 15.0, ends=False)
    if lod == 0:
        G.sector(m, 5.3, 5.5, 0, 360, top - 0.25, top, TUR, TUR, 5.0, ends=False, bottom=False)


def build_central_column(m, lod=0):
    """Центральная колонна Чорсу (по фото интерьера): белая бетонная опора в круглой чаше с бирюзовой плиткой,
    голубые пояса на стволе и расширяющееся «капительное» навершие у основания купола."""
    sg = 24 if lod == 0 else 10
    y0 = PLAT_H + 0.03
    m.cyl((0, y0, 0), 1.95, 0.2, sg, TUR)                                   # дно чаши в майолике
    wn = 24 if lod == 0 else 12
    for i in range(wn):                                                       # борт чаши: кольцо стенок h 0.42, толщина 0.2 (вода внутри — шейдер, BuildWater)
        a = 360.0 / wn * i + 180.0 / wn
        m.box(tuple(G._dirp(1.85, a, y0 + 0.21)), (0.2, 0.42, 2 * math.pi * 1.85 / wn + 0.04), TUR, yaw=a + 90.0)
    m.cyl((0, y0, 0), 1.25, 0.9, sg, CRM)                                   # постамент
    m.cyl((0, y0 + 0.9, 0), 0.9, 6.3, sg, CRM, top_radius=0.82)             # ствол, чуть сужается вверх
    for yy in (1.6, 2.0):                                                    # голубые пояса
        m.cyl((0, y0 + yy, 0), 0.93, 0.22, sg, TUR)
    m.cyl((0, y0 + 7.2, 0), 0.82, 0.25, sg, CON)                            # шейка
    if lod == 0:                                                              # 29.12: резной ганч — пояс арочек, ствол и раструб в звёздах
        r = lambda y: 0.9 - 0.08 * (y - 0.9) / 6.3 + 0.012                     # noqa: E731  сужение ствола
        for i in range(sg):
            a0, a1 = 360.0 / sg * i, 360.0 / sg * (i + 1)
            AR.carve_frieze(m, G._dirp(r(3.4), a0, 0), G._dirp(r(3.4), a1, 0), y0 + 2.6, y0 + 3.6, 3.0 * i / sg, 3.0 * (i + 1) / sg, G._dirp(1, (a0 + a1) / 2, 0))
        m.cyl((0, y0 + 3.6, 0), 0.92, 0.1, sg, TUR)
        AR.carve_cyl(m, (0, y0 + 3.7, 0), r(3.7), 3.4, sg, r1=r(7.1), wraps=3)
        AR.carve_cyl(m, (0, y0 + 7.45, 0), 0.82, 1.6, sg, r1=1.95, wraps=4)
    else:
        m.cyl((0, y0 + 7.45, 0), 0.82, 1.6, sg, CRM, top_radius=1.95)        # раструб-капитель
    m.cyl((0, y0 + 9.05, 0), 1.95, 0.22, sg, CON)                           # верхняя плита


def build_oculus_ribs(m, lod=0):
    """22.12: переплёт круглого окна-фонаря в вершине купола: 12 радиальных рёбер, два кольца и ступица, тёмный металл. Плоскость y 27.3 (под диском света)."""
    y = 27.33
    n = 12 if lod == 0 else 8
    for i in range(n):
        a = 360.0 / n * i
        m.box(tuple(G._dirp(2.6, a, y)), (0.14, 0.2, 5.2), CDK, yaw=a)
    ring_n = 24 if lod == 0 else 12
    for r in (1.5, 3.2, 4.85):
        for i in range(ring_n):
            a = 360.0 / ring_n * i + 180.0 / ring_n
            ln = 2 * math.pi * r / ring_n + 0.03
            m.box(tuple(G._dirp(r, a, y)), (0.12, 0.2, ln), CDK, yaw=a + 90.0)
    m.cyl((0, y - 0.1, 0), 0.55, 0.26, 12, GLD)                       # ступица


def _hooks(m, w, y, z, n_step=0.5):
    """S-образные крюки из тёмной стали: штанга 3 см, нижний изгиб и острие. Редко и крупно — читаются на белой плитке."""
    x = -w / 2 + 0.35
    while x < w / 2 - 0.25:
        m.box((x, y - 0.17, z), (0.035, 0.34, 0.035), MET)                      # штанга
        m.box((x, y - 0.34, z + 0.045), (0.035, 0.035, 0.12), MET)              # нижний изгиб вперёд
        m.box((x, y - 0.27, z + 0.09), (0.035, 0.15, 0.035), MET)               # острие вверх
        x += n_step


def build_hall_counter(col, w=3.0, lod=0, name=None):
    """Мясной/молочный стол 1-го этажа: плиточное основание, мраморная столешница, стенка с полкой и крюками."""
    m = G.MB()
    d = 1.1
    m.box((0, 0.42, -d / 2), (w, 0.84, d), POR)                                    # основание в белой плитке
    m.box((0, 0.6, 0.006), (w - 0.1, 0.1, 0.012), TUR)                              # бирюзовый бордюр плитки
    m.box((0, 0.86, -d / 2 + 0.03), (w + 0.12, 0.06, d + 0.16), STO)                # мраморная столешница с вылетом
    m.box((0, 0.86, 0.1), (w + 0.12, 0.04, 0.025), SIL)                             # стальной кант
    m.box((0, 0.9, -d + 0.1), (w, 0.05, 0.12), STO)                                 # бортик-отбойник
    m.box((0, 0.97, -d - 0.04), (w, 1.9, 0.07), POR)                                # стенка-экран в плитке (общий проход сзади)
    m.box((0, 1.75, -d - 0.0), (w + 0.1, 0.05, 0.28), POR)                          # полка
    m.box((0, 0.8, -d - 0.02), (w, 0.05, 0.02), TUR)
    for sx in (-w / 2, w / 2):                                                     # тёмные стальные стойки рамы
        m.cyl((sx, 0, -d), 0.05, 2.4, 8 if lod == 0 else 5, MET)
    m.box((0, 2.35, -d), (w + 0.1, 0.08, 0.08), MET)                               # верхняя балка
    m.box((0, 2.2, -d + 0.15), (w, 0.05, 0.05), MET)                               # рельс с крюками
    for sx in (-w / 2 + 0.04, w / 2 - 0.04):                                       # подвесы рельса к балке
        m.box((sx, 2.28, -d + 0.075), (0.04, 0.12, 0.17), MET)
    if lod == 0:
        _hooks(m, w, 2.2, -d + 0.15)
        m.cyl((-w / 3, 0.89, -0.5), 0.26, 0.3, 14, WDM)    # колода
        m.box((w / 4, 0.93, -0.45), (0.55, 0.04, 0.36), SIL)                       # стальной лоток
        m.box((w / 4 + 0.7, 0.93, -0.5), (0.4, 0.04, 0.3), SIL)
        m.cyl((0.0, 0.89, -0.7), 0.15, 0.05, 10, MET)                             # чаша весов
        m.box((0.0, 1.0, -0.7), (0.04, 0.22, 0.04), MET)
    return AR.finish_textured(m, name or f"SM_HallCounter_W{int(w * 10)}_LOD{lod}", col, K_HALL, HALL_RULES, tex=lod == 0)


K_GAL = ["WoodMid", "WoodLight", "WoodDark", "Burlap", "Cream", "Metal", "ClothWhite", "Turquoise", "~carve",
         "SpiceRed", "SpiceYellow", "Zira", "Pistachio", "Walnut", "Almond", "Raisin", "Kuraga", "ClothRed", "Leaf"]
WM, WL, WD, BUR, CRMG, MTL, CLW, TQ, CARVE = range(9)
GOODS = list(range(9, 17))                                   # специи, орехи, сухофрукты — горки в лотках
GAL_RULES = {
    "WoodMid": _S("Wood", "PineRaw", (1.0, 0.5), long_u=True),
    "WoodLight": _S("Wood", "PineRaw", (1.0, 0.5), long_u=True),
    "WoodDark": _S("Wood", "DarkOld", (1.0, 0.5), long_u=True),
    "~carve": _S("Arch", "CarvedWood", (1.0, 1.0)),                 # резная задняя панель-панджара
    "Burlap": _S("Arch", "Burlap", (0.5, 0.5)),                     # мешковина в лотках
    "ClothWhite": _S("Cloth", "Canvas", (0.5, 0.5)),                # козырёк: холст и икат (в помещении ветра нет)
    "Turquoise": _S("Cloth", "IkatA", (0.6, 0.9)),
}


def build_gallery_counter(col, w=2.2, lod=0, name=None):
    """Лавка второго этажа: деревянный стол, наклонные лотки с мешками (пусты), полки с банками, ткань-козырёк."""
    m = G.MB()
    d = 1.1
    m.box((0, 0.4, -d / 2), (w, 0.8, d), WM)
    m.box((0, 0.82, -d / 2), (w + 0.08, 0.05, d + 0.08), WL)                       # столешница
    m.box((0, 0.35, 0.01), (w - 0.1, 0.5, 0.02), WD)                              # филёнка
    nb = int(w // 0.55)
    bw = (w - 0.1) / nb
    for i in range(nb):                                                           # открытые лотки-ящики с мешковиной
        cx = -w / 2 + 0.05 + bw * (i + 0.5)
        m.box((cx, 0.98, -0.4), (bw - 0.06, 0.26, 0.6), WL)
        m.box((cx, 1.09, -0.4), (bw - 0.1, 0.06, 0.52), BUR)
        if lod == 0:                                                              # горка товара в лотке: конус + хребет
            g = GOODS[(i * 3 + int(w * 10)) % len(GOODS)]
            m.cyl((cx, 1.12, -0.4), min(0.24, bw / 2 - 0.06), 0.2, 8, g, top_radius=0.07)
            g2 = GOODS[(i * 3 + 5) % len(GOODS)]
            m.cyl((cx - 0.1, 1.12, -0.25), 0.1, 0.1, 6, g2, top_radius=0.04)
    m.box((0, 1.0, -d - 0.03), (w, 2.0, 0.05), CARVE)                             # задняя стенка (резная)
    for i, yy in enumerate((1.25, 1.6, 1.95)):                                    # полки
        m.box((0, yy, -d + 0.1), (w - 0.1, 0.04, 0.24), WL)
        if lod == 0:
            for j in range(int(w // 0.3)):
                m.cyl((-w / 2 + 0.2 + j * 0.3, yy + 0.02, -d + 0.1), 0.08, 0.17 + 0.03 * (j % 2), 8, CRMG if (i + j) % 2 else MTL)
    for sx in (-w / 2, w / 2):
        m.box((sx, 1.15, -d), (0.07, 2.3, 0.07), WD)                              # стойки
    if lod == 0:                                                                  # тканевый козырёк со складками
        nf = int(w // 0.25)
        for j in range(nf):
            m.box((-w / 2 + 0.125 + j * 0.25, 2.2 - (j % 2) * 0.03, -d / 2 - 0.15), (0.24, 0.03, d + 0.55), CLW if j % 2 else TQ)
        for j in range(int(w // 0.2)):                                           # связки перца, чеснока и трав под козырьком
            m.cyl((-w / 2 + 0.2 + j * 0.2, 1.85, -0.1), 0.035, 0.32, 5, (17, 4, 17, 18)[j % 4], top_radius=0.02, cap=False)
    return AR.finish_textured(m, name or f"SM_GalleryCounter_W{int(w * 10)}_LOD{lod}", col, K_GAL, GAL_RULES,
                              tex=lod == 0, fallback={"~carve": "WoodDark"})


def build_hall(col, lod=0):
    m = build_floor(col, lod)
    build_pavilion(m, lod)
    build_central_column(m, lod)
    build_oculus_ribs(m, lod)
    stair_heads(m, lod)
    return AR.finish_textured(m, f"SM_ChorsuHall_LOD{lod}", col, K_HALL, HALL_RULES)


if __name__ == "__main__":
    import bpy
    bpy.ops.wm.read_factory_settings(use_empty=True)
    c = L.reset_collection("Hall")
    for o in (build_hall(c, 0), build_hall_counter(c, 3.0, 0), build_gallery_counter(c, 2.2, 0)):
        o.data.calc_loop_triangles()
        print(o.name, len(o.data.loop_triangles))
