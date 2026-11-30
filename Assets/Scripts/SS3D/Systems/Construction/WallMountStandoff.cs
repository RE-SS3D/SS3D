using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Construction
{
    /// <summary>
    /// Keeps a wall mount on the surface of wall panelling (<see cref="WallPanels"/>). A mount shares its wall's tile
    /// and is modelled against the bare wall face; when the side it faces is panelled it stands out by the panel's
    /// depth, and goes back when the panelling is pried off. The whole mount moves, since most keep their mesh and
    /// collider on the root, but never far enough to leave its tile.
    /// <para>
    /// The position is set from the tile's centre rather than nudged, so the server, clients and a mount's own
    /// NetworkTransform all land on the same spot from the synced panel state; nothing more is synced or saved.
    /// Lights lowered for classic walls move their children, so the two stack.
    /// </para>
    /// </summary>
    public sealed class WallMountStandoff : MonoBehaviour
    {
        /// <summary>How far a panel's surface stands proud of the wall face (0.316 m against 0.221 m from the wall's centre).</summary>
        public const float PanelDepth = 0.095f;

        private static readonly Dictionary<Vector2Int, List<WallMountStandoff>> ByCell = new();

        private Vector2Int _cell;
        private bool _registered;

        /// <summary>How far out the mount stands now.</summary>
        public float Standoff { get; private set; }

        /// <summary>Re-checks every mount on the wall at <paramref name="cell"/>.</summary>
        public static void RefreshCell(Vector2Int cell)
        {
            if (!ByCell.TryGetValue(cell, out List<WallMountStandoff> mounts))
            {
                return;
            }

            for (int i = mounts.Count - 1; i >= 0; i--)
            {
                if (mounts[i] == null)
                {
                    mounts.RemoveAt(i);
                }
                else
                {
                    mounts[i].Refresh();
                }
            }
        }

        private void OnEnable() => Refresh();

        // A spawned mount can be enabled before its spawn position arrives; look again once it has.
        private void Start() => Refresh();

        private void OnDisable() => Unregister();

        private void Refresh()
        {
            Vector3 position = transform.position;
            Vector2Int cell = new(Mathf.RoundToInt(position.x), Mathf.RoundToInt(position.z));
            if (!_registered || cell != _cell)
            {
                Unregister();
                _cell = cell;
                if (!ByCell.TryGetValue(cell, out List<WallMountStandoff> mounts))
                {
                    mounts = new List<WallMountStandoff>();
                    ByCell[cell] = mounts;
                }

                mounts.Add(this);
                _registered = true;
            }

            Vector2Int facing = Facing();
            Standoff = WallPanels.IsPanelledAt(cell, Side(facing)) ? PanelDepth : 0f;
            Vector3 target = new(cell.x + (facing.x * Standoff), position.y, cell.y + (facing.y * Standoff));
            if ((target - position).sqrMagnitude > 1e-8f)
            {
                transform.position = target;
            }
        }

        private void Unregister()
        {
            if (_registered && ByCell.TryGetValue(_cell, out List<WallMountStandoff> mounts))
            {
                mounts.Remove(this);
                if (mounts.Count == 0)
                {
                    ByCell.Remove(_cell);
                }
            }

            _registered = false;
        }

        /// <summary>The way the mount faces, snapped to a tile side (x east, y north).</summary>
        private Vector2Int Facing()
        {
            Vector3 f = transform.forward;
            return Mathf.Abs(f.x) > Mathf.Abs(f.z) ? new Vector2Int(f.x > 0f ? 1 : -1, 0) : new Vector2Int(0, f.z > 0f ? 1 : -1);
        }

        /// <summary>The wall side (clockwise from north, as <see cref="WallPanels"/> counts them) the mount faces.</summary>
        private static int Side(Vector2Int facing) =>
            facing.y > 0 ? 0 : facing.x > 0 ? 1 : facing.y < 0 ? 2 : 3;
    }
}
