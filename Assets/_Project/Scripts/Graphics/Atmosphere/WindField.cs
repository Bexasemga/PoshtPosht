using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Posht.Graphics
{
    /// <summary>
    /// Ветер, пыль и туман Чорсу по <see cref="Weather"/>: глобалы для навесов, листвы и травы (_PoshtWind), туман и пыль в воздухе
    /// (<see cref="GroundMistFeature"/>), позёмка у ног — летом пыльная, зимой снежная, — пыльный вихрь, который бежит по площади,
    /// и качание подвесных гирлянд и фонарей: они поворачиваются вокруг линии подвеса, как маятник. Создаёт и ведёт <see cref="Atmosphere"/>.
    /// </summary>
    public sealed class WindField : MonoBehaviour
    {
        static readonly int WindId = Shader.PropertyToID("_PoshtWind"), MistId = Shader.PropertyToID("_PoshtMist"),
            MistColor = Shader.PropertyToID("_PoshtMistColor"), DustColor = Shader.PropertyToID("_PoshtDustColor"), BowId = Shader.PropertyToID("_PoshtRainbow");
        public static readonly Vector3 Dir = new(0.9f, 0f, 0.43f);

        struct Swing { public Transform t; public Quaternion rest; public Vector3 axis; public float phase, gain, speed; }

        readonly List<Swing> _swings = new();
        RoofMap _roofs;
        ParticleSystem _drift, _devil;
        float _acc, _devilAcc, _devilNext = 14f, _devilLeft, _metres, _side;
        Vector3 _devilAt;
        uint _seed = 7654321;
        bool _tierOn = true;

        public int Swinging => _swings.Count;

        public static WindField Create(Transform parent, RoofMap roofs, Material soft)
        {
            var w = new GameObject("WindField").AddComponent<WindField>();
            w.transform.SetParent(parent, false);
            w._roofs = roofs;
            if (soft)
            {
                w._drift = Layer(w.transform, "FX_GroundDrift", soft, 420, 0.5f);
                w._devil = Layer(w.transform, "FX_DustDevil", soft, 520, 0.12f);
            }
            return w;
        }

        /// <summary>Подвесной предмет: axis — линия подвеса в его осях (у гирлянды — от конца к концу).</summary>
        public void Hang(Transform t, Vector3 axis, float gain)
        {
            float len = Mathf.Max(0.3f, gain);
            _swings.Add(new Swing { t = t, rest = t.localRotation, axis = axis, phase = t.position.x * 0.37f + t.position.z * 0.71f, gain = gain, speed = 2.6f / Mathf.Sqrt(len) });
        }

        public void SetTier(int t) => _tierOn = t >= 1;

        void OnDestroy()
        {
            GroundMistFeature.RuntimeEnabled = false;
            Shader.SetGlobalVector(WindId, Vector4.zero); Shader.SetGlobalVector(MistId, Vector4.zero); Shader.SetGlobalVector(BowId, Vector4.zero);
        }

        public void Tick(Camera cam, Weather w, DayCycle day, float indoor)
        {
            float dt = Mathf.Min(Time.deltaTime, 0.05f), night = day ? day.Night : 0f;
            Shader.SetGlobalVector(WindId, new Vector4(w.WindGain, w.Gust, Dir.x, Dir.z));
            _metres += dt * (0.6f + 3.2f * w.Dust + 1.6f * w.Gust);
            var s = Seasons.Weights;
            Shader.SetGlobalVector(MistId, new Vector4(w.Mist, w.Dust, Mathf.Lerp(2.6f, 5f, w.Dust), _metres));
            var amb = RenderSettings.ambientSkyColor.linear * 0.75f + RenderSettings.ambientEquatorColor.linear * 0.5f;
            var mist = Color.Lerp(amb, RenderSettings.fogColor.linear, 0.5f) * 1.15f; mist.a = 0.9f;
            // цвета: рассеянная часть уже внутри, солнце добавляет шейдер
            Shader.SetGlobalVector(MistColor, new Vector4(mist.r, mist.g, mist.b, 0.9f));
            var tan = Color.Lerp(new Color(0.62f, 0.47f, 0.30f), new Color(0.86f, 0.9f, 0.96f), s.w);
            float lum = Mathf.Max(0.02f, mist.grayscale * 1.5f);
            Shader.SetGlobalVector(DustColor, new Vector4(tan.r * lum, tan.g * lum, tan.b * lum, 1f));
            GroundMistFeature.RuntimeEnabled = _tierOn && (w.Mist > 0.01f || w.Dust > 0.01f) && indoor < 0.98f;

            // радуга — напротив солнца. Настоящая при высоком солнце лежит под горизонтом, поэтому центр дуги не опускаем ниже −16°
            var sd = day && day.Sun ? -day.Sun.transform.forward : Vector3.up;
            float el = Mathf.Clamp(Mathf.Asin(Mathf.Clamp(sd.y, -1f, 1f)) * Mathf.Rad2Deg, 2f, 16f) * Mathf.Deg2Rad;
            var flat = new Vector2(-sd.x, -sd.z).normalized;
            Shader.SetGlobalVector(BowId, new Vector4(flat.x * Mathf.Cos(el), -Mathf.Sin(el), flat.y * Mathf.Cos(el), w.Rainbow * (1f - night)));

            float t = Time.time, force = 1f + w.WindGain;
            var cp = cam.transform.position;
            for (int i = _swings.Count - 1; i >= 0; i--)
            {
                var g = _swings[i];
                if (!g.t) { _swings.RemoveAt(i); continue; }
                if ((g.t.position - cp).sqrMagnitude > 60f * 60f) continue;
                float lean = w.Gust * 11f, a = Mathf.Sin(t * g.speed + g.phase) * (1.6f * force + 7f * w.Gust) + Mathf.Sin(t * g.speed * 1.73f + g.phase * 2f) * 1.1f * force + lean;
                g.t.localRotation = g.rest * Quaternion.AngleAxis(a * g.gain, g.axis);
            }
            if (_roofs == null || !_roofs.Ready || !_drift) return;
            Drift(cam, cp, w, s, dt);
            Devil(cp, w, s, dt, night);
        }

        void Drift(Camera cam, Vector3 cp, Weather w, Vector4 s, float dt)
        {
            float dry = Mathf.Clamp01(1f - w.Wet * 2f) * (1f - w.Rain), k = Mathf.Max(w.Dust * 0.8f, w.Gust * (s.w > 0.5f ? 1f : 0.55f)) * dry;
            if (k < 0.05f || cp.y > 14f) return;
            var f = cam.transform.forward; float yaw = Mathf.Atan2(f.x, f.z);
            var tint = s.w > 0.5f ? new Color(0.93f, 0.96f, 1f) : new Color(0.80f, 0.66f, 0.48f);
            for (_acc += dt * 65f * k; _acc >= 1f; _acc -= 1f)
            {
                float a = yaw + (R() - 0.5f) * 1.9f, r = 3f + 24f * R();
                float x = cp.x + Mathf.Sin(a) * r, z = cp.z + Mathf.Cos(a) * r;
                if (_roofs.Height(x, z) > 0.4f || new Vector2(x, z).magnitude < 39f) continue;
                float v = 3.2f + 3.2f * R();
                _drift.Emit(new ParticleSystem.EmitParams
                {
                    position = new Vector3(x, 0.10f + 0.35f * R() * R(), z), velocity = Dir * v + Vector3.up * (0.1f + 0.25f * R()),
                    startLifetime = 1.1f + 1.1f * R(), startSize = 0.7f + 1.5f * R(), rotation = R() * 360f, angularVelocity = (R() - 0.5f) * 50f,
                    startColor = new Color(tint.r, tint.g, tint.b, (0.10f + 0.13f * R()) * Mathf.Clamp01(k * 1.4f))
                }, 1);
            }
        }

        /// <summary>Пыльный вихрь: рождается на открытом месте впереди камеры, идёт по ветру змейкой и рассыпается.</summary>
        void Devil(Vector3 cp, Weather w, Vector4 s, float dt, float night)
        {
            if (_devilLeft <= 0f)
            {
                _devilNext -= dt * (w.Dust > 0.35f ? 1f : 0f);
                if (_devilNext > 0f || night > 0.2f || s.w > 0.5f) return;
                for (int k = 0; k < 10; k++)
                {
                    float a = R() * 6.283f, r = 13f + 9f * R();
                    var p = new Vector3(cp.x + Mathf.Sin(a) * r, 0f, cp.z + Mathf.Cos(a) * r) - Dir * 6f;
                    if (_roofs.Height(p.x, p.z) > 0.3f || new Vector2(p.x, p.z).magnitude < 44f) continue;
                    _devilAt = p; _devilLeft = 7.5f; _side = R() * 6f; _devilNext = 16f + 14f * R();
                    break;
                }
                if (_devilLeft <= 0f) { _devilNext = 2f; return; }
            }
            _devilLeft -= dt;
            var cross = new Vector3(-Dir.z, 0f, Dir.x);
            _devilAt += (Dir * 1.9f + cross * (Mathf.Sin(Time.time * 1.1f + _side) * 1.1f)) * dt;
            if (_roofs.Height(_devilAt.x, _devilAt.z) > 0.5f || new Vector2(_devilAt.x, _devilAt.z).magnitude < 41f) { _devilLeft = 0f; return; }
            float grow = Mathf.Clamp01(_devilLeft * 0.8f) * Mathf.Clamp01((7.5f - _devilLeft) * 0.7f);
            for (_devilAcc += dt * 95f * grow; _devilAcc >= 1f; _devilAcc -= 1f)
            {
                float h = R(); h *= h; float a = R() * 6.283f, rad = 0.12f + 0.75f * h, spin = 4.6f - 1.8f * h;
                var rd = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                _devil.Emit(new ParticleSystem.EmitParams
                {
                    position = _devilAt + rd * rad + Vector3.up * (0.05f + 3.6f * h), velocity = new Vector3(-rd.z, 0f, rd.x) * spin * rad + Vector3.up * (1.1f + 0.6f * R()) + Dir * 1.9f,
                    startLifetime = 0.6f + 0.5f * R(), startSize = 0.22f + 0.65f * h + 0.2f * R(), rotation = R() * 360f, angularVelocity = 160f,
                    startColor = new Color(0.74f, 0.60f, 0.43f, 0.12f + 0.16f * (1f - h))
                }, 1);
            }
        }

        float R() { _seed ^= _seed << 13; _seed ^= _seed >> 17; _seed ^= _seed << 5; return (_seed & 0xFFFFFF) * (1f / 16777216f); }

        static ParticleSystem Layer(Transform parent, string name, Material mat, int max, float swirl)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main; main.playOnAwake = false; main.loop = true; main.startSpeed = 0f; main.maxParticles = max; main.simulationSpace = ParticleSystemSimulationSpace.World;
            var em = ps.emission; em.enabled = false;
            var sh = ps.shape; sh.enabled = false;
            var n = ps.noise; n.enabled = true; n.strength = swirl; n.frequency = 0.5f; n.scrollSpeed = 0.4f; n.octaveCount = 1;
            var size = ps.sizeOverLifetime; size.enabled = true; size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 0.6f, 1f, 1.7f));
            var col = ps.colorOverLifetime; col.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.25f), new GradientAlphaKey(0.8f, 0.6f), new GradientAlphaKey(0f, 1f) });
            col.color = g;
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = mat; r.renderMode = ParticleSystemRenderMode.Billboard; r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false; r.maxParticleSize = 0.6f;
            r.sortMode = ParticleSystemSortMode.OldestInFront;
            ps.Play();
            return ps;
        }
    }
}
