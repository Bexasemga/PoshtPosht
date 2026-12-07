using Posht.App;
using Posht.Core;
using Posht.DevTools;
using Posht.EditorTools.Setup;
using System.Collections.Generic;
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
        public const string HudPrefabPath = PrefabsFolder + "/UI/P_MobileHud.prefab";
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
            var hudPrefab = BuildHudPrefab();
            var hudGo = (GameObject)PrefabUtility.InstantiatePrefab(hudPrefab);

            // --- Тачка с 6 дынями перед игроком (ручки — у рук) ---
            var cartPrefab = BuildCartPrefab(palette);
            var cart = (GameObject)PrefabUtility.InstantiatePrefab(cartPrefab);
            cart.transform.SetPositionAndRotation(spawn.position + spawn.forward * 1.65f + Vector3.up * 0.03f, spawn.rotation);
            var melonPrefab = BuildMelonPrefab(palette);
            var zone = cart.GetComponent<CartCargoZone>();
            var melons = new List<Object>();
            for (int i = 0; i < 6; i++)
            {
                var m = (GameObject)PrefabUtility.InstantiatePrefab(melonPrefab);
                m.name = $"Melon_{i}";
                m.transform.SetPositionAndRotation(cart.transform.TransformPoint(zone.slots[i] - Vector3.up * 0.04f), cart.transform.rotation);
                melons.Add(m.GetComponent<CargoItem>());
            }

            // Зона доставки у северного портала купола (будущий прилавок Саид-аки)
            var delivery = new GameObject("DeliveryZone_SaidAka").AddComponent<CartDeliveryZone>();
            delivery.transform.position = DeliveryPoint;

            // NPC-заглушки вдоль пути метро → купол
            var npcPrefab = BuildNpcPrefab(palette);
            var spawner = new GameObject("NPC_Stubs").AddComponent<NpcStubSpawner>();
            spawner.prefab = npcPrefab.GetComponent<NpcStub>();
            var anchors = new List<Transform>();
            foreach (var a in NpcAnchors)
            {
                var t = new GameObject("NpcAnchor").transform;
                t.SetParent(spawner.transform, false);
                t.position = a;
                anchors.Add(t);
            }
            spawner.anchors = anchors.ToArray();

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
            SetRef(installer, "playerHead", cameraTarget);
            SetRef(installer, "mainCamera", mainCamera);
            SetRef(installer, "cart", cart.GetComponent<CartPhysics>());
            SetArray(installer, "initialCargo", melons.ToArray());
            SetRef(installer, "deliveryZone", delivery);
            SetRef(installer, "npcSpawner", spawner);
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
            CartRigFactory.Build(root, mats);
            var obstacle = root.AddComponent<UnityEngine.AI.NavMeshObstacle>(); // NPC обходят тачку
            obstacle.shape = UnityEngine.AI.NavMeshObstacleShape.Box;
            obstacle.center = new Vector3(0, 0.5f, -0.3f);
            obstacle.size = new Vector3(1.1f, 1f, 2.4f);
            obstacle.carving = false;
            var prefab = PrefabUtility.SaveAsPrefabAsset(root, PrefabsFolder + "/P_Cart.prefab");
            Object.DestroyImmediate(root);
            return prefab;
        }

        static GameObject BuildMelonPrefab(GreyboxPalette p)
        {
            GreyboxPalette.EnsureFolder(PrefabsFolder + "/Items");
            var pm = LoadOrCreatePhysics("PM_Melon", CargoFactory.CreateMelonMaterial);
            var root = new GameObject("P_Melon");
            CargoFactory.BuildMelon(root, pm, p.Melon);
            var prefab = PrefabUtility.SaveAsPrefabAsset(root, PrefabsFolder + "/Items/P_Melon.prefab");
            Object.DestroyImmediate(root);
            return prefab;
        }

        static GameObject BuildNpcPrefab(GreyboxPalette p)
        {
            GreyboxPalette.EnsureFolder(PrefabsFolder + "/NPC");
            var root = new GameObject("P_NpcStub") { layer = ProjectLayers.NPC };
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
            var visual = new GameObject("Visual").transform;
            visual.SetParent(root.transform, false);
            AddVisual(PrimitiveType.Capsule, visual, "Body", new Vector3(0, 0.85f, 0), new Vector3(0.55f, 0.85f, 0.55f), p.Npc);
            AddVisual(PrimitiveType.Cube, visual, "Nose", new Vector3(0, 1.45f, 0.27f), new Vector3(0.1f, 0.08f, 0.1f), p.Npc);
            foreach (var r in visual.GetComponentsInChildren<Transform>()) r.gameObject.layer = ProjectLayers.NPC;
            var npc = root.AddComponent<NpcStub>();
            npc.visual = visual;
            var prefab = PrefabUtility.SaveAsPrefabAsset(root, PrefabsFolder + "/NPC/P_NpcStub.prefab");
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

            // Визуал — отдельным дочерним объектом (заменим на модель без правки логики)
            var visual = new GameObject("Visual").transform;
            visual.SetParent(root.transform, false);
            AddVisual(PrimitiveType.Capsule, visual, "Body", new Vector3(0, 0.875f, 0), new Vector3(0.6f, 0.875f, 0.6f), palette.Player);
            AddVisual(PrimitiveType.Cube, visual, "Doppi", new Vector3(0, 1.76f, 0), new Vector3(0.32f, 0.1f, 0.32f), palette.PlayerCap);
            AddVisual(PrimitiveType.Cube, visual, "Nose", new Vector3(0, 1.5f, 0.3f), new Vector3(0.12f, 0.1f, 0.12f), palette.Ruler);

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

        static CinemachineCamera BuildPlayerCamera(Transform target, float yaw)
        {
            var go = new GameObject("CM_PlayerCamera");
            var cam = go.AddComponent<CinemachineCamera>();
            cam.Target.TrackingTarget = target;
            cam.Lens.FieldOfView = 55f;
            cam.Lens.NearClipPlane = 0.1f;
            cam.Lens.FarClipPlane = 800f;

            var orbit = go.AddComponent<CinemachineOrbitalFollow>();
            orbit.OrbitStyle = CinemachineOrbitalFollow.OrbitStyles.Sphere;
            orbit.Radius = 5.5f;
            orbit.TrackerSettings.BindingMode = BindingMode.WorldSpace;
            orbit.TrackerSettings.PositionDamping = new Vector3(0.2f, 0.2f, 0.2f);
            orbit.RecenteringTarget = CinemachineOrbitalFollow.ReferenceFrames.TrackingTarget;
            orbit.HorizontalAxis.Value = yaw;
            orbit.HorizontalAxis.Recentering = new InputAxis.RecenteringSettings { Enabled = false, Wait = 0.8f, Time = 1.5f };
            orbit.VerticalAxis.Range = new Vector2(-5f, 60f);
            orbit.VerticalAxis.Value = orbit.VerticalAxis.Center = 15f;
            orbit.RadialAxis.Range = new Vector2(0.5f, 1.6f);
            orbit.RadialAxis.Value = orbit.RadialAxis.Center = 1f;

            go.AddComponent<CinemachineRotationComposer>();

            var deocc = go.AddComponent<CinemachineDeoccluder>();
            deocc.CollideAgainst = 1 << ProjectLayers.Environment;
            deocc.IgnoreTag = "Player";
            deocc.MinimumDistanceFromTarget = 0.4f;
            var avoid = deocc.AvoidObstacles;
            avoid.Enabled = true;
            avoid.CameraRadius = 0.25f;
            avoid.Strategy = CinemachineDeoccluder.ObstacleAvoidance.ResolutionStrategy.PullCameraForward;
            avoid.Damping = 0.3f;
            avoid.DampingWhenOccluded = 0f;
            avoid.SmoothingTime = 0f;
            deocc.AvoidObstacles = avoid;

            go.AddComponent<PlayerCameraController>();

            go.transform.position = target.position + Quaternion.Euler(15f, yaw, 0) * new Vector3(0, 0, -5.5f);
            go.transform.LookAt(target);
            return cam;
        }

        // ================= HUD =================

        static GameObject BuildHudPrefab()
        {
            GreyboxPalette.EnsureFolder(PrefabsFolder + "/UI");
            var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            var circle = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/Knob.psd");

            var root = new GameObject("P_MobileHud", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            var canvas = root.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 10;
            var scaler = root.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 0.5f;
            var hud = root.AddComponent<MobileHud>();

            // Зона свайпа камеры: правые 55% экрана (под кнопками)
            var look = UI("TouchLookArea", root.transform, new Vector2(0.45f, 0), new Vector2(1, 1), Vector2.zero, Vector2.zero);
            var lookImg = look.gameObject.AddComponent<Image>();
            lookImg.color = new Color(0, 0, 0, 0);
            look.gameObject.AddComponent<TouchLookArea>();

            var controls = UI("Controls", root.transform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);

            // Стик слева-снизу
            var stickBg = UI("Stick", controls, Vector2.zero, Vector2.zero, new Vector2(270, 270), new Vector2(300, 300));
            Img(stickBg.gameObject, circle, new Color(1, 1, 1, 0.25f));
            var knob = UI("Knob", stickBg, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(140, 140));
            Img(knob.gameObject, circle, new Color(1, 1, 1, 0.8f));
            var stick = knob.gameObject.AddComponent<OnScreenStick>();
            stick.controlPath = "<Gamepad>/leftStick";
            stick.movementRange = 110;

            // Кнопки справа-снизу (эмулируют кнопки геймпада, см. PoshtInput)
            Button(controls, "Btn_Action", "Действие", new Vector2(-230, 230), 210, new Color(0.25f, 0.7f, 0.35f, 0.85f), "<Gamepad>/buttonSouth", circle, font);
            Button(controls, "Btn_Posht", "Пошт!", new Vector2(-450, 170), 160, new Color(0.95f, 0.55f, 0.15f, 0.9f), "<Gamepad>/buttonNorth", circle, font);
            Button(controls, "Btn_Grab", "Тачка", new Vector2(-280, 450), 160, new Color(0.25f, 0.5f, 0.9f, 0.85f), "<Gamepad>/buttonWest", circle, font);
            var photo = Button(controls, "Btn_Photo", "Фото", new Vector2(-110, -110), 110, new Color(1, 1, 1, 0.6f), "<Gamepad>/select", circle, font);
            photo.anchorMin = photo.anchorMax = new Vector2(1, 1);

            // Тост по центру сверху
            var toastRt = UI("Toast", root.transform, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -120), new Vector2(900, 100));
            var toast = Label(toastRt.gameObject, font, 56, Color.white);

            // Подсказка для клавиатуры слева сверху
            var hintRt = UI("KeyboardHint", root.transform, new Vector2(0, 1), new Vector2(0, 1), new Vector2(440, -90), new Vector2(840, 140));
            var hint = Label(hintRt.gameObject, font, 24, new Color(1, 1, 1, 0.85f));
            hint.alignment = TextAnchor.UpperLeft;
            hint.text = "WASD / стик — идти,  Ctrl — шагом\nПКМ + мышь / свайп справа — камера,  колесо — зум\nE — впрячься/отпустить тачку,  F — взять/положить товар,  Пробел — «Пошт!»\nF1 — кнопки,  F2 — свободная камера,  F3 — физ-оверлей,  F5 — заново";

            // Облачко над головой игрока («Пошт-пошт!»)
            var bubble = UI("Bubble", root.transform, Vector2.zero, Vector2.zero, Vector2.zero, new Vector2(300, 90));
            bubble.pivot = new Vector2(0.5f, 0f);
            Img(bubble.gameObject, AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/UISprite.psd"), new Color(1, 1, 1, 0.95f)).type = Image.Type.Sliced;
            bubble.GetComponent<Image>().raycastTarget = false;
            var bubbleLabel = UI("Text", bubble, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            var bubbleText = Label(bubbleLabel.gameObject, font, 40, new Color(0.15f, 0.1f, 0.05f));
            bubbleText.fontStyle = FontStyle.Bold;
            SetRef(hud, "bubble", bubble);
            SetRef(hud, "bubbleText", bubbleText);

            SetRef(hud, "controlsRoot", controls.gameObject);
            SetRef(hud, "toast", toast);
            SetRef(hud, "keyboardHint", hintRt.gameObject);

            var prefab = PrefabUtility.SaveAsPrefabAsset(root, HudPrefabPath);
            Object.DestroyImmediate(root);
            return prefab;
        }

        static RectTransform UI(string name, Transform parent, Vector2 anchorMin, Vector2 anchorMax, Vector2 pos, Vector2 size)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.layer = LayerMask.NameToLayer("UI");
            var rt = go.GetComponent<RectTransform>();
            rt.SetParent(parent, false);
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
            return rt;
        }

        static Image Img(GameObject go, Sprite sprite, Color color)
        {
            var img = go.AddComponent<Image>();
            img.sprite = sprite;
            img.color = color;
            return img;
        }

        static Text Label(GameObject go, Font font, int size, Color color)
        {
            var t = go.AddComponent<Text>();
            t.font = font;
            t.fontSize = size;
            t.color = color;
            t.alignment = TextAnchor.MiddleCenter;
            t.raycastTarget = false;
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            return t;
        }

        static RectTransform Button(Transform parent, string name, string text, Vector2 pos, float size, Color color, string path, Sprite sprite, Font font)
        {
            var rt = UI(name, parent, new Vector2(1, 0), new Vector2(1, 0), pos, new Vector2(size, size));
            Img(rt.gameObject, sprite, color);
            rt.gameObject.AddComponent<OnScreenButton>().controlPath = path;
            var label = UI("Label", rt, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            var t = Label(label.gameObject, font, Mathf.RoundToInt(size * 0.2f), Color.white);
            t.text = text;
            return rt;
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
