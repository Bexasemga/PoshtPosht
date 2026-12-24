using System;
using Posht.Core;
using Posht.Core.Events;
using UnityEngine;

namespace Posht.Gameplay.NPC
{
    /// <summary>
    /// Ведёт лица людей рядом с камерой: мимика ближе 24 м (дальше 12 м — через кадр), взгляд. На что смотрит человек, по важности:
    /// шум рядом («Пошт!», гудок, рассыпанный товар), собеседник, игрок ближе 5.5 м (не дольше нескольких секунд, потом отводит глаза).
    /// Поймал взгляд игрока вблизи — поднимает брови и улыбается. Один проход в LateUpdate вместо скрипта на каждом прохожем.
    /// </summary>
    public sealed class FaceDirector : MonoBehaviour
    {
        const float FaceRange = 24f, HalfRange = 12f, LookRange = 5.5f, GreetRange = 2.9f;

        Transform _cam, _playerHead, _playerRoot;
        IDisposable _shout, _spill;
        Vector3 _noise; float _noiseR, _noiseUntil;

        public int Animated { get; private set; }

        public static FaceDirector Install(Camera cam, Transform playerRoot, Transform playerHead, EventBus events = null)
        {
            var d = new GameObject("[FaceDirector]").AddComponent<FaceDirector>();
            d._cam = cam.transform; d._playerRoot = playerRoot; d._playerHead = playerHead ? playerHead : playerRoot;
            if (events != null)
            {
                d._shout = events.Subscribe<PoshtShouted>(e => d.Attract(e.Position + Vector3.up * 1.5f, e.Radius + 5f, 1.8f));
                d._spill = events.Subscribe<CargoSpilled>(e => d.Attract(e.Position, 9f, 2.6f));
            }
            return d;
        }

        void OnDestroy() { _shout?.Dispose(); _spill?.Dispose(); }

        /// <summary>Что-то случилось: все в радиусе на миг смотрят туда.</summary>
        public void Attract(Vector3 at, float radius, float seconds) { _noise = at; _noiseR = radius; _noiseUntil = Time.time + seconds; }

        void LateUpdate()
        {
            if (!_cam) return;
            float dt = Time.deltaTime, now = Time.time;
            if (dt <= 0f) return;
            var c = _cam.position; var cf = _cam.forward;
            var ph = _playerHead ? _playerHead.position + Vector3.up * 0.07f : c;
            int n = 0;
            var all = FaceAnimator.Alive;
            for (int i = all.Count - 1; i >= 0; i--)
            {
                var f = all[i];
                if (!f) { all.RemoveAt(i); continue; }
                var to = f.transform.position - c;
                float d2 = to.sqrMagnitude;
                if (!f.AlwaysLive && (d2 > FaceRange * FaceRange || (d2 > 16f && Vector3.Dot(to, cf) < -1f))) continue;
                bool far = d2 > HalfRange * HalfRange && !f.AlwaysLive;
                bool self = _playerRoot && f.transform.IsChildOf(_playerRoot);
                Vector3? look = null;
                if (!self)
                {
                    float p2 = (f.transform.position - ph).sqrMagnitude, phase = Mathf.PerlinNoise(i * 0.73f + 0.2f, now * 0.22f);   // у каждого свой ритм
                    if (now < _noiseUntil && (f.transform.position - _noise).sqrMagnitude < _noiseR * _noiseR) look = _noise;
                    else if (p2 < LookRange * LookRange && (phase > 0.52f || (!f.Partner && phase > 0.36f)))
                    {
                        look = ph;
                        if (p2 < GreetRange * GreetRange) f.Greet();
                    }
                    else if (f.Partner && phase > 0.24f) look = f.Partner.position + Vector3.up * 0.07f;
                }
                // дальние лица — через кадр; поворот головы нельзя пропускать: анимация каждый кадр ставит её заново
                f.Tick(dt, look, !far || ((Time.frameCount + i) & 1) == 0);
                n++;
            }
            Animated = n;
        }
    }
}
