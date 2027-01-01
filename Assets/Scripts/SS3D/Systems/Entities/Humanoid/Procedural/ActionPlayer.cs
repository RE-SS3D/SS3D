using System.Collections.Generic;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Shuttles;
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

        private readonly ActionPlayback _playback = new();
        private readonly ActionPoseWriter _writer = new();
        private PreparedAction _action;
        // The playing action's arms as editable keys (HumanoidActionLibrary.TryGetClip), played in place of the take's arms.
        private ActionClip _clip;
        private ProceduralAction _actionKind;
        private float _swingAimAside;
        private int _actionSequence;
        private bool _actionSequenceSeen;
        private bool _actionHasTargetYaw;
        private float _actionTargetYaw;
        private bool _throwCutOff;

        /// <summary>The held loop (kneel, wall work) that plays over the body.</summary>
        internal LoopPlayer Loop { get; } = new();

        /// <summary>Carries an interaction's hand onto its target.</summary>
        internal ReachSolver Reach { get; } = new();

        /// <summary>Pulls a swing's striking end toward its target.</summary>
        internal StrikePull Strike { get; } = new();

        /// <summary>The throw, posed in code rather than played from a captured clip.</summary>
        internal ThrowMotion Throw { get; } = new();

        /// <summary>Steps the body in to whoever it hugs or pats.</summary>
        internal TouchStep Step { get; } = new();

        /// <summary>Fades out an action another one replaces without blending in from it.</summary>
        internal ActionHandOver HandOver { get; } = new();

        /// <summary>The moving grid under the body took it along.</summary>
        internal void Carry(in GridShift shift) => _writer.Carry(shift);

        /// <summary>The playing action, or null.</summary>
        internal PreparedAction Current => _action;

        /// <summary>The playing action's clip on this body, or null when it plays the take's arms.</summary>
        internal PreparedClip CurrentClip(ProceduralFrame frame) => _action != null && _clip != null
            ? frame.Prepared.PrepareClip(frame, _clip, _action.Mirrored)
            : null;

        /// <summary>The playing (or last) action's kind.</summary>
        internal ProceduralAction Kind => _actionKind;

        /// <summary>The playing action's time, seconds at natural speed (the windup runs faster or slower in real time).</summary>
        internal float Clock => _playback.Time;

        /// <summary>How far the playing interaction's hand is kept on its target, 0 to 1.</summary>
        internal float HeldReach => _playback.HeldReach;

        internal float WindupRate => _playback.WindupRate;

        /// <summary>The playing (or last) swing plays on its arm alone, the torso staying on the aim.</summary>
        internal bool ArmOnly => _playback.ArmOnly;

        /// <summary>The playing (or last) action is a punch, which puts the fist on what it strikes (<see cref="StrikePull"/>).</summary>
        internal bool IsPunch => _playback.IsPunch;

        /// <summary>Goes up as each swing that struck something lets go of its contact (<see cref="StrikeKickback"/>).</summary>
        internal int Landings => _playback.Landings;

        /// <summary>What the playing (or last) swing met at its contact; nothing before it.</summary>
        internal SwingContact Contact => _playback.Contact;

        /// <summary>How much of its take's arc the playing (or last) action makes: a light swing makes part of it.</summary>
        internal float Amplitude => _playback.Amplitude;

        /// <summary>How the playing (or last) punch differs from the take.</summary>
        internal PunchVariation Punch => _playback.Punch;

        /// <summary>
        /// The time in the take the pose shows: the clock, eased before a punch's strike by its variation and drawn back early (not while held, so the
        /// viewer's timeline shows the take as keyed).
        /// </summary>
        internal float PoseTime => _action != null && float.IsNaN(HeldTime)
            ? ActionClock.PunchTime(Punch.Warp(Clock, _action.Mark), _action.Mark, _playback.PunchDrawShare)
            : Clock;

        /// <summary>
        /// The viewer's timeline: the playing action, or held loop, holds at this time (seconds at natural speed) and stays until
        /// this goes back to NaN. Its weight is what it would be at that time, never quite nothing, so it can be held past the blend-out.
        /// </summary>
        internal float HeldTime { get; set; } = float.NaN;

        /// <summary>When the playing (or last) action's clock started (<see cref="Time.time"/>).</summary>
        internal float StartTime => _actionKind == ProceduralAction.Throw ? Throw.StartedAt : _playback.StartTime;

        internal float MarkTime => _actionKind == ProceduralAction.Throw ? Throw.ReleasedAt : _playback.MarkTime;

        /// <summary>The last <see cref="ProceduralCombatState.ActionSequence"/> seen.</summary>
        internal int Sequence => _actionSequence;

        /// <summary>How far the torso's turn toward the aim has stepped aside for a swing, 0 to 1.</summary>
        internal float SwingAimAside => _swingAimAside;

        /// <summary>The playing (or last) throw or interaction had a target away from the feet to turn to.</summary>
        internal bool HasTargetYaw => _actionHasTargetYaw;

        internal float TargetYaw => _actionTargetYaw;

        /// <summary>The spine's local turn the upper-body action wrote this frame.</summary>
        internal Quaternion SpineLocal => _writer.SpineLocal;

        internal Quaternion ChestLocal => _writer.ChestLocal;

        /// <summary>
        /// <paramref name="bone"/>'s local turn as a clip keys it: the spine and chest as the action left them, before the body's
        /// posture went on top; any other bone as it is.
        /// </summary>
        internal Quaternion KeyedRotation(Transform bone) => _action == null || _action.WholeBody ? bone.localRotation
            : bone.name switch
            {
                HumanoidBoneNames.Spine => SpineLocal,
                HumanoidBoneNames.Chest => ChestLocal,
                _ => bone.localRotation,
            };

        /// <summary>
        /// The head once the body has levelled it and turned it to where it looks: a throw's look at its target, then the neck and
        /// head the action's clip keys, blended as the action is.
        /// </summary>
        internal void ApplyHead(ProceduralFrame frame)
        {
            Throw.LookAtTarget(frame);
            if (_action != null)
            {
                CurrentClip(frame)?.PoseHead(frame.Rig, _playback.Weight);
            }

            if (Loop.Current != null && Loop.Weight > 0f)
            {
                frame.Prepared.PrepareClip(frame, Loop.Clip, false)?.PoseHead(frame.Rig, Loop.Weight);
            }
        }

        /// <summary>How much of the upper body the action holds now (0 with none, 1 once blended in).</summary>
        internal float Ownership => Mathf.Max(Throw.Weight, _action == null ? 0f : _playback.Ownership);

        /// <summary>How much of the left arm the action holds now (<see cref="Frees"/>).</summary>
        internal float LeftArmOwnership => Frees(true) ? Throw.Weight : Ownership;

        /// <summary>How much of the right arm the action holds now (<see cref="Frees"/>).</summary>
        internal float RightArmOwnership => Frees(false) ? Throw.Weight : Ownership;

        // The action leaves this arm to the body: a swing's other arm, or, on a take that moves nothing (a drink's), an arm its
        // clip has no keys for. Held, that arm would be posed by neither and show the bind pose.
        private bool Frees(bool left)
        {
            if (_action == null)
            {
                return false;
            }

            if (ArmOnly)
            {
                return left != _action.Mirrored;
            }

            if (_action.Source.BoneNames.Count > 0)
            {
                return false;
            }

            for (int i = 0; _clip != null && i < _clip.Arms.Count; i++)
            {
                if ((_clip.Arms[i].Left ^ _action.Mirrored) == left)
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>How much of the body a whole-body action or loop holds now: the head's stabilisation and look stand aside.</summary>
        internal float WholeBodyWeight => Mathf.Max(_action != null && _action.WholeBody ? Ownership : 0f, Loop.Weight);

        /// <summary>The playing reload's time as a share of its clip, or -1 when the body is not reloading.</summary>
        internal float ReloadNormalizedTime => _action != null && _actionKind == ProceduralAction.Reload && _action.Source.Length > 0f
            ? Clock / _action.Source.Length
            : -1f;

        /// <summary>
        /// When the playing (or last) action passed its mark named <paramref name="markName"/> (<see cref="Time.time"/>); false
        /// when it has no such mark or has not passed it yet.
        /// </summary>
        internal bool TryGetMarkTime(string markName, out float time)
        {
            if (_actionKind == ProceduralAction.Throw && markName == "Release")
            {
                time = Throw.ReleasedAt;
                return !float.IsNegativeInfinity(time);
            }

            return _playback.TryGetMarkTime(markName, out time);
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
            _playback.CutOff();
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
                _playback.HoldAt(_action, HeldTime);
                swinging = _actionKind == ProceduralAction.Swing && !ArmOnly && Clock < _action.Source.BlendOutStart;
            }
            else if (_action != null)
            {
                bool leaving = _playback.Advance(frame, _action, _clip, dt);
                // A swing on its arm alone leaves the torso on the aim.
                swinging = _actionKind == ProceduralAction.Swing && !leaving && !ArmOnly;
                if (_playback.IsOver)
                {
                    _action = null;
                }
            }

            _swingAimAside = Mathf.MoveTowards(_swingAimAside, swinging ? 1f : 0f, dt * body.SwingAimStepAsideRate);
            Loop.Update(frame, dt, HeldTime);
            Step.Update(frame, this, dt);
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

            _writer.Ensure(frame);
            // A clip with its own timing plays the take on it (its length, marks, blends, the take's body through its time map).
            string clipName = kind == ProceduralAction.Interact
                ? frame.Combat.ActionClip ?? InteractionAnimation.ActionName(frame.Combat.ActionVariant)
                : source.Name;
            _clip = frame.ActionLibrary != null && frame.ActionLibrary.TryGetClip(clipName ?? source.Name, out ActionClip clip) ? clip : null;
            source = _clip != null ? _clip.Timed(source) : source;
            float ownership = Ownership;
            bool dropsPose = Throw.Weight > 0f || (_action != null && _action.WholeBody);
            Throw.Stop();
            PreparedAction prepared = frame.Prepared.Prepare(frame, source, mirrored);
            if (dropsPose && !prepared.WholeBody)
            {
                // The snapshot below holds the last upper-body action's pose, not a throw's or a floor bend's.
                HandOver.Start();
            }

            _writer.Start(frame, prepared, ownership);
            _playback.Start(frame, source, prepared, kind, ownership, blendsIn: !prepared.WholeBody || frame.Bones.HasFinalPose);
            _action = prepared;
            _actionKind = kind;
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
            if (_actionKind == ProceduralAction.Swing)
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
            if (_action != null || Throw.Playing)
            {
                HandOver.Start();
            }

            _action = null;
            _playback.ForgetMarks();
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
        internal void ApplyPose(ProceduralFrame frame, HumanoidKeyPose standing)
        {
            _writer.Ensure(frame);
            if (_action == null || _action.WholeBody)
            {
                // A whole-body action is written over everything later (ApplyWholeBody).
                _writer.KeepStance(frame);
                return;
            }

            _writer.WriteUpper(frame, _action, CurrentClip(frame), _playback, PoseTime, standing);
        }

        /// <summary>
        /// Writes the whole-body action (a floor bend) and then the held loop over everything the body did this frame, each by
        /// its weight: every bone below the hips by its local rotation and the hips by their root-space pose. A whole-body
        /// action blends in from the pose the body last showed (its hips where they were in the world, so a body that turns
        /// to its target as the action starts turns over the blend); a loop blends in from the body's pose as it goes on
        /// moving, as the controller's crossfades do. Then, with <paramref name="reach"/>, the reach onto the action's target.
        /// </summary>
        internal void ApplyWholeBody(ProceduralFrame frame, bool reach)
        {
            // Seated, the legs are the seat's: a floor bend, a kneel and wall work don't play, and an arm's action still reaches.
            bool seated = frame.State.Seated;
            if (_action != null && _action.WholeBody)
            {
                if (seated)
                {
                    return;
                }

                _writer.WriteWhole(frame, _action, CurrentClip(frame), Clock, _playback.SnapshotWeight, _playback.Weight);
            }

            if (Loop.Current != null && Loop.Weight > 0f && !seated)
            {
                PreparedClip clip = frame.Prepared.PrepareClip(frame, Loop.Clip, false);
                _writer.WriteWhole(frame, Loop.Current, clip, Loop.Clock, 0f, Loop.Weight);
            }

            if (reach)
            {
                Reach.Apply(frame, this);
            }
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

            // Every held weapon chops from over the head, whatever the swing's variant (the owner, 2026-12-25).
            if (kind == ProceduralAction.Swing)
            {
                variant = MeleeSwingAnimation.OverheadChopClip;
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
