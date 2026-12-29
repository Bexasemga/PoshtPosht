using Posht.Audio;
using System.Collections.Generic;
using Posht.Core;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;

namespace Posht.Riding
{
    /// <summary>
    /// Салон и «живые» мелочи машины: стрелки приборов с инерцией, одометр (пробег хранится по модели), бензин и
    /// температура, контрольные лампы, подсветка щитка; фары (ближний/дальний), поворотники и аварийка с «тик-так»,
    /// стоп-сигналы, задний ход, плафон; магнитола с тремя станциями; ишак-брелок на пружинке, дворники,
    /// солнечная полоса на торпедо, дрожь руля на холостых.
    /// Части модели (имя + «_LOD0») делает car_kit.py; точки и оси — из <see cref="CarRig"/>.
    /// Свет: Spot только у машины игрока (фары; плафон — короткий точечный), всё остальное — эмиссией (смена материала).
    /// Салон (интерьер, щиток, брелок) рисуется только от 1-го лица; снаружи — упрощённая «кабина».
    /// </summary>
    public sealed class CarCabin : MonoBehaviour
    {
        public enum Blink { Off, Left, Right, Hazard }

        /// <summary>Салон машины, в которой сидит игрок (для кнопок на экране).</summary>
        public static CarCabin Active { get; private set; }

        ArcadeCar _car;
        CarRig _rig;
        CarFeel F => _car.FeelData;

        // ---- состояние (видно автопрогону)
        public int HeadMode { get; private set; }          // 0 выкл, 1 ближний, 2 дальний
        public Blink Blinker { get; private set; }
        public bool BlinkLit { get; private set; }
        public int BlinkToggles { get; private set; }
        public bool Dome { get; private set; }
        public bool Wipers { get; private set; }
        public bool RadioOn { get; private set; }
        public int Station { get; private set; }
        public float RadioVolume { get; private set; } = 1f;
        public bool Braking { get; private set; }
        public bool Reversing { get; private set; }
        public Odometer Odo { get; private set; }
        public float Fuel { get; private set; } = 0.7f;
        public float Temp { get; private set; } = 0.15f;
        /// <summary>Показания стрелок: км/ч и тыс. об/мин (как их видно на шкале).</summary>
        public float SpeedoKmh => _speed.Value;
        public float TachoK => _rpm.Value;
        public float PlushAngleDeg => new Vector2(_plushP.Angle.x, _plushP.Angle.y).magnitude * Mathf.Rad2Deg;
        public bool InteriorVisible { get; private set; }
        /// <summary>Станция поймана и звучит.</summary>
        public bool RadioPlaying => RadioOn && _tuneT <= 0f && _radio is { Playing: true };

        float _kmh;
        readonly NeedleSpring _speed = new(), _rpm = new(), _fuel = new(), _temp = new();
        readonly Pendulum _plushP = new();

        struct Part
        {
            public Transform T;
            public Quaternion Base; // поворот относительно машины в покое
            public Vector3 Axis;    // ось вращения в осях машины
            public float A0;
            public bool Ok => T;
        }

        Part _nSpeed, _nRpm, _nFuel, _nTemp, _plush, _wipL, _wipR;
        readonly List<Transform> _steer = new();
        readonly List<Renderer> _interior = new(), _shell = new();
        readonly Dictionary<string, List<Renderer>> _lamps = new();
        readonly Dictionary<string, Material[]> _lampOff = new();
        readonly Dictionary<string, int> _lampState = new();
        TextMesh _odoText, _odoTenth, _odoNext, _tripText, _radioText;
        Vector3 _odoTenthPos;
        float _odoLine;
        Light _head, _domeLight;
        SoundLoop _radio; Vector3 _radioAt;
        Transform _sun;
        MeshRenderer _sunStripe;
        Material _sunMat;
        Light _sunLight;
        Vector3 _prevVel;
        float _blinkT, _wipePhase, _saveT, _tuneT, _shakeT;
        bool _wasControlled, _fp;
        string _key;

