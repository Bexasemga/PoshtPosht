using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
using Posht.Core;

namespace Posht.Tests.EditMode
{
    /// <summary>Кто запустил игру, человек или прогон: от этого зависит, чьё сохранение откроется.</summary>
    public class LaunchTests
    {
        /// <summary>Ключи, которые прогоном не делают: с ними играет и человек, либо они только уточняют прогон.</summary>
        static readonly string[] NotRuns = { "-mute", "-touchui", "-tutorial", "-season", "-seasons", "-cost", "-devbuild", "-nighttag", "-nightminutes" };

        static IEnumerable<string> RunKeys => Launch.Runs.Concat(Launch.MenuRuns);

        [TestCaseSource(nameof(RunKeys))]
        public void RunKey_IsRun(string key) => Assert.IsTrue(Launch.IsRun(new[] { "POSHT-POSHT", " " + key.ToUpperInvariant(), "папка" }, false));

        [Test]
        public void WithoutWindow_IsRun() => Assert.IsTrue(Launch.IsRun(new[] { "Unity", "-projectPath", "." }, true));

        [Test]
        public void EditorMethodOfProject_IsRun() =>
            Assert.IsTrue(Launch.IsRun(new[] { "Unity", "-projectPath", ".", "-executeMethod", "Posht.EditorTools.Tools.PlayShots.Run", "-hallshotz" }, false), "ключ с опечаткой не должен открыть сохранение игрока");

        [TestCase("POSHT-POSHT")]
        [TestCase("POSHT-POSHT -touchui -tutorial -mute -season winter")]
        [TestCase("Unity -projectPath /p -useHub -hubIPC -cloudEnvironment production")]
        [TestCase("Unity -projectPath /p -executeMethod JetBrains.Rider.Unity.Editor.StartUpMethodExecutor.EnterPlayMode")]
        public void Person_IsNotRun(string line) => Assert.IsFalse(Launch.IsRun(line.Split(' '), false), "игрок остался бы без своего сохранения");

        [Test]
        public void EveryLaunchKey_IsListed()
        {
            var known = new HashSet<string>(RunKeys.Concat(NotRuns));
            var lost = Directory.GetFiles("Assets/_Project/Scripts", "*.cs", SearchOption.AllDirectories).Where(f => !f.EndsWith("Launch.cs"))
                .SelectMany(f => Regex.Matches(File.ReadAllText(f), "\"(-[A-Za-z][A-Za-z0-9]+)\"").Cast<Match>().Select(m => m.Groups[1].Value.ToLowerInvariant()))
                .Distinct().Where(k => !known.Contains(k)).ToArray();
            Assert.IsEmpty(lost, "новый ключ запуска: прогон впиши в Launch, иначе он сыграет в сохранение игрока; не прогон — в NotRuns здесь");
        }
    }
}
