using System.Collections.Generic;
using Posht.Audio;
using UnityEngine;

namespace Posht.App
{
    /// <summary>Вода с крыш: в ливень с ближних карнизов бегут струи, а когда он кончился, ещё долго капает — там же, где капель видно (RainField).</summary>
    public sealed partial class Soundscape
    {
        const int MaxStreams = 4;
        readonly List<SoundLoop> _streams = new(); float _streamAt, _dripAt;
        public int Streams => _streams.Count;
        /// <summary>Сколько капель с карнизов уже упало — для прогонов.</summary>
        public int EaveDrips { get; private set; }

        void Eaves(float now, Vector3 ear)
        {
            var drops = _atm ? _atm.Drops : null; if (!drops) return;
            var w = _atm.Weather; float rain = w.Cold ? 0f : w.Rain, flow = Mathf.InverseLerp(0.3f, 0.9f, rain), loud = 0.3f + 0.7f * flow; int n = drops.Edges;
            if (now >= _streamAt)
            {
                _streamAt = now + 0.5f;
                for (int i = _streams.Count - 1; i >= 0; i--)
                {
                    var s = _streams[i]; if (flow > 0f && (s.At - ear).sqrMagnitude < 14f * 14f) { s.Volume = loud; continue; }
                    s.Stop(1.5f); _streams.RemoveAt(i);
                }
                for (int k = 0; k < 30 && n > 0 && flow > 0f && _streams.Count < MaxStreams; k++)
                {
                    var p = drops.Foot(Random.Range(0, n)); if ((p - ear).sqrMagnitude > 11f * 11f || _streams.Exists(s => (s.At - p).sqrMagnitude < 5f * 5f)) continue;
                    var l = Sound.Loop("water_gutter", null, p, 0f, Random.Range(0.88f, 1.12f)); l.Fade = 1.5f; l.Volume = loud; _streams.Add(l);
                }
            }
            if (now < _dripAt || n == 0) return;
            float wet = w.Cold ? 0f : w.Wet * (1f - rain); _dripAt = now + Mathf.Lerp(0.6f, 0.1f, wet) * Random.Range(0.5f, 1.5f); if (wet < 0.06f) return;
            for (int k = 0; k < 6; k++)
            {
                int i = Random.Range(0, n); var p = drops.Foot(i); if ((p - ear).sqrMagnitude > 10f * 10f) continue;
                Later(Mathf.Sqrt(2f * drops.High(i) / 9.81f), "drip", p, 1.1f + 1.1f * Random.value, 0.8f + 0.5f * Random.value); EaveDrips++; return;       // звук — когда капля долетела
            }
        }
    }
}
