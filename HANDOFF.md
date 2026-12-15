# HANDOFF — POSHT-POSHT (обновлено 15.12.2026)

Задание пользователя (строго по порядку): 1) трейлер → 2) ГРАФИКА (главное) → 3) геймплей → 4) базар. После каждого пункта — одна проверка в игре + отдельный коммит. Экономия токенов: grep вместо чтения файлов целиком, мало скриншотов (мелких), без пачки субагентов. Не коммитить `Assets/_Project/Art/Animation/AC_Character.controller`.

## 1. Трейлер — В РАБОТЕ
- Код: `Assets/_Project/Scripts/App/Trailer.cs` (съёмка, аргумент `-trailer`, `-trailer preview`), монтаж `Tools/trailer_edit.swift <папка> <out.mp4>`.
- Кадры: `~/Library/Application Support/com.posht.chorsu/trailer[_preview]/` (edl.json, sNN/fNNNN.jpg, log.txt).
- 15.12: интерфейс машины попадал в кадр (s15–s20) → `HideUi()` перед каждым планом; план `pour` начинался в листве → камера поднята до 1.3–1.45 м.
- Скрипт полного прогона: сборка Mac → `-trailer` → монтаж → `Docs/trailer/PoshtPosht_trailer.mp4`.
- Незакоммиченные чужие правки от прошлого чата (DonkeyAnimator, CharacterAnimatorBuilder, RidingLabGenerator, сцены) — вероятно для плана donkey_eat; коммитить вместе с трейлером.

## 2–4. Не начаты
- Графика: в репо уже есть «Графика WIP» (13a9a3f), «Графика по ТЗ» (a84835a, отчёт Docs/GRAPHICS_UPGRADE.md), окружение v3, ночь (aaef850). Не дублировать — смотреть Docs/GRAPHICS_UPGRADE.md.
