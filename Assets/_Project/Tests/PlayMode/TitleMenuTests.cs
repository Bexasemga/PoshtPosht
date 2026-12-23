using System.Collections;
using NUnit.Framework;
using Posht.App;
using Posht.Core;
using Posht.Graphics;
using Unity.Cinemachine;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Posht.Tests
{
    /// <summary>Заставка живёт в настоящем зале, но игру не трогает: после «Играть» часы, погода, камера и заказы — прежние.</summary>
    public class TitleMenuTests
    {
        [UnityTearDown]
        public IEnumerator Unload()
        {
            Time.timeScale = 1f;
            GraphicsProfileService.Restore();
            if (Posht.Core.Boot.GameBootstrap.Current != null) Object.Destroy(Posht.Core.Boot.GameBootstrap.Current.gameObject);
            var chorsu = SceneManager.GetSceneByName(SceneNames.Chorsu);
            if (chorsu.isLoaded)
            {
                SceneManager.SetActiveScene(SceneManager.CreateScene("TestEmpty_Menu"));
                yield return SceneManager.UnloadSceneAsync(chorsu);
            }
            yield return Resources.UnloadUnusedAssets();
        }

        [UnityTest]
        public IEnumerator Title_ReturnsGameAsItWas()
        {
            yield return SceneManager.LoadSceneAsync(SceneNames.Chorsu, LoadSceneMode.Single);
            yield return new WaitForSeconds(1f);
            var scene = Object.FindAnyObjectByType<ChorsuSceneInstaller>();
            var menu = scene.Menu; var cam = Camera.main; var w = scene.Atmosphere.Weather;
            Assert.IsFalse(menu.TitleVisible, "в тестах заставка сама не открывается");
            float fov = cam.fieldOfView, clock = scene.Hud.GameMinutes;

            menu.ShowTitle(true);
            menu.Background.Go(1);                                                 // дождливая сцена
            Time.timeScale = 8f;
            yield return new WaitForSeconds(20f);
            Time.timeScale = 1f;
            Assert.IsTrue(menu.TitleVisible);
            Assert.NotNull(menu.SkyMinutes);
            Assert.Less(new Vector2(cam.transform.position.x, cam.transform.position.z).magnitude, 32f, "камера под куполом");
            Assert.Greater(w.Rain, 0.5f, "ливень набежал");
            Assert.IsFalse(scene.Orders.enabled, "заказы ждут");
            Assert.AreEqual(clock, scene.Hud.GameMinutes, 0.5f, "часы базара стоят");

            menu.Play();
            yield return new WaitForSecondsRealtime(2.5f);
            Assert.IsFalse(menu.TitleVisible);
            Assert.IsNull(menu.SkyMinutes);
            Assert.AreEqual(0f, w.Rain, "сухо");
            Assert.AreEqual(0f, w.Wet, "луж не осталось");
            Assert.IsNull(w.Forced, "погода снова по расписанию");
            Assert.AreEqual(clock, scene.Hud.GameMinutes, 2f);
            Assert.IsTrue(scene.Orders.enabled);
            Assert.IsTrue(cam.GetComponent<CinemachineBrain>().enabled);
            Assert.AreEqual(fov, cam.fieldOfView, 1f);
            Assert.AreEqual(0f, Object.FindAnyObjectByType<HallLighting>().shimmer);
            Assert.IsTrue(scene.Hud.GetComponentInParent<Canvas>(true).rootCanvas.enabled, "HUD вернулся");
        }
    }
}
