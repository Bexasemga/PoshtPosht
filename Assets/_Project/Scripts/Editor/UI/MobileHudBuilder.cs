using System.IO;
using System.Linq;
using Posht.EditorTools.Generators;
using Posht.UI;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem.OnScreen;
using UnityEngine.UI;

namespace Posht.EditorTools.UI
{
    /// <summary>
    /// Этап 8 визуального брифа: мобильный HUD из настоящих Unity UI-компонентов (Canvas/Image/RawImage/Text/Mask).
    /// Раскладка (эталон 1920×1080, landscape, масштаб по высоте; всё внутри безопасной зоны):
    ///  слева сверху — круглая мини-карта со временем; слева посередине — задание наставника;
    ///  слева снизу — большой стик; справа — ДЕЙСТВИЕ, ПОШТ!, ФОТО (+ дополнительная «Тачка»);
    ///  справа сверху — сумы, обрў, уровень, аватар; снизу по центру — инвентарь и информационная полоса.
    /// Перезапуск пересобирает префаб P_MobileHud, PNG-ассеты перезаписываются (GUID сохраняются).
    /// </summary>
    public static class MobileHudBuilder
    {
        public const string PrefabPath = "Assets/_Project/Prefabs/UI/P_MobileHud.prefab";
        public const string MiniMapPath = UiArtGenerator.Folder + "/UI_MiniMap.png";
        public const string AvatarPath = UiArtGenerator.Folder + "/UI_Avatar_Hero.png";
        public const string HeroModelPath = "Assets/_Project/Art/Models/Characters/SK_Hero.fbx";

        /// <summary>Квадрат мини-карты в мире (XZ): покрывает метро, оптовку, купол, Кукельдаш и мечеть.</summary>
        public static readonly Vector2 MapWorldMin = new(-160f, -170f);
        public const float MapWorldSize = 320f;

        public static readonly Vector3 MetroWorld = new(25f, 0f, 105f);
        public static readonly Vector3 DomeWorld = Vector3.zero;
        public static readonly Vector3 WholesaleWorld = new(-75f, 0f, 80f);
        public static readonly Vector3 SaidAkaWorld = new(2f, 0f, 46f);

        // ---- палитра брифа
        static readonly Color Turquoise = Hex(0x168C91), Gold = Hex(0xE7C64B), Cream = Hex(0xF0E7D5), Terracotta = Hex(0xB96C42),
            Olive = Hex(0x657B4D), MarketBlue = Hex(0x397D9B), WarmOrange = Hex(0xD88735), DarkWood = Hex(0x493426);
        static readonly Color PanelDark = new(0.08f, 0.065f, 0.05f, 0.62f);

        static Font _font;
        static Sprite _panel, _circle, _ring, _bar;

        [MenuItem("Tools/Posht/Build Mobile HUD")]
        public static void BuildMenu()
        {
            if (!File.Exists(AvatarPath)) RenderAvatar();
            BuildPrefab();
            Debug.Log($"[MobileHudBuilder] {PrefabPath} собран. Мини-карта запекается при генерации Chorsu (или Tools/Posht/Art/Bake Mini-Map).");
        }

