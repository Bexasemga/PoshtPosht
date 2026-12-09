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
    /// Этап 6: в настоящей сцене Chorsu герой — модель с аниматором; скорость и тачка доходят до Animator,
    /// впряжённый герой держит руками ручки тачки (IK), тачка и дыни — арт-модели. Кадры — Screenshots/Player_*.png.
    /// </summary>
    public class PlayerArtTests
    {
        sealed class FakeInput : IMoveInput
        {
            public Vector2 Move { get; set; }
            public bool WalkHeld { get; set; }
        }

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
        public IEnumerator Hero_Animates_AndHoldsCartHandles()
        {
            yield return SceneManager.LoadSceneAsync(SceneNames.Chorsu, LoadSceneMode.Single);
            yield return new WaitForSeconds(0.5f);

            var motor = Object.FindAnyObjectByType<PlayerMotor>();
            var driver = Object.FindAnyObjectByType<CharacterAnimatorDriver>();
            var cartCtl = Object.FindAnyObjectByType<PlayerCartController>();
            var cart = Object.FindAnyObjectByType<CartHarness>();
            Assert.NotNull(driver, "у игрока модель героя с CharacterAnimatorDriver");
            var anim = driver.GetComponent<Animator>();
            Assert.IsTrue(anim.isHuman && anim.runtimeAnimatorController != null, "Humanoid + AC_Character");
            Assert.IsFalse(motor.GetComponentInChildren<CapsuleCollider>().GetComponent<MeshRenderer>(), "капсула-визуал убрана");

            // тачка и дыни — арт-модели (greybox-коробки только коллайдеры)
            Assert.NotNull(cart.transform.Find("Art_Body"), "арт-модель тачки");
            foreach (var r in cart.GetComponentsInChildren<MeshRenderer>())
                if (r.enabled) Assert.IsTrue(UnderArt(r.transform), $"видим только арт тачки, а не {r.name}");

            // ходьба: Speed доходит до аниматора
            var input = new FakeInput();
            motor.Init(input, null);
            input.Move = new Vector2(motor.transform.forward.x, motor.transform.forward.z);
            input.WalkHeld = true;
            yield return new WaitForSeconds(0.8f);
            Assert.Greater(anim.GetFloat("Speed"), 0.5f, "Speed в аниматоре при ходьбе");
            input.Move = Vector2.zero;
            yield return new WaitForSeconds(1.0f);

            // вернуться к ручкам и впрячься
            motor.transform.position = cart.GripWorld - cart.transform.forward * 0.45f;
            motor.GetComponent<Rigidbody>().position = motor.transform.position;
            motor.transform.rotation = cart.transform.rotation;
            yield return new WaitForSeconds(0.3f);
            cartCtl.ToggleHarness();
            Assert.IsTrue(cartCtl.IsHarnessed, "впрягся");
            input.Move = new Vector2(cart.transform.forward.x, cart.transform.forward.z) * 0.5f;
            yield return new WaitForSeconds(1.5f);
            Assert.IsTrue(anim.GetBool("Pushing"), "Pushing в аниматоре");
            Assert.Greater(driver.IkWeight, 0.9f, "IK рук включён");

            var gripL = cart.transform.TransformPoint(new Vector3(-0.24f, cart.gripLocal.y, cart.gripLocal.z));
            var gripR = cart.transform.TransformPoint(new Vector3(0.24f, cart.gripLocal.y, cart.gripLocal.z));
            float dl = Vector3.Distance(anim.GetBoneTransform(HumanBodyBones.LeftHand).position, gripL);
            float dr = Vector3.Distance(anim.GetBoneTransform(HumanBodyBones.RightHand).position, gripR);
            Debug.Log($"[PlayerArt] кисти до ручек: L {dl:0.000} м, R {dr:0.000} м");
            Assert.Less(dl, 0.15f, "левая кисть на ручке");
            Assert.Less(dr, 0.15f, "правая кисть на ручке");

            var cam = Camera.main;
            Shot(cam, "_warmup", null);
            Shot(cam, "Player_01_game", null);
            var side = motor.transform.position + motor.transform.right * 3.2f + motor.transform.forward * 0.9f + Vector3.up * 1.4f;
            Shot(cam, "Player_02_side", (side, motor.transform.position + motor.transform.forward * 0.8f + Vector3.up * 0.8f));
            var front = motor.transform.position + motor.transform.forward * 4.5f + motor.transform.right * 1.5f + Vector3.up * 2.2f;
            Shot(cam, "Player_03_front", (front, motor.transform.position + motor.transform.forward * 0.9f + Vector3.up * 0.8f));
            File.Delete("Screenshots/_warmup.png");
        }

        static bool UnderArt(Transform t)
        {
            for (; t; t = t.parent) if (t.name.StartsWith("Art_")) return true;
            return false;
        }

        /// <summary>Снимок игровой камерой или отдельной камерой с точки (pos → look).</summary>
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
                cam.fieldOfView = 40;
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
