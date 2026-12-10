"""Раскадровка клипа людей: N фаз цикла одного персонажа сбоку, склеены в полосу.
blender -b --factory-startup --python render_gait.py -- Walk|Run [N]"""
import sys, os, math
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import bpy
import numpy as np
import generate_anims as A
import generate_characters as Ch
import posht_lib as L
import render_previews as RP

args = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
clip = args[0] if args else "Walk"
N = int(args[1]) if len(args) > 1 else 6
gen, sec = {c[0]: (c[1], c[2]) for c in A.CLIPS}[clip]
RP.fresh()
col = L.reset_collection("Preview")
RP.studio(col, 8.0)
root, rig, body = Ch.build_character(col, Ch.ROSTER["Hero"])
act, n = A.build_clip(rig, clip, gen, sec)
root.rotation_euler = (0, 0, math.radians(90))
paths = []
for i in range(N):
    bpy.context.scene.frame_set(int(round(i * n / N)))
    paths += RP.shoot(f"anims/_gait_{i}", L.U(0, 1.0, 3.6), L.U(0, 0.85, 0), lens=38, res=(420, 640), clay=False)
imgs = [bpy.data.images.load(p) for p in paths]
w, h = imgs[0].size
strip = np.concatenate([np.array(im.pixels[:]).reshape(h, w, 4) for im in imgs], axis=1)
out = bpy.data.images.new("strip", w * N, h, alpha=True)
out.pixels = strip.ravel().tolist()
dst = os.path.join(os.path.dirname(paths[0]), f"gait_{clip}.png")
out.filepath_raw = dst
out.file_format = "PNG"
out.save()
for p in paths:
    os.remove(p)
print("OUT", dst)
