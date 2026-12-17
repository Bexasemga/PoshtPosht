using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace Posht.EditorTools.Art
{
    /// <summary>
    /// Этап 1 визуального брифа: проверка импорта моделей из Blender + тестовая сцена StyleTest и её снимок.
    /// batchmode: -executeMethod Posht.EditorTools.Art.ArtImportCheck.RunBatch (код выхода 1 при ошибках).
    /// </summary>
    public static class ArtImportCheck
    {
        const string Models = "Assets/_Project/Art/Models";
        const string ScenePath = "Assets/_Project/Scenes/Dev/StyleTest.unity";
        const string ShotPath = "Screenshots/StyleTest_Unity.png";

        static readonly List<string> Fails = new();
        static readonly List<string> Report = new();

        public static void RunBatch()
        {
            bool ok = Run();
            EditorApplication.Exit(ok ? 0 : 1);
        }

        [MenuItem("Tools/Posht/Art/Validate Art Import + StyleTest")]
        public static bool Run()
        {
            Fails.Clear();
            Report.Clear();
            PaletteMaterials.Build();
            AssetDatabase.ImportAsset(Models, ImportAssetOptions.ImportRecursive | ImportAssetOptions.ForceUpdate);

            CheckAxis();
            CheckSize("Products/SM_Melon_V0.fbx", new Vector3(0.24f, 0.24f, 0.30f), 0.05f); // круглая «гуляби» (этап 6)
            CheckSize("Products/SM_Watermelon_V0.fbx", new Vector3(0.3f, 0.3f, 0.37f), 0.05f);
            CheckSize("Products/SM_Pomegranate_V0.fbx", new Vector3(0.095f, 0.11f, 0.095f), 0.03f);
            CheckSize("Cart/SM_Cart_Wheel.fbx", new Vector3(0.1f, 0.5f, 0.5f), 0.03f);
            CheckCart();
            CheckHero();
            CheckMaterialsAndLods();
            BuildStyleTestScene();

            foreach (var r in Report) Debug.Log("[ArtCheck] " + r);
            foreach (var f in Fails) Debug.LogError("[ArtCheck] FAIL " + f);
            Debug.Log(Fails.Count == 0 ? "[ArtCheck] PASS" : $"[ArtCheck] FAILED {Fails.Count}");
            return Fails.Count == 0;
        }

        static GameObject Load(string rel)
        {
            var go = AssetDatabase.LoadAssetAtPath<GameObject>($"{Models}/{rel}");
            if (go == null) Fails.Add($"нет модели {rel}");
            return go;
        }

        static Bounds MeshBounds(GameObject go, string lodSuffix = "_LOD0")
        {
            var b = new Bounds();
            bool init = false;
            foreach (var mf in go.GetComponentsInChildren<MeshFilter>(true))
            {
                if (mf.name.Contains("_LOD") && !mf.name.EndsWith(lodSuffix)) continue;
                var m = mf.sharedMesh;
                var t = mf.transform;
                foreach (var corner in Corners(m.bounds))
                {
                    var p = go.transform.InverseTransformPoint(t.TransformPoint(corner));
                    if (!init) { b = new Bounds(p, Vector3.zero); init = true; }
                    else b.Encapsulate(p);
                }
            }
            return b;
        }

        static IEnumerable<Vector3> Corners(Bounds b)
        {
            for (int i = 0; i < 8; i++)
                yield return b.center + Vector3.Scale(b.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
        }

        static void CheckAxis()
        {
            var go = Load("_Test/SM_AxisTest.fbx");
            if (!go) return;
            foreach (var t in go.GetComponentsInChildren<Transform>())
                if (Quaternion.Angle(t.localRotation, Quaternion.identity) > 0.5f || (t.localScale - Vector3.one).sqrMagnitude > 1e-4f)
                    Fails.Add($"AxisTest: {t.name} поворот {t.localEulerAngles} масштаб {t.localScale} (ожидались нули/единицы)");
            var b = MeshBounds(go);
            Report.Add($"AxisTest bounds min {b.min} max {b.max}");
            if (b.max.z < 0.85f) Fails.Add($"AxisTest: остриё не в +Z (max.z={b.max.z:F2})");
            if (b.max.x < 0.55f || b.min.x < -0.15f) Fails.Add($"AxisTest: красная метка не на +X (x {b.min.x:F2}..{b.max.x:F2})");
            if (b.max.y < 0.5f) Fails.Add($"AxisTest: верх не +Y (max.y={b.max.y:F2})");
        }

        static void CheckSize(string rel, Vector3 expected, float tol)
        {
            var go = Load(rel);
            if (!go) return;
            var s = MeshBounds(go).size;
            Report.Add($"{rel} size {s.x:F3}×{s.y:F3}×{s.z:F3}");
            for (int i = 0; i < 3; i++)
                if (Mathf.Abs(s[i] - expected[i]) > tol) Fails.Add($"{rel}: размер {s} ≠ ожидаемому {expected}");
        }

        static void CheckCart()
        {
            var go = Load("Cart/SM_Cart_Body.fbx");
            if (!go) return;
            var b = MeshBounds(go);
            Report.Add($"Cart body bounds min {b.min} max {b.max}");
            // CartRigFactory: хват на y 0.85, z -1.22; перед платформы z 0.65; платформа на 0.5
            if (Mathf.Abs(b.min.z - (-1.25f)) > 0.06f || Mathf.Abs(b.max.z - 0.66f) > 0.06f) Fails.Add("Cart: длина не совпадает с физикой");
            if (b.max.y < 0.84f || b.max.y > 0.95f) Fails.Add($"Cart: высота хвата {b.max.y:F2} (ожидалось ~0.87)");
            if (b.min.y > 0.22f || b.min.y < 0.15f) Fails.Add($"Cart: низ ножек {b.min.y:F2} (ожидалось ~0.2)");
        }

        static void CheckHero()
        {
            string path = $"{Models}/Characters/SK_Hero.fbx";
            var go = Load("Characters/SK_Hero.fbx");
            if (!go) return;
            var avatar = AssetDatabase.LoadAllAssetsAtPath(path).OfType<Avatar>().FirstOrDefault();
            if (avatar == null || !avatar.isValid || !avatar.isHuman) Fails.Add("Hero: Humanoid-аватар не создан/невалиден");
            else Report.Add("Hero: Humanoid avatar OK");
            var smr = go.GetComponentInChildren<SkinnedMeshRenderer>();
            if (!smr) { Fails.Add("Hero: нет SkinnedMeshRenderer"); return; }
            var b = smr.sharedMesh.bounds;
            Report.Add($"Hero mesh bounds {b.min}..{b.max}, bones {smr.bones.Length}, tris {smr.sharedMesh.triangles.Length / 3}");
            if (Mathf.Abs(b.max.y - 1.8f) > 0.08f || Mathf.Abs(b.min.y) > 0.05f) Fails.Add($"Hero: рост {b.min.y:F2}..{b.max.y:F2} (ожидалось 0..~1.8)");
        }

        static void CheckMaterialsAndLods()
        {
            foreach (var guid in AssetDatabase.FindAssets("t:Model", new[] { Models }))
            {
                string p = AssetDatabase.GUIDToAssetPath(guid);
                var go = AssetDatabase.LoadAssetAtPath<GameObject>(p);
                int tris = 0;
                foreach (var r in go.GetComponentsInChildren<Renderer>(true))
                {
                    foreach (var m in r.sharedMaterials)
                    {
                        string mp = m ? AssetDatabase.GetAssetPath(m) : "";
                        if (!mp.StartsWith(PaletteMaterials.Folder)) Fails.Add($"{p}: {r.name} — материал не из палитры ({(m ? m.name : "null")})");
                    }
                    var mesh = r is SkinnedMeshRenderer s ? s.sharedMesh : r.GetComponent<MeshFilter>()?.sharedMesh;
                    if (mesh && !(r.name.Contains("_LOD") && !r.name.EndsWith("_LOD0"))) tris += mesh.triangles.Length / 3;
                }
                bool hasLodNames = go.GetComponentsInChildren<Renderer>(true).Any(r => r.name.EndsWith("_LOD1"));
                if (hasLodNames && !go.GetComponent<LODGroup>()) Fails.Add($"{p}: есть _LOD1, но LODGroup не создан");
                Report.Add($"{Path.GetFileName(p)}: LOD0 tris {tris}{(go.GetComponent<LODGroup>() ? ", LODGroup" : "")}");
            }
        }

        // ------------------------------------------------------------------ тестовая сцена
        static GameObject Place(string rel, Vector3 pos, float yaw = 0, Transform parent = null)
        {
            var src = AssetDatabase.LoadAssetAtPath<GameObject>($"{Models}/{rel}");
            if (!src) return null;
            var go = (GameObject)PrefabUtility.InstantiatePrefab(src);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localRotation = Quaternion.Euler(0, yaw, 0);
            return go;
        }

        static void BuildStyleTestScene()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(ScenePath)!);
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            // мостовая — шахматка из плиток 1.2 м
            var light = AssetDatabase.LoadAssetAtPath<Material>(PaletteMaterials.PathFor("PaveLight"));
            var dark = AssetDatabase.LoadAssetAtPath<Material>(PaletteMaterials.PathFor("PaveDark"));
            var ground = new GameObject("Ground").transform;
            const float t = 1.2f;
            for (int i = -6; i < 6; i++)
            for (int j = -6; j < 60; j++)
            {
                var q = GameObject.CreatePrimitive(PrimitiveType.Quad);
                Object.DestroyImmediate(q.GetComponent<Collider>());
                q.transform.SetParent(ground, false);
                q.transform.localPosition = new Vector3((i + 0.5f) * t, 0, (j + 0.5f) * t);
                q.transform.localRotation = Quaternion.Euler(90, 0, 0);
                q.transform.localScale = Vector3.one * t;
                q.GetComponent<MeshRenderer>().sharedMaterial = ((i + j) & 1) == 0 ? light : dark;
            }

            // ряды прилавков по обе стороны (как в Blender-превью)
            var stalls = new GameObject("Stalls").transform;
            for (int side = -1; side <= 1; side += 2)
            for (int i = 0; i < 8; i++)
            {
                float z = -(2.0f - i * 2.45f + (side > 0 ? 0.6f : 0f));
                Place("Stalls/SM_Stall_Fruit_A.fbx", new Vector3(-side * 3.3f, 0, z), side < 0 ? -90 : 90, stalls);
            }

            // тачка + 6 дынь в слотах + герой позади
            var cart = new GameObject("Cart").transform;
            Place("Cart/SM_Cart_Body.fbx", Vector3.zero, 0, cart);
            Place("Cart/SM_Cart_Wheel.fbx", new Vector3(-0.48f, 0.25f, 0.1f), 0, cart);
            Place("Cart/SM_Cart_Wheel.fbx", new Vector3(0.48f, 0.25f, 0.1f), 0, cart);
            int k = 0;
            foreach (float z in new[] { 0.4f, 0f, -0.4f })
            foreach (float x in new[] { -0.2f, 0.2f })
            {
                bool water = k is 0 or 3 or 4;
                Place(water ? $"Products/SM_Watermelon_V{k % 2}.fbx" : $"Products/SM_Melon_V{k % 2}.fbx",
                      new Vector3(x, water ? 0.65f : 0.618f, z), (k * 37) % 30 - 15, cart);
                k++;
            }
            Place("Characters/SK_Hero.fbx", new Vector3(0, 0, -1.62f));

            // свет 07:35: тёплое низкое солнце спереди-справа, тени к камере
            var sunGo = new GameObject("Sun");
            var sun = sunGo.AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.color = new Color(1f, 0.86f, 0.68f);
            sun.intensity = 1.7f;
            sun.shadows = LightShadows.Soft;
            sunGo.transform.rotation = Quaternion.LookRotation(new Vector3(0.45f, -0.42f, -0.8f));
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.55f, 0.68f, 0.85f);
            RenderSettings.ambientEquatorColor = new Color(0.72f, 0.66f, 0.58f);
            RenderSettings.ambientGroundColor = new Color(0.45f, 0.38f, 0.3f);
            RenderSettings.skybox = AssetDatabase.GetBuiltinExtraResource<Material>("Default-Skybox.mat");
            RenderSettings.sun = sun;

            // камера игрового кадра (как в Blender-превью)
            var camGo = new GameObject("Main Camera") { tag = "MainCamera" };
            var cam = camGo.AddComponent<Camera>();
            cam.fieldOfView = 45.7f;
            cam.nearClipPlane = 0.1f;
            cam.farClipPlane = 400f;
            camGo.transform.position = new Vector3(1.05f, 3.0f, -5.4f);
            camGo.transform.LookAt(new Vector3(-0.45f, 0.85f, 6.5f));

            EditorSceneManager.SaveScene(scene, ScenePath);

            // снимок
            Directory.CreateDirectory("Screenshots");
            const int w = 1672, h = 941;
            var rt = new RenderTexture(w, h, 24) { antiAliasing = 4 };
            cam.targetTexture = rt;
            // batchmode: SRP Batcher при ручном Camera.Render путает константы материалов — снимаем без него
            var urp = GraphicsSettings.currentRenderPipeline as UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset;
            bool batcher = urp != null && urp.useSRPBatcher;
            if (urp != null) urp.useSRPBatcher = false;
            cam.Render();
            if (urp != null) urp.useSRPBatcher = batcher;
            RenderTexture.active = rt;
            var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            tex.Apply();
            File.WriteAllBytes(ShotPath, tex.EncodeToPNG());
            RenderTexture.active = null;
            cam.targetTexture = null;
            Object.DestroyImmediate(rt);
            Report.Add($"StyleTest: сцена {ScenePath}, снимок {ShotPath}");
        }
    }
}
