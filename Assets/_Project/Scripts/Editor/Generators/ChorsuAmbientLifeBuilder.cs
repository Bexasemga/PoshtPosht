using System.Collections.Generic;
using System.Linq;
using Posht.App;
using Posht.Core;
using Posht.EditorTools.Art;
using Posht.Gameplay.NPC;
using UnityEditor;
using UnityEngine;

namespace Posht.EditorTools.Generators
{
    /// <summary>
    /// «Жизнь» оптовки и кафе вне толпы NpcDirector (та живёт вдоль маршрута метро → купол):
    /// — торг: продавец за прилавком навеса / у горы дынь и покупатель перед ним (MarketScene.Bargain);
    /// — продавцы-одиночки у навесов, повара и продавцы кафе (StallSeller);
    /// — компании: болтают у столиков и топчанов (MarketScene.Chat/Eat);
    /// — грузчики носят ящики от машин и паллет к рядам (PorterWalker), маршрут проверяется на препятствия.
    /// Всё под корнем Ambient_Life (AmbientLife выключает дальние группы). Места берутся от моделей
    /// ChorsuBazaarDresser по именам SM_WCanopy_*, SM_Pile_*, SM_Cafe_*, SM_Table_Chairs.
    /// Детерминированно: свой генератор случайных чисел, объекты в порядке координат.
    /// </summary>
    public static partial class ChorsuAmbientLifeBuilder
    {
        const string ControllerPath = "Assets/_Project/Art/Animation/AC_Character.controller";
        const string ActorFolder = ChorsuGameplayRigBuilder.PrefabsFolder + "/NPC";

        static readonly string[] Buyers = { "BuyerM", "BuyerF", "Student", "Opa", "Tourist", "Elder", "Kelin", "Aka", "Boy", "Girl", "Granny", "Granny2", "Businessman", "Youth", "YoungWoman", "ElderWhite", "Uncle", "Worker", "Hipster", "Vendor2", "BuyerM", "BuyerF" };
        static readonly string[] Sellers = { "FruitSeller", "SpiceSeller" };

        static RuntimeAnimatorController _ac;
        static Transform _root;
        static System.Random _rng;
        static readonly Dictionary<string, GameObject> ActorPrefabs = new();
        static readonly Dictionary<string, GameObject> SellerPrefabs = new();
        static int _buyer;

