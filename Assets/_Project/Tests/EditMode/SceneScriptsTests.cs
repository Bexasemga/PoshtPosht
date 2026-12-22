using System.IO;
using System.Linq;
using NUnit.Framework;

namespace Posht.Tests
{
    /// <summary>
    /// Компонент, который генератор кладёт в сцену, обязан лежать в файле со своим именем. Иначе Unity вшивает в сцену временный
    /// MonoScript (тип 115): в редакторе всё работает, а собранная игра падает при загрузке («level1 is corrupted»). Так было 22.12.2026
    /// с Watcher и BallGame.
    /// </summary>
    public sealed class SceneScriptsTests
    {
        [Test]
        public void ScenesAndPrefabs_HaveNoEmbeddedScripts()
        {
            var files = Directory.GetFiles("Assets/_Project", "*.*", SearchOption.AllDirectories).Where(f => f.EndsWith(".unity") || f.EndsWith(".prefab")).ToArray();
            Assert.That(files, Is.Not.Empty);
            foreach (var f in files)
            {
                string cls = null;
                bool script = false;
                foreach (var line in File.ReadLines(f))
                {
                    if (line.StartsWith("--- !u!")) script = line.StartsWith("--- !u!115 ");
                    else if (script && line.StartsWith("  m_ClassName:")) { cls = line.Substring(14).Trim(); break; }
                }
                Assert.That(cls, Is.Null, $"{f}: класс {cls} лежит не в своём файле — вынеси его в {cls}.cs и пересоздай сцену");
            }
        }
    }
}
