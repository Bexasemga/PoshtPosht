using Posht.Core;
using Posht.Gameplay.NPC;
using UnityEngine;

namespace Posht.EditorTools.Generators
{
    /// <summary>
    /// Продолжение «[Places]» (2026-12-24): «Bakery» — нонвойхона с рядом тандыров, «Food» — ряд уличной еды с общими столами,
    /// «Domes» — два малых торговых купола на западном пустыре и сквер рядом, «Madrasa» — тихая жизнь двора Кукельдаша.
    /// Модели — BlenderScripts/generate_food.py. Во дворе медресе только сидящие и беседующие: ни музыки, ни торга, ни шуток.
    /// </summary>
    public static partial class ChorsuAmbientLifeBuilder
    {
        public static readonly Vector3 BakeryPos = new(62f, 0f, -35.4f), FoodPos = new(93f, 0f, -35.6f), DomesPos = new(-72f, 0f, -40.5f);
        static readonly float[] DomeX = { -12f, 12f };
        const float FloorY = 0.1f;

        static void BuildFoodPlaces(Transform root)
        {
            Physics.SyncTransforms();
            Debug.Log($"[Places] место под новое — пекарня: {Overlap(BakeryPos, new Vector3(5.8f, 1.1f, 2.8f))}; еда: {Overlap(FoodPos + new Vector3(0, 0, 2.6f), new Vector3(12.8f, 1.1f, 4.6f))}; "
                    + $"купол 1: {Overlap(DomesPos + Vector3.right * DomeX[0], new Vector3(5.4f, 1.1f, 5.4f))}; купол 2: {Overlap(DomesPos + Vector3.right * DomeX[1], new Vector3(5.4f, 1.1f, 5.4f))}");
            BuildBakery(Place(root, "Bakery", BakeryPos, 0f));
            BuildFood(Place(root, "Food", FoodPos, 0f));
            BuildDomes(Place(root, "Domes", DomesPos, 0f));
            BuildMadrasa(Place(root, "Madrasa", ChorsuGreyboxBuilder.KukeldashCenter, 0f));
        }

        /// <summary>Человек на полу заданной высоты (под навесом луч «ищу землю» попадает в прилавок или крышу).</summary>
        static GameObject Stand(string model, Transform g, Vector3 local, float yaw)
        {
            var go = Actor(model, g, g.TransformPoint(local), g.eulerAngles.y + yaw);
            if (go) go.transform.position = g.TransformPoint(local);
            return go;
        }

        static void Scene(Transform g, string name, MarketScene.Kind kind, params (string model, Vector3 local, float yaw)[] people)
        {
            var t = Child(g, name);
            foreach (var (m, p, y) in people) Stand(m, t, p, y);
            t.gameObject.AddComponent<MarketScene>().kind = kind;
        }

