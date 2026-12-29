using System.Collections.Generic;
using Posht.Core;
using Posht.Gameplay.World;
using Unity.AI.Navigation;
using UnityEngine;

namespace Posht.EditorTools.Generators
{
    /// <summary>
    /// Декор вокруг базара (ROADMAP E1–E10): растения, арыки, фонари и гирлянды, ярмарка Навруза, оптовка, «жизнь».
    /// Модели — BlenderScripts/generate_props.py (Environment/Props). Расстановка детерминированная (без rng),
    /// места выбраны вне маршрута обучения (метро → бордюры → DeliveryPoint), вне проходов и пандусов.
    /// Твёрдые объекты получают BoxCollider по габаритам LOD0 (слой Environment задаёт SetStatic дрессера),
    /// поэтому вызывается ДО запекания NavMesh. Голуби, кошка, гирлянды и айван-перголы — без коллайдера.
    /// Ориентация моделей: скамейка смотрит в +Z, рука фонаря — в +X (крюк гирлянды в −X), гирлянда идёт по +X.
    /// </summary>
    public static partial class ChorsuPropsDresser
    {
        const string Props = ChorsuArtDresser.EnvFolder + "/Props";

        static readonly HashSet<string> NoCollider = new()
        {
            "Garland_Flags_8m", "Garland_Bulbs_8m", "Pigeon", "Cat_Sleeping", "Cat_Sleeping_Grey", "Cat_Sleeping_Tuxedo", "Aivan_Grape", "Yard_Bridge",
        };

        static Transform _parent;
        static ChorsuArtDresser.Report _rep;

        public static void Dress(Transform art, ChorsuArtDresser.Report rep)
        {
            _rep = rep;
            _parent = new GameObject("Art_Props").transform;
            _parent.SetParent(art, false);
            DomePlaza();
            Fair();
            StreetBlocks();
            Aryq();
            Metro();
            Wholesale();
            CatsAtStalls();
        }

        // ---------------------------------------------------------------- площадь купола
        static void DomePlaza()
        {
            // у каждого портала: кадки с олеандром по бокам, горшки с геранью у пилонов
            foreach (float a in new[] { 0f, 90f, 180f, 270f })
            {
                var dir = Dir(a); var right = Quaternion.Euler(0, a, 0) * Vector3.right;
                foreach (float s in new[] { -1f, 1f })
                {
                    Put("Tub_Oleander", dir * 40f + right * (s * 7.6f), a);
                    Put(s < 0 ? "Pot_Geranium_A" : "Pot_Geranium_B", dir * 39.4f + right * (s * 6.9f), a);
                }
            }
            // главный (северный) портал, к метро: скамейки, урна, фонтанчик, кошка — только с запада, маршрут обучения восточнее
            Put("Bench", new Vector3(-9.5f, 0, 44f), Yaw(Vector3.right));
            Put("Bench", new Vector3(-9.5f, 0, 41.6f), Yaw(Vector3.right));
            Put("Bin", new Vector3(-9.6f, 0, 46f), 0);
            Put("DrinkFountain", new Vector3(-12.5f, 0, 42.8f), 90);
            Put("Cat_Sleeping", new Vector3(-10.6f, 0, 39.4f), 30)?.AddComponent<CatAnimator>();
            Put("Signpost", new Vector3(-6.5f, 0, 47.5f), 200);
            // восточный и западный порталы: по скамейке с урной на каждой стороне
            foreach (float a in new[] { 90f, 270f })
            {
                var dir = Dir(a); var right = Quaternion.Euler(0, a, 0) * Vector3.right;
                foreach (float s in new[] { -1f, 1f })
                {
                    Put("Bench", dir * 43.5f + right * (s * 10f), Yaw(-right * s));
                    Put("Bin", dir * 45.3f + right * (s * 10f), a);
                }
            }
            // голуби на мощении
            Flock(new Vector3(-6f, 0, 43.5f), 20);
            Flock(new Vector3(41f, 0, -12f), 140);
            Flock(new Vector3(-42f, 0, 14f), 260);
            // фонари по кругу площади (между деревьями r=50 и порталами)
            foreach (float a in new[] { 30f, 60f, 120f, 150f, 210f, 240f, 300f, 330f })
                Put("StreetLamp", Dir(a) * 46f, a + 90f);
            // клумбы роз и самшит у кольца деревьев, по диагоналям
            foreach (float a in new[] { 45f, 135f, 225f, 315f })
            {
                Put("Flowerbed_Roses", Dir(a) * 44f, a + 90f);
                Put("Bush_Boxwood", Dir(a + 6f) * 44f, 0);
                Put("Bush_Boxwood", Dir(a - 6f) * 44f, 0);
            }
            // тутовники с побелёнными стволами — в просветах кольца чинаров у портальных секторов
            foreach (float a in new[] { 20f, 340f, 160f, 200f })
                Put("Tree_Mulberry", Dir(a) * 52f, a * 3f);
        }

