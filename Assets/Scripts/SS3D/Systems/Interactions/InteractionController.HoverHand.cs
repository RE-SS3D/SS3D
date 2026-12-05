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

        /// <summary>Owner: a point click was just made and the pointer is over the world: the cursor is the pointing hand, briefly.</summary>
        public bool PointCursor => _hoverCursor.PointCursor;

        /// <summary>Owner: degrees clockwise the pointing hand is turned now (it tilts and comes back).</summary>
        public float PointTilt => _hoverCursor.PointTilt;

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
