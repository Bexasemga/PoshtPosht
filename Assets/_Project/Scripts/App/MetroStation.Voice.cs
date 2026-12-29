using Posht.Audio;
using UnityEngine;

namespace Posht.App
{
    /// <summary>
    /// Голос метро (2026-12-29): ветер из тоннеля раньше поезда, стыки и вой мотора по скорости, тормоза, двери, объявления диктора, гул зала, турникеты.
    /// Снаружи вагон слышен резче (metro_pass под полом), внутри — глуше (metro_run в салоне): разницу делают сами помещения, см. <see cref="Soundscape"/>.
    /// </summary>
    public sealed partial class MetroStation
    {
        SoundLoop _hall, _blow; readonly SoundLoop[] _pass = new SoundLoop[2], _inside = new SoundLoop[2]; float _was, _gate; bool _braked; Vector3 _heroAt; Stop _named;

        /// <summary>Скорость поезда, м/с.</summary>
        public float Speed { get; set; }
        /// <summary>Насколько открыты двери, 0…1.</summary>
        public float DoorsOpen => _open;

        /// <summary>Диктор: на станции — из-под свода, в вагоне — из динамика над дверью.</summary>
        public void Announce(string cue)
        {
            if (Depth < 0.15f) return; Sound.Duck("диктор", Bus.Ambience, -4f, 3.5f);
            if (TrainHere) Sound.Play(cue, new Vector3(0f, 2.7f, DoorZ(Sound.EarPos)), 1f, 1f, _train); else if (_here != null) Sound.Play(cue, _here.Root.TransformPoint(0f, Floor + 3.8f, 22f));
        }

        /// <summary>Ближайшая к точке дверь поезда: сквозь неё слышно вагон с платформы и платформу из вагона.</summary>
        public Vector3 DoorAt(Vector3 p) => _train.TransformPoint(1.38f, 2f, DoorZ(p));
        float DoorZ(Vector3 p) { float z = _train.InverseTransformPoint(p).z, c = z < 0f ? -8.5f : 8.5f; return c + Mathf.Round((Mathf.Clamp(z - c, -6f, 6f) + 6f) / 4f) * 4f - 6f; }

        void DoorSound(string cue)
        {
            float z = DoorZ(Sound.EarPos); Sound.Play(cue, new Vector3(1.38f, 1.9f, z), 1f, 1f, _train); Sound.Play(cue, new Vector3(1.38f, 1.9f, z > 0f ? z - 17f : z + 17f), 0.8f, 0.98f, _train);
        }

        void Voice(float dt)
        {
            if (!Sound.On || dt <= 0f) return;
            _hall ??= Sound.Bed("metro_hall"); _hall.Volume = InTunnel ? 0f : Depth;
            if (Depth <= 0.02f && Speed <= 0f && _pass[0] == null) return;
            if (_train && _pass[0] == null)
                for (int i = 0; i < 2; i++)
                {
                    float z = i == 0 ? 8.5f : -8.5f; _pass[i] = Sound.Loop("metro_pass", _train, new Vector3(0f, 0.2f, z), 0f); _inside[i] = Sound.Loop("metro_run", _train, new Vector3(0f, 0.95f, z), 0f); _pass[i].Fade = _inside[i].Fade = 0.25f;
                }
            float v = TrainHere ? Speed : 0f, roar = Mathf.Pow(Mathf.Clamp01(v / 13f), 0.65f);
            for (int i = 0; i < 2 && _pass[i] != null; i++)
            {
                _pass[i].Volume = TrainHere ? Mathf.Max(0.07f, roar) : 0f; _pass[i].Pitch = Mathf.Lerp(0.42f, 1.15f, v / 15f);
                _inside[i].Volume = TrainHere ? Mathf.Max(0.12f, roar) : 0f; _inside[i].Pitch = Mathf.Lerp(0.40f, 1.18f, v / 19f);
            }
            if (!_braked && v < 4.8f && _was >= 4.8f) { _braked = true; Sound.Play("metro_brake", new Vector3(0f, 0.3f, 14f), 1f, 1f, _train); }
            if (v > 7f) _braked = false; _was = v;
            // воздух, который поезд толкает перед собой: сначала ветер из портала, потом сам поезд
            if (_here != null)
            {
                _blow ??= Sound.Loop("metro_wind", null, default, 0f); _blow.Fade = 1.2f; float total = Arrive + Stay + Leave, blow = InTunnel ? 0.7f : 0f; int side = _side;
                if (!Held && !InTunnel) { if (_t > total + Pause - 3.8f) { side = -_side; blow = Mathf.InverseLerp(total + Pause - 3.8f, total + Pause - 0.6f, _t); } else if (_t < Arrive) blow = 1f - 0.8f * _t / Arrive; else if (_t > total - Leave && _t < total + 2f) blow = 0.6f; }
                else if (Held && !InTunnel) blow = 0.6f * roar;
                float dir = side > 0 ? -1f : 1f; bool leaving = _t > total - Leave && _t <= total; _blow.At = InTunnel && _train ? _train.TransformPoint(0f, 0.4f, 16f) : _here.Root.TransformPoint(side * TrackX, Floor + 1.4f, (dir > 0) != leaving ? 12.5f : 45.5f); _blow.Volume = blow;
            }
            else if (_blow != null) _blow.Volume = 0f;
            if (_here == null || InTunnel) return;
            // турникеты: свой проход — щелчок и писк, чужие — изредка
            if (_player)
            {
                var p = _here.Root.InverseTransformPoint(_player.position); if (p.y < -4f && Mathf.Abs(p.x) < 4.8f && Mathf.Abs(_heroAt.z - p.z) < 2f && _heroAt.z - 9.6f < 0f != p.z - 9.6f < 0f) Sound.Play("turnstile", _here.Root.TransformPoint(p.x, Floor + 1f, 9.6f)); _heroAt = p;
            }
            if (Depth > 0.3f && Time.time > _gate) { _gate = Time.time + Random.Range(6f, 15f); Sound.Play("turnstile", _here.Root.TransformPoint(Random.Range(-3.6f, 3.6f), Floor + 1f, 9.6f), 0.6f); }
        }
    }
}
