using System.Collections.Generic;
using System.IO;
using Posht.Core;
using Posht.EditorTools.Generators;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering;

namespace Posht.EditorTools.Art
{
    /// <summary>
    /// Проверка этапа 2 (архитектура Чорсу): перегенерирует Chorsu.unity с арт-слоем и проверяет, что
    /// видимое совпадает с физикой — проходы купола и метро свободны и для коллайдеров, и для моделей,
    /// стены барабана в модели стоят там же, где коллайдеры (±0.15 м), маршруты NavMesh от метро целы.
    /// Затем снимает кадры (игровая камера у метро, портал, интерьер, метро, общий план) в Screenshots/.
    /// Batch: -executeMethod Posht.EditorTools.Art.ChorsuArtCheck.RunBatch (код выхода 1 при ошибках).
    /// </summary>
    public static class ChorsuArtCheck
    {
        const int ProbeLayer = 31; // временный слой для коллайдера-зонда модели
        static readonly List<string> Fails = new();
        static readonly List<string> Report = new();

        static readonly Vector3[] PathTargets =
        {
            new(0, 0, 0), new(17.7f, 0, 17.7f), new(-75, 0, 70), new(-80, 1.2f, 99), new(75, 0.15f, 52), new(-40, 0, -50),
        };

        public static void RunBatch() => EditorApplication.Exit(Run() ? 0 : 1);

        [MenuItem("Tools/Posht/Art/Validate Chorsu Scene + Screenshots")]
        public static bool Run()
        {
            Fails.Clear();
            Report.Clear();
            ChorsuSceneGenerator.GenerateChorsu();
            var scene = EditorSceneManager.OpenScene(ChorsuSceneGenerator.ChorsuScenePath, OpenSceneMode.Single);

            CheckDome();
            CheckMetro();
            CheckPaths();
            CountScene();
            Shoot();
            EditorSceneManager.MarkSceneDirty(scene); // проверки не сохраняем

            foreach (var r in Report) Debug.Log("[ChorsuArtCheck] " + r);
            foreach (var f in Fails) Debug.LogError("[ChorsuArtCheck] FAIL " + f);
            Debug.Log(Fails.Count == 0 ? "[ChorsuArtCheck] PASS" : $"[ChorsuArtCheck] FAILED {Fails.Count}");
            return Fails.Count == 0;
        }

        // ================================================================= геометрия
        /// <summary>Временный MeshCollider из LOD0 модели (на слое-зонде), чтобы спрашивать физику о видимой геометрии.</summary>
        static GameObject Probe(string modelPath, Vector3 pos)
        {
            var src = AssetDatabase.LoadAssetAtPath<GameObject>(modelPath);
            if (src == null) { Fails.Add($"нет модели {modelPath}"); return null; }
            Mesh lod0 = null;
            foreach (var mf in src.GetComponentsInChildren<MeshFilter>(true))
                if (mf.name.EndsWith("_LOD0")) lod0 = mf.sharedMesh;
            if (lod0 == null) { Fails.Add($"{modelPath}: нет _LOD0"); return null; }
            var go = new GameObject("ArtProbe") { layer = ProbeLayer };
            go.transform.position = pos;
            go.AddComponent<MeshCollider>().sharedMesh = lod0;
            Physics.SyncTransforms();
            return go;
        }

