using System.Collections.Generic;
using System.IO;
using System.Linq;
using Posht.EditorTools.Generators;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace Posht.EditorTools.Art
{
    /// <summary>
    /// Этап 4: проверка персонажей и анимаций + сцена-витрина CharacterShowcase и снимки Screenshots/Characters_*.png.
    /// Проверяет: Humanoid-аватары всех SK_*, рост, наличие и зацикливание клипов, контроллер,
    /// и что после ретаргета (клип героя на чужом аватаре) ступни стоят на земле.
    /// batchmode: -executeMethod Posht.EditorTools.Art.CharacterArtCheck.RunBatch
    /// </summary>
    public static class CharacterArtCheck
    {
        const string Chars = "Assets/_Project/Art/Models/Characters";
        const string ScenePath = "Assets/_Project/Scenes/Dev/CharacterShowcase.unity";

        public static readonly string[] Roster =
            { "Hero", "SaidAka", "FruitSeller", "SpiceSeller", "Opa", "Student", "Tourist", "Restaurateur", "BuyerM", "BuyerF", "Porter", "Elder", "Kelin", "Aka",
              "Boy", "Girl", "Granny", "Granny2", "Businessman", "Youth", "YoungWoman", "ElderWhite", "Uncle", "Worker", "Hipster", "Vendor2",
              "Dorvoz", "Smith", "Boy2" };

        // какой клип показывать каждому персонажу на витрине (по роли)
        static readonly Dictionary<string, string> RoleClip = new()
        {
            ["Hero"] = "PushCart", ["SaidAka"] = "Talk", ["FruitSeller"] = "Sell", ["SpiceSeller"] = "Sell", ["Opa"] = "Idle",
            ["Student"] = "Walk", ["Tourist"] = "LookAround", ["Restaurateur"] = "Talk", ["BuyerM"] = "PickUp",
            ["BuyerF"] = "Walk", ["Porter"] = "CarryBox", ["Elder"] = "Idle", ["Kelin"] = "WalkSoft", ["Aka"] = "Haggle",
            ["Boy"] = "Run", ["Girl"] = "Dance", ["Granny"] = "WalkOld", ["Granny2"] = "Refuse", ["Businessman"] = "Phone", ["Youth"] = "Walk",
            ["YoungWoman"] = "WalkSoft", ["ElderWhite"] = "Greet", ["Uncle"] = "Haggle", ["Worker"] = "CarryBox", ["Hipster"] = "SitBench", ["Vendor2"] = "Arrange",
            ["Dorvoz"] = "Greet", ["Smith"] = "Idle", ["Boy2"] = "Run",
        };

        static readonly List<string> Fails = new();
        static readonly List<string> Report = new();

        public static void RunBatch() => EditorApplication.Exit(Run() ? 0 : 1);

        [MenuItem("Tools/Posht/Art/Validate Characters + Showcase")]
        public static bool Run()
        {
            Fails.Clear();
            Report.Clear();
            PaletteMaterials.BuildAndFixModels();
            AssetDatabase.ImportAsset(Chars, ImportAssetOptions.ImportRecursive | ImportAssetOptions.ForceUpdate);

            var models = new Dictionary<string, GameObject>();
            foreach (var n in Roster)
            {
                var path = $"{Chars}/SK_{n}.fbx";
                var go = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (go == null) { Fails.Add($"нет SK_{n}.fbx"); continue; }
                var av = AssetDatabase.LoadAllAssetsAtPath(path).OfType<Avatar>().FirstOrDefault();
                if (av == null || !av.isValid || !av.isHuman) Fails.Add($"{n}: Humanoid-аватар невалиден");
                models[n] = go;
            }

            var clips = new Dictionary<string, AnimationClip>();
            foreach (var c in CharacterAnimatorBuilder.ClipNames)
            {
                var clip = CharacterAnimatorBuilder.LoadClip(c);
                if (clip == null) { Fails.Add($"нет клипа {c}"); continue; }
                bool wantLoop = System.Array.IndexOf(ArtImportPostprocessor.OneShotClips, c) < 0;
                if (!clip.isHumanMotion) Fails.Add($"{c}: клип не Humanoid");
                if (clip.isLooping != wantLoop) Fails.Add($"{c}: loop={clip.isLooping}, ожидалось {wantLoop}");
                if (clip.length < 0.3f) Fails.Add($"{c}: длина {clip.length:0.00} с");
                clips[c] = clip;
                Report.Add($"клип {c}: {clip.length:0.00} с, loop={clip.isLooping}");
            }

            var ac = CharacterAnimatorBuilder.Build();
            if (ac == null) Fails.Add("Animator Controller не собран");

            if (Fails.Count == 0) BuildShowcase(models, clips, ac);

            foreach (var r in Report) Debug.Log("[CharCheck] " + r);
            foreach (var f in Fails) Debug.LogError("[CharCheck] FAIL " + f);
            Debug.Log(Fails.Count == 0 ? "[CharCheck] PASS" : $"[CharCheck] FAILED {Fails.Count}");
            return Fails.Count == 0;
        }

        static void BuildShowcase(Dictionary<string, GameObject> models, Dictionary<string, AnimationClip> clips, RuntimeAnimatorController ac)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(ScenePath)!);
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            Ground();
            Sun();

            // ряд 1: весь ростер, каждый в своей «роли»; модели смотрят в +Z, камера — на +Z
            var row1 = new GameObject("Roster").transform;
            for (int i = 0; i < Roster.Length; i++)
            {
                string n = Roster[i];
                if (!models.TryGetValue(n, out var m)) continue;
                var go = Spawn(m, new Vector3((i % 13 - 6) * 1.0f, 0, i / 13 * 2.4f), 0, row1, ac);
                Pose(go, clips["Idle"], 0f, n, checkFeet: true); // проверка ступней на позе покоя (ретаргет)
                Pose(go, clips[RoleClip[n]], 0.3f, n);
            }

            // ряд 2: все 9 клипов на одном персонаже (Student — ретаргет на чужой аватар), в профиль
            var row2 = new GameObject("Clips").transform;
            var names = CharacterAnimatorBuilder.ClipNames;
            for (int i = 0; i < names.Length; i++)
            {
                var go = Spawn(models["Student"], new Vector3((i - 10.5f) * 0.95f, 0, -4f), 90, row2, ac);
                go.name = "Clip_" + names[i];
                Pose(go, clips[names[i]], 0.3f, "Student/" + names[i]);
            }

            var camGo = new GameObject("Main Camera") { tag = "MainCamera" };
            var cam = camGo.AddComponent<Camera>();
            cam.fieldOfView = 40;
            cam.nearClipPlane = 0.1f;
            cam.farClipPlane = 200;
            EditorSceneManager.SaveScene(UnityEngine.SceneManagement.SceneManager.GetActiveScene(), ScenePath);

            Directory.CreateDirectory("Screenshots");
            Shot(cam, "_warmup", Vector3.up, Vector3.forward); // первый рендер в batchmode — до готовности шейдеров
            File.Delete("Screenshots/_warmup.png");
            Shot(cam, "Characters_01_roster", new Vector3(0, 2.6f, 11.5f), new Vector3(0, 0.8f, 1f));
            Shot(cam, "Characters_02_clips", new Vector3(0, 1.6f, -14.5f), new Vector3(0, 0.85f, -4f));
            Shot(cam, "Characters_03_close", new Vector3(-3.3f, 1.6f, 5.0f), new Vector3(-3.8f, 1.25f, 2.4f));
            Report.Add($"витрина {ScenePath}: {Roster.Length} персонажей + {names.Length} клипов");
        }

        static GameObject Spawn(GameObject model, Vector3 pos, float yaw, Transform parent, RuntimeAnimatorController ac)
        {
            var go = (GameObject)PrefabUtility.InstantiatePrefab(model, parent);
            go.transform.SetPositionAndRotation(pos, Quaternion.Euler(0, yaw, 0));
            var anim = go.GetComponent<Animator>() ?? go.AddComponent<Animator>();
            anim.runtimeAnimatorController = ac;
            anim.applyRootMotion = false;
            return go;
        }

        /// <summary>Поставить персонажа в позу клипа (кадр = доля длины) через AnimationMode — работает и в batchmode.</summary>
        static void Pose(GameObject go, AnimationClip clip, float phase, string label, bool checkFeet = false)
        {
            var anim = go.GetComponent<Animator>();
            var pos = go.transform.position;
            var rot = go.transform.rotation;
            var hand = anim.GetBoneTransform(HumanBodyBones.RightHand);
            var bones = go.GetComponentsInChildren<Transform>();
            Vector3 handBefore = hand ? hand.position : Vector3.zero;
            anim.Rebind();
            // штатное сэмплирование редактора (поддерживает Humanoid-ретаргет); после StopAnimationMode
            // свойства откатываются — поэтому запоминаем вычисленную позу и ставим её обратно
            AnimationMode.StartAnimationMode();
            AnimationMode.BeginSampling();
            AnimationMode.SampleAnimationClip(go, clip, clip.length * phase);
            AnimationMode.EndSampling();
            var snap = bones.Select(b => (b, b.localPosition, b.localRotation)).ToArray();
            AnimationMode.StopAnimationMode();
            foreach (var (b, lp, lr) in snap) { b.localPosition = lp; b.localRotation = lr; }
            go.transform.SetPositionAndRotation(pos, rot);
            if (hand && clip.name != "Idle" && clip.name != "LookAround" && (hand.position - handBefore).magnitude < 0.02f)
                Fails.Add($"{label}: поза клипа {clip.name} не применилась");

            if (!checkFeet) return;
            float minY = float.MaxValue;
            var baked = new Mesh();
            foreach (var smr in go.GetComponentsInChildren<SkinnedMeshRenderer>())
            {
                smr.BakeMesh(baked, true);
                var m = smr.transform.localToWorldMatrix;
                foreach (var v in baked.vertices) minY = Mathf.Min(minY, m.MultiplyPoint3x4(v).y);
            }
            Object.DestroyImmediate(baked);
            if (minY < -0.06f || minY > 0.08f) Fails.Add($"{label}: ступни на высоте {minY:0.000} м (ожидалось ~0)");
            else Report.Add($"{label}: ступни {minY:0.000} м — OK");
        }

        static void Ground()
        {
            var light = AssetDatabase.LoadAssetAtPath<Material>(PaletteMaterials.PathFor("PaveLight"));
            var dark = AssetDatabase.LoadAssetAtPath<Material>(PaletteMaterials.PathFor("PaveDark"));
            var ground = new GameObject("Ground").transform;
            const float t = 1.2f;
            for (int i = -10; i < 10; i++)
            for (int j = -8; j < 8; j++)
            {
                var q = GameObject.CreatePrimitive(PrimitiveType.Quad);
                Object.DestroyImmediate(q.GetComponent<Collider>());
                q.transform.SetParent(ground, false);
                q.transform.localPosition = new Vector3((i + 0.5f) * t, 0, (j + 0.5f) * t);
                q.transform.localRotation = Quaternion.Euler(90, 0, 0);
                q.transform.localScale = Vector3.one * t;
                q.GetComponent<MeshRenderer>().sharedMaterial = ((i + j) & 1) == 0 ? light : dark;
            }
        }

        static void Sun()
        {
            var sunGo = new GameObject("Sun");
            var sun = sunGo.AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.color = new Color(1f, 0.86f, 0.68f);
            sun.intensity = 1.7f;
            sun.shadows = LightShadows.Soft;
            sunGo.transform.rotation = Quaternion.LookRotation(new Vector3(-0.45f, -0.5f, -0.75f));
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.55f, 0.68f, 0.85f);
            RenderSettings.ambientEquatorColor = new Color(0.72f, 0.66f, 0.58f);
            RenderSettings.ambientGroundColor = new Color(0.45f, 0.38f, 0.3f);
            RenderSettings.skybox = AssetDatabase.GetBuiltinExtraResource<Material>("Default-Skybox.mat");
            RenderSettings.sun = sun;
        }

        static void Shot(Camera cam, string name, Vector3 pos, Vector3 look)
        {
            const int W = 1600, H = 900;
            cam.transform.position = pos;
            cam.transform.LookAt(look);
            var rt = new RenderTexture(W, H, 24) { antiAliasing = 4 };
            var tex = new Texture2D(W, H, TextureFormat.RGB24, false);
            cam.targetTexture = rt;
            cam.Render();
            RenderTexture.active = rt;
            tex.ReadPixels(new Rect(0, 0, W, H), 0, 0);
            tex.Apply();
            File.WriteAllBytes(Path.Combine("Screenshots", name + ".png"), tex.EncodeToPNG());
            RenderTexture.active = null;
            cam.targetTexture = null;
            Object.DestroyImmediate(rt);
            Object.DestroyImmediate(tex);
        }
    }
}
