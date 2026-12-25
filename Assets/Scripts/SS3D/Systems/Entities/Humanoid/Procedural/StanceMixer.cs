using System.Collections.Generic;
using SS3D.Systems.Entities.Humanoid.Body;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural
{
    /// <summary>
    /// The stance: the key pose cross-fades with <see cref="ProceduralCombatState.Mode"/> (armed melee and the rifle are the
    /// Animator-driven Human's own held poses, with their hips moving to the stance's walking hips as the body moves), the
    /// Injured stance mixes in under it while the body limps, and each pose's feet, hips, head and arm hang are measured
    /// once. It also says what the stance holds: how far into a combat stance the body is, which arms still swing and how far
    /// each hand closes. Phase 2 of Documents/architecture/2026-11_procedural-humanoid-animation.md.
    /// </summary>
    internal sealed class StanceMixer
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
        private HumanoidKeyPoseLibrary _library;
        private string _standingName;
        private HumanoidKeyPose _standing;
        private Vector3 _poseHipsPosition;
        private Quaternion _poseHipsRotation = Quaternion.identity;
        private float _moveAngle;
        private bool _pistolCaptured;
        /// <summary>What the cross-fade comes from: one stance, or the mix that showed when a fade was interrupted, and each one's share.</summary>
        private readonly List<HumanoidKeyPose> _fromPoses = new();
        private readonly List<float> _fromShares = new();
        private StanceMeasure _measureFrom;
        /// <summary>The stances' measure this frame, before the limp's own goes on top.</summary>
        private StanceMeasure _measure;
        private HumanoidKeyPose _stanceTo;
        private float _stanceBlend = 1f;
        private float _combatBlend;
        private float _armFreeLeft = 1f;
        private float _armFreeRight = 1f;
        private float _gripCurlLeft;
        private float _gripCurlRight;
        private Quaternion[] _upperBodyKeep;
        private float _injuredHipsShift;
        private readonly LocomotionCycle _walkCycle = new();
        private readonly LocomotionCycle _runCycle = new();
        private float _walkCycleWeight;
        private float _runCycleWeight;
        private float _cycleShare;

        /// <summary>The standing stance's key pose; null until it is read from the library.</summary>
        public HumanoidKeyPose Standing => _standing;

        /// <summary>The key pose the stance is in or blending toward.</summary>
        public HumanoidKeyPose Target => _stanceTo;

        /// <summary>The mixed stance pose's hips this frame, in root space.</summary>
        public Vector3 PoseHipsPosition => _poseHipsPosition;

        public Quaternion PoseHipsRotation => _poseHipsRotation;

        /// <summary>How far the hips come forward for the Injured stance's walking poses, metres.</summary>
        public float InjuredHipsShift => _injuredHipsShift;

        /// <summary>How far into a combat stance the body is, 0 to 1.</summary>
        public float CombatBlend => _combatBlend;

        /// <summary>How much the left arm joins the walking swing, 0 (the stance holds it) to 1.</summary>
        public float ArmFreeLeft => _armFreeLeft;

        public float ArmFreeRight => _armFreeRight;

        /// <summary>How far the left hand closes round a grip, degrees at each joint.</summary>
        public float GripCurlLeft => _gripCurlLeft;

        public float GripCurlRight => _gripCurlRight;

        /// <summary>The pistol is held in a captured stance pose, aimed with the torso, rather than reached out by IK.</summary>
        public bool PistolCaptured => _pistolCaptured;

        /// <summary>
        /// How much of the moving pose is a baked walk or run cycle this frame, 0 to 1, apart from how far into the walk the
        /// body is: the share the procedural arms, lean and hip motion give way to.
        /// </summary>
        public float CycleShare => _cycleShare;

        private float StanceWeight => ProceduralMath.SmoothStep(0f, 1f, _stanceBlend);

        /// <summary>The library the stances come from and the name of the standing one in it.</summary>
        public void Use(HumanoidKeyPoseLibrary library, string standingName)
        {
            _library = library;
            _standingName = standingName;
        }

        /// <summary>The standing stance is to be read from the library again.</summary>
        public void Invalidate() => _standing = null;

        /// <summary>Reads the standing stance from the library; false when it has none.</summary>
        public bool TryReadStanding()
        {
            return _library != null && _library.TryGet(_standingName, out _standing);
        }

        /// <summary>Puts the body straight into the standing stance, every pose measured afresh; returns its measures.</summary>
        public StanceMeasure Restart(ProceduralFrame frame)
        {
            RefreshPoses();
            _fromPoses.Clear();
            _fromShares.Clear();
            _stanceTo = _standing;
            _stanceBlend = 1f;
            _measure = Measure(frame, _standing);
            return _measure;
        }

        /// <summary>Measures the key poses again (after the library's poses were captured or replaced).</summary>
        public void RefreshPoses()
        {
            _measures.Clear();
            _movingPoses.Clear();
            _mirrored.Clear();
            _mirrorSources.Clear();
            _walkCycle.Invalidate();
            _runCycle.Invalidate();
        }

        /// <summary>Picks the key pose for the combat state, cross-fades toward it, and eases the arms in or out of the swing.</summary>
        public void Update(ProceduralFrame frame, float dt)
        {
            ProceduralCombatState state = frame.Combat;
            ProceduralBodySettings body = frame.Body;
            HumanoidKeyPose target = PoseFor(frame);
            if (target != _stanceTo)
            {
                FadeFromShown();
                _stanceTo = target;
                _stanceBlend = 0f;
            }

            float rate = dt / Mathf.Max(0.01f, body.StanceBlendSeconds);
            _stanceBlend = Mathf.MoveTowards(_stanceBlend, 1f, rate);
            // Settled in a stance (almost every frame of almost every body), there is nothing to blend.
            float blend = StanceWeight;
            _measure = blend >= 1f
                ? Measure(frame, _stanceTo)
                : StanceMeasure.Lerp(_measureFrom, Measure(frame, _stanceTo), blend);
            frame.Measure = _measure;
            frame.Gait.SetIdleStance(frame.Measure.Left.AnkleRoot, frame.Measure.Right.AnkleRoot);

            bool combat = state.Mode.IsCombat();
            bool pistol = state.PistolStance;
            // A gun aimed from the hip with one hand stays in the standing stance: its arm is reached out to the hip by IK, and
            // the other arm is the body's own.
            bool hip = state.HipHold;
            bool weaponLeft = state.WeaponInLeftHand;
            // A captured pistol stance holds the gun in its pose and aims it with the torso, as the rifle does; without
            // one the arms reach out to a grip on the aim line from the standing pose.
            _pistolCaptured = pistol && !IsStanding(_stanceTo);
            bool meleeWeapon = state.Mode == HumanoidCombatMode.Melee && state.ArmHold == ArmHoldPose.Weapon;
            // An armed stance holds both arms in its pose, as the Animator's upper-body layer does; fists keep some swing.
            float freeWeapon = state.Mode switch
            {
                HumanoidCombatMode.Melee => meleeWeapon ? 0f : body.MeleeArmFreedom,
                // The gun arm of a pistol that hangs from the hand (held out in one hand, or anchored to the hand) keeps some of the
                // body's own motion (the walking swing, the idle arm) by the setting: a rifle's arms are held by its pose and its
                // grips, and so are those of a pistol placed from the chest or the body (its hand reaches the grip on it).
                HumanoidCombatMode.Ranged => pistol && state.PrimaryGrip == null ? body.PistolArmFreedom : 0f,
                _ => 1f,
            };
            float freeOther = state.Mode switch
            {
                HumanoidCombatMode.Melee => meleeWeapon ? 0f : body.MeleeArmFreedom,
                // The other hand of a pistol that does not hold it, and of a gun aimed with one hand, is the body's own.
                HumanoidCombatMode.Ranged => hip || (pistol && state.OffHandBusy) ? 1f : 0f,
                _ => 1f,
            };

            // A pistol, a gun from the hip and a melee weapon close the hand round the grip; the rifle pose already holds its rifle.
            float gripWeapon = state.Mode == HumanoidCombatMode.Melee || pistol || hip ? body.GripFingerCurl : 0f;
            // The other hand cups the pistol it is on, and closes round the second gun of a dual wield.
            float gripOther = pistol && !state.OffHandBusy ? body.GripFingerCurl * 0.7f : state.DualWield ? body.GripFingerCurl : 0f;

            _combatBlend = Mathf.MoveTowards(_combatBlend, combat ? 1f : 0f, rate);
            _armFreeLeft = Mathf.MoveTowards(_armFreeLeft, weaponLeft ? freeWeapon : freeOther, rate);
            _armFreeRight = Mathf.MoveTowards(_armFreeRight, weaponLeft ? freeOther : freeWeapon, rate);
            _gripCurlLeft = Mathf.MoveTowards(_gripCurlLeft, weaponLeft ? gripWeapon : gripOther, rate * body.GripFingerCurl);
            _gripCurlRight = Mathf.MoveTowards(_gripCurlRight, weaponLeft ? gripOther : gripWeapon, rate * body.GripFingerCurl);
        }

        /// <summary>
        /// The next cross-fade starts from the mix the body shows now, not from the stance it was on its way to: a stance changed
        /// again before it settled (a quick tap of the aim) would jump there first.
        /// </summary>
        private void FadeFromShown()
        {
            float shown = StanceWeight;
            if (shown >= 1f)
            {
                _fromPoses.Clear();
                _fromShares.Clear();
            }

            for (int i = 0; i < _fromShares.Count; i++)
            {
                _fromShares[i] *= 1f - shown;
            }

            int index = _fromPoses.IndexOf(_stanceTo);
            if (index >= 0)
            {
                _fromShares[index] += shown;
            }
            else
            {
                _fromPoses.Add(_stanceTo);
                _fromShares.Add(shown);
            }

            _measureFrom = _measure;
        }

        /// <summary>
        /// Writes the stance's key pose: the cross-fade between the two stances, each carried toward its walking poses
        /// as the body moves (the Animator's held upper body shifts over its walk and strafe clips), mixed by the
        /// direction of travel. A stance without walking poses keeps its own; a missing direction uses the forward one.
        /// The Injured stance takes <paramref name="injuredBlend"/> of the mix.
        /// </summary>
        public void Apply(ProceduralFrame frame, float injuredBlend, float dt)
        {
            Vector3 local = Quaternion.Inverse(frame.Root.rotation) * frame.Motion.Velocity;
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

            // The baked walk and run go under the Peaceful stance's walking and running shares; a combat stance moves in its
            // own captured poses.
            float moveBlend = frame.Blends.MoveBlend;
            float run = frame.Gait.RunBlend;
            _walkCycleWeight = FollowCycle(frame, _walkCycle, frame.Body.WalkCycleAction, frame.Body.WalkCycleWeight, moveBlend * (1f - run), dt);
            _runCycleWeight = FollowCycle(frame, _runCycle, frame.Body.RunCycleAction, frame.Body.RunCycleWeight, moveBlend * run, dt);
            _cycleShare = 0f;

            _mixPoses.Clear();
            _mixWeights.Clear();
            float stance = StanceWeight;
            for (int i = 0; stance < 1f && i < _fromPoses.Count; i++)
            {
                AddToMix(frame, _fromPoses[i], (1f - stance) * _fromShares[i]);
            }

            AddToMix(frame, _stanceTo, stance);
            frame.Rig.ApplyPoseMix(_mixPoses, _mixWeights, out _poseHipsPosition, out _poseHipsRotation);
            bool injured = MixInjured(frame, injuredBlend);
            _cycleShare = moveBlend > 0f ? _cycleShare / moveBlend * (injured ? 1f - injuredBlend : 1f) : 0f;
        }

        /// <summary>
        /// Reads a cycle and moves it on with the gait; returns how much of its share of the stance it takes. It jumps to the
        /// gait's phase while <paramref name="showing"/> (how much of the pose is walking or running) is too small to see.
        /// </summary>
        private float FollowCycle(ProceduralFrame frame, LocomotionCycle cycle, string actionName, float weight, float showing, float dt)
        {
            cycle.Use(frame.ActionLibrary, actionName);
            float share = cycle.Ready ? Mathf.Clamp01(weight) * (1f - _combatBlend) : 0f;
            cycle.Follow(frame.Gait, showing < 0.05f || share <= 0f, dt);
            return share;
        }

        /// <summary>An Injured stance pose, mirrored for a left limp (the twin's clips limp on the right leg); null when not captured.</summary>
        public HumanoidKeyPose InjuredPose(ProceduralFrame frame, string poseName)
        {
            if (string.IsNullOrEmpty(poseName) || _library == null || !_library.TryGet(poseName, out HumanoidKeyPose pose))
            {
                return null;
            }

            return frame.State.LimpSide == LimpSide.Left ? Mirrored(frame.Rig, pose) : pose;
        }

        /// <summary>The stance pose's feet, hips, head and arm hang in root space (measured once per pose, then cached).</summary>
        public StanceMeasure Measure(ProceduralFrame frame, HumanoidKeyPose pose)
        {
            if (pose == null)
            {
                pose = _standing;
            }

            if (_measures.TryGetValue(pose, out StanceMeasure measure))
            {
                return measure;
            }

            ProceduralRig rig = frame.Rig;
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
                    if (_library.TryGetMoving(source, (MoveDirection)opposite, running, out HumanoidKeyPose sourceMoving))
                    {
                        moving[i] = Mirrored(rig, sourceMoving);
                    }
                }
                else if (_library != null)
                {
                    _library.TryGetMoving(pose, (MoveDirection)direction, running, out moving[i]);
                }

                hasMoving |= moving[i] != null;
            }

            _movingPoses[pose] = hasMoving ? moving : null;

            // Writing the pose here is harmless: the caller applies this frame's pose afterwards. After the walking poses:
            // mirroring them writes the rig too.
            rig.ApplyPose(pose);
            measure = new StanceMeasure
            {
                Left = FootGeometry.Measure(rig, rig.LegLeft.End, rig.ToesLeft, frame.Body.HeelBack),
                Right = FootGeometry.Measure(rig, rig.LegRight.End, rig.ToesRight, frame.Body.HeelBack),
                HipsPosition = pose.HipsPosition * rig.BodyScale,
                HipsRotation = pose.HipsRotation,
                HeadRootRotation = rig.ToRootSpace(rig.Head.rotation),
                PelvisYaw = rig.AcrossYaw(rig.LegLeft.Upper, rig.LegRight.Upper),
                ShoulderYaw = rig.AcrossYaw(rig.ArmLeft.Upper, rig.ArmRight.Upper),
                ArmHangLeft = HangAngle(rig, rig.ArmLeft),
                ArmHangRight = HangAngle(rig, rig.ArmRight),
            };
            _measures[pose] = measure;
            return measure;
        }

        /// <summary>How far an upper arm hangs forward of plumb in the root's frame, degrees.</summary>
        private static float HangAngle(ProceduralRig rig, TwoBoneChain arm)
        {
            Vector3 down = rig.ToRootSpace(arm.Lower.position) - rig.ToRootSpace(arm.Upper.position);
            return Mathf.Atan2(down.z, -down.y) * Mathf.Rad2Deg;
        }

        /// <summary>A captured (right-handed) stance mirrored for a weapon in the left hand, made once and kept.</summary>
        private HumanoidKeyPose Mirrored(ProceduralRig rig, HumanoidKeyPose pose)
        {
            if (!_mirrored.TryGetValue(pose, out HumanoidKeyPose mirrored))
            {
                mirrored = rig.Mirror(pose, pose.Name + " (left hand)");
                _mirrored[pose] = mirrored;
                _mirrorSources[mirrored] = pose;
            }

            return mirrored;
        }

        private HumanoidKeyPose PoseFor(ProceduralFrame frame)
        {
            ProceduralCombatState state = frame.Combat;
            // The armed stances are captured right-handed; a weapon in the left hand holds them mirrored.
            string armedName = state.Mode switch
            {
                HumanoidCombatMode.Melee when state.ArmHold == ArmHoldPose.Weapon => frame.Body.MeleeWeaponPose,
                // From the hip, and a pistol in one hand, the body stands as it does unarmed: the gun arm is reached out by the aim
                // (a captured pistol pose holds both arms, the other one cupping the grip).
                HumanoidCombatMode.Ranged when state.HipHold || state.PistolOneHanded => null,
                HumanoidCombatMode.Ranged => state.PistolHold ? frame.Body.PistolPose : frame.Body.RiflePose,
                _ => null,
            };
            if (armedName != null && _library.TryGet(armedName, out HumanoidKeyPose armed))
            {
                return state.WeaponInLeftHand ? Mirrored(frame.Rig, armed) : armed;
            }

            string poseName = state.Mode == HumanoidCombatMode.Melee ? frame.Body.MeleePose : _standingName;
            HumanoidKeyPose unarmed = _library.TryGet(poseName, out HumanoidKeyPose pose) ? pose : _standing;

            // A gun in one hand (from the hip, or a pistol held out) stands in the unarmed stance, which is not its own mirror (the
            // idle was captured with the hips, the torso and the arms a little off the centre line): a gun in the left hand takes it
            // mirrored, as the armed stances above are, so a left-handed hold is the right-handed one mirrored and not the same body
            // with the other arm out.
            if (state.Mode == HumanoidCombatMode.Ranged && state.GunInOneHand && state.WeaponInLeftHand && unarmed != null)
            {
                return Mirrored(frame.Rig, unarmed);
            }

            return unarmed;
        }

        /// <summary>The pose is the standing stance, or the standing stance mirrored (what a gun in the left hand stands in).</summary>
        private bool IsStanding(HumanoidKeyPose pose)
        {
            return pose == _standing || (pose != null && _mirrorSources.TryGetValue(pose, out HumanoidKeyPose source) && source == _standing);
        }

        private void AddToMix(ProceduralFrame frame, HumanoidKeyPose stance, float weight)
        {
            if (stance == null || weight <= 0f)
            {
                return;
            }

            float moveBlend = frame.Blends.MoveBlend;
            _movingPoses.TryGetValue(stance, out HumanoidKeyPose[] moving);
            _mixPoses.Add(stance);
            _mixWeights.Add(weight * (1f - moveBlend));
            if (moveBlend <= 0f)
            {
                return;
            }

            // Walking and running by the gait's run blend; a missing pose falls back to walking, then forward, then
            // the stance itself.
            int count = _directionWeights.Length;
            float run = frame.Gait.RunBlend;
            HumanoidKeyPose forward = moving?[(int)MoveDirection.Forward] ?? stance;
            // The standing stance walks and runs partly in the baked cycles, which go forward: less of them the further the
            // body moves off its forward, none sideways or back.
            float walkCycle = stance == _standing ? _walkCycleWeight : 0f;
            float runCycle = stance == _standing ? _runCycleWeight : 0f;
            for (int d = 0; d < count; d++)
            {
                float share = weight * moveBlend * _directionWeights[d];
                if (share <= 0f)
                {
                    continue;
                }

                HumanoidKeyPose walking = moving?[d] ?? forward;
                HumanoidKeyPose running = moving?[count + d] ?? walking;
                float walkShare = share * (1f - run);
                float runShare = share * run;
                float ahead = walkCycle > 0f || runCycle > 0f ? Mathf.Max(0f, Mathf.Cos(d * (2f * Mathf.PI / count))) : 0f;
                float walkCycleShare = walkShare * walkCycle * ahead;
                float runCycleShare = runShare * runCycle * ahead;
                _mixPoses.Add(walking);
                _mixWeights.Add(walkShare - walkCycleShare);
                _mixPoses.Add(running);
                _mixWeights.Add(runShare - runCycleShare);
                if (walkCycleShare > 0f)
                {
                    _walkCycle.AddTo(_mixPoses, _mixWeights, walkCycleShare);
                }

                if (runCycleShare > 0f)
                {
                    _runCycle.AddTo(_mixPoses, _mixWeights, runCycleShare);
                }

                _cycleShare += walkCycleShare + runCycleShare;
            }
        }

        /// <summary>
        /// Within the stance pose: carries the mix toward the Injured stance (its idle by severity, its walking and running
        /// poses by direction), then gives a combat stance back its upper body. False when there is no Injured stance to mix.
        /// </summary>
        private bool MixInjured(ProceduralFrame frame, float injuredBlend)
        {
            HumanoidKeyPose injured = injuredBlend > 0.001f ? InjuredPose(frame, frame.Body.InjuredPose) : null;
            if (injured == null)
            {
                _injuredHipsShift = 0f;
                return false;
            }

            float keepUpper = _combatBlend;
            if (keepUpper > 0.001f)
            {
                frame.Bones.Ensure(frame.Rig);
                Transform[] upper = frame.Bones.Upper;
                if (_upperBodyKeep == null || _upperBodyKeep.Length != upper.Length)
                {
                    _upperBodyKeep = new Quaternion[upper.Length];
                }

                for (int b = 0; b < upper.Length; b++)
                {
                    _upperBodyKeep[b] = upper[b].localRotation;
                }
            }

            for (int i = 0; i < _mixWeights.Count; i++)
            {
                _mixWeights[i] *= 1f - injuredBlend;
            }

            int first = _mixPoses.Count;
            AddToMix(frame, injured, injuredBlend);
            int afterWalking = _mixPoses.Count;

            // The twin's injured walking clips carry their feet about 10 cm behind the root, where the gait centres its steps on
            // it: the hips come forward by that much, so they keep the clip's place over the feet (otherwise the leading foot is
            // out of reach and the hips sink to reach it).
            _injuredHipsShift = 0f;
            for (int i = first + 1; i < afterWalking; i++)
            {
                StanceMeasure walking = Measure(frame, _mixPoses[i]);
                _injuredHipsShift -= _mixWeights[i] * (walking.Left.AnkleRoot.z + walking.Right.AnkleRoot.z) * 0.5f;
            }

            HumanoidKeyPose stumble = InjuredPose(frame, frame.Body.InjuredStumblePose);
            float stumbleShare = LimpModel.StumbleShare(frame.State.InjuredLeg);
            if (stumble != null && stumbleShare > 0f && afterWalking > first && _mixPoses[first] == injured)
            {
                // The standing share goes to the stumble idle by severity; the walking poses stay the Injured stance's.
                float standing = _mixWeights[first];
                _mixWeights[first] = standing * (1f - stumbleShare);
                _mixPoses.Add(stumble);
                _mixWeights.Add(standing * stumbleShare);
            }

            frame.Rig.ApplyPoseMix(_mixPoses, _mixWeights, out _poseHipsPosition, out _poseHipsRotation);
            if (keepUpper > 0.001f)
            {
                Transform[] upper = frame.Bones.Upper;
                for (int b = 0; b < upper.Length; b++)
                {
                    upper[b].localRotation = Quaternion.Slerp(upper[b].localRotation, _upperBodyKeep[b], keepUpper);
                }
            }

            return true;
        }
    }
}