        // ---------------------------------------------------------------- ярмарка Навруза у южного портала
        static void Fair()
        {
            Put("Fair_NavruzArch", new Vector3(0, 0, -45.5f), 0);
            Put("Fair_CraftTent", new Vector3(-8.5f, 0, -44f), 90);
            Put("Fair_CraftTent", new Vector3(8.5f, 0, -44f), -90);
            Put("Fair_CraftTent", new Vector3(-8.5f, 0, -51f), 90);
            Put("Fair_TastingTable", new Vector3(-13f, 0, -40f), 0);
            Put("Fair_TastingTable", new Vector3(13f, 0, -40f), 0);
            // гирлянды на фонарях по обе стороны арки
            Put("StreetLamp", new Vector3(-4.3f, 0, -47.5f), 180);  // рука в −X, крюк в +X — к арке
            Put("StreetLamp", new Vector3(4.3f, 0, -47.5f), 0);
            Put("Garland_Flags_8m", new Vector3(-4.2f, 3.2f, -47.5f), 0, sx: 8.4f / 8f);
            Put("StreetLamp", new Vector3(-4.3f, 0, -53.5f), 180);
            Put("StreetLamp", new Vector3(4.3f, 0, -53.5f), 0);
            Put("Garland_Bulbs_8m", new Vector3(-4.2f, 3.2f, -53.5f), 0, sx: 8.4f / 8f);
            Flock(new Vector3(3f, 0, -41f), 80);
        }

        // ---------------------------------------------------------------- открытые ряды
        static readonly (Vector3 c, float sx, float sz)[] Blocks =
        {
            (new Vector3(75, 0, 50), 60, 50),   // фрукты-овощи
            (new Vector3(75, 0, -5), 50, 30),   // лепёшки
            (new Vector3(70, 0, -55), 50, 30),  // посуда
            (new Vector3(-75, 0, -5), 50, 50),  // ткани
        };

        static void StreetBlocks()
        {
            int i = 0;
            foreach (var (c, sx, sz) in Blocks)
            {
                float hx = sx / 2 + 1.8f, hz = sz / 2 + 1.8f;
                // фонари по углам площадки
                foreach (var (x, z) in new[] { (-hx, -hz), (hx, -hz), (-hx, hz), (hx, hz) })
                    Put("StreetLamp", c + new Vector3(x, 0, z), x < 0 ? 180 : 0);
                // герань и самшит у углов, кадка у пандусов (пандусы — середины сторон, их не занимаем)
                Put(i % 2 == 0 ? "Pot_Geranium_C" : "Pot_Geranium_A", c + new Vector3(-hx + 1.0f, 0, hz), 0);
                Put("Pot_Geranium_B", c + new Vector3(hx - 1.0f, 0, -hz), 0);
                Put("Bush_Boxwood", c + new Vector3(hx, 0, hz - 1.2f), 0);
                Put("Tub_Oleander", c + new Vector3(4.2f, 0, hz), 0);
                Put("Tub_Oleander", c + new Vector3(-4.2f, 0, hz), 0);
                // скамейка с урной вдоль южной стороны, лицом к рядам
                Put("Bench", c + new Vector3(-sx / 4, 0, -hz - 0.6f), 0);
                Put("Bin", c + new Vector3(-sx / 4 + 1.4f, 0, -hz - 0.6f), 0);
                Put("Flowerbed_Roses", c + new Vector3(sx / 4, 0, -hz - 0.8f), 0);
                i++;
            }
            // айваны с виноградом: у рядов лепёшек (чайхана) и у тканей
            Put("Aivan_Grape", new Vector3(106.5f, 0, -14f), 90);
            Put("Aivan_Grape", new Vector3(-106.5f, 0, -20f), 90);
            Put("Bench", new Vector3(106.5f, 0, -15.2f), 0);
            Put("Signpost", new Vector3(44f, 0, 22f), 225);
            Flock(new Vector3(60f, 0, 17f), 30);
            Put("Bicycle", new Vector3(103.8f, 0, 22f), 90);
            // транспорт: ишак с арбузами на улице между фруктами и лепёшками, велосипед с нонами у лепёшек
            Put("DonkeyCart_Melons", new Vector3(86f, 0, 16.5f), 80)?.AddComponent<DonkeyAnimator>();
            Put("Bicycle_Loaded", new Vector3(80f, 0, -23.2f), 90);
            Horses();
        }

