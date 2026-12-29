using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Posht.Graphics
{
    /// <summary>
    /// Атмосфера Чорсу поверх освещения: время суток (<see cref="DayCycle"/>), пятна-тени (<see cref="BlobShadows"/>),
    /// пыль в солнечном воздухе вокруг камеры, пар и дым над едой (точки <see cref="AtmosEmitter"/>, включаются только рядом),
    /// блик солнца в объективе, лучи солнца, погода (<see cref="Weather"/>: ливень, мокрая земля, лужи). Что включено — решает профиль:
    /// LOW — небо, тени облаков, пятна-тени, немного пара, редкий дождь; MEDIUM — плюс пыль, блик, рябь, лучи (кроме телефона);
    /// HIGH — плюс глубина и пена воды, больше частиц; ULTRA — плюс объёмный свет. Всё создаёт генератор (ChorsuAtmosphereDresser).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class Atmosphere : MonoBehaviour
    {
        public DayCycle day;
        public BlobShadows blobs;
        public Material steamMat, smokeMat, dustMat, blobMat;
        public LensFlareComponentSRP sunFlare;
        public AtmosEmitter[] emitters;
        [Tooltip("Земля, которая темнеет и блестит после дождя (свои материалы M_Ground_*)")]
        public Renderer[] wetGround;
        public Material rainMat;
        [Tooltip("Ночные фонари и светильники (ставит генератор)")]
        public NightLights night;
        [Tooltip("Пар и дым живут только ближе этого расстояния до камеры, м")]
        public float emitterRadius = 45f;

        static readonly int WetId = Shader.PropertyToID("_PoshtWet");
        static readonly int RainId = Shader.PropertyToID("_PoshtRain");
        static readonly int IndoorId = Shader.PropertyToID("_PoshtIndoor");
        static readonly int WaterDepth = Shader.PropertyToID("_PoshtWaterDepth");
        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        static readonly int SmoothId = Shader.PropertyToID("_Smoothness");
        static readonly int Blob = Shader.PropertyToID("_PoshtBlobStrength");
        static readonly int Puddle = Shader.PropertyToID("_PoshtPuddleQuality");

        readonly List<(AtmosEmitter at, ParticleSystem ps)> _live = new();
        ParticleSystem _dust;
        RainField _rain;
        FallField _fall;
        GlowMotes _motes;
        Camera _cam;
        float[] _cullD; int[] _cullI;
        System.Func<float> _minutes;
        MaterialPropertyBlock _mpb;
        float[] _groundSmooth;
        float _shaftTier = 1f;
        GraphicsTier _tier = GraphicsTier.High;
        float _nextCull;
        int _particleScale = 2;

        public GraphicsTier Tier => _tier;
        public int ActiveEmitters { get; private set; }
        public ParticleSystem Dust => _dust;
        /// <summary>Капли дождя у камеры; объект выключен, когда дождя нет.</summary>
        public RainField Drops => _rain;
        public ParticleSystem RainFx => _rain ? _rain.Near : null;
        public Weather Weather { get; } = new();
        /// <summary>1 — камера под куполом, 0 — на улице; в порталах плавно, как привыкает глаз. Для шейдеров и света зала — _PoshtIndoor.</summary>
        public float Indoor { get; private set; }
        readonly DayGrade _grade = new();
        public Seasons Seasons { get; private set; }
        public FallField Fall => _fall;
        /// <summary>Карта крыш: где небо, где навес, где кроны (null — дождя нет).</summary>
        public RoofMap Roofs => _rain ? _rain.Roofs : null;
        /// <summary>День закончен раньше часов (игрок переждал до утра): следующий начинается сразу.</summary>
        public void EndDay() { if (Seasons) Seasons.NextDay(FixedSeason == null); _lastMinutes = -1f; }
        /// <summary>Ветер, туман и пыль; подвесные гирлянды качает он же.</summary>
        public WindField Wind { get; private set; }
        /// <summary>Сезон задан запуском (автопрогон, съёмка); null — выбор игрока или календарь. Ставит App до Init.</summary>
        public static Season? FixedSeason;
        float _lastMinutes = -1f, _steam = 1f, _flare = -1f;

        public void Init(Camera cam, System.Func<float> minutes)
        {
            _cam = cam;
            _minutes = minutes;
            if (day) day.Init(day.Sun ? day.Sun : RenderSettings.sun, minutes);
            _mpb = new MaterialPropertyBlock();
            _groundSmooth = new float[wetGround != null ? wetGround.Length : 0];
            for (int i = 0; i < _groundSmooth.Length; i++)
                _groundSmooth[i] = wetGround[i] && wetGround[i].sharedMaterial ? wetGround[i].sharedMaterial.GetFloat(SmoothId) : 0.2f;
            _rain = RainField.Create(transform, rainMat, steamMat);
            _fall = _rain ? FallField.Create(transform, _rain.Roofs) : null;
            Wind = WindField.Create(transform, _rain ? _rain.Roofs : null, smokeMat);
            Seasons = Seasons.Install(transform, Weather, _rain ? _rain.Roofs : null, GroundPlan(), FixedSeason);
            Weather.Lightning += Strike;
            if (blobs) blobs.Init(blobMat, 1 << Posht.Core.ProjectLayers.Environment, cam);
            foreach (var e in emitters)
                if (e) _live.Add((e, BuildEmitter(e)));
            _dust = BuildDust();
            _motes = GlowMotes.Create(transform, cam, () => Weather.Rain);
            if (night) night.Init(cam, day);
            GraphicsProfileService.Changed -= Apply;
            GraphicsProfileService.Changed += Apply;
            Apply(GraphicsProfileService.Current);
            _grade.Init();
        }

        /// <summary>В какой стороне сверкнуло в последний раз: оттуда придёт гром.</summary>
        public Vector3 BoltDir { get; private set; } = Vector3.forward;

        /// <summary>Молния в тучах: чаще там, куда смотрят, — иначе половину вспышек никто бы не увидел.</summary>
        void Strike(float distance)
        {
            var cam = _cam ? _cam : Camera.main;
            if (!day || !cam) return;
            float a = Random.value, turn = a < 0.7f ? Random.Range(-38f, 38f) : Random.Range(-180f, 180f);
            BoltDir = Quaternion.Euler(0f, turn, 0f) * cam.transform.forward;
            day.Clouds.Strike(day.Eye, BoltDir, distance, Weather.BoltPower, distance < 2100f && Random.value < 0.45f, Random.value);
        }

        /// <summary>План земли (натоптанные дорожки) — у материала площади; снегу нужно знать, где его утоптали.</summary>
        Texture GroundPlan()
        {
            int id = Shader.PropertyToID("_Plan");
            foreach (var r in FindObjectsByType<MeshRenderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                if (r.sharedMaterial && r.sharedMaterial.shader.name == "Posht/GroundPlan") return r.sharedMaterial.GetTexture(id);
            return null;
        }

        void OnDestroy()
        {
            GraphicsProfileService.Changed -= Apply;
            VolumetricLightFeature.RuntimeEnabled = true;
            SunShaftsFeature.RuntimeEnabled = true;
            SunShaftsFeature.Strength = 1f;
            Shader.SetGlobalFloat(WetId, 0f);
            Shader.SetGlobalFloat(RainId, 0f);
            Shader.SetGlobalFloat(IndoorId, 0f);
        }

        public void Apply(GraphicsProfile p)
        {
            _tier = p ? p.tier : GraphicsTier.High;
            int t = Mathf.Clamp((int)_tier, 0, 3);
            bool mobile = Application.isMobilePlatform;
            Shader.SetGlobalFloat(Blob, new[] { 0.62f, 0.55f, 0.45f, 0.42f }[t]);
            Shader.SetGlobalFloat(Puddle, t >= 1 ? 1f : 0f);
            Shader.SetGlobalFloat(WaterDepth, t >= 2 ? 1f : 0f); // буфер глубины есть только у HIGH/ULTRA
            _particleScale = t;
            if (blobs) blobs.MaxDistance = new[] { 25f, 35f, 45f, 60f }[t];
            emitterRadius = new[] { 25f, 40f, 55f, 70f }[t];
            if (sunFlare) sunFlare.enabled = t >= 1;
            if (_dust)
            {
                var em = _dust.emission;
                em.rateOverTime = new[] { 0f, 14f, 30f, 40f }[t];
                _dust.gameObject.SetActive(t >= 1);
            }
            if (_motes) _motes.SetTier(t);
            if (_rain) _rain.SetTier(t);
            if (_fall) _fall.SetTier(t);
            if (Wind) Wind.SetTier(t);
            // лучи: на телефоне в MEDIUM выключены (не мерили), объёмный свет — только ULTRA
            SunShaftsFeature.RuntimeEnabled = GraphicsTweaks.On(GraphicsTweak.SunShafts, t >= 2 || (t == 1 && !mobile));
            _shaftTier = new[] { 0f, 0.8f, 1f, 1f }[t];
            VolumetricLightFeature.RuntimeEnabled = GraphicsTweaks.On(GraphicsTweak.Volumetric, t >= 3);
            if (day) { day.VolumetricDensity = 1f; day.Clouds.SetTier(t); }
            _nextCull = 0f;
        }

        /// <summary>Погода → небо, солнце, лучи, лужи, земля, капли (каждый кадр).</summary>
        void ApplyWeather(Camera cam)
        {
            float minutes = _minutes != null ? _minutes() : 455f;
            // часы перескочили с ночи на утро — новый день, по календарю новое время года
            if (_lastMinutes > 21.5f * 60f && minutes < 8f * 60f && Seasons) Seasons.NextDay(FixedSeason == null);
            _lastMinutes = minutes;
            if (Seasons) Seasons.Tick(minutes);
            Weather.Tick(minutes, Time.deltaTime);
            float rain = Weather.Rain, wet = Weather.Wet, over = Weather.Overcast;
            if (day) { day.Overcast = over; day.Rain = rain; day.Snow = Weather.Snow; day.Mist = Mathf.Max(Weather.Mist, Weather.Dust * 0.55f); day.Dusty = Weather.Dust; day.Flash = Weather.Flash; day.Storm = Weather.Storm; day.BoltHold = Weather.HoldBolt; day.Indoor = Indoor; day.Sky = Weather.Sky; day.CloudWind = 1f + Weather.WindGain + 1.2f * Weather.Gust; day.Eye = cam.transform.position; }
            SunShaftsFeature.Strength = _shaftTier * (day ? Mathf.Lerp(0.35f, 1f, day.Clouds.SunSeen) : 1f) * (1f - over) * (1f - (day ? day.Night : 0f));
            Shader.SetGlobalFloat(WetId, wet);
            Shader.SetGlobalFloat(RainId, rain);
            if (wetGround != null && _mpb != null)
                for (int i = 0; i < wetGround.Length; i++)
                {
                    var r = wetGround[i];
                    if (!r) continue;
                    // мокрая земля темнее и блестит, но не зеркало
                    _mpb.SetColor(BaseColorId, Color.Lerp(Color.white, new Color(0.7f, 0.69f, 0.68f), wet));
                    _mpb.SetFloat(SmoothId, Mathf.Lerp(_groundSmooth[i], 0.58f, wet));
                    r.SetPropertyBlock(wet > 0.001f ? _mpb : null);
                }
            if (_rain) _rain.Tick(cam, rain, wet);
            if (_fall) _fall.Tick(cam, Weather.Snow, 1f + Weather.WindGain + 1.6f * Weather.Gust);
            if (Wind) Wind.Tick(cam, Weather, day, Indoor);
        }

        void Update()
        {
            var cam = _cam ? _cam : Camera.main;
            if (!cam) return;
            var eye = cam.transform.position;
            if (_dust) _dust.transform.position = eye + cam.transform.forward * 4f;
            Indoor = eye.y < 28f ? 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(33.5f, 38.5f, new Vector2(eye.x, eye.z).magnitude)) : 0f;
            Shader.SetGlobalFloat(IndoorId, Indoor);
            ApplyWeather(cam);
            if (day && _grade.Ready) _grade.Update(day.Elevation, day.Night, Mathf.Clamp01(day.Overcast + Weather.Rain), Indoor);
            if (night) night.DayGlow = Mathf.Lerp(0.12f, 0.75f, Indoor);         // в зале лампы горят и днём
            // ночью солнечный блик, лучи и пыль в лучах не нужны (направленный свет — это луна)
            float nightK = day ? day.Night : 0f;
            if (sunFlare)
            {
                if (_flare < 0f) _flare = sunFlare.intensity;
                sunFlare.enabled = (int)_tier >= 1 && nightK < 0.3f;
                sunFlare.intensity = _flare * (day ? day.Clouds.SunSeen * (1f - day.Overcast) : 1f);          // за облаком солнце не бликует
            }
            // пыль на солнце: ночью и в дождь её нет (белые точки в ливень читались снегом), в зале светится столб — там своя (HallSun)
            if (_dust) { var dm = _dust.main; dm.startColor = new Color(1f, 1f, 1f, (1f - nightK) * (1f - Weather.Rain) * (1f - Seasons.Weights.w) * Mathf.Lerp(1f, 0.45f, Indoor)); }
            float steam = 1f + 1.6f * Seasons.Weights.w + 0.3f * Seasons.Weights.z;                     // на морозе пар гуще и выше
            if (!Mathf.Approximately(steam, _steam)) { _steam = steam; foreach (var (at, ps) in _live) if (ps && at.kind is AtmosEmitter.Kind.Steam or AtmosEmitter.Kind.Tea) Thicken(at, ps, steam); }
            if (Time.unscaledTime < _nextCull) return;
            _nextCull = Time.unscaledTime + 0.5f;
            var cp = cam.transform.position;
            float r2 = emitterRadius * emitterRadius;
            int active = 0;
            int budget = new[] { 6, 14, 28, 36 }[_particleScale];
            // бюджет отдаём ближайшим к камере (раньше — первым по списку: далёкий пар мог «съесть» фонтан рядом)
            int n = _live.Count;
            if (_cullD == null || _cullD.Length < n) { _cullD = new float[n]; _cullI = new int[n]; }
            for (int i = 0; i < n; i++)
            {
                var (at, ps) = _live[i];
                _cullD[i] = ps && at.gameObject.activeInHierarchy ? (at.transform.position - cp).sqrMagnitude : float.MaxValue;
                _cullI[i] = i;
            }
            System.Array.Sort(_cullD, _cullI, 0, n);
            for (int k = 0; k < n; k++)
            {
                var (_, ps) = _live[_cullI[k]];
                if (!ps) continue;
                bool on = active < budget && _cullD[k] < r2;
                if (on) active++;
                if (on && !ps.isPlaying) ps.Play(true);
                else if (!on && ps.isPlaying) ps.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            }
            ActiveEmitters = active;
        }

        static void Thicken(AtmosEmitter at, ParticleSystem ps, float k)
        {
            bool tea = at.kind == AtmosEmitter.Kind.Tea;
            var em = ps.emission; em.rateOverTime = (tea ? 2.5f : 4.5f) * k * 1.3f;
            var m = ps.main;
            m.maxParticles = 90;
            m.startLifetime = new ParticleSystem.MinMaxCurve(1.6f * (0.6f + 0.4f * k), 2.6f * (0.6f + 0.4f * k));
            m.startSize = new ParticleSystem.MinMaxCurve((tea ? 0.12f : 0.25f) * (0.75f + 0.25f * k), (tea ? 0.22f : 0.45f) * (0.75f + 0.25f * k));
            m.startColor = new Color(1f, 1f, 1f, (tea ? 0.22f : 0.3f) * (0.8f + 0.2f * k));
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
                case AtmosEmitter.Kind.Fountain:
                    // струя вверх с гравитацией: капли падают в верхнюю чашу и через край
                    main.maxParticles = 140;
                    shape.shapeType = ParticleSystemShapeType.Cone;
                    shape.angle = 9f;
                    shape.radius = at.width;
                    main.startLifetime = new ParticleSystem.MinMaxCurve(0.9f, 1.25f);
                    main.startSpeed = new ParticleSystem.MinMaxCurve(3.4f, 4.3f);
                    main.gravityModifier = 1f;
                    main.startSize = new ParticleSystem.MinMaxCurve(0.06f, 0.13f);
                    main.startColor = new Color(0.9f, 0.96f, 1f, 0.6f);
                    em.rateOverTime = 85f;
                    vel.enabled = false;
                    noise.strength = 0.08f;
                    rot.enabled = false;
                    size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.7f, 1f, 1.3f));
                    col.color = Fade(new Color(0.92f, 0.97f, 1f), 0.05f, 0.2f);
                    break;
                case AtmosEmitter.Kind.Drip:
                    // капли с края верхней чаши: кольцо, чуть наружу, вниз в бассейн
                    main.maxParticles = 160;
                    shape.shapeType = ParticleSystemShapeType.Circle;
                    shape.radius = at.width;
                    shape.radiusThickness = 0f;
                    main.startLifetime = new ParticleSystem.MinMaxCurve(0.42f, 0.5f);
                    main.startSpeed = new ParticleSystem.MinMaxCurve(0.25f, 0.4f);   // по радиусу круга — наружу
                    main.gravityModifier = 1f;
                    main.startSize = new ParticleSystem.MinMaxCurve(0.04f, 0.08f);
                    main.startColor = new Color(0.9f, 0.96f, 1f, 0.5f);
                    em.rateOverTime = 140f;
                    vel.enabled = false;
                    noise.enabled = false;
                    rot.enabled = false;
                    size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.8f, 1f, 1.2f));
                    col.color = Fade(new Color(0.92f, 0.97f, 1f), 0.05f, 0.15f);
                    break;
                case AtmosEmitter.Kind.Mist:
                    // лёгкая водяная пыль над бассейном: едва заметная, белая
                    main.maxParticles = 30;
                    main.startLifetime = new ParticleSystem.MinMaxCurve(2.2f, 3.2f);
                    main.startSpeed = new ParticleSystem.MinMaxCurve(0.02f, 0.08f);
                    main.startSize = new ParticleSystem.MinMaxCurve(0.7f, 1.1f);
                    main.startColor = new Color(1f, 1f, 1f, 0.06f);
                    em.rateOverTime = 7f;
                    vel.x = new ParticleSystem.MinMaxCurve(-0.05f, 0.05f);
                    vel.y = new ParticleSystem.MinMaxCurve(0.05f, 0.15f);
                    vel.z = new ParticleSystem.MinMaxCurve(-0.05f, 0.05f);
                    noise.strength = 0.1f;
                    size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 0.7f, 1f, 1.6f));
                    col.color = Fade(Color.white, 0.25f, 0.4f);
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
