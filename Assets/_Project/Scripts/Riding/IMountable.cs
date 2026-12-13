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
        /// <summary>Педали ГАЗ/ТОРМОЗ и стрелки на экране (машина), иначе стик и кнопка «подгонять» (ишак).</summary>
        bool Pedals { get; }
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
