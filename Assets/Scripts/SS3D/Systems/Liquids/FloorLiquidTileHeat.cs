using UnityEngine;

namespace SS3D.Systems.Liquids
{
    /// <summary>
    /// The heat of the liquid on a floor tile (2026-12_matter-model.md, Decisions 53–56). Each wet tile holds joules, which
    /// ride its litres as they run; its temperature is those over its liquid heat capacity. It follows the air over it by
    /// Newton's law, one way: the air gives or takes what it does and isn't changed, until phase 5 puts the floor and the air
    /// on one scale. Over a cell with no gas the tile keeps its heat, as a container does.
    /// </summary>
    internal static class FloorLiquidTileHeat
    {
        /// <summary>J/K a litre of water holds (the registry's 75.3 J/(mol·K) at 18 mL a mole): a kind with none holds this.</summary>
        public const float WaterHeatPerLitre = 4183f;

        /// <summary>
        /// W/K between a tile's liquid and its air, whatever its depth, since the tile's face is the same: a litre of water
        /// closes 90 % of its gap to the air in a second (ln 10 of its heat capacity), so a spill near the air's temperature
        /// freezes, boils and dries as before; 20 L take 20 s (Decision 54).
        /// </summary>
        public const float Conductance = 2.302585f * WaterHeatPerLitre;

        /// <summary>Kelvin of liquid poured where no air is known.</summary>
        public const float RoomKelvin = 293.15f;

        /// <summary>Kelvin of blood, vomit and what else comes out of a body.</summary>
        public const float BodyKelvin = 310.15f;

        /// <summary>A tile's temperature; 0 K for one with no heat capacity.</summary>
        public static float KelvinOf(in FloorLiquidCell tile) => tile.Capacity > 0f ? tile.Heat / tile.Capacity : 0f;

        /// <summary><paramref name="seconds"/> of the air at <paramref name="airKelvin"/> on a tile, solved exactly so it never overshoots.</summary>
        public static void Follow(ref FloorLiquidCell tile, float airKelvin, float seconds)
        {
            if (tile.Capacity <= 0f || seconds <= 0f)
            {
                return;
            }

            float kelvin = KelvinOf(tile);
            float now = airKelvin + (kelvin - airKelvin) * Mathf.Exp(-Conductance * seconds / tile.Capacity);
            tile.Heat = now * tile.Capacity;
        }
    }
}
