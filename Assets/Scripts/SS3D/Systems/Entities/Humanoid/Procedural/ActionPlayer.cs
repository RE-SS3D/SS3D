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
    /// action wins. A swing plays on its arm alone, the rest of the body keeping its pose and the torso its aim; its windup is
    /// stretched to the weapon's (<see cref="ActionClock"/>), and the arm pulls the weapon's striking end toward the target, a
    /// punch's fist all the way onto it (<see cref="StrikePull"/>), each punch a little different (<see cref="PunchVariation"/>). A throw plays at clip speed and turns the spine and chest toward its target, as the game's
    /// throw twist does (<see cref="ThrowTwistLayer"/>). Left-handed, the right-handed capture plays mirrored. An
    /// interaction's standing reach is an upper-body action that turns the torso as a throw does; a floor bend is a
    /// whole-body action, replacing every bone (the hips too) over whatever the body did, and leaving for the walk as soon as
    /// the body moves. The held loops (kneel, wall work) are whole-body too (<see cref="LoopPlayer"/>), held while the state
    /// asks for them. At contact an interaction's hand is carried onto its target, the torso leaning to help
    /// (<see cref="ReachSolver"/>). Phase 3 of Documents/architecture/2026-11_procedural-humanoid-animation.md.
    /// </summary>
    public sealed class ActionPlayer
    {
        /// <summary>The reload's Animator state: the action captured from it.</summary>
        public const string ReloadActionName = "Reload Rifle";

        private const int MaxTimedMarks = 8;

        // When the playing (or last) action passed each of its marks (Time.time; negative infinity before it has).
        private readonly float[] _markTimes = new float[MaxTimedMarks];
        private HumanoidAction _markedAction;
        private Quaternion[] _actionSnapshot;
        private Quaternion[] _actionOutput;
        private PreparedAction _action;
        // The playing action's arms as editable keys (HumanoidActionLibrary.TryGetClip), played in place of the take's arms.
        private ActionClip _clip;
        private ProceduralAction _actionKind;
        private float _actionTime;
        private float _actionWindupRate = 1f;
        private float _actionFollowRate = 1f;
        // A swing plays on its arm alone (PreparedAction.ArmChannels); a punch eases its windup by its variation.
        private bool _actionArmOnly;
        private bool _actionIsPunch;
        private PunchVariation _punchVariation = PunchVariation.None;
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
        private bool _actionMovedOut;
        // A stagger cut the action off: it blends out quickly.
        private bool _actionCutOff;
        private bool _throwCutOff;
        // The spine's and chest's local turns the action wrote this frame.
        private Quaternion _actionSpineLocal = Quaternion.identity;
        private Quaternion _actionChestLocal = Quaternion.identity;
        // Whole-body actions: the snapshot of the last frame's final pose a whole-body action blends in from.
        private Quaternion[] _wholeSnapshot;
        // World space: a body that turns to its target as the action starts (the facing hold snaps the root) turns over
        // the blend rather than in one frame.
        private Vector3 _wholeSnapshotHipsPosition;
        private Quaternion _wholeSnapshotHipsRotation = Quaternion.identity;

        /// <summary>The held loop (kneel, wall work) that plays over the body.</summary>
        internal LoopPlayer Loop { get; } = new();

        /// <summary>Carries an interaction's hand onto its target.</summary>
        internal ReachSolver Reach { get; } = new();

        /// <summary>Pulls a swing's striking end toward its target.</summary>
        internal StrikePull Strike { get; } = new();

        /// <summary>The throw, posed in code rather than played from a captured clip.</summary>
        internal ThrowMotion Throw { get; } = new();

        /// <summary>The playing action, or null.</summary>
        internal PreparedAction Current => _action;

        /// <summary>The playing action's clip on this body, or null when it plays the take's arms.</summary>
        internal PreparedClip CurrentClip(ProceduralFrame frame) => _action != null && _clip != null && !_action.WholeBody
            ? frame.Prepared.PrepareClip(frame, _clip, _action.Mirrored)
            : null;

        /// <summary>The playing (or last) action's kind.</summary>
        internal ProceduralAction Kind => _actionKind;

        /// <summary>The playing action's time, seconds at natural speed (the windup runs faster or slower in real time).</summary>
        internal float Clock => _actionTime;

        internal float WindupRate => _actionWindupRate;

        /// <summary>The playing (or last) swing plays on its arm alone, the torso staying on the aim.</summary>
        internal bool ArmOnly => _actionArmOnly;

        /// <summary>The playing (or last) action is a punch, which puts the fist on what it strikes (<see cref="StrikePull"/>).</summary>
        internal bool IsPunch => _actionIsPunch;

        /// <summary>How the playing (or last) punch differs from the take.</summary>
        internal PunchVariation Punch => _punchVariation;

        /// <summary>
        /// The time in the take the pose shows: the clock, eased before a punch's strike by its variation (not while held, so the
        /// viewer's timeline shows the take as keyed).
        /// </summary>
        internal float PoseTime => _action != null && float.IsNaN(HeldTime) ? _punchVariation.Warp(_actionTime, _action.Mark) : _actionTime;

        /// <summary>
        /// The viewer's timeline: the playing action holds at this time (seconds at natural speed) and stays until this goes back
        /// to NaN. Its weight is what it would be at that time, never quite nothing, so it can be held past the blend-out.
        /// </summary>
        internal float HeldTime { get; set; } = float.NaN;

        /// <summary>When the playing (or last) action's clock started (<see cref="Time.time"/>).</summary>
        internal float StartTime => _actionKind == ProceduralAction.Throw ? Throw.StartedAt : _actionStartTime;

        internal float MarkTime => _actionKind == ProceduralAction.Throw ? Throw.ReleasedAt : _actionMarkTime;

        /// <summary>The last <see cref="ProceduralCombatState.ActionSequence"/> seen.</summary>
        internal int Sequence => _actionSequence;

        /// <summary>How far the torso's turn toward the aim has stepped aside for a swing, 0 to 1.</summary>
        internal float SwingAimAside => _swingAimAside;

        /// <summary>The playing (or last) throw or interaction had a target away from the feet to turn to.</summary>
        internal bool HasTargetYaw => _actionHasTargetYaw;

        internal float TargetYaw => _actionTargetYaw;

        /// <summary>The spine's local turn the upper-body action wrote this frame.</summary>
        internal Quaternion SpineLocal => _actionSpineLocal;

        internal Quaternion ChestLocal => _actionChestLocal;

        /// <summary>How much of the upper body the action holds now (0 with none, 1 once blended in).</summary>
        internal float Ownership => Mathf.Max(Throw.Weight,
            _action == null ? 0f : _actionWeight * Mathf.Lerp(_actionOwnershipAtStart, 1f, 1f - _actionSnapshotWeight));

        /// <summary>How much of the left arm the action holds now: a swing on the right arm alone leaves it free.</summary>
        internal float LeftArmOwnership => _action != null && _actionArmOnly && !_action.Mirrored ? Throw.Weight : Ownership;

        /// <summary>How much of the right arm the action holds now: a swing on the left arm alone leaves it free.</summary>
        internal float RightArmOwnership => _action != null && _actionArmOnly && _action.Mirrored ? Throw.Weight : Ownership;

        /// <summary>How much of the body a whole-body action or loop holds now: the head's stabilisation and look stand aside.</summary>
        internal float WholeBodyWeight => Mathf.Max(_action != null && _action.WholeBody ? Ownership : 0f, Loop.Weight);

        /// <summary>The playing reload's time as a share of its clip, or -1 when the body is not reloading.</summary>
        internal float ReloadNormalizedTime => _action != null && _actionKind == ProceduralAction.Reload && _action.Source.Length > 0f
            ? _actionTime / _action.Source.Length
            : -1f;

        /// <summary>
        /// When the playing (or last) action passed its mark named <paramref name="markName"/> (<see cref="Time.time"/>); false
        /// when it has no such mark or has not passed it yet.
        /// </summary>
        internal bool TryGetMarkTime(string markName, out float time)
        {
            time = float.NegativeInfinity;
            if (_actionKind == ProceduralAction.Throw && markName == "Release")
            {
                time = Throw.ReleasedAt;
                return !float.IsNegativeInfinity(time);
            }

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

        /// <summary>Drops the playing action at once.</summary>
        internal void Stop()
        {
            _action = null;
            Throw.Stop();
        }

        /// <summary>A stagger cuts the playing action off.</summary>
        internal void CutOff()
        {
            _actionCutOff = _action != null;
            _throwCutOff = Throw.Playing;
        }

        /// <summary>
        /// Starts a new action when the sequence changes, then runs the playing one's clock and blends, and the held loop's.
        /// A body <paramref name="onFloor"/> starts nothing.
        /// </summary>
        internal void Update(ProceduralFrame frame, bool onFloor, float dt)
        {
            ProceduralBodySettings body = frame.Body;
            if (!_actionSequenceSeen)
            {
                // What was playing before the body existed is over.
                _actionSequence = frame.Combat.ActionSequence;
                _actionSequenceSeen = true;
            }
            else if (frame.Combat.ActionSequence != _actionSequence)
            {
                _actionSequence = frame.Combat.ActionSequence;
                // A staggered body has no hands (the game's capabilities): nothing starts until the stagger ends. On the floor the
                // controller's Full Body Override covers whatever the upper body would play, so nothing starts there either.
                if (!frame.Combat.Staggered && !onFloor)
                {
                    if (frame.Combat.Action == ProceduralAction.Throw)
                    {
                        BeginThrow(frame);
                    }
                    else
                    {
                        Begin(frame, FindAction(frame, frame.Combat.Action, frame.Combat.ActionVariant), frame.Combat.WeaponInLeftHand,
                            frame.Combat.Action, onFloor);
                    }
                }
            }

            Throw.Update(frame, _throwCutOff || onFloor, onFloor || frame.Combat.Staggered, body.StaggerCutSeconds, dt);

            bool swinging = false;
            if (_action != null && !float.IsNaN(HeldTime))
            {
                HoldAt(HeldTime);
                swinging = _actionKind == ProceduralAction.Swing && !_actionArmOnly && _actionTime < _action.Source.BlendOutStart;
            }
            else if (_action != null)
            {
                HumanoidAction source = _action.Source;
                // The clip's speed curve runs the action's clock faster or slower: its keys and marks keep their clip times.
                float speed = _clip != null ? _clip.SpeedAt(_actionTime) : 1f;
                _actionTime = Mathf.Min(ActionClock.Advance(_actionTime, dt * speed, _action.Mark, _actionWindupRate, _actionFollowRate), source.Length);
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
                _actionMovedOut |= _action.WholeBody && !leaving && frame.Motion.Velocity.magnitude > body.WholeBodyMoveExitSpeed;
                if (_actionMovedOut)
                {
                    leaving = true;
                    blendOut = Mathf.Min(blendOut, body.WholeBodyMoveExitSeconds);
                }

                if (_actionCutOff)
                {
                    leaving = true;
                    blendOut = Mathf.Min(blendOut, body.StaggerCutSeconds);
                }

                if (leaving)
                {
                    _actionWeight = Mathf.MoveTowards(_actionWeight, 0f, dt / Mathf.Max(0.001f, blendOut));
                }

                // A swing on its arm alone leaves the torso on the aim.
                swinging = _actionKind == ProceduralAction.Swing && !leaving && !_actionArmOnly;
                if (_actionWeight <= 0f)
                {
                    _action = null;
                }
            }

            _swingAimAside = Mathf.MoveTowards(_swingAimAside, swinging ? 1f : 0f, dt * body.SwingAimStepAsideRate);
            Loop.Update(frame, dt);
        }

        /// <summary>
        /// The viewer's hold: the clock at <paramref name="time"/>, blended in, and blended out as far as the take's own blend-out
        /// would be by then at natural speed (never to nothing, so the action stays to be scrubbed back).
        /// </summary>
        private void HoldAt(float time)
        {
            HumanoidAction source = _action.Source;
            _actionTime = Mathf.Clamp(time, 0f, source.Length);
            _actionSnapshotWeight = 0f;
            float outShare = source.BlendOutSeconds > 0f ? (_actionTime - source.BlendOutStart) / source.BlendOutSeconds : 0f;
            _actionWeight = Mathf.Clamp(1f - outShare, 0.001f, 1f);
            _actionPassedMark = _action.HasMark && _actionTime >= _action.Mark;
        }

        /// <summary>
        /// Starts <paramref name="source"/> (mirrored for the left side) as a <paramref name="kind"/> action, unless the body
        /// is <paramref name="onFloor"/>.
        /// </summary>
        internal void Begin(ProceduralFrame frame, HumanoidAction source, bool mirrored, ProceduralAction kind, bool onFloor)
        {
            if (source == null || source.Keys.Count == 0 || source.Part == ActionBodyPart.Loop || onFloor)
            {
                // The loops are held by the state, not started; a body on the floor starts nothing.
                return;
            }

            EnsureArrays(frame);
            // A clip with its own timing plays the take on it (its length, marks, blends, the take's body through its time map).
            string clipName = kind == ProceduralAction.Interact ? InteractionAnimation.ActionName(frame.Combat.ActionVariant) : source.Name;
            _clip = frame.ActionLibrary != null && frame.ActionLibrary.TryGetClip(clipName ?? source.Name, out ActionClip clip) ? clip : null;
            source = _clip != null ? _clip.Timed(source) : source;
            BodyBones bones = frame.Bones;
            float ownership = Ownership;
            Throw.Stop();
            PreparedAction prepared = frame.Prepared.Prepare(frame, source, mirrored);
            if (prepared.WholeBody)
            {
                // A whole-body action blends in from the whole pose the body last showed.
                System.Array.Copy(bones.FinalPose, _wholeSnapshot, bones.FinalPose.Length);
                _wholeSnapshotHipsPosition = bones.FinalHipsWorldPosition;
                _wholeSnapshotHipsRotation = bones.FinalHipsWorldRotation;
            }
            else
            {
                System.Array.Copy(_actionOutput, _actionSnapshot, _actionOutput.Length);
            }

            _action = prepared;
            _actionKind = kind;
            _actionOwnershipAtStart = ownership;
            _actionSnapshotWeight = prepared.WholeBody && !bones.HasFinalPose ? 0f : 1f;
            _actionWeight = 1f;
            _actionTime = 0f;
            _actionMovedOut = false;
            _actionCutOff = false;
            // Only a swing's windup stretches (to the weapon's); a throw plays at clip speed, as the game's do.
            bool swing = _actionKind == ProceduralAction.Swing;
            // A swing moves only the arm that swings it (the owner, 2026-12-08: "make it so it moves the arm it is using only").
            _actionArmOnly = swing && !prepared.WholeBody;
            _actionIsPunch = swing && source.Name == MeleeSwingAnimation.Punch.StateName;
            _punchVariation = _actionIsPunch
                ? PunchVariation.For(frame.Combat.ActionSequence ^ frame.Root.GetInstanceID(), frame.Body.PunchVariety)
                : PunchVariation.None;
            _actionWindupRate = swing && prepared.HasMark ? ActionClock.WindupRate(prepared.Mark, frame.Combat.ActionWindup) : 1f;
            // A punch snaps back quicker than the take does, each a little differently; a weapon's swing follows through as fast as
            // it wound up, so a quick weapon (the stun baton) is quick all through.
            _actionFollowRate = _actionIsPunch ? Mathf.Max(0.1f, frame.Body.PunchFollowThroughRate * _punchVariation.FollowThroughScale)
                : swing ? Mathf.Max(1f, _actionWindupRate) : 1f;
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
                Transform root = frame.Root;
                Vector3 heading = frame.Combat.HasActionTarget ? frame.Combat.ActionTarget - root.position : Vector3.zero;
                heading.y = 0f;
                _actionHasTargetYaw = heading.sqrMagnitude > 0.0001f;
                _actionTargetYaw = _actionHasTargetYaw ? Quaternion.LookRotation(heading).eulerAngles.y : root.eulerAngles.y;
            }

            Strike.Forget();
            Reach.Forget();
            if (swing)
            {
                Strike.Predict(frame, this);
            }
            else if (_actionKind == ProceduralAction.Interact)
            {
                Reach.Predict(frame, this);
            }
        }

        /// <summary>Starts a throw with the hand the state names, toward its target; whatever else played ends.</summary>
        private void BeginThrow(ProceduralFrame frame)
        {
            Vector3 heading = frame.Combat.HasActionTarget ? frame.Combat.ActionTarget - frame.Root.position : Vector3.zero;
            heading.y = 0f;
            _actionHasTargetYaw = heading.sqrMagnitude > 0.0001f;
            _actionTargetYaw = _actionHasTargetYaw ? Quaternion.LookRotation(heading).eulerAngles.y : frame.Root.eulerAngles.y;
            _action = null;
            _markedAction = null;
            _actionKind = ProceduralAction.Throw;
            _throwCutOff = false;
            Strike.Forget();
            Reach.Forget();
            Throw.Start(frame.Combat.ActionVariant, frame.Combat.WeaponInLeftHand, _actionHasTargetYaw, _actionTargetYaw);
        }

        /// <summary>
        /// Writes the playing action over the stance on the upper body: the action's pose, blending in from the snapshot
        /// and out to the stance. Keeps what it wrote, the snapshot for the next action.
        /// </summary>
        internal void ApplyPose(ProceduralFrame frame)
        {
            EnsureArrays(frame);
            Transform[] upper = frame.Bones.Upper;
            if (_action == null || _action.WholeBody)
            {
                // A whole-body action is written over everything later (ApplyWholeBody).
                for (int b = 0; b < upper.Length; b++)
                {
                    _actionOutput[b] = upper[b].localRotation;
                }

                return;
            }

            PreparedClip clip = CurrentClip(frame);
            clip?.KeepStance();
            Quaternion[] pose = _action.Scratch;
            _action.Curve.Evaluate(PoseTime, pose, out _, out _);
            int[] channels = _actionArmOnly ? _action.ArmChannels : _action.Channels;
            for (int b = 0; b < upper.Length; b++)
            {
                Transform bone = upper[b];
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

            if (clip != null)
            {
                BlendClip(frame, clip);
            }

            _actionSpineLocal = frame.Rig.Spine.localRotation;
            _actionChestLocal = frame.Rig.Chest.localRotation;
        }

        /// <summary>
        /// Writes the clip's arms over the take's (the chest where the take or the stance put it), blended in from the snapshot and
        /// out to the stance as the take's bones are.
        /// </summary>
        private void BlendClip(ProceduralFrame frame, PreparedClip clip)
        {
            clip.Pose(frame.Rig, PoseTime);
            foreach (PreparedClip.Arm arm in clip.Arms)
            {
                for (int i = 0; i < arm.Moved.Length; i++)
                {
                    Transform bone = arm.Moved[i];
                    int b = arm.UpperIndex[i];
                    Quaternion rotation = bone.localRotation;
                    if (_actionSnapshotWeight > 0f && b >= 0)
                    {
                        rotation = Quaternion.Slerp(rotation, _actionSnapshot[b], _actionSnapshotWeight);
                    }

                    if (_actionWeight < 1f)
                    {
                        rotation = Quaternion.Slerp(arm.Stance[i], rotation, _actionWeight);
                    }

                    bone.localRotation = rotation;
                    if (b >= 0)
                    {
                        _actionOutput[b] = rotation;
                    }
                }
            }
        }

        /// <summary>
        /// Writes the whole-body action (a floor bend) and then the held loop over everything the body did this frame, each by
        /// its weight: every bone below the hips by its local rotation and the hips by their root-space pose. A whole-body
        /// action blends in from the pose the body last showed (its hips where they were in the world, so a body that turns
        /// to its target as the action starts turns over the blend); a loop blends in from the body's pose as it goes on
        /// moving, as the controller's crossfades do.
        /// </summary>
        internal void ApplyWholeBody(ProceduralFrame frame)
        {
            float floor = frame.Blends.FloorY - frame.Root.position.y;
            if (_action != null && _action.WholeBody)
            {
                _action.Curve.Evaluate(_actionTime, _action.Scratch, out Vector3 hipsPosition, out Quaternion hipsRotation);
                hipsPosition *= frame.Rig.BodyScale;
                BlendWholeBody(frame, _action, hipsPosition + (Vector3.up * floor), hipsRotation, _actionSnapshotWeight, _actionWeight);
            }

            PreparedAction loop = Loop.Current;
            if (loop != null && Loop.Weight > 0f)
            {
                loop.Curve.Evaluate(Loop.Clock, loop.Scratch, out Vector3 hipsPosition, out Quaternion hipsRotation);
                hipsPosition *= frame.Rig.BodyScale;
                BlendWholeBody(frame, loop, hipsPosition + (Vector3.up * floor), hipsRotation, 0f, Loop.Weight);
            }
        }

        /// <summary>One whole-body pose (in the action's scratch, its hips in root space) over the body's, with the snapshot's share.</summary>
        private void BlendWholeBody(ProceduralFrame frame, PreparedAction action, Vector3 hipsPosition, Quaternion hipsRotation,
            float snapshotWeight, float weight)
        {
            ProceduralRig rig = frame.Rig;
            Transform[] whole = frame.Bones.Whole;
            Quaternion[] pose = action.Scratch;
            int[] channels = action.WholeChannels;
            for (int b = 0; b < whole.Length; b++)
            {
                Transform bone = whole[b];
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
                hipsPosition = Vector3.Lerp(hipsPosition, rig.ToRootSpace(_wholeSnapshotHipsPosition), snapshotWeight);
                hipsRotation = Quaternion.Slerp(hipsRotation, rig.ToRootSpace(_wholeSnapshotHipsRotation), snapshotWeight);
            }

            if (weight < 1f)
            {
                hipsPosition = Vector3.Lerp(rig.ToRootSpace(rig.Hips.position), hipsPosition, weight);
                hipsRotation = Quaternion.Slerp(rig.ToRootSpace(rig.Hips.rotation), hipsRotation, weight);
            }

            Transform root = frame.Root;
            rig.Hips.SetPositionAndRotation(root.position + (root.rotation * hipsPosition), root.rotation * hipsRotation);
        }

        private void EnsureArrays(ProceduralFrame frame)
        {
            frame.Bones.Ensure(frame.Rig);
            if (_actionSnapshot != null)
            {
                return;
            }

            Transform[] upper = frame.Bones.Upper;
            _actionSnapshot = new Quaternion[upper.Length];
            _actionOutput = new Quaternion[upper.Length];
            for (int b = 0; b < upper.Length; b++)
            {
                _actionOutput[b] = upper[b].localRotation;
            }

            _wholeSnapshot = new Quaternion[frame.Bones.Whole.Length];
        }

        private static HumanoidAction FindAction(ProceduralFrame frame, ProceduralAction kind, byte variant)
        {
            if (frame.ActionLibrary == null)
            {
                return null;
            }

            ProceduralCombatState state = frame.Combat;
            // An empty hand punches, whatever the swing's variant (mirrored for the left hand, as every action is), and for now so
            // does a gun that is not aimed (the owner, 2026-12-08: "reuse the punch for now").
            if (kind == ProceduralAction.Swing && (state.ArmHold == ArmHoldPose.Default || state.WieldsGun)
                && frame.ActionLibrary.TryGet(MeleeSwingAnimation.Punch.StateName, out HumanoidAction punch))
            {
                return punch;
            }

            string actionName = kind switch
            {
                ProceduralAction.Swing when MeleeSwingAnimation.TryGetSwing(variant, out MeleeSwingAnimation.Swing swing) => swing.StateName,
                ProceduralAction.Throw when ThrowAnimation.TryGetClip(variant, out ThrowAnimation.Clip clip) => clip.StateName,
                ProceduralAction.Interact when InteractionAnimation.TryGetClip(variant, out InteractionAnimation.Clip entry) => entry.StateName,
                // The controller's reload transition needs the Ranged stance; the pistol has no reload clip, and nor does a gun in one hand.
                ProceduralAction.Reload when state.Mode == HumanoidCombatMode.Ranged && !state.PistolHold && !state.OneHanded => ReloadActionName,
                _ => null,
            };
            return actionName != null && frame.ActionLibrary.TryGet(actionName, out HumanoidAction action) ? action : null;
        }
    }
}
