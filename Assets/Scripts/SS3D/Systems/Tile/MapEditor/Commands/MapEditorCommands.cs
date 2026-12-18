using SS3D.Data.AssetDatabases;
using SS3D.Data.Persistence;
using SS3D.Systems.Tile.FloorVisuals;
using SS3D.Systems.Tile.GasMarkers;
using SS3D.Systems.Tile.SpawnPoints;
using System;
using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Tile.MapEditor.Commands
{
    public sealed class PlaceTileCommand : IMapEditorCommand, IReportsChange
    {
        private readonly string _assetName;
        private readonly Vector3 _position;
        private readonly Direction _direction;
        private readonly bool _replaceExisting;
        private readonly string _previousAssetName;
        private readonly Direction _previousDirection;
        private readonly SavedSetupEntry[] _setup;
        private readonly float _yaw;
        private readonly float _previousYaw;
        private readonly List<RemovedTileRecord> _displaced = new();
        private readonly List<ErasedFloorPaint> _erasedPaint = new();

        /// <param name="setup">A Dropper copy's setup, applied to the placed object; null places the prefab default.</param>
        /// <param name="yaw">Degrees the new object is turned off <paramref name="direction"/> (furniture and machines).</param>
        /// <param name="previousYaw">The same for the object it replaces, so undo puts it back at its angle.</param>
        public PlaceTileCommand(
            string assetName,
            Vector3 position,
            Direction direction,
            bool replaceExisting,
            string previousAssetName = null,
            Direction previousDirection = Direction.North,
            SavedSetupEntry[] setup = null,
            float yaw = 0f,
            float previousYaw = 0f)
        {
            _assetName = assetName;
            _position = position;
            _direction = direction;
            _replaceExisting = replaceExisting;
            _previousAssetName = previousAssetName;
            _previousDirection = previousDirection;
            _setup = setup;
            _yaw = yaw;
            _previousYaw = previousYaw;
        }

        public MapEditorCommandDto ToDto() =>
            new()
            {
                Kind = MapEditorCommandKind.PlaceTile,
                AssetName = _assetName,
                Position = _position,
                Direction = _direction,
                ReplaceExisting = _replaceExisting,
                Setup = _setup,
                Yaw = _yaw,
            };

        public bool Changed { get; private set; }

        public void Apply(MapEditorCommandContext ctx)
        {
            bool placed = false;
            DisplacedTiles.Capture(ctx, _displaced, () => placed = Execute(ctx, _position, _direction), _erasedPaint);
            Changed = placed;
        }

        public void Revert(MapEditorCommandContext ctx)
        {
            // A place the build check refused left the map alone; clearing the slot would delete what blocked it.
            if (!Changed)
                return;

            GenericObjectSo asset = ctx.ResolveAsset(_assetName);
            if (asset is not TileObjectSo tile)
                return;

            // Swap the previous object back in rather than clear-then-place: a clear would cascade
            // and take the wall mounts with it. The cell keeps its paint through the swap: what the edit erased goes
            // back below, and a door that kept the floor's paint hands it back to the floor.
            if (!string.IsNullOrEmpty(_previousAssetName)
                && ctx.ResolveAsset(_previousAssetName) is TileObjectSo previousTile)
            {
                using (FloorPaintMap.KeepPaint())
                {
                    ctx.Construction.TryPlaceTile(
                        previousTile, _position, _previousDirection, replaceExisting: true, skipBuildCheck: false,
                        DisplacedTiles.SetupOf(_displaced, previousTile, _position, _previousDirection), _previousYaw);
                }
            }
            else
            {
                ctx.Construction.TryClearTile(_position, tile.layer, _direction);
            }

            DisplacedTiles.Restore(ctx, _displaced, _erasedPaint);
        }

        private bool Execute(MapEditorCommandContext ctx, Vector3 position, Direction direction)
        {
            GenericObjectSo asset = ctx.ResolveAsset(_assetName);
            return asset is TileObjectSo tile
                && ctx.Construction.TryPlaceTile(tile, position, direction, _replaceExisting, skipBuildCheck: false, _setup, _yaw).Success;
        }
    }

    public sealed class PlaceItemCommand : IMapEditorCommand, IReportsChange
    {
        private readonly string _assetName;
        private readonly Vector3 _position;
        private readonly Direction _direction;
        private readonly SavedSetupEntry[] _setup;
        private readonly float _yaw;
        private readonly bool _onSurface;

        // What Apply placed: it may roll further than undo looks round the place it was put. Gone once picked up.
        private PlacedItemObject _placed;

        /// <param name="setup">A Dropper copy's setup (a filled bag), or a cleared item's on undo; null for the default.</param>
        /// <param name="yaw">Degrees the item is turned off <paramref name="direction"/> (click and hold).</param>
        /// <param name="onSurface">
        /// <paramref name="position"/> is the surface point under the cursor, so the item is lifted until its colliders rest on
        /// it (a centre-pivot extinguisher otherwise sinks into the floor). False when it is an item's own pose, as in an undo.
        /// </param>
        public PlaceItemCommand(string assetName, Vector3 position, Direction direction, SavedSetupEntry[] setup = null, float yaw = 0f,
            bool onSurface = false)
        {
            _onSurface = onSurface;
            _assetName = assetName;
            _position = position;
            _direction = direction;
            _setup = setup;
            _yaw = yaw;
        }

        public MapEditorCommandDto ToDto() =>
            new()
            {
                Kind = MapEditorCommandKind.PlaceItem,
                AssetName = _assetName,
                Position = _position,
                Direction = _direction,
                Setup = _setup,
                Yaw = _yaw,
            };

        public bool Changed { get; private set; }

        public void Apply(MapEditorCommandContext ctx)
        {
            Changed = false;
            GenericObjectSo asset = ctx.ResolveAsset(_assetName);
            if (asset is ItemObjectSo item)
            {
                Quaternion rotation = SS3D.Systems.Inventory.Items.ItemPlacement.WorldRotation(
                item, TileHelper.GetRotationAngle(_direction) + _yaw);
                PlaceResult result = ctx.Construction.TryPlaceItem(item, _position, rotation, setup: _setup);
                Changed = result.Success;
                _placed = Changed && result.Instance != null ? result.Instance.GetComponent<PlacedItemObject>() : null;
                if (Changed && _onSurface)
                {
                    RestOnSurface(result.Instance, rotation);
                }
            }
        }

        public void Revert(MapEditorCommandContext ctx)
        {
            if (!Changed)
                return;

            GenericObjectSo asset = ctx.ResolveAsset(_assetName);
            if (asset is ItemObjectSo item)
                ctx.Construction.TryClearItem(_placed != null ? _placed.transform.position : _position, item);
        }

        /// <summary>Lifts the placed item onto the surface and records the lifted pose, so a save keeps it.</summary>
        private void RestOnSurface(GameObject instance, Quaternion rotation)
        {
            if (instance == null || !instance.TryGetComponent(out SS3D.Systems.Inventory.Items.Item placedItem)
                || !instance.TryGetComponent(out PlacedItemObject tracked))
            {
                return;
            }

            SS3D.Systems.Inventory.Items.ItemUtility.Place(placedItem, _position, rotation);
            tracked.UpdatePosition(instance.transform.position, rotation);
        }
    }

    public sealed class ClearTileCommand : IMapEditorCommand, IReportsChange
    {
        private readonly string _assetName;
        private readonly Vector3 _position;
        private readonly Direction _direction;

        private readonly List<RemovedTileRecord> _displaced = new();
        private readonly List<ErasedFloorPaint> _erasedPaint = new();

        public ClearTileCommand(string assetName, Vector3 position, Direction direction)
        {
            _assetName = assetName;
            _position = position;
            _direction = direction;
        }

        public MapEditorCommandDto ToDto() =>
            new()
            {
                Kind = MapEditorCommandKind.ClearTile,
                AssetName = _assetName,
                Position = _position,
                Direction = _direction,
            };

        public bool Changed { get; private set; }

        public void Apply(MapEditorCommandContext ctx)
        {
            Changed = false;
            GenericObjectSo asset = ctx.ResolveAsset(_assetName);
            if (asset is TileObjectSo tile)
            {
                bool cleared = false;
                DisplacedTiles.Capture(ctx, _displaced,
                    () => cleared = ctx.Construction.TryClearTile(_position, tile.layer, _direction).Success, _erasedPaint);

                // TryClearTile succeeds on an empty slot too; the recorded removals say whether anything went.
                Changed = cleared && (ctx.Map == null || _displaced.Count > 0);
            }
        }

        /// <summary>
        /// Puts back the cleared object and everything its clear cascaded to (mounts on a wall). Only what this clear
        /// removed: an empty clear puts nothing back, and nothing is placed over whatever is there now.
        /// </summary>
        public void Revert(MapEditorCommandContext ctx)
        {
            if (!Changed)
                return;

            if (_displaced.Count == 0)
            {
                new PlaceTileCommand(_assetName, _position, _direction, replaceExisting: false).Apply(ctx);
                return;
            }

            DisplacedTiles.Restore(ctx, _displaced, _erasedPaint);
        }
    }

    public sealed class ClearItemCommand : IMapEditorCommand, IReportsChange
    {
        private readonly string _assetName;
        private readonly Vector3 _position;
        private readonly Direction _direction;
        private readonly float _yaw;

        private SavedSetupEntry[] _removedSetup;

        /// <param name="yaw">Degrees the item was turned off <paramref name="direction"/>, so undo puts it back at its angle.</param>
        public ClearItemCommand(string assetName, Vector3 position, Direction direction = Direction.North, float yaw = 0f)
        {
            _assetName = assetName;
            _position = position;
            _direction = direction;
            _yaw = yaw;
        }

        public MapEditorCommandDto ToDto() =>
            new()
            {
                Kind = MapEditorCommandKind.ClearItem,
                AssetName = _assetName,
                Position = _position,
                Direction = _direction,
                Yaw = _yaw,
            };

        public bool Changed { get; private set; }

        public void Apply(MapEditorCommandContext ctx)
        {
            Changed = false;
            GenericObjectSo asset = ctx.ResolveAsset(_assetName);
            if (asset is ItemObjectSo item)
            {
                ClearResult result = ctx.Construction.TryClearItem(_position, item);
                Changed = result.Success;
                _removedSetup = result.Setup;
            }
        }

        /// <summary>Re-places the item, set up as it was, only if this clear removed one.</summary>
        public void Revert(MapEditorCommandContext ctx)
        {
            if (Changed)
                new PlaceItemCommand(_assetName, _position, _direction, _removedSetup, _yaw).Apply(ctx);
        }
    }

    public sealed class MoveTileCommand : IMapEditorCommand, IReportsChange
    {
        private readonly string _assetName;
        private readonly Vector3 _from;
        private readonly Vector3 _to;
        private readonly Direction _direction;
        private readonly List<RemovedTileRecord> _displaced = new();
        private readonly List<ErasedFloorPaint> _erasedPaint = new();

        public MoveTileCommand(string assetName, Vector3 from, Vector3 to, Direction direction)
        {
            _assetName = assetName;
            _from = from;
            _to = to;
            _direction = direction;
        }

        public MapEditorCommandDto ToDto() =>
            new()
            {
                Kind = MapEditorCommandKind.MoveTile,
                AssetName = _assetName,
                Position = _to,
                PreviousPosition = _from,
                Direction = _direction,
            };

        public bool Changed { get; private set; }

        /// <summary>
        /// Checks the destination before it clears the source, so a blocked move loses nothing; if the place still
        /// fails, everything the clear removed goes back. A moved floor takes its paint along.
        /// </summary>
        public void Apply(MapEditorCommandContext ctx)
        {
            bool moved = false;
            DisplacedTiles.Capture(ctx, _displaced, () => moved = !LacksTable(ctx) && TryMove(ctx, _from, _to), _erasedPaint);
            if (!moved)
                DisplacedTiles.Restore(ctx, _displaced, _erasedPaint);
            else
                DisplacedTiles.PutBackPaint(ctx, _erasedPaint, TileHelper.GetClosestPosition(_to) - TileHelper.GetClosestPosition(_from));

            Changed = moved;
        }

        public void Revert(MapEditorCommandContext ctx)
        {
            if (!Changed)
                return;

            TryMove(ctx, _to, _from);
            DisplacedTiles.Restore(ctx, _displaced, _erasedPaint);
        }

        private bool LacksTable(MapEditorCommandContext ctx) =>
            ctx.ResolveAsset(_assetName) is TileObjectSo tile && MapEditorPlacementRules.LacksTable(ctx.Map, tile, _to);

        private bool TryMove(MapEditorCommandContext ctx, Vector3 from, Vector3 to)
        {
            GenericObjectSo asset = ctx.ResolveAsset(_assetName);
            if (asset is not TileObjectSo tile)
                return false;

            if (!ctx.Map.TryGetTileLocation(tile.layer, from, out ITileLocation location)
                || !location.TryGetPlacedObject(out PlacedTileObject placed)
                || placed == null)
            {
                return false;
            }

            Direction direction = placed.Direction;

            // A multi-cell object can be grabbed by any cell: its anchor moves by the same step. Its own cells would
            // block a short move, so it skips the preview; a failed place still puts it back (displaced records).
            if (tile.IsMultiTile)
                to = new Vector3(placed.WorldOrigin.x, 0f, placed.WorldOrigin.y) + (to - from);
            else if (!ctx.Construction.TryPreviewTile(tile, to, direction, replaceExisting: false).CanBuild)
                return false;

            // The object moves with its setup; a failed place puts it back through the displaced records, which carry it too.
            SavedSetupEntry[] setup = ObjectSetup.Capture(placed.gameObject);
            float yaw = placed.YawOffset;
            if (!ctx.Construction.TryClearTile(from, tile.layer, direction).Success)
                return false;

            return ctx.Construction.TryPlaceTile(tile, to, direction, replaceExisting: false, skipBuildCheck: false, setup, yaw).Success;
        }
    }

    /// <summary>
    /// Moves a placed item: clears it at <c>from</c>, places it at <c>to</c>, and puts it back if the place fails, so a
    /// refused move loses nothing (tech-debt P2.4).
    /// </summary>
    public sealed class MoveItemCommand : IMapEditorCommand, IReportsChange
    {
        private readonly string _assetName;
        private readonly Vector3 _from;
        private readonly Vector3 _to;
        private readonly Direction _direction;

        public MoveItemCommand(string assetName, Vector3 from, Vector3 to, Direction direction)
        {
            _assetName = assetName;
            _from = from;
            _to = to;
            _direction = direction;
        }

        public bool Changed { get; private set; }

        public MapEditorCommandDto ToDto() =>
            new()
            {
                Kind = MapEditorCommandKind.MoveItem,
                AssetName = _assetName,
                Position = _to,
                PreviousPosition = _from,
                Direction = _direction,
            };

        public void Apply(MapEditorCommandContext ctx) => Changed = TryMove(ctx, _from, _to);

        public void Revert(MapEditorCommandContext ctx)
        {
            if (Changed)
                TryMove(ctx, _to, _from);
        }

        private bool TryMove(MapEditorCommandContext ctx, Vector3 from, Vector3 to)
        {
            if (ctx.ResolveAsset(_assetName) is not ItemObjectSo item)
                return false;

            ClearResult cleared = ctx.Construction.TryClearItem(from, item);
            if (!cleared.Success)
                return false;

            Quaternion rotation = SS3D.Systems.Inventory.Items.ItemPlacement.WorldRotation(
                item, TileHelper.GetRotationAngle(_direction));
            if (ctx.Construction.TryPlaceItem(item, to, rotation, setup: cleared.Setup).Success)
                return true;

            ctx.Construction.TryPlaceItem(item, from, rotation, setup: cleared.Setup);
            return false;
        }
    }

    /// <summary>
    /// Sets a sparse floor-decal id (0 clears). Snapshots previous id for invertibility.
    /// </summary>
    public sealed class SetFloorDecalCommand : IMapEditorCommand
    {
        private readonly Vector3 _position;
        private readonly ushort _decalId;
        private readonly ushort _previousDecalId;

        public SetFloorDecalCommand(Vector3 position, ushort decalId, ushort previousDecalId)
        {
            _position = position;
            _decalId = decalId;
            _previousDecalId = previousDecalId;
        }

        public MapEditorCommandDto ToDto() =>
            new()
            {
                Kind = _decalId == 0 ? MapEditorCommandKind.ClearFloorDecal : MapEditorCommandKind.SetFloorDecal,
                Position = _position,
                DecalId = _decalId,
            };

        public void Apply(MapEditorCommandContext ctx)
        {
            if (ctx.Map == null)
                return;

            if (ctx.Map.TrySetFloorDecal(_position, _decalId))
                ctx.NotifyFloorDecalsChanged();
        }

        public void Revert(MapEditorCommandContext ctx)
        {
            if (ctx.Map == null)
                return;

            if (ctx.Map.TrySetFloorDecal(_position, _previousDecalId))
                ctx.NotifyFloorDecalsChanged();
        }
    }

    /// <summary>
    /// Places or replaces a spawn marker. Snapshots the previous marker at the tile for undo.
    /// </summary>
    public sealed class PlaceSpawnPointCommand : IMapEditorCommand
    {
        private readonly SpawnPointRecord _record;
        private readonly bool _hadPrevious;
        private readonly SpawnPointRecord _previous;

        public PlaceSpawnPointCommand(SpawnPointRecord record, bool hadPrevious, SpawnPointRecord previous)
        {
            _record = record;
            _hadPrevious = hadPrevious;
            _previous = previous;
        }

        public MapEditorCommandDto ToDto() =>
            new()
            {
                Kind = MapEditorCommandKind.PlaceSpawnPoint,
                AssetName = MapEditorSpawnCatalog.Encode(_record),
                Position = _record.Position,
                Direction = _record.Direction,
            };

        public void Apply(MapEditorCommandContext ctx)
        {
            if (ctx.SpawnPoints == null)
                return;

            if (ctx.SpawnPoints.TryPlace(_record))
                ctx.NotifySpawnPointsChanged();
        }

        public void Revert(MapEditorCommandContext ctx)
        {
            if (ctx.SpawnPoints == null)
                return;

            if (_hadPrevious)
            {
                if (ctx.SpawnPoints.TryPlace(_previous))
                    ctx.NotifySpawnPointsChanged();
                return;
            }

            if (ctx.SpawnPoints.TryClearAt(_record.Position, out _))
                ctx.NotifySpawnPointsChanged();
        }
    }

    /// <summary>
    /// Clears a spawn marker. Snapshots the cleared record for undo.
    /// </summary>
    public sealed class ClearSpawnPointCommand : IMapEditorCommand
    {
        private readonly Vector3 _position;
        private readonly bool _hadPrevious;
        private readonly SpawnPointRecord _previous;

        public ClearSpawnPointCommand(Vector3 position, bool hadPrevious, SpawnPointRecord previous)
        {
            _position = position;
            _hadPrevious = hadPrevious;
            _previous = previous;
        }

        public MapEditorCommandDto ToDto() =>
            new()
            {
                Kind = MapEditorCommandKind.ClearSpawnPoint,
                Position = _position,
            };

        public void Apply(MapEditorCommandContext ctx)
        {
            if (ctx.SpawnPoints == null)
                return;

            if (ctx.SpawnPoints.TryClearAt(_position, out _))
                ctx.NotifySpawnPointsChanged();
        }

        public void Revert(MapEditorCommandContext ctx)
        {
            if (ctx.SpawnPoints == null || !_hadPrevious)
                return;

            if (ctx.SpawnPoints.TryPlace(_previous))
                ctx.NotifySpawnPointsChanged();
        }
    }

    /// <summary>
    /// Places or replaces a gas marker. Snapshots the previous marker at the tile for undo.
    /// </summary>
    public sealed class PlaceGasMarkerCommand : IMapEditorCommand
    {
        private readonly GasMarkerRecord _record;
        private readonly bool _hadPrevious;
        private readonly GasMarkerRecord _previous;

        public PlaceGasMarkerCommand(GasMarkerRecord record, bool hadPrevious, GasMarkerRecord previous)
        {
            _record = record;
            _hadPrevious = hadPrevious;
            _previous = previous;
        }

        public MapEditorCommandDto ToDto() =>
            new()
            {
                Kind = MapEditorCommandKind.PlaceGasMarker,
                AssetName = MapEditorGasMarkerCatalog.Encode(_record.Kind),
                Position = _record.Position,
                GasMarker = _record,
            };

        public void Apply(MapEditorCommandContext ctx) => ctx.GasMarkers?.TryPlace(_record);

        public void Revert(MapEditorCommandContext ctx)
        {
            if (_hadPrevious)
                ctx.GasMarkers?.TryPlace(_previous);
            else
                ctx.GasMarkers?.TryClearAt(_record.Position, out _);
        }
    }

    /// <summary>
    /// Clears a gas marker. Snapshots the cleared record for undo.
    /// </summary>
    public sealed class ClearGasMarkerCommand : IMapEditorCommand
    {
        private readonly Vector3 _position;
        private readonly bool _hadPrevious;
        private readonly GasMarkerRecord _previous;

        public ClearGasMarkerCommand(Vector3 position, bool hadPrevious, GasMarkerRecord previous)
        {
            _position = position;
            _hadPrevious = hadPrevious;
            _previous = previous;
        }

        public MapEditorCommandDto ToDto() =>
            new()
            {
                Kind = MapEditorCommandKind.ClearGasMarker,
                Position = _position,
            };

        public void Apply(MapEditorCommandContext ctx) => ctx.GasMarkers?.TryClearAt(_position, out _);

        public void Revert(MapEditorCommandContext ctx)
        {
            if (_hadPrevious)
                ctx.GasMarkers?.TryPlace(_previous);
        }
    }

    /// <summary>
    /// Undo support for the clear cascade: a tile command records every object its edit removed,
    /// dependents included, and its revert places back the ones whose slot is still empty. A floor's removal takes its
    /// paint (<see cref="FloorPaintEraser"/>), so a command can record that too and have it put back with the floor.
    /// </summary>
    internal static class DisplacedTiles
    {
        public static void Capture(MapEditorCommandContext ctx, List<RemovedTileRecord> into, Action edit,
            List<ErasedFloorPaint> erasedPaint = null)
        {
            into.Clear();
            erasedPaint?.Clear();
            if (ctx.Map == null)
            {
                edit();
                return;
            }

            using (ctx.Map.RecordRemovals(into))
            using (FloorPaintMap.RecordErasures(erasedPaint))
                edit();
        }

        public static void Restore(MapEditorCommandContext ctx, List<RemovedTileRecord> records,
            List<ErasedFloorPaint> erasedPaint = null)
        {
            if (ctx.Map == null || ctx.Construction == null)
                return;

            // Lower layers first: a plenum before its turf, a wall before its mounts.
            var ordered = new List<RemovedTileRecord>(records);
            ordered.Sort((a, b) => a.Tile.layer.CompareTo(b.Tile.layer));

            foreach (RemovedTileRecord record in ordered)
            {
                if (record.Tile == null)
                    continue;

                // The command's own revert may already have put this slot back.
                if (ctx.Map.TryGetTileLocation(record.Tile.layer, record.Origin, out ITileLocation location)
                    && !location.IsEmpty(record.Direction))
                {
                    continue;
                }

                // These objects stood here before the edit, so skip the build rules: a neighbour
                // rule must not refuse to restore the exact state the map was in.
                ctx.Construction.TryPlaceTile(
                    record.Tile, record.Origin, record.Direction, replaceExisting: false, skipBuildCheck: true, record.Setup, record.Yaw);
            }

            // After the floors: the paint goes back onto them.
            PutBackPaint(ctx, erasedPaint, Vector3.zero);
        }

        /// <summary>
        /// Paints each erased cell, <paramref name="offset"/> away, again: on a floor that stands there now, so a floor
        /// that did not come back leaves no paint on its empty cell.
        /// </summary>
        public static void PutBackPaint(MapEditorCommandContext ctx, List<ErasedFloorPaint> erasedPaint, Vector3 offset)
        {
            if (ctx.Map == null || erasedPaint == null || erasedPaint.Count == 0)
                return;

            foreach (ErasedFloorPaint erased in erasedPaint)
            {
                Vector3 cell = erased.Cell + offset;
                if (ctx.Map.CanPaint(cell))
                    ctx.Map.TrySetFloorPaint(cell, erased.Paint);
            }

            ctx.NotifyFloorDecalsChanged();
        }

        /// <summary>The setup a recorded removal of <paramref name="tile"/> at that slot carried; null when none matches.</summary>
        public static SavedSetupEntry[] SetupOf(List<RemovedTileRecord> records, TileObjectSo tile, Vector3 position, Direction direction)
        {
            Vector3 grid = TileHelper.GetClosestPosition(position);
            foreach (RemovedTileRecord record in records)
            {
                if (record.Tile == tile && record.Direction == direction
                    && Mathf.Approximately(record.Origin.x, grid.x) && Mathf.Approximately(record.Origin.z, grid.z))
                {
                    return record.Setup;
                }
            }

            return null;
        }
    }

    public sealed class CompoundCommand : IMapEditorCommand, IReportsChange
    {
        private readonly IMapEditorCommand[] _children;

        public CompoundCommand(IMapEditorCommand[] children) => _children = children;

        /// <summary>Any child changed the map; an empty compound changes nothing but stays an undo step, as before.</summary>
        public bool Changed
        {
            get
            {
                if (_children.Length == 0)
                    return true;

                foreach (IMapEditorCommand child in _children)
                {
                    if (child is not IReportsChange { Changed: false })
                        return true;
                }

                return false;
            }
        }

        public MapEditorCommandDto ToDto() =>
            new()
            {
                Kind = MapEditorCommandKind.Compound,
            };

        public void Apply(MapEditorCommandContext ctx)
        {
            foreach (IMapEditorCommand child in _children)
                child.Apply(ctx);
        }

        public void Revert(MapEditorCommandContext ctx)
        {
            for (int i = _children.Length - 1; i >= 0; i--)
                _children[i].Revert(ctx);
        }
    }
}
