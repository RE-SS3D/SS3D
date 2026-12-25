using SS3D.Core;
using SS3D.Systems.Inputs;
using SS3D.Systems.Tile.MapEditor.Commands;
using SS3D.Systems.Tile.MapEditor.TileGroups;
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace SS3D.Systems.Tile.MapEditor
{
    /// <summary>
    /// The Templates tool on the map: a template picked in the dock follows the cursor, R turns it and a click places it
    /// (<see cref="PlaceTileGroupCommand"/>), and it stays held for the next. With none held, a dragged box opens the save
    /// form on it, and while a shuttle's form is open its doors are marked on the map, to pick the one it docks by.
    /// </summary>
    public sealed class MapEditorTemplateTool : IDisposable
    {
        private readonly MapEditorSubSystem _editor;
        private readonly MapEditorTileGroups _templates;
        private readonly HashSet<Vector2Int> _box = new();
        private MapEditorSelectionOverlay _overlay;
        private (Vector2Int Cell, int Quarters)? _heldShownAt;
        private bool _dragging;
        private Vector2Int _anchor;
        private Vector2Int _hover;

        public MapEditorTemplateTool(MapEditorSubSystem editor, MapEditorTileGroups templates)
        {
            _editor = editor;
            _templates = templates;
            _templates.Changed += HandleChanged;
            _templates.Dropped += Cancel;
            HandleChanged();
        }

        /// <summary>Runs every frame while the tool is on.</summary>
        public void Update()
        {
            Mouse mouse = Mouse.current;
            if (mouse == null)
                return;

            Vector3 point = TileHelper.GetPointedPosition(true, _editor.PickCamera);
            Vector2Int cell = CellContents.CellOf(point);
            bool escape = Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame && !InputInterface.IsCapturingText;
            if (_dragging)
            {
                UpdateDrag(cell, mouse, escape);
                return;
            }

            if (escape || (_editor.RightClicked && !_editor.MouseOverUI))
            {
                _templates.Drop();
                return;
            }

            if (_templates.Held is { } held)
            {
                UpdateHeld(held, cell, mouse);
                return;
            }

            if (_editor.MouseOverUI || !mouse.leftButton.wasPressedThisFrame || _templates.PickDoor(cell))
                return;

            _dragging = true;
            _anchor = _hover = cell;
            ShowBox();
        }

        /// <summary>Drops the box being dragged; the camera took the mouse.</summary>
        public void Cancel()
        {
            HideHeld();
            if (!_dragging)
                return;

            _dragging = false;
            _overlay?.ClearPreview();
            _editor.RestoreDefaultPlacementHint();
        }

        public void Dispose()
        {
            _templates.Changed -= HandleChanged;
            _templates.Dropped -= Cancel;
            _overlay?.Dispose();
            _overlay = null;
        }

        private void HandleChanged()
        {
            _heldShownAt = null;
            _overlay ??= new MapEditorSelectionOverlay();

            // The server's list and previews arrive whenever they do: a box being dragged goes on unless a template is held now.
            _dragging &= _templates.Held == null;
            if (!_dragging)
            {
                _overlay.ClearPreview();
                _editor.RestoreDefaultPlacementHint();
            }

            ShowDraft();
        }

        /// <summary>The box the form is open on, and the doors to choose from.</summary>
        private void ShowDraft()
        {
            if (_templates.Draft is not { } draft)
            {
                _overlay.ClearSelection();
                _overlay.ClearMarks();
                return;
            }

            _overlay.ShowSelection(draft.Cells);
            _overlay.ShowMarks(draft.Doors, draft.Dock);
        }

        private void UpdateDrag(Vector2Int cell, Mouse mouse, bool escape)
        {
            if (escape || mouse.rightButton.wasPressedThisFrame)
            {
                // The press cancels the drag; its release must not also close the form.
                if (mouse.rightButton.wasPressedThisFrame)
                    _editor.ConsumeRightPress();
                Cancel();
                return;
            }

            if (cell != _hover)
            {
                _hover = cell;
                ShowBox();
            }

            if (!mouse.leftButton.wasReleasedThisFrame && mouse.leftButton.isPressed)
                return;

            Cancel();
            if (TooBig)
                _editor.ShowLocalToast("That box is too big to save (64 × 64 at most)");
            else if (_anchor != _hover)
                _templates.DraftFrom(_box);
        }

        private bool TooBig => MapEditorPlacementRules.RectangleCellCount(_anchor, _hover) > MapEditorPlacementRules.MaxDragCells;

        private void ShowBox()
        {
            _overlay ??= new MapEditorSelectionOverlay();
            _box.Clear();
            if (!TooBig)
                MapEditorPlacementRules.AddRectangle(_box, _anchor, _hover);

            _overlay.ShowPreview(_box, TooBig ? MapEditorSelectionOverlay.PreviewStyle.Refused : MapEditorSelectionOverlay.PreviewStyle.Marquee);
            _editor.SetPlacementHint(TooBig
                ? "That box is too big to save (64 × 64 at most)"
                : MapEditorPlacementRules.RectangleReadout(_anchor, _hover));
        }

        private void UpdateHeld(TileGroupSummary held, Vector2Int cell, Mouse mouse)
        {
            _templates.Turn(MapEditorTurnKey.Pressed());
            if (_editor.MouseOverUI)
            {
                HideHeld();
                return;
            }

            if (_heldShownAt != (cell, _templates.Quarters))
                ShowHeld(held, cell);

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
                    Direction = GridTurn.DirectionOf(_templates.Quarters),
                    KeepUnderEmpty = !_templates.ClearUnderEmpty,
                },
            });
        }

        private void ShowHeld(TileGroupSummary held, Vector2Int cell)
        {
            GridTurn turn = TileGroup.TurnAt(held.Size, cell, _templates.Quarters);
            Dictionary<Vector2Int, TileGroupCellKind> landing = new();
            for (int y = 0; y < held.Size.y; y++)
            {
                for (int x = 0; x < held.Size.x; x++)
                {
                    TileGroupCellKind kind = held.KindAt(x, y);
                    if (kind != TileGroupCellKind.Outside && (kind != TileGroupCellKind.Empty || _templates.ClearUnderEmpty))
                        landing[turn.Cell(new Vector2Int(x, y))] = kind;
                }
            }

            _overlay ??= new MapEditorSelectionOverlay();
            _overlay.ShowGroup(landing);
            _heldShownAt = (cell, _templates.Quarters);
        }

        private void HideHeld()
        {
            if (_heldShownAt == null)
                return;

            _heldShownAt = null;
            _overlay?.ClearPreview();
        }
    }
}
