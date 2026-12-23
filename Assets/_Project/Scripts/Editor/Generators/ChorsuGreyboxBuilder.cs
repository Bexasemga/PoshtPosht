using System.Collections.Generic;
using Posht.Core;
using Posht.Gameplay.World;
using UnityEditor;
using UnityEngine;

namespace Posht.EditorTools.Generators
{
    /// <summary>
    /// Строит серую болванку квартала Чорсу (1 unit = 1 м, область 300×300, +Z = север) в текущей сцене.
    /// Только геометрия и маркеры; свет, камера, NavMesh и сохранение — в ChorsuSceneGenerator.
    /// Вся раскладка — в константах ниже, чтобы её было легко двигать.
    /// </summary>
    public sealed class ChorsuGreyboxBuilder
    {
        // ---- Раскладка квартала ----
        public const float AreaSize = 300f;
        public const float DomeRadius = 36f;       // диаметр ~72 м
        public const float DomeWallHeight = 9f;
        public const float DomeHeight = 20f;
        public const float CurbHeight = 0.15f;
        public static readonly Vector3 DomeCenter = Vector3.zero;
        public static readonly Vector3 SpawnPosition = new(25f, 0f, 91f);   // выход из метро: 8.75 м от края крыши павильона (камера за спиной не под крышей)
        public static readonly Vector3 WholesaleCenter = new(-75f, 0f, 80f);
        public static readonly Vector3 KukeldashCenter = new(0f, 0f, -120f);
        public static readonly Vector3 MosqueCenter = new(70f, 0f, -122f);

        public sealed class Result
        {
            public GameObject Root;
            public Transform Spawn;
        }

        readonly GreyboxPalette _p;
        readonly Mesh _domeMesh;
        readonly System.Random _rng = new(42); // детерминированно: одинаковая болванка при каждой генерации

        public ChorsuGreyboxBuilder(GreyboxPalette palette, Mesh domeMesh)
        {
            _p = palette;
            _domeMesh = domeMesh;
        }

        public Result Build()
        {
            var root = new GameObject("Chorsu_Greybox");
            BuildGround(Group(root, "Ground"));
            BuildDome(Group(root, "Dome_Chorsu"));
            BuildStallBlock(Group(root, "Rows_FruitsVeg"), "fruits_veg", new Vector3(75, 0, 50), 60, 50, _p.AwningFruits);
            BuildStallBlock(Group(root, "Rows_Non"), "non", new Vector3(75, 0, -5), 50, 30, _p.AwningBread);
            BuildStallBlock(Group(root, "Rows_Dishes"), "dishes", new Vector3(70, 0, -55), 50, 30, _p.AwningDishes);
            BuildStallBlock(Group(root, "Rows_Textiles"), "textiles", new Vector3(-75, 0, -5), 50, 50, _p.AwningTextiles);
            BuildWholesale(Group(root, "Wholesale_Optovka"));
            var spawn = BuildMetro(Group(root, "Metro_Chorsu"));
            BuildKukeldash(Group(root, "Landmark_Kukeldash"));
            BuildMosque(Group(root, "Landmark_KhojaAhrorVali"));
            BuildStreetObstacles(Group(root, "Street_Obstacles"));
            BuildPerimeter(Group(root, "Perimeter"));
            BuildRuler(Group(root, "Ruler_Scale"));
            return new Result { Root = root, Spawn = spawn };
        }

        // ================= Зоны =================

        void BuildGround(Transform g)
        {
            var ground = Box(g, "Ground_Asphalt", new Vector3(0, -0.25f, 0), new Vector3(AreaSize, 0.5f, AreaSize), _p.Ground);
            CutStairHoles(ground);
            // Площадь у купола — мощение, уровень земли
            var plaza = Cylinder(g, "Plaza_Dome", new Vector3(0, -0.24f, 0), DomeRadius + 12f, 0.25f, _p.Paving, collider: false); // верх +1 см
            HollowPlaza(plaza, 33f, DomeRadius + 12f);
        }

        // ---- спуски в подвал (20.12): два прямоугольных проёма в земле, те же числа в BlenderScripts/generate_hall.py
        public const float StairHalfWidth = 1.5f, StairZ0 = 9.0f, StairZ1 = 14.2f;
        public static readonly Vector3 MetroPavilion = new(25f, 0f, 105f);
        public static readonly Rect[] StairHoles =
        {
            new Rect(-StairHalfWidth, StairZ0, 2 * StairHalfWidth, StairZ1 - StairZ0),
            new Rect(-StairHalfWidth, -StairZ1, 2 * StairHalfWidth, StairZ1 - StairZ0),
            ChorsuMetroBuilder.Hole(MetroPavilion),                 // лестница станции метро
        };

