using UnityEngine;

namespace SS3D.Systems.Bots
{
    /// <summary>A bot a welder mends (<see cref="BotRepairInteraction"/>).</summary>
    public interface IWeldedBot
    {
        Vector3 WorkPoint { get; }

        /// <summary>It is damaged, and not past mending.</summary>
        bool NeedsWelding { get; }

        /// <summary>Server: one welding is done.</summary>
        void ServerWelded();
    }
}
