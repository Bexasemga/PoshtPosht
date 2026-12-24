using System.Collections.Generic;
using System.Linq;
using Posht.App;
using Posht.Core;
using Posht.Gameplay.NPC;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Posht.EditorTools.Generators
{
    /// <summary>
    /// Парк «Анхор» у второй станции метро (2026-12-24), корень «[Park]»: площадь с фонтаном, канал с горбатым мостом, ротонда, чайхана с тапчанами,
    /// колесо обозрения, дома вокруг. Дорожки, бордюры и ограда — одна модель SM_Park_Ground; её план повторён здесь в <see cref="Rects"/> и
    /// <see cref="Rings"/> (газон, деревья) — менять вместе с generate_park.py. Трава и вода — ChorsuAtmosphereDresser.Park. Оживляет App/ParkLife.
    /// </summary>
    public static partial class ChorsuAmbientLifeBuilder
    {
        public const float CanalZ = -10f, CanalHalf = 4.6f, ParkX = 55.5f, ParkS = -56f, ParkN = 45f;
        static readonly (float x0, float x1, float z0, float z1)[] Rects =
        {
            (-7, 7, 24, 33.4f), (-2.6f, 2.6f, 22, 25), (-2.6f, 2.6f, -2.2f, 7), (-52, 52, -5.4f, -2f), (-52, 52, -18f, -14.6f), (-2.6f, 2.6f, -29, -17.8f),
            (8, 22, -37.7f, -34.3f), (-20, -7, -37.7f, -34.3f), (9, 40, 12.4f, 15.6f), (-40, -9, 12.4f, 15.6f), (18.5f, 38, -44, -28),
        };
        static readonly (float x, float z, float r)[] Rings = { (0, 14, 10f), (0, -36, 8.6f), (-27, -36, 7.6f) };

        /// <summary>Расстояние до мощения, канала и павильона, м: внутри — отрицательное. Координаты — от середины парка.</summary>
        public static float ParkLawn(float x, float z)
        {
            float d = Mathf.Abs(z - CanalZ) - CanalHalf - 0.4f;
            foreach (var (x0, x1, z0, z1) in Rects) d = Mathf.Min(d, Mathf.Max(Mathf.Max(x0 - x, x - x1), Mathf.Max(z0 - z, z - z1)));
            foreach (var (cx, cz, r) in Rings) d = Mathf.Min(d, new Vector2(x - cx, z - cz).magnitude - r);
            d = Mathf.Min(d, Mathf.Max(Mathf.Abs(x) - 4.6f, Mathf.Max(33f - z, z - 44f)));
            return d - 0.15f;
        }

        static void BuildPark()
        {
            if (GameObject.Find("[Park]") is { } old) Object.DestroyImmediate(old);
            var root = new GameObject("[Park]").transform;
            root.position = ParkLife.Origin;
            int before = _feastRep.Missing.Count;
            var decor = Child(root, "Decor");
            ParkGround(decor);
            Physics.SyncTransforms();

            // --- вход в метро
            Prop2($"{ChorsuArtDresser.MetroModel}", decor, new Vector3(0, 0, 38), 0);
            Prop2($"{PropsDir}/SM_Metro_SignB.fbx", decor, new Vector3(0, 0, 38), 0);
            Box(decor, "PavBack", new Vector3(0, 2f, 42.6f), new Vector3(8, 4, 0.4f));
            foreach (float s in new[] { -3.8f, 3.8f }) Box(decor, "PavSide", new Vector3(s, 2f, 38f), new Vector3(0.4f, 4, 9.6f));

            // --- арка, фонтан, мост, ротонда
            Prop("Park_Gate", decor, new Vector3(0, 0, 25.4f), 0, false);
            foreach (float s in new[] { -3.7f, 3.7f }) Box(decor, "Gate", new Vector3(s, 2.4f, 25.4f), new Vector3(1.5f, 4.8f, 1.2f));
            Prop("Fountain_Big", decor, new Vector3(0, 0, 14), 22.5f);
            var bridge = Prop("Park_Bridge", decor, new Vector3(0, 0, CanalZ), 0, false);
            if (bridge)
            {
                bridge.transform.position = root.position + new Vector3(0, 0, CanalZ);
                var mf = bridge.GetComponentsInChildren<MeshFilter>().First(m => m.name.EndsWith("LOD0"));
                var mc = mf.gameObject.AddComponent<MeshCollider>(); mc.sharedMesh = mf.sharedMesh; mf.gameObject.layer = ProjectLayers.Environment;
            }
            var rot = Prop("Park_Rotunda", decor, new Vector3(0, 0, -36), 0, false);
            if (rot)
            {
                for (int k = 0; k < 3; k++) { var c = Child(decor, "Col_Step"); c.localPosition = new Vector3(0, 0.07f + 0.14f * k, -36); Disc(c, 3.3f - 0.3f * k, 0.14f); }
                for (int k = 0; k < 8; k++) { float a = (k + 0.5f) * Mathf.PI / 4f; Box(decor, "RotCol", new Vector3(Mathf.Cos(a) * 2.25f, 1.6f, -36 + Mathf.Sin(a) * 2.25f), new Vector3(0.36f, 2.6f, 0.36f)); }
            }
            // набережные
            for (int i = -13; i <= 12; i++)
            {
                float x = i * 4f + 2f;
                if (Mathf.Abs(x) < 3.9f) continue;
                Quay(decor, x, CanalZ + CanalHalf, 0); Quay(decor, x, CanalZ - CanalHalf, 180);
            }
            foreach (float s in new[] { -1f, 1f }) foreach (float q in new[] { -1f, 1f }) Box(decor, "QuayEnd", new Vector3(s * 29f, 0.6f, CanalZ + q * (CanalHalf + 0.12f)), new Vector3(54f, 1.2f, 0.4f));

            // --- колесо обозрения: ось с юга на север, кабинка смотрит на парк
            var wheel = Spot(root, "Wheel", new Vector3(29f, 0, -36f), -90f);
            Prop("Park_WheelBase", wheel, Vector3.zero, 0, false);
            foreach (float sx in new[] { -2.4f, 2.4f }) foreach (float sz in new[] { -5.2f, 5.2f }) Box(wheel, "Leg", new Vector3(sx, 1.2f, sz), new Vector3(1.1f, 2.4f, 1.1f));
            Box(wheel, "Deck", new Vector3(0, 0.14f, 0), new Vector3(3.9f, 0.28f, 4.6f)); Box(wheel, "Kassa", new Vector3(3.9f, 1.4f, 3.6f), new Vector3(1.6f, 2.8f, 1.5f));
            var rim = Child(wheel, "Rim"); rim.localPosition = new Vector3(0, 15.6f, 0);
            Hung("Park_Wheel", rim);
            var cabins = Child(wheel, "Cabins");
            for (int i = 0; i < 16; i++)
            {
                float a = i * Mathf.PI / 8f; var c = Child(cabins, "Cabin" + i);
                c.localPosition = new Vector3(0, 15.6f + Mathf.Cos(a) * 13f, Mathf.Sin(a) * 13f); Hung("Park_Cabin", c);
            }
            Spot(wheel, "Gate", new Vector3(0.6f, 0.05f, 4.4f), 0f);

            // --- лебеди
            for (int i = 0; i < 3; i++)
            {
                var b = Spot(root, "Boat" + i, new Vector3((i - 1) * 24f, -0.5f, CanalZ), 90f);
                Hung("Park_Swan", b);
                if (i == 1) continue;
                var pair = Child(b, "Riders");
                foreach (var (m, x) in i == 0 ? new[] { ("Youth", -0.26f), ("Kelin", 0.26f) } : new[] { ("Businessman", -0.26f), ("Girl", 0.26f) })
                { var go = SitBench(m, pair, b.TransformPoint(new Vector3(x, 0.02f, -0.36f)), b.eulerAngles.y); if (go) go.transform.localPosition = new Vector3(x, 0.02f, -0.36f); }
                pair.gameObject.AddComponent<MarketScene>().kind = MarketScene.Kind.Bench;
            }

            ParkFurniture(decor);
            ParkTrees(decor);
            ParkPeople(root);
            ParkTown(Child(root, "Town"));
            foreach (var t in decor.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = ProjectLayers.Environment;
            Debug.Log($"[Park] не найдено {_feastRep.Missing.Count - before}, людей {root.GetComponentsInChildren<Animator>(true).Length}, занято: {(_parkBusy.Count == 0 ? "нет" : string.Join("; ", _parkBusy.Take(12)))}");
        }

        static readonly List<string> _parkBusy = new();

        static GameObject Prop2(string path, Transform parent, Vector3 local, float yaw) => ChorsuArtDresser.Place(path, parent, parent.TransformPoint(local), parent.eulerAngles.y + yaw, _feastRep);
        /// <summary>Подвижная модель: ровно в нуле родителя.</summary>
        static void Hung(string model, Transform parent) => ChorsuArtDresser.Place($"{PropsDir}/SM_{model}.fbx", parent, parent.position, parent.eulerAngles.y, _feastRep);
        static void Quay(Transform decor, float x, float z, float yaw) => ChorsuArtDresser.Place($"{PropsDir}/SM_Park_Quay.fbx", decor, decor.TransformPoint(new Vector3(x, 0, z)), yaw, _feastRep);

        static void Disc(Transform t, float r, float h)
        {
            var g = GameObject.CreatePrimitive(PrimitiveType.Cylinder); g.transform.SetParent(t, false); g.transform.localScale = new Vector3(r * 2, h / 2, r * 2);
            Object.DestroyImmediate(g.GetComponent<Collider>()); var m = g.AddComponent<MeshCollider>(); m.convex = true; Object.DestroyImmediate(g.GetComponent<MeshRenderer>());
        }

        static void ParkGround(Transform decor)
        {
            // земля с вырезами под канал и лестницу метро
            var hole = ChorsuMetroBuilder.Hole(new Vector3(0, 0, 38));
            var holes = new[] { new Rect(-62f, CanalZ - CanalHalf, 124f, 2 * CanalHalf), hole };
            var xs = new SortedSet<float>(); var zs = new SortedSet<float>();
            for (int i = -12; i <= 12; i++) { xs.Add(i * 10f); zs.Add(i * 10f); }
            foreach (var h in holes) { xs.Add(h.xMin); xs.Add(h.xMax); zs.Add(h.yMin); zs.Add(h.yMax); }
            var X = xs.ToList(); var Z = zs.ToList(); int w = X.Count;
            var v = new List<Vector3>(); var uv = new List<Vector2>(); var t = new List<int>();
            foreach (float z in Z) foreach (float x in X) { v.Add(new Vector3(x, 0, z)); uv.Add(new Vector2(x / 4f, z / 4f)); }
            for (int j = 0; j + 1 < Z.Count; j++)
                for (int i = 0; i + 1 < w; i++)
                {
                    var mid = new Vector2((X[i] + X[i + 1]) / 2f, (Z[j] + Z[j + 1]) / 2f);
                    if (holes.Any(h => h.Contains(mid))) continue;
                    int a = j * w + i; t.AddRange(new[] { a, a + w, a + 1, a + 1, a + w, a + w + 1 });
                }
            const string path = "Assets/_Project/Art/Generated/M_ParkGround.asset";
            var m = AssetDatabase.LoadAssetAtPath<Mesh>(path); bool isNew = !m; if (isNew) m = new Mesh();
            m.Clear(); m.name = "ParkGround"; m.SetVertices(v); m.SetUVs(0, uv); m.SetTriangles(t, 0); m.RecalculateNormals(); m.RecalculateTangents(); m.RecalculateBounds();
            if (isNew) AssetDatabase.CreateAsset(m, path); else EditorUtility.SetDirty(m);
            var g = new GameObject("ParkLawn", typeof(MeshFilter), typeof(MeshRenderer), typeof(MeshCollider)) { layer = ProjectLayers.Environment };
            g.transform.SetParent(decor, false);
            g.GetComponent<MeshFilter>().sharedMesh = m; g.GetComponent<MeshCollider>().sharedMesh = m;
            g.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
            var plan = Prop2($"{PropsDir}/SM_Park_Ground.fbx", decor, Vector3.zero, 0);
            if (plan) foreach (var l in plan.GetComponentsInChildren<LODGroup>()) { var ls = l.GetLODs(); for (int i = 0; i < ls.Length; i++) ls[i].screenRelativeTransitionHeight = new[] { 0.35f, 0.12f, 0.001f }[Mathf.Min(i, 2)]; l.SetLODs(ls); }
            // улица вокруг: тротуар у ограды, асфальт, тротуар у домов; дальше мостовая до горизонта (материалы — ChorsuAtmosphereDresser.Park)
            void Ring(string name, float inner, float outer, float y, float tile)
            {
                var rm = new Mesh { name = name }; var rv = new List<Vector3>(); var ru = new List<Vector2>(); var rt = new List<int>();
                float zi0 = -inner - 5.5f, zi1 = inner - 5.5f, zo0 = -outer - 5.5f, zo1 = outer - 5.5f;
                foreach (var (a, b, c, e) in new[] { (-outer, outer, zi1, zo1), (-outer, outer, zo0, zi0), (-outer, -inner, zi0, zi1), (inner, outer, zi0, zi1) })
                {
                    int nx = Mathf.Max(1, Mathf.CeilToInt((b - a) / 40f)), nz = Mathf.Max(1, Mathf.CeilToInt((e - c) / 40f)), o = rv.Count;
                    for (int j = 0; j <= nz; j++) for (int i = 0; i <= nx; i++) { var q = new Vector3(Mathf.Lerp(a, b, i / (float)nx), y, Mathf.Lerp(c, e, j / (float)nz)); rv.Add(q); ru.Add(new Vector2(q.x / tile, q.z / tile)); }
                    for (int j = 0; j < nz; j++) for (int i = 0; i < nx; i++) { int k = o + j * (nx + 1) + i; rt.AddRange(new[] { k, k + nx + 1, k + 1, k + 1, k + nx + 1, k + nx + 2 }); }
                }
                rm.SetVertices(rv); rm.SetUVs(0, ru); rm.SetTriangles(rt, 0); rm.RecalculateNormals(); rm.RecalculateTangents(); rm.RecalculateBounds();
                string rp = $"Assets/_Project/Art/Generated/M_{name}.asset"; var have = AssetDatabase.LoadAssetAtPath<Mesh>(rp);
                if (have) { EditorUtility.CopySerialized(rm, have); Object.DestroyImmediate(rm); rm = have; } else AssetDatabase.CreateAsset(rm, rp);
                var rg = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer)); rg.transform.SetParent(decor, false);
                rg.GetComponent<MeshFilter>().sharedMesh = rm; rg.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
            }
            Ring("ParkWalk", 56f, 59.5f, 0.05f, 4f); Ring("ParkRoad", 59.5f, 66.5f, 0.02f, 6f); Ring("ParkYards", 66.5f, 120f, 0.04f, 4f); Ring("ParkFar", 119f, 620f, -0.05f, 6f);
            // ограда и берега
            foreach (float s in new[] { -1f, 1f }) Box(decor, "Fence", new Vector3(s * ParkX, 1.5f, (ParkS + ParkN) / 2), new Vector3(0.4f, 3f, ParkN - ParkS));
            Box(decor, "Fence", new Vector3(0, 1.5f, ParkS), new Vector3(2 * ParkX, 3f, 0.4f)); Box(decor, "Fence", new Vector3(0, 1.5f, ParkN), new Vector3(2 * ParkX, 3f, 0.4f));
            Box(decor, "CanalBed", new Vector3(0, -1.4f, CanalZ), new Vector3(124f, 0.2f, 2 * CanalHalf));
        }

        /// <summary>Поставить на свободное место; занято — строка в логе.</summary>
        static GameObject ParkPut(string model, Transform decor, float x, float z, float yaw, float r, bool solid = true)
        {
            var hit = Physics.OverlapBox(decor.TransformPoint(new Vector3(x, 1.2f, z)), new Vector3(r, 0.9f, r), Quaternion.Euler(0, yaw, 0), ~0, QueryTriggerInteraction.Ignore);
            if (hit.Length > 0) { _parkBusy.Add($"{model}@({x:0},{z:0}): {hit[0].name}"); return null; }
            var go = Prop(model, decor, new Vector3(x, 0, z), yaw, solid);
            Physics.SyncTransforms();
            return go;
        }

        static float Face(float x, float z, float cx, float cz) => Mathf.Atan2(cx - x, cz - z) * Mathf.Rad2Deg;

        static void ParkFurniture(Transform decor)
        {
            _parkBusy.Clear();
            // вокруг фонтана: скамьи лицом к воде, между ними клумбы
            foreach (float deg in new[] { 72f, 118f, 152f, 208f, 242f, 288f })
            {
                float a = deg * Mathf.Deg2Rad, x = Mathf.Sin(a) * 8.3f, z = 14f + Mathf.Cos(a) * 8.3f;
                ParkPut("Bench", decor, x, z, Face(x, z, 0, 14), 0.5f);
            }
            foreach (float deg in new[] { 45f, 135f, 225f, 315f })
            {
                float a = deg * Mathf.Deg2Rad; if (deg is > 90f and < 270f) ParkPut("Planter_Long", decor, Mathf.Sin(a) * 8.9f, 14f + Mathf.Cos(a) * 8.9f, deg, 0.4f);
                ParkPut("Lamp_Classic2", decor, Mathf.Sin(a) * 11.2f, 14f + Mathf.Cos(a) * 11.2f, deg, 0.3f, false);
            }
            foreach (float s in new[] { -1f, 1f })
            {
                foreach (float x in new[] { 15f, 23f, 31f, 38f })
                {
                    ParkPut("Bench", decor, s * x, 16.6f, 180, 0.5f); ParkPut(x is 15f or 31f ? "Lamp_Classic2" : "Flowerbed_Roses", decor, s * x, 11.2f, 0, 0.45f, x is 23f or 38f);
                    ParkPut("Flowerbed_Roses", decor, s * (x + 3.6f), 17f, 0, 0.6f);
                }
                for (int i = 0; i < 5; i++)
                {
                    float x = s * (8f + i * 9.6f);
                    ParkPut("Lamp_Classic2", decor, x, -1.2f, 0, 0.3f, false); ParkPut("Bench", decor, x + s * 3.4f, -1.4f, 180, 0.5f);
                    ParkPut("Lamp_Classic2", decor, x, -18.8f, 0, 0.3f, false); ParkPut("Bench", decor, x + s * 3.4f, -18.7f, 0, 0.5f);
                }
                ParkPut("Tub_Oleander", decor, s * 5.9f, 32.4f, 0, 0.4f); ParkPut("Tub_Oleander", decor, s * 5.9f, 27.6f, 0, 0.4f);
                ParkPut("Lamp_Classic2", decor, s * 6.6f, 30f, 90, 0.3f, false);
            }
            ParkPut("Park_Balloons", decor, 5.4f, 20.8f, 200, 0.7f); ParkPut("Season_IceCream", decor, -5.6f, 20.8f, 160, 0.8f);
            ParkPut("Cafe_Juice", decor, -45f, 14f, 90, 1.2f); ParkPut("Bicycle", decor, 43f, 13.6f, 20, 0.5f); ParkPut("BikeRack", decor, 44.5f, 16f, 90, 0.5f);
            // чайхана: тапчаны вокруг площадки, за ними сама чайхана, самовар, шпалера с виноградом
            ParkPut("Cafe_Chaikhana", decor, -27f, -48.5f, 0, 1.5f);
            foreach (float deg in new[] { 20f, 160f, 215f, 325f }) { float a = deg * Mathf.Deg2Rad; ParkPut("Tapchan", decor, -27f + Mathf.Sin(a) * 4.9f, -36f + Mathf.Cos(a) * 4.9f, deg + 180f, 1.1f); }
            ParkPut("Kazan_Plov", decor, -34.6f, -46.5f, 20, 0.8f); ParkPut("Pergola_4m", decor, -39f, -36f, 90, 1.4f); ParkPut("Table_Chairs", decor, -20f, -46f, 0, 1f);
            for (int i = 0; i < 6; i++) ParkPut("Pot_Geranium_" + "ABC"[i % 3], decor, -33.5f + i * 2.6f, -43.6f, i * 40, 0.25f, false);
            // у колеса: сахарная вата, клумбы, фонари
            ParkPut("Season_Kvass", decor, 19.4f, -45.6f, 0, 0.8f); ParkPut("Lamp_Classic2", decor, 18f, -30f, 0, 0.3f, false); ParkPut("Lamp_Classic2", decor, 39f, -42f, 0, 0.3f, false);
            foreach (float s in new[] { -1f, 1f }) { ParkPut("Lamp_Classic2", decor, s * 6.6f, -28.6f, 0, 0.3f, false); ParkPut("Flowerbed_Star", decor, s * 11.5f, -28f, 0, 1.2f); }
            // гирлянды: от арки к фонарям и над тапчанами
            foreach (float s in new[] { -1f, 1f }) Garland(decor, new Vector3(s * 3.7f, 5.0f, 25.4f), new Vector3(s * 7.92f, 3.5f, 21.9f));
        }

        static void ParkTrees(Transform decor)
        {
            var rng = new System.Random(77);
            void Tree(string model, float x, float z, float scale)
            {
                if (ParkLawn(x, z) < 0.45f) { _parkBusy.Add($"{model}@({x:0},{z:0}): мощение"); return; }
                var go = ParkPut(model, decor, x, z, rng.Next(360), 0.6f, false);
                if (!go) return;
                go.transform.localScale = Vector3.one * scale * (0.92f + 0.16f * (float)rng.NextDouble());
                Box(decor, "Trunk", new Vector3(x, 1.2f, z), new Vector3(0.5f, 2.4f, 0.5f));
            }
            foreach (float s in new[] { -1f, 1f })
            {
                for (int i = 0; i < 5; i++) { Tree("Flora_Willow", s * (12.8f + i * 9.6f), -0.1f, 1f); Tree("Flora_Willow", s * (15.6f + i * 9.6f), -20.8f, 1.05f); }
                foreach (var (x, z) in new[] { (12f, 24f), (13.5f, 5f), (20f, 22.5f), (48f, 20f) }) Tree("Flora_Chinar", s * x, z, 1f);
                foreach (var (x, z) in new[] { (27f, 21.5f), (34.5f, 21.5f), (42f, 8f), (19f, 6.4f), (12f, -45f) }) Tree("Flora_Apricot", s * x, z, 1f);
                foreach (var (x, z) in new[] { (27f, 6.5f), (35f, 6.5f), (13f, -23.6f) }) Tree("Flora_Judas", s * x, z, 1f);
                foreach (float z in new[] { 27f, 33f, 39f }) Tree("Flora_Cypress", s * 9.6f, z, 1f);
                for (int i = 0; i < 8; i++) Tree("Flora_Poplar", s * 52.6f, -52f + i * 4.6f + (i > 6 ? 30f : 0f), 1f);
                for (int i = 0; i < 6; i++) Tree(i % 2 == 0 ? "Flora_Chinar" : "Tree_Spruce", s * (17f + i * 6.6f), 34f + (i % 3) * 3f, 1f);
            }
            for (int i = 0; i < 13; i++) Tree(i % 3 == 1 ? "Flora_Mulberry" : "Flora_Poplar", -48f + i * 8f, -53.4f, 1f);
            foreach (var (x, z) in new[] { (-38f, -28f), (-44f, -42f), (-17f, -28.5f), (-46f, -30f), (44f, -30f), (46f, -44f), (13.5f, -48f) }) Tree("Flora_Mulberry", x, z, 1f);
            string[] beds = { "Flora_Tulips", "Flora_Iris", "Flora_Poppies", "Flora_Lavender", "Flora_RoseBush", "Flora_Hollyhock" };
            for (int i = 0; i < 90; i++)
            {
                float x = Mathf.Lerp(-50, 50, (float)rng.NextDouble()), z = Mathf.Lerp(-51, 30, (float)rng.NextDouble()), d = ParkLawn(x, z);
                if (d < 0.5f || d > 2.6f) continue;                                // цветы — полосой вдоль дорожек
                if (Physics.CheckSphere(decor.TransformPoint(new Vector3(x, 0.9f, z)), 0.6f, ~0, QueryTriggerInteraction.Ignore)) continue;
                Prop(beds[rng.Next(beds.Length)], decor, new Vector3(x, 0, z), rng.Next(360), false);
            }
        }

        static void ParkPeople(Transform root)
        {
            var people = Child(root, "People");
            Transform G(string n, float x, float z) => Spot(people, n, new Vector3(x, 0, z));
            void Say(string n, float x, float z, params (string m, float dx, float dz, float yaw)[] who)
            {
                var g = G(n, x, z);
                foreach (var (m, dx, dz, yaw) in who) Actor(m, g, g.TransformPoint(new Vector3(dx, 0, dz)), yaw);
                g.gameObject.AddComponent<MarketScene>().kind = MarketScene.Kind.Chat;
            }
            Say("Balloons", 5.2f, 19.3f, ("Vendor2", 0f, 0.3f, 200), ("Girl", -0.9f, -0.9f, 30), ("Boy2", -0.2f, -1.2f, 0), ("YoungWoman", -1.6f, -0.6f, 60));
            Say("Photo", -3.2f, 9.2f, ("Tourist", 0, 0, 10), ("Hipster", 1.3f, -0.3f, -40)); Say("Bridge", 3.9f, -3.4f, ("Student", 0, 0, 150), ("Youth", 1f, -0.4f, -110));
            Say("Queue", 22.4f, -33.4f, ("Kelin", 0, 0, 120), ("Boy", -0.8f, 0.4f, 110), ("BuyerM", -1.7f, 0.8f, 110));
            // скамьи и тапчаны: каждая третья свободна
            string[] rest = { "Granny", "Student", "Uncle", "YoungWoman", "Businessman", "Opa", "Tourist", "Granny2", "Hipster", "ElderWhite" };
            string[] old_ = { "SaidAka", "ElderWhite", "Elder", "Uncle", "Aka", "Opa" };
            int i = 0, k = 0;
            foreach (var t in root.Find("Decor").Cast<Transform>().Where(t => t.name.StartsWith("SM_Bench")).ToList())
            {
                i++; if (i % 3 == 0) continue;
                var g = Spot(people, "Bench" + i, t.localPosition, t.localEulerAngles.y);
                bool pair = i % 4 == 1;
                Sit(rest[i % rest.Length], g, t.TransformPoint(new Vector3(pair ? -0.42f : 0.2f, 0.01f, 0.02f)), t.eulerAngles.y + (pair ? 14f : 0f));
                if (pair) Sit(rest[(i + 3) % rest.Length], g, t.TransformPoint(new Vector3(0.42f, 0.01f, 0.02f)), t.eulerAngles.y - 14f);
                g.gameObject.AddComponent<MarketScene>().kind = MarketScene.Kind.Bench;
            }
            foreach (var t in root.Find("Decor").Cast<Transform>().Where(t => t.name.StartsWith("SM_Tapchan")).ToList())
            {
                var g = Spot(people, "Tapchan" + k, t.localPosition, t.localEulerAngles.y);
                foreach (var (p, yaw) in new[] { (new Vector3(-0.42f, SeatTapchan, -0.58f), 12f), (new Vector3(0.45f, SeatTapchan, -0.58f), -10f), (new Vector3(-0.84f, SeatTapchan, 0.32f), 90f) }.Take(2 + k % 2))
                    Sit(old_[(k * 2 + (int)(p.x * 2 + 2)) % old_.Length], g, t.TransformPoint(p), t.eulerAngles.y + yaw);
                g.gameObject.AddComponent<MarketScene>().kind = MarketScene.Kind.Tapchan; k++;
            }
            people.gameObject.AddComponent<AmbientLife>().radius = 58f;
            // гуляющие: пары и одиночки по набережным, по кругу у фонтана, через мост
            var walk = Child(root, "Walkers");
            Vector3 W(float x, float z) => root.TransformPoint(new Vector3(x, 0.03f, z));
            void Go(float speed, Vector3[] way, params string[] who)
            {
                for (int q = 0; q < who.Length; q++)
                {
                    var go = Actor(who[q], walk, way[0] + Vector3.right * q * 0.7f, 0);
                    if (!go) continue;
                    if (go.TryGetComponent<UnityEngine.AI.NavMeshObstacle>(out var o)) Object.DestroyImmediate(o);
                    go.AddComponent<Rigidbody>().isKinematic = true;
                    var w = go.AddComponent<ParkWalker>(); w.route = way; w.speed = speed; w.side = who.Length > 1 ? (q - 0.5f) * 0.75f : 0f;
                }
            }
            Go(1.0f, new[] { W(-46, -3.7f), W(46, -3.7f) }, "Kelin", "BuyerM"); Go(1.25f, new[] { W(40, -16.3f), W(-44, -16.3f) }, "Youth");
            Go(0.9f, new[] { W(-6, -16.3f), W(-44, -16.3f), W(-30, -16.3f) }, "Granny2", "Girl"); Go(1.15f, new[] { W(0, 4.4f), W(0, -28f) }, "YoungWoman"); Go(1.0f, new[] { W(38, 14f), W(11, 14f) }, "Businessman", "Student");
            Go(1.1f, Enumerable.Range(0, 9).Select(a => W(Mathf.Sin(a * 0.72f + 0.5f) * 5.6f, 14f + Mathf.Cos(a * 0.72f + 0.5f) * 5.6f)).ToArray(), "Boy"); Go(1.05f, new[] { W(-9, -36f), W(-19, -36f) }, "Uncle");
        }

        /// <summary>Город вокруг: первый ряд — дома в два-три этажа, дальше выше, на горизонте панельные; теней не отбрасывают.</summary>
        static void ParkTown(Transform town)
        {
            const string east = ChorsuArtDresser.EnvFolder + "/East", back = ChorsuArtDresser.EnvFolder + "/Backdrop";
            var rng = new System.Random(1207);
            (Vector3, float) On(int side, float t, float d) => side switch { 0 => (new Vector3(t, 0, d - 6f), 180f), 1 => (new Vector3(t, 0, -d - 1f), 0f), 2 => (new Vector3(d, 0, t), -90f), _ => (new Vector3(-d, 0, t), 90f) };
            for (int side = 0; side < 4; side++)
            {
                for (float t = -74f; t < 74f;)
                {
                    int w = new[] { 11, 14, 17 }[rng.Next(3)]; var (p, yaw) = On(side, t + w / 2f, 68f + (float)rng.NextDouble());
                    if (!System.IO.File.Exists($"{east}/SM_East_{w}_2_0.fbx")) w = 11;
                    if (side < 2 || Mathf.Abs(p.z - CanalZ) > 6f + w / 2f) Prop2($"{east}/SM_East_{w}_{1 + rng.Next(3)}_{rng.Next(4)}.fbx", town, p, yaw);
                    t += w + 1.6f + 2f * (float)rng.NextDouble();
                }
                for (float t = -100f; t < 100f; t += 19f + 9f * (float)rng.NextDouble())
                {
                    var (p, yaw) = On(side, t, 104f + 22f * (float)rng.NextDouble());
                    Prop2($"{east}/SM_East_17_3_{rng.Next(4)}.fbx", town, p, yaw);
                }
                string[] far = { "Panel9", "Tower", "Panel5B", "Panel9B", "Tower", "Panel5" };
                for (int i = 0; i < 10; i++) { var (p, yaw) = On(side, -210f + i * 46f + 20f * (float)rng.NextDouble(), 160f + 110f * (float)rng.NextDouble()); Prop2($"{back}/SM_Backdrop_{far[(i + side) % 6]}.fbx", town, p, yaw + rng.Next(-12, 12)); }
            }
            Prop2($"{back}/SM_Backdrop_TvTower.fbx", town, new Vector3(-150f, 0, -250f), 20);
            foreach (var r in town.GetComponentsInChildren<Renderer>(true)) r.shadowCastingMode = ShadowCastingMode.Off;
        }
    }
}
