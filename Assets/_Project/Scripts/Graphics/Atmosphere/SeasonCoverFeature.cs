using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace Posht.Graphics
{
    /// <summary>
    /// Снег, опавшие листья и лепестки одним экранным проходом (Hidden/Posht/SeasonCover) — рендереры всех уровней.
    /// Когда покрова нет (лето, обычная весна в автопрогоне), проход не ставится и ничего не стоит. Чем и сколько покрыто — глобалы,
    /// их ведёт <see cref="Seasons"/>.
    /// </summary>
    public sealed class SeasonCoverFeature : ScriptableRendererFeature
    {
        public Shader shader;
        /// <summary>Есть что класть: снег, листья или лепестки больше нуля.</summary>
        public static bool RuntimeEnabled;

        Material _mat;
        Pass _pass;

        public override void Create() => _pass = new Pass { renderPassEvent = RenderPassEvent.AfterRenderingOpaques };

        public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
        {
            if (!RuntimeEnabled || !shader) return;
            var cam = renderingData.cameraData.camera;
            if (cam.cameraType != CameraType.Game || cam.orthographic) return;       // карта крыш и мини-карта — без покрова
            if (!_mat) _mat = CoreUtils.CreateEngineMaterial(shader);
            _pass.Setup(_mat);
            renderer.EnqueuePass(_pass);
        }

        protected override void Dispose(bool disposing) => CoreUtils.Destroy(_mat);

        sealed class Pass : ScriptableRenderPass
        {
            Material _mat;
            class Data { public Material mat; }

            public void Setup(Material m)
            {
                _mat = m;
                ConfigureInput(ScriptableRenderPassInput.Depth | ScriptableRenderPassInput.Normal);
            }

            public override void RecordRenderGraph(RenderGraph graph, ContextContainer frameData)
            {
                var res = frameData.Get<UniversalResourceData>();
                using var builder = graph.AddRasterRenderPass<Data>("Posht Season Cover", out var d);
                d.mat = _mat;
                if (res.cameraDepthTexture.IsValid()) builder.UseTexture(res.cameraDepthTexture);
                if (res.cameraNormalsTexture.IsValid()) builder.UseTexture(res.cameraNormalsTexture);
                if (res.mainShadowsTexture.IsValid()) builder.UseTexture(res.mainShadowsTexture);
                if (res.additionalShadowsTexture.IsValid()) builder.UseTexture(res.additionalShadowsTexture);
                if (res.ssaoTexture.IsValid()) builder.UseTexture(res.ssaoTexture);
                builder.UseAllGlobalTextures(true);
                builder.SetRenderAttachment(res.activeColorTexture, 0, AccessFlags.ReadWrite);
                builder.SetRenderFunc((Data p, RasterGraphContext ctx) => Blitter.BlitTexture(ctx.cmd, new Vector4(1, 1, 0, 0), p.mat, 0));
            }
        }
    }
}
