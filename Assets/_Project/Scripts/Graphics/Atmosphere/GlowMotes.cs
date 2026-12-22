using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Posht.Graphics
{
    /// <summary>
    /// Светящиеся пылинки (2026-12-22): мелкие тёплые искры, что хаотично плавают в воздухе вокруг камеры, как будто их
    /// несёт ветер. Две системы частиц: «искры» (много, мелкие, резкие) и «боке» (мало, крупнее, мягкие). Движение —
    /// шум-турбулентность плюс общий медленно меняющийся ветер. Яркость каждой считает шейдер <c>Posht/GlowMote</c>:
    /// горят в солнечных лучах и у ближайших ламп (до 8 ближайших источников раздаёт этот компонент глобалами).
    /// Материалы — в <c>Resources/Atmos</c> (попадают в сборку без привязки к сцене).
    /// </summary>
    public sealed class GlowMotes : MonoBehaviour
    {
        const int MaxLamps = 8;
        static readonly int LpId = Shader.PropertyToID("_PoshtMoteLP");
        static readonly int LcId = Shader.PropertyToID("_PoshtMoteLC");
        static readonly int FadeId = Shader.PropertyToID("_PoshtMoteFade");
        static readonly int NightId = Shader.PropertyToID("_PoshtNight");
        float _place = 0.12f;

        ParticleSystem _sparks, _bokeh;
        Camera _cam;
        System.Func<float> _rain = () => 0f;
        float _tierScale = 1f;
        float _nextLamps;
        Light[] _all = new Light[0];
        float _nextScan;
        readonly Vector4[] _lp = new Vector4[MaxLamps];
        readonly Vector4[] _lc = new Vector4[MaxLamps];
        readonly List<(float d, Light l)> _near = new();

        public ParticleSystem Sparks => _sparks;

        public static GlowMotes Create(Transform parent, Camera cam, System.Func<float> rain)
        {
            var sparkMat = Resources.Load<Material>("Atmos/M_GlowMote");
            var bokehMat = Resources.Load<Material>("Atmos/M_GlowMoteBokeh");
            if (!sparkMat) return null;
            var go = new GameObject("FX_GlowMotes");
            go.transform.SetParent(parent, false);
            var gm = go.AddComponent<GlowMotes>();
            gm._cam = cam;
            if (rain != null) gm._rain = rain;
            gm._sparks = Build(go.transform, "Sparks", sparkMat, 1600, 0.007f, 0.019f, 0.0013f, 1.0f);
            if (bokehMat) gm._bokeh = Build(go.transform, "Bokeh", bokehMat, 90, 0.1f, 0.22f, 0.0f, 0.5f);
            return gm;
        }

        static ParticleSystem Build(Transform parent, string name, Material mat, int max, float s0, float s1, float minScreen, float alpha)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.loop = true; main.prewarm = true;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(14f, 24f);
            main.startSpeed = 0f;
            main.startSize = new ParticleSystem.MinMaxCurve(s0, s1);
            main.maxParticles = max;
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.92f, 0.78f, alpha), new Color(1f, 0.78f, 0.5f, alpha));
            main.gravityModifier = 0f;

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(24f, 9f, 24f);

            var em = ps.emission;
            em.rateOverTime = max / 19f;

            // хаотичное «левитирование»: турбулентность поверх еле заметного собственного дрейфа
            var noise = ps.noise;
            noise.enabled = true;
            noise.separateAxes = true;
            noise.strengthX = 0.55f; noise.strengthY = 0.32f; noise.strengthZ = 0.55f;
            noise.frequency = 0.28f;
            noise.scrollSpeed = 0.35f;
            noise.damping = true;
            noise.octaveCount = 2;
            noise.quality = ParticleSystemNoiseQuality.High;
            noise.positionAmount = 1f;

            var vel = ps.velocityOverLifetime;
            vel.enabled = true;
            vel.space = ParticleSystemSimulationSpace.World;
            vel.x = new ParticleSystem.MinMaxCurve(-0.06f, 0.06f);
            vel.y = new ParticleSystem.MinMaxCurve(-0.03f, 0.06f);
            vel.z = new ParticleSystem.MinMaxCurve(-0.06f, 0.06f);

            // плавно появляются и растворяются
            var col = ps.colorOverLifetime;
            col.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                      new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.15f), new GradientAlphaKey(1f, 0.8f), new GradientAlphaKey(0f, 1f) });
            col.color = g;

            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = mat;
            r.renderMode = ParticleSystemRenderMode.Billboard;
            r.minParticleSize = minScreen;
            r.maxParticleSize = 0.5f;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.lightProbeUsage = LightProbeUsage.Off; r.reflectionProbeUsage = ReflectionProbeUsage.Off;
            r.SetActiveVertexStreams(new List<ParticleSystemVertexStream>
            {
                ParticleSystemVertexStream.Position, ParticleSystemVertexStream.Color, ParticleSystemVertexStream.UV,
                ParticleSystemVertexStream.Center, ParticleSystemVertexStream.StableRandomX,
            });
            ps.Play();
            return ps;
        }

        /// <summary>Бюджет по тиру графики (0 — выкл.).</summary>
        public void SetTier(int tier)
        {
            _tierScale = new[] { 0f, 0.5f, 0.8f, 1f }[Mathf.Clamp(tier, 0, 3)];
            Apply(_sparks, 1600); Apply(_bokeh, 90);
            gameObject.SetActive(_tierScale > 0f);
        }

        void Apply(ParticleSystem ps, int max)
        {
            if (!ps) return;
            var m = ps.main; m.maxParticles = Mathf.Max(1, (int)(max * _tierScale));
            var e = ps.emission; e.rateOverTime = Mathf.Max(0.1f, m.maxParticles / 19f);
        }

        void Update()
        {
            var cam = _cam ? _cam : Camera.main;
            if (!cam) return;
            // облако вокруг камеры: выше центра взгляда — пылинки в основном на уровне головы и выше
            transform.position = cam.transform.position + new Vector3(0f, 1.2f, 0f);

            // ветер меняется медленно и неравномерно
            float t = Time.time;
            var wind = new Vector3(Mathf.Sin(t * 0.071f) + 0.6f * Mathf.Sin(t * 0.19f + 1.3f), 0.1f * Mathf.Sin(t * 0.13f),
                                   Mathf.Sin(t * 0.058f + 2.1f) + 0.5f * Mathf.Sin(t * 0.23f)) * 0.16f;
            Wind(_sparks, wind); Wind(_bokeh, wind * 0.7f);

            // дождь гасит
            float fade = Mathf.Clamp01(1f - _rain() * 2.5f);
            // пылинки видно только там, где есть луч: под куполом и у ночных фонарей; днём на улице — едва-едва
            var cp = cam.transform.position;
            bool hall = new Vector2(cp.x, cp.z).magnitude < 36f && cp.y < 22f;
            _place = Mathf.MoveTowards(_place, hall ? 1f : Mathf.Lerp(0.12f, 0.8f, Shader.GetGlobalFloat(NightId)), Time.deltaTime * 0.8f);
            fade *= _place;
            Shader.SetGlobalFloat(FadeId, fade);

            if (Time.unscaledTime >= _nextLamps) { _nextLamps = Time.unscaledTime + 0.25f; GatherLamps(cam.transform.position); }
        }

        static void Wind(ParticleSystem ps, Vector3 w)
        {
            if (!ps) return;
            var f = ps.forceOverLifetime;
            f.enabled = true; f.space = ParticleSystemSimulationSpace.World;
            f.x = w.x; f.y = w.y; f.z = w.z;
        }

        void GatherLamps(Vector3 cam)
        {
            if (Time.unscaledTime >= _nextScan)
            {
                _nextScan = Time.unscaledTime + 3f;
                _all = FindObjectsByType<Light>(FindObjectsInactive.Exclude);
            }
            _near.Clear();
            foreach (var l in _all)
            {
                if (!l || !l.isActiveAndEnabled || l.type == LightType.Directional || l.intensity < 0.1f) continue;
                float d = (l.transform.position - cam).sqrMagnitude;
                if (d > 45f * 45f) continue;
                _near.Add((d, l));
            }
            _near.Sort((a, b) => a.d.CompareTo(b.d));
            for (int i = 0; i < MaxLamps; i++)
            {
                if (i < _near.Count)
                {
                    var l = _near[i].l;
                    var c = l.color * Mathf.Min(l.intensity, 4f) * 0.4f;
                    _lp[i] = new Vector4(l.transform.position.x, l.transform.position.y, l.transform.position.z, Mathf.Max(l.range, 3f) * 1.2f);
                    _lc[i] = new Vector4(c.r, c.g, c.b, 1f);
                }
                else { _lp[i] = new Vector4(0, -999, 0, 0.01f); _lc[i] = Vector4.zero; }
            }
            Shader.SetGlobalVectorArray(LpId, _lp);
            Shader.SetGlobalVectorArray(LcId, _lc);
        }
    }
}
