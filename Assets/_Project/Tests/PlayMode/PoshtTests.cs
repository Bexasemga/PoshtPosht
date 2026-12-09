using System.Collections;
using NUnit.Framework;
using Posht.Core;
using Posht.Core.Events;
using Posht.Gameplay.NPC;
using Posht.Gameplay.Player;
using Unity.AI.Navigation;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.TestTools;

namespace Posht.Tests
{
    /// <summary>«Пошт!»: NPC в радиусе уступают дорогу, дальние — нет, кулдаун не даёт спамить.</summary>
    public class PoshtTests
    {
        static readonly Vector3 Origin = new(-300f, -500f, 0f);
        GameObject _world;
        EventBus _events;

        [SetUp]
        public void SetUp()
        {
            _world = new GameObject("PoshtTestWorld");
            _world.transform.position = Origin;
            _events = new EventBus();

            var ground = GameObject.CreatePrimitive(PrimitiveType.Cube);
            ground.layer = ProjectLayers.Environment;
            ground.transform.SetParent(_world.transform);
            ground.transform.SetPositionAndRotation(Origin + new Vector3(0, -0.25f, 5), Quaternion.identity);
            ground.transform.localScale = new Vector3(30, 0.5f, 40);

            // NavMesh печём в рантайме — как генератор, по коллайдерам Environment
            var surface = _world.AddComponent<NavMeshSurface>();
            surface.collectObjects = CollectObjects.Children;
            surface.useGeometry = NavMeshCollectGeometry.PhysicsColliders;
            surface.layerMask = 1 << ProjectLayers.Environment;
            surface.BuildNavMesh();
        }

        [TearDown]
        public void TearDown() => Object.DestroyImmediate(_world); // сразу: иначе мир живёт кадр в следующем тесте

        MarketNpc SpawnNpc(string name, Vector3 local)
        {
            var go = new GameObject(name) { layer = ProjectLayers.NPC };
            go.transform.SetParent(_world.transform);
            go.transform.position = Origin + local;
            var col = go.AddComponent<CapsuleCollider>();
            col.isTrigger = true;
            col.center = Vector3.up * 0.85f;
            col.height = 1.7f;
            col.radius = 0.3f;
            var agent = go.AddComponent<NavMeshAgent>();
            agent.radius = 0.35f;
            agent.speed = 1.2f;
            var npc = go.AddComponent<MarketNpc>();
            npc.Init(_events, 1);
            return npc;
        }

        [UnityTest]
        public IEnumerator Posht_NearNpcDodges_FarDoesNot_CooldownBlocksSpam()
        {
            var near = SpawnNpc("Near", new Vector3(0.6f, 0, 4f));
            var far = SpawnNpc("Far", new Vector3(1f, 0, 10f));
            var player = new GameObject("Shouter");
            player.transform.SetParent(_world.transform);
            player.transform.SetPositionAndRotation(Origin, Quaternion.identity);
            var shouter = player.AddComponent<PoshtShouter>();
            shouter.Init(_events);
            int heard = 0;
            _events.Subscribe<PoshtShouted>(_ => heard++);
            yield return null;
            yield return null;
            Assert.IsTrue(near.GetComponent<NavMeshAgent>().isOnNavMesh, "NPC стоит на NavMesh");

            var nearStart = near.transform.position;
            Assert.IsTrue(shouter.TryShout());
            Assert.AreEqual(1, near.DodgeCount, "Ближний (4 м) уступает дорогу");
            Assert.AreEqual(0, far.DodgeCount, "Дальний (10 м) не реагирует");
            Assert.IsTrue(near.IsDodging);

            Assert.IsFalse(shouter.TryShout(), "Кулдаун");
            Assert.AreEqual(1, heard, "Второй крик не прошёл");
            Assert.Greater(shouter.CooldownRemaining, 2f);

            float end = Time.time + 1.5f;
            while (Time.time < end) yield return null;
            Vector3 moved = near.transform.position - nearStart;
            Assert.Greater(Mathf.Abs(moved.x), 1f, $"Отошёл вбок с линии движения (сдвиг {moved})");
        }
    }
}
