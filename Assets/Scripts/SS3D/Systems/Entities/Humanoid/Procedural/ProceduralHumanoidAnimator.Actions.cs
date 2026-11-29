using System.Collections.Generic;
using SS3D.Systems.Entities.Humanoid.Body;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural
{
    /// <summary>
    /// Actions: a one-shot captured from the Animator-driven Human's clip (<see cref="HumanoidAction"/>), started each time
    /// <see cref="ProceduralCombatState.ActionSequence"/> changes. An upper-body action replaces the stance on the spine,
    /// chest, shoulders, arms and hands while the legs keep walking, as the Animator's Upper Body layer does. It blends in
    /// from a snapshot of those bones and back out to the stance over the Animator's own transition times, and the latest
    /// action wins. A swing's windup is stretched to the weapon's (<see cref="ActionClock"/>), the torso's turn toward the
    /// aim steps aside while it plays, and the arm pulls the weapon's striking end toward the target. A throw plays at
    /// clip speed and turns the spine and chest toward its target, as the game's throw twist does. Left-handed, the
    /// right-handed capture plays mirrored. An interaction's standing reach is an upper-body action that turns the torso as a
    /// throw does; a floor bend is a whole-body action, replacing every bone (the hips too) over whatever the body did, and
    /// leaving for the walk as soon as the body moves. The held loops (kneel, wall work) are whole-body too, held while the
    /// state asks for them. At contact an interaction's hand is carried onto its target, the torso leaning to help.
    /// Phase 3 of Documents/architecture/2026-11_procedural-humanoid-animation.md.
    /// </summary>
    public sealed partial class ProceduralHumanoidAnimator
    {
        [SerializeField] private HumanoidActionLibrary _actionLibrary;

        private readonly Dictionary<(HumanoidAction, bool), PreparedAction> _preparedActions = new();
        private Transform[] _upperBodyBones;
        private Quaternion[] _actionSnapshot;
        private Quaternion[] _actionOutput;
        private PreparedAction _action;
        private ProceduralAction _actionKind;
        private float _actionTime;
        private float _actionWindupRate = 1f;
        private float _actionWeight;
        private float _actionSnapshotWeight;
        private float _actionOwnershipAtStart;
        private float _swingAimAside;
        private int _actionSequence;
        private bool _actionSequenceSeen;
        private bool _actionPassedMark;
        private float _actionStartTime = float.NegativeInfinity;
        private float _actionMarkTime = float.NegativeInfinity;
        private bool _actionHasTargetYaw;
        private float _actionTargetYaw;
        private float _throwTwistBlend;
        private float _throwTwistApplied;
        private Vector3 _strikeTipRoot;
        private bool _hasStrikeTip;
        private bool _actionMovedOut;
        // A stagger cut the action off: it blends out quickly.
        private bool _actionCutOff;
        private Vector3 _reachHandRoot;
        private bool _hasReachHand;
        // A standing reach's contact pose on the torso: the spine's and chest's local turns there and the hand off the chest
        // (in the chest's frame), and the spine's and chest's local turns the action wrote this frame.
        private Quaternion _reachSpineLocal = Quaternion.identity;
        private Quaternion _reachChestLocal = Quaternion.identity;
        private Vector3 _reachHandOffChest;
        private Quaternion _actionSpineLocal = Quaternion.identity;
        private Quaternion _actionChestLocal = Quaternion.identity;

        // Whole-body actions and loops: every bone below the hips, the last frame's final pose (a whole-body action blends
        // in from it) and the snapshot taken when one starts.
        private Transform[] _wholeBodyBones;
        private Quaternion[] _finalPose;
        private Quaternion[] _wholeSnapshot;
        private Vector3 _finalHipsPosition;
        private Quaternion _finalHipsRotation = Quaternion.identity;
        private Vector3 _finalHipsWorldPosition;
        private Quaternion _finalHipsWorldRotation = Quaternion.identity;
        // World space: a body that turns to its target as the action starts (the facing hold snaps the root) turns over
        // the blend rather than in one frame.
        private Vector3 _wholeSnapshotHipsPosition;
        private Quaternion _wholeSnapshotHipsRotation = Quaternion.identity;
        private bool _hasFinalPose;

        private PreparedAction _loop;
        private float _loopTime;
        private float _loopWeight;

        // When the playing (or last) action passed each of its marks (Time.time; negative infinity before it has).
        private const int MaxTimedMarks = 8;
        private readonly float[] _markTimes = new float[MaxTimedMarks];
        private HumanoidAction _markedAction;

        public HumanoidActionLibrary ActionLibrary => _actionLibrary;

        /// <summary>The playing action's name (its Animator state), or null.</summary>
        public string ActionName => _action?.Source.Name;

        /// <summary>The playing action's time, seconds at natural speed (the windup runs faster or slower in real time).</summary>
        public float ActionTime => _actionTime;

        /// <summary>The windup's playback rate of the playing (or last) action.</summary>
        public float ActionWindupRate => _actionWindupRate;

        /// <summary>How much of the upper body the action holds now (0 with none, 1 once blended in).</summary>
        public float ActionWeight => ActionOwnership;

        /// <summary>When the playing (or last) action's clock started (<see cref="Time.time"/>).</summary>
        public float ActionStartTime => _actionStartTime;

        /// <summary>
        /// When the playing (or last) action passed its timing mark (a swing's strike, a throw's release), or negative
        /// infinity before it has.
        /// </summary>
        public float ActionMarkTime => _actionMarkTime;

        /// <summary>
        /// When the playing (or last) action passed its mark named <paramref name="markName"/> (<see cref="Time.time"/>); false
        /// when it has no such mark or has not passed it yet. Covers every mark (the reload's six), not only the main one.
        /// </summary>
        public bool TryGetMarkTime(string markName, out float time)
        {
            time = float.NegativeInfinity;
            if (_markedAction == null)
            {
                return false;
            }

            IReadOnlyList<ActionMark> marks = _markedAction.Marks;
            for (int i = 0; i < marks.Count && i < MaxTimedMarks; i++)
            {
                if (marks[i].Name == markName)
                {
                    time = _markTimes[i];
                    return !float.IsNegativeInfinity(time);
                }
            }

            return false;
        }

        /// <summary>The playing (or last) action's kind.</summary>
        public ProceduralAction ActionKind => _actionKind;

        /// <summary>The last <see cref="ProceduralCombatState.ActionSequence"/> the body has seen (and started, if it had the action).</summary>
        public int ActionSequence => _actionSequence;

        /// <summary>The throw twist on the spine and chest this frame (a throw's or a standing reach's), degrees (positive turns toward +yaw).</summary>
        public float ThrowTwist => _throwTwistApplied;

        /// <summary>The playing (or last) action holds the whole body (a floor bend).</summary>
        public bool ActionIsWholeBody => _action != null && _action.WholeBody;

        /// <summary>The held loop playing (kneel, wall work), or null.</summary>
        public string LoopName => _loop?.Source.Name;

        /// <summary>How much of the body the held loop holds now (0 to 1).</summary>
        public float LoopWeight => _loop == null ? 0f : _loopWeight;

        /// <summary>
        /// Where the playing interaction's hand would be at contact without the reach, world space (the capture's hold point on
        /// the body as it is now); false when the action reaches for nothing.
        /// </summary>
        public bool TryGetReachPrediction(out Vector3 point)
        {
            bool has = _hasReachHand && _action != null;
            point = has ? PredictedContactHand() : Vector3.zero;
            return has;
        }

        /// <summary>How far a reach carries the hand: from where the capture puts it at contact toward the target, at most <paramref name="maxReach"/>.</summary>
        public static Vector3 ReachCorrection(Vector3 predictedHand, Vector3 target, float maxReach)
        {
            return Vector3.ClampMagnitude(target - predictedHand, maxReach);
        }

        /// <summary>The reach's weight at <paramref name="time"/>: in from the start to full at contact, then out over <paramref name="recovery"/>.</summary>
        public static float ReachWeight(float time, float contact, float recovery)
        {
            return time < contact ? SmoothStep(0f, contact, time) : 1f - SmoothStep(contact, contact + recovery, time);
        }

        /// <summary>
        /// The game's throw twist target (<c>HumanoidIkController.ApplyThrowTwist</c>): what the body's facing leaves of the
        /// turn to the target, capped at <paramref name="maxTwist"/>, scaled by the blend.
        /// </summary>
        public static float ThrowTwistTarget(float bodyYaw, float targetYaw, float maxTwist, float blend)
        {
            return Mathf.Clamp(Mathf.DeltaAngle(bodyYaw, targetYaw), -maxTwist, maxTwist) * blend;
        }

        /// <summary>Sets both libraries (for bodies built at runtime) and re-reads the stance.</summary>
        public void Configure(HumanoidKeyPoseLibrary library, HumanoidActionLibrary actions)
        {
            Configure(library);
            _actionLibrary = actions;
            RefreshActions();
        }

        /// <summary>Prepares the actions again (after the library's actions were captured or replaced); stops the playing one.</summary>
        public void RefreshActions()
        {
            _preparedActions.Clear();
            _action = null;
            _overlaySource = null;
        }

        private float ActionOwnership => _action == null ? 0f : _actionWeight * Mathf.Lerp(_actionOwnershipAtStart, 1f, 1f - _actionSnapshotWeight);

        /// <summary>How much of the body a whole-body action or loop holds now: the head's stabilisation and look stand aside.</summary>
        private float WholeBodyWeight => Mathf.Max(_action != null && _action.WholeBody ? ActionOwnership : 0f, LoopWeight);

        /// <summary>Starts a new action when the sequence changes, then runs the playing one's clock and blends.</summary>
        private void UpdateAction(float dt)
        {
            if (!_actionSequenceSeen)
            {
                // What was playing before the body existed is over.
                _actionSequence = _combat.ActionSequence;
                _actionSequenceSeen = true;
            }
            else if (_combat.ActionSequence != _actionSequence)
            {
                _actionSequence = _combat.ActionSequence;
                // A staggered body has no hands (the game's capabilities): nothing starts until the stagger ends. On the floor the
                // controller's Full Body Override covers whatever the upper body would play, so nothing starts there either.
                if (!_combat.Staggered && _floorPhase == ProceduralFloorPhase.None)
                {
                    StartAction();
                }
            }

            bool swinging = false;
            if (_action != null)
            {
                HumanoidAction source = _action.Source;
                _actionTime = Mathf.Min(ActionClock.Advance(_actionTime, dt, _action.Mark, _actionWindupRate), source.Length);
                if (_action.HasMark && !_actionPassedMark && _actionTime >= _action.Mark)
                {
                    _actionPassedMark = true;
                    _actionMarkTime = Time.time;
                }

                IReadOnlyList<ActionMark> marks = source.Marks;
                for (int i = 0; i < marks.Count && i < MaxTimedMarks; i++)
                {
                    if (float.IsNegativeInfinity(_markTimes[i]) && _actionTime >= marks[i].Time)
                    {
                        _markTimes[i] = Time.time;
                    }
                }

                _actionSnapshotWeight = Mathf.MoveTowards(_actionSnapshotWeight, 0f, dt / Mathf.Max(0.001f, source.BlendInSeconds));
                bool leaving = _actionTime >= source.BlendOutStart;
                float blendOut = source.BlendOutSeconds;
                // A floor bend leaves for the walk at once when the body moves, as the controller's exit on Speed does.
                _actionMovedOut |= _action.WholeBody && !leaving && _velocity.magnitude > _body.WholeBodyMoveExitSpeed;
                if (_actionMovedOut)
                {
                    leaving = true;
                    blendOut = Mathf.Min(blendOut, _body.WholeBodyMoveExitSeconds);
                }

                if (_actionCutOff)
                {
                    leaving = true;
                    blendOut = Mathf.Min(blendOut, _body.StaggerCutSeconds);
                }

                if (leaving)
                {
                    _actionWeight = Mathf.MoveTowards(_actionWeight, 0f, dt / Mathf.Max(0.001f, blendOut));
                }

                swinging = _actionKind == ProceduralAction.Swing && !leaving;
                if (_actionWeight <= 0f)
                {
                    _action = null;
                }
            }

            _swingAimAside = Mathf.MoveTowards(_swingAimAside, swinging ? 1f : 0f, dt * _body.SwingAimStepAsideRate);
            UpdateLoop(dt);
        }

        /// <summary>
        /// The held loop the state asks for (kneel, wall work): blends in over its blend time from whatever the body is doing,
        /// plays round and round, and blends back out when the state lets go, as the controller's loop transitions do.
        /// </summary>
        private void UpdateLoop(float dt)
        {
            // The game holds a loop only while the body is on its feet in Locomotion, so a stagger lets go of it.
            string wanted = _combat.Staggered ? null
                : _combat.Kneeling ? LoopStateName(InteractionAnimation.Kneel)
                : _combat.WorkingAtWall ? LoopStateName(InteractionAnimation.WallWork)
                : null;
            HumanoidAction source = null;
            if (wanted != null && _actionLibrary != null && _actionLibrary.TryGet(wanted, out HumanoidAction found)
                && found.Keys.Count > 1 && found.Part == ActionBodyPart.Loop)
            {
                source = found;
            }

            if (source != null)
            {
                if (_loop == null || _loop.Source != source)
                {
                    EnsureBones();
                    if (_loop == null || _loopWeight <= 0f)
                    {
                        _loopTime = 0f;
                    }

                    // The loops are not mirrored (the controller mirrors only the one-shots).
                    _loop = Prepare(source, false);
                }

                _loopWeight = Mathf.MoveTowards(_loopWeight, 1f, dt / Mathf.Max(0.001f, source.BlendInSeconds));
            }
            else if (_loop != null)
            {
                _loopWeight = Mathf.MoveTowards(_loopWeight, 0f, dt / Mathf.Max(0.001f, _loop.Source.BlendOutSeconds));
                if (_loopWeight <= 0f)
                {
                    _loop = null;
                }
            }

            if (_loop != null)
            {
                // The curve wraps its time into the cycle; keep the clock there so it never loses precision.
                _loopTime = Mathf.Repeat(_loopTime + dt, Mathf.Max(0.001f, _loop.Source.Length));
            }
        }

        private static string LoopStateName(int clip)
        {
            return InteractionAnimation.TryGetClip(clip, out InteractionAnimation.Clip entry) ? entry.StateName : null;
        }

        private void StartAction()
        {
            BeginAction(FindAction(_combat.Action, _combat.ActionVariant), _combat.WeaponInLeftHand, _combat.Action);
        }

        /// <summary>Starts <paramref name="source"/> (mirrored for the left side) as a <paramref name="kind"/> action.</summary>
        private void BeginAction(HumanoidAction source, bool mirrored, ProceduralAction kind)
        {
            if (source == null || source.Keys.Count == 0 || source.Part == ActionBodyPart.Loop || _floorPhase != ProceduralFloorPhase.None)
            {
                // The loops are held by the state, not started; a body on the floor starts nothing.
                return;
            }

            EnsureBones();
            float ownership = ActionOwnership;
            PreparedAction prepared = Prepare(source, mirrored);
            if (prepared.WholeBody)
            {
                // A whole-body action blends in from the whole pose the body last showed.
                System.Array.Copy(_finalPose, _wholeSnapshot, _finalPose.Length);
                _wholeSnapshotHipsPosition = _finalHipsWorldPosition;
                _wholeSnapshotHipsRotation = _finalHipsWorldRotation;
            }
            else
            {
                System.Array.Copy(_actionOutput, _actionSnapshot, _actionOutput.Length);
            }

            _action = prepared;
            _actionKind = kind;
            _actionOwnershipAtStart = ownership;
            _actionSnapshotWeight = prepared.WholeBody && !_hasFinalPose ? 0f : 1f;
            _actionWeight = 1f;
            _actionTime = 0f;
            _actionMovedOut = false;
            _actionCutOff = false;
            // Only a swing's windup stretches (to the weapon's); a throw plays at clip speed, as the game's do.
            bool swing = _actionKind == ProceduralAction.Swing;
            _actionWindupRate = swing && prepared.HasMark ? ActionClock.WindupRate(prepared.Mark, _combat.ActionWindup) : 1f;
            _actionPassedMark = false;
            // This frame advances the clock by a whole frame, as the Animator does on the frame its trigger is set.
            _actionStartTime = Time.time - Time.deltaTime;
            _actionMarkTime = float.NegativeInfinity;
            _markedAction = source;
            for (int i = 0; i < MaxTimedMarks; i++)
            {
                _markTimes[i] = float.NegativeInfinity;
            }

            if (_actionKind == ProceduralAction.Throw || _actionKind == ProceduralAction.Interact)
            {
                // The game fixes the throw's (or interaction's) yaw when it starts: from the feet to the target.
                Vector3 heading = _combat.HasActionTarget ? _combat.ActionTarget - transform.position : Vector3.zero;
                heading.y = 0f;
                _actionHasTargetYaw = heading.sqrMagnitude > 0.0001f;
                _actionTargetYaw = _actionHasTargetYaw ? Quaternion.LookRotation(heading).eulerAngles.y : transform.eulerAngles.y;
            }

            _hasStrikeTip = false;
            _hasReachHand = false;
            if (swing)
            {
                PredictStrikeTip();
            }
            else if (_actionKind == ProceduralAction.Interact)
            {
                PredictReachHand();
            }
        }

        private HumanoidAction FindAction(ProceduralAction kind, byte variant)
        {
            if (_actionLibrary == null)
            {
                return null;
            }

            string actionName = kind switch
            {
                ProceduralAction.Swing when MeleeSwingAnimation.TryGetSwing(variant, out MeleeSwingAnimation.Swing swing) => swing.StateName,
                ProceduralAction.Throw when ThrowAnimation.TryGetClip(variant, out ThrowAnimation.Clip clip) => clip.StateName,
                ProceduralAction.Interact when InteractionAnimation.TryGetClip(variant, out InteractionAnimation.Clip entry) => entry.StateName,
                // The controller's reload transition needs the Ranged stance; the pistol has no reload clip.
                ProceduralAction.Reload when _combat.Mode == HumanoidCombatMode.Ranged && !_combat.PistolHold => ReloadActionName,
                _ => null,
            };
            return actionName != null && _actionLibrary.TryGet(actionName, out HumanoidAction action) ? action : null;
        }

        /// <summary>An action's curve (mirrored for the left hand) and where each of its bones is on the body, made once and kept.</summary>
        private PreparedAction Prepare(HumanoidAction source, bool mirrored)
        {
            if (_preparedActions.TryGetValue((source, mirrored), out PreparedAction prepared))
            {
                return prepared;
            }

            IReadOnlyList<HumanoidKeyPose> poses = source.KeyPoses;
            if (mirrored)
            {
                // Writes the rig; this frame's pose is applied afterwards.
                HumanoidKeyPose[] flipped = new HumanoidKeyPose[poses.Count];
                for (int i = 0; i < flipped.Length; i++)
                {
                    flipped[i] = _rig.Mirror(poses[i], poses[i].Name + " (left hand)");
                }

                poses = flipped;
            }

            ActionCurve curve = new(source.KeyTimes(), poses, source.Part == ActionBodyPart.Loop);
            Dictionary<string, int> channelOf = new();
            for (int c = 0; c < curve.BoneCount; c++)
            {
                channelOf.TryAdd(curve.BoneNames[c], c);
            }

            // The action's timing mark: a swing's strike, a throw's release, an interaction's contact.
            bool hasMark = source.TryGetMark(HumanoidAction.StrikeMark, out float mark)
                || source.TryGetMark(HumanoidAction.ReleaseMark, out mark)
                || source.TryGetMark(HumanoidAction.ContactMark, out mark);
            prepared = new PreparedAction
            {
                Source = source,
                Curve = curve,
                Channels = Channels(_upperBodyBones, channelOf),
                WholeChannels = Channels(_wholeBodyBones, channelOf),
                RigMap = _rig.BoneMap(curve.BoneNames),
                WholeBody = source.Part != ActionBodyPart.UpperBody,
                Scratch = new Quaternion[curve.BoneCount],
                Mirrored = mirrored,
                HasMark = hasMark,
                Mark = hasMark ? mark : 0f,
            };
            _preparedActions[(source, mirrored)] = prepared;
            return prepared;
        }

        /// <summary>Each bone's channel in an action's curve (-1: the action does not hold it).</summary>
        private static int[] Channels(Transform[] bones, Dictionary<string, int> channelOf)
        {
            int[] channels = new int[bones.Length];
            for (int b = 0; b < channels.Length; b++)
            {
                channels[b] = channelOf.TryGetValue(bones[b].name, out int channel) ? channel : -1;
            }

            return channels;
        }

        private void EnsureBones()
        {
            if (_upperBodyBones != null)
            {
                return;
            }

            _upperBodyBones = _rig.UpperBodyBones();
            _actionSnapshot = new Quaternion[_upperBodyBones.Length];
            _actionOutput = new Quaternion[_upperBodyBones.Length];
            for (int b = 0; b < _upperBodyBones.Length; b++)
            {
                _actionOutput[b] = _upperBodyBones[b].localRotation;
            }

            _wholeBodyBones = _rig.WholeBodyBones();
            _finalPose = new Quaternion[_wholeBodyBones.Length];
            _wholeSnapshot = new Quaternion[_wholeBodyBones.Length];
        }

        /// <summary>
        /// Writes the playing action over the stance on the upper body: the action's pose, blending in from the snapshot
        /// and out to the stance. Keeps what it wrote, the snapshot for the next action.
        /// </summary>
        private void ApplyActionPose()
        {
            EnsureBones();
            if (_action == null || _action.WholeBody)
            {
                // A whole-body action is written over everything later (ApplyWholeBodyPose).
                for (int b = 0; b < _upperBodyBones.Length; b++)
                {
                    _actionOutput[b] = _upperBodyBones[b].localRotation;
                }

                return;
            }

            Quaternion[] pose = _action.Scratch;
            _action.Curve.Evaluate(_actionTime, pose, out _, out _);
            int[] channels = _action.Channels;
            for (int b = 0; b < _upperBodyBones.Length; b++)
            {
                Transform bone = _upperBodyBones[b];
                Quaternion stance = bone.localRotation;
                Quaternion rotation = channels[b] >= 0 ? pose[channels[b]] : stance;
                if (_actionSnapshotWeight > 0f)
                {
                    rotation = Quaternion.Slerp(rotation, _actionSnapshot[b], _actionSnapshotWeight);
                }

                if (_actionWeight < 1f)
                {
                    rotation = Quaternion.Slerp(stance, rotation, _actionWeight);
                }

                bone.localRotation = rotation;
                _actionOutput[b] = rotation;
            }

            _actionSpineLocal = _rig.Spine.localRotation;
            _actionChestLocal = _rig.Chest.localRotation;
        }

        /// <summary>
        /// Writes the whole-body action (a floor bend) and then the held loop over everything the body did this frame, each by
        /// its weight: every bone below the hips by its local rotation and the hips by their root-space pose. A whole-body
        /// action blends in from the pose the body last showed (its hips where they were in the world, so a body that turns
        /// to its target as the action starts turns over the blend); a loop blends in from the body's pose as it goes on
        /// moving, as the controller's crossfades do.
        /// </summary>
        private void ApplyWholeBodyPose()
        {
            float floor = _smoothedFloorY - transform.position.y;
            if (_action != null && _action.WholeBody)
            {
                _action.Curve.Evaluate(_actionTime, _action.Scratch, out Vector3 hipsPosition, out Quaternion hipsRotation);
                hipsPosition *= _rig.BodyScale;
                BlendWholeBody(_action, hipsPosition + (Vector3.up * floor), hipsRotation, _actionSnapshotWeight, _actionWeight);
            }

            if (_loop != null && _loopWeight > 0f)
            {
                _loop.Curve.Evaluate(_loopTime, _loop.Scratch, out Vector3 hipsPosition, out Quaternion hipsRotation);
                hipsPosition *= _rig.BodyScale;
                BlendWholeBody(_loop, hipsPosition + (Vector3.up * floor), hipsRotation, 0f, _loopWeight);
            }
        }

        /// <summary>One whole-body pose (in the action's scratch, its hips in root space) over the body's, with the snapshot's share.</summary>
        private void BlendWholeBody(PreparedAction action, Vector3 hipsPosition, Quaternion hipsRotation, float snapshotWeight, float weight)
        {
            Quaternion[] pose = action.Scratch;
            int[] channels = action.WholeChannels;
            for (int b = 0; b < _wholeBodyBones.Length; b++)
            {
                Transform bone = _wholeBodyBones[b];
                Quaternion current = bone.localRotation;
                Quaternion rotation = channels[b] >= 0 ? pose[channels[b]] : current;
                if (snapshotWeight > 0f)
                {
                    rotation = Quaternion.Slerp(rotation, _wholeSnapshot[b], snapshotWeight);
                }

                bone.localRotation = weight < 1f ? Quaternion.Slerp(current, rotation, weight) : rotation;
            }

            if (snapshotWeight > 0f)
            {
                hipsPosition = Vector3.Lerp(hipsPosition, _rig.ToRootSpace(_wholeSnapshotHipsPosition), snapshotWeight);
                hipsRotation = Quaternion.Slerp(hipsRotation, _rig.ToRootSpace(_wholeSnapshotHipsRotation), snapshotWeight);
            }

            if (weight < 1f)
            {
                hipsPosition = Vector3.Lerp(_rig.ToRootSpace(_rig.Hips.position), hipsPosition, weight);
                hipsRotation = Quaternion.Slerp(_rig.ToRootSpace(_rig.Hips.rotation), hipsRotation, weight);
            }

            _rig.Hips.SetPositionAndRotation(transform.position + (transform.rotation * hipsPosition), transform.rotation * hipsRotation);
        }

        /// <summary>At the end of the frame: the whole pose the body shows, for the next whole-body action to blend in from.</summary>
        private void RecordFinalPose()
        {
            EnsureBones();
            for (int b = 0; b < _wholeBodyBones.Length; b++)
            {
                _finalPose[b] = _wholeBodyBones[b].localRotation;
            }

            _finalHipsPosition = _rig.ToRootSpace(_rig.Hips.position);
            _finalHipsRotation = _rig.ToRootSpace(_rig.Hips.rotation);
            _finalHipsWorldPosition = _rig.Hips.position;
            _finalHipsWorldRotation = _rig.Hips.rotation;
            _hasFinalPose = true;
        }

        /// <summary>
        /// Where the striking end will be at contact, in root space: the action's strike pose on the upper body, on the
        /// hips the body has now (the bones still hold the last frame's pose; this frame's is written afterwards).
        /// </summary>
        private void PredictStrikeTip()
        {
            _hasStrikeTip = false;
            if (!_action.HasMark)
            {
                return;
            }

            TwoBoneChain arm = _action.Mirrored ? _rig.ArmLeft : _rig.ArmRight;
            Vector3 tipInHand = StrikeTipInHand(arm.End, _action.Mirrored);
            Quaternion[] pose = _action.Scratch;
            _action.Curve.Evaluate(_action.Mark, pose, out _, out _);
            RestoreLastHips();
            for (int b = 0; b < _upperBodyBones.Length; b++)
            {
                int channel = _action.Channels[b];
                if (channel >= 0)
                {
                    _upperBodyBones[b].localRotation = pose[channel];
                }
            }

            _strikeTipRoot = _rig.ToRootSpace(arm.End.TransformPoint(tipInHand));
            _hasStrikeTip = true;
        }

        /// <summary>
        /// Where the interaction's hand (its item display, where a held item sits) will be at contact, in root space: the
        /// action's contact pose, whole for a whole-body action (its own hips), else on the upper body over the hips the body
        /// has now, keeping the spine's and chest's turns there and the hand off the chest (<see cref="PredictedContactHand"/>).
        /// </summary>
        private void PredictReachHand()
        {
            _hasReachHand = false;
            if (!_action.HasMark || !_combat.HasActionTarget)
            {
                return;
            }

            Quaternion[] pose = _action.Scratch;
            _action.Curve.Evaluate(_action.Mark, pose, out Vector3 hipsPosition, out Quaternion hipsRotation);
            hipsPosition *= _rig.BodyScale;
            if (_action.WholeBody)
            {
                // Writes the rig; this frame's pose is applied afterwards.
                _rig.ApplyRotations(_action.RigMap, pose, hipsPosition + (Vector3.up * (_smoothedFloorY - transform.position.y)), hipsRotation);
            }
            else
            {
                RestoreLastHips();
                for (int b = 0; b < _upperBodyBones.Length; b++)
                {
                    int channel = _action.Channels[b];
                    if (channel >= 0)
                    {
                        _upperBodyBones[b].localRotation = pose[channel];
                    }
                }
            }

            TwoBoneChain arm = _action.Mirrored ? _rig.ArmLeft : _rig.ArmRight;
            Transform hold = _action.Mirrored ? _rig.HoldLeft : _rig.HoldRight;
            Vector3 hand = hold != null ? hold.position : arm.End.position;
            _reachHandRoot = _rig.ToRootSpace(hand);
            _reachSpineLocal = _rig.Spine.localRotation;
            _reachChestLocal = _rig.Chest.localRotation;
            _reachHandOffChest = Quaternion.Inverse(_rig.Chest.rotation) * (hand - _rig.Chest.position);
            _hasReachHand = true;
        }

        /// <summary>
        /// Puts the hips back where the body last showed them, for a prediction over the body's own hips: preparing a mirrored
        /// action poses the rig (its keys are mirrored on it) and leaves the hips at the last key's.
        /// </summary>
        private void RestoreLastHips()
        {
            if (_hasFinalPose)
            {
                _rig.Hips.SetPositionAndRotation(transform.position + (transform.rotation * _finalHipsPosition), transform.rotation * _finalHipsRotation);
            }
        }

        /// <summary>
        /// Where the playing interaction's hand will be at contact, world space. A whole-body action owns every bone, so its
        /// captured contact pose holds (root space). A standing reach rides on whatever the spine and chest do on top of the
        /// action (the twist toward the target, the breath, the idle sway, the walk's turns): the contact pose's chest is
        /// carried by the difference between the chest now and where the action alone puts it now, so the prediction is
        /// exact at contact but for the shoulders' breath.
        /// </summary>
        private Vector3 PredictedContactHand()
        {
            if (_action == null || _action.WholeBody)
            {
                return transform.position + (transform.rotation * _reachHandRoot);
            }

            ChestOn(_actionSpineLocal, _actionChestLocal, out Vector3 nowPosition, out Quaternion nowRotation);
            ChestOn(_reachSpineLocal, _reachChestLocal, out Vector3 contactPosition, out Quaternion contactRotation);
            Vector3 handAlone = contactPosition + (contactRotation * _reachHandOffChest);
            Quaternion carried = _rig.Chest.rotation * Quaternion.Inverse(nowRotation);
            return _rig.Chest.position + (carried * (handAlone - nowPosition));
        }

        /// <summary>Where the chest would be with the spine and chest at these local turns over the hips as they are now.</summary>
        private void ChestOn(Quaternion spineLocal, Quaternion chestLocal, out Vector3 position, out Quaternion rotation)
        {
            Transform hips = _rig.Hips;
            Quaternion spine = hips.rotation * spineLocal;
            Vector3 spinePosition = hips.TransformPoint(_rig.Spine.localPosition);
            rotation = spine * chestLocal;
            position = spinePosition + (spine * Vector3.Scale(_rig.Spine.lossyScale, _rig.Chest.localPosition));
        }

        /// <summary>
        /// From the interaction's start to contact the hand is carried from the captured path toward the target, by at most
        /// <see cref="ProceduralBodySettings.MaxReach"/>, the torso leaning from the spine to take a share of it; after contact
        /// the correction eases off. The hand keeps its turn, so what it holds moves with it.
        /// </summary>
        private void ApplyReach()
        {
            if (_action == null || !_hasReachHand || !_combat.HasActionTarget || _body.MaxReach <= 0f)
            {
                return;
            }

            float weight = ReachWeight(_actionTime, _action.Mark, _body.ReachRecoverySeconds) * ActionOwnership;
            if (weight <= 0.001f)
            {
                return;
            }

            Vector3 offset = ReachCorrection(PredictedContactHand(), _combat.ActionTarget, _body.MaxReach) * weight;
            if (offset.sqrMagnitude < 1e-8f)
            {
                return;
            }

            TwoBoneChain arm = _action.Mirrored ? _rig.ArmLeft : _rig.ArmRight;
            Quaternion hand = arm.End.rotation;
            Vector3 goal = arm.End.position + offset;
            // A whole-body action sinks the hips for whatever is below (the knees bend, the feet stay put). The torso
            // takes its share of the rest, then leans on as far as the arm still cannot reach (a reach's arm is often near
            // straight at contact), within the lean limit; a whole-body action crouches toward anything still beyond.
            // The arm solves the rest.
            Vector3 rest = offset;
            if (_action.WholeBody && offset.y < 0f)
            {
                Vector3 sink = new(0f, Mathf.Max(offset.y, -_body.MaxReachCrouch), 0f);
                MoveHipsKeepingFeet(sink);
                rest -= sink;
            }

            float leanLeft = _body.MaxReachLean;
            leanLeft -= LeanBy(arm.Upper.position, rest * _body.ReachLeanShare, leanLeft);
            float armReach = arm.Length * ReachArmExtension;
            LeanUntilReachable(arm, goal, armReach, leanLeft);
            if (_action.WholeBody)
            {
                CrouchToward(arm, goal, armReach);
            }

            arm.Solve(goal, arm.Lower.position - arm.Upper.position);
            arm.End.rotation = hand;
        }

        /// <summary>The share of its length a reaching arm straightens to before the torso leans for more.</summary>
        private const float ReachArmExtension = 0.97f;

        /// <summary>
        /// Turns the spine (and all above it) about its joint so <paramref name="shoulder"/> moves by <paramref name="move"/> (as
        /// far as a turn can move it), by at most <paramref name="maxDegrees"/>. Returns the degrees it turned.
        /// </summary>
        private float LeanBy(Vector3 shoulder, Vector3 move, float maxDegrees)
        {
            if (move.sqrMagnitude < 1e-8f || maxDegrees <= 0f)
            {
                return 0f;
            }

            Vector3 from = shoulder - _rig.Spine.position;
            return Turn(Quaternion.FromToRotation(from, from + move), maxDegrees);
        }

        /// <summary>
        /// When the goal is beyond the arm's reach, turns the spine toward it (the shoulder swinging round the spine's joint
        /// toward the goal) by the least that brings it within reach, up to <paramref name="maxDegrees"/>.
        /// </summary>
        private void LeanUntilReachable(TwoBoneChain arm, Vector3 goal, float armReach, float maxDegrees)
        {
            Vector3 pivot = _rig.Spine.position;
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
            _rig.Spine.rotation = Quaternion.AngleAxis(most * fraction, axis) * _rig.Spine.rotation;
        }

        /// <summary>
        /// For a whole-body action whose goal is still out of reach: moves the hips toward it by what is missing (up to
        /// <see cref="ProceduralBodySettings.MaxReachCrouch"/>) and bends the legs so the feet stay where they were.
        /// </summary>
        private void CrouchToward(TwoBoneChain arm, Vector3 goal, float armReach)
        {
            Vector3 toGoal = goal - arm.Upper.position;
            float beyond = toGoal.magnitude - armReach;
            if (beyond <= 0.002f || _body.MaxReachCrouch <= 0f)
            {
                return;
            }

            MoveHipsKeepingFeet(Vector3.ClampMagnitude(toGoal.normalized * beyond, _body.MaxReachCrouch));
        }

        /// <summary>Moves the hips (and all above them) by <paramref name="move"/>, the legs bending so the feet stay where they were.</summary>
        private void MoveHipsKeepingFeet(Vector3 move)
        {
            if (move.sqrMagnitude < 1e-8f)
            {
                return;
            }

            LegHold left = new(_rig.LegLeft, transform.forward);
            LegHold right = new(_rig.LegRight, transform.forward);
            _rig.Hips.position += move;
            left.Restore();
            right.Restore();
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

        /// <summary>Turns the spine by <paramref name="lean"/>, clamped to <paramref name="maxDegrees"/>; returns the degrees turned.</summary>
        private float Turn(Quaternion lean, float maxDegrees)
        {
            lean.ToAngleAxis(out float angle, out Vector3 axis);
            if (angle > 180f)
            {
                angle -= 360f;
            }

            angle = Mathf.Clamp(angle, -maxDegrees, maxDegrees);
            _rig.Spine.rotation = Quaternion.AngleAxis(angle, axis) * _rig.Spine.rotation;
            return Mathf.Abs(angle);
        }

        /// <summary>The striking end in the hand's space: the held weapon's far end, or the middle knuckle for a fist.</summary>
        private Vector3 StrikeTipInHand(Transform hand, bool left)
        {
            if (_combat.StrikePoint != null)
            {
                return hand.InverseTransformPoint(_combat.StrikePoint.position);
            }

            IReadOnlyList<Transform[]> fingers = left ? _rig.FingersLeft : _rig.FingersRight;
            return fingers.Count > 1 ? hand.InverseTransformPoint(fingers[1][0].position) : Vector3.zero;
        }

        /// <summary>
        /// From the windup's start to contact the arm carries the striking end toward the target, by at most
        /// <see cref="ProceduralBodySettings.MaxStrikePull"/>, then lets it go over the follow-through. The hand keeps its
        /// turn, so the held weapon moves with it.
        /// </summary>
        private void ApplyStrikePull()
        {
            if (_action == null || !_hasStrikeTip || !_combat.HasActionTarget || _body.MaxStrikePull <= 0f)
            {
                return;
            }

            float strike = _action.Mark;
            float weight = _actionTime < strike
                ? SmoothStep(0f, strike, _actionTime)
                : 1f - SmoothStep(strike, strike + _body.StrikePullRecoverySeconds, _actionTime);
            weight *= ActionOwnership;
            if (weight <= 0.001f)
            {
                return;
            }

            Vector3 offset = Vector3.ClampMagnitude(_rig.ToRootSpace(_combat.ActionTarget) - _strikeTipRoot, _body.MaxStrikePull);
            TwoBoneChain arm = _action.Mirrored ? _rig.ArmLeft : _rig.ArmRight;
            Quaternion hand = arm.End.rotation;
            arm.Solve(arm.End.position + (transform.rotation * (offset * weight)), arm.Lower.position - arm.Upper.position);
            arm.End.rotation = hand;
        }

        /// <summary>
        /// While a throw or a standing reach plays (blend in and out included) the spine and chest turn toward its target by
        /// whatever the body's facing leaves, up to <see cref="ProceduralBodySettings.ThrowMaxTwist"/>, as the game's throw
        /// twist does: walking in Peaceful the legs keep the walk and the torso throws (or reaches) sideways. Zero when the
        /// body faces the target, and never for a floor bend (the game twists only its Upper Body states).
        /// Unlike the game's, the twist eases all the way back after the throw: the game drops its smoothed twist to zero
        /// once the blend is out, while the smoothing still lags 30–40° behind, so its torso snaps back in one frame.
        /// </summary>
        private void ApplyThrowTwist(float dt)
        {
            bool throwing = _action != null && _actionHasTargetYaw && !_action.WholeBody
                && (_actionKind == ProceduralAction.Throw || _actionKind == ProceduralAction.Interact);
            _throwTwistBlend = Mathf.MoveTowards(_throwTwistBlend, throwing ? 1f : 0f, dt * _body.ThrowTwistBlendRate);
            float target = _throwTwistBlend > 0f
                ? ThrowTwistTarget(transform.eulerAngles.y, _actionTargetYaw, _body.ThrowMaxTwist, _throwTwistBlend)
                : 0f;
            _throwTwistApplied = Mathf.Lerp(_throwTwistApplied, target, 1f - Mathf.Exp(-_body.ThrowTwistSmoothing * dt));
            if (_throwTwistBlend <= 0.001f && Mathf.Abs(_throwTwistApplied) < 0.05f)
            {
                _throwTwistApplied = 0f;
                return;
            }

            _rig.Spine.rotation = Quaternion.AngleAxis(_throwTwistApplied * _body.ThrowTwistSpineShare, Vector3.up) * _rig.Spine.rotation;
            _rig.Chest.rotation = Quaternion.AngleAxis(_throwTwistApplied * (1f - _body.ThrowTwistSpineShare), Vector3.up) * _rig.Chest.rotation;
        }

        private void DrawActionDebug()
        {
            if (TryGetReachPrediction(out Vector3 reach) && _combat.HasActionTarget)
            {
                ProceduralDebugLines.Cross(_combat.ActionTarget, 0.05f, Color.red);
                ProceduralDebugLines.Cross(reach, 0.04f, new Color(0.3f, 0.9f, 1f));
                ProceduralDebugLines.Add(reach, _combat.ActionTarget, new Color(0.3f, 0.9f, 1f));
            }

            if (_action == null || !_hasStrikeTip || !_combat.HasActionTarget)
            {
                return;
            }

            Vector3 tip = transform.TransformPoint(_strikeTipRoot);
            ProceduralDebugLines.Cross(_combat.ActionTarget, 0.05f, Color.red);
            ProceduralDebugLines.Cross(tip, 0.04f, new Color(1f, 0.6f, 0.2f));
            ProceduralDebugLines.Add(tip, _combat.ActionTarget, new Color(1f, 0.6f, 0.2f));
        }

        private sealed class PreparedAction
        {
            public HumanoidAction Source;
            public ActionCurve Curve;
            /// <summary>Per upper-body bone, its channel in <see cref="Curve"/> (-1: the action does not hold it).</summary>
            public int[] Channels;
            /// <summary>Per whole-body bone (every bone below the hips), its channel in <see cref="Curve"/>.</summary>
            public int[] WholeChannels;
            /// <summary>Each of the curve's bones on the rig (<see cref="ProceduralRig.BoneMap"/>).</summary>
            public int[] RigMap;
            /// <summary>Holds every bone and the hips (a floor bend or a loop), written over the body's whole pose.</summary>
            public bool WholeBody;
            public Quaternion[] Scratch;
            public bool Mirrored;
            /// <summary>The action has a timing mark (a swing's strike, a throw's release, an interaction's contact) at <see cref="Mark"/>, seconds.</summary>
            public bool HasMark;
            public float Mark;
        }
    }
}