        // =====================================================================================
        public static GameObject BuildPrefab()
        {
            UiArtGenerator.GenerateAll();
            Directory.CreateDirectory(Path.GetDirectoryName(PrefabPath)!);
            _font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            _panel = UiArtGenerator.Get("UI_Panel");
            _circle = UiArtGenerator.Get("UI_Circle");
            _ring = UiArtGenerator.Get("UI_Ring");
            _bar = UiArtGenerator.Get("UI_Bar");

            var root = new GameObject("P_MobileHud", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            root.layer = LayerMask.NameToLayer("UI");
            var canvas = root.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 10;
            canvas.pixelPerfect = false;
            var scaler = root.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 1f; // landscape: размер элементов держим по высоте, ширина — свободное место по центру
            var hud = root.AddComponent<MobileHud>();

            // Зона свайпа камеры — под всеми элементами, правые 55% экрана
            var look = Rt("TouchLookArea", root.transform, new Vector2(0.45f, 0), Vector2.one, Vector2.zero, Vector2.zero);
            look.gameObject.AddComponent<Image>().color = new Color(0, 0, 0, 0);
            look.gameObject.AddComponent<TouchLookArea>();

            var safe = Rt("SafeArea", root.transform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            safe.gameObject.AddComponent<SafeAreaFitter>();

            var info = Rt("Info", safe, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            var controls = Rt("Controls", safe, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);

            BuildMiniMap(info, hud);
            BuildQuest(info);
            BuildStats(info);
            BuildInventory(info, hud);
            BuildInfoBar(info, hud);
            Set(hud, "stick", BuildStick(controls));
            Set(hud, "actionLabel", BuildButtons(controls));

            // Тост (центр, под верхними блоками)
            var toastRt = Rt("Toast", safe, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -200), new Vector2(900, 70));
            var toast = Label(toastRt, 38, Color.white, FontStyle.Bold);
            toast.gameObject.AddComponent<Shadow>().effectDistance = new Vector2(2, -2);

            // Подсказка клавиш (только без тача; гаснет через 15 с, H — вернуть)
            var hintRt = Rt("KeyboardHint", safe, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -290), new Vector2(760, 96));
            var hint = Label(hintRt, 19, new Color(1, 1, 1, 0.9f));
            hint.gameObject.AddComponent<Shadow>().effectDistance = new Vector2(1, -1);
            hint.text = "WASD / стик — идти, Ctrl — шагом · ПКМ / свайп справа — камера, колесо — зум\n" +
                        "E / Пробел — действие (взять, положить, тачка, сесть) · Q — «Пошт!» · G — тачка\n" +
                        "F1 — кнопки · F2 — свободная камера · F3 — физика · F5 — заново · H — эта подсказка";

            // Облачко «Пошт-пошт!» над головой
            var bubble = Rt("Bubble", root.transform, Vector2.zero, Vector2.zero, Vector2.zero, new Vector2(300, 90));
            bubble.pivot = new Vector2(0.5f, 0f);
            Img(bubble, _panel, Cream, sliced: true);
            var bubbleText = Label(Rt("Text", bubble, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero), 40, DarkWood, FontStyle.Bold);

            Set(hud, "bubble", bubble);
            Set(hud, "bubbleText", bubbleText);
            Set(hud, "controlsRoot", controls.gameObject);
            Set(hud, "toast", toast);
            Set(hud, "keyboardHint", hintRt.gameObject);

            var prefab = PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            Object.DestroyImmediate(root);
            return prefab;
        }

        // ----------------------------------------------------------------- мини-карта
        static void BuildMiniMap(Transform parent, MobileHud hud)
        {
            const float d = 264;
            var block = Rt("MiniMap", parent, new Vector2(0, 1), new Vector2(0, 1), new Vector2(36, -28), new Vector2(d, d + 26));
            block.pivot = new Vector2(0, 1);
            block.gameObject.AddComponent<HudLayoutBlock>();

            var disc = Rt("Disc", block, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -d / 2), new Vector2(d, d));
            Img(disc, _circle, PanelDark);
            var maskRt = Rt("Mask", disc, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(d - 16, d - 16));
            Img(maskRt, _circle, Color.white);
            maskRt.gameObject.AddComponent<Mask>().showMaskGraphic = false;
            var mapRt = Rt("Map", maskRt, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            var map = mapRt.gameObject.AddComponent<RawImage>();
            map.texture = AssetDatabase.LoadAssetAtPath<Texture2D>(MiniMapPath);
            map.color = map.texture ? Color.white : new Color(0.35f, 0.3f, 0.22f);
            map.raycastTarget = false;
            // лёгкое затемнение к краю, чтобы иконки читались
            var vignette = Rt("Vignette", maskRt, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            Img(vignette, _ring, new Color(0, 0, 0, 0.35f));
            var ring = Rt("Ring", disc, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            Img(ring, _ring, Gold);

            // ориентиры: иконка в цветном кружке
            var markersRoot = Rt("Markers", maskRt, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            var markers = new[]
            {
                Marker(markersRoot, "Metro", "Icon_Metro", Terracotta, MetroWorld),
                Marker(markersRoot, "Dome", "Icon_Dome", Turquoise, DomeWorld),
                Marker(markersRoot, "Wholesale", "Icon_Sack", Olive, WholesaleWorld),
                Marker(markersRoot, "SaidAka", "Icon_Flag", Gold, SaidAkaWorld, 42), // цель задания — крупнее и поверх
            };

            var arrow = Rt("PlayerArrow", disc, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(34, 34));
            Img(arrow, UiArtGenerator.Get("Icon_Arrow"), Color.white);
            arrow.gameObject.AddComponent<Shadow>().effectDistance = new Vector2(1.5f, -1.5f);

            var north = Rt("North", disc, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -2), new Vector2(34, 34));
            Img(north, _circle, DarkWood);
            Label(Rt("N", north, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero), 20, Gold, FontStyle.Bold).text = "С";

            var pill = Rt("Clock", block, new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0, 22), new Vector2(124, 44));
            Img(pill, _bar, new Color(0.08f, 0.065f, 0.05f, 0.85f), sliced: true);
            var clock = Label(Rt("Text", pill, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero), 26, Color.white, FontStyle.Bold);
            clock.text = "07:35";

            var mm = block.gameObject.AddComponent<HudMiniMap>();
            Set(mm, "map", map);
            Set(mm, "playerArrow", arrow);
            var so = new SerializedObject(mm);
            so.FindProperty("worldMin").vector2Value = MapWorldMin;
            so.FindProperty("worldSize").floatValue = MapWorldSize;
            var arr = so.FindProperty("markers");
            arr.arraySize = markers.Length;
            for (int i = 0; i < markers.Length; i++)
            {
                arr.GetArrayElementAtIndex(i).FindPropertyRelative("icon").objectReferenceValue = markers[i].icon;
                arr.GetArrayElementAtIndex(i).FindPropertyRelative("world").vector3Value = markers[i].world;
            }
            so.ApplyModifiedPropertiesWithoutUndo();
            Set(hud, "miniMap", mm);
            Set(hud, "mapClock", clock);
        }

        static HudMiniMap.Marker Marker(Transform parent, string name, string icon, Color color, Vector3 world, float size = 32)
        {
            var rt = Rt("Marker_" + name, parent, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(size, size));
            Img(rt, _circle, color);
            Img(Rt("Icon", rt, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.one * size * 0.6f), UiArtGenerator.Get(icon), Color.white);
            return new HudMiniMap.Marker { icon = rt, world = world };
        }

        // ----------------------------------------------------------------- задание
        static void BuildQuest(Transform parent)
        {
            var block = Rt("QuestPanel", parent, new Vector2(0, 1), new Vector2(0, 1), new Vector2(36, -350), new Vector2(430, 150));
            block.pivot = new Vector2(0, 1);
            block.gameObject.AddComponent<HudLayoutBlock>();
            Img(block, _panel, PanelDark, sliced: true);
            var accent = Rt("Accent", block, new Vector2(0, 0), new Vector2(0, 1), new Vector2(6, 0), new Vector2(6, -28));
            Img(accent, _bar, Gold, sliced: true);

            var icon = Rt("Icon", block, new Vector2(0, 1), new Vector2(0, 1), new Vector2(44, -32), new Vector2(34, 34));
            Img(icon, UiArtGenerator.Get("Icon_Flag"), Gold);
            var title = Label(Rt("Title", block, new Vector2(0, 1), new Vector2(1, 1), new Vector2(38, -32), new Vector2(-96, 34)), 22, Gold, FontStyle.Bold);
            title.alignment = TextAnchor.MiddleLeft;
            title.text = "ЗАДАНИЕ НАСТАВНИКА";
            var body = Label(Rt("Body", block, new Vector2(0, 0), new Vector2(1, 1), new Vector2(8, -20), new Vector2(-56, -62)), 25, Color.white);
            body.alignment = TextAnchor.UpperLeft;
            body.horizontalOverflow = HorizontalWrapMode.Wrap;
            body.lineSpacing = 1.05f;
            body.text = "Купи товар на оптовке и привези на прилавок Саид-ака.";
        }

        // ----------------------------------------------------------------- сумы / обрў / уровень / аватар
        static void BuildStats(Transform parent)
        {
            var block = Rt("StatsPanel", parent, new Vector2(1, 1), new Vector2(1, 1), new Vector2(-36, -28), new Vector2(480, 120));
            block.pivot = new Vector2(1, 1);
            block.gameObject.AddComponent<HudLayoutBlock>();

            var bg = Rt("Bg", block, new Vector2(0, 0.5f), new Vector2(1, 0.5f), new Vector2(-50, 0), new Vector2(-100, 100));
            Img(bg, _panel, PanelDark, sliced: true);

            var money = Row(block, "Money", "Icon_Coin", Gold, "150 000 сум", new Vector2(24, 22), 30);
            money.fontStyle = FontStyle.Bold;
            Row(block, "Respect", "Icon_Star", Gold, "Обрў 0", new Vector2(24, -24), 24);

            var lvl = Rt("Level", block, new Vector2(1, 0.5f), new Vector2(1, 0.5f), new Vector2(-170, -24), new Vector2(110, 38));
            Img(lvl, _bar, Turquoise, sliced: true);
            Label(Rt("Text", lvl, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero), 22, Color.white, FontStyle.Bold).text = "Ур. 1";

            var avatar = Rt("Avatar", block, new Vector2(1, 0.5f), new Vector2(1, 0.5f), new Vector2(-60, 0), new Vector2(120, 120));
            Img(avatar, _circle, DarkWood);
            var mask = Rt("Mask", avatar, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(106, 106));
            Img(mask, _circle, Color.white);
            mask.gameObject.AddComponent<Mask>().showMaskGraphic = false;
            var face = Rt("Face", mask, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero).gameObject.AddComponent<RawImage>();
            face.texture = AssetDatabase.LoadAssetAtPath<Texture2D>(AvatarPath);
            face.color = face.texture ? Color.white : MarketBlue;
            face.raycastTarget = false;
            Img(Rt("Ring", avatar, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero), _ring, Gold);
        }

        static Text Row(Transform parent, string name, string icon, Color iconColor, string text, Vector2 pos, int size)
        {
            var row = Rt(name, parent, new Vector2(0, 0.5f), new Vector2(0, 0.5f), pos, new Vector2(300, 40));
            row.pivot = new Vector2(0, 0.5f);
            Img(Rt("Icon", row, new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(18, 0), new Vector2(size + 2, size + 2)), UiArtGenerator.Get(icon), iconColor);
            var t = Label(Rt("Text", row, Vector2.zero, Vector2.one, new Vector2(22, 0), new Vector2(-44, 0)), size, Color.white);
            t.alignment = TextAnchor.MiddleLeft;
            t.text = text;
            return t;
        }

        // ----------------------------------------------------------------- инвентарь и информационная полоса
        const float Slot = 72, SlotGap = 8, SlotPad = 9;
        static readonly float InventoryWidth = 6 * Slot + 5 * SlotGap + 2 * SlotPad;

        static void BuildInventory(Transform parent, MobileHud hud)
        {
            var block = Rt("Inventory", parent, new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0, 52), new Vector2(InventoryWidth, Slot + 2 * SlotPad - 4));
            block.pivot = new Vector2(0.5f, 0);
            block.gameObject.AddComponent<HudLayoutBlock>();
            Img(block, _panel, PanelDark, sliced: true);

            string[] icons = { "Icon_Melon", "Icon_Pomegranate", "Icon_Sack", null, null, "Icon_Backpack" };
            string[] names = { "Melon", "Pomegranate", "Sack", "Empty1", "Empty2", "Backpack" };
            Color[] tints = { Hex(0xB8D46A), Hex(0xE2574C), Hex(0xD5B98C), Color.white, Color.white, Gold };
            for (int i = 0; i < icons.Length; i++)
            {
                float x = -InventoryWidth / 2 + SlotPad + Slot / 2 + i * (Slot + SlotGap);
                var slot = Rt("Slot_" + names[i], block, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(x, 0), new Vector2(Slot, Slot));
                bool backpack = names[i] == "Backpack";
                Img(slot, _panel, backpack ? new Color(Gold.r, Gold.g, Gold.b, 0.22f) : new Color(1, 1, 1, 0.09f), sliced: true);
                if (icons[i] == null) continue;
                var icon = Img(Rt("Icon", slot, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0, 3), new Vector2(46, 46)), UiArtGenerator.Get(icons[i]), backpack ? Gold : tints[i]);
                if (backpack) continue;
                var count = Label(Rt("Count", slot, new Vector2(1, 0), new Vector2(1, 0), new Vector2(-12, 12), new Vector2(40, 24)), 20, Color.white, FontStyle.Bold);
                count.alignment = TextAnchor.LowerRight;
                count.gameObject.AddComponent<Shadow>().effectDistance = new Vector2(1, -1);
                count.text = "0";
                if (names[i] == "Melon")
                {
                    count.text = "6";
                    Set(hud, "melonCount", count);
                    Set(hud, "melonIcon", icon);
                }
                else icon.color = new Color(tints[i].r, tints[i].g, tints[i].b, 0.35f);
            }
        }