        public void Init(ArcadeCar car, CarRig rig) { _car = car; _rig = rig; }

        void Start()
        {
            if (!_car) _car = GetComponent<ArcadeCar>();
            _rig ??= _car.Rig ?? CarRig.Default;
            _key = "car.odo." + _rig.name;
            Odo = Odometer.Load(GamePrefs.GetString(_key, ""), _rig.name switch { "Hatch" => 87412.3, "Sedan" => 41205.8, _ => 213940.1 });
            Fuel = GamePrefs.GetFloat("car.fuel." + _rig.name, 0.72f);
            _car.Shifted += () => _rpm.Kick(-F.tachoKick);
            _car.FirstPersonChanged += fp => { _fp = fp; ApplyVisibility(); };
            CollectParts();
            BuildTexts();
            _radioAt = CarRig.V(_rig.radio) + new Vector3(0f, 0f, -0.1f);
            _speed.Value = 0f; _rpm.Value = 0f;
            _fuel.Value = Fuel; _temp.Value = Temp;
            ApplyVisibility();
            ApplyLamps(true);
        }

        void OnDisable() => SaveOdo();
        void OnDestroy() { if (Active == this) Active = null; }

        void SaveOdo()
        {
            if (Odo == null) return;
            GamePrefs.SetString(_key, Odo.Save());
            GamePrefs.SetFloat("car.fuel." + _rig.name, Fuel);
        }

        // ------------------------------------------------------------ части модели

        Transform Find(string part)
        {
            foreach (var t in _car.Visual.GetComponentsInChildren<Transform>(true))
                if (t.name == part + "_LOD0") return t;
            return null;
        }

        Part MakePart(string name, Vector3 axis, float a0 = 0f)
        {
            var t = Find(name);
            if (!t) return default;
            return new Part { T = t, Base = Quaternion.Inverse(transform.rotation) * t.rotation, Axis = axis.normalized, A0 = a0 };
        }

        void Pose(Part p, float angleDeg)
        {
            if (p.Ok) p.T.rotation = transform.rotation * Quaternion.AngleAxis(angleDeg, p.Axis) * p.Base;
        }

        Vector3 GaugeDir(float deg)
        {
            float r = deg * Mathf.Deg2Rad;
            return CarRig.V(_rig.gaugeRight) * Mathf.Sin(r) + CarRig.V(_rig.gaugeUp) * Mathf.Cos(r);
        }

        Part Needle(string g, CarRig.Gauge gauge)
        {
            if (gauge == null) return default;
            var axis = Vector3.Cross(GaugeDir(gauge.min), GaugeDir(gauge.min + 90f)); // поворот от min к max
            return MakePart("needle_" + g, axis, gauge.min);
        }

        void CollectParts()
        {
            _nSpeed = Needle("speed", _rig.gauges.speed);
            _nRpm = Needle("rpm", _rig.gauges.rpm);
            _nFuel = Needle("fuel", _rig.gauges.fuel);
            _nTemp = Needle("temp", _rig.gauges.temp);
            var across = CarRig.V(_rig.wiperAcross, Vector3.right);
            var along = CarRig.V(_rig.wiperAlong, Vector3.up);
            var wAxis = Vector3.Cross(across, along);
            _wipL = MakePart("wiper_L", wAxis);
            _wipR = MakePart("wiper_R", wAxis);
            _plush = MakePart("plush", Vector3.right);
            foreach (var t in _car.Visual.GetComponentsInChildren<Transform>(true))
                if (t.name.StartsWith("steer_LOD")) _steer.Add(t);

            string[] inside = { "interior", "dials", "needle_", "tell_", "odo", "radio", "plush", "dome" };
            foreach (var r in _car.Visual.GetComponentsInChildren<Renderer>(true))
            {
                var n = r.name;
                if (n.StartsWith("cabin")) _shell.Add(r);
                foreach (var p in inside)
                    if (n.StartsWith(p)) { _interior.Add(r); break; }
                foreach (var lamp in new[] { "lamp_head", "lamp_tail", "lamp_blinkL", "lamp_blinkR", "lamp_rev", "dome", "dials",
                                             "tell_L", "tell_R", "tell_beam", "tell_brake", "needle_" })
                    if (n.StartsWith(lamp))
                    {
                        if (!_lamps.TryGetValue(lamp, out var list)) _lamps[lamp] = list = new List<Renderer>();
                        list.Add(r);
                        _lampOff[lamp + "#" + list.Count] = r.sharedMaterials;
                    }
            }
            // салонные части не отбрасывают тень (мелкие, внутри кузова) — дешевле
            foreach (var r in _interior) r.shadowCastingMode = ShadowCastingMode.Off;
        }

