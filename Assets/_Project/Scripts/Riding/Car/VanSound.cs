using System.Collections.Generic;
using Posht.Audio;
using UnityEngine;

namespace Posht.Riding
{
    /// <summary>
    /// Голос микровэна (2026-12-29). Мотор — четыре записи на разных оборотах, перетекающие друг в друга, и отдельно сброс газа; шины сухо, по мокрому и юзом; ветер; удары подвески
    /// на стыках; тормоза, двери, стартер. Мотор стоит под полом: снаружи он ясный, в салоне глухой, а магнитола — наоборот (помещение «фургон» в App/Soundscape).
    /// </summary>
    public sealed class VanSound : MonoBehaviour
    {
        static readonly (string cue, float rpm)[] Runs = { ("van_idle", 880f), ("van_low", 1750f), ("van_mid", 2900f), ("van_high", 4400f) };
        static readonly Vector3 Motor = new(0f, 0.3f, 0.9f), Door = new(-0.95f, 1f, 0.7f), Tyres = new(0f, 0.1f, 0f), Glass = new(0f, 1.5f, 1.7f);

        ArcadeCar _car; readonly SoundLoop[] _run = new SoundLoop[4]; SoundLoop _off, _roll, _wet, _squeal, _wind; readonly List<(float at, string cue, Vector3 where, float vol, float pitch)> _queue = new();
        bool _driven; float _since, _on, _load, _fast, _thumpAt, _hitAt, _cool, _coolAt, _ride; string _road = "stone"; float _roadAt;

        public void Init(ArcadeCar car) { _car = car; car.Shifted += () => Play("van_shift", Motor, 0.5f + 0.5f * _load); }

        void Play(string cue, Vector3 where, float vol = 1f, float pitch = 1f) => Sound.Play(cue, where, vol, pitch, transform);
        void Later(float s, string cue, Vector3 where, float vol = 1f, float pitch = 1f) => _queue.Add((Time.time + s, cue, where, vol, pitch));
        SoundLoop Loop(ref SoundLoop l, string cue, Vector3 where) => l ??= Sound.Loop(cue, transform, where, 0f);