        static void CheckDome()
        {
            var probe = Probe(ChorsuArtDresser.DomeModel, Vector3.zero);
            if (probe == null) return;
            int env = 1 << ProjectLayers.Environment, art = 1 << ProbeLayer;
            float r = ChorsuGreyboxBuilder.DomeRadius;

            // 1) Проходы: коробка 6.4 x 3.9 (высота) x 5 м сквозь каждый портал свободна и от коллайдеров, и от модели
            foreach (float a in new[] { 0f, 90f, 180f, 270f })
            {
                var rot = Quaternion.Euler(0, a, 0);
                var c = rot * Vector3.forward * (r + 1f) + Vector3.up * 2.05f;
                var half = new Vector3(3.2f, 1.95f, 2.5f);
                if (Physics.CheckBox(c, half, rot, env, QueryTriggerInteraction.Ignore))
                    Fails.Add($"портал {a}: проход занят коллайдером: {string.Join(", ", System.Linq.Enumerable.Select(Physics.OverlapBox(c, half, rot, env, QueryTriggerInteraction.Ignore), x => $"{x.name} {x.bounds.center} {x.bounds.size}"))}");
                if (Physics.CheckBox(c, half, rot, art, QueryTriggerInteraction.Ignore))
                    Fails.Add($"портал {a}: проход перекрыт видимой моделью");
            }

            // 2) Стены барабана: луч снаружи к центру на высоте 2 м — модель и коллайдер на одном радиусе
            int rays = 0, bad = 0;
            float worst = 0;
            for (int i = 0; i < 72; i++)
            {
                float a = i * 5f + 2.5f;
                float toCardinal = Mathf.Abs(Mathf.DeltaAngle(a, Mathf.Round(a / 90f) * 90f));
                if (toCardinal < 12f) continue; // сектора порталов
                var dir = Quaternion.Euler(0, a, 0) * Vector3.forward;
                var from = dir * (r + 6f) + Vector3.up * 2f;
                bool hc = Physics.Raycast(from, -dir, out var hitC, 12f, env, QueryTriggerInteraction.Ignore);
                bool ha = Physics.Raycast(from, -dir, out var hitA, 12f, art, QueryTriggerInteraction.Ignore);
                rays++;
                if (!hc || !ha) { bad++; Fails.Add($"барабан {a}°: луч не попал (коллайдер {hc}, модель {ha})"); continue; }
                float d = Mathf.Abs(hitC.distance - hitA.distance);
                worst = Mathf.Max(worst, d);
                if (d > 0.15f) { bad++; Fails.Add($"барабан {a}°: модель и коллайдер расходятся на {d:F2} м"); }
            }
            Report.Add($"купол: 4 прохода проверены, стены барабана — {rays} лучей, худшее расхождение {worst:F3} м");

            // 3) Изнутри: луч от центра наружу на высоте 1 м тоже упирается в модель (нет «дыр»)
            int holes = 0;
            for (int i = 0; i < 36; i++)
            {
                float a = i * 10f + 5f;
                if (Mathf.Abs(Mathf.DeltaAngle(a, Mathf.Round(a / 90f) * 90f)) < 12f) continue;
                var dir = Quaternion.Euler(0, a, 0) * Vector3.forward;
                if (!Physics.Raycast(dir * (r - 6f) + Vector3.up, dir, 12f, art, QueryTriggerInteraction.Ignore)) holes++;
            }
            if (holes > 0) Fails.Add($"купол: изнутри {holes} лучей проходят сквозь модель барабана (нет внутренней стены)");
            Object.DestroyImmediate(probe);
        }

        static void CheckMetro()
        {
            var c = ChorsuArtDresser.MetroCenter;
            var probe = Probe(ChorsuArtDresser.MetroModel, c);
            if (probe == null) return;
            // вход с юга: проход 4.2 м между парапетами, 2 м высоты, над верхними ступенями
            var center = c + new Vector3(0, 1.05f, -3.2f);
            var half = new Vector3(2.1f, 0.95f, 1.8f);
            if (Physics.CheckBox(center, half, Quaternion.identity, 1 << ProbeLayer, QueryTriggerInteraction.Ignore))
                Fails.Add("метро: вход перекрыт видимой моделью (колонны/знак?)");
            if (Physics.CheckBox(center, half, Quaternion.identity, 1 << ProjectLayers.Environment, QueryTriggerInteraction.Ignore))
                Fails.Add("метро: вход перекрыт коллайдером");
            Report.Add("метро: вход свободен");
            Object.DestroyImmediate(probe);
        }

        static void CheckPaths()
        {
            var spawn = Object.FindAnyObjectByType<Posht.Gameplay.World.PlayerSpawnPoint>();
            if (spawn == null) { Fails.Add("нет PlayerSpawnPoint"); return; }
            var path = new NavMeshPath();
            int ok = 0;
            foreach (var t in PathTargets)
            {
                if (!NavMesh.SamplePosition(t, out var hit, 2f, NavMesh.AllAreas)) { Fails.Add($"путь: {t} не на NavMesh"); continue; }
                NavMesh.CalculatePath(spawn.transform.position, hit.position, NavMesh.AllAreas, path);
                if (path.status != NavMeshPathStatus.PathComplete) Fails.Add($"путь от метро до {t}: {path.status}, цель {hit.position}, дошли до {(path.corners.Length > 0 ? path.corners[^1] : Vector3.zero)}");
                else ok++;
            }
            Report.Add($"NavMesh: {ok}/{PathTargets.Length} маршрутов от метро целы (с деревьями и арт-слоем)");
        }

