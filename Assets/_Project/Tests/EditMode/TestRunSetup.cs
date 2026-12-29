using NUnit.Framework;
using Posht.Core;

namespace Posht.Tests
{
    /// <summary>Тесты из окна Test Runner запускает человек, но сохранение у них отдельное, как у любого прогона.</summary>
    [SetUpFixture]
    public class TestRunSetup
    {
        [OneTimeSetUp]
        public void Before() => GamePrefs.UseSeparate();
    }
}
