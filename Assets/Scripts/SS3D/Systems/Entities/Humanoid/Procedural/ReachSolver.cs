using UnityEngine;
using SS3D.Systems.Entities.Humanoid.Body;

namespace SS3D.Systems.Entities.Humanoid.Procedural
{
    /// <summary>
    /// An interaction's reach: from its start to contact the hand is carried from the captured path onto the target, the
    /// torso leaning (and a whole-body action crouching) to help, then the correction eases off.
    /// </summary>
    public sealed class ReachSolver
    {
        /// <summary>The share of its length a reaching arm straightens to before the torso leans for more.</summary>
        internal const float ReachArmExtension = 0.97f;

        private Vector3 _reachHandRoot;
        private bool _hasReachHand;
        // From contact on, where the hand got to goes with the body: walking on, the reach would else pull back after it.
        private Vector3 _landedRoot;
        private bool _landed;
        // A standing reach's contact pose on the torso: the spine's and chest's local turns there and the hand off the chest
        // (in the chest's frame).
        private Quaternion _reachSpineLocal = Quaternion.identity;
        private Quaternion _reachChestLocal = Quaternion.identity;
        private Vector3 _reachHandOffChest;

        /// <summary>How far a reach carries the hand: from where the capture puts it at contact toward the target, at most <paramref name="maxReach"/>.</summary>
        public static Vector3 ReachCorrection(Vector3 predictedHand, Vector3 target, float maxReach)
        {
            return Vector3.ClampMagnitude(target - predictedHand, maxReach);
        }

        /// <summary>The reach's weight at <paramref name="time"/>: in from the start to full at contact, then out over <paramref name="recovery"/>.</summary>
        public static float ReachWeight(float time, float contact, float recovery)
        {
            return time < contact
                ? ProceduralMath.SmoothStep(0f, contact, time)
                : 1f - ProceduralMath.SmoothStep(contact, contact + recovery, time);
        }

        /// <summary>How far the hand is on its way to the target now, 0 (as captured) to 1 (on it).</summary>
        internal float WeightNow(ProceduralFrame frame, ActionPlayer actions)
        {
            PreparedAction action = actions.Current;
            return action == null || !_hasReachHand || !frame.Combat.HasActionTarget ? 0f
                : Mathf.Max(ReachWeight(actions.Clock, action.Mark, frame.Body.ReachRecoverySeconds), actions.HeldReach) * actions.Ownership;
        }

        /// <summary>The playing action reaches for nothing.</summary>
        internal void Forget()
        {
            _hasReachHand = false;
            _landed = false;
        }

        /// <summary>
        /// Where the interaction's hand (its item display, where a held item sits) will be at contact, in root space: the
        /// action's contact pose, whole for a whole-body action (its own hips), else on the upper body over the hips the body
        /// has now, keeping the spine's and chest's turns there and the hand off the chest (<see cref="PredictedContactHand"/>).
        /// </summary>
        internal void Predict(ProceduralFrame frame, ActionPlayer actions)
        {
            PreparedAction action = actions.Current;
            _hasReachHand = false;
            if (!action.HasMark || !frame.Combat.HasActionTarget)
            {
                return;
            }

            ProceduralRig rig = frame.Rig;
            Quaternion[] pose = action.Scratch;
            action.Curve.Evaluate(action.Mark, pose, out Vector3 hipsPosition, out Quaternion hipsRotation);
            hipsPosition *= rig.BodyScale;
            if (action.WholeBody)
            {
                // Writes the rig; this frame's pose is applied afterwards.
                rig.ApplyRotations(action.RigMap, pose, hipsPosition + (Vector3.up * (frame.Blends.FloorY - frame.Root.position.y)), hipsRotation);
                actions.CurrentClip(frame)?.Pose(rig, action.Mark);
            }
            else
            {
                frame.Bones.RestoreHips(frame.Root, rig);
                Transform[] upper = frame.Bones.Upper;
                for (int b = 0; b < upper.Length; b++)
                {
                    int channel = action.Channels[b];
                    if (channel >= 0)
                    {
                        upper[b].localRotation = pose[channel];
                    }
                }

                actions.CurrentClip(frame)?.Pose(rig, action.Mark);
            }

            TwoBoneChain arm = action.Mirrored ? rig.ArmLeft : rig.ArmRight;
            Transform hold = action.Mirrored ? rig.HoldLeft : rig.HoldRight;
            Vector3 hand = hold != null ? hold.position : arm.End.position;
            _reachHandRoot = rig.ToRootSpace(hand);
            _reachSpineLocal = rig.Spine.localRotation;
            _reachChestLocal = rig.Chest.localRotation;
            _reachHandOffChest = Quaternion.Inverse(rig.Chest.rotation) * (hand - rig.Chest.position);
            _hasReachHand = true;
        }

