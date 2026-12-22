using UnityEngine;

namespace Posht.Gameplay.NPC
{
    /// <summary>
    /// Ведёт лица людей рядом с камерой: мимика ближе 14 м, взгляд на игрока ближе 5.5 м (не дольше нескольких секунд, потом отводят).
    /// Один проход в LateUpdate вместо скрипта на каждом прохожем.
    /// </summary>
    public sealed class FaceDirector : MonoBehaviour
    {
        const float FaceRange = 14f, LookRange = 5.5f;

        Transform _cam, _playerHead, _playerRoot;

        public int Animated { get; private set; }

        public static FaceDirector Install(Camera cam, Transform playerRoot, Transform playerHead)
        {
            var d = new GameObject("[FaceDirector]").AddComponent<FaceDirector>();
            d._cam = cam.transform; d._playerRoot = playerRoot; d._playerHead = playerHead ? playerHead : playerRoot;
            return d;
        }

        void LateUpdate()
        {
            if (!_cam) return;
            float dt = Time.deltaTime;
            if (dt <= 0f) return;
            var c = _cam.position;
            var ph = _playerHead ? _playerHead.position : c;
            int n = 0;
            var all = FaceAnimator.Alive;
            for (int i = all.Count - 1; i >= 0; i--)
            {
                var f = all[i];
                if (!f) { all.RemoveAt(i); continue; }
                float d2 = (f.transform.position - c).sqrMagnitude;
                if (d2 > FaceRange * FaceRange && !f.AlwaysLive) continue;
                bool self = _playerRoot && f.transform.IsChildOf(_playerRoot);
                Vector3? look = null;
                if (!self && (f.transform.position - ph).sqrMagnitude < LookRange * LookRange)
                {
                    // взгляд живой: смотрят ~70% времени, у каждого свой ритм
                    float phase = Mathf.PerlinNoise(i * 0.73f + 0.2f, Time.time * 0.22f);
                    if (phase > 0.36f || f.IsSpeaking) look = ph;
                }
                f.Tick(dt, look, true);
                n++;
            }
            Animated = n;
        }
    }
}
