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