        /// <summary>
        /// Where the playing interaction's hand would be at contact without the reach, world space; false when the action
        /// reaches for nothing.
        /// </summary>
        internal bool TryGetPrediction(ProceduralFrame frame, ActionPlayer actions, out Vector3 point)
        {
            bool has = _hasReachHand && actions.Current != null;
            point = has ? PredictedContactHand(frame, actions) : Vector3.zero;
            return has;
        }

        /// <summary>
        /// From the interaction's start to contact the hand is carried from the captured path toward the target, by at most
        /// <see cref="ProceduralBodySettings.MaxReach"/>, the torso leaning from the spine to take a share of it; after contact
        /// the correction eases off. The hand keeps its turn, so what it holds moves with it.
        /// A standing reach's lean is worked out for the whole correction and taken by the reach's weight. Taken as each frame's hand
        /// needs it, all of it came in the one frame the arm ran out (the chest turned 35° in it, the owner's log, 2026-12-24).
        /// A whole-body action bends by itself on the way, so it leans as it needs.
        /// </summary>
        internal void Apply(ProceduralFrame frame, ActionPlayer actions)
        {
            PreparedAction action = actions.Current;
            ProceduralBodySettings body = frame.Body;
            // A held frame is being edited (the viewer): it shows its keys.
            if (action == null || !_hasReachHand || !frame.Combat.HasActionTarget || body.MaxReach <= 0f || !float.IsNaN(actions.HeldTime))
            {
                return;
            }

            float weight = WeightNow(frame, actions);
            if (weight <= 0.001f)
            {
                return;
            }

            ProceduralRig rig = frame.Rig;
            TwoBoneChain arm = action.Mirrored ? rig.ArmLeft : rig.ArmRight;
            Vector3 whole = ReachCorrection(PredictedContactHand(frame, actions), Aim(frame, actions, arm), body.MaxReach);
            Vector3 offset = whole * weight;
            if (offset.sqrMagnitude < 1e-8f)
            {
                return;
            }

            Quaternion hand = arm.End.rotation;
            Vector3 goal = arm.End.position + offset;
            // A whole-body action sinks the hips for whatever is below (the knees bend, the feet stay put). The torso
            // takes its share of the rest, then leans on as far as the arm still cannot reach (a reach's arm is often near
            // straight at contact), within the lean limit; a whole-body action crouches toward anything still beyond.
            // The arm solves the rest.
            Vector3 rest = action.WholeBody ? offset : whole;
            if (action.WholeBody && offset.y < 0f)
            {
                Vector3 sink = new(0f, Mathf.Max(offset.y, -body.MaxReachCrouch), 0f);
                MoveHipsKeepingFeet(frame, sink);
                rest -= sink;
            }

            Vector3 leanGoal = action.WholeBody ? goal : goal - offset + whole;
            Quaternion upright = rig.Spine.rotation;
            float leanLeft = body.MaxReachLean;
            // Stepped in to someone, the arm gets there by itself: sharing it, the torso would tip aside to lift the shoulder.
            leanLeft -= LeanBy(rig, arm.Upper.position, rest * (frame.Combat.StepsIn ? 0f : body.ReachLeanShare), leanLeft);
            float armReach = arm.Length * ReachArmExtension;
            LeanUntilReachable(rig, arm, leanGoal, armReach, leanLeft);
            if (action.WholeBody)
            {
                MoveHipsKeepingFeet(frame, MissingReach(arm, goal, armReach, body.MaxReachCrouch));
            }
            else
            {
                rig.Spine.rotation = Quaternion.Slerp(upright, rig.Spine.rotation, weight);
            }


            arm.Shift(goal);
            arm.End.rotation = hand;
        }

