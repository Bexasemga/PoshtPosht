using System.Collections.Generic;
using System.Linq;
using Posht.Core;
using Posht.EditorTools.Art;
using UnityEditor;
using UnityEngine;

namespace Posht.EditorTools.Generators
{
    /// <summary>
    /// Арт-слой поверх greybox Чорсу (визуальный бриф, этап 2): купол, павильон метро, фасады домов, деревья.
    /// Правила: коллайдеры и объекты greybox не трогаем (тесты ищут их по путям), прячем только MeshRenderer.enabled.
    /// Видимая геометрия у земли повторяет коллайдеры (см. generate_chorsu.py). Новые препятствия (деревья)
    /// получают свой коллайдер на слое Environment, поэтому дресс выполняется ДО запекания NavMesh.
    /// Случайность — свой Random(7): общий _rng greybox не расходуем, раскладка болванки не меняется.
    /// </summary>
    public static class ChorsuArtDresser
    {
        public const string EnvFolder = "Assets/_Project/Art/Models/Environment";
        public const string DomeModel = EnvFolder + "/SM_ChorsuDome.fbx";
        public const string MetroModel = EnvFolder + "/SM_Metro_Pavilion.fbx";
        const string Facades = EnvFolder + "/Facades";
        const string Trees = EnvFolder + "/Trees";

        public static readonly Vector3 MetroCenter = new(25f, 0f, 105f); // ChorsuGreyboxBuilder.BuildMetro
        const float Floor = 3f;   // высота этажа модуля фасада
        const float Bay = 3f;     // ширина модуля
        const float BuildingDepth = 10f;

        static readonly string[] WallColors = { "SunBrick", "ClayWall", "MilkWall", "OchreWall", "SunBrick" };

        public sealed class Report
        {
            public int Placed, Hidden, Facades, Trees, Stalls, Props, Backdrop;
            public readonly List<string> Missing = new();
            public override string ToString() =>
                $"арт: размещено {Placed}, спрятано рендеров greybox {Hidden}, модулей фасадов {Facades}, деревьев {Trees}, прилавков {Stalls}, декора {Props}, заднего плана {Backdrop}" +
                (Missing.Count > 0 ? $"; НЕТ МОДЕЛЕЙ: {string.Join(", ", Missing)}" : "");
        }

