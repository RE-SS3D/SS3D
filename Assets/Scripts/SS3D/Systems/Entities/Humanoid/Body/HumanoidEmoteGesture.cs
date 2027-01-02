using System.Collections.Generic;
using SS3D.Systems.Combat;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Entities.Humanoid.Procedural;
using SS3D.Systems.Inventory.Containers;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid
{
    /// <summary>
    /// A body doing an emote with itself: a wave, a salute, a clap, a bow, a nod, a shake of the head or a shrug
    /// (<see cref="EmoteGestureCurves"/>), over whatever its legs do. A new emote lets the running one go first. The arms give way
    /// to what else needs them, as a pointing arm does; a knocked down or Downed body stops altogether.
    /// <para>
    /// Presentation only, on every client. It runs after the animation and the other gestures (a pointing hand at 26, a
    /// flashlight's aim at 27) and before the handcuffed pose (31), through <see cref="BoneSet"/>s, so a bone nothing poses again
    /// never builds up. The speech emitter adds it to a body with hands at its first emote.
    /// </para>
    /// </summary>
    [AddComponentMenu("")]
    [DefaultExecutionOrder(28)]
    public sealed class HumanoidEmoteGesture : MonoBehaviour
    {
        /// <summary>How fast a gesture that is cut short lets go, arms wanted elsewhere give way, and hands go to a gun or off it, seconds.</summary>
        private const float LetGoSeconds = 0.2f;

        /// <summary>The spine takes this share of a bow, the chest the rest.</summary>
        private const float SpineShare = 0.55f;

        /// <summary>The forearm takes this share of the turn that brings the palm round, so the wrist isn't wrung.</summary>
        private const float ForearmRollShare = 0.6f;
        private const float MaxForearmRoll = 80f;

        /// <summary>A hand from the wrist to the fingertips, in lengths of the palm (wrist to middle knuckle).</summary>
        private const float HandInPalms = 1.8f;

        private readonly EmoteArm _left = new(HandSide.Left);
        private readonly EmoteArm _right = new(HandSide.Right);
        private readonly EmoteArm[] _arms;
        private BoneSet _torso;
        private Transform _spine;
        private Transform _chest;
        private Transform _head;
        /// <summary>From the bone's axes to the body's own (right, up, forward), in the avatar's rest pose.</summary>
        private Quaternion _bodyFromChest;
        private Quaternion _bodyFromHead;
        private Ragdoll _ragdoll;
        private HumanoidPointGesture _point;
        private Hands _hands;
        private ProceduralHumanoidAnimator _body;
        private bool _bound;

        private EmoteGesture _gesture;
        private HandSide _side;
        private float _elapsed;
        private EmoteGesture _next;
        private HandSide _nextSide;
        private bool _raisesArms;
        private bool _nextRaisesArms;
        private float _hold;
        private float _armsFree;
        /// <summary>How far both hands are kept on their gun, 0 to 1. Raised or lowered it is held from one frame to the next, so this eases.</summary>
        private float _gunKept;
        /// <summary>How both hands held the gun last, and the arm it is in: they are eased off it from there.</summary>
        private SupportGrip _grip;
        private EmoteArm _holding;

        public HumanoidEmoteGesture()
        {
            _arms = new[] { _left, _right };
            _holding = _right;
        }

        /// <summary>The emote being done, or <see cref="EmoteGesture.None"/>.</summary>
        public EmoteGesture Playing => _gesture;

        /// <summary>How far into it the body is, 0 to 1.</summary>
        public float Weight { get; private set; }

        /// <summary>How far into it the arms are: less than <see cref="Weight"/> while something else needs them, none if they stay out of it.</summary>
        public float ArmWeight => _raisesArms ? Weight * _armsFree : 0f;

        /// <summary>The arm that does a gesture of one arm.</summary>
        public HandSide Side => _side;

        /// <summary>Starts <paramref name="gesture"/>, after the one running has let go. <paramref name="side"/> is the arm, for one of one arm.</summary>
        /// <param name="raisesArms">False leaves both arms as they are, and only the shoulders and back do it.</param>
        public void Play(EmoteGesture gesture, HandSide side, bool raisesArms = true)
        {
            if (gesture == EmoteGesture.None)
            {
                return;
            }

            _next = gesture;
            _nextSide = side;
            _nextRaisesArms = raisesArms;
            if (_gesture == EmoteGesture.None)
            {
                StartNext();
            }
        }

        private void StartNext()
        {
            (_gesture, _side, _raisesArms, _next) = (_next, _nextSide, _nextRaisesArms, EmoteGesture.None);
            _elapsed = 0f;
            _hold = 1f;
            _armsFree = IsArmWanted ? 0f : 1f;
            _gunKept = HoldsWithBoth() ? 1f : 0f;
        }

        /// <summary>
        /// A reach, a swing, a throw, a drop's aim, a drag or a point has the arms, or this one holds something out. The other one
        /// doing that is no matter: it is full, and a gesture of both arms leaves a full hand alone.
        /// </summary>
        private bool IsArmWanted => _point != null && (_point.IsBlocked || _point.Takes(_side));

        private bool IsDown => _ragdoll != null && (_ragdoll.IsKnockedDown || _ragdoll.IsDowned);

        private void Awake()
        {
            Animator animator = GetComponent<Animator>();
            if (animator == null || !animator.isHuman || animator.avatar == null)
            {
                enabled = false;
                return;
            }

            Dictionary<string, Quaternion> rest = new();
            foreach (SkeletonBone bone in animator.avatar.humanDescription.skeleton)
            {
                rest[bone.name] = bone.rotation;
            }

            _spine = animator.GetBoneTransform(HumanBodyBones.Spine);
            _head = animator.GetBoneTransform(HumanBodyBones.Head);
            // The avatar maps no chest bone.
            _chest = Find(_spine, HumanoidBoneNames.Chest);
            _left.Bind(animator, transform, rest);
            _right.Bind(animator, transform, rest);
            _bound = _spine != null && _head != null && _chest != null && _left.IsBound && _right.IsBound;
            enabled = _bound;
            if (!_bound)
            {
                return;
            }

            _bodyFromChest = Quaternion.Inverse(EmoteArm.RestRotation(_chest, transform, rest));
            _bodyFromHead = Quaternion.Inverse(EmoteArm.RestRotation(_head, transform, rest));
            _torso = new BoneSet(new List<Transform> { _spine, _chest, _head, _left.Shoulder, _right.Shoulder });
            _ragdoll = GetComponent<Ragdoll>();
            _point = GetComponent<HumanoidPointGesture>();
            _hands = GetComponent<Hands>();
        }

        private static Transform Find(Transform under, string boneName)
        {
            if (under == null)
            {
                return null;
            }

            foreach (Transform bone in under.GetComponentsInChildren<Transform>())
            {
                if (bone.name == boneName)
                {
                    return bone;
                }
            }

            return null;
        }

        private void LateUpdate()
        {
            using Unity.Profiling.ProfilerMarker.AutoScope profiled = ProceduralProfiling.Overlays.Auto();
            if (_gesture == EmoteGesture.None)
            {
                return;
            }

            float step = Time.deltaTime / LetGoSeconds;
            _elapsed += Time.deltaTime;
            _hold = Mathf.MoveTowards(_hold, _next == EmoteGesture.None ? 1f : 0f, step);
            _armsFree = Mathf.MoveTowards(_armsFree, IsArmWanted ? 0f : 1f, step);
            EmotePose pose = EmoteGestureCurves.At(_gesture, _elapsed);
            Weight = pose.Weight * Mathf.SmoothStep(0f, 1f, _hold);
            if (IsDown || _hold <= 0f || _elapsed >= EmoteGestureCurves.Seconds(_gesture))
            {
                Stop();
                return;
            }

            Pose(pose, step);
        }

        private void Stop()
        {
            ReleaseAll();
            Weight = 0f;
            _gesture = EmoteGesture.None;
            if (_next != EmoteGesture.None && !IsDown)
            {
                StartNext();
            }

            _next = EmoteGesture.None;
        }

        private void OnDisable()
        {
            _next = EmoteGesture.None;
            if (_bound && _gesture != EmoteGesture.None)
            {
                Stop();
            }
        }

        private void ReleaseAll()
        {
            _left.Bones.Release();
            _right.Bones.Release();
            _torso.Release();
        }

        private void Pose(EmotePose pose, float step)
        {
            _torso.Begin();
            _left.Bones.Begin();
            _right.Bones.Begin();
            _gunKept = Mathf.MoveTowards(_gunKept, HoldsWithBoth() && !UsesArms(pose) ? 1f : 0f, step);

            Vector3 right = transform.right;
            Turn(_spine, right, pose.Bow * SpineShare * Weight);
            Turn(_chest, right, pose.Bow * (1f - SpineShare) * Weight);
            // The arms hang from a bent back rather than stick out behind it, and one that points stays on its mark.
            Turn(_left.Upper, right, -pose.Bow * Weight);
            Turn(_right.Upper, right, -pose.Bow * Weight);
            (Vector3 wrist, Quaternion hand) = (_holding.Hand.position, _holding.Hand.rotation);
            Turn(_left.Shoulder, transform.forward, -pose.ShoulderLift * Weight);
            Turn(_right.Shoulder, transform.forward, pose.ShoulderLift * Weight);
            Quaternion head = _head.rotation * _bodyFromHead;
            Turn(_head, head * Vector3.right, pose.HeadPitch * Weight);
            Turn(_head, head * Vector3.up, pose.HeadYaw * Weight);
            Turn(_head, head * Vector3.forward, -pose.HeadRoll * Weight);
            if (UsesArms(pose))
            {
                PoseArms(pose);
            }

            if (_gunKept > 0f)
            {
                KeepGun(wrist, hand);
            }

            _torso.End();
            _left.Bones.End();
            _right.Bones.End();
        }

        /// <summary>
        /// The other hand is on the held item: notes how (<see cref="_grip"/>). With a gun lowered it hangs free, and swings with its
        /// own shoulder.
        /// </summary>
        private bool HoldsWithBoth()
        {
            if ((_body == null && !TryGetComponent(out _body)) || !_body.isActiveAndEnabled || _body.Rig == null
                || !_body.GunHold.Mode.IsCombat() || !_body.TryHoldWithBoth(out SupportGrip grip))
            {
                return false;
            }

            _grip = grip;
            _holding = _body.GunHold.WeaponInLeftHand ? _left : _right;
            return true;
        }

        /// <summary>
        /// The gun goes with the hand that holds it, and the shoulders lift away from each other. So that hand goes back where it was,
        /// which keeps the gun's aim, and then the other one onto the gun. An arm that was straight can't follow its shoulder up: the
        /// gun gives way by what it falls short. Raised or lowered in the middle of it, the arms cross over (<see cref="_gunKept"/>).
        /// </summary>
        private void KeepGun(Vector3 wrist, Quaternion hand)
        {
            (Quaternion, Quaternion, Quaternion) left = _left.Joints;
            (Quaternion, Quaternion, Quaternion) right = _right.Joints;
            _holding.PutBack(wrist, hand);
            _grip.Restore();
            _holding.PutBack(wrist - _grip.Shortfall, hand);
            _grip.Restore();
            _left.Ease(left, _gunKept);
            _right.Ease(right, _gunKept);
        }

        private bool UsesArms(EmotePose pose) => pose.Arms != EmoteArmUse.None && ArmWeight > 0f;

        private void PoseArms(EmotePose pose)
        {
            // The way the chest faces, level: the arms go with a body turned to its cursor, not with its lean.
            Vector3 facing = _chest.rotation * _bodyFromChest * Vector3.forward;
            facing.y = 0f;
            Quaternion body = facing.sqrMagnitude > 1e-4f ? Quaternion.LookRotation(facing) : transform.rotation;
            Vector3 middle = (_left.Upper.position + _right.Upper.position) * 0.5f;
            foreach (EmoteArm arm in _arms)
            {
                bool isEmpty = !HoldsItem(arm.Side);
                // A full hand can wave or salute with what it holds, but not turn its palm up or meet the other.
                if (pose.Arms == EmoteArmUse.One ? arm.Side != _side : !isEmpty)
                {
                    continue;
                }

                Place(arm, pose.Arm, body, middle);
                if (isEmpty)
                {
                    arm.OpenFingers();
                }

                arm.Bones.Blend(ArmWeight);
            }
        }

        private void Place(EmoteArm arm, EmoteArmPose pose, Quaternion body, Vector3 middle)
        {
            Vector3 toWorld(Quaternion frame, Vector3 way) => frame * new Vector3(way.x * arm.Sign, way.y, way.z);

            Quaternion hand = pose.Anchor == EmoteAnchor.Brow ? _head.rotation * _bodyFromHead : body;
            Vector3 fingers = toWorld(hand, pose.Fingers).normalized;
            Vector3 wrist = pose.Anchor switch
            {
                EmoteAnchor.Brow => _head.position + (toWorld(hand, pose.Wrist) * BodyScale) - (fingers * (arm.PalmLength * HandInPalms)),
                EmoteAnchor.Chest => middle + (toWorld(body, pose.Wrist) * arm.Length),
                _ => arm.Upper.position + (toWorld(body, pose.Wrist) * arm.Length),
            };
            arm.Reach(wrist, toWorld(body, pose.Elbow), fingers, toWorld(hand, pose.Palm), ForearmRollShare, MaxForearmRoll);
        }

        /// <summary>A tall or short character's armature is scaled.</summary>
        private float BodyScale => _head.lossyScale.y;

        private static void Turn(Transform bone, Vector3 axis, float degrees)
        {
            if (degrees != 0f)
            {
                bone.rotation = Quaternion.AngleAxis(degrees, axis) * bone.rotation;
            }
        }

        private bool HoldsItem(HandSide side)
        {
            Hand hand = TwoHandedWeaponRules.FindHand(_hands, side);
            return hand != null && hand.ItemInHand != null;
        }
    }
}
