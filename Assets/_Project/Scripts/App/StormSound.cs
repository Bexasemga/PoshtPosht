using System.Collections.Generic;
using System.Threading.Tasks;
using Posht.Audio;
using Posht.Graphics;
using UnityEngine;

namespace Posht.App
{
    /// <summary>
    /// Непогода на слух (2026-12-26). Под открытым небом шумит ливень, под навесом и в фургоне он барабанит по крыше, в зале остаётся гул по куполу
    /// и плеск столба воды из окна. Гром приходит за вспышкой через столько секунд, сколько ему лететь, и с той стороны, где сверкнуло.
    /// </summary>
    public sealed class StormSound : MonoBehaviour
    {
        public static StormSound Current { get; private set; }
        /// <summary>Громкости — открытыми полями, для подбора через variants.txt.</summary>
        [System.NonSerialized] public float rainVol = 0.4f, roofVol = 0.58f, domeVol = 0.24f, windVol = 0.4f, thunderVol = 0.95f, splashVol = 0.23f;
        public int Thunders { get; private set; }
        public bool Ready => _work == null && _rain;

        static readonly float[] Distances = { 350f, 600f, 1000f, 1600f, 2600f };
        Camera _cam; Atmosphere _atm; Transform _van;
        Task<float[][]> _work; AudioSource _rain, _roof, _dome, _wind, _splash; AudioLowPassFilter _rainCut;
        readonly List<(AudioSource src, AudioLowPassFilter cut)> _claps = new();
        readonly List<(float at, float dist, Vector3 dir)> _due = new();
        AudioClip[] _thunder; float _shelter, _cabin, _deep, _bus = 1f; int _last = -1;

        public static StormSound Install(Camera cam, Atmosphere atm, Transform van)
        {
            var s = new GameObject("[StormSound]").AddComponent<StormSound>();
            s._cam = cam; s._atm = atm; s._van = van; Current = s;
            atm.Weather.Lightning += d => s.Strike(d, atm.BoltDir);
            s._work = Task.Run(() =>
            {
                var o = new float[5 + Distances.Length * 2][];
                Parallel.For(0, o.Length, new ParallelOptions { MaxDegreeOfParallelism = 3 }, i => o[i] = i switch
                { 0 => StormSynth.Rain(), 1 => StormSynth.Roof(), 2 => StormSynth.Dome(), 3 => StormSynth.Wind(), 4 => null, _ => StormSynth.Thunder(Distances[(i - 5) / 2], 500 + i) });
                return o;
            });
            return s;
        }

        void OnDestroy() { if (Current == this) Current = null; }

        /// <summary>Сверкнуло в dist метрах в стороне dir: гром придёт, когда долетит.</summary>
        public void Strike(float dist, Vector3 dir) => _due.Add((Time.time + dist / 340f, dist, dir));

        AudioSource Source(string name, AudioClip clip, bool loop, float space = 0f)
        {
            var a = new GameObject(name).AddComponent<AudioSource>(); a.transform.SetParent(transform, false);
            a.clip = clip; a.loop = loop; a.playOnAwake = false; a.spatialBlend = space; a.dopplerLevel = 0f; a.volume = 0f;
            return a;
        }

        void Build(float[][] d)
        {
            AudioClip Clip(string n, float[] x) { var c = AudioClip.Create("storm_" + n, x.Length / 2, 2, StormSynth.Rate, false); c.SetData(x, 0); return c; }
            var rain = Clip("rain", d[0]);
            _rain = Source("Rain", rain, true); _rainCut = _rain.gameObject.AddComponent<AudioLowPassFilter>();
            _roof = Source("Roof", Clip("roof", d[1]), true); _dome = Source("Dome", Clip("dome", d[2]), true); _wind = Source("Wind", Clip("wind", d[3]), true);
            _splash = Source("Splash", rain, true, 1f); _splash.rolloffMode = AudioRolloffMode.Linear; _splash.minDistance = 4f; _splash.maxDistance = 34f; _splash.spread = 90f; _splash.pitch = 0.93f;
            _splash.transform.position = new Vector3(0f, 1.2f, 0f);
            _thunder = new AudioClip[d.Length - 5];
            for (int i = 0; i < _thunder.Length; i++) _thunder[i] = Clip("thunder" + i, d[i + 5]);
            for (int i = 0; i < 3; i++) { var a = Source("Thunder", null, false); a.priority = 10; _claps.Add((a, a.gameObject.AddComponent<AudioLowPassFilter>())); }
        }

        /// <summary>Доля неба над головой, закрытая крышей: пять точек, чтобы у края навеса звук менялся плавно.</summary>
        float Roofed(Vector3 p)
        {
            var r = _atm.Roofs; if (r == null || !r.Ready) return 0f;
            float s = 0f;
            for (int i = 0; i < 5; i++)
            {
                float a = i * 1.57f, k = i == 0 ? 0f : 1.3f, x = p.x + Mathf.Cos(a) * k, z = p.z + Mathf.Sin(a) * k;
                if (r.Height(x, z) > p.y + 0.4f && r.Trees(x, z) < 0.12f) s += 0.2f;
            }
            return s;
        }

