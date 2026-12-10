using UnityEngine;

namespace Posht.EditorTools.Generators
{
    /// <summary>
    /// Оживление оптовки и кафешки (модели — BlenderScripts/generate_bazaar.py, Environment/Props):
    /// — три оптовых ряда навесов на пустыре к западу от двора (между ними проходы с гирляндами флажков);
    /// — «бахча» к югу от двора: горы дынь, арбузов, моркови, капусты, штабеля мешков, зонты;
    /// — двор: тележки грузчиков, бочки и шины, столик с чаем у будок, зонты;
    /// — фуд-корт у восточного края оптовки (чайхана, шашлычная, тандыр, квас, соки) и два киоска у метро.
    /// Каждый объект получает BoxCollider по габаритам и ставится, только если место свободно
    /// (проверка коллайдеров сцены): не встаёт в фонарь, дерево, грузовик или маршрут ишака.
    /// Вызывается до запекания NavMesh. Свой генератор случайных чисел — раскладка остальной сцены не меняется.
    /// Людей у навесов и кафе расставляет ChorsuGameplayRigBuilder (по именам SM_WCanopy_*, SM_Cafe_*, SM_Pile_*).
    /// </summary>
    public static class ChorsuBazaarDresser
    {
        const string Props = ChorsuArtDresser.EnvFolder + "/Props";

        /// <summary>Зоны, где нельзя ставить ничего с коллайдером (мир, XZ): круг ишака с запасом, подъезд к рампе.</summary>
        static readonly Rect[] KeepClear =
        {
            Rect.MinMaxRect(-75 - 1, 80 - 23, -75 + 18, 80 - 9),   // маршрут упряжки c+(1..16, -21..-11) ± 2 м
            Rect.MinMaxRect(-75 + 8, 80 + 15, -75 + 22, 80 + 25),  // пандус погрузочной платформы
        };

        static Transform _parent;
        static ChorsuArtDresser.Report _rep;
        static int _skipped;

        public static void Dress(Transform art, ChorsuArtDresser.Report rep)
        {
            _rep = rep;
            _skipped = 0;
            _parent = new GameObject("Art_Bazaar").transform;
            _parent.SetParent(art, false);
            var rng = new System.Random(173);
            Physics.SyncTransforms();

            WholesaleRows(rng);
            Bakhcha(rng);
            Yard();
            FoodCourt();
            Debug.Log($"[ChorsuBazaarDresser] поставлено {_parent.childCount}, пропущено (место занято) {_skipped}");
        }

        // ---------------------------------------------------------------- оптовые ряды (запад)
        static readonly string[] Canopies = { "WCanopy_Veg", "WCanopy_Fruit", "WCanopy_Dry", "WCanopy_Potato" };

        static void WholesaleRows(System.Random rng)
        {
            // ряд A лицом на восток, ряд B лицом на запад (проход 8.5 м между A и B), ряд C спиной к B — лицом во двор
            var rows = new[] { (x: -131f, yaw: 90f), (x: -119f, yaw: -90f), (x: -115f, yaw: 90f) };
            foreach (var (x, yaw) in rows)
                for (float z = 50f; z <= 128f; z += 6.2f)
                {
                    var name = Canopies[rng.Next(Canopies.Length)];
                    Put(name, new Vector3(x, 0, z + (float)(rng.NextDouble() * 0.4 - 0.2)), yaw + (float)(rng.NextDouble() * 4 - 2));
                }
            // гирлянды флажков поперёк прохода между рядами A и B (от навеса к навесу)
            for (float z = 56f; z <= 124f; z += 12.4f)
                Deco("Garland_Flags_8m", new Vector3(-129.2f, 2.35f, z), 0, 8.4f / 8f);
            // тележки и мешки в проходах
            for (float z = 60f; z <= 120f; z += 15f)
            {
                Put("Handcart", new Vector3(-125f + (float)rng.NextDouble() * 2f, 0, z + 3f), (float)rng.NextDouble() * 360f);
                Put("Sack_Stack", new Vector3(-110f, 0, z - 2f), 90f + (float)(rng.NextDouble() * 20 - 10));
            }
        }

        // ---------------------------------------------------------------- бахча: товар прямо на земле (юг двора)
        static readonly string[] Piles = { "Pile_Melons", "Pile_Watermelons", "Pile_Carrots", "Pile_Cabbage", "Pile_Melons", "Sack_Stack" };

        static void Bakhcha(System.Random rng)
        {
            foreach (float z in new[] { 31f, 43f })
                for (float x = -100f; x <= -52f; x += 6f)
                {
                    if (x > -79f && x < -71f) continue;                  // проход с юга во двор
                    var name = Piles[rng.Next(Piles.Length)];
                    // ряд z=31 лицом на север, z=43 — на юг: покупатели ходят по проходу z≈37
                    Put(name, new Vector3(x + (float)(rng.NextDouble() - 0.5), 0, z), (z < 37f ? 0f : 180f) + (float)(rng.NextDouble() * 10 - 5));
                }
            foreach (float x in new[] { -94f, -82f, -64f, -55f })
                Put("Umbrella_Market", new Vector3(x + 3f, 0, 37f + (float)(rng.NextDouble() * 2 - 1)), (float)rng.NextDouble() * 90f);
        }

