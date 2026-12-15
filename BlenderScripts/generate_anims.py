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


def curve(keys, t):
    """Плавная кривая по ключам [(фаза, значение)], фаза 0..1 (зациклена, последний ключ = первому)."""
    t %= 1.0
    for (t0, v0), (t1, v1) in zip(keys, keys[1:]):
        if t0 <= t <= t1:
            u = 0.0 if t1 == t0 else (t - t0) / (t1 - t0)
            u = u * u * (3 - 2 * u)
            return v0 + (v1 - v0) * u
    return keys[-1][1]


# Кривые шага по клиническим графикам походки (фаза 0 — удар пяткой этой ноги, опора ~60% цикла):
# бедро (+ — вперёд), колено (сгиб, градусы), стопа в мире (+ — носок вверх).
WALK = {
    "hip": [(0, 25), (0.15, 22), (0.5, -6), (0.6, -10), (0.75, 14), (0.87, 28), (1, 25)],
    # пружина под весом ~15% → почти прямое в середине опоры → сгиб на отталкивании → ~60° в махе → прямое к удару
    "knee": [(0, 4), (0.15, 18), (0.4, 5), (0.6, 38), (0.73, 62), (0.87, 30), (0.97, 4), (1, 4)],
    # пятка → стопа плашмя → перекат → отталкивание носком → носок поднят в махе (не цепляет землю)
    "foot": [(0, 15), (0.08, 0), (0.42, 0), (0.52, -10), (0.62, -35), (0.72, -12), (0.88, 6), (1, 15)],
}
# Бег: опора ~35%, затем полёт; колено в махе складывается сильнее.
RUN = {
    "hip": [(0, 30), (0.35, -16), (0.55, 10), (0.8, 46), (1, 30)],
    "knee": [(0, 18), (0.12, 38), (0.33, 22), (0.6, 105), (0.85, 42), (1, 18)],
    "foot": [(0, 6), (0.1, 0), (0.28, -10), (0.38, -32), (0.6, -12), (0.85, 10), (1, 6)],
}


def legs_cycle(t, stride=1.0, knee=1.0, bob=0.025, lift=1.0, gait=None, run=False):
    """Фаза t∈[0,1): удар левой пяткой при t=0, правой при t=0.5. stride/knee — масштаб размаха бедра и сгиба
    колена относительно нормы (1.0). Таз: ниже всего в двойной опоре, выше всего в середине опоры
    (у бега наоборот — выше всего в полёте); поворот вслед за ногой и наклон на сторону маховой ноги."""
    g = gait or (RUN if run else WALK)
    out = {}
    for P, ph in (("Left", 0.0), ("Right", 0.5)):
        tt = (t - ph) % 1.0
        hip = curve(g["hip"], tt) * stride
        kn = curve(g["knee"], tt) * knee * (lift if tt > (0.35 if run else 0.6) else 1.0)
        foot_w = curve(g["foot"], tt)
        out[P + "UpLeg"] = (hip, 0.0, 0.0)
        out[P + "Leg"] = (-kn, 0.0, 0.0)
        out[P + "Foot"] = (foot_w - hip + kn, 0.0, 0.0)      # стопа в мире = бедро − колено + голеностоп
        out[P + "ToeBase"] = (max(0.0, -foot_w - 8) * 0.8 if tt < 0.65 else 0.0, 0.0, 0.0)  # носок гнётся при отталкивании
    c4 = math.cos(4 * math.pi * t)
    h = (-bob * (c4 + 1) / 2) if not run else (-bob * (1 - c4) / 2)
    out["Hips"] = {"rot": (0.0, 5 * math.sin(2 * math.pi * t + math.pi / 2), 3 * math.sin(2 * math.pi * t)),
                   "loc": (0.0, h, 0.0)}
    return out


def arms_swing(t, amp, elbow, inv=True):
    """Руки — в противофазе ногам: левая рука впереди, когда впереди правая нога (t=0.5)."""
    out = {}
    for P, ph in (("Left", 0.5), ("Right", 0.0)):
        s = math.cos(2 * math.pi * (t - ph))                     # +1 — рука впереди
        lag = math.cos(2 * math.pi * (t - ph) - 0.5)             # кисть отстаёт от плеча
        out[P + "Arm"] = (amp * s - amp * 0.15, 0.0, (5 if P == "Left" else -5))
        out[P + "ForeArm"] = (elbow + amp * 0.45 * max(0.0, lag), 0.0, 0.0)
        out[P + "Hand"] = (-4 * lag, 0.0, 0.0)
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
    for f in range(0, n + 1, 1):
        t = f / n
        # плечи поворачиваются навстречу тазу, голова держит взгляд прямо
        yield f, _merge(legs_cycle(t), arms_swing(t, 20, 14),
                        {"Spine": (3, -3 * math.cos(2 * math.pi * t), 0), "Spine1": (1, -4 * math.cos(2 * math.pi * t), 0),
                         "Head": (-2, 2 * math.cos(2 * math.pi * t), 0)})


