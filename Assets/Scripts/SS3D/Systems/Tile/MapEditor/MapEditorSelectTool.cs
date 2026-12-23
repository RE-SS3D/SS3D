using FishNet.Object;
using SS3D.Core;
using SS3D.Systems.Inputs;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Tile.MapEditor.ObjectSettings;
using SS3D.Systems.Tile.MapEditor.Commands;
using SS3D.Systems.Tile.MapEditor.TileGroups;
using SS3D.Systems.Tile.MapEditor.UI;
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace SS3D.Systems.Tile.MapEditor
{
    /// <summary>
    /// The select tool: pick cells on the grid, then drag them somewhere else. Drag on empty ground for a box (Shift
    /// adds to what is selected), drag the selection itself to move it, right-click to let go. A move takes everything
    /// standing on the cells (every layer, items, decals and paint) and deletes what was already on the destination
    /// (<see cref="MoveCellsCommand"/>); R turns it on the way. A saved tile group picked in the panel takes the cursor until
    /// it is put away: a click places it (<see cref="PlaceTileGroupCommand"/>), R turns it. A plain click still
    /// inspects what is under the cursor, as the tool always did, and opens its Settings panel when it has setup to change (<see cref="MapEditorObjectSettingsPanel"/>). The object
    /// a click picked is marked with corner brackets (<see cref="MapEditorSelectionBrackets"/>) instead of the cell's fill.
    /// </summary>
    public sealed class MapEditorSelectTool : IDisposable
    {
        private enum Gesture
        {
            None,
            Marquee,
            Move,
        }

        private readonly MapEditorSubSystem _editor;
        private readonly MapEditorViewModel _viewModel;
        private readonly Action _inspectClick;
        private readonly HashSet<Vector2Int> _cells = new();
        private readonly HashSet<Vector2Int> _preview = new();
        private MapEditorSelectionOverlay _overlay;
        private MapEditorObjectSettingsPanel _settings;
        private MapEditorSelectionBrackets _brackets;
        private Gesture _gesture;
        private Vector2Int _anchor;
        private Vector2Int _hover;
        private int _quarters;
        private (Vector2Int Cell, int Quarters)? _groupShownAt;
        private bool _additive;
        private bool _dragged;

        /// <param name="inspectClick">What a plain click does besides selecting its cell: the editor's inspect (systems trace, markers).</param>
        public MapEditorSelectTool(MapEditorSubSystem editor, MapEditorViewModel viewModel, Action inspectClick)
        {
            _editor = editor;
            _viewModel = viewModel;
            _inspectClick = inspectClick;
            Groups.Changed += HandleGroupsChanged;
        }

        private MapEditorTileGroups Groups => _viewModel.TileGroups;

        /// <summary>How many cells are selected.</summary>
        public int SelectedCellCount => _cells.Count;

        /// <summary>The pointer is on the Settings panel's contents, where 1–9 add items instead of switching tools.</summary>
        public bool TakesNumberKeys => _settings != null && _settings.IsShown && _settings.Contents.TakesNumberKeys;

        /// <summary>The Settings panel, made on the first click; null until then.</summary>
        public MapEditorObjectSettingsPanel Settings => _settings;

        /// <summary>Runs every frame while the select tool is on.</summary>
        public void Update()
        {
            _settings?.Update(Time.unscaledDeltaTime);
            _brackets?.Update(_editor.PickCamera);
            Mouse mouse = Mouse.current;
            if (mouse == null)
                return;

            Vector3 point = TileHelper.GetPointedPosition(true, _editor.PickCamera);
            Vector2Int cell = new(Mathf.RoundToInt(point.x), Mathf.RoundToInt(point.z));

            if (Groups.Held is { } held)
            {
                UpdateHeld(held, cell, mouse);
                return;
            }

            if (_gesture == Gesture.None)
            {
                if (_cells.Count > 0 && DeletePressed())
                {
                    DeleteSelection();
                    return;
                }

                if (_editor.MouseOverUI)
                    return;

                if (mouse.leftButton.wasPressedThisFrame)
                    Begin(cell);
                else if (_editor.RightClicked && _cells.Count > 0)
                    Clear();

                return;
            }

            bool escape = Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame
                                                   && !InputInterface.IsCapturingText;
            if (mouse.rightButton.wasPressedThisFrame || escape)
            {
                // The press cancels the drag; its release must not also let go of the selection.
                if (mouse.rightButton.wasPressedThisFrame)
                    _editor.ConsumeRightPress();
                Cancel();
                return;
            }

            int turn = _gesture == Gesture.Move ? TurnPressed() : 0;
            if (cell != _hover || turn != 0)
            {
                _hover = cell;
                _quarters = (_quarters + turn) & 3;
                if (cell != _anchor)
                    _dragged = true;

                RefreshPreview();
            }

            if (mouse.leftButton.wasReleasedThisFrame || !mouse.leftButton.isPressed)
                End();
        }

        /// <summary>Drops the drag in progress, keeping the selection.</summary>
        public void Cancel()
        {
            HideGroup();
            if (_gesture == Gesture.None)
                return;

            _gesture = Gesture.None;
            _overlay?.ClearPreview();
            RefreshHint();
        }

        /// <summary>Lets go of the selection and the drag in progress.</summary>
        public void Clear()
        {
            Groups.Drop();
            _gesture = Gesture.None;
            _cells.Clear();
            _preview.Clear();
            _overlay?.ClearPreview();
            _overlay?.ClearSelection();
            _settings?.Hide();
            _brackets?.Hide();
            RefreshHint();
        }

        public void Dispose()
        {
            Groups.Changed -= HandleGroupsChanged;
            Groups.Dispose();
            _overlay?.Dispose();
            _overlay = null;
            _settings?.Dispose();
            _settings = null;
            _brackets?.Dispose();
            _brackets = null;
        }

        /// <summary>Opens the Settings panel on the object a click picked, the way the inspect picks it; closes it on empty ground.</summary>
        private void ShowSettingsUnderCursor()
        {
            TileMap map = SubSystems.TryGet(out TileSubSystem tiles) ? tiles.CurrentMap : null;
            NetworkObject picked = null;
            if (map != null && MapEditorCursorPick.TryPick(_editor.PickCamera, map, _viewModel,
                    out PlacedTileObject placed, out PlacedItemObject item))
            {
                picked = placed != null ? placed.GetComponent<NetworkObject>() : item.GetComponent<NetworkObject>();
            }

            if (picked == null || !picked.IsSpawned)
            {
                _settings?.Hide();
                _brackets?.Hide();
                return;
            }

            // The editor rebuilds its view each time it opens; a panel left on an old one is made again.
            if (_settings != null && !_settings.IsAttached)
            {
                _settings.Dispose();
                _settings = null;
            }

            if (_brackets != null && !_brackets.IsAttached)
            {
                _brackets.Dispose();
                _brackets = null;
            }

            if (_settings == null || _brackets == null)
            {
                // Under the view's own root, which carries the editor's stylesheet and hides with its UI.
                VisualElement root = _editor.TryGetComponent(out UIDocument document) ? document.rootVisualElement : null;
                VisualElement layer = root?.Q<VisualElement>("hud-layer");
                if (layer == null)
                    return;

                _brackets ??= new MapEditorSelectionBrackets(layer);
                _settings ??= new MapEditorObjectSettingsPanel(layer, _viewModel.Catalog, _editor.ShowLocalToast);
            }

            _brackets.Show(picked.gameObject);
            _settings.Show(picked.ObjectId);
        }

        /// <summary>Server: a move names its cells itself, so each one and its landing spot must be inside the station.</summary>
        public static bool IsValidMoveCells(MapEditorCommandDto dto)
        {
            if (dto.Cells == null || dto.Cells.Length == 0 || dto.Cells.Length > MapEditorPlacementRules.MaxDragCells)
                return false;

            GridTurn turn = new(CellContents.CellOf(dto.PreviousPosition), CellContents.CellOf(dto.Position), GridTurn.QuartersOf(dto.Direction));
            foreach (Vector3 cell in dto.Cells)
            {
                if (!RpcInput.IsInStation(cell) || !RpcInput.IsInStation(CellContents.WorldOf(turn.Cell(CellContents.CellOf(cell)))))
                    return false;
            }

            return true;
        }

        /// <summary>A saved group on the cursor: it follows, R turns it, a click places it and it stays held for the next.</summary>
        private void UpdateHeld(TileGroupSummary held, Vector2Int cell, Mouse mouse)
        {
            bool escape = Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame && !InputInterface.IsCapturingText;
            if (escape || (_editor.RightClicked && !_editor.MouseOverUI))
            {
                Groups.Drop();
                return;
            }

            Groups.Turn(TurnPressed());
            if (_editor.MouseOverUI)
            {
                HideGroup();
                return;
            }

            if (_groupShownAt != (cell, Groups.Quarters))
                ShowGroup(held, cell);

            if (!mouse.leftButton.wasPressedThisFrame)
                return;

            Vector3 at = CellContents.WorldOf(cell);
            _editor.SubmitCommands(new[]
            {
                new MapEditorCommandDto
                {
                    Kind = MapEditorCommandKind.PlaceTileGroup,
                    AssetName = held.Name,
                    Position = at,
                    PreviousPosition = at,
                    Direction = GridTurn.DirectionOf(Groups.Quarters),
                    KeepUnderEmpty = !Groups.ClearUnderEmpty,
                },
            });
        }

        private void ShowGroup(TileGroupSummary group, Vector2Int cell)
        {
            GridTurn turn = TileGroup.TurnAt(group.Size, cell, Groups.Quarters);
            Dictionary<Vector2Int, TileGroupCellKind> landing = new();
            for (int y = 0; y < group.Size.y; y++)
            {
                for (int x = 0; x < group.Size.x; x++)
                {
                    TileGroupCellKind kind = group.KindAt(x, y);
                    if (kind != TileGroupCellKind.Outside && (kind != TileGroupCellKind.Empty || Groups.ClearUnderEmpty))
                        landing[turn.Cell(new Vector2Int(x, y))] = kind;
                }
            }

            _overlay ??= new MapEditorSelectionOverlay();
            _overlay.ShowGroup(landing);
            _groupShownAt = (cell, Groups.Quarters);
        }

        private void HideGroup()
        {
            if (_groupShownAt == null)
                return;

            _groupShownAt = null;
            _overlay?.ClearPreview();
        }

        /// <summary>Another group, none, or another choice for its empty cells: drawn again on the next frame.</summary>
        private void HandleGroupsChanged()
        {
            if (Groups.Held != null)
                _gesture = Gesture.None;

            HideGroup();
            _editor.RestoreDefaultPlacementHint();
        }

        /// <summary>1 for R, a clockwise quarter turn; -1 with Shift; else 0.</summary>
        private static int TurnPressed()
        {
            if (InputInterface.IsCapturingText || !SubSystems.TryGet(out InputSubSystem input)
                || !input.Inputs.TileCreator.Rotate.WasPerformedThisFrame())
                return 0;

            return Keyboard.current != null && Keyboard.current.shiftKey.isPressed ? -1 : 1;
        }

        private void Begin(Vector2Int cell)
        {
            Keyboard keyboard = Keyboard.current;
            _additive = keyboard != null && keyboard.shiftKey.isPressed;
            _anchor = _hover = cell;
            _dragged = false;
            _quarters = 0;
            _gesture = !_additive && _cells.Contains(cell) ? Gesture.Move : Gesture.Marquee;
            RefreshPreview();
        }

        /// <summary>What the drag in progress shows: the box being swept, or the selection where it would land.</summary>
        private void RefreshPreview()
        {
            _overlay ??= new MapEditorSelectionOverlay();
            _preview.Clear();

            if (_gesture == Gesture.Marquee)
            {
                if (!_dragged)
                {
                    _overlay.ClearPreview();
                    return;
                }

                bool tooBig = MapEditorPlacementRules.RectangleCellCount(_anchor, _hover) > MapEditorPlacementRules.MaxDragCells;
                if (!tooBig)
                    AddRectangle(_preview, _anchor, _hover);

                _overlay.ShowPreview(_preview, tooBig
                    ? MapEditorSelectionOverlay.PreviewStyle.Refused
                    : MapEditorSelectionOverlay.PreviewStyle.Marquee);
                _editor.SetPlacementHint(tooBig
                    ? "That box is too big to select (64 × 64 at most)"
                    : "Select: " + MapEditorPlacementRules.RectangleReadout(_anchor, _hover));
                return;
            }

            GridTurn turn = DragTurn;
            if (turn.IsIdentity)
            {
                _overlay.ClearPreview();
                RefreshHint();
                return;
            }

            foreach (Vector2Int cell in _cells)
                _preview.Add(turn.Cell(cell));

            _overlay.ShowPreview(_preview, MapEditorSelectionOverlay.PreviewStyle.Move);
            Vector2Int step = _hover - _anchor;
            string turned = _quarters == 0 ? string.Empty : $", turned {_quarters * 90}°";
            _editor.SetPlacementHint(
                $"Move {CellsText(_cells.Count)} by {step.x}, {step.y}{turned} — let go to drop over what's there — R turns — right-click cancels");
        }

        /// <summary>The drag in progress: the grabbed cell goes to the cursor and the rest turns around it.</summary>
        private GridTurn DragTurn => new(_anchor, _hover, _quarters);

        private void End()
        {
            Gesture gesture = _gesture;
            _gesture = Gesture.None;
            _overlay?.ClearPreview();

            if (gesture == Gesture.Move)
            {
                if (DragTurn.IsIdentity)
                {
                    // A click on the selection inspects what is there and keeps the selection.
                    _inspectClick?.Invoke();
                    ShowSettingsUnderCursor();
                    RefreshHint();
                    return;
                }

                SubmitMove(DragTurn);
                ShowSelection();
                RefreshHint();
                return;
            }

            if (!_dragged)
            {
                // A click: that one cell, or with Shift added to or taken off what is selected.
                if (_additive && _cells.Contains(_anchor))
                {
                    _cells.Remove(_anchor);
                }
                else
                {
                    if (!_additive)
                        _cells.Clear();

                    _cells.Add(_anchor);
                }

                _inspectClick?.Invoke();
                ShowSettingsUnderCursor();
            }
            else
            {
                if (MapEditorPlacementRules.RectangleCellCount(_anchor, _hover) > MapEditorPlacementRules.MaxDragCells)
                {
                    _editor.ShowLocalToast("That box is too big to select (64 × 64 at most)");
                    RefreshHint();
                    return;
                }

                if (!_additive)
                    _cells.Clear();

                AddRectangle(_cells, _anchor, _hover);
            }

            ShowSelection();
            RefreshHint();
        }

        private static bool DeletePressed()
        {
            Keyboard keyboard = Keyboard.current;
            return keyboard != null && !InputInterface.IsCapturingText
                && (keyboard.deleteKey.wasPressedThisFrame || keyboard.backspaceKey.wasPressedThisFrame);
        }

        /// <summary>Delete / Backspace: empties the selected cells down to space, in one undo step, and keeps them selected.</summary>
        private void DeleteSelection()
        {
            if (_cells.Count > MapEditorPlacementRules.MaxDragCells)
                return;

            Vector3[] cells = new Vector3[_cells.Count];
            int index = 0;
            foreach (Vector2Int cell in _cells)
                cells[index++] = new Vector3(cell.x, 0f, cell.y);

            _editor.SubmitCommands(new[] { new ClearCellsCommand(cells).ToDto() });
        }

        /// <summary>Sends the selection on its way; it follows what it moved.</summary>
        private void SubmitMove(GridTurn turn)
        {
            if (_cells.Count == 0 || _cells.Count > MapEditorPlacementRules.MaxDragCells)
                return;

            Vector3[] cells = new Vector3[_cells.Count];
            int index = 0;
            foreach (Vector2Int cell in _cells)
                cells[index++] = new Vector3(cell.x, 0f, cell.y);

            _editor.SubmitCommands(new[]
            {
                new MapEditorCommandDto
                {
                    Kind = MapEditorCommandKind.MoveCells,
                    Cells = cells,
                    PreviousPosition = CellContents.WorldOf(turn.From),
                    Position = CellContents.WorldOf(turn.To),
                    Direction = GridTurn.DirectionOf(turn.Quarters),
                    KeepUnderEmpty = !Groups.ClearUnderEmpty,
                },
            });

            _preview.Clear();
            foreach (Vector2Int cell in _cells)
                _preview.Add(turn.Cell(cell));

            _cells.Clear();
            foreach (Vector2Int cell in _preview)
                _cells.Add(cell);

            _preview.Clear();
        }

        private void ShowSelection()
        {
            _overlay ??= new MapEditorSelectionOverlay();
            // A box or several cells lose the object's mark; one picked object is marked by its brackets, not the cell.
            if (_cells.Count != 1)
                _brackets?.Hide();

            if (_cells.Count == 0 || (_brackets?.Target != null && _cells.Count == 1))
                _overlay.ClearSelection();
            else
                _overlay.ShowSelection(_cells);
        }

        private void RefreshHint()
        {
            _viewModel.SelectedTileCount = _cells.Count;
            Groups.SetSelection(_cells);
            _editor.RestoreDefaultPlacementHint();
        }

        private static void AddRectangle(HashSet<Vector2Int> into, Vector2Int corner, Vector2Int oppositeCorner)
        {
            int x1 = Mathf.Min(corner.x, oppositeCorner.x);
            int x2 = Mathf.Max(corner.x, oppositeCorner.x);
            int y1 = Mathf.Min(corner.y, oppositeCorner.y);
            int y2 = Mathf.Max(corner.y, oppositeCorner.y);
            for (int y = y1; y <= y2; y++)
            {
                for (int x = x1; x <= x2; x++)
                    into.Add(new Vector2Int(x, y));
            }
        }

        private static string CellsText(int count) => count == 1 ? "1 tile" : $"{count} tiles";
    }
}
