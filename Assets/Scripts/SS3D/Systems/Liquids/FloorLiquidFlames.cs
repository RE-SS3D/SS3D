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
        /// metre over the burning surface.
        /// </summary>
        public static bool ServerIsInFire(Vector3 feet) => ServerIsInFire(feet, out _);

        /// <param name="surfaceY">Height of the burning liquid's surface, where its flames stand.</param>
        public static bool ServerIsInFire(Vector3 feet, out float surfaceY)
        {
            surfaceY = feet.y;
            FloorLiquidHazards hazards = FloorLiquidHazards.Server;
            return hazards != null && hazards.IsInFire(feet, out surfaceY);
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