        void Set(AudioSource a, float vol, float dt)
        {
            a.volume = Mathf.MoveTowards(a.volume, vol * _bus, dt * 0.9f / MasterBus.Lift);
            if (a.volume > 0.0003f) { if (!a.isPlaying) { a.time = Random.value * a.clip.length * 0.9f; a.Play(); } } else if (a.isPlaying) a.Stop();
        }

        void Update()
        {
            if (_work != null)
            {
                if (!_work.IsCompleted) return;
                if (_work.IsFaulted) { Debug.LogException(_work.Exception); _work = null; enabled = false; return; }
                Build(_work.Result); _work = null;
            }
            if (!_rain || !_cam) return;
            float dt = Time.deltaTime, near = 1f - Mathf.Exp(-dt * 5f); var p = _cam.transform.position; var w = _atm.Weather;
            float hall = _atm.Indoor;
            bool cabin = false;
            if (_van) { var q = _van.InverseTransformPoint(p); cabin = Mathf.Abs(q.x) < 0.95f && Mathf.Abs(q.z) < 2.2f && q.y > 0.4f && q.y < 2.3f; }
            _shelter = Mathf.Lerp(_shelter, Roofed(p) * (1f - hall), near); _cabin = Mathf.Lerp(_cabin, cabin ? 1f : 0f, near);
            _deep = Mathf.Lerp(_deep, Mathf.InverseLerp(-0.5f, -4f, p.y), near);           // метро и лестницы вниз
            float cover = Mathf.Max(_shelter, _cabin), air = (1f - _deep) * (1f - hall); _bus = Sound.Gain(Bus.Ambience) / MasterBus.Lift;
            float rain = w.Cold ? 0f : Mathf.Pow(Mathf.Clamp01(w.Rain), 0.6f);
            Set(_rain, rainVol * rain * air * Mathf.Lerp(1f, _cabin > 0.5f ? 0.35f : 0.62f, cover) + rainVol * rain * hall * 0.10f * (1f - _deep), dt);
            _rainCut.cutoffFrequency = Mathf.Lerp(Mathf.Lerp(18000f, _cabin > 0.5f ? 1500f : 5200f, cover), 1400f, hall);
            Set(_roof, roofVol * rain * air * cover * (1f - 0.25f * _cabin), dt);
            Set(_dome, domeVol * rain * hall * (1f - _deep), dt);
            Set(_splash, splashVol * rain * hall * (1f - _deep), dt);
            Set(_wind, windVol * Mathf.Clamp01(0.5f * w.Gust + 0.35f * w.WindGain) * air * (1f - 0.5f * cover), dt);
            for (int i = _due.Count - 1; i >= 0; i--)
                if (Time.time >= _due[i].at) { Clap(_due[i].dist, _due[i].dir, hall, cover); _due.RemoveAt(i); }
        }

        void Clap(float dist, Vector3 dir, float hall, float cover)
        {
            int best = 0; for (int i = 1; i < Distances.Length; i++) if (Mathf.Abs(Mathf.Log(dist / Distances[i])) < Mathf.Abs(Mathf.Log(dist / Distances[best]))) best = i;
            int pick = best * 2 + Random.Range(0, 2); if (pick == _last) pick ^= 1; _last = pick;
            var (a, cut) = _claps[0];
            foreach (var c in _claps) if (!c.src.isPlaying) { (a, cut) = c; break; }
            a.clip = _thunder[pick]; a.pitch = Random.Range(0.92f, 1.06f);
            a.panStereo = Mathf.Clamp(Vector3.Dot(_cam.transform.right, dir.normalized), -1f, 1f) * 0.55f * (1f - 0.7f * hall);
            a.volume = thunderVol * Mathf.Lerp(0.3f, 1f, Mathf.InverseLerp(2800f, 400f, dist)) * Mathf.Lerp(1f, 0.6f, hall) * (1f - 0.75f * _deep) * _bus;
            float hit = Mathf.InverseLerp(1700f, 350f, dist) * (1f - _deep); Sound.Duck("гром", Bus.Ambience, -5f * hit, 1.8f); Sound.Duck("гром", Bus.Music, -4f * hit, 1.8f); Sound.Duck("гром", Bus.Fx, -3f * hit, 1.2f);   // удар рядом на миг перекрывает всё
            cut.cutoffFrequency = Mathf.Lerp(Mathf.Lerp(Mathf.Lerp(18000f, 7000f, cover), 1100f, hall), 350f, _deep);
            a.Play(); Thunders++;
        }
    }
}
