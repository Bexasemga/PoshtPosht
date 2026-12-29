using System.Collections.Generic;
using Posht.Audio;
using Posht.Graphics;
using UnityEngine;

namespace Posht.App
{
    /// <summary>Новогодний салют над площадью: ракета, шар искр с хвостами, отсвет на куполе и доме, хлопок с задержкой по расстоянию.</summary>
    public sealed class Fireworks : StageKit
    {
        sealed class Shell { public Vector3 P; public float At, R; public Color A, B; public bool Done; }

        static readonly Color[] Colors = { new(1f, 0.72f, 0.28f), new(0.3f, 0.95f, 0.85f), new(1f, 0.28f, 0.24f), new(0.72f, 0.42f, 1f), new(0.35f, 0.6f, 1f), new(0.95f, 0.95f, 1f) };

        ParticleSystem _stars, _rocket; Light _light; float _next, _flash; Texture2D _spark;
        readonly List<Shell> _shells = new();
        readonly List<(float at, Vector3 p)> _booms = new();
        public int Fired { get; private set; }

        public static Fireworks Create(Transform square)
        {
            var f = new GameObject("[Fireworks]").AddComponent<Fireworks>();
            f.transform.position = square.position;
            f.Build();
            return f;
        }

        void Build()
        {
            _spark = new Texture2D(64, 64, TextureFormat.RGBA32, true) { name = "T_Spark", wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[64 * 64];
            for (int i = 0; i < px.Length; i++) { float u = (i % 64 + 0.5f) / 32f - 1f, v = (i / 64 + 0.5f) / 32f - 1f, k = Mathf.Clamp01(1f - Mathf.Sqrt(u * u + v * v)); px[i] = new Color32(255, 255, 255, (byte)(255f * k * k)); }
            _spark.SetPixels32(px); _spark.Apply(true, true);
            var mat = FxMat("newyear", _spark, true, 7f, 0f);
            _stars = Fx("Stars", mat, 2600); _stars.transform.SetParent(transform, false);
            var m = _stars.main; m.gravityModifier = 0.11f; m.startSpeed = 0f;
            var lim = _stars.limitVelocityOverLifetime; lim.enabled = true; lim.dampen = 0f; lim.drag = 1.6f; lim.multiplyDragByParticleSize = false; lim.multiplyDragByParticleVelocity = false;
            var c = _stars.colorOverLifetime; c.enabled = true; c.color = Grad((0f, Color.white), (0.55f, new Color(1, 1, 1, 0.95f)), (1f, new Color(1f, 0.6f, 0.4f, 0f)));
            var tr = _stars.trails; tr.enabled = true; tr.mode = ParticleSystemTrailMode.PerParticle; tr.lifetime = 0.24f; tr.minVertexDistance = 0.12f; tr.inheritParticleColor = true;
            tr.widthOverTrail = new ParticleSystem.MinMaxCurve(0.5f, new AnimationCurve(new Keyframe(0, 1f), new Keyframe(1, 0f)));
            _stars.GetComponent<ParticleSystemRenderer>().trailMaterial = FxMat("newyear_trail", _spark, true, 4f, 0f);
            _stars.Play();
            _rocket = Fx("Rocket", mat, 300); _rocket.transform.SetParent(transform, false);
            var rm = _rocket.main; rm.startSpeed = 0f; rm.gravityModifier = 0.25f;
            _rocket.Play();
            _light = new GameObject("Flash").AddComponent<Light>(); _light.transform.SetParent(transform, false);
            _light.type = LightType.Point; _light.range = 130f; _light.shadows = LightShadows.None; _light.intensity = 0f;
        }

        void OnDestroy() { if (_spark) Destroy(_spark); foreach (var m in _fxMats.Values) if (m) Destroy(m); }

        /// <summary>Каждый кадр, пока идёт салют.</summary>
        public void Tick()
        {
            if (Time.time < _next) return;
            _next = Time.time + (Random.value < 0.3f ? 0.35f : 1.1f + 1.6f * Random.value);
            int a = Random.Range(0, Colors.Length);
            _shells.Add(new Shell { P = transform.position + new Vector3(Random.Range(-24f, 24f), Random.Range(44f, 62f), Random.Range(-40f, -14f)), At = Time.time + 1.1f, R = Random.Range(12f, 19f), A = Colors[a], B = Colors[(a + Random.Range(1, Colors.Length)) % Colors.Length] });
            var up = _shells[^1].P; Sound.Play("rocket", new Vector3(up.x, up.y - 34f, up.z));
        }

        void LateUpdate()
        {
            FxLight();
            _flash *= Mathf.Exp(-3.2f * Time.deltaTime); _light.intensity = _flash;
            for (int i = _shells.Count - 1; i >= 0; i--)
            {
                var s = _shells[i]; float t = Time.time - s.At;
                if (t < 0f)
                {
                    float k = 1f + t / 1.1f, e = 1f - (1f - k) * (1f - k);
                    for (int n = 0; n < 3; n++) _rocket.Emit(new ParticleSystem.EmitParams { position = s.P + new Vector3(Mathf.Sin(k * 5f) * 0.4f, (e - 1f) * 36f, 0f) + Random.insideUnitSphere * 0.12f, startSize = 0.1f + 0.18f * Random.value, startLifetime = 0.25f + 0.4f * Random.value, startColor = new Color(1f, 0.75f, 0.42f) }, 1);
                    continue;
                }
                const int N = 170;
                for (int n = 0; n < N; n++)
                {
                    float y = 1f - 2f * (n + 0.5f) / N, ph = n * 2.39996f, q = Mathf.Sqrt(1f - y * y);
                    float sp = s.R * 1.6f * (n % 4 == 0 ? 0.52f : 1f) * (0.93f + 0.12f * Random.value);
                    _stars.Emit(new ParticleSystem.EmitParams { position = s.P, velocity = new Vector3(Mathf.Cos(ph) * q, y, Mathf.Sin(ph) * q) * sp, startColor = n % 4 == 0 ? s.B : s.A, startSize = s.R * 0.04f * (0.7f + 0.6f * Random.value), startLifetime = 1.9f * (0.75f + 0.45f * Random.value) }, 1);
                }
                _light.transform.position = s.P; _light.color = Color.Lerp(s.A, Color.white, 0.25f); _flash = s.R * 9f;
                var cam = Camera.main; if (cam) _booms.Add((Time.time + (cam.transform.position - s.P).magnitude / 340f, s.P));
                _shells.RemoveAt(i); Fired++;
            }
            for (int i = _booms.Count - 1; i >= 0; i--)
                if (Time.time >= _booms[i].at)
                {   // разрыв, следом треск искр, через треть секунды — отклик от купола и домов
                    var p = _booms[i].p; _booms.RemoveAt(i); Sound.Play("burst", p); Soundscape.Later(0.22f, "crackle", p + Vector3.down * 5f, 0.9f); Soundscape.Later(0.36f, "burst", new Vector3(0f, 18f, 30f), 0.22f, 0.86f);
                    if (Random.value < 0.4f) Soundscape.Later(0.9f, Random.value < 0.6f ? "cheer" : "gasp", transform.position + new Vector3(Random.Range(-9f, 9f), 1.5f, 6f), 0.8f);
                }
        }
    }
}
