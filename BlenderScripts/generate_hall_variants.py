"""15 типов столов зала Чорсу (2026-12-20): каждому товару — своя форма. Ширина 3.0 м, глубина 1.1 м, pivot — центр передней
кромки на полу, лицо к +Z. Только LOD0 несёт детали; LOD1 — сплошной «ящик» (таблица столов в зале ~125 шт., детали дороги).
Типы: MilkFridge, DairyChest, Butcher, Sausage, Poultry, Fish, Cheese, Churns, Eggs, Honey, NonRack, Freezer, Island, Kebab, Tubs.
Старый «мясной с крюками» остаётся как тип Meat (generate_hall.build_hall_counter).
"""
import math
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import generate_arch as AR  # noqa: E402
import generate_chorsu as G  # noqa: E402
import generate_hall as H  # noqa: E402

K = H.K_HALL + ["GlassDark", "LedGlow", "LedBlue", "Terracotta", "WoodLight", "ClothRed", "Sand"]
PAV, CRM, CON, CDK, TUR, POR, SIL, MET, STO, GLD, WDM, GL, LED, LEDB, TER, WLT, RED, SND = range(18)
D = 1.1


def base(m, w, h=0.84, top=True):
    """Плиточное основание, бирюзовый пояс, мраморная столешница со стальным кантом."""
    m.box((0, h / 2 - 0.02, -D / 2), (w, h - 0.04, D), POR)
    m.box((0, h * 0.7, 0.006), (w - 0.1, 0.1, 0.012), TUR)
    if top:
        m.box((0, h + 0.02, -D / 2 + 0.03), (w + 0.12, 0.06, D + 0.16), STO)
        m.box((0, h + 0.02, 0.1), (w + 0.12, 0.04, 0.025), SIL)


def glass(m, pts, out):
    m.face(pts, GL, out=out)
    m.face(pts[::-1], GL, out=(-out[0], -out[1], -out[2]))


def posts(m, w, hgt=2.35, z=-D):
    for sx in (-w / 2, w / 2):
        m.cyl((sx, 0, z), 0.04, hgt, 6, MET)


def backwall(m, w, hgt=1.9):
    m.box((0, hgt / 2 + 0.05, -D - 0.04), (w, hgt, 0.07), POR)
    m.box((0, 0.9, -D - 0.0), (w, 0.04, 0.02), TUR)


def sign(m, w, y=2.2, z=-D + 0.05):
    """Вывеска-планка: бирюзовая с золотым кантом (под цену/название)."""
    posts(m, w, y + 0.2, z=-D)                                                     # вывеска всегда на стойках, не висит в воздухе
    m.box((0, y + 0.1, -D), (w, 0.05, 0.05), MET)
    m.box((0, y, z), (w * 0.6, 0.22, 0.04), TUR)
    m.box((0, y, z + 0.022), (w * 0.6 + 0.04, 0.025, 0.01), GLD)
    m.box((0, y - 0.125, z + 0.022), (w * 0.6 + 0.04, 0.025, 0.01), GLD)


def rail_hooks(m, w, y, z, step, hook=True, drop=0.3):
    m.box((0, y, z), (w, 0.045, 0.045), MET)
    x = -w / 2 + 0.3
    while x < w / 2 - 0.2:
        if hook:
            m.box((x, y - drop / 2, z), (0.03, drop, 0.03), MET)
            m.box((x, y - drop, z + 0.04), (0.03, 0.03, 0.1), MET)
        x += step


def hang(m, w, y, z, step, length, rad, key, segs=5):
    """Подвешенные штуки (колбасы, тушки): вертикальные цилиндры без крышек вдоль перекладины."""
    x = -w / 2 + 0.25
    while x < w / 2 - 0.2:
        m.cyl((x, y - length, z), rad, length, segs, key, cap=False)
        x += step


