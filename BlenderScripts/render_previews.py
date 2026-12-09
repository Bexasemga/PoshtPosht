"""Превью-рендеры для утверждения стиля. Blender -b -P render_previews.py -- <products|cart|stall|character|scene>
Кадры пишутся в Blender/Renders/<имя>_clay.png и <имя>.png.
"""
import math
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import bpy  # noqa: E402

import posht_lib as L  # noqa: E402


def fresh():
    bpy.ops.wm.read_factory_settings(use_empty=True)


def studio(col, size=6.0, ground="PaveLight"):
    import bmesh
    bm = L.bm_begin()
    n = 6
    step = size / n
    for i in range(n):
        for j in range(n):
            x0, y0 = -size / 2 + i * step, -size / 2 + j * step
            L.bm_poly(bm, [(x0, y0, 0), (x0 + step, y0, 0), (x0 + step, y0 + step, 0), (x0, y0 + step, 0)],
                      mat_index=(i + j) % 2)
    ob = L.new_object("Ground", bm, col, ["PaveLight", "PaveDark"])
    L.shade(ob)
    return ob


def shoot(name, cam_loc, look, lens=50, res=(1400, 900), clay=True):
    L.setup_render(res=res, samples=48)
    L.sky_world()
    L.sun(rot_deg=(50, 0, 150), energy=4.5)
    L.camera("Cam", cam_loc, look, lens=lens)
    out = []
    if clay:
        L.clay_override(True)
        p = os.path.join(L.RENDER_DIR, f"{name}_clay.png")
        L.render(p)
        out.append(p)
        L.clay_override(False)
    p = os.path.join(L.RENDER_DIR, f"{name}.png")
    L.render(p)
    out.append(p)
    return out


def products():
    import generate_products as P
    col = L.reset_collection("Preview")
    studio(col, 3.0)
    layout = [("Melon", 0, (-0.6, 0.02)), ("Melon", 1, (-0.52, -0.3)),
              ("Watermelon", 0, (-0.12, 0.05)), ("Watermelon", 1, (-0.12, -0.32)),
              ("Pomegranate", 0, (0.22, 0.0)), ("Pomegranate", 1, (0.22, -0.16)),
              ("Tomato", 0, (0.40, 0.0)), ("Apple", 0, (0.52, -0.12)), ("Apple", 1, (0.40, -0.25))]
    for name, v, (x, y) in layout:
        ob = P.BUILDERS[name](col, v, 0)
        zmin = min((ob.matrix_world @ c.co).z for c in ob.data.vertices)
        ob.location = (x, y, -zmin)
        if name in ("Melon", "Watermelon"):
            ob.rotation_euler = (0, 0, math.radians(70 + v * 35))
    return shoot("01_products", (0.05, -1.55, 0.75), (0.0, -0.12, 0.08), lens=50)


def cart_with_melons(col, x=0.0, y=0.0, yaw=0.0, variant_mix=True):
    """Тачка + 9 дынь (6 внизу + 3 горкой) в слотах CartCargoZone (Unity: x ±0.2, z -0.4/0/0.4, дыня лежит на платформе)."""
    import generate_cart as C
    import generate_products as P
    root = C.build_cart(col)
    i = 0
    for z in (0.4, 0.0, -0.4):
        for sx in (-0.2, 0.2):
            kind = "Watermelon" if (variant_mix and i in (0, 3, 4)) else "Melon"
            m = P.BUILDERS[kind](col, i % 2, 0)
            yy = 0.5 + (0.15 if kind == "Watermelon" else 0.118)
            m.location = L.U(sx, yy, z)
            m.rotation_euler = (0, 0, math.radians(((i * 37) % 30) - 15))
            m.parent = root
            i += 1
    for z in (0.4, 0.0, -0.4):  # верхний ряд «горкой» (слоты 7–9)
        m = P.BUILDERS["Melon"](col, i % 2, 0)
        m.location = L.U(0.0, 0.5 + 0.118 + 0.135, z)
        m.rotation_euler = (0, 0, math.radians(((i * 23) % 20) - 10))
        m.parent = root
        i += 1
    root.location = (x, y, 0)
    root.rotation_euler = (0, 0, yaw)
    return root


