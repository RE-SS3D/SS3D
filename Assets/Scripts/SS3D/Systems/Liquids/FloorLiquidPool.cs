using UnityEngine;

namespace SS3D.Systems.Liquids
{
    /// <summary>The liquid on one tile, as the server has it (<see cref="FloorLiquidTiles.TryGetPool"/>).</summary>
    public readonly struct FloorLiquidPool
    {
        public FloorLiquidPool(in FloorLiquidMix mix, float litres, float thickness, Vector2 entry, float floorY, float dryness, byte open)
        {
            Mix = mix;
            Litres = litres;
            Thickness = thickness;
            Entry = entry;
            FloorY = floorY;
            Dryness = dryness;
            Open = open;
        }

        public FloorLiquidMix Mix { get; }

        public float Litres { get; }

        /// <summary>How thick it lies, in times the catalog's.</summary>
        public float Thickness { get; }

        /// <summary>Where it came in, in metres from the tile's middle.</summary>
        public Vector2 Entry { get; }

        public float FloorY { get; }

        public float Dryness { get; }

        /// <summary>Bit per side (0 +Z, 1 +X, 2 −Z, 3 −X): it may lie on the floor tile that way too.</summary>
        public byte Open { get; }
    }
}
