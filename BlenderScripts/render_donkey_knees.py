"""Раскадровка шага ишака (та же формула, что DonkeyAnimator.Leg): 4 фазы цикла сбоку.
blender -b --factory-startup --python render_donkey_knees.py"""
import sys, math, os
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import generate_transport as T
import posht_lib as L
import render_previews as RP

STRIDE, DUTY, LEG, KNEE = 0.9, 0.62, 0.78, 70.0


def smooth(x): return x * x * (3 - 2 * x)


def leg(phase, front):
    phase %= 1.0
    sweep = math.degrees(math.asin(min(STRIDE * DUTY / (2 * LEG), 0.9)))
    if phase < DUTY:
        u = phase / DUTY
        return -sweep + 2 * sweep * u, (0.0 if front else -6 * math.sin(u * math.pi))
    s = (phase - DUTY) / (1 - DUTY)
    lift = math.sin(s ** 0.8 * math.pi)
    return sweep - 2 * sweep * smooth(s), (KNEE * lift if front else -KNEE * 0.55 * lift)


RP.fresh()
col = L.reset_collection("Preview")
RP.studio(col, 14.0)
N = 4
for i in range(N):
    cyc = i / N + 0.1
    ob = T.build(col, "Donkey_Khurjun", 0)
    ob.name = f"D{i}"
    ob.location = L.U(-3.3 + i * 2.2, 0, 0)
    ob.rotation_euler = (0, 0, math.radians(90))
    pose = {}
    for side, off in (("BL", 0.0), ("FL", 0.25), ("BR", 0.5), ("FR", 0.75)):
        h, j = leg(cyc + off, side[0] == "F")
        pose["leg_" + side], pose["shin_" + side] = h, j
    for ch in ob.children_recursive:
        key = ch.name.split("_LOD")[0]
        if key in pose:
            ch.rotation_euler = (math.radians(pose[key]), 0, 0)
print("OUT", RP.shoot("transport/03_donkey_walk", L.U(0, 0.75, 8.5), L.U(0, 0.55, 0), lens=42, res=(1800, 620), clay=False))
