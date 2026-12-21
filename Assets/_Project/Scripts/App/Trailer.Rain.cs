using System;
using System.Collections.Generic;
using Posht.Graphics;
using UnityEngine;
using UnityEngine.Rendering;

namespace Posht.App
{
    /// <summary>
    /// Трейлер под куполом: ливень через круглое окно. Штатный дождь зала (HallLighting, 220 капель/с, обычное смешивание) в кадре серый
    /// и плоский — здесь он ставится как в кино: тёмный зал (солнце и рассеянный свет приглушены, фонари ярче), холодный прожектор
    /// из окна купола и светящиеся капли на его фоне — сложением, ярче 1, чтобы сработало свечение; замедление; на платформе — мокрый
    /// мрамор с отражениями, круги и брызги. Два плана: rain_top — снизу вверх, на окно; rain — низко над мокрым полом у центральной колонны.
    /// Геометрия (generate_chorsu): окно r≈5 на y 27.3, платформа r 8 с верхом y 0.515 (кайма 0.53), капитель колонны r 1.95 на y 9.6 —
    /// под ней сухо, поэтому дождь падает кольцом r 2.05–4.9.
    /// </summary>
    public sealed partial class Trailer
    {
        const float RainFloor = 0.537f, RainIn = 2.05f, RainOut = 4.9f, OculusY = 27.1f, CapitalY = 9.7f;

        static readonly int GainId = Shader.PropertyToID("_Gain");
        static readonly int HorizonId = Shader.PropertyToID("_PoshtHorizon");

        sealed class RainStage
        {
            public GameObject Root;
            public ParticleSystem Splash, Rings;
            public readonly List<(Material mat, float gain)> Glow = new();   // светящиеся материалы и их яркость в кадре
            public readonly List<Renderer> Off = new();                      // штатный дождь — на время плана выключен
            public readonly List<UnityEngine.Object> Own = new();
            public Light Key;
            public HallLighting Hall;
            public MaterialPropertyBlock Mpb = new();
            public readonly System.Random Rnd = new(5);
            public float Flash, Hits;
            public int LastFrame = -1;
            public float R(float a, float b) => a + (float)Rnd.NextDouble() * (b - a);
        }

        RainStage _rain;

        void BuildRainShots(Func<Shot, Shot> add)
        {
            static Vector3 V(float x, float y, float z) => new(x, y, z);

            // --- вверх, на окно: капли летят из светлого круга на камеру, внизу кадра — капитель
            {
                var sh = add(new Shot { Name = "rain_top", Seconds = 2.8f, Minutes = 14 * 60 + 55, Fov = 58f, FovEnd = 53f, Rain = true, In = "flash", InFrames = 14, Music = 1, Shake = 0.6f,
                    Path = t =>
                    {
                        float s = Soft(t), a = Mathf.LerpUnclamped(221f, 238f, s) * Mathf.Deg2Rad;
                        return (V(Mathf.Sin(a) * 3.95f, Mathf.LerpUnclamped(4.8f, 5.25f, s), Mathf.Cos(a) * 3.95f), V(0f, 26f, 0f));
                    } });
                sh.Setup = () => _rain = StageRain(true);
                sh.Tick = (sec, i) => { if (i == -4) SlowMo(T("rain.slowTop", 0.55f)); };
                sh.Late = i => RainLight(_rain, true);
                sh.Cleanup = EndRain;
                sh.Cue(-0.1f, (au, at, g) => au.Thunder(at, g), 0.85f);
            }

            // --- у самого пола: столб дождя вокруг мраморной колонны, фонари отражаются в воде; молния на полутора секундах
            {
                var sh = add(new Shot { Name = "rain", Caption = "ДОЖДЬ ПОД КУПОЛОМ", Seconds = 4.4f, Minutes = 14 * 60 + 56, Fov = 42f, FovEnd = 38f, Rain = true, In = "dissolve", InFrames = 10, Music = 1, Shake = 0.5f,
                    Clear = new ClearRule { Near = 4f, Walkers = 11f, Spot = V(0f, 0.5f, 0f), SpotR = 5.4f },
                    Path = t => Dolly(t, V(0.9f, 1.02f, -7f), V(-0.55f, 1.08f, -6.2f), V(0f, 1.45f, 0f), V(0f, 1.62f, 0f)) });
                const float strike = 1.5f;
                sh.Setup = () => _rain = StageRain(false);
                sh.Tick = (sec, i) =>
                {
                    if (i == -10) SlowMo(T("rain.slow", 0.42f));
                    // молния: удар и слабый повтор
                    float F(float at, float k) => sec < at ? 0f : k * Mathf.Exp(-(sec - at) / 0.1f);
                    if (_rain != null) _rain.Flash = Mathf.Max(F(strike, 1f), F(strike + 0.2f, 0.55f));
                    RainHits(_rain, Time.deltaTime);
                };
                sh.Late = i => RainLight(_rain, false);
                sh.Cleanup = EndRain;
                sh.Cue(strike + 0.12f, (au, at, g) => au.Thunder(at, g), 0.7f);
            }
        }

