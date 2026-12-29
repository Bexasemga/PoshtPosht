# Все реплики игры. Имя звука: v_<буквы фразы без знаков>_<кто>. Живая запись с тем же именем в Resources/Audio/Rec заменяет синтез (Docs/VOICE_SHEET.md).
import re
def slug(t): return re.sub('[^a-z]', '', t.lower())
ALL = ('man', 'man2', 'big', 'old', 'woman', 'woman2', 'granny', 'boy', 'girl')
# (фраза, перевод, манера, кто говорит)
LINES = [
    # толпе кричат «Пошт!», а она отвечает
    *[(u, r, 'exclaim', ('man', 'man2', 'old', 'woman', 'granny', 'boy', 'girl')) for u, r in (('Voy, sekinroq!', 'Ой, потише!'), ('Shoshma, uka!', 'Не спеши, ука!'), ('Qayoqqa shoshyapsan?', 'Куда торопишься?'), ("Ehtiyot bo'l!", 'Осторожно!'), ("Ha, o'tib ol, o'tib ol…", 'Да проезжай уж…'), ("Qulog'im bitdi-ku!", 'Оглушил же!'))],
    *[(u, r, 'exclaim', ('man', 'old', 'woman', 'granny')) for u, r in (('Voy, pomidorlarim!', 'Ой, мои помидоры!'), ('Olmalarim tushdi!', 'Яблоки рассыпались!'), ('Ey, sumkam!', 'Эй, моя сумка!'))],
    # продавцы
    *[(u, r, 'cry', ('man2', 'big', 'old', 'woman', 'woman2')) for u, r in (('Keling, keling! Arzon!', 'Подходите! Дёшево!'), ('Qovun shirin, asaldek!', 'Дыня сладкая, как мёд!'), ("Ko'ring, tatib ko'ring!", 'Смотрите, пробуйте!'), ('Narxi joyida, aka!', 'Цена хорошая, ака!'), ('Yangi uzilgan!', 'Только с грядки!'), ('Bugun chegirma!', 'Сегодня скидка!'), ('Ertalab arzon!', 'С утра дешевле!'), ('Optomga keling!', 'Оптом — сюда!'), ('Yopamiz! Ertaga keling!', 'Закрываемся! Приходите завтра!'))],
    ('Bugunga yetar.', 'На сегодня хватит.', 'say', ('man2', 'big', 'old', 'woman', 'woman2')),
    *[(u, r, 'cry', ('man2', 'old', 'woman')) for u, r in (("Yangi qo'y go'shti!", 'Свежая баранина!'), ("Ko'p gapirma, ol!", 'Не болтай, бери!'), ("Suyagi yo'q, toza go'sht!", 'Без костей, чистое мясо!'), ('Kazi, qarta, kolbasa!', 'Казы, карта, колбаса!'), ("Tovuq, jo'ja, bedana!", 'Курица, цыплята, перепёлки!'), ('Baliq! Tirik baliq!', 'Рыба! Живая рыба!'), ('Issiq kabob, aka!', 'Горячий кебаб, ака!'), ('Qatiq, suzma, qaymoq!', 'Катык, сузьма, сливки!'), ('Sovuq, yangi!', 'Холодное, свежее!'), ('Muzqaymoq, muzqaymoq!', 'Мороженое, мороженое!'), ("Sut! Yangi sog'ilgan!", 'Молоко! Только что надоено!'), ("Pishloq, tatib ko'ring!", 'Сыр, попробуйте!'), ('Uy tuxumi, toza!', 'Домашние яйца, чистые!'), ("Tog' asali, shifo!", 'Горный мёд — лекарство!'), ('Issiq non, tandirdan!', 'Горячая лепёшка из тандыра!'), ('Muzlatilgan, arzon!', 'Замороженное, дёшево!'), ('Hammasi bor, keling!', 'Всё есть, подходите!'), ('Tuzlama, achchiq!', 'Соленья, острые!'))],
    # выкрики рядов нараспев, по товару
    *[(u, r, 'cry', ('man2', 'big', 'woman', 'woman2') if k % 2 else ('man', 'old', 'woman', 'woman2')) for k, (u, r) in enumerate((('Issiq non, non!', 'Горячие лепёшки!'), ('Non keling!', 'За хлебом сюда!'), ('Olma, anor!', 'Яблоки, гранаты!'), ('Uzum, shirin uzum!', 'Виноград, сладкий виноград!'), ('Qovun, asaldek!', 'Дыня как мёд!'), ('Pomidor yangi!', 'Свежие помидоры!'), ('Zira, murch, zira!', 'Зира, перец!'), ('Mayiz, turshak!', 'Изюм, курага!'), ('Adras, atlas!', 'Адрас, атлас!'), ('Asal, toza asal!', 'Мёд, чистый мёд!'), ("Go'sht, yangi go'sht!", 'Мясо, свежее мясо!'), ('Qatiq, qaymoq!', 'Катык, сливки!'), ('Shashlik keling!', 'Шашлык, подходите!'), ('Somsa, issiq somsa!', 'Самса, горячая самса!'), ('Osh tayyor!', 'Плов готов!'), ("Ko'k choy!", 'Зелёный чай!'), ('Gul oling, gul!', 'Берите цветы!'), ('Keling, keling!', 'Подходите!'), ('Arzon, arzon!', 'Дёшево!'), ('Marhamat!', 'Пожалуйста!'), ('Tarvuz, qip-qizil tarvuz!', 'Арбуз, красный-красный!'), ('Bodring, sabzi, karam!', 'Огурцы, морковь, капуста!'), ('Anjir, shaftoli!', 'Инжир, персики!'), ("Do'ppi, do'ppi!", 'Тюбетейки!'), ("Pichoq, Chust pichog'i!", 'Ножи из Чуста!'), ("Rayhon, xushbo'y rayhon!", 'Душистый райхон!')))],
    # покупатели
    *[(u, r, 'say', ('man', 'man2', 'old', 'woman', 'granny')) for u, r in (('Qancha turadi?', 'Сколько стоит?'), ('Qimmat-ku!', 'Дорого же!'), ('Ozgina tushiring!', 'Скиньте чуть-чуть!'), ('Assalomu alaykum!', 'Здравствуйте!'), ('Yaxshimisiz?', 'Как поживаете?'), ('Bir kilo bering.', 'Дайте килограмм.'))],
    *[(u, r, 'exclaim', ('man', 'old', 'woman', 'granny')) for u, r in (('Shu yerga!', 'Сюда!'), ('Eh, ezilib ketdi…', 'Эх, помялось…'), ('Rahmat, uka! Mana, ol.', 'Спасибо, ука! Вот, держи.'), ("Uka, bu qovunni qo'shnimga olib bor!", 'Ука, отнеси эту дыню соседу!'))],
    # соперник Ойбек
    *[(u, r, 'exclaim', ('man2',)) for u, r in (('Birinchi men keldim!', 'Я первый!'), ("Choyni qo'ydim, kel!", 'Чай поставил, приходи!'), ("Qani, do'stim, bo'l!", 'Ну же, друг, давай!'), ('Sekin ekansan!', 'Медленный ты!'), ('Yetolmaysan, uka!', 'Не догонишь, ука!'))],
    # короткие слова для карточек и встреч
    *[(u, r, 'say', ALL) for u, r in (('Salom!', 'Привет!'), ('Rahmat!', 'Спасибо!'), ("Xo'p!", 'Хорошо!'), ('Mayli.', 'Ладно.'), ("Yo'q, yo'q!", 'Нет-нет!'), ('Ha.', 'Да.'))],
    *[(u, r, 'exclaim', ALL) for u, r in (('Ey!', 'Эй!'), ('Voy!', 'Ой!'), ('Obbo!', 'Ну и ну!'))],
    # мальчишки с мячом
    *[(u, r, 'shout', ('boy', 'girl')) for u, r in (('Gol!', 'Гол!'), ('Pas ber!', 'Пас!'), ('Bu yoqqa!', 'Сюда!'))],
    ("Yo'l bering!", 'Дорогу!', 'shout', ('man',)),
]
# «Пошт!» игрока: шесть живых повторов
POSHT = ['Posht!', 'Posht, posht!', 'Posht! Po:sht!', 'Posht-posht!', "Yo'l bering, posht!", 'Po:sht!']
# бормотание: фраза вполголоса, слов не разобрать
BABBLE = ["shuni aytdim-da, bozorga bordim", "ha endi nima qilamiz, ko'ramiz", "kecha kelib ketdi, bilmadim", "narxi ham joyida, yaxshi ekan", "bolalar maktabdan keldimi", "menga qara, shunday qilaylik", "bir piyola choy ichib ketamiz"]
