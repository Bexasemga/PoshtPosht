# Лист для диктофона

Сейчас все реплики в игре синтезированы: издалека и в толпе это незаметно, вблизи слышно. Живой голос лучше любого синтеза, поэтому каждую фразу можно заменить своей записью.

**Как записать**
1. Тихая комната с мягкой мебелью, диктофон в 20–30 см от рта, чуть сбоку. Выкрики — в 60–80 см, чтобы запись не хрипела.
2. Каждую фразу 2–4 раза по-разному. Между повторами — секунда тишины.
3. Один повтор — один файл WAV, 44,1 или 48 кГц. Тишину по краям обрезать. Громкость выравнивать не нужно: игра сама приведёт запись к общей.
4. Имя файла — из таблицы, номер варианта с нуля: `v_kelingkelingarzon_man2_0.wav`, `v_kelingkelingarzon_man2_1.wav`…
5. Положить в `Assets/_Project/Resources/Audio/rec/`. Больше ничего делать не нужно: своя запись главнее готовой.

Говорить могут три-четыре человека: один мужчина закроет «мужчину», «помоложе» и «баса», если менять голос. Порядок важности — сверху вниз.

## 1. «Пошт!» героя — звучит чаще всего
Имя файла: `v_player_posht_0…5.wav`

| Фраза | Как |
|---|---|
| Posht! | коротко и бодро |
| Posht, posht! | громко, на ходу |
| Posht! Posht! | протяжно, издалека |
| Posht-posht! | коротко и бодро |
| Yo'l bering, posht! | громко, на ходу |
| Posht! | протяжно, издалека |

## 2. Возгласы толпы и Ойбека
Манера: с чувством.

| Фраза | Перевод | Кто говорит | Имя файла |
|---|---|---|---|
| Voy, sekinroq! | Ой, потише! | мужчина, мужчина помоложе (Ойбек), старик, женщина, бабушка, мальчик, девочка | `v_voysekinroq_{man,man2,old,woman,granny,boy,girl}_0.wav` |
| Shoshma, uka! | Не спеши, ука! | мужчина, мужчина помоложе (Ойбек), старик, женщина, бабушка, мальчик, девочка | `v_shoshmauka_{man,man2,old,woman,granny,boy,girl}_0.wav` |
| Qayoqqa shoshyapsan? | Куда торопишься? | мужчина, мужчина помоложе (Ойбек), старик, женщина, бабушка, мальчик, девочка | `v_qayoqqashoshyapsan_{man,man2,old,woman,granny,boy,girl}_0.wav` |
| Ehtiyot bo'l! | Осторожно! | мужчина, мужчина помоложе (Ойбек), старик, женщина, бабушка, мальчик, девочка | `v_ehtiyotbol_{man,man2,old,woman,granny,boy,girl}_0.wav` |
| Ha, o'tib ol, o'tib ol… | Да проезжай уж… | мужчина, мужчина помоложе (Ойбек), старик, женщина, бабушка, мальчик, девочка | `v_haotibolotibol_{man,man2,old,woman,granny,boy,girl}_0.wav` |
| Qulog'im bitdi-ku! | Оглушил же! | мужчина, мужчина помоложе (Ойбек), старик, женщина, бабушка, мальчик, девочка | `v_qulogimbitdiku_{man,man2,old,woman,granny,boy,girl}_0.wav` |
| Voy, pomidorlarim! | Ой, мои помидоры! | мужчина, старик, женщина, бабушка | `v_voypomidorlarim_{man,old,woman,granny}_0.wav` |
| Olmalarim tushdi! | Яблоки рассыпались! | мужчина, старик, женщина, бабушка | `v_olmalarimtushdi_{man,old,woman,granny}_0.wav` |
| Ey, sumkam! | Эй, моя сумка! | мужчина, старик, женщина, бабушка | `v_eysumkam_{man,old,woman,granny}_0.wav` |
| Shu yerga! | Сюда! | мужчина, старик, женщина, бабушка | `v_shuyerga_{man,old,woman,granny}_0.wav` |
| Eh, ezilib ketdi… | Эх, помялось… | мужчина, старик, женщина, бабушка | `v_ehezilibketdi_{man,old,woman,granny}_0.wav` |
| Rahmat, uka! Mana, ol. | Спасибо, ука! Вот, держи. | мужчина, старик, женщина, бабушка | `v_rahmatukamanaol_{man,old,woman,granny}_0.wav` |
| Uka, bu qovunni qo'shnimga olib bor! | Ука, отнеси эту дыню соседу! | мужчина, старик, женщина, бабушка | `v_ukabuqovunniqoshnimgaolibbor_{man,old,woman,granny}_0.wav` |
| Birinchi men keldim! | Я первый! | мужчина помоложе (Ойбек) | `v_birinchimenkeldim_man2_0.wav` |
| Choyni qo'ydim, kel! | Чай поставил, приходи! | мужчина помоложе (Ойбек) | `v_choyniqoydimkel_man2_0.wav` |
| Qani, do'stim, bo'l! | Ну же, друг, давай! | мужчина помоложе (Ойбек) | `v_qanidostimbol_man2_0.wav` |
| Sekin ekansan! | Медленный ты! | мужчина помоложе (Ойбек) | `v_sekinekansan_man2_0.wav` |
| Yetolmaysan, uka! | Не догонишь, ука! | мужчина помоложе (Ойбек) | `v_yetolmaysanuka_man2_0.wav` |
| Ey! | Эй! | все девять голосов | `v_ey_{man,man2,big,old,woman,woman2,granny,boy,girl}_0.wav` |
| Voy! | Ой! | все девять голосов | `v_voy_{man,man2,big,old,woman,woman2,granny,boy,girl}_0.wav` |
| Obbo! | Ну и ну! | все девять голосов | `v_obbo_{man,man2,big,old,woman,woman2,granny,boy,girl}_0.wav` |

