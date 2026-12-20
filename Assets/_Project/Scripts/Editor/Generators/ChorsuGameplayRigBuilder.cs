using Posht.App;
using Posht.Core;
using Posht.DevTools;
using Posht.EditorTools.Setup;
using System.Collections.Generic;
using System.Linq;
using Posht.Gameplay.Cart;
using Posht.Gameplay.Items;
using Posht.Gameplay.NPC;
using Posht.Gameplay.Player;
using Posht.UI;
using Unity.Cinemachine;
using Unity.Cinemachine.TargetTracking;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.OnScreen;
using UnityEngine.UI;

namespace Posht.EditorTools.Generators
{
    /// <summary>
    /// Генерирует префабы игрока и мобильного HUD и ставит в сцену игровую «обвязку»:
    /// игрок на спауне, Cinemachine-камера с коллизией, HUD, SceneInstaller (composition root сцены).
    /// </summary>
    public static class ChorsuGameplayRigBuilder
    {
        public const string PrefabsFolder = "Assets/_Project/Prefabs";
        public const string PlayerPrefabPath = PrefabsFolder + "/P_Player.prefab";
        public const string HudPrefabPath = Posht.EditorTools.UI.MobileHudBuilder.PrefabPath;
        const string HeroModelPath = "Assets/_Project/Art/Models/Characters/SK_Hero.fbx";
        const string CartModels = "Assets/_Project/Art/Models/Cart/";
        const string ProductModels = "Assets/_Project/Art/Models/Products/";

        public const string PhysicsMaterialPath = "Assets/_Project/Art/Materials/Physics/PM_Player.asset";

