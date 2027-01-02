using SS3D.Core;
using SS3D.Data;
using SS3D.Data.AssetDatabases;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Tile.MapEditor.Commands;
using System;
using System.Collections.Generic;

namespace SS3D.Systems.Tile.MapEditor
{
    /// <summary>
    /// What a sandbox player (a non-admin on an open-build server) may not build: anything that breaks
    /// the server's own loop. Spawn points keep respawn working; the nuclear device and disk would
    /// end the round (<c>sandbox-server.md</c> §5). Refused in the server RPCs and hidden from the palette.
    /// </summary>
    public static class MapEditorSandboxRules
    {
        /// <summary>Asset names (<see cref="GenericObjectSo.NameString"/>) of the nuclear device and its disk.</summary>
        private static readonly HashSet<string> DeniedAssets =
            new(StringComparer.OrdinalIgnoreCase) { "NukeCart", "NuclearAuthenticationDisk" };

        public const string DeniedMessage = "Spawn points and the nuclear device can't be built on this server.";

        /// <summary>Spawn placements and the denied assets; false for null or empty names.</summary>
        public static bool IsDeniedAsset(string assetName) =>
            !string.IsNullOrEmpty(assetName)
            && (MapEditorSpawnCatalog.IsSpawnKey(assetName) || DeniedAssets.Contains(assetName));

        /// <summary>
        /// Every spawn-point command, a saved tile group (it can hold either, and the panel doesn't offer them), and anything else that names a denied asset, itself or anywhere in the contents
        /// its copied setup carries: a crate holding the disk is refused whole (object-setup-persistence Q15).
        /// </summary>
        public static bool IsDenied(MapEditorCommandDto command)
        {
            if (command.Kind is MapEditorCommandKind.PlaceSpawnPoint or MapEditorCommandKind.ClearSpawnPoint
                    or MapEditorCommandKind.SetPatrolBeacon or MapEditorCommandKind.SetDeliveryBeacon or MapEditorCommandKind.PlaceTileGroup
                || IsDeniedAsset(command.AssetName) || IsDeniedAsset(command.SecondaryAssetName))
                return true;

            if (command.Setup == null || command.Setup.Length == 0)
                return false;

            List<string> contained = new();
            ContainerContentsSetup.CollectItemNames(command.Setup, contained);
            foreach (string itemName in contained)
            {
                if (IsDeniedAsset(itemName))
                    return true;
            }

            return false;
        }

        /// <summary>
        /// Edit operations a command costs against the sandbox budget: one, plus one per item its copy carries or its
        /// preset packs.
        /// </summary>
        public static int OperationCost(MapEditorCommandDto command)
        {
            // A moved or emptied selection costs a cell each, whatever stands on them.
            if (command.Kind is MapEditorCommandKind.MoveCells or MapEditorCommandKind.ClearCells)
                return Math.Max(1, command.Cells?.Length ?? 1);

            // A room costs a cell each, like the cells it replaces.
            if (command.Kind == MapEditorCommandKind.BuildRoom)
            {
                return Math.Min(MapEditorPlacementRules.MaxDragCells, MapEditorPlacementRules.RectangleCellCount(
                    new UnityEngine.Vector2Int(UnityEngine.Mathf.RoundToInt(command.PreviousPosition.x), UnityEngine.Mathf.RoundToInt(command.PreviousPosition.z)),
                    new UnityEngine.Vector2Int(UnityEngine.Mathf.RoundToInt(command.Position.x), UnityEngine.Mathf.RoundToInt(command.Position.z))));
            }

            // Items stored in a locker cost one each, with what each carries.
            int copies = command.Kind == MapEditorCommandKind.StoreItems ? StoreItemsCommand.ClampAmount(command.Amount) : 1;
            if (command.Kind == MapEditorCommandKind.PlaceTile)
                copies += PresetItems(command.AssetName);

            if (command.Setup == null || command.Setup.Length == 0)
                return copies;

            List<string> contained = new();
            ContainerContentsSetup.CollectItemNames(command.Setup, contained);
            return command.Kind == MapEditorCommandKind.PlaceTile ? copies + contained.Count : copies * (1 + contained.Count);
        }

        /// <summary>How many items a placed object comes packed with (<see cref="ContainerStartingContents"/>).</summary>
        private static int PresetItems(string assetName)
        {
            if (!SubSystems.TryGet(out TileSubSystem tiles) || tiles.GetAsset(assetName) is not TileObjectSo tile)
                return 0;

            UnityEngine.GameObject prefab = Assets.Get<UnityEngine.GameObject>(tile.PrefabAsset);
            ContainerStartingContents preset = prefab == null ? null : prefab.GetComponentInChildren<ContainerStartingContents>(true);
            return preset == null ? 0 : preset.Items.Count;
        }
    }

    /// <summary>The server's per-connection answer to what the map editor UI should offer.</summary>
    [Serializable]
    public struct MapEditorCapabilities
    {
        /// <summary>Save, Export, Load, Delete and New Map.</summary>
        public bool Persistence;
        /// <summary>The Player Invincible setting.</summary>
        public bool Invincibility;
        /// <summary>Hide <see cref="MapEditorSandboxRules"/> denied entries from the palette.</summary>
        public bool RestrictedPalette;

        public static MapEditorCapabilities Full => For(persistenceAllowed: true, isSandboxPlayer: false);

        public static MapEditorCapabilities For(bool persistenceAllowed, bool isSandboxPlayer) => new()
        {
            Persistence = persistenceAllowed,
            Invincibility = MapEditorPermissions.MayToggleInvincibility(isSandboxPlayer),
            RestrictedPalette = isSandboxPlayer,
        };
    }
}