        TextMesh Text(string name, Vector3 pos, Vector3 fwd, Vector3 up, float width, string sample, Color col, TextAnchor anchor)
        {
            var go = new GameObject(name); // меряем в начале координат без поворота, потом — на место
            var tm = go.AddComponent<TextMesh>();
            var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            tm.font = font;
            tm.fontSize = 64;
            tm.characterSize = 0.1f;
            tm.anchor = anchor;
            tm.alignment = TextAlignment.Center;
            tm.color = col;
            tm.text = sample;
            var mr = go.GetComponent<MeshRenderer>();
            mr.sharedMaterial = font.material;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
            // ширина образца → нужный размер (TextMesh меряем один раз)
            float cur = mr.bounds.size.x;
            if (cur < 1e-4f) cur = sample.Length * 0.6f * tm.fontSize * tm.characterSize * 0.1f; // запасная оценка
            go.transform.SetParent(transform, false);
            go.transform.localPosition = pos;
            go.transform.localRotation = Quaternion.LookRotation(fwd, up);
            go.transform.localScale = Vector3.one * (width / cur);
            _interior.Add(mr);
            return tm;
        }

        void BuildTexts()
        {
            var fwd = CarRig.V(_rig.gaugeAxis, Vector3.forward);
            var up = CarRig.V(_rig.gaugeUp, Vector3.up);
            var right = CarRig.V(_rig.gaugeRight, Vector3.right);
            if (_rig.odo != null)
            {
                var o = CarRig.V(_rig.odo) - fwd * 0.0025f;
                var white = new Color(0.92f, 0.92f, 0.88f);
                _odoText = Text("OdoDigits", o - right * 0.005f, fwd, up, 0.041f, "000000", white, TextAnchor.MiddleCenter);
                _odoTenthPos = o + right * 0.0225f;
                var red = new Color(1f, 0.45f, 0.35f);
                _odoTenth = Text("OdoTenth", _odoTenthPos, fwd, up, 0.0068f, "0", red, TextAnchor.MiddleCenter);
                _odoNext = Text("OdoNext", _odoTenthPos, fwd, up, 0.0068f, "0", red, TextAnchor.MiddleCenter);
                _odoLine = 0.011f;
                if (_rig.gauges.rpm?.pos != null)
                {
                    var tp = CarRig.V(_rig.gauges.rpm.pos) - up * _rig.gauges.rpm.radius * 0.5f - fwd * 0.0025f;
                    _tripText = Text("Trip", tp, fwd, up, 0.03f, "000.0", new Color(0.75f, 0.95f, 1f), TextAnchor.MiddleCenter);
                }
            }
            if (_rig.radio != null)
            {
                var n = CarRig.V(_rig.radioNormal, Vector3.back);
                var rup = Vector3.ProjectOnPlane(Vector3.up, n).normalized;
                _radioText = Text("RadioScreen", CarRig.V(_rig.radio) + n * 0.002f, -n, rup, 0.07f, "000.0  ДОЙРА FM",
                                  new Color(0.55f, 1f, 0.8f), TextAnchor.MiddleCenter);
                _radioText.text = "";
            }
        }

        // ------------------------------------------------------------ видимость салона

        bool _shot, _shotLight;
        /// <summary>Для съёмки: показать подробный салон (или вид снаружи) и свет без водителя.</summary>
        public void ForShot(bool inside, bool light) { _shot = inside; _shotLight = light; HeadMode = light ? 1 : 0; Dome = light && inside; ApplyVisibility(); }

