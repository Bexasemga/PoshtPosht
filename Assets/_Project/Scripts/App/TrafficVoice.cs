using System.Collections.Generic;
using Posht.Audio;
using Posht.Gameplay.World;
using UnityEngine;

namespace Posht.App
{
    /// <summary>Голос машины потока: мотор на холостых и на ходу, шины по сухому и мокрому, тормоза, гудок своего роста. Петли заводятся, только когда машина рядом.</summary>
    sealed class TrafficVoice
    {
        const float Near = 2f;                                           // у обочины проезд слышен наравне с базаром: в таблице — громкость фургона, в котором сидишь
        readonly Transform _t; readonly string _kind, _slow, _fast; readonly float _half, _pitch; SoundLoop _idle, _drive, _roll, _wet; float _was, _still, _ran;

        public TrafficVoice(Transform t, string rig, float half, int index)
        {
            _t = t; _half = half; _kind = rig.Contains("Bus") ? "bus" : rig.Contains("Truck") ? "truck" : rig.Contains("Mini") || rig.Contains("Van") ? "van" : "car";
            (_slow, _fast) = _kind switch { "bus" => ("bus_idle", "bus_drive"), "truck" => ("truck_idle", "truck_drive"), _ => ("van_idle", "van_low") }; _pitch = _kind == "car" ? 1.12f + 0.05f * (index % 3) : 0.98f + 0.04f * (index % 3);
        }

        public void Tick(float speed, bool hidden, float dt)
        {
            if (!Sound.On) return;
            if (hidden || (_t.position - Sound.EarPos).sqrMagnitude > 95f * 95f) { Hush(); _was = speed; return; }
            if (_idle == null) { var at = new Vector3(0f, 0.6f, _half * 0.6f); _idle = Sound.Loop(_slow, _t, at, 0f); _drive = Sound.Loop(_fast, _t, at, 0f); _roll = Sound.Loop("tyre_roll", _t, new Vector3(0f, 0.2f, 0f), 0f); _wet = Sound.Loop("tyre_wet", _t, new Vector3(0f, 0.2f, -0.6f), 0f); }
            float k = Mathf.Clamp01(speed / TrafficCar.Cruise), gas = Mathf.Clamp01((speed - _was) / dt / 2.5f), wet = Soundscape.Current ? Mathf.Clamp01(Soundscape.Current.Wet) : 0f;
            _idle.Volume = Near * 0.6f * (1f - Mathf.SmoothStep(0f, 1f, k * 3f)); _idle.Pitch = _pitch * (1f + 0.25f * k); _drive.Volume = Near * Mathf.SmoothStep(0f, 1f, k * 3f) * (0.5f + 0.4f * gas); _drive.Pitch = _pitch * Mathf.Lerp(0.72f, 1.12f, k);
            _roll.Volume = Near * 0.65f * k * (1f - 0.6f * wet); _roll.Pitch = Mathf.Lerp(0.75f, 1f, k); _wet.Volume = Near * 0.8f * k * wet;
            // ехала полторы секунды назад и встала. Сравнивать с прошлым кадром нельзя: при 60 кадрах скорость за кадр почти не меняется, и все тормозили беззвучно
            _ran = speed > 1.5f ? 1.6f : _ran - dt;
            if (speed <= 0.3f && _ran > 0f && _still <= 0f)
            {
                _still = 6f; _ran = 0f; bool air = _kind is "bus" or "truck"; if (air || Random.value < 0.4f) Sound.Play(air ? "air_brake" : "brake_squeak", _t.position + Vector3.up * 0.4f, air ? 0.55f : 0.45f);
            }
            _still -= dt; _was = Mathf.Abs(_was - speed) > 0.01f && speed > 0.3f ? Mathf.MoveTowards(_was, speed, 9f * dt) : speed;
        }

        void Hush() { if (_idle == null) return; _idle.Stop(0.5f); _drive.Stop(0.5f); _roll.Stop(0.5f); _wet.Stop(0.5f); _idle = _drive = _roll = _wet = null; }
        public void Horn() => Sound.Play("horn_" + _kind, new Vector3(0f, 0.7f, _half), 0.9f, _pitch, _t);
    }

    /// <summary>
    /// Соседняя улица за домами: автобусов, грузовиков и мопедов в потоке нет — видны только дома, но слышно, как кто-то проехал и свернул. Путь — ближняя полоса потока, отодвинутая
    /// от базара на 24 м; верх срезан домами. Ночью проезжают реже.
    /// </summary>
    sealed class FarTraffic
    {
        const float Reach = 125f;
        SoundLoop _engine, _tyres; string _kind; Vector3 _mid, _dir; float _s, _v, _next = 9f; bool _sign;

        public void Tick(List<StreetTraffic.Lane> lanes, float dt)
        {
            if (!Sound.On || lanes.Count == 0) return;
            if (_engine == null) { if ((_next -= dt) <= 0f) Start(lanes); return; }
            _s += _v * dt; var at = _mid + _dir * _s; _engine.At = at; if (_tyres != null) _tyres.At = at;
            if (!_sign && _s > 15f)
            {
                _sign = true; float r = Random.value;
                if (r < 0.3f) Sound.Play(_kind == "truck" && r < 0.15f ? "air_brake" : _kind == "moped" ? "horn_car" : "horn_" + _kind, at, 0.5f, _kind == "moped" ? 1.2f : 1f);
            }
            if (_s < Reach) return;
            _engine.Stop(1.5f); _tyres?.Stop(1.5f); _engine = _tyres = null;
        }

        void Start(List<StreetTraffic.Lane> lanes)
        {
            var sc = Soundscape.Current; _next = Random.Range(12f, 32f) * (sc && sc.Night ? 2.6f : 1f);
            Vector3 ear = Sound.EarPos; if (ear.y < -3f) return;
            StreetTraffic.Lane lane = null; float best = 110f * 110f, along = 0f;
            foreach (var l in lanes) { float s = Vector3.Dot(ear - l.Start, l.Dir), d = (l.At(s) - ear).sqrMagnitude; if (d < best) { best = d; lane = l; along = s; } }
            if (lane == null) return;
            _next *= Mathf.Lerp(0.3f, 1f, Mathf.InverseLerp(12f, 70f, Mathf.Sqrt(best)));                         // у самой дороги поток почти без перерывов
            float r = Random.value; _kind = r < 0.4f ? "bus" : r < 0.7f ? "truck" : "moped"; _v = _kind == "moped" ? 12.5f : 9.5f; _dir = Random.value < 0.5f ? lane.Dir : -lane.Dir; _s = -Reach; _sign = false;
            var side = Vector3.Cross(Vector3.up, lane.Dir); if (Vector3.Dot(side, lane.Start) < 0f) side = -side; _mid = lane.At(along) + side * 24f + Vector3.up * 0.8f;
            _engine = Sound.Loop(_kind == "moped" ? "moped" : _kind + "_drive", null, _mid + _dir * _s, 2.4f, Random.Range(0.94f, 1.06f)); _engine.Cutoff = 3600f; _engine.Fade = 1.5f;
            if (_kind != "moped") { _tyres = Sound.Loop("tyre_roll", null, _mid + _dir * _s, 2f, 0.85f); _tyres.Cutoff = 3000f; _tyres.Fade = 1.5f; }
        }
    }
}
