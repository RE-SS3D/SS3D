using SS3D.Systems.Tile.MapEditor.TileGroups;
using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Tile.MapEditor.Commands
{
    /// <summary>
    /// The rooms (areas) of a map as the range commands see them: who owns a cell, and a membership edit that undoes.
    /// The editor binds the area system behind this; a command never reaches for it directly, so EditMode can stand in.
    /// </summary>
    public interface IMapEditorRooms
    {
        /// <summary>False on a map whose rooms follow its walls: there is no membership to carry then.</summary>
        bool IsAuthored { get; }

        /// <summary>The room standing on <paramref name="cell"/>; 0 for none.</summary>
        ushort RoomAt(Vector2Int cell);

        /// <summary>
        /// Gives each cell its room (0 for none) and retires a room left with no floor. Null when nothing changed.
        /// Call it once the floors stand where they are going to, as the retiring reads them.
        /// </summary>
        IRoomMembershipChange Assign(IReadOnlyDictionary<Vector2Int, ushort> rooms);

        /// <summary>What <paramref name="room"/> is, for a template to bring along; false when there is none.</summary>
        bool TryDescribe(ushort room, out TileGroupRoom described);

        /// <summary>
        /// Makes <paramref name="rooms"/>, none of them needing power, and gives each cell the one it names (counted from 1).
        /// A name already on the map gets a number after it. Null when nothing changed.
        /// </summary>
        IRoomMembershipChange Bring(IReadOnlyList<TileGroupRoom> rooms, IReadOnlyDictionary<Vector2Int, ushort> cells);
    }

    /// <summary>One <see cref="IMapEditorRooms.Assign"/>, to take back.</summary>
    public interface IRoomMembershipChange
    {
        void Undo();
    }
}
