using UnityEngine.InputSystem;

namespace SS3D.Systems.Entities.Humanoid.Procedural.Viewer
{
    /// <summary>
    /// The Actions mode's keys: Space plays or holds, Left and Right step a take frame, Home goes to the start, Up and Down pick
    /// the action, Enter plays it again, H hides the panels, G the debug lines. None while a text field is typed in (but Ctrl+Z
    /// in a number box), and only Esc while something is dragged: it lets go and puts back what the drag moved.
    /// </summary>
    internal static class ViewerActionKeys
    {
        internal static void Handle(Keyboard keyboard, ViewerActionStage stage)
        {
            ViewerWorkbench bench = stage.Bench;
            bool ctrl = ViewerSharedKeys.Ctrl(keyboard);
            bool undoKey = ViewerSharedKeys.IsUndoOrRedo(keyboard);
            if (bench.IsTyping && !(undoKey && bench.IsTypingNumber))
            {
                return;
            }

            if (stage.Editor.Busy)
            {
                if (keyboard.escapeKey.wasPressedThisFrame)
                {
                    stage.Editor.CancelDrag();
                }

                return;
            }

            if (undoKey)
            {
                // The clip's edits have their own steps: an undo here never reaches a hold. A number box hands the keyboard back first.
                bench.Unfocus();
                if (ViewerSharedKeys.IsRedo(keyboard))
                {
                    stage.Editor.Edits.Redo();
                }
                else
                {
                    stage.Editor.Edits.Undo();
                }

                return;
            }

            // Ctrl+C and Ctrl+V a key; with Shift, the whole clip (onto another action).
            bool shiftHeld = ViewerSharedKeys.Shift(keyboard);
            if (ctrl && keyboard.cKey.wasPressedThisFrame)
            {
                if (shiftHeld)
                {
                    stage.Editor.CopyClip();
                }
                else
                {
                    stage.Editor.Tools.Copy();
                }

                return;
            }

            if (ctrl && keyboard.vKey.wasPressedThisFrame)
            {
                if (shiftHeld)
                {
                    stage.Editor.PasteClip();
                }
                else
                {
                    stage.Editor.Tools.Paste();
                }

                return;
            }

            if (ctrl && keyboard.sKey.wasPressedThisFrame)
            {
                stage.Editor.Edits.Save();
                return;
            }

            if (!ctrl)
            {
                HandleClipToolKeys(keyboard, bench, stage.Editor);
            }

            // Esc lets go of a drag (putting back what it moved), else drops the picked keys.
            if (keyboard.escapeKey.wasPressedThisFrame && !stage.Editor.CancelDrag())
            {
                stage.Editor.Selection.Clear();
            }

            if (keyboard.insertKey.wasPressedThisFrame || keyboard.kKey.wasPressedThisFrame)
            {
                stage.Editor.AddKey();
            }

            if (keyboard.deleteKey.wasPressedThisFrame)
            {
                stage.Editor.DeleteKey();
            }

            if (keyboard.mKey.wasPressedThisFrame)
            {
                stage.Editor.Selection.Merge();
            }

            if (keyboard.spaceKey.wasPressedThisFrame)
            {
                stage.TogglePlay();
            }

            if (keyboard.enterKey.wasPressedThisFrame)
            {
                stage.Play();
            }

            if (keyboard.leftArrowKey.wasPressedThisFrame)
            {
                stage.StepFrame(-1);
            }

            if (keyboard.rightArrowKey.wasPressedThisFrame)
            {
                stage.StepFrame(1);
            }

            if (keyboard.homeKey.wasPressedThisFrame)
            {
                stage.Hold(0f);
            }

            if (keyboard.downArrowKey.wasPressedThisFrame)
            {
                stage.Step(1);
            }

            if (keyboard.upArrowKey.wasPressedThisFrame)
            {
                stage.Step(-1);
            }

            ViewerSharedKeys.View(keyboard, stage.Viewer);
        }

        /// <summary>The clip editor's tools, as the hold editor's: W move, E turn, X axes, Q gizmos, 1 2 the arm, [ ] the keys.</summary>
        private static void HandleClipToolKeys(Keyboard keyboard, ViewerWorkbench bench, ViewerClipEditor editor)
        {
            ViewerSharedKeys.Tools(keyboard, bench.Tools);
            if (keyboard.digit1Key.wasPressedThisFrame)
            {
                editor.ArmIndex = 0;
            }

            if (keyboard.digit2Key.wasPressedThisFrame)
            {
                editor.ArmIndex = 1;
            }

            if (keyboard.leftBracketKey.wasPressedThisFrame)
            {
                editor.StepKey(-1);
            }

            if (keyboard.rightBracketKey.wasPressedThisFrame)
            {
                editor.StepKey(1);
            }
        }
    }
}
