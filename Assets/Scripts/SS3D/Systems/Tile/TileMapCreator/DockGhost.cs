using System.Collections.Generic;
using SS3D.Core;
using SS3D.Systems.Tile.MapEditor;
using SS3D.Systems.Tile.MapEditor.TileGroups;
using SS3D.Systems.Tile.SpawnPoints;
using SS3D.Systems.Tile.Validation;
using UnityEngine;

namespace SS3D.Systems.Tile.TileMapCreator
{
    /// <summary>A dock marker's ghost draws the whole shuttle where it will stand: green where it is clear, red where something is in the way.</summary>
    internal sealed class DockGhost : MonoBehaviour
    {
        private readonly HashSet<Vector2Int> _cells = new();
        private readonly HashSet<Vector2Int> _blocked = new();
        private MapEditorSelectionOverlay _outline;
        private SpawnPointKind _kind;
        private TileGroup _hull;

        public static void AddTo(GameObject ghost, SpawnPointKind kind)
        {
            TileGroup hull = DockSpace.HullFor(kind);
            if (hull == null)
            {
                return;
            }

            DockGhost dock = ghost.AddComponent<DockGhost>();
            dock._kind = kind;
            dock._hull = hull;
        }

        /// <summary>Draws the outline where <paramref name="ghost"/> is now. Returns what is wrong there; null when nothing is, or it is no dock.</summary>
        public static string Refresh(ConstructionHologram ghost, TileMap map)
        {
            if (map == null || !ghost.Hologram.TryGetComponent(out DockGhost dock))
            {
                return null;
            }

            // A hologram turns its behaviours off. This one has to be told when the ghost is hidden.
            dock.enabled = true;
            return dock.Show(map, new TileEdge(TileCoord.At(ghost.TargetPosition, TileMapRegistry.StationId), ghost.Direction));
        }

        private string Show(TileMap map, TileEdge edge)
        {
            bool isCargo = _kind == SpawnPointKind.CargoDock;
            TileEdge? evacuation = isCargo && SubSystems.TryGet(out TileSubSystem tiles) && tiles.SpawnPoints != null
                ? DockSpace.EvacuationDock(tiles.SpawnPoints.Records)
                : null;
            _blocked.Clear();
            string problem = DockSpace.ProblemAt(_hull, edge, cell => TileGroup.KindAt(map, cell), evacuation, _blocked);
            _cells.Clear();
            _cells.UnionWith(DockSpace.CellsOf(_hull, edge));
            _outline ??= new MapEditorSelectionOverlay();
            _outline.ShowLanding(_cells, _blocked, edge.Beyond.Grid, problem == null);
            return problem == null ? null : $"The {(isCargo ? "cargo" : "evac")} dock {problem}";
        }

        private void OnDisable() => _outline?.ClearPreview();

        private void OnDestroy() => _outline?.Dispose();
    }
}
