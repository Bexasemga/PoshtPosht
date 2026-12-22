using System.Collections;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Posht.Core;
using Posht.Gameplay.Player;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Posht.Tests
{
    /// <summary>
    /// Этап 9: утро 07:35 в настоящей сцене Chorsu — низкое тёплое солнце с мягкими тенями, процедурное небо,
    /// туман-дымка, глобальная постобработка, запечённые отражения. Экспозиция кадра: не тёмная, без провалов и пересветов.
    /// Кадры — Screenshots/Light_*.png.
    /// </summary>
    public class LightingAtmosphereTests
    {
        [UnityTearDown]
        public IEnumerator Unload()
        {
            if (Posht.Core.Boot.GameBootstrap.Current != null)
                Object.Destroy(Posht.Core.Boot.GameBootstrap.Current.gameObject);
            var chorsu = SceneManager.GetSceneByName(SceneNames.Chorsu);
            if (chorsu.isLoaded)
            {
                SceneManager.SetActiveScene(SceneManager.CreateScene("TestEmpty"));
                yield return SceneManager.UnloadSceneAsync(chorsu);
            }
            yield return Resources.UnloadUnusedAssets();
            for (int i = 0; i < 5; i++) yield return null;
        }

        [UnityTest]
        public IEnumerator Morning0735_LooksRight()
        {
            yield return SceneManager.LoadSceneAsync(SceneNames.Chorsu, LoadSceneMode.Single);
            yield return new WaitForSeconds(1.0f);

            var sun = Object.FindObjectsByType<Light>().FirstOrDefault(l => l.type == LightType.Directional);
            Assert.NotNull(sun, "солнце");
            float elevation = Mathf.Asin(-sun.transform.forward.y) * Mathf.Rad2Deg;
            Assert.That(elevation, Is.InRange(15f, 35f), "утреннее низкое солнце → длинные тени");
            Assert.AreEqual(LightShadows.Soft, sun.shadows, "мягкие тени");
            Assert.Greater(sun.color.r, sun.color.b + 0.15f, "тёплый свет");
            Debug.Log("[Lights] " + string.Join("; ", Object.FindObjectsByType<Light>().Where(l => l.enabled && l.type != LightType.Directional).GroupBy(l => l.name + " < " + l.transform.parent?.name).Select(g => g.Key + " ×" + g.Count())));
            // игрок у метро, до купола 90 м: дневные лампы зала здесь гореть не должны (HallLighting, HallLamps, HallSun гаснут вдали)
            // единственный разрешённый — дневной луч из фонаря купола (DomeDaylight.sun), он и есть солнце внутри
            Assert.AreEqual(0, Object.FindObjectsByType<Light>().Count(l => l.enabled && l.type != LightType.Directional && l.name != "LanternSun" && l.transform.parent?.name != "Basement_Lights"),
                "нет лишних realtime-источников (только солнце, луч из фонаря купола и лампы подвала)");

            Assert.NotNull(RenderSettings.skybox, "небо");
            Assert.AreEqual("Posht/SkyClouds", RenderSettings.skybox.shader.name, "небо с облаками");
            Assert.IsTrue(RenderSettings.fog, "дымка (воздушная перспектива)");
            Assert.Greater(RenderSettings.fogEndDistance, 300f, "дымка лёгкая");

            var vol = Object.FindObjectsByType<Volume>().FirstOrDefault(v => v.isGlobal && v.sharedProfile && v.sharedProfile.Has<Tonemapping>());   // есть и второй глобальный Volume — параметры APV
            Assert.NotNull(vol, "глобальный Volume");
            Assert.IsTrue(vol.sharedProfile.Has<Tonemapping>(), "тонмаппинг");
            var cam = Camera.main;
            Assert.IsTrue(cam.GetUniversalAdditionalCameraData().renderPostProcessing, "постобработка на игровой камере");

            var probe = Object.FindObjectsByType<ReflectionProbe>().FirstOrDefault(p => p.name == "[ReflectionProbe_Market]");   // есть и живая проба LiveReflections — у неё запечённой карты нет
            Assert.NotNull(probe, "reflection probe рынка");
            Assert.NotNull(probe.customBakedTexture, "отражения запечены");

            // Экспозиция игрового кадра
            var game = Shot(cam, "Light_01_game", null);
            Exposure(game, "игровой кадр");

            var motor = Object.FindAnyObjectByType<PlayerMotor>();
            var p = motor.transform.position;
            Exposure(Shot(cam, "Light_02_overview", (p + new Vector3(30, 38, 40), new Vector3(0, 6, 0))), "общий вид");
            Exposure(Shot(cam, "Light_03_street", (p + new Vector3(-6, 1.7f, -14), p + new Vector3(-12, 1.2f, -40))), "улица");
        }

        static void Exposure(Texture2D tex, string label)
        {
            int dark = 0, blown = 0, n = 0;
            double sum = 0;
            for (int y = 0; y < tex.height; y += 6)
            for (int x = 0; x < tex.width; x += 6)
            {
                var c = tex.GetPixel(x, y);
                float l = 0.2126f * c.r + 0.7152f * c.g + 0.0722f * c.b;
                sum += l; n++;
                if (l < 0.04f) dark++;
                if (l > 0.985f) blown++;
            }
            float mean = (float)(sum / n);
            Debug.Log($"[Lighting] {label}: яркость {mean:0.00}, тёмных {dark * 100f / n:0.0}%, пересвет {blown * 100f / n:0.0}%");
            Assert.That(mean, Is.InRange(0.35f, 0.75f), $"{label}: средняя яркость");
            Assert.Less(dark / (float)n, 0.03f, $"{label}: нет чёрных провалов");
            Assert.Less(blown / (float)n, 0.03f, $"{label}: нет пересветов");
            Object.Destroy(tex);
        }

        static Texture2D Shot(Camera gameCam, string name, (Vector3 pos, Vector3 look)? view)
        {
            const int W = 1600, H = 900;
            Camera cam = gameCam;
            GameObject tmp = null;
            if (view != null)
            {
                tmp = new GameObject("ShotCam");
                cam = tmp.AddComponent<Camera>();
                cam.CopyFrom(gameCam);
                cam.GetUniversalAdditionalCameraData().renderPostProcessing = true;
                cam.fieldOfView = 50;
                tmp.transform.position = view.Value.pos;
                tmp.transform.LookAt(view.Value.look);
            }
            var rt = new RenderTexture(W, H, 24) { antiAliasing = 4 };
            var prev = cam.targetTexture;
            cam.targetTexture = rt;
            cam.Render();
            cam.Render();
            var tex = new Texture2D(W, H, TextureFormat.RGB24, false);
            RenderTexture.active = rt;
            tex.ReadPixels(new Rect(0, 0, W, H), 0, 0);
            tex.Apply();
            RenderTexture.active = null;
            cam.targetTexture = prev;
            Directory.CreateDirectory("Screenshots");
            File.WriteAllBytes(Path.Combine("Screenshots", name + ".png"), tex.EncodeToPNG());
            Object.Destroy(rt);
            if (tmp) Object.Destroy(tmp);
            return tex;
        }
    }
}
