using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using NUnit.Framework;
using Posht.Audio;
using UnityEngine;

namespace Posht.Tests
{
    /// <summary>Звук: библиотека и таблица сходятся, код не просит того, чего нет, голос стоит с нужной стороны, эхо затихает вовремя.</summary>
    public sealed class SoundTests
    {
        const BindingFlags Any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;

        [Test] public void EverySound_HasRowAndFiles()
        {
            var names = Sound.Library.ToList(); Assert.Greater(names.Count, 600, "указатель звуков пуст — запусти SoundScripts/install.py");
            var bad = new List<string>();
            foreach (var n in names) { if (SoundTable.Get(n) == null) bad.Add(n + ": нет строки в SoundTable"); for (int i = 0; i < Sound.Variants(n); i++) if (!Sound.Clip(n, i)) bad.Add($"{n}_{i}: нет файла"); }
            Assert.IsEmpty(bad, string.Join("\n", bad));
        }

        /// <summary>Своя запись с диктофона может быть любой громкости: игра находит самое громкое место и приводит его к общей мере.</summary>
        [Test] public void OwnRecording_LoudestMomentIsMeasured()
        {
            const int rate = 48000; var x = new float[rate * 2]; for (int i = rate; i < x.Length; i++) x[i] = 0.02f * Mathf.Sin(i * 0.05f);
            Assert.AreEqual(-37f, SoundLibrary.Loudest(x, 1, rate), 0.3f); Assert.AreEqual(-90f, SoundLibrary.Loudest(new float[100], 1, rate)); Assert.AreEqual(-37f, SoundLibrary.Loudest(x, 2, rate / 2), 0.3f);
        }

        // вызовы, где строкой стоит имя звука или реплика: опечатка дала бы тишину, а не ошибку
        static readonly Regex Asks = new(@"(?<![\w.])((?:Posht\.Audio\.)?Sound\.(?:Play|From|Ui|Loop|Bed|Score|Clip)|Soundscape\.Later|Later|GameSound\.Sting|Sting|PeopleSound\.(?:Word|Cry|Cue)|Word|Cry|Cue|Hear|Sing|Hiss|Say|Air|DoorSound|(?:\w+\.)?Announce)\(");
        // строки, с которыми только сравнивают: _kind == "truck", s.StartsWith("melon"), "bus" => …, is "bus" or "truck"
        static readonly Regex Compared = new("[=!]= *\"[^\"]*\"|\\b(?:StartsWith|EndsWith|Contains|IndexOf|Find)\\(\"[^\"]*\"|\"[a-z0-9_]*\"(?= *=>)|(?<=\\b(?:is|or|not) )\"[a-z0-9_]*\"");
        static readonly Regex Name = new("\"([a-z][a-z0-9_]*)\"");

        static bool Known(string n) => Sound.Has(n) || n.EndsWith("_") && Sound.Library.Any(x => x.StartsWith(n)) || Sound.Library.Any(x => x.StartsWith("v_" + n + "_"));

        /// <summary>Имена звуков в коде пишутся строками. Проверяем все строки, похожие на имя, внутри скобок вызова — и в выборе по условию, и в сборке по частям.</summary>
        [Test] public void Code_AsksOnlyForSoundsThatExist()
        {
            var bad = new List<string>(); int seen = 0;
            foreach (var f in Directory.GetFiles("Assets/_Project/Scripts", "*.cs", SearchOption.AllDirectories))
            {
                if (f.Contains("/Audio/") || f.Contains("/Editor/") || f.Contains("Trailer")) continue;
                string s = Compared.Replace(File.ReadAllText(f), "");
                foreach (Match m in Asks.Matches(s))
                {
                    int a = m.Index + m.Length, b = a; for (int deep = 1; b < s.Length && deep > 0; b++) deep += s[b] == '(' ? 1 : s[b] == ')' ? -1 : 0;
                    foreach (Match n in Name.Matches(s.Substring(a, b - a))) { seen++; if (!Known(n.Groups[1].Value)) bad.Add($"{Path.GetFileName(f)}: {m.Groups[1].Value}(\"{n.Groups[1].Value}\")"); }
                }
            }
            Assert.IsEmpty(bad, string.Join("\n", bad.Distinct())); Assert.Greater(seen, 200, "вызовы звука не нашлись — изменился вид вызова?");
        }

