using UnityEngine.InputSystem;

namespace SS3D.Systems.Entities.Humanoid.Procedural.Viewer
{
    /// <summary>
    /// The Objects mode's keys: W and E pick the gizmo on the hips, X its axes, Q hides or shows the gizmos, F frames the camera, Ctrl+S
    /// saves, Ctrl+Z and Ctrl+Y undo and redo, Space pauses, H hides the panel, G toggles the debug lines.
    /// </summary>
    internal static class ViewerSeatKeys
    {
        internal static void Handle(Keyboard keyboard, ViewerSeatEdit seats)
        {
            ViewerWorkbench bench = seats.Bench;
            if (ViewerSharedKeys.IsUndoOrRedo(keyboard) && (!bench.IsTyping || bench.IsTypingNumber))
            {
                // A number box that has the keyboard hands it back first.
                bench.Unfocus();
                if (ViewerSharedKeys.IsRedo(keyboard))
                {
                    seats.Redo();
                }
                else
                {
                    seats.Undo();
                }

                return;
            }

            if (bench.IsTyping)
            {
                return;
            }

            if (!ViewerSharedKeys.Ctrl(keyboard))
            {
                ViewerSharedKeys.Tools(keyboard, bench.Tools);
                if (keyboard.fKey.wasPressedThisFrame)
                {
                    bench.Framing.Frame();
                }
            }
            else if (keyboard.sKey.wasPressedThisFrame)
            {
                seats.SaveCurrent();
            }

            if (keyboard.spaceKey.wasPressedThisFrame)
            {
                bench.Pause.Paused = !bench.Pause.Paused;
            }

            ViewerSharedKeys.View(keyboard, seats.Viewer);
        }
    }
}
