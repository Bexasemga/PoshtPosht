namespace Posht.Core
{
    /// <summary>
    /// Физические слои проекта. Индексы должны совпадать с ProjectSettings/TagManager
    /// (их выставляет Tools/Posht/Setup/Apply Project Settings).
    /// </summary>
    public static class ProjectLayers
    {
        public const int Player = 8;
        public const int Cart = 9;
        public const int Cargo = 10;
        public const int NPC = 11;
        public const int Environment = 12;
        public const int Triggers = 13;

        public static readonly (int index, string name)[] All =
        {
            (Player, "Player"), (Cart, "Cart"), (Cargo, "Cargo"),
            (NPC, "NPC"), (Environment, "Environment"), (Triggers, "Triggers"),
        };
    }

    public static class SceneNames
    {
        public const string Boot = "Boot";
        public const string Chorsu = "Chorsu";
    }
}