        /// <summary>Таблица мест: у каждого предмета звуки и выкрики есть в библиотеке.</summary>
        [Test] public void EveryPlace_HasItsSounds()
        {
            var bad = new List<string>(); var rows = Posht.App.PlaceSounds.Parse(); Assert.Greater(rows.Count, 50);
            foreach (var r in rows) { foreach (var n in r.Notes) if (!Sound.Has(n.Cue)) bad.Add($"{r.Name}: {n.Cue}"); foreach (var c in r.Cries) if (!Sound.Library.Any(x => x.StartsWith("v_" + c + "_"))) bad.Add($"{r.Name}: выкрик {c}"); }
            Assert.IsEmpty(bad, string.Join("\n", bad));
        }

        /// <summary>Библиотека без мёртвого груза: каждый звук кто-то просит — целиком, началом имени или таблицей мест.</summary>
        [Test] public void EverySound_IsAskedFor()
        {
            var words = new HashSet<string>(); var starts = new HashSet<string>();
            foreach (var f in Directory.GetFiles("Assets/_Project/Scripts", "*.cs", SearchOption.AllDirectories))
            {
                if (f.Contains("/Audio/") || f.Contains("/Editor/")) continue; string s = File.ReadAllText(f);
                foreach (Match m in Name.Matches(s)) (m.Groups[1].Value.EndsWith("_") ? starts : words).Add(m.Groups[1].Value);
                if (f.EndsWith("PlaceSounds.cs")) foreach (Match m in Regex.Matches(s, "[a-z][a-z0-9_]+")) words.Add(m.Value);
            }
            var idle = Sound.Library.Where(n => !n.StartsWith("babble") && !words.Contains(n) && !starts.Any(n.StartsWith) && !(n.StartsWith("v_") && words.Contains(n.Split('_')[1]))).ToList();
            Assert.IsEmpty(idle, "никто не просит: " + string.Join(", ", idle));
        }

        [Test] public void GroundPlan_MatchesTheDome() => Assert.AreEqual(Posht.EditorTools.Generators.ChorsuGreyboxBuilder.DomeRadius, Posht.Gameplay.World.ChorsuGroundPlan.Dome, 0.001f);

        [Test] public void Loops_KeepExactLength()
        {
            // по этим длинам танцуют люди: лишний отсчёт — и ноги разъедутся с дойрой
            foreach (var (name, sec) in new[] { ("mus_doira", 10.08f), ("mus_rubab", 17.28f), ("mus_wedding", 12.24f) }) { var c = Sound.Clip(name); Assert.AreEqual(Mathf.RoundToInt(sec * c.frequency), c.samples, 2, name); }
        }

        static float[] Run(SoundVoice v, float side, float cut, System.Func<int, float> wave, int blocks = 6)
        {
            v.Mode = SoundVoice.Kind.Point; v.Aim(side, cut, 0f, 48000, true); var m = typeof(SoundVoice).GetMethod("OnAudioFilterRead", Any); var all = new List<float>(); int t = 0;
            for (int b = 0; b < blocks; b++) { var d = new float[1024]; for (int i = 0; i < 512; i++, t++) d[i * 2] = d[i * 2 + 1] = wave(t); m.Invoke(v, new object[] { d, 2 }); all.AddRange(d); }
            return all.ToArray();
        }
        static float Rms(float[] x, int ch) { double s = 0; for (int i = 1024 + ch; i < x.Length; i += 2) s += x[i] * x[i]; return Mathf.Sqrt((float)(s / (x.Length / 2 - 512))); }

