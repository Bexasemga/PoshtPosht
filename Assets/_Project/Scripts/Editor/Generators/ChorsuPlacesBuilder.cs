using System.Linq;
using Posht.App;
using Posht.Core;
using Posht.Gameplay.NPC;
using UnityEditor;
using UnityEngine;
using UnityEngine.AI;

namespace Posht.EditorTools.Generators
{
    /// <summary>
    /// Новые места на пустых участках (2026-12-22), корень «[Places]»: «Dorvoz» — канатоходцы между оптом и фонтаном, «Crafts» — ряд
    /// ремесленников у восточного края, «Flea» — блошиный рынок на юго-западном пустыре, «Yard» — двор махалли у северного арыка.
    /// Модели — BlenderScripts/generate_places.py, оживление — App/StreetPlaces. Свободные участки ищет FreeSpaceMap.
    /// В каждом месте: Decor — стоит всегда, People… — включается рядом, Show… — видно издалека.
    /// </summary>
    public static partial class ChorsuAmbientLifeBuilder
    {
        public static readonly Vector3 DorvozPos = new(-64f, 0f, 54.5f), CraftsPos = new(96.9f, 0f, -4.5f),
            FleaPos = new(-82f, 0f, -110.5f), YardPos = new(-41f, 0f, 107.5f);

        static Transform Spot(Transform parent, string name, Vector3 local, float yaw = 0f)
        {
            var t = Child(parent, name);
            t.localPosition = local; t.localRotation = Quaternion.Euler(0, yaw, 0);
            return t;
        }

        static void Box(Transform parent, string name, Vector3 center, Vector3 size)
        {
            var g = new GameObject("Col_" + name) { layer = ProjectLayers.Environment };
            g.transform.SetParent(parent, false);
            g.transform.localPosition = center;
            g.AddComponent<BoxCollider>().size = size;
        }

        /// <summary>Фонарь на столбе: твёрдый только столб. Занятое место — пропуск и строка в логе.</summary>
        static void Lamp(string model, Transform decor, Vector3 local, float yaw)
        {
            var at = decor.TransformPoint(local);
            string busy = Overlap(at, new Vector3(0.35f, 1.1f, 0.35f));
            if (busy != "нет") { Debug.LogWarning($"[Places] {model} {at}: место занято ({busy})"); return; }
            Prop(model, decor, local, yaw, false);
            Box(decor, "LampPost", local + Vector3.up * 1.2f, new Vector3(0.3f, 2.4f, 0.3f));
        }

        /// <summary>Светильник под навесом; local — точка подвеса.</summary>
        static void Hang(string model, Transform decor, Vector3 local, float yaw = 0f) =>
            ChorsuArtDresser.Place($"{PropsDir}/SM_{model}.fbx", decor, decor.TransformPoint(local), decor.eulerAngles.y + yaw, _feastRep);

        /// <summary>Гирлянда лампочек (модель 8 м) между двумя точками.</summary>
        static void Garland(Transform decor, Vector3 a, Vector3 b)
        {
            Vector3 from = decor.TransformPoint(a), d = decor.TransformPoint(b) - from;
            var go = ChorsuArtDresser.Place($"{PropsDir}/SM_Garland_Bulbs_8m.fbx", decor, from, 0f, _feastRep);
            if (!go) return;
            var side = Vector3.Cross(d, Vector3.up).normalized;
            go.transform.rotation = Quaternion.LookRotation(side, Vector3.Cross(side, d).normalized);
            go.transform.localScale = new Vector3(d.magnitude / 8f, 1f, 1f);
        }

        static Animator Anim(GameObject go) => go ? go.GetComponentInChildren<Animator>() : null;

        static void NoBody(GameObject go)
        {
            if (go.TryGetComponent<CapsuleCollider>(out var c)) c.enabled = false;
            if (go.TryGetComponent<NavMeshObstacle>(out var o)) o.enabled = false;
        }

        /// <summary>Сидящий на скамье или табурете; pos — точка на полу под сиденьем (сиденье 0.45 м).</summary>
        static GameObject SitBench(string model, Transform parent, Vector3 pos, float yaw)
        {
            var go = Actor(model, parent, pos, yaw);
            if (!go) return null;
            go.name = model + "_Sit";
            go.transform.position = pos;
            NoBody(go);
            return go;
        }