## 3. Выкрики продавцов
Манера: нараспев, на весь ряд.

| Фраза | Перевод | Кто говорит | Имя файла |
|---|---|---|---|
| Keling, keling! Arzon! | Подходите! Дёшево! | мужчина помоложе (Ойбек), крупный мужчина, бас, старик, женщина, женщина звонче | `v_kelingkelingarzon_{man2,big,old,woman,woman2}_0.wav` |
| Qovun shirin, asaldek! | Дыня сладкая, как мёд! | мужчина помоложе (Ойбек), крупный мужчина, бас, старик, женщина, женщина звонче | `v_qovunshirinasaldek_{man2,big,old,woman,woman2}_0.wav` |
| Ko'ring, tatib ko'ring! | Смотрите, пробуйте! | мужчина помоложе (Ойбек), крупный мужчина, бас, старик, женщина, женщина звонче | `v_koringtatibkoring_{man2,big,old,woman,woman2}_0.wav` |
| Narxi joyida, aka! | Цена хорошая, ака! | мужчина помоложе (Ойбек), крупный мужчина, бас, старик, женщина, женщина звонче | `v_narxijoyidaaka_{man2,big,old,woman,woman2}_0.wav` |
| Yangi uzilgan! | Только с грядки! | мужчина помоложе (Ойбек), крупный мужчина, бас, старик, женщина, женщина звонче | `v_yangiuzilgan_{man2,big,old,woman,woman2}_0.wav` |
| Bugun chegirma! | Сегодня скидка! | мужчина помоложе (Ойбек), крупный мужчина, бас, старик, женщина, женщина звонче | `v_bugunchegirma_{man2,big,old,woman,woman2}_0.wav` |
| Ertalab arzon! | С утра дешевле! | мужчина помоложе (Ойбек), крупный мужчина, бас, старик, женщина, женщина звонче | `v_ertalabarzon_{man2,big,old,woman,woman2}_0.wav` |
| Optomga keling! | Оптом — сюда! | мужчина помоложе (Ойбек), крупный мужчина, бас, старик, женщина, женщина звонче | `v_optomgakeling_{man2,big,old,woman,woman2}_0.wav` |
| Yopamiz! Ertaga keling! | Закрываемся! Приходите завтра! | мужчина помоложе (Ойбек), крупный мужчина, бас, старик, женщина, женщина звонче | `v_yopamizertagakeling_{man2,big,old,woman,woman2}_0.wav` |
| Yangi qo'y go'shti! | Свежая баранина! | мужчина помоложе (Ойбек), старик, женщина | `v_yangiqoygoshti_{man2,old,woman}_0.wav` |
| Ko'p gapirma, ol! | Не болтай, бери! | мужчина помоложе (Ойбек), старик, женщина | `v_kopgapirmaol_{man2,old,woman}_0.wav` |
| Suyagi yo'q, toza go'sht! | Без костей, чистое мясо! | мужчина помоложе (Ойбек), старик, женщина | `v_suyagiyoqtozagosht_{man2,old,woman}_0.wav` |
| Kazi, qarta, kolbasa! | Казы, карта, колбаса! | мужчина помоложе (Ойбек), старик, женщина | `v_kaziqartakolbasa_{man2,old,woman}_0.wav` |
| Tovuq, jo'ja, bedana! | Курица, цыплята, перепёлки! | мужчина помоложе (Ойбек), старик, женщина | `v_tovuqjojabedana_{man2,old,woman}_0.wav` |
| Baliq! Tirik baliq! | Рыба! Живая рыба! | мужчина помоложе (Ойбек), старик, женщина | `v_baliqtirikbaliq_{man2,old,woman}_0.wav` |
| Issiq kabob, aka! | Горячий кебаб, ака! | мужчина помоложе (Ойбек), старик, женщина | `v_issiqkabobaka_{man2,old,woman}_0.wav` |
| Qatiq, suzma, qaymoq! | Катык, сузьма, сливки! | мужчина помоложе (Ойбек), старик, женщина | `v_qatiqsuzmaqaymoq_{man2,old,woman}_0.wav` |
| Sovuq, yangi! | Холодное, свежее! | мужчина помоложе (Ойбек), старик, женщина | `v_sovuqyangi_{man2,old,woman}_0.wav` |
| Muzqaymoq, muzqaymoq! | Мороженое, мороженое! | мужчина помоложе (Ойбек), старик, женщина | `v_muzqaymoqmuzqaymoq_{man2,old,woman}_0.wav` |
| Sut! Yangi sog'ilgan! | Молоко! Только что надоено! | мужчина помоложе (Ойбек), старик, женщина | `v_sutyangisogilgan_{man2,old,woman}_0.wav` |
| Pishloq, tatib ko'ring! | Сыр, попробуйте! | мужчина помоложе (Ойбек), старик, женщина | `v_pishloqtatibkoring_{man2,old,woman}_0.wav` |
| Uy tuxumi, toza! | Домашние яйца, чистые! | мужчина помоложе (Ойбек), старик, женщина | `v_uytuxumitoza_{man2,old,woman}_0.wav` |
| Tog' asali, shifo! | Горный мёд — лекарство! | мужчина помоложе (Ойбек), старик, женщина | `v_togasalishifo_{man2,old,woman}_0.wav` |
| Issiq non, tandirdan! | Горячая лепёшка из тандыра! | мужчина помоложе (Ойбек), старик, женщина | `v_issiqnontandirdan_{man2,old,woman}_0.wav` |
| Muzlatilgan, arzon! | Замороженное, дёшево! | мужчина помоложе (Ойбек), старик, женщина | `v_muzlatilganarzon_{man2,old,woman}_0.wav` |
| Hammasi bor, keling! | Всё есть, подходите! | мужчина помоложе (Ойбек), старик, женщина | `v_hammasiborkeling_{man2,old,woman}_0.wav` |
| Tuzlama, achchiq! | Соленья, острые! | мужчина помоложе (Ойбек), старик, женщина | `v_tuzlamaachchiq_{man2,old,woman}_0.wav` |
| Issiq non, non! | Горячие лепёшки! | мужчина, старик, женщина, женщина звонче | `v_issiqnonnon_{man,old,woman,woman2}_0.wav` |
| Non keling! | За хлебом сюда! | мужчина помоложе (Ойбек), крупный мужчина, бас, женщина, женщина звонче | `v_nonkeling_{man2,big,woman,woman2}_0.wav` |
| Olma, anor! | Яблоки, гранаты! | мужчина, старик, женщина, женщина звонче | `v_olmaanor_{man,old,woman,woman2}_0.wav` |
| Uzum, shirin uzum! | Виноград, сладкий виноград! | мужчина помоложе (Ойбек), крупный мужчина, бас, женщина, женщина звонче | `v_uzumshirinuzum_{man2,big,woman,woman2}_0.wav` |
| Qovun, asaldek! | Дыня как мёд! | мужчина, старик, женщина, женщина звонче | `v_qovunasaldek_{man,old,woman,woman2}_0.wav` |
| Pomidor yangi! | Свежие помидоры! | мужчина помоложе (Ойбек), крупный мужчина, бас, женщина, женщина звонче | `v_pomidoryangi_{man2,big,woman,woman2}_0.wav` |
| Zira, murch, zira! | Зира, перец! | мужчина, старик, женщина, женщина звонче | `v_ziramurchzira_{man,old,woman,woman2}_0.wav` |
| Mayiz, turshak! | Изюм, курага! | мужчина помоложе (Ойбек), крупный мужчина, бас, женщина, женщина звонче | `v_mayizturshak_{man2,big,woman,woman2}_0.wav` |
| Adras, atlas! | Адрас, атлас! | мужчина, старик, женщина, женщина звонче | `v_adrasatlas_{man,old,woman,woman2}_0.wav` |
| Asal, toza asal! | Мёд, чистый мёд! | мужчина помоложе (Ойбек), крупный мужчина, бас, женщина, женщина звонче | `v_asaltozaasal_{man2,big,woman,woman2}_0.wav` |
| Go'sht, yangi go'sht! | Мясо, свежее мясо! | мужчина, старик, женщина, женщина звонче | `v_goshtyangigosht_{man,old,woman,woman2}_0.wav` |
| Qatiq, qaymoq! | Катык, сливки! | мужчина помоложе (Ойбек), крупный мужчина, бас, женщина, женщина звонче | `v_qatiqqaymoq_{man2,big,woman,woman2}_0.wav` |
| Shashlik keling! | Шашлык, подходите! | мужчина, старик, женщина, женщина звонче | `v_shashlikkeling_{man,old,woman,woman2}_0.wav` |
| Somsa, issiq somsa! | Самса, горячая самса! | мужчина помоложе (Ойбек), крупный мужчина, бас, женщина, женщина звонче | `v_somsaissiqsomsa_{man2,big,woman,woman2}_0.wav` |
| Osh tayyor! | Плов готов! | мужчина, старик, женщина, женщина звонче | `v_oshtayyor_{man,old,woman,woman2}_0.wav` |
| Ko'k choy! | Зелёный чай! | мужчина помоложе (Ойбек), крупный мужчина, бас, женщина, женщина звонче | `v_kokchoy_{man2,big,woman,woman2}_0.wav` |
| Gul oling, gul! | Берите цветы! | мужчина, старик, женщина, женщина звонче | `v_gulolinggul_{man,old,woman,woman2}_0.wav` |
| Keling, keling! | Подходите! | мужчина помоложе (Ойбек), крупный мужчина, бас, женщина, женщина звонче | `v_kelingkeling_{man2,big,woman,woman2}_0.wav` |
| Arzon, arzon! | Дёшево! | мужчина, старик, женщина, женщина звонче | `v_arzonarzon_{man,old,woman,woman2}_0.wav` |
| Marhamat! | Пожалуйста! | мужчина помоложе (Ойбек), крупный мужчина, бас, женщина, женщина звонче | `v_marhamat_{man2,big,woman,woman2}_0.wav` |
| Tarvuz, qip-qizil tarvuz! | Арбуз, красный-красный! | мужчина, старик, женщина, женщина звонче | `v_tarvuzqipqiziltarvuz_{man,old,woman,woman2}_0.wav` |
| Bodring, sabzi, karam! | Огурцы, морковь, капуста! | мужчина помоложе (Ойбек), крупный мужчина, бас, женщина, женщина звонче | `v_bodringsabzikaram_{man2,big,woman,woman2}_0.wav` |
| Anjir, shaftoli! | Инжир, персики! | мужчина, старик, женщина, женщина звонче | `v_anjirshaftoli_{man,old,woman,woman2}_0.wav` |
| Do'ppi, do'ppi! | Тюбетейки! | мужчина помоложе (Ойбек), крупный мужчина, бас, женщина, женщина звонче | `v_doppidoppi_{man2,big,woman,woman2}_0.wav` |
| Pichoq, Chust pichog'i! | Ножи из Чуста! | мужчина, старик, женщина, женщина звонче | `v_pichoqchustpichogi_{man,old,woman,woman2}_0.wav` |
| Rayhon, xushbo'y rayhon! | Душистый райхон! | мужчина помоложе (Ойбек), крупный мужчина, бас, женщина, женщина звонче | `v_rayhonxushboyrayhon_{man2,big,woman,woman2}_0.wav` |

