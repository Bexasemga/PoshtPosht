using System.Collections;
using System.IO;
using NUnit.Framework;
using Posht.Core;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Posht.Tests
{
    /// <summary>
    /// Кадры светящихся пылинок и вечернего вида (ручной запуск: -testFilter MotesShots). Файлы — Screenshots/mote_*.png.
    /// Не проверяет ничего, кроме того, что сцена грузится и кадр рисуется.
    /// </summary>
    public class MotesShotsTests
    {
        [UnityTearDown]
        public IEnumerator Unload()
        {
            if (Posht.Core.Boot.GameBootstrap.Current != null) Object.Destroy(Posht.Core.Boot.GameBootstrap.Current.gameObject);
            var chorsu = SceneManager.GetSceneByName(SceneNames.Chorsu);
            if (chorsu.isLoaded)
            {
                SceneManager.SetActiveScene(SceneManager.CreateScene("TestEmpty"));
                yield return SceneManager.UnloadSceneAsync(chorsu);
            }
        }

        [UnityTest, Explicit("кадры для глаз, не тест")]
        public IEnumerator Shots()
        {
            yield return SceneManager.LoadSceneAsync(SceneNames.Chorsu, LoadSceneMode.Single);
            yield return new WaitForSeconds(1f);
            var hud = Object.FindAnyObjectByType<Posht.UI.MobileHud>();
            var cam0 = Camera.main;
            if (cam0) foreach (var b in cam0.GetComponents<Behaviour>()) if (b.GetType().Name == "CinemachineBrain") b.enabled = false;   // камеру двигаем сами
            var views = new (string name, float minutes, Vector3 pos, Vector3 look, float fov)[]
            {
                ("beams_noon", 600, new Vector3(7f, 0.9f, -11f), new Vector3(-1f, 12f, 6f), 60f),
                ("hall_noon", 720, new Vector3(0f, 1.6f, -22f), new Vector3(0f, 4f, 0f), 55f),
                ("lantern_night", 1320, new Vector3(0f, 1.4f, -6f), new Vector3(0f, 3.8f, 4f), 40f),
                ("stalls_night", 1320, new Vector3(-6f, 1.6f, -14f), new Vector3(6f, 1.4f, 2f), 55f),
                ("stalls_evening", 1100, new Vector3(-6f, 1.6f, -14f), new Vector3(6f, 1.4f, 2f), 55f),
                ("stalls_closed_day", 1230, new Vector3(-6f, 1.6f, -14f), new Vector3(6f, 1.4f, 2f), 55f),
            };
            foreach (var v in views)
            {
                if (hud) hud.SetGameMinutes(v.minutes);
                yield return new WaitForSeconds(2.5f);
                var go = new GameObject("ShotCam");
                var cam = go.AddComponent<Camera>();
                cam.CopyFrom(cam0);
                cam.GetUniversalAdditionalCameraData().renderPostProcessing = true;
                cam.fieldOfView = v.fov;
                go.transform.position = v.pos; go.transform.LookAt(v.look);
                // облако пылинок ходит за Camera.main — ставим туда же главную камеру, чтобы пылинки были вокруг кадра
                var main = Camera.main ? Camera.main.transform : null;
                Vector3 savedPos = default; if (main) { savedPos = main.position; main.position = v.pos; }
                yield return new WaitForSeconds(9f);
                var gm = Object.FindAnyObjectByType<Posht.Graphics.GlowMotes>();
                if (gm && gm.Sparks)
                {
                    var r = gm.Sparks.GetComponent<ParticleSystemRenderer>();
                    Debug.Log($"[MOTES] {v.name}: частиц {gm.Sparks.particleCount}, играет {gm.Sparks.isPlaying}, поз {gm.transform.position}, камера {(Camera.main ? Camera.main.transform.position : Vector3.zero)}, шейдер {r.sharedMaterial.shader.name}, enabled {r.enabled}, active {gm.gameObject.activeInHierarchy}");
                }
                else Debug.Log("[MOTES] нет GlowMotes!");
                const int W = 1600, H = 900;
                var rt = new RenderTexture(W, H, 24) { antiAliasing = 4 };
                cam.targetTexture = rt;
                cam.Render(); cam.Render();
                var tex = new Texture2D(W, H, TextureFormat.RGB24, false);
                RenderTexture.active = rt; tex.ReadPixels(new Rect(0, 0, W, H), 0, 0); tex.Apply(); RenderTexture.active = null;
                Directory.CreateDirectory("Screenshots");
                File.WriteAllBytes(Path.Combine("Screenshots", "mote_" + v.name + ".png"), tex.EncodeToPNG());
                Object.Destroy(rt); Object.Destroy(tex); Object.Destroy(go);
                if (main) main.position = savedPos;
            }
            Assert.Pass();
        }
    }
}
