using System.Collections.Generic;
using System.Linq;
using SS3D.Core;
using SS3D.Systems.Engineering;
using SS3D.Systems.Furniture;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Evacuation
{
    /// <summary>
    /// Server: the shuttle's one door. Bolted in flight and open to the crew at the dock. At departure it shuts whatever its
    /// power and whatever is in it, and who or what stands there goes inside, unharmed (<c>round-end.md</c> §3). A destroyed one does nothing.
    /// </summary>
    internal sealed class EvacHatch
    {
        /// <summary>How far inside what was in the doorway is put (tiles), and over how many tiles the people are spread.</summary>
        private const int DeepestTile = 6;
        private const int MostTiles = 3;

        private readonly EvacShuttleParts _parts;
        private readonly LooseThings _things = new();
        private readonly List<Vector3> _inside = new();

        public EvacHatch(EvacShuttleParts parts) => _parts = parts;

        private AirLockOpener Door
        {
            get
            {
                TileCoord cell = _parts.Hatch.Tile;
                return _parts.Map.TryGetTileLocation(TileLayer.Turf, cell.Centre, out ITileLocation turf)
                    && turf.TryGetPlacedObject(out PlacedTileObject placed) && placed != null
                    && placed.TryGetComponent(out AirLockOpener door) ? door : null;
            }
        }

        /// <summary>Raises or drops the bolts, wherever the leaves are.</summary>
        public void SetBolted(bool bolted)
        {
            if (Door is { } door && door.TryGetComponent(out MachineWiring wiring))
                wiring.ServerSetBolted(bolted);
        }

        /// <summary>Every tick from departure on: shut, then bolted.</summary>
        public void HoldShut()
        {
            if (Door is not { } door || !door.TryGetComponent(out MachineWiring wiring))
                return;

            if (!door.IsOpen)
            {
                wiring.ServerSetBolted(true);
                return;
            }

            ClearDoorway();
            wiring.ServerSetBolted(false);
            door.ServerCloseFromInteraction(regardless: true);
            if (!door.IsOpen)
                wiring.ServerSetBolted(true);
        }

        /// <summary>Everyone and everything on the hatch's tile, or half on it, goes to the nearest floor inside.</summary>
        private void ClearDoorway()
        {
            Vector2Int inward = -TileHelper.CoordinateDifferenceInFrontFacingDirection(_parts.Hatch.Outward);
            TileCoord first = _parts.Hatch.Tile.Offset(inward);
            MoveFurniture(first);

            _inside.Clear();
            HashSet<TileCoord> taken = LooseThings.FurnitureOn(_parts.Map);
            foreach (TileCoord cell in ReachableFloor.From(_parts.Tiles.QueryService, first, DeepestTile).OrderBy(taken.Contains).Take(MostTiles))
                _inside.Add(_parts.Grid.Shown.PointToWorld(cell.Centre));

            if (_inside.Count == 0)
                return;

            _things.Collect(IsInDoorway);
            for (int i = 0; i < _things.Count; i++)
                _things.Put(i, LooseThings.Spread(_inside[i % _inside.Count], i / _inside.Count));

            if (_things.Count > 0)
                Physics.SyncTransforms();
        }

        /// <summary>Loose furniture that fits nowhere inside stays, and the door shuts on it.</summary>
        private void MoveFurniture(TileCoord first)
        {
            foreach (Draggable loose in SceneRegistry<Draggable>.All.Where(IsLooseInDoorway).ToList())
            {
                PlacedTileObject placed = loose.GetComponent<PlacedTileObject>();
                HashSet<TileCoord> taken = LooseThings.FurnitureOn(_parts.Map);
                foreach (TileCoord cell in ReachableFloor.From(_parts.Tiles.QueryService, first, DeepestTile))
                {
                    if (!taken.Contains(cell) && TileRelocation.CanStandOn(_parts.Map, placed, cell.Grid) && LooseThings.TryPutFurniture(_parts.Map, placed, loose, cell.Grid))
                        break;
                }
            }
        }

        private bool IsLooseInDoorway(Draggable loose) => loose != null && !loose.IsLocked && IsInDoorway(loose.transform.position)
            && loose.TryGetComponent(out PlacedTileObject placed) && !placed.IsLifted;

        /// <summary>Half a metre past the tile on either side, which is more than the leaves and a body are deep.</summary>
        private bool IsInDoorway(Vector3 world)
        {
            Vector3 local = _parts.Grid.Shown.PointToLocal(world);
            Vector3 off = local - _parts.Hatch.Tile.Centre;
            bool alongX = TileHelper.CoordinateDifferenceInFrontFacingDirection(_parts.Hatch.Outward).x != 0;
            float deep = Mathf.Abs(alongX ? off.x : off.z);
            float wide = Mathf.Abs(alongX ? off.z : off.x);
            return deep < 0.9f && wide < 0.6f && Mathf.Abs(local.y) < 2.5f;
        }
    }
}
