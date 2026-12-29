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

    /// <summary>Товар обо что-то стукнулся — любой слышный удар, даже без вреда. OnCart — в кузове или о соседний товар.</summary>
    public readonly struct CargoKnocked
    {
        public readonly string ItemId;
        public readonly Vector3 Position;
        public readonly float Speed;
        public readonly bool OnCart;
        public CargoKnocked(string itemId, Vector3 position, float speed, bool onCart) { ItemId = itemId; Position = position; Speed = speed; OnCart = onCart; }
    }

    /// <summary>Игрок взял товар (Taken) или поставил его своей рукой.</summary>
    public readonly struct CargoHandled
    {
        public readonly string ItemId;
        public readonly Vector3 Position;
        public readonly bool Taken;
        public CargoHandled(string itemId, Vector3 position, bool taken) { ItemId = itemId; Position = position; Taken = taken; }
    }

    /// <summary>Товар разбился о землю (дыня, ночь Ф9): предмет выключен, нужны куски и «шмяк».</summary>
    public readonly struct CargoSmashed
    {
        public readonly string ItemId;
        public readonly Vector3 Position;
        public readonly float Speed;
        public CargoSmashed(string itemId, Vector3 position, float speed) { ItemId = itemId; Position = position; Speed = speed; }
    }

    /// <summary>Прохожего задели тачкой/транспортом (ByVehicle) или плечом — для реплик толпы.</summary>
    public readonly struct CrowdBumped
    {
        public readonly Vector3 Position;
        public readonly bool ByVehicle;
        public CrowdBumped(Vector3 position, bool byVehicle) { Position = position; ByVehicle = byVehicle; }
    }

    /// <summary>Просят расступиться: игрок крикнул «Пошт!», загудела машина или закричал ишак. Толпе всё равно, кто, а голос и надпись над головой игрока — только на его собственный крик (Voice).</summary>
    public readonly struct PoshtShouted
    {
        public readonly Vector3 Position;
        public readonly Vector3 Forward;
        public readonly float Radius;
        public readonly bool Voice;
        public PoshtShouted(Vector3 position, Vector3 forward, float radius, bool voice = false) { Position = position; Forward = forward; Radius = radius; Voice = voice; }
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
