using System.Collections;
using NUnit.Framework;
using Posht.Core;
using Posht.Gameplay.Cart;
using Posht.Gameplay.Player;
using Posht.Gameplay.World;
using UnityEngine;
using UnityEngine.TestTools;

namespace Posht.Tests
{
    /// <summary>
    /// Упряжка на маршруте не возит людей перед собой: встаёт перед игроком, его тачкой и транспортом, едет дальше, когда путь свободен.
    /// Её кинематическое тело для игрока — движущаяся стена: 29.12.2026 конная арава протащила его через ряды на 12 м.
    /// Габариты — её же (ChorsuPropsDresser.Horses), место пустое, а маршрут — простой прямоугольник: на нём стороны и углы не мешают друг другу.
    /// То же на самом базаре — DonkeyTests.
    /// </summary>
    public sealed class DonkeyCartYieldTests
    {
        static readonly Vector3 Origin = new(600f, -500f, 0f);      // подальше от любой загруженной геометрии
        const float Nose = 2.5f, Side = 0.85f;                      // от оси упряжки до носа и до борта, м
        const float Body = PlayerRigFactory.Radius;

        GameObject _world;
        Rigidbody _cart;
        float _shift, _drop;

        [SetUp]
        public void SetUp()
        {
            Time.timeScale = 8f;                                    // всё ниже считает шаги физики, а не секунды: числа те же, ждать меньше
            _shift = _drop = 0f;
            _world = new GameObject("DonkeyCartWorld");
            var ground = GameObject.CreatePrimitive(PrimitiveType.Cube);
            ground.name = "Ground";
            ground.layer = ProjectLayers.Environment;
            ground.transform.SetParent(_world.transform);
            ground.transform.position = Origin + new Vector3(9f, -0.25f, 5f);
            ground.transform.localScale = new Vector3(60f, 0.5f, 60f);
        }

        [TearDown]
        public void TearDown()
        {
            Time.timeScale = 1f;
            Object.DestroyImmediate(_world);
        }

        // ---------------------------------------------------------------- кто на площадке

        /// <summary>Упряжка едет на восток вдоль первой стороны; у второго угла (18, 0) стоит 7 с, как на базаре.</summary>
        void SpawnCart(float x)
        {
            var go = new GameObject("Cart") { layer = ProjectLayers.Environment };
            go.SetActive(false);                                    // Awake читает маршрут и габариты — сначала настроить
            go.transform.SetParent(_world.transform);
            go.transform.SetPositionAndRotation(Origin + new Vector3(x, 0f, 0f), Quaternion.Euler(0f, 90f, 0f));
            go.AddComponent<DonkeyCartRoute>().Configure(new[]
            {
                Origin, Origin + new Vector3(18f, 0f, 0f), Origin + new Vector3(18f, 0f, 10f), Origin + new Vector3(0f, 0f, 10f),
            }, new[] { 1, 3 }, new Vector3(0f, 1f, 0.3f), new Vector3(Side * 2f, 2f, 4.4f));
            go.SetActive(true);
            _cart = go.GetComponent<Rigidbody>();
        }

        GameObject Place(string name, int layer, Vector3 at)
        {
            var go = new GameObject(name) { layer = layer };
            go.transform.SetParent(_world.transform);
            go.transform.position = at;
            return go;
        }

        Rigidbody SpawnPlayer(Vector3 at) =>
            PlayerRigFactory.Build(Place("Player", ProjectLayers.Player, at + Vector3.up * 0.02f)).GetComponent<Rigidbody>();

        /// <summary>Тачка — настоящая. Ишак и микровэн — тела с их слоем, массой и габаритами: модуль езды тестам не виден.</summary>
        Rigidbody SpawnVehicle(string what, Vector3 at)
        {
            var go = Place(what, ProjectLayers.Cart, at + Vector3.up * 0.03f);
            if (what == "тачка") return CartRigFactory.Build(go).GetComponent<Rigidbody>();
            var rb = go.AddComponent<Rigidbody>();
            rb.useGravity = false;
            rb.constraints = RigidbodyConstraints.FreezeRotation | RigidbodyConstraints.FreezePositionY;
            if (what == "ишак")
            {
                rb.mass = 180f;
                var c = go.AddComponent<CapsuleCollider>();
                c.direction = 2; c.radius = 0.3f; c.height = 1.5f; c.center = new Vector3(0f, 0.75f, 0f);
            }
            else
            {
                rb.mass = 1100f;
                var b = go.AddComponent<BoxCollider>();
                b.center = new Vector3(0f, 0.95f, 0f); b.size = new Vector3(1.36f, 1.2f, 3.4f);
            }
            return rb;
        }

        static void Teleport(Rigidbody rb, Vector3 at)
        {
            rb.position = at;
            rb.transform.position = at;
            rb.linearVelocity = Vector3.zero;
        }

        // ---------------------------------------------------------------- наблюдение

        static float Flat(Vector3 v) => new Vector2(v.x, v.z).magnitude;
        float CartX => _cart.position.x - Origin.x;

        /// <summary>
        /// Прожить s секунд симуляции (по шагам физики, как в CartTests). Заодно: насколько сдвигали <paramref name="who"/> (_shift)
        /// и какой была самая резкая потеря хода за 0.1 с (_drop).
        /// </summary>
        IEnumerator Live(float s, Rigidbody who = null)
        {
            var from = who ? who.position : Vector3.zero;
            var v = new float[6];
            var last = _cart.position;
            int steps = Mathf.CeilToInt(s / Time.fixedDeltaTime);
            for (int i = 0; i < steps; i++)
            {
                yield return new WaitForFixedUpdate();
                float now = Flat(_cart.position - last) / Time.fixedDeltaTime;
                last = _cart.position;
                if (i >= v.Length) _drop = Mathf.Max(_drop, v[i % v.Length] - now);
                v[i % v.Length] = now;
                if (who) _shift = Mathf.Max(_shift, Flat(who.position - from));
            }
        }

