using System.Collections;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Posht.Core;
using Posht.Gameplay.NPC;
using Posht.Gameplay.Player;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Posht.Tests
{
    /// <summary>
    /// Этап 7: толпа в настоящей сцене Chorsu. 10–20 активных NPC вокруг игрока, все на NavMesh, ходят к прилавкам
    /// и рассматривают товар, продавцы с ними разговаривают; пул не теряет и не плодит NPC. Кадры — Screenshots/Npc_*.png.
    /// </summary>
    public class NpcCrowdTests
    {
        [UnityTearDown]
        public IEnumerator Unload()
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
            yield return Resources.UnloadUnusedAssets();
            for (int i = 0; i < 5; i++) yield return null;
        }

        [UnityTest, Timeout(600000)]   // первый тест прогона ждёт разогрев редактора: на загруженном Маке это минуты
        public IEnumerator Crowd_LivesAroundPlayer_BrowsesStalls_PoolKeepsCount()
        {
            yield return SceneManager.LoadSceneAsync(SceneNames.Chorsu, LoadSceneMode.Single);
            yield return new WaitForSeconds(0.5f);

            var director = Object.FindAnyObjectByType<NpcDirector>();
            var player = Object.FindAnyObjectByType<PlayerMotor>().transform;
            Assert.NotNull(director);
            Assert.GreaterOrEqual(director.pois.Length, 30, "мест у прилавков вдоль маршрута");
            var sellers = Object.FindObjectsByType<StallSeller>(FindObjectsSortMode.None);
            Assert.GreaterOrEqual(sellers.Length, 6, "продавцы у прилавков");
            Assert.That(director.Active.Count, Is.InRange(10, director.maxActive), "плотность толпы при старте (лимит — из графического профиля)");
            foreach (var n in director.Active)
            {
                Assert.IsTrue(n.GetComponent<NavMeshAgent>().isOnNavMesh, $"{n.name} на NavMesh");
                Assert.NotNull(n.GetComponentInChildren<Animator>(), $"{n.name}: модель с аниматором");
            }

            // 40 с жизни базара за 10 с
            Time.timeScale = 4f;
            bool sellerTalked = false;
            int walking = 0;
            for (float t = 0; t < 10f; t += Time.unscaledDeltaTime)
            {
                yield return null;
                sellerTalked |= sellers.Any(s => s.IsTalking);
                walking = Mathf.Max(walking, director.Active.Count(n => n.GetComponent<NavMeshAgent>().velocity.magnitude > 0.5f));
                Assert.LessOrEqual(director.Active.Count, director.maxActive);
                Assert.AreEqual(director.poolSize, director.Active.Count + director.PooledCount, "пул не теряет NPC");
            }
            Time.timeScale = 1f;
            Debug.Log($"[Crowd] активных {director.Active.Count}, у прилавков побывали {director.TotalBrowses} раз, разговоров {director.TotalChats}, идут одновременно до {walking}, продавец говорил: {sellerTalked}");
            Assert.GreaterOrEqual(director.TotalBrowses, 3, "NPC останавливаются у прилавков");
            Assert.Greater(walking, 3, "NPC ходят");
            Assert.IsTrue(sellerTalked, "продавец разговаривал с покупателем");
            foreach (var n in director.Active)
                Assert.Less(Vector3.Distance(n.transform.position, player.position), director.despawnRadius + 1f);

            var cam = Camera.main;
            Shot(cam, "_warmup", null);
            File.Delete("Screenshots/_warmup.png");
            Shot(cam, "Npc_01_game", null);
            var s0 = sellers.OrderBy(s => Vector3.Distance(s.transform.position, player.position)).First().transform;
            Shot(cam, "Npc_02_seller", (s0.position + s0.forward * 5f + s0.right * 2.5f + Vector3.up * 2.2f, s0.position + Vector3.up * 1f));

            // в игровом кадре есть люди (бриф: «NPC» в главном кадре)
            int inView = director.Active.Count(n =>
            {
                var v = cam.WorldToViewportPoint(n.transform.position + Vector3.up);
                return v.z > 0 && v.x > 0 && v.x < 1 && v.y > 0 && v.y < 1;
            });
            Debug.Log($"[Crowd] в игровом кадре NPC: {inView}");
            Debug.Log("[Crowd] камера " + cam.transform.position + " → " + cam.transform.forward + ", игрок " + player.position + "; " + string.Join("; ", director.Active.Select(n => n.transform.position.ToString("0") + (cam.WorldToViewportPoint(n.transform.position + Vector3.up) is var v && v.z > 0 && v.x > 0 && v.x < 1 && v.y > 0 && v.y < 1 ? "*" : ""))));
            Assert.GreaterOrEqual(inView, 3, "в игровом кадре видны NPC");

            // пул: сжимаем радиус — дальние уходят в пул, недостающие выходят снова
            director.despawnRadius = 25f;
            director.activeRadius = 22f;
            yield return new WaitForSeconds(3f);
            Assert.AreEqual(director.poolSize, director.Active.Count + director.PooledCount);
            foreach (var n in director.Active)
                Assert.Less(Vector3.Distance(n.transform.position, player.position), 26f, "дальние вернулись в пул");
        }

        static void Shot(Camera gameCam, string name, (Vector3 pos, Vector3 look)? view)
        {
            const int W = 1600, H = 900;
            Camera cam = gameCam;
            GameObject tmp = null;
            if (view != null)
            {
                tmp = new GameObject("ShotCam");
                cam = tmp.AddComponent<Camera>();
                cam.CopyFrom(gameCam);
                cam.fieldOfView = 50;
                tmp.transform.position = view.Value.pos;
                tmp.transform.LookAt(view.Value.look);
            }
            var rt = new RenderTexture(W, H, 24) { antiAliasing = 4 };
            var prev = cam.targetTexture;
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
            Object.Destroy(tex);
            if (tmp) Object.Destroy(tmp);
        }
    }
}