        /// <summary>Единичный куб земли (UV верха 0..1 по всей площади — тайлинг материала прежний) с прямоугольными дырами:
        /// верх и низ сеткой клеток без дыр, стенки дыр, внешние борта. Коллайдер — MeshCollider по этому же мешу.</summary>
        static void CutStairHoles(GameObject ground)
        {
            float k = AreaSize;                       // мир -> локальные координаты куба (масштаб k × 0.5 × k, центр y = -0.25)
            var xs = new SortedSet<float> { -0.5f, 0.5f };
            var zs = new SortedSet<float> { -0.5f, 0.5f };
            foreach (var h in StairHoles) { xs.Add(h.xMin / k); xs.Add(h.xMax / k); zs.Add(h.yMin / k); zs.Add(h.yMax / k); }
            var X = new List<float>(xs); var Z = new List<float>(zs);
            var v = new List<Vector3>(); var uv = new List<Vector2>(); var t = new List<int>();
            void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 n)
            {
                if (Vector3.Dot(Vector3.Cross(b - a, c - a), n) < 0) { var tmp = b; b = d; d = tmp; }
                int i0 = v.Count;
                v.Add(a); v.Add(b); v.Add(c); v.Add(d);
                foreach (var p in new[] { a, b, c, d }) uv.Add(new Vector2(p.x + 0.5f, p.z + 0.5f));
                t.AddRange(new[] { i0, i0 + 1, i0 + 2, i0, i0 + 2, i0 + 3 });
            }
            bool InHole(float x, float z) { foreach (var h in StairHoles) if (x > h.xMin / k && x < h.xMax / k && z > h.yMin / k && z < h.yMax / k) return true; return false; }
            for (int i = 0; i + 1 < X.Count; i++)
                for (int j = 0; j + 1 < Z.Count; j++)
                {
                    if (InHole((X[i] + X[i + 1]) / 2, (Z[j] + Z[j + 1]) / 2)) continue;
                    Quad(new Vector3(X[i], 0.5f, Z[j]), new Vector3(X[i], 0.5f, Z[j + 1]), new Vector3(X[i + 1], 0.5f, Z[j + 1]), new Vector3(X[i + 1], 0.5f, Z[j]), Vector3.up);
                    Quad(new Vector3(X[i], -0.5f, Z[j]), new Vector3(X[i], -0.5f, Z[j + 1]), new Vector3(X[i + 1], -0.5f, Z[j + 1]), new Vector3(X[i + 1], -0.5f, Z[j]), Vector3.down);
                }
            foreach (var h in StairHoles)                                       // стенки проёма — нормалью в проём
            {
                float x0 = h.xMin / k, x1 = h.xMax / k, z0 = h.yMin / k, z1 = h.yMax / k;
                Quad(new Vector3(x0, 0.5f, z0), new Vector3(x0, 0.5f, z1), new Vector3(x0, -0.5f, z1), new Vector3(x0, -0.5f, z0), Vector3.right);
                Quad(new Vector3(x1, 0.5f, z0), new Vector3(x1, 0.5f, z1), new Vector3(x1, -0.5f, z1), new Vector3(x1, -0.5f, z0), Vector3.left);
                Quad(new Vector3(x0, 0.5f, z0), new Vector3(x1, 0.5f, z0), new Vector3(x1, -0.5f, z0), new Vector3(x0, -0.5f, z0), Vector3.forward);
                Quad(new Vector3(x0, 0.5f, z1), new Vector3(x1, 0.5f, z1), new Vector3(x1, -0.5f, z1), new Vector3(x0, -0.5f, z1), Vector3.back);
            }
            Quad(new Vector3(-0.5f, 0.5f, -0.5f), new Vector3(-0.5f, 0.5f, 0.5f), new Vector3(-0.5f, -0.5f, 0.5f), new Vector3(-0.5f, -0.5f, -0.5f), Vector3.left);
            Quad(new Vector3(0.5f, 0.5f, -0.5f), new Vector3(0.5f, 0.5f, 0.5f), new Vector3(0.5f, -0.5f, 0.5f), new Vector3(0.5f, -0.5f, -0.5f), Vector3.right);
            Quad(new Vector3(-0.5f, 0.5f, -0.5f), new Vector3(0.5f, 0.5f, -0.5f), new Vector3(0.5f, -0.5f, -0.5f), new Vector3(-0.5f, -0.5f, -0.5f), Vector3.back);
            Quad(new Vector3(-0.5f, 0.5f, 0.5f), new Vector3(0.5f, 0.5f, 0.5f), new Vector3(0.5f, -0.5f, 0.5f), new Vector3(-0.5f, -0.5f, 0.5f), Vector3.forward);
            var mesh = new Mesh { name = "Ground_Asphalt_Holes", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            mesh.SetVertices(v); mesh.SetUVs(0, uv); mesh.SetTriangles(t, 0);
            mesh.RecalculateNormals(); mesh.RecalculateBounds();
            ground.GetComponent<MeshFilter>().sharedMesh = mesh;
            Object.DestroyImmediate(ground.GetComponent<Collider>());
            ground.AddComponent<MeshCollider>().sharedMesh = mesh;
        }

