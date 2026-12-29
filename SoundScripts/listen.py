# «Прослушка» записей игры цифрами и картинкой: python3 listen.py <папка с .wav> [лист.png] [имя,имя…]
# Записи делает App/SoundShots (-soundshots). По каждому месту: громкость (LUFS), самое тихое и громкое по 3 с, пик, срезанные отсчёты, скачки, баланс частот,
# ширина и перекос стерео. Цифры говорят, что звук есть, не хрипит и не завален; нравится ли он — решает человек.
import glob, os, struct, sys, zlib
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import numpy as np
from snd import kweight, lufs
import importlib
from reg import REG
for g in ('foley', 'wheels', 'craft', 'nature', 'crowd', 'city', 'ui'): importlib.import_module('cues_' + g)
BANDS = ((20, 120), (120, 400), (400, 1500), (1500, 5000), (5000, 16000))


def rd(p):
    b = open(p, 'rb').read(); fmt, ch, sr = struct.unpack('<HHI', b[20:28]); i = b.index(b'data') + 8
    return (np.frombuffer(b[i:], '<f4') if fmt == 3 else np.frombuffer(b[i:i + (len(b) - i) // 2 * 2], '<i2') / 32768.).astype(float).reshape(-1, ch), sr


def png(p, x):
    h, w, _ = x.shape; c = lambda t, d: struct.pack('>I', len(d)) + t + d + struct.pack('>I', zlib.crc32(t + d))
    open(p, 'wb').write(b'\x89PNG\r\n\x1a\n' + c(b'IHDR', struct.pack('>IIBBBBB', w, h, 8, 2, 0, 0, 0)) + c(b'IDAT', zlib.compress(b''.join(b'\0' + x[i].tobytes() for i in range(h)), 6)) + c(b'IEND', b''))


def picture(m, sr, w, h, top=16000., floor=-98.):
    """Спектрограмма с логарифмической частотой: 60 Гц внизу, 16 кГц вверху; громкость — одна шкала на все места."""
    n = 2048; hop = max(64, (len(m) - n) // w); ix = np.arange(0, len(m) - n, hop)[:w]; s = np.abs(np.fft.rfft(np.stack([m[i:i + n] * np.hanning(n) for i in ix]), axis=1)) / (n / 4)
    f = 60 * (top / 60) ** (np.arange(h) / (h - 1)); k = np.clip((f / sr * n).astype(int), 1, n // 2); k2 = np.clip((f * (top / 60) ** (1 / h) / sr * n).astype(int) + 1, 2, n // 2 + 1)
    v = np.stack([s[:, a:max(a + 1, b)].max(1) for a, b in zip(k, k2)]); v = 20 * np.log10(v + 1e-9); hot = np.percentile(v, 99.6); v = np.clip((v - hot + 62) / 62, 0, 1)[::-1]   # яркость — от самого громкого в этой записи
    o = np.zeros((h, w, 3), np.uint8); o[:, :v.shape[1]] = (np.stack([np.clip(v * 2.4 - .5, 0, 1), np.clip(v * 2.2 - .95, 0, 1), np.clip(.15 + 1.5 * v * (1.15 - v), 0, 1)], 2) * 255); return o


def mix(p, total):
    """Из чего сложена громкость: средняя доля каждого звука и насколько самый громкий его миг выше общего фона, дБ."""
    if not os.path.exists(p): return
    r = [l.split(';') for l in open(p, encoding='utf-8').read().split('\n') if ';' in l]; make = 20 * np.log10(float(r[0][1])); own = lambda c: REG[c][2] if c in REG else -20.
    blink = [(c[7:], int(n)) for c, _, _, n in r[1:] if c.startswith('мигает ')]; r = [a for a in r if not a[0].startswith('мигает ')]
    q = [(c, own(c) + 10 * np.log10(float(e) + 1e-12) + make, own(c) + 20 * np.log10(float(t) + 1e-9) + make - total, int(n)) for c, e, t, n in r[1:]]; q.sort(key=lambda a: -a[1])
    if blink: tops = {a[0]: a[2] for a in q}; print('      петли уснули и тут же проснулись: ' + '  '.join(f'{c} ×{n} ({tops.get(c, -99):+.0f} дБ к общей)' for c, n in blink))
    print('      доля: ' + '  '.join(f'{c} {a:.0f}' for c, a, _, _ in q[:14])); print('      выше фона: ' + '  '.join(f'{c} {t:+.0f}' for c, _, t, n in sorted(q, key=lambda a: -a[2])[:12] if n))


def main():
    src = sys.argv[1]; only = sys.argv[3].split(',') if len(sys.argv) > 3 else None; tiles = []; names = []
    print(f'{"место":12s} {"сек":>4s} {"LUFS":>6s} {"тихо":>6s} {"громко":>6s} {"пик":>5s} срез скачк |' + ''.join(f'{a:>6d}+' for a, _ in BANDS) + ' | ширина перекос')
    for p in sorted(glob.glob(os.path.join(src, '*.wav')), key=os.path.getmtime):
        n = os.path.basename(p)[:-4]
        if only and not any(n.startswith(o) for o in only): continue
        x, sr = rd(p)
        if len(x) < sr or np.abs(x).max() < 1e-5: print(f'{n:12s} ПУСТО'); continue
        k = kweight(x[:, 0]) ** 2 + kweight(x[:, 1]) ** 2; w = int(3 * sr); c = np.concatenate([[0], np.cumsum(k)]); st = 10 * np.log10((c[w::sr // 4] - c[:-w][::sr // 4][:len(c[w::sr // 4])]) / w + 1e-12) - .691 if len(k) > w else np.array([lufs(x)])
        m = x.mean(1); S = np.abs(np.fft.rfft(m * np.hanning(len(m)))) ** 2; f = np.fft.rfftfreq(len(m), 1 / sr); e = np.array([S[(f >= a) & (f < b)].sum() for a, b in BANDS]); e = 10 * np.log10(e / e.sum() + 1e-9)
        s = (x[:, 0] - x[:, 1]) / 2; wide = 10 * np.log10((s ** 2).mean() / ((m ** 2).mean() + 1e-15) + 1e-9); lean = 10 * np.log10((x[:, 1] ** 2).mean() / ((x[:, 0] ** 2).mean() + 1e-15) + 1e-15)
        cut = int((np.abs(x) > .985).sum()); step = int((np.abs(np.diff(x, axis=0)) > .5).sum())
        print(f'{n:12s} {len(x)/sr:4.0f} {lufs(x):6.1f} {st.min():6.1f} {st.max():6.1f} {20*np.log10(np.abs(x).max()):5.1f} {cut:4d} {step:5d} |' + ''.join(f'{v:7.1f}' for v in e) + f' | {wide:6.1f} {lean:+6.1f}')
        mix(p[:-4] + '.csv', lufs(x)); W, H = 740, 150; im = picture(m, sr, W, H); env = np.abs(m[:len(m) // W * W]).reshape(W, -1).max(1); bar = np.zeros((26, W, 3), np.uint8)
        for i, v in enumerate(np.clip(env * 60, 0, 25).astype(int)): bar[25 - v:, i] = (90, 200, 255)
        tiles.append(np.concatenate([im, bar, np.full((4, W, 3), 70, np.uint8)], 0)); names.append(n)
    if len(sys.argv) > 2 and sys.argv[2] != '-' and tiles:
        if len(tiles) % 2: tiles.append(np.zeros_like(tiles[0]))
        png(sys.argv[2], np.concatenate([np.concatenate([tiles[i], np.full((tiles[i].shape[0], 6, 3), 70, np.uint8), tiles[i + 1]], 1) for i in range(0, len(tiles), 2)], 0)); print('лист:', ' | '.join(names))


if __name__ == '__main__': main()
