"""Экспорт моделей в Unity. Blender -b -P export_assets.py

Пишет FBX в Assets/_Project/Art/Models/<Семейство>/ и палитру в Assets/_Project/Art/Materials/Palette/palette.json.
LOD-ы — объекты с суффиксами _LOD0/_LOD1/_LOD2 в одном FBX (Unity сам соберёт LODGroup).
Повторный запуск перезаписывает файлы (GUID в Unity сохраняется — .meta не трогаем).
"""
import json
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import bpy  # noqa: E402

import generate_cart as C  # noqa: E402
import generate_characters as Ch  # noqa: E402
import generate_chorsu as G  # noqa: E402
import generate_hall as H  # noqa: E402
import generate_interior2 as I2  # noqa: E402
import generate_hall_variants as HV  # noqa: E402
import generate_gallery_variants as GV  # noqa: E402
import generate_basement as BS  # noqa: E402
import generate_market as M  # noqa: E402
import generate_products as P  # noqa: E402
import generate_stalls as S  # noqa: E402
import posht_lib as L  # noqa: E402

OUT = L.UNITY_MODELS
written = []


def fresh_col(name):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    return L.reset_collection(name)


def export(objs, rel):
    path = os.path.join(OUT, rel)
    L.export_fbx(objs, path)
    written.append(rel)


def join(objs, name):
    """Слить меши в один (статика прилавка: меньше draw calls)."""
    meshes = [o for o in objs if o.type == "MESH"]
    for o in meshes:
        o.data = o.data.copy()  # общие меши товаров — делаем уникальными перед слиянием
    with bpy.context.temp_override(active_object=meshes[0], object=meshes[0], selected_objects=meshes,
                                   selected_editable_objects=meshes):
        bpy.ops.object.join()
    ob = meshes[0]
    ob.name = name
    ob.data.name = name
    return ob


def products():
    for name, fn in P.BUILDERS.items():
        for v in range(2):
            col = fresh_col("Products")
            objs = [fn(col, v, lod) for lod in range(3)]
            for o, lod in zip(objs, range(3)):
                o.name = f"SM_{name}_V{v}_LOD{lod}"
            export(objs, f"Products/SM_{name}_V{v}.fbx")


def cart():
    import generate_arch as AR
    rules = C.tex_rules()
    for build, rel in ((lambda c: C.build_body(c, 0), "Cart/SM_Cart_Body.fbx"), (lambda c: C.build_wheel(c, 0), "Cart/SM_Cart_Wheel.fbx"),
                       (C.build_upgrade_rails, "Cart/SM_Cart_Up_Rails.fbx")):
        col = fresh_col("Cart")
        ob = build(col)
        print("CART", rel, "текстурных граней:", AR.texture_in_place(ob, rules), [m.name for m in ob.data.materials])
        export([ob], rel)


def bake_wood():
    """Этап 7, транспорт: перезапечь T_TEX_Wood_* (слой 4 — мешковина; 0..3 прежние). До cart и transport!"""
    import posht_tex as T
    T.bake_group("Wood")


def transport():
    """Арбы, ишак (с хурджином) и лошадь под седлом: дерево, мешки, шерсть, кожа, попоны -> Wood (LOD0). Машины и мото не трогаем (rig.json не переписываем)."""
    import generate_transport as GT
    GT.export_all(["DonkeyCart_Melons", "DonkeyCart_Sacks", "HorseCart_Hay", "Donkey_Khurjun", "Horse_Saddled",
                   "Car_Hatch", "Car_Sedan", "Car_Van"])


def stalls():
    col = fresh_col("Stalls")
    root = S.build_stall(col, S.StallStyle(seed=3), name="Stall_Fruit_A")
    bpy.context.view_layer.update()
    children = [o for o in col.objects if o.parent == root]
    for o in children:  # снять родителя, сохранив мировые трансформации
        mw = o.matrix_world.copy()
        o.parent = None
        o.matrix_world = mw
    body = [o for o in children if o.name == "SM_Stall_Fruit_A"][0]
    sign = [o for o in children if o.name.endswith("PriceBoard")][0]
    goods = [o for o in children if o not in (body, sign)]
    g = join(goods, "SM_Stall_Fruit_A_Goods")
    export([body, sign, g], "Stalls/SM_Stall_Fruit_A.fbx")


