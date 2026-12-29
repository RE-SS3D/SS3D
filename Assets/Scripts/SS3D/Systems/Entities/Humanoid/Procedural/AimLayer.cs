using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Shuttles;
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
        /// <summary>Seconds the torso and the head take to come round when the aim passes behind the body to the other side.</summary>
        private const float ChangeSideSeconds = 0.25f;

        /// <summary>The fastest a limited aim goes round, degrees a second: from one edge to the other it swings past the front.</summary>
        private const float LimitedTurnRate = 540f;

        /// <summary>How fast the torso's own limit changes with the hold, degrees a second.</summary>
        private const float TorsoLimitRate = 180f;

        private float _maxTorsoYaw;
        private TurnSide _torsoSide;
        private TurnSide _headSide;
        private JumpFade _torsoTurn;
        private JumpFade _headTurn;
        /// <summary>How far this frame's aim turned the torso, degrees.</summary>
        private float _torsoYaw;
        /// <summary>The aim is further round than the torso turns.</summary>
        private bool _torsoAimsPastLimit;
        /// <summary>How much the head looks at the aim, eased between Harm's share and a stance's; negative while there is no aim.</summary>
        private float _headLookWeight = -1f;
        /// <summary>The aim's blend, running evenly; <see cref="_aimBlend"/> is it eased.</summary>
        private float _aimRaise;
        private float _aimBlend;
        private Vector3 _smoothedAimPoint;
        private bool _hasSmoothedAim;
        private float _pistolBlend;
        private float _meleeGuardBlend;
        private float _secondaryBlend;
        private float _primaryGripBlend;
        private float _primaryFingerBlend;
        private float _aimError;
        private float _secondaryReach;
        private float _gunBlend;
        private ProceduralCombatState _gun;
        private bool _gunPistolCaptured;
        private bool _holdingGun;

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
        /// The combat state the held gun is posed in: the frame's while it is aimed, and the last aimed one while the aim eases
        /// out (a lowered gun's state has no hold of its own: no hip hold, muzzle or grips, so posing the ease from it would snap
        /// the arms and the gun to another hold first).
        /// </summary>
        public ProceduralCombatState GunHold(ProceduralFrame frame) =>
            _holdingGun && frame.Combat.Mode != HumanoidCombatMode.Ranged ? _gun : frame.Combat;

        /// <summary>
        /// Eases the guard, the pistol grip and the item's grips in or out for the combat state, at the stance's rate.
        /// <paramref name="pistolCaptured"/>: the stance pose holds the pistol itself.
        /// </summary>
        public void UpdateBlends(ProceduralFrame frame, bool pistolCaptured, float dt)
        {
            ProceduralCombatState state = frame.Combat;
            float rate = dt / Mathf.Max(0.01f, frame.Body.StanceBlendSeconds);
            bool combat = state.Mode.IsCombat();
            bool pistol = state.PistolStance;
            bool meleeWeapon = state.Mode == HumanoidCombatMode.Melee && state.ArmHold == ArmHoldPose.Weapon;
            // The gun hand is reached out by IK for a pistol the stance does not hold, and always for a gun from the hip.
            _pistolBlend = Mathf.MoveTowards(_pistolBlend, (pistol && !pistolCaptured) || state.HipHold || state.DualWield ? 1f : 0f, rate);
            _meleeGuardBlend = Mathf.MoveTowards(_meleeGuardBlend, state.Mode == HumanoidCombatMode.Melee && !meleeWeapon ? 1f : 0f, rate);
            _secondaryBlend = Mathf.MoveTowards(_secondaryBlend, combat && state.SecondaryGrip != null ? 1f : 0f, rate);
            _primaryGripBlend = Mathf.MoveTowards(_primaryGripBlend, combat && state.PrimaryGrip != null ? 1f : 0f, rate);
            _primaryFingerBlend = Mathf.MoveTowards(_primaryFingerBlend, combat && state.PrimaryFingers != null ? 1f : 0f, rate);

            // The aimed gun's hold, kept while the aim eases out, until the gun is lowered or leaves the body.
            bool aimed = state.Mode == HumanoidCombatMode.Ranged;
            _gunBlend = Mathf.MoveTowards(_gunBlend, aimed ? 1f : 0f, rate);
            if (aimed)
            {
                _gun = state;
                _gunPistolCaptured = pistolCaptured;
                _holdingGun = true;
            }
            else if (_gunBlend <= 0f || _gun.Muzzle == null || !_gun.Muzzle.IsChildOf(frame.Root))
            {
                _holdingGun = false;
                _gun = default;
            }
        }

        /// <summary>The moving grid under the body took it along, and what it aims at with it.</summary>
        public void Carry(in GridShift shift) => _smoothedAimPoint = shift.Point(_smoothedAimPoint);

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
            _aimRaise = Mathf.MoveTowards(_aimRaise, (combat || harm) && state.HasAimPoint ? 1f : 0f, dt * body.AimBlendRate);
            _aimBlend = ProceduralMath.SmoothStep(0f, 1f, _aimRaise);
            _aimError = -1f;
            AimLimit limit = state.AimLimit;
            Vector3 target = limit.Clamp(state.HasAimPoint ? state.AimPoint : rig.Neck.position + (frame.Root.forward * 5f));
            float maxTorsoYaw = limit.Torso > 0f ? limit.Torso : body.AimMaxYaw;
            _maxTorsoYaw = _aimRaise > 0f && _maxTorsoYaw > 0f ? Mathf.MoveTowards(_maxTorsoYaw, maxTorsoYaw, TorsoLimitRate * dt) : maxTorsoYaw;
            if (!_hasSmoothedAim)
            {
                _smoothedAimPoint = target;
                _hasSmoothedAim = true;
            }
            else if (state.HasAimPoint || combat || _holdingGun)
            {
                // Harm let go keeps its last point while the torso eases back, or the point's own way back would jerk it.
                float share = 1f - Mathf.Exp(-body.AimSmoothing * dt);
                _smoothedAimPoint = limit.Limits
                    ? limit.Ease(_smoothedAimPoint, target, share, LimitedTurnRate * dt)
                    : Vector3.Lerp(_smoothedAimPoint, target, share);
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
            // (A gun from the hip is reached by the arm after the torso turns, so its muzzle is not where it will point yet.)
            // The gun's aim takes the torso over from the body's own as the gun is raised, and gives it back as it is lowered.
            ProceduralCombatState gun = GunHold(frame);
            bool gunAimed = gun.Mode == HumanoidCombatMode.Ranged;
            bool gunPistolCaptured = state.Mode == HumanoidCombatMode.Ranged ? pistolCaptured : _gunPistolCaptured;
            bool hip = gun.HipHold;
            bool rifle = gunAimed && gun.Muzzle != null && !hip
                && (!gun.PistolHold || gunPistolCaptured || gun.PrimaryGrip != null);
            float holding = 1f - actionOwnership;
            float aimWeight = _aimBlend * (1f - swingAimAside);
            float gunShare = gunAimed ? _gunBlend : 0f;
            float bodyAim = aimWeight * (1f - gunShare);
            float gunAim = aimWeight * gunShare * (rifle ? holding : 1f);
            float side = _torsoSide.Side;
            _torsoYaw = 0f;
            if (bodyAim > 0.001f)
            {
                TurnTorsoToward(frame, aimPoint, null, state.Mode == HumanoidCombatMode.Melee ? body.MeleePitchShare : body.HarmPitchShare, bodyAim);
            }

            if (gunAim > 0.001f)
            {
                float pitchShare = hip ? body.HipPitchShare
                    : rifle ? 1f
                    : gun.PistolHold && !gunPistolCaptured ? body.PistolPitchShare : 1f;
                TurnTorsoToward(frame, aimPoint, rifle ? gun.Muzzle : null, pitchShare, gunAim);
            }

            TurnTorsoToNewSide(frame, side, dt);
            if (_aimRaise <= 0.001f)
            {
                _hasSmoothedAim = false;
                _torsoSide.Reset();
                _torsoTurn.Reset();
            }

            // The gun's arm poses and grips give way to an action, which holds both arms (the off hand leaves a rifle's grip).
            // The gun's arms, grips and fingers ease out from the hold it was aimed in (GunHold).
            float pistolPose = _pistolBlend * holding;
            if (pistolPose > 0.001f && gun.PrimaryGrip == null)
            {
                PosePistol(frame, gun, aimPoint, pistolPose);
            }

            bool weaponLeft = gun.WeaponInLeftHand;
            float primaryGrip = _primaryGripBlend * holding;
            if (primaryGrip > 0.001f && gun.PrimaryGrip != null)
            {
                GripWithOtherHand(frame, weaponLeft ? rig.ArmLeft : rig.ArmRight, weaponLeft ? -1f : 1f, gun.PrimaryGrip, primaryGrip);
            }

            float secondaryGrip = _secondaryBlend * holding;
            _secondaryReach = secondaryGrip > 0.001f && gun.SecondaryGrip != null ? secondaryGrip : 0f;
            if (_secondaryReach > 0f)
            {
                GripWithOtherHand(frame, weaponLeft ? rig.ArmRight : rig.ArmLeft, weaponLeft ? 1f : -1f, gun.SecondaryGrip, _secondaryReach);
            }

            if (_primaryFingerBlend > 0.001f && gun.PrimaryFingers != null)
            {
                HandShaper.Shape(frame, weaponLeft, gun.PrimaryFingers, _primaryFingerBlend);
                if (gun.DualWield)
                {
                    // The second gun is held as the first, mirrored: its hand closes round it with the same fingers (from the same
                    // base, mirrored: the combat state's grip base for that hand), not the stance's loose curl.
                    HandShaper.Shape(frame, !weaponLeft, gun.PrimaryFingers, _primaryFingerBlend);
                }
            }

            if (secondaryGrip > 0.001f && gun.SecondaryFingers != null)
            {
                HandShaper.Shape(frame, !weaponLeft, gun.SecondaryFingers, secondaryGrip);
            }

            if (state.Muzzle != null && state.Mode == HumanoidCombatMode.Ranged)
            {
                _aimError = Vector3.Angle(state.Muzzle.forward, frame.AimDirection(BarrelAnchor(state.Muzzle, rig.Chest.position), target));
            }
        }

        /// <summary>
        /// The other hand reaches the item's second grip again, by as much as <see cref="Apply"/> did: for after something
        /// moved the item once the arms were posed (the arm turns of the item's aim hand pose on the arm it hangs from), so the
        /// hand follows the grip it holds. Nothing when it was not on the grip this frame.
        /// </summary>
        public void ReachSecondaryAgain(ProceduralFrame frame)
        {
            ProceduralCombatState state = GunHold(frame);
            if (_secondaryReach <= 0f || state.SecondaryGrip == null)
            {
                return;
            }

            bool weaponLeft = state.WeaponInLeftHand;
            GripWithOtherHand(frame, weaponLeft ? frame.Rig.ArmRight : frame.Rig.ArmLeft, weaponLeft ? 1f : -1f, state.SecondaryGrip, _secondaryReach);
        }

        /// <summary>
        /// A gun that hangs from the hand that aims it (two guns aimed at once, or a pistol held out in one hand), once the item hung
        /// from the hand and the arm turns of its hand pose were laid on the arm: the hand turns about the wrist until the gun's
        /// muzzle points at the aim again (and the gun with it, <paramref name="item"/> when it is not a child of the hand). The arm
        /// turns come after the arm was aimed and are authored at one aim (for two guns, on a hand held on its own, the grips spread
        /// to each side here), so without this a gun's muzzle ends up pitched or yawed off the aim by whatever they add. Only the
        /// aim is taken back: the roll and the fingers are as the pose has them.
        /// </summary>
        public void ReaimGunHand(ProceduralFrame frame, bool left, Transform muzzle, Transform item, float weight)
        {
            ProceduralCombatState state = GunHold(frame);
            weight *= _pistolBlend;
            if (muzzle == null || weight <= 0.001f || !state.ReaimsGunHand || !state.Mode.IsCombat())
            {
                return;
            }

            Transform hand = (left ? frame.Rig.ArmLeft : frame.Rig.ArmRight).End;
            Vector3 aimPoint = AimPointOrAhead(frame);
            Vector3 itemPosition = item != null ? hand.InverseTransformPoint(item.position) : Vector3.zero;
            Quaternion itemRotation = item != null ? Quaternion.Inverse(hand.rotation) * item.rotation : Quaternion.identity;
            for (int i = 0; i < 2; i++)
            {
                Quaternion turn = Quaternion.FromToRotation(muzzle.forward, frame.AimDirection(BarrelAnchor(muzzle, hand.position), aimPoint));
                hand.rotation = Quaternion.Slerp(Quaternion.identity, turn, weight) * hand.rotation;
                if (item != null)
                {
                    item.SetPositionAndRotation(hand.TransformPoint(itemPosition), hand.rotation * itemRotation);
                }
            }
        }

        /// <summary>
        /// The head turns toward the aim point, after it has been stabilised; a whole-body action or loop holding
        /// <paramref name="wholeBodyWeight"/> of the body keeps its own head.
        /// </summary>
        public void LookAtAim(ProceduralFrame frame, float wholeBodyWeight, float dt)
        {
            if (_aimRaise <= 0.001f)
            {
                _headLookWeight = -1f;
                _headSide.Reset();
                _headTurn.Reset();
                return;
            }

            ProceduralBodySettings body = frame.Body;
            Transform head = frame.Rig.Head;
            float weight = HeadLookWeight(frame, dt);
            Vector3 look = frame.AimDirection(head.position, AimPointOrAhead(frame));
            float side = _headSide.Side;
            float yaw = _headSide.Keep(Vector3.SignedAngle(frame.Root.forward, Flatten(look), Vector3.up), frame.Motion.YawRate);
            bool changedSide = ChangedSide(side, _headSide.Side) && Mathf.Abs(yaw) > body.MaxHeadLookYaw;
            yaw = _headTurn.Step(Mathf.Clamp(yaw, -body.MaxHeadLookYaw, body.MaxHeadLookYaw), changedSide, ChangeSideSeconds, dt);
            float pitch = Mathf.Clamp(Elevation(look), -body.MaxHeadLookPitch, body.MaxHeadLookPitch);
            Quaternion level = frame.Root.rotation * frame.Measure.HeadRootRotation;
            Quaternion target = Quaternion.AngleAxis(yaw, Vector3.up) * Quaternion.AngleAxis(-pitch, frame.Root.right) * level;
            head.rotation = Quaternion.Slerp(head.rotation, target, weight * _aimBlend * (1f - wholeBodyWeight));
        }

        /// <summary>
        /// Harm's share of the look or a stance's, eased from one to the other. Once neither aims, the last share stays while the aim
        /// eases out.
        /// </summary>
        private float HeadLookWeight(ProceduralFrame frame, float dt)
        {
            ProceduralBodySettings body = frame.Body;
            bool combat = frame.Combat.Mode.IsCombat();
            if (combat || frame.Combat.FollowsAim || _headLookWeight < 0f)
            {
                float target = combat || !frame.Combat.FollowsAim ? body.HeadLookWeight : body.HarmHeadLookWeight;
                _headLookWeight = _headLookWeight < 0f
                    ? target
                    : Mathf.Lerp(_headLookWeight, target, 1f - Mathf.Exp(-body.AimBlendRate * dt));
            }

            return _headLookWeight;
        }

        private static bool ChangedSide(float before, float now) => before != 0f && before != now;

        /// <summary>
        /// The aim went round behind the body, so the torso's turn went from one limit to the other this frame
        /// (<paramref name="sideBefore"/> is the side it was on): it comes round over a moment instead.
        /// </summary>
        private void TurnTorsoToNewSide(ProceduralFrame frame, float sideBefore, float dt)
        {
            bool changed = ChangedSide(sideBefore, _torsoSide.Side) && _torsoAimsPastLimit;
            float back = _torsoTurn.Step(_torsoYaw, changed, ChangeSideSeconds, dt) - _torsoYaw;
            if (Mathf.Abs(back) > 0.001f)
            {
                frame.TurnForAim(frame.Rig.Spine, frame.Body.AimSpineShare, back, 0f);
                frame.TurnForAim(frame.Rig.Chest, 1f - frame.Body.AimSpineShare, back, 0f);
            }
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
        /// Turns the spine and chest <paramref name="weight"/> of the way toward the aim: the error of the
        /// <paramref name="muzzle"/>'s line (corrected in two passes, as the chest carries the muzzle) or else of the body's
        /// forward, its pitch by <paramref name="pitchShare"/>, capped.
        /// </summary>
        private void TurnTorsoToward(ProceduralFrame frame, Vector3 aimPoint, Transform muzzle, float pitchShare, float weight)
        {
            ProceduralBodySettings body = frame.Body;
            ProceduralRig rig = frame.Rig;
            float totalYaw = 0f;
            float totalPitch = 0f;
            for (int pass = 0; pass < (muzzle != null ? 2 : 1); pass++)
            {
                Vector3 origin = muzzle != null ? BarrelAnchor(muzzle, rig.Chest.position) : rig.Chest.position;
                Vector3 reference = muzzle != null ? muzzle.forward : frame.Root.forward;
                Vector3 desired = frame.AimDirection(origin, aimPoint);
                // Taken round the side the torso already turns to, not the nearer way, which changes as the aim passes behind.
                float aimYaw = _torsoSide.Keep(Vector3.SignedAngle(frame.Root.forward, Flatten(desired), Vector3.up), frame.Motion.YawRate);
                _torsoAimsPastLimit = Mathf.Abs(aimYaw) > _maxTorsoYaw;
                float referenceYaw = Vector3.SignedAngle(frame.Root.forward, Flatten(reference), Vector3.up);
                float yawError = Mathf.Abs(referenceYaw) < 90f
                    ? aimYaw - referenceYaw
                    : Vector3.SignedAngle(Flatten(reference), Flatten(desired), Vector3.up);
                float pitchError = (Elevation(desired) - Elevation(reference)) * pitchShare;
                // Capped before the blend: capped after it, an aim past the limit got there part way through, at full speed.
                float yaw = Mathf.Lerp(totalYaw, Mathf.Clamp(totalYaw + yawError, -_maxTorsoYaw, _maxTorsoYaw), weight);
                float pitch = Mathf.Lerp(totalPitch, Mathf.Clamp(totalPitch + pitchError, -body.AimMaxPitch, body.AimMaxPitch), weight);
                frame.TurnForAim(rig.Spine, body.AimSpineShare, yaw - totalYaw, pitch - totalPitch);
                frame.TurnForAim(rig.Chest, 1f - body.AimSpineShare, yaw - totalYaw, pitch - totalPitch);
                totalYaw = yaw;
                totalPitch = pitch;
            }

            _torsoYaw += totalYaw;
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
        /// on the grip and turned so the muzzle points at the aim, the support hand cupping it (unless it is busy). A gun aimed
        /// with one hand (<see cref="ProceduralCombatState.HipHold"/>) has the grip at the hip instead, out to its side, and no
        /// support hand.
        /// </summary>
        private static void PosePistol(ProceduralFrame frame, in ProceduralCombatState state, Vector3 aimPoint, float weight)
        {
            bool dual = state.DualWield;
            PoseGunArm(frame, state, aimPoint, weight, state.WeaponInLeftHand, state.Muzzle, dual, null);
            if (dual)
            {
                // The second gun in the other hand, the same hold on its own side (rolled as the first is, mirrored), aimed at the same point.
                PoseGunArm(frame, state, aimPoint, weight, !state.WeaponInLeftHand, state.OffHandMuzzle, true, state.Muzzle);
            }
        }

        /// <summary>
        /// One gun arm out to its grip: <paramref name="left"/> is its side, <paramref name="muzzle"/> the gun it aims.
        /// <paramref name="dual"/>: another gun is held in the other hand (the grips spread to each side by <see cref="ProceduralBodySettings.DualHandSide"/>, and no support hand cups).
        /// <paramref name="rolledAs"/>: the first gun's muzzle, for the second gun's arm: the hand turns until its gun is the first
        /// one mirrored across the body (the hand's own pose before it would leave the second gun rolled differently from the first),
        /// then aims.
        /// </summary>
        private static void PoseGunArm(ProceduralFrame frame, in ProceduralCombatState state, Vector3 aimPoint, float weight, bool left,
            Transform muzzle, bool dual, Transform rolledAs)
        {
            ProceduralBodySettings body = frame.Body;
            ProceduralRig rig = frame.Rig;
            bool hip = state.HipHold;
            TwoBoneChain gunArm = left ? rig.ArmLeft : rig.ArmRight;
            Transform display = left ? rig.HoldLeft : rig.HoldRight;
            HandAxes gunAxes = left ? rig.HandAxesLeft : rig.HandAxesRight;
            float side = left ? -1f : 1f;

            Vector3 eye = rig.Neck.position;
            Vector3 aim = frame.AimDirection(eye, aimPoint);
            Vector3 toSide = Vector3.Cross(Vector3.up, aim).normalized * side;
            Vector3 grip;
            // The held gun's own hand placement over the body's dual wield settings (x out to the side, y down, z out along the aim):
            // a move from where the hand reaches the body's own grip, not added to the grip itself (the grips lie further than an arm
            // reaches, where a move of the target hardly moves the hand).
            Vector3 spread = dual ? state.DualOffset : Vector3.zero;
            Vector3 spreadMove = (toSide * spread.x) - (Vector3.up * spread.y) + (aim * spread.z);
            if (hip)
            {
                grip = eye + (aim * body.HipAimReach) - (Vector3.up * body.HipAimDrop) + (toSide * (dual ? body.DualHandSide : body.HipAimSide));
            }
            else if (dual)
            {
                grip = eye + (aim * body.DualPistolReach) - (Vector3.up * body.DualPistolDrop) + (toSide * body.DualHandSide);
            }
            else
            {
                grip = eye + (aim * body.PistolReach) - (Vector3.up * body.PistolDrop);
            }

            Quaternion upper = gunArm.Upper.localRotation;
            Quaternion lower = gunArm.Lower.localRotation;
            bool spreading = spreadMove.sqrMagnitude > 1e-8f;
            for (int i = 0; i < (spreading ? 3 : 2); i++)
            {
                Vector3 displayOffset = display != null ? display.position - gunArm.End.position : Vector3.zero;
                // Each pass starts from the stance's arm again, so the passes do not add up to more than the blend.
                gunArm.Upper.localRotation = upper;
                gunArm.Lower.localRotation = lower;
                gunArm.Solve(grip - displayOffset, frame.ElbowPole(side));
                if (i == 0 && spreading)
                {
                    // Where the arm reaches the grip, moved by the spread: the passes after go there.
                    grip = (display != null ? display.position : gunArm.End.position) + spreadMove;
                }

                gunArm.BlendFrom(upper, lower, weight);
                if (muzzle != null && rolledAs != null)
                {
                    // Reflected across the body's sagittal plane a rotation keeps its angle and flips the axis' y and z (in the body's frame).
                    Quaternion facing = frame.Root.rotation;
                    Quaternion first = Quaternion.Inverse(facing) * rolledAs.rotation;
                    Quaternion mirrored = facing * new Quaternion(first.x, -first.y, -first.z, first.w);
                    Quaternion roll = Quaternion.Slerp(Quaternion.identity, mirrored * Quaternion.Inverse(muzzle.rotation), weight);
                    gunArm.End.rotation = roll * gunArm.End.rotation;
                }

                Quaternion turn;
                if (muzzle != null)
                {
                    turn = Quaternion.FromToRotation(muzzle.forward, frame.AimDirection(BarrelAnchor(muzzle, gunArm.End.position), aimPoint));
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

            // A held item with a secondary grip places the support hand itself (GripWithOtherHand); from the hip it has none.
            if (hip || dual || state.OffHandBusy || state.SecondaryGrip != null)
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
            support.Solve(cup, frame.ElbowPole(-side), weight);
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
            arm.Solve(fist, frame.ElbowPole(side), guard);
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
            arm.Solve(grip.position, frame.ElbowPole(side), weight);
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