        static void CountScene()
        {
            var art = GameObject.Find("Chorsu_Greybox/Art_Chorsu");
            if (art == null) { Fails.Add("в сцене нет Art_Chorsu — арт не наложен"); return; }
            int renderers = 0;
            foreach (var r in art.GetComponentsInChildren<Renderer>(true)) renderers++;
            Report.Add($"арт-слой: {renderers} рендереров (с учётом LOD-копий)");
        }

        // ================================================================= снимки
        static void Shoot()
        {
            var spawn = Object.FindAnyObjectByType<Posht.Gameplay.World.PlayerSpawnPoint>();
            var shots = new List<(string, Vector3, Vector3, float)>();
            if (spawn != null)
            {
                // игровая камера: орбита 5.5 м, наклон 15°, цель — CameraTarget на 1.5 м (ChorsuGameplayRigBuilder)
                var target = spawn.transform.position + Vector3.up * 1.5f;
                float yaw = spawn.transform.eulerAngles.y;
                var camPos = target + Quaternion.Euler(15f, yaw, 0) * new Vector3(0, 0, -5.5f);
                shots.Add(("Chorsu_01_hero_spawn", camPos, target + spawn.transform.forward * 10f + Vector3.up * 1.5f, 55f));
            }
            shots.Add(("Chorsu_02_portal_north", new Vector3(7, 1.9f, 52), new Vector3(0, 5.5f, 37), 55f));
            shots.Add(("Chorsu_03_inside", new Vector3(0, 2.2f, 27), new Vector3(0, 7.5f, -10), 60f));
            shots.Add(("Chorsu_04_metro", new Vector3(32, 2.0f, 90), new Vector3(25, 3f, 105), 50f));
            shots.Add(("Chorsu_05_overview", new Vector3(75, 45, 125), new Vector3(0, 8, 0), 50f));
            shots.Add(("Chorsu_07_fruit_aisle", new Vector3(49, 1.75f, 32.5f), new Vector3(68, 1.1f, 32.5f), 55f));
            shots.Add(("Chorsu_08_dome_ring", new Vector3(10, 1.8f, 12), new Vector3(-6, 1.2f, 20), 55f));
            shots.Add(("Chorsu_06_houses", new Vector3(40, 2.0f, 112), new Vector3(20, 6f, 140), 55f));

            Directory.CreateDirectory("Screenshots");
            var go = new GameObject("ShotCam");
            var cam = go.AddComponent<Camera>();
            cam.nearClipPlane = 0.1f;
            cam.farClipPlane = 800f;
            const int w = 1600, h = 900;
            var rt = new RenderTexture(w, h, 24) { antiAliasing = 4 };
            var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
            cam.targetTexture = rt;
            var urp = GraphicsSettings.currentRenderPipeline as UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset;
            bool batcher = urp != null && urp.useSRPBatcher;
            if (urp != null) urp.useSRPBatcher = false; // batchmode + ручной Render: без SRP Batcher (см. DEVLOG этапа 1)
            foreach (var (name, pos, look, fov) in shots)
            {
                go.transform.position = pos;
                go.transform.LookAt(look);
                cam.fieldOfView = fov;
                cam.Render();
                RenderTexture.active = rt;
                tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
                tex.Apply();
                File.WriteAllBytes(Path.Combine("Screenshots", name + ".png"), tex.EncodeToPNG());
            }
            if (urp != null) urp.useSRPBatcher = batcher;
            RenderTexture.active = null;
            cam.targetTexture = null;
            Object.DestroyImmediate(go);
            Object.DestroyImmediate(rt);
            Object.DestroyImmediate(tex);
            Report.Add($"снимки: {shots.Count} в Screenshots/Chorsu_*.png");
        }
    }
}