        /// <summary>Одеть сцену. Возвращает отчёт; при отсутствии моделей пишет ошибку (сцена остаётся рабочим greybox).</summary>
        public static Report Dress(GameObject greyboxRoot)
        {
            var rep = new Report();
            HallSpots.Clear();
            var art = new GameObject("Art_Chorsu").transform;
            art.SetParent(greyboxRoot.transform, false);
            var rng = new System.Random(7);

            // --- купол: барабан, порталы, оболочка, фонарь
            if (Place(DomeModel, art, Vector3.zero, 0, rep) != null)
                rep.Hidden += HideRenderers(greyboxRoot, "Dome_Chorsu",
                    n => n.StartsWith("DrumWall_") || n.StartsWith("Portal_") || n == "SM_ChorsuDome" || n == "Dome_Lantern");

            // --- галерея второго этажа внутри купола (2026-12-17): бетон на колоннах, лестницы, лавки наверху
            DressGallery(art, rng, rep);
            DressHall(art, rep);

            // --- метро
            ChorsuMetroBuilder.Dress(art, rep);
            if (Place(MetroModel, art, MetroCenter, 0, rep) != null)
                rep.Hidden += HideRenderers(greyboxRoot, "Metro_Chorsu",
                    n => n.StartsWith("Pavilion_") || n == "Metro_Sign_M");

            // --- площадь и земля: материалы палитры (геометрия greybox та же)
            Recolor(greyboxRoot, "Ground/Plaza_Dome", "PaveLight");
            Recolor(greyboxRoot, "Ground/Ground_Asphalt", "PaveDark");
            // памятники (22.12): болванка остаётся коллайдерами, видна модель из generate_landmarks.py
            // лавки узкого прохода у рядов тканей: коробки остаются коллайдером, вид — ряд лавок с куполками (SM_East_RowShop)
            foreach (var shop in greyboxRoot.GetComponentsInChildren<Transform>(true).Where(t => t.name.StartsWith("Alley_Shop_")).ToArray())
                if (Place("Assets/_Project/Art/Models/Environment/East/SM_East_RowShop.fbx", art, new Vector3(shop.position.x, 0, shop.position.z), 90f, rep)) HideOne(shop);
            DressLandmark(greyboxRoot, art, "Landmark_Kukeldash", "Kukeldash", ChorsuGreyboxBuilder.KukeldashCenter, rep);
            DressLandmark(greyboxRoot, art, "Landmark_KhojaAhrorVali", "Mosque", ChorsuGreyboxBuilder.MosqueCenter, rep);

            // --- дома по периметру
            var perimeter = greyboxRoot.transform.Find("Perimeter");
            if (perimeter != null)
            {
                var houses = new GameObject("Art_Houses").transform;
                houses.SetParent(art, false);
                foreach (Transform b in perimeter)
                    if (b.name.StartsWith("Building_"))
                        DressBuilding(b, houses, rng, rep);
            }

            // --- торговая среда (этап 3): прилавки вместо коробок greybox
            var market = new GameObject("Art_Market").transform;
            market.SetParent(art, false);
            DressDomeRings(greyboxRoot, market, rng, rep);
            DressRows(greyboxRoot, market, rng, rep);

            // --- деревья (с коллайдером ствола)
            var trees = new GameObject("Art_Trees").transform;
            trees.SetParent(art, false);
            foreach (var (pos, kind) in TreeSpots())
                if (PlaceTree(kind, pos, (float)rng.NextDouble() * 360f, trees, rep)) rep.Trees++;

            // --- декор (растения, фонари, ярмарка, оптовка, жизнь): свои коллайдеры, до запекания NavMesh
            ChorsuPropsDresser.Dress(art, rep);
            // --- оптовка: модели на месте серых коробок greybox
            ChorsuWholesaleDresser.Dress(greyboxRoot, art, rep);
            // --- оптовые ряды, бахча, двор, кафешки
            ChorsuBazaarDresser.Dress(art, rep);
            // --- зелень и вода v2: после всех декораторов (ставится только на свободное место)
            ChorsuPropsDresser.Greenery();
            // --- скверы: хауз, виноградные галереи, тапчаны, деревья на газонах
            ChorsuPropsDresser.Park();
            // --- город v3: остановки, опоры с проводами, знаки, столбики, кондиционеры
            ChorsuPropsDresser.CityProps();
            // --- фонари: у каждой палатки свой светильник, уличные фонари по мотивам ташкентских
            ChorsuPropsDresser.StallLamps();
            ChorsuPropsDresser.StreetLamps();
            // --- задний план: город за краем карты
            ChorsuBackdropDresser.Dress(greyboxRoot, art, rep);

            SetStatic(art.gameObject);
            // подвижные упряжки — не статика (иначе static batching «приклеит» меши к месту)
            // и животные с подвижными частями (ишаки, кошки, голуби)
            foreach (var type in new[] { typeof(Posht.Gameplay.World.DonkeyCartRoute), typeof(Posht.Gameplay.World.DonkeyAnimator),
                                         typeof(Posht.Gameplay.World.CatAnimator), typeof(Posht.Gameplay.World.PigeonFlock) })
                foreach (var mover in art.GetComponentsInChildren(type, true))
                    foreach (var t in mover.GetComponentsInChildren<Transform>(true))
                        GameObjectUtility.SetStaticEditorFlags(t.gameObject, 0);
            NoShadowsOnTinyParts(art);
            NoShadowsOnFarLods(art);
            return rep;
        }

