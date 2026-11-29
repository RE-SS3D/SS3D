using System.Collections.Generic;
using SS3D.Systems.Entities.Humanoid.Body;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural
{
    /// <summary>
    /// Stances and aim: the key pose cross-fades with <see cref="ProceduralCombatState.Mode"/> (armed melee and the rifle
    /// are the Animator-driven Human's own held poses, with their hips moving to the stance's walking hips as the body
    /// moves), gripping arms leave the walking arm swing, the torso turns toward the aim (the rifle's muzzle onto the
    /// target), a pistol is held out on the aim line by arm IK, and the head looks at the aim point. Phase 2 of
    /// Documents/architecture/2026-11_procedural-humanoid-animation.md.
    /// </summary>
    public sealed partial class ProceduralHumanoidAnimator
    {
        /// <summary>How fast the walking poses follow a change in the direction of travel, degrees per second.</summary>
        private const float MoveAngleRate = 720f;

        private readonly Dictionary<HumanoidKeyPose, StanceMeasure> _measures = new();
        private readonly Dictionary<HumanoidKeyPose, HumanoidKeyPose[]> _movingPoses = new();
        private readonly Dictionary<HumanoidKeyPose, HumanoidKeyPose> _mirrored = new();
        private readonly Dictionary<HumanoidKeyPose, HumanoidKeyPose> _mirrorSources = new();
        private readonly List<HumanoidKeyPose> _mixPoses = new();
        private readonly List<float> _mixWeights = new();
        private readonly float[] _directionWeights = new float[HumanoidKeyPoseLibrary.MovingSuffixes.Length];
        private Vector3 _poseHipsPosition;
        private Quaternion _poseHipsRotation = Quaternion.identity;
        private float _moveAngle;
        private bool _pistolCaptured;
        private float _offArmIdleBlend;
        private ProceduralCombatState _combat;
        private string _previewPose;
        private HumanoidKeyPose _stanceFrom;
        private HumanoidKeyPose _stanceTo;
        private float _stanceBlend = 1f;
        private StanceMeasure _measure;
        private float _combatBlend;
        private float _armFreeLeft = 1f;
        private float _armFreeRight = 1f;
        private float _gripCurlLeft;
        private float _gripCurlRight;
        private float _aimBlend;
        private Vector3 _smoothedAimPoint;
        private bool _hasSmoothedAim;
        private float _pistolBlend;
        private float _meleeGuardBlend;
        private float _secondaryBlend;
        private float _primaryGripBlend;
        private float _primaryFingerBlend;
        private float _aimError;

        /// <summary>The stance, hands and aim. Set it every frame (the viewer) or whenever the game's snapshot changes.</summary>
        public ProceduralCombatState Combat
        {
            get => _combat;
            set => _combat = value;
        }

        /// <summary>
        /// Debug: a key pose name to show as authored, with every layer off (null for the live animation). The root may
        /// keep moving; the feet re-plant when the preview ends.
        /// </summary>
        public string PreviewPose
        {
            get => _previewPose;
            set => _previewPose = value;
        }

        /// <summary>The key pose the stance is in or blending toward.</summary>
        public string StanceName => _stanceTo != null ? _stanceTo.Name : null;

        /// <summary>
        /// Degrees between where the held gun's muzzle points and the aim point after this frame's aim (the rifle
        /// correction and the pistol grip); negative when there is no gun or no aim to measure.
        /// </summary>
        public float AimErrorDegrees => _aimError;

        private float StanceWeight => SmoothStep(0f, 1f, _stanceBlend);

        /// <summary>Measures the key poses again (after the library's poses were captured or replaced).</summary>
        public void RefreshPoses()
        {
            _measures.Clear();
            _movingPoses.Clear();
            _mirrored.Clear();
            _mirrorSources.Clear();
        }

        /// <summary>A captured (right-handed) stance mirrored for a weapon in the left hand, made once and kept.</summary>
        private HumanoidKeyPose MirroredPose(HumanoidKeyPose pose)
        {
            if (!_mirrored.TryGetValue(pose, out HumanoidKeyPose mirrored))
            {
                mirrored = _rig.Mirror(pose, pose.Name + " (left hand)");
                _mirrored[pose] = mirrored;
                _mirrorSources[mirrored] = pose;
            }

            return mirrored;
        }

        /// <summary>
        /// Writes the stance's key pose: the cross-fade between the two stances, each carried toward its walking poses
        /// as the body moves (the Animator's held upper body shifts over its walk and strafe clips), mixed by the
        /// direction of travel. A stance without walking poses keeps its own; a missing direction uses the forward one.
        /// </summary>
        private void ApplyStancePose(float dt)
        {
            Vector3 local = Quaternion.Inverse(transform.rotation) * _velocity;
            if (new Vector2(local.x, local.z).sqrMagnitude > 0.01f)
            {
                // Smoothed, so reversing a strafe passes through the poses between instead of snapping across.
                _moveAngle = Mathf.MoveTowardsAngle(_moveAngle, Mathf.Atan2(local.x, local.z) * Mathf.Rad2Deg, MoveAngleRate * dt);
            }

            // Between the two neighbouring directions (45° apart), as the Animator's strafe blend tree has a clip for each.
            int count = _directionWeights.Length;
            float sector = Mathf.Repeat(_moveAngle, 360f) / (360f / count);
            int below = Mathf.FloorToInt(sector) % count;
            float toward = sector - Mathf.Floor(sector);
            System.Array.Clear(_directionWeights, 0, count);
            _directionWeights[below] = 1f - toward;
            _directionWeights[(below + 1) % count] += toward;

            _mixPoses.Clear();
            _mixWeights.Clear();
            float stance = StanceWeight;
            AddStanceToMix(_stanceFrom, 1f - stance);
            AddStanceToMix(_stanceTo, stance);
            _rig.ApplyPoseMix(_mixPoses, _mixWeights, out _poseHipsPosition, out _poseHipsRotation);
            MixInjuredStance();

            // A pistol with the off hand busy: that arm leaves the two-handed pose for the standing one (the game's
            // Off Hand layer holds it there).
            if (_offArmIdleBlend > 0.001f)
            {
                _rig.BlendArmToward(_stance, !_combat.WeaponInLeftHand, _offArmIdleBlend);
            }
        }

        private void AddStanceToMix(HumanoidKeyPose stance, float weight)
        {
            if (stance == null || weight <= 0f)
            {
                return;
            }

            _movingPoses.TryGetValue(stance, out HumanoidKeyPose[] moving);
            _mixPoses.Add(stance);
            _mixWeights.Add(weight * (1f - _moveBlend));
            if (_moveBlend <= 0f)
            {
                return;
            }

            // Walking and running by the gait's run blend; a missing pose falls back to walking, then forward, then
            // the stance itself.
            int count = _directionWeights.Length;
            float run = _gaitGenerator.RunBlend;
            HumanoidKeyPose forward = moving?[(int)MoveDirection.Forward] ?? stance;
            for (int d = 0; d < count; d++)
            {
                float share = weight * _moveBlend * _directionWeights[d];
                if (share <= 0f)
                {
                    continue;
                }

                HumanoidKeyPose walking = moving?[d] ?? forward;
                HumanoidKeyPose running = moving?[count + d] ?? walking;
                _mixPoses.Add(walking);
                _mixWeights.Add(share * (1f - run));
                _mixPoses.Add(running);
                _mixWeights.Add(share * run);
            }
        }

        private bool TryShowPreviewPose()
        {
            if (string.IsNullOrEmpty(_previewPose) || _poseLibrary == null || !_poseLibrary.TryGet(_previewPose, out HumanoidKeyPose pose))
            {
                return false;
            }

            _rig.ApplyPose(pose);
            // The body was not walked while it held the pose: re-plant the feet under it when the preview ends.
            _hasLastRoot = false;
            return true;
        }

        /// <summary>Picks the key pose for the combat state, cross-fades toward it, and eases the arms in or out of the swing.</summary>
        private void UpdateStance(float dt)
        {
            HumanoidKeyPose target = PoseFor(_combat);
            if (target != _stanceTo)
            {
                _stanceFrom = _stanceTo;
                _stanceTo = target;
                _stanceBlend = 0f;
            }

            float rate = dt / Mathf.Max(0.01f, _body.StanceBlendSeconds);
            _stanceBlend = Mathf.MoveTowards(_stanceBlend, 1f, rate);
            _measure = StanceMeasure.Lerp(MeasurePose(_stanceFrom), MeasurePose(_stanceTo), StanceWeight);
            _gaitGenerator.SetIdleStance(_measure.Left.AnkleRoot, _measure.Right.AnkleRoot);

            bool combat = _combat.Mode.IsCombat();
            bool pistol = _combat.Mode == HumanoidCombatMode.Ranged && _combat.PistolHold;
            bool weaponLeft = _combat.WeaponInLeftHand;
            // A captured pistol stance holds the gun in its pose and aims it with the torso, as the rifle does; without
            // one the arms reach out to a grip on the aim line from the standing pose.
            _pistolCaptured = pistol && _stanceTo != _stance;
            bool meleeWeapon = _combat.Mode == HumanoidCombatMode.Melee && _combat.ArmHold == ArmHoldPose.Weapon;
            // An armed stance holds both arms in its pose, as the Animator's upper-body layer does; fists keep some swing.
            float freeWeapon = _combat.Mode switch
            {
                HumanoidCombatMode.Melee => meleeWeapon ? 0f : _body.MeleeArmFreedom,
                HumanoidCombatMode.Ranged => 0f,
                _ => 1f,
            };
            float freeOther = _combat.Mode switch
            {
                HumanoidCombatMode.Melee => meleeWeapon ? 0f : _body.MeleeArmFreedom,
                HumanoidCombatMode.Ranged => pistol && _combat.OffHandBusy ? 1f : 0f,
                _ => 1f,
            };
            bool offArmIdle = _pistolCaptured && _combat.OffHandBusy;

            // A pistol and a melee weapon close the hand round the grip; the rifle pose already holds its rifle.
            float gripWeapon = _combat.Mode == HumanoidCombatMode.Melee || pistol ? _body.GripFingerCurl : 0f;
            float gripOther = pistol && !_combat.OffHandBusy ? _body.GripFingerCurl * 0.7f : 0f;

            _combatBlend = Mathf.MoveTowards(_combatBlend, combat ? 1f : 0f, rate);
            _armFreeLeft = Mathf.MoveTowards(_armFreeLeft, weaponLeft ? freeWeapon : freeOther, rate);
            _armFreeRight = Mathf.MoveTowards(_armFreeRight, weaponLeft ? freeOther : freeWeapon, rate);
            _gripCurlLeft = Mathf.MoveTowards(_gripCurlLeft, weaponLeft ? gripWeapon : gripOther, rate * _body.GripFingerCurl);
            _gripCurlRight = Mathf.MoveTowards(_gripCurlRight, weaponLeft ? gripOther : gripWeapon, rate * _body.GripFingerCurl);
            _pistolBlend = Mathf.MoveTowards(_pistolBlend, pistol && !_pistolCaptured ? 1f : 0f, rate);
            _offArmIdleBlend = Mathf.MoveTowards(_offArmIdleBlend, offArmIdle ? 1f : 0f, rate);
            if (_offArmIdleBlend > 0.001f)
            {
                // That arm hangs (and swings) from the standing pose's hang.
                StanceMeasure standing = MeasurePose(_stance);
                if (weaponLeft)
                {
                    _measure.ArmHangRight = Mathf.LerpAngle(_measure.ArmHangRight, standing.ArmHangRight, _offArmIdleBlend);
                }
                else
                {
                    _measure.ArmHangLeft = Mathf.LerpAngle(_measure.ArmHangLeft, standing.ArmHangLeft, _offArmIdleBlend);
                }
            }
            _meleeGuardBlend = Mathf.MoveTowards(_meleeGuardBlend, _combat.Mode == HumanoidCombatMode.Melee && !meleeWeapon ? 1f : 0f, rate);
            _secondaryBlend = Mathf.MoveTowards(_secondaryBlend, combat && _combat.SecondaryGrip != null ? 1f : 0f, rate);
            _primaryGripBlend = Mathf.MoveTowards(_primaryGripBlend, combat && _combat.PrimaryGrip != null ? 1f : 0f, rate);
            _primaryFingerBlend = Mathf.MoveTowards(_primaryFingerBlend, combat && _combat.PrimaryFingers != null ? 1f : 0f, rate);
        }

        private HumanoidKeyPose PoseFor(ProceduralCombatState state)
        {
            // The armed stances are captured right-handed; a weapon in the left hand holds them mirrored.
            string armedName = state.Mode switch
            {
                HumanoidCombatMode.Melee when state.ArmHold == ArmHoldPose.Weapon => _body.MeleeWeaponPose,
                HumanoidCombatMode.Ranged => state.PistolHold ? _body.PistolPose : _body.RiflePose,
                _ => null,
            };
            if (armedName != null && _poseLibrary.TryGet(armedName, out HumanoidKeyPose armed))
            {
                return state.WeaponInLeftHand ? MirroredPose(armed) : armed;
            }

            string poseName = state.Mode == HumanoidCombatMode.Melee ? _body.MeleePose : _stancePose;
            return _poseLibrary.TryGet(poseName, out HumanoidKeyPose pose) ? pose : _stance;
        }

        /// <summary>The stance pose's feet, hips, head and arm hang in root space (measured once per pose, then cached).</summary>
        private StanceMeasure MeasurePose(HumanoidKeyPose pose)
        {
            if (pose == null)
            {
                pose = _stance;
            }

            if (_measures.TryGetValue(pose, out StanceMeasure measure))
            {
                return measure;
            }

            // Walking poses by direction, then running poses by direction. A mirrored stance takes its source's, mirrored,
            // from the opposite side (walking right left-handed is walking left right-handed, mirrored).
            int directions = HumanoidKeyPoseLibrary.MovingSuffixes.Length;
            HumanoidKeyPose[] moving = new HumanoidKeyPose[directions * 2];
            bool mirrored = _mirrorSources.TryGetValue(pose, out HumanoidKeyPose source);
            bool hasMoving = false;
            for (int i = 0; i < moving.Length; i++)
            {
                int direction = i % directions;
                bool running = i >= directions;
                if (mirrored)
                {
                    int opposite = (directions - direction) % directions;
                    if (_poseLibrary.TryGetMoving(source, (MoveDirection)opposite, running, out HumanoidKeyPose sourceMoving))
                    {
                        moving[i] = MirroredPose(sourceMoving);
                    }
                }
                else if (_poseLibrary != null)
                {
                    _poseLibrary.TryGetMoving(pose, (MoveDirection)direction, running, out moving[i]);
                }

                hasMoving |= moving[i] != null;
            }

            _movingPoses[pose] = hasMoving ? moving : null;

            // Writing the pose here is harmless: the caller applies this frame's pose afterwards. After the walking poses:
            // mirroring them writes the rig too.
            _rig.ApplyPose(pose);
            measure = new StanceMeasure
            {
                Left = FootGeometry.Measure(_rig, _rig.LegLeft.End, _rig.ToesLeft, _body.HeelBack),
                Right = FootGeometry.Measure(_rig, _rig.LegRight.End, _rig.ToesRight, _body.HeelBack),
                HipsPosition = pose.HipsPosition * _rig.BodyScale,
                HipsRotation = pose.HipsRotation,
                HeadRootRotation = _rig.ToRootSpace(_rig.Head.rotation),
                PelvisYaw = AcrossYaw(_rig.LegLeft.Upper, _rig.LegRight.Upper),
                ShoulderYaw = AcrossYaw(_rig.ArmLeft.Upper, _rig.ArmRight.Upper),
                ArmHangLeft = HangAngle(_rig.ArmLeft),
                ArmHangRight = HangAngle(_rig.ArmRight),
            };
            _measures[pose] = measure;
            return measure;
        }

        /// <summary>
        /// Turns the spine and chest toward the aim, as the game corrects the Animator: the error is measured on this
        /// frame's fresh pose (so nothing accumulates), split into yaw about up and pitch about the body's right, capped,
        /// and shared between spine and chest. With a rifle the error is the muzzle's, corrected in two passes (the
        /// muzzle moves as the chest turns), so the gun stays on target through the gait's bob and sway; only the aim
        /// point is smoothed, not the correction. Then a pistol is held out on the aim line.
        /// </summary>
        private void ApplyAim(float dt)
        {
            bool combat = _combat.Mode.IsCombat();
            _aimBlend = Mathf.MoveTowards(_aimBlend, combat && _combat.HasAimPoint ? 1f : 0f, dt * _body.AimBlendRate);
            _aimError = -1f;
            Vector3 target = _combat.HasAimPoint ? _combat.AimPoint : _rig.Neck.position + (transform.forward * 5f);
            if (!_hasSmoothedAim)
            {
                _smoothedAimPoint = target;
                _hasSmoothedAim = true;
            }
            else
            {
                _smoothedAimPoint = Vector3.Lerp(_smoothedAimPoint, target, 1f - Mathf.Exp(-_body.AimSmoothing * dt));
            }

            Vector3 aimPoint = _smoothedAimPoint;
            // A swing holds the arms (no guard) and the torso turns back from the aim while it plays (the head keeps looking).
            float guard = _meleeGuardBlend * (1f - ActionOwnership);
            if (guard > 0.001f)
            {
                PoseMeleeGuard(guard);
            }

            // The muzzle aims the torso for a rifle, and for any gun the body places (its hands follow the gun). An action
            // holds the arms and carries the gun with them (a throw), so the muzzle stops steering the torso while it plays.
            bool rifle = _combat.Mode == HumanoidCombatMode.Ranged && _combat.Muzzle != null
                && (!_combat.PistolHold || _pistolCaptured || _combat.PrimaryGrip != null);
            float holding = 1f - ActionOwnership;
            float torsoAim = _aimBlend * (1f - _swingAimAside) * (rifle ? holding : 1f);
            if (torsoAim > 0.001f)
            {
                float pitchShare = _combat.Mode == HumanoidCombatMode.Melee ? _body.MeleePitchShare
                    : _combat.PistolHold && !_pistolCaptured ? _body.PistolPitchShare : 1f;
                float totalYaw = 0f;
                float totalPitch = 0f;
                for (int pass = 0; pass < (rifle ? 2 : 1); pass++)
                {
                    Vector3 origin = rifle ? _combat.Muzzle.position : _rig.Chest.position;
                    Vector3 reference = rifle ? _combat.Muzzle.forward : transform.forward;
                    Vector3 desired = AimDirection(origin, aimPoint);
                    float yawError = Vector3.SignedAngle(Flatten(reference), Flatten(desired), Vector3.up);
                    float pitchError = (Elevation(desired) - Elevation(reference)) * pitchShare;
                    float yaw = Mathf.Clamp(totalYaw + (yawError * torsoAim), -_body.AimMaxYaw, _body.AimMaxYaw);
                    float pitch = Mathf.Clamp(totalPitch + (pitchError * torsoAim), -_body.AimMaxPitch, _body.AimMaxPitch);
                    TurnForAim(_rig.Spine, _body.AimSpineShare, yaw - totalYaw, pitch - totalPitch);
                    TurnForAim(_rig.Chest, 1f - _body.AimSpineShare, yaw - totalYaw, pitch - totalPitch);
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
            if (pistolPose > 0.001f && _combat.PrimaryGrip == null)
            {
                PosePistol(aimPoint, pistolPose);
            }

            bool weaponLeft = _combat.WeaponInLeftHand;
            float primaryGrip = _primaryGripBlend * holding;
            if (primaryGrip > 0.001f && _combat.PrimaryGrip != null)
            {
                GripWithOtherHand(weaponLeft ? _rig.ArmLeft : _rig.ArmRight, weaponLeft ? -1f : 1f, _combat.PrimaryGrip, primaryGrip);
            }

            float secondaryGrip = _secondaryBlend * holding;
            if (secondaryGrip > 0.001f && _combat.SecondaryGrip != null)
            {
                GripWithOtherHand(weaponLeft ? _rig.ArmRight : _rig.ArmLeft, weaponLeft ? 1f : -1f, _combat.SecondaryGrip, secondaryGrip);
            }

            if (_primaryFingerBlend > 0.001f && _combat.PrimaryFingers != null)
            {
                ShapeFingers(weaponLeft, _combat.PrimaryFingers, _primaryFingerBlend);
            }

            if (secondaryGrip > 0.001f && _combat.SecondaryFingers != null)
            {
                ShapeFingers(!weaponLeft, _combat.SecondaryFingers, secondaryGrip);
            }

            if (_combat.Muzzle != null && _combat.Mode == HumanoidCombatMode.Ranged)
            {
                _aimError = Vector3.Angle(_combat.Muzzle.forward, AimDirection(_combat.Muzzle.position, target));
            }
        }

        private void TurnForAim(Transform bone, float share, float yaw, float pitch)
        {
            // Unity turns +Z toward -Y for a positive angle about +X, so pitching up is negative.
            bone.rotation = Quaternion.AngleAxis(yaw * share, Vector3.up)
                * Quaternion.AngleAxis(-pitch * share, transform.right)
                * bone.rotation;
        }

        /// <summary>
        /// Both arms out to a grip on the aim line, a little below the eyes: the gun hand solved so its item display sits
        /// on the grip and turned so the muzzle points at the aim, the support hand cupping it (unless it is busy).
        /// </summary>
        private void PosePistol(Vector3 aimPoint, float weight)
        {
            bool left = _combat.WeaponInLeftHand;
            TwoBoneChain gunArm = left ? _rig.ArmLeft : _rig.ArmRight;
            Transform display = left ? _rig.HoldLeft : _rig.HoldRight;
            HandAxes gunAxes = left ? _rig.HandAxesLeft : _rig.HandAxesRight;
            float side = left ? -1f : 1f;

            Vector3 eye = _rig.Neck.position;
            Vector3 aim = AimDirection(eye, aimPoint);
            Vector3 grip = eye + (aim * _body.PistolReach) - (Vector3.up * _body.PistolDrop);
            Vector3 handStart = gunArm.End.position;
            for (int i = 0; i < 2; i++)
            {
                Vector3 displayOffset = display != null ? display.position - gunArm.End.position : Vector3.zero;
                gunArm.Solve(Vector3.Lerp(handStart, grip - displayOffset, weight), ElbowPole(side));
                Quaternion turn;
                if (_combat.Muzzle != null)
                {
                    turn = Quaternion.FromToRotation(_combat.Muzzle.forward, AimDirection(_combat.Muzzle.position, aimPoint));
                }
                else if (gunAxes.IsValid)
                {
                    turn = gunAxes.TurnToward(gunArm.End, aim, -transform.right * side);
                }
                else
                {
                    break;
                }

                gunArm.End.rotation = Quaternion.Slerp(Quaternion.identity, turn, weight) * gunArm.End.rotation;
            }

            // A held item with a secondary grip places the support hand itself (GripWithOtherHand).
            if (_combat.OffHandBusy || _combat.SecondaryGrip != null)
            {
                return;
            }

            TwoBoneChain support = left ? _rig.ArmRight : _rig.ArmLeft;
            HandAxes supportAxes = left ? _rig.HandAxesRight : _rig.HandAxesLeft;
            Vector3 offset = _body.SupportHandOffset;
            Vector3 cup = gunArm.End.position
                + (transform.right * (-side * offset.x))
                + (Vector3.up * offset.y)
                + (aim * offset.z);
            support.Solve(Vector3.Lerp(support.End.position, cup, weight), ElbowPole(-side));
            if (supportAxes.IsValid)
            {
                // Fingers along the aim, turned in across the grip; palm toward the gun hand.
                Vector3 fingers = (aim + (transform.right * (side * 0.6f))).normalized;
                Quaternion turn = supportAxes.TurnToward(support.End, fingers, transform.right * side);
                support.End.rotation = Quaternion.Slerp(Quaternion.identity, turn, weight) * support.End.rotation;
            }
        }

        /// <summary>
        /// The unarmed melee guard, done before the torso turns for the aim (which then carries the arms along): both
        /// fists come up in front of the body. An armed stance's arms are its captured pose.
        /// </summary>
        private void PoseMeleeGuard(float guard)
        {
            GuardFist(_rig.ArmLeft, -1f, guard);
            GuardFist(_rig.ArmRight, 1f, guard);
        }

        private void GuardFist(TwoBoneChain arm, float side, float guard)
        {
            Vector3 fist = ShoulderPoint(arm, side, _body.MeleeGuardOffset);
            arm.Solve(Vector3.Lerp(arm.End.position, fist, guard), ElbowPole(side));
        }

        /// <summary>A point from an arm's shoulder joint: <paramref name="offset"/> is out to <paramref name="side"/>, up, forward.</summary>
        private Vector3 ShoulderPoint(TwoBoneChain arm, float side, Vector3 offset)
        {
            return arm.Upper.position
                + (transform.right * (side * offset.x))
                + (Vector3.up * offset.y)
                + (transform.forward * offset.z);
        }

        /// <summary>A hand reaches a grip on the item by IK and takes its rotation.</summary>
        private void GripWithOtherHand(TwoBoneChain arm, float side, Transform grip, float weight)
        {
            arm.Solve(Vector3.Lerp(arm.End.position, grip.position, weight), ElbowPole(side));
            arm.End.rotation = Quaternion.Slerp(arm.End.rotation, grip.rotation, weight);
        }

        /// <summary>
        /// A gripping hand's fingers: from the captured grip base (or the pose's fingers), each finger curls toward the
        /// palm at every joint and spreads at the knuckle by its <see cref="FingerShape"/>.
        /// </summary>
        private void ShapeFingers(bool left, HandShape shape, float weight)
        {
            Transform[][] fingers = left ? _rig.GripFingersLeft : _rig.GripFingersRight;
            HandAxes axes = left ? _rig.HandAxesLeft : _rig.HandAxesRight;
            if (fingers == null || !axes.IsValid)
            {
                return;
            }

            Transform hand = left ? _rig.ArmLeft.End : _rig.ArmRight.End;
            Quaternion[] gripBase = left ? _combat.GripBaseLeft : _combat.GripBaseRight;
            if (gripBase != null && gripBase.Length == HeldItemPoseLibrary.GripBaseJoints)
            {
                for (int f = 0; f < fingers.Length; f++)
                {
                    for (int j = 0; j < fingers[f].Length; j++)
                    {
                        Transform joint = fingers[f][j];
                        joint.localRotation = Quaternion.Slerp(joint.localRotation, gripBase[(f * 3) + j], weight);
                    }
                }
            }

            Vector3 palm = hand.rotation * axes.Palm;
            Vector3 thumbSide = (fingers[1][0].position - fingers[3][0].position).normalized;
            for (int f = 0; f < fingers.Length; f++)
            {
                Transform[] joints = fingers[f];
                FingerShape finger = shape[f];
                Vector3 direction = (joints[2].position - joints[0].position).normalized;

                // Spread about the palm normal: index, middle and thumb toward the thumb side, the ring away from it.
                Vector3 away = f == 3 ? -thumbSide : thumbSide;
                float spreadSign = Mathf.Sign(Vector3.Dot(Vector3.Cross(palm, direction), away));
                joints[0].rotation = Quaternion.AngleAxis(finger.Spread * spreadSign * weight, palm) * joints[0].rotation;

                // Curl toward the palm: about (finger x palm), so it does not depend on how bent the base already is.
                direction = (joints[2].position - joints[0].position).normalized;
                Vector3 curlAxis = Vector3.Cross(direction, palm);
                if (curlAxis.sqrMagnitude < 1e-6f)
                {
                    continue;
                }

                for (int j = 0; j < joints.Length; j++)
                {
                    joints[j].rotation = Quaternion.AngleAxis(finger.JointCurl(j) * weight, curlAxis) * joints[j].rotation;
                }
            }
        }

        /// <summary>Elbows bend down and out (<paramref name="side"/> +1 for the right arm).</summary>
        private Vector3 ElbowPole(float side)
        {
            return (-Vector3.up + (transform.right * (side * 0.7f)) - (transform.forward * 0.2f)).normalized;
        }

        /// <summary>The head turns toward the aim point, after it has been stabilised.</summary>
        private void LookAtAim()
        {
            if (_aimBlend <= 0.001f)
            {
                return;
            }

            Vector3 look = AimDirection(_rig.Head.position, AimPointOrAhead());
            float yaw = Mathf.Clamp(Vector3.SignedAngle(transform.forward, Flatten(look), Vector3.up), -_body.MaxHeadLookYaw, _body.MaxHeadLookYaw);
            float pitch = Mathf.Clamp(Elevation(look), -_body.MaxHeadLookPitch, _body.MaxHeadLookPitch);
            Quaternion level = transform.rotation * _measure.HeadRootRotation;
            Quaternion target = Quaternion.AngleAxis(yaw, Vector3.up) * Quaternion.AngleAxis(-pitch, transform.right) * level;
            _rig.Head.rotation = Quaternion.Slerp(_rig.Head.rotation, target, _body.HeadLookWeight * _aimBlend * (1f - WholeBodyWeight));
        }

        private Vector3 AimPointOrAhead()
        {
            if (_hasSmoothedAim)
            {
                return _smoothedAimPoint;
            }

            return _combat.HasAimPoint ? _combat.AimPoint : _rig.Neck.position + (transform.forward * 5f);
        }

        private Vector3 AimDirection(Vector3 from, Vector3 aimPoint)
        {
            Vector3 toTarget = aimPoint - from;
            return toTarget.magnitude < _body.MinAimDistance ? transform.forward : toTarget.normalized;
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

        private void DrawAimDebug()
        {
            if (!_combat.Mode.IsCombat() || !_combat.HasAimPoint)
            {
                return;
            }

            ProceduralDebugLines.Cross(_combat.AimPoint, 0.08f, Color.magenta);
            if (_combat.Muzzle != null)
            {
                Vector3 muzzle = _combat.Muzzle.position;
                float reach = Vector3.Distance(muzzle, _combat.AimPoint);
                ProceduralDebugLines.Add(muzzle, muzzle + (_combat.Muzzle.forward * reach), Color.red);
            }
        }

        /// <summary>A stance pose's measurements in root space; blended while the stance changes.</summary>
        private struct StanceMeasure
        {
            public FootGeometry Left;
            public FootGeometry Right;
            public Vector3 HipsPosition;
            public Quaternion HipsRotation;
            public Quaternion HeadRootRotation;
            public float PelvisYaw;
            public float ShoulderYaw;
            public float ArmHangLeft;
            public float ArmHangRight;

            public static StanceMeasure Lerp(StanceMeasure a, StanceMeasure b, float t)
            {
                return new StanceMeasure
                {
                    Left = FootGeometry.Lerp(a.Left, b.Left, t),
                    Right = FootGeometry.Lerp(a.Right, b.Right, t),
                    HipsPosition = Vector3.Lerp(a.HipsPosition, b.HipsPosition, t),
                    HipsRotation = Quaternion.Slerp(a.HipsRotation, b.HipsRotation, t),
                    HeadRootRotation = Quaternion.Slerp(a.HeadRootRotation, b.HeadRootRotation, t),
                    PelvisYaw = Mathf.LerpAngle(a.PelvisYaw, b.PelvisYaw, t),
                    ShoulderYaw = Mathf.LerpAngle(a.ShoulderYaw, b.ShoulderYaw, t),
                    ArmHangLeft = Mathf.LerpAngle(a.ArmHangLeft, b.ArmHangLeft, t),
                    ArmHangRight = Mathf.LerpAngle(a.ArmHangRight, b.ArmHangRight, t),
                };
            }
        }
    }
}
