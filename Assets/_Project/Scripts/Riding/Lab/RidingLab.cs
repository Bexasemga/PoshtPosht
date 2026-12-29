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
        RideController _ride;
        PlayerMotor _motor;
        FootRideTarget _foot;
        Transform _player;

        public IMountable Riding => _ride.Riding;
        public RideCamera Cam => _cam;
        public Transform Player => _player;
        public RideTouchControls Ui => _ui;
        public RideController Ride => _ride;

        void Awake()
        {
            Current = this;
            Feel.RegisterAll();
            Application.targetFrameRate = 0;
            BuildTrack();
            _cam = (Camera.main ? Camera.main.gameObject : new GameObject("Main Camera", typeof(Camera)) { tag = "MainCamera" }).AddComponent<RideCamera>();
            _ui = RideTouchControls.Create();
            Posht.Audio.Sound.Install(_cam.GetComponent<Camera>(), () => _player ? _player.position + Vector3.up * 1.6f : (Vector3?)null);
            SpawnPlayer(new Vector3(0f, 0f, -6f));
            _ride = gameObject.AddComponent<RideController>();
            _ride.Init(_player, _cam, _ui);
            _ride.Dismounted += _ => _cam.SetTarget(_foot, false);
            _ride.AddVehicle(DonkeyFactory.Spawn(DonkeyModel, new Vector3(2.2f, 0f, -3f), 0f, _cam, _ui));
            _cam.SetTarget(_foot, true);
            FootGrab.Install(this); // Фаза 6: руки от первого лица и столик с предметами
        }

        void OnDestroy() { if (Current == this) Current = null; }

        float _step;
        /// <summary>Шаги пешком: на базаре их ведёт Soundscape, на полигоне его нет.</summary>
        void Update()
        {
            float v = _motor ? _motor.HorizontalSpeed : 0f;
            if (Riding != null || v < 0.3f || !_motor.IsGrounded) { _step = 0.3f; return; }
            if ((_step -= v * Time.deltaTime) > 0f) return;
            float run = Mathf.InverseLerp(1.4f, 4.2f, v); _step = Mathf.Lerp(0.68f, 1.15f, run); Posht.Audio.Sound.Play("step_stone", _player.position, Mathf.Lerp(0.5f, 0.85f, run));
        }

        // ------------------------------------------------------------ игрок и транспорт

        void SpawnPlayer(Vector3 pos)
        {
            var go = PlayerPrefab ? Instantiate(PlayerPrefab, pos, Quaternion.identity) : new GameObject("Player");
            go.name = "Player";
            foreach (var mb in go.GetComponents<MonoBehaviour>())
                if (mb is not PlayerMotor) mb.enabled = false; // ввод/тачка/крик базара здесь не нужны
            _motor = go.GetComponent<PlayerMotor>() ?? PlayerRigFactory.Build(go);
            _motor.Init(new RideMoveInput(), _cam.transform);
            _player = go.transform;
            var animDriver = go.GetComponentInChildren<CharacterAnimatorDriver>(true);
            if (animDriver)
            {
                animDriver.enabled = true;
                animDriver.Init(_motor, () => false, () => false, null);
            }
            _foot = go.AddComponent<FootRideTarget>();
            _foot.Init(_motor, go.GetComponentsInChildren<Renderer>(true));
        }

        static Bounds Bounds(GameObject go) => DonkeyFactory.Bounds(go);

        /// <summary>Регистрирует транспорт, созданный не полигоном (машина из Фазы 5).</summary>
        public void AddVehicle(IMountable v) => _ride.AddVehicle(v);
        public void Mount(IMountable v) => _ride.Mount(v);
        public void Dismount() => _ride.Dismount();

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
