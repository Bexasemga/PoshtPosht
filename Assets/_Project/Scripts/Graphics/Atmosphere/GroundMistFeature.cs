using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace Posht.Graphics
{
    /// <summary>
    /// Утренний туман и пыль на ветру одним экранным проходом (Hidden/Posht/GroundMist). Чистый воздух — проход не ставится и ничего не стоит.
    /// Числа ведёт <see cref="WindField"/> по <see cref="Weather"/>.
    /// </summary>
    public sealed class GroundMistFeature : ScriptableRendererFeature
    {
        public Shader shader;
        public static bool RuntimeEnabled;

        Material _mat;
        Pass _pass;

        public override void Create() => _pass = new Pass { renderPassEvent = RenderPassEvent.AfterRenderingTransparents };

        public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
        {
            if (!RuntimeEnabled || !shader) return;
            var cam = renderingData.cameraData.camera;
            if (cam.cameraType != CameraType.Game || cam.orthographic) return;
            if (!_mat) _mat = CoreUtils.CreateEngineMaterial(shader);
            _pass.Setup(_mat);
            renderer.EnqueuePass(_pass);
        }

        protected override void Dispose(bool disposing) => CoreUtils.Destroy(_mat);

        sealed class Pass : ScriptableRenderPass
        {
            Material _mat;
            class Data { public Material mat; }

            public void Setup(Material m) { _mat = m; ConfigureInput(ScriptableRenderPassInput.Depth); }

            public override void RecordRenderGraph(RenderGraph graph, ContextContainer frameData)
            {
                var res = frameData.Get<UniversalResourceData>();
                using var builder = graph.AddRasterRenderPass<Data>("Posht Ground Mist", out var d);
                d.mat = _mat;
                if (res.cameraDepthTexture.IsValid()) builder.UseTexture(res.cameraDepthTexture);
                if (res.mainShadowsTexture.IsValid()) builder.UseTexture(res.mainShadowsTexture);
                builder.UseAllGlobalTextures(true);
                builder.SetRenderAttachment(res.activeColorTexture, 0, AccessFlags.ReadWrite);
                builder.SetRenderFunc((Data p, RasterGraphContext ctx) => Blitter.BlitTexture(ctx.cmd, new Vector4(1, 1, 0, 0), p.mat, 0));
            }
        }
    }
}
