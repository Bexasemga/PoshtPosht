using NUnit.Framework;
using Posht.EditorTools.Generators;
using Posht.Gameplay.World;
using Unity.AI.Navigation;
using UnityEngine;
using UnityEngine.AI;

namespace Posht.Tests
{
    /// <summary>
    /// Строит болванку в памяти (без ассетов), проверяет масштаб, ключевые объекты и проходимость NavMesh.
    /// </summary>
    public class ChorsuGreyboxTests
    {
        GameObject _root;
        NavMeshSurface _surface;
        ChorsuGreyboxBuilder.Result _result;

        [OneTimeSetUp]
        public void Build()
        {
            var mesh = DomeMeshFactory.Create(ChorsuGreyboxBuilder.DomeRadius, ChorsuGreyboxBuilder.DomeHeight);
            _result = new ChorsuGreyboxBuilder(GreyboxPalette.CreateInMemory(), mesh).Build();
            _root = _result.Root;
            _surface = ChorsuSceneGenerator.BuildNavMesh(_root);
        }

        [OneTimeTearDown]
        public void Cleanup()
        {
            if (_surface != null) _surface.RemoveData();
            if (_root != null) Object.DestroyImmediate(_root);
        }

        [Test]
        public void Ground_Is300x300()
        {
            var ground = _root.transform.Find("Ground/Ground_Asphalt");
            Assert.NotNull(ground);
            var b = ground.GetComponent<Renderer>().bounds;
            Assert.AreEqual(300f, b.size.x, 0.01f);
            Assert.AreEqual(300f, b.size.z, 0.01f);
            Assert.AreEqual(0f, b.max.y, 0.01f, "Верх земли = 0");
        }

        [Test]
        public void KeyLandmarks_Exist()
        {
            foreach (var path in new[] { "Dome_Chorsu/SM_ChorsuDome", "Metro_Chorsu/PlayerSpawn", "Wholesale_Optovka/LoadingDock",
                                         "Landmark_Kukeldash/Madrasa_Pishtaq", "Landmark_KhojaAhrorVali/Mosque_Dome",
                                         "Street_Obstacles/TutorialCurb_1", "Street_Obstacles/TutorialCurb_2", "Ruler_Scale/Ruler_Human_1.75m" })
                Assert.NotNull(_root.transform.Find(path), path);
        }

        [Test]
        public void Ruler_HumanIs175cm()
        {
            var b = _root.transform.Find("Ruler_Scale/Ruler_Human_1.75m").GetComponent<Renderer>().bounds;
            Assert.AreEqual(1.75f, b.size.y, 0.01f);
            Assert.AreEqual(0f, b.min.y, 0.01f);
        }

        [Test]
        public void ReligiousLandmarks_HaveRespectZones()
        {
            var zones = _root.GetComponentsInChildren<RespectZone>();
            Assert.AreEqual(2, zones.Length);
            foreach (var z in zones)
                Assert.IsTrue(z.GetComponent<BoxCollider>().isTrigger);
        }

        [Test]
        public void Spawn_IsOnNavMesh()
        {
            Assert.IsTrue(NavMesh.SamplePosition(_result.Spawn.position, out _, 1.0f, NavMesh.AllAreas));
        }

        [TestCase(0f, 0f, 0f, TestName = "Path_MetroToDomeCenter")]       // центр купола (на платформе)
        [TestCase(17.7f, 0f, 17.7f, TestName = "Path_MetroToDomeRings")]  // между кольцами прилавков (r=25, 45°)
        [TestCase(-75f, 0f, 70f, TestName = "Path_MetroToWholesale")]
        [TestCase(-80f, 1.2f, 99f, TestName = "Path_MetroToLoadingDockTop")]
        [TestCase(75f, 0.15f, 52f, TestName = "Path_MetroToFruitRows")]
        [TestCase(-40f, 0f, -50f, TestName = "Path_ThroughNarrowAlley")]
        public void Path_FromSpawn_IsComplete(float x, float y, float z)
        {
            Assert.IsTrue(NavMesh.SamplePosition(new Vector3(x, y, z), out var hit, 2f, NavMesh.AllAreas), "Точка не на NavMesh");
            var path = new NavMeshPath();
            NavMesh.CalculatePath(_result.Spawn.position, hit.position, NavMesh.AllAreas, path);
            Assert.AreEqual(NavMeshPathStatus.PathComplete, path.status);
        }
    }
}
