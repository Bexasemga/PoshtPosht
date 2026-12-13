using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Posht.Core;
using Posht.Gameplay.Player;
using Posht.UI;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace Posht.Tests
{
    /// <summary>
    /// Этап 8: мобильный HUD в настоящей сцене Chorsu на трёх форматах landscape-экрана.
    /// Блоки вёрстки (HudLayoutBlock) не выходят за экран, не наезжают друг на друга и не закрывают героя.
    /// Canvas на время теста переводится в ScreenSpaceCamera и рисуется в RenderTexture нужного размера —
    /// так проверяется реальная раскладка CanvasScaler для каждого экрана. Кадры — Screenshots/HUD_*.png.
    /// </summary>
    public class HudLayoutTests
    {
        static readonly (string name, int w, int h)[] Screens =
        {
            ("HUD_01_16x9", 1920, 1080),
            ("HUD_02_19.5x9", 2340, 1080),
            ("HUD_03_4x3", 1440, 1080),
        };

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
        public IEnumerator Hud_FitsScreens_AndDoesNotCoverHero()
        {
            yield return SceneManager.LoadSceneAsync(SceneNames.Chorsu, LoadSceneMode.Single);
            yield return new WaitForSeconds(1.0f);

            var hud = Object.FindAnyObjectByType<MobileHud>();
            Assert.NotNull(hud, "HUD в сцене");
            var canvas = hud.GetComponent<Canvas>();
            var cam = Camera.main;
            var motor = Object.FindAnyObjectByType<PlayerMotor>();
            var heroRenderers = motor.GetComponentsInChildren<SkinnedMeshRenderer>().Cast<Renderer>().ToArray();
            Assert.IsNotEmpty(heroRenderers, "модель героя");

            // состав по брифу
            string[] required = { "MiniMap", "QuestPanel", "StatsPanel", "Inventory", "InfoBar", "Stick", "Btn_Action", "Btn_Posht" }; // ФОТО и ТАЧКА убраны с экрана (2026-12-13)
            var blocks = hud.GetComponentsInChildren<HudLayoutBlock>(true).Select(b => (RectTransform)b.transform).ToList();
            foreach (var r in required)
                Assert.IsTrue(blocks.Any(b => b.name == r), $"в HUD есть блок {r}");
            var texts = hud.GetComponentsInChildren<Text>(true).Select(t => t.text).ToList();
            // с Ф9 заголовок панели задания ставят заказы («УРОВЕНЬ 1 ИЗ 3» / «ЗАКАЗ 5»), без них — наставник
            Assert.IsTrue(texts.Any(t => t.Contains("ЗАДАНИЕ НАСТАВНИКА") || t.Contains("УРОВЕНЬ") || t.Contains("ЗАКАЗ")), "панель задания");
            Assert.IsTrue(texts.Any(t => t.Contains("Саид-ака") || t.Contains("Карим-ака")), "текст задания"); // с Ф9 — «Карим-ака даёт заказ…»
            Assert.IsTrue(texts.Any(t => t.StartsWith("07:3")), "часы показывают ~07:35 на старте (идут 0.5 мин/с)");
            Assert.IsTrue(texts.Any(t => t == "Утро"), "время суток");
            Assert.IsTrue(texts.Any(t => t.Contains("сум")), "сумы");
            Assert.IsTrue(texts.Any(t => t == "9"), "в инвентаре 9 дынь (полная тачка: 6 + 3 горкой)");

            // мини-карта следует за игроком: центр окна — позиция игрока
            var map = hud.GetComponentInChildren<HudMiniMap>().GetComponentInChildren<RawImage>();
            Assert.NotNull(map.texture, "запечённая текстура мини-карты");
            var c = map.uvRect.center * 320f + new Vector2(-160f, -170f);
            Assert.Less(Vector2.Distance(c, new Vector2(motor.transform.position.x, motor.transform.position.z)), 1.5f, "мини-карта центрирована на игроке");

            // снимки — как на телефоне: подсказки клавиатуры там нет
            var hint = hud.transform.Find("SafeArea/KeyboardHint");
            if (hint) hint.gameObject.SetActive(false);
            canvas.renderMode = RenderMode.ScreenSpaceCamera;
            canvas.worldCamera = cam;
            canvas.planeDistance = cam.nearClipPlane + 0.05f;

            var report = new List<string>();
            foreach (var (name, w, h) in Screens)
            {
                var rt = new RenderTexture(w, h, 24) { antiAliasing = 4 };
                cam.targetTexture = rt;
                yield return null;
                yield return null;
                Canvas.ForceUpdateCanvases();
                cam.Render();
                Save(rt, name);

                var screen = new Rect(0, 0, w, h);
                var hero = ScreenRect(cam, heroRenderers);
                report.Add($"{name}: герой {Fmt(hero)}");
                var rects = blocks.Where(b => b.gameObject.activeInHierarchy).Select(b => (b.name, r: UiRect(cam, b))).ToList();
                foreach (var (n, r) in rects)
                {
                    report.Add($"  {n} {Fmt(r)}");
                    Assert.IsTrue(r.xMin >= -1 && r.yMin >= -1 && r.xMax <= w + 1 && r.yMax <= h + 1, $"{name}: {n} {Fmt(r)} выходит за экран {w}×{h}");
                    Assert.IsFalse(Shrink(r, 2).Overlaps(hero), $"{name}: {n} {Fmt(r)} закрывает героя {Fmt(hero)}");
                }
                for (int i = 0; i < rects.Count; i++)
                for (int j = i + 1; j < rects.Count; j++)
                    Assert.IsFalse(Shrink(rects[i].r, 2).Overlaps(Shrink(rects[j].r, 2)),
                        $"{name}: {rects[i].name} наезжает на {rects[j].name}");
                cam.targetTexture = null;
                Object.Destroy(rt);
            }
            Debug.Log("[HudLayout]\n" + string.Join("\n", report));
        }

        static Rect UiRect(Camera cam, RectTransform rt)
        {
            var corners = new Vector3[4];
            rt.GetWorldCorners(corners);
            return Bounds2D(corners.Select(p => (Vector2)cam.WorldToScreenPoint(p)));
        }

        static Rect ScreenRect(Camera cam, Renderer[] renderers)
        {
            var pts = new List<Vector2>();
            foreach (var r in renderers)
            {
                var b = r.bounds;
                for (int i = 0; i < 8; i++)
                {
                    var p = b.center + Vector3.Scale(b.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                    pts.Add(cam.WorldToScreenPoint(p));
                }
            }
            return Bounds2D(pts);
        }

        static Rect Bounds2D(IEnumerable<Vector2> pts)
        {
            var list = pts.ToList();
            float x0 = list.Min(p => p.x), y0 = list.Min(p => p.y), x1 = list.Max(p => p.x), y1 = list.Max(p => p.y);
            return Rect.MinMaxRect(x0, y0, x1, y1);
        }

        static Rect Shrink(Rect r, float px) => Rect.MinMaxRect(r.xMin + px, r.yMin + px, r.xMax - px, r.yMax - px);
        static string Fmt(Rect r) => $"[{r.xMin:0}..{r.xMax:0} × {r.yMin:0}..{r.yMax:0}]";

        static void Save(RenderTexture rt, string name)
        {
            var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
            tex.Apply();
            RenderTexture.active = prev;
            Directory.CreateDirectory("Screenshots");
            File.WriteAllBytes(Path.Combine("Screenshots", name + ".png"), tex.EncodeToPNG());
            Object.Destroy(tex);
        }
    }
}
