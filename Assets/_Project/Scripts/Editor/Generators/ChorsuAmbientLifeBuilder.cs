using System.Collections.Generic;
using System.Linq;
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
    public static class ChorsuAmbientLifeBuilder
    {
        const string ControllerPath = "Assets/_Project/Art/Animation/AC_Character.controller";
        const string ActorFolder = ChorsuGameplayRigBuilder.PrefabsFolder + "/NPC";

        static readonly string[] Buyers = { "BuyerM", "BuyerF", "Student", "Opa", "Tourist", "Elder", "Kelin", "Aka", "BuyerM", "BuyerF" };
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

            // --- зал (20.12): за каждым девятым столом стоит продавец; лицом к проходу, над задней стенкой виден по пояс
            var hallCounters = Find("SM_HallCounter_");
            var hallModels = new[] { "FruitSeller", "SpiceSeller", "Restaurateur" };
            for (int i = 4, k = 0; i < hallCounters.Count && k < 14; i += 9, k++)
            {
                var t = hallCounters[i];
                Seller($"Seller_Hall_{k:00}", hallModels[k % 3], t, new Vector3(((k % 3) - 1) * 0.6f, 0, -1.55f), 0);
                sellers++;
            }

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

            // --- грузчики: от машин/паллет к рядам, туда-обратно
            porters += Porter("Porter_Pallets_To_Rows", new Vector3(-101.5f, 0, 76f), new Vector3(-111.6f, 0, 79.5f), 1.1f) ? 1 : 0;
            porters += Porter("Porter_Truck_To_Bakhcha", new Vector3(-91f, 0, 64.5f), new Vector3(-91f, 0, 46.3f), 1.2f) ? 1 : 0;
            porters += Porter("Porter_Dock_To_Sacks", c + new Vector3(6.5f, 0, 15.8f), c + new Vector3(11.2f, 0, 9.0f), 1.0f) ? 1 : 0;
            porters += Porter("Porter_Rows_Aisle", new Vector3(-127.6f, 0, 52f), new Vector3(-127.6f, 0, 112f), 1.15f) ? 1 : 0;

            Debug.Log($"[AmbientLife] торг {bargains}, продавцов {sellers}, компаний {chats}, грузчиков {porters}, людей {_root.GetComponentsInChildren<Animator>(true).Length}");
            return life;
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

        static Vector3 Ground(Vector3 p)
        {
            if (Physics.Raycast(p + Vector3.up * 3f, Vector3.down, out var hit, 6f, 1 << ProjectLayers.Environment, QueryTriggerInteraction.Ignore)
                && hit.point.y < 0.5f)
                p.y = hit.point.y;
            else p.y = 0f;
            return p;
        }
    }
}
