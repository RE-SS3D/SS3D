using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Systems.Combat;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Inventory.Containers;

namespace SS3D.Systems.Interactions
{
    /// <summary>What <see cref="AimHold.Tick"/> asks its owner to do this frame.</summary>
    public enum AimHoldEvent
    {
        None = 0,

        /// <summary>The button has been held long enough: raise the aim (the owner takes Harm intent).</summary>
        Begin,

        /// <summary>Released, or the gun is gone: lower the aim.</summary>
        End,

        /// <summary>Released before the hold time: it was a click, so the interaction menu opens as it always did.</summary>
        Tap,
    }

    /// <summary>
    /// The right button with a gun in hand: a hold aims, a quick click still opens the interaction menu. Pure state, so the
    /// timing is testable; <see cref="OwnerIntent"/> feeds it the button, whether a gun is wielded and the clock,
    /// and acts on what it returns.
    /// </summary>
    public struct AimHold
    {
        /// <summary>
        /// How long the button must stay down before it aims instead of being a click: the line the right button draws
        /// between a click and a hold without a gun too (<see cref="UI.RadialWheelRules.ClickSeconds"/>), so it feels the
        /// same either way.
        /// </summary>
        public const float HoldSeconds = UI.RadialWheelRules.ClickSeconds;

        private enum Phase
        {
            Idle,
            Pending,
            Aiming,
        }

        private Phase _phase;
        private float _pressedAt;

        /// <summary>The aim is up (between <see cref="AimHoldEvent.Begin"/> and <see cref="AimHoldEvent.End"/>).</summary>
        public readonly bool IsAiming => _phase == Phase.Aiming;

        /// <summary>The button went down with a gun in hand and has not yet decided between a click and a hold.</summary>
        public readonly bool IsPending => _phase == Phase.Pending;

        /// <summary>
        /// The press is this hold's, pending or aiming. Held long enough it takes Harm intent, on the frame the head look's
        /// own wait ends too, so the look leaves such a press alone (<c>HeadLookRules.CanLook</c>).
        /// </summary>
        public readonly bool HoldsButton => _phase != Phase.Idle;

        public void Press(float now)
        {
            _phase = Phase.Pending;
            _pressedAt = now;
        }

        /// <summary>Forgets a press without an event (the owner is leaving the game).</summary>
        public void Reset() => _phase = Phase.Idle;

        public AimHoldEvent Tick(bool buttonDown, bool mayAim, float now)
        {
            switch (_phase)
            {
                case Phase.Pending:
                    if (!buttonDown)
                    {
                        _phase = Phase.Idle;
                        return now - _pressedAt < HoldSeconds ? AimHoldEvent.Tap : AimHoldEvent.None;
                    }

                    if (!mayAim)
                    {
                        // The gun left the hand during the click window: nothing to aim, and not a click either.
                        _phase = Phase.Idle;
                        return AimHoldEvent.None;
                    }

                    if (now - _pressedAt >= HoldSeconds)
                    {
                        _phase = Phase.Aiming;
                        return AimHoldEvent.Begin;
                    }

                    return AimHoldEvent.None;

                case Phase.Aiming:
                    if (!buttonDown || !mayAim)
                    {
                        _phase = Phase.Idle;
                        return AimHoldEvent.End;
                    }

                    return AimHoldEvent.None;

                default:
                    return AimHoldEvent.None;
            }
        }

        /// <summary>
        /// The hold applies while a usable firearm is wielded (a rifle from its required hand, a pistol from the selected
        /// one) and the body is not readying a throw, which owns the cursor.
        /// </summary>
        public static bool MayAim(Hands hands, CombatInteractionNetwork combat)
        {
            if (combat != null && combat.ThrowModeActive)
            {
                return false;
            }

            return (TwoHandedWeaponRules.TryGetWieldedRangedWeapon(hands, out Hand hand, out _) && hand.CanUseHand)
                || TryGetTool(hands, out _);
        }

        /// <summary>
        /// Server: the holder of <paramref name="interactionEvent"/>'s source has what they hold raised, the stance their own aim
        /// asked for, which only something held as a gun is given. The owner goes by its aim, which is ahead of it.
        /// </summary>
        public static bool IsRaised(InteractionEvent interactionEvent) =>
            interactionEvent.Source.GetRootSource() is Hand hand
            && hand.GetComponentInParent<HumanoidBodyStateMachine>() is { CombatMode: HumanoidCombatMode.Ranged };

        /// <summary>
        /// The wielded item held as a gun (<see cref="TwoHandedWeaponRules.TryGetWieldedRangedItem"/>) when it is a tool, not a
        /// gun: aimed, it does what its <see cref="IAimedTool"/> does. Also an <see cref="ICarriedAimTool"/> in the selected hand.
        /// </summary>
        public static bool TryGetTool(Hands hands, out IAimedTool tool)
        {
            Hand selected = hands != null ? hands.SelectedHand : null;
            if (selected != null && selected.CanUseHand && selected.ItemInHand != null
                && selected.ItemInHand.TryGetComponent(out ICarriedAimTool carried) && carried.CanAim)
            {
                tool = carried;
                return true;
            }

            tool = null;
            return TwoHandedWeaponRules.TryGetWieldedRangedItem(hands, out Hand hand, out Combat.Interactions.RangedItemExtension item)
                && item is not Combat.Interactions.RangedWeaponItemExtension && hand.CanUseHand && item.TryGetComponent(out tool);
        }
    }
}
