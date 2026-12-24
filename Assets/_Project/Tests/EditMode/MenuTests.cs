using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
using Posht.Graphics;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace Posht.Tests
{
    /// <summary>Главное меню: каждая русская подпись переведена; поправки графики не портят ассеты профилей; погода возвращается как была.</summary>
    public class MenuTests
    {
        readonly Dictionary<GraphicsTweak, float> _was = new();

        [SetUp]
        public void Before()
        {
            GraphicsTweaks.Enabled = true;
            _was.Clear();
            foreach (GraphicsTweak t in System.Enum.GetValues(typeof(GraphicsTweak))) if (GraphicsTweaks.Has(t)) _was[t] = GraphicsTweaks.Value(t, 0f);
            GraphicsTweaks.Clear();
        }

        [TearDown]
        public void After()
        {
            GraphicsTweaks.Clear();
            foreach (var kv in _was) GraphicsTweaks.Set(kv.Key, kv.Value);
        }

        [Test]
        public void EveryMenuString_IsTranslated()
        {
            var table = File.ReadAllLines("Assets/_Project/Resources/Loc/strings.txt").Where(l => l.Count(c => c == '|') == 2 && l[0] != '#').Select(l => l.Split('|')[0].Trim()).ToHashSet();
            var missing = new List<string>();
            foreach (var file in new[] { "GameMenu.View.cs", "GameMenu.Pages.cs" })
                foreach (var line in File.ReadAllLines("Assets/_Project/Scripts/App/" + file))
                {
                    int c = line.IndexOf("//", System.StringComparison.Ordinal);
                    foreach (Match m in Regex.Matches(c >= 0 ? line.Substring(0, c) : line, "\\$?\"([^\"]*[А-Яа-яЁё][^\"]*)\""))
                    {
                        var s = m.Groups[1].Value;
                        if (m.Value[0] == '$') s = Regex.Replace(s, "\\{[^}]*\\}", "{#0}");
                        if (!table.Contains(s)) missing.Add(s);
                    }
                }
            Assert.IsEmpty(missing, "нет в strings.txt: " + string.Join(" · ", missing));
        }

        [Test]
        public void Tweaks_WorkOnCopy_AndPresetReturnsOriginal()
        {
            var p = GraphicsConfig.Load().Get(GraphicsTier.High);
            var src = (UniversalRenderPipelineAsset)p.pipeline;
            float scale = src.renderScale; int msaa = src.msaaSampleCount, res = src.mainLightShadowmapResolution;
            Assert.AreSame(src, GraphicsTweaks.Pipeline(p), "без поправок — сам ассет профиля");
            GraphicsTweaks.Set(GraphicsTweak.RenderScale, 0.7f);
            GraphicsTweaks.Set(GraphicsTweak.ShadowRes, 1024);
            GraphicsTweaks.Set(GraphicsTweak.Msaa, 2);
            var copy = (UniversalRenderPipelineAsset)GraphicsTweaks.Pipeline(p);
            try
            {
                Assert.AreNotSame(src, copy);
                Assert.AreEqual(0.7f, copy.renderScale, 1e-4);
                Assert.AreEqual(1024, copy.mainLightShadowmapResolution);
                Assert.AreEqual(2, copy.msaaSampleCount);
                Assert.AreEqual(src.shadowDistance, copy.shadowDistance, "нетронутый пункт — как в профиле");
                Assert.AreEqual((scale, msaa, res), (src.renderScale, src.msaaSampleCount, src.mainLightShadowmapResolution), "ассет профиля не изменился");
                GraphicsTweaks.Clear();
                Assert.AreSame(src, GraphicsTweaks.Pipeline(p), "выбрали готовое качество — снова ассет");
            }
            finally { Object.DestroyImmediate(copy); }
        }

        [Test]
        public void Tweaks_IgnoredInAutoRuns()
        {
            GraphicsTweaks.Set(GraphicsTweak.Lod, 3f);
            GraphicsTweaks.Enabled = false;
            Assert.AreEqual(1.5f, GraphicsTweaks.Value(GraphicsTweak.Lod, 1.5f));
            Assert.IsFalse(GraphicsTweaks.Any);
            GraphicsTweaks.Enabled = true;
            Assert.IsTrue(GraphicsTweaks.Any);
        }

        [Test]
        public void Weather_StateRoundTrips()
        {
            var w = new Weather();
            w.Forced = true;
            for (int i = 0; i < 100; i++) w.Tick(600f, 0.1f);
            var was = w.State;
            w.Snap(false);
            Assert.AreEqual(0f, w.Rain);
            w.State = was;
            Assert.AreEqual(was, w.State);
            Assert.Greater(w.Overcast, 0.5f);
        }

        /// <summary>В переводе место подстановки — «{0}»; «{#0}» понимает только русский образец, иначе игрок видит скобки.</summary>
        [Test]
        public void Translations_UsePlainPlaceholders()
        {
            var bad = File.ReadAllLines("Assets/_Project/Resources/Loc/strings.txt").Where(l => l.Length > 0 && l[0] != '#' && l.Contains('|') && l.Substring(l.IndexOf('|')).Contains("{#")).ToArray();
            Assert.IsEmpty(bad, string.Join("\n", bad));
        }
    }
}
