using UnityEngine;

namespace Posht.Core.Events
{
    /// <summary>Игрок впрягся в тачку / отпустил её (BrokeAway — тачка вырвалась из рук).</summary>
    public readonly struct CartHarnessChanged
    {
        public readonly bool Harnessed;
        public readonly bool BrokeAway;
        public CartHarnessChanged(bool harnessed, bool brokeAway) { Harnessed = harnessed; BrokeAway = brokeAway; }
    }

    /// <summary>Товар упал на землю (не по воле игрока). Для аналитики cart_spill и шуток наставника.</summary>
    public readonly struct CargoSpilled
    {
        public readonly string ItemId;
        public readonly Vector3 Position;
        public CargoSpilled(string itemId, Vector3 position) { ItemId = itemId; Position = position; }
    }

    /// <summary>Товар ударился в кузове (тряска на бегу, бордюр): помят, дешевеет. Для звука «бум» и подсказок.</summary>
    public readonly struct CargoBruised
    {
        public readonly string ItemId;
        public readonly Vector3 Position;
        public readonly float Damage;     // итоговое повреждение 0..1
        public CargoBruised(string itemId, Vector3 position, float damage) { ItemId = itemId; Position = position; Damage = damage; }
    }

    /// <summary>Игрок крикнул «Пошт!».</summary>
    public readonly struct PoshtShouted
    {
        public readonly Vector3 Position;
        public readonly Vector3 Forward;
        public readonly float Radius;
        public PoshtShouted(Vector3 position, Vector3 forward, float radius) { Position = position; Forward = forward; Radius = radius; }
    }

    /// <summary>Тачка остановилась в зоне доставки.</summary>
    public readonly struct CartDelivered
    {
        public readonly int Count;
        public readonly int Damaged;
        public CartDelivered(int count, int damaged) { Count = count; Damaged = damaged; }
    }

    /// <summary>Короткое сообщение игроку (HUD покажет тост).</summary>
    public readonly struct HintMessage
    {
        public readonly string Text;
        public HintMessage(string text) => Text = text;
    }
}
