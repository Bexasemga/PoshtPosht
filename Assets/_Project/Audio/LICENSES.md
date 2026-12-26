# Лицензии звуков

Все записи — **CC0 1.0 (public domain)**, лицензия проверена на странице каждого звука перед скачиванием (2026-12-09).
Разрешение продюсера на скачивание — 2026-12-09. Оригиналы лежат в `_Raw~/` (Unity не импортирует, в сборку не попадают).
С Freesound взяты **превью** (MP3 128 кбит/с, без входа в аккаунт); при желании можно заменить оригиналами WAV с аккаунта продюсера.

| Файл в `_Raw~/` | Что | Автор | Источник | Лицензия |
|---|---|---|---|---|
| freesound/fs406128_bazaar_turkish.mp3 | гул турецкого базара | spidervis | https://freesound.org/people/spidervis/sounds/406128/ | CC0 1.0 |
| freesound/fs424837_bazaar_grand_dome.mp3 | Гранд-базар, Стамбул (под куполом) | sctang | https://freesound.org/people/sctang/sounds/424837/ | CC0 1.0 |
| freesound/fs383160_birds_sparrow_city.mp3 | воробьи, горлица, город | BeeProductive | https://freesound.org/people/BeeProductive/sounds/383160/ | CC0 1.0 |
| freesound/fs516091_birds_turtledove.mp3 | горлица | Karola3206 | https://freesound.org/people/Karola3206/sounds/516091/ | CC0 1.0 |
| freesound/fs193598_cart_rolling.mp3 | тележка по тротуару/бетону | Feedbackdesignz | https://freesound.org/people/Feedbackdesignz/sounds/193598/ | CC0 1.0 |
| freesound/fs456977_box_drop_asphalt.mp3 | ящик об асфальт | 1urker | https://freesound.org/people/1urker/sounds/456977/ | CC0 1.0 |
| freesound/fs646778_watermelon_knock.mp3 | стук по арбузу | pbimal | https://freesound.org/people/pbimal/sounds/646778/ | CC0 1.0 |
| freesound/fs739187_watermelon_drop_squelch.mp3 | падение и треск арбуза | MaddieCooper | https://freesound.org/people/MaddieCooper/sounds/739187/ | CC0 1.0 |
| freesound/fs178839_sack_rustle.mp3 | шорох мешка | j1987 | https://freesound.org/people/j1987/sounds/178839/ | CC0 1.0 |
| freesound/fs770042_ceramic_amphora.mp3 | керамика | Vrymaa | https://freesound.org/people/Vrymaa/sounds/770042/ | CC0 1.0 |
| freesound/fs345083_voice_hey_low.mp3 | окрик «эй» (временный «Пошт!») | metrostock99 | https://freesound.org/people/metrostock99/sounds/345083/ | CC0 1.0 |
| kenney/RPGsounds_Kenney.zip | 50 RPG-эффектов: скрип, ткань, монеты | Kenney | https://opengameart.org/content/50-rpg-sound-effects | CC0 1.0 |
| kenney/kenney_interfaceSounds.zip | звуки интерфейса | Kenney | https://opengameart.org/content/interface-sounds | CC0 1.0 |

## Что из этого играет в игре

Нарезка — `Resources/Audio/*.wav` (моно, громкость выровнена, у петель конец сведён с началом). Подключает `App/RealSounds.cs`.

| Файл | Из записи |
|---|---|
| amb_street | fs406128, 1–44,5 с |
| amb_dome | fs424837, 7–68 с |
| amb_birds | fs383160, 3–59 с |
| dove0–2 | fs516091 |
| cart_roll | fs193598, первые 6 с |
| knock | fs646778 |
| splat0–3 | fs739187 |
| clay0–2 | fs770042 |
| wood0–2 | fs456977 |
| sack0–1 | fs178839 |

Не используются: fs345083 («эй» — для «Пошт!» нужен живой голос актёра) и архивы Kenney.

Атрибуция по CC0 не обязательна, но авторов указываем в титрах игры из уважения.
