using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace Posht.Graphics
{
    /// <summary>
    /// Объёмный свет и туман (только рендерер HIGH): марш луча по карте теней солнца в половинном разрешении
    /// и сложение с кадром до постобработки (тонмаппинг и bloom ложатся поверх лучей).
    /// Параметры (плотность, цвет) каждый кадр ставит <see cref="DayCycle"/> глобальными _PoshtVol*.
    /// Добавляет фичу в Renderer_High генератор (ChorsuAtmosphereDresser), шейдер — Hidden/Posht/VolumetricLight.
    /// </summary>
    public sealed class VolumetricLightFeature : ScriptableRendererFeature
    {
        public Shader shader;
        [Range(8, 48)] public int steps = 24;
        [Tooltip("Делитель разрешения марша: 2 — половина, 3 — треть")]
        [Range(1, 4)] public int downsample = 2;

        /// <summary>Выключатель на время игры (панель/профиль), без правки ассета.</summary>
        public static bool RuntimeEnabled = true;

        Material _mat;
        Pass _pass;

        public override void Create()
        {
            _pass = new Pass { renderPassEvent = RenderPassEvent.BeforeRenderingPostProcessing };
        }

        public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
        {
            if (!RuntimeEnabled || !shader) return;
            var cam = renderingData.cameraData.camera;
            if (cam.cameraType == CameraType.Preview || cam.cameraType == CameraType.Reflection) return;
            if (!_mat) _mat = CoreUtils.CreateEngineMaterial(shader);
            _pass.Setup(_mat, steps, Mathf.Max(1, downsample));
            renderer.EnqueuePass(_pass);
        }

        protected override void Dispose(bool disposing) => CoreUtils.Destroy(_mat);

        sealed class Pass : ScriptableRenderPass
        {
            Material _mat;
            int _steps, _down;
            static readonly int VolTex = Shader.PropertyToID("_PoshtVolTex");
            static readonly int Steps = Shader.PropertyToID("_PoshtVolSteps");

            class MarchData { public Material mat; public TextureHandle src; }
            class CompositeData { public Material mat; public TextureHandle src, vol; }

            public void Setup(Material m, int steps, int down)
            {
                _mat = m; _steps = steps; _down = down;
                requiresIntermediateTexture = true;
                ConfigureInput(ScriptableRenderPassInput.Depth);
            }

            public override void RecordRenderGraph(RenderGraph graph, ContextContainer frameData)
            {
                var res = frameData.Get<UniversalResourceData>();
                if (res.isActiveTargetBackBuffer) return;
                var src = res.activeColorTexture;
                _mat.SetFloat(Steps, _steps);

                var desc = graph.GetTextureDesc(src);
                desc.name = "_PoshtVolTex";
                desc.width = Mathf.Max(1, desc.width / _down);
                desc.height = Mathf.Max(1, desc.height / _down);
                desc.format = GraphicsFormat.R16G16B16A16_SFloat;
                desc.msaaSamples = MSAASamples.None;
                desc.clearBuffer = false;
                desc.filterMode = FilterMode.Bilinear;
                var vol = graph.CreateTexture(desc);

                using (var b = graph.AddRasterRenderPass<MarchData>("Posht Volumetric March", out var d))
                {
                    d.mat = _mat; d.src = src;
                    b.UseTexture(src);
                    if (res.cameraDepthTexture.IsValid()) b.UseTexture(res.cameraDepthTexture);
                    b.UseAllGlobalTextures(true);
                    b.SetRenderAttachment(vol, 0, AccessFlags.Write);
                    b.SetRenderFunc((MarchData p, RasterGraphContext ctx) =>
                        Blitter.BlitTexture(ctx.cmd, p.src, new Vector4(1, 1, 0, 0), p.mat, 0));
                }

                var dstDesc = graph.GetTextureDesc(src);
                dstDesc.name = "CameraColor-PoshtVolumetric";
                dstDesc.clearBuffer = false;
                var dst = graph.CreateTexture(dstDesc);
                using (var b = graph.AddRasterRenderPass<CompositeData>("Posht Volumetric Composite", out var d))
                {
                    d.mat = _mat; d.src = src; d.vol = vol;
                    b.UseTexture(src);
                    b.UseTexture(vol);
                    b.SetRenderAttachment(dst, 0, AccessFlags.Write);
                    b.SetRenderFunc((CompositeData p, RasterGraphContext ctx) =>
                    {
                        p.mat.SetTexture(VolTex, p.vol);
                        Blitter.BlitTexture(ctx.cmd, p.src, new Vector4(1, 1, 0, 0), p.mat, 1);
                    });
                }
                res.cameraColor = dst;
            }
        }
    }
}