        internal static void BuildPlaces()
        {
            _feastRep = new ChorsuArtDresser.Report();
            var old = GameObject.Find("[Places]");
            if (old) Object.DestroyImmediate(old);
            var root = new GameObject("[Places]").transform;
            var report = $"канат: {Overlap(DorvozPos, new Vector3(9.5f, 1.1f, 4.5f))}; задник: {Overlap(DorvozPos + new Vector3(0, 0, 9.2f), new Vector3(5.3f, 1.1f, 1.2f))}; мастера: {Overlap(CraftsPos, new Vector3(2.6f, 1.1f, 12.9f))}; "
                       + $"блошиный: {Overlap(FleaPos, new Vector3(21f, 1.1f, 6.8f))}; двор: {Overlap(YardPos, new Vector3(9.6f, 1.1f, 4.2f))}";
            BuildDorvoz(Place(root, "Dorvoz", DorvozPos, 0f));
            BuildCrafts(Place(root, "Crafts", CraftsPos, -90f));
            BuildFlea(Place(root, "Flea", FleaPos, 0f));
            BuildYard(Place(root, "Yard", YardPos, 180f));
            BuildFoodPlaces(root);
            ChorsuMetroBuilder.Life(Actor, (m, g, at, yaw) => SitBench(m, g, at, yaw));
            BuildPark();
            foreach (var t in root.GetComponentsInChildren<Transform>(true).Where(t => t.name == "Decor").SelectMany(d => d.GetComponentsInChildren<Transform>(true)))
            {
                t.gameObject.layer = ProjectLayers.Environment;       // контактные тени берут только этот слой
                GameObjectUtility.SetStaticEditorFlags(t.gameObject, StaticEditorFlags.ContributeGI | StaticEditorFlags.ReflectionProbeStatic);
            }
            foreach (var z in Object.FindObjectsByType<Posht.Gameplay.World.RespectZone>(FindObjectsSortMode.None))
            {
                var b = z.GetComponent<BoxCollider>().bounds;
                foreach (Transform p in root)
                    if (p.name != "Madrasa" && Mathf.Sqrt(b.SqrDistance(p.position)) < 14f) Debug.LogError($"[Places] {p.name} рядом с {z.name}");
            }
            Debug.Log($"[Places] моделей {_feastRep.Placed}, не найдено {_feastRep.Missing.Count}, людей {root.GetComponentsInChildren<Animator>(true).Length}; чужое на месте — {report}");
        }

        static Transform Place(Transform root, string name, Vector3 pos, float yaw)
        {
            var t = Child(root, name);
            t.SetPositionAndRotation(Ground(pos), Quaternion.Euler(0, yaw, 0));
            Child(t, "Decor");
            return t;
        }