        // ================================================================= нонвойхона
        static void BuildBakery(Transform p)
        {
            var decor = p.Find("Decor");
            Prop("Bakery", decor, Vector3.zero, 0, false);
            Box(decor, "Floor", new Vector3(0, FloorY / 2, 0), new Vector3(11.7f, FloorY, 5.7f));
            Box(decor, "Back", new Vector3(0, 1.6f, -2.56f), new Vector3(11.4f, 3f, 0.3f));
            foreach (float s in new[] { -1f, 1f })
            {
                Box(decor, "Side", new Vector3(s * 5.58f, 1.6f, -1.46f), new Vector3(0.26f, 3f, 2.1f));
                Box(decor, "Counter", new Vector3(s * 3.3f, 0.75f, 1.75f), new Vector3(3.8f, 1.3f, 0.85f));
                foreach (float x in new[] { s * 5.45f, s * 1.9f }) Box(decor, "Column", new Vector3(x, 1.6f, 2.3f), new Vector3(0.32f, 3f, 0.32f));
            }
            Box(decor, "Dough", new Vector3(0, 0.5f, 0.35f), new Vector3(2.5f, 0.8f, 0.8f));
            foreach (float x in new[] { -3.9f, -1.3f, 1.3f, 3.9f })
            {
                Prop("Bakery_Oven", decor, new Vector3(x, FloorY, -1.45f), 0, false);
                Prop("CookFill_Oven", decor, new Vector3(x, FloorY, -1.45f), 0, false).name = "CookFill_Oven" + (x == -1.3f ? "_Play" : "");   // эту печь занимает мини-игра
                Box(decor, "Oven", new Vector3(x, 0.75f, -1.6f), new Vector3(2.5f, 1.3f, 1.5f));
            }
            Carve(Spot(decor, "Carve", Vector3.zero), new Vector3(11.8f, 1.5f, 5.8f));
            foreach (float x in new[] { -2.8f, 0f, 2.8f }) Hang("StallLamp_Lantern", decor, new Vector3(x, 3.2f, 0.9f), x * 20f);
            foreach (float x in new[] { -1.4f, 0f, 1.4f }) Hang("Sign_Lamp", decor, new Vector3(x, 4.4f, 3.08f));
            foreach (float s in new[] { -1f, 1f }) Prop("Tub_Oleander", decor, new Vector3(s * 6.5f, 0, 2.6f), 0);
            Prop("Bicycle_Loaded", decor, new Vector3(-7.4f, 0, 0.4f), 15);

            var g = Spot(p, "People_Bakers", Vector3.zero);
            // двое у тандыров, один месит тесто; продавцы за витринами, перед ними — очередь
            Scene(g, "Ovens", MarketScene.Kind.Chat, ("Vendor2", new Vector3(-3.4f, FloorY, 0.05f), 188), ("Restaurateur", new Vector3(1.6f, FloorY, -0.3f), 185));
            Scene(g, "SellL", MarketScene.Kind.Bargain, ("Granny2", new Vector3(-3.1f, FloorY, 1.05f), 0), ("Kelin", new Vector3(-3.3f, 0, 3.4f), 180), ("Boy", new Vector3(-2.4f, 0, 3.7f), 190));
            Scene(g, "SellR", MarketScene.Kind.Bargain, ("SpiceSeller", new Vector3(3.2f, FloorY, 1.05f), 0), ("BuyerM", new Vector3(3.2f, 0, 3.4f), 180), ("Granny", new Vector3(4.1f, 0, 3.7f), 200), ("Student", new Vector3(4.9f, 0, 4.2f), 215));
            Spot(p, "Glow", new Vector3(0, 0.95f, 0.1f));               // дрожащий отсвет печей (App/PlaceGlow)
        }

