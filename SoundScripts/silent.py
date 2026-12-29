"""Какие модели базара молчат: имена из сцены, для которых нет строки в таблице PlaceSounds.Rows.

    python3 SoundScripts/silent.py            — кто стоит в сцене и не звучит
    python3 SoundScripts/silent.py --all      — вместе с домами, фонарями и прочим, чему молчать положено

Поставили на базар новую модель — запустить: либо она в списке по делу (скамья, забор), либо ей нужна строка.
В конце — строки таблицы, под которые в сцене нет ни одной модели: переименовали модель, и её звук пропал.
Машины, тачки, метро и музыкальные инструменты озвучены отдельно, поэтому в списке они есть, а звук у них есть тоже.
"""
import collections, os, re, sys

ROOT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "Assets", "_Project")
QUIET = re.compile(r"^(East_|Far_|Backdrop|Facade|Duval|Lamp_|Lantern|StreetLamp|Bollard|Load_|Garland_Bulbs|StallLamp|Chorsu|Metro_|.*_LOD\d)")


def rows():
    text = open(os.path.join(ROOT, "Scripts", "App", "PlaceSounds.cs"), encoding="utf8").read()
    return {r.split(" ")[0] for r in text.split('Rows = @"')[1].split('";')[0].split("\n") if " : " in r and r[0] != "@"}


def known(name, table):
    """Как в игре: имя целиком, потом без последнего куска после «_». Возвращает строку таблицы или None."""
    while name:
        if name in table: return name
        name = name[:name.rfind("_")] if "_" in name else ""
    return None


def main():
    table, seen, everything = rows(), collections.Counter(), "--all" in sys.argv
    for line in open(os.path.join(ROOT, "Scenes", "Chorsu.unity"), encoding="utf8", errors="ignore"):
        m = re.search(r"(?:m_Name|value): SM_(\w+)", line)
        if m: seen[m.group(1)] += 1
    mute = [(n, k) for n, k in sorted(seen.items()) if not known(n, table) and (everything or not QUIET.match(n))]
    print(f"строк в таблице {len(table)}, имён в сцене {len(seen)}, без звука {len(mute)}:")
    print("  ".join(f"{n}×{k}" for n, k in mute))
    idle = sorted(table - {known(n, table) for n in seen})
    print(f"строк без единой модели {len(idle)}: " + "  ".join(idle))


if __name__ == "__main__": main()
