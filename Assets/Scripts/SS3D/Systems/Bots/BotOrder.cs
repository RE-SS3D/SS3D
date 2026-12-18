using UnityEngine;

namespace SS3D.Systems.Bots
{
    /// <summary>What a bot's brain wants its body to do until the next think. The default is to stand still.</summary>
    public readonly struct BotOrder
    {
        public readonly bool Cleaning;
        public readonly bool Moving;
        public readonly Vector2Int Goal;

        private BotOrder(bool cleaning, bool moving, Vector2Int goal)
        {
            Cleaning = cleaning;
            Moving = moving;
            Goal = goal;
        }

        public static BotOrder Wait => default;

        public static BotOrder Clean => new(cleaning: true, moving: false, default);

        public static BotOrder MoveTo(Vector2Int goal) => new(cleaning: false, moving: true, goal);
    }
}