        public static AmbientLife Build()
        {
            _ac = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(ControllerPath);
            if (_ac == null) { Debug.LogError("[AmbientLife] нет контроллера персонажей"); return null; }
            ActorPrefabs.Clear();
            SellerPrefabs.Clear();
            _rng = new System.Random(311);
            _buyer = 0;
            var life = new GameObject("Ambient_Life").AddComponent<AmbientLife>();
            _root = life.transform;

            int bargains = 0, sellers = 0, chats = 0, porters = 0;

            // --- навесы оптовых рядов: каждый третий — торг, ещё каждый третий — продавец скучает один
            var canopies = Find("SM_WCanopy_");
            for (int i = 0; i < canopies.Count; i++)
            {
                var t = canopies[i];
                float x = (float)(_rng.NextDouble() * 3 - 1.5);
                if (i % 3 == 0 && bargains < 7)
                {
                    Bargain($"Bargain_Canopy_{i:00}", t, new Vector3(x, 0, -0.1f), 0, new Vector3(x + 0.3f, 0, 1.95f), 180);
                    bargains++;
                }
                else if (i % 3 == 1 && sellers < 6)
                {
                    Seller($"Seller_Canopy_{i:00}", Sellers[i % 2], t, new Vector3(x, 0, -0.1f), 0);
                    sellers++;
                }
            }

            // --- бахча: у каждой второй горы торг сбоку от товара
            var piles = Find("SM_Pile_");
            for (int i = 0; i < piles.Count; i += 3)
            {
                Bargain($"Bargain_Pile_{i:00}", piles[i], new Vector3(1.7f, 0, 0.3f), -30, new Vector3(1.6f, 0, 1.75f), 170);
                bargains++;
            }

            var hallModels = new[] { "FruitSeller", "SpiceSeller", "Restaurateur" };
            // --- зал (21.12): продавец за КАЖДЫМ столом, у каждого третьего — покупатель торгуется перед столом
            var hallCounters = Find("SM_HallCounter_");
            int hallSellers = 0, hallBargains = 0;
            var sellerT = new List<Transform>();
            var sellerK = new List<string>();
            for (int i = 0; i < hallCounters.Count && hallSellers < 70; i++)
            {
                var t = hallCounters[i];
                string kn = t.name;
                string model = kn.Contains("_Meat") || kn.Contains("_Butcher") || kn.Contains("_Poultry") || kn.Contains("_Fish")
                               || kn.Contains("_Sausage") || kn.Contains("_Kebab") ? "Restaurateur"
                             : kn.Contains("_Honey") || kn.Contains("_Cheese") || kn.Contains("_Eggs") ? "SpiceSeller" : "FruitSeller";
                float x = ((i % 3) - 1) * 0.35f;
                if (i % 3 == 1 && hallBargains < 24)
                {
                    Bargain($"Bargain_Hall_{i:00}", t, new Vector3(x, 0, -1.55f), 0, new Vector3(x + 0.4f, 0, 1.3f), 180, model);
                    hallBargains++;
                }
                else Seller($"Seller_Hall_{i:00}", model, t, new Vector3(x, 0, -1.55f), 0);
                var made = _root.childCount > 0 ? _root.GetChild(_root.childCount - 1) : null;      // только что созданная группа
                if (made && made.childCount > 0 && made.GetComponent<MarketScene>()) made = made.GetChild(0);   // у торга продавец — первый
                if (made)
                {
                    int a = kn.IndexOf("SM_HallCounter_") + 15, b = kn.IndexOf("_W", a);
                    sellerT.Add(made); sellerK.Add(b > a ? kn.Substring(a, b - a) : kn.Substring(a));
                }
                hallSellers++;
            }
            sellers += hallSellers; bargains += hallBargains;

            // --- галерея (21.12): продавец стоит перед лавкой сбоку (сзади стена), каждая восьмая лавка — торг
            var galCounters = Find("SM_GalleryCounter_");
            int galPeople = 0;
            for (int i = 0; i < galCounters.Count; i++)
            {
                var t = galCounters[i];
                if (i % 8 == 4)
                {
                    Bargain($"Bargain_Gal_{i:00}", t, new Vector3(0.55f, 0, 0.55f), 0, new Vector3(0.45f, 0, 1.55f), 180, hallModels[i % 3]);
                    galPeople++; bargains++;
                }
                else if (i % 3 == 0)
                {
                    Seller($"Seller_Gal_{i:00}", hallModels[(i / 3) % 3], t, new Vector3(0.6f, 0, 0.55f), 0);
                    galPeople++; sellers++;
                }
            }

            // --- зал: компании в проходах между кольцами (радиусы 11, 17.75, 25.25; углы вне спусков в подвал)
            int hallChats = 0;
            float[] aisleR = { 11f, 17.75f, 25.25f };
            for (int k = 0; k < 9; k++)
            {
                float a = (35f + k * 37f) * Mathf.Deg2Rad;
                float r = aisleR[k % 3];
                var c0 = new Vector3(Mathf.Sin(a), 0, Mathf.Cos(a)) * r;
                var tang = new Vector3(Mathf.Cos(a), 0, -Mathf.Sin(a));
                float face = Quaternion.LookRotation(tang).eulerAngles.y;
                if ((k & 1) == 0)
                    GroupWorld($"Chat_Hall_{k}", MarketScene.Kind.Chat, (c0, face + 90f), (c0 + tang * 0.9f, face - 90f));
                else
                    GroupWorld($"Chat_Hall_{k}", MarketScene.Kind.Chat, (c0, face + 80f), (c0 + tang * 0.9f, face - 100f), (c0 + tang * 0.45f - Vector3.Cross(tang, Vector3.up) * 0.8f, face + 180f));
                hallChats++;
            }
            chats += hallChats;

            // --- зал: ходячие покупатели с сумками по дугам проходов и грузчики по крестовым проходам (с проверкой пути)
            int hallWalkers = 0;
            for (int k = 0; k < 9; k++)
            {
                float r = aisleR[k % 3];
                float a0 = (12f + k * 41f);
                var pts = new List<Vector3>();
                for (int j = 0; j <= 8; j++)
                {
                    float a = (a0 + j * 5f) * Mathf.Deg2Rad;
                    pts.Add(new Vector3(Mathf.Sin(a), 0, Mathf.Cos(a)) * (r + ((k & 1) == 0 ? 0.5f : -0.5f)));
                }
                if (Walker($"Shopper_Hall_{k}", pts.ToArray(), 0.8f + 0.08f * (k % 3), false)) hallWalkers++;
            }
            hallWalkers += Walker("Porter_Hall_E", new[] { new Vector3(10f, 0, 0.3f), new Vector3(31f, 0, 0.3f) }, 1.0f, true) ? 1 : 0;
            hallWalkers += Walker("Porter_Hall_W", new[] { new Vector3(-10f, 0, -0.3f), new Vector3(-31f, 0, -0.3f) }, 1.05f, true) ? 1 : 0;
            porters += hallWalkers;
            BuildBasementLife(ref porters);
            BuildHallLife(sellerT, sellerK);
            Debug.Log($"[AmbientLife] зал: столов {hallCounters.Count}, продавцов {hallSellers} (торг {hallBargains}), галерея: {galCounters.Count} лавок, людей {galPeople}, компаний {hallChats}, ходячих {hallWalkers}");

            // --- кафе: повар/продавец + посетители
            foreach (var cafe in Find("SM_Cafe_"))
            {
                string n = cafe.name;
                if (n.StartsWith("SM_Cafe_Chaikhana"))
                {
                    Seller("Cafe_Chaikhana_Host", "Restaurateur", cafe, new Vector3(0.6f, 0, -1.55f), 0);
                    Group("Cafe_Chaikhana_Guests", MarketScene.Kind.Eat, cafe,
                        (new Vector3(-1.75f, 0, 2.05f), 180), (new Vector3(-0.9f, 0, 2.2f), 200), (new Vector3(1.75f, 0, 2.1f), 170));
                    chats++;
                }
                else if (n.StartsWith("SM_Cafe_Shashlik"))
                {
                    Seller("Cafe_Shashlik_Cook", "Restaurateur", cafe, new Vector3(-1.4f, 0, 0.0f), 0);
                    Group("Cafe_Shashlik_Guests", MarketScene.Kind.Eat, cafe,
                        (new Vector3(-1.6f, 0, 3.2f), 180), (new Vector3(-1.6f, 0, 2.0f), 0));
                    Group("Cafe_Shashlik_Queue", MarketScene.Kind.Chat, cafe, (new Vector3(1.0f, 0, 0.5f), 180));
                    chats += 2;
                }
                else if (n.StartsWith("SM_Cafe_Tandoor"))
                {
                    Bargain("Cafe_Tandoor_Order", cafe, new Vector3(0.3f, 0, -1.25f), 0, new Vector3(1.2f, 0, 1.4f), 180, "SpiceSeller");
                    bargains++;
                }
                else if (n.StartsWith("SM_Cafe_Kvass"))
                {
                    Bargain($"Cafe_Kvass_Order_{Mathf.RoundToInt(cafe.position.x)}", cafe, new Vector3(0.15f, 0, 0.75f), 20,
                        new Vector3(0.9f, 0, 1.75f), 180, "FruitSeller");
                    bargains++;
                }
                else if (n.StartsWith("SM_Cafe_Juice"))
                {
                    Group($"Cafe_Juice_Customer_{Mathf.RoundToInt(cafe.position.x)}", MarketScene.Kind.Chat, cafe,
                        (new Vector3(-0.2f, 0, 1.75f), 180));
                    chats++;
                }
            }

            // --- столики во дворе: перекусывают стоя
            foreach (var tbl in Find("SM_Table_Chairs").Where(t => t.position.x > -60f))
            {
                Group($"Table_{Mathf.RoundToInt(tbl.position.x)}_{Mathf.RoundToInt(tbl.position.z)}", MarketScene.Kind.Eat, tbl,
                    (new Vector3(0.45f, 0, 1.15f), 200), (new Vector3(-1.15f, 0, 0.4f), 100));
                chats++;
            }

            // --- компания у товарных весов во дворе
            var c = ChorsuGreyboxBuilder.WholesaleCenter;
            GroupWorld("Yard_Scale_Talk", MarketScene.Kind.Chat,
                (c + new Vector3(-23.6f, 0, -10.2f), 90), (c + new Vector3(-22.0f, 0, -11.7f), 0), (c + new Vector3(-20.6f, 0, -10.0f), -90));
            chats++;
            // двор: торгуются у паллет, водители «Дамасов» курят у машин, разговор у платформы, очередь к будкам
            GroupWorld("Yard_Pallet_Bargain", MarketScene.Kind.Bargain,
                (c + new Vector3(-12.6f, 0, -8.3f), 20), (c + new Vector3(-11.4f, 0, -7.6f), 220), (c + new Vector3(-11.0f, 0, -9.0f), 300));
            GroupWorld("Yard_Damas_Drivers", MarketScene.Kind.Chat,
                (c + new Vector3(-15.0f, 0, 6.6f), 60), (c + new Vector3(-13.8f, 0, 7.2f), 240));
            GroupWorld("Yard_Dock_Talk", MarketScene.Kind.Chat,
                (c + new Vector3(-8.0f, 0, 15.4f), 100), (c + new Vector3(-6.7f, 0, 15.2f), 270), (c + new Vector3(-7.3f, 0, 14.2f), 0));
            GroupWorld("Yard_Booth_Queue", MarketScene.Kind.Chat,
                (c + new Vector3(19.3f, 0, -7.0f), 90), (c + new Vector3(18.6f, 0, -8.1f), 60));
            chats += 4;

            // --- сад и дворы: чаепитие на тапчанах, отдых на скамейках
            int sitters = 0;
            var tapchans = Find("SM_Tapchan");
            string[] elders = { "SaidAka", "ElderWhite", "Granny", "Uncle", "Elder", "Opa", "Aka", "Granny2" };
            for (int i = 0; i < tapchans.Count; i++)
            {
                if (i % 4 == 3) continue;                                  // часть тапчанов свободна
                var t = tapchans[i];
                var scene = NewGroup($"Tapchan_{i:00}", t.position);
                var seats = new[] { (new Vector3(-0.42f, SeatTapchan, -0.58f), 12f), (new Vector3(0.45f, SeatTapchan, -0.58f), -10f), (new Vector3(-0.84f, SeatTapchan, 0.32f), 90f), (new Vector3(0.84f, SeatTapchan, 0.30f), -90f) };
                int n = 2 + i % 3;
                for (int k = 0; k < n; k++)
                {
                    var (local, yaw) = seats[(k + i) % 4];
                    Sit(elders[(i * 3 + k) % elders.Length], scene, t.TransformPoint(local), t.eulerAngles.y + yaw);
                    sitters++;
                }
                scene.gameObject.AddComponent<MarketScene>().kind = MarketScene.Kind.Tapchan;
            }
            var benches = Find("SM_Bench");
            string[] resting = { "YoungWoman", "Student", "Uncle", "Kelin", "Businessman", "Hipster", "BuyerM", "Granny2", "Youth", "Tourist" };
            for (int i = 0; i < benches.Count; i++)
            {
                if (i % 5 is 1 or 4) continue;
                var t = benches[i];
                var scene = NewGroup($"Bench_{i:00}", t.position);
                bool pair = i % 3 == 0;
                Sit(resting[i % resting.Length], scene, t.TransformPoint(new Vector3(pair ? -0.42f : 0.2f, 0.01f, 0.02f)), t.eulerAngles.y + (pair ? 14f : 0f));
                sitters++;
                if (pair) { Sit(resting[(i + 3) % resting.Length], scene, t.TransformPoint(new Vector3(0.42f, 0.01f, 0.02f)), t.eulerAngles.y - 14f); sitters++; }
                scene.gameObject.AddComponent<MarketScene>().kind = MarketScene.Kind.Bench;
            }

            // --- грузчики: от машин/паллет к рядам, туда-обратно
            porters += Porter("Porter_Pallets_To_Rows", new Vector3(-101.5f, 0, 76f), new Vector3(-111.6f, 0, 79.5f), 1.1f) ? 1 : 0;
            porters += Porter("Porter_Truck_To_Bakhcha", new Vector3(-91f, 0, 64.5f), new Vector3(-91f, 0, 46.3f), 1.2f) ? 1 : 0;
            porters += Porter("Porter_Dock_To_Sacks", c + new Vector3(6.5f, 0, 15.8f), c + new Vector3(11.2f, 0, 9.0f), 1.0f) ? 1 : 0;
            porters += Porter("Porter_Rows_Aisle", new Vector3(-127.6f, 0, 52f), new Vector3(-127.6f, 0, 112f), 1.15f) ? 1 : 0;

            Debug.Log($"[AmbientLife] торг {bargains}, продавцов {sellers}, компаний {chats}, грузчиков {porters}, сидят {sitters}, людей {_root.GetComponentsInChildren<Animator>(true).Length}");
            BuildFeast();   // праздники на площади и своя лавка
            BuildPlaces();  // канатоходцы, мастера, блошиный рынок, двор махалли
            BuildSeasons(); // предметы времён года
            BuildPersonas(); // скамья Хошим-бобо
            BuildShift();   // утренняя разгрузка и вечерняя уборка
            HideBags();
            return life;
        }

