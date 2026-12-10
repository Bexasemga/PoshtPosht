using System.Collections.Generic;
using Posht.Core;
using Posht.Gameplay.Player;
using Posht.Gameplay.World;
using UnityEngine;

namespace Posht.Riding
{
    /// <summary>
    /// Полигон езды. Сцена хранит только этот компонент со ссылками на ассеты; трасса собирается при запуске
    /// из примитивов (прямая с лотками для ощущения скорости, повороты, бордюры, горка, узкий проулок, толпа),
    /// поэтому генератор перезапускаемый и YAML руками не правится.
    /// Здесь же — посадка на ишака/машину и переключение вида.
    /// </summary>
    public sealed class RidingLab : MonoBehaviour
    {
        public GameObject PlayerPrefab;
        public GameObject DonkeyModel;
        public GameObject[] PeoplePrefabs = System.Array.Empty<GameObject>();
        public GameObject[] StallModels = System.Array.Empty<GameObject>();
        public Material Ground, Paving, Wall, Accent, Kerb, Stall;

        public static RidingLab Current { get; private set; }

        RideCamera _cam;
        RideTouchControls _ui;
        PlayerMotor _motor;
        Rigidbody _playerRb;
        Collider _playerCol;
        CharacterAnimatorDriver _animDriver;
        RiderPose _riderPose;
        FootRideTarget _foot;
        Transform _player;
        readonly List<IMountable> _vehicles = new();
        IMountable _riding;
        float _mountBlend;

        public IMountable Riding => _riding;
        public RideCamera Cam => _cam;
        public Transform Player => _player;

        void Awake()
        {
            Current = this;
            Feel.RegisterAll();
            ProcAudio.Warm();
            Application.targetFrameRate = 0;
            BuildTrack();
            _cam = (Camera.main ? Camera.main.gameObject : new GameObject("Main Camera", typeof(Camera)) { tag = "MainCamera" }).AddComponent<RideCamera>();
            _ui = RideTouchControls.Create();
            SpawnPlayer(new Vector3(0f, 0f, -6f));
            SpawnDonkey(new Vector3(2.2f, 0f, -3f), 0f);
            _cam.SetTarget(_foot, true);
            FootGrab.Install(this); // Фаза 6: руки от первого лица и столик с предметами
        }

        void OnDestroy() { if (Current == this) Current = null; }

        // ------------------------------------------------------------ игрок и транспорт

        void SpawnPlayer(Vector3 pos)
        {
            var go = PlayerPrefab ? Instantiate(PlayerPrefab, pos, Quaternion.identity) : new GameObject("Player");
            go.name = "Player";
            foreach (var mb in go.GetComponents<MonoBehaviour>())
                if (mb is not PlayerMotor) mb.enabled = false; // ввод/тачка/крик базара здесь не нужны
            _motor = go.GetComponent<PlayerMotor>() ?? PlayerRigFactory.Build(go);
            _motor.Init(new RideMoveInput(), _cam.transform);
            _playerRb = go.GetComponent<Rigidbody>();
            _playerCol = go.GetComponent<Collider>();
            _player = go.transform;
            _animDriver = go.GetComponentInChildren<CharacterAnimatorDriver>(true);
            if (_animDriver)
            {
                _animDriver.enabled = true;
                _animDriver.Init(_motor, () => false, () => false, Grips);
                _riderPose = _animDriver.gameObject.AddComponent<RiderPose>();
            }
            _foot = go.AddComponent<FootRideTarget>();
            _foot.Init(_motor, go.GetComponentsInChildren<Renderer>(true));
        }

        (Vector3 left, Vector3 right)? Grips()
        {
            if (_riding == null || _mountBlend < 0.5f) return null;
            return _riding.Grips;
        }