        /// <summary>Замедление плана: физика — с тем же числом шагов на кадр. 1 — вернуть.</summary>
        static void SlowMo(float k) { Time.timeScale = k; Time.fixedDeltaTime = k / 60f; }

        RainStage StageRain(bool top)
        {
            if (!_atm || !_atm.rainMat) { _log.AppendLine("дождь: нет материала капель (Atmosphere.rainMat)"); return null; }
            var st = new RainStage { Root = new GameObject("TrailerRain"), Hall = FindAnyObjectByType<HallLighting>() };
            _spawned.Add(st.Root);

            var streak = GlowMat(st, null, T(top ? "rain.gainTop" : "rain.gain", top ? 2.1f : 2.6f));
            var cool = new Color(0.74f, 0.87f, 1f);
            if (top)
            {
                RainColumn(st, "Drops", streak, RainIn, RainOut, OculusY, RainFloor, 10f, T("rain.rateTop", 2600f), new Vector2(0.008f, 0.018f), new Vector2(0.5f, 0.9f), Sparkle(cool, 0.12f, 0.4f, 1f));
                RainColumn(st, "DropsCore", streak, 0f, RainIn, OculusY, CapitalY, 10f, T("rain.rateTop", 2600f) * 0.2f, new Vector2(0.008f, 0.018f), new Vector2(0.5f, 0.9f), Sparkle(cool, 0.12f, 0.4f, 1f));
            }
            else
            {
                RainColumn(st, "Drops", streak, RainIn, RainOut, 8.6f, RainFloor, 9f, T("rain.rate", 4000f), new Vector2(0.005f, 0.012f), new Vector2(0.26f, 0.52f), Sparkle(cool, 0.1f, 0.38f, 1f));
                // у фонарей беседки капли ловят тёплый свет
                RainColumn(st, "DropsWarm", streak, 3.6f, RainOut, 6.2f, RainFloor, 9f, T("rain.warm", 650f), new Vector2(0.005f, 0.012f), new Vector2(0.26f, 0.52f), Sparkle(new Color(1f, 0.72f, 0.4f), 0.15f, 0.5f, 1f));
                BuildSplashes(st);
                BuildWetFloor(st);
            }

            // холодный прожектор из окна: капитель даёт тень, свет ложится кольцом — туда же, куда падает дождь
            var key = new GameObject("TrailerRainKey").AddComponent<Light>();
            key.transform.SetParent(st.Root.transform, false);
            key.transform.SetPositionAndRotation(new Vector3(0f, OculusY - 0.4f, 0f), Quaternion.Euler(90f, 0f, 0f));
            key.type = LightType.Spot;
            key.spotAngle = 27f; key.innerSpotAngle = 17f;
            key.range = 34f;
            key.color = new Color(0.7f, 0.84f, 1f);
            key.shadows = LightShadows.Soft;
            key.shadowStrength = 0.9f;
            st.Key = key;

            // штатные капли: дождь у камеры (в зале ему неоткуда взяться) и столб HallLighting
            if (_atm.RainFx) st.Off.Add(_atm.RainFx.GetComponent<Renderer>());
            if (st.Hall) foreach (var ps in st.Hall.GetComponentsInChildren<ParticleSystem>(true)) if (ps.name == "FX_OculusRain") st.Off.Add(ps.GetComponent<Renderer>());
            // веера и ореолы солнечных лучей из боковых окон в грозу — просто серые пятна на тёмном своде
            if (st.Hall && st.Hall.wins != null) foreach (var w in st.Hall.wins) { st.Off.Add(w.fanR); st.Off.Add(w.glowR); st.Off.Add(w.patchR); }
            st.Off.RemoveAll(r => !r || !r.enabled);
            foreach (var r in st.Off) r.enabled = false;
            _log.AppendLine($"дождь ({(top ? "вверх" : "у пола")}): фонарей зала {(st.Hall && st.Hall.lanternLights != null ? st.Hall.lanternLights.Length : 0)}, штатных капель выключено {st.Off.Count}");
            return st;
        }