        /// <summary>
        /// Сумки и корзины — часть модели (форма «NoBag» прячет их внутрь). За столом, в танце, на скамейке и у ремесленника руки заняты
        /// другим: пакет, висящий у пиалы, выглядит ошибкой. На праздничной площадке — у всех.
        /// </summary>
        static void HideBags()
        {
            var people = Object.FindObjectsByType<MarketScene>(FindObjectsInactive.Include)
                .Where(m => m.kind is MarketScene.Kind.Eat or MarketScene.Kind.Tapchan or MarketScene.Kind.Bench or MarketScene.Kind.Dance).Select(m => m.gameObject)
                .Concat(Object.FindObjectsByType<Posht.App.Craftsman>(FindObjectsInactive.Include).Select(c => c.gameObject));
            foreach (var n in new[] { "[Festival]", "[MyStall]" }) if (GameObject.Find(n) is { } g) people = people.Append(g);
            var skins = people.SelectMany(g => g.GetComponentsInChildren<SkinnedMeshRenderer>(true)).Distinct().ToList();
            int n0 = 0;
            foreach (var r in skins)
            {
                int i = r.sharedMesh ? r.sharedMesh.GetBlendShapeIndex("NoBag") : -1;
                if (i < 0) continue;
                r.SetBlendShapeWeight(i, 100f);
                PrefabUtility.RecordPrefabInstancePropertyModifications(r);
                n0++;
            }
            Debug.Log($"[AmbientLife] без сумок {n0} из {skins.Count} мешей");
        }