        /// <summary>Площадь-мощение под залом заменена кольцом r inner..outer: иначе диск закрывает проёмы спусков (внутри r 33 пол — SM_ChorsuHall).</summary>
        static void HollowPlaza(GameObject plaza, float inner, float outer)
        {
            const int n = 96;
            float ri = inner / (outer * 2f), ro = 0.5f;           // радиусы локального цилиндра Unity: 0.5 = внешний радиус, верх на y = +1
            var v = new List<Vector3>(); var uv = new List<Vector2>(); var t = new List<int>();
            for (int i = 0; i <= n; i++)
            {
                float a = 2 * Mathf.PI * i / n, s = Mathf.Sin(a), c = Mathf.Cos(a);
                v.Add(new Vector3(s * ri, 1f, c * ri)); uv.Add(new Vector2(0.5f + s * ri, 0.5f + c * ri));
                v.Add(new Vector3(s * ro, 1f, c * ro)); uv.Add(new Vector2(0.5f + s * ro, 0.5f + c * ro));
            }
            for (int i = 0; i < n; i++)
            {
                int a = i * 2;
                t.AddRange(new[] { a, a + 1, a + 3, a, a + 3, a + 2 });      // по часовой сверху — нормаль вверх
            }
            var mesh = new Mesh { name = "Plaza_Dome_Ring" };
            mesh.SetVertices(v); mesh.SetUVs(0, uv); mesh.SetTriangles(t, 0);
            mesh.RecalculateNormals(); mesh.RecalculateBounds();
            plaza.GetComponent<MeshFilter>().sharedMesh = mesh;
        }

        void BuildDome(Transform g)
        {
            Zone(g, "dome", DomeCenter, new Vector3(DomeRadius * 2, 10, DomeRadius * 2));

            // Барабан: кольцо сегментов стены с 4 входами (С, В, Ю, З)
            const int segs = 64;
            float chord = 2f * Mathf.PI * DomeRadius / segs + 0.2f;
            float gapDeg = Mathf.Rad2Deg * (4.5f / DomeRadius);
            for (int i = 0; i < segs; i++)
            {
                float a = (i + 0.5f) * 360f / segs;
                if (NearCardinal(a, gapDeg)) continue;
                var dir = Dir(a);
                Box(g, $"DrumWall_{i:00}", dir * DomeRadius + Vector3.up * DomeWallHeight * 0.5f,
                    new Vector3(chord, DomeWallHeight, 1.2f), _p.Wall, a);
            }

            // Порталы-арки (пештак) на входах
            foreach (float a in new[] { 0f, 90f, 180f, 270f })
            {
                var dir = Dir(a);
                var right = Quaternion.Euler(0, a, 0) * Vector3.right;
                var c = dir * (DomeRadius + 1.0f);
                Box(g, $"Portal_{a:0}_L", c - right * 5.25f + Vector3.up * 6.5f, new Vector3(2.5f, 13f, 3f), _p.WallAccent, a, collider: false);
                Box(g, $"Portal_{a:0}_R", c + right * 5.25f + Vector3.up * 6.5f, new Vector3(2.5f, 13f, 3f), _p.WallAccent, a, collider: false);
                RoundedPillarCollider(g, $"Portal_{a:0}_L_Col", c - right * 5.25f, new Vector2(2.5f, 3f), 13f, a);
                RoundedPillarCollider(g, $"Portal_{a:0}_R_Col", c + right * 5.25f, new Vector2(2.5f, 3f), 13f, a);
                Box(g, $"Portal_{a:0}_Top", c + Vector3.up * 11.5f, new Vector3(13f, 3f, 3f), _p.WallAccent, a);
            }

            // Купол (без коллайдера — высоко) + фонарь сверху
            var dome = new GameObject("SM_ChorsuDome", typeof(MeshFilter), typeof(MeshRenderer));
            dome.transform.SetParent(g, false);
            dome.transform.localPosition = Vector3.up * DomeWallHeight;
            dome.GetComponent<MeshFilter>().sharedMesh = _domeMesh;
            dome.GetComponent<MeshRenderer>().sharedMaterial = _p.Dome;
            MakeStatic(dome);
            Cylinder(g, "Dome_Lantern", Vector3.up * (DomeWallHeight + DomeHeight - 1.5f), 5f, 3f, _p.Dome, collider: false);

            // Внутри: центральная платформа (+0.5 м) с пандусами и кольца прилавков
            const float platformR = 8f, platformH = 0.5f;
            Cylinder(g, "Center_Platform", Vector3.zero, platformR, platformH, _p.Paving);
            foreach (float a in new[] { 90f, 270f })                 // север и юг заняты спусками в подвал (StairHoles)
                Ramp(g, $"Center_Ramp_{a:0}", Dir(a) * (platformR + 3f), Dir(a) * (platformR - 0.3f), platformH, 4f, _p.Paving);

            StallRing(g, "Ring_Center", 5.5f, platformH, aisle: 3f);
            StallRing(g, "Ring_Inner", 14f, 0f, aisle: 4f);
            StallRing(g, "Ring_Middle", 21.5f, 0f, aisle: 4f);
            StallRing(g, "Ring_Outer", 29f, 0f, aisle: 5f);
        }