        void SpawnDonkey(Vector3 pos, float yaw)
        {
            var root = new GameObject("Donkey") { layer = ProjectLayers.Cart };
            root.transform.SetPositionAndRotation(pos, Quaternion.Euler(0, yaw, 0));
            var visual = DonkeyModel ? Instantiate(DonkeyModel, root.transform) : GameObject.CreatePrimitive(PrimitiveType.Cube);
            visual.name = "Visual";
            visual.transform.SetParent(root.transform, false);
            visual.transform.localPosition = Vector3.zero;
            visual.transform.localRotation = Quaternion.identity;
            foreach (var c in visual.GetComponentsInChildren<Collider>()) Destroy(c);
            var anim = visual.AddComponent<DonkeyAnimator>();
            anim.Configure(Feel.Donkey.strideWalk, 0.62f);

            var b = Bounds(visual);
            var col = root.AddComponent<CapsuleCollider>();
            col.direction = 2;
            col.radius = Mathf.Max(0.25f, Mathf.Min(b.extents.x, 0.42f));
            col.height = Mathf.Max(1f, b.size.z * 0.9f);
            col.center = root.transform.InverseTransformPoint(b.center) + Vector3.up * 0.05f;
            col.center = new Vector3(0f, Mathf.Max(col.radius + 0.25f, b.size.y * 0.5f), col.center.z);
            var rb = root.AddComponent<Rigidbody>();
            rb.mass = 180f;

            var seat = new GameObject("Seat").transform;
            seat.SetParent(root.transform, false);
            seat.localPosition = new Vector3(0f, b.size.y * 0.66f, root.transform.InverseTransformPoint(b.center).z - b.size.z * 0.05f);

            var ride = root.AddComponent<DonkeyRide>();
            ride.Visual = visual.transform;
            ride.Seat = seat;
            ride.Cam = _cam;
            ride.Ui = _ui;
            var m = root.AddComponent<DonkeyMount>();
            m.Init(ride);
            _vehicles.Add(m);
        }

        static Bounds Bounds(GameObject go)
        {
            var rs = go.GetComponentsInChildren<Renderer>();
            if (rs.Length == 0) return new Bounds(go.transform.position + Vector3.up * 0.6f, new Vector3(0.5f, 1.2f, 1.6f));
            var b = rs[0].bounds;
            foreach (var r in rs) b.Encapsulate(r.bounds);
            return b;
        }

        /// <summary>Регистрирует транспорт, созданный не полигоном (машина из Фазы 5).</summary>
        public void AddVehicle(IMountable v) => _vehicles.Add(v);
        public RideTouchControls Ui => _ui;

        IMountable Nearest(out float dist)
        {
            IMountable best = null;
            dist = float.MaxValue;
            foreach (var v in _vehicles)
            {
                float d = Vector3.Distance(v.MountPoint, _player.position);
                if (d < dist) { dist = d; best = v; }
            }
            return best;
        }

        void Update()
        {
            var input = RideInput.Instance;
            if (input.CameraPressed) _cam.ToggleView();
            _ui.SetButton(RideTouchControls.Btn.Grab, "ВЗЯТЬ", false); // руки — Фаза 6

            if (_riding == null)
            {
                var near = Nearest(out float d);
                bool can = near != null && d < near.MountRadius;
                _ui.SetButton(RideTouchControls.Btn.Mount, can ? near.MountLabel : "СЕСТЬ", can);
                _ui.SetButton(RideTouchControls.Btn.Boost, "РЫВОК", false);
                _ui.SetButton(RideTouchControls.Btn.Horn, "ИА!", false);
                _ui.SetStatus(can ? "" : $"пешком  {(_motor ? _motor.HorizontalSpeed * 3.6f : 0f):0} км/ч");
                if (can && input.MountPressed) Mount(near);
            }
            else
            {
                _ui.SetButton(RideTouchControls.Btn.Mount, "СЛЕЗТЬ", true);
                _ui.SetButton(RideTouchControls.Btn.Boost, _riding.BoostLabel, true);
                _ui.SetButton(RideTouchControls.Btn.Horn, _riding.HornLabel, true);
                if (input.MountPressed && _riding.CanDismount) Dismount();
            }
            _mountBlend = Mathf.MoveTowards(_mountBlend, _riding != null ? 1f : 0f, Time.deltaTime * 4f);
            if (_riderPose) _riderPose.Weight = _riding is { SeatedPose: true } ? _mountBlend : 0f;
        }

        public void Mount(IMountable v)
        {
            _riding = v;
            _motor.enabled = false;
            _playerRb.isKinematic = true;
            _playerRb.interpolation = RigidbodyInterpolation.None;
            _playerCol.enabled = false;
            _player.SetParent(v.Seat, false);
            _player.localPosition = v.SeatOffset;
            _player.localRotation = Quaternion.identity;
            if (_animDriver) _animDriver.Seated = true;
            v.SetRider(true, _player);
            _cam.SetTarget(v.CameraTarget, false);
            Haptics.Pulse(20, 0.5f);
        }

