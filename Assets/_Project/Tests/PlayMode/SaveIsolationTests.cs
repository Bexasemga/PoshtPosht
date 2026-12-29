using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
using Posht.App;
using Posht.Audio;
using Posht.Core;
using Posht.Gameplay.Economy;
using Posht.Graphics;
using Posht.UI;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Posht.Tests
{
    /// <summary>
    /// Прогон не человеком (тесты — тоже он) живёт в отдельной памяти: сохранение игрока на диске — posht.*, машины, камера, обучение — остаётся как было,
    /// а игра начинается с чистого листа.
    /// </summary>
    public class SaveIsolationTests
    {
        [UnityTearDown]
        public IEnumerator Unload()
        {
            Loc.Current = Loc.Language.Ru;
            GraphicsProfileService.Restore();
            if (Posht.Core.Boot.GameBootstrap.Current != null) Object.Destroy(Posht.Core.Boot.GameBootstrap.Current.gameObject);
            var chorsu = SceneManager.GetSceneByName(SceneNames.Chorsu);
            if (chorsu.isLoaded)
            {
                SceneManager.SetActiveScene(SceneManager.CreateScene("TestEmpty_Save"));
                yield return SceneManager.UnloadSceneAsync(chorsu);
            }
            yield return Resources.UnloadUnusedAssets();
            GamePrefs.UseSeparate();      // громкость и качество отсюда не должны достаться соседним тестам
        }

        [UnityTest]
        public IEnumerator AutoRun_LeavesPlayersSaveAsItWas()
        {
            if (Application.platform != RuntimePlatform.OSXEditor) Assert.Ignore("сохранение на диске читаем утилитой defaults, она есть только на Mac");
            Assert.IsTrue(GamePrefs.Separate, "память прогона не отдельная: дальше тест сам испортил бы сохранение игрока");
            var before = SaveOnDisk();
            yield return SceneManager.LoadSceneAsync(SceneNames.Chorsu, LoadSceneMode.Single);
            yield return new WaitForSeconds(1f);
            var g = Object.FindAnyObjectByType<ChorsuSceneInstaller>();
            // то же, что делают пробы и съёмки: деньги, лавка, цель, находка, новый день, язык, громкость, качество
            g.Orders.Progress.AddMoney(2_000_000);
            g.Stall.Biz.Upgrade(g.Orders.Progress);
            g.Career.Path.SkipToPlace();
            g.Places.TakeFind(0);
            g.Atmosphere.Seasons.NextDay(true);
            Loc.Current = Loc.Language.En;
            Sound.SetVolume(Bus.Music, 0.3f);
            g.SetGraphics(GraphicsTier.Medium);
            yield return null;
            yield return Unload();      // уходя, пишут машины: пробег и бензин

            var after = SaveOnDisk();
            var changed = before.Keys.Union(after.Keys).OrderBy(k => k).Where(k => before.GetValueOrDefault(k) != after.GetValueOrDefault(k))
                .Select(k => $"{k}: {before.GetValueOrDefault(k) ?? "нет"} → {after.GetValueOrDefault(k) ?? "нет"}").ToArray();
            Assert.IsEmpty(changed, "прогон изменил сохранение игрока:\n" + string.Join("\n", changed));
        }

        [UnityTest]
        public IEnumerator AutoRun_StartsFromScratch()
        {
            GamePrefs.UseSeparate();
            yield return SceneManager.LoadSceneAsync(SceneNames.Chorsu, LoadSceneMode.Single);
            yield return new WaitForSeconds(1f);
            var g = Object.FindAnyObjectByType<ChorsuSceneInstaller>(); var p = g.Orders.Progress;
            Assert.AreEqual((PlayerProgress.StartMoney, 0, 0), (p.Money, p.Xp, p.Completed), "кошелёк, опыт, заказы");
            Assert.AreEqual((0, 0, 0), (g.Stall.Biz.Level, g.Career.Path.Index, g.Places.Found), "лавка, большая цель, находки");
            Assert.IsNull(g.Hud.GetComponent<FirstMinuteTutorial>(), "память пуста, но обучение — для игрока: в снимках и пробах оно мешает");
        }

        /// <summary>Сохранение игрока, как оно лежит на диске: ключ → значение, без служебных ключей самой Unity.</summary>
        static Dictionary<string, string> SaveOnDisk()
        {
            PlayerPrefs.Save();
            var ask = new ProcessStartInfo("/usr/bin/defaults", $"export \"unity.{Application.companyName}.{Application.productName}\" -") { RedirectStandardOutput = true, UseShellExecute = false };
            using var p = Process.Start(ask);
            string xml = p.StandardOutput.ReadToEnd(); p.WaitForExit();
            Assert.AreEqual(0, p.ExitCode, "defaults не прочитал сохранение");
            return Regex.Matches(xml, @"<key>(.*?)</key>\s*(.*?)(?=\s*(?:<key>|</dict>))", RegexOptions.Singleline).Cast<Match>()
                .Where(m => !Regex.IsMatch(m.Groups[1].Value, "^(unity|Screenmanager|PT_)", RegexOptions.IgnoreCase))
                .ToDictionary(m => m.Groups[1].Value, m => m.Groups[2].Value);
        }
    }
}
