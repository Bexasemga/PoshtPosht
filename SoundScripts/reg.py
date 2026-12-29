# Реестр звуков: имя -> (функция, вариантов, громкость, петля, группа)
import os
OUT = os.environ.get('POSHT_AUDIO', os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', 'Assets', '_Project', 'Resources', 'Audio'))
REG = {}
def cue(name, n=1, lv=-20, loop=False):
    def put(fn): REG[name] = (fn, n, -24 if loop and lv == -20 else lv, loop, fn.__module__.replace('cues_', '')); return fn
    return put