        // ---------------------------------------------------------------- лошади: открытая площадка к северу от купола
        static void Horses()
        {
            // Конная арава с сеном объезжает фонарь (9, 68) и стоит на двух углах («разгружается»). Корпус заметает x −1…15, z 62,7…71,8:
            // южнее учебный бордюр с пандусом (z 62, новичок везёт там тачку), севернее сезонные вещи — абрикос, сено, стол, сугроб.
            // В сцене сезоны выключены и место кажется свободным, поэтому новое рядом проверять тестом DonkeyTests.HorseCart_LapIsClear_InAnySeason.
            // Старт — ровно в первой точке, носом ко второй: цель упряжка берёт ближайшую впереди, а последняя точка лежит у самой первой стороны.
            var loop = new[]
            {
                new Vector3(1f, 0, 67f), new Vector3(13f, 0, 65.5f), new Vector3(12.5f, 0, 69.5f), new Vector3(8f, 0, 70.5f), new Vector3(3.5f, 0, 67f),
            };
            var cart = Place("HorseCart_Hay", loop[0], Yaw(loop[1] - loop[0]));
            if (cart != null)
            {
                cart.name = "HorseCart_Walker";
                cart.AddComponent<DonkeyAnimator>().Configure(1.4f, 1.12f);
                cart.AddComponent<DonkeyCartRoute>().Configure(loop, new[] { 1, 3 }, new Vector3(0, 1.0f, 0.3f), new Vector3(1.7f, 2.0f, 4.4f));
            }
            // осёдланная лошадь у коновязи
            var horse = Put("Horse_Saddled", new Vector3(30f, 0, 70f), -20);
            if (horse != null)
            {
                horse.name = "Horse_Saddled";
                horse.AddComponent<DonkeyAnimator>().Configure(1.4f, 1.12f);
            }
        }

        // ---------------------------------------------------------------- арык у рядов тканей (с разрывом у пандуса)
        static void Aryq()
        {
            const float x = -45.6f;
            foreach (float z in new[] { -26f, -22f, -18f, -14f, -10f, 0f, 4f, 8f, 12f, 16f })
                Put("Aryq_4m", new Vector3(x, 0, z), 0);
            Bridge(new Vector3(x, 0, -16f), 0);                                  // напротив прохода между рядами
            foreach (float z in new[] { -24f, -11f, 2f, 14f })
                Put("Flowerbed_Roses", new Vector3(x + 2.3f, 0, z), 90);
            foreach (float z in new[] { -20f, 7f, 18f })
                Put("Bush_Boxwood", new Vector3(x + 2.0f, 0, z), 0);
            Put("Tree_Mulberry", new Vector3(x + 3.2f, 0, -29.5f), 40);
            Put("Tree_Mulberry", new Vector3(x + 3.2f, 0, 20.5f), 200);
            Put("Cat_Sleeping", new Vector3(x + 1.3f, 0, -5f), 160)?.AddComponent<CatAnimator>();
        }

        // ---------------------------------------------------------------- кошки у прилавков
        /// <summary>Базарные кошки спят у прилавков колец под куполом: на стыке двух прилавков, на полу перед витриной.
        /// Кольца — ChorsuGreyboxBuilder.StallRing (прилавок 3 м + 0.4 м зазор); номера стыков выбраны вне проходов к порталам.</summary>
        static void CatsAtStalls()
        {
            var cats = new (float radius, int joint, string model)[]
            {
                (14f, 4, "Cat_Sleeping_Grey"), (14f, 16, "Cat_Sleeping"),
                (21.5f, 13, "Cat_Sleeping_Tuxedo"), (21.5f, 31, "Cat_Sleeping"),
                (29f, 6, "Cat_Sleeping"), (29f, 21, "Cat_Sleeping_Grey"), (29f, 43, "Cat_Sleeping_Tuxedo"),
            };
            foreach (var (r, j, model) in cats)
            {
                int n = Mathf.FloorToInt(2f * Mathf.PI * r / 3.4f);
                float a = j * 360f / n;
                var pos = Dir(a) * (r - 0.82f);
                Put(model, pos, a + 90f + (j % 2 == 0 ? 0f : 180f))?.AddComponent<CatAnimator>();
            }
        }