        public void Dismount()
        {
            var v = _riding;
            _riding = null;
            v.SetRider(false, _player);
            _player.SetParent(null, true);
            var exit = v.ExitPoint;
            if (Physics.Raycast(exit + Vector3.up * 2f, Vector3.down, out var hit, 5f, ~0, QueryTriggerInteraction.Ignore)) exit.y = hit.point.y;
            _player.SetPositionAndRotation(exit, Quaternion.Euler(0f, v.CameraTarget.Body.eulerAngles.y, 0f));
            _playerCol.enabled = true;
            _playerRb.isKinematic = false;
            _playerRb.interpolation = RigidbodyInterpolation.Interpolate;
            _playerRb.linearVelocity = Vector3.zero;
            _motor.enabled = true;
            if (_animDriver) _animDriver.Seated = false;
            _cam.SetTarget(_foot, false);
        }

        // ------------------------------------------------------------ трасса

        Transform _track;

        void BuildTrack()
        {
            _track = new GameObject("[Track]").transform;
            Box("Ground", new Vector3(0, -0.5f, 60), new Vector3(260, 1, 320), 0, Ground);

            // главная прямая 140 м: мощёная, вешки каждые 10 м, лотки по сторонам — видно скорость
            Box("Road_Main", new Vector3(0, 0.01f, 60), new Vector3(9, 0.02f, 150), 0, Paving, false);
            for (int i = 0; i <= 14; i++)
            {
                float z = -10 + i * 10;
                Box($"Post_{i}", new Vector3(-5.2f, 0.75f, z), new Vector3(0.18f, 1.5f, 0.18f), 0, i % 5 == 0 ? Accent : Wall);
                Box($"PostR_{i}", new Vector3(5.2f, 0.75f, z), new Vector3(0.18f, 1.5f, 0.18f), 0, i % 5 == 0 ? Accent : Wall);
            }
            int s = 0;
            for (float z = 4; z < 125; z += 9f)
            {
                Stall_(new Vector3(-8.5f, 0, z), 90, s++);
                Stall_(new Vector3(8.5f, 0, z + 4.5f), -90, s++);
            }

            // бордюры на въезде: низкие ступеньки 12 см поперёк дороги
            for (int i = 0; i < 4; i++) Box($"Kerb_{i}", new Vector3(0, 0.06f, 20 + i * 2.5f), new Vector3(9, 0.12f, 0.35f), 0, Kerb);

            // поворот на конце прямой (полукруг R=22) и обратная прямая с горкой
            const float R = 22f;
            var c = new Vector3(R, 0, 135);
            for (int a = 0; a <= 180; a += 10)
            {
                float rad = a * Mathf.Deg2Rad;
                var p = c + new Vector3(-Mathf.Cos(rad) * R, 0, Mathf.Sin(rad) * R);
                Box($"Curve_{a}", p + Vector3.up * 0.014f, new Vector3(9, 0.02f, 4.6f), -a + 90, Paving, false);
                if (a % 30 == 0) Box($"CurvePost_{a}", c + new Vector3(-Mathf.Cos(rad) * (R + 5.3f), 0.75f, Mathf.Sin(rad) * (R + 5.3f)), new Vector3(0.18f, 1.5f, 0.18f), 0, Accent);
            }
            Box("Road_Back", new Vector3(2 * R, 0.01f, 60), new Vector3(9, 0.02f, 150), 0, Paving, false);

            // горка на обратной прямой: подъём 12°, площадка, спуск
            float hz = 90f, rise = 2.4f, len = rise / Mathf.Sin(12f * Mathf.Deg2Rad);
            float run = len * Mathf.Cos(12f * Mathf.Deg2Rad);
            Ramp("Hill_Up", new Vector3(2 * R, rise / 2f, hz + run / 2f), len, 12f, 180f);
            Box("Hill_Top", new Vector3(2 * R, rise - 0.25f, hz - 4f), new Vector3(9, 0.5f, 8), 0, Paving);
            Ramp("Hill_Down", new Vector3(2 * R, rise / 2f, hz - 8f - run / 2f), len, 12f, 0f);

            // узкий проулок 3 м между стенами (как в старом городе) на обратной прямой
            Box("Lane_WallL", new Vector3(2 * R - 1.8f, 1.6f, 30f), new Vector3(0.6f, 3.2f, 24f), 0, Wall);
            Box("Lane_WallR", new Vector3(2 * R + 1.8f, 1.6f, 30f), new Vector3(0.6f, 3.2f, 24f), 0, Wall);
            Box("Lane_BlockL", new Vector3(2 * R - 3.4f, 1.6f, 30f), new Vector3(2.6f, 3.2f, 24f), 0, Wall);
            Box("Lane_BlockR", new Vector3(2 * R + 3.4f, 1.6f, 30f), new Vector3(2.6f, 3.2f, 24f), 0, Wall);

            // площадь с толпой у старта: люди расступаются на «Иа!»/гудок
            Box("Plaza", new Vector3(R, 0.017f, -12f), new Vector3(2 * R + 9, 0.02f, 14f), 0, Paving, false);
            var rnd = new System.Random(7);
            for (int i = 0; i < 12 && PeoplePrefabs.Length > 0; i++)
            {
                var pf = PeoplePrefabs[i % PeoplePrefabs.Length];
                if (!pf) continue;
                var pos = new Vector3(8f + (float)rnd.NextDouble() * 28f, 0f, -16f + (float)rnd.NextDouble() * 8f);
                var go = Instantiate(pf, pos, Quaternion.Euler(0, (float)rnd.NextDouble() * 360f, 0), _track);
                go.AddComponent<LabPedestrian>();
            }

            // морковки у дороги: угостить ишака (+доверие, обида проходит)
            var orange = new Material(Paving ? Paving.shader : Shader.Find("Universal Render Pipeline/Lit")) { color = new Color(1f, 0.5f, 0.1f) };
            var green = new Material(orange) { color = new Color(0.25f, 0.6f, 0.2f) };
            if (orange.HasProperty("_BaseColor")) { orange.SetColor("_BaseColor", new Color(1f, 0.5f, 0.1f)); green.SetColor("_BaseColor", new Color(0.25f, 0.6f, 0.2f)); }
            CarrotPickup.Create(_track, new Vector3(-3.2f, 0f, 60f), orange, green);
            CarrotPickup.Create(_track, new Vector3(2 * R + 3.2f, 0f, 110f), orange, green);
            CarrotPickup.Create(_track, new Vector3(R, 0f, 135f + R - 3f), orange, green);

            // ящики-препятствия на прямой (ишак огибает сам)
            Box("Crate_A", new Vector3(-2f, 0.4f, 48f), new Vector3(0.8f, 0.8f, 0.8f), 15, Stall);
            Box("Crate_B", new Vector3(2.5f, 0.4f, 70f), new Vector3(0.8f, 0.8f, 0.8f), -10, Stall);
        }