        void Update()
        {
            if (!_car || !Sound.On) return;
            float dt = Time.deltaTime, now = Time.time, v = Mathf.Abs(_car.Speed);
            for (int i = _queue.Count - 1; i >= 0; i--) if (now >= _queue[i].at) { var q = _queue[i]; _queue.RemoveAt(i); Play(q.cue, q.where, q.vol, q.pitch); }
            if (_car.Controlled != _driven)
            {
                _driven = _car.Controlled; _queue.Clear(); _since = 0f;
                if (_driven) { Play("van_door_open", Door, 0.9f); Later(0.42f, "van_door_close", Door); Later(0.8f, "van_start", Motor); _ride = 0f; }
                else { Play("van_stop", Motor); Later(0.35f, "van_door_open", Door, 0.9f); Later(0.95f, "van_door_close", Door); _cool = Mathf.Min(40f, _ride); _coolAt = now + 3f; }
            }
            _since += dt; if (_driven) _ride += dt; bool gas = Mathf.Abs(_car.Throttle) > 0.06f;
            // стартер крутит две секунды; поехал раньше — мотор подхватывает сразу
            float want = _driven && _since > (gas && v > 0.4f ? 1.1f : 2.2f) ? 1f : 0f; _on = Mathf.MoveTowards(_on, want, dt * (want > 0f ? 2.4f : 5f)); _load = Mathf.MoveTowards(_load, gas ? 1f : 0f, dt * 4.5f);
            float rpm = Mathf.Lerp(850f, 5200f, _car.Rpm01) * (_car.Boosting ? 1.06f : 1f), log = Mathf.Log(rpm), loud = Mathf.Min(1.5f, Feel.Car.engineVolume / 0.6f);
            for (int i = 0; i < 4; i++)
            {
                float w = 0f, me = Mathf.Log(Runs[i].rpm);
                if (i == 0 && log <= me || i == 3 && log >= me) w = 1f;
                else if (i > 0 && log <= me && log > Mathf.Log(Runs[i - 1].rpm)) w = Mathf.Sin(Mathf.InverseLerp(Mathf.Log(Runs[i - 1].rpm), me, log) * Mathf.PI * 0.5f);
                else if (i < 3 && log > me && log < Mathf.Log(Runs[i + 1].rpm)) w = Mathf.Cos(Mathf.InverseLerp(me, Mathf.Log(Runs[i + 1].rpm), log) * Mathf.PI * 0.5f);
                var l = Loop(ref _run[i], Runs[i].cue, Motor); l.Fade = 0.08f; l.Pitch = Mathf.Clamp(rpm / Runs[i].rpm, 0.6f, 1.7f); l.Volume = _on * w * loud * Mathf.Lerp(i == 0 ? 0.7f : 0.4f, 1f, _load);
            }
            float coast = (1f - _load) * Mathf.InverseLerp(1300f, 2600f, rpm) * _on; var off = Loop(ref _off, "van_off", Motor); off.Fade = 0.1f; off.Pitch = Mathf.Clamp(rpm / 2600f, 0.6f, 1.6f); off.Volume = 0.8f * coast * loud;

            // дорога
            if (now > _roadAt) { _roadAt = now + 0.2f; _road = RideSound.Road(transform.position); }
            float wet = Mathf.Clamp01(RideSound.Wet()), snow = _road == "snow" ? 1f : 0f, land = _car.Grounded ? 1f : 0f;
            var roll = Loop(ref _roll, "tyre_roll", Tyres); roll.Volume = land * Mathf.Pow(Mathf.Clamp01(v / 17f), 1.1f) * (1f - 0.6f * wet) * (1f - 0.45f * snow); roll.Pitch = Mathf.Lerp(0.72f, 1.25f, v / 22f) * (_road == "tile" ? 1.12f : 1f); roll.Cutoff = snow > 0f ? 1100f : _road == "dirt" ? 3600f : 22000f;
            var spray = Loop(ref _wet, "tyre_wet", Tyres); spray.Volume = land * wet * Mathf.Pow(Mathf.Clamp01(v / 13f), 1.2f); spray.Pitch = Mathf.Lerp(0.85f, 1.15f, v / 20f);
            var skid = Loop(ref _squeal, "tyre_squeal", Tyres); skid.Fade = 0.15f; skid.Volume = land * Mathf.InverseLerp(1.6f, 6f, _car.Slip) * (_road == "stone" || _road == "tile" ? 1f : 0.12f) * (1f - 0.6f * wet); skid.Pitch = 0.92f + 0.02f * _car.Slip;
            var wind = Loop(ref _wind, "van_wind", Glass); wind.Volume = Mathf.Pow(Mathf.InverseLerp(6f, 22f, v), 1.4f); wind.Pitch = 0.9f + 0.012f * v;

            float knock = _car.TakeKnock(); if (knock > 1.3f && v > 0.8f && now > _thumpAt) { _thumpAt = now + 0.11f; Play("van_thump", Tyres, Mathf.Lerp(0.3f, 1f, Mathf.InverseLerp(1.3f, 5f, knock))); }
            if (v > 3.5f) _fast = v; else if (v < 0.5f && _fast > 0f) { if (_driven && !gas && Random.value < 0.55f) Play("brake_squeak", Tyres, 0.7f, Random.Range(0.94f, 1.06f)); _fast = 0f; }
            // остывает выхлоп: редкое «тинь» под днищем
            if (_cool > 0f && !_driven) { _cool -= dt; if (now > _coolAt) { _coolAt = now + Random.Range(1.2f, 5f); Play("tin_tap", new Vector3(0.3f, 0.2f, -0.8f), 0.22f, Random.Range(1.5f, 1.9f)); } }
        }

        /// <summary>Удар обо что-то: speed — скорость сближения, м/с.</summary>
        public void Hit(float speed, Vector3 at)
        {
            if (speed < 1.6f || Time.time < _hitAt) return;
            _hitAt = Time.time + 0.14f; Sound.Play("van_hit", at, Mathf.Lerp(0.25f, 1f, Mathf.InverseLerp(1.6f, 11f, speed)), speed < 4f ? 1.15f : 1f);
        }
    }
}
