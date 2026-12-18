using SS3D.Systems.Combat;
using SS3D.Systems.Entities.Dragging;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Inventory.Containers;
using UnityEngine;

namespace SS3D.Systems.Health
{
    /// <summary>
    /// Server: turns a health snapshot into body presentation intent on <see cref="Ragdoll"/> (the only writer health
    /// has), and drops held items when hands stop working. Death is owned by <see cref="Entities.Human.Kill"/> →
    /// <see cref="Ragdoll.ServerDeathRagdoll"/> and is ignored here.
    /// </summary>
    public sealed class HealthBodyPresentation
    {
        private readonly Ragdoll _ragdoll;

        /// <summary>Health put the body on the floor (Collapsed or Downed), so health also stands it back up.</summary>
        private bool _healthOwnsFloor;

        public HealthBodyPresentation(Ragdoll ragdoll)
        {
            _ragdoll = ragdoll;
        }

        public void Apply(HealthSnapshot snapshot)
        {
            if (_ragdoll == null || snapshot.State == HealthState.Dead)
            {
                return;
            }

            BodyPresentationState intent = BodyPresentationIntent.FromSnapshot(snapshot);
            if (intent == BodyPresentationState.Dead)
            {
                return;
            }

            // Collapsed, Downed or Locomotion — never fight Kill()'s Dead write.
            if (intent == BodyPresentationState.Collapsed)
            {
                // A body still falling to Downed is Collapsed already; the write keeps it there, or it would lie down Downed.
                if (_ragdoll.Presentation != BodyPresentationState.Collapsed || _ragdoll.IsRagdollingIntoDowned)
                {
                    _ragdoll.ServerSetPresentation(BodyPresentationState.Collapsed);
                }

                _healthOwnsFloor = true;
                return;
            }

            // A timed combat knockdown (taser, shove, blast, sprint trip) runs out first; its recovery comes back here
            // through the controller's knockdown handler.
            if (_ragdoll.IsKnockdownTimed)
            {
                return;
            }

            if (intent == BodyPresentationState.Downed)
            {
                if (_ragdoll.Presentation != BodyPresentationState.Downed)
                {
                    _ragdoll.ServerSetPresentation(BodyPresentationState.Downed);
                }

                _healthOwnsFloor = true;
                return;
            }

            // Latch health-owned floors so we do not clear a combat knockdown health didn't start.
            if (!_healthOwnsFloor)
            {
                return;
            }

            _healthOwnsFloor = false;
            if (_ragdoll.Presentation is BodyPresentationState.Collapsed or BodyPresentationState.Downed)
            {
                _ragdoll.ServerSetPresentation(BodyPresentationState.Locomotion);
            }
        }

        /// <summary>
        /// Losing all arm control empties both hands; an arm in <paramref name="dropArmZones"/> (newly severed, or
        /// taken to Severe by a brute hit, <see cref="HealthSimulation.HeldItemDropMask"/>) empties its own hand, and
        /// either arm drops a weapon held with both hands (health.md §5; plan decision 24).
        /// </summary>
        public static void DropHeldItems(Component body, bool lostArmControl, int dropArmZones)
        {
            if ((!lostArmControl && dropArmZones == 0) || !body.TryGetComponent(out Hands hands))
            {
                return;
            }

            // It takes both hands, so either arm lets it fall.
            if (body.TryGetComponent(out FishNet.Object.NetworkObject self)
                && (lostArmControl || HandDrops(HandSide.Left, twoHanded: true, dropArmZones)))
            {
                CarryHands.ServerLetFall(self);
            }

            foreach (Hand hand in hands.PlayerHands)
            {
                if (hand == null || hand.Container == null || hand.IsEmpty())
                {
                    continue;
                }

                bool twoHanded = TwoHandedWeaponRules.TryGetGrippedWeapon(hands, out Hand gunHand, out _) && gunHand == hand;
                if (!lostArmControl && !HandDrops(hand.Side, twoHanded, dropArmZones))
                {
                    continue;
                }

                hand.ItemInHand.GiveOwnership(null);
                hand.Container.Dump();
            }
        }

        /// <summary>Whether a hand's item falls for the arms in <paramref name="dropArmZones"/>.</summary>
        public static bool HandDrops(HandSide side, bool twoHanded, int dropArmZones)
        {
            const int bothArms = (1 << (int)BodyZone.LeftArm) | (1 << (int)BodyZone.RightArm);
            BodyZone arm = side == HandSide.Left ? BodyZone.LeftArm : BodyZone.RightArm;
            int arms = twoHanded ? bothArms : 1 << (int)arm;
            return (dropArmZones & arms) != 0;
        }
    }
}