def characters():
    """Этап 4: весь ростер (SK_<Name>.fbx — скелет + меш; в Unity Humanoid). POSHT_ONLY=Имя,Имя — только эти."""
    only = [n for n in os.environ.get("POSHT_ONLY", "").split(",") if n]
    for name, spec in Ch.ROSTER.items():
        if only and name not in only:
            continue
        col = fresh_col("Characters")
        root, rig, bodies = Ch.build_character(col, spec, lods=(0.6, 0.34))   # LODGroup Unity создаст сам по именам _LOD0.._LOD2
        rig.parent = None
        export([rig] + bodies, f"Characters/SK_{name}.fbx")


def cast():
    """Праздничный состав (танцовщицы, жених, невеста) — отдельно от прохожих: SK_<Имя>.fbx."""
    for name, spec in Ch.CAST.items():
        col = fresh_col("Characters")
        root, rig, bodies = Ch.build_character(col, spec, lods=(0.6, 0.34))
        rig.parent = None
        export([rig] + bodies, f"Characters/SK_{name}.fbx")


def anims():
    """Этап 4: 9 базовых клипов на скелете героя -> Characters/Anims/A_<Clip>.fbx."""
    import generate_anims as A
    for name, gen, sec, loop in A.CLIPS:
        col = fresh_col("Anims")
        rel = f"Characters/Anims/A_{name}.fbx"
        A.export_clip(col, name, gen, sec, os.path.join(OUT, rel))
        written.append(rel)


def axis_test():
    """Стрелка: остриё в Unity +Z, красная метка на Unity +X, синяя «шапка» вверху (+Y)."""
    col = fresh_col("AxisTest")
    bm = L.bm_begin()
    L.bm_box(bm, L.U(0, 0.05, 0.3), (0.1, 0.6, 0.1), 0)
    L.bm_cyl(bm, L.U(0, 0.05, 0.6), L.U(0, 0.05, 0.9), 0.12, 4, mat_index=0, radius1=0.0)
    L.bm_box(bm, L.U(0.5, 0.05, 0), (0.2, 0.1, 0.1), 1)
    L.bm_box(bm, L.U(0, 0.5, 0), (0.1, 0.1, 0.1), 2)
    ob = L.new_object("SM_AxisTest", bm, col, ["Gold", "ClothRed", "ClothBlue"])
    export([ob], "_Test/SM_AxisTest.fbx")


def palette_json():
    path = os.path.join(L.ROOT, "Assets", "_Project", "Art", "Materials", "Palette", "palette.json")
    os.makedirs(os.path.dirname(path), exist_ok=True)
    w, h = L.atlas_size()
    data = {"atlas": {"key": L.ATLAS_KEY, "cell": L.ATLAS_CELL, "cols": L.ATLAS_COLS, "width": w, "height": h},
            "colors": [{"key": k, "hex": v[0], "roughness": v[1], "metallic": v[2], "emission": v[3]}
                       for k, v in L.PALETTE.items()]}
    with open(path, "w") as f:
        json.dump(data, f, indent=1, ensure_ascii=False)
    written.append(os.path.relpath(path, OUT))


def dome():
    """Купол с порталами (LOD0: ганч и резное дерево Arch на порталах); отдельный шаг, до chorsu."""
    col = fresh_col("Chorsu")
    export([G.build_dome(col, lod) for lod in range(3)], "Environment/SM_ChorsuDome.fbx")


def chorsu():
    """Этап 2: купол, метро, модули фасадов, крышный хлам, деревья (Environment/...)."""
    col = fresh_col("Chorsu")
    export([G.build_gallery(col, lod) for lod in range(2)], "Environment/SM_ChorsuGallery.fbx")
    col = fresh_col("Chorsu")
    lod0 = join([G.build_metro(col, 0), G.build_metro_text(col)], "SM_Metro_Pavilion_LOD0")
    export([lod0, G.build_metro(col, 1)], "Environment/SM_Metro_Pavilion.fbx")
    for kind in ("chinar", "poplar"):
        col = fresh_col("Chorsu")
        export([G.build_tree(col, kind, lod) for lod in range(3)], f"Environment/Trees/SM_Tree_{kind}.fbx")


def facades():
    """Модули фасадов и крышный хлам (отдельно от chorsu: маркизы/бельё LOD0 теперь с текстурой Arch/Cloth)."""
    for kind in ("window_a", "window_b", "balcony", "shop_a", "shop_b", "roof"):
        col = fresh_col("Chorsu")
        export([G.build_facade(col, kind, lod) for lod in range(2)], f"Environment/Facades/SM_Facade_{kind}.fbx")
    col = fresh_col("Chorsu")
    export([G.build_roof_props(col, 0)], "Environment/Facades/SM_Roof_Props.fbx")


