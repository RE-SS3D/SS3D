using System.Collections.Generic;
using SS3D.Systems.Engineering;
using SS3D.Systems.Furniture;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Evacuation
{
    /// <summary>
    /// Server: the shuttle's one door. Bolted in flight and open to the crew at the dock. At departure it shuts whatever its
    /// power, and whoever stands in it goes inside, unharmed (<c>round-end.md</c> §3). A destroyed one does nothing.
    /// </summary>
    internal sealed class EvacHatch
    {
        /// <summary>How deep inside the people from the doorway are put (tiles).</summary>
        private const int DeepestTile = 3;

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
            if (door.IsPowered)
                door.ServerCloseFromInteraction();
            else
                door.ServerPryWithoutPower();

            if (!door.IsOpen)
                wiring.ServerSetBolted(true);
        }

        /// <summary>Everyone and everything on the hatch's tile, or half on it, goes one to three tiles inside.</summary>
        private void ClearDoorway()
        {
            Vector2Int inward = -TileHelper.CoordinateDifferenceInFrontFacingDirection(_parts.Hatch.Outward);
            _inside.Clear();
            for (int i = 1; i <= DeepestTile; i++)
            {
                TileCoord cell = _parts.Hatch.Tile.Offset(inward * i);
                if (_parts.IsWalkable(cell))
                    _inside.Add(_parts.Grid.Shown.PointToWorld(cell.Centre));
            }

            if (_inside.Count == 0)
                return;

            _things.Collect(IsInDoorway);
            for (int i = 0; i < _things.Count; i++)
                _things.Put(i, LooseThings.Spread(_inside[i % _inside.Count], i / _inside.Count));

            if (_things.Count > 0)
                Physics.SyncTransforms();
        }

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