# ------------------------------------------------------------------ типы
def milk_fridge(m, w, f):
    base(m, w)
    backwall(m, w, 1.5)
    n = 3
    cw = (w - 0.1) / n
    for i in range(n):
        cx = -w / 2 + 0.05 + cw * (i + 0.5)
        m.box((cx, 1.5, -D + 0.3), (cw - 0.04, 1.2, 0.56), POR)                       # корпус холодильника на прилавке
        glass(m, [(cx - cw / 2 + 0.08, 0.95, -D + 0.585), (cx + cw / 2 - 0.08, 0.95, -D + 0.585),
                  (cx + cw / 2 - 0.08, 2.0, -D + 0.585), (cx - cw / 2 + 0.08, 2.0, -D + 0.585)], (0, 0, 1))
        m.box((cx, 2.12, -D + 0.3), (cw - 0.04, 0.1, 0.58), TUR)
        m.box((cx, 2.05, -D + 0.58), (cw * 0.7, 0.03, 0.02), LED)
        if f:
            for k in range(4):
                m.box((cx, 1.05 + k * 0.26, -D + 0.3), (cw - 0.14, 0.018, 0.5), SIL)  # полки за стеклом
    m.box((0, 0.96, -0.05), (w * 0.5, 0.2, 0.2), POR)                                # ценник-стойка спереди


def dairy_chest(m, w, f):
    base(m, w)
    backwall(m, w, 1.2)
    cw = w - 0.5
    m.box((0, 1.1, -0.55), (cw, 0.4, 0.78), POR)
    glass(m, [(-cw / 2, 1.3, -0.2), (cw / 2, 1.3, -0.2), (cw / 2, 1.62, -0.78), (-cw / 2, 1.62, -0.78)], (0, 1, 0.6))
    for sx in (-1, 1):
        m.face([(sx * cw / 2, 1.3, -0.2), (sx * cw / 2, 1.3, -0.94), (sx * cw / 2, 1.62, -0.94), (sx * cw / 2, 1.62, -0.78),
                (sx * cw / 2, 1.3, -0.2)][:4], SIL, out=(sx, 0, 0))
    m.box((0, 1.31, -0.19), (cw, 0.04, 0.03), LEDB)
    if f:
        for k in range(8):                                                           # бутылки молока на полке сзади
            m.cyl((-w / 2 + 0.3 + k * 0.33, 1.4, -D + 0.1), 0.045, 0.22, 6, CRM)
            m.cyl((-w / 2 + 0.3 + k * 0.33, 1.62, -D + 0.1), 0.02, 0.05, 5, TUR)
        m.box((0, 1.38, -D + 0.1), (w - 0.1, 0.03, 0.22), WLT)
    posts(m, w, 1.9)
    sign(m, w, 2.05)


def butcher(m, w, f):
    base(m, w)
    backwall(m, w, 1.1)
    for x in (-w / 4, w / 4 - 0.1):
        m.cyl((x, 0.9, -0.5), 0.3, 0.36, 12 if f else 6, WDM)                       # колоды
    posts(m, w)
    rail_hooks(m, w, 2.2, -D + 0.2, 0.55)
    m.box((0, 1.6, -D - 0.02), (w * 0.6, 0.35, 0.04), WLT)                        # доска с ножами
    if f:
        for k in range(6):
            m.box((-0.55 + k * 0.22, 1.62, -D + 0.005), (0.035, 0.28, 0.01), MET)
    m.box((0, 2.38, -D), (w + 0.1, 0.07, 0.07), MET)


def sausage(m, w, f):
    base(m, w)
    backwall(m, w, 1.6)
    posts(m, w)
    for y, z in ((2.25, -D + 0.1), (1.95, -D + 0.3)):
        m.box((0, y, z), (w, 0.04, 0.04), MET)
        hang(m, w, y, z, 0.17, 0.42 if y > 2.1 else 0.36, 0.03, RED if y > 2.1 else TER, 5 if f else 4)
    m.box((0, 0.93, -0.5), (0.9, 0.05, 0.4), WLT)                                   # деревянный лоток с казы
    m.box((w * 0.25, 0.93, -0.55), (0.5, 0.05, 0.35), MET)
    sign(m, w, 2.55)