def clip_run(n):
    for f in range(0, n + 1, 2):
        t = f / n
        yield f, _merge(legs_cycle(t, bob=0.045, run=True), arms_swing(t, 34, 78),
                        {"Spine": (10, -6 * math.cos(2 * math.pi * t), 0), "Spine1": (2, -6 * math.cos(2 * math.pi * t), 0),
                         "Head": (-8, 3 * math.cos(2 * math.pi * t), 0)})


def clip_push(n):
    for f in range(0, n + 1, 3):
        t = f / n
        yield f, _merge(legs_cycle(t, 0.8, 0.95, 0.018),
                        {"Spine": (14, 0, 0), "Spine1": (6, 0, 0), "Head": (-16, 0, 0),
                         "LeftArm": (52 + 2 * math.sin(2 * math.pi * t), 0, 6), "RightArm": (52 - 2 * math.sin(2 * math.pi * t), 0, -6),
                         "LeftForeArm": (28, 0, 0), "RightForeArm": (28, 0, 0),
                         "LeftHand": (-25, 0, 0), "RightHand": (-25, 0, 0)})


def clip_carry(n):
    for f in range(0, n + 1, 3):
        t = f / n
        yield f, _merge(legs_cycle(t, 0.8, 0.9, 0.022),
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


def clip_sweep(n):
    # дворник метёт: корпус наклонён, плечи поворачиваются из стороны в сторону, руки ведут метлу (правая — ниже)
    for f in range(0, n + 1, 2):
        t = f / n
        sw = math.sin(2 * math.pi * t)
        yield f, _merge({"Spine": (18, 0, 0), "Spine1": (8, 20 * sw, 3 * sw), "Neck": (0, -8 * sw, 0), "Head": (-6, -6 * sw, 0),
                         "RightArm": (30 + 8 * sw, 0, -14 - 12 * sw), "RightForeArm": (25, 0, 0), "RightHand": (10, 0, 0),
                         "LeftArm": (48 + 6 * sw, 0, 22 - 10 * sw), "LeftForeArm": (40, 0, 0),
                         "LeftUpLeg": (12, 0, 0), "RightUpLeg": (16, 0, 0), "LeftLeg": (-18, 0, 0), "RightLeg": (-22, 0, 0),
                         "LeftFoot": (6, 0, 0), "RightFoot": (6, 0, 0),
                         "Hips": {"rot": (0, 6 * sw, 0), "loc": (0, -0.03, 0)}})


def clip_pour(n):
    # выплёскивает воду из ведра: ведро у ноги -> замах назад -> бросок вперёд-вверх -> пауза -> обратно
    keys = [(0.0, 0.0, 0.0), (0.3, -1.0, 0.0), (0.5, 0.0, 1.0), (0.7, 0.0, 1.0), (1.0, 0.0, 0.0)]
    for t, back, fwd in keys:
        arm = 8 - 35 * (-back) + 70 * fwd
        yield int(t * n), _merge({"Spine": (-6 * (-back) + 22 * fwd, 0, 0), "Spine1": (6 * fwd, 0, 0), "Head": (-10 * fwd, 0, 0),
                                  "RightArm": (arm, 0, -10), "RightForeArm": (12 - 6 * fwd, 0, 0), "RightHand": (-25 * fwd, 0, 0),
                                  "LeftArm": (arm * 0.85, 0, 10), "LeftForeArm": (18, 0, 0), "LeftHand": (-25 * fwd, 0, 0),
                                  "LeftUpLeg": (10 * fwd, 0, 0), "LeftLeg": (-14 * fwd, 0, 0),
                                  "Hips": {"rot": (0, 0, 0), "loc": (0, -0.03 * fwd, 0)}})


def clip_arrange(n):
    # продавец раскладывает товар на прилавке: наклон, руки по очереди тянутся вперёд и «ставят» плод
    for f in range(0, n + 1, 2):
        t = f / n
        a = math.sin(2 * math.pi * t)
        b = math.sin(2 * math.pi * t + math.pi)
        yield f, _merge({"Spine": (16, 0, 0), "Spine1": (10, 8 * math.sin(math.pi * 2 * t * 0.5), 0), "Head": (6, 0, 0),
                         "RightArm": (52 + 16 * a, 0, -10), "RightForeArm": (38 - 22 * a, 0, 0), "RightHand": (-12 * a, 0, 0),
                         "LeftArm": (52 + 16 * b, 0, 10), "LeftForeArm": (38 - 22 * b, 0, 0), "LeftHand": (-12 * b, 0, 0),
                         "Hips": {"rot": (0, 0, 0), "loc": (0, -0.01, 0)}})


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
    ("Sweep", clip_sweep, 1.6, True),
    ("Pour", clip_pour, 2.2, True),
    ("Arrange", clip_arrange, 2.4, True),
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
