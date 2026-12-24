using Posht.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace Posht.Riding
{
    /// <summary>
    /// Аркадная машина (микровэн, хэтч, седан — размеры из <see cref="CarRig"/>, ощущения из своего CarFeel). Rigidbody 1100 кг, 4 точки подвески на SphereCast (бордюры — мягко), тяга по передачам,
    /// боковое сцепление гасит занос, руль задаёт скорость рыскания (аркадно, не по шинам). Дрифт — держать «ДРИФТ»
    /// с рулём: сцепление падает, нос доворачивает, копится мини-турбо 3 уровней. Помощь: стабилизатор крена,
    /// прижим, сброс при перевороте и при застревании (газ нажат, стоит).
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    public sealed class ArcadeCar : MonoBehaviour, IRideCameraTarget
    {
        float WheelRadius = 0.27f, WheelX = 0.6f, WheelZF = 1.06f, WheelZB = -1.06f, Wheelbase = 2.12f;
        const float CastRadius = 0.2f;
        Vector3 SteerAxisLocal = new Vector3(0f, 0.5f, -0.866f).normalized;
        static readonly int GroundMask = (1 << 0) | (1 << ProjectLayers.Environment);

        public Transform Visual;
        /// <summary>Размеры модели и пресет ощущений — ставит CarFactory до Awake (null — микровэн Фазы 5).</summary>
        [System.NonSerialized] public CarRig Rig;
        [System.NonSerialized] public CarFeel FeelPreset;
        [System.NonSerialized] public Renderer[] HideInFirstPerson = System.Array.Empty<Renderer>();

        /// <summary>Автопрогон: подмена кнопки дрифта (null — обычный ввод).</summary>
        [System.NonSerialized] public bool? DriftOverride;

        CarFeel _f;
        Rigidbody _rb;
        DriftCharge _drift;
        readonly FakeGearbox _gear = new();
        AudioSource _engine, _tires, _fx;
        ParticleSystem _sparks;
        readonly Vector3[] _anchors = new Vector3[4];
        readonly float[] _prevComp = new float[4], _wheelDrop = new float[4];
        readonly WheelVis[] _wheels = new WheelVis[4];
        WheelVis[] _steer = System.Array.Empty<WheelVis>();
        bool _pedalDrift;
        /// <summary>Автопрогон водит машину через ScriptMove — «газ сам» ему не мешает.</summary>
        static bool ScriptMoveFree(RideInput input) => !input.ScriptMove.HasValue;
        float _spin, _steerVis, _flipTimer, _stuckTimer, _goodTimer, _throttle, _steerIn;
        int _grounded;
        Vector3 _goodPos;
        Quaternion _goodRot;

        struct WheelVis
        {
            public Transform[] T;
            public Quaternion[] Base;
            public Vector3[] Spin, Yaw;
        }

        public bool Controlled { get; set; }
        public RideCamera Cam { get; set; }
        public RideTouchControls Ui { get; set; }
        public float Speed => _rb ? Vector3.Dot(_rb.linearVelocity, transform.forward) : 0f;
        public DriftCharge Drift => _drift;
        public int Gear => _gear.Gear;
        public int Resets { get; private set; }
        public bool Grounded => _grounded >= 2;
        /// <summary>Сцепление с землёй 0..1 (ставит время года): на снегу машину несёт и разгон слабее.</summary>
        public float SurfaceGrip { get; set; } = 1f;
        public float Rpm01 => _gear.Rpm01;
        public float Throttle => _throttle;
        public float SteerInput => _steerIn;
        public CarFeel FeelData => _f;
        /// <summary>Переключение вверх (для «кивка» тахометра).</summary>
        public event System.Action Shifted;
        /// <summary>Вид от 1-го лица включён/выключен (салон показывается только в нём).</summary>
        public event System.Action<bool> FirstPersonChanged;

        // ---- IRideCameraTarget
        public RideContext Context => RideContext.Car;
        public Transform Body => transform;
        public Vector3 Velocity => _rb ? _rb.linearVelocity : Vector3.zero;
        public Vector3 EyeLocal => Rig != null && Rig.name != "Minivan" ? Rig.Eye : new(-0.33f, _f.fpEyeHeight, _f.fpEyeForward);
        public float ThirdDistance => _f.camDistance;
        public float ThirdHeight => _f.camHeight;
        public float FovBoost => _f.fovSpeed * Mathf.Clamp01(Mathf.Abs(Speed) / _f.maxSpeed) + (_drift.Boosting ? _f.fovBoost : 0f);
        public float BobPhase => 0f;
        public float BobAmplitude => 0f;
        public float Shake => (_drift.Drifting ? 0.25f : 0f) + 0.25f * Mathf.InverseLerp(_f.maxSpeed * 0.6f, _f.maxSpeed + 7f, Mathf.Abs(Speed));
        public bool FreeLookYaw => false;
        public void OnFirstPerson(bool fp)
        {
            foreach (var r in HideInFirstPerson) if (r) r.shadowCastingMode = fp ? ShadowCastingMode.ShadowsOnly : ShadowCastingMode.On;
            FirstPersonChanged?.Invoke(fp);
        }

        void Awake()
        {
            _f = FeelPreset ? FeelPreset : Feel.Car;
            Rig ??= CarRig.Default;
            WheelRadius = Rig.wheelRadius; WheelX = Rig.wheelX; WheelZF = Rig.wheelZFront; WheelZB = Rig.wheelZBack;
            Wheelbase = Mathf.Max(1f, WheelZF - WheelZB);
            SteerAxisLocal = Rig.SteerAxis;
            _drift = new DriftCharge(_f);
            _rb = GetComponent<Rigidbody>();
            _rb.mass = _f.mass;
            _rb.linearDamping = 0.05f;
            _rb.angularDamping = 0.8f;
            _rb.interpolation = RigidbodyInterpolation.Interpolate;
            _rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            _rb.centerOfMass = new Vector3(0f, 0.45f, 0.05f);
            int i = 0;
            foreach (var z in new[] { WheelZF, WheelZB })
                foreach (var x in new[] { -WheelX, WheelX })
                    _anchors[i++] = new Vector3(x, WheelRadius + _f.travel * 0.7f, z);
            _goodPos = transform.position;
            _goodRot = transform.rotation;

            if (Visual)
            {
                string[] names = { "wheel_FL", "wheel_FR", "wheel_BL", "wheel_BR" };
                for (int k = 0; k < 4; k++) _wheels[k] = Collect(names[k], Vector3.right);
                var s = Collect("steer", SteerAxisLocal);
                _steer = new[] { s };
            }
            _engine = Src(true, 0f); _engine.clip = ProcAudio.Engine; _engine.Play();
            _tires = Src(true, 0f); _tires.clip = ProcAudio.Tires; _tires.Play();
            _fx = Src(false, 0.9f);
            _sparks = MakeSparks();
        }

        WheelVis Collect(string prefix, Vector3 spinAxisRoot)
        {
            var list = new System.Collections.Generic.List<Transform>();
            foreach (var t in Visual.GetComponentsInChildren<Transform>(true))
                if (t.name.StartsWith(prefix + "_LOD")) list.Add(t);
            var w = new WheelVis { T = list.ToArray(), Base = new Quaternion[list.Count], Spin = new Vector3[list.Count], Yaw = new Vector3[list.Count] };
            for (int i = 0; i < list.Count; i++)
            {
                var t = list[i];
                var rootToParent = Quaternion.Inverse(t.parent.rotation) * Visual.rotation;
                w.Base[i] = t.localRotation;
                w.Spin[i] = rootToParent * spinAxisRoot;
                w.Yaw[i] = rootToParent * Vector3.up;
            }
            return w;
        }

        AudioSource Src(bool loop, float vol)
        {
            var s = gameObject.AddComponent<AudioSource>();
            s.loop = loop; s.volume = vol; s.playOnAwake = false; s.spatialBlend = 0.5f; s.dopplerLevel = 0f;
            return s;
        }

        ParticleSystem MakeSparks()
        {
            var go = new GameObject("DriftSparks");
            go.transform.SetParent(transform, false);
            go.transform.localPosition = new Vector3(0f, 0.1f, WheelZB);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.loop = false; main.playOnAwake = false; main.maxParticles = 120;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.25f, 0.5f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(1f, 3f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.06f, 0.14f);
            main.gravityModifier = 0.6f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            var em = ps.emission; em.enabled = false;
            var shape = ps.shape; shape.shapeType = ParticleSystemShapeType.Box; shape.scale = new Vector3(1.3f, 0.05f, 0.1f);
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.material = new Material(Shader.Find("Universal Render Pipeline/Particles/Unlit") ?? Shader.Find("Sprites/Default"));
            r.shadowCastingMode = ShadowCastingMode.Off;
            return ps;
        }

        // ------------------------------------------------------------ кадр: ввод, звук, визуал

        void Update()
        {
            float dt = Time.deltaTime;
            var input = RideInput.Instance;
            if (Controlled)
            {
                var m = input.Move;
                var cf = Feel.Controls;
                // Педали: экранные ГАЗ/ТОРМОЗ складываются со стиком/W-S. Пока идёт занос, тормоз — это «ручник»
                // для дрифта и газ не гасит. «Газ сам» — газ всегда, тормоз тянет назад.
                float gas = cf.autoGas && ScriptMoveFree(input) ? 1f : input.Gas;
                float brake = input.Brake;
                _throttle = Mathf.Clamp(m.y + gas - (_drift.Drifting ? 0f : brake * (cf.autoGas ? 2f : 1f)), -1f, 1f);
                _steerIn = m.x;
                _pedalDrift = !cf.driftButton && gas > 0.5f && brake > 0.5f;
                if (input.HornPressed) Honk();
            }
            else { _throttle = 0f; _steerIn = 0f; _pedalDrift = false; }

            float v = Speed;
            // визуал колёс и руля
            _spin += v / WheelRadius * Mathf.Rad2Deg * dt;
            float steerAngle = SteerAngle(v) * _steerIn;
            _steerVis = Mathf.Lerp(_steerVis, _drift.Drifting ? -_drift.Dir * 12f + steerAngle * 0.4f : steerAngle, 1f - Mathf.Exp(-12f * dt));
            for (int k = 0; k < 4; k++) PoseWheel(_wheels[k], k < 2 ? _steerVis : 0f, _spin, k);
            foreach (var s in _steer)
                for (int i = 0; i < s.T.Length; i++)
                    s.T[i].localRotation = Quaternion.AngleAxis(-_steerVis * 4f, s.Spin[i]) * s.Base[i];

            // звук
            float rpm = _gear.Rpm01;
            _engine.pitch = Mathf.Lerp(1.1f, 2.9f, rpm) * (Mathf.Abs(_throttle) > 0.1f ? 1f : 0.9f) * (_drift.Boosting ? 1.08f : 1f);
            _engine.volume = _f.engineVolume * (Controlled ? Mathf.Lerp(0.45f, 1f, Mathf.Abs(_throttle)) : 0.25f);
            float slip = _rb ? Mathf.Abs(Vector3.Dot(_rb.linearVelocity, transform.right)) : 0f;
            _tires.volume = Mathf.MoveTowards(_tires.volume, Grounded ? Mathf.InverseLerp(1.5f, 6f, slip) * 0.6f : 0f, dt * 3f);

            // искры дрифта: пыль → золото по уровню
            if (_drift.Drifting && Grounded)
            {
                int lvl = _drift.Level;
                var main = _sparks.main;
                main.startColor = lvl switch
                {
                    0 => new Color(0.8f, 0.7f, 0.55f, 0.6f),
                    1 => new Color(0.95f, 0.85f, 0.6f),
                    2 => new Color(1f, 0.7f, 0.2f),
                    _ => new Color(1f, 0.85f, 0.15f),
                };
                _sparks.Emit(lvl == 0 ? 1 : lvl + 1);
            }

            if (Controlled && Ui)
            {
                Ui.SetCarrots(_drift.Drifting ? _drift.Level : 0f, _drift.Drifting ? 3 : 0);
                Ui.SetStatus($"{Mathf.Abs(v) * 3.6f:0} км/ч   {(v < -0.5f ? "R" : _gear.Gear + "-я")}{(_drift.Drifting ? "   ДРИФТ" : "")}");
            }
        }

        void PoseWheel(WheelVis w, float yaw, float spin, int k)
        {
            if (w.T == null) return;
            for (int i = 0; i < w.T.Length; i++)
            {
                var t = w.T[i];
                t.localRotation = Quaternion.AngleAxis(yaw, w.Yaw[i]) * Quaternion.AngleAxis(spin, w.Spin[i]) * w.Base[i];
            }
        }

        float SteerAngle(float v) => Mathf.Lerp(_f.steerLow, _f.steerHigh, Mathf.Clamp01(Mathf.Abs(v) / _f.maxSpeed));

        public void Honk()
        {
            _fx.PlayOneShot(ProcAudio.Horn, 1f);
            RideEvents.RaiseHonk(transform.position, 9f, transform);
        }

        // ------------------------------------------------------------ физика

        void FixedUpdate()
        {
            float dt = Time.fixedDeltaTime;
            var up = transform.up;
            float mass = _rb.mass;

            // подвеска
            _grounded = 0;
            Vector3 groundN = Vector3.zero;
            float rayLen = _f.travel + WheelRadius;
            for (int k = 0; k < 4; k++)
            {
                var anchor = transform.TransformPoint(_anchors[k]);
                if (Physics.SphereCast(anchor, CastRadius, -up, out var hit, rayLen - CastRadius, GroundMask, QueryTriggerInteraction.Ignore))
                {
                    float contact = hit.distance + CastRadius;
                    float comp = Mathf.Clamp(rayLen - contact, 0f, _f.travel + 0.1f);
                    float compVel = (comp - _prevComp[k]) / dt;
                    _prevComp[k] = comp;
                    float force = Mathf.Max(0f, _f.spring * comp + _f.damper * compVel);
                    _rb.AddForceAtPosition(up * force, anchor);
                    _wheelDrop[k] = contact - WheelRadius;
                    groundN += hit.normal;
                    _grounded++;
                }
                else
                {
                    _prevComp[k] = 0f;
                    _wheelDrop[k] = Mathf.MoveTowards(_wheelDrop[k], rayLen - WheelRadius, dt * 2f);
                }
            }

            var v = _rb.linearVelocity;
            var fwd = transform.forward;
            var right = transform.right;
            float fwdSpeed = Vector3.Dot(v, fwd);
            float lat = Vector3.Dot(v, right);

            // Дрифт: Space/кнопка ДРИФТ или (по умолчанию на телефоне) тормоз на повороте при нажатом газе.
            // Начнётся ли занос — решает DriftCharge (руль > 0.3 и скорость), поэтому тормоз+газ по прямой — просто тормоз.
            bool held = Controlled && (DriftOverride ?? (RideInput.Instance.BoostHeld || _pedalDrift));
            int fired = _drift.Tick(dt, held, _steerIn, fwdSpeed, Grounded);
            if (fired > 0) OnBoost(fired);

            if (Grounded)
            {
                float top = _f.maxSpeed + _drift.BoostExtra;
                float a = 0f;
                if (_throttle > 0.05f)
                {
                    if (fwdSpeed < -0.5f) a = _f.brake;
                    else if (fwdSpeed < top) a = _f.acceleration * _throttle * (1f - 0.55f * Mathf.Pow(Mathf.Clamp01(fwdSpeed / top), 2f));
                }
                else if (_throttle < -0.05f)
                {
                    if (fwdSpeed > 0.5f) a = -_f.brake * -_throttle;
                    else if (fwdSpeed > -_f.reverseSpeed) a = -_f.acceleration * 0.6f * -_throttle;
                }
                else a = -Mathf.Sign(fwdSpeed) * Mathf.Min(Mathf.Abs(fwdSpeed) / dt, Controlled ? 1.5f : 6f);
                if (_drift.Boosting && fwdSpeed < top) a = Mathf.Max(a, 14f);
                if (_drift.Drifting) a *= 0.85f;
                a *= Mathf.Lerp(0.45f, 1f, SurfaceGrip);
                _rb.AddForce(fwd * a, ForceMode.Acceleration);
                if (fwdSpeed > top + 0.5f) _rb.AddForce(-fwd * 3f, ForceMode.Acceleration); // после буста мягко к обычному максимуму

                // боковое сцепление
                float grip = _drift.Drifting ? _f.driftGrip : Mathf.Lerp(_f.grip, _f.grip * 1.6f, _f.stabilityAssist * Mathf.Clamp01(Mathf.Abs(lat) / 4f));
                grip *= Mathf.Lerp(0.12f, 1f, SurfaceGrip);
                _rb.AddForce(right * (-lat * (1f - Mathf.Exp(-grip * dt))), ForceMode.VelocityChange);

                // руль → скорость рыскания (велосипедная модель), в дрифте нос доворачивает в сторону заноса
                float yawRate = fwdSpeed / Wheelbase * Mathf.Tan(SteerAngle(fwdSpeed) * _steerIn * Mathf.Deg2Rad);
                if (_drift.Drifting)
                    yawRate = _drift.Dir * _f.driftYaw * Mathf.Deg2Rad * (0.65f + 0.35f * _steerIn * _drift.Dir); // руль: шире/круче
                var av = _rb.angularVelocity;
                float cur = Vector3.Dot(av, up);
                float next = Mathf.Lerp(cur, yawRate, 1f - Mathf.Exp(-8f * dt));
                _rb.angularVelocity = av + up * (next - cur);

                _rb.AddForce(-up * (_f.downforce * v.sqrMagnitude), ForceMode.Force);
            }

            // стабилизатор: крен/тангаж к горизонту (сильнее в воздухе — машина приземляется на колёса)
            var target = _grounded >= 2 && groundN != Vector3.zero ? (groundN / _grounded).normalized : Vector3.up;
            var axis = Vector3.Cross(up, target);
            var avNow = _rb.angularVelocity;
            var rollPitchVel = avNow - up * Vector3.Dot(avNow, up);
            _rb.AddTorque((axis * _f.uprightAssist * 6f - rollPitchVel * 0.8f) * (_grounded >= 2 ? 0.5f : 1f), ForceMode.Acceleration);

            if (_gear.Tick(fwdSpeed, _f.maxSpeed, _f.gears) && _throttle > 0.3f && Controlled)
            {
                _rb.AddForce(fwd * _f.shiftKick, ForceMode.VelocityChange);
                Shifted?.Invoke();
                Cam?.Kick(new Vector3(0f, -0.15f, -0.7f));
                Haptics.Pulse(15, 0.4f);
            }

            Assist(dt, fwdSpeed);
        }

        void Assist(float dt, float fwdSpeed)
        {
            var up = transform.up;
            // запоминаем хорошее место
            _goodTimer += dt;
            if (_goodTimer > 0.5f && _grounded >= 3 && up.y > 0.9f && Mathf.Abs(fwdSpeed) > 1.5f)
            {
                _goodTimer = 0f;
                _goodPos = _rb.position;
                _goodRot = Quaternion.Euler(0f, transform.eulerAngles.y, 0f);
            }
            _flipTimer = up.y < 0.3f ? _flipTimer + dt : 0f;
            bool pushing = Controlled && Mathf.Abs(_throttle) > 0.5f && _rb.linearVelocity.magnitude < 0.3f;
            _stuckTimer = pushing ? _stuckTimer + dt : 0f;
            if (_flipTimer > _f.flipResetTime) ResetTo(_rb.position + Vector3.up * 1.2f, Quaternion.Euler(0f, transform.eulerAngles.y, 0f), "перевернулась");
            else if (_stuckTimer > _f.stuckResetTime) ResetTo(_goodPos + Vector3.up * 0.3f, _goodRot, "застряла");
        }

        public void ResetTo(Vector3 pos, Quaternion rot, string why = "")
        {
            _flipTimer = _stuckTimer = 0f;
            _rb.position = pos;
            _rb.rotation = rot;
            transform.SetPositionAndRotation(pos, rot);
            _rb.linearVelocity = Vector3.zero;
            _rb.angularVelocity = Vector3.zero;
            if (why != "") { Resets++; Ui?.Flash("Оп! Поставили на дорогу", new Color(0.8f, 0.9f, 1f), 0.8f); }
        }

        void OnBoost(int level)
        {
            Cam?.Kick(new Vector3(0f, -0.3f, -1.5f - level * 0.6f));
            _fx.PlayOneShot(ProcAudio.Whoosh, 0.6f + level * 0.15f);
            if (level == 3) _fx.PlayOneShot(ProcAudio.Ding, 0.6f);
            Haptics.Pulse(30 + level * 15, 0.8f);
            Ui?.Flash(level switch { 3 => "СУПЕР-ТУРБО!", 2 => "ТУРБО!", _ => "турбо" },
                      level switch { 3 => new Color(1f, 0.85f, 0.15f), 2 => new Color(1f, 0.65f, 0.2f), _ => new Color(0.95f, 0.85f, 0.6f) }, 0.8f);
        }

        void OnCollisionEnter(Collision c)
        {
            float hit = c.relativeVelocity.magnitude;
            if (hit < 4f || !Controlled) return;
            Cam?.Kick(new Vector3(0f, 0.3f, Mathf.Min(3f, hit * 0.2f)));
            Haptics.Pulse(Mathf.RoundToInt(Mathf.Clamp(hit * 8f, 40f, 120f)), 1f);
            _fx.PlayOneShot(ProcAudio.Hoof(0), Mathf.Clamp01(hit / 12f));
        }

        void LateUpdate()
        {
            // колёса опускаются/поднимаются по ходу подвески (в осях модели)
            for (int k = 0; k < 4; k++)
            {
                var w = _wheels[k];
                if (w.T == null) continue;
                foreach (var t in w.T)
                {
                    var anchorWorld = transform.TransformPoint(_anchors[k]);
                    var centre = anchorWorld - transform.up * _wheelDrop[k];
                    t.position = centre;
                }
            }
        }
    }
}
