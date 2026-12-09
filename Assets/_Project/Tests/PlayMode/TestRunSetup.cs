using NUnit.Framework;
using Posht.Graphics;
using UnityEngine;

namespace Posht.Tests
{
    /// <summary>
    /// На время PlayMode-тестов убирает сохранённый игроком графический профиль (F6 пишет его в PlayerPrefs,
    /// а редактор и тесты делят одни PlayerPrefs) — сцены стартуют на профиле конфига (Auto → HIGH в редакторе).
    /// После прогона выбор игрока возвращается, настройки качества проекта — тоже.
    /// </summary>
    [SetUpFixture]
    public class TestRunSetup
    {
        int? _savedTier;

        [OneTimeSetUp]
        public void Before()
        {
            if (PlayerPrefs.HasKey(GraphicsProfileService.PrefsKey))
            {
                _savedTier = PlayerPrefs.GetInt(GraphicsProfileService.PrefsKey);
                PlayerPrefs.DeleteKey(GraphicsProfileService.PrefsKey);
            }
        }

        [OneTimeTearDown]
        public void After()
        {
            GraphicsProfileService.Restore();
            if (_savedTier.HasValue) PlayerPrefs.SetInt(GraphicsProfileService.PrefsKey, _savedTier.Value);
        }
    }
}
