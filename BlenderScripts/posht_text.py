"""Надписи мешем (2026-12-22): вывески, ценники, фриз метро и портал. Узбекская латиница, шрифт Inter из поставки Blender (OFL).

put(face, text, c, h, w, mi, side) — face(pts, mi, out) любого строителя (MB, D, Stall.m); текст по центру точки c (Unity-метры),
высота прописной h, не шире w; side=+1 — читается с +Z, −1 — с −Z. at(u, y) — вместо плоскости XY любая поверхность (портал).
Цвет — ключ БЕЗ рисунка поверхности (DoppiBlack, WoodDark, ClothWhite…): на MarketBlue/Cobalt майолика делает буквы нечитаемыми.
Только LOD0: ~20 треугольников на букву.
"""
import os
import bpy

_FONT = None
_CACHE = {}


def _font():
    global _FONT
    if _FONT is None or _FONT.name not in bpy.data.fonts:
        p = os.path.join(bpy.utils.resource_path("LOCAL"), "datafiles", "fonts", "Inter.woff2")
        _FONT = bpy.data.fonts.load(p, check_existing=True)
    return _FONT


def polys(text):
    """[(u, v), …] граней текста с высотой прописной 1, центр в нуле; ширина строки."""
    if text in _CACHE:
        return _CACHE[text]
    cu = bpy.data.curves.new("posht_text", "FONT")
    cu.body = text.replace("Q", "O")           # хвост Q рисуем сами: у шрифта он пересекает кольцо и пропадает в заливке
    try:
        cu.font = _font()
    except (ReferenceError, RuntimeError):
        globals()["_FONT"] = None
        cu.font = _font()
    cu.size = 1.0
    cu.resolution_u = 1
    cu.offset = 0.018                          # полужирный: читается издалека
    cu.space_character = 1.06
    ob = bpy.data.objects.new("posht_text", cu)
    bpy.context.scene.collection.objects.link(ob)
    bpy.context.view_layer.update()
    me = bpy.data.meshes.new_from_object(ob.evaluated_get(bpy.context.evaluated_depsgraph_get()))
    vs = [(v.co.x, v.co.y) for v in me.vertices]
    fs = [[vs[i] for i in p.vertices] for p in me.polygons]
    for i, ch in enumerate(text):
        if ch == "Q":
            cu.body = text[:i + 1].replace("Q", "O")
            bpy.context.view_layer.update()
            xr = max(c[0] for c in ob.bound_box)
            fs.append([(xr - 0.33, 0.24), (xr - 0.23, 0.31), (xr + 0.05, 0.0), (xr - 0.05, -0.07)])
    bpy.data.objects.remove(ob)
    bpy.data.curves.remove(cu)
    bpy.data.meshes.remove(me)
    if not fs:
        _CACHE[text] = ([], 0.0)
        return _CACHE[text]
    x0, x1 = min(v[0] for v in vs), max(v[0] for v in vs)
    cap = 0.727                                # высота прописной Inter
    out = [[((x - (x0 + x1) / 2) / cap, y / cap - 0.5) for x, y in f] for f in fs]
    _CACHE[text] = (out, (x1 - x0) / cap)
    return _CACHE[text]


def put(face, text, c, h, w, mi, side=1, at=None, out=None):
    fs, tw = polys(text)
    if not fs:
        return
    k = min(h, w / tw)
    sx = min(k, h) if k == h else k
    for f in fs:
        if at is None:
            pts = [(c[0] - side * u * sx, c[1] + v * k, c[2]) for u, v in f]
            face(pts, mi, out=(0, 0, side))
        else:
            face([at(c[0] + u * sx, c[1] + v * k) for u, v in f], mi, out=out)


# вывески прилавков (рынок, v2, зал, галерея)
STALLS = {
    "Vegetable": "SABZAVOT", "Fruit": "MEVALAR", "DriedFruit": "QURUQ MEVA", "Spice": "ZIRAVORLAR", "Textile": "ATLAS", "Bread": "ISSIQ NON",
    "Sweets": "SHIRINLIK", "Samsa": "TANDIR SOMSA", "Plov": "TOSHKENT OSHI", "Chaikhana": "CHOYXONA", "Ceramics": "SOPOL", "Suzani": "SUZANI",
    "Adras": "ADRAS", "Hats": "DO'PPI", "Jewelry": "ZARGARLIK", "Knives": "PICHOQLAR", "Dairy": "QAYMOQ", "Honey": "TOG' ASALI", "Copper": "MISGARLIK",
    "MelonPile": "QOVUN", "Flowers": "GULLAR",
    "Meat": "GO'SHT", "Butcher": "QASSOB", "Sausage": "QAZI", "Poultry": "TOVUQ", "Fish": "BALIQ", "MilkFridge": "SUT", "DairyChest": "SUT-QATIQ",
    "Cheese": "PISHLOQ", "Churns": "QATIQ", "Eggs": "TUXUM", "NonRack": "NON", "Freezer": "MUZQAYMOQ", "Kebab": "KABOB", "Tubs": "TUZLAMALAR",
    "Carpet": "GILAMLAR", "Fabric": "MATOLAR", "Tea": "CHOY", "Island": "MARHAMAT",
}
SHOPS = ("DORIXONA", "KITOBLAR", "CHOYXONA", "SARTAROSH", "GULLAR", "OSHXONA", "NONVOYXONA", "ZARGARLIK", "GILAMLAR", "SHIRINLIK", "ATLAS", "SOATSOZ")
PRICES = ("8 000", "12 000", "15 000", "18 000", "25 000", "30 000", "45 000", "60 000", "6 500", "22 000")


def price_for(*key):
    """Детерминированная цена по месту ценника."""
    n = 0
    for v in key:
        n = n * 31 + int(round(v * 100)) if not isinstance(v, str) else n * 31 + sum(map(ord, v))
    return PRICES[abs(n) % len(PRICES)]