## 4. Покупатели и короткие слова
Манера: обычным голосом.

| Фраза | Перевод | Кто говорит | Имя файла |
|---|---|---|---|
| Bugunga yetar. | На сегодня хватит. | мужчина помоложе (Ойбек), крупный мужчина, бас, старик, женщина, женщина звонче | `v_bugungayetar_{man2,big,old,woman,woman2}_0.wav` |
| Qancha turadi? | Сколько стоит? | мужчина, мужчина помоложе (Ойбек), старик, женщина, бабушка | `v_qanchaturadi_{man,man2,old,woman,granny}_0.wav` |
| Qimmat-ku! | Дорого же! | мужчина, мужчина помоложе (Ойбек), старик, женщина, бабушка | `v_qimmatku_{man,man2,old,woman,granny}_0.wav` |
| Ozgina tushiring! | Скиньте чуть-чуть! | мужчина, мужчина помоложе (Ойбек), старик, женщина, бабушка | `v_ozginatushiring_{man,man2,old,woman,granny}_0.wav` |
| Assalomu alaykum! | Здравствуйте! | мужчина, мужчина помоложе (Ойбек), старик, женщина, бабушка | `v_assalomualaykum_{man,man2,old,woman,granny}_0.wav` |
| Yaxshimisiz? | Как поживаете? | мужчина, мужчина помоложе (Ойбек), старик, женщина, бабушка | `v_yaxshimisiz_{man,man2,old,woman,granny}_0.wav` |
| Bir kilo bering. | Дайте килограмм. | мужчина, мужчина помоложе (Ойбек), старик, женщина, бабушка | `v_birkilobering_{man,man2,old,woman,granny}_0.wav` |
| Salom! | Привет! | все девять голосов | `v_salom_{man,man2,big,old,woman,woman2,granny,boy,girl}_0.wav` |
| Rahmat! | Спасибо! | все девять голосов | `v_rahmat_{man,man2,big,old,woman,woman2,granny,boy,girl}_0.wav` |
| Xo'p! | Хорошо! | все девять голосов | `v_xop_{man,man2,big,old,woman,woman2,granny,boy,girl}_0.wav` |
| Mayli. | Ладно. | все девять голосов | `v_mayli_{man,man2,big,old,woman,woman2,granny,boy,girl}_0.wav` |
| Yo'q, yo'q! | Нет-нет! | все девять голосов | `v_yoqyoq_{man,man2,big,old,woman,woman2,granny,boy,girl}_0.wav` |
| Ha. | Да. | все девять голосов | `v_ha_{man,man2,big,old,woman,woman2,granny,boy,girl}_0.wav` |

