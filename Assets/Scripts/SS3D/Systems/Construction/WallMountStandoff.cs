#pragma warning disable SS3D0013 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using System.Collections.Generic;
using SS3D.Attributes;
using SS3D.Core;
using SS3D.Systems.Tile;
using SS3D.Systems.Tile.Connections.DualGrid;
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
    /// Lights lowered for classic walls move a child of theirs (<see cref="ClassicWallHeight"/>), so the two stack.
    /// </para>
    /// <para>
    /// The experimental dual-grid walls are thinner and classic height: a mount on one comes in to its face
    /// (<see cref="DualGridWallConnector.FaceDepthToward"/>, against the classic face's <see cref="ClassicFaceDepth"/>), and a light
    /// on one comes down as on a classic wall (<see cref="ClassicWallHeight.SetOnShortWall"/>). Panelled, it stands on the panel
    /// drawn there (<see cref="DualGridWallKit.PanelDepth"/>): its steel panels reach as far out as the classic wall's, not
    /// <see cref="PanelDepth"/> from its thinner face, and its wood ones less far.
    /// </para>
    /// <para>
    /// A mount looks its wall up in the tile map, so it looks again whenever a turf lands on or leaves its cell
    /// (<see cref="TurfObserver"/>): on a remote client a wall only reaches the map once its <see cref="PlacedTileObject"/>
    /// registers, which can be after the mount spawned, and not every dual-grid wall has <see cref="WallPanels"/> to refresh it.
    /// </para>
    /// <para>
    /// The dual-grid walls also carry a trim along their top, deeper than the face. A mount that high, which would hang
    /// inside it, sits on the trim instead (<see cref="_onTopTrim"/>, the security camera).
    /// </para>
    /// </summary>
    public sealed class WallMountStandoff : MonoBehaviour
    {
        /// <summary>How far a panel's surface stands proud of the wall face (0.316 m against 0.221 m from the wall's centre).</summary>
        public const float PanelDepth = 0.095f;

        /// <summary>How far the classic wall's face stands from the tile's centre: what mounts are modelled against.</summary>
        public const float ClassicFaceDepth = 0.221f;

        /// <summary>How far the trim along the top of every dual-grid wall stands from the tile's centre; it starts at 1.86 m.</summary>
        public const float TopTrimDepth = 0.375f;

        [Tooltip("Hangs on the trim along the top of a dual-grid wall rather than on the face below it.")]
        [SerializeField]
        private bool _onTopTrim;

        [RoundScoped]
        private static readonly CellMap<List<WallMountStandoff>> ByCell = new();
        private static readonly TurfObserver Turfs = new();
        private static TileMapRegistry ObservedMaps;

        private TileCoord _cell;
        private bool _registered;

        /// <summary>How far out the mount stands now.</summary>
        public float Standoff { get; private set; }

        /// <summary>Re-checks every mount on the wall at <paramref name="cell"/>.</summary>
        public static void RefreshCell(TileCoord cell)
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
            TileCoord cell = TileMaps.TileOf(transform);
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

            ObserveMaps();
            TileMap map = TileMaps.MapWithId(cell.MapId);
            MapFrame frame = map != null ? map.Frame : default;
            Vector2Int facing = Facing(frame);
            DualGridWallConnector dualGrid = DualGridWallAt(map, cell);
            float depth = SurfaceDepth(dualGrid, cell, Side(facing));
            bool hangsOnTrim = _onTopTrim && dualGrid != null && dualGrid.FaceDepthToward((Direction)(2 * Side(facing))) > 0f;
            Standoff = (hangsOnTrim ? Mathf.Max(TopTrimDepth, depth) : depth) - ClassicFaceDepth;
            if (TryGetComponent(out ClassicWallHeight height))
            {
                height.SetOnShortWall(dualGrid != null);
            }

            Vector3 target = frame.ToWorld(new Vector3(
                cell.Grid.x + (facing.x * Standoff), frame.ToMap(position).y, cell.Grid.y + (facing.y * Standoff)));
            if ((target - position).sqrMagnitude > 1e-8f)
            {
                transform.position = target;
            }
        }

        /// <summary>How far what the mount hangs on stands from the wall's centre: its bare face, or the panel over it.</summary>
        private static float SurfaceDepth(DualGridWallConnector dualGrid, TileCoord cell, int side)
        {
            WallPanelKind panel = WallPanels.KindAt(cell, side);
            float face = dualGrid != null ? dualGrid.FaceDepthToward((Direction)(2 * side)) : 0f;
            face = face > 0f ? face : ClassicFaceDepth;
            if (panel == WallPanelKind.None)
            {
                return face;
            }

            float drawn = dualGrid != null ? dualGrid.Kit.PanelDepth(WallPanels.StyleOf(panel)) : 0f;
            return drawn > 0f ? drawn : face + PanelDepth;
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

        /// <summary>Watches every map's turfs, once a session: the registry goes with it, and its observers too.</summary>
        private static void ObserveMaps()
        {
            TileMapRegistry maps = SubSystems.GetOrNull<TileSubSystem>()?.Maps;
            if (maps == null || maps == ObservedMaps)
            {
                return;
            }

            maps.AddObserver(Turfs);
            ObservedMaps = maps;
        }

        /// <summary>The dual-grid wall at <paramref name="cell"/>, or null when it isn't one.</summary>
        private static DualGridWallConnector DualGridWallAt(TileMap map, TileCoord cell)
        {
            if (map == null || !map.TryGetTileLocations(new Vector3(cell.Grid.x, 0f, cell.Grid.y), out ITileLocation[] locations)
                || locations[(int)TileLayer.Turf] is not SingleTileLocation turf || turf.PlacedObject == null)
            {
                return null;
            }

            return turf.PlacedObject.TryGetComponent(out DualGridWallConnector connector) && connector.Kit != null ? connector : null;
        }

        /// <summary>The way the mount faces on its map, snapped to a tile side (x east, y north).</summary>
        private Vector2Int Facing(MapFrame frame)
        {
            Vector3 f = Quaternion.Inverse(frame.ToWorld(Quaternion.identity)) * transform.forward;
            return Mathf.Abs(f.x) > Mathf.Abs(f.z) ? new Vector2Int(f.x > 0f ? 1 : -1, 0) : new Vector2Int(0, f.z > 0f ? 1 : -1);
        }

        /// <summary>The wall side (clockwise from north, as <see cref="WallPanels"/> counts them) the mount faces.</summary>
        private static int Side(Vector2Int facing) =>
            facing.y > 0 ? 0 : facing.x > 0 ? 1 : facing.y < 0 ? 2 : 3;

        /// <summary>Mounts leave their cell when disabled, so a stopped round should find none.</summary>
        [SessionReset(StateScope.Round)]
        private static int ForgetMounts() => ByCell.Clear();

        /// <summary>The observer lives on the maps, which go with the session; the next ones are observed afresh.</summary>
        [SessionReset(StateScope.Session, ResetExpect.Clears, Reason = "the observed maps are destroyed with the session")]
        private static int ForgetMap()
        {
            int found = ReferenceEquals(ObservedMaps, null) ? 0 : 1;
            ObservedMaps = null;
            return found;
        }

        /// <summary>Re-checks the mounts on a cell when a wall is placed there or taken away, on the server or a client's map.</summary>
        private sealed class TurfObserver : ITileMutationObserver
        {
            public void OnTilePlaced(ITileOccupant occupant, TileCoord coord)
            {
                if (occupant != null && occupant.Layer == TileLayer.Turf)
                {
                    RefreshCell(coord);
                }
            }

            public void OnTileCleared(ITileOccupant occupant, TileCoord coord, TileLayer layer)
            {
                if (layer == TileLayer.Turf)
                {
                    RefreshCell(coord);
                }
            }

            public void OnChunkCreated(TileChunkRef chunk)
            {
            }

            public void OnTileStateChanged(TileCoord coord)
            {
            }
        }
    }
}