        static void BuildInfoBar(Transform parent, MobileHud hud)
        {
            var block = Rt("InfoBar", parent, new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0, 10), new Vector2(InventoryWidth, 36));
            block.pivot = new Vector2(0.5f, 0);
            block.gameObject.AddComponent<HudLayoutBlock>();
            Img(block, _bar, new Color(0.08f, 0.065f, 0.05f, 0.7f), sliced: true);

            Img(Rt("SunIcon", block, new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(30, 0), new Vector2(28, 28)), UiArtGenerator.Get("Icon_Sun"), Gold);
            var clock = Label(Rt("Clock", block, new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(90, 0), new Vector2(80, 36)), 24, Color.white, FontStyle.Bold);
            clock.text = "07:35";
            var phase = Label(Rt("Phase", block, new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(180, 0), new Vector2(100, 36)), 22, Cream);
            phase.alignment = TextAnchor.MiddleLeft;
            phase.text = "Утро";
            var netIcon = Img(Rt("NetIcon", block, new Vector2(1, 0.5f), new Vector2(1, 0.5f), new Vector2(-150, 0), new Vector2(26, 26)), UiArtGenerator.Get("Icon_Signal"), Color.white);
            var net = Label(Rt("Network", block, new Vector2(1, 0.5f), new Vector2(1, 0.5f), new Vector2(-70, 0), new Vector2(120, 36)), 22, Color.white);
            net.alignment = TextAnchor.MiddleLeft;
            net.text = "Офлайн";

