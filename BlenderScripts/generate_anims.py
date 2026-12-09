"""Базовые анимации персонажей (бриф, раздел 7) — ключи на общем скелете (generate_characters).
Blender -b -P generate_anims.py  (строит Blender/Anims.blend; экспорт — export_assets.py -> Characters/Anims/A_*.fbx)

Оси костей (проверено рендером позы): +X у UpLeg/Arm — мах вперёд; Leg — сгиб колена минусом; ForeArm — сгиб локтя
плюсом; Spine/Spine1 +X — наклон вперёд; Head/Spine Y — поворот. Анимации «на месте» (без root motion):
скорость задаёт геймплей (Walk ≈ 1.4 м/с, Run ≈ 3.6 м/с — шаг подобран под эти скорости).
Импорт в Unity — Humanoid, поэтому клипы подходят всем персонажам ростера (ретаргет по аватару).
"""
import math
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import bpy  # noqa: E402

import generate_characters as Ch  # noqa: E402
import posht_lib as L  # noqa: E402

FPS = 30


def _key(rig, frame, pose):
    """pose: {bone: (x, y, z) градусы} или {bone: {'rot': (..), 'loc': (..)}}."""
    for bone, v in pose.items():
        pb = rig.pose.bones[bone]
        pb.rotation_mode = "XYZ"
        rot = v if isinstance(v, tuple) else v.get("rot", (0, 0, 0))
        pb.rotation_euler = [math.radians(a) for a in rot]
        pb.keyframe_insert("rotation_euler", frame=frame)
        if isinstance(v, dict) and "loc" in v:
            pb.location = v["loc"]
            pb.keyframe_insert("location", frame=frame)


ALL = ["Hips", "Spine", "Spine1", "Neck", "Head"] + [p + b for p in ("Left", "Right") for b in
                                                     ("Shoulder", "Arm", "ForeArm", "Hand", "UpLeg", "Leg", "Foot", "ToeBase")]


def _rest():
    return {b: (0.0, 0.0, 0.0) for b in ALL}


def _merge(*ds):
    out = _rest()
    for d in ds:
        out.update(d)
    return out


def legs_cycle(t, stride, knee, bob=0.02, lift=1.0):
    """Фаза t∈[0,1): левая нога впереди при t=0. Возвращает позу ног + покачивание таза."""
    a = math.sin(2 * math.pi * t)
    out = {}
    for P, ph in (("Left", 0.0), ("Right", 0.5)):
        s = math.sin(2 * math.pi * (t + ph) + math.pi / 2)        # +1 — нога впереди
        sw = max(0.0, math.sin(2 * math.pi * (t + ph)))          # фаза переноса (нога в воздухе)
        out[P + "UpLeg"] = (stride * s + knee * 0.35 * sw * lift, 0.0, 0.0)
        out[P + "Leg"] = (-knee * (0.15 + sw * lift), 0.0, 0.0)
        out[P + "Foot"] = (-8 * s * (1 - sw), 0.0, 0.0)
    out["Hips"] = {"rot": (0.0, 4 * a, 0.0), "loc": (0.0, -bob * abs(math.cos(2 * math.pi * t)), 0.0)}
    return out


def arms_swing(t, amp, elbow, inv=True):
    out = {}
    for P, ph in (("Left", 0.5), ("Right", 0.0)):  # рука противоположна ноге
        s = math.sin(2 * math.pi * (t + ph) + math.pi / 2)
        out[P + "Arm"] = (amp * s, 0.0, (4 if P == "Left" else -4))
        out[P + "ForeArm"] = (elbow + amp * 0.3 * max(0.0, s), 0.0, 0.0)
    return out


# ===================================================================== клипы
def clip_idle(n):
    for f in range(0, n + 1, 5):
        t = f / n
        b = math.sin(2 * math.pi * t)
        yield f, _merge({"Spine1": (1.5 * b, 0, 0), "Head": (-1.5 * b, 3 * math.sin(2 * math.pi * t * 0.5 + 0.3), 0),
                         "LeftArm": (2 * b, 0, 5), "RightArm": (2 * b, 0, -5),
                         "LeftForeArm": (8, 0, 0), "RightForeArm": (8, 0, 0),
                         "Hips": {"rot": (0, 0, 0), "loc": (0, -0.004 * (1 + b), 0)}})


