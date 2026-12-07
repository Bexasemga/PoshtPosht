using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Posht.Core;
using Posht.Core.Events;
using Posht.Gameplay.Cart;
using Posht.Gameplay.Items;
using Posht.Gameplay.Player;
using UnityEngine;
using UnityEngine.TestTools;

namespace Posht.Tests
{
    /// <summary>
    /// Тачка в настоящей физике. Критерий M2: аккуратный игрок довозит 6 дынь через 2 бордюра,
    /// небрежный — роняет; нет дрожания и проваливания.
    /// </summary>
    public class CartTests
    {
        sealed class FakeInput : IMoveInput
        {
            public Vector2 Move { get; set; }
            public bool WalkHeld { get; set; }
        }

        static readonly Vector3 Origin = new(300f, -500f, 0f);
        GameObject _world;
        EventBus _events;
        CartPhysics _cart;
        CartHarness _harness;
        CartCargoZone _zone;
        List<CargoItem> _melons;
        PlayerMotor _motor;
        PlayerCartController _controller;
        FakeInput _input;
        int _spills;

        [SetUp]
        public void SetUp()
        {
            _world = new GameObject("CartTestWorld");
            _events = new EventBus();
            _spills = 0;
            _events.Subscribe<CargoSpilled>(e =>
            {
                _spills++;
                Debug.Log($"[CartTests] spill t={Time.time:0.00} at {e.Position - Origin} cart={(_cart ? Local(_cart.transform) : Vector3.zero)} pitch={(_cart ? _cart.transform.eulerAngles.x : 0):0}");
            });
            Block("Ground", new Vector3(0, -0.25f, 15), new Vector3(30, 0.5f, 60));
        }

        [TearDown]
        public void TearDown() => Object.Destroy(_world);

        GameObject Block(string name, Vector3 center, Vector3 size, float pitch = 0f, float yaw = 0f)
        {
            var b = GameObject.CreatePrimitive(PrimitiveType.Cube);
            b.name = name;
            b.layer = ProjectLayers.Environment;
            b.transform.SetParent(_world.transform);
            b.transform.SetPositionAndRotation(Origin + center, Quaternion.Euler(pitch, yaw, 0));
            b.transform.localScale = size;
            return b;
        }

        void SpawnCart(Vector3 localPos, int melons = 6)
        {
            var go = new GameObject("Cart");
            go.transform.SetParent(_world.transform);
            go.transform.position = Origin + localPos + Vector3.up * 0.03f;
            _cart = CartRigFactory.Build(go);
            _harness = go.GetComponent<CartHarness>();
            _zone = go.GetComponent<CartCargoZone>();
            _melons = new List<CargoItem>();
            for (int i = 0; i < melons; i++)
            {
                var m = new GameObject($"Melon_{i}");
                m.transform.SetParent(_world.transform);
                m.transform.SetPositionAndRotation(go.transform.TransformPoint(_zone.slots[i] - Vector3.up * 0.04f), go.transform.rotation);
                var item = CargoFactory.BuildMelon(m);
                item.Init(_events);
                _zone.Track(item);
                _melons.Add(item);
            }
        }

        void SpawnPlayerBehindCart()
        {
            var go = new GameObject("Player");
            go.transform.SetParent(_world.transform);
            go.transform.position = _harness.PlayerStandPoint(new Vector3(0, 0.85f, 0.45f)) + Vector3.up * 0.02f;
            go.transform.position = new Vector3(go.transform.position.x, Origin.y + 0.02f, go.transform.position.z);
            _motor = PlayerRigFactory.Build(go);
            _controller = go.AddComponent<PlayerCartController>();
            _input = new FakeInput();
            _motor.Init(_input, null);
            _controller.Init(_events, _harness);
        }

        static IEnumerator Seconds(float s)
        {
            float end = Time.time + s;
            while (Time.time < end) yield return new WaitForFixedUpdate();
        }

        int OnCart => _zone.Count();
        Vector3 Local(Transform t) => t.position - Origin;

        // ---------- Устойчивость ----------

        [UnityTest]
        public IEnumerator Cart_WithMelons_SettlesWithoutJitter()
        {
            SpawnCart(Vector3.zero);
            // Тачка заспавнена ровно и сначала откидывается на ножки (~18°): дыни докатываются до заднего борта ~3 с
            yield return Seconds(4f);
            Assert.AreEqual(6, OnCart, "Все дыни на тачке");
            Assert.Less(_cart.Body.linearVelocity.magnitude, 0.03f, "Тачка не дрожит");
            Assert.Less(_cart.Body.angularVelocity.magnitude, 0.05f);
            foreach (var m in _melons)
            {
                Assert.Less(m.Body.linearVelocity.magnitude, 0.03f, $"{m.name} не дрожит");
                Assert.Greater(_cart.transform.InverseTransformPoint(m.transform.position).y, CartRigFactory.PlatformY + 0.08f, $"{m.name} не провалился сквозь платформу");
            }
            Assert.AreEqual(0, _spills);
        }

        [UnityTest]
        public IEnumerator HarnessedCart_RidesLevelOnWheels()
        {
            SpawnCart(Vector3.zero);
            SpawnPlayerBehindCart();
            yield return Seconds(0.5f);
            _controller.ToggleHarness();
            Assert.IsTrue(_controller.IsHarnessed);
            yield return Seconds(1.5f);
            Assert.AreEqual(2, _cart.GroundedWheels, "Едет на двух колёсах");
            float pitch = Vector3.Angle(Vector3.ProjectOnPlane(_cart.transform.forward, Vector3.right), Vector3.forward);
            Assert.Less(pitch, 8f, "Платформа почти горизонтальна в руках");
            Assert.AreEqual(6, OnCart);
        }

