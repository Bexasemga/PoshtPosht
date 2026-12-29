# Интерфейс — из материалов базара: пиала, дерево, чанг, кайрак, бумага, монеты. Никакой электроники.
from snd import *
from reg import cue
from cues_foley import plank, tap, clay
from cues_wheels import rms


def chang(f, t=1.1, r=None, hard=.35):
    """Струна чанга: чуть растянутый ряд обертонов, верх гаснет первым."""
    m = [(f * k * (1 + .00035 * k * k), t / k ** .75, 1 / k ** (1.05 - hard * .4)) for k in range(1, 12) if f * k < 15000]; x = modal(knock(t * .9, r, .45, .25), m); y = modal(knock(t * .9, r, .45, .25), [(a * 1.0016, b * .94, c) for a, b, c in m]); return unit(x + .8 * y)
def stone(r, f=2700): return unit(modal(knock(.09, r, .22, .2), [(f, .045, 1), (f * 1.71, .032, .8), (f * 2.62, .02, .6), (f * 3.9, .012, .3)]))
def piala(r, f=1900): return unit(modal(knock(.3, r, .25, .15), [(f, .11, 1), (f * 1.53, .075, .6), (f * 2.41, .05, .5), (f * 3.4, .03, .3), (f * .46, .03, .5)]))
D = {'D4': 293.7, 'F4': 349.2, 'G4': 392, 'A4': 440, 'C5': 523.3, 'D5': 587.3, 'E5': 659.3, 'F5': 698.5, 'G5': 784, 'A5': 880, 'D6': 1174.7}

@cue('ui_move', 4, lv=-27)
def _(r, v): return mix((lp(tap(r, 760, 5, .012, .6, .2), 4500), 0, .8), (piala(r, 2500 + 90 * v), 0, .16), sec=.12)
@cue('ui_click', 4, lv=-22)
def _(r, v): return mix((piala(r, 1850 * (1 + .03 * v)), 0, .55), (lp(plank(r, 420, .03, 1), 3200), 0, .75), sec=.3)
@cue('ui_back', 3, lv=-23)
def _(r, v): return mix((lp(plank(r, 300, .04, 1.4), 2200), 0, .9), (piala(r, 1350), .0, .25), sec=.3)
@cue('ui_tab', 3, lv=-24)
def _(r, v): return mix((unit(speed(trim(raw(f'k_bookFlip{v+1}')), 1.5)), 0, .7), (stone(r, 2500), .05, .18), sec=.35)
@cue('ui_open', 3, lv=-22)
def _(r, v): return mix((unit(speed(trim(raw(('k_bookOpen', 'k_cloth1', 'k_cloth3')[v])), 1.25)), 0, .55), (chang(D['D4'], .9, r), .04, .35), (chang(D['A4'], .9, r), .09, .3), sec=1.0)
@cue('ui_close', 3, lv=-24)
def _(r, v): return mix((unit(speed(trim(raw(('k_bookClose', 'k_cloth2', 'k_cloth4')[v])), 1.2)), 0, .7), (chang(D['D4'] / 2, .6, r, .1), .03, .3), sec=.7)
@cue('ui_on', 2, lv=-23)
def _(r, v): return mix((stone(r, 2300), 0, .6), (stone(r, 3000), .06, .7), (chang(D['A4'], .5, r), .06, .3), sec=.5)
@cue('ui_off', 2, lv=-23)
def _(r, v): return mix((stone(r, 2900), 0, .6), (stone(r, 2150), .06, .7), (chang(D['D4'], .5, r), .06, .3), sec=.5)
@cue('ui_slide', 6, lv=-28)
def _(r, v): return stone(r, 2100 + 160 * v)
@cue('ui_error', 3, lv=-22)
def _(r, v): return mix((lp(tap(r, 150, 4, .06, 3, .3), 900), 0, 1), (lp(tap(r, 132, 4, .07, 3, .3), 800), .13, .9), sec=.35)
@cue('ui_confirm', 3, lv=-21)
def _(r, v): a, b = (('A4', 'D5'), ('D5', 'A5'), ('F4', 'C5'))[v]; return mix((lp(plank(r, 360, .03, 1), 3000), 0, .5), (chang(D[a], .9, r), 0, .6), (chang(D[b], 1.1, r), .085, .7), sec=1.1)
@cue('ui_hint', 3, lv=-24)
def _(r, v): return mix((chang(D[('D5', 'E5', 'F5')[v]], 1.0, r, .2), 0, .7), (chang(D['A5'], .9, r, .1), .10, .25), sec=1.0)
@cue('ui_star', 3, lv=-20)
def _(r, v): f = (D['D5'], D['F5'], D['A5'])[v]; return mix((chang(f, 1.3, r, .5), 0, .8), (chang(f * 2, .9, r, .4), .012, .35), (stone(r, 3200), 0, .25), sec=1.3)
@cue('ui_count', 4, lv=-28)
def _(r, v): return mix((stone(r, 2600 + 140 * v), 0, .5), (unit(modal(knock(.12, r, .15, .1), [(4300 + 220 * v, .06, 1), (6900, .04, .6)])), 0, .3), sec=.12)
@cue('ui_tick', 4, lv=-24)
def _(r, v): return mix((stone(r, 1900 if v % 2 else 2300), 0, 1), (lp(plank(r, 500, .02, .7), 3500), 0, .5), sec=.12)
@cue('ui_pay', 3, lv=-20)
def _(r, v): x = trim(raw('k_handleCoins2' if v % 2 else 'k_handleCoins')); return mix((unit(x[:N(.6)]), 0, .8), (chang(D['A5'], .8, r), .06, .22), sec=.8)
@cue('ui_spend', 3, lv=-22)
def _(r, v): return mix(*[(unit(speed(trim(raw(f'k_bookFlip{i%3+1}')), 2.0)), i * .10, .8) for i in range(3)], (lp(plank(r, 240, .04, 2), 1500), .32, .5), sec=.6)