        // ---------------------------------------------------------------- сценки
        static List<Transform> Find(string prefix) =>
            Object.FindObjectsByType<LODGroup>(FindObjectsInactive.Exclude)
                .Select(l => l.transform).Where(t => t.name.StartsWith(prefix))
                .OrderBy(t => Mathf.Round(t.position.x * 10)).ThenBy(t => Mathf.Round(t.position.z * 10)).ToList();

        static string NextBuyer() => Buyers[_buyer++ % Buyers.Length];

        static void Bargain(string name, Transform anchor, Vector3 sellerLocal, float sellerYaw, Vector3 buyerLocal, float buyerYaw,
            string sellerModel = null)
        {
            var scene = NewGroup(name, anchor.TransformPoint(sellerLocal));
            Actor(sellerModel ?? Sellers[_rng.Next(Sellers.Length)], scene, anchor.TransformPoint(sellerLocal), anchor.eulerAngles.y + sellerYaw);
            Actor(NextBuyer(), scene, anchor.TransformPoint(buyerLocal), anchor.eulerAngles.y + buyerYaw);
            var ms = scene.gameObject.AddComponent<MarketScene>();
            ms.kind = MarketScene.Kind.Bargain;
            ms.sellerIndex = 0;
        }

        static void Group(string name, MarketScene.Kind kind, Transform anchor, params (Vector3 local, float yaw)[] people) =>
            GroupWorld(name, kind, people.Select(p => (anchor.TransformPoint(p.local), anchor.eulerAngles.y + p.yaw)).ToArray());

