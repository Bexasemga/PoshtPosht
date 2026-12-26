using System.Collections.Generic;
using Posht.Core;
using Posht.Gameplay.Player;
using UnityEngine;

namespace Posht.Riding
{
    /// <summary>
    /// Пешком от первого лица: «ВЗЯТЬ» предмет под взглядом (подсветка цели), «ОСМОТР» — поднести к глазам и крутить
    /// свайпом/мышью, «ПОЛОЖИТЬ» — на поверхность под взглядом или аккуратно бросить перед собой.
    /// Работает после RidingLab (порядок 100) и перекрывает его кнопки только пешком от первого лица.
    /// </summary>
    [DefaultExecutionOrder(100)]
    public sealed class FootGrab : MonoBehaviour
    {
        static readonly int PlaceMask = ~((1 << ProjectLayers.Player) | (1 << ProjectLayers.NPC) | (1 << ProjectLayers.Cart)
                                          | (1 << ProjectLayers.Triggers) | (1 << ProjectLayers.Cargo) | (1 << 2));

        public static FootGrab Instance { get; private set; }

        readonly HandsMachine _m = new();
        readonly List<GrabCandidate> _cands = new();
        readonly List<Grabbable> _items = new();
        RidingLab _lab;
        FootRideTarget _foot;
        PlayerMotor _motor;
        FpvHands _hands;
        Camera _cam;
        Grabbable _held;
        bool _pressGrab, _pressInspect;

        public Grabbable Target { get; private set; }
        public Grabbable Held => _held;
        public HandsState State => _m.State;
        public FpvHands Hands => _hands;
        /// <summary>Как положили последний предмет (для отчёта автопрогона).</summary>
        public string LastPlace { get; private set; } = "";

        /// <summary>Подключить руки и столик с предметами к полигону (одна строка в RidingLab.Awake).</summary>
        public static void Install(RidingLab lab)
        {
            var go = new GameObject("[FootGrab]");
            go.transform.SetParent(lab.transform, false);
            var g = go.AddComponent<FootGrab>();
            g._lab = lab;
            g._foot = lab.Player.GetComponent<FootRideTarget>();
            g._motor = lab.Player.GetComponent<PlayerMotor>();
            g._cam = lab.Cam.GetComponent<Camera>();
            g._hands = FpvHands.Create(g._cam, g._foot, () => g._motor ? g._motor.HorizontalSpeed : 0f, lab.Paving);
            LabItems.Spawn(lab.transform, lab.Paving);
        }

        void Awake() => Instance = this;
        void OnDestroy() { if (Instance == this) Instance = null; }

        /// <summary>Нажатия для автопрогона.</summary>
        public void PressGrab() => _pressGrab = true;
        public void PressInspect() => _pressInspect = true;

        void Update()
        {
            if (!_lab || !_foot) return;
            var input = RideInput.Instance;
            bool grab = input.GrabPressed || _pressGrab;
            bool inspect = _pressInspect || (_m.State != HandsState.Empty && _lab.Riding == null && input.BoostPressed);
            _pressGrab = _pressInspect = false;

            bool active = _lab.Riding == null && _foot.IsFirstPerson;
            if (!active)
            {
                if (_m.State != HandsState.Empty) PutDown(forceFeet: true);
                SetTarget(null);
                if (_lab.Riding == null) _lab.Ui.SetButton(RideTouchControls.Btn.Grab, "ВЗЯТЬ", false);
                return;
            }

            var ui = _lab.Ui;
            if (_m.State == HandsState.Empty)
            {
                SetTarget(FindTarget());
                ui.SetButton(RideTouchControls.Btn.Grab, _m.GrabLabel, Target);
                ui.SetButton(RideTouchControls.Btn.Boost, "ОСМОТР", false);
                if (grab && Target) Take(Target);
            }
            else
            {
                ui.SetButton(RideTouchControls.Btn.Grab, _m.GrabLabel, true);
                ui.SetButton(RideTouchControls.Btn.Boost, _m.InspectLabel, true);
                if (inspect) _m.ToggleInspect();
                else if (grab) { PutDown(forceFeet: false); return; }
            }
            if (_hands) _hands.State = _m.State;

            if (_held)
            {
                var t = _held.transform;
                float k = 1f - Mathf.Exp(-14f * Time.deltaTime);
                t.localPosition = Vector3.Lerp(t.localPosition, Vector3.zero, k);
                if (_m.State == HandsState.Inspecting)
                {
                    // взгляд не двигается — свайп крутит предмет
                    var look = input.ConsumeLookDegrees(Time.deltaTime, Feel.Comfort.lookSensitivity) * Feel.Walk.inspectSpin;
                    t.Rotate(_cam.transform.up, -look.x, Space.World);
                    t.Rotate(_cam.transform.right, look.y, Space.World);
                }
            }
        }