        // ---------------------------------------------------------------- метро
        static void Metro()
        {
            var m = ChorsuArtDresser.MetroCenter;
            Put("Pot_Geranium_A", m + new Vector3(-4.6f, 0, -5.6f), 0);
            Put("Pot_Geranium_C", m + new Vector3(4.6f, 0, -5.6f), 0);
            Put("Bicycle", m + new Vector3(6.6f, 0, -2f), 0);
            Put("Bicycle", m + new Vector3(7.4f, 0, -1.2f), 0);
            Put("Moped", m + new Vector3(-6.6f, 0, -1.5f), 0);
            Put("Motorcycle", m + new Vector3(-7.9f, 0, -0.8f), 0);
            Put("Bin", m + new Vector3(-4.8f, 0, -6.8f), 0);
            Put("StreetLamp", m + new Vector3(-6.5f, 0, -6.5f), 180);
            Put("StreetLamp", m + new Vector3(6.5f, 0, -6.5f), 0);
        }

        // ---------------------------------------------------------------- оптовка (запад-северо-запад, вне выезда к куполу)
        static void Wholesale()
        {
            var c = ChorsuGreyboxBuilder.WholesaleCenter;
            Put("Truck_Small", c + new Vector3(-25f, 0, -18f), 0);
            Put("Crates_Empty_A", c + new Vector3(-20f, 0, -22f), 15);
            Put("Crates_Empty_B", c + new Vector3(-20f, 0, -19f), -10);
            Put("Crates_Empty_A", c + new Vector3(-18f, 0, -16f), 80);
            Put("Crates_Empty_B", c + new Vector3(-21f, 0, -13.5f), 5);
            Put("FloorScale", c + new Vector3(-22f, 0, -10f), 90);
            Put("Pallet_Sacks", c + new Vector3(13f, 0, 10f), 0);
            Put("Pallet_Sacks", c + new Vector3(16f, 0, 10f), 8);
            Put("Pallet_Sacks", c + new Vector3(14.5f, 0, 13f), -6);
            Put("FloorScale", c + new Vector3(17f, 0, -8f), 0);
            Put("Arba_Cart", c + new Vector3(25f, 0, 15f), 200);
            Flock(c + new Vector3(11f, 0, 6f), 120);
            Put("Bicycle", c + new Vector3(28f, 0, -22f), 90);
            Put("Moped", c + new Vector3(28f, 0, -19.5f), 90);
            // транспорт поставщиков: ишак с мешками и ишак с хурджунами у будок, мотоцикл с люлькой, грузовой трицикл
            Put("Donkey_Khurjun", c + new Vector3(27f, 0, 10f), -90)?.AddComponent<DonkeyAnimator>();
            // упряжка с мешками ходит кругом по свободной части двора (вне паллет, будок и грузовиков),
            // стоит у будок поставщиков и у паллет — «разгружается»
            var walker = Place("DonkeyCart_Sacks", c + new Vector3(8f, 0, -11f), 90);
            if (walker != null)
            {
                walker.name = "DonkeyCart_Walker";
                walker.AddComponent<DonkeyAnimator>();
                walker.AddComponent<DonkeyCartRoute>().Configure(new[]
                {
                    c + new Vector3(1f, 0, -11f), c + new Vector3(16f, 0, -11f),
                    c + new Vector3(16f, 0, -21f), c + new Vector3(1f, 0, -21f),
                }, new[] { 1, 3 }, new Vector3(0, 0.8f, 0.1f), new Vector3(1.6f, 1.6f, 3.9f));
            }
            Put("Motorcycle_Sidecar", c + new Vector3(27.5f, 0, -12.5f), 180);
            Put("Trike_Cargo", c + new Vector3(-10f, 0, -20f), 90);
        }

