using UnityEngine;

namespace Posht.App
{
    /// <summary>Искры из-под молота кузнеца — кодом, без файлов. Звуки мастеров — в общей библиотеке (Resources/Audio/craft).</summary>
    static class CraftSynth
    {
        static Material _spark;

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
