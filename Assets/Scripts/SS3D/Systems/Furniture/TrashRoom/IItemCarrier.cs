using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Furniture.TrashRoom
{
    /// <summary>
    /// What things ride on: a conveyor belt, and the mass driver at its end. It fills its tile and is the
    /// <see cref="TileLayer.FurnitureBase"/> occupant of it. <see cref="BeltRide"/> asks it each physics step.
    /// </summary>
    internal interface IItemCarrier
    {
        /// <summary>The world height of its top.</summary>
        float TopHeight { get; }

        /// <summary>
        /// Where a thing at <paramref name="position"/> goes, world space m/s, and how fast it turns with a bend, radians a
        /// second. <paramref name="scatter"/> is the thing's own place off the middle, −1 to 1 each way, for a carrier it rests on.
        /// </summary>
        Vector3 CarryAt(Vector3 position, Vector2 scatter, out float turn);
    }
}
