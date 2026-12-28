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
        private readonly List<Item> _items;
        private readonly List<GameObject> _riders;
        private readonly List<FurnitureParcel> _freight;

        public IReadOnlyList<Item> Items => _items;

        public IReadOnlyList<GameObject> Riders => _riders;

        /// <summary>Crates and lockers, wrapped or not.</summary>
        public IReadOnlyList<FurnitureParcel> Freight => _freight;

        public DisposalAir Air { get; }

        /// <summary>What sort junctions read: a tagged parcel's destination, else <see cref="DisposalDestination.Disposals"/>.</summary>
        public DisposalDestination Destination { get; private set; }

        /// <summary>There is a parcel in it, which a wrap sorter takes aside.</summary>
        public bool Wrapped { get; private set; }

        /// <summary>The tile of the pipe it is in, or is leaving.</summary>
        public TileCoord Cell { get; set; }

        /// <summary>The way it goes from <see cref="Cell"/>.</summary>
        public Direction Heading { get; set; }

        /// <summary>How far toward the next tile it is, 0 to 1.</summary>
        public float Progress { get; set; }

        /// <summary>Pipes it has passed.</summary>
        public int Passed { get; set; }

        public DisposalCapsule(IReadOnlyList<Item> items, IReadOnlyList<GameObject> riders, DisposalAir air,
            DisposalDestination destination, bool wrapped, TileCoord cell, Direction heading,
            IReadOnlyList<FurnitureParcel> freight = null)
        {
            _freight = freight?.ToList() ?? new List<FurnitureParcel>();
            _items = items?.ToList() ?? new List<Item>();
            _riders = riders?.ToList() ?? new List<GameObject>();
            Air = air;
            Destination = destination;
            Wrapped = wrapped;
            Cell = cell;
            Heading = heading;
            CarriedTo = World(cell);
        }

        /// <summary>
        /// Everything in <paramref name="other"/> travels with this load from now on (/tg/ <c>holder/merge</c>): a load
        /// meeting a stopped one.
        /// </summary>
        public void Absorb(DisposalCapsule other)
        {
            _items.AddRange(other._items);
            _riders.AddRange(other._riders);
            _freight.AddRange(other._freight);
            Air.Add(other.Air);
            if (Destination == DisposalDestination.Disposals)
            {
                Destination = other.Destination;
            }

            Wrapped |= other.Wrapped;
        }

        /// <summary>Where it is in the world now, moving with the grid its pipe is on.</summary>
        public Vector3 CurrentPosition => Vector3.Lerp(World(Cell), World(Step(Cell, Heading)), Mathf.Clamp01(Progress));

        /// <summary>Where it was last carried to: all that is left of its place once its grid is gone.</summary>
        public Vector3 CarriedTo { get; set; }

        public static TileCoord Step(TileCoord cell, Direction direction)
        {
            Tuple<int, int> offset = TileHelper.ToCardinalVector(direction);
            return cell.Offset(offset.Item1, offset.Item2);
        }

        public static Vector3 World(TileCoord cell) => TileMaps.CentreOf(cell);
    }
}