        void ApplyVisibility()
        {
            bool inside = _shot || _fp && _car.Controlled;
            InteriorVisible = inside;
            foreach (var r in _interior) if (r) r.enabled = inside;
            foreach (var r in _shell) if (r) r.shadowCastingMode = inside ? ShadowCastingMode.ShadowsOnly : ShadowCastingMode.On;
            if (_sunStripe) _sunStripe.enabled = inside;
        }

        // ------------------------------------------------------------ управление (кнопки и клавиши)

        public void CycleHead() { HeadMode = (HeadMode + 1) % 3; Click(); }
        public void SetHead(int mode) { HeadMode = Mathf.Clamp(mode, 0, 2); }
        public void SetBlinker(Blink b) { Blinker = Blinker == b ? Blink.Off : b; _blinkT = 0f; BlinkLit = false; Click(); }
        public void ToggleDome() { Dome = !Dome; Click(); }
        public void ToggleWipers() { Wipers = !Wipers; Click(); }
        public void ResetTrip() { Odo.ResetTrip(); Click(); }

        public void ToggleRadio()
        {
            RadioOn = !RadioOn;
            Click();
            if (RadioOn) Tune(Station);
            else { _radio?.Stop(0.06f); _radio = null; if (_radioText) _radioText.text = ""; }
        }

        public void NextStation()
        {
            if (!RadioOn) { ToggleRadio(); return; }
            Tune((Station + 1) % CarSounds.Stations.Length);
        }

        public void CycleVolume()
        {
            RadioVolume = RadioVolume > 0.9f ? 0.35f : RadioVolume > 0.5f ? 1f : 0.65f;
            Click();
        }

        void Tune(int st)
        {
            Station = st;
            _tuneT = 0.45f; // сначала эфир
            Air("radio_static", 0.03f); Sound.Play("radio_tune", _radioAt, RadioVolume, 1f, transform);
        }

        void Air(string cue, float fade) { _radio?.Stop(0.08f); _radio = Sound.Loop(cue, transform, _radioAt, F.radioVolume / 0.55f * RadioVolume); _radio.Fade = fade; }
        void Click() => Sound.Play("cabin_click", _radioAt, 1f, 1f, transform);

        void ReadKeys()
        {
            var kb = Keyboard.current;
            if (kb != null)
            {
                if (kb.lKey.wasPressedThisFrame) CycleHead();
                if (kb.digit1Key.wasPressedThisFrame) SetBlinker(Blink.Left);
                if (kb.digit2Key.wasPressedThisFrame) SetBlinker(Blink.Hazard);
                if (kb.digit3Key.wasPressedThisFrame) SetBlinker(Blink.Right);
                if (kb.iKey.wasPressedThisFrame) ToggleDome();
                if (kb.kKey.wasPressedThisFrame) ToggleWipers();
                if (kb.mKey.wasPressedThisFrame) ToggleRadio();
                if (kb.nKey.wasPressedThisFrame) NextStation();
                if (kb.bKey.wasPressedThisFrame) CycleVolume();
                if (kb.tKey.wasPressedThisFrame) ResetTrip();
            }
            // от 1-го лица: тап по магнитоле — включить / следующая станция
            var p = Pointer.current;
            if (_fp && p != null && p.press.wasPressedThisFrame && _rig.radio != null)
            {
                if (EventSystem.current && EventSystem.current.IsPointerOverGameObject()) return;
                var cam = Camera.main;
                if (!cam) return;
                var ray = cam.ScreenPointToRay(p.position.ReadValue());
                var c = transform.TransformPoint(CarRig.V(_rig.radio));
                var toC = c - ray.origin;
                float along = Vector3.Dot(toC, ray.direction);
                if (along > 0f && along < 2f && (toC - ray.direction * along).magnitude < 0.08f) NextStation();
            }
        }

        // ------------------------------------------------------------ кадр

