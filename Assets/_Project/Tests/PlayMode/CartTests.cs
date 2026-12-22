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

        // Немедленно: отложенный Destroy оставлял мир прошлого теста на кадр в той же точке Origin —
        // новые дыни сталкивались со старыми, и Cart_WithMelons_SettlesWithoutJitter «плавал» внутри набора.
        [TearDown]
        public void TearDown() => Object.DestroyImmediate(_world);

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

        /// <summary>Ждать s секунд СИМУЛЯЦИИ (по числу шагов физики). Time.time после долгого кадра
        /// убегает вперёд физики — тест проверял дыни на 1.75 с вместо 4 с и «плавал».</summary>
        static IEnumerator Seconds(float s)
        {
            int steps = Mathf.CeilToInt(s / Time.fixedDeltaTime);
            for (int i = 0; i < steps; i++) yield return new WaitForFixedUpdate();
        }

        int OnCart => _zone.Count();
        Vector3 Local(Transform t) => t.position - Origin;

        // ---------- Устойчивость ----------

        bool AllAtRest() =>
            _cart.Body.linearVelocity.magnitude < 0.03f && _cart.Body.angularVelocity.magnitude < 0.05f &&
            _melons.TrueForAll(m => m.Body.linearVelocity.magnitude < 0.03f);

        string Describe() => $"тачка v={_cart.Body.linearVelocity} w={_cart.Body.angularVelocity} колёс {_cart.GroundedWheels}; " + string.Join(", ", _melons.ConvertAll(m => $"{m.name} {m.Body.linearVelocity.magnitude:F3}"));

        [UnityTest]
        public IEnumerator Cart_WithMelons_SettlesWithoutJitter()
        {
            SpawnCart(Vector3.zero);
            // Тачка заспавнена ровно и сначала откидывается на ножки (~18°): дыни съезжают назад, передняя пара
            // часто разворачивается поперёк и докатывается дольше (на Apple Silicon — до ~5 с). Поэтому проверяем смысл:
            // всё успокаивается за ≤ 8 с, а после этого секунду стоит без дрожания.
            // «Успокоилось» = непрерывно в покое 0.5 с (мгновенный снимок ловит дыню в мёртвой точке покачивания).
            yield return Seconds(3f);
            int need = Mathf.CeilToInt(0.5f / Time.fixedDeltaTime), rest = 0;
            for (int i = 0; i < Mathf.CeilToInt(7f / Time.fixedDeltaTime) && rest < need; i++)
            {
                yield return new WaitForFixedUpdate();
                rest = AllAtRest() ? rest + 1 : 0;
            }
            Assert.GreaterOrEqual(rest, need, $"Тачка и дыни успокоились за 10 с ({Describe()})");
            yield return Seconds(1f);
            Assert.AreEqual(6, OnCart, "Все дыни на тачке");
            Assert.Less(_cart.Body.linearVelocity.magnitude, 0.03f, "Тачка не дрожит");
            Assert.Less(_cart.Body.angularVelocity.magnitude, 0.05f);
            foreach (var m in _melons)
            {
                Assert.Less(m.Body.linearVelocity.magnitude, 0.03f, $"{m.name} не дрожит после успокоения");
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

        /// <summary>Мостик через арык (размеры — ChorsuPropsDresser.Bridge): по сходням 19° и настилу 0.46 м тачка проходит, не теряя дынь.</summary>
        [UnityTest]
        public IEnumerator Careful_CrossesAryqBridge()
        {
            const float w = 2.1f, x0 = 0.66f, x1 = 1.9f, top = 0.46f, low = 0.03f, thick = 0.12f, at = 8f;
            float tilt = Mathf.Atan2(top - low, x1 - x0) * Mathf.Rad2Deg, len = new Vector2(x1 - x0, top - low).magnitude;
            Block("Aryq", new Vector3(0, 0.16f, at), new Vector3(12, 0.32f, 0.9f));
            Block("Deck", new Vector3(0, top - thick / 2f, at), new Vector3(w, thick, 2 * x0 + 0.02f));
            foreach (float s in new[] { -1f, 1f })
            {
                var down = Quaternion.Euler(s * tilt, 0, 0) * Vector3.up * (thick / 2f);
                Block("Ramp", new Vector3(0, (top + low) / 2f, at + s * (x0 + x1) / 2f) - down, new Vector3(w, thick, len + 0.03f), pitch: s * tilt);
                Block("Rail", new Vector3(s * (w / 2f - 0.05f), top + 0.45f, at), new Vector3(0.1f, 0.9f, 1.66f));
            }
            SpawnCart(Vector3.zero);
            SpawnPlayerBehindCart();
            yield return Seconds(0.5f);
            _controller.ToggleHarness();
            _input.WalkHeld = true;
            _input.Move = Vector2.up;
            float t = 0, high = 0;
            while (Local(_cart.transform).z < 14f && t < 25f) { t += Time.fixedDeltaTime; high = Mathf.Max(high, Local(_motor.transform).y); yield return new WaitForFixedUpdate(); }
            Debug.Log($"[CartTests] мостик: за {t:0.0} с, на тачке {OnCart}/6, игрок поднимался на {high:0.00} м");
            _input.Move = Vector2.zero;
            yield return Seconds(1f);
            Assert.Greater(Local(_cart.transform).z, 13f, "Переехал мостик");
            Assert.Greater(high, 0.4f, "Игрок прошёл по настилу");
            Assert.IsTrue(_controller.IsHarnessed, "Тачка не вырвалась");
            Assert.GreaterOrEqual(OnCart, 5, $"Довёз минимум 5 из 6 (на тачке {OnCart}, упало {_spills})");
        }

        /// <summary>Полная загрузка (9 дынь, верхний ряд «горкой»): аккуратно через 2 бордюра теряем не больше одной.</summary>
        [UnityTest]
        public IEnumerator Careful_FullLoad_DeliversOverTwoCurbs()
        {
            Block("Curb1", new Vector3(0, 0.075f, 7), new Vector3(16, 0.15f, 0.4f));
            Block("Curb2", new Vector3(0, 0.075f, 15), new Vector3(16, 0.15f, 0.4f));
            SpawnCart(Vector3.zero, melons: 9);
            SpawnPlayerBehindCart();
            yield return Seconds(1f);
            Assert.AreEqual(9, OnCart, "Все 9 дынь улеглись в кузов");
            _controller.ToggleHarness();
            _input.WalkHeld = true;
            _input.Move = Vector2.up;
            float t = 0;
            float lastLog = 0f;
            while (Local(_cart.transform).z < 20f && t < 30f)
            {
                t += Time.fixedDeltaTime; yield return new WaitForFixedUpdate();
                if (t - lastLog > 1f && Local(_cart.transform).z > 12f)
                {
                    lastLog = t;
                    var com = _cart.transform.InverseTransformPoint(_cart.Body.worldCenterOfMass);
                    Debug.Log($"[CartTests] full diag t={t:0} z={Local(_cart.transform).z:0.00} v={_cart.ForwardSpeed:0.00} колёс {_cart.GroundedWheels} растяж {_harness.Stretch:0.00} тангаж {_cart.transform.eulerAngles.x:0} игрок z={Local(_motor.transform).z:0.00} дыни ц.z={_melons.Average(m => _cart.transform.InverseTransformPoint(m.transform.position).z):0.00}");
                }
            }
            _input.Move = Vector2.zero;
            yield return Seconds(1f);
            Debug.Log($"[CartTests] full load: доехал за {t:0.0} с, на тачке {OnCart}/9, помято {_melons.Count(m => m.Damage > 0f)}, ср. урон {_melons.Average(m => m.Damage):0.000}");
            Assert.Less(_melons.Average(m => m.Damage), 0.05f, "Шагом груз почти не мнётся");
            Assert.Greater(Local(_cart.transform).z, 19f, "Доехал через оба бордюра");
            Assert.IsTrue(_controller.IsHarnessed, "Тачка не вырвалась");
            Assert.GreaterOrEqual(OnCart, 8, $"Довёз минимум 8 из 9 (на тачке {OnCart})");
        }

        /// <summary>Стабилизатор: боковой толчок кренит тачку, но она возвращается на оба колеса.</summary>
        [UnityTest]
        public IEnumerator SideBump_DoesNotTipCart()
        {
            SpawnCart(Vector3.zero);
            SpawnPlayerBehindCart();
            yield return Seconds(0.5f);
            _controller.ToggleHarness();
            yield return Seconds(1.5f);
            // Толчок плечом прохожего: ~25 Н·с вбок в верх борта
            _cart.Body.AddForceAtPosition(Vector3.right * 25f, _cart.transform.TransformPoint(new Vector3(0, 0.75f, 0.2f)), ForceMode.Impulse);
            float maxRoll = 0f;
            for (int i = 0; i < Mathf.CeilToInt(2.5f / Time.fixedDeltaTime); i++)
            {
                yield return new WaitForFixedUpdate();
                maxRoll = Mathf.Max(maxRoll, Mathf.Abs(_cart.RollDeg));
            }
            Debug.Log($"[CartTests] side bump: макс. крен {maxRoll:0}°, сейчас {_cart.RollDeg:0}°");
            Assert.Less(Mathf.Abs(_cart.RollDeg), 5f, "Вернулась на ровный ход");
            Assert.AreEqual(2, _cart.GroundedWheels, "Оба колеса на земле");
            Assert.GreaterOrEqual(OnCart, 5, "Толчок не вытряхнул груз");
        }

        [UnityTest]
        public IEnumerator Careless_ZigzagRun_SpillsMelons()
        {
            Block("Curb1", new Vector3(0, 0.075f, 7), new Vector3(30, 0.15f, 0.4f));
            Block("Curb2", new Vector3(0, 0.075f, 15), new Vector3(30, 0.15f, 0.4f));
            // Полная загрузка: высокие борта держат нижний ряд, а «горка» сверху при беге зигзагом слетает
            SpawnCart(Vector3.zero, melons: 9);
            SpawnPlayerBehindCart();
            yield return Seconds(1f);
            _controller.ToggleHarness();
            _input.WalkHeld = false;         // бегом и виляя
            float maxRoll = 0f; int firstSpillStep = -1; bool brokeAway = false;
            _events.Subscribe<CartHarnessChanged>(e => { if (!e.Harnessed && e.BrokeAway) brokeAway = true; });
            for (int i = 0; i < 12; i++)
            {
                _input.Move = new Vector2(i % 2 == 0 ? 1f : -1f, 0.6f);
                for (int k = 0; k < Mathf.CeilToInt(0.45f / Time.fixedDeltaTime); k++)
                {
                    yield return new WaitForFixedUpdate();
                    maxRoll = Mathf.Max(maxRoll, Mathf.Abs(_cart.RollDeg));
                    if (firstSpillStep < 0 && _spills > 0) firstSpillStep = i;
                }
            }
            Debug.Log($"[CartTests] careless diag: макс. крен {maxRoll:0}°, первое падение на шаге {firstSpillStep}, вырвалась {brokeAway}, z={Local(_cart.transform).z:0.0}");
            _input.Move = Vector2.zero;
            yield return Seconds(1.5f);
            int bruised = _melons.Count(m => !m.IsSpilled && m.Damage > 0f);
            Debug.Log($"[CartTests] careless: на тачке {OnCart}/9, упало {_spills}, помято в кузове {bruised}, ср. урон {_melons.Average(m => m.Damage):0.000}");
            // Вариант «В»: верх «горки» слетает И/ИЛИ груз мнётся о борта — небрежность стоит денег
            Assert.Greater(_spills + bruised, 0, "Небрежная езда роняет или мнёт товар");
            Assert.Greater(_melons.Average(m => m.Damage), 0.03f, "Ощутимый урон грузу");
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

        /// <summary>Отпущенная тачка стоит на «ручнике» даже на склоне 12° (раньше — уезжала).</summary>
        [UnityTest]
        public IEnumerator ReleasedOnSlope_HoldsOnBrake()
        {
            Block("Slope", new Vector3(0, -1.0f, 8f), new Vector3(8, 0.5f, 20f), pitch: 12f);
            SpawnCart(new Vector3(0, 0.6f, 4f), melons: 0);
            yield return Seconds(1f); // приземлилась на склон
            var start = Local(_cart.transform);
            yield return Seconds(4f);
            Assert.Less(Vector3.Distance(Local(_cart.transform), start), 0.3f, "Брошенная на склоне тачка стоит на ручнике");
        }

        [UnityTest]
        public IEnumerator PickUpNearCart_LoadsStraightIntoCart()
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

            // у тачки одно нажатие кладёт дыню прямо в кузов (15.12)
            _controller.Interact();
            Assert.IsNull(_controller.Carried, "У тачки дыня не остаётся в руках");
            yield return Seconds(1.5f);
            Assert.AreEqual(1, OnCart, "Дыня на тачке");
            Assert.AreEqual(0, _spills, "Погрузка руками — не «пролил»");
        }
    }
}
