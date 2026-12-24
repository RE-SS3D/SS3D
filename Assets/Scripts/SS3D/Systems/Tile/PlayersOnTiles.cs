using System.Collections.Generic;
using SS3D.Core;
using SS3D.Systems.Entities;
using UnityEngine;

namespace SS3D.Systems.Tile
{
    /// <summary>Where the spawned players stand, for the build check (<see cref="TileMap.IsBodyInCell"/>).</summary>
    public static class PlayersOnTiles
    {
        public static bool IsAnyIn(Vector3 gridPosition, MapFrame frame)
        {
            if (!SubSystems.TryGet(out EntitySubSystem entities))
                return false;

            Vector3 cell = TileHelper.GetClosestPosition(gridPosition);
            IReadOnlyList<Entity> players = entities.SpawnedPlayers;
            for (int i = 0; i < players.Count; i++)
            {
                if (players[i] != null && TileHelper.GetClosestPosition(frame.ToMap(players[i].transform.position)) == cell)
                    return true;
            }

            return false;
        }
    }
}