        void StallRing(Transform g, string name, float radius, float baseY, float aisle)
        {
            const float len = 3f;
            int n = Mathf.FloorToInt(2f * Mathf.PI * radius / (len + 0.4f));
            float half = Mathf.Rad2Deg * ((aisle * 0.5f + len * 0.5f) / radius);
            for (int i = 0; i < n; i++)
            {
                float a = (i + 0.5f) * 360f / n;
                if (NearCardinal(a, half)) continue;
                var dir = Dir(a);
                // прилавок (0.9 м) + полка-витрина сзади (1.8 м)
                Box(g, $"{name}_Counter_{i:00}", dir * radius + Vector3.up * (baseY + 0.45f), new Vector3(len, 0.9f, 1f), _p.Stall, a);
                Box(g, $"{name}_Shelf_{i:00}", dir * (radius + 0.9f) + Vector3.up * (baseY + 0.9f), new Vector3(len, 1.8f, 0.35f), _p.Stall, a);
            }
        }

        /// <summary>Открытые ряды: приподнятая площадка (бордюр 0.15 м) с пандусами, двойные ряды прилавков под навесами.</summary>
        void BuildStallBlock(Transform g, string zoneId, Vector3 c, float sx, float sz, Material awning)
        {
            Zone(g, zoneId, c, new Vector3(sx, 3, sz));
            Box(g, "Sidewalk", c + Vector3.up * (CurbHeight * 0.5f), new Vector3(sx, CurbHeight, sz), _p.Paving);
            // Пандусы-съезды в середине каждой стороны
            Ramp(g, "Ramp_E", c + new Vector3(sx / 2 + 1.2f, 0, 0), c + new Vector3(sx / 2 - 0.2f, 0, 0), CurbHeight, 3f, _p.Paving);
            Ramp(g, "Ramp_W", c - new Vector3(sx / 2 + 1.2f, 0, 0), c - new Vector3(sx / 2 - 0.2f, 0, 0), CurbHeight, 3f, _p.Paving);
            Ramp(g, "Ramp_N", c + new Vector3(0, 0, sz / 2 + 1.2f), c + new Vector3(0, 0, sz / 2 - 0.2f), CurbHeight, 3f, _p.Paving);
            Ramp(g, "Ramp_S", c - new Vector3(0, 0, sz / 2 + 1.2f), c - new Vector3(0, 0, sz / 2 - 0.2f), CurbHeight, 3f, _p.Paving);

            const float tableDepth = 1.1f, rowDepth = tableDepth * 2 + 0.3f, aisle = 4f, stall = 2.2f;
            const int stallsPerSegment = 6;
            float segLen = stall * stallsPerSegment;
            int row = 0;
            for (float z = c.z - sz / 2 + 3f + rowDepth / 2; z + rowDepth / 2 <= c.z + sz / 2 - 3f; z += rowDepth + aisle, row++)
            {
                int seg = 0;
                for (float x = c.x - sx / 2 + 3f; x + segLen <= c.x + sx / 2 - 3f; x += segLen + 3f, seg++)
                {
                    float cx = x + segLen / 2;
                    string id = $"R{row}S{seg}";
                    foreach (float side in new[] { -1f, 1f })
                        Box(g, $"Table_{id}_{(side < 0 ? "S" : "N")}",
                            new Vector3(cx, CurbHeight + 0.45f, z + side * (tableDepth / 2 + 0.15f)),
                            new Vector3(segLen, 0.9f, tableDepth), _p.Stall);
                    // навес на 4 стойках
                    float hw = segLen / 2 - 0.1f, hd = rowDepth / 2 + 0.2f;
                    foreach (var (px, pz) in new[] { (-hw, -hd), (hw, -hd), (-hw, hd), (hw, hd) })
                        Box(g, $"Post_{id}", new Vector3(cx + px, CurbHeight + 1.25f, z + pz), new Vector3(0.1f, 2.5f, 0.1f), _p.Stall);
                    Box(g, $"Awning_{id}", new Vector3(cx, CurbHeight + 2.55f, z), new Vector3(segLen + 0.4f, 0.08f, rowDepth + 1.2f), awning, collider: false);
                }
            }
        }