        // ---------- Критерий M2 ----------

        static IEnumerable<float> CurbAngles() => new[] { 0f, 15f, -20f };

        [UnityTest]
        public IEnumerator Careful_DeliversMelonsOverTwoCurbs([ValueSource(nameof(CurbAngles))] float curbYaw)
        {
            Block("Curb1", new Vector3(0, 0.075f, 7), new Vector3(16, 0.15f, 0.4f), yaw: curbYaw);
            Block("Curb2", new Vector3(0, 0.075f, 15), new Vector3(16, 0.15f, 0.4f), yaw: -curbYaw);
            SpawnCart(Vector3.zero);
            SpawnPlayerBehindCart();
            yield return Seconds(0.5f);
            _controller.ToggleHarness();
            _input.WalkHeld = true;          // аккуратно: шагом
            _input.Move = Vector2.up;
            float t = 0;
            while (Local(_cart.transform).z < 20f && t < 25f) { t += Time.fixedDeltaTime; yield return new WaitForFixedUpdate(); }
            Debug.Log($"[CartTests] careful yaw={curbYaw}: доехал за {t:0.0} с, на тачке {OnCart}/6");
            _input.Move = Vector2.zero;
            yield return Seconds(1f);

            Assert.Greater(Local(_cart.transform).z, 19f, "Доехал через оба бордюра");
            Assert.IsTrue(_controller.IsHarnessed, "Тачка не вырвалась");
            Assert.GreaterOrEqual(OnCart, 5, $"Довёз минимум 5 из 6 (на тачке {OnCart}, упало {_spills})");
            foreach (var m in _melons) Assert.Greater(Local(m.transform).y, -0.2f, "Ничего не провалилось сквозь землю");
        }

        [UnityTest]
        public IEnumerator Careless_ZigzagRun_SpillsMelons()
        {
            Block("Curb1", new Vector3(0, 0.075f, 7), new Vector3(30, 0.15f, 0.4f));
            Block("Curb2", new Vector3(0, 0.075f, 15), new Vector3(30, 0.15f, 0.4f));
            SpawnCart(Vector3.zero);
            SpawnPlayerBehindCart();
            yield return Seconds(0.5f);
            _controller.ToggleHarness();
            _input.WalkHeld = false;         // бегом и виляя
            for (int i = 0; i < 12; i++)
            {
                _input.Move = new Vector2(i % 2 == 0 ? 1f : -1f, 0.6f);
                yield return Seconds(0.45f);
            }
            _input.Move = Vector2.zero;
            yield return Seconds(1.5f);
            Assert.Less(OnCart, 6, $"Небрежная езда роняет товар (на тачке {OnCart})");
            Assert.Greater(_spills, 0, "Событие CargoSpilled");
            Assert.IsTrue(_melons.Where(m => m.IsSpilled).All(m => m.Damage > 0f), "Упавшая дыня повреждена");
        }

        // ---------- Связь, склон ----------

        [UnityTest]
        public IEnumerator Harness_BreaksAwayOnHardYank()
        {
            SpawnCart(Vector3.zero, melons: 0);
            SpawnPlayerBehindCart();
            yield return Seconds(0.3f);
            bool brokeAway = false;
            _events.Subscribe<CartHarnessChanged>(e => { if (!e.Harnessed) brokeAway = e.BrokeAway; });
            _controller.ToggleHarness();
            yield return Seconds(0.2f);
            var rb = _motor.GetComponent<Rigidbody>();
            rb.position += Vector3.right * 2f; // резкий рывок вбок
            yield return Seconds(0.6f);
            Assert.IsFalse(_controller.IsHarnessed);
            Assert.IsTrue(brokeAway, "Тачка вырвалась (а не телепортировалась к игроку)");
        }

        [UnityTest]
        public IEnumerator ReleasedOnSlope_RollsAway()
        {
            // Склон 12° вниз по +Z
            Block("Slope", new Vector3(0, -1.0f, 8f), new Vector3(8, 0.5f, 20f), pitch: 12f);
            SpawnCart(new Vector3(0, 0.6f, 4f), melons: 0);
            var start = Local(_cart.transform);
            yield return Seconds(4f);
            Assert.Greater(Vector3.Distance(Local(_cart.transform), start), 1.0f, "Брошенная на склоне тачка катится");
        }

        [UnityTest]
        public IEnumerator PickUpAndPlaceOnCart()
        {
            SpawnCart(Vector3.zero, melons: 0);
            SpawnPlayerBehindCart();
            var m = new GameObject("LooseMelon");
            m.transform.SetParent(_world.transform);
            var item = CargoFactory.BuildMelon(m);
            item.Init(_events);
            // Лежит сбоку от игрока; Release(placedByPlayer) — касание земли не «пролил»
            item.Release(_motor.transform.position + _motor.transform.right * 0.6f + Vector3.up * 0.2f, Quaternion.identity, true);
            yield return Seconds(1f);

            _controller.Interact();
            Assert.AreSame(item, _controller.Carried, "Взял дыню");
            _controller.Interact();
            Assert.IsNull(_controller.Carried, "Положил");
            yield return Seconds(1.5f);
            Assert.AreEqual(1, OnCart, "Дыня на тачке");
            Assert.AreEqual(0, _spills, "Погрузка руками — не «пролил»");
        }
    }
}
