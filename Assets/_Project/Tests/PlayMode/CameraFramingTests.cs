using System.Collections;
using System.IO;
using NUnit.Framework;
using Posht.Core;
using Posht.Gameplay.Cart;
using Posht.Gameplay.Player;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Posht.Tests
{
    /// <summary>
    /// Этап 5: композиция главного игрового кадра на настоящей сцене Chorsu через Cinemachine.
    /// Игрок — в нижней половине по центру; купол и небо в кадре; впрягся в тачку — камера отъехала,
    /// тачка целиком в кадре. Кадры пишутся в Screenshots/Camera_*.png (для глаз, в git не идут).
    /// </summary>
    public class CameraFramingTests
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
            // тяжёлая сцена: даём выгрузке ассетов закончиться, чтобы длинный кадр не попал в следующий тест
            yield return Resources.UnloadUnusedAssets();
            for (int i = 0; i < 5; i++) yield return null;
        }

        [UnityTest]
        public IEnumerator MainShot_PlayerLowerCenter_DomeAndSkyVisible_CartWidens()
        {
            yield return SceneManager.LoadSceneAsync(SceneNames.Chorsu, LoadSceneMode.Single);
            yield return new WaitForSeconds(1.0f);

            var cam = Camera.main;
            var motor = Object.FindAnyObjectByType<PlayerMotor>();
            var camCtl = Object.FindAnyObjectByType<PlayerCameraController>();
            var cartCtl = Object.FindAnyObjectByType<PlayerCartController>();
            var cart = Object.FindAnyObjectByType<CartPhysics>();
            Assert.NotNull(cam); Assert.NotNull(motor); Assert.NotNull(camCtl); Assert.NotNull(cartCtl); Assert.NotNull(cart);

            foreach (float aspect in new[] { 16f / 9f, 19.5f / 9f })
            {
                cam.aspect = aspect;
                var body = cam.WorldToViewportPoint(motor.transform.position + Vector3.up * 0.9f);
                Assert.That(body.x, Is.InRange(0.38f, 0.62f), $"игрок примерно по центру по горизонтали (aspect {aspect:0.00})");
                Assert.That(body.y, Is.InRange(0.15f, 0.45f), $"игрок в нижней половине (aspect {aspect:0.00}), y={body.y:0.00}");

                var feet = cam.WorldToViewportPoint(motor.transform.position);
                Assert.Greater(feet.y, 0.02f, "ноги в кадре");

                // купол: верх барабана и середина купола видны
                foreach (var p in new[] { new Vector3(0, 9, 0), new Vector3(0, 20, 0) })
                {
                    var v = cam.WorldToViewportPoint(p);
                    Assert.IsTrue(v.z > 0 && v.x > 0.05f && v.x < 0.95f && v.y > 0.05f && v.y < 0.98f, $"купол {p} в кадре: {v}");
                }

                // небо: лучи из верхних углов кадра ни во что не упираются
                int sky = 0;
                foreach (var vx in new[] { 0.05f, 0.95f })
                    if (!Physics.Raycast(cam.ViewportPointToRay(new Vector3(vx, 0.96f, 0)), 600f, ~0, QueryTriggerInteraction.Ignore)) sky++;
                Assert.GreaterOrEqual(sky, 1, "в кадре есть небо");
            }
            cam.ResetAspect();
            Object.Destroy(Shot(cam, "_warmup")); // первый рендер в batchmode — до готовности шейдеров
            File.Delete("Screenshots/_warmup.png");
            AssertSkyOnTop(Shot(cam, "Camera_01_spawn"), "спаун");

            // впрягаемся в тачку — камера отъезжает, тачка целиком в кадре
            float baseRadius = camCtl.CurrentRadius;
            cartCtl.ToggleHarness();
            Assert.IsTrue(cartCtl.IsHarnessed, "игрок впрягся в тачку на спауне");
            yield return new WaitForSeconds(2.0f);
            Assert.Greater(camCtl.CurrentRadius, baseRadius * 1.12f, "камера отъехала");

            var b = new Bounds(cart.transform.position, Vector3.zero);
            foreach (var r in cart.GetComponentsInChildren<Renderer>()) b.Encapsulate(r.bounds);
            for (int i = 0; i < 8; i++)
            {
                var c = new Vector3((i & 1) == 0 ? b.min.x : b.max.x, (i & 2) == 0 ? b.min.y : b.max.y, (i & 4) == 0 ? b.min.z : b.max.z);
                var v = cam.WorldToViewportPoint(c);
                Assert.IsTrue(v.z > 0 && v.x > 0 && v.x < 1 && v.y > 0 && v.y < 1, $"угол тачки {c} в кадре: {v}");
            }
            var body2 = cam.WorldToViewportPoint(motor.transform.position + Vector3.up * 0.9f);
            Assert.That(body2.y, Is.InRange(0.12f, 0.45f), "с тачкой игрок всё ещё внизу кадра");
            AssertSkyOnTop(Shot(cam, "Camera_02_harnessed"), "с тачкой");

            // тачка с грузом не закрыта спиной игрока: сетка 5×3 точек по верху тачки (борт/дыни — не помеха)
            var playerRb = motor.GetComponent<Rigidbody>();
            int visible = 0, total = 0;
            for (int ix = 0; ix < 5; ix++)
            for (int iz = 0; iz < 3; iz++)
            {
                var p = new Vector3(Mathf.Lerp(b.min.x + 0.1f, b.max.x - 0.1f, ix / 4f), b.max.y - 0.15f,
                                    Mathf.Lerp(b.min.z + 0.1f, b.max.z - 0.1f, iz / 2f));
                var dir = p - cam.transform.position;
                total++;
                bool blocked = false;
                foreach (var h in Physics.RaycastAll(cam.transform.position, dir.normalized, dir.magnitude, ~0, QueryTriggerInteraction.Ignore))
                    if (h.collider.attachedRigidbody == playerRb || h.collider.transform.IsChildOf(motor.transform)) blocked = true;
                if (!blocked) visible++;
            }
            Assert.GreaterOrEqual(visible, total / 2, $"тачка не закрыта игроком: видно {visible} из {total} точек");
        }

        /// <summary>Верхняя полоса кадра — небо (голубое), а не потолок/крыша над камерой.</summary>
        static void AssertSkyOnTop(Texture2D tex, string label)
        {
            int sky = 0, n = 0;
            for (int y = tex.height - 1; y > tex.height * 0.92f; y -= 4)
            for (int x = 0; x < tex.width; x += 8)
            {
                var c = tex.GetPixel(x, y);
                n++;
                // голубое небо или светлое облако (серо-белое); крыша/потолок над камерой — тёмные и тёплые
                if (c.b > c.r + 0.05f || (c.grayscale > 0.6f && c.b >= c.r - 0.04f)) sky++;
            }
            Object.Destroy(tex);
            Assert.Greater(sky / (float)n, 0.6f, $"{label}: верх кадра — небо ({sky}/{n})");
        }

        static Texture2D Shot(Camera cam, string name)
        {
            const int W = 1600, H = 900;
            var rt = new RenderTexture(W, H, 24) { antiAliasing = 4 };
            var prev = cam.targetTexture;
            float aspect = cam.aspect;
            cam.targetTexture = rt;
            cam.aspect = (float)W / H;
            cam.Render();
            var tex = new Texture2D(W, H, TextureFormat.RGB24, false);
            RenderTexture.active = rt;
            tex.ReadPixels(new Rect(0, 0, W, H), 0, 0);
            tex.Apply();
            RenderTexture.active = null;
            cam.targetTexture = prev;
            cam.ResetAspect();
            Directory.CreateDirectory("Screenshots");
            File.WriteAllBytes(Path.Combine("Screenshots", name + ".png"), tex.EncodeToPNG());
            Object.Destroy(rt);
            return tex;
        }
    }
}
