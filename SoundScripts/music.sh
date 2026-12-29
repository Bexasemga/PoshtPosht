#!/bin/zsh
# Музыка игры. Инструменты берутся из Tools/film_sound.swift (один источник на фильм и игру), партии — music.swift.
#   SoundScripts/music.sh [папка] [пьеса…]      без имён — все
set -e
here=${0:A:h}; film=$here/../Tools/film_sound.swift; out=${1:-$here/../Assets/_Project/Resources/Audio}; shift || true
tmp=${TMPDIR:-/tmp}/posht_music; mkdir -p $tmp $out
{ sed -n '/^\/\/ >>> начало/,/^\/\/ <<< начало/p' $here/music.swift
  sed -n '/^struct Rand/,/^func ramp/p' $film
  sed -n '/^func kWeight/,/mutating func add(_ a: \[Float\], _ b: \[Float\]/p' $film
  sed -n '/^func writeWav/,/^}/p' $film
  sed -n '/^\/\/ >>> партии/,/^\/\/ <<< партии/p' $here/music.swift
  sed -n '/^dutar.filter/,/^air.filter/p' $film
  sed -n '/^\/\/ >>> сведение/,$p' $here/music.swift; } > $tmp/main.swift
swiftc -O -o $tmp/music $tmp/main.swift
names=($@); [[ ${#names} -eq 0 ]] && names=($($tmp/music list))
print -l $names | xargs -P 6 -I{} $tmp/music {} $out/{}_0.wav
