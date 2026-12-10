using UnityEngine;

namespace Posht.Riding
{
    /// <summary>Посадка в микровэн: водительская дверь слева, место за рулём, выход — налево от машины.</summary>
    public sealed class CarMount : MonoBehaviour, IMountable
    {
        ArcadeCar _car;
        public Transform SeatT;

        public void Init(ArcadeCar car, Transform seat) { _car = car; SeatT = seat; }

        public Vector3 MountPoint => transform.position - transform.right * 1.1f + transform.forward * 0.4f;
        public float MountRadius => 2.4f;
        public string MountLabel => "В МАШИНУ";
        public string BoostLabel => "ДРИФТ";
        public string HornLabel => "БИБИ";
        public Transform Seat => SeatT;
        public Vector3 SeatOffset => new(0f, -0.92f, 0f);
        public bool SeatedPose => true;
        public bool CanDismount => Mathf.Abs(_car.Speed) < 2f;
        public Vector3 ExitPoint => transform.position - transform.right * 1.45f + transform.forward * 0.4f;
        public IRideCameraTarget CameraTarget => _car;

        public (Vector3 left, Vector3 right)? Grips
        {
            get
            {
                // руки на ободе руля (ось колонки наклонена к водителю)
                var c = transform.TransformPoint(new Vector3(-0.33f, 1.1f, 1.02f));
                return (c - transform.right * 0.16f, c + transform.right * 0.16f);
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