        void BuildWholesale(Transform g)
        {
            var c = WholesaleCenter;
            Zone(g, "wholesale", c, new Vector3(60, 4, 50));
            // Погрузочная платформа 1.2 м с длинным пандусом (склон: брошенная тачка покатится)
            Box(g, "LoadingDock", c + new Vector3(-5, 0.6f, 20), new Vector3(30, 1.2f, 6), _p.Paving);
            Ramp(g, "LoadingDock_Ramp", c + new Vector3(18.5f, 0, 20), c + new Vector3(9.7f, 0, 20), 1.2f, 4f, _p.Paving);
            Box(g, "Warehouse", c + new Vector3(-5, 4f, 27), new Vector3(34, 8, 8), _p.Wall);

            // Damas (3.5×1.5×1.9) и грузовики (6.5×2.3×3)
            for (int i = 0; i < 4; i++)
                Box(g, $"Damas_{i}", c + new Vector3(-18 + i * 6, 0.95f, 10), new Vector3(1.5f, 1.9f, 3.5f), _p.Truck);
            Box(g, "Truck_0", c + new Vector3(10, 1.5f, -2), new Vector3(2.3f, 3f, 6.5f), _p.Truck, 90);
            Box(g, "Truck_1", c + new Vector3(-12, 1.5f, -12), new Vector3(2.3f, 3f, 6.5f), _p.Truck, 90);

            // Паллеты с ящиками
            for (int i = 0; i < 12; i++)
            {
                float h = 0.4f * (1 + _rng.Next(4));
                var pos = c + new Vector3(-24 + (i % 6) * 4f, h / 2, -2 - (i / 6) * 4f);
                Box(g, $"Pallet_{i:00}", pos, new Vector3(1.2f, h, 1.2f), _p.Crate, _rng.Next(-8, 8));
            }
            // Будки поставщиков
            for (int i = 0; i < 3; i++)
                Box(g, $"SupplierBooth_{i}", c + new Vector3(22, 1.25f, -15 + i * 8), new Vector3(3, 2.5f, 3), _p.WallAccent);
        }

        Transform BuildMetro(Transform g)
        {
            // Наземный павильон входа на станцию «Чорсу», открыт на юг (к куполу)
            var c = MetroPavilion;
            Box(g, "Pavilion_Back", c + new Vector3(0, 2f, 4.6f), new Vector3(8, 4, 0.4f), _p.WallAccent);
            Box(g, "Pavilion_L", c + new Vector3(-3.8f, 2f, 0), new Vector3(0.4f, 4, 9.6f), _p.WallAccent);
            Box(g, "Pavilion_R", c + new Vector3(3.8f, 2f, 0), new Vector3(0.4f, 4, 9.6f), _p.WallAccent);
            Box(g, "Pavilion_Roof", c + new Vector3(0, 4.2f, 0), new Vector3(9, 0.4f, 10.5f), _p.LandmarkDome, collider: false);
            ChorsuMetroBuilder.Colliders((n, at, size) => Box(g, n, at, size, _p.Wall), c);   // станция под землёй
            Box(g, "Metro_Sign_M", c + new Vector3(0, 5.5f, -5f), new Vector3(1.6f, 1.6f, 0.2f), _p.Ruler, collider: false);

            var spawn = new GameObject("PlayerSpawn", typeof(PlayerSpawnPoint));
            spawn.transform.SetParent(g, false);
            spawn.transform.position = SpawnPosition;
            var toDome = DomeCenter - SpawnPosition; toDome.y = 0;
            spawn.transform.rotation = Quaternion.LookRotation(toDome);
            return spawn.transform;
        }

        /// <summary>Медресе (22.12): кольцо крыльев вокруг двора 48×20 м, проход 3.8 м через портал. Размеры — generate_landmarks.py (K_*).</summary>
        void BuildKukeldash(Transform g)
        {
            var c = KukeldashCenter;
            void Wall(string n, float x0, float x1, float z0, float z1, float h) =>
                Box(g, n, c + new Vector3((x0 + x1) / 2, h / 2, (z0 + z1) / 2), new Vector3(x1 - x0, h, z1 - z0), _p.Landmark);
            foreach (float s in new[] { -1f, 1f })
            {
                void Side(string n, float a, float b, float z0, float z1, float h) => Wall(n, s > 0 ? a : -b, s > 0 ? b : -a, z0, z1, h);
                Side("Madrasa_Front", 5.6f, 30f, 10f, 16f, 12f);
                Side("Madrasa_Front_In", 1.9f, 5.6f, 10f, 15.4f, 12f);
                Side("Madrasa_Pishtaq", 5.6f, 9f, 15f, 19f, 22f);
                Side("Madrasa_Side_N", 24f, 30f, 2.4f, 10f, 6f);
                Side("Madrasa_Side_S", 24f, 30f, -10f, -2.4f, 6f);
                Side("Madrasa_Side_Mid", 27f, 30f, -2.4f, 2.4f, 6f);
                Side("Madrasa_Back", 2.4f, 30f, -16f, -10f, 6f);
                Cylinder(g, "Madrasa_Tower", c + new Vector3(s * 30f, 0, 16f), 2.6f, 15f, _p.Landmark);
                Cylinder(g, "Madrasa_Tower", c + new Vector3(s * 30f, 0, -16f), 2.2f, 9f, _p.Landmark);
            }
            Wall("Madrasa_Back_Mid", -2.4f, 2.4f, -16f, -13f, 6f);
            RespectZoneBox(g, "RespectZone_Kukeldash", c, new Vector3(60 + 24, 30, 32 + 24));
        }

