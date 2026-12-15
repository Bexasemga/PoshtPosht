using NUnit.Framework;
using Posht.Gameplay.Economy;

namespace Posht.Tests
{
    /// <summary>Время суток влияет на базар: опт, толпа, ряды (плейтест 15.12).</summary>
    public class BazaarClockTests
    {
        static float H(float h) => h * 60f;

        [Test] public void Morning_WholesaleCheaper() => Assert.Less(BazaarClock.WholesaleFactor(H(8)), BazaarClock.WholesaleFactor(H(13)));
        [Test] public void Noon_CrowdDensest() => Assert.Greater(BazaarClock.CrowdFactor(H(13)), BazaarClock.CrowdFactor(H(8)));
        [Test] public void Evening_CrowdThinner() => Assert.Less(BazaarClock.CrowdFactor(H(19)), BazaarClock.CrowdFactor(H(13)));
        [Test] public void Rows_CloseInEvening()
        {
            Assert.IsTrue(BazaarClock.RowsOpen(H(12)));
            Assert.IsFalse(BazaarClock.RowsOpen(H(20)));
            Assert.IsFalse(BazaarClock.RowsOpen(H(5)));
        }
        [Test] public void Minutes_WrapPastMidnight() => Assert.AreEqual(BazaarClock.PartOf(H(8)), BazaarClock.PartOf(H(24 + 8)));
    }
}
