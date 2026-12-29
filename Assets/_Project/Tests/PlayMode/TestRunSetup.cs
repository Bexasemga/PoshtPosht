using NUnit.Framework;
using Posht.Core;
using Posht.Graphics;

namespace Posht.Tests
{
    /// <summary>
    /// Тесты из окна Test Runner запускает человек, но память у них отдельная, как у любого прогона: сцены стартуют на профиле конфига
    /// (Auto → HIGH в редакторе), а не на качестве, которое игрок выбрал по F6. Без окна память выбирает сам запуск — тесты проверяют и это.
    /// После прогона возвращаются настройки качества проекта; память игроку вернёт следующий вход в игру (GamePrefs).
    /// </summary>
    [SetUpFixture]
    public class TestRunSetup
    {
        [OneTimeSetUp]
        public void Before() { if (Launch.ByHuman) GamePrefs.UseSeparate(); }

        [OneTimeTearDown]
        public void After() => GraphicsProfileService.Restore();
    }
}
