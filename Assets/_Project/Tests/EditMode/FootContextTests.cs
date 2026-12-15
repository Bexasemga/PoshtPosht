using NUnit.Framework;
using Posht.Gameplay.Player;

namespace Posht.Tests
{
    /// <summary>Контекстная ГЛАВНАЯ пешком: что она сделает и что на ней написано (дизайн 2026-12-13).</summary>
    public class FootContextTests
    {
        static FootAction Choose(bool harnessed = false, bool carrying = false, bool vehicleNear = false, bool canMount = true,
                                 bool atHandles = false, bool cargoNear = false)
            => FootContextLogic.Choose(harnessed, carrying, vehicleNear, canMount, atHandles, cargoNear);

        [Test] public void Harnessed_ReleasesCart_EvenNextToDonkey() => Assert.AreEqual(FootAction.Release, Choose(harnessed: true, vehicleNear: true, cargoNear: true));
        [Test] public void Carrying_Places_EvenNextToVehicle() => Assert.AreEqual(FootAction.Place, Choose(carrying: true, vehicleNear: true));
        [Test] public void VehicleNear_Mounts() => Assert.AreEqual(FootAction.Mount, Choose(vehicleNear: true, atHandles: true, cargoNear: true));
        [Test] public void VehicleNear_Blocked_ShowsWhy() => Assert.AreEqual(FootAction.MountBlocked, Choose(vehicleNear: true, canMount: false));
        [Test] public void AtHandles_TakesSpilledMelonFirst() => Assert.AreEqual(FootAction.Take, Choose(atHandles: true, cargoNear: true));
        [Test] public void AtHandles_NothingSpilled_Harnesses() => Assert.AreEqual(FootAction.Harness, Choose(atHandles: true));
        [Test] public void CargoNear_Takes() => Assert.AreEqual(FootAction.Take, Choose(cargoNear: true));
        [Test] public void Nothing_None() => Assert.AreEqual(FootAction.None, Choose());

        [TestCase(FootAction.Release, "ОТПУСТИТЬ")]
        [TestCase(FootAction.Place, "ПОЛОЖИТЬ")]
        [TestCase(FootAction.Harness, "ТАЧКА")]
        [TestCase(FootAction.Take, "ВЗЯТЬ")]
        [TestCase(FootAction.None, "ДЕЙСТВИЕ")]
        public void Labels(FootAction a, string label) => Assert.AreEqual(label, FootContextLogic.Label(a, null));

        [Test] public void MountLabel_ComesFromVehicle()
        {
            Assert.AreEqual("В МАШИНУ", FootContextLogic.Label(FootAction.Mount, "В МАШИНУ"));
            Assert.AreEqual("ЧУЖОЙ ИШАК", FootContextLogic.Label(FootAction.MountBlocked, "ЧУЖОЙ ИШАК"));
        }
    }
}
