using System.IO;
using System.Linq;
using Posht.EditorTools.Generators;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace Posht.EditorTools.Tools
{
    /// <summary>
    /// Снимает контрольные кадры сцены Chorsu с нескольких точек в папку Screenshots/ (в git не попадает).
    /// Удобно для визуальной проверки после перегенерации, в том числе в batchmode.
    /// </summary>
    public static class SceneCapture
    {
        const string OutDir = "Screenshots";

        static readonly (string name, Vector3 pos, Vector3 lookAt)[] Views =
        {
            ("01_overview",      new Vector3(120, 90, 150),  new Vector3(0, 0, 0)),
            ("02_metro_spawn",   new Vector3(25, 2.2f, 92),  new Vector3(0, 6, 0)),
            ("03_dome_inside",   new Vector3(0, 1.7f, 32),   new Vector3(0, 3, 0)),
            ("04_fruit_rows",    new Vector3(40, 3f, 38),    new Vector3(80, 1, 50)),
            ("05_kukeldash",     new Vector3(10, 4f, -70),   new Vector3(0, 8, -110)),
            ("06_wholesale",     new Vector3(-40, 8f, 55),   new Vector3(-75, 0, 85)),
            ("09_donkey_street", new Vector3(80.5f, 2.4f, 20.5f), new Vector3(86, 0.7f, 16.5f)),
            ("13_wholesale_ground", new Vector3(-62, 2.2f, 52), new Vector3(-80, 4, 120)),
            ("14_horizon_west",     new Vector3(-112, 2.2f, 40), new Vector3(-160, 6, 70)),
            ("15_wholesale_rows",  new Vector3(-124, 2.0f, 44), new Vector3(-125, 1.2f, 75)),
            ("16_bakhcha",         new Vector3(-62, 2.4f, 33), new Vector3(-90, 0.6f, 40)),
            ("17_food_court",      new Vector3(-48, 2.2f, 70), new Vector3(-34, 1.2f, 86)),
            ("18_bargain_closeup", new Vector3(-125.5f, 1.7f, 64), new Vector3(-117.5f, 1.0f, 69)),
            ("11_top_wholesale", new Vector3(-70, 150, 79.9f), new Vector3(-70, 0, 80)),
            ("12_top_map",       new Vector3(0, 330, -0.1f),   new Vector3(0, 0, 0)),
            ("10_wholesale_transport", new Vector3(-40, 3.5f, 66), new Vector3(-48, 0.8f, 74)),
            ("19_road_grime",      new Vector3(40, 1.7f, 131), new Vector3(52, 0, 136)),
            ("20_dome_floor",      new Vector3(6, 1.6f, -2),   new Vector3(9, 0, 6)),
            ("22_hall_floor",      new Vector3(0, 1.7f, 33),   new Vector3(0, 1.2f, 8)),
            ("23_hall_counters",   new Vector3(16, 1.7f, 4),   new Vector3(24, 1.0f, 14)),
            ("24_hall_gallery",    new Vector3(3, 6.2f, -30),  new Vector3(0, 3.5f, 10)),
            ("25_service_gate",    new Vector3(10.3f, 1.7f, 25.5f), new Vector3(12.7f, 1.7f, 31f)),
            ("26_turret_outside",  new Vector3(52f, 12f, 21f), new Vector3(36f, 10f, 15f)),
            ("27_hall_counters_in", new Vector3(10f, 1.7f, 2f), new Vector3(13f, 1.1f, 7f)),
            ("28_stair_top", new Vector3(0f, 2.2f, 5.5f), new Vector3(0f, -2f, 14f)),
            ("29_stair_mid", new Vector3(0f, -1.2f, 10.5f), new Vector3(0f, -3f, 14.5f)),
            ("30_basement_ring", new Vector3(-2f, -2.2f, 16.5f), new Vector3(6f, -2.4f, 16f)),
            ("31_hall_meat_close", new Vector3(8f, 1.8f, 12f), new Vector3(11f, 1.3f, 17f)),
            ("33_gallery_goods", new Vector3(0f, 6.0f, -20f), new Vector3(0f, 5.2f, -33f)),
            ("34_gallery_kinds", new Vector3(-6f, 5.9f, 24f), new Vector3(-12f, 5.4f, 33.5f)),
            ("35_hall_people", new Vector3(4f, 1.7f, -9f), new Vector3(4f, 1.4f, -20f)),
            ("44_lanterns_stairs", new Vector3(3.5f, 1.7f, -4f), new Vector3(0f, 0.8f, -12f)),
            ("45_lanterns_gallery", new Vector3(-4f, 1.7f, 22f), new Vector3(0f, 3.8f, 33f)),
            ("46_lanterns_pavilion", new Vector3(0f, 1.7f, -12f), new Vector3(0f, 3.6f, -3f)),
            ("47_lanterns_portal", new Vector3(0f, 1.7f, 24f), new Vector3(0f, 2.0f, 34f)),
            ("48_walkway_close", new Vector3(1.2f, 1.7f, 12f), new Vector3(0f, 0.0f, 20f)),
            ("49_walkway_far", new Vector3(0f, 1.7f, 12f), new Vector3(0f, 0.8f, 32f)),
            ("50_basin", new Vector3(3.2f, 3.0f, -5.0f), new Vector3(0f, 1.0f, 0f)),
            ("51_hall_people", new Vector3(6.8f, 1.7f, 16.4f), new Vector3(16f, 1.4f, 12f)),
            ("52_hall_people2", new Vector3(-6.8f, 1.7f, -16.4f), new Vector3(-16f, 1.4f, -12f)),
            ("43_oculus", new Vector3(10f, 1.7f, -10f), new Vector3(0f, 22f, 0f)),
            ("42_central_column", new Vector3(0f, 1.7f, -13f), new Vector3(0f, 6f, 0f)),
            ("40_basement_people", new Vector3(15.7f, -2.3f, -2.7f), new Vector3(16.2f, -2.5f, 6.5f)),
            ("41_hall_lamps", new Vector3(-4f, 1.7f, -8f), new Vector3(-4f, 2.4f, -20f)),
            ("39_hall_floor_light", new Vector3(-6f, 2.6f, -14f), new Vector3(6f, 0.3f, 4f)),
            ("38_hall_haze_side", new Vector3(-15f, 1.7f, -3f), new Vector3(8f, 7f, 6f)),
            ("37_hall_beams", new Vector3(0f, 1.7f, -4f), new Vector3(8f, 11f, 12f)),
            ("36_hall_floor_low", new Vector3(-3f, 0.9f, 12f), new Vector3(-8f, 0.1f, 20f)),
            ("32_hall_wide", new Vector3(0f, 3.5f, 6f), new Vector3(14f, 1.5f, 20f)),
            ("21_road_east",       new Vector3(131, 1.7f, -20), new Vector3(136, 0, -8)),
        };

        /// <summary>Один запуск: пересборка сцены и кадры (графика нужна, без -nographics).</summary>
        public static void GenerateAndCapture()
        {
            foreach (var g in AssetDatabase.FindAssets("t:Model", new[] { "Assets/_Project/Art/Models/Stalls" }))   // пороги LOD прилавков изменены
            {
                var ap = AssetDatabase.GUIDToAssetPath(g);
                if (ap.Contains("SM_HallCounter_") || ap.Contains("SM_GalleryCounter_")) AssetDatabase.ImportAsset(ap, ImportAssetOptions.ForceUpdate);
            }
            ChorsuSceneGenerator.GenerateAll();
            Capture();
        }

        /// <summary>Только переимпорт моделей прилавков и кадры, без пересборки сцены (минуты вместо десяти).</summary>
        public static void ReimportAndCapture()
        {
            foreach (var g in AssetDatabase.FindAssets("t:Model", new[] { "Assets/_Project/Art/Models/Stalls" }))
            {
                var ap = AssetDatabase.GUIDToAssetPath(g);
                if (ap.Contains("SM_HallCounter_") || ap.Contains("SM_GalleryCounter_")) AssetDatabase.ImportAsset(ap, ImportAssetOptions.ForceUpdate);
            }
            Capture();
        }

        /// <summary>Диагностика «ряби» на прилавках: один и тот же кадр при выключенных SSAO / тенях / постобработке.</summary>
        public static void DiagnoseDither()
        {
            EditorSceneManager.OpenScene(ChorsuSceneGenerator.ChorsuScenePath, OpenSceneMode.Single);
            Directory.CreateDirectory(OutDir);
            Shader.SetGlobalVector("_PoshtSunColor", new Vector4(1f, 0.92f, 0.75f, 1f));
            Shader.SetGlobalVector("_PoshtSunDir", new Vector4(0.35f, 0.8f, 0.3f, 0f));
            Shader.SetGlobalVector("_PoshtHorizon", new Vector4(0.62f, 0.72f, 0.85f, 1f));
            var go = new GameObject("DiagCam");
            var cam = go.AddComponent<Camera>();
            cam.fieldOfView = 60; cam.farClipPlane = 800;
            var data = cam.GetUniversalAdditionalCameraData();
            var rt = new RenderTexture(1280, 720, 24);
            var tex = new Texture2D(1280, 720, TextureFormat.RGB24, false);
            cam.targetTexture = rt;
            go.transform.position = new Vector3(-3f, 0.9f, 12f);
            go.transform.LookAt(new Vector3(-8f, 0.1f, 20f));
            var ssao = new System.Collections.Generic.List<ScriptableRendererFeature>();
            foreach (var d in AssetDatabase.FindAssets("t:UniversalRendererData"))
            {
                var rd = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(AssetDatabase.GUIDToAssetPath(d));
                foreach (var f in rd.rendererFeatures) if (f is ScreenSpaceAmbientOcclusion) ssao.Add(f);
            }
            Debug.Log($"[Diag] SSAO-фич {ssao.Count}, активных {ssao.FindAll(f => f.isActive).Count}");
            void Shot(string name, bool noSsao, bool noShadows, bool noPost)
            {
                var was = ssao.ConvertAll(f => f.isActive);
                for (int i = 0; i < ssao.Count; i++) if (noSsao) ssao[i].SetActive(false);
                data.renderShadows = !noShadows; data.renderPostProcessing = !noPost;
                cam.Render(); cam.Render();
                RenderTexture.active = rt;
                tex.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0); tex.Apply();
                File.WriteAllBytes(Path.Combine(OutDir, "diag_" + name + ".png"), tex.EncodeToPNG());
                for (int i = 0; i < ssao.Count; i++) ssao[i].SetActive(was[i]);
                data.renderShadows = true; data.renderPostProcessing = true;
            }
            Shot("a_default", false, false, false);
            Shot("b_noSsao", true, false, false);
            Shot("c_noShadows", false, true, false);
            Shot("d_noPost", false, false, true);
            Shot("e_after", false, false, false);
            RenderTexture.active = null; cam.targetTexture = null;
            Object.DestroyImmediate(go); Object.DestroyImmediate(rt); Object.DestroyImmediate(tex);
            AssetDatabase.SaveAssets();
        }

        static void Call(object o, string method) =>
            o.GetType().GetMethod(method, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public)?.Invoke(o, null);

        /// <summary>POSHT_VIEWS="имя:x,y,z>x,y,z;…" — свои точки съёмки вместо обычного набора.</summary>
        static System.Collections.Generic.List<(string, Vector3, Vector3)> ParseViews(string custom)
        {
            var views = new System.Collections.Generic.List<(string, Vector3, Vector3)>();
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            Vector3 V(string t) { var f = t.Split(','); return new Vector3(float.Parse(f[0], inv), float.Parse(f[1], inv), float.Parse(f[2], inv)); }
            foreach (var item in custom.Split(';'))
            {
                var head = item.Split(':'); if (head.Length != 2) continue;
                var pp = head[1].Split('>');
                views.Add((head[0].Trim(), V(pp[0]), V(pp[1])));
            }
            return views;
        }

        static string ArgAfter(string key)
        {
            return System.Environment.GetEnvironmentVariable("POSHT_" + key.TrimStart('-').ToUpperInvariant());   // -nightTag → POSHT_NIGHTTAG
        }

        /// <summary>
        /// Кадры зала в заданное время суток (аргументы: -nightTag до|после, -nightMinutes 1320). Имитирует то, что в игре делают DayCycle,
        /// NightLights, DomeDaylight и HallLighting. Сцену и материалы не сохраняет — запускать отдельно от генерации.
        /// </summary>
        public static void NightCapture()
        {
            string tag = ArgAfter("-nightTag") ?? "night";
            float minutes = float.TryParse(ArgAfter("-nightMinutes"), out var mm) ? mm : 22 * 60;
            EditorSceneManager.OpenScene(ChorsuSceneGenerator.ChorsuScenePath, OpenSceneMode.Single);
            Directory.CreateDirectory(OutDir);
            Posht.App.LodFadeFix.Apply();
            var go = new GameObject("NightCam");
            var cam = go.AddComponent<Camera>();
            cam.farClipPlane = 800; cam.fieldOfView = 60;
            var day = Object.FindAnyObjectByType<Posht.Graphics.DayCycle>();
            if (day) { day.Minutes = () => minutes; day.Apply(); }
            float rainK = float.TryParse(System.Environment.GetEnvironmentVariable("POSHT_RAIN"), out var rk) ? rk : 0f;
            Shader.SetGlobalFloat("_PoshtRain", rainK);
            var grade = new Posht.Graphics.DayGrade(); grade.Init();
            if (day && grade.Ready) grade.Update(day.Elevation, day.Night, Mathf.Clamp01(day.Overcast + rainK));
            Debug.Log($"[NightCapture] grade {(grade.Ready ? "включён" : "НЕТ Volume")}");
            Debug.Log($"[NightCapture] {tag} t={minutes}: день {(day ? "есть" : "НЕТ")}, ночь {(day ? day.Night : -1):0.00}, высота солнца {(day ? day.Elevation : 0):0.0}");
            var rt = new RenderTexture(1280, 720, 24);
            var tex = new Texture2D(1280, 720, TextureFormat.RGB24, false);
            cam.targetTexture = rt;
            var nl = Object.FindAnyObjectByType<Posht.Graphics.NightLights>();
            var look = new (string, Vector3, Vector3)[]
            {
                ("hall_wide", new Vector3(-6f, 2.6f, -14f), new Vector3(6f, 0.8f, 4f)),
                ("hall_up",   new Vector3(0f, 1.7f, -4f), new Vector3(8f, 11f, 12f)),
                ("hall_centre", new Vector3(0f, 1.7f, -13f), new Vector3(0f, 6f, 0f)),
                ("hall_meat", new Vector3(-3f, 1.7f, 9f), new Vector3(-3f, 1.4f, 21f)),
                ("pavilion", new Vector3(0f, 1.7f, -12f), new Vector3(0f, 3.6f, -3f)),
                ("oculus", new Vector3(0f, 1.7f, -9f), new Vector3(0f, 20f, 0f)),
                ("sky", new Vector3(0f, 1.7f, 48f), new Vector3(0f, 22f, 90f)),
                ("street", new Vector3(0f, 1.7f, 46f), new Vector3(0f, 2.0f, 80f)),
                ("gallery", new Vector3(-4f, 1.7f, 22f), new Vector3(0f, 3.8f, 33f)),
                ("stairs", new Vector3(3.5f, 1.7f, -4f), new Vector3(0f, 0.8f, -12f)),
                ("basement", new Vector3(15.7f, -2.3f, -2.7f), new Vector3(16.2f, -2.5f, 6.5f)),
                ("counters", new Vector3(12f, 2.0f, -20f), new Vector3(-4f, 1.5f, 8f)),
                ("portal", new Vector3(0f, 1.7f, 44f), new Vector3(0f, 2.5f, 20f)),
                ("flora1", new Vector3(-60f, 1.7f, 112f), new Vector3(-40f, 2.5f, 128f)),
                ("flora2", new Vector3(20f, 1.7f, 108f), new Vector3(55f, 2.5f, 128f)),
                ("flora3", new Vector3(0f, 1.7f, -108f), new Vector3(-25f, 2.5f, -127f)),
                ("house1", new Vector3(-20f, 1.7f, 128f), new Vector3(-20f, 4f, 139f)),
                ("house2", new Vector3(40f, 1.7f, 130f), new Vector3(34f, 4f, 139f)),
            };
            var custom = System.Environment.GetEnvironmentVariable("POSHT_VIEWS");
            var metro = Posht.App.MetroStation.Install(cam, null, null);      // станция под павильоном: лампы и поезд ставит игра
            foreach (var (name, pos, tgt) in string.IsNullOrEmpty(custom) ? look : ParseViews(custom).ToArray())
            {
                go.transform.position = pos; go.transform.LookAt(tgt);
                if (day) day.Apply();
                if (nl) { nl.Init(cam, day); Call(nl, "LateUpdate"); }
                foreach (var d in Object.FindObjectsByType<Posht.Graphics.DomeDaylight>(FindObjectsInactive.Include)) Call(d, "Update");
                foreach (var h in Object.FindObjectsByType<Posht.Graphics.HallLighting>(FindObjectsInactive.Include)) Call(h, "Update");
                foreach (var pb in Object.FindObjectsByType<Posht.Graphics.ProbeScenarioBlend>(FindObjectsInactive.Include)) pb.Apply(Shader.GetGlobalVector("_PoshtSunColor"), Shader.GetGlobalFloat("_PoshtNight"));
                foreach (var ps in Object.FindObjectsByType<ParticleSystem>(FindObjectsInactive.Include)) if (ps.name == "FX_OculusRain") { ps.Simulate(2.4f, true, true); }
                if (metro) { metro.Preview(8f); }
                for (int rr = 0; rr < 5; rr++) cam.Render();   // смесь сценариев проб подтягивается за несколько кадров
                RenderTexture.active = rt;
                tex.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0); tex.Apply();
                File.WriteAllBytes(Path.Combine(OutDir, $"night_{tag}_{name}.png"), tex.EncodeToPNG());
            }
            RenderTexture.active = null; cam.targetTexture = null;
            Object.DestroyImmediate(go); Object.DestroyImmediate(rt); Object.DestroyImmediate(tex);
        }

        /// <summary>
        /// Кинематографичные кадры (2.39:1, 2560×1072, MSAA ×4): низкие ракурсы, разное время суток и погода, у каждого своё поле зрения.
        /// Файлы — Screenshots/cinema/cine_NN_имя.png. Сцену не сохраняет (как NightCapture): запускать отдельно от генерации.
        /// </summary>
        public static void CinematicCapture()
        {
            EditorSceneManager.OpenScene(ChorsuSceneGenerator.ChorsuScenePath, OpenSceneMode.Single);
            string dir = Path.Combine(OutDir, "cinema");
            Directory.CreateDirectory(dir);
            Posht.App.LodFadeFix.Apply();
            var go = new GameObject("CineCam");
            var cam = go.AddComponent<Camera>();
            {   // постобработка (тонмаппинг, bloom, виньетка) — как у игровой камеры
                var cd = cam.GetUniversalAdditionalCameraData();
                cd.renderPostProcessing = true; cd.renderShadows = true; cd.antialiasing = AntialiasingMode.None;
            }
            cam.farClipPlane = 900; cam.nearClipPlane = 0.08f;
            var day = Object.FindAnyObjectByType<Posht.Graphics.DayCycle>();
            var grade = new Posht.Graphics.DayGrade(); grade.Init();
            const int W = 2560, H = 1072;
            var rt = new RenderTexture(W, H, 24) { antiAliasing = 4 };
            var tex = new Texture2D(W, H, TextureFormat.RGB24, false);
            cam.targetTexture = rt;
            var nl = Object.FindAnyObjectByType<Posht.Graphics.NightLights>();
            // имя, позиция, цель, поле зрения, минуты суток, дождь
            var shots = new (string, Vector3, Vector3, float, float, float)[]
            {
                ("hall_golden", new Vector3(0f, 1.1f, -23f), new Vector3(0f, 5.5f, 0f), 52f, 1050f, 0f),
                ("dome_beams", new Vector3(7f, 0.7f, -11f), new Vector3(-1f, 15f, 6f), 68f, 540f, 0f),
                ("pavilion_night", new Vector3(0f, 1.2f, -13.5f), new Vector3(0f, 3.9f, -2f), 44f, 1320f, 0f),
                ("chandelier_night", new Vector3(0f, 1.3f, -0.5f), new Vector3(0f, 4.0f, 6.5f), 36f, 1320f, 0f),
                ("portal_dusk", new Vector3(0f, 1.4f, 9f), new Vector3(0f, 2.4f, 44f), 46f, 1090f, 0f),
                ("gallery_dusk", new Vector3(-12f, 5.7f, 27f), new Vector3(2f, 3.2f, -2f), 58f, 1110f, 0f),
                ("hall_rain", new Vector3(-6f, 2.4f, -14f), new Vector3(6f, 1.0f, 4f), 55f, 780f, 0.9f),
                ("basement", new Vector3(15.7f, -2.3f, -2.7f), new Vector3(16.2f, -2.5f, 6.5f), 50f, 780f, 0f),
                ("dome_outside_night", new Vector3(0f, 1.6f, 62f), new Vector3(0f, 9f, 0f), 40f, 1230f, 0f),
                ("hall_noon_wide", new Vector3(12f, 2.0f, -20f), new Vector3(-4f, 3.0f, 8f), 62f, 780f, 0f),
                ("aisle_morning", new Vector3(6.8f, 1.5f, 16.4f), new Vector3(16f, 1.6f, 12f), 50f, 520f, 0f),
                ("column_golden", new Vector3(4.5f, 0.8f, -6f), new Vector3(0f, 5.5f, 0f), 48f, 1060f, 0f),
            };
            int n = 0;
            foreach (var (name, pos, tgt, fov, minutes, rain) in shots)
            {
                n++;
                float mm = minutes;
                if (day) { day.Minutes = () => mm; day.Apply(); }
                Shader.SetGlobalFloat("_PoshtRain", rain);
                if (day && grade.Ready) grade.Update(day.Elevation, day.Night, Mathf.Clamp01(day.Overcast + rain));
                go.transform.position = pos; go.transform.LookAt(tgt);
                cam.fieldOfView = Mathf.Rad2Deg * 2f * Mathf.Atan(Mathf.Tan(fov * Mathf.Deg2Rad / 2f) * (16f / 9f) / ((float)W / H)) * 1f;   // fov задан для 16:9 по вертикали
                if (day) day.Apply();
                if (nl) { nl.Init(cam, day); Call(nl, "LateUpdate"); }
                foreach (var d in Object.FindObjectsByType<Posht.Graphics.DomeDaylight>(FindObjectsInactive.Include)) Call(d, "Update");
                foreach (var h in Object.FindObjectsByType<Posht.Graphics.HallLighting>(FindObjectsInactive.Include)) Call(h, "Update");
                foreach (var pb in Object.FindObjectsByType<Posht.Graphics.ProbeScenarioBlend>(FindObjectsInactive.Include)) pb.Apply(Shader.GetGlobalVector("_PoshtSunColor"), Shader.GetGlobalFloat("_PoshtNight"));
                foreach (var ps in Object.FindObjectsByType<ParticleSystem>(FindObjectsInactive.Include)) if (ps.name == "FX_OculusRain") ps.Simulate(2.4f, true, true);
                for (int rr = 0; rr < 5; rr++) cam.Render();   // смесь сценариев проб подтягивается за несколько кадров
                RenderTexture.active = rt;
                tex.ReadPixels(new Rect(0, 0, W, H), 0, 0); tex.Apply();
                File.WriteAllBytes(Path.Combine(dir, $"cine_{n:00}_{name}.png"), tex.EncodeToPNG());
            }
            RenderTexture.active = null; cam.targetTexture = null;
            Object.DestroyImmediate(go); Object.DestroyImmediate(rt); Object.DestroyImmediate(tex);
        }

        static Transform FindOff(string path)
        {
            var parts = path.Split('/');
            var r = UnityEngine.SceneManagement.SceneManager.GetActiveScene().GetRootGameObjects().Select(g => g.transform)
                .SelectMany(t => t.GetComponentsInChildren<Transform>(true)).FirstOrDefault(t => t.name == parts[0]);
            foreach (var p in parts.Skip(1)) r = r ? r.Find(p) : null;
            if (!r) Debug.LogWarning("[SceneCapture] нет группы " + path);
            return r;
        }

        [MenuItem("Tools/Posht/Capture Chorsu Screenshots")]
        public static void Capture()
        {
            var scene = EditorSceneManager.OpenScene(ChorsuSceneGenerator.ChorsuScenePath, OpenSceneMode.Single);
            Directory.CreateDirectory(OutDir);
            foreach (var lg0 in Object.FindObjectsByType<LODGroup>(FindObjectsInactive.Exclude))
                if (lg0.name.StartsWith("SM_HallCounter_")) { Debug.Log($"[SceneCapture] LOD {lg0.name}: fadeMode={lg0.fadeMode}, lods={lg0.lodCount}, width={lg0.GetLODs()[0].fadeTransitionWidth}"); break; }
            // глобалы атмосферы в рантайме ставит Atmosphere; в батч-съёмке задаём дневные, иначе добавочные лучи/пыль чёрные
            Shader.SetGlobalVector("_PoshtSunColor", new Vector4(1f, 0.92f, 0.75f, 1f));
            Shader.SetGlobalVector("_PoshtSunDir", new Vector4(0.35f, 0.8f, 0.3f, 0f));
            Shader.SetGlobalVector("_PoshtHorizon", new Vector4(0.62f, 0.72f, 0.85f, 1f));
            Debug.Log($"[SceneCapture] LodFadeFix: {Posht.App.LodFadeFix.Apply()} групп");   // как в игре (ChorsuSceneInstaller)
            foreach (var ps in Object.FindObjectsByType<ParticleSystem>(FindObjectsInactive.Exclude))
                if (ps.name.StartsWith("Hall_")) ps.Simulate(30f, true, true);
            var go = new GameObject("CaptureCam");
            var cam = go.AddComponent<Camera>();
            cam.farClipPlane = 800;
            cam.fieldOfView = 60;
            var rt = new RenderTexture(1280, 720, 24);
            var tex = new Texture2D(1280, 720, TextureFormat.RGB24, false);
            cam.targetTexture = rt;
            var main = Camera.main;
            var views = new System.Collections.Generic.List<(string, Vector3, Vector3)>(Views);
            if (main) views.Add(("07_player_camera_start", main.transform.position, main.transform.position + main.transform.forward));
            var cart = Object.FindAnyObjectByType<Posht.Gameplay.Cart.CartPhysics>();
            if (cart)
            {
                var t = cart.transform;
                views.Add(("08_cart_melons", t.position + t.right * 2.2f + t.forward * 1.6f + Vector3.up * 1.6f, t.position + Vector3.up * 0.5f - t.forward * 0.3f));
            }
            // POSHT_VIEWS="имя:x,y,z>x,y,z;…" — только эти точки (быстрый взгляд на правку без полного набора)
            var custom = System.Environment.GetEnvironmentVariable("POSHT_VIEWS");
            if (!string.IsNullOrEmpty(custom))
            {
                views = ParseViews(custom);
            }
            foreach (var (name, pos, look) in views)
            {
                // «имя@Группа|Группа» — на время кадра включить выключенные группы сцены («[Festival]/Wedding»), людей поставить в позу
                var shown = name.Split('@').Skip(1).SelectMany(s => s.Split('|')).Select(FindOff).Where(t => t && !t.gameObject.activeSelf).ToList();
                foreach (var t in shown)
                {
                    t.gameObject.SetActive(true);
                    foreach (var an in t.GetComponentsInChildren<Animator>()) { an.Rebind(); an.Update(0.8f); }
                }
                go.transform.position = pos;
                go.transform.LookAt(look);
                cam.Render();
                foreach (var t in shown) t.gameObject.SetActive(false);
                RenderTexture.active = rt;
                tex.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0);
                tex.Apply();
                File.WriteAllBytes(Path.Combine(OutDir, name.Split('@')[0] + ".png"), tex.EncodeToPNG());
            }
            RenderTexture.active = null;
            cam.targetTexture = null;
            Object.DestroyImmediate(go);
            Object.DestroyImmediate(rt);
            Object.DestroyImmediate(tex);
            EditorSceneManager.MarkSceneDirty(scene); // не сохраняем
            Debug.Log($"[SceneCapture] Saved {views.Count} shots to {Path.GetFullPath(OutDir)}");
        }
    }
}
