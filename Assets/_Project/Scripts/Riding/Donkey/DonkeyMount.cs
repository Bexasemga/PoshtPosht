using UnityEngine;

namespace Posht.Riding
{
    /// <summary>Посадка на ишака: точка у бока, место в седле, руки на поводьях (IK).</summary>
    public sealed class DonkeyMount : MonoBehaviour, IMountable
    {
        DonkeyRide _ride;

        public void Init(DonkeyRide ride) => _ride = ride;

        public Vector3 MountPoint => transform.position;
        public float MountRadius => 2.6f;
        public string MountLabel => "СЕСТЬ";
        public string BoostLabel => "РЫВОК";
        public string HornLabel => "ИА!";
        public Transform Seat => _ride.Seat;
        public Vector3 SeatOffset => new(0f, -0.92f, 0f); // таз персонажа ≈ 0.92 м над его корнем
        public bool SeatedPose => true;
        public bool CanDismount => _ride.Speed < 2.5f;
        public Vector3 ExitPoint => transform.position - transform.right * 1.1f;
        public IRideCameraTarget CameraTarget => _ride;

        public (Vector3 left, Vector3 right)? Grips
        {
            get
            {
                var s = _ride.Seat;
                var basePos = s.position + transform.forward * 0.38f + Vector3.up * 0.18f;
                return (basePos - transform.right * 0.16f, basePos + transform.right * 0.16f);
            }
        }

        public void SetRider(bool riding, Transform rider)
        {
            _ride.Controlled = riding;
            _ride.HideInFirstPerson = riding ? rider.GetComponentsInChildren<Renderer>(true) : System.Array.Empty<Renderer>();
            if (!riding) _ride.OnFirstPerson(false);
        }
    }
}
