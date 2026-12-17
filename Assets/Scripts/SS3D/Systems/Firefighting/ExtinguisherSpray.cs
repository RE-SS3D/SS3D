using System.Collections.Generic;
using SS3D.Systems.Atmospherics;
using SS3D.Systems.Substances;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Firefighting
{
    /// <summary>
    /// Where a fire extinguisher's spray lands and what it does to the air (design/atmospherics.md §5). /tg/'s
    /// <c>/obj/item/extinguisher</c> throws five droplets at the aimed tile and its two neighbours; SS3D covers a wedge that
    /// wide at once.
    /// </summary>
    public static class ExtinguisherSpray
    {
        /// <summary>How far the water flies (m): three tiles, from anywhere on your own (owner, 2026-12-11; /tg/'s <c>power</c> is five).</summary>
        public const float Range = 3.5f;

        /// <summary>/tg/'s <c>last_use + 12</c> deciseconds between sprays.</summary>
        public const float CooldownSeconds = 1.2f;

        /// <summary>/tg/ <c>max_water</c>.</summary>
        public const int MaxWater = 100;

        /// <summary>/tg/: five droplets of one unit.</summary>
        public const int WaterPerSpray = 5;

        /// <summary>Water only cools air hotter than this (room temperature, 20 °C).</summary>
        public const float CoolestAir = 293.15f;

        /// <summary>
        /// Share of a tile's temperature one spray leaves. /tg/'s water halves a burning tile's per droplet, and its five
        /// droplets land about two to a tile.
        /// </summary>
        public const float HeatLeft = 0.25f;

        /// <summary>Half the wedge's width at the nozzle (m), and how much it widens per metre: three tiles wide at the end.</summary>
        private const float HalfWidth = 0.5f;

        private const float WidthPerMetre = 0.2f;

        /// <summary>Whether <paramref name="point"/> is in the wedge sprayed from <paramref name="origin"/> along <paramref name="direction"/> (flat).</summary>
        public static bool Reaches(Vector3 origin, Vector3 direction, Vector3 point)
        {
            Vector3 way = direction;
            way.y = 0f;
            if (way.sqrMagnitude < 0.0001f)
                return false;

            way.Normalize();
            Vector3 flat = point - origin;
            flat.y = 0f;
            float along = Vector3.Dot(flat, way);
            if (along < 0f || along > Range)
                return false;

            return (flat - (way * along)).magnitude <= HalfWidth + (along * WidthPerMetre);
        }

        /// <summary>The tiles (x, z) whose centres the spray reaches, walls ignored.</summary>
        public static void CollectTiles(Vector3 origin, Vector3 direction, List<Vector2Int> tiles)
        {
            tiles.Clear();
            int reach = Mathf.CeilToInt(Range) + 1;
            var under = new Vector2Int(Mathf.RoundToInt(origin.x), Mathf.RoundToInt(origin.z));
            for (int x = -reach; x <= reach; x++)
            {
                for (int z = -reach; z <= reach; z++)
                {
                    Vector2Int tile = under + new Vector2Int(x, z);
                    if (Reaches(origin, direction, new Vector3(tile.x, origin.y, tile.y)))
                        tiles.Add(tile);
                }
            }
        }

        /// <summary>The temperature one spray leaves air at <paramref name="temperature"/> at.</summary>
        public static float Cooled(float temperature) =>
            temperature <= CoolestAir ? temperature : Mathf.Max(CoolestAir, temperature * HeatLeft);

        /// <summary>
        /// Server: cools the cell at <paramref name="coord"/>, its heat going to the structure through the ledger (Decision 67).
        /// The fuel stays, so a tile left hot enough catches again.
        /// </summary>
        public static void Cool(AtmosLedgerSite cells, TileCoord coord)
        {
            if (cells?.Simulation == null || !cells.Simulation.TryGetCellTemperature(coord, out float temperature) || temperature <= CoolestAir)
                return;

            cells.SetKelvinNow(coord, Cooled(temperature), MatterAccount.Structure);
        }
    }
}
