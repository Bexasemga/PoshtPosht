using UnityEngine;

namespace Posht.Riding
{
    /// <summary>То, на что садится игрок: ишак, машина.</summary>
    public interface IMountable
    {
        Vector3 MountPoint { get; }
        float MountRadius { get; }
        string MountLabel { get; }
        string BoostLabel { get; }
        string HornLabel { get; }
        Transform Seat { get; }
        Vector3 SeatOffset { get; }
        bool SeatedPose { get; }
        bool CanDismount { get; }
        Vector3 ExitPoint { get; }
        IRideCameraTarget CameraTarget { get; }
        (Vector3 left, Vector3 right)? Grips { get; }
        void SetRider(bool riding, Transform rider);
    }
}
