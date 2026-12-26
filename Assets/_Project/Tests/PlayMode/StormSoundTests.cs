using System;
using NUnit.Framework;
using Posht.App;

namespace Posht.Tests
{
    public class StormSoundTests
    {
        static float Rms(float[] d, int from, int count) { double s = 0; for (int i = from; i < from + count; i++) s += d[i] * d[i]; return (float)Math.Sqrt(s / count); }
        /// <summary>Доля высоких частот: разность соседних отсчётов против самого сигнала.</summary>
        static float Bright(float[] d, int count) { double a = 0, b = 0; for (int i = 2; i < count; i += 2) { a += (d[i] - d[i - 2]) * (d[i] - d[i - 2]); b += d[i] * d[i]; } return (float)Math.Sqrt(a / b); }

        [Test]
        public void Loops_HaveNoSeam_AndNoClipping()
        {
            foreach (var d in new[] { StormSynth.Rain(), StormSynth.Roof(), StormSynth.Dome(), StormSynth.Wind() })
            {
                float peak = 0f, jump = 0f;
                for (int i = 0; i < d.Length; i++) { Assert.IsFalse(float.IsNaN(d[i])); peak = Math.Max(peak, Math.Abs(d[i])); if (i > 1) jump = Math.Max(jump, Math.Abs(d[i] - d[i - 2])); }
                Assert.Less(peak, 0.95f); Assert.Greater(Rms(d, 0, d.Length), 0.08f);
                Assert.LessOrEqual(Math.Abs(d[0] - d[d.Length - 2]), jump, "щелчок на шве петли");
            }
        }

        [Test]
        public void Thunder_NearCracks_FarRumbles()
        {
            float[] near = StormSynth.Thunder(350f, 505), far = StormSynth.Thunder(2600f, 513); int s = StormSynth.Rate * 2;
            Assert.Greater(Bright(near, s), 2f * Bright(far, s), "близкий гром звонче дальнего");
            Assert.GreaterOrEqual(StormSynth.Loudest(near, 0.5f), StormSynth.Loudest(far, 0.5f), "близкий не тише дальнего");
            Assert.Greater(Rms(near, 0, s), 2f * Rms(near, 5 * s, s), "близкий бьёт сразу и затихает");
            Assert.Less(Rms(far, far.Length - s / 4, s / 4), 0.01f, "раскат кончается тишиной");
        }
    }
}
