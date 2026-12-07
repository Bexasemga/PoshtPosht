using UnityEngine;

namespace Posht.Gameplay.Player
{
    /// <summary>Что нужно мотору от ввода. Реализация — PlayerInputReader; в тестах — заглушка.</summary>
    public interface IMoveInput
    {
        Vector2 Move { get; }
        bool WalkHeld { get; }
    }
}