        internal void DrawDebug(ProceduralFrame frame, ActionPlayer actions)
        {
            if (TryGetPrediction(frame, actions, out Vector3 reach) && frame.Combat.HasActionTarget)
            {
                Vector3 target = Target(frame, actions.Current.Mirrored ? frame.Rig.ArmLeft : frame.Rig.ArmRight);
                ProceduralDebugLines.Cross(target, 0.05f, Color.red);
                ProceduralDebugLines.Cross(reach, 0.04f, new Color(0.3f, 0.9f, 1f));
                ProceduralDebugLines.Add(reach, target, new Color(0.3f, 0.9f, 1f));
            }
        }

        /// <summary>Where the hand goes this frame: the target, and from contact on the same place on the body, unless it is kept on the target.</summary>
        private Vector3 Aim(ProceduralFrame frame, ActionPlayer actions, TwoBoneChain arm)
        {
            if (actions.Clock < actions.Current.Mark || frame.Combat.HoldsReach)
            {
                _landed = false;
                return Target(frame, arm);
            }

            if (!_landed)
            {
                _landed = true;
                _landedRoot = frame.Rig.ToRootSpace(Target(frame, arm));
            }

            return frame.Root.position + (frame.Root.rotation * _landedRoot);
        }

        /// <summary>
        /// Where the hand goes: the interaction's point, or short of it for a shove (<see cref="ProceduralBodySettings.ShoveStandoff"/>)
        /// and for what the hand holds (<see cref="ProceduralCombatState.Standoff"/>).
        /// </summary>
        private static Vector3 Target(ProceduralFrame frame, TwoBoneChain arm)
        {
            Vector3 target = frame.Combat.ActionTarget;
            bool shoves = frame.Combat.ActionVariant == InteractionAnimation.Shove;
            float standoff = frame.Combat.Action != ProceduralAction.Interact ? 0f : shoves ? frame.Body.ShoveStandoff : frame.Combat.Standoff;
            Vector3 back = arm.Upper.position - target;
            return standoff > 0f && back.sqrMagnitude > 1e-6f ? target + (back.normalized * standoff) : target;
        }

        /// <summary>Where the chest would be with the spine and chest at these local turns over the hips as they are now.</summary>
        private static void ChestOn(ProceduralRig rig, Quaternion spineLocal, Quaternion chestLocal, out Vector3 position, out Quaternion rotation)
        {
            Transform hips = rig.Hips;
            Quaternion spine = hips.rotation * spineLocal;
            Vector3 spinePosition = hips.TransformPoint(rig.Spine.localPosition);
            rotation = spine * chestLocal;
            position = spinePosition + (spine * Vector3.Scale(rig.Spine.lossyScale, rig.Chest.localPosition));
        }

        /// <summary>
        /// Turns the spine (and all above it) about its joint so <paramref name="shoulder"/> moves by <paramref name="move"/> (as
        /// far as a turn can move it), by at most <paramref name="maxDegrees"/>. Returns the degrees it turned.
        /// </summary>
        private static float LeanBy(ProceduralRig rig, Vector3 shoulder, Vector3 move, float maxDegrees)
        {
            if (move.sqrMagnitude < 1e-8f || maxDegrees <= 0f)
            {
                return 0f;
            }

            Vector3 from = shoulder - rig.Spine.position;
            return Turn(rig, Quaternion.FromToRotation(from, from + move), maxDegrees);
        }

        /// <summary>
        /// When the goal is beyond the arm's reach, turns the spine toward it (the shoulder swinging round the spine's joint
        /// toward the goal) by the least that brings it within reach, up to <paramref name="maxDegrees"/>.
        /// </summary>
        private static void LeanUntilReachable(ProceduralRig rig, TwoBoneChain arm, Vector3 goal, float armReach, float maxDegrees)
        {
            Vector3 pivot = rig.Spine.position;
            Vector3 from = arm.Upper.position - pivot;
            if (maxDegrees <= 0.01f || Vector3.Distance(arm.Upper.position, goal) <= armReach)
            {
                return;
            }

            Quaternion full = Quaternion.FromToRotation(from, goal - pivot);
            full.ToAngleAxis(out float angle, out Vector3 axis);
            if (angle > 180f)
            {
                angle -= 360f;
            }

            float most = Mathf.Clamp(angle, -maxDegrees, maxDegrees);
            float low = 0f;
            float high = 1f;
            if (Vector3.Distance(pivot + (Quaternion.AngleAxis(most, axis) * from), goal) > armReach)
            {
                low = 1f;
            }
            else
            {
                for (int i = 0; i < 12; i++)
                {
                    float mid = (low + high) * 0.5f;
                    if (Vector3.Distance(pivot + (Quaternion.AngleAxis(most * mid, axis) * from), goal) > armReach)
                    {
                        low = mid;
                    }
                    else
                    {
                        high = mid;
                    }
                }
            }

            float fraction = low >= 1f ? 1f : high;
            rig.Spine.rotation = Quaternion.AngleAxis(most * fraction, axis) * rig.Spine.rotation;
        }

