using System;
using System.Collections.Generic;
using System.Globalization;
using SS3D.Systems.Tile.MapEditor.Commands;
using UnityEngine;

namespace SS3D.Systems.Tile.MapEditor.Liquids
{
    /// <summary>Stable catalog keys for the Liquids tab (<c>liquid:water</c>), one per liquid reagent, and the edits they make.</summary>
    public static class MapEditorLiquidCatalog
    {
        public const string Prefix = "liquid:";

        public static string Encode(string liquidId) => Prefix + liquidId;

        /// <summary>The reagent id in a key. Not whether there is such a liquid: the server checks that as it places one.</summary>
        public static bool TryDecode(string assetName, out string liquidId)
        {
            bool isLiquid = !string.IsNullOrEmpty(assetName) && assetName.Length > Prefix.Length
                && assetName.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase);
            liquidId = isLiquid ? assetName.Substring(Prefix.Length) : null;
            return isLiquid;
        }

        public static string DisplayName(string liquidId) => TryGet(liquidId, out MapEditorLiquid liquid) ? liquid.Name : liquidId;

        public static Color ColorOf(string liquidId) => TryGet(liquidId, out MapEditorLiquid liquid) ? liquid.Color : Color.white;

        /// <summary>"Water, 5 L": the cursor label.</summary>
        public static string Label(string liquidId, float litres) =>
            DisplayName(liquidId) + ", " + litres.ToString("0.#", CultureInfo.InvariantCulture) + " L";

        public static MapEditorCommandDto Place(string assetName, Vector3 position, float litres) => new()
        {
            Kind = MapEditorCommandKind.PlaceLiquid,
            AssetName = assetName,
            Position = position,
            Litres = litres,
        };

        /// <summary>A ball over <paramref name="position"/>'s tile, or liquid on its floor: something Delete takes away.</summary>
        public static bool HasLiquidAt(Vector3 position)
        {
            IMapEditorLiquids liquids = MapEditorLiquids.Current;
            return liquids != null && (liquids.TryGetBall(position, out _, out _) || liquids.HasFloorLiquidAt(position));
        }

        /// <summary>
        /// Adds the edit that takes <paramref name="litres"/> away from <paramref name="position"/>'s tile, out of its ball and off
        /// its floor (<see cref="ClearLiquidCommand"/>). False if there is neither.
        /// </summary>
        public static bool TryClear(Vector3 position, float litres, List<MapEditorCommandDto> into)
        {
            if (!HasLiquidAt(position))
                return false;

            into.Add(new MapEditorCommandDto { Kind = MapEditorCommandKind.ClearLiquid, Position = position, Litres = litres });
            return true;
        }

        private static bool TryGet(string liquidId, out MapEditorLiquid found)
        {
            if (MapEditorLiquids.Current != null)
            {
                foreach (MapEditorLiquid liquid in MapEditorLiquids.Current.Kinds)
                {
                    if (string.Equals(liquid.Id, liquidId, StringComparison.OrdinalIgnoreCase))
                    {
                        found = liquid;
                        return true;
                    }
                }
            }

            found = default;
            return false;
        }
    }
}
