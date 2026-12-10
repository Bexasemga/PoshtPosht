using NUnit.Framework;
using Posht.Riding;
using UnityEngine;

namespace Posht.Tests
{
    /// <summary>Характер ишака (Фаза 4): аллюры, такт, морковки, обида, доверие.</summary>
    public class DonkeyBrainTests
    {
        DonkeyFeel _f;

        [SetUp] public void SetUp() => _f = ScriptableObject.CreateInstance<DonkeyFeel>();
        [TearDown] public void TearDown() => Object.DestroyImmediate(_f);

        static void Run(DonkeyBrain b, float stick, float seconds)
        {
            for (float t = 0; t < seconds; t += 1f / 60f) b.Tick(1f / 60f, stick);
        }

        [Test] public void Stick_SelectsGait()
        {
            var b = new DonkeyBrain(_f);
            Run(b, 0f, 0.1f); Assert.AreEqual(Gait.Stand, b.Gait);
            Run(b, 0.3f, 0.1f); Assert.AreEqual(Gait.Walk, b.Gait);
            Run(b, 0.7f, 0.1f); Assert.AreEqual(Gait.Trot, b.Gait);
        }

        [Test] public void Gallop_OnlyAfterHoldingFullStick()
        {
            var b = new DonkeyBrain(_f);
            Run(b, 1f, _f.gallopDelay * 0.5f);
            Assert.AreEqual(Gait.Trot, b.Gait, "полный стик сначала — рысь");
            Run(b, 1f, _f.gallopDelay);
            Assert.AreEqual(Gait.Gallop, b.Gait);
            Assert.AreEqual(_f.gallopSpeed, b.TargetSpeed, 0.01f);
        }

        [Test] public void Judge_Windows()
        {
            Assert.AreEqual(DashGrade.Perfect, DonkeyBrain.Judge(40f, 60f, 150f));
            Assert.AreEqual(DashGrade.Good, DonkeyBrain.Judge(-120f, 60f, 150f));
            Assert.AreEqual(DashGrade.Weak, DonkeyBrain.Judge(200f, 60f, 150f));
            Assert.AreEqual(DashGrade.Good, DonkeyBrain.Judge(float.NaN, 60f, 150f), "стоя такта нет — без наказания");
        }

        [Test] public void PerfectDash_IsFasterAndLonger()
        {
            var b = new DonkeyBrain(_f);
            Assert.AreEqual(DashGrade.Perfect, b.TryDash(0f, 10f));
            Assert.AreEqual(Gait.Dash, b.Gait);
            Assert.AreEqual(_f.perfectSpeed, b.TargetSpeed, 0.01f);
            Assert.Greater(_f.perfectSpeed, _f.dashSpeed);
            Run(b, 1f, _f.perfectTime * 1.3f + 0.1f);
            Assert.AreNotEqual(Gait.Dash, b.Gait, "рывок кончается");
        }

        [Test] public void Dash_SpendsCarrot_AndCarrotsRegenerateOnWalk()
        {
            var b = new DonkeyBrain(_f);
            int start = Mathf.FloorToInt(b.Carrots);
            b.TryDash(0f, 10f);
            Assert.AreEqual(start - 1, Mathf.FloorToInt(b.Carrots));
            Run(b, 1f, _f.perfectTime * 2f);
            Run(b, 0.3f, _f.carrotRegenWalk + 0.2f);
            Assert.AreEqual(start, Mathf.FloorToInt(b.Carrots), "на шаге морковка восстанавливается");
        }

        [Test] public void NoRegen_OnGallop()
        {
            var b = new DonkeyBrain(_f);
            b.TryDash(0f, 10f);
            Run(b, 1f, _f.perfectTime * 1.5f + _f.gallopDelay + 0.2f); // рывок кончился, держим полный стик → галоп
            Assert.AreEqual(Gait.Gallop, b.Gait);
            float c = b.Carrots;
            Run(b, 1f, 5f);
            Assert.AreEqual(c, b.Carrots, 0.001f);
        }

        [Test] public void Spam_MakesHimSulk()
        {
            var b = new DonkeyBrain(_f);
            DashGrade last = DashGrade.None;
            for (int i = 0; i < _f.spamPresses; i++) last = b.TryDash(i * 0.1f, 10f);
            Assert.AreEqual(DashGrade.Refused, last);
            Assert.IsTrue(b.Sulking);
            Run(b, 1f, 0.2f);
            Assert.AreEqual(Gait.Sulk, b.Gait);
            Assert.AreEqual(0f, b.TargetSpeed);
            Run(b, 1f, _f.sulkTime + 0.2f);
            Assert.IsFalse(b.Sulking, "обида проходит");
        }

        [Test] public void NoCarrots_Sulk_ButTenseOnlySad()
        {
            var b = new DonkeyBrain(_f);
            for (int i = 0; i < _f.carrots; i++) { b.TryDash(i * 5f, 10f); Run(b, 1f, 3f); }
            Assert.Less(b.Carrots, 1f);
            b.Tense = true;
            Assert.AreEqual(DashGrade.Refused, b.TryDash(100f, 10f));
            Assert.IsTrue(b.LastRefusalSad);
            Assert.IsFalse(b.Sulking, "в напряжённый момент не упрямится");
            b.Tense = false;
            b.TryDash(200f, 10f);
            Assert.IsTrue(b.Sulking);
        }

        [Test] public void Treat_EndsSulk_AddsTrust_AndFullTrustGivesExtraCarrot()
        {
            var b = new DonkeyBrain(_f);
            for (int i = 0; i < _f.spamPresses; i++) b.TryDash(i * 0.1f, 10f);
            float trust = b.Trust;
            b.Treat();
            Assert.IsFalse(b.Sulking);
            Assert.Greater(b.Trust, trust);
            int max = b.MaxCarrots;
            b.AddTrust(200f);
            Assert.AreEqual(max + 1, b.MaxCarrots);
        }

        [Test] public void Trust_LengthensGoodDash()
        {
            var low = new DonkeyBrain(_f);
            var high = new DonkeyBrain(_f);
            high.AddTrust(100f);
            low.TryDash(0f, 120f); high.TryDash(0f, 120f);
            float tl = 0, th = 0;
            while (low.Gait == Gait.Dash && tl < 10) { low.Tick(0.01f, 1f); tl += 0.01f; }
            while (high.Gait == Gait.Dash && th < 10) { high.Tick(0.01f, 1f); th += 0.01f; }
            Assert.Greater(th, tl + 0.1f);
        }
    }
}
