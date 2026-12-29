using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural
{
    /// <summary>
    /// How an arm comes back from a swing. The take brings it back fast and stops it dead; here the hand hangs on a spring behind
    /// where the pose puts it, from when the blow lets go until a moment after the swing is over, so it drags as it sets off, runs on a
    /// little where it stops, and settles. Off during the windup and at the contact, which stay exact. Goes on last, over the
    /// carry hold when the hand holds something (<see cref="HumanoidHoldPoses"/>), or the hold would wipe it.
    /// </summary>
    internal sealed class ArmSettle
    {
        /// <summary>Seconds the spring takes to come in once a blow lets go, and to be gone before the next one lands.</summary>
        private const float InSeconds = 0.06f;

        private const float OutSeconds = 0.15f;

        private Arm _left;
        private Arm _right;

        /// <summary>Hangs the arms on their springs; true when that moved one.</summary>
        public bool Apply(ProceduralFrame frame, ActionPlayer actions, float dt)
        {
            PreparedAction action = actions.Current;
            // A held frame is being edited (the viewer).
            bool swinging = action != null && actions.Kind == ProceduralAction.Swing && action.HasMark && float.IsNaN(actions.HeldTime);
            bool released = swinging && actions.Clock > action.Mark;
            bool strikes = swinging && !released;
            bool upright = frame.Standing && !frame.State.Floating;
            bool supporting = SupportGrip.TryHold(frame, out SupportGrip grip);
            bool moved = _left.Hang(frame, frame.Rig.ArmLeft, released && action.Mirrored, (strikes && action.Mirrored) || !upright, dt);
            moved |= _right.Hang(frame, frame.Rig.ArmRight, released && !action.Mirrored, (strikes && !action.Mirrored) || !upright, dt);
            if (moved && supporting)
            {
                grip.Restore();
            }

            return moved;
        }

        public void Forget()
        {
            _left = default;
            _right = default;
        }

        /// <summary>One hand on its spring, in the chest's frame: turning and walking don't stir it.</summary>
        private struct Arm
        {
            private SecondOrderVector _hand;
            private float _share;
            private float _left;

            /// <summary>
            /// <paramref name="released"/>: the arm comes back from a blow. <paramref name="exact"/>: it has to be where the pose has it.
            /// </summary>
            public bool Hang(ProceduralFrame frame, TwoBoneChain arm, bool released, bool exact, float dt)
            {
                ProceduralBodySettings body = frame.Body;
                Transform chest = frame.Rig.Chest;
                Transform hand = arm.End;
                Vector3 posed = Quaternion.Inverse(chest.rotation) * (hand.position - chest.position);
                Vector3 lag = _hand.Update(posed, dt, body.SwingSettleSpring) - posed;
                _left = released ? body.SwingSettleSeconds : exact ? 0f : _left - dt;
                _share = Mathf.MoveTowards(_share, _left > 0f ? 1f : 0f, dt / (_left > 0f || exact ? InSeconds : OutSeconds));
                lag *= _share * body.SwingSettle;
                float far = lag.magnitude;
                if (far < 0.0005f)
                {
                    return false;
                }

                // Closes on the limit without ever reaching it, so there is no edge to hit.
                lag *= body.SwingSettleMax / (body.SwingSettleMax + far);
                Quaternion turn = hand.rotation;
                arm.Shift(hand.position + (chest.rotation * lag));
                hand.rotation = turn;
                return true;
            }
        }
    }
}
