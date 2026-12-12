using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Posht.Graphics
{
    /// <summary>
    /// Атмосфера Чорсу поверх освещения: время суток (<see cref="DayCycle"/>), пятна-тени (<see cref="BlobShadows"/>),
    /// пыль в солнечном воздухе вокруг камеры, пар и дым над едой (точки <see cref="AtmosEmitter"/>, включаются только рядом),
    /// блик солнца в объективе, пятнистый свет под навесами, лужи. Что включено — решает графический профиль:
    /// LOW — небо, тени облаков, пятна-тени, немного пара; MEDIUM — плюс пыль, блик, рябь в лужах;
    /// HIGH — плюс объёмный свет и туман, больше частиц. Всё создаёт генератор (ChorsuAtmosphereDresser).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class Atmosphere : MonoBehaviour
    {
        public DayCycle day;
        public BlobShadows blobs;
        public Material steamMat, smokeMat, dustMat, blobMat;
        public LensFlareComponentSRP sunFlare;
        public AtmosEmitter[] emitters;
        [Tooltip("Пар и дым живут только ближе этого расстояния до камеры, м")]
        public float emitterRadius = 45f;

        static readonly int Dapple = Shader.PropertyToID("_PoshtDapple");
        static readonly int Blob = Shader.PropertyToID("_PoshtBlobStrength");
        static readonly int Puddle = Shader.PropertyToID("_PoshtPuddleQuality");

        readonly List<(AtmosEmitter at, ParticleSystem ps)> _live = new();
        ParticleSystem _dust;
        Camera _cam;
        GraphicsTier _tier = GraphicsTier.High;
        float _nextCull;
        int _particleScale = 2;

        public GraphicsTier Tier => _tier;
        public int ActiveEmitters { get; private set; }
        public ParticleSystem Dust => _dust;

        public void Init(Camera cam, System.Func<float> minutes)
        {
            _cam = cam;
            if (day) day.Init(day.Sun ? day.Sun : RenderSettings.sun, minutes);
            if (blobs) blobs.Init(blobMat, 1 << Posht.Core.ProjectLayers.Environment, cam);
            foreach (var e in emitters)
                if (e) _live.Add((e, BuildEmitter(e)));
            _dust = BuildDust();
            GraphicsProfileService.Changed -= Apply;
            GraphicsProfileService.Changed += Apply;
            Apply(GraphicsProfileService.Current);
        }

        void OnDestroy()
        {
            GraphicsProfileService.Changed -= Apply;
            VolumetricLightFeature.RuntimeEnabled = true;
        }

        public void Apply(GraphicsProfile p)
        {
            _tier = p ? p.tier : GraphicsTier.High;
            int t = (int)_tier;
            Shader.SetGlobalFloat(Dapple, new[] { 0.12f, 0.16f, 0.18f }[t]);
            Shader.SetGlobalFloat(Blob, new[] { 0.62f, 0.5f, 0.38f }[t]);
            Shader.SetGlobalFloat(Puddle, t >= 1 ? 1f : 0f);
            _particleScale = t;
            if (blobs) blobs.MaxDistance = new[] { 25f, 35f, 45f }[t];
            emitterRadius = new[] { 25f, 40f, 55f }[t];
            if (sunFlare) sunFlare.enabled = t >= 1;
            if (_dust)
            {
                var em = _dust.emission;
                em.rateOverTime = new[] { 0f, 14f, 30f }[t];
                _dust.gameObject.SetActive(t >= 1);
            }
            VolumetricLightFeature.RuntimeEnabled = t >= 2;
            if (day) day.VolumetricDensity = 1f;
            _nextCull = 0f;
        }

        void Update()
        {
            var cam = _cam ? _cam : Camera.main;
            if (!cam) return;
            if (_dust) _dust.transform.position = cam.transform.position + cam.transform.forward * 4f;
            if (Time.unscaledTime < _nextCull) return;
            _nextCull = Time.unscaledTime + 0.5f;
            var cp = cam.transform.position;
            float r2 = emitterRadius * emitterRadius;
            int active = 0;
            int budget = new[] { 6, 14, 28 }[_particleScale];
            foreach (var (at, ps) in _live)
            {
                if (!ps) continue;
                bool on = active < budget && (at.transform.position - cp).sqrMagnitude < r2;
                if (on) active++;
                if (on && !ps.isPlaying) ps.Play(true);
                else if (!on && ps.isPlaying) ps.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            }
            ActiveEmitters = active;
        }

        // ------------------------------------------------------------------ частицы
        ParticleSystem BuildEmitter(AtmosEmitter at)
        {
            var go = new GameObject("FX_" + at.kind);
            go.transform.SetParent(at.transform, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.scalingMode = ParticleSystemScalingMode.Hierarchy;
            main.maxParticles = 40;
            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Circle;
            shape.radius = at.width * 0.5f;
            shape.rotation = new Vector3(-90f, 0f, 0f);
            var em = ps.emission;
            var col = ps.colorOverLifetime;
            col.enabled = true;
            var size = ps.sizeOverLifetime;
            size.enabled = true;
            var vel = ps.velocityOverLifetime;
            vel.enabled = true;
            vel.space = ParticleSystemSimulationSpace.World;
            var noise = ps.noise;
            noise.enabled = true;
            noise.frequency = 0.4f;
            noise.scrollSpeed = 0.3f;
            var rot = ps.rotationOverLifetime;
            rot.enabled = true;
            rot.z = new ParticleSystem.MinMaxCurve(-0.5f, 0.5f);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);

            bool smoke = at.kind is AtmosEmitter.Kind.Smoke or AtmosEmitter.Kind.Tandoor;
            switch (at.kind)
            {
                case AtmosEmitter.Kind.Steam:
                case AtmosEmitter.Kind.Tea:
                    bool tea = at.kind == AtmosEmitter.Kind.Tea;
                    main.startLifetime = new ParticleSystem.MinMaxCurve(1.6f, 2.6f);
                    main.startSpeed = new ParticleSystem.MinMaxCurve(0.25f, 0.45f);
                    main.startSize = new ParticleSystem.MinMaxCurve(tea ? 0.12f : 0.25f, tea ? 0.22f : 0.45f);
                    main.startColor = new Color(1f, 1f, 1f, tea ? 0.22f : 0.3f);
                    em.rateOverTime = tea ? 2.5f : 4.5f;
                    vel.x = new ParticleSystem.MinMaxCurve(-0.05f, 0.05f);
                    vel.y = new ParticleSystem.MinMaxCurve(0.35f, 0.6f);
                    vel.z = new ParticleSystem.MinMaxCurve(-0.05f, 0.05f);
                    noise.strength = 0.18f;
                    size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 0.6f, 1f, 2.6f));
                    col.color = Fade(new Color(1f, 1f, 1f), 0.15f, 0.35f);
                    break;
                default:
                    bool tandoor = at.kind == AtmosEmitter.Kind.Tandoor;
                    main.startLifetime = new ParticleSystem.MinMaxCurve(3.5f, 5.5f);
                    main.startSpeed = new ParticleSystem.MinMaxCurve(0.2f, 0.4f);
                    main.startSize = new ParticleSystem.MinMaxCurve(0.35f, 0.6f);
                    main.startColor = tandoor ? new Color(0.62f, 0.6f, 0.58f, 0.32f) : new Color(0.72f, 0.7f, 0.68f, 0.38f);
                    em.rateOverTime = tandoor ? 3f : 5f;
                    vel.y = new ParticleSystem.MinMaxCurve(0.45f, 0.75f);
                    vel.x = new ParticleSystem.MinMaxCurve(0.1f, 0.3f);   // лёгкий ветер
                    vel.z = new ParticleSystem.MinMaxCurve(0.0f, 0.1f);
                    noise.strength = 0.3f;
                    size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 0.5f, 1f, 4f));
                    col.color = Fade(Color.white, 0.1f, 0.4f);
                    break;
            }
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = smoke ? smokeMat : steamMat;
            r.renderMode = ParticleSystemRenderMode.Billboard;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.sortMode = ParticleSystemSortMode.OldestInFront;
            return ps;
        }

        ParticleSystem BuildDust()
        {
            if (!dustMat) return null;
            var go = new GameObject("FX_SunDust");
            go.transform.SetParent(transform, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(5f, 9f);
            main.startSpeed = 0f;
            main.startSize = new ParticleSystem.MinMaxCurve(0.012f, 0.03f);
            main.startColor = new Color(1f, 0.92f, 0.78f, 0.55f);
            main.maxParticles = 260;
            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(12f, 5f, 12f);
            var em = ps.emission;
            em.rateOverTime = 30f;
            var noise = ps.noise;
            noise.enabled = true;
            noise.strength = 0.12f;
            noise.frequency = 0.25f;
            noise.scrollSpeed = 0.1f;
            var vel = ps.velocityOverLifetime;
            vel.enabled = true;
            vel.space = ParticleSystemSimulationSpace.World;
            vel.x = new ParticleSystem.MinMaxCurve(0.03f, 0.1f);
            vel.y = new ParticleSystem.MinMaxCurve(-0.02f, 0.04f);
            vel.z = new ParticleSystem.MinMaxCurve(-0.03f, 0.03f);
            var col = ps.colorOverLifetime;
            col.enabled = true;
            col.color = Fade(Color.white, 0.25f, 0.3f);
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = dustMat;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            ps.Play();
            return ps;
        }

        static ParticleSystem.MinMaxGradient Fade(Color c, float fadeIn, float fadeOut)
        {
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(c, 0f), new GradientColorKey(c, 1f) },
                      new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, fadeIn), new GradientAlphaKey(1f, 1f - fadeOut), new GradientAlphaKey(0f, 1f) });
            return new ParticleSystem.MinMaxGradient(g);
        }
    }
}