        // ================================================================= канатоходцы
        static void BuildDorvoz(Transform p)
        {
            var decor = p.Find("Decor");
            Prop("Dorvoz_Rig", decor, Vector3.zero, 0, false);
            foreach (float x in new[] { -8.95f, 8.95f }) foreach (float z in new[] { -1.9f, 1.9f }) Box(decor, "Mast", new Vector3(x, 1.2f, z * 0.82f), new Vector3(0.5f, 2.4f, 0.8f));
            foreach (float x in new[] { -14.8f, 14.8f }) Box(decor, "Stake", new Vector3(x, 0.4f, 0), new Vector3(0.5f, 0.8f, 0.5f));
            var ring = Spot(decor, "Ring", Vector3.zero);
            Carve(ring, new Vector3(17f, 1.5f, 6.4f));
            // арба с реквизитом и лавки для зрителей
            Prop("Arba_Cart", decor, new Vector3(-12.2f, 0, 4.6f), 60);
            Prop("Barrels_Tires", decor, new Vector3(12.6f, 0, 4.4f), 20);
            foreach (float x in new[] { -4.2f, 0f, 4.2f }) Prop("Bench", decor, new Vector3(x, 0, 6.6f), 180);
            // задник: пять сюзане в резной раме — за спиной у северных зрителей, закрывает голую стену складов; вечером его освещает рампа
            const float backZ = 8.8f;
            Prop("Show_Backdrop", decor, new Vector3(0, 0, backZ), 180, false);
            Box(decor, "Backdrop", new Vector3(0, 1.85f, backZ), new Vector3(10.3f, 3.7f, 0.46f));
            Box(decor, "BackdropStruts", new Vector3(0, 0.6f, backZ + 0.75f), new Vector3(10f, 1.2f, 1.1f));
            Carve(Spot(decor, "BackdropNav", new Vector3(0, 0, backZ + 0.5f)), new Vector3(10.6f, 2f, 2.2f));
            foreach (float x in new[] { -3.92f, 0f, 3.92f }) Prop("Foot_Light", decor, new Vector3(x, 0, backZ - 1.5f), 0, false);
            foreach (float x in new[] { -0.95f, 0.95f }) Hang("Sign_Lamp", decor, new Vector3(x, 4.68f, backZ), 180);
            // реквизит полвонов у ковра, тюбетейка для монет — у края круга
            Prop("Show_Props", decor, new Vector3(5f, 0, 2.75f), 180, false); Box(decor, "Chest", new Vector3(5f, 0.45f, 2.75f), new Vector3(1.3f, 0.9f, 0.8f));
            Prop("Show_Hat", decor, new Vector3(1.4f, 0, -3.95f), 12, false);
            // вечер: лампочки по наклонным канатам видны через всю площадь, фонари — по углам круга
            foreach (float s in new[] { -1f, 1f }) Garland(decor, new Vector3(s * 8.95f, 6.12f, 0), new Vector3(s * 14.7f, 0.45f, 0));
            foreach (float x in new[] { -10.8f, 10.8f }) foreach (float z in new[] { -7.4f, 7.6f }) Lamp("Lamp_Classic2", decor, new Vector3(x, 0, z), 90);
            // под площадками мачт — по два прожектора на круг: видны и артист, и зрители
            foreach (float s in new[] { -1f, 1f }) foreach (float z in new[] { -0.22f, 0.22f }) Hang("Show_Flood", decor, new Vector3(s * 8.2f, 6.1f, z), s * -90f + z * s * 60f);
            var stand = new Vector3(-9.9f, 0, -5.2f);
            Prop("Follow_Stand", decor, stand, 0, false); Box(decor, "Projector", stand + Vector3.up * 0.8f, new Vector3(0.7f, 1.6f, 0.7f));

            // канатоходец
            var show = Spot(p, "Show", Vector3.zero);
            // прожектор на треноге — с юга, откуда подходят зрители; голову поворачивает App/PlaceGlow
            var head = Spot(show, "Projector", stand + Vector3.up * 1.42f);
            head.localRotation = Quaternion.LookRotation(new Vector3(0, 6.6f, 0) - head.localPosition);
            var spot = ChorsuArtDresser.Place($"{PropsDir}/SM_Follow_Spot.fbx", head, head.position, 0, _feastRep);
            if (spot) spot.transform.localRotation = Quaternion.identity;
            var hero = Actor("Dorvoz", show, p.position, 90);
            hero.name = "Dorvoz_Artist";
            NoBody(hero);
            hero.transform.position = p.TransformPoint(new Vector3(-RopeWalker.Edge, RopeWalker.HeightAt(RopeWalker.Edge), 0));
            var hold = Spot(hero.transform, "Hold", new Vector3(0, 1.0f, 0.30f));
            var pole = ChorsuArtDresser.Place($"{PropsDir}/SM_Dorvoz_Pole.fbx", hold, hold.position, 0, _feastRep);
            pole.transform.localPosition = Vector3.zero; pole.transform.localRotation = Quaternion.identity;
            var walk = Anim(hero).gameObject.AddComponent<RopeWalker>();
            walk.rig = p; walk.body = hero.transform; walk.pole = hold;
            walk.left = Spot(hold, "GripL", new Vector3(-0.42f, 0, 0)); walk.right = Spot(hold, "GripR", new Vector3(0.42f, 0, 0));

            // музыканты и плясуны на ковре
            var band = Spot(p, "People_Band", new Vector3(0, 0, -1));
            Musician(band, "Vendor2", Performer.Play.Drum, "Doira", new Vector3(-6.3f, 0, 0.6f), 60);
            Musician(band, "Restaurateur", Performer.Play.Horn, "Karnay", new Vector3(-6.7f, 0, 2.0f), 78);
            Musician(band, "SpiceSeller", Performer.Play.Horn, "Surnay", new Vector3(-6.0f, 0, -0.7f), 45);
            MarketGroup(band, "Clowns", MarketScene.Kind.Dance, ("Aka", new Vector3(-0.8f, 0, 0.8f), 160), ("Boy2", new Vector3(1.0f, 0, 1.3f), 200));

            // зрители: дугой с юга и севера, все смотрят на канатоходца
            string[] who = { "Granny", "Student", "BuyerF", "Uncle", "Girl", "Tourist", "Kelin", "BuyerM", "Elder", "Boy", "YoungWoman", "Opa", "Businessman", "Granny2", "Worker", "ElderWhite" };
            int k = 0;
            foreach (int side in new[] { -1, 1 })
            {
                var crowd = Spot(p, side < 0 ? "People_South" : "People_North", new Vector3(0, 0, side * 5.4f));
                for (int i = 0; i < 8; i++)
                {
                    float x = -6.6f + i * 1.9f + (float)_rng.NextDouble() * 0.7f, z = side * (5.3f + 0.45f * Mathf.Abs(Mathf.Sin(i * 1.7f)) - 0.05f * Mathf.Abs(x));
                    if (side > 0 && (i == 1 || i == 4)) { Watch(SitBench(who[k++ % who.Length], crowd, p.TransformPoint(new Vector3(i == 1 ? -4.3f : 0.3f, 0, 6.6f)), 180), hero.transform, true); continue; }
                    Watch(Actor(who[k++ % who.Length], crowd, p.TransformPoint(new Vector3(x, 0, z)), side < 0 ? -x * 3f : 180 + x * 3f), hero.transform, false);
                }
            }
        }

