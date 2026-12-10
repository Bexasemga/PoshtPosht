"""Склейка кадров в MP4 (у нас нет ffmpeg, а в Blender он встроен).
blender -b --factory-startup --python make_video.py -- <папка с f_###.png> <out.mp4> [fps]"""
import bpy, os, sys
args = sys.argv[sys.argv.index("--") + 1:]
src, out = os.path.abspath(args[0]), os.path.abspath(args[1])
fps = int(args[2]) if len(args) > 2 else 24
files = sorted(f for f in os.listdir(src) if f.endswith(".png"))
sc = bpy.context.scene
sc.sequence_editor_create()
seqs = sc.sequence_editor.strips if hasattr(sc.sequence_editor, "strips") else sc.sequence_editor.sequences
strip = seqs.new_image("frames", os.path.join(src, files[0]), 1, 1)
for f in files[1:]:
    strip.elements.append(f)
sc.frame_start, sc.frame_end = 1, len(files)
sc.render.fps = fps
img = bpy.data.images.load(os.path.join(src, files[0]))
sc.render.resolution_x, sc.render.resolution_y = img.size
sc.render.resolution_percentage = 100
if hasattr(sc.render.image_settings, "media_type"):
    sc.render.image_settings.media_type = "VIDEO"   # Blender 5: видео — отдельный тип вывода
sc.render.image_settings.file_format = "FFMPEG"
sc.render.ffmpeg.format = "MPEG4"
sc.render.ffmpeg.codec = "H264"
sc.render.ffmpeg.constant_rate_factor = "HIGH"
sc.render.filepath = out
bpy.ops.render.render(animation=True)
print("VIDEO", out, len(files))
