using SS3D.Systems.Assembly;
using UnityEngine;

namespace SS3D.Systems.Construction
{
    /// <summary>
    /// Forwarding facade to <see cref="AssemblyToolAudio"/> so <c>Furniture</c>, <c>Cargo</c>, and
    /// <c>ConstructionPlacementSubSystem</c> keep their existing call sites while sharing the single /tg/ tool sound table.
    /// </summary>
    public static class ConstructionToolAudio
    {
        public static readonly string[] Welder = AssemblyToolAudio.Welder;
        public static readonly string[] Crowbar = AssemblyToolAudio.Crowbar;
        public const string Placed = AssemblyToolAudio.Placed;
        public const string Wrench = AssemblyToolAudio.Wrench;
        public const string Wirecutters = AssemblyToolAudio.Wirecutters;
        public static readonly string[] Screwdriver = AssemblyToolAudio.Screwdriver;

        /// <summary>Server: a step that spent a sheet, tile or pane sets it in place with a clunk.</summary>
        public static void ServerPlayPlaced(AssemblyStepRule rule, Vector3 position)
        {
            if (rule != null && rule.Requirement is AssemblyRequirementKind.Item or AssemblyRequirementKind.FloorTile)
            {
                AssemblyToolAudio.ServerPlayPlaced(position);
            }
        }

        public static void ServerPlayCrowbar(Vector3 position) => AssemblyToolAudio.ServerPlayCrowbar(position);

        public static void ServerPlayWrench(Vector3 position) => AssemblyToolAudio.ServerPlayWrench(position);

        public static void ServerPlaySecured(Vector3 position) => AssemblyToolAudio.ServerPlaySecured(position);

        public static void ServerPlayScrewdriver(Vector3 position) => AssemblyToolAudio.ServerPlayScrewdriver(position);
    }
}