        void EndRain()
        {
            SlowMo(1f);
            TrailerLook.GradeOff();
            if (_rain == null) return;
            foreach (var r in _rain.Off) if (r) r.enabled = true;
            foreach (var o in _rain.Own) if (o) Destroy(o);
            _rain = null;
        }

        /// <summary>
        /// Свет плана — перед самым рендером: DayCycle, NightLights и HallLighting каждый кадр пишут своё. Солнце и рассеянный свет умножаются
        /// (их переписывают каждый кадр), фонари и столб света из окна — абсолютные (их обновляют реже, множитель накапливался бы).
        /// </summary>
        void RainLight(RainStage st, bool top)
        {
            if (st == null || st.LastFrame == Time.frameCount) return;
            st.LastFrame = Time.frameCount;
            float fl = st.Flash;
            var hz = Shader.GetGlobalVector(HorizonId);
            float lf = Mathf.Max(0.08f, (hz.x + hz.y + hz.z) / 3f * 0.9f + 0.1f);      // множитель света в SoftParticle при _Lit 0
            foreach (var (mat, gain) in st.Glow) mat.SetFloat(GainId, gain * (1f + 1.6f * fl) / lf);
            if (_day && _day.Sun) _day.Sun.intensity *= T("rain.sun", 0.25f);
            float amb = T("rain.amb", 0.42f) * (1f + 0.9f * fl);
            RenderSettings.ambientSkyColor *= amb;
            RenderSettings.ambientEquatorColor *= amb;
            RenderSettings.ambientGroundColor *= amb;
            if (st.Key) st.Key.intensity = T("rain.key", 950f) * (1f + 3.5f * fl);
            var h = st.Hall;
            if (h)
            {
                float lamp = T("rain.lamp", 1.25f);
                if (h.lanternLights != null)
                    for (int i = 0; i < h.lanternLights.Length; i++)
                    {
                        var l = h.lanternLights[i];
                        if (!l) continue;
                        l.enabled = true;
                        l.intensity = (h.lanternBase != null && i < h.lanternBase.Length ? h.lanternBase[i] : 1.5f) * lamp;
                    }
                if (h.oculus)
                {
                    h.oculus.GetPropertyBlock(st.Mpb);
                    float lit = 0.6f, s = 0f;
                    var sc = Shader.GetGlobalVector("_PoshtSunColor"); s = (sc.x + sc.y + sc.z) / 3f;
                    float lo = Mathf.Max(0.08f, Mathf.Lerp((hz.x + hz.y + hz.z) / 3f * 0.9f + 0.1f, s * 0.75f + (hz.x + hz.y + hz.z) / 3f * 0.35f, lit));
                    st.Mpb.SetFloat(GainId, (top ? T("rain.shaftTop", 0.8f) : T("rain.shaft", 1.8f)) * (1f + 2f * fl) / lo);
                    st.Mpb.SetColor("_Tint", new Color(0.66f, 0.82f, 1f));
                    h.oculus.SetPropertyBlock(st.Mpb);
                }
            }
            TrailerLook.Grade(T(top ? "rain.evTop" : "rain.ev", -0.15f) + 0.55f * fl, T("rain.contrast", 16f), T("rain.sat", 6f), new Color(0.95f, 0.98f, 1f), T("rain.bloom", 1.5f));
        }

