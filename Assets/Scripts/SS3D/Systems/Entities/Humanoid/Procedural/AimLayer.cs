using SS3D.Systems.Entities.Humanoid.Body;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural
{
    /// <summary>
    /// Aim and the held item's hands: gripping arms hold their item, the torso turns toward the aim (the rifle's muzzle onto
    /// the target), a pistol is held out on the aim line by arm IK, fists come up into the guard, and the head looks at the
    /// aim point. Phase 2 of Documents/architecture/2026-11_procedural-humanoid-animation.md.
    /// </summary>
    internal sealed class AimLayer
    {
        private float _aimBlend;
        private Vector3 _smoothedAimPoint;
        private bool _hasSmoothedAim;
        private float _pistolBlend;
        private float _meleeGuardBlend;
        private float _secondaryBlend;
        private float _primaryGripBlend;
        private float _primaryFingerBlend;
        private float _aimError;

        /// <summary>
        /// Degrees between where the held gun's muzzle points and the aim point after this frame's aim; negative when there
        /// is no gun or no aim to measure.
        /// </summary>
        public float Error => _aimError;

        /// <summary>
        /// How far into the aim the body is, 0 to 1 (a combat stance, or Harm without a gun,
        /// <see cref="ProceduralCombatState.FollowsAim"/>): the head follows the aim point then, not a look at the cursor, and the
        /// torso does not lead into the walk.
        /// </summary>
        public float Blend => _aimBlend;

        /// <summary>
        /// Eases the guard, the pistol grip and the item's grips in or out for the combat state, at the stance's rate.
        /// <paramref name="pistolCaptured"/>: the stance pose holds the pistol itself.
        /// </summary>
        public void UpdateBlends(ProceduralFrame frame, bool pistolCaptured, float dt)
        {
            ProceduralCombatState state = frame.Combat;
            float rate = dt / Mathf.Max(0.01f, frame.Body.StanceBlendSeconds);
            bool combat = state.Mode.IsCombat();
            bool pistol = state.Mode == HumanoidCombatMode.Ranged && state.PistolHold;
            bool meleeWeapon = state.Mode == HumanoidCombatMode.Melee && state.ArmHold == ArmHoldPose.Weapon;
            _pistolBlend = Mathf.MoveTowards(_pistolBlend, pistol && !pistolCaptured ? 1f : 0f, rate);
            _meleeGuardBlend = Mathf.MoveTowards(_meleeGuardBlend, state.Mode == HumanoidCombatMode.Melee && !meleeWeapon ? 1f : 0f, rate);
            _secondaryBlend = Mathf.MoveTowards(_secondaryBlend, combat && state.SecondaryGrip != null ? 1f : 0f, rate);
            _primaryGripBlend = Mathf.MoveTowards(_primaryGripBlend, combat && state.PrimaryGrip != null ? 1f : 0f, rate);
            _primaryFingerBlend = Mathf.MoveTowards(_primaryFingerBlend, combat && state.PrimaryFingers != null ? 1f : 0f, rate);
        }

        /// <summary>
        /// Turns the spine and chest toward the aim, as the game corrects the Animator: the error is measured on this
        /// frame's fresh pose (so nothing accumulates), split into yaw about up and pitch about the body's right, capped,
        /// and shared between spine and chest. With a rifle the error is the muzzle's, corrected in two passes (the
        /// muzzle moves as the chest turns), so the gun stays on target through the gait's bob and sway; only the aim
        /// point is smoothed, not the correction. Then a pistol is held out on the aim line. An action holding
        /// <paramref name="actionOwnership"/> of the upper body takes the arms from it, and a swing turns the torso back from
        /// the aim by <paramref name="swingAimAside"/>.
        /// </summary>
        public void Apply(ProceduralFrame frame, bool pistolCaptured, float actionOwnership, float swingAimAside, float dt)
        {
            ProceduralCombatState state = frame.Combat;
            ProceduralBodySettings body = frame.Body;
            ProceduralRig rig = frame.Rig;
            bool combat = state.Mode.IsCombat();
            // Harm without a gun has no stance, but the torso and head still follow the aim.
            bool harm = state.FollowsAim && !combat;
            _aimBlend = Mathf.MoveTowards(_aimBlend, (combat || harm) && state.HasAimPoint ? 1f : 0f, dt * body.AimBlendRate);
            _aimError = -1f;
            Vector3 target = state.HasAimPoint ? state.AimPoint : rig.Neck.position + (frame.Root.forward * 5f);
            if (!_hasSmoothedAim)
            {
                _smoothedAimPoint = target;
                _hasSmoothedAim = true;
            }
            else
            {
                _smoothedAimPoint = Vector3.Lerp(_smoothedAimPoint, target, 1f - Mathf.Exp(-body.AimSmoothing * dt));
            }

            Vector3 aimPoint = _smoothedAimPoint;
            // A swing holds the arms (no guard) and the torso turns back from the aim while it plays (the head keeps looking).
            float guard = _meleeGuardBlend * (1f - actionOwnership);
            if (guard > 0.001f)
            {
                PoseMeleeGuard(frame, guard);
            }

            // The muzzle aims the torso for a rifle, and for any gun the body places (its hands follow the gun). An action
            // holds the arms and carries the gun with them (a throw), so the muzzle stops steering the torso while it plays.
            bool rifle = state.Mode == HumanoidCombatMode.Ranged && state.Muzzle != null
                && (!state.PistolHold || pistolCaptured || state.PrimaryGrip != null);
            float holding = 1f - actionOwnership;
            float torsoAim = _aimBlend * (1f - swingAimAside) * (rifle ? holding : 1f);
            if (torsoAim > 0.001f)
            {
                float pitchShare = harm ? body.HarmPitchShare
                    : state.Mode == HumanoidCombatMode.Melee ? body.MeleePitchShare
                    : state.PistolHold && !pistolCaptured ? body.PistolPitchShare : 1f;
                float totalYaw = 0f;
                float totalPitch = 0f;
                for (int pass = 0; pass < (rifle ? 2 : 1); pass++)
                {
                    Vector3 origin = rifle ? BarrelAnchor(state.Muzzle, rig.Chest.position) : rig.Chest.position;
                    Vector3 reference = rifle ? state.Muzzle.forward : frame.Root.forward;
                    Vector3 desired = frame.AimDirection(origin, aimPoint);
                    float yawError = Vector3.SignedAngle(Flatten(reference), Flatten(desired), Vector3.up);
                    float pitchError = (Elevation(desired) - Elevation(reference)) * pitchShare;
                    float yaw = Mathf.Clamp(totalYaw + (yawError * torsoAim), -body.AimMaxYaw, body.AimMaxYaw);
                    float pitch = Mathf.Clamp(totalPitch + (pitchError * torsoAim), -body.AimMaxPitch, body.AimMaxPitch);
                    frame.TurnForAim(rig.Spine, body.AimSpineShare, yaw - totalYaw, pitch - totalPitch);
                    frame.TurnForAim(rig.Chest, 1f - body.AimSpineShare, yaw - totalYaw, pitch - totalPitch);
                    totalYaw = yaw;
                    totalPitch = pitch;
                }
            }
            else if (_aimBlend <= 0.001f)
            {
                _hasSmoothedAim = false;
            }

            // The gun's arm poses and grips give way to an action, which holds both arms (the off hand leaves a rifle's grip).
            float pistolPose = _pistolBlend * holding;
            if (pistolPose > 0.001f && state.PrimaryGrip == null)
            {
                PosePistol(frame, aimPoint, pistolPose);
            }

            bool weaponLeft = state.WeaponInLeftHand;
            float primaryGrip = _primaryGripBlend * holding;
            if (primaryGrip > 0.001f && state.PrimaryGrip != null)
            {
                GripWithOtherHand(frame, weaponLeft ? rig.ArmLeft : rig.ArmRight, weaponLeft ? -1f : 1f, state.PrimaryGrip, primaryGrip);
            }

            float secondaryGrip = _secondaryBlend * holding;
            if (secondaryGrip > 0.001f && state.SecondaryGrip != null)
            {
                GripWithOtherHand(frame, weaponLeft ? rig.ArmRight : rig.ArmLeft, weaponLeft ? 1f : -1f, state.SecondaryGrip, secondaryGrip);
            }

            if (_primaryFingerBlend > 0.001f && state.PrimaryFingers != null)
            {
                HandShaper.Shape(frame, weaponLeft, state.PrimaryFingers, _primaryFingerBlend);
            }

            if (secondaryGrip > 0.001f && state.SecondaryFingers != null)
            {
                HandShaper.Shape(frame, !weaponLeft, state.SecondaryFingers, secondaryGrip);
            }

            if (state.Muzzle != null && state.Mode == HumanoidCombatMode.Ranged)
            {
                _aimError = Vector3.Angle(state.Muzzle.forward, frame.AimDirection(BarrelAnchor(state.Muzzle, rig.Chest.position), target));
            }
        }

        /// <summary>
        /// The head turns toward the aim point, after it has been stabilised; a whole-body action or loop holding
        /// <paramref name="wholeBodyWeight"/> of the body keeps its own head.
        /// </summary>
        public void LookAtAim(ProceduralFrame frame, float wholeBodyWeight)
        {
            if (_aimBlend <= 0.001f)
            {
                return;
            }

            ProceduralBodySettings body = frame.Body;
            Transform head = frame.Rig.Head;
            float weight = frame.Combat.FollowsAim && !frame.Combat.Mode.IsCombat() ? body.HarmHeadLookWeight : body.HeadLookWeight;
            Vector3 look = frame.AimDirection(head.position, AimPointOrAhead(frame));
            float yaw = Mathf.Clamp(Vector3.SignedAngle(frame.Root.forward, Flatten(look), Vector3.up), -body.MaxHeadLookYaw, body.MaxHeadLookYaw);
            float pitch = Mathf.Clamp(Elevation(look), -body.MaxHeadLookPitch, body.MaxHeadLookPitch);
            Quaternion level = frame.Root.rotation * frame.Measure.HeadRootRotation;
            Quaternion target = Quaternion.AngleAxis(yaw, Vector3.up) * Quaternion.AngleAxis(-pitch, frame.Root.right) * level;
            head.rotation = Quaternion.Slerp(head.rotation, target, weight * _aimBlend * (1f - wholeBodyWeight));
        }

        public void DrawDebug(ProceduralFrame frame)
        {
            ProceduralCombatState state = frame.Combat;
            if (!state.Mode.IsCombat() || !state.HasAimPoint)
            {
                return;
            }

            ProceduralDebugLines.Cross(state.AimPoint, 0.08f, Color.magenta);
            if (state.Muzzle != null)
            {
                Vector3 muzzle = state.Muzzle.position;
                float reach = Vector3.Distance(muzzle, state.AimPoint);
                ProceduralDebugLines.Add(muzzle, muzzle + (state.Muzzle.forward * reach), Color.red);
            }
        }

        /// <summary>
        /// The point on the muzzle's line level with <paramref name="pivot"/>. Turning about the pivot barely moves it, so
        /// aiming from it settles at any range (from the muzzle, a close target overshoots further with every correction),
        /// and a muzzle on that line points through the target.
        /// </summary>
        private static Vector3 BarrelAnchor(Transform muzzle, Vector3 pivot)
        {
            Vector3 forward = muzzle.forward;
            return muzzle.position - (forward * Vector3.Dot(muzzle.position - pivot, forward));
        }

        /// <summary>
        /// Both arms out to a grip on the aim line, a little below the eyes: the gun hand solved so its item display sits
        /// on the grip and turned so the muzzle points at the aim, the support hand cupping it (unless it is busy).
        /// </summary>
        private static void PosePistol(ProceduralFrame frame, Vector3 aimPoint, float weight)
        {
            ProceduralCombatState state = frame.Combat;
            ProceduralBodySettings body = frame.Body;
            ProceduralRig rig = frame.Rig;
            bool left = state.WeaponInLeftHand;
            TwoBoneChain gunArm = left ? rig.ArmLeft : rig.ArmRight;
            Transform display = left ? rig.HoldLeft : rig.HoldRight;
            HandAxes gunAxes = left ? rig.HandAxesLeft : rig.HandAxesRight;
            float side = left ? -1f : 1f;

            Vector3 eye = rig.Neck.position;
            Vector3 aim = frame.AimDirection(eye, aimPoint);
            Vector3 grip = eye + (aim * body.PistolReach) - (Vector3.up * body.PistolDrop);
            Vector3 handStart = gunArm.End.position;
            for (int i = 0; i < 2; i++)
            {
                Vector3 displayOffset = display != null ? display.position - gunArm.End.position : Vector3.zero;
                gunArm.Solve(Vector3.Lerp(handStart, grip - displayOffset, weight), frame.ElbowPole(side));
                Quaternion turn;
                if (state.Muzzle != null)
                {
                    turn = Quaternion.FromToRotation(state.Muzzle.forward, frame.AimDirection(BarrelAnchor(state.Muzzle, gunArm.End.position), aimPoint));
                }
                else if (gunAxes.IsValid)
                {
                    turn = gunAxes.TurnToward(gunArm.End, aim, -frame.Root.right * side);
                }
                else
                {
                    break;
                }

                gunArm.End.rotation = Quaternion.Slerp(Quaternion.identity, turn, weight) * gunArm.End.rotation;
            }

            // A held item with a secondary grip places the support hand itself (GripWithOtherHand).
            if (state.OffHandBusy || state.SecondaryGrip != null)
            {
                return;
            }

            TwoBoneChain support = left ? rig.ArmRight : rig.ArmLeft;
            HandAxes supportAxes = left ? rig.HandAxesRight : rig.HandAxesLeft;
            Vector3 offset = body.SupportHandOffset;
            Vector3 cup = gunArm.End.position
                + (frame.Root.right * (-side * offset.x))
                + (Vector3.up * offset.y)
                + (aim * offset.z);
            support.Solve(Vector3.Lerp(support.End.position, cup, weight), frame.ElbowPole(-side));
            if (supportAxes.IsValid)
            {
                // Fingers along the aim, turned in across the grip; palm toward the gun hand.
                Vector3 fingers = (aim + (frame.Root.right * (side * 0.6f))).normalized;
                Quaternion turn = supportAxes.TurnToward(support.End, fingers, frame.Root.right * side);
                support.End.rotation = Quaternion.Slerp(Quaternion.identity, turn, weight) * support.End.rotation;
            }
        }

        /// <summary>
        /// The unarmed melee guard, done before the torso turns for the aim (which then carries the arms along): both
        /// fists come up in front of the body. An armed stance's arms are its captured pose.
        /// </summary>
        private static void PoseMeleeGuard(ProceduralFrame frame, float guard)
        {
            GuardFist(frame, frame.Rig.ArmLeft, -1f, guard);
            GuardFist(frame, frame.Rig.ArmRight, 1f, guard);
        }

        private static void GuardFist(ProceduralFrame frame, TwoBoneChain arm, float side, float guard)
        {
            Vector3 fist = ShoulderPoint(frame.Root, arm, side, frame.Body.MeleeGuardOffset);
            arm.Solve(Vector3.Lerp(arm.End.position, fist, guard), frame.ElbowPole(side));
        }

        /// <summary>A point from an arm's shoulder joint: <paramref name="offset"/> is out to <paramref name="side"/>, up, forward.</summary>
        private static Vector3 ShoulderPoint(Transform root, TwoBoneChain arm, float side, Vector3 offset)
        {
            return arm.Upper.position
                + (root.right * (side * offset.x))
                + (Vector3.up * offset.y)
                + (root.forward * offset.z);
        }

        /// <summary>A hand reaches a grip on the item by IK and takes its rotation.</summary>
        private static void GripWithOtherHand(ProceduralFrame frame, TwoBoneChain arm, float side, Transform grip, float weight)
        {
            arm.Solve(Vector3.Lerp(arm.End.position, grip.position, weight), frame.ElbowPole(side));
            arm.End.rotation = Quaternion.Slerp(arm.End.rotation, grip.rotation, weight);
        }

        private Vector3 AimPointOrAhead(ProceduralFrame frame)
        {
            if (_hasSmoothedAim)
            {
                return _smoothedAimPoint;
            }

            return frame.Combat.HasAimPoint ? frame.Combat.AimPoint : frame.Rig.Neck.position + (frame.Root.forward * 5f);
        }

        private static Vector3 Flatten(Vector3 direction)
        {
            direction.y = 0f;
            return direction.sqrMagnitude > 1e-6f ? direction.normalized : Vector3.forward;
        }

        private static float Elevation(Vector3 direction)
        {
            return Mathf.Asin(Mathf.Clamp(direction.normalized.y, -1f, 1f)) * Mathf.Rad2Deg;
        }
    }
}