        static void GroupWorld(string name, MarketScene.Kind kind, params (Vector3 pos, float yaw)[] people)
        {
            var scene = NewGroup(name, people[0].pos);
            foreach (var (pos, yaw) in people) Actor(NextBuyer(), scene, pos, yaw);
            scene.gameObject.AddComponent<MarketScene>().kind = kind;
        }

        static void Seller(string name, string model, Transform anchor, Vector3 local, float yaw)
        {
            if (!SellerPrefabs.TryGetValue(model, out var pf))
                SellerPrefabs[model] = pf = ChorsuGameplayRigBuilder.BuildSellerPrefab(model, _ac);
            if (!pf) return;
            var go = (GameObject)PrefabUtility.InstantiatePrefab(pf, _root);
            go.name = name;
            go.transform.SetPositionAndRotation(Ground(anchor.TransformPoint(local)), Quaternion.Euler(0, anchor.eulerAngles.y + yaw, 0));
        }

        static Transform NewGroup(string name, Vector3 pos)
        {
            var g = new GameObject(name).transform;
            g.SetParent(_root, false);
            g.position = Ground(pos);
            return g;
        }

        // ---------------------------------------------------------------- люди
        /// <summary>Стоящий человек сценки: модель с аниматором, капсула (тачка упирается), препятствие для толпы.</summary>
        static GameObject Actor(string model, Transform parent, Vector3 pos, float yaw)
        {
            if (!ActorPrefabs.TryGetValue(model, out var pf)) ActorPrefabs[model] = pf = BuildActorPrefab(model);
            if (!pf) return null;
            var go = (GameObject)PrefabUtility.InstantiatePrefab(pf, parent);
            go.name = model;
            go.transform.SetPositionAndRotation(Ground(pos), Quaternion.Euler(0, yaw, 0));
            return go;
        }