        void Update()
        {
            if (Odo == null) return;
            float dt = Time.deltaTime;
            bool ctl = _car.Controlled;
            if (ctl != _wasControlled)
            {
                _wasControlled = ctl;
                if (ctl) { Active = this; CarCabinUi.Show(true); }
                else
                {
                    if (Active == this) { Active = null; CarCabinUi.Show(false); }
                    _fp = false;
                    SaveOdo();
                }
                ApplyVisibility();
            }
            if (ctl) ReadKeys();

            float v = _car.Speed;
            Odo.AddMeters(Mathf.Abs(v) * dt);
            Fuel = Mathf.Max(0.04f, Fuel - Mathf.Abs(v) * dt / 1000f * F.fuelPerKm);
            Temp = Mathf.MoveTowards(Temp, ctl ? 0.5f + 0.06f * _car.Rpm01 : 0.15f, dt * (ctl ? 0.006f : 0.002f));
            if (ctl && Time.time > _saveT) { _saveT = Time.time + 5f; SaveOdo(); }

            Braking = ctl && ((v > 0.5f && _car.Throttle < -0.05f) || (v < -0.5f && _car.Throttle > 0.05f));
            Reversing = ctl && v < -0.3f && _car.Throttle < -0.05f;

            // поворотники
            if (Blinker != Blink.Off)
            {
                _blinkT += dt;
                float half = 0.5f / Mathf.Max(0.2f, F.blinkHz);
                if (_blinkT >= half)
                {
                    _blinkT -= half;
                    BlinkLit = !BlinkLit;
                    BlinkToggles++;
                    if (ctl) Sound.Play("blinker", _rig.Steer, 1f, BlinkLit ? 1.06f : 0.9f, transform);
                }
            }
            else BlinkLit = false;

            // радио: эфир → станция (играет «с середины», будто эфир шёл всё время)
            if (RadioOn)
            {
                if (_radio != null) _radio.Volume = F.radioVolume / 0.55f * RadioVolume;
                if (_tuneT > 0f)
                {
                    _tuneT -= dt;
                    var st = CarSounds.Stations[Station];
                    if (_radioText) _radioText.text = $"{Random.Range(88f, 108f):0.0}  ~ ~ ~";
                    if (_tuneT <= 0f)
                    {
                        Air(st.Cue, 0.2f);
                        if (_radioText) _radioText.text = $"{st.Freq}  {st.Name}";
                    }
                }
            }

            ApplyLamps(false);
            UpdateHeadLight(ctl);
        }