def cart():
    col = L.reset_collection("Preview")
    studio(col, 5.0)
    cart_with_melons(col, yaw=math.radians(0))
    return shoot("02_cart", (2.2, 1.9, 1.5), (0, -0.1, 0.45), lens=40)


def stall():
    import generate_stalls as S
    col = L.reset_collection("Preview")
    studio(col, 8.0)
    root = S.build_stall(col, S.StallStyle(seed=3))
    S.price_text(col, "АНОР\n15000", (S.WIDTH / 2 - 0.25, S.TABLE_H + 0.42, 0.145), parent=root)
    return shoot("03_stall", (1.9, -3.6, 1.75), (0.0, 0.3, 1.0), lens=32)


def character():
    import generate_characters as Ch
    col = L.reset_collection("Preview")
    studio(col, 6.0)
    a, rig, body = Ch.build_character(col, Ch.CharacterSpec())
    b, rig2, body2 = Ch.build_character(col, Ch.CharacterSpec(name="Hero_Back"))
    b.location = (0.9, 0, 0)
    b.rotation_euler = (0, 0, math.radians(180))
    return shoot("04_character", (1.2, -3.6, 1.2), (0.45, 0, 0.9), lens=40)


def placeholder_dome(col, y=-70.0):
    """Черновой силуэт купола — только для композиции кадра (настоящий купол — Этап 2)."""
    bm = L.bm_begin()
    L.bm_cyl(bm, (0, y, 0), (0, y, 11), 26, 24, mat_index=0)
    L.bm_cyl(bm, (0, y, 11), (0, y, 12.5), 27, 24, mat_index=0)
    L.bm_ico(bm, (0, y, 12), 22, 2, scale=(1, 1, 0.85), mat_index=1)
    L.bm_cyl(bm, (0, y, 30), (0, y, 34), 0.8, 6, mat_index=2, radius1=0.1)
    ob = L.new_object("PH_Dome", bm, col, ["Cream", "Turquoise", "Gold"])
    for v in ob.data.vertices:
        if v.co.z < 12:
            v.co.z = max(v.co.z, 0)
    L.shade(ob)
    return ob


