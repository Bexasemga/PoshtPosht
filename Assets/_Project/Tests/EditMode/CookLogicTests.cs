using NUnit.Framework;
using Posht.Gameplay.Economy;

namespace Posht.Tests.EditMode
{
    /// <summary>Правила мини-игр у огня и расписание смены базара.</summary>
    public sealed class CookLogicTests
    {
        [Test]
        public void Quality_IsBestInsideTheWindow_AndZeroWhenRawOrBurnt()
        {
            Assert.AreEqual(0f, CookLogic.Quality(0.2f));
            Assert.AreEqual(1f, CookLogic.Quality(1f));
            Assert.AreEqual(1f, CookLogic.Quality(CookLogic.High));
            Assert.AreEqual(0f, CookLogic.Quality(1.9f));
            Assert.Greater(CookLogic.Quality(0.85f), CookLogic.Quality(0.6f));
            Assert.Greater(CookLogic.Quality(1.25f), CookLogic.Quality(1.5f));
        }

        [Test]
        public void Kebab_OneRawSide_SpoilsTheSkewer()
        {
            Assert.AreEqual(1f, CookLogic.Quality(1f, 1f), 1e-4f);
            Assert.Less(CookLogic.Quality(1f, 0.3f), 0.3f);
        }

        [Test]
        public void Stars_GrowWithQuality()
        {
            Assert.AreEqual(0, CookLogic.Stars(0.1f)); Assert.AreEqual(1, CookLogic.Stars(0.4f));
            Assert.AreEqual(2, CookLogic.Stars(0.7f)); Assert.AreEqual(3, CookLogic.Stars(0.95f));
        }

        [Test]
        public void Plov_WrongProduct_GivesNothing()
        {
            Assert.AreEqual(1f, CookLogic.PlovStep(0, 0, 0f)); Assert.AreEqual(0f, CookLogic.PlovStep(2, 3, 1f)); Assert.AreEqual(1f, CookLogic.PlovStep(2, 2, 1f));
            Assert.AreEqual(CookLogic.Plov.Length, CookLogic.PlovTime.Length);
        }

        [Test]
        public void Covers_OpenInTheMorning_CloseInTheEvening()
        {
            Assert.AreEqual(1f, BazaarClock.Covered(3 * 60)); Assert.AreEqual(0f, BazaarClock.Covered(12 * 60)); Assert.AreEqual(1f, BazaarClock.Covered(21 * 60));
            Assert.That(BazaarClock.Covered(BazaarClock.OpenAt), Is.InRange(0.2f, 0.73f));    // продавцы с поручениями уже открыты
            float last = 1f; for (int m = 5 * 60 + 30; m < 8 * 60; m += 5) { float c = BazaarClock.Covered(m); Assert.LessOrEqual(c, last); last = c; }
        }
    }
}
