using System.Collections;
using NUnit.Framework;
using Posht.Core;
using Posht.Gameplay.Player;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Posht.Tests
{
    /// <summary>
    /// Загружает настоящую сцену Chorsu: проверяет, что всё связано (без ошибок в логе), игрок стоит на земле,
    /// бежит к куполу через учебные бордюры, а камера следует за ним и не уходит в стены.
    /// </summary>
    public class ChorsuSceneSmokeTests
    {
        sealed class FakeInput : IMoveInput
        {
            public Vector2 Move { get; set; }
            public bool WalkHeld { get; set; }
        }

        [UnityTearDown]
        public IEnumerator UnloadChorsu()
        {
            // Не оставляем сцену и bootstrap следующим тестам
            if (Posht.Core.Boot.GameBootstrap.Current != null)
                Object.Destroy(Posht.Core.Boot.GameBootstrap.Current.gameObject);
            var chorsu = SceneManager.GetSceneByName(SceneNames.Chorsu);
            if (chorsu.isLoaded)
            {
                SceneManager.SetActiveScene(SceneManager.CreateScene("TestEmpty"));
                yield return SceneManager.UnloadSceneAsync(chorsu);
            }
        }

        [UnityTest]
        public IEnumerator Metro_PlayerGoesDownToPlatformAndBack()
        {
            yield return SceneManager.LoadSceneAsync(SceneNames.Chorsu, LoadSceneMode.Single);
            yield return new WaitForSeconds(0.5f);
            var motor = Object.FindAnyObjectByType<PlayerMotor>();
            var body = motor.GetComponent<Rigidbody>();
            var input = new FakeInput();
            motor.Init(input, null);
            body.position = motor.transform.position = new Vector3(25.72f, 0.05f, 99.5f);     // напротив прохода между турникетами
            body.linearVelocity = Vector3.zero;
            Physics.SyncTransforms();
            var cam = Camera.main;
            IEnumerator Go(float dir, System.Func<Vector3, bool> done)
            {
                input.Move = new Vector2(0f, dir);
                for (float t = 0; t < 14f && !done(motor.transform.position); t += Time.deltaTime) yield return null;
                input.Move = Vector2.zero;
            }
            yield return Go(1f, p => p.z > 122f);
            var low = motor.transform.position;
            Assert.Greater(low.z, 121f, $"до платформы не дошёл: {low}");
            Assert.AreEqual(-6.12f, low.y, 0.15f, "стоит на полу платформы");
            yield return new WaitForSeconds(1f);
            Assert.Less(cam.transform.position.y, -0.8f, $"камера осталась над землёй: {cam.transform.position}");
            Assert.AreEqual(1f, Posht.App.MetroStation.Current.Depth, 0.4f, "внизу — свет станции");
            input.Move = new Vector2(1f, 0f);                                                   // к краю: на пути не падает
            yield return new WaitForSeconds(2.5f);
            Assert.Greater(motor.transform.position.y, -6.4f, "упал на пути");
            input.Move = new Vector2(-1f, 0f);
            for (float t = 0; t < 5f && motor.transform.position.x > 25.75f; t += Time.deltaTime) yield return null;
            yield return Go(-1f, p => p.z < 99.5f);
            Assert.AreEqual(0f, motor.transform.position.y, 0.2f, $"поднялся на площадь: {motor.transform.position}");
        }

        [UnityTest]
        public IEnumerator Chorsu_PlayerRunsToDome_CameraFollows()
        {
            yield return SceneManager.LoadSceneAsync(SceneNames.Chorsu, LoadSceneMode.Single);
            yield return new WaitForSeconds(0.5f);

            var motor = Object.FindAnyObjectByType<PlayerMotor>();
            Assert.NotNull(motor, "Игрок в сцене");
            Assert.IsTrue(motor.IsGrounded, "Игрок на земле после спауна");
            var cam = Camera.main;
            Assert.NotNull(cam);

            // Тачка на спауне стоит прямо перед игроком (по дизайну — взять за ручки). С массой 30 кг и ручником
            // её уже не растолкать, а этот тест — про бег и камеру: убираем тачку с дороги.
            var cartGo = GameObject.Find("P_Cart");
            if (cartGo != null) cartGo.SetActive(false);
            foreach (var item in Object.FindObjectsByType<Posht.Gameplay.Items.CargoItem>(FindObjectsSortMode.None)) item.gameObject.SetActive(false);

            // Подменяем ввод: «вперёд» в мировых осях курсом на купол
            var input = new FakeInput();
            motor.Init(input, null);
            var start = motor.transform.position;
            var toDome = (Vector3.zero - start); toDome.y = 0; toDome.Normalize();
            input.Move = new Vector2(toDome.x, toDome.z);

            float minCamDist = float.MaxValue, maxCamDist = 0f; string closest = "";
            for (float t = 0; t < 6f; t += Time.deltaTime)
            {
                yield return null;
                if (t < 1.5f) continue; // камера догоняет
                var head = motor.transform.position + Vector3.up * 1.5f;
                float d = Vector3.Distance(cam.transform.position, head);
                if (d < minCamDist)
                {
                    minCamDist = d;
                    var back = head - cam.transform.forward * 5.5f;
                    closest = $"игрок {motor.transform.position}, камера {cam.transform.position}, рядом {string.Join(", ", System.Linq.Enumerable.Select(System.Linq.Enumerable.Where(Physics.OverlapCapsule(head, back, 0.45f, 1 << ProjectLayers.Environment, QueryTriggerInteraction.Ignore), c => c.bounds.size.x < 100f), c => c.name + " < " + c.transform.parent?.name + " " + c.bounds.center))}";
                }
                maxCamDist = Mathf.Max(maxCamDist, d);
                // Камера не внутри статики
                Assert.IsFalse(Physics.CheckSphere(cam.transform.position, 0.1f, 1 << ProjectLayers.Environment, QueryTriggerInteraction.Ignore),
                    $"Камера внутри геометрии в {cam.transform.position}");
            }

            float travelled = Vector3.Distance(Flat(start), Flat(motor.transform.position));
            Debug.Log($"[Smoke] start {start} end {motor.transform.position} frames {Time.frameCount} grounded {motor.IsGrounded}");
            foreach (var hit in Physics.OverlapSphere(motor.transform.position + Vector3.up * 0.9f, 1.5f, ~0, QueryTriggerInteraction.Ignore))
                Debug.Log($"[Smoke] рядом: {hit.name} layer {hit.gameObject.layer} parent {hit.transform.parent?.name} {hit.bounds.center} {hit.bounds.size}");
            Assert.Greater(travelled, 18f, "Пробежал от метро к куполу (через бордюр)");
            Assert.Greater(minCamDist, 1.5f, "Камера не впритык к голове: " + closest);
            Assert.Less(maxCamDist, 10f, "Камера не отстала");
            // Камера позади игрока (смотрит туда же, куда он бежит)
            Assert.Greater(Vector3.Dot(Flat(cam.transform.forward).normalized, toDome), 0.5f, "Камера смотрит по ходу движения");
        }

        static Vector3 Flat(Vector3 v) => new(v.x, 0, v.z);
    }
}
