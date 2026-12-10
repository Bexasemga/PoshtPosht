using System.Linq;
using NUnit.Framework;
using Posht.EditorTools.Generators;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Posht.Tests
{
    /// <summary>Этап 9: ассеты освещения — SSAO в обоих рендерерах, мягкие тени, профиль постобработки, утреннее небо.</summary>
    public class LightingSetupTests
    {
        [TestCase("Assets/Settings/PC_Renderer.asset")]
        [TestCase("Assets/Settings/Mobile_Renderer.asset")]
        public void Renderer_HasActiveSsao(string path)
        {
            var data = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(path);
            Assert.NotNull(data, path);
            var ssao = data.rendererFeatures.FirstOrDefault(f => f is ScreenSpaceAmbientOcclusion);
            Assert.NotNull(ssao, $"{path}: есть SSAO (Ambient Occlusion по брифу 2.3)");
            Assert.IsTrue(ssao.isActive, "SSAO включён");
        }

        [TestCase("Assets/Settings/PC_RPAsset.asset")]
        [TestCase("Assets/Settings/Mobile_RPAsset.asset")]
        public void Pipeline_SoftShadows(string path)
        {
            var asset = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(path);
            Assert.NotNull(asset, path);
            Assert.GreaterOrEqual(asset.shadowDistance, 50f, "тени видны на дистанции игрового кадра");
            Assert.GreaterOrEqual(asset.shadowCascadeCount, 2, "каскады теней");
            Assert.IsTrue(asset.supportsSoftShadows, "мягкие тени");
            Assert.IsTrue(asset.supportsHDR, "HDR для тонмаппинга и bloom");
        }

        [Test]
        public void PostProfile_IsGentle()
        {
            var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(ChorsuLightingSetup.ProfilePath);
            Assert.NotNull(profile, "профиль постобработки");
            Assert.IsTrue(profile.TryGet<Tonemapping>(out var tone) && tone.mode.value == TonemappingMode.Neutral, "Neutral-тонмаппинг");
            Assert.IsTrue(profile.TryGet<Bloom>(out var bloom) && bloom.intensity.value <= 0.5f, "лёгкий bloom");
            Assert.IsFalse(profile.Has<DepthOfField>(), "без DOF (дорого на мобильных)");
            Assert.IsFalse(profile.Has<MotionBlur>(), "без motion blur");
            var sky = AssetDatabase.LoadAssetAtPath<Material>(ChorsuLightingSetup.SkyPath);
            Assert.NotNull(sky, "материал неба");
            Assert.AreEqual("Skybox/Procedural", sky.shader.name);
        }

        [Test]
        public void Reflections_NotBlownOut()
        {
            // запекание без видеокарты (-nographics) давало кубмапу из 65504 — вся сцена в билде была белой
            Assert.IsTrue(ChorsuLightingSetup.IsSaneReflection(ChorsuLightingSetup.ReflectionPath),
                "RP_Market.exr пересвечен — запечь заново: Tools/Posht/Bake Reflections (с графикой)");
        }
    }
}