        static void Watch(GameObject go, Transform target, bool sit)
        {
            var a = Anim(go);
            if (!a) return;
            a.gameObject.AddComponent<Watcher>().target = target;
            if (sit) Bench(go.transform);
        }

        /// <summary>Поза «на скамейке» у одиночного сидящего (без реплик соседям).</summary>
        static void Bench(Transform go) => go.gameObject.AddComponent<MarketScene>().kind = MarketScene.Kind.Bench;

        // ================================================================= ряд ремесленников
        static void BuildCrafts(Transform p)
        {
            var decor = p.Find("Decor");
            const float step = 6.5f, floor = 0.1f;
            string[] shops = { "Craft_Potter", "Craft_Smith", "Craft_Carver", "Craft_Beshik" };
            var at = new Vector3[4];
            for (int i = 0; i < 4; i++)
            {
                at[i] = new Vector3((i - 1.5f) * step, 0, 0);
                Prop(shops[i], decor, at[i], 0, false);
                Box(decor, "Back", at[i] + new Vector3(0, 1.4f, -1.4f), new Vector3(6.1f, 2.8f, 1.1f));
                Box(decor, "Bench", at[i] + new Vector3(0, 0.5f, 1.05f), new Vector3(i == 1 ? 0.7f : i == 3 ? 0.9f : 1.9f, 1f, 0.7f));
                foreach (float x in new[] { -2.8f, 2.8f }) Box(decor, "Post", at[i] + new Vector3(x, 1.4f, 1.0f), new Vector3(0.34f, 2.8f, 1.7f));
                Carve(Spot(decor, "Carve", at[i]), new Vector3(6.2f, 1.5f, 3.9f));
                // две лампы под потолочными балками (низ балок 2.9 м): у кузнеца и резчика — голые, у остальных — фонари
                foreach (float x in new[] { -1.35f, 1.35f }) Hang(i is 1 or 2 ? "StallLamp_Bulb" : "StallLamp_Lantern", decor, at[i] + new Vector3(x, 2.9f, 0.5f), x * 30f);
                foreach (float x in new[] { -0.7f, 0.7f }) Hang("Sign_Lamp", decor, at[i] + new Vector3(x, 3.7f, 2.05f));       // «гуси» над вывеской
            }
            foreach (float x in new[] { -4.6f, 4.6f }) Lamp("Lamp_Classic2", decor, new Vector3(x, 0, 8.4f), 0);
            for (int i = 0; i < 3; i++) Prop("Tub_Oleander", decor, new Vector3((i - 1) * step, 0, 2.5f), 0);
            Prop("Bench", decor, new Vector3(-6.5f, 0, 8.3f), 180); Prop("Bench", decor, new Vector3(6.5f, 0, 8.3f), 180);
            // шелковица — сбоку от ряда: перед навесами она закрывала мастеров
            Prop("Tree_Mulberry", decor, new Vector3(-15.2f, 0, 4.6f), 40, false); Box(decor, "Trunk", new Vector3(-15.2f, 1.2f, 4.6f), new Vector3(0.6f, 2.4f, 0.6f));

            Craftsman Master(string model, int shop, Vector3 local, float yaw, Craftsman.Work work, bool sit, float beat)
            {
                var g = Spot(p, "People_" + shops[shop], at[shop]);
                var pos = g.TransformPoint(local + Vector3.up * floor);
                var go = Actor(model, g, pos, p.eulerAngles.y + yaw);
                go.transform.position = pos;
                if (sit) NoBody(go);
                go.name = shops[shop].Substring(6) + "_Actor";
                var c = Anim(go).gameObject.AddComponent<Craftsman>();
                c.work = work; c.sit = sit; c.beat = beat;
                return c;
            }
            Transform Aim(Craftsman c, Transform parent, Vector3 local) => c.target = Spot(parent, "Aim", local);
            Transform Tool(string model, Transform parent, Vector3 local)
            {
                var go = ChorsuArtDresser.Place($"{PropsDir}/SM_{model}.fbx", parent, parent.TransformPoint(local), parent.eulerAngles.y, _feastRep);
                return go.transform;
            }

            // гончар: табурет за кругом, горшок крутится под ладонями
            var pot = Master("ElderWhite", 0, new Vector3(0, -0.02f, 0.40f), 0, Craftsman.Work.Wheel, true, 1f);
            var potter = p.Find("People_Craft_Potter");
            pot.turn = Tool("Potter_Wheel", potter, new Vector3(0, 0.66f, 1.0f));
            Aim(pot, potter, new Vector3(0, 0.72f, 1.0f));
            // кузнец
            var sm = Master("Smith", 1, new Vector3(-0.05f, 0, 0.46f), 0, Craftsman.Work.Hammer, false, 1.2f);
            var smith = p.Find("People_Craft_Smith");
            sm.tool = Tool("Smith_Hammer", smith, new Vector3(0.3f, 1.2f, 0.7f));
            Spot(smith, "Hearth", new Vector3(1.75f, 1.35f, -0.6f));      // свет углей (App/PlaceGlow)
            Aim(sm, smith, new Vector3(0.02f, 0.83f, 1.0f));
            // резчик (у «дяди» и «бабушки» в модели впечены пакет и корзина — мастерам такие не годятся)
            var cv = Master("SpiceSeller", 2, new Vector3(0, 0, 0.32f), 0, Craftsman.Work.Carve, false, 0.46f);
            var carver = p.Find("People_Craft_Carver");
            cv.tool = Tool("Carver_Mallet", carver, new Vector3(0.3f, 1.1f, 0.7f));
            Aim(cv, carver, new Vector3(0.05f, 0.88f, 0.92f));
            // бешикчи: качает колыбель
            var bk = Master("Vendor2", 3, new Vector3(0.05f, -0.02f, 0.62f), 0, Craftsman.Work.Rock, true, 1f);
            var beshik = p.Find("People_Craft_Beshik");
            var cradle = Spot(beshik, "Cradle", new Vector3(0.1f, floor, 1.32f));
            Tool("Beshik", cradle, Vector3.zero);
            bk.turn = cradle;
            Aim(bk, cradle, new Vector3(0.12f, 0.80f, 0));

            // покупатели и подмастерье
            MarketGroup(potter, "Buyers", MarketScene.Kind.Chat, ("Tourist", new Vector3(-0.9f, 0, 3.4f), 170), ("YoungWoman", new Vector3(0.3f, 0, 3.5f), 190));
            MarketGroup(smith, "Buyers", MarketScene.Kind.Chat, ("Aka", new Vector3(1.6f, 0, 3.5f), 200), ("Boy", new Vector3(-0.5f, 0, 3.4f), 178));
            MarketGroup(carver, "Buyers", MarketScene.Kind.Chat, ("Businessman", new Vector3(0.7f, 0, 3.4f), 185));
            MarketGroup(beshik, "Buyers", MarketScene.Kind.Chat, ("Kelin", new Vector3(-0.5f, 0, 3.5f), 172), ("Granny2", new Vector3(0.6f, 0, 3.4f), 195));
        }

