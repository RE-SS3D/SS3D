using System.Collections.Generic;
using SS3D.Systems.Entities.Humanoid.Body;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural
{
    /// <summary>
    /// Sitting (catalog U23), laid over the posed body. A seat with an authored pose (<see cref="SeatPoseLibrary"/>, the
    /// viewer's Objects tab) puts every bone it names in that pose, the hips placed from the seat's spot; aiming or in a
    /// combat stance, the upper body keeps what the body posed. A seat without one sits procedurally: the hips go to the seat
    /// (<see cref="ProceduralBodyState.SeatHips"/>), tipped back a little, the legs bend so the feet rest on the floor in
    /// front of it, and free hands rest on the thighs; everything above the hips keeps what the body posed (the aim, a held
    /// item, the look). Seated, the body flops with the seat's motion (<see cref="SeatFlop"/>).
    /// <para>
    /// Sitting down and getting up are never snapped (owner, 2026-12-15). The server moves the root at once, so whenever the
    /// body takes or leaves a seat, or its root jumps while it does, this layer starts from the pose the body showed last
    /// frame and eases into the new one over the sit-down's or get-up's time (<see cref="SeatRules"/>), the torso leaning
    /// forward over the knees on the way, as a body does to sit or stand. Restarting from what was shown keeps it continuous
    /// whichever arrives first on this peer: the seat's change or the root's.
    /// </para>
    /// </summary>
    internal sealed class SeatLayer
    {
        /// <summary>A root that moves further than this in a frame, metres (squared), or turns more than <see cref="JumpDegrees"/>, jumped.</summary>
        private const float JumpDistanceSquared = 0.04f;
        /// <remarks>Above a spinning seat's turn in a slow frame (540°/s at 9 fps), which is a turn, not a jump.</remarks>
        private const float JumpDegrees = 60f;
        /// <summary>A root jump that arrives after the seat's change gets at least this long to ease, seconds.</summary>
        private const float ShortestCarrySeconds = 0.3f;

        private Transform[] _bones;
        private Quaternion[] _shown;
        private Quaternion[] _from;
        private Vector3 _shownHips;
        private Quaternion _shownHipsRotation;
        private Vector3 _fromHips;
        private Quaternion _fromHipsRotation;
        private bool _hasShown;
        /// <summary>Each authored pose's bones on this rig, by the pose's bone order (null where the rig has none).</summary>
        private readonly Dictionary<HumanoidKeyPose, Transform[]> _poseBones = new();
        private readonly SeatFlop _flop = new();
        private HashSet<Transform> _upperBody;
        private bool _wasSeated;
        private Vector3 _lastRoot;
        private float _lastYaw;

        /// <summary>1 at the start of a carry from the pose shown before, 0 once it has eased out.</summary>
        private float _carry;
        private float _carrySeconds = 1f;
        /// <summary>Seconds left of the sit-down or get-up, for a root jump that arrives during it.</summary>
        private float _transitionLeft;

        /// <summary>The body is sitting, or easing in or out of a seat.</summary>
        public bool Active => _wasSeated || _carry > 0f;

        /// <summary>The body is easing between poses: it poses every frame meanwhile.</summary>
        public bool Moving => _carry > 0f;

        public void Apply(ProceduralFrame frame, float dt)
        {
            ProceduralRig rig = frame.Rig;
            Ensure(rig);
            ProceduralBodyState state = frame.State;
            bool seated = state.Seated && frame.Standing;
            Transform root = frame.Root;
            bool jumped = _hasShown && ((root.position - _lastRoot).sqrMagnitude > JumpDistanceSquared
                || Mathf.Abs(Mathf.DeltaAngle(root.eulerAngles.y, _lastYaw)) > JumpDegrees);
            _lastRoot = root.position;
            _lastYaw = root.eulerAngles.y;

            if (!frame.Standing)
            {
                // Knocked down or Downed out of the seat: the ragdoll and the floor take the body from the seated pose.
                _wasSeated = false;
                _carry = 0f;
                _transitionLeft = 0f;
                _flop.Reset();
                Remember(rig);
                return;
            }

            if (_hasShown && seated != _wasSeated)
            {
                Begin(seated ? SeatRules.SitDownSeconds : SeatRules.GetUpSeconds);
            }
            else if (_hasShown && jumped && (state.HasSeat || _transitionLeft > 0f))
            {
                Begin(Mathf.Max(_transitionLeft, ShortestCarrySeconds));
            }

            _wasSeated = seated;
            if (seated)
            {
                PoseSeated(frame);
                _flop.Apply(frame, dt, jumped, 1f - _carry);
            }
            else
            {
                _flop.Reset();
            }

            if (_carry > 0f)
            {
                float eased = Mathf.SmoothStep(0f, 1f, _carry);
                CarryFrom(rig, eased);
                LeanOverKnees(frame, seated ? state.SeatFacing : root.rotation, Mathf.Sin(Mathf.PI * (1f - _carry)));
                _carry = Mathf.Max(0f, _carry - (dt / _carrySeconds));
                _transitionLeft = Mathf.Max(0f, _transitionLeft - dt);
            }

            Remember(rig);
        }

        private void Ensure(ProceduralRig rig)
        {
            if (_bones != null)
            {
                return;
            }

            _bones = rig.WholeBodyBones();
            _upperBody = new HashSet<Transform>(rig.UpperBodyBones());
            _shown = new Quaternion[_bones.Length];
            _from = new Quaternion[_bones.Length];
        }

        /// <summary>Starts easing from the pose shown last frame into what the body poses now, over <paramref name="seconds"/>.</summary>
        private void Begin(float seconds)
        {
            System.Array.Copy(_shown, _from, _shown.Length);
            _fromHips = _shownHips;
            _fromHipsRotation = _shownHipsRotation;
            _carry = 1f;
            _carrySeconds = Mathf.Max(0.05f, seconds);
            _transitionLeft = seconds;
        }

        private void Remember(ProceduralRig rig)
        {
            for (int i = 0; i < _bones.Length; i++)
            {
                _shown[i] = _bones[i].localRotation;
            }

            _shownHips = rig.Hips.position;
            _shownHipsRotation = rig.Hips.rotation;
            _hasShown = true;
        }

        /// <summary>The pose shown before, <paramref name="weight"/> of the way (1 is all of it).</summary>
        private void CarryFrom(ProceduralRig rig, float weight)
        {
            rig.Hips.SetPositionAndRotation(
                Vector3.Lerp(rig.Hips.position, _fromHips, weight),
                Quaternion.Slerp(rig.Hips.rotation, _fromHipsRotation, weight));
            for (int i = 0; i < _bones.Length; i++)
            {
                _bones[i].localRotation = Quaternion.Slerp(_bones[i].localRotation, _from[i], weight);
            }
        }

        /// <summary>Hips on the seat, the legs bent to the floor in front of it, the hands on the thighs when they are free.</summary>
        private void PoseSeated(ProceduralFrame frame)
        {
            if (frame.State.SeatPose != null)
            {
                PoseAuthored(frame, frame.State.SeatPose);
                return;
            }

            ProceduralRig rig = frame.Rig;
            ProceduralBodySettings settings = frame.Body;
            Transform root = frame.Root;
            Quaternion facing = frame.State.SeatFacing;
            Quaternion toRoot = Quaternion.Inverse(root.rotation);

            // The stance's hips and feet, as the body faces: taken before the hips move, which moves everything below them.
            Quaternion hipsInRoot = toRoot * rig.Hips.rotation;
            Quaternion leftFoot = toRoot * rig.LegLeft.End.rotation;
            Quaternion rightFoot = toRoot * rig.LegRight.End.rotation;

            Vector3 hips = frame.State.SeatHips;
            rig.Hips.SetPositionAndRotation(hips, facing * Quaternion.Euler(-settings.SeatHipsTilt, 0f, 0f) * hipsInRoot);

            Vector3 floor = new(hips.x, root.position.y, hips.z);
            Vector3 knees = (facing * Vector3.forward) + (Vector3.up * 0.3f);
            PlaceFoot(rig.LegLeft, floor, facing, -1f, frame.Measure.Left.AnkleRoot.y, leftFoot, knees, settings);
            PlaceFoot(rig.LegRight, floor, facing, 1f, frame.Measure.Right.AnkleRoot.y, rightFoot, knees, settings);

            if (frame.Combat.Mode == HumanoidCombatMode.Peaceful)
            {
                RestHand(frame, rig.ArmLeft, rig.LegLeft, facing, -1f, settings);
                RestHand(frame, rig.ArmRight, rig.LegRight, facing, 1f, settings);
            }
        }

        /// <summary>
        /// The seat's authored pose: every bone it names, and the hips from the seat's spot. In a combat stance the spine, chest
        /// and arms keep what the body posed, so the aim and the gun hold still work seated.
        /// </summary>
        private void PoseAuthored(ProceduralFrame frame, HumanoidKeyPose pose)
        {
            ProceduralRig rig = frame.Rig;
            if (!_poseBones.TryGetValue(pose, out Transform[] bones))
            {
                bones = new Transform[pose.BoneCount];
                for (int i = 0; i < bones.Length; i++)
                {
                    bones[i] = rig.FindBone(pose.GetBoneName(i));
                }

                _poseBones[pose] = bones;
            }

            bool keepsUpperBody = frame.Combat.Mode != HumanoidCombatMode.Peaceful;
            for (int i = 0; i < bones.Length; i++)
            {
                Transform bone = bones[i];
                if (bone != null && bone != rig.Hips && !(keepsUpperBody && _upperBody.Contains(bone)))
                {
                    bone.localRotation = pose.GetLocalRotation(i);
                }
            }

            Quaternion facing = frame.State.SeatFacing;
            rig.Hips.SetPositionAndRotation(frame.State.SeatSpot + (facing * (pose.HipsPosition * rig.BodyScale)), facing * pose.HipsRotation);
        }

        private static void PlaceFoot(TwoBoneChain leg, Vector3 floor, Quaternion facing, float side, float ankleHeight,
            Quaternion footInRoot, Vector3 kneePole, ProceduralBodySettings settings)
        {
            Vector3 ankle = floor + (facing * new Vector3(side * settings.SeatFootSpread, ankleHeight, settings.SeatFootForward));
            leg.Solve(ankle, kneePole);
            leg.End.rotation = facing * footInRoot;
        }

        private static void RestHand(ProceduralFrame frame, TwoBoneChain arm, TwoBoneChain leg, Quaternion facing, float side,
            ProceduralBodySettings settings)
        {
            Vector3 onThigh = Vector3.Lerp(leg.Upper.position, leg.Lower.position, settings.SeatHandAlongThigh)
                + (Vector3.up * settings.SeatHandAboveThigh) + (facing * Vector3.right * (side * settings.SeatHandOut));
            Quaternion hand = arm.End.rotation;
            arm.Solve(onThigh, frame.ElbowPole(side));
            arm.End.rotation = hand;
        }

        /// <summary>Leans the torso forward over the knees, as a body does to sit down or stand up: <paramref name="share"/> of the way.</summary>
        private static void LeanOverKnees(ProceduralFrame frame, Quaternion facing, float share)
        {
            if (share <= 0f)
            {
                return;
            }

            Transform spine = frame.Rig.Spine;
            Vector3 right = facing * Vector3.right;
            spine.rotation = Quaternion.AngleAxis(share * frame.Body.SeatTransitionLean, right) * spine.rotation;
        }
    }
}