        // ---------------------------------------------------------------- зелень и вода v2 (2026-12-13)
        /// <summary>
        /// Арык вдоль тополиной аллеи у метро, туи между тополями, голубые ели у павильона метро и за кольцом чинар,
        /// сирень, декоративный фонтан с вазонами на северной площади, бархатцы у входов в ряды.
        /// Всё ставится только на свободное место (проверка коллайдеров), занятое — пропускается с записью в лог.
        /// </summary>
        /// <remarks>Вызывается из ChorsuArtDresser после всех декораторов — чтобы проверка свободного места видела их коллайдеры.</remarks>
        internal static void Greenery()
        {
            Physics.SyncTransforms();
            var skipped = new List<string>();
            void Free(string name, Vector3 pos, float yaw, Vector3 half, bool tree = false)
            {
                var c = pos + Vector3.up * (0.25f + half.y);
                if (Physics.CheckBox(c, half, Quaternion.Euler(0, yaw, 0), ~0, QueryTriggerInteraction.Ignore))
                {
                    skipped.Add($"{name}@({pos.x:0},{pos.z:0})");
                    return;
                }
                var go = tree ? PutTree(name, pos, yaw) : Put(name, pos, yaw);
                if (go) Physics.SyncTransforms();
            }

            // арык вдоль тополей (z = 118), разрыв у метро; модуль 4 м вдоль X
            const float az = 115.8f;
            for (float x = -62f; x <= 2.1f; x += 4f)
                Free("Aryq_4m", new Vector3(x, 0, az), 90, new Vector3(1.95f, 0.1f, 0.45f));
            for (float x = 43f; x <= 71.1f; x += 4f) Free("Aryq_4m", new Vector3(x, 0, az), 90, new Vector3(1.95f, 0.1f, 0.45f));
            Bridge(new Vector3(-27f, 0, az), 90);                                // между туей и тополем: с дорожки на аллею
            // арык вдоль улицы двора махалли и мостик к его воротам (сам двор — ChorsuPlacesBuilder.BuildYard): до NavMesh, чтобы толпа шла по настилу
            var yard = ChorsuAmbientLifeBuilder.YardPos;
            for (int i = -2; i <= 2; i++) Put("Aryq_4m", new Vector3(yard.x + i * 4f, 0, yard.z - 6.4f), 90);
            Bridge(new Vector3(yard.x, 0, yard.z - 6.4f), 90);
            // туи — между тополями аллеи
            foreach (float x in new[] { -54f, -42f, -30f, -18f, -6f, 51f, 63f })
                Free("Tree_Thuja", new Vector3(x, 0, 118f), 0, new Vector3(0.35f, 0.5f, 0.35f), tree: true);

            // метро: ели по бокам павильона, туи у входа, бархатцы
            Free("Tree_Spruce", new Vector3(15.5f, 0, 106f), 0, new Vector3(0.6f, 0.5f, 0.6f), tree: true);
            Free("Tree_Spruce", new Vector3(34.5f, 0, 106f), 40, new Vector3(0.6f, 0.5f, 0.6f), tree: true);
            Free("Tree_Thuja", new Vector3(19.4f, 0, 101.2f), 0, new Vector3(0.3f, 0.5f, 0.3f), tree: true);
            Free("Tree_Thuja", new Vector3(30.6f, 0, 101.2f), 0, new Vector3(0.3f, 0.5f, 0.3f), tree: true);
            Free("Pot_Marigold", new Vector3(18.2f, 0, 99.2f), 0, new Vector3(0.3f, 0.3f, 0.3f));
            Free("Pot_Marigold", new Vector3(31.8f, 0, 99.2f), 0, new Vector3(0.3f, 0.3f, 0.3f));

            // за кольцом чинар: голубые ели и сирень
            foreach (float a in new[] { 35f, 145f, 215f, 325f })
                Free("Tree_Spruce", Dir(a) * 57.5f, a * 7f, new Vector3(0.6f, 0.5f, 0.6f), tree: true);
            foreach (float a in new[] { 40f, 140f, 220f, 320f, 65f, 115f, 245f, 295f })
                Free("Bush_Lilac", Dir(a) * 54f, a * 5f, new Vector3(0.8f, 0.5f, 0.8f));

            // фонтан на северной площади (западнее учебного маршрута), вазоны вокруг, голуби у воды
            var f = new Vector3(-24f, 0, 72f);
            Free("Fountain_Big", f, 22.5f, new Vector3(2.55f, 0.3f, 2.55f));
            foreach (float a in new[] { 45f, 135f, 225f, 315f })
                Free("Planter_Long", f + Dir(a) * 4.6f, a + 90f, new Vector3(0.82f, 0.25f, 0.27f));
            foreach (float a in new[] { 0f, 90f, 180f, 270f })
                Free("Pot_Marigold", f + Dir(a) * 4.2f, 0, new Vector3(0.3f, 0.3f, 0.3f));
            Free("Bench", f + new Vector3(-6.4f, 0, 0), 90, new Vector3(0.9f, 0.3f, 0.3f));
            Free("Bench", f + new Vector3(6.4f, 0, 0), -90, new Vector3(0.9f, 0.3f, 0.3f));
            Free("Tree_Spruce", f + new Vector3(-8f, 0, 6f), 10, new Vector3(0.6f, 0.5f, 0.6f), tree: true);
            Free("Tree_Spruce", f + new Vector3(8f, 0, 6f), 70, new Vector3(0.6f, 0.5f, 0.6f), tree: true);
            Free("Bush_Lilac", f + new Vector3(-8f, 0, -5f), 0, new Vector3(0.8f, 0.5f, 0.8f));
            Free("Bush_Lilac", f + new Vector3(8f, 0, -5f), 120, new Vector3(0.8f, 0.5f, 0.8f));
            Flock(f + new Vector3(3.2f, 0, -3.4f), 200);

            // ряды: бархатцы и вазоны с петуниями у входов (по бокам пандусов)
            foreach (var (c, sx, sz) in Blocks)
            {
                float hz = sz / 2 + 1.8f;
                Free("Pot_Marigold", c + new Vector3(-2.4f, 0, -hz - 0.4f), 0, new Vector3(0.3f, 0.3f, 0.3f));
                Free("Pot_Marigold", c + new Vector3(2.4f, 0, -hz - 0.4f), 0, new Vector3(0.3f, 0.3f, 0.3f));
                Free("Planter_Long", c + new Vector3(-sx / 4 - 3f, 0, hz + 0.6f), 0, new Vector3(0.82f, 0.25f, 0.27f));
                Free("Planter_Long", c + new Vector3(sx / 4 + 3f, 0, hz + 0.6f), 0, new Vector3(0.82f, 0.25f, 0.27f));
            }
            // восточная флора вдоль улиц (2026-12-21): за проезжей частью (z/x = ±125…130), случайные промежутки, группы цветов
            {
                var r = new System.Random(2112);
                int nt = 0, nf = 0, nd = 0;
                var treeKinds = new[] { "Flora_Mulberry", "Flora_Mulberry", "Flora_Chinar", "Flora_Apricot", "Flora_Apricot", "Flora_Judas",
                                        "Flora_Pomegranate", "Flora_Cypress", "Flora_Cypress", "Flora_Willow" };
                var flowerKinds = new[] { "Flora_Tulips", "Flora_Iris", "Flora_Poppies", "Flora_Hollyhock", "Flora_Chrysanthemum", "Flora_RoseBush", "Flora_Lavender" };
                bool Spot(string name, Vector3 pos, float yaw, float scale, Vector3 half, bool tree)
                {
                    var c = pos + Vector3.up * (0.25f + half.y);
                    if (Physics.CheckBox(c, half * scale, Quaternion.Euler(0, yaw, 0), ~0, QueryTriggerInteraction.Ignore))
                    { skipped.Add($"{name}@({pos.x:0},{pos.z:0})"); return false; }
                    var go = Place(name, pos, yaw);
                    if (go == null) return false;
                    go.transform.localScale = Vector3.one * scale;
                    if (tree)
                    {
                        var col = go.AddComponent<CapsuleCollider>();
                        col.radius = 0.3f; col.height = 2.6f; col.center = new Vector3(0, 1.3f, 0);
                        go.layer = ProjectLayers.Environment;
                    }
                    Physics.SyncTransforms();
                    return true;
                }
                for (int side = 0; side < 4; side++)
                {
                    float t = -120f + (float)r.NextDouble() * 8f;
                    while (t < 120f)
                    {
                        float dist = 125f + (float)r.NextDouble() * 5f;                      // за дорогой (проезжая часть 131.5…138.5)
                        Vector3 p = side switch { 0 => new Vector3(t, 0, dist), 1 => new Vector3(t, 0, -dist), 2 => new Vector3(dist, 0, t), _ => new Vector3(-dist, 0, t) };
                        double k = r.NextDouble();
                        if (k < 0.5)
                        {
                            if (Spot(treeKinds[r.Next(treeKinds.Length)], p, (float)r.NextDouble() * 360f, 0.85f + (float)r.NextDouble() * 0.4f, new Vector3(0.5f, 0.5f, 0.5f), true)) nt++;
                        }
                        else if (k < 0.93)
                        {
                            int groups = 1 + r.Next(3);
                            for (int g = 0; g < groups; g++)
                            {
                                var o = new Vector3((float)(r.NextDouble() * 3 - 1.5), 0, (float)(r.NextDouble() * 2 - 1));
                                if (Spot(flowerKinds[r.Next(flowerKinds.Length)], p + o, (float)r.NextDouble() * 360f, 0.9f + (float)r.NextDouble() * 0.4f, new Vector3(0.5f, 0.2f, 0.5f), false)) nf++;
                            }
                        }
                        else if (Spot("DrinkFountain", p, side * 90f, 1f, new Vector3(0.4f, 0.5f, 0.4f), false)) nd++;
                        float q = (float)r.NextDouble();
                        t += 3.5f + q * q * 30f;                                             // неравномерно: то густо, то пусто
                    }
                }
                Debug.Log($"[ChorsuPropsDresser] флора востока: деревьев {nt}, цветочных пятен {nf}, фонтанчиков {nd}");
            }
            Debug.Log($"[ChorsuPropsDresser] зелень v2: пропущено занятых мест {skipped.Count}: {string.Join(", ", skipped)}");
        }