        public static void Build(GreyboxPalette palette, Transform spawn, Camera mainCamera)
        {
            var actions = InputActionsSetup.Generate();

            // --- Игрок ---
            var playerPrefab = BuildPlayerPrefab(palette, actions);
            var player = (GameObject)PrefabUtility.InstantiatePrefab(playerPrefab);
            player.transform.SetPositionAndRotation(spawn.position + Vector3.up * 0.05f, spawn.rotation);
            var cameraTarget = player.transform.Find("CameraTarget");

            // --- Камера ---
            var brain = mainCamera.gameObject.AddComponent<CinemachineBrain>();
            brain.DefaultBlend = new CinemachineBlendDefinition(CinemachineBlendDefinition.Styles.EaseInOut, 0.5f);
            var vcam = BuildPlayerCamera(cameraTarget, spawn.eulerAngles.y);
            mainCamera.transform.SetPositionAndRotation(vcam.transform.position, vcam.transform.rotation);

            // Отладка: F2 — свободная камера
            if (!mainCamera.TryGetComponent<DebugFlyCamera>(out var fly)) fly = mainCamera.gameObject.AddComponent<DebugFlyCamera>();
            var hotkeys = new GameObject("[DebugHotkeys]").AddComponent<DebugHotkeys>();
            SetRef(hotkeys, "flyCamera", fly);
            SetArray(hotkeys, "disableWhileFlying", new Object[] { brain, player.GetComponent<PlayerInputReader>() });

            // --- HUD ---
            var hudPrefab = Posht.EditorTools.UI.MobileHudBuilder.BuildPrefab();
            var hudGo = (GameObject)PrefabUtility.InstantiatePrefab(hudPrefab);

            // --- Тачка с полной загрузкой (9 дынь: 6 внизу + 3 горкой) перед игроком (ручки — у рук) ---
            var cartPrefab = BuildCartPrefab(palette);
            var cart = (GameObject)PrefabUtility.InstantiatePrefab(cartPrefab);
            cart.transform.SetPositionAndRotation(spawn.position + spawn.forward * 1.65f + Vector3.up * 0.03f, spawn.rotation);
            var melonPrefabs = new[] { BuildMelonPrefab(palette, 0), BuildMelonPrefab(palette, 1) };
            var zone = cart.GetComponent<CartCargoZone>();
            var melons = new List<Object>();
            for (int i = 0; i < zone.slots.Length; i++)
            {
                var m = (GameObject)PrefabUtility.InstantiatePrefab(melonPrefabs[i % 2]);
                m.name = $"Melon_{i}";
                m.transform.SetPositionAndRotation(cart.transform.TransformPoint(zone.slots[i] - Vector3.up * 0.04f), cart.transform.rotation);
                melons.Add(m.GetComponent<CargoItem>());
            }

            // Зона доставки у северного портала купола (будущий прилавок Саид-аки)
            var delivery = new GameObject("DeliveryZone_SaidAka").AddComponent<CartDeliveryZone>();
            delivery.transform.position = DeliveryPoint;

            // Толпа базара и продавцы (этап 7)
            var crowd = BuildCrowd(palette, spawn.position);
            // Жизнь оптовки и кафе: сценки торга, грузчики, повара (вне толпы, без NavMesh-агентов)
            ChorsuAmbientLifeBuilder.Build();

            var overlay = new GameObject("[PhysicsDebugOverlay]").AddComponent<PhysicsDebugOverlay>();

            // --- Composition root сцены ---
            var installerGo = new GameObject("[SceneInstaller]");
            var installer = installerGo.AddComponent<ChorsuSceneInstaller>();
            installerGo.AddComponent<ChorsuDebugCourse>();
            SetRef(installer, "playerInput", player.GetComponent<PlayerInputReader>());
            SetRef(installer, "playerMotor", player.GetComponent<PlayerMotor>());
            SetRef(installer, "playerCamera", vcam.GetComponent<PlayerCameraController>());
            SetRef(installer, "posht", player.GetComponent<PoshtShouter>());
            SetRef(installer, "cartController", player.GetComponent<PlayerCartController>());
            SetRef(installer, "playerHead", player.transform.Find("HeadAnchor"));
            SetRef(installer, "playerAnimator", player.GetComponentInChildren<CharacterAnimatorDriver>(true));
            SetRef(installer, "mainCamera", mainCamera);
            SetRef(installer, "cart", cart.GetComponent<CartPhysics>());
            SetArray(installer, "initialCargo", melons.ToArray());
            SetRef(installer, "deliveryZone", delivery);
            // голуби взлетают от «Пошт!» (графика 15.12): стайки ставит ArtDresser/PropsDresser раньше
            SetArray(installer, "pigeonFlocks", Object.FindObjectsByType<Posht.Gameplay.World.PigeonFlock>(FindObjectsInactive.Include, FindObjectsSortMode.None));
            SetRef(installer, "npcDirector", crowd);
            SetRef(installer, "hud", hudGo.GetComponent<MobileHud>());
            SetRef(installer, "touchLook", hudGo.GetComponentInChildren<TouchLookArea>(true));
            SetRef(installer, "debugOverlay", overlay);
        }

        public static readonly Vector3 DeliveryPoint = new(2f, 0f, 46f);
        static readonly Vector3[] NpcAnchors =
        {
            new(20, 0, 86), new(15, 0, 72), new(9, 0, 56), new(3, 0, 47), new(-12, 0, 50),
        };

        // ================= Тачка, товар, NPC =================

        static PhysicsMaterial LoadOrCreatePhysics(string name, System.Func<PhysicsMaterial> make)
        {
            string path = $"Assets/_Project/Art/Materials/Physics/{name}.asset";
            var pm = AssetDatabase.LoadAssetAtPath<PhysicsMaterial>(path);
            var fresh = make();
            if (pm == null) { AssetDatabase.CreateAsset(fresh, path); return fresh; }
            EditorUtility.CopySerialized(fresh, pm); // параметры — из кода
            pm.name = name;
            EditorUtility.SetDirty(pm);
            return pm;
        }