def scene():
    import generate_characters as Ch
    import generate_stalls as S
    from mathutils import Vector
    col = L.reset_collection("Preview")
    # мостовая: плитка ~1.2 м
    bm = L.bm_begin()
    t = 1.2
    for i in range(-6, 6):
        for j in range(-60, 6):
            L.bm_poly(bm, [(i * t, j * t, 0), ((i + 1) * t, j * t, 0), ((i + 1) * t, (j + 1) * t, 0), (i * t, (j + 1) * t, 0)],
                      mat_index=(i + j) % 2)
    g = L.new_object("Ground", bm, col, ["PaveLight", "PaveDark"])
    L.shade(g)
    big = L.bm_begin()
    L.bm_poly(big, [(-200, -200, -0.01), (200, -200, -0.01), (200, 60, -0.01), (-200, 60, -0.01)], 0)
    L.new_object("GroundFar", big, col, ["Sand"])
    # ряды прилавков по обе стороны улицы (ширина прохода ~6 м)
    styles = [
        S.StallStyle(seed=1, cloth=("ClothYellow", "ClothGreen")),
        S.StallStyle(seed=2, cloth=("ClothRed", "ClothOrange"), top_goods=["Apple", "Pomegranate", "Apple"], ground_goods=["Melon", "Melon"]),
        S.StallStyle(seed=3, cloth=("ClothBlue", "ClothWhite"), top_goods=["Tomato", "Tomato", "Pomegranate"], ground_goods=["Watermelon", "Watermelon"]),
        S.StallStyle(seed=4, cloth=("ClothGreen", "ClothWhite"), top_goods=["Pomegranate", "Tomato", "Apple"], ground_goods=["Melon", "Watermelon"], ground_crate="WoodMid"),
        S.StallStyle(seed=5, cloth=("ClothOrange", "ClothYellow"), top_goods=["Apple", "Apple", "Tomato"], ground_goods=["Watermelon", "Melon"]),
    ]
    k = 0
    for side, x, yaw in ((-1, -3.3, 90), (1, 3.3, -90)):
        for i in range(8):
            y = 2.0 - i * 2.45 + (0.6 if side > 0 else 0)
            st = styles[(k * 2 + side) % len(styles)]
            st = S.StallStyle(**{**st.__dict__, "seed": st.seed + i * 7, "bulb": i % 2 == 0, "sign": i % 3 != 2})
            root = S.build_stall(col, st, name=f"Stall_{k}")
            root.location = (x, y, 0)
            root.rotation_euler = (0, 0, math.radians(yaw))
            k += 1
    # тачка с дынями и герой
    cart_root = cart_with_melons(col)
    hero, rig, body = Ch.build_character(col, Ch.CharacterSpec(name="Hero"))
    hero.location = (0, 1.62, 0)
    bpy.context.view_layer.update()
    Ch.pose_push_cart(rig, col, (-0.33, 1.225, 0.86), (0.33, 1.225, 0.86))
    # NPC — вариации одной базы
    npcs = [
        (Ch.CharacterSpec(name="N1", shirt="ClothBlue", vest="WoodDark", pants="CapGrey", hat="doppi", hat_color="EyeDark", mustache=True), (-1.6, -5.0, 200)),
        (Ch.CharacterSpec(name="N2", shirt="ClothGreen", vest=None, pants="Denim", hat="none"), (1.7, -8.5, 160)),
        (Ch.CharacterSpec(name="N3", shirt="ShirtCream", vest="MarketBlue", pants="WoodDark", hat="cap", mustache=True, belly=1.0, height=1.7), (-2.0, -12.0, 120)),
        (Ch.CharacterSpec(name="N4", shirt="Terracotta", vest=None, pants="Denim", hat="doppi", hat_color="EyeDark"), (0.6, -15.5, 10)),
        (Ch.CharacterSpec(name="N5", shirt="ClothWhite", vest="VestBrown", pants="CapGrey", hat="cap", hat_color="WoodDark"), (2.2, -3.0, 270)),
        (Ch.CharacterSpec(name="N6", shirt="Olive", vest=None, pants="Denim", hat="none", mustache=True), (-0.9, -21.0, 180)),
        (Ch.CharacterSpec(name="N7", shirt="MarketBlue", vest="WoodDark", pants="Denim", hat="doppi", hat_color="EyeDark", height=1.68), (1.4, -26.0, 0)),
        (Ch.CharacterSpec(name="S1", shirt="ShirtCream", vest="Olive", pants="CapGrey", hat="doppi", hat_color="EyeDark", mustache=True, belly=0.6), (-2.75, -1.2, 90)),
        (Ch.CharacterSpec(name="S2", shirt="ShirtCream", vest="VestBrown", pants="WoodDark", hat="cap", mustache=True), (2.85, -6.0, -90)),
    ]
    for spec, (x, y, yaw) in npcs:
        r, rg, b = Ch.build_character(col, spec)
        r.location = (x, y, 0)
        r.rotation_euler = (0, 0, math.radians(yaw))
    placeholder_dome(col, y=-95)
    # черновые городские дома за рядами (настоящие — Этап 2)
    rb = L.rng(11)
    bm = L.bm_begin()
    for side in (-1, 1):
        y = 8.0
        while y > -42:
            w = rb.uniform(6, 11)
            h = rb.choice([6.5, 9.5, 9.5, 12.5])
            x = side * rb.uniform(14.0, 16.5)
            mi = rb.choice([0, 0, 1, 2])
            L.bm_box(bm, (x, y - w / 2, h / 2), (8, w - 0.4, h), mi)
            for fl in range(int(h // 3)):
                for wi in range(int(w // 2.2)):
                    wy = y - 1.2 - wi * 2.2
                    L.bm_box(bm, (x - side * 4.02, wy, 1.9 + fl * 3), (0.06, 1.0, 1.4), 3)
            L.bm_box(bm, (x, y - w / 2, h + 0.2), (8.3, w - 0.2, 0.4), 4)
            y -= w
    ob = L.new_object("PH_City", bm, col, ["Terracotta", "Sand", "Cream", "MarketBlue", "WoodDark"])
    L.shade(ob)
    # деревья между рядами и домами
    tb = L.bm_begin()
    for side in (-1, 1):
        for i in range(9):
            tx, ty = side * rb.uniform(7.0, 9.5), 4 - i * 6.5 + rb.uniform(-1, 1)
            hgt = rb.uniform(4.0, 5.5)
            L.bm_cyl(tb, (tx, ty, 0), (tx, ty, hgt * 0.55), 0.16, 6, mat_index=0, radius1=0.12)
            L.bm_ico(tb, (tx, ty, hgt * 0.72), rb.uniform(1.4, 1.9), 1, scale=(1, 1, 0.85), mat_index=rb.choice([1, 2]))
    tr = L.new_object("PH_Trees", tb, col, ["WoodDark", "Olive", "Leaf"])
    L.shade(tr)
    # свет 07:35: низкое тёплое солнце спереди-справа, тени к камере
    L.setup_render(res=(1672, 941), samples=64)
    L.sky_world(top="#3F8CDB", horizon="#CFE3EC", ground="#A08A72", strength=1.1)
    sun_ob = L.sun(energy=4.2, color="#FFD9A8")
    d = Vector((-0.45, 0.8, -0.42)).normalized()
    sun_ob.rotation_euler = d.to_track_quat("-Z", "Y").to_euler()
    bpy.context.scene.eevee.use_volumetric_shadows = False
    L.camera("Cam", (-1.05, 5.4, 3.0), (0.45, -6.5, 0.85), lens=24)
    out = [os.path.join(L.RENDER_DIR, "05_scene.png")]
    L.render(out[0])
    L.save_blend("StyleTest_Scene")
    return out


def chorsu():
    """Этап 2: купол, портал, интерьер, метро, фасадные модули и деревья (координаты Unity через L.U)."""
    import generate_chorsu as G
    col = L.reset_collection("Preview")
    G.build_dome(col, 0)
    for o in (G.build_metro(col, 0), G.build_metro_text(col)):
        o.location = L.U(*G.METRO_C)
    bm = L.bm_begin()
    s = 160
    L.bm_poly(bm, [L.U(-s, 0, -s), L.U(s, 0, -s), L.U(s, 0, s), L.U(-s, 0, s)], mat_index=0)
    L.bm_cyl(bm, L.U(0, -0.02, 0), L.U(0, 0.01, 0), G.DOME_R + 12, 48, mat_index=1)
    g = L.new_object("Ground", bm, col, ["Sand", "PaveLight"])
    L.shade(g)
    # дом-образец: коробка 15x9x10 + модули (как соберёт ChorsuArtDresser)
    def house(cx, cz, w, h, wall, seed):
        import random
        r = random.Random(seed)
        bmh = L.bm_begin()
        L.bm_box(bmh, L.U(cx, h / 2, cz + 5), (w, 10, h))
        o = L.new_object(f"House_{seed}", bmh, col, [wall])
        L.shade(o)
        cols = int((w - 1) // 3)
        x0 = cx - cols * 3 / 2 + 1.5
        floors = int(h // 3)
        lib = {}
        for k in ("window_a", "window_b", "balcony", "shop_a", "shop_b", "roof"):
            lib[k] = G.build_facade(col, k, 0)
            lib[k].hide_render = True
        for f in range(floors):
            for c in range(cols):
                if f == 0:
                    k = "shop_a" if r.random() < 0.5 else "shop_b"
                else:
                    k = r.choice(["window_a", "window_a", "window_b", "balcony"])
                inst = lib[k].copy()
                inst.hide_render = False
                col.objects.link(inst)
                inst.location = L.U(x0 + c * 3, f * 3, cz)
            pass
        for c in range(cols):
            inst = lib["roof"].copy()
            inst.hide_render = False
            col.objects.link(inst)
            inst.location = L.U(x0 + c * 3, floors * 3 - 0.0 if floors * 3 <= h else h, cz)
    house(-24, 60, 15, 9, "Terracotta", 1)
    house(-8, 62, 12, 12, "Sand", 2)
    house(8.5, 60, 18, 6, "Orange", 3)
    for i, (x, z) in enumerate([(-30, 48), (-16, 50), (14, 50), (-40, 30), (40, 30), (-45, 10)]):
        t = G.build_tree(col, "chinar" if i % 3 else "poplar", 0)
        t.location = L.U(x, 0, z)
    out = []
    out += shoot("06_chorsu_overview", L.U(70, 28, 95), L.U(0, 12, 0), lens=28, clay=False)
    out += shoot("07_chorsu_portal", L.U(9, 2.0, 54), L.U(0, 5.5, 37), lens=26, clay=False)
    out += shoot("08_chorsu_interior", L.U(0, 2.0, 24), L.U(0, 13, -12), lens=18, clay=False)
    out += shoot("09_metro", L.U(25 + 7, 2.0, 105 - 15), L.U(25, 2.8, 105), lens=30, clay=False)
    out += shoot("11_arch_soffit", L.U(1.5, 1.6, 41), L.U(0, 9, 36), lens=20, clay=False)
    out += shoot("10_houses", L.U(-4, 2.2, 47), L.U(-8, 5.5, 60), lens=26, clay=False)
    return out


def goods():
    """Этап 3: все новые товары, 2 варианта, LOD0 — витрина на мостовой."""
    import generate_goods as GG
    col = L.reset_collection("Preview")
    studio(col, size=2.4)
    names = list(GG.NEW_BUILDERS)
    for k, name in enumerate(names):
        for v in range(2):
            ob = GG.NEW_BUILDERS[name](col, v, 0)
            x = -0.95 + (k % 5) * 0.47 + v * 0.2
            z = 0.55 - (k // 5) * 0.55
            bb = [ob.matrix_world @ __import__("mathutils").Vector(c) for c in ob.bound_box]
            h = -min(c.z for c in bb)
            ob.location = L.U(x, h, z)
    return shoot("12_goods", L.U(0, 1.55, 1.75), L.U(0, 0.0, -0.05), lens=40, clay=False)


def market():
    """Этап 3: пять типов прилавков в ряд (ширина 2.2) + реквизит."""
    import generate_market as M
    col = L.reset_collection("Preview")
    bm = L.bm_begin()
    L.bm_poly(bm, [L.U(-20, 0, -20), L.U(20, 0, -20), L.U(20, 0, 20), L.U(-20, 0, 20)], mat_index=0)
    g = L.new_object("Ground", bm, col, ["PaveLight"])
    for i, name in enumerate(M.TYPES):
        ob = M.build_stall(col, M.TYPES[name], 2.2, 0)
        ob.location = L.U((i - 2) * 2.5, 0, 0)
    for i, k in enumerate(("crate_stack", "sack_row", "basket_pair")):
        ob = M.build_prop(col, k, 0)
        ob.location = L.U(-3 + i * 3, 0, 3.2)
    if os.environ.get("CLOSE_ONLY"):
        return shoot("14_market_close", L.U(-2.2, 1.65, 1.9), L.U(-3.6, 0.95, -0.5), lens=30, clay=False)
    out = shoot("13_market_row", L.U(1.2, 2.3, 7.5), L.U(0, 1.1, -0.4), lens=28, clay=False)
    out += shoot("14_market_close", L.U(-2.2, 1.65, 1.9), L.U(-3.6, 0.95, -0.5), lens=30, clay=False)
    out += shoot("15_market_close2", L.U(3.0, 1.65, 1.9), L.U(4.4, 0.95, -0.5), lens=30, clay=False)
    return out


def stalls_v2():
    """Палатки v2: 15 видов (ширина 2.2, LOD0) в ряд — общие кадры по 3 и крупный план каждой.
    Кадры: Blender/Renders/stalls_v2/. Фильтр: STALLS=Sweets,Samsa (только эти крупные планы), GROUPS=0 — без общих."""
    import generate_stalls_v2 as S2
    col = L.reset_collection("Preview")
    bm = L.bm_begin()
    L.bm_poly(bm, [L.U(-60, 0, -20), L.U(60, 0, -20), L.U(60, 0, 20), L.U(-60, 0, 20)], mat_index=0)
    L.new_object("Ground", bm, col, ["PaveLight"])
    names = list(S2.TYPES_V2)
    step = 2.9
    x0 = -(len(names) - 1) * step / 2
    pos = {}
    for i, name in enumerate(names):
        ob = S2.build_stall_v2(col, name, 2.2, 0)
        pos[name] = x0 + i * step
        ob.location = L.U(pos[name], 0, 0)
    only = [n for n in os.environ.get("STALLS", "").split(",") if n]
    out = []
    if os.environ.get("GROUPS", "1") != "0" and not only:
        for g in range(0, len(names), 3):
            grp = names[g:g + 3]
            cx = sum(pos[n] for n in grp) / len(grp)
            tag = "_".join(n.lower() for n in grp)
            out += shoot(f"stalls_v2/g{g // 3 + 1}_{tag}", L.U(cx + 1.0, 2.4, 7.2), L.U(cx, 1.15, -0.4), lens=30, clay=False)
    for i, name in enumerate(names):
        if only and name not in only:
            continue
        x = pos[name]
        out += shoot(f"stalls_v2/{i + 1:02d}_{name.lower()}", L.U(x + 0.45, 1.65, 2.6), L.U(x, 1.05, -0.5), lens=26, clay=False)
    return out

def roster():
    """Этап 4: все персонажи в ряд."""
    import generate_characters as Ch
    col = L.reset_collection("Preview")
    studio(col, size=14)
    for i, (name, spec) in enumerate(Ch.ROSTER.items()):
        root, rig, body = Ch.build_character(col, spec)
        root.location = L.U((i - 5) * 0.9, 0, 0)
    return shoot("16_roster", L.U(0, 1.6, 7.8), L.U(0, 0.95, 0), lens=33, clay=False)


def anims():
    """Этап 4: лист анимаций — каждый клип (столбец) в 3 фазах (ряды), персонажи-копии героя."""
    import generate_anims as A
    import generate_characters as Ch
    col = L.reset_collection("Preview")
    studio(col, size=20)
    phases = (0.0, 0.33, 0.66)
    for ci, (name, gen, sec, loop) in enumerate(A.CLIPS):
        for pi, ph in enumerate(phases):
            root, rig, body = Ch.build_character(col, Ch.ROSTER["Hero"])
            act, n = A.build_clip(rig, name, gen, sec)
            # «замораживаем» позу кадра: читаем значения из F-кривых и убираем экшен
            fr = ph * n
            vals = {}
            for fc in act.fcurves if hasattr(act, "fcurves") else []:
                vals[(fc.data_path, fc.array_index)] = fc.evaluate(fr)
            if not vals:
                bpy.context.scene.frame_set(int(fr))
                for pb in rig.pose.bones:
                    vals[(f'pose.bones["{pb.name}"].rotation_euler', 0)] = None
            rig.animation_data.action = None
            for (path, idx), v in vals.items():
                if v is None:
                    continue
                bone = path.split('"')[1]
                attr = path.split(".")[-1]
                getattr(rig.pose.bones[bone], attr)[idx] = v
            root.location = L.U((4 - ci) * 1.25, 0, (pi - 1) * -2.4)   # клипы слева направо в порядке CLIPS
            root.rotation_euler = (0, 0, math.radians(-90))           # профиль к камере
    return shoot("17_anims", L.U(0, 5.5, 10.5), L.U(0, 0.6, -0.6), lens=27, clay=False)


if __name__ == "__main__":
    what = sys.argv[sys.argv.index("--") + 1] if "--" in sys.argv else "products"
    fresh()
    paths = globals()[what]()
    print("RENDERS", paths)
