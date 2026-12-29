# Печь звуков: собирает Resources/Audio из записей и синтеза.
#   blender -b --factory-startup -P SoundScripts/decode_raw.py -- <папка записей>     (один раз)
#   POSHT_RAW=<папка записей> python3 SoundScripts/bake.py [звук или группа…]          Python из Blender: …/python/bin/python3.13
#   blender -b --factory-startup -P SoundScripts/install.py -- <банк>                   в Resources/Audio; всё сразу — all.sh
# Новый звук: функция под @cue(имя, вариантов); громкость у всех одна, расставляет их таблица Scripts/Audio/SoundTable.cs.
import importlib, multiprocessing, os, sys, time
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from reg import REG, OUT
GROUPS = ['foley', 'wheels', 'craft', 'nature', 'crowd', 'city', 'ui']


def one(job):
    import snd
    name, v = job; fn, n, lv, looped, _ = REG[name]; t = time.time(); r = snd.rng(name, v)
    try:
        x = fn(r, v); x = snd.arr(x) if x.ndim == 1 else x; x = snd.hp(x, 28) if x.ndim == 1 else snd.np.stack([snd.hp(x[:, 0], 28), snd.hp(x[:, 1], 28)], 1)
        if not looped: x = snd.fade(x, .0006, min(.02, len(x) / snd.SR * .2))
        if not snd.np.isfinite(x).all(): return f'!! {name}_{v}: не число'
        x = snd.level(x, lv, looped, 14 if looped else 5); snd.write(os.path.join(OUT, f'{name}_{v}.wav'), x)
        e = snd.lufs(x) if looped else snd.loudest(x); return None if abs(e - lv) < 4.5 and time.time() - t < 25 else f'?  {name}_{v}: громкость {e:.1f} вместо {lv}, {len(x)/snd.SR:.2f} с, считался {time.time()-t:.0f} с'
    except Exception as e: import traceback; return f'!! {name}_{v}: {traceback.format_exc(limit=-2)}'


if __name__ == '__main__':
    for g in GROUPS:
        if os.path.exists(os.path.join(os.path.dirname(os.path.abspath(__file__)), f'cues_{g}.py')): importlib.import_module('cues_' + g)
    want = sys.argv[1:]; pick = [k for k, c in REG.items() if not want or c[4] in want or any(k == w or w.endswith('*') and k.startswith(w[:-1]) for w in want)]
    jobs = [(k, v) for k in pick for v in range(REG[k][1])]; t = time.time()
    with multiprocessing.get_context('fork').Pool(6) as p: bad = [b for b in p.imap_unordered(one, jobs, 4) if b]
    print('\n'.join(sorted(bad))); print(f'{len(pick)} звуков, {len(jobs)} файлов, {time.time()-t:.0f} с')
