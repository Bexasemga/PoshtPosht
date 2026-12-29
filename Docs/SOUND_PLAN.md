# POSHT-POSHT! Chorsu — план звука

> **29.12.2026: звук сделан, но не по разделу 2.** Как он устроен на самом деле — `Docs/superpowers/specs/2026-12-29-sound-design.md` и раздел «Звук» в `CLAUDE.md`.
> Отсюда по-прежнему нужны правила лицензий (раздел 0) и списки CC0-записей (раздел 1): скачана только первая очередь (`Assets/_Project/Audio/LICENSES.md`), остальные заменили бы синтез живой записью.
>
> Статус: исследование и план (2026-12-09). Каждое скачивание разрешает продюсер отдельно.
> Источник лицензий: страницы звуков на freesound.org / opengameart.org / kenney.nl, проверены вручную (поле License на странице звука).
> Связано с ROADMAP.md §4 (A1–A10).

---

## 0. Правила лицензий

| Источник | Лицензия | Берём? | Комментарий |
|---|---|---|---|
| Freesound.org с фильтром `License: Creative Commons 0` | CC0 1.0 (public domain) | **Да** | Лицензию проверяем на странице **каждого** звука (поле License). Для скачивания оригинала нужен аккаунт Freesound — заводит продюсер сам. |
| OpenGameArt.org, только записи с `License(s): CC0` | CC0 | **Да** | Смешанные (CC-BY/GPL/OGA-BY) не берём, даже если CC0 в списке вместе с другими — берём только «чистый» CC0. |
| Kenney.nl (паки Interface Sounds, RPG Audio, Impact Sounds) | CC0 | **Да** | Упоминание Kenney желательно, не обязательно. |
| Pixabay Sound Effects / Music | **Pixabay Content License — не CC0** | Нет (по решению продюсера) | Свои условия: нельзя распространять «как есть» отдельно, ограничения по торговым маркам и третьим лицам, юридически обязывает только полный текст лицензии. Проверено на pixabay.com/service/license-summary/. |
| Sonniss GDC Game Audio Bundle | Собственная лицензия Sonniss, **не CC0** | **Нет** | Исключён по указанию продюсера. |

**Важные оговорки по CC0:**
1. **Записи исполнения музыки** (дутар, карнай, танбур с полевых записей) — загрузчик отказался от *своих* прав, но права **исполнителей** (и композитора, если мелодия не народная) CC0 не снимает. Такие записи — только референс или «музыкант у прилавка» (diegetic, тихо, фрагмент) после юридической оценки; **основной саундтрек — композитор**.
2. **craigsmith** (архив голливудских эффектов 1930–60-х, оцифровка USC Cinema) — на странице стоит CC0, но происхождение — студийные библиотеки. Риск цепочки прав → только **резерв**, в первую очередь не берём.
3. Распознаваемая речь посторонних людей (особенно английская) — вырезаем; в walla оставляем только неразборчивый гул.
4. После скачивания каждая запись вносится в `Assets/_Project/Audio/LICENSES.md` (A10): URL, автор, лицензия, дата скачивания, что сделано с файлом.

---

## 1. Кандидаты по категориям

Обозначения: **Пров.** — CC0 проверен на странице самого звука. «Прослушать» — что нужно проверить ушами до/после скачивания (я звук не слушал).

### A2. Окружение

