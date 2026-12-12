using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace Posht.Graphics
{
    /// <summary>
    /// Солнечные лучи в экранном пространстве (рендереры MEDIUM/HIGH/ULTRA): маска неба вокруг солнца в 1/4 разрешения,
    /// два прохода радиального размытия к солнцу и сложение с кадром до постобработки.
    /// Силуэты купола, деревьев и навесов перекрывают небо — получаются лучи между ними.
    /// Когда солнце за спиной или далеко за краем экрана — проход не ставится (ничего не стоит).
    /// Сила и выключатель — <see cref="Strength"/> / <see cref="RuntimeEnabled"/> (профиль, погода), шейдер — Hidden/Posht/SunShafts.
    /// </summary>
    public sealed class SunShaftsFeature : ScriptableRendererFeature
    {
        public Shader shader;
        [Tooltip("Делитель разрешения лучей: 4 — четверть (дёшево), 2 — половина")]
        [Range(2, 8)] public int downsample = 4;
        [Range(8, 32)] public int samples = 16;
        [Tooltip("Радиус ореола у солнца, доля экрана")]
        public float radius = 0.55f;
        public float intensity = 0.55f;

        public static bool RuntimeEnabled = true;
        /// <summary>Множитель силы: профиль × погода (дождь гасит лучи).</summary>
        public static float Strength = 1f;

        Material _mat;
        Pass _pass;

        public override void Create() => _pass = new Pass { renderPassEvent = RenderPassEvent.BeforeRenderingPostProcessing };

        public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
        {
            if (!RuntimeEnabled || !shader || Strength <= 0.01f) return;
            var cam = renderingData.cameraData.camera;
            if (cam.cameraType != CameraType.Game && cam.cameraType != CameraType.SceneView) return;
            var sun = RenderSettings.sun;
            if (!sun || !sun.isActiveAndEnabled) return;

            var toSun = -sun.transform.forward;
            if (toSun.y < -0.02f) return;
            var vp = cam.WorldToViewportPoint(cam.transform.position + toSun * 1000f);
            if (vp.z <= 0f) return;
            // за краем экрана лучи гаснут плавно
            float off = Mathf.Max(Mathf.Max(-vp.x, vp.x - 1f), Mathf.Max(-vp.y, vp.y - 1f));
            float vis = Mathf.Clamp01(1f - off / 0.6f) * Strength;
            // и когда смотрим в сторону от солнца
            vis *= Mathf.Clamp01(Vector3.Dot(cam.transform.forward, toSun) * 1.6f + 0.2f);
            if (vis <= 0.01f) return;

            if (!_mat) _mat = CoreUtils.CreateEngineMaterial(shader);
            var c = sun.color.linear * Mathf.Min(sun.intensity, 2.5f) * intensity;
            _mat.SetVector(SunId, new Vector4(vp.x, vp.y, vis, cam.aspect));
            _mat.SetVector(ColorId, c);
            _pass.Setup(_mat, Mathf.Max(2, downsample), samples, radius);
            renderer.EnqueuePass(_pass);
        }

        protected override void Dispose(bool disposing) => CoreUtils.Destroy(_mat);

        static readonly int SunId = Shader.PropertyToID("_PoshtShaftSun");
        static readonly int ColorId = Shader.PropertyToID("_PoshtShaftColor");
        static readonly int ParamsId = Shader.PropertyToID("_PoshtShaftParams");
        static readonly int ShaftTex = Shader.PropertyToID("_PoshtShaftTex");

        sealed class Pass : ScriptableRenderPass
        {
            Material _mat;
            int _down, _samples;
            float _radius;

            class BlitData { public Material mat; public TextureHandle src; public int pass; public Vector4 prm; }
            class CompositeData { public Material mat; public TextureHandle src, shafts; }

            public void Setup(Material m, int down, int samples, float radius)
            {
                _mat = m; _down = down; _samples = samples; _radius = radius;
                requiresIntermediateTexture = true;
                ConfigureInput(ScriptableRenderPassInput.Depth);
            }

            public override void RecordRenderGraph(RenderGraph graph, ContextContainer frameData)
            {
                var res = frameData.Get<UniversalResourceData>();
                if (res.isActiveTargetBackBuffer) return;
                var src = res.activeColorTexture;

                var desc = graph.GetTextureDesc(src);
                desc.width = Mathf.Max(1, desc.width / _down);
                desc.height = Mathf.Max(1, desc.height / _down);
                desc.format = GraphicsFormat.B10G11R11_UFloatPack32;
                desc.msaaSamples = MSAASamples.None;
                desc.clearBuffer = false;
                desc.filterMode = FilterMode.Bilinear;
                desc.name = "_PoshtShaftA";
                var a = graph.CreateTexture(desc);
                desc.name = "_PoshtShaftB";
                var b = graph.CreateTexture(desc);

                // маска → размытие длинное → размытие короткое (итог в a)
                Blit(graph, res, src, a, 0, new Vector4(_radius, 0f, 0f, 0f), "Posht Shafts Mask", true);
                Blit(graph, res, a, b, 1, new Vector4(_radius, 0.85f, 0.96f, _samples), "Posht Shafts Radial 1", false);
                Blit(graph, res, b, a, 1, new Vector4(_radius, 0.3f, 0.95f, _samples), "Posht Shafts Radial 2", false);

                var dstDesc = graph.GetTextureDesc(src);
                dstDesc.name = "CameraColor-PoshtShafts";
                dstDesc.clearBuffer = false;
                var dst = graph.CreateTexture(dstDesc);
                using (var builder = graph.AddRasterRenderPass<CompositeData>("Posht Shafts Composite", out var d))
                {
                    d.mat = _mat; d.src = src; d.shafts = a;
                    builder.UseTexture(src);
                    builder.UseTexture(a);
                    builder.SetRenderAttachment(dst, 0, AccessFlags.Write);
                    builder.SetRenderFunc((CompositeData p, RasterGraphContext ctx) =>
                    {
                        p.mat.SetTexture(ShaftTex, p.shafts);
                        Blitter.BlitTexture(ctx.cmd, p.src, new Vector4(1, 1, 0, 0), p.mat, 2);
                    });
                }
                res.cameraColor = dst;
            }

            void Blit(RenderGraph graph, UniversalResourceData res, TextureHandle from, TextureHandle to, int pass, Vector4 prm, string name, bool depth)
            {
                using var builder = graph.AddRasterRenderPass<BlitData>(name, out var d);
                d.mat = _mat; d.src = from; d.pass = pass; d.prm = prm;
                builder.UseTexture(from);
                if (depth && res.cameraDepthTexture.IsValid()) builder.UseTexture(res.cameraDepthTexture);
                if (depth) builder.UseAllGlobalTextures(true);
                builder.SetRenderAttachment(to, 0, AccessFlags.Write);
                builder.AllowGlobalStateModification(true);
                builder.SetRenderFunc((BlitData p, RasterGraphContext ctx) =>
                {
                    ctx.cmd.SetGlobalVector(ParamsId, p.prm);
                    Blitter.BlitTexture(ctx.cmd, p.src, new Vector4(1, 1, 0, 0), p.mat, p.pass);
                });
            }
        }
    }
}