        const float SeatTapchan = 0.58f;   // верх курпачи

        /// <summary>Сидящий: точная высота (без поиска земли), без капсулы — под ним уже есть коллайдер мебели.</summary>
        static void Sit(string model, Transform parent, Vector3 pos, float yaw)
        {
            var go = Actor(model, parent, pos, yaw);
            if (!go) return;
            go.name = model + "_Sit";
            go.transform.position = pos;
            if (go.TryGetComponent<CapsuleCollider>(out var c)) c.enabled = false;
            if (go.TryGetComponent<UnityEngine.AI.NavMeshObstacle>(out var o)) o.enabled = false;
        }

        static GameObject BuildActorPrefab(string model)
        {
            var root = new GameObject($"P_Actor_{model}") { layer = ProjectLayers.NPC };
            var visual = new GameObject("Visual").transform;
            visual.SetParent(root.transform, false);
            if (!ChorsuGameplayRigBuilder.AddCharacterModel(visual, model, _ac, ProjectLayers.NPC)) { Object.DestroyImmediate(root); return null; }
            AddBody(root);
            var prefab = PrefabUtility.SaveAsPrefabAsset(root, $"{ActorFolder}/{root.name}.prefab");
            Object.DestroyImmediate(root);
            return prefab;
        }

        static void AddBody(GameObject root)
        {
            var col = root.AddComponent<CapsuleCollider>();
            col.radius = 0.3f;
            col.height = 1.7f;
            col.center = new Vector3(0, 0.85f, 0);
            var obstacle = root.AddComponent<UnityEngine.AI.NavMeshObstacle>();
            obstacle.shape = UnityEngine.AI.NavMeshObstacleShape.Capsule;
            obstacle.radius = 0.3f;
            obstacle.height = 1.7f;
            obstacle.center = new Vector3(0, 0.85f, 0);
        }

        /// <summary>Грузчик с ящиком; маршрут a → b проверяется капсулой на препятствия (иначе не ставится).</summary>
        static bool Porter(string name, Vector3 a, Vector3 b, float speed)
        {
            a = Ground(a); b = Ground(b);
            Physics.SyncTransforms();
            var dir = b - a; dir.y = 0;
            var hits = Physics.CapsuleCastAll(a + Vector3.up * 0.45f, a + Vector3.up * 1.5f, 0.35f, dir.normalized, dir.magnitude,
                ~(1 << ProjectLayers.NPC), QueryTriggerInteraction.Ignore);
            var blockers = hits.ToList();
            if (blockers.Count > 0)
            {
                Debug.LogWarning($"[AmbientLife] {name}: путь занят ({string.Join(", ", blockers.Take(3).Select(h => h.collider.name))}) — не ставлю");
                return false;
            }
            var go = Actor("Porter", _root, a, Quaternion.LookRotation(dir).eulerAngles.y);
            if (!go) return false;
            go.name = name;
            var rb = go.AddComponent<Rigidbody>();
            rb.isKinematic = true;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            var load = GameObject.CreatePrimitive(PrimitiveType.Cube);
            load.name = "Load";
            Object.DestroyImmediate(load.GetComponent<Collider>());
            load.transform.SetParent(go.transform, false);
            load.transform.localPosition = new Vector3(0, 1.08f, 0.36f);
            load.transform.localScale = new Vector3(0.55f, 0.32f, 0.4f);
            load.GetComponent<MeshRenderer>().sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>(PaletteMaterials.PathFor("WoodLight"));
            go.AddComponent<PorterWalker>().Configure(new[] { a, b }, speed);
            return true;
        }