        void LateUpdate()
        {
            if (Odo == null) return;
            float dt = Mathf.Max(1e-4f, Time.deltaTime);
            var f = F;
            float v = _car.Speed;
            bool show = InteriorVisible;

            // стрелки (считаются всегда у машины игрока — автопрогон сверяет показания)
            if (_car.Controlled || _speed.Value > 0.5f)
            {
                float kmh = Mathf.Abs(v) * 3.6f, rise = Mathf.Clamp((kmh - _kmh) / dt, -60f, 60f); _kmh = kmh;
                _speed.Step(kmh, dt, f.needleFreq * 1.5f, f.needleDamping, rise);      // скорость роста — чтобы на ровном разгоне стрелка не отставала
                float rpmT = _car.Controlled ? GaugeMath.Rpm(_car.Rpm01, v, _car.Throttle, _rig.rpmMax) : 0f;
                _rpm.Step(rpmT, dt, f.needleFreq * 1.4f, f.needleDamping * 0.8f);
                _fuel.Step(Fuel, dt, 0.4f, 1f);
                _temp.Step(Temp, dt, 0.4f, 1f);
            }
            if (show)
            {
                var g = _rig.gauges;
                if (g.speed != null) Pose(_nSpeed, GaugeMath.Angle(Mathf.Max(0f, _speed.Value), _rig.speedMax, g.speed.min, g.speed.max) - g.speed.min);
                if (g.rpm != null) Pose(_nRpm, GaugeMath.Angle(Mathf.Max(0f, _rpm.Value), _rig.rpmMax, g.rpm.min, g.rpm.max) - g.rpm.min);
                if (g.fuel != null) Pose(_nFuel, GaugeMath.Angle(_fuel.Value, 1f, g.fuel.min, g.fuel.max) - g.fuel.min);
                if (g.temp != null) Pose(_nTemp, GaugeMath.Angle(_temp.Value, 1f, g.temp.min, g.temp.max) - g.temp.min);
                UpdateOdoText();
            }

            // ишак-брелок: маятник от ускорений машины
            var vel = _car.Velocity;
            var accW = (vel - _prevVel) / dt;
            _prevVel = vel;
            if (_plush.Ok && (show || _car.Controlled))
            {
                var acc = transform.InverseTransformDirection(Vector3.ClampMagnitude(accW, 30f)) * f.plushGain;
                _plushP.Step(acc, dt, f.plushLength, f.plushDamping);
                var a = _plushP.Angle * Mathf.Rad2Deg;
                if (show)
                    _plush.T.rotation = transform.rotation * Quaternion.AngleAxis(a.y, Vector3.forward) *
                                        Quaternion.AngleAxis(-a.x, Vector3.right) * _plush.Base;
            }

            // дворники
            if (Wipers || _wipePhase > 0f)
            {
                float was = _wipePhase; _wipePhase += dt * 2f * Mathf.PI / 1.3f;
                if ((int)(was / Mathf.PI + 0.98f) != (int)(_wipePhase / Mathf.PI + 0.98f)) Sound.Play("wiper", new Vector3(0f, 1.3f, _rig.Steer.z + 0.5f), 1f, 1f, transform);   // взмах туда и обратно
                if (!Wipers && _wipePhase >= 2f * Mathf.PI) _wipePhase = 0f;
                _wipePhase %= 2f * Mathf.PI * (Wipers ? 1f : 2f);
                float k = 0.5f - 0.5f * Mathf.Cos(_wipePhase);
                Pose(_wipL, 88f * k);
                Pose(_wipR, 80f * k);
            }

            // дрожь руля на холостых
            if (_car.Controlled && Mathf.Abs(v) < 0.6f && f.idleShake > 0f && _steer.Count > 0)
            {
                _shakeT += dt;
                float s = f.idleShake * (Mathf.Sin(_shakeT * 2f * Mathf.PI * 23f) * 0.7f + Mathf.Sin(_shakeT * 2f * Mathf.PI * 37f) * 0.3f);
                var ax = transform.TransformDirection(_rig.SteerAxis);
                foreach (var t in _steer) t.rotation = Quaternion.AngleAxis(s, ax) * t.rotation;
            }

            if (show) UpdateSunStripe();
        }

        void UpdateOdoText()
        {
            if (!_odoText) return;
            _odoText.text = Odo.Digits;
            // барабан десятых: текущая цифра уезжает вверх, следующая приходит снизу (последние 25% оборота)
            float roll = Mathf.InverseLerp(0.75f, 1f, Odo.Roll);
            var up = CarRig.V(_rig.gaugeUp, Vector3.up);
            _odoTenth.text = Odo.Tenth.ToString();
            _odoNext.text = ((Odo.Tenth + 1) % 10).ToString();
            _odoTenth.transform.localPosition = _odoTenthPos + up * _odoLine * roll;
            _odoNext.transform.localPosition = _odoTenthPos - up * _odoLine * (1f - roll);
            var c = _odoTenth.color; c.a = 1f - roll; _odoTenth.color = c;
            c.a = roll; _odoNext.color = c;
            if (_tripText) _tripText.text = Odo.Trip;
        }

        // ------------------------------------------------------------ свет

        static readonly Dictionary<int, Material> GlowCache = new();

