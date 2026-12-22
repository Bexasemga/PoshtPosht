using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Posht.Graphics
{
    /// <summary>
    /// Ливень через круглое окно купола: столб светящихся капель кольцом вокруг центральной колонны (под капителью сухо), холодный свет
    /// сверху, на платформе — мокрый мрамор с отражениями, круги и брызги. Капли рисуются сложением и ярче 1, поэтому на тёмном зале
    /// светятся; обычным смешиванием дождь выходил серым и плоским. Создаёт <see cref="HallLighting"/>; из тех же деталей
    /// (Column, Hits, WetFloor) собирает свои планы трейлер.
    /// Геометрия (generate_chorsu): окно r≈5 на y 27.3, платформа r 8 с верхом y 0.515 (кайма 0.53), капитель колонны r 1.95 на y 9.6.
    /// </summary>
    public sealed class OculusRain : MonoBehaviour
    {
        public const float FloorY = 0.537f, InnerR = 2.05f, OuterR = 4.9f, TopY = 27.1f, CapitalY = 9.7f;
        const float HallR = 38f;

        // LOW, MEDIUM, HIGH, ULTRA: капель и ударов о пол в секунду
        static readonly float[] DropRate = { 500f, 1300f, 2600f, 3400f }, HitRate = { 0f, 200f, 480f, 640f };

        static readonly int GainId = Shader.PropertyToID("_Gain"), HorizonId = Shader.PropertyToID("_PoshtHorizon"), WetId = Shader.PropertyToID("_PoshtWet");
        static readonly Color Cool = new(0.74f, 0.87f, 1f), Warm = new(1f, 0.72f, 0.4f);

        /// <summary>Сила дождя 0..1 — ставит HallLighting.</summary>
        public float Rain;

        readonly List<(Material mat, float gain)> _glow = new();
        readonly List<(ParticleSystem ps, float share)> _columns = new();
        Material _rainMat;
        GameObject _stage, _floor;
        Hits _hits;
        Light _key;
        int _tier = -1;

        public static OculusRain Create(Transform parent, Material rain)
        {
            var go = new GameObject("OculusRain");
            go.transform.SetParent(parent, false);
            go.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            var o = go.AddComponent<OculusRain>();
            o._rainMat = rain;
            return o;
        }

        void Update() => Refresh();

        /// <summary>Кадр дождя. В редакторе (съёмка SceneCapture) Update не идёт — зовёт HallLighting.</summary>
        public void Refresh()
        {
            if (!_rainMat) return;
            var cam = Camera.main;
            var c = cam ? cam.transform.position : Vector3.zero;
            bool inHall = !Application.isPlaying || cam && new Vector2(c.x, c.z).sqrMagnitude < HallR * HallR && c.y < 30f && c.y > -0.5f;
            bool on = Rain > 0.02f && inHall;
            if (on && !_stage) Build();
            if (_floor)
            {
                bool wet = Shader.GetGlobalFloat(WetId) > 0.02f;
                if (_floor.activeSelf != wet) _floor.SetActive(wet);
            }
            if (!_stage) return;
            if (_stage.activeSelf != on)
            {
                _stage.SetActive(on);
                if (on) foreach (var (ps, _) in _columns) ps.Play();                      // prewarm: столб сразу полный
            }
            if (!on) return;

            int t = GraphicsProfileService.Current ? Mathf.Clamp((int)GraphicsProfileService.Current.tier, 0, 3) : 2;
            if (t != _tier) { _tier = t; _key.shadows = t >= 2 ? LightShadows.Soft : LightShadows.None; }
            foreach (var (ps, share) in _columns) { var em = ps.emission; em.rateOverTime = DropRate[t] * share * Rain; }
            float lf = Light0();
            foreach (var (m, gain) in _glow) m.SetFloat(GainId, gain / lf);
            _key.intensity = 620f * Rain;
            _hits.Tick(HitRate[t] * Rain, Time.deltaTime);
        }

        void Build()
        {
            _stage = new GameObject("Stage");
            _stage.transform.SetParent(transform, false);
            var root = _stage.transform;
            var streak = Shine(null, 2.4f);
            void Add(ParticleSystem ps, float share) => _columns.Add((ps, share));
            float full = DropRate[^1];
            // имя первого слоя прежнее — его ищет съёмка в редакторе (SceneCapture)
            Add(Column(root, "FX_OculusRain", streak, InnerR, OuterR, TopY, FloorY, 10f, full, new Vector2(0.006f, 0.015f), new Vector2(0.35f, 0.8f), Sparkle(Cool, 0.11f, 0.4f, 1f)), 1f);
            Add(Column(root, "Core", streak, 0f, InnerR, TopY, CapitalY, 10f, full * 0.2f, new Vector2(0.008f, 0.018f), new Vector2(0.5f, 0.9f), Sparkle(Cool, 0.11f, 0.4f, 1f)), 0.2f);
            // у фонарей беседки капли ловят тёплый свет
            Add(Column(root, "Warm", streak, 3.6f, OuterR, 6.2f, FloorY, 9f, full * 0.2f, new Vector2(0.005f, 0.012f), new Vector2(0.26f, 0.52f), Sparkle(Warm, 0.15f, 0.5f, 1f)), 0.2f);
            _hits = new Hits(root, Shine(Ripple(), 0.5f), Shine(null, 2f));

            _key = new GameObject("Key").AddComponent<Light>();
            _key.transform.SetParent(root, false);
            _key.transform.SetPositionAndRotation(new Vector3(0f, TopY - 0.4f, 0f), Quaternion.Euler(90f, 0f, 0f));
            _key.type = LightType.Spot;
            _key.spotAngle = 27f; _key.innerSpotAngle = 17f;                                // капитель даёт тень, свет ложится кольцом — туда же, куда дождь
            _key.range = 34f;
            _key.color = new Color(0.7f, 0.84f, 1f);
            _key.shadowStrength = 0.9f;

            var puddles = GameObject.Find("Hall_Puddles");
            var src = puddles ? puddles.GetComponentInChildren<MeshRenderer>(true) : null;
            if (src) _floor = WetFloor(transform, src.sharedMaterial, 0.5f, 0.82f, out _, out _);
        }

        Material Shine(Texture tex, float gain)
        {
            var m = Glow(_rainMat, tex);
            _glow.Add((m, gain));
            return m;
        }

        // ================================================================== детали дождя: общие с трейлером
        /// <summary>Множитель света в шейдере SoftParticle при _Lit 0: на него делим яркость, чтобы капли светились одинаково в любую погоду.</summary>
        public static float Light0()
        {
            var hz = Shader.GetGlobalVector(HorizonId);
            return Mathf.Max(0.08f, (hz.x + hz.y + hz.z) / 3f * 0.9f + 0.1f);
        }

        /// <summary>Светящийся материал: шейдер SoftParticle сложением (у штатного M_Rain — обычное смешивание, оттого капли серые).</summary>
        public static Material Glow(Material rain, Texture tex)
        {
            var m = new Material(rain) { name = "M_RainGlow" };
            if (tex) m.SetTexture("_MainTex", tex);
            m.SetFloat("_SrcBlend", 1f);
            m.SetFloat("_DstBlend", 1f);
            m.SetFloat("_Lit", 0f);
            m.SetFloat("_SunBoost", 0f);
            return m;
        }

        /// <summary>Большинство капель тусклые, каждая десятая — искра: дождь читается глубиной, а не сеткой одинаковых штрихов.</summary>
        public static ParticleSystem.MinMaxGradient Sparkle(Color c, float dim, float mid, float max)
        {
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(c, 0f), new GradientColorKey(c, 0.85f), new GradientColorKey(Color.Lerp(c, Color.white, 0.6f), 1f) },
                      new[] { new GradientAlphaKey(dim, 0f), new GradientAlphaKey(mid, 0.8f), new GradientAlphaKey(max, 0.95f), new GradientAlphaKey(max, 1f) });
            return new ParticleSystem.MinMaxGradient(g) { mode = ParticleSystemGradientMode.RandomColor };
        }

        static ParticleSystem Particles(Transform parent, string name, Material mat, int max)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startSpeed = 0f;
            main.maxParticles = max;
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.maxParticleSize = 3f;
            return ps;
        }

        /// <summary>Столб капель: кольцо r0–r1, от yTop до yEnd со скоростью speed.</summary>
        public static ParticleSystem Column(Transform parent, string name, Material mat, float r0, float r1, float yTop, float yEnd, float speed, float rate,
                                            Vector2 width, Vector2 length, ParticleSystem.MinMaxGradient color)
        {
            float life = (yTop - yEnd) / speed;
            var ps = Particles(parent, name, mat, Mathf.CeilToInt(rate * life * 1.15f) + 64);
            ps.transform.position = new Vector3(0f, yTop, 0f);
            var main = ps.main;
            main.loop = true;
            main.duration = Mathf.Max(1f, life);
            main.prewarm = true;
            main.startLifetime = life;
            main.startSize3D = true;
            main.startSizeX = new ParticleSystem.MinMaxCurve(width.x, width.y);
            main.startSizeY = new ParticleSystem.MinMaxCurve(length.x, length.y);
            main.startSizeZ = 1f;
            main.startColor = color;
            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Circle;
            shape.radius = r1;
            shape.radiusThickness = 1f - r0 / r1;
            shape.rotation = new Vector3(90f, 0f, 0f);
            var em = ps.emission;
            em.rateOverTime = rate;
            var vel = ps.velocityOverLifetime;
            vel.enabled = true;
            vel.space = ParticleSystemSimulationSpace.World;
            vel.x = new ParticleSystem.MinMaxCurve(-0.12f, 0.12f);
            vel.y = new ParticleSystem.MinMaxCurve(-speed * 1.02f, -speed * 0.94f);
            vel.z = new ParticleSystem.MinMaxCurve(-0.12f, 0.12f);
            var r = ps.GetComponent<ParticleSystemRenderer>();
            r.renderMode = ParticleSystemRenderMode.Stretch;
            r.lengthScale = 1f;
            r.velocityScale = 0f;
            ps.Play();
            return ps;
        }

        /// <summary>Удары капель о платформу: круг на воде и «корона» из 4–7 брызг, которые падают обратно.</summary>
        public sealed class Hits
        {
            readonly ParticleSystem _rings, _splash;
            readonly System.Random _rnd = new(5);
            float _acc;

            public Hits(Transform parent, Material rings, Material splash)
            {
                _rings = Particles(parent, "Ripples", rings, 3000);
                var size = _rings.sizeOverLifetime;
                size.enabled = true;
                size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.08f, 0f, 2.6f), new Keyframe(1f, 1f, 0.35f, 0f)));
                var col = _rings.colorOverLifetime;
                col.enabled = true;
                var g = new Gradient();
                g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                          new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.55f, 0.4f), new GradientAlphaKey(0f, 1f) });
                col.color = g;
                _rings.GetComponent<ParticleSystemRenderer>().renderMode = ParticleSystemRenderMode.HorizontalBillboard;
                var em = _rings.emission; em.enabled = false;

                _splash = Particles(parent, "Splashes", splash, 4000);
                var main = _splash.main;
                main.gravityModifier = 1f;
                em = _splash.emission; em.enabled = false;
                var sr = _splash.GetComponent<ParticleSystemRenderer>();
                sr.renderMode = ParticleSystemRenderMode.Stretch;
                sr.lengthScale = 1.3f;
                sr.velocityScale = 0.012f;
            }

            float R(float a, float b) => a + (float)_rnd.NextDouble() * (b - a);

            public void Tick(float perSecond, float dt)
            {
                if (!_rings.isPlaying) { _rings.Play(); _splash.Play(); }
                var ring = new ParticleSystem.EmitParams();
                var drop = new ParticleSystem.EmitParams();
                for (_acc += perSecond * Mathf.Min(dt, 0.05f); _acc >= 1f; _acc -= 1f)
                {
                    float a = R(0f, Mathf.PI * 2f), r = Mathf.Sqrt(R(InnerR * InnerR, OuterR * OuterR));
                    var p = new Vector3(Mathf.Sin(a) * r, FloorY + 0.004f, Mathf.Cos(a) * r);
                    ring.position = p;
                    ring.velocity = Vector3.zero;
                    ring.startSize = R(0.16f, 0.4f);
                    ring.startLifetime = R(0.45f, 0.75f);
                    ring.startColor = new Color(0.78f, 0.89f, 1f, R(0.3f, 1f));
                    _rings.Emit(ring, 1);
                    int n = _rnd.Next(4, 8);
                    float power = R(0.7f, 1.15f);
                    for (int k = 0; k < n; k++)
                    {
                        float b = (k + R(-0.3f, 0.3f)) / n * Mathf.PI * 2f, up = R(1.05f, 1.9f) * power, side = R(0.3f, 0.75f) * power;
                        drop.position = p;
                        drop.velocity = new Vector3(Mathf.Sin(b) * side, up, Mathf.Cos(b) * side);
                        drop.startLifetime = 2f * up / 9.81f * 0.96f;
                        drop.startSize = R(0.005f, 0.011f);
                        drop.startColor = new Color(0.82f, 0.92f, 1f, R(0.35f, 1f));
                        _splash.Emit(drop, 1);
                    }
                }
            }
        }

        /// <summary>
        /// Мокрый пол: диск с материалом луж зала. Радиус в шейдере лужи берётся из UV: pool ≤ 0.5 — сплошная вода с отражениями,
        /// 0.55–0.65 — шум шейдера разбивает её на разливы и просто мокрый камень; к краю платформы вода сходит. Высыхает вместе с _PoshtWet.
        /// </summary>
        public static GameObject WetFloor(Transform parent, Material puddle, float pool, float wetAlpha, out Material mat, out Mesh mesh)
        {
            mat = new Material(puddle) { name = "M_RainFloor" };
            mat.SetColor("_Water", new Color(0.018f, 0.026f, 0.034f, 1f));
            mat.SetColor("_Wet", new Color(0.085f, 0.09f, 0.1f, wetAlpha));
            const int seg = 72;
            float[] rad = { 0f, 1.6f, 3.4f, 5f, 6.2f, 7.2f, 7.92f };
            float[] edge = { pool, pool, pool, pool + 0.02f, 0.76f, 0.88f, 1f };
            var v = new List<Vector3>(); var uv = new List<Vector2>(); var tri = new List<int>();
            for (int k = 0; k < rad.Length; k++)
                for (int s = 0; s <= seg; s++)
                {
                    float a = s / (float)seg * Mathf.PI * 2f;
                    var d = new Vector2(Mathf.Sin(a), Mathf.Cos(a));
                    v.Add(new Vector3(d.x * rad[k], 0f, d.y * rad[k]));
                    uv.Add(Vector2.one * 0.5f + d * (0.5f * edge[k] * 1.15f));               // 1.15 — разлив луж при _PoshtWet = 1
                }
            for (int k = 0; k + 1 < rad.Length; k++)
                for (int s = 0; s < seg; s++)
                {
                    int a = k * (seg + 1) + s, b = a + seg + 1;
                    tri.AddRange(new[] { a, b, b + 1, a, b + 1, a + 1 });
                }
            mesh = new Mesh { name = "RainFloor" };
            mesh.SetVertices(v); mesh.SetUVs(0, uv); mesh.SetTriangles(tri, 0);
            mesh.RecalculateNormals(); mesh.RecalculateBounds();
            var go = new GameObject("WetFloor", typeof(MeshFilter), typeof(MeshRenderer));
            go.transform.SetParent(parent, false);
            go.transform.position = new Vector3(0f, FloorY, 0f);
            go.GetComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.GetComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
            return go;
        }

        static Texture2D _ripple;

        /// <summary>Круг на воде: яркий гребень и слабый второй внутри.</summary>
        public static Texture2D Ripple()
        {
            if (_ripple) return _ripple;
            const int n = 128;
            _ripple = new Texture2D(n, n, TextureFormat.RGBA32, true, true) { name = "T_Ripple", wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float r = new Vector2(x + 0.5f - n * 0.5f, y + 0.5f - n * 0.5f).magnitude / (n * 0.5f);
                    float a = Mathf.Exp(-Mathf.Pow((r - 0.84f) / 0.055f, 2f)) + 0.35f * Mathf.Exp(-Mathf.Pow((r - 0.55f) / 0.05f, 2f));
                    px[y * n + x] = new Color32(255, 255, 255, (byte)(Mathf.Clamp01(a) * 255f));
                }
            _ripple.SetPixels32(px);
            _ripple.Apply(true, true);
            return _ripple;
        }
    }
}
