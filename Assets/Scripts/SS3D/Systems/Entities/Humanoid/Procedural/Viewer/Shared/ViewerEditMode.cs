using UnityEngine;
using UnityEngine.InputSystem;

namespace SS3D.Systems.Entities.Humanoid.Procedural.Viewer
{
    /// <summary>
    /// One mode of the workbench (<see cref="ViewerWorkbench"/>): Item holds, Actions, Objects or Floor. The workbench runs the mode that
    /// shows and gives them all the same body, tools, camera, pause and panel; a mode holds what it edits, its undo and its plates.
    /// </summary>
    public abstract class ViewerEditMode
    {
        internal ViewerEditMode(ViewerWorkbench bench)
        {
            Bench = bench;
        }

        /// <summary>This mode shows: the others hold their edits and do nothing.</summary>
        public bool Active => Bench.Mode == Kind;

        internal ViewerWorkbench Bench { get; }

        internal ProceduralAnimationViewer Viewer => Bench.Viewer;

        internal abstract ViewerMode Kind { get; }

        /// <summary>The mode's name on the panel's mode switch.</summary>
        internal abstract string Label { get; }

        /// <summary>The style class that colours the mode on the switch, or null for the panel's own accent.</summary>
        internal virtual string Hue => null;

        /// <summary>The line along the bottom that says what can be done now, or null for none.</summary>
        internal virtual string Hint => null;

        /// <summary>The undo a scrub of a number box is one step of, or null for none.</summary>
        internal virtual ViewerScrubEdit ScrubEdit => null;

        /// <summary>A handle of the mode's gizmo is being dragged: the camera waits.</summary>
        internal virtual bool Dragging => false;

        /// <summary>Which hands the camera frames.</summary>
        internal virtual ViewerHands HandsFramed => ViewerHands.Both;

        /// <summary>Once, before a mode first starts: the procedural body has the workbench's parts on it, the point gesture among them.</summary>
        internal virtual void BodyReady(HumanoidPointGesture point)
        {
        }

        /// <summary>The mode starts: the body stands ready and the panel is built.</summary>
        internal abstract void Enter();

        /// <summary>The mode ends: what it put on the body and in the viewer's settings goes.</summary>
        internal abstract void Leave();

        /// <summary>Every frame, before the camera moves and after the panel has followed the state.</summary>
        internal abstract void Tick();

        /// <summary>After the procedural body has posed itself (<see cref="ViewerWorkbenchPoser"/>).</summary>
        internal abstract void Pose();

        /// <summary>The marks and the gizmo over the model.</summary>
        internal abstract void Draw();

        /// <summary>The keys of a frame, while the viewer's own (which would swing and throw) wait.</summary>
        internal abstract void HandleKeys(Keyboard keyboard);

        /// <summary>The mode's plates of the panel.</summary>
        internal abstract IViewerModePanel CreatePanel(ViewerWidgets ui);

        /// <summary>Something threw: an edit half done must not go on.</summary>
        internal virtual void StopEdits()
        {
        }

        /// <summary>What the camera's focus is about: the same key is the same point, whatever an edit does to the pose.</summary>
        internal virtual int FocusKey(ViewerFocus focus) => 0;

        /// <summary>The point being edited.</summary>
        internal virtual bool TryFocusPoint(out Vector3 point)
        {
            point = default;
            return false;
        }

        /// <summary>The middle of the item shown; with none, the camera looks between the hands.</summary>
        internal virtual bool TryFocusItem(out Vector3 centre)
        {
            centre = default;
            return false;
        }

        internal void Say(string text, ViewerStatusKind kind) => Bench.Say(text, kind);

        internal void WakeBody() => Bench.WakeBody();
    }
}
