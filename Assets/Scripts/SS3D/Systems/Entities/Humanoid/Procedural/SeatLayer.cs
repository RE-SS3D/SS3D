using System.Collections.Generic;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Shuttles;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural
{
    /// <summary>
    /// Sitting (catalog U23). <see cref="Pose"/> sits the walking body down, under everything that is aimed, thrown, swung or
    /// looked at, so those play seated as they do standing and solve from the seated shoulders. A seat with an authored pose
    /// (<see cref="SeatPoseLibrary"/>, the viewer's Objects tab) puts every bone it names in that pose, the hips placed from
    /// the seat's spot; the arms and torso that a combat stance, an action or a throw holds keep what the body posed. A seat
    /// without one sits procedurally: the hips go to the seat (<see cref="ProceduralBodyState.SeatHips"/>), tipped back a
    /// little, the legs bend so the feet rest on the floor in front of it, and free hands rest on the thighs; everything
    /// above the hips keeps what the body posed. Seated, the body flops with the seat's motion (<see cref="SeatFlop"/>), unless
    /// it holds on to handles: then the hands go with those from where the authored pose has them (<see cref="FollowHandles"/>).
    /// <para>
    /// Sitting down and getting up are never snapped (owner, 2026-12-15). The server moves the root at once, so whenever the
    /// body takes or leaves a seat, or its root jumps while it does, this layer starts from the pose the body showed last
    /// frame and eases into the new one over the sit-down's or get-up's time (<see cref="SeatRules"/>), the torso leaning
    /// forward over the knees on the way, as a body does to sit or stand (<see cref="Carry"/>, last, over the whole pose).
    /// Restarting from what was shown keeps it continuous whichever arrives first on this peer: the seat's change or the
    /// root's.
    /// </para>
    /// </summary>
    internal sealed class SeatLayer
    {
        /// <summary>A root that moves further than this in a frame, metres, or turns more than <see cref="JumpDegrees"/>, jumped.</summary>
        private const float JumpDistance = 0.2f;
        /// <summary>Once seated, one that a seat could have carried it at this speed, m/s, is no jump: a slow frame's drive isn't eased.</summary>
        private const float FastestSeat = 6f;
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
        /// <summary>How much of each arm the stance takes while it holds, 0 to 1 (<see cref="TrackStanceArms"/>).</summary>
        private float _stanceLeft = 1f;
        private float _stanceRight = 1f;
        private bool _inStance;
        /// <summary>Where the hands hold the seat's handles this frame, and how much of each does.</summary>
        private Pose _leftOnHandle;
        private Pose _rightOnHandle;
        private float _leftHolds;
        private float _rightHolds;
        private Quaternion[] _standing = System.Array.Empty<Quaternion>();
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

        /// <summary>The moving grid under the body took it along, and the pose it eases from with it.</summary>
        public void Carry(in GridShift shift)
        {
            _shownHips = shift.Point(_shownHips);
            _shownHipsRotation = shift.Rotation(_shownHipsRotation);
            _fromHips = shift.Point(_fromHips);
            _fromHipsRotation = shift.Rotation(_fromHipsRotation);
            _lastRoot = shift.Point(_lastRoot);
            _lastYaw += shift.Degrees;
            _flop.Carry(shift);
        }

        /// <summary>
        /// Sits the body in its seat, before what is aimed, thrown and swung is laid on it. <paramref name="gun"/> is the hold of
        /// the gun it aims or lowers (<see cref="AimLayer.GunHold"/>).
        /// </summary>
        public void Pose(ProceduralFrame frame, ActionPlayer actions, in ProceduralCombatState gun, float combatBlend, float dt)
        {
            _leftHolds = 0f;
            _rightHolds = 0f;
            ProceduralRig rig = frame.Rig;
            Ensure(rig);
            ProceduralBodyState state = frame.State;
            bool seated = state.Seated && frame.Standing;
            Transform root = frame.Root;
            float carried = seated && _wasSeated && _transitionLeft <= 0f ? FastestSeat * dt : 0f;
            bool jumped = _hasShown && (Vector3.Distance(root.position, _lastRoot) > Mathf.Max(JumpDistance, carried)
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
                TrackStanceArms(frame, gun, combatBlend, dt);
                PoseSeated(frame, Held(actions, combatBlend));
            }

            if (seated && !state.HasSeatHandles)
            {
                _flop.Apply(frame, dt, jumped, 1f - _carry);
            }
            else
            {
                _flop.Reset();
            }
        }

        /// <summary>
        /// The hands back on the handles, once the aim and the look have turned the torso and the arms with it: those stay where
        /// they are however the body above them turns. The arms bend to it.
        /// </summary>
        public void HoldHandles(ProceduralFrame frame)
        {
            HoldHandle(frame.Rig.ArmLeft, _leftOnHandle, _leftHolds);
            HoldHandle(frame.Rig.ArmRight, _rightOnHandle, _rightHolds);
        }

        private static void HoldHandle(TwoBoneChain arm, Pose handle, float weight)
        {
            if (weight <= 0f)
            {
                return;
            }

            Quaternion hand = arm.End.rotation;
            arm.Shift(Vector3.Lerp(arm.End.position, handle.position, weight));
            arm.End.rotation = Quaternion.Slerp(hand, handle.rotation, weight);
        }

        /// <summary>Eases into or out of the seat over the whole finished pose, and remembers what the body shows.</summary>
        public void Carry(ProceduralFrame frame, float dt)
        {
            ProceduralRig rig = frame.Rig;
            Ensure(rig);
            if (_carry > 0f)
            {
                float eased = Mathf.SmoothStep(0f, 1f, _carry);
                CarryFrom(rig, eased);
                LeanOverKnees(frame, _wasSeated ? frame.State.SeatFacing : frame.Root.rotation, Mathf.Sin(Mathf.PI * (1f - _carry)));
                _carry = Mathf.Max(0f, _carry - (dt / _carrySeconds));
                _transitionLeft = Mathf.Max(0f, _transitionLeft - dt);
            }

            Remember(rig);
        }

        /// <summary>
        /// How much of the torso and each arm is not the seat's: what a combat stance aims, or an action or throw holds. A floor
        /// bend, a kneel and wall work are not played seated, so they hold nothing.
        /// </summary>
        private (float Torso, float Left, float Right) Held(ActionPlayer actions, float combatBlend)
        {
            float left = combatBlend * _stanceLeft;
            float right = combatBlend * _stanceRight;
            if (actions.Current != null && actions.Current.WholeBody)
            {
                return (combatBlend, left, right);
            }

            return (Mathf.Max(combatBlend, actions.Ownership), Mathf.Max(left, actions.LeftArmOwnership),
                Mathf.Max(right, actions.RightArmOwnership));
        }

        /// <summary>
        /// A stance takes both arms, but on handles a gun aimed in one hand takes only that one: the other stays on them. Changing
        /// hands or holds while aiming eases over.
        /// </summary>
        private void TrackStanceArms(ProceduralFrame frame, in ProceduralCombatState gun, float combatBlend, float dt)
        {
            bool oneArm = frame.State.HasSeatHandles && gun.GunInOneHand && !gun.DualWield;
            float left = oneArm && !gun.WeaponInLeftHand ? 0f : 1f;
            float right = oneArm && gun.WeaponInLeftHand ? 0f : 1f;
            float step = _inStance ? dt / Mathf.Max(0.01f, frame.Body.StanceBlendSeconds) : 1f;
            _stanceLeft = Mathf.MoveTowards(_stanceLeft, left, step);
            _stanceRight = Mathf.MoveTowards(_stanceRight, right, step);
            _inStance = combatBlend > 0f;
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
        private void PoseSeated(ProceduralFrame frame, (float Torso, float Left, float Right) held)
        {
            if (frame.State.SeatPose != null)
            {
                PoseAuthored(frame, frame.State.SeatPose, held);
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
                RestHand(frame, rig.ArmLeft, rig.LegLeft, facing, -1f, 1f - held.Left);
                RestHand(frame, rig.ArmRight, rig.LegRight, facing, 1f, 1f - held.Right);
            }
        }

        /// <summary>
        /// The seat's authored pose: every bone it names, and the hips from the seat's spot. The torso and arms keep what the
        /// body posed as far as they are <paramref name="held"/>, the torso facing as it does standing, however the seat turns
        /// the hips.
        /// </summary>
        private void PoseAuthored(ProceduralFrame frame, HumanoidKeyPose pose, (float Torso, float Left, float Right) held)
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

            Quaternion spine = Quaternion.Inverse(frame.Root.rotation) * rig.Spine.rotation;
            Transform leftArm = rig.ShoulderLeft != null ? rig.ShoulderLeft : rig.ArmLeft.Upper;
            Transform rightArm = rig.ShoulderRight != null ? rig.ShoulderRight : rig.ArmRight.Upper;
            Quaternion facing = frame.State.SeatFacing;
            Vector3 hips = frame.State.SeatSpot + (facing * (pose.HipsPosition * rig.BodyScale));
            Quaternion hipsRotation = facing * pose.HipsRotation;
            if (frame.State.HasSeatHandles)
            {
                FindHandles(frame, pose, bones, hips, hipsRotation);
            }

            for (int i = 0; i < bones.Length; i++)
            {
                Transform bone = bones[i];
                if (bone == null || bone == rig.Hips)
                {
                    continue;
                }

                float keep = !_upperBody.Contains(bone) ? 0f
                    : bone.IsChildOf(leftArm) ? held.Left
                    : bone.IsChildOf(rightArm) ? held.Right : held.Torso;
                bone.localRotation = Quaternion.Slerp(pose.GetLocalRotation(i), bone.localRotation, keep);
            }

            rig.Hips.SetPositionAndRotation(hips, hipsRotation);
            rig.Spine.rotation = Quaternion.Slerp(rig.Spine.rotation, frame.Root.rotation * spine, held.Torso);
            if (frame.State.HasSeatHandles)
            {
                FollowHandles(frame, held);
            }
        }

        /// <summary>
        /// Where the hands hold the handles as they are turned: where the whole authored pose puts them, whatever the stance does
        /// with the torso. Leaves the bones as they were.
        /// </summary>
        private void FindHandles(ProceduralFrame frame, HumanoidKeyPose pose, Transform[] bones, Vector3 hips, Quaternion hipsRotation)
        {
            ProceduralRig rig = frame.Rig;
            if (_standing.Length < bones.Length)
            {
                _standing = new Quaternion[bones.Length];
            }

            for (int i = 0; i < bones.Length; i++)
            {
                if (bones[i] != null && bones[i] != rig.Hips)
                {
                    _standing[i] = bones[i].localRotation;
                    bones[i].localRotation = pose.GetLocalRotation(i);
                }
            }

            rig.Hips.GetPositionAndRotation(out Vector3 standingHips, out Quaternion standingRotation);
            rig.Hips.SetPositionAndRotation(hips, hipsRotation);
            _leftOnHandle = WithHandles(rig.ArmLeft.End, frame.State.SeatHandlesPivot, frame.State.SeatHandlesTurn);
            _rightOnHandle = WithHandles(rig.ArmRight.End, frame.State.SeatHandlesPivot, frame.State.SeatHandlesTurn);
            rig.Hips.SetPositionAndRotation(standingHips, standingRotation);
            for (int i = 0; i < bones.Length; i++)
            {
                if (bones[i] != null && bones[i] != rig.Hips)
                {
                    bones[i].localRotation = _standing[i];
                }
            }
        }

        /// <summary>
        /// Turns the hands with the handles they hold, the shoulders following a little so the outer arm reaches. A hand an action
        /// or a stance holds is off them as far as it is <paramref name="held"/>.
        /// </summary>
        private void FollowHandles(ProceduralFrame frame, (float Torso, float Left, float Right) held)
        {
            Transform spine = frame.Rig.Spine;
            float share = frame.Body.SeatHandlesTorsoShare * (1f - held.Torso);
            spine.rotation = Quaternion.Slerp(Quaternion.identity, frame.State.SeatHandlesTurn, share) * spine.rotation;
            _leftHolds = 1f - held.Left;
            _rightHolds = 1f - held.Right;
            HoldHandles(frame);
        }

        private static Pose WithHandles(Transform hand, Vector3 pivot, Quaternion turned) =>
            new(pivot + (turned * (hand.position - pivot)), turned * hand.rotation);

        private static void PlaceFoot(TwoBoneChain leg, Vector3 floor, Quaternion facing, float side, float ankleHeight,
            Quaternion footInRoot, Vector3 kneePole, ProceduralBodySettings settings)
        {
            Vector3 ankle = floor + (facing * new Vector3(side * settings.SeatFootSpread, ankleHeight, settings.SeatFootForward));
            leg.Solve(ankle, kneePole);
            leg.End.rotation = facing * footInRoot;
        }

        private static void RestHand(ProceduralFrame frame, TwoBoneChain arm, TwoBoneChain leg, Quaternion facing, float side,
            float weight)
        {
            if (weight <= 0f)
            {
                return;
            }

            ProceduralBodySettings settings = frame.Body;
            Vector3 onThigh = Vector3.Lerp(leg.Upper.position, leg.Lower.position, settings.SeatHandAlongThigh)
                + (Vector3.up * settings.SeatHandAboveThigh) + (facing * Vector3.right * (side * settings.SeatHandOut));
            Quaternion upper = arm.Upper.localRotation;
            Quaternion lower = arm.Lower.localRotation;
            Quaternion end = arm.End.localRotation;
            Quaternion hand = arm.End.rotation;
            arm.Solve(onThigh, frame.ElbowPole(side));
            arm.End.rotation = hand;
            arm.Upper.localRotation = Quaternion.Slerp(upper, arm.Upper.localRotation, weight);
            arm.Lower.localRotation = Quaternion.Slerp(lower, arm.Lower.localRotation, weight);
            arm.End.localRotation = Quaternion.Slerp(end, arm.End.localRotation, weight);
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