        /// <summary>Мечеть (22.12): зал закрыт, айван с колоннами по бокам портала открыт. Размеры — generate_landmarks.py (M_*).</summary>
        void BuildMosque(Transform g)
        {
            var c = MosqueCenter;
            Box(g, "Mosque_Body", c + new Vector3(0, 5, -1.8f), new Vector3(36, 10, 22.4f), _p.Landmark);
            Box(g, "Mosque_Portal_In", c + new Vector3(0, 8, 10.9f), new Vector3(6.7f, 16, 3f), _p.Landmark);
            foreach (float s in new[] { -1f, 1f })
            {
                Box(g, "Mosque_Portal", c + new Vector3(s * 4.68f, 8, 12.45f), new Vector3(2.65f, 16, 6.1f), _p.Landmark);
                Box(g, "Mosque_Aivan_Floor", c + new Vector3(s * 12f, 0.15f, 11.3f), new Vector3(12f, 0.3f, 3.8f), _p.Landmark);
                foreach (float x in new[] { 8.2f, 11.4f, 14.6f, 17.6f })
                    Cylinder(g, "Mosque_Column", c + new Vector3(s * x, 0, 12.65f), 0.32f, 8f, _p.Landmark);
            }
            RespectZoneBox(g, "RespectZone_KhojaAhrorVali", c, new Vector3(36 + 24, 30, 26 + 24));
        }

        void BuildStreetObstacles(Transform g)
        {
            // Две полосы бордюра на пути от метро к куполу — тест M2 «6 дынь через 2 бордюра»
            Box(g, "TutorialCurb_1", new Vector3(18, CurbHeight / 2, 80), new Vector3(16, CurbHeight, 0.4f), _p.Paving);
            Box(g, "TutorialCurb_2", new Vector3(14, CurbHeight / 2, 62), new Vector3(16, CurbHeight, 0.4f), _p.Paving);
            // Заезды на пути метро → купол (плейтест 15.12: тачка застревала на длинном бордюре). Сам бордюр остаётся —
            // перекатить его можно и без пандуса, это проверка аккуратности; пандус — путь для новичка.
            CurbRamp(g, "TutorialCurb_1_Ramp", new Vector3(21.5f, 0, 80), 3.5f);
            CurbRamp(g, "TutorialCurb_2_Ramp", new Vector3(17.5f, 0, 62), 3.5f);

            // Узкий проход (1.6 м) между лавками у рядов тканей
            Box(g, "Alley_Shop_W", new Vector3(-44.8f, 3, -50), new Vector3(8, 6, 20), _p.Wall);
            Box(g, "Alley_Shop_E", new Vector3(-35.2f, 3, -50), new Vector3(8, 6, 20), _p.Wall);

            // Лужи (визуал; триггер скольжения — на M2)
            var puddles = new[] { new Vector3(40, 0, 20), new Vector3(-40, 0, 30), new Vector3(0, 0, 70), new Vector3(-20, 0, -60),
                                  new Vector3(45, 0, -25), new Vector3(-40, 0, 50), new Vector3(100, 0, 15), new Vector3(20, 0, 45) };
            for (int i = 0; i < puddles.Length; i++)
            {
                float r = 1.0f + (float)_rng.NextDouble();
                Cylinder(g, $"Puddle_{i}", puddles[i] + Vector3.up * 0.005f, r, 0.01f, _p.Water, collider: false);
            }
        }