        /// <summary>Жизнь зала: корень Hall_Life (вне Ambient_Life, не выключается дальностью) со ссылками на ходячих, точки звука и потерявшегося туриста; лучи света.</summary>
        static void BuildHallLife(List<Transform> sellerT, List<string> sellerK)
        {
            var holder = new GameObject("Hall_Life").transform;
            var life = holder.gameObject.AddComponent<HallLife>();
            var walkers = _root.GetComponentsInChildren<PorterWalker>(true);
            var shop = walkers.Where(w => w.name.StartsWith("Shopper_Hall")).ToArray();
            var port = walkers.Where(w => w.name.StartsWith("Porter_Hall")).ToArray();
            Transform Spot(string nm, Vector3 pos)
            {
                var g = new GameObject(nm).transform;
                g.SetParent(holder, false);
                g.position = pos;
                return g;
            }
            var chops = new List<Transform>();
            var sizzles = new List<Transform>();
            foreach (var (pos, yaw, kind) in ChorsuArtDresser.HallSpots)
            {
                var fwd = Quaternion.Euler(0, yaw, 0) * Vector3.forward;
                var at = pos - fwd * 0.5f + Vector3.up * 1.0f;           // над столешницей, чуть за ней
                if (kind == "Meat" || kind == "Butcher" || kind == "Poultry" || kind == "Sausage") chops.Add(Spot("Chop_" + chops.Count, at));
                else if (kind == "Kebab") sizzles.Add(Spot("Sizzle_" + sizzles.Count, at));
            }
            var lost = new List<Transform>();
            float[] angs = { 58f, 148f, 238f, 328f };
            for (int i = 0; i < angs.Length; i++)
            {
                float a = angs[i] * Mathf.Deg2Rad;
                var sp = Spot("LostSpot_" + i, Ground(new Vector3(Mathf.Sin(a), 0, Mathf.Cos(a)) * 17.75f));
                sp.rotation = Quaternion.Euler(0, angs[i] + 90f, 0);
                lost.Add(sp);
            }
            var tourist = Actor("Tourist", holder, lost[0].position, 0);
            if (tourist) tourist.name = "LostTourist";
            life.Setup(shop, port, chops.ToArray(), sizzles.ToArray(), lost.ToArray(), tourist, sellerT.ToArray(), sellerK.ToArray());
            ChorsuHallBeams.Build(holder);
            Debug.Log($"[HallLife] ходячих {shop.Length}+{port.Length}, звук: рубка {chops.Count}, шипение {sizzles.Count}, зазывал {sellerT.Count}, точек для туриста {lost.Count}");
        }

        /// <summary>Ходячий по маршруту (дуга прохода): без NavMesh, как грузчик; в руках сумка или ящик. Маршрут проверяется капсулой — занятые участки отбрасываются целиком.</summary>
        /// <summary>
        /// Подвал (22.12): у каждой из 6 кладовых — продавец в коридоре перед аркой; две пары болтают между арками; по кольцу (r 16.4)
        /// ходят грузчики с ящиками и покупатели. Углы арок — как ALCOVES в generate_basement.py.
        /// </summary>
        static void BuildBasementLife(ref int porters)
        {
            const float FloorY = -3.4f;
            float[] alc = { 36f, 72f, 108f, 252f, 288f, 324f };
            string[] models = { "Restaurateur", "FruitSeller", "FruitSeller", "SpiceSeller", "FruitSeller", "SpiceSeller" };
            Vector3 Pol(float deg, float r, float u = 0f) { float t = deg * Mathf.Deg2Rad; return new Vector3(r * Mathf.Sin(t) + u * Mathf.Cos(t), FloorY, r * Mathf.Cos(t) - u * Mathf.Sin(t)); }
            int people = 0;
            for (int i = 0; i < alc.Length; i++)
            {
                if (!SellerPrefabs.TryGetValue(models[i], out var pf))
                    SellerPrefabs[models[i]] = pf = ChorsuGameplayRigBuilder.BuildSellerPrefab(models[i], _ac);
                if (!pf) continue;
                var go = (GameObject)PrefabUtility.InstantiatePrefab(pf, _root);
                go.name = $"Seller_Basement_{i}";
                go.transform.SetPositionAndRotation(Ground(Pol(alc[i], 17.75f, 0.4f)), Quaternion.Euler(0, alc[i] + 180f, 0));   // лицом к проходу
                people++;
            }
            foreach (float a in new[] { 90f, 270f })                                          // болтающие пары между арками
            {
                var c = Pol(a, 16.7f);
                var tang = new Vector3(Mathf.Cos(a * Mathf.Deg2Rad), 0, -Mathf.Sin(a * Mathf.Deg2Rad));
                GroupWorld($"Chat_Basement_{a:0}", MarketScene.Kind.Chat, (c - tang * 0.45f, Quaternion.LookRotation(tang).eulerAngles.y), (c + tang * 0.45f, Quaternion.LookRotation(-tang).eulerAngles.y));
                people += 2;
            }
            int walkers = 0;
            (float from, float to, bool crate)[] arcs = { (196f, 244f, true), (296f, 350f, true), (12f, 62f, true), (116f, 166f, false), (200f, 246f, false), (300f, 346f, false) };
            for (int k = 0; k < arcs.Length; k++)
            {
                var pts = new List<Vector3>();
                float r = arcs[k].crate ? 16.2f : 17.1f;
                for (float a = arcs[k].from; a <= arcs[k].to; a += 6f) pts.Add(Pol(a, r));
                if (Walker($"Walker_Basement_{k}", pts.ToArray(), arcs[k].crate ? 0.95f : 0.75f, arcs[k].crate)) walkers++;
            }
            porters += walkers;
            Debug.Log($"[AmbientLife] подвал: людей {people}, ходячих {walkers}");
        }

