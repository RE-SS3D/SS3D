using SS3D.Systems.Entities.Dragging;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Inventory.Containers;

namespace SS3D.Systems.Comms.Emotes
{
    /// <summary>
    /// Server: whether a body plays an emote's gesture and with which arm (comms.md §5a). Like a point (<see cref="PointRules"/>),
    /// an emote whose arm is hurt or busy still goes out as a line.
    /// </summary>
    public static class EmoteArms
    {
        /// <summary>What one hand can do for a gesture.</summary>
        public readonly struct HandState
        {
            public readonly bool MayRise;
            public readonly bool IsEmpty;
            public readonly bool IsSelected;

            public HandState(bool mayRise, bool isEmpty, bool isSelected)
            {
                MayRise = mayRise;
                IsEmpty = isEmpty;
                IsSelected = isSelected;
            }
        }

        /// <summary><see cref="EmoteHow.Posed"/>, with <see cref="EmoteHow.LeftArm"/> when that arm does it, or none when the body can't.</summary>
        public static EmoteHow Choose(EmoteGesture gesture, bool onFeet, HandState left, HandState right)
        {
            if (gesture == EmoteGesture.None || !onFeet)
            {
                return EmoteHow.None;
            }

            switch (gesture)
            {
                case EmoteGesture.Clap:
                    return left.MayRise && right.MayRise && left.IsEmpty && right.IsEmpty ? EmoteHow.Posed : EmoteHow.None;
                case EmoteGesture.Wave:
                    return OneArm(left, right, preferLeft: left.IsSelected);
                case EmoteGesture.Salute:
                    return OneArm(left, right, preferLeft: false);
                default:
                    // The head, back and shoulders are free whatever the hands do.
                    return EmoteHow.Posed;
            }
        }

        /// <summary>The preferred arm, unless only the other one is empty, or free to rise at all.</summary>
        private static EmoteHow OneArm(HandState left, HandState right, bool preferLeft)
        {
            if (!left.MayRise && !right.MayRise)
            {
                return EmoteHow.None;
            }

            bool useLeft = left.MayRise != right.MayRise ? left.MayRise
                : left.IsEmpty != right.IsEmpty ? left.IsEmpty
                : preferLeft;
            return useLeft ? EmoteHow.Posed | EmoteHow.LeftArm : EmoteHow.Posed;
        }

        /// <summary>Server: the choice for the body <paramref name="hands"/> is on; none for a body with no hands.</summary>
        internal static EmoteHow Choose(EmoteGesture gesture, Hands hands)
        {
            if (hands == null)
            {
                return EmoteHow.None;
            }

            bool onFeet = !hands.TryGetComponent(out Ragdoll ragdoll) || (!ragdoll.IsKnockedDown && !ragdoll.IsDowned && !ragdoll.IsGettingUp);
            return Choose(gesture, onFeet, StateOf(hands, HandSide.Left), StateOf(hands, HandSide.Right));
        }

        private static HandState StateOf(Hands hands, HandSide side)
        {
            foreach (Hand hand in hands.PlayerHands)
            {
                if (hand != null && hand.Side == side)
                {
                    return new HandState(BodyAttention.MayRaiseArm(hands, hand, armFree: true),
                        hand.ItemInHand == null && !CarryHands.IsTaken(hand), hand == hands.SelectedHand);
                }
            }

            return default;
        }
    }
}