## 5. Крики
Манера: крикнуть.

| Фраза | Перевод | Кто говорит | Имя файла |
|---|---|---|---|
| Gol! | Гол! | мальчик, девочка | `v_gol_{boy,girl}_0.wav` |
| Pas ber! | Пас! | мальчик, девочка | `v_pasber_{boy,girl}_0.wav` |
| Bu yoqqa! | Сюда! | мальчик, девочка | `v_buyoqqa_{boy,girl}_0.wav` |
| Yo'l bering! | Дорогу! | мужчина | `v_yolbering_man_0.wav` |

## 6. Метро — спокойный женский голос
| Фраза | Перевод | Имя файла |
|---|---|---|
| Ehtiyot bo‘ling, eshiklar yopiladi. | Осторожно, двери закрываются. | `metro_doors_0.wav` |
| Chorsu bekati. | Станция «Чорсу». | `metro_chorsu_0.wav` |
| Anhor bog‘i bekati. | Станция «Парк Анхор». | `metro_anhor_0.wav` |
| Keyingi bekat — Chorsu. | Следующая станция — «Чорсу». | `metro_next_chorsu_0.wav` |
| Keyingi bekat — Anhor bog‘i. | Следующая станция — «Парк Анхор». | `metro_next_anhor_0.wav` |

