using System.Collections;
using NUnit.Framework;
using Posht.Core;
using Posht.Gameplay.World;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Posht.Tests
{
    /// <summary>Ишаки в сцене Chorsu живые: части шевелятся, упряжка на оптовке ходит по маршруту.</summary>
    public class DonkeyTests
    {
        [UnityTearDown]
        public IEnumerator UnloadChorsu()
        {
            Time.timeScale = 1f;
            if (Posht.Core.Boot.GameBootstrap.Current != null)
                Object.Destroy(Posht.Core.Boot.GameBootstrap.Current.gameObject);
            var chorsu = SceneManager.GetSceneByName(SceneNames.Chorsu);
            if (chorsu.isLoaded)
            {
                SceneManager.SetActiveScene(SceneManager.CreateScene("TestEmpty"));
                yield return SceneManager.UnloadSceneAsync(chorsu);
            }
        }

        static Transform FindPart(Transform root, string part)
        {
            foreach (var t in root.GetComponentsInChildren<Transform>())
                if (t.name.StartsWith(part + "_LOD0")) return t;
            Assert.Fail($"{root.name}: нет части {part}");
            return null;
        }

        static Quaternion Rot(Transform root, string part)
        {
            foreach (var t in root.GetComponentsInChildren<Transform>())
                if (t.name.StartsWith(part + "_LOD0")) return t.localRotation;
            Assert.Fail($"{root.name}: нет части {part}");
            return default;
        }

        [UnityTest]
        public IEnumerator Donkeys_AreAlive_AndCartWalksItsRoute()
        {
            yield return SceneManager.LoadSceneAsync(SceneNames.Chorsu, LoadSceneMode.Single);
            yield return null;

            var donkeys = Object.FindObjectsByType<DonkeyAnimator>(FindObjectsSortMode.None);
            Assert.GreaterOrEqual(donkeys.Length, 3, "Ишаки в сцене: упряжка на улице, на оптовке и с хурджунами");
            foreach (var d in donkeys)
            {
                foreach (var part in new[] { "head", "ear_L", "ear_R", "tail", "leg_FL", "leg_BR", "shin_FL", "shin_BR" })
                    Assert.IsTrue(d.HasPart(part), $"{d.name}: часть {part}");
                var lod = d.GetComponent<LODGroup>();
                Assert.NotNull(lod, $"{d.name}: LODGroup");
                Assert.Greater(lod.GetLODs()[0].renderers.Length, 5, $"{d.name}: в LOD0 входят все части");
            }

            var walker = GameObject.Find("DonkeyCart_Walker");
            Assert.NotNull(walker, "Упряжка на оптовке");
            Assert.IsTrue(walker.TryGetComponent<DonkeyCartRoute>(out _));
            Assert.IsFalse(walker.isStatic, "Подвижная упряжка не помечена статикой");

            var idle = System.Array.Find(donkeys, d => d.gameObject != walker);
            var start = walker.transform.position;
            var legStart = Rot(walker.transform, "leg_FL");
            var wheelStart = Rot(walker.transform, "wheel_L");
            var tailIdle = Rot(idle.transform, "tail");
            var headIdle = Rot(idle.transform, "head");

            // колено: голень поворачивается относительно бедра (сгиб в фазе переноса ноги)
            var shin = FindPart(walker.transform, "shin_FL");
            var shinStart = shin.localRotation;
            float maxKnee = 0f;
            for (float tt = 0f; tt < 3f; tt += Time.deltaTime)
            {
                maxKnee = Mathf.Max(maxKnee, Quaternion.Angle(shinStart, shin.localRotation));
                yield return null;
            }
            Assert.Greater(maxKnee, 20f, $"Колено сгибается в шаге (макс. {maxKnee:0} °)");

            float moved = Vector3.Distance(walker.transform.position, start);
            Assert.Greater(moved, 1.5f, $"Упряжка идёт (прошла {moved:0.00} м за 3 с)");
            Assert.Less(moved, 4.5f, "…шагом, а не бегом");
            Assert.Less(Mathf.Abs(walker.transform.position.y - start.y), 0.05f, "Не проваливается и не взлетает");
            Assert.Greater(Quaternion.Angle(legStart, Rot(walker.transform, "leg_FL")) +
                           Quaternion.Angle(wheelStart, Rot(walker.transform, "wheel_L")), 5f, "Ноги и колёса двигаются");
            Assert.Greater(Quaternion.Angle(tailIdle, Rot(idle.transform, "tail")) +
                           Quaternion.Angle(headIdle, Rot(idle.transform, "head")), 0.5f, "Стоящий ишак тоже живой");

            // кадры для глаз (Screenshots/Donkey/): упряжка в шаге сбоку и крупно
            if (SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null)
            {
                var dir = System.IO.Path.Combine(Application.dataPath, "../Screenshots/Donkey");
                System.IO.Directory.CreateDirectory(dir);
                var go = new GameObject("DonkeyShotCam");
                var cam = go.AddComponent<Camera>();
                cam.fieldOfView = 40f;
                var rt = new RenderTexture(1280, 720, 24);
                cam.targetTexture = rt;
                for (int i = 0; i < 4; i++)
                {
                    yield return new WaitForSeconds(0.23f);
                    var w = walker.transform;
                    cam.transform.position = w.position + w.right * 5.2f + w.forward * 0.4f + Vector3.up * 1.5f;
                    cam.transform.LookAt(w.position + w.forward * 0.3f + Vector3.up * 0.8f);
                    cam.Render();
                    RenderTexture.active = rt;
                    var tex = new Texture2D(1280, 720, TextureFormat.RGB24, false);
                    tex.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0);
                    tex.Apply();
                    System.IO.File.WriteAllBytes(System.IO.Path.Combine(dir, $"walk_{i}.png"), tex.EncodeToPNG());
                    Object.Destroy(tex);
                }
                RenderTexture.active = null;
                cam.targetTexture = null;
                Object.Destroy(rt);
                Object.Destroy(go);
            }
        }

        /// <summary>
        /// Там, где это заметили: игрок стоит у рядов (10, 62), на него едет конная арава. Она ждёт его, а потом его тачку, ишака
        /// и микровэн на том же месте; убрали всех — едет дальше. Законы хода и углы — DonkeyCartYieldTests.
        /// </summary>
        [UnityTest]
        public IEnumerator HorseCart_WaitsForPlayer_AndHisTransport()
        {
            yield return SceneManager.LoadSceneAsync(SceneNames.Chorsu, LoadSceneMode.Single);
            yield return null;
            var cart = GameObject.Find("HorseCart_Walker").GetComponent<Rigidbody>();
            var riding = Posht.App.ChorsuRiding.Current;
            var spot = new Vector3(10f, 0.2f, 62f);
            Time.timeScale = 4f;                                    // ждём шаги физики, а не секунды

            Rigidbody before = null;
            var home = Vector3.zero;
            foreach (var (who, body, wait) in new[]
            {
                ("игрок", GameObject.FindWithTag("Player").GetComponent<Rigidbody>(), 9f),
                ("тачка", GameObject.Find("P_Cart").GetComponent<Rigidbody>(), 3f),
                ("ишак", riding.transform.Find("Donkey").GetComponent<Rigidbody>(), 3f),
                ("микровэн", riding.transform.Find("Minivan").GetComponent<Rigidbody>(), 3f),
            })
            {
                if (before) Put(before, home);                      // прежний ушёл, следующий уже на его месте
                (before, home) = (body, body.position);
                Put(body, spot);
                yield return Steps(0.4f);                           // встал на бордюр, тачка осела на ножки
                var from = body.position;
                float shift = 0f;
                for (float t = 0f; t < wait; t += 0.1f)
                {
                    yield return Steps(0.1f);
                    shift = Mathf.Max(shift, Mathf.Abs(body.position.x - from.x));
                }
                float nose = cart.position.x + 2.5f;
                Debug.Log($"[Donkey] {who} у (10, 62): сдвинуло на {shift:0.00} м, морда лошади на x = {nose:0.00}");
                Assert.Less(shift, 0.3f, $"Арава не везёт перед собой: {who}");
                Assert.That(nose, Is.InRange(7.5f, 10f), $"Арава доехала и ждёт: {who}");
            }
            Put(before, home);
            var stood = cart.position;
            yield return Steps(4f);
            Assert.Greater(Vector3.Distance(cart.position, stood), 2f, "Путь свободен — арава поехала дальше");

            // микровэн ищет себе стоянку сам: встанет на маршрут — упряжка будет ждать его вечно
            var van = riding.VanSpot;
            Debug.Log($"[Donkey] стоянка микровэна: {van}");
            foreach (var loop in new[] { Rect.MinMaxRect(0.3f, 60.1f, 21.7f, 73.9f), Rect.MinMaxRect(-75.4f, 57.1f, -57.6f, 70.9f) })
            {
                var near = new Vector2(Mathf.Clamp(van.x, loop.xMin, loop.xMax), Mathf.Clamp(van.z, loop.yMin, loop.yMax));
                Assert.Greater(Vector2.Distance(near, new Vector2(van.x, van.z)), 2.2f, $"Стоянка микровэна {van} — не на маршруте упряжки {loop}");
            }
        }

        static void Put(Rigidbody rb, Vector3 pos)
        {
            rb.position = pos;
            rb.transform.position = pos;
            rb.linearVelocity = Vector3.zero;
        }

        /// <summary>Секунды симуляции — по шагам физики: Time.time после долгого кадра убегает вперёд.</summary>
        static IEnumerator Steps(float s)
        {
            for (int i = Mathf.CeilToInt(s / Time.fixedDeltaTime); i > 0; i--) yield return new WaitForFixedUpdate();
        }

        /// <summary>
        /// Видео шага для глаз (не входит в обычный прогон): упряжка на оптовке, камера едет сбоку на уровне ног.
        /// Кадры по 1/24 с игрового времени → Screenshots/Donkey/video/f_###.png (склейка — BlenderScripts/make_video.py).
        /// </summary>
        [UnityTest, Explicit("съёмка видео, запускать вручную")]
        public IEnumerator Donkey_WalkVideo()
        {
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) Assert.Ignore("без графики");
            yield return SceneManager.LoadSceneAsync(SceneNames.Chorsu, LoadSceneMode.Single);
            yield return null;
            var walker = GameObject.Find("DonkeyCart_Walker");
            Assert.NotNull(walker);
            var fl = FindPart(walker.transform, "leg_FL");
            var bl = FindPart(walker.transform, "leg_BL");

            var dir = System.IO.Path.Combine(Application.dataPath, "../Screenshots/Donkey/video");
            if (System.IO.Directory.Exists(dir)) System.IO.Directory.Delete(dir, true);
            System.IO.Directory.CreateDirectory(dir);
            var cam = new GameObject("DonkeyVideoCam").AddComponent<Camera>();
            cam.fieldOfView = 38f;
            const int W = 1280, H = 720;
            var rt = new RenderTexture(W, H, 24) { antiAliasing = 4 };
            cam.targetTexture = rt;
            var tex = new Texture2D(W, H, TextureFormat.RGB24, false);

            Time.captureFramerate = 24;
            for (int f = 0; f < 24 * 6; f++)
            {
                yield return null;
                var w = walker.transform;
                var body = (fl.position + bl.position) * 0.5f;
                body.y = w.position.y;
                cam.transform.position = body + w.right * 3.0f + w.forward * 0.6f + Vector3.up * 0.75f;
                cam.transform.LookAt(body + Vector3.up * 0.55f);
                cam.Render();
                RenderTexture.active = rt;
                tex.ReadPixels(new Rect(0, 0, W, H), 0, 0);
                tex.Apply();
                System.IO.File.WriteAllBytes(System.IO.Path.Combine(dir, $"f_{f:000}.png"), tex.EncodeToPNG());
            }
            Time.captureFramerate = 0;
            RenderTexture.active = null;
            Object.Destroy(tex);
            Object.Destroy(rt);
            Object.Destroy(cam.gameObject);
        }
    }
}
