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
    /// What the game cursor shows over the world for the owner's body: a hand over what a click would grab, drag or
    /// operate (<see cref="HoverHandProbe"/>), the wrench over what a click with the held tool would work on and the
    /// placing cross over where it would put the held item down (<see cref="HoverClickProbe"/>), the cross while a throw
    /// is readied or a drop is aimed (<see cref="PlaceCursorRules"/>), and for a moment after a grab, a let-go, a placing,
    /// a point, a use or tool work, that confirmation (<see cref="CursorConfirmRules"/>). Owned by
    /// <see cref="InteractionController"/>, which refreshes it every frame after the outline.
    /// </summary>
    public sealed class HoverCursorTracker
    {
        private readonly HoverHandProbe _handProbe = new();
        private readonly HoverClickProbe _clickProbe = new();
        private HumanoidLivingController _livingBody;
        private Hands _hands;
        private CursorConfirm _confirm;
        private float _confirmedAt = float.NegativeInfinity;

        public HoverHand Hand => HoverHandRules.WithHeldClick(_handProbe.Current, _clickProbe.Click);

        public PlaceCursor Place { get; private set; }

        /// <summary>The verb a plain click with the held item would run on <see cref="ClickHovered"/>, or null (<see cref="HoverClickProbe"/>).</summary>
        public IInteraction ClickEntry => _clickProbe.Entry;

        /// <summary>What <see cref="ClickEntry"/> was asked about: up to a frame behind the cursor, null when a click isn't a held item's.</summary>
        public Selectable ClickHovered => _clickProbe.Hovered;

        /// <summary>
        /// The confirmation the cursor shows now, and how its icon is turned and pressed: the newest of the last one
        /// <see cref="Confirm"/> began and the body's last point click.
        /// </summary>
        public CursorConfirmPose ConfirmPose { get; private set; }

        /// <summary>Starts <paramref name="kind"/> on the cursor now, in place of any earlier one; <see cref="CursorConfirm.None"/> does nothing.</summary>
        public void Confirm(CursorConfirm kind)
        {
            if (kind == CursorConfirm.None)
            {
                return;
            }

            _confirm = kind;
            _confirmedAt = Time.time;
        }

        /// <param name="host">The owner's interaction controller, to find the body's hands and living controller on.</param>
        /// <param name="armed">An armed interaction takes the click, so nothing the probes find is what a click does.</param>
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
                _clickProbe.Clear();
            }
            else
            {
                if (_livingBody == null)
                {
                    _livingBody = host.GetComponentInParent<HumanoidLivingController>();
                }

                bool dragging = _livingBody != null && (_livingBody.IsDragging || _livingBody.IsCarryingMachine);
                _handProbe.Refresh(selectionSystem, camera, intent, source, dragModifierHeld, dragging);
                _clickProbe.Refresh(selectionSystem, camera, intent, source, dragModifierHeld, dragging);
            }

            if (_hands == null)
            {
                _hands = host.GetComponent<Hands>();
            }

            Place = overInterface
                ? PlaceCursor.None
                : PlaceCursorRules.Resolve(combat != null && combat.ThrowModeActive, _hands != null && _hands.IsAimingDrop, _clickProbe.Click == HeldClick.Place);
            // Over a panel the pointer is the panel's, as for the hands and the cross: no confirmation is shown there.
            float sincePoint = _hands != null ? _hands.SecondsSincePointClick : float.PositiveInfinity;
            ConfirmPose = overInterface
                ? default
                : CursorConfirmRules.Newest(_confirm, Time.time - _confirmedAt, CursorConfirm.Point, sincePoint);
        }

        public void Clear()
        {
            _handProbe.Clear();
            _clickProbe.Clear();
            Place = PlaceCursor.None;
            ConfirmPose = default;
            _confirm = CursorConfirm.None;
        }
    }
}