        void BuildPerimeter(Transform g)
        {
            float h = AreaSize / 2;
            // Невидимые границы
            foreach (var (pos, size) in new[]
                     {
                         (new Vector3(0, 5, h + 0.5f), new Vector3(AreaSize + 2, 10, 1)), (new Vector3(0, 5, -h - 0.5f), new Vector3(AreaSize + 2, 10, 1)),
                         (new Vector3(h + 0.5f, 5, 0), new Vector3(1, 10, AreaSize + 2)), (new Vector3(-h - 0.5f, 5, 0), new Vector3(1, 10, AreaSize + 2)),
                     })
            {
                var b = Box(g, "Bound", pos, size, _p.Wall);
                Object.DestroyImmediate(b.GetComponent<MeshRenderer>());
                Object.DestroyImmediate(b.GetComponent<MeshFilter>());
            }

            // Застройка по краю — замыкает горизонт
            for (int side = 0; side < 4; side++)
            {
                float t = side < 2 ? -h + 4 : -h + 16;
                while (true)
                {
                    float w = 12 + _rng.Next(13), bh = 6 + _rng.Next(9);
                    if (t + w > (side < 2 ? h - 4 : h - 16)) break;
                    float mid = t + w / 2;
                    Vector3 pos = side switch
                    {
                        0 => new Vector3(mid, bh / 2, h - 6),
                        1 => new Vector3(mid, bh / 2, -h + 6),
                        2 => new Vector3(h - 6, bh / 2, mid),
                        _ => new Vector3(-h + 6, bh / 2, mid),
                    };
                    // восточные дома (2026-12-21): 1–3 этажа по 3.5 м + цоколь 0.5; ширина — по ближайшей модели SM_East (шаг 3 м)
                    int eastFloors = bh < 8 ? 1 : bh < 11 ? 2 : 3;
                    bh = 0.5f + eastFloors * 3.5f;
                    pos.y = bh / 2;
                    float eastW = Mathf.Clamp(11 + 3 * Mathf.Floor((w - 1 - 11) / 3f), 11f, 23f);
                    Vector3 size = side < 2 ? new Vector3(eastW, bh, 10) : new Vector3(10, bh, eastW);
                    Box(g, $"Building_{side}_{t:0}", pos, size, _p.Wall);
                    t += w + 3; // проулки
                }
            }
        }

        /// <summary>Эталон масштаба (раздел 9.3) рядом со спауном.</summary>
        void BuildRuler(Transform g)
        {
            var c = SpawnPosition + new Vector3(6, 0, -2);
            var human = Prim(PrimitiveType.Capsule, g, "Ruler_Human_1.75m", _p.Ruler);
            human.transform.position = c + new Vector3(0, 0.875f, 0);
            human.transform.localScale = new Vector3(0.6f, 0.875f, 0.6f);
            Box(g, "Ruler_Cube_1m", c + new Vector3(1.5f, 0.5f, 0), Vector3.one, _p.Ruler);
            Box(g, "Ruler_Cart_1.4m", c + new Vector3(3.5f, 0.35f, 0), new Vector3(0.6f, 0.5f, 1.4f), _p.Ruler);
            Box(g, "Ruler_Stall_0.9m", c + new Vector3(6f, 0.45f, 0), new Vector3(2f, 0.9f, 1.1f), _p.Stall);
            var melon = Prim(PrimitiveType.Sphere, g, "Ruler_Melon_0.25m", _p.Ruler);
            melon.transform.position = c + new Vector3(6f, 0.9f + 0.125f, 0);
            melon.transform.localScale = Vector3.one * 0.25f;
        }

        // ================= Примитивы =================

        static Transform Group(GameObject root, string name)
        {
            var go = new GameObject(name);
            go.transform.SetParent(root.transform, false);
            return go.transform;
        }

        static void Zone(Transform g, string id, Vector3 center, Vector3 size)
        {
            var z = new GameObject($"Zone_{id}", typeof(BazaarZone));
            z.transform.SetParent(g, false);
            z.transform.position = center;
            var bz = z.GetComponent<BazaarZone>();
            bz.zoneId = id;
            bz.size = size;
        }

        static void RespectZoneBox(Transform g, string name, Vector3 center, Vector3 size)
        {
            var z = new GameObject(name, typeof(BoxCollider), typeof(RespectZone));
            z.transform.SetParent(g, false);
            z.transform.position = center + Vector3.up * size.y / 2;
            z.layer = ProjectLayers.Triggers;
            var box = z.GetComponent<BoxCollider>();
            box.isTrigger = true;
            box.size = size;
        }

        GameObject Prim(PrimitiveType type, Transform parent, string name, Material mat)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.GetComponent<MeshRenderer>().sharedMaterial = mat;
            MakeStatic(go);
            return go;
        }

        GameObject Box(Transform parent, string name, Vector3 center, Vector3 size, Material mat, float yaw = 0, bool collider = true)
        {
            var go = Prim(PrimitiveType.Cube, parent, name, mat);
            go.transform.SetPositionAndRotation(center, Quaternion.Euler(0, yaw, 0));
            go.transform.localScale = size;
            if (!collider) Object.DestroyImmediate(go.GetComponent<Collider>());
            return go;
        }