def poultry(m, w, f):
    base(m, w)
    backwall(m, w, 1.3)
    m.box((0, 0.93, -0.5), (w - 0.5, 0.06, 0.8), SIL)                              # лоток со льдом
    m.box((0, 0.97, -0.5), (w - 0.6, 0.03, 0.7), POR)
    glass(m, [(-w / 2 + 0.3, 0.98, -0.1), (w / 2 - 0.3, 0.98, -0.1), (w / 2 - 0.3, 1.35, -0.2), (-w / 2 + 0.3, 1.35, -0.2)], (0, 0.5, 1))
    if f:
        for k in range(6):
            x = -w / 2 + 0.45 + k * 0.42
            m.cyl((x, 1.0, -0.5), 0.12, 0.12, 7, SND, top_radius=0.08)               # тушки
    posts(m, w)
    rail_hooks(m, w, 2.1, -D + 0.15, 0.45, drop=0.28)
    if f:
        hang(m, w, 2.1, -D + 0.15, 0.45, 0.3, 0.07, SND, 6)
    sign(m, w, 2.3)


def fish(m, w, f):
    base(m, w, 0.84, top=False)
    cw = w - 0.2
    m.face([(-cw / 2, 0.84, 0.0), (cw / 2, 0.84, 0.0), (cw / 2, 1.0, -D + 0.1), (-cw / 2, 1.0, -D + 0.1)], POR, out=(0, 1, 0.1))   # наклонный лоток
    m.face([(-cw / 2, 0.84, 0.0), (-cw / 2, 1.0, -D + 0.1), (-cw / 2, 0.84, -D + 0.1)], SIL, out=(-1, 0, 0))
    m.face([(cw / 2, 0.84, 0.0), (cw / 2, 1.0, -D + 0.1), (cw / 2, 0.84, -D + 0.1)], SIL, out=(1, 0, 0))
    m.box((0, 0.86, 0.0), (w + 0.1, 0.05, 0.05), SIL)
    if f:
        for r in range(3):
            for k in range(6):
                m.box((-cw / 2 + 0.3 + k * 0.45, 0.93 + r * 0.05, -0.2 - r * 0.28), (0.3, 0.03, 0.1), SIL if (k + r) % 2 else TUR, yaw=(k * 17) % 40 - 20)
    m.box((0, 1.9, -D), (w, 0.08, 0.7), TUR)                                       # навес
    m.box((0, 1.86, -D + 0.34), (w * 0.9, 0.03, 0.03), LEDB)
    posts(m, w, 1.95)
    backwall(m, w, 1.4)