        /// <summary>Дерево с коллайдером ствола (как в ChorsuArtDresser.PlaceTree), а не по габаритам кроны.</summary>
        static GameObject PutTree(string name, Vector3 pos, float yaw)
        {
            var go = Place(name, pos, yaw);
            if (go == null) return null;
            var col = go.AddComponent<CapsuleCollider>();
            col.radius = name == "Tree_Spruce" ? 0.35f : 0.3f;
            col.height = 2.6f;
            col.center = new Vector3(0, 1.3f, 0);
            go.layer = ProjectLayers.Environment;
            return go;
        }

        // ---------------------------------------------------------------- утилиты
        static Vector3 Dir(float yawDeg) => Quaternion.Euler(0, yawDeg, 0) * Vector3.forward;
        static float Yaw(Vector3 facing) => Mathf.Atan2(facing.x, facing.z) * Mathf.Rad2Deg;

        static GameObject Put(string name, Vector3 pos, float yaw, float sx = 1f)
        {
            var go = Place(name, pos, yaw);
            if (go == null) return null;
            if (!Mathf.Approximately(sx, 1f)) go.transform.localScale = new Vector3(sx, 1f, 1f);
            if (!NoCollider.Contains(name)) AddBoundsCollider(go);
            if (name == "Aryq_4m") DryFeet(go.transform);
            return go;
        }