        // ================================================================= ряд уличной еды
        static void BuildFood(Transform p)
        {
            var decor = p.Find("Decor");
            const float step = 6.5f;
            string[] shops = { "Food_Plov", "Food_Shashlik", "Food_Somsa", "Food_Lagmon" };
            string[] cooks = { "Restaurateur", "Aka", "Vendor2", "Opa" };
            string[] guests = { "Tourist", "Worker", "YoungWoman", "Businessman", "Uncle", "Student", "BuyerF", "Youth" };
            for (int i = 0; i < 4; i++)
            {
                var at = new Vector3((i - 1.5f) * step, 0, 0);
                Prop(shops[i], decor, at, 0, false);
                if (i == 1) Prop("CookFill_Kebab", decor, at, 0, false).name = "CookFill_Kebab_Play";
                Box(decor, "Floor", at + new Vector3(0, FloorY / 2, 0), new Vector3(6.2f, FloorY, 4f));
                Box(decor, "Back", at + new Vector3(0, 1.4f, -1.75f), new Vector3(6.1f, 2.8f, 0.35f));
                Box(decor, "Front", at + new Vector3(0, 0.55f, 1.0f), new Vector3(5.2f, 0.9f, 1.1f));   // очаг и прилавок одним бруском: за него не заходят
                foreach (float x in new[] { -2.8f, 2.8f }) Box(decor, "Post", at + new Vector3(x, 1.4f, 0.4f), new Vector3(0.34f, 2.8f, 2.9f));
                Carve(Spot(decor, "Carve", at), new Vector3(6.4f, 1.5f, 4f));
                foreach (float x in new[] { -1.35f, 1.35f }) Hang(i % 2 == 0 ? "StallLamp_Lantern" : "StallLamp_Bulb", decor, at + new Vector3(x, 2.9f, 0.5f), x * 30f);
                foreach (float x in new[] { -0.7f, 0.7f }) Hang("Sign_Lamp", decor, at + new Vector3(x, 3.7f, 2.05f));

                var g = Spot(p, "People_" + shops[i], at);
                Scene(g, "Order", MarketScene.Kind.Bargain, (cooks[i], new Vector3(i == 1 ? -0.6f : 0.5f, FloorY, -0.1f), 0), (guests[i * 2], new Vector3(0.4f, 0, 2.6f), 180), (guests[i * 2 + 1], new Vector3(1.4f, 0, 2.9f), 200));
            }
            // общие столы: едят лицом друг к другу
            string[] eat = { "Elder", "Granny", "Worker", "Girl", "ElderWhite", "Kelin", "BuyerM", "Boy", "Opa", "Student", "YoungWoman", "Uncle", "Granny2", "Boy2", "Tourist", "Businessman" };
            int k = 0;
            for (int t = 0; t < 4; t++)
            {
                var at = new Vector3((t - 1.5f) * step, 0, 5.7f);
                Prop("Food_Table", decor, at, 0, false);
                Box(decor, "Table", at + new Vector3(0, 0.4f, 0), new Vector3(3.2f, 0.8f, 2f));
                Carve(Spot(decor, "TableNav", at), new Vector3(3.4f, 1.2f, 2.3f));
                var g = Spot(p, $"People_Table{t}", at);
                var s = Child(g, "Eat");
                foreach (var (x, z) in new[] { (-0.95f, -0.84f), (0.5f, -0.84f), (-0.4f, 0.84f), (1.05f, 0.84f) })
                    SitBench(eat[k++ % eat.Length], s, g.TransformPoint(new Vector3(x + (t % 2) * 0.12f, 0, z)), z < 0 ? 0 : 180);
                s.gameObject.AddComponent<MarketScene>().kind = MarketScene.Kind.Bench;
            }
            // вечер: столбы с лампочками зигзагом над столами
            foreach (float x in new[] { -13.4f, 0f, 13.4f }) Lamp("Lamp_Classic2", decor, new Vector3(x, 0, 7.6f), 0);
            for (int i = 0; i < 4; i++)
            {
                float x = (i - 1.5f) * step;
                float to = i < 2 ? (i == 0 ? -13.4f : 0f) : i == 2 ? 0f : 13.4f;
                Garland(decor, new Vector3(x - 2.9f, 3.05f, 2.0f), new Vector3(to, 3.3f, 7.6f));
                Garland(decor, new Vector3(x + 2.9f, 3.05f, 2.0f), new Vector3(i == 0 ? 0f : i == 3 ? 0f : to, 3.3f, 7.6f));
            }
        }

