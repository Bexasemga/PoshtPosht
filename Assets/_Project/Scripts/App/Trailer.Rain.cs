using System;
using System.Collections.Generic;
using Posht.Graphics;
using UnityEngine;
using UnityEngine.Rendering;

namespace Posht.App
{
    /// <summary>
    /// Трейлер под куполом: ливень через круглое окно. Капли, брызги и мокрый пол — из <see cref="OculusRain"/> (он же идёт в игре),
    /// здесь они ставятся как в кино: тёмный зал (солнце и рассеянный свет приглушены, фонари ярче), холодный прожектор
    /// из окна купола и светящиеся капли на его фоне — сложением, ярче 1, чтобы сработало свечение; замедление; на платформе — мокрый
    /// мрамор с отражениями, круги и брызги. Два плана: rain_top — снизу вверх, на окно; rain — низко над мокрым полом у центральной колонны.
    /// Геометрия (generate_chorsu): окно r≈5 на y 27.3, платформа r 8 с верхом y 0.515 (кайма 0.53), капитель колонны r 1.95 на y 9.6 —
    /// под ней сухо, поэтому дождь падает кольцом r 2.05–4.9.
    /// </summary>
    public sealed partial class Trailer
    {
        const float RainFloor = OculusRain.FloorY, RainIn = OculusRain.InnerR, RainOut = OculusRain.OuterR, OculusY = OculusRain.TopY, CapitalY = OculusRain.CapitalY;

        static readonly int GainId = Shader.PropertyToID("_Gain");
        static readonly int HorizonId = Shader.PropertyToID("_PoshtHorizon");

        sealed class RainStage
        {
            public GameObject Root;
            public OculusRain.Hits Hits;
            public readonly List<(Material mat, float gain)> Glow = new();   // светящиеся материалы и их яркость в кадре
            public readonly List<Renderer> Off = new();                      // штатный дождь — на время плана выключен
            public readonly List<UnityEngine.Object> Own = new();
            public Light Key;
            public HallLighting Hall;
            public OculusRain Game;
            public MaterialPropertyBlock Mpb = new();
            public float Flash;
            public int LastFrame = -1;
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
                    _rain?.Hits?.Tick(T("rain.hits", 640f), Time.deltaTime);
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
                OculusRain.Column(st.Root.transform, "Drops", streak, RainIn, RainOut, OculusY, RainFloor, 10f, T("rain.rateTop", 2600f), new Vector2(0.008f, 0.018f), new Vector2(0.5f, 0.9f), OculusRain.Sparkle(cool, 0.12f, 0.4f, 1f));
                OculusRain.Column(st.Root.transform, "DropsCore", streak, 0f, RainIn, OculusY, CapitalY, 10f, T("rain.rateTop", 2600f) * 0.2f, new Vector2(0.008f, 0.018f), new Vector2(0.5f, 0.9f), OculusRain.Sparkle(cool, 0.12f, 0.4f, 1f));
            }
            else
            {
                OculusRain.Column(st.Root.transform, "Drops", streak, RainIn, RainOut, 8.6f, RainFloor, 9f, T("rain.rate", 4000f), new Vector2(0.005f, 0.012f), new Vector2(0.26f, 0.52f), OculusRain.Sparkle(cool, 0.1f, 0.38f, 1f));
                // у фонарей беседки капли ловят тёплый свет
                OculusRain.Column(st.Root.transform, "DropsWarm", streak, 3.6f, RainOut, 6.2f, RainFloor, 9f, T("rain.warm", 650f), new Vector2(0.005f, 0.012f), new Vector2(0.26f, 0.52f), OculusRain.Sparkle(new Color(1f, 0.72f, 0.4f), 0.15f, 0.5f, 1f));
                st.Hits = new OculusRain.Hits(st.Root.transform, GlowMat(st, OculusRain.Ripple(), T("rain.ringGain", 0.5f)), GlowMat(st, null, T("rain.splashGain", 2.2f)));
                RainWetFloor(st);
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

            // штатный столб дождя (OculusRain) на время плана выключаем: у плана свои капли, свет и мокрый пол
            st.Game = st.Hall ? st.Hall.GetComponentInChildren<OculusRain>(true) : null;
            if (st.Game) st.Game.gameObject.SetActive(false);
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
            if (_rain.Game) _rain.Game.gameObject.SetActive(true);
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
            float lf = OculusRain.Light0();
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
        Material GlowMat(RainStage st, Texture2D tex, float gain)
        {
            var m = OculusRain.Glow(_atm.rainMat, tex);
            st.Glow.Add((m, gain));
            st.Own.Add(m);
            return m;
        }

        void RainWetFloor(RainStage st)
        {
            var holder = GameObject.Find("Hall_Puddles");
            var src = holder ? holder.GetComponentInChildren<MeshRenderer>(true) : null;
            if (!src) { _log.AppendLine("дождь: нет материала луж (Hall_Puddles) — пол сухой"); return; }
            OculusRain.WetFloor(st.Root.transform, src.sharedMaterial, T("rain.pool", 0.5f), T("rain.wetA", 0.82f), out var mat, out var mesh);
            st.Own.Add(mat); st.Own.Add(mesh);
        }
    }
}
