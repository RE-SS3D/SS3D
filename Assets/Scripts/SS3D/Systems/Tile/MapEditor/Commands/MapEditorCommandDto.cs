using SS3D.Data.Persistence;
using SS3D.Systems.Tile.GasMarkers;
using System;
using UnityEngine;

namespace SS3D.Systems.Tile.MapEditor.Commands
{
    public enum MapEditorCommandKind
    {
        PlaceTile,
        PlaceItem,
        ClearTile,
        ClearItem,
        MoveTile,
        MoveItem,
        Compound,
        SetFloorDecal,
        ClearFloorDecal,
        PlaceSpawnPoint,
        ClearSpawnPoint,
        PlaceGasMarker,
        ClearGasMarker,

        /// <summary>
        /// An object's setup changed in-world under an editor user (<see cref="SetObjectSetupCommand"/>). Server-made
        /// only: the RPC refuses it from clients.
        /// </summary>
        SetObjectSetup,

        /// <summary>Paint or erase floor squares of one tile (<see cref="SetFloorPaintCommand"/>).</summary>
        SetFloorPaint,

        /// <summary>
        /// Move everything in <see cref="MapEditorCommandDto.Cells"/> by the step from
        /// <see cref="MapEditorCommandDto.PreviousPosition"/> to <see cref="MapEditorCommandDto.Position"/>, replacing
        /// what stands on the destination, and turning it around the first of those two cells as
        /// <see cref="MapEditorCommandDto.Direction"/> says: East is a clockwise quarter turn (<see cref="MoveCellsCommand"/>).
        /// </summary>
        MoveCells,

        /// <summary>
        /// The room tool's rectangle between <see cref="MapEditorCommandDto.PreviousPosition"/> and
        /// <see cref="MapEditorCommandDto.Position"/>: clears it, then builds walls (<see cref="MapEditorCommandDto.AssetName"/>)
        /// on its border and floor (<see cref="MapEditorCommandDto.SecondaryAssetName"/>) inside (<see cref="BuildRoomCommand"/>).
        /// </summary>
        BuildRoom,

        /// <summary>Empty every cell in <see cref="MapEditorCommandDto.Cells"/> down to space (<see cref="ClearCellsCommand"/>).</summary>
        ClearCells,

        /// <summary>Panel or strip faces of one wall (<see cref="SetWallPanelsCommand"/>).</summary>
        SetWallPanels,

        /// <summary>
        /// Put <see cref="MapEditorCommandDto.Amount"/> new items (<see cref="MapEditorCommandDto.AssetName"/>) into a placed
        /// locker (<see cref="MapEditorCommandDto.SecondaryAssetName"/> at the position) (<see cref="StoreItemsCommand"/>).
        /// </summary>
        StoreItems,

        /// <summary>Add <see cref="MapEditorCommandDto.Litres"/> of a liquid to the ball over a tile (<see cref="Liquids.PlaceLiquidCommand"/>).</summary>
        PlaceLiquid,

        /// <summary>Take away the ball of liquid over a tile (<see cref="Liquids.ClearLiquidCommand"/>).</summary>
        ClearLiquid,

        /// <summary>Rename a patrol beacon or change its next stop (<see cref="EditPatrolBeaconCommand"/>).</summary>
        SetPatrolBeacon,

        /// <summary>Add <see cref="MapEditorCommandDto.Moles"/> of a gas to the cloud over a tile (<see cref="Gases.PlaceGasCloudCommand"/>).</summary>
        PlaceGasCloud,

        /// <summary>Take <see cref="MapEditorCommandDto.Moles"/> away from the cloud over a tile (<see cref="Gases.ClearGasCloudCommand"/>).</summary>
        ClearGasCloud,

        /// <summary>
        /// Build the saved tile group called <see cref="MapEditorCommandDto.AssetName"/> with its pivot on
        /// <see cref="MapEditorCommandDto.Position"/>, turned as <see cref="MapEditorCommandDto.Direction"/> says
        /// (<see cref="PlaceTileGroupCommand"/>).
        /// </summary>
        PlaceTileGroup,

        /// <summary>Rename a delivery beacon or turn it to another side (<see cref="EditDeliveryBeaconCommand"/>).</summary>
        SetDeliveryBeacon,
    }

    [Serializable]
    public struct MapEditorCommandDto
    {
        public MapEditorCommandKind Kind;
        public string AssetName;
        public Vector3 Position;
        public Vector3 PreviousPosition;
        public Direction Direction;
        public Direction PreviousDirection;
        public bool ReplaceExisting;

        /// <summary>Place tile: lay a subfloor first where the object needs one (<see cref="MapEditorPlacementRules"/>).</summary>
        public bool AutoSubfloor;
        public ushort DecalId;

        /// <summary>Set floor paint: a bit per square of the tile (1 SW, 2 SE, 4 NW, 8 NE), and the palette index (0 erases).</summary>
        public byte PaintMask;
        public byte PaintColor;

        /// <summary>Set wall panels: a bit per side of the wall (1 N, 2 E, 4 S, 8 W), and the <c>WallPanelKind</c> (0 strips).</summary>
        public byte PanelSides;
        public byte PanelKind;
        public GasMarkerRecord GasMarker;

        /// <summary>
        /// Place and store items: the setup a Dropper copy carries (null from the palette). Set setup: the setup after the change.
        /// </summary>
        public SavedSetupEntry[] Setup;

        /// <summary>Set setup: the setup before the change.</summary>
        public SavedSetupEntry[] PreviousSetup;

        /// <summary>Move cells: the grid cells (centres) to move.</summary>
        public Vector3[] Cells;

        /// <summary>
        /// Move cells and place tile group: leave what stands where an empty cell would land. Off, empty cells clear their
        /// tiles like the rest.
        /// </summary>
        public bool KeepUnderEmpty;

        /// <summary>Build room: the floor (<see cref="AssetName"/> is the wall). Store items: the locker.</summary>
        public string SecondaryAssetName;

        /// <summary>Store items: how many.</summary>
        public int Amount;

        /// <summary>
        /// Place tile or item, and clear item: degrees the object is turned off <see cref="Direction"/> (click and hold in
        /// the map editor). Only furniture and machines (<see cref="MapEditorPlacementRules.AllowsFreeRotation"/>) and items take it.
        /// </summary>
        public float Yaw;

        /// <summary>Place liquid: how much.</summary>
        public float Litres;

        /// <summary>Place and clear gas cloud: how much.</summary>
        public float Moles;

        /// <summary>Set patrol beacon: its name and its next stop's. Set delivery beacon: its name.</summary>
        public string BeaconName;
        public string BeaconNext;
    }

    [Serializable]
    public struct MapEditorUndoStateDto
    {
        public int UndoDepth;
        public int RedoDepth;
    }
}
