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
    /// aim steps aside while it plays, and the arm pulls the weapon's striking end toward the target. Left-handed, the
    /// right-handed capture plays mirrored. Phase 3 of Documents/architecture/2026-11_procedural-humanoid-animation.md.
    /// </summary>
    public sealed partial class ProceduralHumanoidAnimator
    {
        [SerializeField] private HumanoidActionLibrary _actionLibrary;

        private readonly Dictionary<(HumanoidAction, bool), PreparedAction> _preparedActions = new();
        private Transform[] _upperBodyBones;
        private Quaternion[] _actionSnapshot;
        private Quaternion[] _actionOutput;
        private PreparedAction _action;
        private bool _actionIsSwing;
        private float _actionTime;
        private float _actionWindupRate = 1f;
        private float _actionWeight;
        private float _actionSnapshotWeight;
        private float _actionOwnershipAtStart;
        private float _swingAimAside;
        private int _actionSequence;
        private bool _actionSequenceSeen;
        private bool _actionPassedStrike;
        private float _actionStartTime = float.NegativeInfinity;
        private float _actionStrikeTime = float.NegativeInfinity;
        private Vector3 _strikeTipRoot;
        private bool _hasStrikeTip;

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

        /// <summary>When the playing (or last) action passed its strike mark, or negative infinity before it has.</summary>
        public float ActionStrikeTime => _actionStrikeTime;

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
        }

        private float ActionOwnership => _action == null ? 0f : _actionWeight * Mathf.Lerp(_actionOwnershipAtStart, 1f, 1f - _actionSnapshotWeight);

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
                StartAction();
            }

            bool swinging = false;
            if (_action != null)
            {
                HumanoidAction source = _action.Source;
                _actionTime = Mathf.Min(ActionClock.Advance(_actionTime, dt, _action.Strike, _actionWindupRate), source.Length);
                if (_action.HasStrike && !_actionPassedStrike && _actionTime >= _action.Strike)
                {
                    _actionPassedStrike = true;
                    _actionStrikeTime = Time.time;
                }

                _actionSnapshotWeight = Mathf.MoveTowards(_actionSnapshotWeight, 0f, dt / Mathf.Max(0.001f, source.BlendInSeconds));
                bool leaving = _actionTime >= source.BlendOutStart;
                if (leaving)
                {
                    _actionWeight = Mathf.MoveTowards(_actionWeight, 0f, dt / Mathf.Max(0.001f, source.BlendOutSeconds));
                }

                swinging = _actionIsSwing && !leaving;
                if (_actionWeight <= 0f)
                {
                    _action = null;
                }
            }

            _swingAimAside = Mathf.MoveTowards(_swingAimAside, swinging ? 1f : 0f, dt * _body.SwingAimStepAsideRate);
        }

        private void StartAction()
        {
            HumanoidAction source = FindAction(_combat.Action, _combat.ActionVariant);
            if (source == null || source.Keys.Count == 0 || source.Part != ActionBodyPart.UpperBody)
            {
                // Only upper-body actions so far (the swings); whole-body ones come with the interactions.
                return;
            }

            EnsureUpperBody();
            float ownership = ActionOwnership;
            PreparedAction prepared = Prepare(source, _combat.WeaponInLeftHand);
            System.Array.Copy(_actionOutput, _actionSnapshot, _actionOutput.Length);
            _action = prepared;
            _actionIsSwing = _combat.Action == ProceduralAction.Swing;
            _actionOwnershipAtStart = ownership;
            _actionSnapshotWeight = 1f;
            _actionWeight = 1f;
            _actionTime = 0f;
            _actionWindupRate = prepared.HasStrike ? ActionClock.WindupRate(prepared.Strike, _combat.ActionWindup) : 1f;
            _actionPassedStrike = false;
            // This frame advances the clock by a whole frame, as the Animator does on the frame its trigger is set.
            _actionStartTime = Time.time - Time.deltaTime;
            _actionStrikeTime = float.NegativeInfinity;
            PredictStrikeTip();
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
                _ => null,
            };
            return actionName != null && _actionLibrary.TryGet(actionName, out HumanoidAction action) ? action : null;
        }

        /// <summary>An action's curve (mirrored for the left hand) and which of its bones are the upper body's, made once and kept.</summary>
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

            ActionCurve curve = new(source.KeyTimes(), poses);
            Dictionary<string, int> channelOf = new();
            for (int c = 0; c < curve.BoneCount; c++)
            {
                channelOf.TryAdd(curve.BoneNames[c], c);
            }

            int[] channels = new int[_upperBodyBones.Length];
            for (int b = 0; b < channels.Length; b++)
            {
                channels[b] = channelOf.TryGetValue(_upperBodyBones[b].name, out int channel) ? channel : -1;
            }

            bool hasStrike = source.TryGetMark(HumanoidAction.StrikeMark, out float strike);
            prepared = new PreparedAction
            {
                Source = source,
                Curve = curve,
                Channels = channels,
                Scratch = new Quaternion[curve.BoneCount],
                Mirrored = mirrored,
                HasStrike = hasStrike,
                Strike = hasStrike ? strike : 0f,
            };
            _preparedActions[(source, mirrored)] = prepared;
            return prepared;
        }

        private void EnsureUpperBody()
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
        }

        /// <summary>
        /// Writes the playing action over the stance on the upper body: the action's pose, blending in from the snapshot
        /// and out to the stance. Keeps what it wrote, the snapshot for the next action.
        /// </summary>
        private void ApplyActionPose()
        {
            EnsureUpperBody();
            if (_action == null)
            {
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
        }

        /// <summary>
        /// Where the striking end will be at contact, in root space: the action's strike pose on the upper body, on the
        /// hips the body has now (the bones still hold the last frame's pose; this frame's is written afterwards).
        /// </summary>
        private void PredictStrikeTip()
        {
            _hasStrikeTip = false;
            if (!_action.HasStrike)
            {
                return;
            }

            TwoBoneChain arm = _action.Mirrored ? _rig.ArmLeft : _rig.ArmRight;
            Vector3 tipInHand = StrikeTipInHand(arm.End, _action.Mirrored);
            Quaternion[] pose = _action.Scratch;
            _action.Curve.Evaluate(_action.Strike, pose, out _, out _);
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

            float strike = _action.Strike;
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

        private void DrawActionDebug()
        {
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
            public Quaternion[] Scratch;
            public bool Mirrored;
            public bool HasStrike;
            public float Strike;
        }
    }
}