        // ---------------------------------------------------------------- двор оптовки
        static void Yard()
        {
            var c = ChorsuGreyboxBuilder.WholesaleCenter;
            Put("Table_Chairs", c + new Vector3(18.0f, 0, 6.0f), 15f);
            Put("Umbrella_Market", c + new Vector3(19.0f, 0, -3.0f), 0f);
            Put("Table_Chairs", c + new Vector3(18.5f, 0, -3.0f), -20f);
            Put("Barrels_Tires", c + new Vector3(16.5f, 0, 4.0f), -90f);
            Put("Barrels_Tires", c + new Vector3(-27.0f, 0, 12.0f), 90f);
            Put("Sack_Stack", c + new Vector3(-27.5f, 0, 3.0f), 90f);
            Put("Sack_Stack", c + new Vector3(-27.5f, 0, 6.5f), 85f);
            Put("Handcart", c + new Vector3(0.5f, 0, -5.0f), 30f);
            Put("Handcart", c + new Vector3(4.0f, 0, 13.5f), -70f);
            Put("Handcart", c + new Vector3(-14.0f, 0, -7.5f), 160f);
            Put("Pile_Melons", c + new Vector3(-2.0f, 0, 3.5f), 180f);
            Put("Pile_Watermelons", c + new Vector3(3.0f, 0, 3.5f), 180f);
        }

        // ---------------------------------------------------------------- кафешки
        static void FoodCourt()
        {
            // фуд-корт на восточном краю оптовки: лицом на запад, во двор
            Put("Cafe_Chaikhana", new Vector3(-34f, 0, 96f), -90f);
            Put("Cafe_Shashlik", new Vector3(-34f, 0, 86.5f), -90f);
            Put("Cafe_Tandoor", new Vector3(-34f, 0, 79f), -90f);
            Put("Cafe_Kvass", new Vector3(-35f, 0, 71.5f), -90f);
            Put("Cafe_Juice", new Vector3(-34.5f, 0, 64.5f), -90f);
            foreach (var (z, yaw) in new[] { (91f, 10f), (82.5f, -15f), (75f, 30f) })
                Put("Table_Chairs", new Vector3(-40.5f, 0, z), yaw);
            Put("Umbrella_Market", new Vector3(-41f, 0, 68f), 0f);
            // у метро: квас и соки — попить сразу с дороги
            Put("Cafe_Kvass", new Vector3(37f, 0, 98f), -90f);
            Put("Cafe_Juice", new Vector3(13f, 0, 100f), 90f);
        }

        // ---------------------------------------------------------------- утилиты
        static GameObject Put(string name, Vector3 pos, float yaw)
        {
            foreach (var r in KeepClear)
                if (r.Contains(new Vector2(pos.x, pos.z))) { _skipped++; return null; }
            var go = ChorsuArtDresser.Place($"{Props}/SM_{name}.fbx", _parent, pos, yaw, _rep);
            if (go == null) return null;
            ChorsuPropsDresser.AddBoundsCollider(go);
            var box = go.GetComponent<BoxCollider>();
            if (box != null && Blocked(go, box))
            {
                Object.DestroyImmediate(go);
                _skipped++;
                return null;
            }
            Physics.SyncTransforms();
            _rep.Props++;
            return go;
        }

        /// <summary>Модель без коллайдера (гирлянды): ставится всегда.</summary>
        static void Deco(string name, Vector3 pos, float yaw, float sx)
        {
            var go = ChorsuArtDresser.Place($"{Props}/SM_{name}.fbx", _parent, pos, yaw, _rep);
            if (go == null) return;
            go.transform.localScale = new Vector3(sx, 1f, 1f);
            _rep.Props++;
        }

        /// <summary>Пересекается ли коллайдер (без нижних 15 см — земля) с чужими коллайдерами сцены.</summary>
        static bool Blocked(GameObject go, BoxCollider box)
        {
            Physics.SyncTransforms();
            var size = box.size;
            var center = box.center + Vector3.up * 0.1f;
            size.y = Mathf.Max(0.05f, size.y - 0.2f);
            var t = go.transform;
            var hits = Physics.OverlapBox(t.TransformPoint(center), Vector3.Scale(size, t.lossyScale) * 0.5f, t.rotation,
                ~0, QueryTriggerInteraction.Ignore);
            foreach (var h in hits)
                if (h != box && !h.transform.IsChildOf(t)) return true;
            return false;
        }
    }
}
