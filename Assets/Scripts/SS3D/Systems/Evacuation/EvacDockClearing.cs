using System;
using System.Collections.Generic;
using SS3D.Core.Behaviours;
using SS3D.Core;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Shuttles;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Evacuation
{
    /// <summary>
    /// Server: nothing holds the shuttle up (<c>round-end.md</c> §3). What is built where it docks goes, loose furniture, people
    /// and items move to the deck inside the airlock.
    /// </summary>
    internal sealed class EvacDockClearing
    {
        private const int SearchRadius = 8;

        /// <summary>How near the hull a body still touches it (metres).</summary>
        private const float BodyRadius = 0.4f;

        private readonly EvacShuttleParts _parts;
        private readonly LooseThings _things = new();
        private readonly List<TileCoord> _blockers = new();
        private readonly List<PlacedTileObject> _built = new();
        private readonly List<Vector3> _deck = new();

        /// <summary>The first tile inside the station's airlock.</summary>
        private readonly TileCoord _inside;

        public EvacDockClearing(EvacShuttleParts parts)
        {
            _parts = parts;
            _inside = parts.Dock.Tile.Offset(-TileHelper.CoordinateDifferenceInFrontFacingDirection(parts.Dock.Outward));
        }

        public void Clear()
        {
            if (PeerGuard.RefuseOnClient(this)) return;
            if (!_parts.Tiles.TryGetMap(TileMapRegistry.StationId, out TileMap station))
                return;

            ClearBuilt(station);
            MoveFurniture(station);
            MoveThings(station);
        }

        private void ClearBuilt(TileMap station)
        {
            DockFit.FindBlockers(_parts.Tiles.Maps, _parts.Map, _parts.Place, _blockers);
            _built.Clear();
            foreach (TileCoord tile in _blockers)
            {
                if (tile.MapId != TileMapRegistry.StationId || !station.TryGetTileLocations(tile.Centre, out ITileLocation[] layers))
                    continue;

                foreach (ITileLocation layer in layers)
                {
                    foreach (PlacedTileObject placed in layer.GetAllPlacedObject())
                    {
                        if (placed != null && !_built.Contains(placed))
                            _built.Add(placed);
                    }
                }
            }

            // From the top down: what stands on a floor goes before the floor.
            _built.Sort((a, b) => b.tileObjectSO.layer.CompareTo(a.tileObjectSO.layer));
            foreach (PlacedTileObject placed in _built)
            {
                if (placed == null || (IsLoose(placed, out Draggable loose) && TryMoveOut(station, placed, loose)))
                    continue;

                station.ClearTileObject(new Vector3(placed.WorldOrigin.x, 0f, placed.WorldOrigin.y), placed.tileObjectSO.layer, placed.Direction);
            }
        }

        /// <summary>Loose furniture stands wherever it was dragged, also far from the tile it is registered on.</summary>
        private void MoveFurniture(TileMap station)
        {
            _built.Clear();
            foreach (Draggable loose in SceneRegistry<Draggable>.All)
            {
                if (loose != null && loose.TryGetComponent(out PlacedTileObject placed) && !placed.IsLifted && !loose.IsLocked
                    && _parts.IsInPlace(loose.transform.position) && !_parts.Grid.HasDeckUnder(loose.transform.position))
                {
                    _built.Add(placed);
                }
            }

            foreach (PlacedTileObject placed in _built)
            {
                if (placed.TryGetComponent(out Draggable loose))
                    TryMoveOut(station, placed, loose);
            }
        }

        private static bool IsLoose(PlacedTileObject placed, out Draggable loose) => placed.TryGetComponent(out loose) && !loose.IsLocked;

        private bool TryMoveOut(TileMap station, PlacedTileObject placed, Draggable loose)
        {
            // Dragged away since: only its registration is in the way.
            if (!_parts.IsInPlace(loose.transform.position)
                && TileRelocation.TryRegister(station, placed, TileRelocation.CellAt(station, loose.transform.position)))
            {
                return true;
            }

            HashSet<TileCoord> taken = LooseThings.FurnitureOn(station);
            if (!TryFindCell(cell => !taken.Contains(new TileCoord(TileMapRegistry.StationId, cell)) && TileRelocation.CanStandOn(station, placed, cell), out Vector2Int free))
                return false;

            return LooseThings.TryPutFurniture(station, placed, loose, free);
        }

        private void MoveThings(TileMap station)
        {
            _things.Collect(IsInTheWay);
            if (_things.Count == 0)
                return;

            _deck.Clear();
            HashSet<TileCoord> taken = LooseThings.FurnitureOn(station);
            foreach (TileCoord tile in ReachableFloor.From(_parts.Tiles.QueryService, _inside, SearchRadius))
            {
                if (!_parts.IsInPlace(tile.Centre) && !taken.Contains(tile))
                    _deck.Add(_parts.Tiles.QueryService.TileToWorld(tile));
                if (_deck.Count >= _things.Count)
                    break;
            }

            if (_deck.Count == 0)
                _deck.Add(_inside.Centre);

            for (int i = 0; i < _things.Count; i++)
                _things.Put(i, LooseThings.Spread(_deck[i % _deck.Count], i / _deck.Count));
            Physics.SyncTransforms();
        }

        /// <summary>Under the hull, or against it, where it comes to stand; whoever is aboard already only when a wall stands there.</summary>
        private bool IsInTheWay(Vector3 world)
        {
            if (Mathf.Abs(world.y) > 3f)
                return false;

            if (_parts.Grid.HasDeckUnder(world))
            {
                TileCoord aboard = TileCoord.At(_parts.Grid.Shown.PointToLocal(world), _parts.Grid.Id);
                return _parts.Tiles.QueryService.TryGetOccupancy(aboard, out TileOccupancy there) && there.HasWall;
            }

            for (int x = -1; x <= 1; x++)
            {
                for (int z = -1; z <= 1; z++)
                {
                    if (_parts.IsInPlace(world + new Vector3(x * BodyRadius, 0f, z * BodyRadius)))
                        return !IsStationDoorway(world);
                }
            }

            return false;
        }

        /// <summary>The airlock's own tile touches the hatch, and whoever waits there is in nobody's way.</summary>
        private bool IsStationDoorway(Vector3 world) => TileCoord.At(world, TileMapRegistry.StationId) == _parts.Dock.Tile;

        /// <summary>A tile for furniture, which can't share one: inside the airlock, or behind the doors there once that is full.</summary>
        private bool TryFindCell(Func<Vector2Int, bool> isGood, out Vector2Int found) =>
            TryFindCell(isGood, null, out found) || TryFindCell(isGood, door => door != _parts.Dock.Tile, out found);

        private bool TryFindCell(Func<Vector2Int, bool> isGood, Predicate<TileCoord> opensDoor, out Vector2Int found)
        {
            foreach (TileCoord tile in ReachableFloor.From(_parts.Tiles.QueryService, _inside, SearchRadius, opensDoor))
            {
                if (!_parts.IsInPlace(tile.Centre) && isGood(tile.Grid))
                {
                    found = tile.Grid;
                    return true;
                }
            }

            found = default;
            return false;
        }
    }
}
