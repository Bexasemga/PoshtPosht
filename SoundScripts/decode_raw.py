# Живые записи (mp3, ogg, zip) -> WAV 48 кГц float32 во временную папку: дальше с ними работает обычный Python без Blender.
#   blender -b --factory-startup -P SoundScripts/decode_raw.py -- <куда>
import os, sys, struct, zipfile, tempfile
import numpy as np
import aud

HERE = os.path.dirname(os.path.abspath(__file__))
RAW = os.path.join(HERE, '..', 'Assets', '_Project', 'Audio', '_Raw~')
OUT = sys.argv[sys.argv.index('--') + 1]
SR = 48000


def save(path, x):
    x = np.asarray(x, '<f4'); ch = x.shape[1]
    head = b'RIFF' + struct.pack('<I', 50 + x.nbytes) + b'WAVEfmt ' + struct.pack('<IHHIIHHH', 18, 3, ch, SR, SR * ch * 4, ch * 4, 32, 0) + b'data' + struct.pack('<I', x.nbytes)
    open(path, 'wb').write(head + x.tobytes())


def decode(src, dst):
    s = aud.Sound.file(src)
    if int(s.specs[0]) != SR: s = s.resample(SR, 3)
    x = np.asarray(s.data(), np.float32)
    save(dst, x.reshape(len(x), -1))


os.makedirs(OUT, exist_ok=True)
n = 0
for f in sorted(os.listdir(os.path.join(RAW, 'freesound'))):
    if f.endswith('.mp3'): decode(os.path.join(RAW, 'freesound', f), os.path.join(OUT, f[:-4] + '.wav')); n += 1
with tempfile.TemporaryDirectory() as tmp:                      # архивы — недоверенные данные: распаковываем только .ogg и только по имени файла
    for z, tag in (('RPGsounds_Kenney.zip', 'k_'), ('kenney_interfaceSounds.zip', 'ui_')):
        with zipfile.ZipFile(os.path.join(RAW, 'kenney', z)) as a:
            for i in a.infolist():
                name = os.path.basename(i.filename)
                if not name.endswith('.ogg') or name.startswith('.'): continue
                p = os.path.join(tmp, name)
                open(p, 'wb').write(a.read(i)); decode(p, os.path.join(OUT, tag + name[:-4] + '.wav')); n += 1
print('decoded', n, '->', OUT)
