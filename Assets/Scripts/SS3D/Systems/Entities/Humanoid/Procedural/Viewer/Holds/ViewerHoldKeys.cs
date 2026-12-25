using UnityEngine.InputSystem;

namespace SS3D.Systems.Entities.Humanoid.Procedural.Viewer
{
    /// <summary>
    /// The Item holds mode's keys: Up and Down go through the items, W and E pick the gizmo, X its axes, Q hides or shows the gizmos,
    /// 1 2 3 the hands, F frames the camera on its focus, Enter does the action, Ctrl+S saves, Ctrl+C and Ctrl+V copy and paste the open
    /// hold (with Shift, every hold of the item), Space pauses, H hides the panel, G toggles the debug lines. None while a text field is
    /// typed in, but undo and redo in a number box.
    /// </summary>
    internal static class ViewerHoldKeys
    {
        internal static void Handle(Keyboard keyboard, ViewerHoldSetup holds)
        {
            ViewerWorkbench bench = holds.Bench;
            bool ctrl = ViewerSharedKeys.Ctrl(keyboard);
            bool shift = ViewerSharedKeys.Shift(keyboard);
            if (ViewerSharedKeys.IsUndoOrRedo(keyboard) && (!bench.IsTyping || bench.IsTypingNumber))
            {
                // Ctrl+Z undoes, Ctrl+Y or Ctrl+Shift+Z redoes; a number box that has the keyboard hands it back first.
                bench.Unfocus();
                if (ViewerSharedKeys.IsRedo(keyboard))
                {
                    holds.Redo();
                }
                else
                {
                    holds.Undo();
                }

                return;
            }

            if (bench.IsTyping)
            {
                return;
            }

            if (ctrl && keyboard.cKey.wasPressedThisFrame)
            {
                if (shift)
                {
                    holds.Clipboard.CopyAll();
                }
                else
                {
                    holds.Clipboard.Copy();
                }

                return;
            }

            if (ctrl && keyboard.vKey.wasPressedThisFrame)
            {
                if (shift)
                {
                    holds.Clipboard.PasteAll();
                }
                else
                {
                    holds.Clipboard.Paste();
                }

                return;
            }

            if (keyboard.downArrowKey.wasPressedThisFrame || keyboard.pageDownKey.wasPressedThisFrame)
            {
                holds.Step(1);
            }

            if (keyboard.upArrowKey.wasPressedThisFrame || keyboard.pageUpKey.wasPressedThisFrame)
            {
                holds.Step(-1);
            }

            if (ctrl && keyboard.sKey.wasPressedThisFrame)
            {
                holds.Saving.SaveCurrent();
            }

            if (!ctrl)
            {
                ViewerSharedKeys.Tools(keyboard, bench.Tools);
                if (keyboard.digit1Key.wasPressedThisFrame)
                {
                    holds.Hands = ViewerHands.Right;
                }

                if (keyboard.digit2Key.wasPressedThisFrame)
                {
                    holds.Hands = ViewerHands.Both;
                }

                if (keyboard.digit3Key.wasPressedThisFrame)
                {
                    holds.Hands = ViewerHands.Left;
                }

                if (keyboard.fKey.wasPressedThisFrame)
                {
                    bench.Framing.Frame();
                }
            }

            if (keyboard.spaceKey.wasPressedThisFrame)
            {
                bench.Pause.Paused = !bench.Pause.Paused;
            }

            if (keyboard.enterKey.wasPressedThisFrame)
            {
                holds.Stage.DoAction();
            }

            ViewerSharedKeys.View(keyboard, holds.Viewer);
        }
    }
}
