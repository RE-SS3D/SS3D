using System.Collections.Generic;
using SS3D.Systems.Entities.Humanoid.Body;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural
{
    /// <summary>
    /// The clock and the blends of the action an <see cref="ActionPlayer"/> plays: how fast its windup and follow-through run
    /// (<see cref="ActionClock"/>), when it passed its marks, and how far it has blended in and out. What it knows of the last action
    /// stays readable once that one is over.
    /// </summary>
    internal sealed class ActionPlayback
    {
        private const int MaxTimedMarks = 8;

        /// <summary>A reach that is to stay takes this long to be held, and to be let go of, seconds.</summary>
        private const float HoldEaseSeconds = 0.25f;

        // When the action passed each of its marks (Time.time; negative infinity before it has).
        private readonly float[] _markTimes = new float[MaxTimedMarks];
        private HumanoidAction _markedAction;
        private float _followRate = 1f;
        // A reach blends in longer, eased.
        private bool _reaches;
        private bool _swings;
        private bool _interacts;
        private float _held;
        // The swing has its contact ahead; there it holds if it strikes something, and what is left of that hold.
        private bool _contactAhead;
        private float _pauseLeft;
        /// <summary>A swing is at its contact and has not let go of it yet (<see cref="Landings"/>).</summary>
        private bool _landing;
        // How much of the blend-in and the blend-out is left, running down evenly; the weights are these, eased.
        private float _blendInLeft;
        private float _blendOutLeft;
        private float _ownershipAtStart;
        private bool _passedMark;
        private bool _movedOut;
        // A stagger cut the action off: it blends out quickly.
        private bool _cutOff;

        /// <summary>The action's time, seconds at natural speed (the windup runs faster or slower in real time).</summary>
        public float Time { get; private set; }

        /// <summary>How much of the pose the action started from still shows, 1 as it starts to 0 once blended in.</summary>
        public float SnapshotWeight { get; private set; }

        /// <summary>How much of the action shows over the body's own pose, 1 until it blends out.</summary>
        public float Weight { get; private set; }

        public float WindupRate { get; private set; } = 1f;

        /// <summary>A swing plays on its arm alone (<see cref="PreparedAction.ArmChannels"/>), the torso staying on the aim.</summary>
        public bool ArmOnly { get; private set; }

        public bool IsPunch { get; private set; }

        /// <summary>How the punch differs from the take.</summary>
        public PunchVariation Punch { get; private set; } = PunchVariation.None;

        /// <summary>How much of a punch's windup draws the fist back; 0 for anything else.</summary>
        public float PunchDrawShare { get; private set; }

        /// <summary>How much of its arc the action makes over the stance: 1, or less for a light swing.</summary>
        public float Amplitude { get; private set; } = 1f;

        /// <summary>When the clock started (<see cref="UnityEngine.Time.time"/>).</summary>
        public float StartTime { get; private set; } = float.NegativeInfinity;

        /// <summary>When the action passed its timing mark, or negative infinity before it has.</summary>
        public float MarkTime { get; private set; } = float.NegativeInfinity;

        /// <summary>How much of the upper body the action holds now, carrying on from what the one before it held.</summary>
        public float Ownership => Weight * Mathf.Lerp(_ownershipAtStart, 1f, 1f - SnapshotWeight);

        /// <summary>Goes up as each swing that struck something lets go of its contact, its hold there over.</summary>
        public int Landings { get; private set; }

        /// <summary>What the playing (or last) swing met at its contact; nothing before it.</summary>
        public SwingContact Contact { get; private set; }

        /// <summary>How far the hand is kept on the target (<see cref="ProceduralCombatState.HoldsReach"/>), 0 to 1.</summary>
        public float HeldReach => ProceduralMath.SmoothStep(0f, 1f, _held);

        /// <summary>The action has blended out.</summary>
        public bool IsOver => _blendOutLeft <= 0f;

        /// <summary>
        /// Starts the clock for <paramref name="prepared"/>, over a body of which actions held <paramref name="ownership"/>.
        /// <paramref name="blendsIn"/>: there is a pose to blend in from.
        /// </summary>
        public void Start(ProceduralFrame frame, HumanoidAction source, PreparedAction prepared, ProceduralAction kind, float ownership, bool blendsIn)
        {
            _ownershipAtStart = ownership;
            SnapshotWeight = _blendInLeft = blendsIn ? 1f : 0f;
            Weight = _blendOutLeft = 1f;
            _movedOut = false;
            _cutOff = false;
            _passedMark = false;
            bool swing = kind == ProceduralAction.Swing;
            _swings = swing;
            _interacts = kind == ProceduralAction.Interact;
            _held = 0f;
            _contactAhead = swing && prepared.HasMark;
            Contact = default;
            _pauseLeft = 0f;
            _landing = false;
            // A swing moves only the arm that swings it (the owner, 2026-12-08: "make it so it moves the arm it is using only").
            ArmOnly = swing && !prepared.WholeBody;
            IsPunch = swing && source.Name == MeleeSwingAnimation.Punch.StateName;
            // A light swing (the stun baton's Help stun) makes part of the chop's arc: a tap, not a blow.
            bool light = swing && !IsPunch && frame.Combat.ActionVariant == MeleeSwingAnimation.LightSwingVariant;
            Amplitude = light ? MeleeSwingAnimation.LightSwingAmplitude : 1f;
            Time = light && prepared.HasMark ? Mathf.Min(MeleeSwingAnimation.LightSwingStartSeconds, prepared.Mark * 0.9f) : 0f;
            Punch = IsPunch
                ? PunchVariation.For(frame.Combat.ActionSequence ^ frame.Root.GetInstanceID(), frame.Body.PunchVariety)
                : PunchVariation.None;
            PunchDrawShare = IsPunch ? frame.Body.PunchDrawShare : 0f;
            // A swing's windup stretches to the weapon's and a reach's to when the server lands it; a throw plays at clip speed, as
            // the game's do.
            WindupRate = !prepared.HasMark ? 1f
                : swing ? ActionClock.WindupRate(prepared.Mark - Time, frame.Combat.ActionWindup)
                : _interacts ? ActionClock.ReachRate(prepared.Mark, frame.Combat.ActionVariant, frame.Combat.ActionWindup)
                : 1f;
            _reaches = prepared.HasMark && _interacts && InteractionAnimation.UsesReachIk(frame.Combat.ActionVariant);
            // Both snap back quicker than their takes do, each punch a little differently.
            _followRate = IsPunch ? Mathf.Max(0.1f, frame.Body.PunchFollowThroughRate * Punch.FollowThroughScale)
                : swing ? Mathf.Max(0.1f, frame.Body.SwingFollowThroughRate) : 1f;
            // This frame advances the clock by a whole frame, as the Animator does on the frame its trigger is set.
            StartTime = UnityEngine.Time.time - UnityEngine.Time.deltaTime;
            MarkTime = float.NegativeInfinity;
            _markedAction = source;
            for (int i = 0; i < MaxTimedMarks; i++)
            {
                _markTimes[i] = float.NegativeInfinity;
            }
        }

        /// <summary>Runs the clock and the blends on by <paramref name="dt"/>; returns whether the action is on its way out.</summary>
        public bool Advance(ProceduralFrame frame, PreparedAction action, ActionClip clip, float dt)
        {
            ProceduralBodySettings body = frame.Body;
            HumanoidAction source = action.Source;
            // The clip's speed curve runs the action's clock faster or slower: its keys and marks keep their clip times.
            float speed = clip != null ? clip.SpeedAt(Time) : 1f;
            float held = Mathf.Min(dt, _pauseLeft);
            _pauseLeft -= held;
            float time = ActionClock.Advance(Time, (dt - held) * speed, action.Mark, WindupRate, _followRate);
            if (_contactAhead && time >= action.Mark)
            {
                _contactAhead = false;
                Contact = frame.Combat.Contact;
                _landing = Contact.Struck != StruckKind.Nothing;
                _pauseLeft = _landing ? ActionClock.PauseAtStrike(ref time, action.Mark, _followRate * speed, body.HitPauseSeconds) : 0f;
            }

            if (_landing && _pauseLeft <= 0f)
            {
                _landing = false;
                Landings++;
            }

            // Kept on the target, the clip waits at its contact, or as far past it as word of that took to get here.
            bool holds = _interacts && action.HasMark && frame.Combat.HoldsReach && time >= action.Mark;
            time = holds ? Mathf.Max(Time, action.Mark) : time;
            _held = Mathf.MoveTowards(_held, holds ? 1f : 0f, dt / HoldEaseSeconds);
            Time = Mathf.Min(time, source.Length);
            PassMarks(action);

            // A floor bend has the whole body to bring down, and longer until its contact.
            float blendIn = _swings && action.HasMark ? ActionClock.SwingBlendIn(source.BlendInSeconds, action.Mark / WindupRate, IsPunch)
                : !_reaches ? source.BlendInSeconds
                : ActionClock.ReachBlendIn(source.BlendInSeconds * (action.WholeBody ? 1.5f : 1f), action.Mark / WindupRate);
            _blendInLeft = Mathf.MoveTowards(_blendInLeft, 0f, dt / Mathf.Max(0.001f, blendIn));
            // A punch eases in too: at an even rate the arm starts and stops with a jerk.
            SnapshotWeight = _reaches || IsPunch ? ProceduralMath.SmoothStep(0f, 1f, _blendInLeft) : _blendInLeft;

            bool leaving = Time >= source.BlendOutStart;
            float blendOut = !_swings ? source.BlendOutSeconds
                : Mathf.Min(source.BlendOutSeconds, IsPunch ? body.PunchBlendOutSeconds : body.SwingBlendOutSeconds);
            // A floor bend leaves for the walk at once when the body moves, as the controller's exit on Speed does.
            _movedOut |= action.WholeBody && !leaving && frame.Motion.Velocity.magnitude > body.WholeBodyMoveExitSpeed;
            if (_movedOut)
            {
                leaving = true;
                blendOut = Mathf.Min(blendOut, body.WholeBodyMoveExitSeconds);
            }

            if (_cutOff)
            {
                leaving = true;
                blendOut = Mathf.Min(blendOut, body.StaggerCutSeconds);
            }

            if (leaving)
            {
                _blendOutLeft = Mathf.MoveTowards(_blendOutLeft, 0f, dt / Mathf.Max(0.001f, blendOut));
                Weight = ProceduralMath.SmoothStep(0f, 1f, _blendOutLeft);
            }

            return leaving;
        }

        /// <summary>
        /// The viewer's hold: the clock at <paramref name="time"/>, blended in, and blended out as far as the take's own blend-out
        /// would be by then at natural speed (never to nothing, so the action stays to be scrubbed back).
        /// </summary>
        public void HoldAt(PreparedAction action, float time)
        {
            HumanoidAction source = action.Source;
            Time = Mathf.Clamp(time, 0f, source.Length);
            SnapshotWeight = _blendInLeft = 0f;
            float outShare = source.BlendOutSeconds > 0f ? (Time - source.BlendOutStart) / source.BlendOutSeconds : 0f;
            _blendOutLeft = Mathf.Clamp(1f - outShare, 0.02f, 1f);
            Weight = ProceduralMath.SmoothStep(0f, 1f, _blendOutLeft);
            _passedMark = action.HasMark && Time >= action.Mark;
        }

        /// <summary>The action leaves at once, quickly.</summary>
        public void CutOff()
        {
            _cutOff = true;
            _landing = false;
        }

        /// <summary>A throw, which times its own release, played since: this action's marks are no longer the last one's.</summary>
        public void ForgetMarks() => _markedAction = null;

        /// <summary>When the action passed its mark named <paramref name="markName"/>; false when it has none or has not passed it yet.</summary>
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

        private void PassMarks(PreparedAction action)
        {
            if (action.HasMark && !_passedMark && Time >= action.Mark)
            {
                _passedMark = true;
                MarkTime = UnityEngine.Time.time;
            }

            IReadOnlyList<ActionMark> marks = action.Source.Marks;
            for (int i = 0; i < marks.Count && i < MaxTimedMarks; i++)
            {
                if (float.IsNegativeInfinity(_markTimes[i]) && Time >= marks[i].Time)
                {
                    _markTimes[i] = UnityEngine.Time.time;
                }
            }
        }
    }
}