        /// <summary>Толпа не ходит по воде: шаг агента выше бортика (0.75 м), и без запрета путь ложился поперёк арыка. Настил мостика (0.46 м) выше объёма.</summary>
        static void DryFeet(Transform aryq)
        {
            var g = new GameObject("NoWalk") { layer = ProjectLayers.Environment };
            g.transform.SetParent(aryq, false);
            var v = g.AddComponent<NavMeshModifierVolume>();
            v.center = new Vector3(0, 0.17f, 0); v.size = new Vector3(1.0f, 0.36f, 4f); v.area = 1;       // Not Walkable
        }

        /// <summary>
        /// Мостик через арык, ход вдоль локальной X. Размеры — из модели (generate_places.BR_*), менять вместе: настил, пологие сходни 19°, перила.
        /// Коллайдеры есть до запекания NavMesh: толпа идёт по настилу, тачка и ишак въезжают.
        /// </summary>
        static GameObject Bridge(Vector3 pos, float yaw)
        {
            const float w = 2.1f, x0 = 0.66f, x1 = 1.9f, top = 0.46f, low = 0.03f, thick = 0.12f;
            Physics.SyncTransforms();
            var busy = Physics.OverlapBox(pos + Vector3.up * 1.2f, new Vector3(x1, 0.7f, w / 2f), Quaternion.Euler(0, yaw, 0), 1 << ProjectLayers.Environment, QueryTriggerInteraction.Ignore);
            foreach (var c in busy) Debug.LogWarning($"[Bridge] {pos}: на мостике стоит {c.name}");
            var go = Place("Yard_Bridge", pos, yaw);
            if (!go) return null;
            float tilt = Mathf.Atan2(top - low, x1 - x0) * Mathf.Rad2Deg, len = new Vector2(x1 - x0, top - low).magnitude;
            void Part(string name, Vector3 center, Vector3 size, float roll)
            {
                var g = new GameObject("Col_" + name) { layer = ProjectLayers.Environment };
                g.transform.SetParent(go.transform, false);
                g.transform.localPosition = center;
                g.transform.localRotation = Quaternion.Euler(0, 0, roll);
                g.AddComponent<BoxCollider>().size = size;
            }
            Part("Deck", new Vector3(0, top - thick / 2f, 0), new Vector3(2 * x0 + 0.02f, thick, w), 0);
            foreach (float s in new[] { -1f, 1f })
            {
                var down = Quaternion.Euler(0, 0, -s * tilt) * Vector3.up * (thick / 2f);
                Part("Ramp", new Vector3(s * (x0 + x1) / 2f, (top + low) / 2f, 0) - down, new Vector3(len + 0.03f, thick, w), -s * tilt);
                Part("Rail", new Vector3(0, top + 0.45f, s * (w / 2f - 0.05f)), new Vector3(1.66f, 0.9f, 0.1f), 0);
            }
            return go;
        }

