#!/bin/zsh
# Вся библиотека звуков с нуля: записи → печь → музыка → Resources/Audio. ≈ 3 минуты.   SoundScripts/all.sh [рабочая папка]
set -e
here=${0:A:h}; w=${1:-${TMPDIR:-/tmp}/posht_sound}; B=/Applications/Blender.app/Contents; mkdir -p $w/raw $w/bank
export POSHT_RAW=$w/raw POSHT_AUDIO=$w/bank PYTHONDONTWRITEBYTECODE=1
[[ -n $(ls $w/raw) ]] || $B/MacOS/Blender -b --factory-startup -P $here/decode_raw.py -- $w/raw
$B/Resources/5.3/python/bin/python3.13 $here/bake.py
zsh $here/music.sh $w/bank
$B/MacOS/Blender -b --factory-startup -P $here/install.py -- $w/bank | grep 'в игре'
