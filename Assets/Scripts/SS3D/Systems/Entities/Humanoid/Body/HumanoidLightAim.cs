using SS3D.Systems.Entities.Humanoid.Procedural;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Inventory.Items.Generic;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid
{
    /// <summary>
    /// A lit flashlight aimed at the cursor with the wrist (the owner, 2026-12-05: "the hand should rotate not just the light.
    /// should be a proper aim", then "more subtle. don't move the arm much, focus on the wrist rotating and the forearm a bit
    /// too, I don't want the character reaching out the arm"). While the body looks at a spot
    /// (<see cref="Hands.TryGetLookPoint"/>: the right button held in Help intent) and a hand holds a lit
    /// <see cref="HandheldLight"/>, the hand turns at the wrist until the flashlight's barrel points at the spot, and the
    /// forearm helps a little (<see cref="ForearmShare"/> of the turn, no more than <see cref="MaxForearmDegrees"/>). The upper
    /// arm stays where the hold pose has it, so the arm never reaches out. The grip and the fingers stay as the hold pose has
    /// them, and the item rides the hand. A spot the wrist cannot turn to (<see cref="MaxWristDegrees"/>) is aimed as far as it
    /// goes. <see cref="HandheldLightVisuals"/> then shines the light along the barrel (<see cref="Weight"/> says how far into the
    /// aim the hand is). It eases in and out without overshoot and follows the cursor loosely, as angles with the side kept while
    /// the cursor is behind the body, and the turns it asks of the arm follow at a capped speed
    /// (<see cref="LightAimFollower"/>, the owner: "the flashlight did snap into an inversed rotation... almost the same thing
    /// as the head turning"); the head is the procedural body's
    /// <c>LookLayer</c>, which also turns the torso, and the whole body follows a cursor far round
    /// (<c>HumanoidController.FaceLook</c>): the arm rides the chest, so this runs on whatever pose they leave.
    /// <para>
    /// Presentation only, on every client, from the same look point the head and the light read. It runs after the animation
    /// (the Animator, the procedural body at 10, the hold poses at 15, the reach at 20, a dragging hand at 22, a drop's aim at
    /// 25) and gives way to those, to a point or this arm holding something out (<see cref="HumanoidPointGesture.Takes"/>) and to
    /// an action that has the arms (<see cref="IsBlocked"/>). It turns bones toward targets, not by amounts, so a bone nothing poses again settles on the
    /// aim and does not build up. <see cref="Hands"/> adds it.
    /// </para>
    /// </summary>
    [DefaultExecutionOrder(27)]
    public sealed class HumanoidLightAim : MonoBehaviour
    {
        /// <summary>Into the aim and out of it: critically damped, so it settles without a bounce.</summary>
        private static readonly SpringShape RaiseSpring = new(5f, 1f, 0f);
        private static readonly SpringShape LowerSpring = new(4f, 1f, 0f);

        /// <summary>
        /// The light's aim follows the cursor as angles (<see cref="LightAimFollower"/>): this much of what is left per
        /// second, and no faster than <see cref="AimTurnRate"/> degrees a second, so a cursor going round behind the body is
        /// a turn to follow, not a snap (the owner: "almost the same thing as the head turning").
        /// </summary>
        public const float AimFollowRate = 10f;
        public const float AimTurnRate = 220f;

        /// <summary>
        /// The forearm's and the wrist's turns follow what the barrel needs at this rate per second, no faster than these
        /// degrees a second: the turn is a rotation whose axis flips when the barrel and the spot come to opposite ends, and
        /// that flip is a sweep at this speed, not a jump.
        /// </summary>
        private const float TurnFollowRate = 14f;
        private const float ForearmTurnSpeed = 240f;
        private const float WristTurnSpeed = 540f;

        /// <summary>The forearm takes this share of the turn the barrel needs, about the elbow, up to <see cref="MaxForearmDegrees"/>.</summary>
        public const float ForearmShare = 0.25f;
        public const float MaxForearmDegrees = 18f;

        /// <summary>
        /// The wrist takes the rest, up to this far from the hold pose, degrees. The hold pose has the barrel up and across the
        /// body, so it is a long way round to a spot on the floor ahead.
        /// </summary>
        public const float MaxWristDegrees = 110f;

        /// <summary>Another gesture holding the arm this much (0 to 1) means it is not free to aim.</summary>
        private const float BlockedWeight = 0.05f;

        /// <summary>Turning the hand moves the light a little, which moves the line to the spot: a second pass settles it.</summary>
        private const int WristPasses = 2;

        private sealed class Arm
        {
            public Transform Lower;
            public Transform Hand;

            public bool Complete => Lower != null && Hand != null;
        }

        private readonly Arm _left = new();
        private readonly Arm _right = new();
        private Ragdoll _ragdoll;
        private HumanoidReachIk _reach;
        private HumanoidDropPoint _drop;
        private HumanoidDragHold _drag;
        private HumanoidPointGesture _point;
        private ProceduralHumanoidAnimator _procedural;
        private Hands _hands;
        private HandheldLightVisuals _target;
        private HandSide _side;
        private bool _bound;
        private float _weight;
        private SecondOrderFloat _raise;
        private readonly LightAimFollower _follower = new();
        /// <summary>The forearm's and the wrist's turns from the hold pose, as followed, world space.</summary>
        private Quaternion _forearm = Quaternion.identity;
        private Quaternion _wrist = Quaternion.identity;
        private bool _hasTurns;

        /// <summary>How far into the aim the arm is, 0 to 1.</summary>
        public float Weight => _weight;

        /// <summary>The flashlight the arm is aiming, or lowering from; null when none.</summary>
        public HandheldLightVisuals Target => _weight > 0f ? _target : null;

        /// <summary>
        /// The arm cannot aim now: the body is down, or something else has it (a reach, a drop's aim, a drag, a point, holding
        /// something out, an action or a held loop of the procedural body).
        /// </summary>
        private bool IsBlocked(HandSide side)
        {
            if (_ragdoll != null && (_ragdoll.IsKnockedDown || _ragdoll.IsDowned))
            {
                return true;
            }

            if (_procedural == null)
            {
                TryGetComponent(out _procedural);
            }

            return (_reach != null && _reach.IsReaching)
                || (_drop != null && _drop.Weight > BlockedWeight)
                || (_drag != null && _drag.Weight > BlockedWeight)
                || (_point != null && _point.Takes(side) && _point.Weight > BlockedWeight)
                || (_procedural != null && _procedural.ArmTaken(side == HandSide.Left) > BlockedWeight);
        }

        private void Start()
        {
            Animator animator = GetComponent<Animator>();
            if (animator == null)
            {
                animator = GetComponentInChildren<Animator>();
            }

            if (animator == null || !animator.isHuman || animator.avatar == null)
            {
                enabled = false;
                return;
            }

            Collect(animator, true, _left);
            Collect(animator, false, _right);
            _ragdoll = GetComponent<Ragdoll>();
            _reach = GetComponent<HumanoidReachIk>();
            _drop = GetComponent<HumanoidDropPoint>();
            _drag = GetComponent<HumanoidDragHold>();
            _point = GetComponent<HumanoidPointGesture>();
            _hands = GetComponent<Hands>();
            _bound = true;
        }

        private static void Collect(Animator animator, bool left, Arm arm)
        {
            arm.Lower = animator.GetBoneTransform(left ? HumanBodyBones.LeftLowerArm : HumanBodyBones.RightLowerArm);
            arm.Hand = animator.GetBoneTransform(left ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand);
        }

        private void LateUpdate()
        {
            using Unity.Profiling.ProfilerMarker.AutoScope profiled = ProceduralProfiling.Overlays.Auto();
            if (!_bound || _hands == null)
            {
                return;
            }

            float dt = Time.deltaTime;
            Vector3 spot = default;
            HandheldLightVisuals light = null;
            HandSide side = default;
            bool wanted = _hands.TryGetLookPoint(out spot) && FindLitLight(out light, out side) && !IsBlocked(side);
            if (wanted && (light != _target || side != _side))
            {
                // A new light, or the same one in the other hand: the arm starts from the hold pose.
                _target = light;
                _side = side;
                _weight = 0f;
                _raise.Reset(0f);
                ForgetAim();
            }

            // A light that left the body's hands (dropped, thrown) is no longer the arm's to aim.
            bool carried = _target != null && _target.transform.IsChildOf(transform);
            wanted &= carried;
            _weight = Mathf.Clamp01(_raise.Update(wanted ? 1f : 0f, dt, wanted ? RaiseSpring : LowerSpring));
            if ((!wanted && _weight < 0.01f) || !carried)
            {
                _weight = 0f;
                _raise.Reset(0f);
                ForgetAim();
                if (!carried)
                {
                    _target = null;
                }

                return;
            }

            Arm arm = _side == HandSide.Left ? _left : _right;
            if (wanted)
            {
                PoseArm(arm, spot, dt);
            }
            else if (_hasTurns)
            {
                // Lowering: the arm lets go of the aim it had, as the weight fades.
                ApplyTurns(arm);
            }
        }

        private void ForgetAim()
        {
            _follower.Reset();
            _hasTurns = false;
        }

        /// <summary>The hand holding a lit flashlight: the selected hand's, else the other one's.</summary>
        private bool FindLitLight(out HandheldLightVisuals light, out HandSide side)
        {
            light = null;
            side = default;
            Hand selected = _hands.SelectedHand;
            bool found = false;
            foreach (Hand hand in _hands.PlayerHands)
            {
                if (hand == null)
                {
                    continue;
                }

                Item item = hand.ItemInHand;
                if (item == null || !item.TryGetComponent(out HandheldLightVisuals visuals) || !visuals.IsLit)
                {
                    continue;
                }

                if (!found || hand == selected)
                {
                    light = visuals;
                    side = hand.Side;
                    found = true;
                }
            }

            return found;
        }

        /// <summary>
        /// Works out the turns the barrel needs to point where the light follows the cursor (<see cref="LightAimFollower"/>),
        /// then lays the arm's followed turns (<see cref="HeadLookRules.FollowTurn"/>) over the pose it started from.
        /// </summary>
        private void PoseArm(Arm arm, Vector3 spot, float dt)
        {
            if (!arm.Complete || _target == null)
            {
                return;
            }

            Vector3 forward = Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;
            _target.GetBarrel(out Vector3 origin, out Vector3 barrel);
            Vector3 direction = _target.FollowToward(_follower, origin, spot, forward, dt);
            Quaternion lowerPose = arm.Lower.rotation;
            Quaternion handLocalPose = arm.Hand.localRotation;

            // The forearm helps a little, about the elbow: a share of the turn the barrel needs, capped. The upper arm stays.
            Quaternion forearmWanted = Quaternion.identity;
            Quaternion needed = Quaternion.FromToRotation(barrel, direction);
            float angle = Quaternion.Angle(Quaternion.identity, needed);
            if (angle > 0.01f)
            {
                float forearm = HeadLookRules.ForearmTurn(angle, ForearmShare, MaxForearmDegrees);
                forearmWanted = Quaternion.Slerp(Quaternion.identity, needed, forearm / angle);
                arm.Lower.rotation = forearmWanted * lowerPose;
            }

            // The wrist takes the rest, up to what a wrist does: turn the hand until the barrel points along the followed
            // direction. The turn moves the light a little, which moves the line, so a second pass settles it within the same
            // budget. This is what the wrist wants; the arm takes it as followed below.
            Quaternion handAfterForearm = arm.Hand.rotation;
            float budget = MaxWristDegrees;
            for (int pass = 0; pass < WristPasses && budget > 0.01f; pass++)
            {
                _target.GetBarrel(out origin, out barrel);
                Quaternion turn = HeadLookRules.LimitTurn(Quaternion.FromToRotation(barrel, direction), budget);
                budget -= Quaternion.Angle(Quaternion.identity, turn);
                arm.Hand.rotation = turn * arm.Hand.rotation;
            }

            Quaternion wristWanted = arm.Hand.rotation * Quaternion.Inverse(handAfterForearm);
            arm.Lower.rotation = lowerPose;
            arm.Hand.localRotation = handLocalPose;

            // A turn whose axis flips (the barrel and the direction at opposite ends of the hand's reach) is a sweep, not a snap.
            if (_hasTurns)
            {
                _forearm = HeadLookRules.FollowTurn(_forearm, forearmWanted, TurnFollowRate, ForearmTurnSpeed, dt);
                _wrist = HeadLookRules.FollowTurn(_wrist, wristWanted, TurnFollowRate, WristTurnSpeed, dt);
            }
            else
            {
                _forearm = forearmWanted;
                _wrist = wristWanted;
                _hasTurns = true;
            }

            ApplyTurns(arm);
        }

        /// <summary>Turns the forearm and the wrist by the followed turns, as far as the aim has risen (<see cref="Weight"/>).</summary>
        private void ApplyTurns(Arm arm)
        {
            if (!arm.Complete)
            {
                return;
            }

            arm.Lower.rotation = Quaternion.Slerp(Quaternion.identity, _forearm, _weight) * arm.Lower.rotation;
            arm.Hand.rotation = Quaternion.Slerp(Quaternion.identity, _wrist, _weight) * arm.Hand.rotation;
        }
    }
}
