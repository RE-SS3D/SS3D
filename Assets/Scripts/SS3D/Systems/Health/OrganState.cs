using System;

namespace SS3D.Systems.Health
{
    [Serializable]
    public struct OrganState
    {
        public OrganType Type;
        public float FunctionPercent;
        public bool IsCritical;

        public static OrganState Default(OrganType type) => new()
        {
            Type = type,
            FunctionPercent = 100f,
            IsCritical = false,
        };

        /// <summary>
        /// What everyone is sent of a function: a whole percent, rounded up, so an organ that mends a twentieth of one a second
        /// (<see cref="OrganSimulation.Recover"/>) isn't sent every second, and one that still works never reads as stopped.
        /// </summary>
        public static float SentPercent(float functionPercent) =>
            functionPercent <= 0f ? 0f : Math.Max(1f, MathF.Ceiling(functionPercent - 0.01f));
    }
}