def clip_walk(n):
    for f in range(0, n + 1, 3):
        t = f / n
        yield f, _merge(legs_cycle(t, 24, 40, 0.025), arms_swing(t, 18, 12),
                        {"Spine": (4, -4 * math.sin(2 * math.pi * t), 0), "Head": (-3, 2 * math.sin(2 * math.pi * t), 0)})


def clip_run(n):
    for f in range(0, n + 1, 2):
        t = f / n
        yield f, _merge(legs_cycle(t, 38, 75, 0.05, 1.2), arms_swing(t, 38, 70),
                        {"Spine": (12, -7 * math.sin(2 * math.pi * t), 0), "Head": (-10, 0, 0)})


def clip_push(n):
    for f in range(0, n + 1, 3):
        t = f / n
        yield f, _merge(legs_cycle(t, 20, 38, 0.02),
                        {"Spine": (14, 0, 0), "Spine1": (6, 0, 0), "Head": (-16, 0, 0),
                         "LeftArm": (52 + 2 * math.sin(2 * math.pi * t), 0, 6), "RightArm": (52 - 2 * math.sin(2 * math.pi * t), 0, -6),
                         "LeftForeArm": (28, 0, 0), "RightForeArm": (28, 0, 0),
                         "LeftHand": (-25, 0, 0), "RightHand": (-25, 0, 0)})


def clip_carry(n):
    for f in range(0, n + 1, 3):
        t = f / n
        yield f, _merge(legs_cycle(t, 20, 36, 0.025),
                        {"Spine": (-4, 0, 0), "Head": (2, 0, 0),
                         "LeftArm": (48, 0, 14), "RightArm": (48, 0, -14),
                         "LeftForeArm": (62, 0, -6), "RightForeArm": (62, 0, 6),
                         "LeftHand": (0, 0, -20), "RightHand": (0, 0, 20)})


def clip_look(n):
    keys = [(0.0, 0), (0.2, 45), (0.45, 45), (0.65, -45), (0.85, -45), (1.0, 0)]
    for t, yaw in keys:
        yield int(t * n), _merge({"Head": (-4, yaw * 0.7, 0), "Neck": (0, yaw * 0.2, 0), "Spine1": (0, yaw * 0.15, 0),
                                  "LeftForeArm": (8, 0, 0), "RightForeArm": (8, 0, 0)})


def clip_talk(n):
    for f in range(0, n + 1, 4):
        t = f / n
        g = math.sin(2 * math.pi * t * 2)
        yield f, _merge({"RightArm": (30 + 12 * g, 0, -12), "RightForeArm": (70 + 20 * g, 0, 0), "RightHand": (-20 * g, 0, 0),
                         "LeftArm": (10 + 6 * math.sin(2 * math.pi * t + 1), 0, 8), "LeftForeArm": (35, 0, 0),
                         "Head": (6 * math.sin(2 * math.pi * t * 3), 8 * math.sin(2 * math.pi * t), 0),
                         "Spine1": (2 * g, 4 * math.sin(2 * math.pi * t), 0)})


def clip_pickup(n):
    keys = [(0.0, 0.0), (0.35, 1.0), (0.55, 1.0), (1.0, 0.0)]
    for t, k in keys:
        arm_up = 0.0 if t < 0.55 else 1.0 - k
        yield int(t * n), _merge({"Spine": (45 * k, 0, 0), "Spine1": (20 * k, 0, 0), "Head": (-20 * k, 0, 0),
                                  "LeftUpLeg": (35 * k, 0, 0), "RightUpLeg": (35 * k, 0, 0),
                                  "LeftLeg": (-60 * k, 0, 0), "RightLeg": (-60 * k, 0, 0),
                                  "LeftFoot": (25 * k, 0, 0), "RightFoot": (25 * k, 0, 0),
                                  "LeftArm": (40 * k + 20 * arm_up, 0, 6), "RightArm": (40 * k + 20 * arm_up, 0, -6),
                                  "LeftForeArm": (15 + 40 * arm_up, 0, 0), "RightForeArm": (15 + 40 * arm_up, 0, 0),
                                  "Hips": {"rot": (0, 0, 0), "loc": (0, -0.22 * k, 0)}})