        static Material Glow(Color c, float intensity)
        {
            int key = (Mathf.RoundToInt(c.r * 255) << 24) ^ (Mathf.RoundToInt(c.g * 255) << 16) ^ (Mathf.RoundToInt(c.b * 255) << 8)
                      ^ Mathf.RoundToInt(intensity * 10f);
            if (GlowCache.TryGetValue(key, out var m) && m) return m;
            var src = RideAssets.Load()?.LampGlow;
            m = src ? new Material(src) : new Material(Shader.Find("Universal Render Pipeline/Lit"));
            m.name = $"CarGlow_{key:X}";
            m.SetColor("_BaseColor", c);
            m.SetColor("_EmissionColor", c * intensity);
            m.EnableKeyword("_EMISSION");
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            GlowCache[key] = m;
            return m;
        }

        /// <summary>Состояние группы: 0 — выкл (родной материал), иначе — светящийся материал своего цвета.</summary>
        void SetLamp(string group, int state, Color c, float intensity, bool force)
        {
            if (!_lamps.TryGetValue(group, out var list)) return;
            if (!force && _lampState.TryGetValue(group, out var old) && old == state) return;
            _lampState[group] = state;
            for (int i = 0; i < list.Count; i++)
            {
                var r = list[i];
                if (!r) continue;
                if (state == 0) r.sharedMaterials = _lampOff[group + "#" + (i + 1)];
                else
                {
                    var g = Glow(c, intensity);
                    var mats = r.sharedMaterials;
                    for (int k = 0; k < mats.Length; k++) mats[k] = g;
                    r.sharedMaterials = mats;
                }
            }
        }

        void ApplyLamps(bool force)
        {
            bool on = HeadMode > 0;
            var amber = new Color(1f, 0.6f, 0.12f);
            SetLamp("lamp_head", HeadMode, new Color(1f, 0.96f, 0.86f), HeadMode == 2 ? 4f : 2.5f, force);
            SetLamp("lamp_tail", Braking ? 2 : on ? 1 : 0, new Color(1f, 0.08f, 0.06f), Braking ? 4f : 1.4f, force);
            bool l = BlinkLit && (Blinker == Blink.Left || Blinker == Blink.Hazard);
            bool r = BlinkLit && (Blinker == Blink.Right || Blinker == Blink.Hazard);
            SetLamp("lamp_blinkL", l ? 1 : 0, amber, 4f, force);
            SetLamp("lamp_blinkR", r ? 1 : 0, amber, 4f, force);
            SetLamp("lamp_rev", Reversing ? 1 : 0, new Color(1f, 1f, 0.95f), 3f, force);
            SetLamp("dome", Dome ? 1 : 0, new Color(1f, 0.9f, 0.7f), 3f, force);
            // щиток: подсветка шкал и стрелок с фарами, контрольные лампы
            float glow = F.dashGlow;
            SetLamp("dials", on && glow > 0f ? 1 : 0, new Color(0.75f, 0.95f, 1f), glow, force);
            SetLamp("needle_", on && glow > 0f ? 1 : 0, new Color(1f, 0.45f, 0.1f), glow * 1.5f, force);
            SetLamp("tell_L", l ? 1 : 0, new Color(0.2f, 1f, 0.3f), 3f, force);
            SetLamp("tell_R", r ? 1 : 0, new Color(0.2f, 1f, 0.3f), 3f, force);
            SetLamp("tell_beam", HeadMode == 2 ? 1 : 0, new Color(0.2f, 0.45f, 1f), 3f, force);
            bool park = _car.Controlled && Mathf.Abs(_car.Speed) < 0.2f && Mathf.Abs(_car.Throttle) < 0.05f;
            SetLamp("tell_brake", park ? 1 : 0, new Color(1f, 0.15f, 0.1f), 3f, force);
        }