        // ================================================================= блошиный рынок
        static void BuildFlea(Transform p)
        {
            var decor = p.Find("Decor");
            string[] kinds = { "Samovar", "Radio", "Books", "Tools", "Carpet" };
            string[] sellers = { "Elder", "Opa", "Uncle", "Granny", "ElderWhite", "Aka", "Granny2", "Vendor2" };
            string[] buyers = { "Student", "Tourist", "BuyerF", "Youth", "BuyerM", "YoungWoman", "Businessman", "Kelin", "Boy", "Girl" };
            const int perRow = 8; const float step = 5.1f, rowZ = 4.3f;
            int s = 0, b = 0;
            for (int row = 0; row < 2; row++)
                for (int i = 0; i < perRow; i++)
                {
                    float x = (i - (perRow - 1) / 2f) * step + ((i * 7 + row * 3) % 5 - 2) * 0.12f, z = row == 0 ? rowZ : -rowZ;
                    float yaw = (row == 0 ? 180 : 0) + ((i * 5 + row * 2) % 7 - 3) * 2f;
                    string kind = kinds[(i + row * 3) % kinds.Length];
                    var cloth = Prop("Flea_" + kind, decor, new Vector3(x, 0, z), yaw, false);
                    var t = cloth.transform;
                    // товар невысокий, но тачка по нему не едет
                    var col = Spot(t, "Col", Vector3.zero); col.gameObject.layer = ProjectLayers.Environment;
                    var bc = col.gameObject.AddComponent<BoxCollider>(); bc.center = new Vector3(0, 0.25f, 0); bc.size = new Vector3(2.9f, 0.5f, 1.8f);
                    if (kind == "Carpet") { var hi = col.gameObject.AddComponent<BoxCollider>(); hi.center = new Vector3(0, 1f, -0.95f); hi.size = new Vector3(3.1f, 2f, 0.6f); }
                    Carve(col, new Vector3(3.1f, 1.2f, 3.0f));
                    if (i % 3 == 1) Prop("Umbrella_Market", decor, decor.InverseTransformPoint(t.TransformPoint(new Vector3(-1.55f, 0, -1.5f))), yaw, false);

                    if ((i + row) % 2 == 0) Prop("Kerosene_Lamp", decor, decor.InverseTransformPoint(t.TransformPoint(new Vector3(1.64f, 0, 0.7f))), yaw + 25, false);   // вечером торгуют при керосинке

                    var g = Child(p, $"People_{row}{i}");
                    g.position = t.position;
                    float seatX = kind switch { "Samovar" => 0.3f, "Radio" => 0f, "Books" => -0.2f, "Tools" => 0.4f, _ => 1.3f };
                    float seatZ = kind == "Carpet" ? -0.35f : -1.35f;
                    Bench(SitBench(sellers[s++ % sellers.Length], g, t.TransformPoint(new Vector3(seatX, -0.03f, seatZ)), t.eulerAngles.y).transform);
                    if ((i + row) % 3 == 2) continue;
                    // покупатели напротив: приглядываются, иногда берут вещь в руки
                    var look = Child(g, "Buyers");
                    Actor(buyers[b++ % buyers.Length], look, t.TransformPoint(new Vector3(-0.5f, 0, 1.45f)), t.eulerAngles.y + 172);
                    if (i % 2 == 0) Actor(buyers[b++ % buyers.Length], look, t.TransformPoint(new Vector3(0.55f, 0, 1.5f)), t.eulerAngles.y + 188);
                    var ms = look.gameObject.AddComponent<MarketScene>();
                    ms.kind = MarketScene.Kind.Bargain; ms.sellerIndex = -1;
                }
            foreach (float x in new[] { -24f, 24f }) { Prop("Tree_Mulberry", decor, new Vector3(x, 0, 0.6f), x * 3, false); Box(decor, "Trunk", new Vector3(x, 1.2f, 0.6f), new Vector3(0.6f, 2.4f, 0.6f)); }
            foreach (float x in new[] { -10.2f, 10.2f }) Prop("Tree_Mulberry", decor, new Vector3(x, 0, -8.2f), x * 9, false);
            Prop("Bicycle_Loaded", decor, new Vector3(22.2f, 0, -3.6f), 20); Prop("Bicycle", decor, new Vector3(-22.4f, 0, 3.8f), 75);
            Prop("Motorcycle_Sidecar", decor, new Vector3(-22.8f, 0, -5.4f), 60); Prop("Cat_Sleeping", decor, new Vector3(5.6f, 0, 0.4f), 40, false);
            Prop("Bench", decor, new Vector3(22.6f, 0, 3.6f), -90);
            // фонари — в промежутках между подстилками, проход остаётся свободным
            foreach (var (x, z) in new[] { (-15.3f, 3.3f), (-5.1f, -3.3f), (5.1f, 3.3f), (15.3f, -3.3f) }) Lamp("Lamp_Classic2", decor, new Vector3(x, 0, z), 0);
        }

