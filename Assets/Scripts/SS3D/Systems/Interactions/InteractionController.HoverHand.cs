using SS3D.Systems.Combat;

namespace SS3D.Systems.Interactions
{
    /// <summary>The game cursor's hovers (owner only): see <see cref="HoverCursorTracker"/>.</summary>
    public sealed partial class InteractionController
    {
        private readonly HoverCursorTracker _hoverCursor = new();

        /// <summary>Owner: the hand to show over the hovered object (grab, or drag with Ctrl).</summary>
        public HoverHand HoverHand => _hoverCursor.Hand;

        /// <summary>Owner: the placing cross, while a throw or an aimed drop is on or a click would put the held item down.</summary>
        public PlaceCursor PlaceCursor => _hoverCursor.Place;

        /// <summary>Owner: what the cursor is confirming now (a grab, a let-go, a placing or a point), and its icon's pose.</summary>
        public CursorConfirmPose ConfirmPose => _hoverCursor.ConfirmPose;

        /// <summary>Owner: shows <paramref name="kind"/> on the cursor, for something the owner just did with it.</summary>
        public void ConfirmCursor(CursorConfirm kind) => _hoverCursor.Confirm(kind);

        private void RefreshHoverCursor()
        {
            _hoverCursor.Refresh(
                this,
                _armedSystem != null && _armedSystem.IsArmed,
                _selectionSystem,
                _camera,
                CurrentIntent,
                GetActiveInteractionSource(),
                IsDragModifierHeld(),
                GetCombatNetwork());
        }
    }
}
