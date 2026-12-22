using UnityEngine;

namespace Posht.App
{
    /// <summary>Звон наковальни, стук киянки, удар по мячу и искры — кодом, без файлов.</summary>
    static class CraftSynth
    {
        const int Rate = 22050;
        static AudioClip _anvil, _mallet, _ball;
        static Material _spark;

        public static AudioClip Anvil => _anvil ? _anvil : _anvil = Make("anvil", 0.9f, (t, noise) =>
            Mathf.Sin(6.2832f * 1480f * t) * 0.5f * Mathf.Exp(-t * 6f) + Mathf.Sin(6.2832f * 2390f * t) * 0.42f * Mathf.Exp(-t * 8f)
            + Mathf.Sin(6.2832f * 3710f * t) * 0.3f * Mathf.Exp(-t * 12f) + Mathf.Sin(6.2832f * 5230f * t) * 0.18f * Mathf.Exp(-t * 18f)
            + Mathf.Sin(6.2832f * 210f * t) * 0.5f * Mathf.Exp(-t * 45f) + noise * 0.5f * Mathf.Exp(-t * 160f));

        public static AudioClip Mallet => _mallet ? _mallet : _mallet = Make("mallet", 0.18f, (t, noise) =>
            Mathf.Sin(6.2832f * (320f + 180f * Mathf.Exp(-t * 60f)) * t) * 0.7f * Mathf.Exp(-t * 42f) + noise * 0.4f * Mathf.Exp(-t * 110f));

        public static AudioClip Ball => _ball ? _ball : _ball = Make("ball", 0.17f, (t, noise) =>
            Mathf.Sin(6.2832f * (92f + 110f * Mathf.Exp(-t * 55f)) * t) * 0.9f * Mathf.Exp(-t * 24f) + noise * 0.28f * Mathf.Exp(-t * 130f));

        static AudioClip Make(string name, float len, System.Func<float, float, float> f)
        {
            int n = (int)(len * Rate);
            var d = new float[n];
            var r = new System.Random(name.Length);
            float peak = 0.01f;
            for (int i = 0; i < n; i++) { d[i] = f(i / (float)Rate, (float)r.NextDouble() * 2f - 1f); peak = Mathf.Max(peak, Mathf.Abs(d[i])); }
            int fade = Rate / 100;
            for (int i = 0; i < n; i++) d[i] *= 0.85f / peak * Mathf.Clamp01((n - i) / (float)fade);
            var c = AudioClip.Create("craft_" + name, n, 1, Rate, false); c.SetData(d, 0);
            return c;
        }

        /// <summary>Искры из-под молота: короткие, тяжёлые, светятся (материал пылинок зала, свой оранжевый экземпляр).</summary>
        public static ParticleSystem Sparks(Transform at)
        {
            var src = Resources.Load<Material>("Atmos/M_GlowMote");
            if (!src) return null;
            if (!_spark)
            {
                _spark = new Material(src) { name = "M_ForgeSpark" };
                _spark.SetColor("_Color", new Color(9f, 3.6f, 0.9f, 1f)); _spark.SetFloat("_Amb", 1f);
            }
            var go = new GameObject("Sparks");
            go.transform.SetParent(at, false);
            go.transform.rotation = Quaternion.LookRotation(Vector3.up);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var m = ps.main;
            m.loop = false; m.playOnAwake = false; m.simulationSpace = ParticleSystemSimulationSpace.World; m.maxParticles = 120;
            m.startLifetime = new ParticleSystem.MinMaxCurve(0.22f, 0.6f); m.startSpeed = new ParticleSystem.MinMaxCurve(1.6f, 4.2f);
            m.startSize = new ParticleSystem.MinMaxCurve(0.012f, 0.03f); m.gravityModifier = 0.9f;
            m.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.9f, 0.6f), new Color(1f, 0.55f, 0.2f));
            var e = ps.emission; e.enabled = false;
            var s = ps.shape; s.shapeType = ParticleSystemShapeType.Cone; s.angle = 58f; s.radius = 0.03f;
            var c = ps.colorOverLifetime; c.enabled = true;
            var g = new Gradient(); g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(new Color(1f, 0.4f, 0.1f), 1f) }, new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0f, 1f) });
            c.color = g;
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = _spark; r.renderMode = ParticleSystemRenderMode.Stretch; r.velocityScale = 0.045f; r.lengthScale = 1.2f;
            r.SetActiveVertexStreams(new System.Collections.Generic.List<ParticleSystemVertexStream>
            { ParticleSystemVertexStream.Position, ParticleSystemVertexStream.Color, ParticleSystemVertexStream.UV, ParticleSystemVertexStream.Center, ParticleSystemVertexStream.StableRandomX });
            ps.Play();
            return ps;
        }
    }
}