def hall():
    """Этап 2б (2026-12-18): интерьер Чорсу — пол/павильон, прилавки зала и лавки галереи."""
    col = fresh_col("Chorsu")
    export([H.build_hall(col, lod) for lod in range(2)], "Environment/SM_ChorsuHall.fbx")
    for name, fn, w in (("HallCounter", H.build_hall_counter, 3.0), ("GalleryCounter", H.build_gallery_counter, 2.2)):
        col = fresh_col("Chorsu")
        export([fn(col, w, lod) for lod in range(2)], f"Stalls/SM_{name}_W{int(w * 10)}.fbx")
    for kind in GV.TYPES:                                       # 21.12: 7 типов лавок галереи
        col = fresh_col("Chorsu")
        export([GV.build_gallery_counter(col, kind, lod) for lod in range(2)], f"Stalls/SM_GalleryCounter_{kind}_W22.fbx")


def interior2():
    """20.12: служебные ворота под галереей (4 шт.) и малые купола-башенки (7 шт.)."""
    col = fresh_col("Chorsu")
    export([I2.build_service_gate(col, lod) for lod in range(2)], "Environment/SM_ChorsuServiceGate.fbx")
    col = fresh_col("Chorsu")
    export([I2.build_turret(col, lod) for lod in range(3)], "Environment/SM_ChorsuTurret.fbx")
    for kind in HV.TYPES:                                       # 16 типов столов зала с товаром
        col = fresh_col("Chorsu")
        export([HV.build_counter(col, kind, lod) for lod in range(2)], f"Stalls/SM_HallCounter_{kind}_W30.fbx")


def basement():
    """20.12: подвал под залом (спуски, кольцевой коридор, кладовые) — один меш, коллайдер в Unity."""
    col = fresh_col("Chorsu")
    export([BS.build_basement(col, 0)], "Environment/SM_ChorsuBasement.fbx")


def market():
    """Этап 3: прилавки 6 типов × ширина 2.2/3.0 (LOD0–2) и реквизит."""
    for tname, t in M.TYPES.items():
        for W in (2.2, 3.0):
            col = fresh_col("Market")
            objs = [M.build_stall(col, t, W, lod) for lod in range(3)]
            export(objs, f"Stalls/SM_Stall_{tname}_W{int(round(W * 10))}.fbx")
    for kind in ("crate_stack", "sack_row", "basket_pair"):
        col = fresh_col("Market")
        export([M.build_prop(col, kind, lod) for lod in range(2)], f"Stalls/SM_Prop_{kind}.fbx")
    # палатки v2: 15 типов × ширина 2.2/3.0 (LOD0–2)
    import generate_stalls_v2 as S2
    tris = []
    for tname in S2.TYPES_V2:
        for W in (2.2, 3.0):
            col = fresh_col("Market")
            if os.environ.get("POSHT_ONLY") and tname not in os.environ["POSHT_ONLY"].split(","):
                continue
            objs = [S2.build_stall_v2(col, tname, W, lod) for lod in range(3)]
            tris.append((objs[0].name[:-5], [sum(len(p.vertices) - 2 for p in o.data.polygons) for o in objs]))
            export(objs, f"Stalls/SM_Stall_{tname}_W{int(round(W * 10))}.fbx")
    for n, t in tris:
        print("TRIS_V2", n, *t)


def bake_cloth():
    """Этап 6, люди: перезапечь T_TEX_Cloth_* (слои 8..15 — одежда; 0..7 прежние). До characters!"""
    import posht_tex as T
    T.bake_group("Cloth")


def bake_cloth2():
    """29.12: сюзане, ковры, килим, курак (группа Cloth2). До market/places!"""
    import posht_tex as T
    T.bake_group("Cloth2")


def bake_arch():
    """Этап 6, здания: запечь T_TEX_Arch_{A,N,M}.png (плитка, мрамор, майолика, ганч, резное дерево). До chorsu/hall/market!"""
    import posht_tex as T
    T.bake_group("Arch")


def probe():
    """Этап 6, проба текстур: запечь T_TEX_* и перезаписать дыни, ящики, палатку «Сюзане» (после market!)."""
    import generate_probe as PR
    PR.bake_all()
    PR.export_probe(export)


if __name__ == "__main__":
    steps = (palette_json, axis_test, bake_arch, bake_cloth, bake_cloth2, bake_wood, products, cart, stalls, characters, anims, transport, dome, chorsu, facades, hall, interior2, basement, market, probe)
    only = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []  # напр.: -- palette_json chorsu
    if "cast" in only:                                                          # только по имени: в общий прогон не входит
        cast()
    for step in steps:
        if not only or step.__name__ in only:
            step()
    print("EXPORTED", len(written))
    for w in written:
        print("  ", w)
