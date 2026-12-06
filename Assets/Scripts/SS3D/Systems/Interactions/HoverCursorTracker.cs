using SS3D.Interactions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Combat;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Inputs;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Selection;
using UnityEngine;

namespace SS3D.Systems.Interactions
{
    /// <summary>
    /// What the game cursor shows over the world for the owner's body: a hand over what a click would grab or drag
    /// (<see cref="HoverHandProbe"/>), the placing cross over where it would put the held item down, while a throw is
    /// readied or while a drop is aimed (<see cref="HoverPlaceProbe"/>, <see cref="PlaceCursorRules"/>). Owned by
    /// <see cref="InteractionController"/>, which refreshes it every frame after the outline.
    /// </summary>
    public sealed class HoverCursorTracker
    {
        private readonly HoverHandProbe _handProbe = new();
        private readonly HoverPlaceProbe _placeProbe = new();
        private HumanoidLivingController _livingBody;
        private Hands _hands;

        public HoverHand Hand => _handProbe.Current;

        public PlaceCursor Place { get; private set; }

        /// <summary>
        /// A point click was just made: the cursor shows the pointing hand for <see cref="PointRules.ConfirmSeconds"/>, tilted
        /// by <see cref="PointTilt"/>.
        /// </summary>
        public bool PointCursor { get; private set; }

        /// <summary>Degrees clockwise the confirmation's hand is turned now.</summary>
        public float PointTilt { get; private set; }

        /// <param name="host">The owner's interaction controller, to find the body's hands and living controller on.</param>
        /// <param name="armed">An armed interaction takes the click, so neither a grab nor a drop is what a click does.</param>
        /// <param name="combat">The body's combat network, for throw mode; null when it has none.</param>
        public void Refresh(
            Component host,
            bool armed,
            SelectionSubSystem selectionSystem,
            Camera camera,
            IntentType intent,
            IInteractionSource source,
            bool dragModifierHeld,
            CombatInteractionNetwork combat)
        {
            // A click over a panel never reaches the world, so no hover promises one.
            bool overInterface = InputInterface.IsPointerOverInterface();
            if (armed || overInterface)
            {
                _handProbe.Clear();
                _placeProbe.Clear();
            }
            else
            {
                if (_livingBody == null)
                {
                    _livingBody = host.GetComponentInParent<HumanoidLivingController>();
                }

                _handProbe.Refresh(selectionSystem, camera, intent, source, dragModifierHeld, _livingBody != null && _livingBody.IsDragging);
                _placeProbe.Refresh(selectionSystem, camera, intent, source, dragModifierHeld);
            }

            if (_hands == null)
            {
                _hands = host.GetComponent<Hands>();
            }

            Place = overInterface
                ? PlaceCursor.None
                : PlaceCursorRules.Resolve(combat != null && combat.ThrowModeActive, _hands != null && _hands.IsAimingDrop, _placeProbe.CanPlace);
            // Over a panel the pointer is the panel's, as for the hands and the cross: no confirmation is shown there.
            float sinceClick = _hands != null ? _hands.SecondsSincePointClick : float.PositiveInfinity;
            PointCursor = !overInterface && PointRules.IsConfirming(sinceClick);
            PointTilt = PointCursor ? PointRules.ConfirmTilt(sinceClick) : 0f;
        }

        public void Clear()
        {
            _handProbe.Clear();
            _placeProbe.Clear();
            Place = PlaceCursor.None;
            PointCursor = false;
            PointTilt = 0f;
        }
    }
}