        // ================================================================= малые купола и сквер
        static void BuildDomes(Transform p)
        {
            var decor = p.Find("Decor");
            string[] sellers = { "SpiceSeller", "Granny2", "Vendor2", "Opa", "ElderWhite", "Kelin", "Uncle", "Granny" };
            string[] buyers = { "Tourist", "BuyerF", "Student", "Businessman", "YoungWoman", "BuyerM", "Girl", "Youth" };
            for (int n = 0; n < 2; n++)
            {
                var c = Spot(decor, "Dome" + n, new Vector3(DomeX[n], 0, 0));
                Prop("Small_Dome", c, Vector3.zero, 0, false);
                for (int i = 0; i < 8; i++)
                {
                    float a = (22.5f + 45f * i) * Mathf.Deg2Rad;
                    Box(c, "Pier", new Vector3(Mathf.Sin(a) * 5.2f, 2.1f, Mathf.Cos(a) * 5.2f), new Vector3(0.8f, 4.2f, 0.8f));
                }
                foreach (float yaw in new[] { 0f, 45f })                     // восьмигранный пол из двух квадратов
                    Box(Spot(c, "Floor" + yaw, Vector3.zero, yaw), "Floor", new Vector3(0, 0.06f, 0), new Vector3(8.4f, 0.12f, 8.4f));
                Carve(c, new Vector3(9.6f, 1.5f, 9.6f));
                var g = Spot(p, "People_Dome" + n, c.localPosition);
                for (int s = 0; s < 4; s++)
                {
                    var side = Spot(g, "Side" + s, Vector3.zero, 45f + 90f * s);
                    Box(Spot(c, "CounterAt" + s, Vector3.zero, 45f + 90f * s), "Counter", new Vector3(0, 0.55f, 2.3f), new Vector3(2.7f, 0.9f, 0.95f));
                    if ((s + n) % 4 == 3) Scene(side, "Trade", MarketScene.Kind.Chat, (sellers[n * 4 + s], new Vector3(0, 0.12f, 1.45f), 0));
                    else Scene(side, "Trade", MarketScene.Kind.Bargain, (sellers[n * 4 + s], new Vector3(0, 0.12f, 1.45f), 0), (buyers[n * 4 + s], new Vector3(0.3f, 0.12f, 3.35f), 185));
                    Hang("StallLamp_Lantern", c, Quaternion.Euler(0, 45f + 90f * s, 0) * new Vector3(0, 4.25f, 2.6f));
                }
            }
            // между куполами — цветник и скамьи
            TryProp("Flowerbed_Star", decor, Vector3.zero, 0, 2f);
            foreach (float s in new[] { -1f, 1f })
            {
                TryProp("Bench", decor, new Vector3(0, 0, s * 3.6f), s > 0 ? 180 : 0, 0.8f);
                Lamp("Lamp_Classic2", decor, new Vector3(s * 4.6f, 0, 4.4f), 0);
            }
            var rest = Spot(p, "People_Rest", new Vector3(0, 0, 3.6f));
            foreach (var (m, x) in new[] { ("Elder", -0.4f), ("Granny", 0.4f) }) SitBench(m, rest, rest.TransformPoint(new Vector3(x, 0, 0)), 180);
            rest.gameObject.AddComponent<MarketScene>().kind = MarketScene.Kind.Bench;
            // пустые полосы южнее рядов — тенистые аллеи: деревья, цветники и скамьи через одно
            foreach (var (x0, x1) in new[] { (-116f, -46f), (64f, 110f) })
                for (float x = x0; x <= x1; x += 7f)
                {
                    int i = Mathf.RoundToInt((x - x0) / 7f);
                    var local = new Vector3(x, 0, -79.5f) - DomesPos;
                    if (i % 2 == 0) { if (TryProp(i % 4 == 0 ? "Flora_Mulberry" : "Flora_Chinar", decor, local, x * 13f, 0.9f, false)) Box(decor, "Trunk", local + Vector3.up * 1.2f, new Vector3(0.6f, 2.4f, 0.6f)); }
                    else if (i % 4 == 1) TryProp("Flowerbed_Star", decor, local, 0, 2f);
                    else { TryProp("Bench", decor, local, 0, 0.8f); Lamp("Lamp_Classic2", decor, local + new Vector3(2.2f, 0, 0), 0); }
                }
        }

        static bool TryProp(string model, Transform decor, Vector3 local, float yaw, float r, bool solid = true)
        {
            string busy = Overlap(decor.TransformPoint(local), new Vector3(r, 1.1f, r));
            if (busy != "нет") { Debug.LogWarning($"[Places] {model} {decor.TransformPoint(local)}: место занято ({busy})"); return false; }
            return Prop(model, decor, local, yaw, solid);
        }

        // ================================================================= двор Кукельдаша
        static void BuildMadrasa(Transform p)
        {
            var decor = p.Find("Decor");
            // скамьи и тапчаны ставит ChorsuPropsDresser.Park; здесь — тень, цветы у худжр и люди
            foreach (float s in new[] { -1f, 1f })
            {
                foreach (float z in new[] { -2.4f, 2.4f }) Lamp("Lamp_Classic2", decor, new Vector3(s * 14f, 0, z), 90);
                foreach (float z in new[] { -8.6f, 8.6f })
                    foreach (float x in new[] { 3.4f, 8.8f, 13.6f }) TryProp(x > 8f && x < 9f ? "Pot_Marigold" : "Pot_Geranium_A", decor, new Vector3(s * x, 0, z), x * 40f, 0.25f, false);
            }
            var talk = Spot(p, "People_Benches", Vector3.zero);
            foreach (var (m, x, z) in new[] { ("Student", -6.35f, 7.6f), ("ElderWhite", -5.65f, 7.6f), ("Youth", 6f, 7.6f), ("Elder", 6.3f, -7.6f) })
            {
                var one = Spot(talk, "Seat_" + m, new Vector3(x, 0, z));
                SitBench(m, one, one.position, z > 0 ? 180 : 0);
                one.gameObject.AddComponent<MarketScene>().kind = MarketScene.Kind.Bench;
            }
            Scene(talk, "Teacher", MarketScene.Kind.Chat, ("Opa", new Vector3(-10.2f, 0, 1.2f), 70), ("Student", new Vector3(-8.9f, 0, 1.7f), 250), ("Youth", new Vector3(-9.2f, 0, 0.4f), 300));
        }
    }
}
