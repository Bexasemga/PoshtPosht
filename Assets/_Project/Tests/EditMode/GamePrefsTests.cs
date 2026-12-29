using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using NUnit.Framework;
using Posht.Core;
using Posht.UI;
using UnityEngine;

namespace Posht.Tests.EditMode
{
    /// <summary>Отдельная память прогонов: сначала пустая, своё помнит, до сохранения игрока не доходит; мимо неё не пишет никто.</summary>
    public class GamePrefsTests
    {
        const string Key = "test.gameprefs";

        [SetUp, TearDown]
        public void Fresh() { GamePrefs.UseSeparate(); Loc.Current = Loc.Language.Ru; }

        [Test]
        public void Separate_StartsEmpty_AndRemembers()
        {
            Assert.IsTrue(GamePrefs.Separate);
            Assert.IsFalse(GamePrefs.HasKey(Key));
            Assert.AreEqual((7, 0.7f, "нет"), (GamePrefs.GetInt(Key, 7), GamePrefs.GetFloat(Key, 0.7f), GamePrefs.GetString(Key, "нет")), "пустая память отвечает запасным значением");
            GamePrefs.SetInt(Key + ".i", 3); GamePrefs.SetFloat(Key + ".f", 0.5f); GamePrefs.SetString(Key + ".s", "да");
            Assert.AreEqual((3, 0.5f, "да"), (GamePrefs.GetInt(Key + ".i"), GamePrefs.GetFloat(Key + ".f"), GamePrefs.GetString(Key + ".s")));
            GamePrefs.DeleteKey(Key + ".i");
            Assert.IsFalse(GamePrefs.HasKey(Key + ".i"));
            GamePrefs.UseSeparate();
            Assert.IsFalse(GamePrefs.HasKey(Key + ".f"), "новая отдельная память прежней не помнит");
        }

        [Test]
        public void Separate_NeverReachesPlayersSave()
        {
            GamePrefs.SetInt(Key, 1); GamePrefs.Save();
            bool leaked = PlayerPrefs.HasKey(Key);
            if (leaked) PlayerPrefs.DeleteKey(Key);
            Assert.IsFalse(leaked);
        }

        /// <summary>Домен при входе в игру не перезагружается: не вернись память сама, после тестов в окне редактора игрок играл бы мимо своего сохранения.</summary>
        [Test]
        public void NextPlay_ReturnsToWhoLaunched()
        {
            GamePrefs.SetInt(Key, 1);
            EnterPlay(typeof(GamePrefs));
            bool kept = GamePrefs.HasKey(Key);
            if (PlayerPrefs.HasKey(Key)) PlayerPrefs.DeleteKey(Key);
            Assert.IsFalse(kept, "память прошлого запуска осталась");
            Assert.AreEqual(!Launch.ByHuman, GamePrefs.Separate);
        }

        /// <summary>Язык запомнен ещё и в статике: после тестов на английском игрок должен увидеть свой.</summary>
        [Test]
        public void NextPlay_ReadsLanguageAgain()
        {
            Loc.Current = Loc.Language.En;
            GamePrefs.UseSeparate();
            EnterPlay(typeof(Loc));
            Assert.AreEqual(Loc.Language.Ru, Loc.Current);
        }

        [Test]
        public void NobodyWritesPastGamePrefs()
        {
            var direct = Directory.GetFiles("Assets/_Project/Scripts", "*.cs", SearchOption.AllDirectories).Where(f => !f.EndsWith("GamePrefs.cs"))
                .Where(f => Regex.IsMatch(File.ReadAllText(f), @"\bPlayerPrefs\.\w+\s*\(")).Select(Path.GetFileName).ToArray();
            Assert.IsEmpty(direct, "зови GamePrefs: PlayerPrefs — сохранение игрока, прогон его испортит");
        }

        /// <summary>Что Unity зовёт первым, входя в игру.</summary>
        static void EnterPlay(Type type)
        {
            foreach (var m in type.GetMethods(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic))
                if (m.GetCustomAttribute<RuntimeInitializeOnLoadMethodAttribute>() is { loadType: RuntimeInitializeLoadType.SubsystemRegistration }) m.Invoke(null, null);
        }
    }
}