        // ================================================================= двор махалли
        static void BuildYard(Transform p)
        {
            var decor = p.Find("Decor");
            const float hx = 9.45f, hz = 4f;
            void Wall(float x, float z, float yaw)
            {
                Prop("Duval_4m", decor, new Vector3(x, 0, z), yaw, false);
                Box(decor, "Duval", new Vector3(x, 0.6f, z), yaw == 0 ? new Vector3(4f, 1.25f, 0.42f) : new Vector3(0.42f, 1.25f, 4f));
            }
            foreach (float x in new[] { -7.45f, -3.45f, 3.45f, 7.45f }) { Wall(x, hz, 0); Wall(x, -hz, 0); }
            Wall(0, -hz - 0.02f, 0);
            foreach (float x in new[] { -hx, hx }) foreach (float z in new[] { -2f, 2f }) Wall(x, z, 90);
            Prop("Yard_Gate", decor, new Vector3(0, 0, hz), 0, false);
            foreach (float x in new[] { -1.2f, 1.2f }) Box(decor, "Gate", new Vector3(x, 1.25f, hz - 0.2f), new Vector3(0.5f, 2.5f, 1.0f));

            // виноградный айван с тапчаном
            Prop("Aivan_Grape", decor, new Vector3(-6.4f, 0, -1.6f), 0, false);
            foreach (float x in new[] { -8.3f, -4.5f }) foreach (float z in new[] { -3f, -0.2f }) Box(decor, "Post", new Vector3(x, 1.3f, z), new Vector3(0.16f, 2.6f, 0.16f));
            var tap = Prop("Tapchan", decor, new Vector3(-6.4f, 0, -1.9f), 0);
            // нарды: столик между двумя скамьями
            Prop("Nardy", decor, new Vector3(-6.2f, 0, 2.0f), 90);
            Prop("Bench", decor, new Vector3(-7.15f, 0, 2.0f), 90); Prop("Bench", decor, new Vector3(-5.25f, 0, 2.0f), -90);
            Prop("Laundry_4m", decor, new Vector3(5.2f, 0, -2.6f), 0, false);
            foreach (float x in new[] { 3f, 7.4f }) Box(decor, "Pole", new Vector3(x, 1.1f, -2.6f), new Vector3(0.14f, 2.2f, 0.14f));
            Prop("Yard_Tandir", decor, new Vector3(7.7f, 0, 1.0f), -90);
            // вечер во дворе: фонарь над тапчаном, лампочки от беседки к столбу с бельём, фонарь у ворот
            Hang("StallLamp_Lantern", decor, new Vector3(-6.4f, 2.76f, -1.7f), 20f);
            Garland(decor, new Vector3(-4.5f, 2.6f, -0.2f), new Vector3(3f, 2.2f, -2.6f));
            Lamp("Lamp_Classic2", decor, new Vector3(-3.6f, 0, 4.9f), 0);
            foreach (float x in new[] { -1.2f, 1.2f }) Hang("Gate_Lamp", decor, new Vector3(x, 2.12f, hz + 0.272f));
            // детская половина: провод с лампочками от ворот к столбу с бельём и второй фонарь у стены
            Garland(decor, new Vector3(1.3f, 2.75f, 3.7f), new Vector3(7.4f, 2.2f, -2.6f));
            Lamp("Lamp_Classic2", decor, new Vector3(5.8f, 0, 4.9f), 0);
            Prop("Tree_Mulberry", decor, new Vector3(-0.6f, 0, -2.5f), 25, false); Box(decor, "Trunk", new Vector3(-0.6f, 1.2f, -2.5f), new Vector3(0.6f, 2.4f, 0.6f));
            foreach (var (m, x, z) in new[] { ("Pot_Geranium_A", -1.9f, 3.3f), ("Pot_Geranium_B", 1.95f, 3.3f), ("Pot_Marigold", 2.5f, 3.35f), ("Pot_Geranium_C", -8.8f, 0.4f), ("Pot_Geranium_A", 8.8f, -3.4f), ("Pot_Marigold", -3.6f, -3.4f) })
                Prop(m, decor, new Vector3(x, 0, z), x * 40, false);
            Prop("Bicycle", decor, new Vector3(3.9f, 0, 4.7f), 92); Prop("Broom", decor, new Vector3(1.6f, 0, 2.9f), 30, false); Prop("Bucket", decor, new Vector3(6.5f, 0, 2.6f), 0, false);
            Prop("Cat_Sleeping_Grey", decor, new Vector3(-3.5f, 0, 0.6f), 120, false);
            Prop("Bench", decor, new Vector3(-5.2f, 0, 5.0f), 0); Prop("Tub_Oleander", decor, new Vector3(-2.2f, 0, 4.9f), 0); Prop("Tub_Oleander", decor, new Vector3(2.2f, 0, 4.9f), 0);
            // арык вдоль улицы и мостик к воротам ставит ChorsuPropsDresser.Greenery — до запекания NavMesh
            Carve(Spot(decor, "CarveL", new Vector3(-5.6f, 0, 0)), new Vector3(7.8f, 1.5f, 8f));
            Carve(Spot(decor, "CarveR", new Vector3(5.6f, 0, 0)), new Vector3(7.8f, 1.5f, 8f));
            Carve(Spot(decor, "CarveBack", new Vector3(0, 0, -hz)), new Vector3(3.8f, 1.5f, 0.7f));                       // сквозь заднюю стену двора не ходят

            // люди
            var tea = Spot(p, "People_Tea", new Vector3(-6.4f, 0, -1.9f));
            int n = 0;
            foreach (var (local, yaw) in new[] { (new Vector3(-0.42f, SeatTapchan, -0.58f), 12f), (new Vector3(0.45f, SeatTapchan, -0.58f), -10f), (new Vector3(-0.84f, SeatTapchan, 0.25f), 88f) })
                Sit(new[] { "Granny", "Opa", "Kelin" }[n++], tea, tap.transform.TransformPoint(local), tap.transform.eulerAngles.y + yaw);
            tea.gameObject.AddComponent<MarketScene>().kind = MarketScene.Kind.Tapchan;
            var nard = Spot(p, "People_Nardy", new Vector3(-6.2f, 0, 2.0f));
            SitBench("ElderWhite", nard, p.TransformPoint(new Vector3(-7.13f, 0.01f, 2.0f)), p.eulerAngles.y + 90);
            SitBench("Elder", nard, p.TransformPoint(new Vector3(-5.27f, 0.01f, 2.0f)), p.eulerAngles.y - 90);
            nard.gameObject.AddComponent<MarketScene>().kind = MarketScene.Kind.Bench;
            var house = Spot(p, "People_House", new Vector3(6f, 0, 0));
            MarketGroup(house, "Baker", MarketScene.Kind.Chat, ("Granny2", new Vector3(0.75f, 0, 1.1f), 90), ("BuyerF", new Vector3(0.1f, 0, 2.6f), 130));
            MarketGroup(house, "Wash", MarketScene.Kind.Chat, ("YoungWoman", new Vector3(-0.9f, 0, -1.5f), 180));

            // дети с мячом перед воротами
            var kids = Spot(p, "People_Kids", new Vector3(3.6f, 0, 0.4f));
            var game = kids.gameObject.AddComponent<BallGame>();
            var list = new System.Collections.Generic.List<Craftsman>();
            foreach (var (m, pos) in new[] { ("Boy", new Vector3(-1.9f, 0, 1.5f)), ("Girl", new Vector3(1.5f, 0, 1.9f)), ("Boy2", new Vector3(0.1f, 0, -1.2f)) })
            {
                var go = Actor(m, kids, kids.TransformPoint(pos), kids.eulerAngles.y + Quaternion.LookRotation(-pos).eulerAngles.y);
                var c = Anim(go).gameObject.AddComponent<Craftsman>();
                c.work = Craftsman.Work.Kick;
                list.Add(c);
            }
            game.kids = list.ToArray();
            game.ball = ChorsuArtDresser.Place($"{PropsDir}/SM_Ball.fbx", kids, kids.TransformPoint(new Vector3(0, 0.13f, 0)), 0, _feastRep).transform;
        }
    }
}