            Set(hud, "barClock", clock);
            Set(hud, "barPhase", phase);
            Set(hud, "barNetwork", net);
            Set(hud, "barNetworkIcon", netIcon);

            // Этап 11: на телефоне нет F6 — касание правой части инфо-строки (сеть) переключает графику LOW/MEDIUM/HIGH.
            var gfx = Rt("GraphicsToggle", block, new Vector2(1, 0.5f), new Vector2(1, 0.5f), new Vector2(-95, 0), new Vector2(190, 36));
            var hit = Img(gfx, null, new Color(1, 1, 1, 0));
            hit.raycastTarget = true;
            var btn = gfx.gameObject.AddComponent<Button>();
            btn.transition = Selectable.Transition.None;
            Set(hud, "graphicsButton", btn);
        }

        // ----------------------------------------------------------------- управление
        /// <summary>
        /// Плавающий стик (FloatingStick): прозрачная зона левого нижнего угла, кольцо появляется под пальцем.
        /// «Stick» (кольцо) — блок вёрстки в исходной точке; зона в блоки не входит (она невидима).
        /// </summary>
        static FloatingStick BuildStick(Transform parent)
        {
            var zone = Rt("StickZone", parent, Vector2.zero, ControlSlots.StickZoneMax, Vector2.zero, Vector2.zero);
            Img(zone, null, new Color(1, 1, 1, 0f)).raycastTarget = true; // прямоугольная невидимая зона касания

            var stickBase = Rt("Stick", zone, Vector2.zero, Vector2.zero, ControlSlots.StickHome, Vector2.one * ControlSlots.StickSize);
            stickBase.gameObject.AddComponent<HudLayoutBlock>();
            Img(stickBase, _circle, new Color(1, 1, 1, 0.10f)).raycastTarget = false;
            Img(Rt("Ring", stickBase, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero), _ring, new Color(Gold.r, Gold.g, Gold.b, 0.55f)).raycastTarget = false;
            var knob = Rt("Knob", stickBase, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(128, 128));
            Img(knob, _circle, new Color(1, 1, 1, 0.78f)).raycastTarget = false;
            Img(Rt("Ring", knob, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero), _ring, Gold).raycastTarget = false;
            var stick = zone.gameObject.AddComponent<FloatingStick>();
            stick.Base = stickBase;
            stick.Knob = knob;
            return stick;
        }

