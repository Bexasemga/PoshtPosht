using Posht.Gameplay.Player;
using UnityEngine;

namespace Posht.Riding
{
    /// <summary>Ввод движения пешком из RideInput — для PlayerMotor на полигоне.</summary>
    public sealed class RideMoveInput : IMoveInput
    {
        public Vector2 Move => RideInput.Instance.Move;
        public bool WalkHeld => false;
    }
}
