using System.Collections.Generic;
using NUnit.Framework;
using Posht.Riding;
using UnityEngine;

namespace Posht.Tests
{
    /// <summary>Руки от первого лица (Фаза 6): выбор цели, состояния, куда положить.</summary>
    public class FpvGrabTests
    {
        static readonly Vector3 Eye = new(0, 1.6f, 0);

        [Test] public void Pick_PrefersCenterOfView()
        {
            var items = new List<GrabCandidate> { new(new Vector3(0.5f, 1.2f, 1.2f), 0.1f), new(new Vector3(0f, 1.3f, 1.4f), 0.1f) };
            var fwd = (new Vector3(0f, 1.3f, 1.4f) - Eye).normalized;
            Assert.AreEqual(1, GrabLogic.PickTarget(Eye, fwd, items, 2.2f, 22f));
        }

        [Test] public void Pick_IgnoresOutOfReachAndBehind()
        {
            var items = new List<GrabCandidate> { new(new Vector3(0, 1.6f, 4f), 0.1f), new(new Vector3(0, 1.6f, -1f), 0.1f) };
            Assert.AreEqual(-1, GrabLogic.PickTarget(Eye, Vector3.forward, items, 2.2f, 22f));
        }

        [Test] public void Pick_BigItemCountsByEdge()
        {
            // большой ящик чуть в стороне от конуса — край попадает
            var items = new List<GrabCandidate> { new(new Vector3(0.75f, 1.6f, 1.5f), 0.4f) };
            Assert.AreEqual(0, GrabLogic.PickTarget(Eye, Vector3.forward, items, 2.2f, 22f));
            Assert.AreEqual(-1, GrabLogic.PickTarget(Eye, Vector3.forward, new List<GrabCandidate> { new(new Vector3(0.75f, 1.6f, 1.5f), 0.02f) }, 2.2f, 22f));
        }

        [Test] public void Pick_EmptyList() => Assert.AreEqual(-1, GrabLogic.PickTarget(Eye, Vector3.forward, new List<GrabCandidate>(), 2.2f, 22f));

        [Test] public void Hands_StateFlow()
        {
            var m = new HandsMachine();
            Assert.AreEqual("ВЗЯТЬ", m.GrabLabel);
            Assert.IsFalse(m.ToggleInspect(), "пустыми руками рассматривать нечего");
            Assert.IsFalse(m.Release());
            Assert.IsFalse(m.Grab(-1));
            Assert.IsTrue(m.Grab(7));
            Assert.AreEqual(HandsState.Holding, m.State);
            Assert.AreEqual("ПОЛОЖИТЬ", m.GrabLabel);
            Assert.IsFalse(m.Grab(8), "вторую вещь в занятые руки не взять");
            Assert.IsTrue(m.ToggleInspect());
            Assert.AreEqual(HandsState.Inspecting, m.State);
            Assert.AreEqual("ГОТОВО", m.InspectLabel);
            Assert.IsTrue(m.ToggleInspect());
            Assert.AreEqual(HandsState.Holding, m.State);
            Assert.IsTrue(m.Release());
            Assert.AreEqual(HandsState.Empty, m.State);
            Assert.AreEqual(-1, m.HeldId);
        }

        [Test] public void Place_OnFlatSurface_ElseAtFeet()
        {
            var feet = new Vector3(1, 0, 1);
            var onTable = GrabLogic.PlacePoint(true, new Vector3(0, 0.9f, 2), Vector3.up, 0.1f, feet);
            Assert.AreEqual(1.01f, onTable.y, 0.001f);
            Assert.AreEqual(2f, onTable.z, 0.001f);
            var wall = GrabLogic.PlacePoint(true, new Vector3(0, 1.2f, 2), Vector3.back, 0.1f, feet);
            Assert.AreEqual(feet.x, wall.x, 0.001f);
            Assert.AreEqual(0.11f, wall.y, 0.001f);
            var miss = GrabLogic.PlacePoint(false, default, Vector3.up, 0.2f, feet);
            Assert.AreEqual(0.21f, miss.y, 0.001f);
        }
    }
}