def cheese(m, w, f):
    base(m, w)
    backwall(m, w, 1.2)
    for t, (y, wd) in enumerate(((0.9, 2.4), (1.22, 1.9), (1.54, 1.4))):
        m.box((0, y + 0.04, -D + 0.3 + 0.0), (wd, 0.05, 0.5), WLT)
        if f:
            nn = int(wd // 0.36)
            for k in range(nn):
                x = -wd / 2 + 0.2 + k * (wd - 0.4) / max(1, nn - 1)
                m.cyl((x, y + 0.065, -D + 0.3), 0.16, 0.1 + 0.02 * (k % 2), 9, SND if (k + t) % 2 else CRM)
    posts(m, w, 2.0)
    sign(m, w, 2.15)


def churns(m, w, f):
    base(m, w)
    backwall(m, w, 1.0)
    for k in range(4):
        x = -w / 2 + 0.45 + k * 0.7
        m.cyl((x, 0.9, -0.5), 0.17, 0.48, 10 if f else 6, SIL)
        m.cyl((x, 1.38, -0.5), 0.1, 0.1, 8 if f else 5, SIL)
        m.cyl((x, 1.48, -0.5), 0.12, 0.04, 8 if f else 5, MET)
    posts(m, w, 2.0)
    rail_hooks(m, w, 1.9, -D + 0.15, 0.5, drop=0.2)                                 # черпаки
    m.box((0, 1.45, -D - 0.02), (w * 0.8, 0.5, 0.03), TUR)                           # цветная панель позади


def eggs(m, w, f):
    base(m, w)
    backwall(m, w, 1.3)
    for t in range(3):
        m.box((0, 0.93 + t * 0.14, -0.35 - t * 0.2), (w - 0.5 - t * 0.2, 0.05, 0.38), WLT)
        if f:
            for k in range(int((w - 0.7 - t * 0.2) // 0.34)):
                m.box((-(w - 0.7) / 2 + 0.17 + k * 0.34, 0.99 + t * 0.14, -0.35 - t * 0.2), (0.3, 0.05, 0.32), CRM)
                m.box((-(w - 0.7) / 2 + 0.17 + k * 0.34, 1.03 + t * 0.14, -0.35 - t * 0.2), (0.26, 0.03, 0.28), SND)
    posts(m, w, 1.95)
    sign(m, w, 2.1)
    m.box((w / 2 - 0.3, 1.0, -0.2), (0.3, 0.08, 0.3), MET)                          # весы
    m.box((w / 2 - 0.3, 1.2, -0.3), (0.05, 0.35, 0.05), MET)


def honey(m, w, f):
    base(m, w)
    for t in range(4):
        m.box((0, 1.15 + t * 0.38, -D - 0.05), (w, 0.04, 0.3), WLT)                 # настенные полки
    m.box((0, 1.5, -D - 0.12), (w, 1.5, 0.04), WDM)
    if f:
        for t in range(4):
            for k in range(int((w - 0.3) // 0.27)):
                x = -w / 2 + 0.25 + k * 0.27
                m.cyl((x, 1.19 + t * 0.38, -D - 0.05), 0.075, 0.2, 5, GLD if (k + t) % 3 else SND)
    m.cyl((-w / 4, 0.9, -0.45), 0.28, 0.3, 10 if f else 6, SND)                       # бочонок мёда
    m.cyl((-w / 4, 1.2, -0.45), 0.29, 0.03, 10 if f else 6, WDM)
    posts(m, w, 2.35)
    sign(m, w, 2.5, -D)


def nonrack(m, w, f):
    base(m, w)
    backwall(m, w, 1.0)
    posts(m, w, 2.0)
    for t in range(2):
        m.box((0, 1.25 + t * 0.5, -0.55), (w - 0.3, 0.04, 0.7), WLT)
    m.box((0, 1.5, -D + 0.02), (w - 0.3, 1.0, 0.03), WDM)
    if f:
        for t in range(2):
            for k in range(5):
                x = -w / 2 + 0.4 + k * 0.55
                m.cyl((x, 1.27 + t * 0.5, -0.55), 0.18, 0.14, 6, SND)
    for k in range(4):
        x = -w / 2 + 0.5 + k * 0.65
        m.cyl((x, 0.9, -0.4), 0.17, 0.2, 6, SND)
    sign(m, w, 2.2)
    m.box((0, 2.0, -0.05), (w - 0.2, 0.3, 0.03), CRM)                               # полотняный козырёк


def freezer(m, w, f):
    m.box((0, 0.42, -D / 2), (w, 0.84, D), SIL)
    m.box((0, 0.6, 0.006), (w - 0.1, 0.12, 0.012), LEDB)
    m.box((0, 0.86, -D / 2), (w + 0.08, 0.06, D + 0.08), POR)
    for sx in (-1, 1):
        glass(m, [(sx * (w / 4) - w / 4 + 0.1, 0.89, 0.0), (sx * (w / 4) + w / 4 - 0.1, 0.89, 0.0),
                  (sx * (w / 4) + w / 4 - 0.1, 0.89, -D + 0.1), (sx * (w / 4) - w / 4 + 0.1, 0.89, -D + 0.1)], (0, 1, 0))
        if f:
            m.box((sx * (w / 4), 0.9, -0.05), (0.3, 0.03, 0.03), MET)
    m.box((0, 0.89, -D / 2), (0.06, 0.03, D), SIL)
    backwall(m, w, 1.6)
    posts(m, w, 2.0)
    sign(m, w, 2.15)


def island(m, w, f):
    base(m, w)
    m.box((0, 1.5, -D + 0.35), (w - 0.1, 1.3, 0.72), SIL)                            # высокий холодильный шкаф
    glass(m, [(-w / 2 + 0.15, 0.95, -D + 0.72), (w / 2 - 0.15, 0.95, -D + 0.72), (w / 2 - 0.15, 2.1, -D + 0.72), (-w / 2 + 0.15, 2.1, -D + 0.72)], (0, 0, 1))
    if f:
        for k in range(4):
            m.box((0, 1.05 + k * 0.28, -D + 0.45), (w - 0.3, 0.02, 0.5), SIL)
            m.box((0, 1.12 + k * 0.28, -D + 0.5), (w - 0.5, 0.1, 0.35), CRM if k % 2 else SND)
    m.box((0, 2.3, -D + 0.35), (w, 0.2, 0.74), TUR)
    m.box((0, 2.42, -D + 0.35), (w + 0.04, 0.03, 0.76), GLD)
    m.box((0, 2.1, -D + 0.72), (w - 0.3, 0.03, 0.02), LED)


def kebab(m, w, f):
    base(m, w, 0.84, top=False)
    m.box((0, 0.88, -0.45), (w - 0.4, 0.3, 0.6), MET)                                # мангал
    m.box((0, 1.04, -0.45), (w - 0.5, 0.03, 0.5), TER)                                # угли
    if f:
        for k in range(int((w - 0.7) // 0.2)):
            m.box((-w / 2 + 0.4 + k * 0.2, 1.1, -0.45), (0.015, 0.015, 0.7), MET)      # шампуры
            m.box((-w / 2 + 0.4 + k * 0.2, 1.105, -0.45), (0.05, 0.04, 0.35), RED if k % 2 else TER)
    posts(m, w, 2.2)
    m.face([(-w / 2, 1.9, -D - 0.05), (w / 2, 1.9, -D - 0.05), (w / 2 - 0.2, 1.65, -0.15), (-w / 2 + 0.2, 1.65, -0.15)], SIL, out=(0, 1, 1))
    m.face([(-w / 2, 1.9, -D - 0.05), (w / 2, 1.9, -D - 0.05), (w / 2 - 0.2, 1.65, -0.15), (-w / 2 + 0.2, 1.65, -0.15)][::-1], SIL, out=(0, -1, -1))
    m.cyl((0.4, 1.9, -D + 0.1), 0.12, 0.45, 8, MET)                                   # вытяжка
    m.box((0, 0.7, 0.006), (w - 0.1, 0.1, 0.012), TER)


def tubs(m, w, f):
    base(m, w)
    backwall(m, w, 1.2)
    m.box((0, 1.02, -0.62), (w - 0.3, 0.2, 0.5), SIL)                               # ступенчатый ряд лотков
    m.box((0, 1.14, -0.88), (w - 0.3, 0.2, 0.3), SIL)
    if f:
        for k in range(5):
            x = -w / 2 + 0.35 + k * 0.6
            m.box((x, 1.13, -0.62), (0.5, 0.04, 0.42), RED if k % 2 else TER)       # содержимое: субпродукты
            m.box((x, 1.25, -0.88), (0.5, 0.04, 0.24), SND if k % 2 else RED)
            m.box((x, 1.2, -0.38), (0.45, 0.06, 0.02), TUR)                          # ценник
    posts(m, w, 2.0)
    rail_hooks(m, w, 1.9, -D + 0.2, 0.6, drop=0.22)
    sign(m, w, 2.2)


TYPES = {"MilkFridge": milk_fridge, "DairyChest": dairy_chest, "Butcher": butcher, "Sausage": sausage, "Poultry": poultry,
         "Fish": fish, "Cheese": cheese, "Churns": churns, "Eggs": eggs, "Honey": honey, "NonRack": nonrack,
         "Freezer": freezer, "Island": island, "Kebab": kebab, "Tubs": tubs}


def build_counter(col, kind, lod=0, w=3.0):
    m = G.MB()
    TYPES[kind](m, w, lod == 0)
    return AR.finish_textured(m, f"SM_HallCounter_{kind}_LOD{lod}", col, K, H.HALL_RULES, tex=lod == 0)


if __name__ == "__main__":
    import bpy
    import posht_lib as L
    bpy.ops.wm.read_factory_settings(use_empty=True)
    c = L.reset_collection("HV")
    for k in TYPES:
        o = build_counter(c, k, 0)
        o.data.calc_loop_triangles()
        print("TRIS_HV", k, len(o.data.loop_triangles))