        IEnumerator AssertStands(string why)
        {
            var p = _cart.position;
            var r = _cart.rotation;
            yield return Live(1f);
            Assert.Less(Flat(_cart.position - p), 0.01f, $"{why}: стоит");
            Assert.Less(Quaternion.Angle(_cart.rotation, r), 0.1f, $"{why}: и не доворачивает");
        }

        IEnumerator AssertGoesOn(string why)
        {
            var p = _cart.position;
            yield return Live(4f);
            Assert.Greater(Flat(_cart.position - p), 2f, $"{why}: поехала дальше");
        }

        // ---------------------------------------------------------------- проверки

        [UnityTest]
        public IEnumerator PlayerOnPath_CartStops_AndGoesOnWhenHeLeaves()
        {
            SpawnCart(0f);
            var player = SpawnPlayer(Origin + new Vector3(6f, 0f, 0f));
            yield return Live(6f, player);
            float gap = 6f - Body - (CartX + Nose);
            Debug.Log($"[DonkeyCart] игрока сдвинуло на {_shift:0.000} м, до него осталось {gap:0.00} м, самая резкая потеря хода {_drop:0.00} м/с за 0.1 с");
            Assert.Less(_shift, 0.3f, "Упряжка не толкает стоящего игрока");
            Assert.That(gap, Is.InRange(0.3f, 1.5f), "Встала перед ним: не вплотную и не за версту");
            Assert.Less(_drop, 0.3f, "Тормозит плавно, а не вкопалась");
            yield return AssertStands("Игрок на пути");

            Teleport(player, Origin + new Vector3(6f, 0.02f, -6f));
            yield return AssertGoesOn("Игрок отошёл");
        }

        [UnityTest]
        public IEnumerator PlayerStepsOutUnderTheNose_IsNotCarriedAway()
        {
            SpawnCart(0f);
            var player = SpawnPlayer(Origin + new Vector3(6f, 0f, -6f));
            yield return Live(3f);
            Teleport(player, Origin + new Vector3(CartX + Nose + Body + 0.1f, 0.02f, 0f));
            yield return Live(4f, player);
            Debug.Log($"[DonkeyCart] выскочил под нос: сдвинуло на {_shift:0.000} м");
            Assert.Less(_shift, 0.3f, "Выскочил в 10 см от морды на полном ходу — встала, а не повезла");
            yield return AssertStands("Игрок под носом");
        }

        /// <summary>Стоящий сбоку — даже прислонившийся к борту — не помеха: иначе упряжка ждала бы его вечно.</summary>
        [UnityTest]
        public IEnumerator PlayerBesidePath_CartPassesWithoutWaiting([Values(0f, 0.15f)] float clear)
        {
            SpawnCart(0f);
            var player = SpawnPlayer(Origin + new Vector3(6f, 0f, Side + Body + clear));
            yield return Live(9f, player);
            Assert.Greater(CartX, 8.5f, $"Проехала мимо, не дожидаясь (в {clear:0.00} м от борта)");
            Assert.Less(_shift, 0.1f, "И игрока не задела");
        }

        /// <summary>
        /// На остановке упряжка доворачивает к следующей стороне на месте: нос идёт внутрь угла, хвост — наружу.
        /// Стоящего рядом это сметало, хотя колёса стояли.
        /// </summary>
        [UnityTest]
        public IEnumerator PlayerByTurningCart_IsNotSwept([Values("у носа", "у хвоста")] string where)
        {
            SpawnCart(12f);
            var player = SpawnPlayer(Origin + new Vector3(6f, 0f, -6f));
            yield return Live(6.5f);
            Assert.Greater(CartX, 16.4f, "Доехала до остановки");
            var local = where == "у носа" ? new Vector3(-Side - Body - 0.25f, 0.02f, 1.8f) : new Vector3(Side + Body + 0.25f, 0.02f, -1.5f);
            Teleport(player, _cart.position + _cart.rotation * local);
            yield return Live(8f, player);
            Debug.Log($"[DonkeyCart] доворот, игрок {where}: сдвинуло на {_shift:0.000} м, курс {_cart.rotation.eulerAngles.y:0}°");
            Assert.Less(_shift, 0.3f, $"Доворот на месте не сметает стоящего {where}");

            Teleport(player, Origin + new Vector3(6f, 0.02f, -6f));
            yield return Live(9f);
            Assert.Greater(_cart.position.z - Origin.z, 2f, "Игрок отошёл — упряжка поехала по следующей стороне");
        }

        [UnityTest]
        public IEnumerator VehicleOnPath_CartStops([Values("тачка", "ишак", "микровэн")] string what)
        {
            SpawnCart(0f);
            var body = SpawnVehicle(what, Origin + new Vector3(7f, 0f, 0f));
            yield return Live(1f);                                  // тачка осела на ножки
            yield return Live(6f, body);
            Debug.Log($"[DonkeyCart] {what}: сдвинуло на {_shift:0.000} м, нос упряжки на {CartX + Nose:0.00} м");
            Assert.Less(_shift, 0.3f, $"Упряжка не толкает: {what}");
            yield return AssertStands(what);
        }
    }
}
