#pragma warning disable SS3D0015 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using System.Globalization;
using System.Text;
using SS3D.Systems.Substances;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Liquids
{
    /// <summary>
    /// Client: what liquid a tile holds, in words, for the map editor's Liquids tab: the ball over it and its litres, the pool
    /// on its floor, each liquid by name, and how deep it stands, then its prints, drips and film. As this client was last
    /// told, so a pool's litres are within a few percent of the server's.
    /// </summary>
    internal static class FloorLiquidReadout
    {
        private static readonly StringBuilder Text = new();

        /// <summary>"Ball: 20 L water" and "Floor: 12 L water, 3.1 L blood · 48 cm", one a line; empty where it is dry.</summary>
        public static string Describe(Vector3 point)
        {
            Text.Clear();
            TileCoord tile = FloorLiquidView.TileUnder(point);
            if (FloatingLiquidView.TryGetAt(tile, out FloorLiquidMix ball, out bool isSpilled) && ball.Total > 0f)
            {
                Line(isSpilled ? "Fallen ball: " : "Ball: ");
                Liquids(ball);
            }

            if (FloorLiquidView.TryGetAt(point, out FloorLiquidMix pool, out _) && pool.Total > 0f)
            {
                Line("Floor: ");
                Liquids(pool);
                float depth = FloorLiquidCatalog.Instance != null ? FloorLiquidView.LevelAt(point, FloorLiquidCatalog.Instance) : 0f;
                if (depth >= 0.01f)
                {
                    Text.Append(" · ").Append(Mathf.RoundToInt(depth * 100f)).Append(" cm");
                }
            }

            FloorMarkView.GetAt(point, out FloorMark mark, out FloorMark film);
            Mark(mark, mark.IsPrint ? "Prints: " : "Drips: ");
            Mark(film, "Film: ");
            return Text.ToString();
        }

        private static void Mark(in FloorMark mark, string what)
        {
            ReagentDefinition reagent = mark.Strength > 0 ? Reagent(FloorLiquidMix.Unpack(mark.Kinds, mark.Shares, 1f).Main) : null;
            if (reagent != null)
            {
                Line(what);
                Text.Append(reagent.DisplayName.ToLowerInvariant());
            }
        }

        // Most first.
        private static void Liquids(in FloorLiquidMix mix)
        {
            int listed = 0;
            for (int place = 0; place < 4; place++)
            {
                for (int slot = 0; slot < 4; slot++)
                {
                    if (IsShown(mix, slot) && Rank(mix, slot) == place)
                    {
                        Text.Append(listed++ == 0 ? string.Empty : ", ").Append(Litres(mix.Litres[slot])).Append(" L ")
                            .Append(Reagent(mix.Kinds[slot]).DisplayName.ToLowerInvariant());
                    }
                }
            }
        }

        // How many of the mix's liquids hold more than this slot's, a tie going to the first slot.
        private static int Rank(in FloorLiquidMix mix, int slot)
        {
            int above = 0;
            for (int other = 0; other < 4; other++)
            {
                if (other != slot && IsShown(mix, other)
                    && (mix.Litres[other] > mix.Litres[slot] || (mix.Litres[other] == mix.Litres[slot] && other < slot)))
                {
                    above++;
                }
            }

            return above;
        }

        private static bool IsShown(in FloorLiquidMix mix, int slot) => mix.Litres[slot] > 0f && Reagent(mix.Kinds[slot]) != null;

        private static string Litres(float litres) =>
            litres.ToString(litres < 10f ? "0.#" : "0", CultureInfo.InvariantCulture);

        private static ReagentDefinition Reagent(int kind) => FloorLiquidKinds.Current?.Reagent(kind);

        private static void Line(string what)
        {
            if (Text.Length > 0)
            {
                Text.Append('\n');
            }

            Text.Append(what);
        }
    }
}