| # | Название / URL | Автор | Лиц. | Длит. | Формат | Размер | Почему подходит | Прослушать |
|---|---|---|---|---|---|---|---|---|
| A2-1 | [turkish_bazaar.wav](https://freesound.org/people/spidervis/sounds/406128/) | spidervis | CC0 Пров. | 0:49.7 | WAV 48 кГц/24 бит, стерео | 13.6 MB | Уличный базар (Кепез, Анталья): тюркская речь, ближе всего к Узбекистану по фактуре | Разборчивая речь, чистый луп |
| A2-2 | [Fez bazaar](https://freesound.org/people/susipekka/sounds/244107/) | susipekka | CC0 Пров. | 2:05.1 | WAV 44.1/16, стерео | 21.1 MB | Узкие торговые улочки старого города Феса — плотная «восточная» толпа, проход сквозь | Английская речь туристов, шаги рекордиста |
| A2-3 | [Evening Bazaar Ambience, Souq Al Bashorah, Ramallah](https://freesound.org/people/sounds_from_palestine/sounds/819223/) | sounds_from_palestine | CC0 Пров. | 2:00.0 | WAV 48/24, стерео | 33.0 MB | Живой ближневосточный базар, есть выкрик продавщицы (A6-материал) | Вечер vs утро; вырезать выкрики под отдельный слой |
| A2-4 | [Bazaar 1.wav](https://freesound.org/people/The_Runner_01/sounds/580640/) | The_Runner_01 | CC0 Пров. | 3:11.7 | WAV 48/24, стерео | 52.7 MB | Дневной базар (Греция), длинный — удобно резать лупы | Греческая речь разборчива? |
| A2-5 | [Bird market (Tashkent bazaar)](https://freesound.org/people/ali.g/sounds/834380/) | ali.g | CC0 Пров. | 1:34.6 | MP3 48 кГц, стерео | 2.2 MB | **Записано на базаре в Ташкенте** (08.2025): птицы + скотина. Аутентичный слой для дальнего угла рынка | MP3 — только как слой, не основной луп |
| **Под куполом** |||||||||
| A2-6 | [Grand Bazaar, Istanbul.m4a](https://freesound.org/people/sctang/sounds/424837/) | sctang | CC0 Пров. | 1:09.4 | M4A 44.1, стерео | 544.3 KB | **Крытый** рынок изнутри — реверберирующий гул толпы, основа для зоны купола | Английская речь туристов, качество m4a |
| A2-7 | [20231227 - Essen Zollverein Halle](https://freesound.org/people/LG/sounds/718020/) | LG | CC0 Пров. | 2:04.4 | WAV 48/24, стерео | 34.2 MB | Большой зал музея, люди ходят и говорят, тяжёлая реверберация — «хвост» под купол | Немецкая речь разборчива? |
| **Утренние птицы** |||||||||
| A2-8 | [House sparrow.wav](https://freesound.org/people/BeeProductive/sounds/383160/) | BeeProductive | CC0 Пров. | 1:02.1 | WAV 48/24, стерео | 17.1 MB | Воробей + **кольчатая горлица** + машины фоном — три слоя утра в одном файле | Ровность фона для лупа |
| A2-9 | [Cukrowka.WAV (collared dove)](https://freesound.org/people/Karola3206/sounds/516091/) | Karola3206 | CC0 Пров. | 0:13.6 | WAV 44.1/16, стерео | 2.3 MB | Чистая горлица — нарезать на 3–4 one-shot «ку-кууу» для случайных вставок | — |
| A2-10 | [Collared Dove](https://freesound.org/people/D4XX/sounds/607243/) | D4XX | CC0 Пров. | 0:01.6 | WAV 44.1/16, стерео | 275.5 KB | Одиночный крик горлицы — ещё вариант one-shot | — |
| **Далёкий город / транспорт** |||||||||
| A2-11 | [AMB CITY DAWN DISTANT TRAFFIC BIRDS](https://freesound.org/people/tferrino/sounds/631479/) | tferrino | CC0 Пров. | 4:28.9 | WAV 48/24, стерео | 73.9 MB | Рассветный городской гул + ранние птицы + машина — идеально под 07:35 | Большой файл; проезд машины вырезать |
| A2-12 | [Early morning quiet urban robins sparrows car pass 6am](https://freesound.org/people/TRP/sounds/567290/) | TRP | CC0 Пров. | 4:15.8 | WAV 48/24, стерео | 70.4 MB | Тихое городское утро, воробьи, далёкий гул | Малиновки (робины) — не ташкентская птица, следить |

### A3. Тачка

| # | Название / URL | Автор | Лиц. | Длит. | Формат | Размер | Почему подходит | Прослушать |
|---|---|---|---|---|---|---|---|---|
| A3-1 | [Cart_Rolling.wav](https://freesound.org/people/Feedbackdesignz/sounds/193598/) | Feedbackdesignz | CC0 Пров. | 0:09.5 | WAV 48/24, стерео | 2.6 MB | Тележка катится **по тротуару, затем по бетону** — основа лупа качения, есть смена покрытий | Колёса резиновые/металл? |
| A3-2 | [Small Wooden Wheeled Cart Rolling On Wooden Surface](https://freesound.org/people/Sonicquinn/sounds/518790/) | Sonicquinn | CC0 Пров. | 0:29.6 | WAV 192/24, **моно** | 16.3 MB | Деревянная тележка — скрип/трение дерева, слой «деревянности» поверх A3-1 | 192 кГц → ресемплировать |
| A3-3 | [Malian guy on an ox cart](https://freesound.org/people/felix.blume/sounds/173121/) | felix.blume | CC0 Пров. | 1:30.6 | WAV 48/16, стерео | 16.6 MB | Настоящая деревянная повозка на ходу — скрип осей, дребезг кузова | Вол, голос погонщика, буш |
| A3-4 | [G52-05-Ox Cart.wav](https://freesound.org/people/craigsmith/sounds/437078/) | craigsmith | CC0 Пров. (⚠ происхождение) | 0:53.1 | WAV 48/24, моно | 8.9 MB | Медленная повозка: «скрип-скрип» деревянных колёс — эталон скрипа | **Резерв** (см. §0 п.2) |
| A3-5 | [box.wav (wooden crate → asphalt)](https://freesound.org/people/1urker/sounds/456977/) | 1urker | CC0 Пров. | 0:14.4 | WAV 44.1/16, стерео | 2.4 MB | Деревянный ящик бьётся об асфальт — **удар кузова о бордюр** и тяжёлый стук груза | Нарезать на 3–5 вариантов |
| A3-6 | [Kenney RPG Audio (50 RPG sound effects)](https://opengameart.org/content/50-rpg-sound-effects) / [kenney.nl](https://kenney.nl/assets/rpg-audio) | Kenney | CC0 Пров. | 50 файлов | OGG | 691 KB (zip) | По тегам страницы есть creak/metal/cloth/coin: короткие деревянные скрипы для синхронизации с оборотом колеса, металлический щелчок — хват ручек. Точные имена файлов сверить после распаковки | — |
| A3-7 | [Kenney Impact Sounds](https://kenney.nl/assets/impact-sounds) | Kenney | CC0 Пров. | 130 файлов | OGG | размер не указан | Удары по дереву/доскам — стук груза о борта, лёгкие тряски (теги страницы: impact, foley; список файлов на странице не указан — сверить после распаковки) | Подобрать вес |

### A4. Товар

| # | Название / URL | Автор | Лиц. | Длит. | Формат | Размер | Почему подходит | Прослушать |
|---|---|---|---|---|---|---|---|---|
| A4-1 | [watermelon.ogg](https://freesound.org/people/pbimal/sounds/646778/) | pbimal | CC0 Пров. | 0:00.25 | OGG 44.1, моно | 11.2 KB | Удар по целому арбузу — **глухой «бум» дыни** (CargoBruised) | Питч-вариации |
| A4-2 | [watermelon drop and squelch](https://freesound.org/people/MaddieCooper/sounds/739187/) | MaddieCooper | CC0 Пров. | 0:40.9 | WAV 44.1/24, моно | 5.2 MB | Арбуз роняют и разбивают топором — **раскол** (CargoSpilled) + глухие падения | Нарезать 3–4 варианта |
| A4-3 | [Rolling-24b.wav (melon rolling)](https://freesound.org/people/glitterglass/sounds/420468/) | glitterglass | CC0 Пров. | 0:01.4 | WAV 48/24, моно | 203.4 KB | Дыня катится по полу — после падения с тачки | — |
| A4-4 | [paperrustle.wav (sack of potatoes)](https://freesound.org/people/j1987/sounds/178839/) | j1987 | CC0 Пров. | 0:14.0 | WAV 44.1/16, стерео | 2.4 MB | Хват и бросок мешка картошки — **шорох и плюх мешка** | Бумажный шорох vs мешковина |
| A4-5 | [Amphora - Hitting jar & wooden lid](https://freesound.org/people/Vrymaa/sounds/770042/) | Vrymaa | CC0 Пров. | 0:07.2 | WAV 44.1/16, стерео | 1.2 MB | Большой керамический сосуд + деревянная крышка, сухо, без реверба — **керамика/ляганы** | — |
| A4-6 | [Clearing and uncovering cups and plates](https://freesound.org/people/Marschal/sounds/785256/) | Marschal | CC0 Пров. | 0:26.6 | MP3 48, стерео | 436.3 KB | Звон посуды, стопки тарелок — **звон пиал/ляганов** в ящике, «дребезг» | MP3 |
| A4-7 | [Cotton clothes rustling](https://freesound.org/people/khenshom/sounds/481075/) | khenshom | CC0 Пров. | 0:38.5 | WAV 48/32, стерео | 14.1 MB | Хлопковая ткань — **шелест ткани** (атлас/адрас у продавца, свёртки) | — |
| A4-8 | Kenney RPG Audio (см. A3-6) | Kenney | CC0 Пров. | — | OGG | (в A3-6) | Тег cloth на странице: шелест ткани, кожаные мешочки (имена файлов сверить после распаковки) | — |

### A5. Голос «Пошт!» (исходники для обработки)

| # | Название / URL | Автор | Лиц. | Длит. | Формат | Размер | Почему подходит | Прослушать |
|---|---|---|---|---|---|---|---|---|
| A5-1 | [HEY VERY LOW 4.WAV](https://freesound.org/people/metrostock99/sounds/345083/) | metrostock99 | CC0 Пров. | 0:00.57 | WAV 44.1/16, стерео | 98.0 KB | Короткий низкий мужской «Хей!» — атака и энергия под «Пошт!» | — |
| A5-2 | [Voice_Man_hey_calling_far_away_shout](https://freesound.org/people/ValentinPetiteau/sounds/557375/) | ValentinPetiteau | CC0 Пров. | 0:16.8 | WAV 48/24, стерео | 4.6 MB | Мужской окрик «эй!» на дистанцию — несколько дублей | — |
| A5-3 | [Yelling Eyoh in Empty Parking Garage](https://freesound.org/people/qubodup/sounds/859347/) | qubodup | CC0 Пров. | 0:03.6 | FLAC 96/24, стерео | 1.0 MB | Выкрик с естественным эхом бетонного зала — референс «Пошт! под куполом» | — |
| A5-4 | [R28-33-Man Long and Short Yells](https://freesound.org/people/craigsmith/sounds/482801/) | craigsmith | CC0 Пров. (⚠ происхождение) | 0:19.5 | WAV 48/24, моно | 2.7 MB | Мужские короткие и длинные выкрики «как на рынке» | **Резерв**, английские слова? |

> **Вывод A5:** слова «Пошт!» в CC0 нет и не будет. **Рекомендация — записать актёра** (носитель узбекского/таджикского, 25–40 лет, 15–20 дублей: «Пошт!», «Пошт-пошт!», «Пошт, ака!», «Эхтиёт бўлинг!»; плюс усталые/весёлые/панические варианты) с подписанным релизом на использование голоса. Исходники A5-1…A5-3 — только временная заглушка (питч/формант-сдвиг, нарезка атаки), в релиз не идут.

### A6. Walla и зазывания

| # | Название / URL | Автор | Лиц. | Длит. | Формат | Размер | Почему подходит | Прослушать |
|---|---|---|---|---|---|---|---|---|
| A6-1 | [honey market interior](https://freesound.org/people/KEDR_SFX/sounds/332393/) | KEDR_SFX | CC0 Пров. | 10:12.2 | WAV 48/24, стерео | **170.8 MB** | Рынок внутри, толпа **говорит по-русски**, покупки — русская речь естественна для Чорсу | Огромный: брать фрагменты; вырезать разборчивые фразы |
| A6-2 | A2-3 Ramallah (выкрик продавщицы) | sounds_from_palestine | CC0 Пров. | — | — | (в A2-3) | Зазывание продавца — вырезать как отдельный one-shot «далёкого зазывалы» | Арабские слова — только издалека |

> **Вывод A6:** CC0-записей зазываний **на узбекском/таджикском не найдено**. Предложение: (1) записать 3–4 актёров (мужчины/женщины) — «Келинг!», «Арзон!», «Ўтинг!», «Эй, аккуратнее!», «Қовун, ширин қовун!», «Олинг, олинг!» — с релизом; (2) или полевая запись на Чорсу своим рекордером (только неразборчивый гул; разборчивые голоса узнаваемых людей не использовать без согласия). Walla-гул — из A6-1 + A2-1, пропущенных через лёгкий LPF и микс нескольких слоёв, чтобы речь стала неразборчивой.

### A7. Интерфейс

| # | Название / URL | Автор | Лиц. | Длит. | Формат | Размер | Почему подходит |
|---|---|---|---|---|---|---|---|
| A7-1 | [Interface Sounds](https://opengameart.org/content/interface-sounds) / [kenney.nl](https://kenney.nl/assets/interface-sounds) | Kenney | CC0 Пров. | 100 файлов | OGG | 834.5 KB (zip) | Теги страницы: button, click, ui, switch, scroll — клики, подтверждения («динь»), переключатели; весь базовый UI одним паком (имена файлов сверить после распаковки) |
| A7-2 | Kenney RPG Audio (см. A3-6) | Kenney | CC0 Пров. | — | OGG | (в A3-6) | Тег coin на странице — монеты при оплате/доставке (имена файлов сверить после распаковки) |
| A7-3 | [handful-of-coins-006](https://freesound.org/people/ilyaShevelev/sounds/847349/) | ilyaShevelev | CC0 Пров. | 0:00.23 | MP3 48, стерео | 8.0 KB | Короткая горсть монет — «+сум» в HUD |
| A7-4 | [Task Complete Pop](https://freesound.org/people/Qvantor/sounds/878606/) | Qvantor | CC0 Пров. | 0:00.72 | WAV 48/24, стерео | 201.8 KB | Поп + две ноты маримбы — **новое задание / выполнено** |
| A7-5 | [UI Toast Notification](https://freesound.org/people/Qvantor/sounds/878254/) | Qvantor | CC0 Пров. | 0:00.63 | WAV 48/24, стерео | 177.9 KB | Восходящее арпеджио колокольчика — тост `HintMessage`, рост обрў |

### A8. Музыка

| # | Название / URL | Автор | Лиц. | Длит. | Формат | Размер | Почему подходит / риск |
|---|---|---|---|---|---|---|---|
| A8-1 | [Desert Travel Loop](https://opengameart.org/content/desert-travel-loop) | DJ CrisP | CC0 Пров. | не указана на странице (луп) | OGG | 518.6 KB | Тёплый «караванный» луп — **временная заглушка** утренней темы |
| A8-2 | [Arabian style background music (Hyoshi2)](https://opengameart.org/content/hyyoshi-arabian-syle-backgound-music-rpg) | Tozan | CC0 Пров. | не указана на странице | OGG | 887.4 KB | Восточный колорит — заглушка темы торга |
| A8-3 | [Desert Loop](https://opengameart.org/content/desert-loop) | iamoneabe | CC0 Пров. | не указана на странице (луп) | MP3 | 2.6 MB | VGM-луп «oriental style» — заглушка |
| A8-4 | [Uzbekistan Traditional Popular Music with Dutor #004](https://freesound.org/people/bassimat/sounds/850286/) | bassimat | CC0 Пров. (⚠ права исполнителей) | 2:18.0 | WAV 48/32, моно | 25.3 MB | Настоящий **дутар** — референс для композитора / diegetic «музыкант» после юр. проверки |
| A8-5 | [Karnay](https://freesound.org/people/artemditkovsky/sounds/494998/) | artemditkovsky | CC0 Пров. (⚠ исполнители) | 0:52.7 | MP3 44.1, стерео | 2.0 MB | Карнай, записан в Ташкенте — референс праздничного стинга |
| A8-6 | [UZBEKISTAN_01 (tanbur, Tashkent shop)](https://freesound.org/people/T_WAZ/sounds/843984/) | T_WAZ | CC0 Пров. (⚠ исполнитель) | 0:23.4 | WAV 44.1/16, стерео | 3.9 MB | Мастер в музыкальной лавке Ташкента играет на танбуре — референс тембра |

> **Вывод A8:** CC0-композиций с **дутаром и дойрой** в узбекском духе нет. Нужен **композитор** (бриф: дутар, дойра, гиджак/сато, най; утренняя тема 2–3 мин луп 90–100 BPM, тихая тема торга, 3 стинга: доставка, провал, новый день; стемы для вертикального микса). OGA-лупы A8-1…A8-3 — только заглушки до готовой музыки.

### Не проверены (видел только в выдаче с фильтром CC0, страницу звука не открывал)

nicotep «ramallah_Market» (559874), kyles walla «arabic children» (406184), IENBA «Medium Crowd Walla» (867051, испанский), ibiles1 «Spoon Clinking» (506551), bbrocer «Bag Of Flour Dropped» (382642), DeltaCode «wooden-crate-impact» (667655, синтез ChipTone), kyles «wheelbarrow put down on concrete» (452665), Edulacava «Charretes passando» (453401), felix.blume «Frame seller announcing aloud in a market fair» (709283, зазывала на испанском — ритм зазываний). Перед использованием — открыть страницу и проверить поле License.

---

## 2. Технический план для Unity 6 (URP, мобильные)

### 2.1 Структура папок

```
Assets/_Project/Audio/
  LICENSES.md               ← A10: источник, автор, лицензия, дата, правки — по каждому файлу
  Mixers/
    PoshtMixer.mixer        ← один микшер, snapshots внутри
  Cues/                     ← ScriptableObject SoundCue (наборы вариантов + правила)
  Ambience/
    Outdoor/   AMB_Bazaar_Outdoor_Loop.wav, AMB_Walla_*.wav
    Dome/      AMB_Dome_Crowd_Loop.wav
    Birds/     AMB_Birds_Morning_Loop.wav, AMB_Dove_01..04.wav
    City/      AMB_City_Distant_Loop.wav
  Cart/
    Rolling/   SFX_Cart_Roll_Tile_Loop.wav, SFX_Cart_Roll_Asphalt_Loop.wav
    Squeak/    SFX_Cart_Squeak_01..05.wav
    Impacts/   SFX_Cart_Curb_01..04.wav, SFX_Cart_Grab_*.wav, SFX_Cart_SetDown_*.wav
    Rattle/    SFX_Cart_CargoRattle_Loop.wav
  Cargo/
    Melon/     SFX_Melon_Bump_01..04.wav, SFX_Melon_Roll_01.wav
    Watermelon/SFX_Watermelon_Smash_01..03.wav
    Sack/      SFX_Sack_Drop_01..03.wav
    Ceramic/   SFX_Ceramic_Clink_01..04.wav
    Cloth/     SFX_Cloth_Rustle_01..04.wav
  Voices/
    Player/    VO_Posht_01..06.wav
    NPC/       VO_NPC_Reaction_*.wav, VO_Vendor_Call_*.wav
  UI/          UI_Click_*.wav, UI_Coins_*.wav, UI_Confirm.wav, UI_Quest_New.wav, UI_Toast.wav
  Music/       MUS_Morning_Loop.ogg, MUS_Haggle_Loop.ogg, MUS_Sting_*.wav
  _Raw~/       ← оригиналы скачанных файлов (папка с «~» Unity не импортирует, в билд не попадает)
```

Именование в стиле проекта (`SM_ M_ T_ …`): `AMB_ SFX_ VO_ UI_ MUS_`. Пустые папки держим через `.keep` (правило CLAUDE.md).

**Подготовка в DAW до импорта:** обрезка, фейды, нормализация SFX до −1 dBTP, эмбиенты на ~−23 LUFS; лупы — кроссфейд хвоста в начало; экспорт WAV 16 бит 44.1/48 кГц; всё 3D — **моно** заранее.

### 2.2 Настройки импорта (платформенные override Android и iOS)

| Тип | Примеры | Load Type | Compression | Quality | Sample Rate | Каналы | Preload / Background |
|---|---|---|---|---|---|---|---|
| Музыка | MUS_*_Loop | **Streaming** | Vorbis | 40–50 % | Override 44100 | стерео | Preload off |
| Эмбиент-лупы (2D-подложка) | AMB_Bazaar_Outdoor, AMB_Dome, AMB_City | **Compressed In Memory** | Vorbis | 35–45 % | Override 32000 | стерео | Load In Background on |
| Эмбиент-эмиттеры 3D | AMB_Walla_*, AMB_Dove_* | Compressed In Memory | Vorbis | 40 % | 32000 | **Force To Mono** | Background on |
| Лупы тачки | SFX_Cart_Roll_*, Rattle | Compressed In Memory | Vorbis | 50 % | 32000 | моно | Preload on |
| Короткие SFX (< 2 с) | Squeak, Curb, Melon, Ceramic, Cloth | **Decompress On Load** | **ADPCM** | — | Override 22050–32000 | **моно** | Preload on |
| Голос «Пошт!» | VO_Posht_* | Decompress On Load | ADPCM (или Vorbis 60 %, если шипит) | — | 32000 | моно | Preload on |
| UI | UI_* | Decompress On Load | ADPCM | — | 22050 | моно (2D) | Preload on |

Примечания: ADPCM ≈ в 3.5 раза меньше PCM и почти не грузит CPU; Vorbis для всего, что длиннее ~2 с. Streaming — максимум 1–2 одновременных потока (музыка + запас), иначе на слабых Android растёт I/O.

### 2.3 AudioMixer `PoshtMixer`

```
Master
├── Music
├── Ambience
│   ├── Amb_Bed        (2D-подложки)
│   └── Amb_Emitters   (3D walla, птицы)
├── Voices
│   ├── VO_Player      («Пошт!»)
│   └── VO_NPC         (реакции, зазывалы)
├── SFX
│   ├── SFX_Cart
│   ├── SFX_Cargo
│   └── SFX_World
├── UI                 (не попадает в реверб)
└── Reverb_Return      (SFX Reverb; получает Send от Voices/SFX/Amb_Emitters)
```

- **Exposed-параметры** для настроек (U1): `MasterVol, MusicVol, AmbVol, VoiceVol, SfxVol, UiVol` (дБ, слайдер через `20*log10(v)`).
- **Ducking:** `VO_Player` → Send → `Duck Volume` на `Ambience` и `Music` (−4…−6 дБ, attack 20 мс, release 400 мс) — «Пошт!» всегда пробивает гул.

| Snapshot | Что меняется | Переход |
|---|---|---|
| `Default` (улица) | Reverb_Return почти закрыт (Send −30 дБ), Amb_Bed — уличный луп | — |
| **`UnderDome`** | Send в Reverb_Return с Voices/SFX/Emitters −6…−8 дБ; SFX Reverb: Room −800, Decay 2.8–3.5 с, Reflections −400, HF Ratio 0.6 (купол — тёплое длинное эхо); Amb_Bed: уличный луп −12 дБ, луп купола 0 дБ; лёгкий Lowpass 6–8 кГц на «далёкий город» | `TransitionTo(0.8 с)` по триггеру входа в зону |
| `Paused` | Lowpass 800 Гц на всё, кроме UI; Music −6 дБ | 0.3 с |
| `Haggle` (позже) | Ambience −8 дБ, Music → тема торга | 1.0 с |

Голосов одновременно ограничиваем: Project Settings → Audio → **Max Real Voices 24, Max Virtual Voices 64**, DSP Buffer Size **Good latency** (на Android — Best performance, если трещит).

### 2.4 Архитектура кода (без изменений кода сейчас — только план)

- Новый модуль **`Scripts/Audio` → `Posht.Audio`** (зависит только от `Posht.Core`; asmdef создаётся вместе с первым скриптом). Состав:
  - `SoundCue : ScriptableObject` — `AudioClip[] clips`, `Vector2 volume`, `Vector2 pitch`, `AudioMixerGroup group`, `float spatialBlend`, `float minInterval`, `int maxInstances`, `bool avoidRepeat`, `priority`.
  - `AudioSourcePool` — пул **16 × 3D** + **4 × 2D** `AudioSource`, заранее созданных; кража самого тихого/старого при переполнении по `priority`.
  - `AudioDirector` (MonoBehaviour) — подписки на `EventBus`, проигрывание cue, переключение snapshot'ов, эмбиент-слои.
- `EventBus` не синглтон → `AudioDirector.Init(EventBus bus, …)` вызывает **`ChorsuSceneInstaller`** (composition root), как у остальных модулей.
- **Звук тачки** — тонкий компонент `CartAudio` в `Gameplay.Cart` (рядом с `CartPhysics`): читает `ForwardSpeed`, `GroundedWheels`, `RollDeg`, держит свои 2–3 `AudioSource` с клипами и `AudioMixerGroup` напрямую (только UnityEngine) — так нет зависимости Audio → Cart и цикла.
- **Сцены генерируются кодом:** эмиттеры эмбиента, триггер-зона купола (`DomeAudioZone`: BoxCollider-trigger → snapshot `UnderDome`) и `AudioReverbZone` не ставим руками в `Chorsu.unity` — добавляем в `ChorsuGreyboxBuilder` / `ChorsuArtDresser`.

### 2.5 Привязка к игровым событиям

Существующие события (`Assets/_Project/Scripts/Core/Events/CartEvents.cs`, `PlayerEvents.cs`):

| Событие | Поля | Звук | Группа | Правила |
|---|---|---|---|---|
| `PoshtShouted` | Position, Forward, Radius | `VO_Posht_*` (2D у игрока) + через 0.2–0.6 с реакции NPC в `Radius` («Ўтинг!», «Эй!») 3D | VO_Player / VO_NPC | cooldown 0.4 с; не повторять последний вариант; pitch 0.96–1.04; duck эмбиента. **Голос — от этого события, не от `PlayerButtonPressed`** |
| `CargoBruised` | ItemId, Position, Damage 0..1 | по материалу товара: дыня → `SFX_Melon_Bump`, керамика → `SFX_Ceramic_Clink`, мешок → `SFX_Sack`, ткань → `SFX_Cloth` | SFX_Cargo | громкость `Lerp(0.35, 1, Damage)`; Damage > 0.6 → «тяжёлый» вариант; pitch 0.9–1.1; minInterval 0.08 с на предмет; maxInstances 4 |
| `CargoSpilled` | ItemId, Position | дыня/арбуз → `SFX_Watermelon_Smash` или глухой удар + `SFX_Melon_Roll`; керамика → бьющаяся посуда; мешок → плюх | SFX_Cargo | 3D в Position; maxInstances 3; подсказка наставника — отдельно |
| `CartHarnessChanged` | Harnessed, BrokeAway | Harnessed=true → хват ручек (`metalLatch`/деревянный клац); false → опускание (`SFX_Cart_SetDown`); **BrokeAway=true** → резкий скрип + удар + усиление лупа качения | SFX_Cart | BrokeAway — priority высокий |
| `CartDelivered` | Count, Damaged | `UI_Coins` + `UI_Confirm` (Damaged=0) / приглушённый вариант (Damaged>0) | UI | 2D |
| `HintMessage` | Text | мягкий `UI_Toast` | UI | minInterval 1 с |
| `PlayerButtonPressed` | Button | `UI_Click` (тихий тактильный клик) | UI | Posht-кнопка — только клик, голос от `PoshtShouted` |

**Непрерывные параметры тачки** (`CartPhysics`, читает `CartAudio` каждый кадр):

| Параметр | Что управляет |
|---|---|
| `abs(ForwardSpeed)` | Луп качения: громкость `InverseLerp(0.15, 3.5, v)` (сглаживание 0.1 с), pitch 0.85 → 1.15. Луп дребезга груза — с 1.5 м/с |
| угол поворота колеса (`_spin`, нужен публичный геттер) | Скрип `SFX_Cart_Squeak_*` раз в оборот с вероятностью 0.6, pitch от скорости — «скрип-скрип» синхронно с колесом |
| `GroundedWheels` | 0 → луп качения в ноль; переход 0 → 2 → удар «приземления» (громкость от вертикальной скорости) |
| `RollDeg` | |крен| > 15° → усиливаем дребезг груза и скрип (тачка вот-вот опрокинется) |

**Предлагаемые новые события** (код не меняю — для задачи A1/A3/A7):

| Событие | Поля | Зачем |
|---|---|---|
| `CartBumped` | Position, Impulse | удар о бордюр/столб: громкость и вариант по импульсу из `OnCollisionEnter` тачки |
| `CartSurfaceChanged` | Surface (Tile/Asphalt/Dirt/Wood) | смена лупа качения (A3 «разные покрытия») |
| `AudioZoneChanged` | Zone (Street/Dome/…) | snapshot `UnderDome`; можно и чистым триггером без шины |
| `CoinsEarned` / `ReputationChanged` / `QuestStarted` | Amount / Delta / QuestId | монеты, рост обрў, «новое задание» (A7) |

### 2.6 Вариативность и пул

- Каждый SoundCue: **3–5 вариантов** клипа, `avoidRepeat` (не тот же, что прошлый), **pitch ±4–10 %** (голос ±4 %, дерево/дыни ±10 %), **volume −3…0 дБ** случайно.
- Ограничения: `minInterval` (анти-пулемёт при тряске), `maxInstances` на cue, общий пул 16 3D-источников, кража по `priority` (голос игрока > тачка > товар > walla).
- 3D: `spatialBlend 1`, Logarithmic rolloff, minDistance 1.5 м, maxDistance 25 м (walla 35 м), `dopplerLevel 0`.
- Эмбиент: 2D-подложка (луп) + 6–10 3D-эмиттеров walla/зазывал по рядам, случайный старт `time` у лупов, одноразовые вставки (горлица, далёкий сигнал машины) раз в 8–25 с.

### 2.7 Бюджет памяти (цель ≤ 15 МБ аудио в APK)

| Группа | Состав | Длительность | Сжатие | Оценка в APK |
|---|---|---|---|---|
| Эмбиент-лупы | улица, купол, птицы, город | 4 × ~45–60 с стерео | Vorbis 40 %, 32 кГц | ~2.4 МБ |
| Walla/эмиттеры | 4–6 лупов моно | ~6 × 20 с | Vorbis 40 % | ~0.6 МБ |
| Тачка | 2 лупа + ~15 one-shot | ~30 с суммарно, моно | Vorbis/ADPCM | ~0.6 МБ |
| Товар | ~25 one-shot | ~25 с, моно | ADPCM 32 кГц | ~0.4 МБ |
| Голоса | 6 «Пошт!» + 20 реплик NPC | ~40 с, моно | ADPCM / Vorbis | ~0.6 МБ |
| UI | ~15 | ~8 с | ADPCM 22 кГц | ~0.1 МБ |
| Музыка | 2 лупа × 2.5 мин + 3 стинга | ~5.5 мин стерео | Vorbis 40–50 % | ~4.5–5.5 МБ |
| **Итого** | | | | **≈ 9–10 МБ** (запас ~5 МБ) |

Проверка: после сборки — Build Report (Editor.log, раздел Audio) и Memory Profiler на устройстве (Android low-end). В RAM: Streaming-музыка ~200 КБ буфера, Compressed In Memory держит сжатые данные, Decompress On Load — PCM (поэтому только короткие).

---

## 3. Что скачать в первую очередь (минимальный рабочий набор)

13 файлов — покрывают A2 (улица, купол, птицы), A3, A4, A5-заглушку, A7. Все — **CC0, проверено на странице**. Для Freesound нужен аккаунт продюсера.

| # | Кат. | Файл | URL | Лицензия | Размер оригинала | Во что превратится |
|---|---|---|---|---|---|---|
| 1 | A2 | turkish_bazaar.wav (spidervis) | https://freesound.org/people/spidervis/sounds/406128/ | CC0 | 13.6 MB | AMB_Bazaar_Outdoor_Loop |
| 2 | A2 | Grand Bazaar, Istanbul.m4a (sctang) | https://freesound.org/people/sctang/sounds/424837/ | CC0 | 0.54 MB | AMB_Dome_Crowd_Loop |
| 3 | A2 | House sparrow.wav (BeeProductive) | https://freesound.org/people/BeeProductive/sounds/383160/ | CC0 | 17.1 MB | AMB_Birds_Morning_Loop (+ фон машин = далёкий город) |
| 4 | A2 | Cukrowka.WAV (Karola3206) | https://freesound.org/people/Karola3206/sounds/516091/ | CC0 | 2.3 MB | AMB_Dove_01..04 |
| 5 | A3 | Cart_Rolling.wav (Feedbackdesignz) | https://freesound.org/people/Feedbackdesignz/sounds/193598/ | CC0 | 2.6 MB | SFX_Cart_Roll_Tile/Asphalt_Loop |
| 6 | A3/A4/A7 | Kenney RPG Audio (zip, 50 OGG) | https://opengameart.org/content/50-rpg-sound-effects | CC0 | 0.69 MB | Squeak, Grab, Cloth, Coins (по тегам creak/metal/cloth/coin; имена сверить) |
| 7 | A3 | box.wav (1urker) | https://freesound.org/people/1urker/sounds/456977/ | CC0 | 2.4 MB | SFX_Cart_Curb_01..04, тяжёлый стук груза |
| 8 | A4 | watermelon.ogg (pbimal) | https://freesound.org/people/pbimal/sounds/646778/ | CC0 | 0.01 MB | SFX_Melon_Bump (питч-варианты) |
| 9 | A4 | watermelon drop and squelch (MaddieCooper) | https://freesound.org/people/MaddieCooper/sounds/739187/ | CC0 | 5.2 MB | SFX_Watermelon_Smash, глухие падения |
| 10 | A4 | paperrustle.wav (j1987) | https://freesound.org/people/j1987/sounds/178839/ | CC0 | 2.4 MB | SFX_Sack_Drop |
| 11 | A4 | Amphora - Hitting jar & wooden lid (Vrymaa) | https://freesound.org/people/Vrymaa/sounds/770042/ | CC0 | 1.2 MB | SFX_Ceramic_Clink |
| 12 | A5 | HEY VERY LOW 4.WAV (metrostock99) | https://freesound.org/people/metrostock99/sounds/345083/ | CC0 | 0.10 MB | VO_Posht заглушка (до записи актёра) |
| 13 | A7 | Kenney Interface Sounds (zip, OGG) | https://opengameart.org/content/interface-sounds | CC0 | 0.83 MB | UI_Click, UI_Confirm, UI_Toast, UI_Quest_New |

**Итого к скачиванию: ≈ 49 МБ оригиналов** (13 файлов; почти весь вес — WAV 24 бит, №1 и №3 = 30.7 МБ). Лежат в `Audio/_Raw~/`, в APK не попадают.
**Ожидаемый вклад в APK после обрезки и сжатия: ≈ 3–3.5 МБ** (из бюджета 15 МБ).

Вторая очередь (по отдельному разрешению): Sonicquinn wooden cart (16.3 MB), felix.blume ox cart (16.6 MB), ali.g Bird market Tashkent (2.2 MB), tferrino city dawn (73.9 MB), LG Zollverein hall (34.2 MB), KEDR honey market — фрагменты (170.8 MB), ValentinPetiteau hey (4.6 MB), Qvantor Task Complete Pop (0.2 MB), Kenney Impact Sounds, OGA Desert Travel Loop (0.5 MB, заглушка музыки).

---

## 4. Чего нет в CC0 и чем заменить

| Нужное | Статус | Замена |
|---|---|---|
| Выкрик «Пошт!» | Нет | Запись актёра (носитель языка, релиз на голос), 15–20 дублей разных эмоций |
| Зазывания на узбекском/таджикском | Нет | Актёры (3–4 голоса) или своя полевая запись на Чорсу (только неразборчивый гул); русская walla — KEDR (A6-1) |
| Музыка с дутаром/дойрой | Нет (только полевые записи с риском прав исполнителей) | Композитор; до него — CC0-заглушки с OGA (A8-1…A8-3) |
| Гул под среднеазиатским куполом | Нет | Grand Bazaar (A2-6) + snapshot `UnderDome` с реверберацией в микшере; опция — LG Essen Halle (A2-7) |
| Качение именно деревянного колеса по плитке | Нет точного | Слой: Feedbackdesignz (плитка) + Kenney creak (дерево) + Sonicquinn; лучше — foley-сессия с настоящей тачкой (30 мин записи на телефон/рекордер) |
| Удар деревянной тачки о бордюр | Нет точного | 1urker crate→asphalt + Kenney impactWood; foley-сессия |

## 5. Следующие шаги

1. Продюсер утверждает список §3 и разрешает скачивание (аккаунт Freesound).
2. Скачанные оригиналы → `Audio/_Raw~/`; сразу запись в `Audio/LICENSES.md` (A10).
3. Обработка в DAW → импорт по §2.2 → микшер §2.3.
4. Код: модуль `Posht.Audio` + `CartAudio` + подключение в `ChorsuSceneInstaller`; зона купола — в `ChorsuGreyboxBuilder`.
5. Параллельно: бриф композитору (A8) и кастинг голоса «Пошт!» (A5/A6).