        /// <summary>Фаза 1: предметы меньше <see cref="TinyShadowSize"/> м (части голубей, мелкий декор) не отбрасывают тень —
        /// в карте теней они почти не видны, а каждый — лишний draw call в проходе теней.</summary>
        public const float TinyShadowSize = 0.5f;
        static void NoShadowsOnTinyParts(Transform art)
        {
            foreach (var r in art.GetComponentsInChildren<MeshRenderer>(true))
                if (r.bounds.size.magnitude < TinyShadowSize) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        /// <summary>
        /// Ночь Ф9, п.3: у декора и мелочи прилавков (Art_Props, SM_Prop_* в Art_Market) тень только у ближнего LOD0 —
        /// дальние LOD в проходе теней почти не видны, а на телефоне каждый — лишний draw call на каскад.
        /// Сами прилавки (SM_Stall_*) тень на LOD1 сохраняют: навесы дают главный рисунок теней в рядах.
        /// </summary>
        static void NoShadowsOnFarLods(Transform art)
        {
            foreach (var name in new[] { "Art_Props", "Art_Market" })
            {
                var root = art.Find(name);
                if (!root) continue;
                foreach (var g in root.GetComponentsInChildren<LODGroup>(true))
                {
                    if (g.name.StartsWith("SM_Stall_")) continue;
                    var lods = g.GetLODs();
                    for (int i = 1; i < lods.Length; i++)
                        foreach (var r in lods[i].renderers)
                            if (r) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                }
            }
        }

        // ================================================================= дома
        static void DressBuilding(Transform b, Transform parent, System.Random rng, Report rep)
        {
            // Восточные дома (2026-12-21): вместо модульных фасадов — целая модель SM_East_<ширина>_<этажи> (штукатурка, стрельчатые окна
            // с решётками, изразцовый портал, зелёный свес, лоджия). Коробка greybox остаётся коллайдером, рендер выключаем.
            var r = b.GetComponent<MeshRenderer>();
            if (r != null) r.enabled = false;
            Vector3 c = b.position, size = b.localScale;
            bool alongX = Mathf.Abs(size.z - BuildingDepth) < 0.01f;
            Vector3 inward = alongX ? new Vector3(0, 0, -Mathf.Sign(c.z)) : new Vector3(-Mathf.Sign(c.x), 0, 0);
            float width = alongX ? size.x : size.z;
            int floors = Mathf.Clamp(Mathf.RoundToInt((size.y - 0.5f) / 3.5f), 1, 3);
            float yaw = Mathf.Atan2(-inward.x, -inward.z) * Mathf.Rad2Deg + 180f;     // модель смотрит фасадом в +Z
            var house = new GameObject($"House_{b.name}").transform;
            house.SetParent(parent, false);
            PlaceQuiet($"Assets/_Project/Art/Models/Environment/East/SM_East_{Mathf.RoundToInt(width)}_{floors}_{rng.Next(4)}.fbx", house,
                new Vector3(c.x, 0, c.z), yaw, rep);
            rep.Facades++;      // модель целиком: склейка модулей (FacadeCombiner) не нужна — она делала копию меша на каждый дом (79 МБ)
        }

        // ================================================================= рынок
        const string Stalls = "Assets/_Project/Art/Models/Stalls";
        const float StallDepth = 1.1f; // глубина стола, как у greybox

        static readonly Dictionary<string, string[]> RingTypes = new()
        {
            // под куполом — «дорогой» центр: сладости, мёд, специи; молочка и казы — во внутреннем кольце
            { "Ring_Center", new[] { "Spice", "DriedFruit", "Sweets", "Honey" } },
            { "Ring_Inner", new[] { "DriedFruit", "Spice", "Bread", "Sweets", "Dairy", "Honey" } },
            { "Ring_Middle", new[] { "Fruit", "Vegetable", "DriedFruit", "Textile", "Dairy", "Jewelry" } },
            { "Ring_Outer", new[] { "Vegetable", "Fruit", "Bread", "Spice", "Samsa", "Flowers" } },
        };

        static readonly Dictionary<string, string[]> RowTypes = new()
        {
            { "Rows_FruitsVeg", new[] { "Fruit", "Vegetable", "Fruit", "MelonPile", "Flowers" } },
            { "Rows_Non", new[] { "Bread", "Bread", "Samsa", "Plov", "Chaikhana", "Sweets" } },
            { "Rows_Dishes", new[] { "Ceramics", "Copper", "Knives", "Ceramics", "Copper" } },
            { "Rows_Textiles", new[] { "Textile", "Suzani", "Adras", "Hats", "Jewelry" } },
        };

        public const string HallModel = EnvFolder + "/SM_ChorsuHall.fbx";
        public const string HallCounterModel = Stalls + "/SM_HallCounter_W30.fbx";
        // 2026-12-20: 15 типов столов зала (+ старый мясной «Meat») по кольцам: молоко и сыр ближе к центру, мясо/птица/рыба снаружи
        static readonly Dictionary<string, string[]> HallCounterTypes = new()
        {
            { "Ring_Center", new[] { "Honey", "Cheese", "Eggs", "NonRack", "Honey" } },
            { "Ring_Inner", new[] { "MilkFridge", "DairyChest", "Churns", "Cheese", "Eggs", "MilkFridge" } },
            { "Ring_Middle", new[] { "Meat", "Butcher", "Sausage", "Poultry", "Kebab", "Freezer", "Tubs" } },
            { "Ring_Outer", new[] { "Fish", "Poultry", "Meat", "Island", "Freezer", "Butcher", "Tubs" } },
        };
        public const string ServiceGateModel = EnvFolder + "/SM_ChorsuServiceGate.fbx";
        public const string TurretModel = EnvFolder + "/SM_ChorsuTurret.fbx";
        public const string GalleryCounterModel = Stalls + "/SM_GalleryCounter_W22.fbx";
        // 2026-12-21: 7 типов лавок галереи (раньше все одинаковые); порядок — перетасованный круг, без соседей-близнецов
        static readonly string[] GalleryKinds = { "Spice", "Carpet", "Fabric", "DriedFruit", "Ceramics", "Tea", "Hats" };
        /// <summary>Места и типы столов зала (мир): читают декораторы после арта — лужи у мясных рядов, мусор у столов.</summary>
        public static readonly List<(Vector3 pos, float yaw, string kind)> HallSpots = new();
        public const string GalleryModel = EnvFolder + "/SM_ChorsuGallery.fbx";
        // размеры — как в generate_chorsu.py (GAL_*, STAIR_*)
        public const float GalleryY = 4.5f, GalleryR0 = 31.4f, GalleryR1 = 35.4f;
        static readonly float[] GalleryStairs = { 45f, 135f, 225f, 315f };
        const float GalleryStairSpan = 10f / ((33.0f + 35.25f) / 2f) * Mathf.Rad2Deg;
        // наверху — сухие товары, как на галерее настоящего Чорсу
        static readonly string[] GalleryTypes = { "Spice", "DriedFruit", "Spice", "Honey", "Sweets", "DriedFruit", "Textile", "Hats", "Dairy" };

        /// <summary>
        /// Галерея второго этажа по кругу вдоль стены барабана (модель generate_chorsu.build_gallery):
        /// MeshCollider по LOD0 (по нему ходят, на лестницах ступени 0.18 м), лавки по 2.2 м у стены лицом к центру.
        /// </summary>
        static void DressGallery(Transform art, System.Random rng, Report rep)
        {
            var gal = Place(GalleryModel, art, Vector3.zero, 0, rep);
            if (gal == null) return;
            foreach (var mf in gal.GetComponentsInChildren<MeshFilter>())
            {
                if (!mf.name.Contains("_LOD0")) continue;
                var mc = mf.gameObject.AddComponent<MeshCollider>();
                mc.sharedMesh = mf.sharedMesh;
            }
            foreach (var t in gal.GetComponentsInChildren<Transform>()) t.gameObject.layer = ProjectLayers.Environment;
            GameObjectUtility.SetStaticEditorFlags(gal, (StaticEditorFlags)~0);

            var parent = new GameObject("Gallery_Stalls").transform;
            parent.SetParent(art, false);
            const float r = 34.0f, step = 2.75f;
            int n = Mathf.FloorToInt(2f * Mathf.PI * r / step);
            int placed = 0, last = -1;
            for (int i = 0; i < n; i++)
            {
                float a = (i + 0.5f) * 360f / n;
                bool stair = false;
                foreach (var s in GalleryStairs)
                {
                    float d = Mathf.Repeat(a - s + 3f, 360f);
                    if (d <= GalleryStairSpan + 6f) stair = true;   // марш и площадка наверху свободны
                }
                if (stair || (i % 7 == 3)) continue;              // изредка — пустое место (проход к стене)
                var pos = new Vector3(Mathf.Sin(a * Mathf.Deg2Rad), 0, Mathf.Cos(a * Mathf.Deg2Rad)) * r + Vector3.up * GalleryY;
                int ki;
                do ki = rng.Next(GalleryKinds.Length); while (ki == last);
                last = ki;
                var go = Place($"{Stalls}/SM_GalleryCounter_{GalleryKinds[ki]}_W22.fbx", parent, pos, a + 180f, rep);
                if (go == null) go = Place(GalleryCounterModel, parent, pos, a + 180f, rep);
                if (go == null) continue;
                AddFrontCollider(go, 2.2f);
                rep.Stalls++;
                placed++;
            }
            Debug.Log($"[Gallery] галерея второго этажа: лавок {placed}");
        }

        /// <summary>Пол зала и павильон в центре (SM_ChorsuHall): визуал без коллайдера, кроме 8 колонн павильона.</summary>
        static void DressHall(Transform art, Report rep)
        {
            var hall = Place(HallModel, art, Vector3.zero, 0, rep);
            if (hall == null) return;
            GameObjectUtility.SetStaticEditorFlags(hall, (StaticEditorFlags)~0);
            DressServiceGatesAndTurrets(art, rep);
            DressBasement(art, rep);
            var cols = new GameObject("Hall_PavilionColliders").transform;
            cols.SetParent(art, false);
            var core = new GameObject("CentralColumn");   // 22.12: центральная колонна (по фото Чорсу), модель в generate_hall.build_central_column
            core.transform.SetParent(cols, false);
            core.transform.localPosition = new Vector3(0, 3f, 0);
            core.layer = ProjectLayers.Environment;
            var cc = core.AddComponent<CapsuleCollider>(); cc.radius = 1.0f; cc.height = 6.5f;
            for (int i = 0; i < 8; i++)
            {
                float a = (22.5f + 45f * i) * Mathf.Deg2Rad;
                var go = new GameObject($"Pillar_{i}");
                go.transform.SetParent(cols, false);
                go.transform.localPosition = new Vector3(Mathf.Sin(a), 0.5f, Mathf.Cos(a)) * 6.6f + Vector3.up * 1.5f;
                go.layer = ProjectLayers.Environment;
                var c = go.AddComponent<CapsuleCollider>(); c.radius = 0.3f; c.height = 3.5f;
            }
        }

        const string BasementModel = "Assets/_Project/Art/Models/Environment/SM_ChorsuBasement.fbx";

        /// <summary>Подвал (20.12): меш на нулевой отметке, коллайдер по самому мешу, бордюры вокруг двух спусков (пол зала в проёме вырезан,
        /// земля — тоже: см. ChorsuGreyboxBuilder.CutStairHoles) и тёплые лампы в кольцевом коридоре.</summary>
        static void DressBasement(Transform art, Report rep)
        {
            var b = Place(BasementModel, art, Vector3.zero, 0, rep);
            if (b == null) return;
            GameObjectUtility.SetStaticEditorFlags(b, (StaticEditorFlags)~0);
            foreach (var mf in b.GetComponentsInChildren<MeshFilter>())
            {
                if (mf.name.Contains("LOD1") || mf.name.Contains("LOD2")) continue;
                mf.gameObject.layer = ProjectLayers.Environment;
                var mc = mf.gameObject.GetComponent<MeshCollider>();
                if (mc == null) mc = mf.gameObject.AddComponent<MeshCollider>();
                mc.sharedMesh = mf.sharedMesh;
            }
            var kerbs = new GameObject("Stair_Kerbs").transform;
            kerbs.SetParent(art, false);
            foreach (float sgn in new[] { 1f, -1f })
                foreach (float sx in new[] { -1f, 1f })
                {
                    var k = new GameObject("Kerb");
                    k.transform.SetParent(kerbs, false);
                    k.layer = ProjectLayers.Environment;
                    float zc = sgn * (ChorsuGreyboxBuilder.StairZ0 + ChorsuGreyboxBuilder.StairZ1) / 2f;
                    k.transform.localPosition = new Vector3(sx * (ChorsuGreyboxBuilder.StairHalfWidth + 0.12f), 0.5f, zc);
                    k.AddComponent<BoxCollider>().size = new Vector3(0.24f, 1.0f, ChorsuGreyboxBuilder.StairZ1 - ChorsuGreyboxBuilder.StairZ0 + 0.2f);
                }
            var lights = new GameObject("Basement_Lights").transform;
            lights.SetParent(art, false);
            for (int i = 0; i < 12; i++)
            {
                float a = (15f + 30f * i) * Mathf.Deg2Rad;
                var go = new GameObject($"BasementLamp_{i:00}");
                go.transform.SetParent(lights, false);
                go.transform.localPosition = new Vector3(Mathf.Sin(a), 0, Mathf.Cos(a)) * 17f + Vector3.up * -1.2f;
                var l = go.AddComponent<Light>();
                l.type = LightType.Point; l.range = 9f; l.intensity = 2.2f; l.shadows = LightShadows.None;
                l.color = new Color(1f, 0.72f, 0.42f);
            }
            foreach (float z in new[] { 11f, -11f })                                   // свет на лестницах
            {
                var go = new GameObject("StairLamp");
                go.transform.SetParent(lights, false);
                go.transform.localPosition = new Vector3(0, -0.6f, z);
                var l = go.AddComponent<Light>();
                l.type = LightType.Point; l.range = 8f; l.intensity = 2.0f; l.shadows = LightShadows.None;
                l.color = new Color(1f, 0.78f, 0.5f);
            }
        }

        /// <summary>4 служебные «подвальные» ворота под галереей (решётка, коридор за ней) и 7 малых куполов-башенок на барабане.
        /// Ворота — сплошной объём (коробка-коллайдер), спуска вниз нет: земля цельная. Башенки без коллайдера (выше 7 м).</summary>
        static void DressServiceGatesAndTurrets(Transform art, Report rep)
        {
            foreach (float a in new[] { 22.5f, 112.5f, 202.5f, 292.5f })
            {
                float r = a * Mathf.Deg2Rad;
                var pos = new Vector3(Mathf.Sin(r), 0, Mathf.Cos(r)) * 33.3f;
                var go = Place(ServiceGateModel, art, pos, a + 180f, rep);
                if (go == null) continue;
                GameObjectUtility.SetStaticEditorFlags(go, (StaticEditorFlags)~0);
                var box = new GameObject("Gate_Collider");
                box.transform.SetParent(go.transform, false);
                box.transform.localPosition = new Vector3(0, 1.75f, -1.0f);
                box.layer = ProjectLayers.Environment;
                box.AddComponent<BoxCollider>().size = new Vector3(4.4f, 3.5f, 2.0f);
            }
            foreach (float a in new[] { 22.5f, 67.5f, 112.5f, 157.5f, 202.5f, 247.5f, 337.5f })
            {
                float r = a * Mathf.Deg2Rad;
                var pos = new Vector3(Mathf.Sin(r), 0, Mathf.Cos(r)) * (36.6f + 2.4f);
                var go = Place(TurretModel, art, pos, a, rep);
                if (go != null) GameObjectUtility.SetStaticEditorFlags(go, (StaticEditorFlags)~0);
            }
        }

        /// <summary>Кольца под куполом: прилавок 3.0 м на месте каждого Counter, лицом к центру.</summary>
        static void DressDomeRings(GameObject root, Transform parent, System.Random rng, Report rep)
        {
            var dome = root.transform.Find("Dome_Chorsu");
            if (dome == null) return;
            foreach (Transform t in dome)
            {
                int us = t.name.IndexOf("_Counter_", System.StringComparison.Ordinal);
                if (us < 0) continue;
                string ring = t.name.Substring(0, us);
                if (!RingTypes.TryGetValue(ring, out var types)) continue;
                var fwd = t.rotation * Vector3.forward; fwd.y = 0; fwd.Normalize();
                float baseY = t.position.y - t.localScale.y / 2;
                var front = new Vector3(t.position.x, baseY, t.position.z) - fwd * (t.localScale.z / 2);
                // 2026-12-18: «голые» торговые столы зала (плитка, мрамор, крюки); оснащение рядов — позже
                var kinds = HallCounterTypes[ring];
                string kind = kinds[rng.Next(kinds.Length)];
                string model = $"{Stalls}/SM_HallCounter_{kind}_W30.fbx";
                // неровный ряд: сдвиг по радиусу ±0.12 м и поворот ±3° (столы «стоят как поставили», не по линейке)
                front += fwd * ((float)(rng.NextDouble() - 0.5) * 0.24f);
                float yaw = t.eulerAngles.y + 180f + (float)(rng.NextDouble() - 0.5) * 6f;
                var go = Place(model, parent, front, yaw, rep);
                if (go == null) continue;
                HallSpots.Add((front, yaw, kind));
                AddFrontCollider(go, 3.0f);
                HideOne(t);
                HideOne(dome.Find(t.name.Replace("_Counter_", "_Shelf_")));
                rep.Stalls++;
            }
        }

        /// <summary>Открытые ряды: на каждом столе greybox (13.2 м) шесть прилавков по 2.2 м, лицом в проход.</summary>
        static void DressRows(GameObject root, Transform parent, System.Random rng, Report rep)
        {
            foreach (var (group, types) in RowTypes)
            {
                var g = root.transform.Find(group);
                if (g == null) continue;
                foreach (Transform t in g)
                {
                    if (t.name.StartsWith("Post_") || t.name.StartsWith("Awning_")) { HideOne(t); continue; }
                    if (!t.name.StartsWith("Table_")) continue;
                    bool north = t.name.EndsWith("_N");
                    float yaw = north ? 0f : 180f;
                    var outward = north ? Vector3.forward : Vector3.back;
                    float baseY = t.position.y - t.localScale.y / 2;
                    var frontC = new Vector3(t.position.x, baseY, t.position.z) + outward * (t.localScale.z / 2);
                    int n = Mathf.RoundToInt(t.localScale.x / 2.2f);
                    for (int k = 0; k < n; k++)
                    {
                        var pos = frontC + Vector3.right * (-t.localScale.x / 2 + 1.1f + k * 2.2f);
                        var type = types[rng.Next(types.Length)];
                        var go = Place($"{Stalls}/SM_Stall_{type}_W22.fbx", parent, pos, yaw, rep);
                        if (go == null) continue;
                        AddFrontCollider(go, 2.2f);
                        rep.Stalls++;
                    }
                    HideOne(t);
                }
            }
        }

        /// <summary>Нижняя выкладка и передние стойки стоят перед столом — им нужен свой коллайдер (иначе ходим сквозь).</summary>
        static void AddFrontCollider(GameObject stall, float width)
        {
            var box = stall.AddComponent<BoxCollider>();
            box.center = new Vector3(0, 0.45f, 0.4f);
            box.size = new Vector3(width + 0.1f, 0.9f, 0.8f);
        }

        static void HideOne(Transform t)
        {
            if (t != null && t.TryGetComponent<MeshRenderer>(out var r)) r.enabled = false;
        }

        // ================================================================= деревья
        static void DressLandmark(GameObject root, Transform art, string group, string model, Vector3 pos, Report rep)
        {
            var go = Place($"Assets/_Project/Art/Models/Environment/Landmarks/SM_{model}.fbx", art, pos, 0f, rep);
            if (!go) return;
            var g = root.transform.Find(group);
            if (g) foreach (var r in g.GetComponentsInChildren<MeshRenderer>(true)) r.enabled = false;
        }

        /// <summary>
        /// Места деревьев: кольцо вокруг площади купола (r=50, кроме секторов ±25° у входов) и аллея у метро (z=118).
        /// Проверено на свободу от зон greybox; пути NavMesh проверяет ChorsuArtCheck.
        /// </summary>
        public static IEnumerable<(Vector3 pos, string kind)> TreeSpots()
        {
            for (int a = 0; a < 360; a += 15)
            {
                float d = Mathf.Abs(Mathf.DeltaAngle(a, Mathf.Round(a / 90f) * 90f));
                if (d < 25f) continue;
                var dir = Quaternion.Euler(0, a, 0) * Vector3.forward;
                yield return (dir * 50f, "chinar");
            }
            foreach (float x in new[] { -60f, -48f, -36f, -24f, -12f, 0f })
                yield return (new Vector3(x, 0, 118f), "poplar");
            foreach (float x in new[] { 45f, 57f, 69f })
                yield return (new Vector3(x, 0, 118f), "poplar");
        }

        static bool PlaceTree(string kind, Vector3 pos, float yaw, Transform parent, Report rep)
        {
            var go = Place($"{Trees}/SM_Tree_{kind}.fbx", parent, pos, yaw, rep);
            if (go == null) return false;
            var col = go.AddComponent<CapsuleCollider>();
            col.radius = kind == "poplar" ? 0.3f : 0.4f;
            col.height = 2.6f;
            col.center = new Vector3(0, 1.3f, 0);
            go.layer = ProjectLayers.Environment;
            return true;
        }

        // ================================================================= утилиты
        internal static GameObject Place(string path, Transform parent, Vector3 pos, float yaw, Report rep)
        {
            var src = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (src == null)
            {
                if (!rep.Missing.Contains(path)) rep.Missing.Add(path);
                Debug.LogError($"[ChorsuArtDresser] нет модели {path} — запустите BlenderScripts/export_assets.py");
                return null;
            }
            var go = (GameObject)PrefabUtility.InstantiatePrefab(src, parent);
            go.transform.SetPositionAndRotation(pos, Quaternion.Euler(0, yaw, 0));
            rep.Placed++;
            return go;
        }

        static bool PlaceQuiet(string path, Transform parent, Vector3 pos, float yaw, Report rep) =>
            Place(path, parent, pos, yaw, rep) != null;

        static int HideRenderers(GameObject root, string group, System.Func<string, bool> match)
        {
            var g = root.transform.Find(group);
            if (g == null) return 0;
            int n = 0;
            foreach (var r in g.GetComponentsInChildren<MeshRenderer>(true))
                if (match(r.name)) { r.enabled = false; n++; }
            return n;
        }

        static void Recolor(GameObject root, string path, string key)
        {
            var t = root.transform.Find(path);
            if (t != null && t.TryGetComponent<MeshRenderer>(out var r)) r.sharedMaterial = PaletteMat(key);
        }

        static Material PaletteMat(string key)
        {
            var m = AssetDatabase.LoadAssetAtPath<Material>(PaletteMaterials.PathFor(key));
            if (m == null) Debug.LogError($"[ChorsuArtDresser] нет материала палитры {key}");
            return m;
        }

        static void SetStatic(GameObject root)
        {
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
            {
                t.gameObject.layer = ProjectLayers.Environment;
                bool swings = t.name.StartsWith("SM_Garland_Bulbs") || t.name.StartsWith("SM_StallLamp_Lantern");    // качаются на ветру (WindField)
                GameObjectUtility.SetStaticEditorFlags(t.gameObject,
                    swings ? StaticEditorFlags.OccludeeStatic : StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccludeeStatic);
            }
        }
    }
}
