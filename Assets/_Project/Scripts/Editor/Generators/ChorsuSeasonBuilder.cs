using System.Collections.Generic;
using System.Linq;
using Posht.Core;
using Posht.Gameplay.NPC;
using Posht.Graphics;
using UnityEngine;

namespace Posht.EditorTools.Generators
{
    /// <summary>
    /// Корень «[Seasons]» (2026-12-25): предметы времён года — «Spring», «Summer», «Autumn», «Winter». Дети выключены, нужную группу
    /// включает <see cref="Seasons"/>. Все четыре сезона делят одни и те же свободные места (карту печатает FreeSpaceMap), главная витрина —
    /// площадь перед северным порталом (<see cref="SquarePos"/>; те же числа в App/HallShots.SeasonSpot). Модели — generate_season.py.
    /// </summary>
    public static partial class ChorsuAmbientLifeBuilder
    {
        public static readonly Vector3 SquarePos = new(14f, 0f, 75f);
        static readonly List<string> _seasonBusy = new();

        /// <summary>Предмет на свободном месте; half — половина следа для проверки, body — твёрдая часть (ноль — пройти можно).</summary>
        static Transform Put(Transform group, string model, float x, float z, float yaw, Vector2 half, Vector3 body, float scale = 1f, Vector3 bodyAt = default)
        {
            var at = new Vector3(x, 0, z);
            var hits = Physics.OverlapBox(at + Vector3.up * 1.3f, new Vector3(half.x, 1f, half.y), Quaternion.Euler(0, yaw, 0), ~0, QueryTriggerInteraction.Ignore)
                .Where(h => !h.transform.IsChildOf(group.parent)).Select(h => h.name).Distinct().ToArray();
            if (hits.Length > 0) { _seasonBusy.Add($"{group.name}/{model}@({x:0},{z:0}): {string.Join(",", hits.Take(3))}"); return null; }
            var t = Spot(group, model, at, yaw);
            var go = Prop("Season_" + model, t, Vector3.zero, 0, false);
            if (!go) return null;
            go.transform.localScale = Vector3.one * scale;
            if (body != Vector3.zero)
            {
                Box(t, model, bodyAt + Vector3.up * body.y / 2f, body);
                var c = Spot(t, "Carve", new Vector3(bodyAt.x, 0, bodyAt.z));
                Carve(c, body + new Vector3(0.2f, 0, 0.2f));
            }
            return t;
        }

        /// <summary>
        /// Подвинуть уже стоящие предметы сезонов на места из этого файла, не пересобирая сцену: на их пар и огни ссылается Atmosphere.
        /// Место занято чужим — предмет остаётся, в логе ошибка.
        /// </summary>
        public static void NudgeSeasonsBatch()
        {
            var scene = UnityEditor.SceneManagement.EditorSceneManager.OpenScene(ChorsuSceneGenerator.ChorsuScenePath, UnityEditor.SceneManagement.OpenSceneMode.Single);
            var root = GameObject.Find("[Seasons]").transform;
            var moves = new (string group, string model, Vector2 from, Vector2 to, Vector2 half)[]
            {
                ("Autumn", "MelonHeap", new(20f, 74.6f), new(16f, 74.9f), new(2.9f, 1.8f)), ("Winter", "Archa", new(14f, 75f), new(8.6f, 75f), new(2.7f, 2.7f)),
                ("Winter", "Snowman", new(7.4f, 77.4f), new(4.2f, 77.6f), new(0.9f, 0.9f)), ("Winter", "WinterPlov", new(22.4f, 75.2f), new(15.6f, 75.2f), new(2.9f, 1.5f)),
                ("Summer", "WatermelonHeap", new(24.4f, 79f), new(25.8f, 78.6f), new(2.9f, 1.8f)),
            };
            int done = 0;
            foreach (var m in moves)
            {
                var t = root.Find(m.group).Cast<Transform>().FirstOrDefault(c => c.name == m.model && Vector2.Distance(new Vector2(c.position.x, c.position.z), m.from) < 0.3f);
                if (!t && root.Find(m.group).Cast<Transform>().Any(c => c.name == m.model && Vector2.Distance(new Vector2(c.position.x, c.position.z), m.to) < 0.1f)) continue;   // уже там
                var busy = Physics.OverlapBox(new Vector3(m.to.x, 1.3f, m.to.y), new Vector3(m.half.x, 1f, m.half.y), Quaternion.identity, ~0, QueryTriggerInteraction.Ignore)
                    .Where(h => !h.transform.IsChildOf(root)).Select(h => h.name).Distinct().ToArray();
                if (!t || busy.Length > 0) { Debug.LogError($"[Seasons] {m.model}: {(t ? "место занято: " + string.Join(",", busy) : "не найден")}"); continue; }
                t.position = new Vector3(m.to.x, t.position.y, m.to.y); done++;
            }
            Debug.Log($"[Seasons] подвинуто {done} из {moves.Length}");
            if (done > 0) UnityEditor.SceneManagement.EditorSceneManager.SaveScene(scene);
        }

