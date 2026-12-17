using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Tile;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace SS3D.Systems.Furniture.Disposal
{
    /// <summary>
    /// What one flush carries through the pipes, all together (/tg/ <c>disposalholder</c>): items, crates and lockers,
    /// riders, the flush's air, and where its parcels are bound. Server-owned; not a MonoBehaviour.
    /// </summary>
    public sealed class DisposalCapsule
    {
        public IReadOnlyList<Item> Items { get; }

        public IReadOnlyList<GameObject> Riders { get; }

        /// <summary>Crates and lockers, wrapped or not.</summary>
        public IReadOnlyList<FurnitureParcel> Freight { get; }

        public DisposalAir Air { get; }

        /// <summary>What sort junctions read: a tagged parcel's destination, else <see cref="DisposalDestination.Disposals"/>.</summary>
        public DisposalDestination Destination { get; }

        /// <summary>There is a parcel in it, which a wrap sorter takes aside.</summary>
        public bool Wrapped { get; }

        /// <summary>The tile of the pipe it is in, or is leaving.</summary>
        public Vector2Int Cell { get; set; }

        /// <summary>The way it goes from <see cref="Cell"/>.</summary>
        public Direction Heading { get; set; }

        /// <summary>How far toward the next tile it is, 0 to 1.</summary>
        public float Progress { get; set; }

        /// <summary>Pipes it has passed.</summary>
        public int Passed { get; set; }

        public DisposalCapsule(IReadOnlyList<Item> items, IReadOnlyList<GameObject> riders, DisposalAir air,
            DisposalDestination destination, bool wrapped, Vector2Int cell, Direction heading,
            IReadOnlyList<FurnitureParcel> freight = null)
        {
            Freight = freight?.ToArray() ?? Array.Empty<FurnitureParcel>();
            Items = items?.ToArray() ?? Array.Empty<Item>();
            Riders = riders?.ToArray() ?? Array.Empty<GameObject>();
            Air = air;
            Destination = destination;
            Wrapped = wrapped;
            Cell = cell;
            Heading = heading;
        }

        public Vector3 CurrentPosition => Vector3.Lerp(World(Cell), World(Step(Cell, Heading)), Mathf.Clamp01(Progress));

        public static Vector2Int Step(Vector2Int cell, Direction direction)
        {
            Tuple<int, int> offset = TileHelper.ToCardinalVector(direction);
            return new Vector2Int(cell.x + offset.Item1, cell.y + offset.Item2);
        }

        public static Vector3 World(Vector2Int cell) => new(cell.x, 0f, cell.y);
    }
}