        [Test] public void Voice_ComesFromItsSide()
        {
            var go = new GameObject("голос", typeof(AudioSource)); var v = go.AddComponent<SoundVoice>();
            try
            {
                System.Func<int, float> high = t => 0.3f * Mathf.Sin(t * 6.28318f * 5000f / 48000f), low = t => 0.3f * Mathf.Sin(t * 6.28318f * 200f / 48000f), click = t => t == 600 ? 1f : 0f;
                var r = Run(v, 1f, 22000f, high); Assert.Greater(Rms(r, 1), Rms(r, 0) * 3f, "верх: дальнее ухо в тени головы");
                r = Run(v, 1f, 22000f, low); Assert.Less(Rms(r, 1), Rms(r, 0) * 2.2f, "низ огибает голову"); Assert.Greater(Rms(r, 1), Rms(r, 0));
                r = Run(v, -1f, 22000f, click); int l = Peak(r, 0), q = Peak(r, 1); Assert.That(q - l, Is.InRange(20, 36), "звук слева приходит в правое ухо позже (0.4–0.75 мс)");
                r = Run(v, 0f, 22000f, high); Assert.AreEqual(Rms(r, 0), Rms(r, 1), 0.01f, "впереди — поровну");
                Assert.Less(Rms(Run(v, 0f, 900f, high), 0), Rms(r, 0) * 0.1f, "за стеной верха нет");
            }
            finally { Object.DestroyImmediate(go); }
        }
        static int Peak(float[] x, int ch) { int best = 0; float m = 0; for (int i = 0; i < x.Length / 2; i++) if (Mathf.Abs(x[i * 2 + ch]) > m) { m = Mathf.Abs(x[i * 2 + ch]); best = i; } return best; }

        [Test] public unsafe void Reverb_FadesOnTime()
        {
            foreach (var rt in new[] { 0.6f, 3.8f })
            {
                var f = new Fdn(48000, 1f) { Rt = rt, Level = 1f, Dark = 12000f }; const int n = 512; var l = new float[n]; var r = new float[n]; var e = new List<float>(); var rnd = new System.Random(1);
                for (int b = 0; b < 48000 * 5 / n; b++)
                {
                    for (int i = 0; i < n; i++) l[i] = r[i] = b < 40 ? (float)rnd.NextDouble() - 0.5f : 0f; var o = new float[n * 2];
                    fixed (float* a = l, c = r, d = o) f.Process(a, c, d, n); float s = 0f; foreach (var x in o) { Assert.IsFalse(float.IsNaN(x)); s += x * x; } e.Add(10f * Mathf.Log10(s / o.Length + 1e-12f));
                }
                int from = 46, to = from; while (to < e.Count - 1 && e[to] > e[from] - 30f) to++; float t60 = (to - from) * n / 48000f * 2f; Assert.That(t60, Is.InRange(rt * 0.6f, rt * 1.35f), $"хвост {t60:0.00} с вместо {rt}");
            }
        }

        [Test] public void Sound_ComesThroughTheDoor()
        {
            SoundSpace.Doors.Clear(); SoundSpace.Doors.Add(new SoundSpace.Door { A = 0, B = 1, At = new Vector3(10, 1.5f, 0), Loss = 0.7f });
            try
            {
                var p = SoundSpace.Find(Vector3.zero, 0, new Vector3(10, 1.5f, 20), 1); Assert.Less((p.From - new Vector3(10, 1.5f, 0)).magnitude, 0.5f, "звук приходит из проёма"); Assert.Greater(p.Dist, 29f);
                p = SoundSpace.Find(new Vector3(10, 1.5f, -0.5f), 0, new Vector3(10, 1.5f, 6), 1); Assert.Greater(p.Gain, 0.9f, "в самом проёме звук ясный");
            }
            finally { SoundSpace.Doors.Clear(); }
        }
    }
}