        static void SeasonTree(Transform g, string model, float x, float z, float scale)
        {
            if (Physics.OverlapBox(new Vector3(x, 1.3f, z), new Vector3(0.7f, 1f, 0.7f), Quaternion.identity, ~0, QueryTriggerInteraction.Ignore)
                .Any(h => !h.transform.IsChildOf(g.parent) || h.transform.IsChildOf(g))) { _seasonBusy.Add($"{model}@({x:0},{z:0})"); return; }
            var go = Prop(model, g, new Vector3(x, 0, z), x * 37f, false);
            if (!go) return;
            go.transform.localScale = Vector3.one * scale;
            Box(g, "Trunk", new Vector3(x, 1.2f, z), new Vector3(0.6f, 2.4f, 0.6f));
        }

        internal static void BuildSeasons()
        {
            _feastRep = new ChorsuArtDresser.Report();
            _seasonBusy.Clear();
            Physics.SyncTransforms();
            var old = GameObject.Find("[Seasons]");
            if (old) Object.DestroyImmediate(old);
            var root = new GameObject("[Seasons]").transform;
            Transform sp = Child(root, "Spring"), su = Child(root, "Summer"), au = Child(root, "Autumn"), wi = Child(root, "Winter");
            Vector2 heap = new(2.9f, 1.8f), small = new(1.5f, 1.2f);
            Vector3 heapBody = new(4.2f, 1.2f, 2.8f), waterBody = new(3.7f, 1.2f, 2.7f);

            // ------------------------------------------------ осень: горы дынь на площади, у рядов и на бахче
            void Melons(float x, float z, float yaw, string seller = null, string buyer = null)
            {
                var t = Put(au, "MelonHeap", x, z, yaw, heap, heapBody);
                if (!t) return;
                if (seller != null) Scene(t, "Trade", MarketScene.Kind.Bargain, (seller, new Vector3(2.95f, 0, -0.1f), 0), (buyer, new Vector3(2.7f, 0, 2.3f), 185));
            }
            void Tarvuz(Transform g, float x, float z, float yaw, string seller = null, string buyer = null)
            {
                var t = Put(g, "WatermelonHeap", x, z, yaw, heap, waterBody);
                if (t && seller != null) Scene(t, "Trade", MarketScene.Kind.Bargain, (seller, new Vector3(-2.75f, 0, -0.2f), 0), (buyer, new Vector3(-2.5f, 0, 2.3f), 175));
            }
            Melons(16f, 74.9f, 0, "ElderWhite", "Tourist");      // не ближе: дорога от старта к куполу проходит через x 20.6, камера упиралась в кучу
            Tarvuz(au, 9f, 74.6f, 0, "Vendor2", "BuyerF");
            Put(au, "PumpkinHeap", 2.6f, 75.4f, 8, new(1.9f, 1.4f), new(3f, 1f, 2.1f));
            Put(au, "AutumnCrates", 24.8f, 79.4f, -28, small, new(1.9f, 0.9f, 1.4f), 1f, new(0, 0, -0.4f));
            Put(au, "Hay", 14.4f, 72.2f, 0, new(1.4f, 0.9f), new(2.5f, 0.9f, 1.1f));
            Put(au, "LeafPile", 14.2f, 79.6f, 30, new(1.2f, 1f), Vector3.zero);
            Melons(36f, 93f, 0); Put(au, "PumpkinHeap", 30f, 95.2f, 0, new(1.9f, 1.4f), new(3f, 1f, 2.1f));
            Melons(72f, 18f, 0, "Uncle", "Student"); Tarvuz(au, 80f, 18f, 0); Tarvuz(au, 96f, 18f, 0, "Aka", "YoungWoman"); Melons(103.5f, 18f, 0);
            Melons(-94f, 54f, 90); Tarvuz(au, -87f, 54f, -90); Melons(-94f, 48.5f, 90); Tarvuz(au, -87f, 48.5f, -90);
            Put(au, "Hay", -111f, 39f, 20, new(1.4f, 0.9f), new(2.5f, 0.9f, 1.1f)); Put(au, "PumpkinHeap", -106f, 38f, 90, new(1.9f, 1.4f), new(3f, 1f, 2.1f));
            Put(au, "AutumnCrates", 78f, 81f, 180, small, new(1.9f, 0.9f, 1.4f), 1f, new(0, 0, -0.4f));
            foreach (var (x, z) in new[] { (-38f, 55.5f), (-58f, 13f), (-60f, -8f), (114f, 18f), (114f, -27f), (-21f, -85.5f), (-42f, -67.5f), (48f, -78f), (43.5f, 109f), (0f, 107f), (72f, -91.5f), (-103f, 97f), (69f, -27f) })
                Put(au, "LeafPile", x, z, x * 31f, new(1.2f, 1f), Vector3.zero, 0.85f + Mathf.Abs(x * 0.37f % 1f) * 0.4f);

            // ------------------------------------------------ зима: арча, снеговики, плов на морозе, сугробы, сосульки
            var archa = Put(wi, "Archa", 8.6f, 75f, 0, new(2.7f, 2.7f), new(3.6f, 3f, 3.6f), 1.5f);
            if (archa)
            {
                var l = Spot(archa, "Light", new Vector3(0, 2.6f, 2.6f)).gameObject.AddComponent<Light>();
                l.type = LightType.Point; l.color = new Color(1f, 0.72f, 0.42f); l.intensity = 5f; l.range = 9f; l.shadows = LightShadows.None;
                Scene(archa, "Kids", MarketScene.Kind.Chat, ("Girl", new Vector3(1.5f, 0, 3.7f), 200), ("Boy2", new Vector3(0.4f, 0, 4.1f), 170), ("Kelin", new Vector3(2.4f, 0, 4.4f), 215));
            }
            var man = Put(wi, "Snowman", 4.2f, 77.6f, 20, new(0.9f, 0.9f), new(1.1f, 1.8f, 1.1f));
            if (man) Scene(man, "Kid", MarketScene.Kind.Chat, ("Boy", new Vector3(0.5f, 0, 1.9f), 195));
            var osh = Put(wi, "WinterPlov", 15.6f, 75.2f, 0, new(2.9f, 1.5f), new(3.4f, 1.2f, 2.4f), 1f, new(0.9f, 0, 0));
            if (osh)
            {
                Scene(osh, "Trade", MarketScene.Kind.Bargain, ("Restaurateur", new Vector3(0.9f, 0, -1.5f), 5), ("Worker", new Vector3(1.6f, 0, 2.1f), 185), ("Uncle", new Vector3(2.6f, 0, 2.2f), 205));
                var e = Spot(osh, "Steam", new Vector3(0, 1.05f, 0)).gameObject.AddComponent<AtmosEmitter>();
                e.kind = AtmosEmitter.Kind.Steam; e.width = 1.7f;
            }
            Put(wi, "Snowman", -41f, -66f, -30, new(0.9f, 0.9f), new(1.1f, 1.8f, 1.1f)); Put(wi, "Snowman", 78f, 80.5f, 180, new(0.9f, 0.9f), new(1.1f, 1.8f, 1.1f));
            foreach (var (x, z) in new[] { (2.4f, 73f), (25f, 80f), (36f, 93f), (43.5f, 110f), (-38f, 55.5f), (-60f, 13f), (-60f, -8f), (114f, 18f), (114f, -27f), (-21f, -85.5f), (48f, -78f), (-94f, 54f), (-87f, 48f), (72f, -91.5f), (-99f, -39f),
                         (72f, 18f), (99f, 18f), (0f, -58f), (-103f, 97f), (69f, -27.4f), (0f, 108f), (-8f, 110f), (111f, 115f) })
                Put(wi, "SnowPile", x, z, x * 53f, new(1.7f, 1f), new(2.6f, 0.6f, 1.2f), 0.75f + Mathf.Abs(x * 0.61f % 1f) * 0.45f);
            int ice = Icicles(wi);

            // ------------------------------------------------ лето: квас, мороженое, зонты, арбузы
            var kvas = Put(su, "Kvass", 17.2f, 74.6f, 118, new(1.4f, 2.2f), new(1.3f, 1.8f, 3.2f), 1f, new(0, 0, 0.2f));
            if (kvas) Scene(kvas, "Trade", MarketScene.Kind.Bargain, ("Granny2", new Vector3(0.75f, 0, -1.9f), 205), ("Worker", new Vector3(-0.5f, 0, -3f), 20), ("Youth", new Vector3(0.4f, 0, -3.5f), 5));
            var iceCream = Put(su, "IceCream", 11f, 75f, 0, new(1.3f, 1.2f), new(1.4f, 1.4f, 1f));
            if (iceCream) Scene(iceCream, "Trade", MarketScene.Kind.Bargain, ("Opa", new Vector3(0.1f, 0, -1.05f), 0), ("Girl", new Vector3(-0.1f, 0, 1.5f), 180), ("Boy", new Vector3(0.6f, 0, 1.7f), 195), ("YoungWoman", new Vector3(1.4f, 0, 1.9f), 215));
            foreach (var (x, z) in new[] { (3f, 73f), (4.4f, 78.2f), (72f, 18f), (103f, 18f), (36f, 93.4f), (78f, 81f), (-60f, 13f), (43.5f, 108f), (69f, -27.4f) })
                Put(su, "SummerTable", x, z, x * 17f, new(1.6f, 1.6f), new(1.2f, 0.8f, 1.2f));
            Tarvuz(su, 25.8f, 78.6f, -20); Tarvuz(su, 80f, 18f, 0, "Aka", "BuyerM"); Tarvuz(su, -87f, 54f, -90); Tarvuz(su, -87f, 48.5f, -90);
            var ice2 = Put(su, "IceCream", 95f, 18f, 0, new(1.3f, 1.2f), new(1.4f, 1.4f, 1f));
            if (ice2) Scene(ice2, "Trade", MarketScene.Kind.Bargain, ("Vendor2", new Vector3(0.1f, 0, -1.05f), 0), ("Boy2", new Vector3(0.2f, 0, 1.6f), 185));
            Put(su, "Kvass", 114f, -27f, 30, new(1.4f, 2.2f), new(1.3f, 1.8f, 3.2f), 1f, new(0, 0, 0.2f));

            // ------------------------------------------------ весна: тюльпаны и урюк
            var lola = Put(sp, "TulipCart", 17.3f, 75f, 0, new(1.7f, 0.9f), new(2f, 1.2f, 1.1f));
            if (lola) Scene(lola, "Trade", MarketScene.Kind.Bargain, ("Kelin", new Vector3(0.2f, 0, -1f), 0), ("Businessman", new Vector3(0f, 0, 1.6f), 180), ("Granny", new Vector3(-1f, 0, 1.8f), 160));
            Put(sp, "TulipCart", 96f, 18f, 0, new(1.7f, 0.9f), new(2f, 1.2f, 1.1f)); Put(sp, "TulipCart", 36f, 93.4f, 0, new(1.7f, 0.9f), new(2f, 1.2f, 1.1f));
            foreach (var (x, z, s) in new[] { (9f, 74f, 1.15f), (2.6f, 77f, 1f), (25f, 79.4f, 1.1f), (3f, 71.4f, 0.9f), (-60f, 13f, 1.1f), (-60f, 3f, 1f), (-60f, -9f, 1.15f), (-38f, 56f, 1.1f), (114f, 18f, 1.1f), (114f, -27f, 1f), (43.5f, 110f, 1f),
                         (78f, 81f, 1.1f), (-21f, -86f, 1.1f), (-42f, -67.5f, 1.2f), (-36f, -69f, 1f), (48f, -78f, 1f), (72f, -91.5f, 1.2f), (0f, 108.5f, 1.1f), (6f, 109f, 0.95f), (-103f, 97f, 1.1f) })
                SeasonTree(sp, "Flora_Apricot", x, z, s);
            foreach (var (x, z) in new[] { (9f, 76.4f), (7.4f, 73.4f), (4f, 77.8f), (24f, 78f), (-59f, 11.4f), (-59f, 1.6f), (-37f, 54.4f), (113f, 16.6f), (77f, 79.8f), (-41f, -66f), (1.4f, 107.2f) })
                Prop("Flora_Tulips", sp, new Vector3(x, 0, z), x * 11f, false);

            foreach (var t in root.GetComponentsInChildren<Transform>(true))
                if (!t.GetComponentInParent<Animator>(true)) t.gameObject.layer = ProjectLayers.Environment;
            foreach (Transform g in root) g.gameObject.SetActive(false);
            Physics.SyncTransforms();
            Debug.Log($"[Seasons] моделей {_feastRep.Placed}, не найдено {_feastRep.Missing.Count}, сосулек {ice}, занятые места {_seasonBusy.Count}: {string.Join("; ", _seasonBusy)}");
        }