        void UpdateHeadLight(bool ctl)
        {
            ctl |= _shotLight;
            bool want = ctl && HeadMode > 0;
            if (want && !_head)
            {
                var go = new GameObject("Headlight");
                go.transform.SetParent(transform, false);
                var hp = CarRig.V(_rig.headlightL, new Vector3(-0.5f, 0.75f, 1.7f));
                go.transform.localPosition = new Vector3(0f, hp.y, hp.z + 0.1f);
                go.transform.localRotation = Quaternion.Euler(6f, 0f, 0f);
                _head = go.AddComponent<Light>();
                _head.type = LightType.Spot;
                _head.shadows = LightShadows.None;
                _head.color = new Color(1f, 0.95f, 0.85f);
            }
            if (_head)
            {
                _head.enabled = want;
                bool high = HeadMode == 2;
                _head.intensity = high ? F.headHigh : F.headLow;
                _head.range = F.headRange * (high ? 2f : 1f);
                _head.spotAngle = high ? 50f : 75f;
                _head.innerSpotAngle = high ? 20f : 35f;
            }
            bool dome = ctl && Dome && _rig.dome != null;
            if (dome && !_domeLight)
            {
                var go = new GameObject("DomeLight");
                go.transform.SetParent(transform, false);
                go.transform.localPosition = CarRig.V(_rig.dome) - Vector3.up * 0.36f;   // у самой обивки точечный свет выжигает потолок
                _domeLight = go.AddComponent<Light>();
                _domeLight.type = LightType.Point;
                _domeLight.shadows = LightShadows.None;
                _domeLight.range = 2.2f;
                _domeLight.intensity = 0.4f;
                _domeLight.color = new Color(1f, 0.88f, 0.68f);
            }
            if (_domeLight) _domeLight.enabled = dome;
        }

        // ------------------------------------------------------------ солнечная полоса на торпедо

        void UpdateSunStripe()
        {
            if (_rig.dashTop == null || _rig.dashTop.Length < 3) return;
            if (!_sunStripe)
            {
                _sunLight = RenderSettings.sun;
                if (!_sunLight)
                    foreach (var l in FindObjectsByType<Light>(FindObjectsSortMode.None))
                        if (l.type == LightType.Directional) { _sunLight = l; break; }
                var go = new GameObject("SunStripe");
                go.transform.SetParent(transform, false);
                var mf = go.AddComponent<MeshFilter>();
                float y = _rig.dashTop[0] + 0.006f, z0 = _rig.dashTop[1], z1 = _rig.dashTop[2] + 0.05f;
                var mesh = new Mesh { name = "SunStripe" };
                mesh.vertices = new[] { new Vector3(-0.07f, y, z1), new Vector3(0.07f, y, z1), new Vector3(-0.07f, y, z0), new Vector3(0.07f, y, z0) };
                mesh.uv = new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(0, 1), new Vector2(1, 1) };
                mesh.colors = new[] { new Color(1, 1, 1, 0.2f), new Color(1, 1, 1, 0.2f), Color.white, Color.white };
                mesh.triangles = new[] { 0, 2, 1, 1, 2, 3 };
                mesh.RecalculateBounds();
                mf.sharedMesh = mesh;
                _sunStripe = go.AddComponent<MeshRenderer>();
                _sunMat = new Material(Canvas.GetDefaultCanvasMaterial());
                _sunStripe.sharedMaterial = _sunMat;
                _sunStripe.shadowCastingMode = ShadowCastingMode.Off;
                _sunStripe.receiveShadows = false;
                _sun = go.transform;
            }
            _sunStripe.enabled = true;
            if (!_sunLight) { _sunStripe.enabled = false; return; }
            // солнце спереди-сверху светит сквозь лобовое: полоса там, куда падает край стойки
            var toSun = transform.InverseTransformDirection(-_sunLight.transform.forward);
            float vis = Mathf.Clamp01(toSun.y * 2f) * Mathf.Clamp01((toSun.z + 0.4f) * 1.5f) * Mathf.Clamp01(_sunLight.intensity);
            float x = Mathf.Clamp(-toSun.x / Mathf.Max(0.25f, toSun.y + toSun.z) * 0.35f, -_rig.dashHalfW + 0.12f, _rig.dashHalfW - 0.12f);
            _sun.localPosition = new Vector3(x, 0f, 0f);
            float a = F.sunStripe * vis;
            _sunMat.color = new Color(1f, 0.85f, 0.55f, a);
            _sunStripe.enabled = a > 0.005f;
        }
    }
}
