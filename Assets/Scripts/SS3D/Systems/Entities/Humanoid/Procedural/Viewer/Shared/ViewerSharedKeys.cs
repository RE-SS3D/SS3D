using System;
using UnityEngine.InputSystem;

namespace SS3D.Systems.Entities.Humanoid.Procedural.Viewer
{
    /// <summary>The keys that do the same in more than one mode of the workbench.</summary>
    internal static class ViewerSharedKeys
    {
        internal static bool Ctrl(Keyboard keyboard) => keyboard.leftCtrlKey.isPressed || keyboard.rightCtrlKey.isPressed;

        internal static bool Shift(Keyboard keyboard) => keyboard.leftShiftKey.isPressed || keyboard.rightShiftKey.isPressed;

        /// <summary>Ctrl+Z, Ctrl+Y or Ctrl+Shift+Z.</summary>
        internal static bool IsUndoOrRedo(Keyboard keyboard) => Ctrl(keyboard) && (keyboard.zKey.wasPressedThisFrame || keyboard.yKey.wasPressedThisFrame);

        /// <summary>With <see cref="IsUndoOrRedo"/>: it is a redo.</summary>
        internal static bool IsRedo(Keyboard keyboard) => keyboard.yKey.wasPressedThisFrame || Shift(keyboard);

        /// <summary>W moves, E turns, X the axes, Q the gizmos (without Ctrl).</summary>
        internal static void Tools(Keyboard keyboard, ViewerTools tools)
        {
            if (keyboard.wKey.wasPressedThisFrame)
            {
                tools.Tool = ViewerGizmo.Tool.Move;
            }

            if (keyboard.eKey.wasPressedThisFrame)
            {
                tools.Tool = ViewerGizmo.Tool.Rotate;
            }

            if (keyboard.xKey.wasPressedThisFrame)
            {
                tools.Local = !tools.Local;
            }

            if (keyboard.qKey.wasPressedThisFrame)
            {
                tools.Shown = !tools.Shown;
            }
        }

        /// <summary>Down and Page Down are 1, Up and Page Up -1, else 0: the step to take in a mode's list.</summary>
        internal static int ListStep(Keyboard keyboard) =>
            keyboard.downArrowKey.wasPressedThisFrame || keyboard.pageDownKey.wasPressedThisFrame ? 1
            : keyboard.upArrowKey.wasPressedThisFrame || keyboard.pageUpKey.wasPressedThisFrame ? -1 : 0;

        /// <summary>
        /// Everything a mode with one gizmo needs: undo and redo, the tools' keys, F frames the camera, Ctrl+S saves, Space pauses, H
        /// and G. Nothing but undo and redo while a text box has the keyboard.
        /// </summary>
        internal static void Edit(Keyboard keyboard, ViewerWorkbench bench, IViewerUndoable edits, Action save)
        {
            if (IsUndoOrRedo(keyboard) && (!bench.IsTyping || bench.IsTypingNumber))
            {
                // A number box that has the keyboard hands it back first.
                bench.Unfocus();
                if (IsRedo(keyboard))
                {
                    edits.Redo();
                }
                else
                {
                    edits.Undo();
                }

                return;
            }

            if (bench.IsTyping)
            {
                return;
            }

            if (!Ctrl(keyboard))
            {
                Tools(keyboard, bench.Tools);
                if (keyboard.fKey.wasPressedThisFrame)
                {
                    bench.Framing.Frame();
                }
            }
            else if (keyboard.sKey.wasPressedThisFrame)
            {
                save();
            }

            if (keyboard.spaceKey.wasPressedThisFrame)
            {
                bench.Pause.Paused = !bench.Pause.Paused;
            }

            View(keyboard, bench.Viewer);
        }

        /// <summary>H hides the panel, G toggles the debug lines.</summary>
        internal static void View(Keyboard keyboard, ProceduralAnimationViewer viewer)
        {
            if (keyboard.hKey.wasPressedThisFrame)
            {
                viewer.Panel.Toggle();
            }

            if (keyboard.gKey.wasPressedThisFrame && viewer.ProceduralAnimator != null)
            {
                viewer.ProceduralAnimator.DebugDraw = !viewer.ProceduralAnimator.DebugDraw;
            }
        }
    }
}