        /// <summary>Стайка из 5 голубей (живые, PigeonFlock): модели SM_Pigeon вокруг точки, без коллайдеров.</summary>
        static void Flock(Vector3 pos, float yaw)
        {
            var root = new GameObject("Pigeons_Flock").transform;
            root.SetParent(_parent, false);
            root.SetPositionAndRotation(pos, Quaternion.Euler(0, yaw, 0));
            var rng = new System.Random(Mathf.RoundToInt(pos.x * 31f + pos.z * 7f) & 0x7fffffff);
            for (int i = 0; i < 5; i++)
            {
                float a = i * 72f + (float)rng.NextDouble() * 40f, r = 0.35f + (float)rng.NextDouble() * 0.9f;
                var p = pos + Quaternion.Euler(0, a, 0) * Vector3.forward * r;
                var go = ChorsuArtDresser.Place($"{Props}/SM_Pigeon.fbx", root, p, yaw + (float)rng.NextDouble() * 360f, _rep);
                if (go != null) _rep.Props++;
            }
            root.gameObject.AddComponent<PigeonFlock>();
        }

        /// <summary>Модель без коллайдера (подвижные объекты получают его в рантайме).</summary>
        static GameObject Place(string name, Vector3 pos, float yaw)
        {
            var folder = name.StartsWith("Flora_") ? "Assets/_Project/Art/Models/Environment/Flora" : Props;
            var go = ChorsuArtDresser.Place($"{folder}/SM_{name}.fbx", _parent, pos, yaw, _rep);
            if (go != null) _rep.Props++;
            return go;
        }

        /// <summary>BoxCollider по габаритам LOD0 в локальных координатах модели.</summary>
        internal static void AddBoundsCollider(GameObject go)
        {
            var inv = go.transform.worldToLocalMatrix;
            bool any = false;
            var b = new Bounds();
            foreach (var mf in go.GetComponentsInChildren<MeshFilter>(true))
            {
                if (mf.sharedMesh == null || mf.name.Contains("_LOD1") || mf.name.Contains("_LOD2")) continue;
                var mb = mf.sharedMesh.bounds;
                var m = inv * mf.transform.localToWorldMatrix;
                for (int i = 0; i < 8; i++)
                {
                    var p = m.MultiplyPoint3x4(mb.center + Vector3.Scale(mb.extents,
                        new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1)));
                    if (!any) { b = new Bounds(p, Vector3.zero); any = true; } else b.Encapsulate(p);
                }
            }
            if (!any) return;
            var box = go.AddComponent<BoxCollider>();
            box.center = b.center;
            box.size = b.size;
        }
    }
}