        /// <summary>
        /// Пешком две кнопки на общих местах (ControlSlots): ГЛАВНАЯ — контекстная (подпись меняет MobileHud),
        /// КРИК — «Пошт!». ФОТО и ТАЧКА убраны с экрана (P и G на клавиатуре остались). Возвращает подпись ГЛАВНОЙ.
        /// </summary>
        static Text BuildButtons(Transform parent)
        {
            var label = HudButton(parent, "Btn_Action", "ДЕЙСТВИЕ", "Icon_Action", ControlSlots.Main, ControlSlots.MainSize, Turquoise, Gold, ControlSlots.PathMain);
            HudButton(parent, "Btn_Posht", "ПОШТ!", "Icon_Posht", ControlSlots.Shout, ControlSlots.ShoutSize, WarmOrange, Gold, ControlSlots.PathShout);
            return label;
        }

        static Text HudButton(Transform parent, string name, string text, string icon, Vector2 pos, float size, Color fill, Color ring, string path)
        {
            var rt = Rt(name, parent, new Vector2(1, 0), new Vector2(1, 0), pos, new Vector2(size, size));
            rt.gameObject.AddComponent<HudLayoutBlock>();
            if (fill.a > 0.7f) fill.a = 0.9f;
            Img(rt, _circle, fill).raycastTarget = true;
            Img(Rt("Ring", rt, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero), _ring, ring).raycastTarget = false;
            Img(Rt("Icon", rt, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0, size * 0.1f), Vector2.one * size * 0.4f), UiArtGenerator.Get(icon), Color.white).raycastTarget = false;
            var label = Label(Rt("Label", rt, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0, -size * 0.25f), new Vector2(size, size * 0.2f)),
                Mathf.RoundToInt(size * 0.12f), Color.white, FontStyle.Bold);
            label.text = text;
            label.gameObject.AddComponent<Shadow>().effectDistance = new Vector2(1, -1);
            rt.gameObject.AddComponent<OnScreenButton>().controlPath = path;
            rt.gameObject.AddComponent<HudButtonFeedback>();
            return label;
        }

        // =====================================================================================
        // Мини-карта: ортографический снимок сверху текущей (сгенерированной) сцены Chorsu
        [MenuItem("Tools/Posht/Art/Bake Mini-Map (open Chorsu scene)")]
        public static void BakeMiniMap()
        {
            const int size = 1024;
            var go = new GameObject("[MiniMapCamera]");
            var cam = go.AddComponent<Camera>();
            cam.orthographic = true;
            cam.orthographicSize = MapWorldSize / 2f;
            var center = MapWorldMin + Vector2.one * MapWorldSize / 2f;
            go.transform.SetPositionAndRotation(new Vector3(center.x, 300f, center.y), Quaternion.Euler(90f, 0f, 0f)); // верх кадра = +Z (север)
            cam.nearClipPlane = 1f;
            cam.farClipPlane = 400f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = Hex(0xC9AE82);
            int uiLayer = LayerMask.NameToLayer("UI"), playerLayer = LayerMask.NameToLayer("Player");
            cam.cullingMask = ~((uiLayer >= 0 ? 1 << uiLayer : 0) | (playerLayer >= 0 ? 1 << playerLayer : 0));
            bool fog = RenderSettings.fog;
            RenderSettings.fog = false;
            try
            {
                var tex = RenderToTexture(cam, size, size);
                // стилизация: чуть теплее и светлее, чтобы иконки и стрелка читались
                var px = tex.GetPixels32();
                for (int i = 0; i < px.Length; i++)
                {
                    var c = (Color)px[i];
                    float l = c.r * 0.3f + c.g * 0.59f + c.b * 0.11f;
                    c = Color.Lerp(c, new Color(l, l, l), 0.25f);
                    c = Color.Lerp(c, Hex(0xD5B98C), 0.18f);
                    c.a = 1f;
                    px[i] = c;
                }
                tex.SetPixels32(px);
                SavePng(tex, MiniMapPath, isSprite: false);
                Object.DestroyImmediate(tex);
            }
            finally
            {
                RenderSettings.fog = fog;
                Object.DestroyImmediate(go);
            }
            Debug.Log($"[MobileHudBuilder] мини-карта запечена: {MiniMapPath}");
        }

        // Аватар: портрет героя (поза Idle) на фоне Market Blue, свой свет; рендер вдали от сцены на слое 31
        [MenuItem("Tools/Posht/Art/Render Hero Avatar")]
        public static void RenderAvatar()
        {
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(HeroModelPath);
            if (!model) { Debug.LogWarning($"[MobileHudBuilder] нет {HeroModelPath} — аватар не отрисован"); return; }
            const int layer = 31;
            var origin = new Vector3(0, -500, 0);
            var hero = (GameObject)Object.Instantiate(model, origin, Quaternion.identity);
            foreach (var t in hero.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = layer;
            var camGo = new GameObject("[AvatarCamera]");
            var lightGo = new GameObject("[AvatarLight]");
            try
            {
                var anim = hero.GetComponent<Animator>();
                var idle = CharacterAnimatorBuilder.LoadClip("Idle");
                if (anim && idle) SamplePose(hero, idle, 0.3f);
                Transform head = anim && anim.isHuman ? anim.GetBoneTransform(HumanBodyBones.Head) : null;
                var headPos = head ? head.position + Vector3.up * 0.12f : origin + Vector3.up * 1.62f;

                var cam = camGo.AddComponent<Camera>();
                cam.cullingMask = 1 << layer;
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = MarketBlue;
                cam.fieldOfView = 26f;
                cam.nearClipPlane = 0.05f;
                var fwd = hero.transform.forward;
                var eye = headPos + fwd * 1.45f + hero.transform.right * 0.3f + Vector3.up * 0.05f;
                camGo.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(headPos - Vector3.up * 0.06f - eye));

                var light = lightGo.AddComponent<Light>();
                light.type = LightType.Directional;
                light.intensity = 1.3f;
                light.color = Hex(0xFFE9C8);
                light.cullingMask = 1 << layer;
                lightGo.transform.rotation = Quaternion.LookRotation(-fwd + Vector3.down * 0.6f - hero.transform.right * 0.5f);

                var tex = RenderToTexture(cam, 256, 256);
                SavePng(tex, AvatarPath, isSprite: false);
                Object.DestroyImmediate(tex);
            }
            finally
            {
                Object.DestroyImmediate(hero);
                Object.DestroyImmediate(camGo);
                Object.DestroyImmediate(lightGo);
            }
        }

        static void SamplePose(GameObject go, AnimationClip clip, float phase)
        {
            var bones = go.GetComponentsInChildren<Transform>();
            var pos = go.transform.position;
            var rot = go.transform.rotation;
            go.GetComponent<Animator>().Rebind();
            AnimationMode.StartAnimationMode();
            AnimationMode.BeginSampling();
            AnimationMode.SampleAnimationClip(go, clip, clip.length * phase);
            AnimationMode.EndSampling();
            var snap = bones.Select(b => (b, b.localPosition, b.localRotation)).ToArray();
            AnimationMode.StopAnimationMode();
            foreach (var (b, lp, lr) in snap) { b.localPosition = lp; b.localRotation = lr; }
            go.transform.SetPositionAndRotation(pos, rot);
        }

        static Texture2D RenderToTexture(Camera cam, int w, int h)
        {
            var rt = RenderTexture.GetTemporary(w, h, 24, RenderTextureFormat.ARGB32);
            var prevTarget = cam.targetTexture;
            var prevActive = RenderTexture.active;
            cam.targetTexture = rt;
            cam.Render(); // прогревочный кадр: в batchmode первый кадр идёт до готовности шейдеров
            cam.Render();
            RenderTexture.active = rt;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            tex.Apply();
            RenderTexture.active = prevActive;
            cam.targetTexture = prevTarget;
            RenderTexture.ReleaseTemporary(rt);
            return tex;
        }

        static void SavePng(Texture2D tex, string path, bool isSprite)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllBytes(path, tex.EncodeToPNG());
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            var ti = (TextureImporter)AssetImporter.GetAtPath(path);
            ti.textureType = isSprite ? TextureImporterType.Sprite : TextureImporterType.Default;
            ti.mipmapEnabled = false;
            ti.wrapMode = TextureWrapMode.Clamp;
            ti.sRGBTexture = true;
            ti.maxTextureSize = 1024;
            ti.SaveAndReimport();
        }

        // ----------------------------------------------------------------- помощники
        static RectTransform Rt(string name, Transform parent, Vector2 anchorMin, Vector2 anchorMax, Vector2 pos, Vector2 size)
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

        static Image Img(Component target, Sprite sprite, Color color, bool sliced = false)
        {
            var img = target.gameObject.AddComponent<Image>();
            img.sprite = sprite;
            img.color = color;
            img.raycastTarget = false;
            if (sliced) { img.type = Image.Type.Sliced; img.pixelsPerUnitMultiplier = 1.5f; }
            return img;
        }

        static Text Label(Component target, int size, Color color, FontStyle style = FontStyle.Normal)
        {
            var t = target.gameObject.AddComponent<Text>();
            t.font = _font;
            t.fontSize = size;
            t.fontStyle = style;
            t.color = color;
            t.alignment = TextAnchor.MiddleCenter;
            t.raycastTarget = false;
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            return t;
        }

        static void Set(Object target, string field, Object value)
        {
            var so = new SerializedObject(target);
            var p = so.FindProperty(field) ?? throw new System.ArgumentException($"{target.GetType().Name}.{field} not found");
            p.objectReferenceValue = value;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        static Color Hex(int rgb) => new(((rgb >> 16) & 255) / 255f, ((rgb >> 8) & 255) / 255f, (rgb & 255) / 255f, 1f);
    }
}
