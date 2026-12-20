using UnityEngine;

namespace Posht.Core.Events
{
    /// <summary>Мини-события в зале Чорсу (21.12): воришка, потерявшийся турист, привоз товара.</summary>
    public enum HallEventKind { Thief, LostTourist, Delivery }

    public readonly struct HallEventStarted
    {
        public readonly HallEventKind Kind;
        public readonly Vector3 Position;
        public HallEventStarted(HallEventKind kind, Vector3 position) { Kind = kind; Position = position; }
    }

    public readonly struct HallEventEnded
    {
        public readonly HallEventKind Kind;
        public readonly bool Success;
        public HallEventEnded(HallEventKind kind, bool success) { Kind = kind; Success = success; }
    }
}
