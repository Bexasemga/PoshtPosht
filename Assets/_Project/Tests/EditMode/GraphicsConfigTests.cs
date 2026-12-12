using NUnit.Framework;
using Posht.Graphics;
using UnityEngine;

namespace Posht.Tests
{
    /// <summary>Этап 10: конфиг профилей LOW/MEDIUM/HIGH — есть, растут по качеству, Auto выбирает по памяти.</summary>
    public class GraphicsConfigTests
    {
        [Test]
        public void Config_HasThreeOrderedProfiles()
        {
            var c = GraphicsConfig.Load();
            Assert.NotNull(c, "Resources/PoshtGraphicsConfig");
            GraphicsProfile l = c.low, m = c.medium, h = c.high;
            Assert.IsTrue(l && m && h, "три профиля");
            Assert.IsTrue(l.pipeline && m.pipeline && h.pipeline, "у каждого свой URP-ассет");
            Assert.AreNotSame(l.pipeline, h.pipeline);
            Assert.Less(l.cameraFar, m.cameraFar); Assert.Less(m.cameraFar, h.cameraFar);
            Assert.Less(l.lodBias, m.lodBias); Assert.Less(m.lodBias, h.lodBias);
            Assert.Less(l.npcMaxActive, m.npcMaxActive); Assert.Less(m.npcMaxActive, h.npcMaxActive);
            Assert.LessOrEqual(l.npcMaxActive, l.npcPoolSize);
            Assert.IsFalse(l.bloom, "LOW без bloom");
            Assert.AreEqual(0, l.targetFrameRate, "FPS без ограничения (решение продюсера)");
            Assert.AreEqual(0, m.targetFrameRate); Assert.AreEqual(0, h.targetFrameRate);
            var lp = (UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset)l.pipeline;
            var hp = (UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset)h.pipeline;
            Assert.Less(lp.shadowDistance, hp.shadowDistance, "тени: LOW короче HIGH");
            Assert.LessOrEqual(lp.renderScale, hp.renderScale);
            var u = c.ultra;
            Assert.IsTrue(u && u.pipeline, "ULTRA (ПК)");
            var up = (UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset)u.pipeline;
            Assert.Less(hp.shadowDistance, up.shadowDistance, "тени: HIGH короче ULTRA");
            Assert.Greater(up.shadowCascadeCount, hp.shadowCascadeCount);
            Assert.AreSame(u, c.Get(GraphicsTier.Ultra));
            Assert.AreEqual(3, GraphicsConfig.TierCount(true), "на телефоне ULTRA нет");
            Assert.AreEqual(4, GraphicsConfig.TierCount(false));
        }

        [Test]
        public void Auto_PicksByMemory()
        {
            var c = ScriptableObject.CreateInstance<GraphicsConfig>();
            Assert.AreEqual(GraphicsTier.High, c.AutoTier(false, 2000), "ПК/редактор — HIGH");
            Assert.AreEqual(GraphicsTier.Low, c.AutoTier(true, 3000));
            Assert.AreEqual(GraphicsTier.Medium, c.AutoTier(true, 6000));
            Assert.AreEqual(GraphicsTier.Medium, c.AutoTier(true, 12000), "телефон сам HIGH не выбирает");
            Object.DestroyImmediate(c);
        }
    }
}
