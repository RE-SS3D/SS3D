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
