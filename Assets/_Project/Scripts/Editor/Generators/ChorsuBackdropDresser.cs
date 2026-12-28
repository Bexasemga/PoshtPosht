using System.Collections.Generic;
using System.Linq;
using Posht.EditorTools.Art;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Posht.EditorTools.Generators
{
    /// <summary>
    /// Задний план: город за краем карты, чтобы между домами периметра не было видно пустоты.
    /// — земля до горизонта (плоскость 1400 м чуть ниже площадки, без коллайдера);
    /// — ворота-тупики в проулках между домами периметра;
    /// — сплошное кольцо панелек (5–9 этажей) сразу за границей карты, углы перекрыты;
    /// — второй ряд башен и девятиэтажек для силуэта.
    /// Модели — BlenderScripts/generate_backdrop.py. Всё за границей Bound: без коллайдеров и теней, NavMesh не трогает.
    /// Свой генератор случайных чисел — не сдвигает раскладку остальной сцены.
    /// </summary>
    public static class ChorsuBackdropDresser
    {
        const string Folder = ChorsuArtDresser.EnvFolder + "/Backdrop";
        const float Half = ChorsuGreyboxBuilder.AreaSize / 2f;

        const string East = "Assets/_Project/Art/Models/Environment/East";
        static readonly int[] EastWidths = { 11, 14, 17, 20, 23 };
        static readonly (int w, int fl)[] Tall = { (14, 4), (14, 5), (20, 4), (20, 5), (17, 4) };

        public static void Dress(GameObject greyboxRoot, Transform art, ChorsuArtDresser.Report rep)
        {
            var root = new GameObject("Art_Backdrop").transform;
            root.SetParent(art, false);
            var rng = new System.Random(91);

            // --- земля до горизонта
            var ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
            ground.name = "Backdrop_Ground";
            Object.DestroyImmediate(ground.GetComponent<Collider>());
            ground.transform.SetParent(root, false);
            ground.transform.position = new Vector3(0, -0.03f, 0);
            ground.transform.localScale = new Vector3(140f, 1f, 140f);
            ground.GetComponent<MeshFilter>().sharedMesh = GroundWithHole(140f, 30f);   // под залом земли нет: там настоящие спуски в подвал
            var gr = ground.GetComponent<MeshRenderer>();
            gr.sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>(PaletteMaterials.PathFor("PaveDark"));
            gr.shadowCastingMode = ShadowCastingMode.Off;

            // --- ворота в проулках периметра (в дальнем конце, лицом во двор)
            var perimeter = greyboxRoot.transform.Find("Perimeter");
            if (perimeter != null)
            {
                var gates = new GameObject("Alley_Gates").transform;
                gates.SetParent(root, false);
                int n = 0;
                for (int side = 0; side < 4; side++)
                {
                    var houses = perimeter.Cast<Transform>()
                        .Where(b => b.name.StartsWith($"Building_{side}_"))
                        .Select(b => (t: Along(side, b.position), w: Width(side, b.localScale)))
                        .OrderBy(x => x.t).ToList();
                    for (int i = 0; i + 1 < houses.Count; i++)
                    {
                        float a = houses[i].t + houses[i].w / 2, b = houses[i + 1].t - houses[i + 1].w / 2;
                        if (b - a < 1f || b - a > 6f) continue;
                        var (pos, yaw) = OnSide(side, (a + b) / 2, Half - 1.4f);
                        if (ChorsuArtDresser.Place($"{Folder}/SM_Alley_Gate.fbx", gates, pos, yaw, rep)) n++;
                    }
                }
                rep.Backdrop += n;
            }

            // --- первый ряд: низкие восточные дома за границей (1–3 этажа), фасады внутрь
            var row1 = new GameObject("Backdrop_Row1").transform;
            row1.SetParent(root, false);
            for (int side = 0; side < 4; side++)
            {
                float t = -Half - 16f, end = Half + 16f;
                while (t < end)
                {
                    int w = EastWidths[rng.Next(EastWidths.Length)];
                    int fl = 1 + rng.Next(3);
                    var (pos, yaw) = OnSide(side, t + w / 2f, Half + 8.5f + (float)rng.NextDouble() * 1.5f);
                    if (ChorsuArtDresser.Place($"{East}/SM_East_{w}_{fl}_{rng.Next(4)}.fbx", row1, pos, yaw, rep) != null) rep.Backdrop++;
                    t += w + 2f + (float)rng.NextDouble() * 2f;
                }
            }

            // --- второй ряд: дома повыше (3–5 этажей) вразбивку — силуэт над крышами первого ряда
            var row2 = new GameObject("Backdrop_Row2").transform;
            row2.SetParent(root, false);
            for (int side = 0; side < 4; side++)
            {
                float t = -Half - 30f + (float)rng.NextDouble() * 10f;
                while (t < Half + 30f)
                {
                    var (w, fl) = Tall[rng.Next(Tall.Length)];
                    // юг — за куполом со стороны спауна: купол должен стоять на фоне неба, там только невысокие
                    if (side == 1) { w = 17; fl = 3; }
                    var (pos, yaw) = OnSide(side, t + w / 2f, Half + 30f + (float)rng.NextDouble() * 12f);
                    if (ChorsuArtDresser.Place($"{East}/SM_East_{w}_{fl}_{rng.Next(4)}.fbx", row2, pos, yaw + (float)(rng.NextDouble() * 6 - 3), rep) != null) rep.Backdrop++;
                    t += w + 8f + (float)rng.NextDouble() * 10f;
                }
            }

            // --- третий ряд (2026-12-24): спальный район — девятиэтажки с мозаикой на торцах и башни; дымка делает их силуэтом.
            // На юге его нет: купол со стороны спауна стоит на чистом небе. Телебашня — на северо-востоке, ориентир с площади.
            // С 29.12.2026 это лёгкие коробки с запечёнными фасадами (FarCity), и за ними ещё два ряда до дымки.
            var row3 = FarCity(root, rep);

            // дальний план без теней: дешевле, и тень от 9-этажки не ложится на базар
            foreach (var row in new[] { row1, row2, row3 })
                foreach (var r in row.GetComponentsInChildren<Renderer>(true))
                    r.shadowCastingMode = ShadowCastingMode.Off;
        }

        // ------------------------------------------------------------------ дальние дома
        const string FarFolder = "Assets/_Project/Art/Generated/FarCity";
        static readonly string[] FarTall = { "Panel9", "Tower", "Panel5B", "Panel9B", "Panel9", "Panel5", "Tower" };
        static readonly string[] FarLow = { "East20", "East14", "East17", "East23" };

        /// <summary>Город за дорогой: коробки SM_Far_* (10–40 треугольников, generate_farcity.py), по одному мешу на сторону. Три ряда на севере, востоке
        /// и западе; на юге — один ряд невысоких, купол со стороны спауна стоит на чистом небе. Телебашня — настоящая модель, вокруг неё пусто.</summary>
        static Transform FarCity(Transform root, ChorsuArtDresser.Report rep)
        {
            var row = new GameObject("Backdrop_Row3").transform;
            row.SetParent(root, false);
            var tv = new Vector3(152f, 0f, 262f);
            if (ChorsuArtDresser.Place($"{Folder}/SM_Backdrop_TvTower.fbx", row, tv, 20f, rep) != null && rep != null) rep.Backdrop++;
            var rng = new System.Random(2912);
            float R(float a, float b) => a + (float)rng.NextDouble() * (b - a);
            var taken = new List<(Vector2 at, float r)> { (new Vector2(tv.x, tv.z), 14f) };
            var mat = AssetDatabase.LoadAssetAtPath<Material>(TexturedMaterials.PathFor("FarCity"));
            int houses = 0, tris = 0;
            for (int side = 0; side < 4; side++)
            {
                var far = new FarMesh();
                bool south = side == 1;
                foreach (var (d0, d1) in south ? new[] { (62f, 96f) } : new[] { (66f, 100f), (118f, 150f), (168f, 228f) })
                {
                    float reach = side == 0 ? Half + d1 : Half + 24f;                  // углы закрывает северный ряд
                    for (float t = -reach + R(0f, 14f); t < reach;)
                    {
                        string kind = south || rng.NextDouble() < 0.14 ? FarLow[rng.Next(FarLow.Length)] : FarTall[rng.Next(FarTall.Length)];
                        var mesh = AssetDatabase.LoadAssetAtPath<Mesh>($"{Folder}/SM_Far_{kind}.fbx");
                        if (!mesh) { Debug.LogError($"[FarCity] нет SM_Far_{kind}.fbx"); return row; }
                        float w = mesh.bounds.size.x, r = Mathf.Max(w, mesh.bounds.size.z) * 0.5f;
                        var (pos, yaw) = OnSide(side, t + w / 2f, Half + R(d0, d1));
                        bool turned = kind.StartsWith("Panel9") && rng.NextDouble() < 0.3;  // часть домов стоит торцом к нам — видна мозаика
                        t += w + R(9f, 26f);
                        var at = new Vector2(pos.x, pos.z);
                        if (taken.Any(x => (x.at - at).sqrMagnitude < (x.r + r) * (x.r + r) * 0.8f)) continue;
                        taken.Add((at, r));
                        float k = R(0.82f, 1.06f);
                        var tint = rng.Next(4) switch { 0 => new Color(1f, 0.93f, 0.82f), 1 => new Color(0.90f, 0.95f, 1f), 2 => new Color(1f, 0.89f, 0.84f), _ => Color.white } * k;
                        tint.a = (houses % 250 + 1) / 255f;
                        far.Add(mesh, Matrix4x4.TRS(pos, Quaternion.Euler(0f, yaw + (turned ? 90f : 0f) + R(-9f, 9f), 0f), Vector3.one), tint);
                        houses++;
                    }
                }
                var go = new GameObject("Far_" + "NSEW"[side], typeof(MeshFilter), typeof(MeshRenderer));
                go.transform.SetParent(row, false);
                go.GetComponent<MeshFilter>().sharedMesh = far.Save($"{FarFolder}/M_Far_{"NSEW"[side]}.asset");
                var mr = go.GetComponent<MeshRenderer>();
                mr.sharedMaterial = mat; mr.shadowCastingMode = ShadowCastingMode.Off; mr.receiveShadows = false;
                mr.lightProbeUsage = LightProbeUsage.Off; mr.reflectionProbeUsage = ReflectionProbeUsage.Off;
                tris += far.Triangles;
            }
            if (rep != null) rep.Backdrop += houses;
            Debug.Log($"[FarCity] домов {houses}, треугольников {tris}, мешей 4");
            return row;
        }

        /// <summary>Пересобрать только дальние дома в готовой сцене (без GenerateAll и перезапекания света).</summary>
        [MenuItem("Tools/Posht/Art/Rebuild Far City")]
        public static void RebuildFarCity()
        {
            TexturedMaterials.Build();
            var scene = UnityEditor.SceneManagement.EditorSceneManager.OpenScene("Assets/_Project/Scenes/Chorsu.unity");
            var old = Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None).FirstOrDefault(t => t.name == "Backdrop_Row3");
            if (!old) { Debug.LogError("[FarCity] в сцене нет Backdrop_Row3"); return; }
            var root = old.parent;
            Object.DestroyImmediate(old.gameObject);
            var row = FarCity(root, new ChorsuArtDresser.Report());
            foreach (var r in row.GetComponentsInChildren<Renderer>(true)) r.shadowCastingMode = ShadowCastingMode.Off;
            Debug.Log("[FarCity] " + ChorsuSurfaceDresser.Apply(row.gameObject));      // телебашне — материал города, как при полной сборке
            UnityEditor.SceneManagement.EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();
        }

        /// <summary>Копилка вершин: место, нормаль, фасад, номер комнаты, оттенок и номер дома.</summary>
        sealed class FarMesh
        {
            readonly List<Vector3> _v = new(), _n = new(); readonly List<Vector2> _uv = new(), _cell = new(); readonly List<Color> _c = new(); readonly List<int> _t = new();
            public int Triangles => _t.Count / 3;

            public void Add(Mesh m, Matrix4x4 at, Color c)
            {
                using var data = MeshUtility.AcquireReadOnlyMeshData(m);                 // читает и меш без Read/Write
                var d = data[0]; int from = _v.Count, n = d.vertexCount;
                using var v = new Unity.Collections.NativeArray<Vector3>(n, Unity.Collections.Allocator.Temp);
                using var no = new Unity.Collections.NativeArray<Vector3>(n, Unity.Collections.Allocator.Temp);
                using var u0 = new Unity.Collections.NativeArray<Vector2>(n, Unity.Collections.Allocator.Temp);
                using var u1 = new Unity.Collections.NativeArray<Vector2>(n, Unity.Collections.Allocator.Temp);
                d.GetVertices(v); d.GetNormals(no); d.GetUVs(0, u0);
                if (d.HasVertexAttribute(VertexAttribute.TexCoord1)) d.GetUVs(1, u1); else Debug.LogError($"[FarCity] у {m.name} нет второго UV");
                for (int i = 0; i < n; i++) { _v.Add(at.MultiplyPoint3x4(v[i])); _n.Add(at.MultiplyVector(no[i]).normalized); _uv.Add(u0[i]); _cell.Add(u1[i]); _c.Add(c); }
                for (int s = 0; s < d.subMeshCount; s++)
                {
                    using var t = new Unity.Collections.NativeArray<int>(d.GetSubMesh(s).indexCount, Unity.Collections.Allocator.Temp);
                    d.GetIndices(t, s);
                    foreach (int i in t) _t.Add(from + i);
                }
            }

            public Mesh Save(string path)
            {
                GreyboxPalette.EnsureFolder(FarFolder);
                var m = AssetDatabase.LoadAssetAtPath<Mesh>(path);
                bool isNew = !m;
                if (isNew) m = new Mesh();
                m.Clear(); m.name = System.IO.Path.GetFileNameWithoutExtension(path);
                m.SetVertices(_v); m.SetNormals(_n); m.SetUVs(0, _uv); m.SetUVs(1, _cell); m.SetColors(_c); m.SetTriangles(_t, 0); m.RecalculateBounds();
                if (isNew) AssetDatabase.CreateAsset(m, path); else EditorUtility.SetDirty(m);
                return m;
            }
        }

        // сторона периметра (как в ChorsuGreyboxBuilder.BuildPerimeter): 0 — север (+Z), 1 — юг, 2 — восток (+X), 3 — запад
        static float Along(int side, Vector3 v) => side < 2 ? v.x : v.z;
        static float Width(int side, Vector3 s) => side < 2 ? s.x : s.z;

        /// <summary>Точка на стороне: t — вдоль стороны, dist — от центра карты наружу; yaw — фасад (+Z модели) внутрь.</summary>
        static (Vector3 pos, float yaw) OnSide(int side, float t, float dist) => side switch
        {
            0 => (new Vector3(t, 0, dist), 180f),
            1 => (new Vector3(t, 0, -dist), 0f),
            2 => (new Vector3(dist, 0, t), -90f),
            _ => (new Vector3(-dist, 0, t), 90f),
        };

        /// <summary>Плоскость 10×10 (сетка и UV как у примитива Plane) с квадратным вырезом ±cut метров посередине.
        /// Имя меша — договор с App/HallStairs: по нему он понимает, что проём уже открыт, и кладёт камень на ступени.</summary>
        static Mesh GroundWithHole(float scale, float cut)
        {
            const string path = "Assets/_Project/Scenes/Chorsu/Backdrop_Ground_Cut.asset";
            // вырезы: квадрат под залом и лестница метро
            var metro = ChorsuMetroBuilder.Hole(ChorsuGreyboxBuilder.MetroPavilion);
            var holes = new[] { new Rect(-cut / scale, -cut / scale, 2 * cut / scale, 2 * cut / scale), new Rect(metro.x / scale, metro.y / scale, metro.width / scale, metro.height / scale) };
            var xs = new System.Collections.Generic.SortedSet<float>(); var zs = new System.Collections.Generic.SortedSet<float>();
            for (int i = -5; i <= 5; i++) { xs.Add(i); zs.Add(i); }
            foreach (var h in holes) { xs.Add(h.xMin); xs.Add(h.xMax); zs.Add(h.yMin); zs.Add(h.yMax); }
            var X = xs.ToList(); var Z = zs.ToList();
            int w = X.Count;
            var v = new System.Collections.Generic.List<Vector3>(); var uv = new System.Collections.Generic.List<Vector2>(); var t = new System.Collections.Generic.List<int>();
            foreach (float z in Z) foreach (float x in X) { v.Add(new Vector3(x, 0f, z)); uv.Add(new Vector2(0.5f - x / 10f, 0.5f - z / 10f)); }
            for (int j = 0; j + 1 < Z.Count; j++)
                for (int i = 0; i + 1 < w; i++)
                {
                    var mid = new Vector2((X[i] + X[i + 1]) / 2f, (Z[j] + Z[j + 1]) / 2f);
                    if (holes.Any(h => h.Contains(mid))) continue;
                    int a = j * w + i, b = a + 1, c = a + w, d = c + 1;
                    t.AddRange(new[] { a, c, b, b, c, d });
                }
            var m = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            bool isNew = !m;
            if (isNew) m = new Mesh();
            m.Clear(); m.name = "Backdrop_Ground_Cut";
            m.SetVertices(v); m.SetUVs(0, uv); m.SetTriangles(t, 0);
            m.RecalculateNormals(); m.RecalculateTangents(); m.RecalculateBounds();
            if (isNew) AssetDatabase.CreateAsset(m, path); else EditorUtility.SetDirty(m);
            return m;
        }
    }
}
