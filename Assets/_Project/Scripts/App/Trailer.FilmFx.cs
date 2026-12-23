using System;
using System.Collections.Generic;
using System.Text;
using Posht.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace Posht.App
{
    /// <summary>
    /// Фильм: эффекты сцен — лепестки, искры, пар, конфетти, салют со шлейфами и отсветами, киношный свет (рисующий и контровой).
    /// Шейдер — игровой Posht/SoftParticle (он уже в сборке): обычное смешивание или сложение, яркость _Gain выше 1 даёт свечение.
    /// Всё живёт один план: объекты идут в _spawned, свои текстуры и материалы — одни на весь прогон.
    /// </summary>
    public sealed partial class Trailer
    {
        Texture2D _txDot, _txPetal, _txChip, _txPuff, _txDrop;
        readonly Dictionary<string, Material> _fxMats = new();

        void FxInit()
        {
            // мягкая точка с ярким ядром
            _txDot = Tex(64, (x, y) => { float r = Mathf.Sqrt(x * x + y * y), a = Mathf.Clamp01(1f - r); return new Color(1, 1, 1, a * a * 0.55f + Mathf.Clamp01(1f - r * 3.2f)); });
            // капля: плотная, с бликом — для сока и воды
            _txDrop = Tex(64, (x, y) =>
            {
                float r = Mathf.Sqrt(x * x + y * y), a = Mathf.Clamp01((0.92f - r) * 9f), rim = Mathf.Clamp01((r - 0.45f) * 1.6f);
                float hx = x + 0.30f, hy = y - 0.34f, hi = Mathf.Exp(-(hx * hx + hy * hy) / 0.035f);
                float k = 0.72f + 0.34f * rim + 0.9f * hi;
                return new Color(k, k, k, a);
            });
            // гало фонарика: яркое ядро и долгий мягкий хвост
            _txHalo = Tex(128, (x, y) => { float r = Mathf.Sqrt(x * x + y * y), q = Mathf.Clamp01(1f - r); return new Color(1, 1, 1, 0.75f * q * q * q + 0.25f * q * q * Mathf.Exp(-r * r / 0.05f) * 2f); });
            // лепесток: капля с выемкой, к основанию розовее и темнее
            _txPetal = Tex(64, (x, y) =>
            {
                float v = (y + 1f) * 0.5f, w = 0.62f * Mathf.Sin(Mathf.Pow(v, 0.8f) * Mathf.PI) + 0.10f * v;
                float notch = v > 0.86f ? Mathf.Clamp01((v - 0.86f) * 9f) * Mathf.Clamp01(1f - Mathf.Abs(x) * 7f) : 0f;
                float a = Mathf.Clamp01((w - Mathf.Abs(x)) * 14f) * Mathf.Clamp01((0.985f - v) * 26f) * (1f - notch);
                float vein = 1f - 0.12f * Mathf.Clamp01(1f - Mathf.Abs(Mathf.Repeat(x * 5f + 0.5f, 1f) - 0.5f) * 5f);
                float k = Mathf.Lerp(0.72f, 1f, v) * vein;
                return new Color(k, Mathf.Lerp(0.55f, 0.97f, v) * k, Mathf.Lerp(0.66f, 0.98f, v) * k, a);
            });
            _txChip = Tex(32, (x, y) => new Color(1, 1, 1, Mathf.Clamp01((0.9f - Mathf.Max(Mathf.Abs(x), Mathf.Abs(y) * 1.5f)) * 12f)));
            _txPuff = Tex(128, (x, y) =>
            {
                float r = Mathf.Sqrt(x * x + y * y), n = 0f, a = 0.6f, f = 2.2f;
                for (int k = 0; k < 4; k++) { n += a * (Mathf.PerlinNoise(x * f + 7.3f * k + 20f, y * f + 3.1f * k + 20f) - 0.5f); a *= 0.55f; f *= 2.1f; }
                return new Color(1, 1, 1, Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(1f - r * 1.12f + n * 0.75f)) * 0.9f);
            });
        }

        static Texture2D Tex(int n, Func<float, float, Color> f)
        {
            var t = new Texture2D(n, n, TextureFormat.RGBA32, true, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear };
            var px = new Color[n * n];
            for (int y = 0; y < n; y++) for (int x = 0; x < n; x++) px[y * n + x] = f((x + 0.5f) / n * 2f - 1f, (y + 0.5f) / n * 2f - 1f);
            t.SetPixels(px); t.Apply(true, true);
            return t;
        }

        /// <summary>Материал частиц: add — сложение (огонь, салют), gain — яркость (выше 1 светится), lit — сколько берёт от солнца.</summary>
        Material FxMat(string key, Texture2D tex, bool add, float gain, float lit)
        {
            if (_fxMats.TryGetValue(key, out var m) && m) { m.SetFloat("_Gain", gain); return m; }
            var sh = Shader.Find("Posht/SoftParticle");
            m = sh ? new Material(sh) : _atm && _atm.smokeMat ? new Material(_atm.smokeMat) : new Material(Shader.Find("Sprites/Default"));
            m.name = "Film_" + key;
            m.SetTexture("_MainTex", tex);
            m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            m.SetFloat("_DstBlend", (float)(add ? BlendMode.One : BlendMode.OneMinusSrcAlpha));
            m.SetFloat("_SunBoost", 0f); m.SetFloat("_Lit", lit); m.SetFloat("_Gain", gain); m.SetColor("_Tint", Color.white);
            m.renderQueue = add ? 3050 : 3010;
            if (lit <= 0f) _fxGlow.Add(m);
            return _fxMats[key] = m;
        }

        readonly List<Material> _fxGlow = new();
        static readonly int TintId = Shader.PropertyToID("_Tint");

        /// <summary>Шейдер красит частицы цветом горизонта — ночью огонь стал бы синим и тусклым. Самосветящимся возвращаем свой цвет.</summary>
        void FxLight()
        {
            var h = Shader.GetGlobalVector(HorizonId);
            var k = new Vector4(1f / Mathf.Max(0.06f, h.x * 0.9f + 0.1f), 1f / Mathf.Max(0.06f, h.y * 0.9f + 0.1f), 1f / Mathf.Max(0.06f, h.z * 0.9f + 0.1f), 1f);
            foreach (var m in _fxGlow) if (m) m.SetVector(TintId, k);
        }

        ParticleSystem Fx(string name, Material mat, int max, ParticleSystemRenderMode mode = ParticleSystemRenderMode.Billboard)
        {
            var go = new GameObject("Film_" + name, typeof(ParticleSystem));
            _spawned.Add(go);
            var ps = go.GetComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.playOnAwake = false; main.loop = true; main.maxParticles = max; main.simulationSpace = ParticleSystemSimulationSpace.World;
            var em = ps.emission; em.rateOverTime = 0f;
            var sh = ps.shape; sh.enabled = false;
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.renderMode = mode; r.sharedMaterial = mat; r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false;
            if (mode == ParticleSystemRenderMode.Mesh) { r.mesh = Resources.GetBuiltinResource<Mesh>("Quad.fbx"); r.alignment = ParticleSystemRenderSpace.World; }
            r.maxParticleSize = 4f;
            return ps;
        }

        static ParticleSystem.MinMaxCurve Rnd(float a, float b) => new(a, b);
        static Gradient Grad(params (float t, Color c)[] k)
        {
            var g = new Gradient();
            var c = new GradientColorKey[k.Length]; var a = new GradientAlphaKey[k.Length];
            for (int i = 0; i < k.Length; i++) { c[i] = new GradientColorKey(k[i].c, k[i].t); a[i] = new GradientAlphaKey(k[i].c.a, k[i].t); }
            g.SetKeys(c, a);
            return g;
        }

        /// <summary>Лепестки урюка в воздухе: объём size вокруг center, ветер wind; уже в полёте к началу плана.</summary>
        ParticleSystem Petals(Vector3 center, Vector3 size, float rate, Vector3 wind, float scale = 0.055f, float fall = 0.35f, float life = 9f)
        {
            var ps = Fx("Petals", FxMat("petal", _txPetal, false, 1.15f, 0.55f), 4000, ParticleSystemRenderMode.Mesh);
            ps.transform.position = center;
            var main = ps.main;
            main.startLifetime = Rnd(life * 0.7f, life); main.startSpeed = 0f; main.startSize = Rnd(scale * 0.7f, scale * 1.3f); main.gravityModifier = 0f;
            main.startRotation3D = true; main.startRotationX = Rnd(0f, 6.28f); main.startRotationY = Rnd(0f, 6.28f); main.startRotationZ = Rnd(0f, 6.28f);
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.80f, 0.86f, 1f), new Color(1f, 0.98f, 0.97f, 1f));
            var sh = ps.shape; sh.enabled = true; sh.shapeType = ParticleSystemShapeType.Box; sh.scale = size;
            var v = ps.velocityOverLifetime; v.enabled = true; v.space = ParticleSystemSimulationSpace.World;
            v.x = Rnd(wind.x * 0.6f, wind.x * 1.4f); v.y = Rnd(-fall * 1.4f + wind.y, -fall * 0.6f + wind.y); v.z = Rnd(wind.z * 0.6f, wind.z * 1.4f);
            var ns = ps.noise; ns.enabled = true; ns.strength = 0.55f; ns.frequency = 0.45f; ns.scrollSpeed = 0.35f; ns.octaveCount = 2;
            var rt = ps.rotationOverLifetime; rt.enabled = true; rt.separateAxes = true; rt.x = Rnd(-3.2f, 3.2f); rt.y = Rnd(-2.4f, 2.4f); rt.z = Rnd(-2.8f, 2.8f);
            var em = ps.emission; em.rateOverTime = rate;
            main.prewarm = true; ps.Play();
            return ps;
        }

        /// <summary>Свадебное конфетти: золотые, белые и цветные полоски сыплются и переворачиваются.</summary>
        ParticleSystem Confetti(Vector3 center, Vector3 size, float rate, float fall = 0.9f, float scale = 0.05f)
        {
            var ps = Fx("Confetti", FxMat("chip", _txChip, false, 1.7f, 0.35f), 5000, ParticleSystemRenderMode.Mesh);
            ps.transform.position = center;
            var main = ps.main;
            main.startLifetime = Rnd(4f, 7f); main.startSpeed = 0f; main.startSize = Rnd(scale * 0.7f, scale * 1.4f);
            main.startRotation3D = true; main.startRotationX = Rnd(0f, 6.28f); main.startRotationY = Rnd(0f, 6.28f); main.startRotationZ = Rnd(0f, 6.28f);
            var g = new Gradient { mode = GradientMode.Fixed };
            g.SetKeys(new[] { new GradientColorKey(new Color(1f, 0.74f, 0.22f), 0.34f), new GradientColorKey(new Color(1f, 0.96f, 0.88f), 0.56f), new GradientColorKey(new Color(0.86f, 0.10f, 0.20f), 0.72f), new GradientColorKey(new Color(0.05f, 0.55f, 0.52f), 0.86f), new GradientColorKey(new Color(0.16f, 0.24f, 0.72f), 1f) },
                      new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 1f) });
            main.startColor = new ParticleSystem.MinMaxGradient(g) { mode = ParticleSystemGradientMode.RandomColor };
            var sh = ps.shape; sh.enabled = true; sh.shapeType = ParticleSystemShapeType.Box; sh.scale = size;
            var v = ps.velocityOverLifetime; v.enabled = true; v.space = ParticleSystemSimulationSpace.World; v.x = Rnd(-0.25f, 0.25f); v.y = Rnd(-fall * 1.35f, -fall * 0.7f); v.z = Rnd(-0.25f, 0.25f);
            var ns = ps.noise; ns.enabled = true; ns.strength = 0.45f; ns.frequency = 0.6f; ns.scrollSpeed = 0.4f;
            var rt = ps.rotationOverLifetime; rt.enabled = true; rt.separateAxes = true; rt.x = Rnd(-7f, 7f); rt.y = Rnd(-5f, 5f); rt.z = Rnd(-6f, 6f);
            var em = ps.emission; em.rateOverTime = rate;
            main.prewarm = true; ps.Play();
            return ps;
        }

        /// <summary>Искры от костра под казаном: тонкие яркие штрихи, вьются вверх и гаснут.</summary>
        ParticleSystem Sparks(Vector3 at, float radius, float rate, float rise = 1.6f, float size = 0.02f)
        {
            var ps = Fx("Sparks", FxMat("spark", _txDot, true, 5.5f, 0f), 1500, ParticleSystemRenderMode.Stretch);
            var r = ps.GetComponent<ParticleSystemRenderer>(); r.velocityScale = 0.035f; r.lengthScale = 1.1f;
            ps.transform.position = at;
            var main = ps.main;
            main.startLifetime = Rnd(0.8f, 2.4f); main.startSpeed = 0f; main.startSize = Rnd(size * 0.5f, size * 1.3f);
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.42f, 0.10f), new Color(1f, 0.70f, 0.28f));
            var sh = ps.shape; sh.enabled = true; sh.shapeType = ParticleSystemShapeType.Sphere; sh.radius = radius;
            var v = ps.velocityOverLifetime; v.enabled = true; v.space = ParticleSystemSimulationSpace.World; v.x = Rnd(-0.2f, 0.3f); v.y = Rnd(rise * 0.5f, rise * 1.4f); v.z = Rnd(-0.2f, 0.3f);
            var ns = ps.noise; ns.enabled = true; ns.strength = 0.9f; ns.frequency = 1.1f; ns.scrollSpeed = 0.8f; ns.octaveCount = 2;
            var c = ps.colorOverLifetime; c.enabled = true; c.color = Grad((0f, new Color(1, 1, 1, 0)), (0.08f, Color.white), (0.6f, new Color(1f, 0.75f, 0.6f, 0.9f)), (1f, new Color(1f, 0.4f, 0.3f, 0f)));
            var em = ps.emission; em.rateOverTime = rate;
            main.prewarm = true; ps.Play();
            return ps;
        }

        /// <summary>Клубы пара или дыма: warm — оттенок, dens — плотность.</summary>
        ParticleSystem Steam(Vector3 at, float radius, float rate, float rise, float size, Color tint, float dens = 0.22f, float life = 3f)
        {
            var ps = Fx("Steam", FxMat("puff", _txPuff, false, 1f, 0.7f), 900);
            ps.transform.position = at;
            var main = ps.main;
            main.startLifetime = Rnd(life * 0.7f, life * 1.2f); main.startSpeed = 0f; main.startSize = Rnd(size * 0.6f, size); main.startRotation = Rnd(0f, 6.28f);
            tint.a = dens; main.startColor = tint;
            var sh = ps.shape; sh.enabled = true; sh.shapeType = ParticleSystemShapeType.Sphere; sh.radius = radius;
            var v = ps.velocityOverLifetime; v.enabled = true; v.space = ParticleSystemSimulationSpace.World; v.x = Rnd(-0.06f, 0.14f); v.y = Rnd(rise * 0.7f, rise * 1.3f); v.z = Rnd(-0.08f, 0.08f);
            var ns = ps.noise; ns.enabled = true; ns.strength = 0.18f; ns.frequency = 0.5f; ns.scrollSpeed = 0.3f;
            var s = ps.sizeOverLifetime; s.enabled = true; s.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0, 0.45f), new Keyframe(1, 2.1f)));
            var c = ps.colorOverLifetime; c.enabled = true; c.color = Grad((0f, new Color(1, 1, 1, 0)), (0.22f, Color.white), (1f, new Color(1, 1, 1, 0)));
            var rt = ps.rotationOverLifetime; rt.enabled = true; rt.z = Rnd(-0.5f, 0.5f);
            var em = ps.emission; em.rateOverTime = rate;
            main.prewarm = true; ps.Play();
            return ps;
        }

        // ------------------------------------------------------------------ фонтан
        static bool HauzNear(Renderer x) { var d = x.transform.position - new Vector3(-24f, 1f, 72f); d.y = 0f; return d.sqrMagnitude < 4f; }
        /// <summary>Вода верхней чаши и игровая капель с неё.</summary>
        static bool HauzMirror(Renderer x) => x.name.StartsWith("Water_") && x.bounds.center.y > 1.1f && HauzNear(x);
        static bool HauzDrip(Renderer x) => (x.name == "FX_Drip" || x.name == "FX_Mist" || x.name == "FX_Fountain") && HauzNear(x);

        /// <summary>Струи: дуги тонких капель из середины чаши; k — сколько воды.</summary>
        ParticleSystem Jets(Vector3 at, float k = 1f)
        {
            var ps = Fx("Jets", FxMat("jet", _txDot, true, T("jet.gain", 5.5f), 0f), 6000, ParticleSystemRenderMode.Stretch);
            var r = ps.GetComponent<ParticleSystemRenderer>(); r.velocityScale = 0.024f; r.lengthScale = 1.0f;
            ps.transform.position = at; ps.transform.rotation = Quaternion.LookRotation(Vector3.up);
            var main = ps.main; main.startLifetime = Rnd(0.80f, 1.0f); main.startSpeed = Rnd(2.9f, 3.9f); main.startSize = Rnd(0.008f, 0.024f); main.gravityModifier = 1f;
            main.startColor = new Color(1f, 0.86f, 0.66f, 0.5f);
            var sh = ps.shape; sh.enabled = true; sh.shapeType = ParticleSystemShapeType.Cone; sh.angle = 13f; sh.radius = 0.03f; sh.radiusThickness = 1f;
            var c = ps.colorOverLifetime; c.enabled = true; c.color = Grad((0f, new Color(1, 1, 1, 0.5f)), (0.2f, Color.white), (0.85f, new Color(1, 1, 1, 0.8f)), (1f, new Color(1, 1, 1, 0)));
            var em = ps.emission; em.rateOverTime = 1900f * k; main.prewarm = true; ps.Play();
            return ps;
        }

        /// <summary>Завеса: нити воды срываются с края чаши радиуса rad.</summary>
        ParticleSystem Curtain(Vector3 at, float rad, float k)
        {
            var ps = Fx("Curtain", FxMat("jet", _txDot, true, T("jet.gain", 5.5f), 0f), 6000, ParticleSystemRenderMode.Stretch);
            var r = ps.GetComponent<ParticleSystemRenderer>(); r.velocityScale = 0.030f; r.lengthScale = 1.6f;
            ps.transform.position = at; ps.transform.rotation = Quaternion.LookRotation(Vector3.up);
            var main = ps.main; main.startLifetime = Rnd(0.38f, 0.43f); main.startSpeed = Rnd(0.10f, 0.24f); main.startSize = Rnd(0.007f, 0.020f); main.gravityModifier = 1f;
            main.startColor = new Color(1f, 0.86f, 0.66f, 0.5f);
            var sh = ps.shape; sh.enabled = true; sh.shapeType = ParticleSystemShapeType.Circle; sh.radius = rad; sh.radiusThickness = 0f; sh.arcMode = ParticleSystemShapeMultiModeValue.Random; sh.arcSpread = 1f / 56f; sh.randomPositionAmount = 0.012f;
            var em = ps.emission; em.rateOverTime = 5200f * k; main.prewarm = true; ps.Play();
            return ps;
        }

        /// <summary>Брызги там, где завеса падает в бассейн.</summary>
        ParticleSystem Splash(Vector3 at, float rad)
        {
            var ps = Fx("Splash", FxMat("jet", _txDot, true, T("jet.gain", 5.5f), 0f), 1500, ParticleSystemRenderMode.Stretch);
            var r = ps.GetComponent<ParticleSystemRenderer>(); r.velocityScale = 0.03f; r.lengthScale = 1.0f;
            ps.transform.position = at; ps.transform.rotation = Quaternion.LookRotation(Vector3.up);
            var main = ps.main; main.startLifetime = Rnd(0.10f, 0.26f); main.startSpeed = 0f; main.startSize = Rnd(0.006f, 0.014f); main.gravityModifier = 1f; main.startColor = new Color(1f, 0.86f, 0.66f, 0.5f);
            var sh = ps.shape; sh.enabled = true; sh.shapeType = ParticleSystemShapeType.Circle; sh.radius = rad + 0.06f; sh.radiusThickness = 0.12f;
            var v = ps.velocityOverLifetime; v.enabled = true; v.space = ParticleSystemSimulationSpace.World; v.x = Rnd(-0.5f, 0.5f); v.y = Rnd(0.4f, 1.3f); v.z = Rnd(-0.5f, 0.5f);
            var em = ps.emission; em.rateOverTime = 1800f; main.prewarm = true; ps.Play();
            return ps;
        }

        ParticleSystem.Particle[] _litBuf;
        /// <summary>Вода против солнца: яркость капли — по углу между взглядом и солнцем, как у настоящего рассеяния вперёд.</summary>
        void Backlit(ParticleSystem ps, Color dim, Color hot)
        {
            if (!ps) return;
            _litBuf ??= new ParticleSystem.Particle[6000];
            int n = ps.GetParticles(_litBuf); var eye = _cam.transform.position; var sun = _sunDir;
            for (int i = 0; i < n; i++)
            {
                float c = 1f - Vector3.Dot((_litBuf[i].position - eye).normalized, sun), k = Mathf.Exp(-c / 0.0045f) * 0.75f + Mathf.Exp(-c / 0.035f) * 0.25f;
                var q = Color.Lerp(dim, hot, k); q.a = 0.40f + 0.60f * k; _litBuf[i].startColor = q;
            }
            ps.SetParticles(_litBuf, n);
        }

        Texture2D _txRing;
        /// <summary>Круги на воде: расходятся и гаснут. spread — радиус, где они рождаются, size — до какого размера растут.</summary>
        ParticleSystem Rings(Vector3 at, float spread, float size, float rate, float life, float gain)
        {
            _txRing ??= Tex(128, (x, y) => { float r = Mathf.Sqrt(x * x + y * y); float a = Mathf.Exp(-Mathf.Pow((r - 0.86f) / 0.045f, 2f)) + 0.45f * Mathf.Exp(-Mathf.Pow((r - 0.66f) / 0.04f, 2f)) + 0.2f * Mathf.Exp(-Mathf.Pow((r - 0.48f) / 0.04f, 2f)); return new Color(1, 1, 1, Mathf.Clamp01(a)); });
            var ps = Fx("Rings", FxMat("ring" + gain, _txRing, true, gain, 0f), 200, ParticleSystemRenderMode.HorizontalBillboard);
            ps.transform.position = at; ps.transform.rotation = Quaternion.LookRotation(Vector3.up);
            var main = ps.main; main.startLifetime = Rnd(life * 0.8f, life * 1.2f); main.startSpeed = 0f; main.startSize = Rnd(size * 0.6f, size); main.startColor = new Color(0.85f, 0.97f, 1f, 0.55f);
            var sh = ps.shape; sh.enabled = true; sh.shapeType = ParticleSystemShapeType.Circle; sh.radius = spread; sh.radiusThickness = 1f;
            var s = ps.sizeOverLifetime; s.enabled = true; s.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0, 0.04f, 0f, 2.2f), new Keyframe(1, 1f, 0.5f, 0f)));
            var c = ps.colorOverLifetime; c.enabled = true; c.color = Grad((0f, new Color(1, 1, 1, 0)), (0.12f, Color.white), (1f, new Color(1, 1, 1, 0)));
            var em = ps.emission; em.rateOverTime = rate; main.prewarm = true; ps.Play();
            return ps;
        }

        /// <summary>Дно верхней чаши: звезда из изразцов — восемь прямых делят круг на гири́х, цвет зависит от того, внутри скольких из них точка.</summary>
        void HauzStar()
        {
            const int N = 48; const float R = 0.945f;
            var v = new List<Vector3> { Vector3.zero }; var uv = new List<Vector2> { new(0.5f, 0.5f) }; var t = new List<int>();
            for (int i = 0; i <= N; i++) { float a = i * Mathf.PI * 2f / N, x = Mathf.Sin(a), z = Mathf.Cos(a); v.Add(new Vector3(x * R, 0f, z * R)); uv.Add(new Vector2(x * 0.5f + 0.5f, z * 0.5f + 0.5f)); if (i > 0) t.AddRange(new[] { 0, i, i + 1 }); }
            var m = new Mesh { name = "Film_HauzStar" }; m.SetVertices(v); m.SetUVs(0, uv); m.SetTriangles(t, 0); m.RecalculateNormals(); m.RecalculateTangents(); m.RecalculateBounds();
            var g = new GameObject("Film_HauzStar", typeof(MeshFilter), typeof(MeshRenderer)); _spawned.Add(g);
            g.transform.position = new Vector3(-24f, 1.322f, 72f); g.GetComponent<MeshFilter>().sharedMesh = m;
            var tx = Tex(1024, (x, y) =>
            {
                float r = Mathf.Sqrt(x * x + y * y); Color teal = new(0.05f, 0.50f, 0.56f), cobalt = new(0.06f, 0.16f, 0.50f), cream = new(0.93f, 0.90f, 0.80f), gold = new(0.92f, 0.62f, 0.16f), sky = new(0.22f, 0.70f, 0.74f);
                int In(float d, float turn, out float edge) { int n = 0; edge = 1f; for (int k = 0; k < 8; k++) { float a = (k + turn) * Mathf.PI / 4f, q = d - (x * Mathf.Sin(a) + y * Mathf.Cos(a)); if (q > 0f) n++; edge = Mathf.Min(edge, Mathf.Abs(q)); } return n; }
                int a1 = In(0.335f, 0f, out float e1), a2 = In(0.60f, 0.5f, out float e2);
                Color c = r > 0.955f ? gold : r > 0.90f ? cobalt : a2 >= 8 ? (a1 >= 8 ? (r < 0.10f ? gold : cream) : a1 == 7 ? cobalt : a1 == 6 ? sky : a1 == 5 ? cream : teal) : a2 == 7 ? teal : a2 == 6 ? cream : cobalt;
                float line = Mathf.Min(r < 0.90f ? Mathf.Min(e1, e2) : 1f, Mathf.Min(Mathf.Abs(r - 0.90f), Mathf.Abs(r - 0.955f))); if (line < 0.0075f) c = Color.Lerp(new Color(0.98f, 0.80f, 0.36f), c, Mathf.Clamp01((line - 0.0045f) / 0.003f));
                // глазурь: лёгкая неровность тона по плиткам
                c *= 0.90f + 0.20f * Mathf.PerlinNoise(x * 9f + 20f, y * 9f + 20f); c.a = 1f; return c;
            });
            var r0 = g.GetComponent<MeshRenderer>(); r0.sharedMaterial = LitMat("hauzstar", tx, Color.white, 0.86f); r0.shadowCastingMode = ShadowCastingMode.Off;
        }

        readonly StringBuilder _events = new();
        /// <summary>Событие для звука (events.txt): вид, секунда плана, громкость, где — панорама считается от камеры.</summary>
        void Ev(string kind, float sec, float gain, Vector3 at)
        {
            var v = _cam.transform.InverseTransformPoint(at); var inv = System.Globalization.CultureInfo.InvariantCulture;
            float pan = Mathf.Clamp(v.x / Mathf.Max(1f, Mathf.Abs(v.z) + Mathf.Abs(v.x)) * 1.2f, -0.8f, 0.8f);
            _events.Append(kind).Append(' ').Append(sec.ToString("0.000", inv)).Append(' ').Append(gain.ToString("0.00", inv)).Append(' ').Append(pan.ToString("0.00", inv)).Append('\n');
        }

        // ------------------------------------------------------------------ салют
        sealed class Burst { public float At; public Vector3 P; public float R; public Color A, B; public int N; public bool Willow, Done, Risen; public ParticleSystem Stars, Rocket; public Light L; }
        readonly List<Burst> _bursts = new();

        /// <summary>Заряд салюта: at — секунда разрыва, p — где, r — радиус шара; ракета поднимается за 1.1 с до того.</summary>
        void Salute(float at, Vector3 p, float r, Color a, Color b, int n = 170, bool willow = false)
        {
            var mat = FxMat("star", _txDot, true, 7f, 0f);
            var ps = Fx("Salute", mat, 600);
            var main = ps.main; main.gravityModifier = willow ? 0.16f : 0.10f; main.startSpeed = 0f; main.loop = false;
            var lim = ps.limitVelocityOverLifetime; lim.enabled = true; lim.dampen = 0f; lim.drag = willow ? 1.15f : 1.75f; lim.multiplyDragByParticleSize = false; lim.multiplyDragByParticleVelocity = false; lim.limit = 1000f;
            var c = ps.colorOverLifetime; c.enabled = true; c.color = Grad((0f, Color.white), (0.55f, new Color(1, 1, 1, 0.95f)), (0.8f, new Color(1f, 0.85f, 0.7f, 0.6f)), (1f, new Color(1f, 0.6f, 0.4f, 0f)));
            var s = ps.sizeOverLifetime; s.enabled = true; s.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0, 1.25f), new Keyframe(0.15f, 0.9f), new Keyframe(1, 0.35f)));
            var tr = ps.trails; tr.enabled = true; tr.mode = ParticleSystemTrailMode.PerParticle; tr.ratio = 1f; tr.lifetime = willow ? 0.42f : 0.20f; tr.minVertexDistance = 0.12f; tr.inheritParticleColor = true; tr.dieWithParticles = false;
            tr.widthOverTrail = new ParticleSystem.MinMaxCurve(0.55f, new AnimationCurve(new Keyframe(0, 1f), new Keyframe(1, 0f)));
            tr.colorOverTrail = Grad((0f, new Color(1, 1, 1, 0.55f)), (1f, new Color(1f, 0.7f, 0.5f, 0f)));
            ps.GetComponent<ParticleSystemRenderer>().trailMaterial = FxMat("trail", null, true, 4.2f, 0f);
            ps.Play();

            var rk = Fx("Rocket", mat, 400);
            var rm = rk.main; rm.startSpeed = 0f; rm.startLifetime = Rnd(0.25f, 0.7f); rm.startSize = Rnd(0.10f, 0.28f); rm.gravityModifier = 0.25f; rm.startColor = new Color(1f, 0.75f, 0.42f);
            var rc = rk.colorOverLifetime; rc.enabled = true; rc.color = Grad((0f, Color.white), (1f, new Color(1f, 0.5f, 0.2f, 0f)));
            var rs = rk.shape; rs.enabled = true; rs.shapeType = ParticleSystemShapeType.Sphere; rs.radius = 0.12f;
            rk.Play();

            var lg = new GameObject("Film_SaluteLight").AddComponent<Light>();
            _spawned.Add(lg.gameObject);
            lg.type = LightType.Point; lg.range = Mathf.Max(60f, r * 9f); lg.color = Color.Lerp(a, Color.white, 0.25f); lg.intensity = 0f; lg.shadows = LightShadows.None; lg.transform.position = p;
            _bursts.Add(new Burst { At = at, P = p, R = r, A = a, B = b, N = n, Willow = willow, Stars = ps, Rocket = rk, L = lg });
        }

        /// <summary>Шаг салюта: ракеты, разрывы, отсвет на куполе. Звать из Tick плана.</summary>
        void SaluteTick(Shot sh, float sec, float light)
        {
            var rng = _vox;
            foreach (var b in _bursts)
            {
                float t = sec - b.At;
                if (t > -1.1f && t < 0f)
                {
                    float k = 1f + t / 1.1f, e = 1f - (1f - k) * (1f - k);
                    b.Rocket.transform.position = b.P + new Vector3(Mathf.Sin(k * 5f) * 0.4f, (e - 1f) * 34f, 0f);
                    b.Rocket.Emit(4);
                    b.Risen = true;
                }
                if (t >= 0f && !b.Done)
                {
                    b.Done = true;
                    float drag = b.Willow ? 1.15f : 1.75f;
                    for (int i = 0; i < b.N; i++)
                    {
                        // ровный шар: спираль Фибоначчи с лёгким разбросом
                        float y = 1f - 2f * (i + 0.5f) / b.N, ph = i * 2.39996f, q = Mathf.Sqrt(1f - y * y);
                        var d = new Vector3(Mathf.Cos(ph) * q, y, Mathf.Sin(ph) * q);
                        float sp = b.R * drag * (i % 4 == 0 ? 0.52f : 1f) * (0.93f + 0.12f * (float)rng.NextDouble());
                        var ep = new ParticleSystem.EmitParams
                        {
                            position = b.P, velocity = d * sp, startColor = i % 4 == 0 ? b.B : b.A,
                            startSize = b.R * 0.040f * (0.7f + 0.6f * (float)rng.NextDouble()), startLifetime = (b.Willow ? 2.9f : 1.9f) * (0.75f + 0.45f * (float)rng.NextDouble()),
                        };
                        b.Stars.Emit(ep, 1);
                    }
                    if (sec >= -0.05f) Ev("firework", sec, Mathf.Clamp(b.R / 18f, 0.6f, 1.2f), b.P);
                }
                b.L.intensity = t < 0f ? 0f : light * b.R * Mathf.Exp(-t * 3.1f) * Mathf.Clamp01(t * 14f) * (0.85f + 0.3f * (float)rng.NextDouble());
            }
        }

        // ------------------------------------------------------------------ свет
        /// <summary>Прибор: рисующий, контровой или заполняющий свет на один план.</summary>
        Light Lamp(Vector3 at, Vector3 aim, Color col, float power, float range, float angle = 0f, bool shadow = false)
        {
            var l = new GameObject("Film_Light").AddComponent<Light>();
            _spawned.Add(l.gameObject);
            l.transform.position = at; if ((aim - at).sqrMagnitude > 1e-4f) l.transform.rotation = Quaternion.LookRotation(aim - at);
            l.type = angle > 0f ? LightType.Spot : LightType.Point; if (angle > 0f) { l.spotAngle = angle; l.innerSpotAngle = angle * 0.45f; }
            l.color = col; l.intensity = power; l.range = range; l.shadows = shadow ? LightShadows.Soft : LightShadows.None;
            return l;
        }
        static readonly Color Warm = new(1f, 0.72f, 0.42f), Amber = new(1f, 0.55f, 0.20f), Teal = new(0.35f, 0.80f, 0.95f), Moon = new(0.55f, 0.70f, 1f);
    }
}