        /// <summary>The way from the shoulder to <paramref name="goal"/> that the arm cannot reach, at most <paramref name="most"/> metres.</summary>
        internal static Vector3 MissingReach(TwoBoneChain arm, Vector3 goal, float armReach, float most)
        {
            Vector3 toGoal = goal - arm.Upper.position;
            float beyond = toGoal.magnitude - armReach;
            return beyond <= 0.002f || most <= 0f ? Vector3.zero : Vector3.ClampMagnitude(toGoal.normalized * beyond, most);
        }

        /// <summary>Moves the hips (and all above them) by <paramref name="move"/>, the legs bending so the feet stay where they were.</summary>
        internal static void MoveHipsKeepingFeet(ProceduralFrame frame, Vector3 move)
        {
            if (move.sqrMagnitude < 1e-8f)
            {
                return;
            }

            ProceduralRig rig = frame.Rig;
            LegHold left = new(rig.LegLeft, frame.Root.forward);
            LegHold right = new(rig.LegRight, frame.Root.forward);
            rig.Hips.position += move;
            left.Restore();
            right.Restore();
        }

        /// <summary>Turns the spine by <paramref name="lean"/>, clamped to <paramref name="maxDegrees"/>; returns the degrees turned.</summary>
        private static float Turn(ProceduralRig rig, Quaternion lean, float maxDegrees)
        {
            lean.ToAngleAxis(out float angle, out Vector3 axis);
            if (angle > 180f)
            {
                angle -= 360f;
            }

            angle = Mathf.Clamp(angle, -maxDegrees, maxDegrees);
            rig.Spine.rotation = Quaternion.AngleAxis(angle, axis) * rig.Spine.rotation;
            return Mathf.Abs(angle);
        }

        /// <summary>
        /// Where the playing interaction's hand will be at contact, world space. A whole-body action owns every bone, so its
        /// captured contact pose holds (root space). A standing reach rides on whatever the spine and chest do on top of the
        /// action (the twist toward the target, the breath, the idle sway, the walk's turns): the contact pose's chest is
        /// carried by the difference between the chest now and where the action alone puts it now, so the prediction is
        /// exact at contact but for the shoulders' breath.
        /// </summary>
        private Vector3 PredictedContactHand(ProceduralFrame frame, ActionPlayer actions)
        {
            if (actions.Current == null || actions.Current.WholeBody)
            {
                return frame.Root.position + (frame.Root.rotation * _reachHandRoot);
            }

            ProceduralRig rig = frame.Rig;
            ChestOn(rig, actions.SpineLocal, actions.ChestLocal, out Vector3 nowPosition, out Quaternion nowRotation);
            ChestOn(rig, _reachSpineLocal, _reachChestLocal, out Vector3 contactPosition, out Quaternion contactRotation);
            Vector3 handAlone = contactPosition + (contactRotation * _reachHandOffChest);
            Quaternion carried = rig.Chest.rotation * Quaternion.Inverse(nowRotation);
            return rig.Chest.position + (carried * (handAlone - nowPosition));
        }

        /// <summary>A leg's foot where it is, put back by IK after the hips move (the knee bending the way it bends now).</summary>
        private readonly struct LegHold
        {
            private readonly TwoBoneChain _leg;
            private readonly Vector3 _ankle;
            private readonly Quaternion _foot;
            private readonly Vector3 _pole;

            public LegHold(TwoBoneChain leg, Vector3 fallbackPole)
            {
                _leg = leg;
                _ankle = leg.End.position;
                _foot = leg.End.rotation;
                Vector3 knee = leg.Lower.position - ((leg.Upper.position + leg.End.position) * 0.5f);
                _pole = knee.sqrMagnitude > 1e-6f ? knee : fallbackPole;
            }

            public void Restore()
            {
                _leg.Solve(_ankle, _pole);
                _leg.End.rotation = _foot;
            }
        }
    }
}