        /// <summary>Сосульки под передними карнизами: луч снизу вверх у самого края крыши находит его низ.</summary>
        static int Icicles(Transform winter)
        {
            var g = Child(winter, "Icicles");
            string[] eaves = { "SM_Food_Plov", "SM_Food_Shashlik", "SM_Food_Somsa", "SM_Food_Lagmon", "SM_Bakery", "SM_Craft_Smith", "SM_Craft_Potter", "SM_Craft_Carver", "SM_Craft_Beshik" };
            int n = 0;
            foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsSortMode.None).Where(t => eaves.Contains(t.name)).OrderBy(t => t.position.x).ThenBy(t => t.position.z).ToArray())
            {
                var mf = t.GetComponentsInChildren<MeshFilter>().FirstOrDefault(m => m.name.EndsWith("LOD0"));
                if (!mf) continue;
                var probe = new GameObject("Probe"); probe.transform.SetPositionAndRotation(mf.transform.position, mf.transform.rotation); probe.transform.localScale = mf.transform.lossyScale;
                var col = probe.AddComponent<MeshCollider>(); col.sharedMesh = mf.sharedMesh;
                Physics.SyncTransforms();
                var b = mf.sharedMesh.bounds;
                // границы меша — в осях модели t
                Vector3 min = Vector3.positiveInfinity, max = Vector3.negativeInfinity;
                for (int k = 0; k < 8; k++)
                {
                    var c = t.InverseTransformPoint(mf.transform.TransformPoint(b.center + Vector3.Scale(b.extents, new Vector3((k & 1) * 2 - 1, (k & 2) - 1, (k & 4) / 2 - 1))));
                    min = Vector3.Min(min, c); max = Vector3.Max(max, c);
                }
                for (float x = min.x + 1.1f; x <= max.x - 1f; x += 2f)
                    for (float z = max.z - 0.05f; z > max.z - 1.6f; z -= 0.08f)
                    {
                        var from = t.TransformPoint(new Vector3(x, 1.9f, z));
                        if (!col.Raycast(new Ray(from, Vector3.up), out var hit, 3f)) continue;
                        var i = ChorsuArtDresser.Place($"{PropsDir}/SM_Season_Icicles.fbx", g, hit.point, t.eulerAngles.y + (n % 2) * 180f, _feastRep);
                        if (i) n++;
                        break;
                    }
                Object.DestroyImmediate(probe);
            }
            return n;
        }
    }
}
