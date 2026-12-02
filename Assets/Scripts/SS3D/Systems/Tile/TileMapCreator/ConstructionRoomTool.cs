using SS3D.Systems.Tile.MapEditor;
using SS3D.Systems.Tile.MapEditor.Commands;
using System;
using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Tile.TileMapCreator
{
    /// <summary>
    /// The room tool (<see cref="MapEditorTool.Room"/>): previews walls on a dragged rectangle's border and floor inside,
    /// each with its own ghost set, and sends the rectangle as one <see cref="BuildRoomCommand"/>. A room replaces
    /// everything above the subfloor in its rectangle, so every cell previews as buildable.
    /// </summary>
    internal sealed class ConstructionRoomTool
    {
        private const string ReplacesHint = "Builds over everything in the box; the wires and pipes under the floor stay";

        private readonly ConstructionHologramSet _wallGhosts = new();
        private readonly ConstructionHologramSet _floorGhosts = new();
        private readonly List<Vector3> _border = new();
        private readonly List<Vector3> _interior = new();
        private readonly HashSet<Vector2Int> _box = new();

        public TileObjectSo Wall { get; private set; }
        public TileObjectSo Floor { get; private set; }
        public bool HasParts => Wall != null && Floor != null;
        public bool HasGhosts => _wallGhosts.Count > 0 || _floorGhosts.Count > 0;

        public void SetParts(TileObjectSo wall, TileObjectSo floor)
        {
            Wall = wall;
            Floor = floor;
        }

        public void KeepActive()
        {
            _wallGhosts.KeepActive();
            _floorGhosts.KeepActive();
        }

        public void HideGhosts()
        {
            _wallGhosts.Resize(0, null);
            _floorGhosts.Resize(0, null);
        }

        public void Clear()
        {
            _wallGhosts.Clear();
            _floorGhosts.Clear();
        }

        /// <summary>Previews a drag between two corner tiles: ghosts over every cell, the size readout and a note on what it replaces.</summary>
        public void Preview(TileMap map, Vector2Int corner, Vector2Int oppositeCorner,
            Func<TileObjectSo, ConstructionHologram> create, ConstructionDragFeedback feedback, MapEditorSubSystem editor)
        {
            if (map == null || !HasParts)
                return;

            if (MapEditorPlacementRules.RectangleCellCount(corner, oppositeCorner) > MapEditorPlacementRules.MaxDragCells)
            {
                HideGhosts();
                feedback.ShowTooBig(editor);
                return;
            }

            feedback.TooBig = false;
            MapEditorPlacementRules.RoomCells(corner, oppositeCorner, _border, _interior);
            _box.Clear();
            foreach (Vector3 cell in _border)
                _box.Add(new Vector2Int(Mathf.RoundToInt(cell.x), Mathf.RoundToInt(cell.z)));
            foreach (Vector3 cell in _interior)
                _box.Add(new Vector2Int(Mathf.RoundToInt(cell.x), Mathf.RoundToInt(cell.z)));

            ShowGhosts(map, Wall, _border, _wallGhosts, create, _box);
            ShowGhosts(map, Floor, _interior, _floorGhosts, create, _box);
            feedback.Show(editor, "Room · " + MapEditorPlacementRules.RectangleReadout(corner, oppositeCorner), ReplacesHint);
        }

        /// <summary>Sends the room as one gesture, so one undo takes the whole room and puts back what it replaced.</summary>
        public void Submit(Vector2Int corner, Vector2Int oppositeCorner, bool autoSubfloor, MapEditorSubSystem editor)
        {
            if (editor == null)
                return;

            if (!HasParts)
            {
                editor.ShowLocalToast("Pick a wall and a floor in the library first");
                return;
            }

            editor.SubmitCommands(new[]
            {
                new MapEditorCommandDto
                {
                    Kind = MapEditorCommandKind.BuildRoom,
                    AssetName = Wall.NameString,
                    SecondaryAssetName = Floor.NameString,
                    PreviousPosition = new Vector3(corner.x, 0f, corner.y),
                    Position = new Vector3(oppositeCorner.x, 0f, oppositeCorner.y),
                    AutoSubfloor = autoSubfloor,
                },
            });
        }

        private static void ShowGhosts(TileMap map, TileObjectSo part, List<Vector3> cells, ConstructionHologramSet ghosts,
            Func<TileObjectSo, ConstructionHologram> create, HashSet<Vector2Int> cleared)
        {
            ghosts.Resize(cells.Count, () => create(part));
            for (int i = 0; i < cells.Count; i++)
            {
                ghosts.MoveTo(i, cells[i]);
                ghosts[i].ChangeHologramColor(ConstructionMode.Valid);
            }

            // The room replaces what stands in its box: its walls join each other and what is outside, not what they build over.
            ConstructionGhostAdjacency.Apply(map, part, ghosts.Active, cleared);
        }
    }
}
