using System.Collections;
using NUnit.Framework;
using Posht.Core;
using Posht.Gameplay.NPC;
using Posht.Gameplay.World;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Posht.Tests
{
    /// <summary>Кошки и голуби в Chorsu живые: кошка дышит и шевелится, голуби ходят и вспархивают от игрока.</summary>
    public class AnimalTests
    {
        [UnityTearDown]
        public IEnumerator UnloadChorsu()
        {
            Time.captureFramerate = 0;
            if (Posht.Core.Boot.GameBootstrap.Current != null)
                Object.Destroy(Posht.Core.Boot.GameBootstrap.Current.gameObject);
            var chorsu = SceneManager.GetSceneByName(SceneNames.Chorsu);
            if (chorsu.isLoaded)
            {
                SceneManager.SetActiveScene(SceneManager.CreateScene("TestEmpty"));
                yield return SceneManager.UnloadSceneAsync(chorsu);
            }
        }

        static Transform Part(Transform root, string part)
        {
            foreach (var t in root.GetComponentsInChildren<Transform>())
                if (t.name.StartsWith(part + "_LOD0")) return t;
            Assert.Fail($"{root.name}: нет части {part}");
            return null;
        }

        static Transform Player()
        {
            var p = GameObject.FindWithTag("Player");
            Assert.NotNull(p, "Игрок в сцене");
            return p.transform;
        }

        /// <summary>Переставить игрока (у него Rigidbody: двигаем и тело, и transform).</summary>
        static void Teleport(Transform player, Vector3 pos)
        {
            var rb = player.GetComponent<Rigidbody>();
            if (rb != null) { rb.position = pos; rb.linearVelocity = Vector3.zero; }
            player.position = pos;
        }

        [UnityTest, Timeout(600000)]   // первый тест прогона ждёт разогрев редактора: на загруженном Маке это минуты
        public IEnumerator Cats_Breathe_AndPigeons_FleeFromPlayer()
        {
            yield return SceneManager.LoadSceneAsync(SceneNames.Chorsu, LoadSceneMode.Single);
            yield return null;
            var player = Player();

            var cats = Object.FindObjectsByType<CatAnimator>(FindObjectsInactive.Exclude);
            Assert.GreaterOrEqual(cats.Length, 2, "Кошки в сцене");
            var flocks = Object.FindObjectsByType<PigeonFlock>(FindObjectsInactive.Exclude);
            Assert.GreaterOrEqual(flocks.Length, 5, "Стайки голубей");
            foreach (var f in flocks)
            {
                Assert.AreEqual(5, f.Count, $"{f.name}: голуби");
                Assert.IsFalse(f.gameObject.isStatic, "Голуби не статика");
                foreach (Transform b in f.transform)
                    foreach (var part in new[] { "head", "leg_L", "leg_R", "wing_L", "wing_R" }) Part(b, part);
            }

            // кошка: игрок в 6 м (камера рядом, но кошку не будит) — голова, уши, хвост шевелятся
            var cat = cats[0].transform;
            Assert.IsFalse(cat.gameObject.isStatic, "Кошка не статика");
            Teleport(player, cat.position + cat.right * 6f);
            yield return new WaitForSeconds(0.5f);
            var head = Part(cat, "head");
            var tail = Part(cat, "tail");
            var body = Part(cat, cat.name.Replace("(Clone)", "").Trim());   // тело зовётся как корень: SM_Cat_Sleeping[_Grey|_Tuxedo]
            Quaternion h0 = head.localRotation, t0 = tail.localRotation;
            float minY = 9f, maxY = 0f, moveH = 0f, moveT = 0f;
            for (float tt = 0f; tt < 4f; tt += Time.deltaTime)
            {
                minY = Mathf.Min(minY, body.localScale.y); maxY = Mathf.Max(maxY, body.localScale.y);
                moveH = Mathf.Max(moveH, Quaternion.Angle(h0, head.localRotation));
                moveT = Mathf.Max(moveT, Quaternion.Angle(t0, tail.localRotation));
                yield return null;
            }
            Assert.Greater(maxY / minY, 1.04f, "Кошка дышит");
            Assert.Greater(moveH, 0.5f, "Голова кошки живая");
            Assert.Greater(moveT, 3f, "Кончик хвоста шевелится");

            // игрок подходит вплотную — кошка поднимает голову
            Teleport(player, cat.position + cat.forward * 1.5f);
            yield return new WaitForSeconds(1.5f);
            Assert.Greater(Quaternion.Angle(h0, head.localRotation), 12f, "Кошка подняла голову на игрока");

            // голуби: издалека (8 м) бродят, вплотную — вспархивают и садятся в стороне
            var flock = flocks[0];
            var fp = flock.transform.position;
            Teleport(player, fp + Vector3.right * 8f);
            var starts = new Vector3[flock.Count];
            for (int i = 0; i < starts.Length; i++) starts[i] = flock.transform.GetChild(i).position;
            float walked = 0f;
            for (float tt = 0f; tt < 5f; tt += Time.deltaTime) yield return null;
            for (int i = 0; i < starts.Length; i++) walked += Vector3.Distance(starts[i], flock.transform.GetChild(i).position);
            Assert.Greater(walked, 0.3f, "Голуби бродят");
            float any = 0f;
            foreach (Transform b in flock.transform) any += b.position.y - fp.y;
            Assert.AreEqual(0, flock.Flying, "Без игрока голуби не летают");
            Assert.Less(Mathf.Abs(any), 0.01f, "…и стоят на земле");

            Teleport(player, fp + Vector3.right * 0.5f);
            int maxFlying = 0; float maxH = 0f;
            for (float tt = 0f; tt < 1f; tt += Time.deltaTime)
            {
                maxFlying = Mathf.Max(maxFlying, flock.Flying);
                foreach (Transform b in flock.transform) maxH = Mathf.Max(maxH, b.position.y - fp.y);
                yield return null;
            }
            Assert.GreaterOrEqual(maxFlying, 3, "Голуби вспорхнули от игрока");
            Assert.Greater(maxH, 0.5f, "…и поднялись в воздух");
            yield return new WaitForSeconds(3f);
            foreach (Transform b in flock.transform)
            {
                Assert.Less(Mathf.Abs(b.position.y - fp.y), 0.01f, $"{b.name} сел на землю");
                Assert.Greater(Vector3.Distance(b.position, player.position), 2.5f, $"{b.name} сел подальше от игрока");
            }
        }

        [UnityTest]
        public IEnumerator Horses_Walk_WithBendingKnees()
        {
            yield return SceneManager.LoadSceneAsync(SceneNames.Chorsu, LoadSceneMode.Single);
            yield return null;
            var cart = GameObject.Find("HorseCart_Walker");
            Assert.NotNull(cart, "Конная арава");
            var saddled = GameObject.Find("Horse_Saddled");
            Assert.NotNull(saddled, "Осёдланная лошадь");
            foreach (var h in new[] { cart, saddled })
            {
                Assert.IsTrue(h.TryGetComponent<DonkeyAnimator>(out var a), $"{h.name}: аниматор");
                foreach (var part in new[] { "head", "ear_L", "tail", "leg_FL", "shin_FL", "shin_BR" })
                    Assert.IsTrue(a.HasPart(part), $"{h.name}: часть {part}");
                Assert.IsFalse(h.isStatic, $"{h.name} не статика");
            }
            Teleport(Player(), cart.transform.position + Vector3.right * 15f);
            var start = cart.transform.position;
            var shin = Part(cart.transform, "shin_FL");
            var s0 = shin.localRotation;
            float knee = 0f;
            for (float tt = 0f; tt < 4f; tt += Time.deltaTime)
            {
                knee = Mathf.Max(knee, Quaternion.Angle(s0, shin.localRotation));
                yield return null;
            }
            float moved = Vector3.Distance(start, cart.transform.position);
            Assert.Greater(moved, 2f, $"Арава едет (прошла {moved:0.0} м за 4 с)");
            Assert.Greater(knee, 20f, $"Колено лошади сгибается (макс. {knee:0} °)");
        }

        /// <summary>
        /// Видео для глаз (не входит в обычный прогон): носильщик идёт, кошка спит, игрок спугивает голубей.
        /// Кадры по 1/24 с → Screenshots/Life/video/f_###.png (склейка — BlenderScripts/make_video.py).
        /// </summary>
        [UnityTest, Explicit("съёмка видео, запускать вручную")]
        public IEnumerator Life_Video()
        {
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) Assert.Ignore("без графики");
            yield return SceneManager.LoadSceneAsync(SceneNames.Chorsu, LoadSceneMode.Single);
            yield return null;
            var player = Player();
            var dir = System.IO.Path.Combine(Application.dataPath, "../Screenshots/Life/video");
            if (System.IO.Directory.Exists(dir)) System.IO.Directory.Delete(dir, true);
            System.IO.Directory.CreateDirectory(dir);
            var cam = new GameObject("LifeVideoCam").AddComponent<Camera>();
            cam.fieldOfView = 38f;
            const int W = 1280, H = 720;
            var rt = new RenderTexture(W, H, 24) { antiAliasing = 4 };
            cam.targetTexture = rt;
            var tex = new Texture2D(W, H, TextureFormat.RGB24, false);
            int f = 0;
            void Shot()
            {
                cam.Render();
                RenderTexture.active = rt;
                tex.ReadPixels(new Rect(0, 0, W, H), 0, 0);
                tex.Apply();
                System.IO.File.WriteAllBytes(System.IO.Path.Combine(dir, $"f_{f++:000}.png"), tex.EncodeToPNG());
            }
            Time.captureFramerate = 24;

            // 0) конная арава с сеном — камера едет сбоку
            var horse = GameObject.Find("HorseCart_Walker").transform;
            Teleport(player, horse.position + Vector3.right * 14f);
            var fl = Part(horse, "leg_FL");
            for (int i = 0; i < 24 * 5; i++)
            {
                yield return null;
                var body = fl.position; body.y = horse.position.y;
                cam.transform.position = body - horse.forward * 0.6f + horse.right * 5.2f + Vector3.up * 1.2f;
                cam.transform.LookAt(body - horse.forward * 0.9f + Vector3.up * 0.9f);
                Shot();
            }

            // 1) носильщик идёт с грузом — сбоку
            var porters = Object.FindObjectsByType<PorterWalker>(FindObjectsInactive.Include);
            Assert.Greater(porters.Length, 0, "Носильщики");
            var porter = porters[0];
            {
                Teleport(player, porter.transform.position + Vector3.forward * 12f);
                yield return new WaitForSeconds(1f);   // AmbientLife включает группу рядом с игроком
                for (int i = 0; i < 24 * 4; i++)
                {
                    yield return null;
                    var w = porter.transform;
                    cam.transform.position = w.position + w.right * 3.4f + w.forward * 0.8f + Vector3.up * 1.2f;
                    cam.transform.LookAt(w.position + Vector3.up * 0.9f);
                    Shot();
                }
            }

            // 2) кошка спит, потом игрок подходит — просыпается
            var cat = Object.FindAnyObjectByType<CatAnimator>().transform;
            Teleport(player, cat.position + cat.right * 6f);
            for (int i = 0; i < 24 * 5; i++)
            {
                if (i == 24 * 3) Teleport(player, cat.position + cat.forward * 1.6f + cat.right * 0.6f);
                yield return null;
                cam.transform.position = cat.position + cat.forward * 0.9f - cat.right * 0.5f + Vector3.up * 0.45f;
                cam.transform.LookAt(cat.position + Vector3.up * 0.1f);
                Shot();
            }

            // 3) голуби бродят и клюют, игрок подходит — вспархивают
            var flock = Object.FindAnyObjectByType<PigeonFlock>().transform;
            var c = flock.position;
            var side = Vector3.right;
            Teleport(player, c + side * 9f);
            for (int i = 0; i < 24 * 7; i++)
            {
                if (i >= 24 * 4) Teleport(player, Vector3.Lerp(c + side * 6f, c, (i - 24 * 4) / 36f));
                yield return null;
                cam.transform.position = c - side * 1.0f + Vector3.forward * 3.2f + Vector3.up * 1.0f;
                cam.transform.LookAt(c + Vector3.up * 0.3f);
                Shot();
            }

            Time.captureFramerate = 0;
            RenderTexture.active = null;
            Object.Destroy(tex);
            Object.Destroy(rt);
            Object.Destroy(cam.gameObject);
        }
    }
}