        // ------------------------------------------------------------------ капли
        /// <summary>Светящийся материал: шейдер SoftParticle сложением (у штатного M_Rain — обычное смешивание, оттого капли серые).</summary>
        Material GlowMat(RainStage st, Texture2D tex, float gain)
        {
            var m = new Material(_atm.rainMat) { name = "TrailerRainGlow" };
            if (tex) m.SetTexture("_MainTex", tex);
            m.SetFloat("_SrcBlend", 1f);
            m.SetFloat("_DstBlend", 1f);
            m.SetFloat("_Lit", 0f);
            m.SetFloat("_SunBoost", 0f);
            st.Glow.Add((m, gain));
            st.Own.Add(m);
            return m;
        }

        /// <summary>Большинство капель тусклые, каждая десятая — искра: дождь читается глубиной, а не сеткой одинаковых штрихов.</summary>
        static ParticleSystem.MinMaxGradient Sparkle(Color c, float dim, float mid, float max)
        {
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(c, 0f), new GradientColorKey(c, 0.85f), new GradientColorKey(Color.Lerp(c, Color.white, 0.6f), 1f) },
                      new[] { new GradientAlphaKey(dim, 0f), new GradientAlphaKey(mid, 0.8f), new GradientAlphaKey(max, 0.95f), new GradientAlphaKey(max, 1f) });
            return new ParticleSystem.MinMaxGradient(g) { mode = ParticleSystemGradientMode.RandomColor };
        }

        ParticleSystem NewParticles(RainStage st, string name, Material mat, int max)
        {
            var go = new GameObject(name);
            go.transform.SetParent(st.Root.transform, false);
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

        void RainColumn(RainStage st, string name, Material mat, float r0, float r1, float yTop, float yEnd, float speed, float rate, Vector2 width, Vector2 length, ParticleSystem.MinMaxGradient color)
        {
            float life = (yTop - yEnd) / speed;
            var ps = NewParticles(st, name, mat, Mathf.CeilToInt(rate * life * 1.15f) + 64);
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
        }

        // ------------------------------------------------------------------ пол: круги, брызги, вода
        void BuildSplashes(RainStage st)
        {
            var ring = RippleTexture();
            st.Own.Add(ring);
            st.Rings = NewParticles(st, "Ripples", GlowMat(st, ring, T("rain.ringGain", 0.5f)), 3000);
            var size = st.Rings.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.08f, 0f, 2.6f), new Keyframe(1f, 1f, 0.35f, 0f)));
            var col = st.Rings.colorOverLifetime;
            col.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                      new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.55f, 0.4f), new GradientAlphaKey(0f, 1f) });
            col.color = g;
            var rr = st.Rings.GetComponent<ParticleSystemRenderer>();
            rr.renderMode = ParticleSystemRenderMode.HorizontalBillboard;
            var em = st.Rings.emission; em.enabled = false;
            st.Rings.Play();

            st.Splash = NewParticles(st, "Splashes", GlowMat(st, null, T("rain.splashGain", 2.2f)), 4000);
            var main = st.Splash.main;
            main.gravityModifier = 1f;
            em = st.Splash.emission; em.enabled = false;
            var sr = st.Splash.GetComponent<ParticleSystemRenderer>();
            sr.renderMode = ParticleSystemRenderMode.Stretch;
            sr.lengthScale = 1.3f;
            sr.velocityScale = 0.012f;
            st.Splash.Play();
        }

        /// <summary>Удары капель о платформу за шаг: круг на воде и «корона» из 4–7 брызг, которые падают обратно.</summary>
        void RainHits(RainStage st, float dt)
        {
            if (st == null || !st.Rings) return;
            st.Hits += T("rain.hits", 640f) * dt;
            var ring = new ParticleSystem.EmitParams();
            var drop = new ParticleSystem.EmitParams();
            for (; st.Hits >= 1f; st.Hits -= 1f)
            {
                float a = st.R(0f, Mathf.PI * 2f), r = Mathf.Sqrt(st.R(RainIn * RainIn, RainOut * RainOut));
                var p = new Vector3(Mathf.Sin(a) * r, RainFloor + 0.004f, Mathf.Cos(a) * r);
                ring.position = p;
                ring.velocity = Vector3.zero;
                ring.startSize = st.R(0.16f, 0.4f);
                ring.startLifetime = st.R(0.45f, 0.75f);
                ring.startColor = new Color(0.78f, 0.89f, 1f, st.R(0.3f, 1f));
                st.Rings.Emit(ring, 1);
                int n = st.Rnd.Next(4, 8);
                float power = st.R(0.7f, 1.15f);
                for (int k = 0; k < n; k++)
                {
                    float b = (k + st.R(-0.3f, 0.3f)) / n * Mathf.PI * 2f, up = st.R(1.05f, 1.9f) * power, side = st.R(0.3f, 0.75f) * power;
                    drop.position = p;
                    drop.velocity = new Vector3(Mathf.Sin(b) * side, up, Mathf.Cos(b) * side);
                    drop.startLifetime = 2f * up / 9.81f * 0.96f;
                    drop.startSize = st.R(0.005f, 0.011f);
                    drop.startColor = new Color(0.82f, 0.92f, 1f, st.R(0.35f, 1f));
                    st.Splash.Emit(drop, 1);
                }
            }
        }

        /// <summary>
        /// Мокрый пол: диск с материалом луж зала. Радиус в шейдере лужи берётся из UV: pool ≤ 0.5 — сплошная вода с отражениями,
        /// 0.55–0.65 — шум шейдера разбивает её на разливы и просто мокрый камень (белый мрамор спорил с дождём); к краю платформы вода сходит.
        /// </summary>
        void BuildWetFloor(RainStage st)
        {
            var holder = GameObject.Find("Hall_Puddles");
            var src = holder ? holder.GetComponentInChildren<MeshRenderer>(true) : null;
            if (!src) { _log.AppendLine("дождь: нет материала луж (Hall_Puddles) — пол сухой"); return; }
            var mat = new Material(src.sharedMaterial) { name = "TrailerRainFloor" };
            mat.SetColor("_Water", new Color(0.018f, 0.026f, 0.034f, 1f));
            mat.SetColor("_Wet", new Color(0.085f, 0.09f, 0.1f, T("rain.wetA", 0.82f)));
            float pool = T("rain.pool", 0.5f);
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
                    uv.Add(Vector2.one * 0.5f + d * (0.5f * edge[k] * 1.15f));       // 1.15 — разлив луж при _PoshtWet = 1
                }
            for (int k = 0; k + 1 < rad.Length; k++)
                for (int s = 0; s < seg; s++)
                {
                    int a = k * (seg + 1) + s, b = a + seg + 1;
                    tri.AddRange(new[] { a, b, b + 1, a, b + 1, a + 1 });
                }
            var mesh = new Mesh { name = "TrailerRainFloor" };
            mesh.SetVertices(v); mesh.SetUVs(0, uv); mesh.SetTriangles(tri, 0);
            mesh.RecalculateNormals(); mesh.RecalculateBounds();
            var go = new GameObject("WetFloor", typeof(MeshFilter), typeof(MeshRenderer));
            go.transform.SetParent(st.Root.transform, false);
            go.transform.position = new Vector3(0f, RainFloor, 0f);
            go.GetComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.GetComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
            st.Own.Add(mat); st.Own.Add(mesh);
        }

        /// <summary>Круг на воде: яркий гребень и слабый второй внутри.</summary>
        static Texture2D RippleTexture()
        {
            const int n = 128;
            var t = new Texture2D(n, n, TextureFormat.RGBA32, true, true) { name = "TrailerRipple", wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float r = new Vector2(x + 0.5f - n * 0.5f, y + 0.5f - n * 0.5f).magnitude / (n * 0.5f);
                    float a = Mathf.Exp(-Mathf.Pow((r - 0.84f) / 0.055f, 2f)) + 0.35f * Mathf.Exp(-Mathf.Pow((r - 0.55f) / 0.05f, 2f));
                    px[y * n + x] = new Color32(255, 255, 255, (byte)(Mathf.Clamp01(a) * 255f));
                }
            t.SetPixels32(px);
            t.Apply(true, true);
            return t;
        }
    }
}