        static GameObject BuildCartPrefab(GreyboxPalette p)
        {
            var mats = new CartRigFactory.Materials
            {
                Body = p.CartBody, Wheel = p.CartWheel, Handle = p.CartWheel,
                Platform = LoadOrCreatePhysics("PM_CartPlatform", () => new PhysicsMaterial("PM_CartPlatform") { dynamicFriction = 0.6f, staticFriction = 0.75f, frictionCombine = PhysicsMaterialCombine.Average }),
                Legs = LoadOrCreatePhysics("PM_CartLegs", () => new PhysicsMaterial("PM_CartLegs") { dynamicFriction = 0.1f, staticFriction = 0.12f, frictionCombine = PhysicsMaterialCombine.Minimum }),
            };
            var root = new GameObject("P_Cart");
            var phys = CartRigFactory.Build(root, mats);
            DressCart(root, phys);
            var obstacle = root.AddComponent<UnityEngine.AI.NavMeshObstacle>(); // NPC обходят тачку
            obstacle.shape = UnityEngine.AI.NavMeshObstacleShape.Box;
            obstacle.center = new Vector3(0, 0.5f, -0.3f);
            obstacle.size = new Vector3(1.1f, 1f, 2.4f);
            obstacle.carving = false;
            var prefab = PrefabUtility.SaveAsPrefabAsset(root, PrefabsFolder + "/P_Cart.prefab");
            Object.DestroyImmediate(root);
            return prefab;
        }

        /// <summary>
        /// Арт-тачка поверх физики: коробки greybox остаются коллайдерами (MeshRenderer выключен),
        /// модель SM_Cart_Body — дочерним объектом; колёса — SM_Cart_Wheel внутри визуалов колёс (их крутит CartPhysics).
        /// </summary>
        static void DressCart(GameObject root, CartPhysics phys)
        {
            var body = AssetDatabase.LoadAssetAtPath<GameObject>(CartModels + "SM_Cart_Body.fbx");
            var wheel = AssetDatabase.LoadAssetAtPath<GameObject>(CartModels + "SM_Cart_Wheel.fbx");
            if (!body || !wheel) { Debug.LogWarning("[RigBuilder] нет арт-модели тачки — остаётся greybox"); return; }
            foreach (var r in root.GetComponentsInChildren<MeshRenderer>(true)) r.enabled = false;
            Child(body, root.transform, "Art_Body", Vector3.zero, Quaternion.identity, ProjectLayers.Cart);
            foreach (var w in phys.wheels)
            {
                Object.DestroyImmediate(w.visual.GetComponent<MeshRenderer>());
                Object.DestroyImmediate(w.visual.GetComponent<MeshFilter>());
                w.visual.localScale = Vector3.one;
                // визуал колеса повёрнут на 90° по Z (ось цилиндра) — модель уже с осью по X, компенсируем
                Child(wheel, w.visual, "Art_Wheel", Vector3.zero, Quaternion.Euler(0, 0, -90), ProjectLayers.Cart);
            }
        }

