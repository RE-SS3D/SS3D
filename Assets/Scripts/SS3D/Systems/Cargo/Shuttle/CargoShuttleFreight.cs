using System;
using System.Collections.Generic;
using System.Linq;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Systems.Entities;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Evacuation;
using SS3D.Systems.Furniture;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Shuttles;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Cargo.Shuttle
{
    /// <summary>
    /// Server: what is loose aboard the cargo shuttle, and so for sale, and what of it may never leave the station (/tg/
    /// <c>check_blacklist</c>). What is bolted down belongs to the shuttle.
    /// </summary>
    internal sealed class CargoShuttleFreight
    {
        private const int ReturnRadius = 8;

        private readonly ShuttleGrid _grid;
        private readonly LooseThings _things = new();
        private readonly List<GameObject> _goods = new();
        private readonly List<Draggable> _bannedFurniture = new();
        private readonly List<int> _bannedThings = new();

        public CargoShuttleFreight(ShuttleGrid grid) => _grid = grid;

        /// <summary>What <see cref="Look"/> found that may be sent.</summary>
        public IReadOnlyList<GameObject> Goods => _goods;

        /// <summary>Somebody, a creature, remains, the nuclear disk, mail or an undelivered department crate is aboard, wherever it is packed.</summary>
        public bool HasContraband => _bannedFurniture.Count > 0 || _bannedThings.Count > 0;

        public void Look()
        {
            _goods.Clear();
            _bannedFurniture.Clear();
            _bannedThings.Clear();
            _things.Collect(_grid.HasDeckUnder);
            for (int i = 0; i < _things.Count; i++)
            {
                GameObject thing = _things.At(i);
                bool isItem = thing.TryGetComponent(out Item item);
                if (!isItem || !ExportSale.MaySend(thing))
                {
                    _bannedThings.Add(i);
                }
                else if (!item.Anchored && !item.Deleting)
                {
                    _goods.Add(thing);
                }
            }

            List<Vector3> hiding = HidingPlaces();
            foreach (Draggable piece in SceneRegistry<Draggable>.All)
            {
                if (piece == null || !_grid.HasDeckUnder(piece.transform.position)
                    || (piece.TryGetComponent(out PlacedTileObject placed) && placed.IsLifted))
                {
                    continue;
                }

                // A body is in the things already.
                if (_things.Contains(piece.gameObject))
                {
                    continue;
                }

                if (!ExportSale.MaySend(piece.gameObject) || hiding.Any(place => IsInside(place, piece)))
                {
                    // Bolted down too, or a locker wrenched to the deck would smuggle whoever is in it.
                    _bannedFurniture.Add(piece);
                }
                else if (!piece.IsLocked)
                {
                    _goods.Add(piece.gameObject);
                }
            }
        }

        /// <summary>
        /// Puts what CentCom won't take back inside the station's airlock, as its drop pod does in /tg/. With
        /// <paramref name="creaturesOnly"/> just the creatures, which can't ride a shuttle.
        /// </summary>
        public void ServerReturnContraband(TileSubSystem tiles, TileEdge dock, bool creaturesOnly)
        {
            if (PeerGuard.RefuseOnClient(this)) return;
            if (!HasContraband || !tiles.TryGetMap(TileMapRegistry.StationId, out TileMap station))
            {
                return;
            }

            TileCoord inside = dock.Tile.Offset(-TileHelper.CoordinateDifferenceInFrontFacingDirection(dock.Outward));
            HashSet<TileCoord> taken = LooseThings.FurnitureOn(station);
            List<TileCoord> floor = Floor(tiles, inside, null).Concat(Floor(tiles, inside, door => door != dock.Tile)).Distinct().ToList();
            foreach (Draggable piece in _bannedFurniture)
            {
                if (creaturesOnly || piece == null || !piece.TryGetComponent(out PlacedTileObject placed))
                {
                    continue;
                }

                foreach (TileCoord tile in floor)
                {
                    if (!taken.Contains(tile) && TileRelocation.CanStandOn(station, placed, tile.Grid)
                        && LooseThings.TryPutFurniture(station, placed, piece, tile.Grid))
                    {
                        // Its bolts stayed in the deck.
                        if (piece.TryGetComponent(out FloorBolts bolts))
                        {
                            bolts.ServerSetBolted(station, false);
                        }

                        taken.Add(tile);
                        break;
                    }
                }
            }

            List<TileCoord> open = floor.Where(tile => !taken.Contains(tile)).ToList();
            if (open.Count == 0)
            {
                open.Add(inside);
            }

            for (int i = 0; i < _bannedThings.Count; i++)
            {
                GameObject thing = _things.At(_bannedThings[i]);
                if (creaturesOnly && (thing.TryGetComponent(out Item _) || thing.TryGetComponent(out GridRider _)))
                {
                    continue;
                }

                _things.Put(_bannedThings[i], LooseThings.Spread(tiles.QueryService.TileToWorld(open[i % open.Count]), i / open.Count));
            }

            Physics.SyncTransforms();
        }

        private static IEnumerable<TileCoord> Floor(TileSubSystem tiles, TileCoord inside, Predicate<TileCoord> opensDoor) =>
            ReachableFloor.From(tiles.QueryService, inside, ReturnRadius, opensDoor);

        /// <summary>Where somebody is shut in something: a locker, say.</summary>
        private List<Vector3> HidingPlaces()
        {
            List<Vector3> places = new();
            if (SubSystems.TryGet(out EntitySubSystem entities))
            {
                foreach (Entity entity in entities.SpawnedPlayers)
                {
                    if (entity != null && StowRegistry.TryGet(entity.gameObject, out IBodyStow stow) && _grid.HasDeckUnder(stow.Position))
                    {
                        places.Add(stow.Position);
                    }
                }
            }

            return places;
        }

        private static bool IsInside(Vector3 place, Draggable piece)
        {
            Vector3 off = place - piece.transform.position;
            return (off.x * off.x) + (off.z * off.z) < 0.25f;
        }
    }
}
