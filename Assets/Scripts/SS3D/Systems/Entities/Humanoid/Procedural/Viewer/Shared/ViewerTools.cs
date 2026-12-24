using System;
using SS3D.Systems.Inputs;
using UnityEngine.InputSystem;

namespace SS3D.Systems.Entities.Humanoid.Procedural.Viewer
{
    /// <summary>The gizmo's tools, the same whichever mode of the workbench shows: move or turn, whose axes, drawn or hidden.</summary>
    internal sealed class ViewerTools
    {
        private ViewerGizmo.Tool _tool = ViewerGizmo.Tool.Move;
        private bool _shown = true;

        /// <summary>The tool changed or the gizmos were hidden: a drag under way ends.</summary>
        internal event Action DragDropped;

        /// <summary>The gizmo moves what is edited, or turns it (a bone only turns, whatever is picked).</summary>
        internal ViewerGizmo.Tool Tool
        {
            get => _tool;
            set
            {
                if (_tool != value)
                {
                    _tool = value;
                    DragDropped?.Invoke();
                }
            }
        }

        /// <summary>The gizmo's axes follow what it edits (the hand, the bone); false puts them along the world's.</summary>
        internal bool Local { get; set; } = true;

        /// <summary>
        /// The gizmos and every mark over the model are drawn (GIZMOS or Q hides them, to look at the model). Hidden, nothing can be
        /// picked or dragged, so a click on the model edits nothing unseen.
        /// </summary>
        internal bool Shown
        {
            get => _shown;
            set
            {
                _shown = value;
                if (!value)
                {
                    DragDropped?.Invoke();
                }
            }
        }

        /// <summary>The mouse, as a gizmo reads it.</summary>
        internal static ViewerGizmo.Pointer ReadPointer()
        {
            Mouse mouse = Mouse.current;
            if (mouse == null)
            {
                return default;
            }

            return new ViewerGizmo.Pointer
            {
                Screen = mouse.position.ReadValue(),
                Down = mouse.leftButton.wasPressedThisFrame,
                Held = mouse.leftButton.isPressed,
                Blocked = InputInterface.IsPointerOverInterface(),
                Cancel = mouse.rightButton.wasPressedThisFrame,
            };
        }
    }
}
