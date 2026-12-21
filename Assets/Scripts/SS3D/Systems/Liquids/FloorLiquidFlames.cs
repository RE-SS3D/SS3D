#pragma warning disable SS3D0013 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using System;
using SS3D.Attributes;
using UnityEngine;

namespace SS3D.Systems.Liquids
{
    /// <summary>
    /// Burning liquid on the floor, on the server, for what lies above Liquids: Health sets the bodies standing in it alight
    /// (<c>FloorFireIgnition</c>), as Liquids may not reference Health (a folder cycle, SystemsFolderCycleTests).
    /// </summary>
    public static class FloorLiquidFlames
    {
        /// <summary>Server: every half second while anything burns on the floor.</summary>
        public static event Action ServerBurning;

        /// <summary>
        /// Server: true when the tile under <paramref name="feet"/> burns and they stand in its flames, no more than half a
        /// metre over its floor.
        /// </summary>
        public static bool ServerIsInFire(Vector3 feet)
        {
            FloorLiquidHazards hazards = FloorLiquidHazards.Server;
            return hazards != null && hazards.IsInFire(feet);
        }

        internal static void RaiseBurning() => ServerBurning?.Invoke();

        [SessionReset(StateScope.Domain)]
        private static int ResetStatics()
        {
            ServerBurning = null;
            return 0;
        }
    }
}
