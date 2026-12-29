# Раскладка готовых звуков в игру: <банк>/*.wav → Resources/Audio/<группа>/. Длинное и речь — в OGG, короткие удары остаются WAV.
#   blender -b --factory-startup -P SoundScripts/install.py -- <банк>
# Рядом пишется index.txt («группа/имя вариантов») — по нему игра знает, что есть. Лишние файлы групп удаляются вместе с .meta.
import aud, os, sys
here = os.path.dirname(os.path.abspath(__file__)); sys.path.insert(0, here); sys.dont_write_bytecode = True
import importlib
from reg import REG
for g in ('foley', 'wheels', 'craft', 'nature', 'crowd', 'city', 'ui'): importlib.import_module('cues_' + g)
bank = sys.argv[sys.argv.index('--') + 1]; root = os.path.normpath(os.path.join(here, '..', 'Assets', '_Project', 'Resources', 'Audio')); keep, count, ogg, fresh = set(), {}, 0, 0
for f in sorted(os.listdir(bank)):
    if not f.endswith('.wav'): continue
    name = f[:-4].rsplit('_', 1)[0]; group = REG[name][4] if name in REG else 'music'; d = os.path.join(root, group); os.makedirs(d, exist_ok=True); p = os.path.join(bank, f)
    s = aud.Sound(p); ch = s.specs[1]; dur = os.path.getsize(p) / (96000 * ch); long = dur > 1.2 or f.startswith(('v_', 'babble')); out = os.path.join(d, f[:-4] + ('.ogg' if long else '.wav'))
    ogg += long
    if os.path.exists(out) and os.path.getmtime(out) > os.path.getmtime(p): pass                                          # не менялся: OGG при каждой упаковке выходит с другими байтами, а git хранит каждую версию
    elif long: fresh += 1; s.write(out, 48000, ch, aud.FORMAT_S16, aud.CONTAINER_OGG, aud.CODEC_VORBIS, 160000 if ch == 1 else 256000, 4096)
    else: fresh += 1; open(out, 'wb').write(open(p, 'rb').read())
    keep.add(out); k = f'{group}/{name}'; count[k] = count.get(k, 0) + 1
gone = [os.path.join(b, f) for g in {k.split('/')[0] for k in count} for b, _, fs in os.walk(os.path.join(root, g)) for f in fs if not f.endswith('.meta') and os.path.join(b, f) not in keep]
for p in gone:
    os.remove(p)
    if os.path.exists(p + '.meta'): os.remove(p + '.meta')
open(os.path.join(root, 'index.txt'), 'w').write('\n'.join(f'{k} {n}' for k, n in sorted(count.items())) + '\n')
print(f'в игре: {len(count)} звуков, {len(keep)} файлов, из них OGG {ogg}; новых {fresh}, лишних убрано {len(gone)}')
