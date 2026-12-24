using SS3D.Core;
using SS3D.Systems.Inputs;
using SS3D.Systems.Tile.MapEditor.Commands;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace SS3D.Systems.Tile.MapEditor
{
    /// <summary>
    /// Upper › Wall Panels: panels wall faces (<see cref="IWallPanelSides"/>), one face at a time, as the map editor's own
    /// tool for what a floor tile does in game. Click a face, drag along a wall for a line of faces on that side, Shift-drag
    /// over a room for every face that looks into the rectangle; the Delete tool, Ctrl held when the stroke starts, or a
    /// right click strips; Dropper (or Select) takes a face's kind. The walls draw the result while the cursor is on them
    /// (<see cref="IWallPanelSides.SetPreview"/>), so what shows is what a click does, and a stroke is one undo step.
    /// </summary>
    public sealed class MapEditorWallPanelPainter
    {
        private const float HoldSeconds = 1.5f;
        private const string TooBigMessage = "That's more than 4096 tiles — drag a smaller area";

        /// <summary>Sides clockwise from north, as tile offsets (x east, y north), as <see cref="IWallPanelSides"/> numbers them.</summary>
        private static readonly Vector2Int[] SideOffsets = { new(0, 1), new(1, 0), new(0, -1), new(-1, 0) };

        private readonly MapEditorSubSystem _editor;
        private readonly List<Direction> _closest = new(4);
        private readonly Dictionary<IWallPanelSides, int> _stroke = new();
        private readonly Dictionary<IWallPanelSides, uint> _shown = new();
        private readonly Dictionary<IWallPanelSides, uint> _wanted = new();
        private readonly Dictionary<IWallPanelSides, (uint Sides, float Until)> _held = new();
        private readonly List<IWallPanelSides> _drop = new();
        private bool _dragging;
        private bool _tooBig;
        private bool _rightPressCancelled;
        private Vector2Int _startCell;
        private int _startSide;

        public MapEditorWallPanelPainter(MapEditorSubSystem editor) => _editor = editor;

        /// <summary>The stroke under way, or the next one, strips panels.</summary>
        public bool IsErasing { get; private set; }

        public void Update(WallPanelKind kind)
        {
            ExpireHeld();
            Mouse mouse = Mouse.current;
            Keyboard keyboard = Keyboard.current;
            if (mouse == null)
                return;

            MapEditorTool tool = _editor.CurrentTool;
            bool typing = InputInterface.IsCapturingText;
            bool ctrl = keyboard != null && !typing
                        && (keyboard.ctrlKey.isPressed || keyboard.leftCommandKey.isPressed || keyboard.rightCommandKey.isPressed);
            bool shift = keyboard != null && !typing && keyboard.shiftKey.isPressed;
            bool overUi = _editor.MouseOverUI;

            // A right press that cancels a stroke must not strip a face when it is let go.
            bool rightClicked = _editor.RightClicked && !_rightPressCancelled;
            if (mouse.rightButton.wasReleasedThisFrame)
                _rightPressCancelled = false;

            if (_dragging && (mouse.rightButton.wasPressedThisFrame || (keyboard != null && !typing && keyboard.escapeKey.wasPressedThisFrame)))
            {
                _rightPressCancelled = mouse.rightButton.wasPressedThisFrame;
                Cancel();
                return;
            }

            if (tool is MapEditorTool.Dropper or MapEditorTool.Select)
            {
                EndStroke();
                ShowPreview(WallPanelKind.None);
                if (mouse.leftButton.wasPressedThisFrame && !overUi && TryAim(out IWallPanelSides picked, out int pickedSide))
                    _editor.PickPaint(MapEditorPaintTabs.WallPanelEntry(picked.Get(pickedSide)), MapEditorPaintTabs.NoWallPanel);
                return;
            }

            if (tool is not (MapEditorTool.Edit or MapEditorTool.Delete))
            {
                Cancel();
                return;
            }

            // A stroke keeps the mode it started in, as building does.
            if (!_dragging)
                IsErasing = tool == MapEditorTool.Delete || ctrl;

            WallPanelKind target = IsErasing ? WallPanelKind.None : kind;
            if (!IsErasing && kind == WallPanelKind.None)
            {
                Cancel();
                return;
            }

            IWallPanelSides wall = null;
            int side = -1;
            bool aimed = !overUi && TryAim(out wall, out side);

            // A right click that didn't pan strips the face under the cursor, as it deletes on other tabs.
            if (!_dragging && rightClicked)
            {
                if (aimed)
                    Submit(new Dictionary<IWallPanelSides, int> { [wall] = 1 << side }, WallPanelKind.None);
                ShowPreview(target);
                return;
            }

            if (mouse.leftButton.wasPressedThisFrame && aimed)
            {
                _dragging = true;
                _startCell = CellOf(wall.transform.position);
                _startSide = side;
            }

            _stroke.Clear();
            if (_dragging)
            {
                Vector2Int end = aimed ? CellOf(wall.transform.position) : CellOf(TileHelper.GetPointedPosition(false, _editor.PickCamera));
                if (shift)
                    BuildRectangle(_startCell, end);
                else
                    BuildLine(_startCell, _startSide, end);

                if (!mouse.leftButton.isPressed)
                {
                    _dragging = false;
                    if (_tooBig && !overUi)
                        _editor.ShowLocalToast(TooBigMessage);
                    else if (!overUi)
                        Submit(_stroke, target);
                    _stroke.Clear();
                }
            }
            else if (aimed)
            {
                _stroke[wall] = 1 << side;
            }

            ShowPreview(target);
        }

        /// <summary>Drop the stroke and every preview (tool or tab changed, editor closed, right click, Esc).</summary>
        public void Cancel()
        {
            EndStroke();
            _held.Clear();
            ShowPreview(WallPanelKind.None);
        }

        private void EndStroke()
        {
            _dragging = false;
            _tooBig = false;
            _stroke.Clear();
        }

        /// <summary>
        /// The face under the cursor: the side of the wall the ray hits (its top, or an end against another wall, falls
        /// back to the open side nearest the hit), else the open side of the wall cell under the cursor nearest it, else the
        /// nearest wall beside the floor cell under the cursor, facing back into that cell.
        /// </summary>
        private bool TryAim(out IWallPanelSides wall, out int side)
        {
            wall = null;
            side = -1;
            Camera camera = _editor.PickCamera;
            if (camera == null || Mouse.current == null)
                return false;

            Ray ray = camera.ScreenPointToRay(Mouse.current.position.ReadValue());
            if (Physics.Raycast(ray, out RaycastHit hit, 500f, StationBounds.WithoutCeiling(Physics.DefaultRaycastLayers),
                    QueryTriggerInteraction.Ignore))
            {
                IWallPanelSides hitWall = hit.collider.GetComponentInParent<IWallPanelSides>();
                if (hitWall != null)
                {
                    Vector3 centre = hitWall.transform.position;
                    Vector3 towards = Mathf.Abs(hit.normal.y) < 0.7f ? hit.normal : hit.point - centre;
                    side = hitWall.SideToward(centre + towards);
                    wall = hitWall;
                    return side >= 0;
                }
            }

            Vector3 ground = TileHelper.GetPointedPosition(false, camera);
            Vector3 cell = TileHelper.GetClosestPosition(ground);
            IWallPanelSides here = WallPanelSides.At(TileCoord.At(cell, TileMapRegistry.StationId));
            if (here != null)
            {
                side = here.SideToward(ground);
                wall = here;
                return side >= 0;
            }

            MapEditorPlacementRules.CardinalsByCloseness(ground - cell, _closest);
            foreach (Direction toward in _closest)
            {
                IWallPanelSides beside = WallPanelSides.At(TileCoord.At(MapEditorPlacementRules.Step(cell, toward), TileMapRegistry.StationId));
                int facing = (int)TileHelper.GetOpposite(toward) / 2;
                if (beside != null && beside.IsOpen(facing))
                {
                    wall = beside;
                    side = facing;
                    return true;
                }
            }

            return false;
        }

        /// <summary>Along the wall from the first face: the same side of every wall in the row (or column) up to the cursor.</summary>
        private void BuildLine(Vector2Int start, int side, Vector2Int end)
        {
            bool alongX = side is 0 or 2;
            int from = alongX ? start.x : start.y;
            int to = alongX ? end.x : end.y;
            _tooBig = Mathf.Abs(to - from) + 1 > MapEditorPlacementRules.MaxDragCells;
            if (_tooBig)
                return;

            int step = to >= from ? 1 : -1;
            for (int i = from; i != to + step; i += step)
            {
                Vector2Int cell = alongX ? new Vector2Int(i, start.y) : new Vector2Int(start.x, i);
                IWallPanelSides wall = WallPanelSides.At(TileCoord.At(new Vector3(cell.x, 0f, cell.y), TileMapRegistry.StationId));
                if (wall != null && wall.IsOpen(side))
                    _stroke[wall] = 1 << side;
            }
        }

        /// <summary>Over a room: every open face of the walls in the rectangle that looks into the rectangle.</summary>
        private void BuildRectangle(Vector2Int a, Vector2Int b)
        {
            Vector2Int min = Vector2Int.Min(a, b), max = Vector2Int.Max(a, b);
            _tooBig = (max.x - min.x + 1) * (max.y - min.y + 1) > MapEditorPlacementRules.MaxDragCells;
            if (_tooBig)
                return;

            for (int x = min.x; x <= max.x; x++)
            {
                for (int y = min.y; y <= max.y; y++)
                {
                    IWallPanelSides wall = WallPanelSides.At(TileCoord.At(new Vector3(x, 0f, y), TileMapRegistry.StationId));
                    if (wall == null)
                        continue;

                    int mask = 0;
                    for (int side = 0; side < 4; side++)
                    {
                        Vector2Int into = new Vector2Int(x, y) + SideOffsets[side];
                        if (wall.IsOpen(side) && into.x >= min.x && into.x <= max.x && into.y >= min.y && into.y <= max.y)
                            mask |= 1 << side;
                    }

                    if (mask != 0)
                        _stroke[wall] = mask;
                }
            }
        }

        private void Submit(Dictionary<IWallPanelSides, int> stroke, WallPanelKind kind)
        {
            List<MapEditorCommandDto> commands = new(stroke.Count);
            foreach (KeyValuePair<IWallPanelSides, int> face in stroke)
            {
                IWallPanelSides wall = face.Key;
                if (WallPanelSides.IsGone(wall))
                    continue;

                // The server widens the faces the same way (MapEditorCommandFactory); widening here keeps the held
                // stroke what the server will draw.
                int faces = WallPanelSides.Widen(wall, face.Value);
                uint next = WallPanelSides.With(wall.Sides, faces, kind);
                if (next == wall.Sides)
                    continue;

                Vector2Int cell = CellOf(wall.transform.position);
                commands.Add(new MapEditorCommandDto
                {
                    Kind = MapEditorCommandKind.SetWallPanels,
                    Position = new Vector3(cell.x, 0f, cell.y),
                    PanelSides = (byte)faces,
                    PanelKind = (byte)kind,
                });

                // Keep the stroke drawn until the server's panels arrive, so it doesn't flicker back.
                _held[wall] = (next, Time.unscaledTime + HoldSeconds);
            }

            if (commands.Count > 0)
                _editor.SubmitCommands(commands.ToArray());
        }

        /// <summary>Draws the stroke (or the face under the cursor) and any held stroke on the walls; clears the rest.</summary>
        private void ShowPreview(WallPanelKind kind)
        {
            _wanted.Clear();
            foreach (KeyValuePair<IWallPanelSides, (uint Sides, float Until)> held in _held)
                _wanted[held.Key] = held.Value.Sides;

            foreach (KeyValuePair<IWallPanelSides, int> face in _stroke)
            {
                uint from = _wanted.TryGetValue(face.Key, out uint heldSides) ? heldSides : face.Key.Sides;
                _wanted[face.Key] = WallPanelSides.With(from, WallPanelSides.Widen(face.Key, face.Value), kind);
            }

            foreach (KeyValuePair<IWallPanelSides, uint> shown in _shown)
            {
                if (!WallPanelSides.IsGone(shown.Key) && !_wanted.ContainsKey(shown.Key))
                    shown.Key.ClearPreview();
            }

            _shown.Clear();
            foreach (KeyValuePair<IWallPanelSides, uint> wanted in _wanted)
            {
                if (WallPanelSides.IsGone(wanted.Key))
                    continue;

                wanted.Key.SetPreview(wanted.Value);
                _shown[wanted.Key] = wanted.Value;
            }
        }

        /// <summary>A held stroke lets go once its wall shows the server's panels, or after a moment if they never come.</summary>
        private void ExpireHeld()
        {
            if (_held.Count == 0)
                return;

            _drop.Clear();
            foreach (KeyValuePair<IWallPanelSides, (uint Sides, float Until)> held in _held)
            {
                if (WallPanelSides.IsGone(held.Key) || held.Key.Sides == held.Value.Sides || Time.unscaledTime > held.Value.Until)
                    _drop.Add(held.Key);
            }

            foreach (IWallPanelSides wall in _drop)
                _held.Remove(wall);
        }

        private static Vector2Int CellOf(Vector3 position) => new(Mathf.RoundToInt(position.x), Mathf.RoundToInt(position.z));
    }
}