        static GameObject Child(GameObject model, Transform parent, string name, Vector3 pos, Quaternion rot, int layer)
        {
            var go = (GameObject)PrefabUtility.InstantiatePrefab(model, parent);
            go.name = name;
            go.transform.SetLocalPositionAndRotation(pos, rot);
            foreach (var t in go.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = layer;
            return go;
        }

        static GameObject BuildMelonPrefab(GreyboxPalette p, int variant = 0)
        {
            GreyboxPalette.EnsureFolder(PrefabsFolder + "/Items");
            var pm = LoadOrCreatePhysics("PM_Melon", CargoFactory.CreateMelonMaterial);
            var root = new GameObject("P_Melon");
            var model = AssetDatabase.LoadAssetAtPath<GameObject>($"{ProductModels}SM_Melon_V{variant}.fbx");
            CargoFactory.BuildMelon(root, pm, model ? null : p.Melon);
            if (model) Child(model, root.transform, "Visual", Vector3.zero, Quaternion.identity, ProjectLayers.Cargo);
            string suffix = variant == 0 ? "" : $"_V{variant}";
            var prefab = PrefabUtility.SaveAsPrefabAsset(root, PrefabsFolder + $"/Items/P_Melon{suffix}.prefab");
            Object.DestroyImmediate(root);
            return prefab;
        }

        static readonly string[] BuyerModels = { "BuyerM", "BuyerF", "Student", "Tourist", "Opa", "Restaurateur", "Porter", "Elder", "Kelin", "Aka", "Boy", "Girl", "Granny", "Granny2", "Businessman", "Youth", "YoungWoman", "ElderWhite", "Uncle", "Worker", "Hipster", "Vendor2" };
        static readonly string[] SellerModels = { "FruitSeller", "SpiceSeller" };
        const int MaxPois = 120, MaxSellers = 12;

        /// <summary>
        /// Толпа: префабы покупателей (по модели на каждого), точки интереса перед прилавками вдоль маршрута
        /// метро → купол, продавцы у ближайших прилавков и Саид-ака у зоны доставки.
        /// Прилавки берутся из одетой сцены (ChorsuArtDresser уже отработал, NavMesh запечён).
        /// </summary>
        static NpcDirector BuildCrowd(GreyboxPalette palette, Vector3 spawn)
        {
            GreyboxPalette.EnsureFolder(PrefabsFolder + "/NPC");
            AssetDatabase.DeleteAsset(PrefabsFolder + "/NPC/P_NpcStub.prefab"); // заглушка M2 больше не нужна
            var ac = CharacterAnimatorBuilder.Build();

            var prefabs = new List<MarketNpc>();
            foreach (var n in BuyerModels)
            {
                var pf = BuildBuyerPrefab(palette, n, ac);
                if (pf) prefabs.Add(pf.GetComponent<MarketNpc>());
            }
            if (prefabs.Count == 0) prefabs.Add(BuildBuyerPrefab(palette, null, null).GetComponent<MarketNpc>());

            var director = new GameObject("NPC_Crowd").AddComponent<NpcDirector>();
            director.prefabs = prefabs.ToArray();

            // маршрут игрока: спаун → якоря → доставка
            var route = new List<Vector3> { spawn, DeliveryPoint };
            route.AddRange(NpcAnchors);
            float RouteDist(Vector3 p) { float m = float.MaxValue; foreach (var r in route) m = Mathf.Min(m, Vector3.Distance(Flat(p), Flat(r))); return m; }

            var stalls = new List<Transform>();
            foreach (var lod in Object.FindObjectsByType<LODGroup>(FindObjectsSortMode.None))
                if (lod.name.StartsWith("SM_Stall_") && RouteDist(lod.transform.position) < 70f) stalls.Add(lod.transform);
            stalls.Sort((x, y) => RouteDist(x.position).CompareTo(RouteDist(y.position)));

            // продавцы — вдоль всего маршрута: по два у ближайших прилавков к каждой его точке
            var sellerStalls = new HashSet<Transform>();
            // (не ближе 5 м друг к другу — одинаковые продавцы у соседних прилавков смотрятся клонами)
            foreach (var r in route)
            {
                int here = 0;
                foreach (var st in stalls.OrderBy(x => Vector3.Distance(Flat(x.position), Flat(r))))
                {
                    if (here == 2 || sellerStalls.Count >= MaxSellers) break; // по два на точку маршрута
                    if (sellerStalls.Any(x => Vector3.Distance(x.position, st.position) < 5f)) continue;
                    sellerStalls.Add(st);
                    here++;
                }
            }

            var poiRoot = new GameObject("Pois").transform;
            poiRoot.SetParent(director.transform, false);
            var pois = new List<Transform>();
            var sellers = new List<StallSeller>();
            var sellerPrefabs = SellerModels.Select(n => BuildSellerPrefab(n, ac)).Where(x => x).ToArray();
            var rng = new System.Random(11);
            foreach (var st in stalls)
            {
                if (pois.Count >= MaxPois) break;
                float halfW = st.name.Contains("_W30") ? 1.5f : 1.1f;
                // место покупателя: перед прилавком, левее центра (справа стоит продавец)
                var p = st.TransformPoint(new Vector3(-0.2f - (float)rng.NextDouble() * (halfW - 0.6f), 0, 1.25f));
                if (!UnityEngine.AI.NavMesh.SamplePosition(p, out var hit, 0.5f, UnityEngine.AI.NavMesh.AllAreas)) continue;
                var poi = new GameObject($"Poi_{pois.Count:000}").transform;
                poi.SetParent(poiRoot, false);
                poi.SetPositionAndRotation(hit.position, Quaternion.LookRotation(-st.forward));
                pois.Add(poi);

                StallSeller seller = null;
                if (sellerStalls.Contains(st) && sellerPrefabs.Length > 0)
                {
                    var sp = st.TransformPoint(new Vector3(halfW - 0.3f, 0, 1.05f));
                    if (UnityEngine.AI.NavMesh.SamplePosition(sp, out var sh, 0.4f, UnityEngine.AI.NavMesh.AllAreas))
                    {
                        int k = sellers.Count(x => x);
                        var go = (GameObject)PrefabUtility.InstantiatePrefab(sellerPrefabs[k % sellerPrefabs.Length], director.transform);
                        go.name = $"Seller_{sellers.Count(x => x):00}";
                        go.transform.SetPositionAndRotation(sh.position, st.rotation * Quaternion.Euler(0, -25f, 0));
                        seller = go.GetComponent<StallSeller>();
                    }
                }
                sellers.Add(seller);
            }
            director.pois = pois.ToArray();

            // точки прогулки: вдоль отрезков маршрута с разбросом поперёк — люди на улице и площади, а не только у прилавков
            var walkRoot = new GameObject("WalkPoints").transform;
            walkRoot.SetParent(director.transform, false);
            var walks = new List<Transform>();
            var path = new List<Vector3> { spawn };
            path.AddRange(NpcAnchors);
            path.Add(DeliveryPoint);
            for (int i = 0; i + 1 < path.Count; i++)
            {
                var a = path[i]; var b = path[i + 1];
                var side = Vector3.Cross(Vector3.up, (b - a).normalized);
                int n = Mathf.Max(2, Mathf.RoundToInt(Vector3.Distance(a, b) / 3f));
                for (int j = 0; j < n; j++)
                {
                    var q = Vector3.Lerp(a, b, (j + (float)rng.NextDouble()) / n) + side * (float)(rng.NextDouble() * 2 - 1) * 9f;
                    if (!UnityEngine.AI.NavMesh.SamplePosition(q, out var wh, 1.5f, UnityEngine.AI.NavMesh.AllAreas)) continue;
                    var w = new GameObject($"Walk_{walks.Count:000}").transform;
                    w.SetParent(walkRoot, false);
                    w.position = wh.position;
                    walks.Add(w);
                }
            }
            director.walkPoints = walks.ToArray();
            director.poiSellers = sellers.ToArray();

            // Саид-ака ждёт у зоны доставки, лицом к дороге от метро
            var said = BuildSellerPrefab("SaidAka", ac);
            if (said)
            {
                var go = (GameObject)PrefabUtility.InstantiatePrefab(said, director.transform);
                go.name = "SaidAka";
                var to = spawn - DeliveryPoint; to.y = 0;
                go.transform.SetPositionAndRotation(DeliveryPoint + to.normalized * 0.5f + Vector3.Cross(Vector3.up, to.normalized) * 2.2f, Quaternion.LookRotation(to));
            }
            Debug.Log($"[RigBuilder] толпа: {prefabs.Count} моделей покупателей, {pois.Count} мест у прилавков, {walks.Count} точек прогулки, {sellers.Count(x => x)} продавцов");
            return director;
        }

        static Vector3 Flat(Vector3 v) => new(v.x, 0, v.z);

        /// <summary>Модель персонажа внутри Visual: Animator с общим контроллером, вне кадра не считается.</summary>
        internal static bool AddCharacterModel(Transform visual, string modelName, RuntimeAnimatorController ac, int layer)
        {
            var model = modelName == null ? null : AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/_Project/Art/Models/Characters/SK_{modelName}.fbx");
            if (!model || !ac) return false;
            var go = (GameObject)PrefabUtility.InstantiatePrefab(model, visual);
            go.name = modelName;
            var anim = go.GetComponent<Animator>() ?? go.AddComponent<Animator>();
            anim.runtimeAnimatorController = ac;
            anim.applyRootMotion = false;
            anim.cullingMode = AnimatorCullingMode.CullCompletely;
            foreach (var t in go.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = layer;
            return true;
        }

        static GameObject BuildBuyerPrefab(GreyboxPalette p, string modelName, RuntimeAnimatorController ac)
        {
            var root = new GameObject($"P_Npc_{modelName ?? "Capsule"}") { layer = ProjectLayers.NPC };
            var col = root.AddComponent<CapsuleCollider>();
            col.isTrigger = true;
            col.radius = 0.32f;
            col.height = 1.7f;
            col.center = new Vector3(0, 0.85f, 0);
            var agent = root.AddComponent<UnityEngine.AI.NavMeshAgent>();
            agent.radius = 0.35f;
            agent.height = 1.7f;
            agent.speed = 1.2f;
            agent.acceleration = 8f;
            agent.angularSpeed = 360f;
            agent.stoppingDistance = 0.1f;
            agent.obstacleAvoidanceType = UnityEngine.AI.ObstacleAvoidanceType.LowQualityObstacleAvoidance;
            var visual = new GameObject("Visual").transform;
            visual.SetParent(root.transform, false);
            if (!AddCharacterModel(visual, modelName, ac, ProjectLayers.NPC))
            {
                AddVisual(PrimitiveType.Capsule, visual, "Body", new Vector3(0, 0.85f, 0), new Vector3(0.55f, 0.85f, 0.55f), p.Npc);
                foreach (var r in visual.GetComponentsInChildren<Transform>()) r.gameObject.layer = ProjectLayers.NPC;
            }
            var npc = root.AddComponent<MarketNpc>();
            npc.visual = visual;
            var prefab = PrefabUtility.SaveAsPrefabAsset(root, PrefabsFolder + $"/NPC/{root.name}.prefab");
            Object.DestroyImmediate(root);
            return prefab;
        }

        internal static GameObject BuildSellerPrefab(string modelName, RuntimeAnimatorController ac)
        {
            var root = new GameObject($"P_Seller_{modelName}") { layer = ProjectLayers.NPC };
            var visual = new GameObject("Visual").transform;
            visual.SetParent(root.transform, false);
            if (!AddCharacterModel(visual, modelName, ac, ProjectLayers.NPC)) { Object.DestroyImmediate(root); return null; }
            var col = root.AddComponent<CapsuleCollider>(); // стоит на месте — игрок и тачка его не проходят насквозь
            col.radius = 0.3f;
            col.height = 1.7f;
            col.center = new Vector3(0, 0.85f, 0);
            var obstacle = root.AddComponent<UnityEngine.AI.NavMeshObstacle>(); // покупатели обходят
            obstacle.shape = UnityEngine.AI.NavMeshObstacleShape.Capsule;
            obstacle.radius = 0.3f;
            obstacle.height = 1.7f;
            obstacle.center = new Vector3(0, 0.85f, 0);
            root.AddComponent<StallSeller>();
            var prefab = PrefabUtility.SaveAsPrefabAsset(root, PrefabsFolder + $"/NPC/{root.name}.prefab");
            Object.DestroyImmediate(root);
            return prefab;
        }

        // ================= Игрок =================

        static GameObject BuildPlayerPrefab(GreyboxPalette palette, InputActionAsset actions)
        {
            GreyboxPalette.EnsureFolder(PrefabsFolder);
            GreyboxPalette.EnsureFolder("Assets/_Project/Art/Materials/Physics");

            var pm = AssetDatabase.LoadAssetAtPath<PhysicsMaterial>(PhysicsMaterialPath);
            if (pm == null)
            {
                pm = PlayerRigFactory.CreateFrictionlessMaterial();
                AssetDatabase.CreateAsset(pm, PhysicsMaterialPath);
            }

            var root = new GameObject("P_Player") { tag = "Player" };
            PlayerRigFactory.Build(root, pm);
            var reader = root.AddComponent<PlayerInputReader>();
            SetRef(reader, "actions", actions);
            root.AddComponent<PoshtShouter>();
            root.AddComponent<PlayerCartController>();
            var obstacle = root.AddComponent<UnityEngine.AI.NavMeshObstacle>(); // NPC обходят игрока
            obstacle.shape = UnityEngine.AI.NavMeshObstacleShape.Capsule;
            obstacle.radius = 0.35f;
            obstacle.height = 1.75f;
            obstacle.center = new Vector3(0, 0.875f, 0);

            // Визуал — отдельным дочерним объектом (логика и коллайдер от него не зависят)
            var visual = new GameObject("Visual").transform;
            visual.SetParent(root.transform, false);
            var heroModel = AssetDatabase.LoadAssetAtPath<GameObject>(HeroModelPath);
            var controller = heroModel ? CharacterAnimatorBuilder.Build() : null;
            if (heroModel && controller)
            {
                var hero = (GameObject)PrefabUtility.InstantiatePrefab(heroModel, visual);
                hero.name = "Hero";
                var anim = hero.GetComponent<Animator>() ?? hero.AddComponent<Animator>();
                anim.runtimeAnimatorController = controller;
                anim.applyRootMotion = false;
                anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                hero.AddComponent<CharacterAnimatorDriver>();
                foreach (var t in hero.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = ProjectLayers.Player;
            }
            else
            {
                Debug.LogWarning($"[RigBuilder] нет {HeroModelPath} или клипов — игрок остаётся капсулой (export_assets.py -- characters anims)");
                AddVisual(PrimitiveType.Capsule, visual, "Body", new Vector3(0, 0.875f, 0), new Vector3(0.6f, 0.875f, 0.6f), palette.Player);
                AddVisual(PrimitiveType.Cube, visual, "Doppi", new Vector3(0, 1.76f, 0), new Vector3(0.32f, 0.1f, 0.32f), palette.PlayerCap);
            }

            // Точка над головой для HUD (CameraTarget сдвигается «на плечо» — для HUD не годится)
            var head = new GameObject("HeadAnchor").transform;
            head.SetParent(root.transform, false);
            head.localPosition = new Vector3(0, 1.8f, 0);

            var camTarget = new GameObject("CameraTarget").transform;
            camTarget.SetParent(root.transform, false);
            camTarget.localPosition = new Vector3(0, 1.5f, 0);

            var prefab = PrefabUtility.SaveAsPrefabAsset(root, PlayerPrefabPath);
            Object.DestroyImmediate(root);
            return prefab;
        }

        static void AddVisual(PrimitiveType type, Transform parent, string name, Vector3 pos, Vector3 scale, Material mat)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            Object.DestroyImmediate(go.GetComponent<Collider>());
            go.layer = ProjectLayers.Player;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localScale = scale;
            go.GetComponent<MeshRenderer>().sharedMaterial = mat;
        }

        // ================= Камера =================

        /// <summary>
        /// Композиция главного игрового кадра (бриф, раздел 9). Подобрано по кадрам Screenshots/Camera_*.png
        /// и проверяется тестом CameraFramingTests (игрок в нижней половине по центру, купол и небо в кадре).
        /// </summary>
        public const float CamRadius = 6.0f;      // м до точки CameraTarget (голова, 1.5 м)
        public const float CamPitch = 16f;        // наклон вниз по умолчанию, °
        public const float CamFov = 55f;          // вертикальный FOV
        public const float CamScreenY = 0.08f;    // смещение героя вниз от центра экрана (доля высоты); этап 8: ноги выше инвентаря HUD

        static CinemachineCamera BuildPlayerCamera(Transform target, float yaw)
        {
            var go = new GameObject("CM_PlayerCamera");
            var cam = go.AddComponent<CinemachineCamera>();
            cam.Target.TrackingTarget = target;
            cam.Lens.FieldOfView = CamFov;
            cam.Lens.NearClipPlane = 0.1f;
            cam.Lens.FarClipPlane = 800f;

            var orbit = go.AddComponent<CinemachineOrbitalFollow>();
            orbit.OrbitStyle = CinemachineOrbitalFollow.OrbitStyles.Sphere;
            orbit.Radius = CamRadius;
            orbit.TrackerSettings.BindingMode = BindingMode.WorldSpace;
            orbit.TrackerSettings.PositionDamping = new Vector3(0.2f, 0.2f, 0.2f);
            orbit.RecenteringTarget = CinemachineOrbitalFollow.ReferenceFrames.TrackingTarget;
            orbit.HorizontalAxis.Value = yaw;
            orbit.HorizontalAxis.Recentering = new InputAxis.RecenteringSettings { Enabled = false, Wait = 0.8f, Time = 1.5f };
            orbit.VerticalAxis.Range = new Vector2(-5f, 60f);
            orbit.VerticalAxis.Value = orbit.VerticalAxis.Center = CamPitch;
            orbit.RadialAxis.Range = new Vector2(0.5f, 1.6f);
            orbit.RadialAxis.Value = orbit.RadialAxis.Center = 1f;

            var composer = go.AddComponent<CinemachineRotationComposer>();
            var comp = composer.Composition;
            comp.ScreenPosition = new Vector2(0f, CamScreenY);
            composer.Composition = comp;

            var deocc = go.AddComponent<CinemachineDeoccluder>();
            deocc.CollideAgainst = 1 << ProjectLayers.Environment;
            deocc.IgnoreTag = "Player";
            deocc.MinimumDistanceFromTarget = 0.4f;
            var avoid = deocc.AvoidObstacles;
            avoid.Enabled = true;
            avoid.CameraRadius = 0.4f; // 0.25 — у стены купола край кадра заходил в стену (плейтест 15.12)
            avoid.Strategy = CinemachineDeoccluder.ObstacleAvoidance.ResolutionStrategy.PullCameraForward;
            avoid.Damping = 0.3f;
            avoid.DampingWhenOccluded = 0f;
            avoid.SmoothingTime = 0f;
            deocc.AvoidObstacles = avoid;

            // Деколлайдер: сама камера не остаётся внутри стены, даже когда игрок виден (вдоль барабана купола)
            var decol = go.AddComponent<CinemachineDecollider>();
            decol.CameraRadius = 0.4f;
            var dc = decol.Decollision; dc.Enabled = true; dc.ObstacleLayers = 1 << ProjectLayers.Environment; dc.Damping = 0.2f; dc.UseFollowTarget.Enabled = true; dc.UseFollowTarget.YOffset = 1.2f; decol.Decollision = dc;

            go.AddComponent<PlayerCameraController>();

            go.transform.position = target.position + Quaternion.Euler(CamPitch, yaw, 0) * new Vector3(0, 0, -CamRadius);
            go.transform.LookAt(target);
            return cam;
        }

        // ================= Сериализация приватных полей =================

        static void SetRef(Object target, string field, Object value)
        {
            var so = new SerializedObject(target);
            var p = so.FindProperty(field) ?? throw new System.ArgumentException($"{target.GetType().Name}.{field} not found");
            p.objectReferenceValue = value;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        static void SetArray(Object target, string field, Object[] values)
        {
            var so = new SerializedObject(target);
            var p = so.FindProperty(field);
            p.arraySize = values.Length;
            for (int i = 0; i < values.Length; i++) p.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
            so.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}
