using UnityEngine;

namespace Posht.Riding
{
    /// <summary>Посадка в машину: водительская дверь слева, место за рулём, выход — налево (точки — из CarRig).</summary>
    public sealed class CarMount : MonoBehaviour, IMountable
    {
        ArcadeCar _car;
        public Transform SeatT;

        CarRig _rig = CarRig.Default;

        public void Init(ArcadeCar car, Transform seat, CarRig rig = null) { _car = car; SeatT = seat; _rig = rig ?? CarRig.Default; }

        float SeatZ => _rig.Seat.z;
        public Vector3 MountPoint => transform.position - transform.right * (_rig.width * 0.5f + 0.4f) + transform.forward * SeatZ;
        public float MountRadius => 2.4f;
        public string MountLabel => "В МАШИНУ";
        public string BoostLabel => "ДРИФТ";
        public string HornLabel => "БИБИ";
        public bool Pedals => true;
        public Transform Seat => SeatT;
        public Vector3 SeatOffset => new(0f, -0.92f, 0f);
        public bool SeatedPose => true;
        public bool CanDismount => Mathf.Abs(_car.Speed) < 2f;
        public Vector3 ExitPoint => transform.TransformPoint(new Vector3(_rig.Exit.x, 0f, _rig.Exit.z));
        public IRideCameraTarget CameraTarget => _car;

        public (Vector3 left, Vector3 right)? Grips
        {
            get
            {
                // руки на ободе руля (ось колонки наклонена к водителю)
                var c = transform.TransformPoint(_rig.Steer);
                float r = _rig.steerRadius * 0.85f;
                return (c - transform.right * r, c + transform.right * r);
            }
        }

        public void SetRider(bool riding, Transform rider)
        {
            _car.Controlled = riding;
            _car.HideInFirstPerson = riding ? rider.GetComponentsInChildren<Renderer>(true) : System.Array.Empty<Renderer>();
            if (!riding) { _car.OnFirstPerson(false); _car.DriftOverride = null; }
            Haptics.Pulse(riding ? 25 : 15, 0.5f);
        }
    }
}
