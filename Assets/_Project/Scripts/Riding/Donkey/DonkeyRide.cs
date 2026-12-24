using Posht.Core;
using Posht.Gameplay.World;
using UnityEngine;

namespace Posht.Riding
{
    /// <summary>
    /// Ишак под седлом. Не колёсная физика: Rigidbody (интерполяция, без вращения от физики), желаемая скорость
    /// по аллюру из DonkeyBrain, поворот с ограничением скорости и наклоном корпуса, сам огибает мелкие
    /// препятствия, держится земли лучом (горки, бордюры). Такт — постановка левой задней ноги из DonkeyAnimator:
    /// звук копыт, пыль, вибрация, кольцо вокруг кнопки рывка; рывок в такт — «идеальный».
    /// Рывок реагирует в том же кадре (Update): камера, уши, звук; разгон тела — в FixedUpdate.
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    public sealed class DonkeyRide : MonoBehaviour, IRideCameraTarget
    {
        public Transform Visual;
        public Transform Seat;
        [Tooltip("Наездник и т.п. — прячется от первого лица")]
        public Renderer[] HideInFirstPerson = System.Array.Empty<Renderer>();

        static readonly int GroundMask = (1 << 0) | (1 << ProjectLayers.Environment);
        static readonly int ObstacleMask = (1 << 0) | (1 << ProjectLayers.Environment);

        Rigidbody _rb;
        DonkeyAnimator _anim;
        DonkeyBrain _brain;
        DonkeyFeel _f;
        AudioSource _hoofSrc, _voiceSrc, _windSrc, _fxSrc;
        ParticleSystem _dust;
        float _speed, _yaw, _lean, _earsBack, _earsDown;
        float _lastBeat = -10f, _period = 1f;
        Vector2 _stick;
        Vector3 _groundNormal = Vector3.up;
        int _hoofVariant;

        public bool Controlled { get; set; }
        public RideCamera Cam { get; set; }
        public RideTouchControls Ui { get; set; }
        public DonkeyBrain Brain => _brain;
        public float Speed => _speed;
        /// <summary>Сцепление с землёй 0..1 (ставит время года): на снегу ишак осторожнее поворачивает и дольше тормозит.</summary>
        public float SurfaceGrip { get; set; } = 1f;
        Vector3 _slide;

        // ---- IRideCameraTarget
        public RideContext Context => RideContext.Donkey;
        public Transform Body => transform;
        public Vector3 Velocity => _rb ? _rb.linearVelocity : Vector3.zero;
        public Vector3 EyeLocal => (Seat ? transform.InverseTransformPoint(Seat.position) : new Vector3(0, 1f, 0))
                                   + new Vector3(0f, _f.fpEyeHeight - (Seat ? Seat.localPosition.y : 1f), _f.fpEyeForward);
        public float ThirdDistance => _f.camDistance;
        public float ThirdHeight => _f.camHeight;
        public float FovBoost =>
            _f.fovGallop * Mathf.InverseLerp(_f.trotSpeed, _f.gallopSpeed, _speed) +
            Mathf.Max(0f, _f.fovDash - _f.fovGallop) * Mathf.InverseLerp(_f.gallopSpeed, _f.dashSpeed, _speed);
        public float BobPhase => _anim ? _anim.Cycle * Mathf.PI * 4f : 0f;
        public float BobAmplitude =>
            _speed < 0.2f ? 0f : _speed < _f.trotSpeed ? Mathf.Lerp(0.01f, 0.03f, _speed / _f.trotSpeed) : Mathf.Lerp(0.035f, _f.bobGallop, Mathf.InverseLerp(_f.trotSpeed, _f.gallopSpeed, _speed));
        public float Shake => Mathf.InverseLerp(_f.gallopSpeed * 0.8f, _f.dashSpeed, _speed) * 0.7f;
        public bool FreeLookYaw => false;
        public void OnFirstPerson(bool fp)
        {
            foreach (var r in HideInFirstPerson) if (r) r.shadowCastingMode = fp ? UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly : UnityEngine.Rendering.ShadowCastingMode.On;
        }

        void Awake()
        {
            _f = Feel.Donkey;
            _brain = new DonkeyBrain(_f);
            _rb = GetComponent<Rigidbody>();
            _rb.useGravity = false;
            _rb.freezeRotation = true;
            _rb.interpolation = RigidbodyInterpolation.Interpolate;
            _rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            _yaw = transform.eulerAngles.y;
            _anim = Visual ? Visual.GetComponent<DonkeyAnimator>() : GetComponentInChildren<DonkeyAnimator>();
            if (_anim) _anim.Footfall += OnFootfall;
            _hoofSrc = Source(false, 0.9f);
            _voiceSrc = Source(false, 1f);
            _fxSrc = Source(false, 0.8f);
            _windSrc = Source(true, 0f);
            _windSrc.clip = ProcAudio.Wind;
            _windSrc.Play();
            _dust = MakeDust();
        }

        AudioSource Source(bool loop, float vol)
        {
            var s = gameObject.AddComponent<AudioSource>();
            s.loop = loop; s.volume = vol; s.playOnAwake = false; s.spatialBlend = 0.6f; s.dopplerLevel = 0f;
            return s;
        }

        ParticleSystem MakeDust()
        {
            var go = new GameObject("Dust");
            go.transform.SetParent(transform, false);
            go.transform.localPosition = new Vector3(0, 0.05f, -0.3f);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.loop = false; main.playOnAwake = false; main.maxParticles = 80;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.5f, 0.9f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.4f, 1.4f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.18f, 0.45f);
            main.startColor = new Color(0.78f, 0.66f, 0.5f, 0.55f);
            main.gravityModifier = -0.05f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            var em = ps.emission; em.enabled = false;
            var shape = ps.shape; shape.shapeType = ParticleSystemShapeType.Hemisphere; shape.radius = 0.25f;
            var col = ps.colorOverLifetime; col.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) },
                      new[] { new GradientAlphaKey(0.6f, 0), new GradientAlphaKey(0f, 1) });
            col.color = g;
            var size = ps.sizeOverLifetime; size.enabled = true; size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0, 0.6f, 1, 1.6f));
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.material = new Material(Shader.Find("Universal Render Pipeline/Particles/Unlit") ?? Shader.Find("Sprites/Default"));
            r.material.color = new Color(0.8f, 0.7f, 0.55f, 0.5f);
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return ps;
        }

        // ------------------------------------------------------------ ввод и реакция (каждый кадр)

        void Update()
        {
            float dt = Time.deltaTime;
            if (Controlled)
            {
                var input = RideInput.Instance;
                _stick = input.Move;
                if (input.BoostPressed) Dash();
                if (input.HornPressed) Bray();
            }
            else _stick = Vector2.zero;

            // уши/голова
            bool dashing = _brain.Gait == Gait.Dash;
            _earsBack = Mathf.MoveTowards(_earsBack, dashing ? 1f : 0f, dt * (dashing ? 12f : 2.5f));
            _earsDown = Mathf.MoveTowards(_earsDown, _brain.Sulking ? 1f : 0f, dt * 3f);
            if (_anim)
            {
                _anim.EarsBack = _earsBack;
                _anim.EarsDown = _earsDown;
                _anim.HeadYaw = Mathf.Clamp(_turnInput * 25f, -25f, 25f);
                _anim.StrideOverride = _brain.Gait switch
                {
                    Gait.Dash => _f.strideDash,
                    Gait.Gallop => Mathf.Lerp(_f.strideTrot, _f.strideGallop, Mathf.InverseLerp(_f.trotSpeed, _f.gallopSpeed, _speed)),
                    Gait.Trot => Mathf.Lerp(_f.strideWalk, _f.strideTrot, Mathf.InverseLerp(_f.walkSpeed, _f.trotSpeed, _speed)),
                    _ => _f.strideWalk,
                };
                _anim.GallopBlend = Mathf.MoveTowards(_anim.GallopBlend, _speed > _f.trotSpeed + 0.5f ? 1f : 0f, dt * 2f);
            }

            float wind = Mathf.InverseLerp(4f, 12f, _speed);
            _windSrc.volume = wind * 0.5f;
            _windSrc.pitch = 0.8f + 0.5f * wind;

            if (Controlled && Ui)
            {
                Ui.SetCarrots(_brain.Carrots, _brain.MaxCarrots);
                Ui.SetStatus($"{GaitName(_brain.Gait)}  {_speed * 3.6f:0} км/ч   доверие {_brain.Trust:0}");
            }
        }

        static string GaitName(Gait g) => g switch
        {
            Gait.Stand => "стоит", Gait.Walk => "шаг", Gait.Trot => "рысь", Gait.Gallop => "галоп",
            Gait.Dash => "РЫВОК!", Gait.Sulk => "обиделся", _ => "",
        };

        /// <summary>Мс до ближайшего удара копыта (с учётом сдвига такта); NaN — ишак стоит.</summary>
        public float MsFromBeat(float now)
        {
            if (_speed < 0.6f || now - _lastBeat > _period * 2.5f) return float.NaN;
            float t = now - _f.beatOffsetMs / 1000f;
            float d1 = t - _lastBeat, d2 = _lastBeat + _period - t;
            return Mathf.Min(Mathf.Abs(d1), Mathf.Abs(d2)) * 1000f;
        }

        public DashGrade Dash()
        {
            float now = Time.time;
            var grade = _brain.TryDash(now, MsFromBeat(now));
            switch (grade)
            {
                case DashGrade.Refused:
                    if (_brain.LastRefusalSad) { Ui?.Flash("нет сил…", new Color(0.8f, 0.8f, 0.9f)); }
                    else
                    {
                        _voiceSrc.pitch = 0.85f;
                        _voiceSrc.PlayOneShot(ProcAudio.Sulk, 0.9f);
                        Ui?.Flash(_brain.Carrots < 1f ? "Морковки кончились — обиделся!" : "Не дёргай! Обиделся!", new Color(1f, 0.45f, 0.4f), 1.3f);
                        Cam?.Kick(new Vector3(0f, 0.4f, 0.8f));
                    }
                    break;
                default:
                    bool perfect = grade == DashGrade.Perfect;
                    float k = _f.dashKick / 0.4f;
                    Cam?.Kick(new Vector3(0f, -0.8f, -3.2f) * k * (perfect ? 1.3f : grade == DashGrade.Weak ? 0.5f : 1f));
                    _fxSrc.PlayOneShot(ProcAudio.Whoosh, perfect ? 1f : 0.7f);
                    if (perfect)
                    {
                        _voiceSrc.pitch = 1.08f;
                        _voiceSrc.PlayOneShot(ProcAudio.Bray, 0.8f);
                        _fxSrc.PlayOneShot(ProcAudio.Ding, 0.6f);
                        _dust.Emit(30);
                        Ui?.Flash("ИДЕАЛЬНО!", new Color(1f, 0.85f, 0.25f));
                        Haptics.Pulse(40, _f.vibration);
                    }
                    else if (grade == DashGrade.Good) { _dust.Emit(14); Ui?.Flash("Хорошо!", Color.white, 0.6f); Haptics.Pulse(25, _f.vibration * 0.7f); }
                    else { _dust.Emit(6); Ui?.Flash("мимо такта", new Color(0.75f, 0.75f, 0.75f), 0.6f); }
                    break;
            }
            return grade;
        }

        public void Bray()
        {
            _voiceSrc.pitch = Random.Range(0.95f, 1.08f);
            _voiceSrc.PlayOneShot(ProcAudio.Bray, 1f);
            _earsBack = 0.6f;
            RideEvents.RaiseHonk(transform.position, 6f, transform);
        }

        void OnFootfall(int leg)
        {
            if (_speed < 0.3f) return;
            _hoofSrc.pitch = Random.Range(0.92f, 1.08f) * (leg >= 2 ? 0.96f : 1f);
            float vol = _f.hoofVolume * Mathf.Lerp(0.35f, 1f, Mathf.InverseLerp(0.5f, _f.gallopSpeed, _speed)) * (leg == 0 ? 1f : 0.7f);
            _hoofSrc.PlayOneShot(ProcAudio.Hoof(_hoofVariant++), vol);
            if (_speed > _f.trotSpeed) _dust.Emit(leg == 0 ? 5 : 2);
            if (leg != 0) return;
            float now = Time.time;
            float stride = _anim ? Mathf.Max(0.3f, _anim.StrideOverride) : 1f;
            _period = Mathf.Clamp(stride / Mathf.Max(0.3f, _speed), 0.15f, 2f);
            _lastBeat = now;
            if (Controlled)
            {
                Ui?.Beat();
                if (_speed > _f.trotSpeed + 0.5f) Haptics.Pulse(15, _f.vibration * 0.5f);
            }
        }

        // ------------------------------------------------------------ движение (физика)

        float _turnInput;

        void FixedUpdate()
        {
            float dt = Time.fixedDeltaTime;
            float stick = _stick.magnitude;
            _brain.Tick(dt, stick);

            // направление — относительно камеры
            float desiredYaw = _yaw;
            _turnInput = 0f;
            if (stick > 0.08f && Cam)
            {
                float camYaw = Cam.transform.eulerAngles.y;
                desiredYaw = camYaw + Mathf.Atan2(_stick.x, Mathf.Max(0.05f, _stick.y)) * Mathf.Rad2Deg;
                if (_stick.y < -0.3f) desiredYaw = _yaw; // назад стиком — тормозим, не разворачиваемся
            }
            float fast01 = Mathf.InverseLerp(_f.walkSpeed, _f.gallopSpeed, _speed);
            float rate = Mathf.Lerp(_f.turnRateSlow, _f.turnRateFast, fast01) * Mathf.Lerp(0.7f, 1f, SurfaceGrip);
            float delta = Mathf.DeltaAngle(_yaw, desiredYaw);

            // огибание мелких препятствий: луч вперёд, при упоре — подворот вдоль стены
            Vector3 fwd = Quaternion.Euler(0f, _yaw, 0f) * Vector3.forward;
            Vector3 origin = _rb.position + Vector3.up * 0.6f;
            float look = 0.8f + _speed * 0.45f;
            bool blocked = false;
            Vector3 wallN = Vector3.zero;
            if (_speed > 0.3f && Physics.SphereCast(origin, 0.28f, fwd, out var hit, look, ObstacleMask, QueryTriggerInteraction.Ignore)
                && Vector3.Angle(hit.normal, Vector3.up) > 50f)
            {
                blocked = true;
                wallN = Vector3.ProjectOnPlane(hit.normal, Vector3.up).normalized;
                float side = Vector3.SignedAngle(-wallN, fwd, Vector3.up) >= 0f ? 1f : -1f;
                float urgency = 1f - hit.distance / look;
                delta += side * 70f * urgency * _f.avoidStrength;
            }
            float step = Mathf.Clamp(delta, -rate * dt, rate * dt);
            _yaw += step;
            _turnInput = Mathf.Lerp(_turnInput, Mathf.Clamp(delta / 45f, -1f, 1f), 0.5f);

            // скорость
            float target = _brain.TargetSpeed;
            if (_stick.y < -0.3f && _brain.Gait != Gait.Dash) target = 0f;
            float accel = target > _speed ? (_brain.Gait == Gait.Dash ? _f.acceleration * 4f : _f.acceleration) : _f.deceleration;
            _speed = Mathf.MoveTowards(_speed, target, accel * Mathf.Lerp(0.45f, 1f, SurfaceGrip) * dt);

            Vector3 vH = Quaternion.Euler(0f, _yaw, 0f) * Vector3.forward * _speed;
            // на скользком тело не сразу идёт за головой: в повороте сносит наружу
            _slide = SurfaceGrip > 0.98f ? vH : Vector3.Lerp(_slide, vH, 1f - Mathf.Exp(-Mathf.Lerp(3f, 16f, SurfaceGrip) * dt));
            vH = _slide;
            if (blocked && Vector3.Dot(vH, wallN) < 0f)
            {
                var along = Vector3.ProjectOnPlane(vH, wallN);
                vH = Vector3.Lerp(vH, along, 0.6f);
            }

            // земля
            float vy;
            if (Physics.Raycast(_rb.position + Vector3.up * 1.0f, Vector3.down, out var g, 1.6f, GroundMask, QueryTriggerInteraction.Ignore))
            {
                vy = Mathf.Clamp((g.point.y - _rb.position.y) / dt, -8f, 6f);
                _groundNormal = Vector3.Slerp(_groundNormal, g.normal, 0.15f);
            }
            else
            {
                vy = _rb.linearVelocity.y + Physics.gravity.y * 2f * dt;
                _groundNormal = Vector3.Slerp(_groundNormal, Vector3.up, 0.1f);
            }
            _rb.linearVelocity = new Vector3(vH.x, vy, vH.z);
            _rb.MoveRotation(Quaternion.Euler(0f, _yaw, 0f));

            // наклон корпуса в поворот и по склону (только модель)
            float leanGoal = -Mathf.Clamp(step / dt / Mathf.Max(1f, rate), -1f, 1f) * _f.leanMax * Mathf.Clamp01(_speed / _f.trotSpeed);
            _lean = Mathf.Lerp(_lean, leanGoal, 0.12f);
            if (Visual)
                Visual.localRotation = Quaternion.Inverse(Quaternion.Euler(0f, _yaw, 0f)) * Quaternion.FromToRotation(Vector3.up, _groundNormal)
                                       * Quaternion.Euler(0f, _yaw, 0f) * Quaternion.Euler(0f, 0f, _lean);
        }

        /// <summary>Телепорт (автопрогон, выход из сцены): задать направление без поворота.</summary>
        public void ResetYaw(float yaw) { _yaw = yaw; _speed = 0f; }

        /// <summary>Угостить морковкой (кнопка/точка на полигоне): +доверие, обида проходит.</summary>
        public void Treat()
        {
            _brain.Treat();
            _fxSrc.PlayOneShot(ProcAudio.Ding, 0.7f);
            Ui?.Flash("Хрум! Доверие +5", new Color(1f, 0.7f, 0.3f));
        }
    }
}
