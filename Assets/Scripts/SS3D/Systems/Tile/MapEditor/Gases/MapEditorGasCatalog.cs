using System;
using System.Collections.Generic;
using System.Globalization;
using SS3D.Systems.Tile.MapEditor.Commands;
using UnityEngine;

namespace SS3D.Systems.Tile.MapEditor.Gases
{
    /// <summary>Stable catalog keys for the Gases tab (<c>gas-cloud:plasma</c>), one per atmos gas, and the edits they make.</summary>
    public static class MapEditorGasCatalog
    {
        public const string Prefix = "gas-cloud:";

        public static string Encode(string gasId) => Prefix + gasId;

        /// <summary>The reagent id in a key. Not whether there is such a gas: the server checks that as it places one.</summary>
        public static bool TryDecode(string assetName, out string gasId)
        {
            bool isGas = !string.IsNullOrEmpty(assetName) && assetName.Length > Prefix.Length
                && assetName.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase);
            gasId = isGas ? assetName.Substring(Prefix.Length) : null;
            return isGas;
        }

        public static string DisplayName(string gasId) => TryGet(gasId, out MapEditorGas gas) ? gas.Name : gasId;

        public static Color ColorOf(string gasId) => TryGet(gasId, out MapEditorGas gas) ? gas.Color : Color.white;

        /// <summary>"Plasma, 50 mol": the cursor label.</summary>
        public static string Label(string gasId, float moles) =>
            DisplayName(gasId) + ", " + moles.ToString("0.#", CultureInfo.InvariantCulture) + " mol";

        public static MapEditorCommandDto Place(string assetName, Vector3 position, float moles) => new()
        {
            Kind = MapEditorCommandKind.PlaceGasCloud,
            AssetName = assetName,
            Position = position,
            Moles = moles,
        };

        /// <summary>A cloud over <paramref name="position"/>'s tile, let go or not: something Delete takes away.</summary>
        public static bool HasCloudAt(Vector3 position) => MapEditorGases.Current?.TryGetCloud(position, out _, out _) == true;

        /// <summary>
        /// Adds the edit that takes <paramref name="moles"/> away from the cloud over <paramref name="position"/>'s tile
        /// (<see cref="ClearGasCloudCommand"/>). False if there is none.
        /// </summary>
        public static bool TryClear(Vector3 position, float moles, List<MapEditorCommandDto> into)
        {
            if (!HasCloudAt(position))
                return false;

            into.Add(new MapEditorCommandDto { Kind = MapEditorCommandKind.ClearGasCloud, Position = position, Moles = moles });
            return true;
        }

        private static bool TryGet(string gasId, out MapEditorGas found)
        {
            if (MapEditorGases.Current != null)
            {
                foreach (MapEditorGas gas in MapEditorGases.Current.Kinds)
                {
                    if (string.Equals(gas.Id, gasId, StringComparison.OrdinalIgnoreCase))
                    {
                        found = gas;
                        return true;
                    }
                }
            }

            found = default;
            return false;
        }
    }
}