        static bool Walker(string name, Vector3[] route, float speed, bool crate)
        {
            for (int i = 0; i < route.Length; i++) route[i] = Ground(route[i]);
            Physics.SyncTransforms();
            for (int i = 0; i + 1 < route.Length; i++)
            {
                var d = route[i + 1] - route[i]; d.y = 0;
                if (Physics.CapsuleCast(route[i] + Vector3.up * 0.45f, route[i] + Vector3.up * 1.5f, 0.35f, d.normalized, d.magnitude,
                        ~(1 << ProjectLayers.NPC), QueryTriggerInteraction.Ignore))
                {
                    Debug.LogWarning($"[AmbientLife] {name}: путь занят на участке {i} — не ставлю");
                    return false;
                }
            }
            var dir = route[1] - route[0]; dir.y = 0;
            var go = Actor(crate ? "Porter" : NextBuyer(), _root, route[0], Quaternion.LookRotation(dir).eulerAngles.y);
            if (!go) return false;
            go.name = name;
            var rb = go.AddComponent<Rigidbody>();
            rb.isKinematic = true;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            var load = GameObject.CreatePrimitive(PrimitiveType.Cube);
            load.name = "Load";
            Object.DestroyImmediate(load.GetComponent<Collider>());
            load.transform.SetParent(go.transform, false);
            load.transform.localPosition = crate ? new Vector3(0, 1.08f, 0.36f) : new Vector3(0.28f, 0.75f, 0.12f);
            load.transform.localScale = crate ? new Vector3(0.55f, 0.32f, 0.4f) : new Vector3(0.22f, 0.3f, 0.12f);
            load.GetComponent<MeshRenderer>().sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>(PaletteMaterials.PathFor(crate ? "WoodLight" : "Terracotta"));
            go.AddComponent<PorterWalker>().Configure(route, speed);
            return true;
        }

        static Vector3 Ground(Vector3 p)
        {
            if (p.y < -1f)   // подвал (пол на −3.4): ищем пол под потолком кольцевого коридора
            {
                if (Physics.Raycast(p + Vector3.up * 1.2f, Vector3.down, out var bh, 3f, 1 << ProjectLayers.Environment, QueryTriggerInteraction.Ignore))
                    p.y = bh.point.y;
                return p;
            }
            if (p.y > 2f)   // галерея второго этажа: ищем пол вблизи заданной высоты, а не на нулевой отметке
            {
                if (Physics.Raycast(p + Vector3.up * 1.5f, Vector3.down, out var gh, 3.5f, 1 << ProjectLayers.Environment, QueryTriggerInteraction.Ignore))
                    p.y = gh.point.y;
                return p;
            }
            if (Physics.Raycast(p + Vector3.up * 3f, Vector3.down, out var hit, 6f, 1 << ProjectLayers.Environment, QueryTriggerInteraction.Ignore)
                && hit.point.y < 0.5f)
                p.y = hit.point.y;
            else p.y = 0f;
            return p;
        }
    }
}
