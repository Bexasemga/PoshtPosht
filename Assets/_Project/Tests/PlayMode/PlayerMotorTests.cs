using System.Collections;
using NUnit.Framework;
using Posht.Core;
using Posht.Gameplay.Player;
using UnityEngine;
using UnityEngine.TestTools;

namespace Posht.Tests
{
    /// <summary>Мотор игрока в настоящей физике: ходьба, бордюр 0.15 м, стена, пандус.</summary>
    public class PlayerMotorTests
    {
        sealed class FakeInput : IMoveInput
        {
            public Vector2 Move { get; set; }
            public bool WalkHeld { get; set; }
        }

        static readonly Vector3 Origin = new(0, -500f, 0); // подальше от любой загруженной геометрии
        GameObject _world;
        PlayerMotor _motor;
        FakeInput _input;

        [SetUp]
        public void SetUp()
        {
            _world = new GameObject("TestWorld");
            Block("Ground", new Vector3(0, -0.25f, 10), new Vector3(20, 0.5f, 40));
            var go = new GameObject("Player");
            go.transform.SetParent(_world.transform);
            go.transform.position = Origin + new Vector3(0, 0.02f, 0);
            _motor = PlayerRigFactory.Build(go);
            _input = new FakeInput();
            _motor.Init(_input, null);
        }

        Vector3 Local => _motor.transform.position - Origin;

        [TearDown]
        public void TearDown() => Object.DestroyImmediate(_world); // сразу: иначе мир живёт кадр в следующем тесте

        GameObject Block(string name, Vector3 center, Vector3 size, float pitch = 0)
        {
            var b = GameObject.CreatePrimitive(PrimitiveType.Cube);
            b.name = name;
            b.layer = ProjectLayers.Environment;
            b.transform.SetParent(_world.transform);
            b.transform.SetPositionAndRotation(Origin + center, Quaternion.Euler(pitch, 0, 0));
            b.transform.localScale = size;
            return b;
        }

        static IEnumerator Seconds(float s)
        {
            int steps = Mathf.CeilToInt(s / Time.fixedDeltaTime); // время симуляции, не Time.time (см. CartTests.Seconds)
            for (int i = 0; i < steps; i++) yield return new WaitForFixedUpdate();
        }

        [UnityTest]
        public IEnumerator RunsForward_AtRunSpeed()
        {
            _input.Move = Vector2.up;
            yield return Seconds(2f);
            float z = Local.z;
            Assert.Greater(z, 6.5f, "Должен пробежать > 6.5 м за 2 с");
            Assert.AreEqual(_motor.runSpeed, _motor.HorizontalSpeed, 0.3f);
            Assert.IsTrue(_motor.IsGrounded);
            Assert.Greater(Vector3.Dot(_motor.transform.forward, Vector3.forward), 0.95f, "Повернулся по ходу");
        }

        [UnityTest]
        public IEnumerator StopsWhenInputReleased()
        {
            _input.Move = Vector2.up;
            yield return Seconds(1f);
            _input.Move = Vector2.zero;
            yield return Seconds(0.5f);
            Assert.Less(_motor.HorizontalSpeed, 0.05f);
        }

        [UnityTest]
        public IEnumerator ClimbsCurb()
        {
            Block("Curb", new Vector3(0, 0.075f, 13), new Vector3(10, 0.15f, 20)); // бордюр на z = 3
            _input.Move = Vector2.up;
            yield return Seconds(2.5f);
            var p = Local;
            Assert.Greater(p.z, 6f, "Не застрял у бордюра");
            Assert.AreEqual(0.15f, p.y, 0.05f, "Стоит на бордюре");
        }

        [UnityTest]
        public IEnumerator BlockedByWall()
        {
            Block("Wall", new Vector3(0, 1f, 4), new Vector3(10, 2f, 0.5f));
            _input.Move = Vector2.up;
            yield return Seconds(2f);
            Assert.Less(Local.z, 3.75f);
            Assert.Less(Local.y, 0.1f, "Не залез на стену");
        }

        [UnityTest]
        public IEnumerator WalksUpRamp()
        {
            // Пандус ~8.5° до высоты 1.2 м (как погрузочная платформа на оптовке), дальше платформа
            float len = 8.1f, angle = Mathf.Atan2(1.2f, 8f) * Mathf.Rad2Deg;
            Block("Ramp", new Vector3(0, 0.6f - 0.15f, 6f), new Vector3(4, 0.3f, len), -angle);
            Block("Dock", new Vector3(0, 0.6f, 14f), new Vector3(4, 1.2f, 8f));
            _input.Move = Vector2.up;
            yield return Seconds(4f);
            var p = Local;
            Assert.Greater(p.z, 11f, "Поднялся по пандусу на платформу");
            Assert.AreEqual(1.2f, p.y, 0.1f);
        }
    }
}
