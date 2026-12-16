using System;

namespace SS3D.Systems.Tile.Connections.AdjacencyTypes
{
    /// <summary>
    /// Stores the type of adjacency as well as if it exists or not. Used by Adjacency Map.
    /// </summary>
    public readonly struct AdjacencyData : IEquatable<AdjacencyData>
    {
        public AdjacencyData(TileObjectGenericType genericType, TileObjectSpecificType specificType, bool exists)
        {
            GenericType = genericType;
            SpecificType = specificType;
            Exists = exists;
        }

        public readonly TileObjectGenericType GenericType;
        public readonly TileObjectSpecificType SpecificType;
        public readonly bool Exists;

        // Without these a comparison boxes both sides.
        public bool Equals(AdjacencyData other) =>
            GenericType == other.GenericType && SpecificType == other.SpecificType && Exists == other.Exists;

        public override bool Equals(object obj) => obj is AdjacencyData other && Equals(other);

        public override int GetHashCode() => HashCode.Combine((int)GenericType, (int)SpecificType, Exists);
    }
}