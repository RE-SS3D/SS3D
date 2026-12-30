namespace SS3D.Tests.Recording
{
    /// <summary>
    /// A camera angle on the body being filmed. <see cref="Yaw"/> is where the camera stands around it, in degrees from the way
    /// the scene faces: 0 in front, 90 at its right, 180 behind. Keep it to multiples of 45 in a scene that walks, so the eight ways
    /// the movement keys go line up with the scene's.
    /// </summary>
    public readonly struct Shot
    {
        public readonly string Name;
        public readonly float Yaw;
        public readonly float Pitch;
        public readonly float Distance;
        /// <summary>Metres ahead of the body the camera looks, for a scene that happens in front of it.</summary>
        public readonly float Ahead;
        public readonly bool IsGameView;

        public Shot(string name, float yaw, float pitch, float distance, float ahead = 0.45f)
            : this(name, yaw, pitch, distance, ahead, false)
        {
        }

        private Shot(string name, float yaw, float pitch, float distance, float ahead, bool isGameView)
        {
            Name = name;
            Yaw = yaw;
            Pitch = pitch;
            Distance = distance;
            Ahead = ahead;
            IsGameView = isGameView;
        }

        /// <summary>The player's own camera, zoomed in, with the line-of-sight mask on: what a player sees.</summary>
        public static Shot GameView => new("Game view", 90f, 0f, 0f, 0f, true);

        public static Shot Side => new("Side", 90f, 8f, 2.9f);

        public static Shot OtherSide => new("Other side", -90f, 8f, 2.9f);

        /// <summary>From in front and to the right, a little above.</summary>
        public static Shot Front => new("Front", 45f, 18f, 2.9f);

        /// <summary>Over the left shoulder.</summary>
        public static Shot Behind => new("Behind", -135f, 25f, 2.9f);
    }
}