        /// <summary>Цилиндр с основанием в basePos. Коллайдер — выпуклый меш (капсула у примитива неверна).</summary>
        GameObject Cylinder(Transform parent, string name, Vector3 basePos, float radius, float height, Material mat, bool collider = true)
        {
            var go = Prim(PrimitiveType.Cylinder, parent, name, mat);
            go.transform.position = basePos + Vector3.up * height / 2;
            go.transform.localScale = new Vector3(radius * 2, height / 2, radius * 2);
            Object.DestroyImmediate(go.GetComponent<Collider>());
            if (collider)
            {
                var mc = go.AddComponent<MeshCollider>();
                mc.sharedMesh = go.GetComponent<MeshFilter>().sharedMesh;
                mc.convex = true;
            }
            return go;
        }

        void SmallDome(Transform g, string name, Vector3 basePos, float radius, float height)
        {
            var go = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
            go.transform.SetParent(g, false);
            go.transform.position = basePos;
            // Переиспользуем меш большого купола с масштабом
            var b = _domeMesh.bounds;
            go.transform.localScale = new Vector3(radius / b.extents.x, height / b.size.y, radius / b.extents.z);
            go.GetComponent<MeshFilter>().sharedMesh = _domeMesh;
            go.GetComponent<MeshRenderer>().sharedMaterial = _p.LandmarkDome;
            MakeStatic(go);
        }

        /// <summary>Пандус от точки у земли (foot) к верхней точке (top) на высоте rise.</summary>
        /// <summary>
        /// Коллайдер пилона со скруглёнными углами (2 бокса + 4 вертикальные капсулы): об острый угол бокса капсула
        /// игрока цеплялась и «залипала» у колонн входа (плейтест 15.12). Отдельный объект без масштаба — капсулы
        /// не искажаются.
        /// </summary>
        void RoundedPillarCollider(Transform g, string name, Vector3 basePos, Vector2 size, float height, float yaw)
        {
            const float r = 0.35f;
            var go = new GameObject(name) { layer = ProjectLayers.Environment };
            go.transform.SetParent(g, false);
            go.transform.SetPositionAndRotation(basePos, Quaternion.Euler(0, yaw, 0));
            var b1 = go.AddComponent<BoxCollider>(); b1.center = Vector3.up * height / 2; b1.size = new Vector3(size.x - 2 * r, height, size.y);
            var b2 = go.AddComponent<BoxCollider>(); b2.center = Vector3.up * height / 2; b2.size = new Vector3(size.x, height, size.y - 2 * r);
            foreach (var sx in new[] { -1f, 1f })
            foreach (var sz in new[] { -1f, 1f })
            {
                var cap = go.AddComponent<CapsuleCollider>();
                cap.direction = 1; cap.radius = r; cap.height = height;
                cap.center = new Vector3(sx * (size.x / 2 - r), height / 2, sz * (size.y / 2 - r));
            }
            MakeStatic(go);
        }

        /// <summary>Заезд через бордюр (толщина 0.4 по Z): пологие клинья с обеих сторон.</summary>
        void CurbRamp(Transform g, string name, Vector3 at, float width)
        {
            const float run = 1.2f;
            Ramp(g, name + "_S", at + Vector3.back * (0.2f + run), at + Vector3.back * 0.2f, CurbHeight, width, _p.Paving);
            Ramp(g, name + "_N", at + Vector3.forward * (0.2f + run), at + Vector3.forward * 0.2f, CurbHeight, width, _p.Paving);
        }

        void Ramp(Transform g, string name, Vector3 foot, Vector3 top, float rise, float width, Material mat)
        {
            const float thickness = 0.3f;
            foot.y = 0; top.y = rise;
            var flat = top - foot; flat.y = 0;
            float angle = Mathf.Atan2(rise, flat.magnitude) * Mathf.Rad2Deg;
            var rot = Quaternion.LookRotation(flat.normalized) * Quaternion.Euler(-angle, 0, 0);
            var normal = rot * Vector3.up;
            float length = Vector3.Distance(foot, top) + 0.4f; // +0.4 уходит под землю
            var center = (foot + top) / 2 - normal * thickness / 2 - (rot * Vector3.forward) * 0.2f;
            var go = Prim(PrimitiveType.Cube, g, name, mat);
            go.transform.SetPositionAndRotation(center, rot);
            go.transform.localScale = new Vector3(width, thickness, length);
        }

        static void MakeStatic(GameObject go)
        {
            go.layer = ProjectLayers.Environment;
            GameObjectUtility.SetStaticEditorFlags(go,
                StaticEditorFlags.BatchingStatic | StaticEditorFlags.ContributeGI |
                StaticEditorFlags.OccluderStatic | StaticEditorFlags.OccludeeStatic);
        }

        static Vector3 Dir(float yawDeg) => Quaternion.Euler(0, yawDeg, 0) * Vector3.forward;

        static bool NearCardinal(float a, float tolDeg)
        {
            for (int k = 0; k < 4; k++)
                if (Mathf.Abs(Mathf.DeltaAngle(a, k * 90f)) < tolDeg) return true;
            return false;
        }
    }
}
