using NUnit.Framework;
using Posht.Core;
using UnityEngine;

namespace Posht.Tests
{
    /// <summary>Проверяет, что Tools/Posht/Setup/Apply Project Settings применены (раздел 10).</summary>
    public class ProjectSettingsTests
    {
        [Test]
        public void Layers_MatchProjectLayers()
        {
            foreach (var (index, name) in ProjectLayers.All)
                Assert.AreEqual(index, LayerMask.NameToLayer(name), $"Layer '{name}'");
        }

        [Test]
        public void Physics_TimestepAndSolver()
        {
            Assert.AreEqual(1f / 60f, Time.fixedDeltaTime, 0.0005f);
            Assert.GreaterOrEqual(Physics.defaultSolverIterations, 10);
            Assert.GreaterOrEqual(Physics.defaultSolverVelocityIterations, 2);
        }

        [Test]
        public void CollisionMatrix_TriggersIgnoreEnvironment()
        {
            Assert.IsTrue(Physics.GetIgnoreLayerCollision(ProjectLayers.Triggers, ProjectLayers.Environment));
            Assert.IsFalse(Physics.GetIgnoreLayerCollision(ProjectLayers.Cargo, ProjectLayers.Cart));
            Assert.IsFalse(Physics.GetIgnoreLayerCollision(ProjectLayers.Player, ProjectLayers.Environment));
        }
    }
}