        Grabbable FindTarget()
        {
            _cands.Clear(); _items.Clear();
            foreach (var g in Grabbable.All)
            {
                if (g.Held) continue;
                _items.Add(g);
                _cands.Add(new GrabCandidate(g.Center, g.Radius));
            }
            var w = Feel.Walk;
            int i = GrabLogic.PickTarget(_cam.transform.position, _cam.transform.forward, _cands, w.reach, w.grabCone);
            if (i < 0) return null;
            // за стеной не берём
            var c = _items[i];
            var to = c.Center - _cam.transform.position;
            if (Physics.Raycast(_cam.transform.position, to.normalized, out var hit, to.magnitude - c.Radius, PlaceMask, QueryTriggerInteraction.Ignore)
                && !hit.transform.IsChildOf(c.transform)) return null;
            return c;
        }

        void SetTarget(Grabbable g)
        {
            if (Target == g) return;
            if (Target) Target.Highlighted = false;
            Target = g;
            if (g) g.Highlighted = true;
        }

        void Take(Grabbable g)
        {
            SetTarget(null);
            if (!_m.Grab(Grabbable.All.IndexOf(g))) return;
            _held = g;
            g.Take(_hands ? _hands.Hold : _cam.transform);
            _lab.Ui.Flash(g.Title, Color.white, 0.7f);
            Haptics.Pulse(12, 0.4f);
        }

        /// <summary>
        /// Свободное место у точки взгляда: под всем предметом есть опора (не край стола) и рядом не лежит другой предмет —
        /// иначе физика расталкивает их и предмет слетает на землю. Нет такого места в 0.45 м — кладём куда смотрели.
        /// </summary>
        static Vector3 ClearSpot(Vector3 p, Grabbable item)
        {
            float r = item.Radius;
            bool Fits(Vector3 q)
            {
                for (int i = 0; i < 8; i++)
                    if (!Physics.Raycast(q + Quaternion.Euler(0f, 45f * i, 0f) * Vector3.forward * (r * 0.8f) + Vector3.up * 0.1f, Vector3.down, 0.2f, PlaceMask, QueryTriggerInteraction.Ignore)) return false;
                foreach (var g in Grabbable.All)
                {
                    if (g == item || g.Held) continue;
                    var d = g.Center - q;
                    if (Mathf.Abs(d.y) < 0.4f && new Vector2(d.x, d.z).magnitude < r + g.Radius + 0.01f) return false;
                }
                return true;
            }
            if (Fits(p)) return p;
            for (int ring = 1; ring <= 5; ring++)
                for (int i = 0; i < 12; i++)
                {
                    var q = p + Quaternion.Euler(0f, 30f * i, 0f) * Vector3.forward * (0.09f * ring);
                    if (Fits(q)) return q;
                }
            return p;
        }

        void PutDown(bool forceFeet)
        {
            var g = _held;
            _held = null;
            _m.Release();
            if (_hands) _hands.State = HandsState.Empty;
            if (!g) return;
            var cam = _cam.transform;
            var flat = Vector3.ProjectOnPlane(cam.forward, Vector3.up);
            flat = flat.sqrMagnitude < 1e-4f ? _lab.Player.forward : flat.normalized;
            var rot = Quaternion.LookRotation(flat);
            var feet = _lab.Player.position + flat * 0.6f;
            RaycastHit h = default;
            float reach = Feel.Walk.reach;
            bool hit = !forceFeet && Physics.Raycast(cam.position, cam.forward, out h, reach, PlaceMask, QueryTriggerInteraction.Ignore);
            string how = forceFeet ? "у ног" : hit ? $"взгляд → {h.collider.name} (n.y {h.normal.y:0.00}, {h.distance:0.00} м)" : $"взгляд мимо (дальше {reach:0.0} м)";
            if (!forceFeet && !(hit && h.normal.y > 0.6f))
            {
                // Луч взгляда кончился в воздухе или упёрся в бок (край стола, другой предмет): ищем ровную поверхность
                // прямо под концом луча — «кладу туда, куда смотрю», а не бросок на землю. Раньше при взгляде чуть дальше
                // края стола (дальность руки 1.8 м) лепёшка улетала на землю.
                var end = hit ? h.point - cam.forward * 0.05f : cam.position + cam.forward * reach;
                if (Physics.Raycast(end + Vector3.up * 0.3f, Vector3.down, out var d, 2.5f, PlaceMask, QueryTriggerInteraction.Ignore) && d.normal.y > 0.6f)
                {
                    h = d; hit = true;
                    how += $"; под концом луча → {d.collider.name} (y {d.point.y:0.00})";
                }
            }
            if (hit && !forceFeet && h.normal.y > 0.6f) h.point = ClearSpot(h.point, g);
            if (forceFeet || (hit && h.normal.y > 0.6f))
                g.Put(GrabLogic.PlacePoint(hit, hit ? h.point : default, hit ? h.normal : Vector3.up, g.HalfHeight, feet), rot, Vector3.zero);
            else
            {
                g.Put(g.transform.position, rot, cam.forward * Feel.Walk.dropSpeed); // некуда положить — аккуратно бросить
                how += "; бросил";
            }
            LastPlace = how;
            Haptics.Pulse(8, 0.3f);
        }
    }
}