## 7. Радио в машине — ведущая и ведущий
Одним файлом `radio_talk_0.wav`, около 40 с, должно спокойно идти по кругу.

1. Она: Assalomu alaykum, aziz tinglovchilar, to‘lqinda «Bozor xabar».
2. Он: Bugun Chorsuda qovun shirin, uzum yangi, non issiq.
3. Она: Ob-havo: kunduzi quyoshli, kechqurun salqin.
4. Он: Yo‘lda ehtiyot bo‘ling, aravaga yo‘l bering!
5. Она: Rahmat, endi esa musiqa.

## 8. Живые звуки базара — если будете на Чорсу с диктофоном
Каждый по минуте, без музыки из колонок и без разговора рядом.

| Что | Где встать | Имя файла |
|---|---|---|
| Гул под куполом | середина зала, первый этаж | `bed_dome_0.wav` (стерео) |
| Улица у рядов | между рядами, 11 утра | `bed_street_0.wav` (стерео) |
| Тачка по плитке | идти рядом с тачкой, диктофон у колеса | `cart_tile_0.wav` |
| Тачка по асфальту | то же | `cart_asphalt_0.wav` |
| Тандыр, снимают лепёшки | в метре от печи | `bread_slap_0.wav` |
| Молот кузнеца | в двух метрах | `hammer_iron_0.wav` |

Фоны и тачка идут по кругу: начало и конец должны звучать одинаково.
