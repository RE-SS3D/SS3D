using System.Collections.Generic;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.StructuralDamage
{
    /// <summary>
    /// Server: the breakable devices that stand on no tile (a gas tank, carried or lying about), hit by a blast where they
    /// are. During a blast their tiles are worked out once.
    /// </summary>
    public sealed class BlastLooseDevices
    {
        private readonly ITileQueryService _query;
        private readonly Dictionary<TileCoord, List<BreakableDevice>> _byTile = new();
        private bool _indexed;

        public BlastLooseDevices(ITileQueryService query)
        {
            _query = query;
        }

        /// <summary>Forgets the tiles of the last blast.</summary>
        public void Clear()
        {
            _byTile.Clear();
            _indexed = false;
        }

        /// <param name="inBlast">Whether this is one tile of a whole blast, which shares the index until <see cref="Clear"/>.</param>
        public void Damage(TileCoord coord, float force, bool inBlast)
        {
            IReadOnlyList<BreakableDevice> loose = BreakableDevice.ServerLooseDevices;
            if (loose.Count == 0)
                return;

            if (inBlast)
            {
                if (!_indexed)
                {
                    Index(coord.MapId);
                    _indexed = true;
                }

                if (!_byTile.TryGetValue(coord, out List<BreakableDevice> devices))
                    return;

                for (int i = 0; i < devices.Count; i++)
                {
                    BreakableDevice device = devices[i];
                    if (device != null && !device.IsBroken)
                        device.ServerApplyDamage(force, StructuralDamageSource.Blast);
                }

                return;
            }

            for (int i = loose.Count - 1; i >= 0; i--)
            {
                BreakableDevice device = loose[i];
                if (device == null || device.IsBroken)
                    continue;

                if (_query.WorldToTile(ResolveWorldPosition(device), coord.MapId) == coord)
                    device.ServerApplyDamage(force, StructuralDamageSource.Blast);
            }
        }

        private void Index(int mapId)
        {
            _byTile.Clear();
            IReadOnlyList<BreakableDevice> loose = BreakableDevice.ServerLooseDevices;
            for (int i = 0; i < loose.Count; i++)
            {
                BreakableDevice device = loose[i];
                if (device == null || device.IsBroken)
                    continue;

                TileCoord tile = _query.WorldToTile(ResolveWorldPosition(device), mapId);
                if (!_byTile.TryGetValue(tile, out List<BreakableDevice> list))
                    _byTile[tile] = list = new List<BreakableDevice>(1);

                list.Add(device);
            }
        }

        private static Vector3 ResolveWorldPosition(BreakableDevice device)
        {
            if (device.TryGetComponent(out Item item) && item.Container != null)
                return item.Container.transform.position;

            return device.transform.position;
        }
    }
}
