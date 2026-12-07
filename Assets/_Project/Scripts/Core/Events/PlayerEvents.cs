namespace Posht.Core.Events
{
    public enum PlayerButton { Grab, Posht, Action, Photo }

    /// <summary>Игрок нажал одну из основных кнопок (из любого устройства ввода).</summary>
    public readonly struct PlayerButtonPressed
    {
        public readonly PlayerButton Button;
        public PlayerButtonPressed(PlayerButton button) => Button = button;
    }
}