        void Stall_(Vector3 pos, float yaw, int i)
        {
            if (StallModels.Length == 0 || !StallModels[i % StallModels.Length])
            {
                Box($"Stall_{i}", pos + Vector3.up * 1.1f, new Vector3(3f, 2.2f, 2f), yaw, Stall);
                return;
            }
            var go = Instantiate(StallModels[i % StallModels.Length], pos, Quaternion.Euler(0, yaw, 0), _track);
            go.name = $"Stall_{i}";
            go.layer = ProjectLayers.Environment;
            if (!go.GetComponentInChildren<Collider>())
            {
                var b = Bounds(go);
                var bc = go.AddComponent<BoxCollider>();
                bc.center = go.transform.InverseTransformPoint(b.center);
                bc.size = Quaternion.Inverse(go.transform.rotation) * b.size;
                bc.size = new Vector3(Mathf.Abs(bc.size.x), Mathf.Abs(bc.size.y), Mathf.Abs(bc.size.z));
            }
        }

        void Ramp(string name, Vector3 center, float length, float angle, float yaw)
        {
            var go = Box(name, center, new Vector3(9, 0.3f, length), 0, Paving);
            go.transform.rotation = Quaternion.Euler(0, yaw, 0) * Quaternion.Euler(-angle, 0, 0);
        }

        GameObject Box(string name, Vector3 pos, Vector3 size, float yaw, Material mat, bool collider = true)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.layer = ProjectLayers.Environment;
            go.transform.SetParent(_track, false);
            go.transform.SetPositionAndRotation(pos, Quaternion.Euler(0, yaw, 0));
            go.transform.localScale = size;
            if (!collider) Destroy(go.GetComponent<Collider>());
            if (mat) go.GetComponent<MeshRenderer>().sharedMaterial = mat;
            go.isStatic = true;
            return go;
        }
    }
}