def clip_sell(n):
    # продавец протягивает товар двумя руками, кивает, возвращает руки
    keys = [(0.0, 0.0), (0.3, 1.0), (0.55, 1.0), (0.8, 0.2), (1.0, 0.0)]
    for t, k in keys:
        yield int(t * n), _merge({"Spine": (8 * k, 0, 0), "Head": (-8 + 10 * k, 0, 0),
                                  "LeftArm": (15 + 50 * k, 0, 8), "RightArm": (15 + 50 * k, 0, -8),
                                  "LeftForeArm": (55 - 25 * k, 0, 0), "RightForeArm": (55 - 25 * k, 0, 0),
                                  "LeftHand": (-30 * k, 0, 0), "RightHand": (-30 * k, 0, 0)})


# (имя, генератор, длительность с, зациклен)
CLIPS = [
    ("Idle", clip_idle, 2.0, True),
    ("Walk", clip_walk, 1.0, True),
    ("Run", clip_run, 0.66, True),
    ("PushCart", clip_push, 1.1, True),
    ("LookAround", clip_look, 3.0, True),
    ("Talk", clip_talk, 2.0, True),
    ("PickUp", clip_pickup, 1.4, False),
    ("Sell", clip_sell, 2.0, True),
    ("CarryBox", clip_carry, 1.0, True),
]


def build_clip(rig, name, gen, seconds):
    n = int(round(seconds * FPS))
    rig.animation_data_create()
    act = bpy.data.actions.new(f"A_{name}")
    rig.animation_data.action = act
    for frame, pose in gen(n):
        _key(rig, frame, pose)
    # плавные циклы: ключ в последнем кадре = первому
    first = dict(gen(n)).get(0)
    if first is not None:
        _key(rig, n, first)
    scn = bpy.context.scene
    scn.render.fps = FPS
    scn.frame_start, scn.frame_end = 0, n
    return act, n


def export_clip(col, name, gen, seconds, path):
    """Скелет героя + клип -> FBX (меш тоже кладём: Unity строит Humanoid-аватар по нему без сюрпризов)."""
    root, rig, body = Ch.build_character(col, Ch.ROSTER["Hero"])
    rig.parent = None
    build_clip(rig, name, gen, seconds)
    L.palettize([body])
    os.makedirs(os.path.dirname(path), exist_ok=True)
    bpy.ops.object.select_all(action="DESELECT")
    rig.select_set(True)
    body.select_set(True)
    bpy.context.view_layer.objects.active = rig
    bpy.ops.export_scene.fbx(
        filepath=path, use_selection=True, apply_unit_scale=True, apply_scale_options="FBX_SCALE_UNITS",
        axis_forward="-Z", axis_up="Y", bake_space_transform=True, object_types={"MESH", "ARMATURE"},
        use_mesh_modifiers=True, mesh_smooth_type="FACE", add_leaf_bones=False,
        bake_anim=True, bake_anim_use_all_bones=True, bake_anim_use_nla_strips=False, bake_anim_use_all_actions=False,
        bake_anim_force_startend_keying=True, bake_anim_step=1.0, bake_anim_simplify_factor=0.0, path_mode="STRIP")


if __name__ == "__main__":
    bpy.ops.wm.read_factory_settings(use_empty=True)
    col = L.reset_collection("Anims")
    root, rig, body = Ch.build_character(col, Ch.ROSTER["Hero"])
    for name, gen, sec, loop in CLIPS:
        act, n = build_clip(rig, name, gen, sec)
        act.use_fake_user = True
        print(name, n, "frames")
    L.save_blend("Anims")
