using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Inventory.Containers;
using UnityEngine;

namespace SS3D.Systems.Cleaning
{
    /// <summary>
    /// A body mopping or sweeping, as every client sees it: it leans over the tile and pushes the tool (<see cref="IStrokedTool"/>)
    /// from side to side, the head on the floor and both hands on the shaft (one, if the other is full). Presentation only, put
    /// on the body when the server says it starts, or while it walks with a broom in both hands (<see cref="Follow{T}"/>). Runs
    /// after the holds (15) and the reach (20) and takes the arms over from them; only the tool's mesh leaves the hand, and it
    /// goes back to it after.
    /// </summary>
    [DefaultExecutionOrder(30)]
    public sealed class MopStroke : MonoBehaviour
    {
        // Into the stroke and out of it, and from one side to the other and back.
        private const float InSeconds = 0.18f;
        private const float OutSeconds = 0.22f;
        private const float SweepSeconds = 0.75f;

        // How long a walk's stroke outlasts the last frame that asked for it.
        private const float FollowSeconds = 0.1f;

        // Metres the head goes to each side, and back and forth over a figure of eight.
        private const float SweepWidth = 0.28f;
        private const float SweepDepth = 0.07f;

        // Metres from the feet the head can go: nearer, the shaft would stand upright; further, it wouldn't reach.
        private const float Nearest = 0.55f;
        private const float Farthest = 1.1f;

        // Where the upper hand is from the feet, how far it follows the head, and how far down the shaft the other one holds:
        // as far as its arm goes, between these.
        private const float HandAhead = 0.29f;
        private const float HandHeight = 1.08f;
        private const float HandAside = 0.05f;
        private const float HandSway = 0.07f;
        private const float HandsNearest = 0.13f;
        private const float HandsApart = 0.42f;

        // Degrees the back bends over the tile, turns with the stroke, and brings the lower hand's shoulder forward.
        private const float Lean = 17f;
        private const float Turn = 7f;
        private const float Shoulder = 14f;

        private Arm _left;
        private Arm _right;
        private Transform _spine;
        private Ragdoll _ragdoll;
        private Hands _hands;

        private IStrokedTool _tool;
        private Transform _held;
        private bool _follows;
        private bool _isLeft;
        private Vector3 _point;
        private float _start;
        private float _until;
        private Vector3 _restPosition;
        private Quaternion _restRotation;

        private struct Arm
        {
            public Transform Upper;
            public Transform Lower;
            public Transform Hand;
            public Transform Grip;

            public static Arm Of(Animator animator, HumanBodyBones upper, HumanBodyBones lower, HumanBodyBones hand, string grip)
            {
                Arm arm = new()
                {
                    Upper = animator.GetBoneTransform(upper),
                    Lower = animator.GetBoneTransform(lower),
                    Hand = animator.GetBoneTransform(hand),
                };
                Transform socket = arm.Hand != null ? arm.Hand.Find(grip) : null;
                arm.Grip = socket != null ? socket : arm.Hand;
                return arm;
            }
        }

        internal static void Begin<T>(GameObject body, T tool, bool isLeft, Vector3 point)
            where T : Component, IStrokedTool
        {
            MopStroke stroke = body.TryGetComponent(out MopStroke found) ? found : body.AddComponent<MopStroke>();
            stroke.Take(tool, tool.transform, isLeft, point);
            stroke._follows = false;
        }

        /// <summary>Every frame the body walks with it: the stroke goes on just ahead of the feet, and eases out once this stops.</summary>
        internal static void Follow<T>(GameObject body, T tool, bool isLeft)
            where T : Component, IStrokedTool
        {
            MopStroke stroke = body.TryGetComponent(out MopStroke found) ? found : body.AddComponent<MopStroke>();
            if (!stroke.enabled || !stroke._follows || stroke._held != tool.transform)
            {
                stroke.Take(tool, tool.transform, isLeft, stroke.Ahead());
                stroke._follows = true;
            }

            stroke._until = Time.time + FollowSeconds;
        }

        /// <summary>Stopped short: eases out from here.</summary>
        internal void End() => _until = Mathf.Min(_until, Time.time);

        private void Awake()
        {
            Animator animator = GetComponent<Animator>();
            _left = Arm.Of(animator, HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand, "hold.l");
            _right = Arm.Of(animator, HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand, "hold.r");
            _spine = animator.GetBoneTransform(HumanBodyBones.Spine);
            _ragdoll = GetComponent<Ragdoll>();
            _hands = GetComponent<Hands>();
        }

        private void OnDisable() => PutBack();

        private Vector3 Ahead() => transform.position + (transform.forward * PushBroomRules.Head);

        private void Take(IStrokedTool tool, Transform held, bool isLeft, Vector3 point)
        {
            if (_held != held)
            {
                PutBack();
                _tool = tool;
                _held = held;
                tool.Visual.GetLocalPositionAndRotation(out _restPosition, out _restRotation);
            }

            // One tile straight after another goes on from where it is.
            bool goesOn = enabled && Time.time < _until + OutSeconds;
            _isLeft = isLeft;
            _point = point;
            _start = goesOn ? Mathf.Min(_start, Time.time - InSeconds) : Time.time;
            _until = Time.time + tool.Seconds;
            enabled = true;
        }

        private void PutBack()
        {
            // The tool may be gone, and its mesh with it.
            if (_held != null)
            {
                _tool.Visual.SetLocalPositionAndRotation(_restPosition, _restRotation);
            }

            _tool = null;
            _held = null;
        }

        private void LateUpdate()
        {
            float now = Time.time;
            float weight = Mathf.SmoothStep(0f, 1f, Mathf.Min((now - _start) / InSeconds, 1f - (now - _until) / OutSeconds));
            bool isDown = _ragdoll != null && (_ragdoll.IsKnockedDown || _ragdoll.IsDowned);
            if (_held == null || isDown || (weight <= 0f && now > _until) || !_held.IsChildOf(transform))
            {
                enabled = false;
                return;
            }

            if (_follows)
            {
                _point = Ahead();
            }

            Vector3 feet = transform.position;
            Vector3 toTile = _point - feet;
            toTile.y = 0f;
            Vector3 forward = toTile.sqrMagnitude > 0.01f ? toTile.normalized : transform.forward;
            Vector3 right = Vector3.Cross(Vector3.up, forward);
            float phase = (now - _start) / SweepSeconds * 2f * Mathf.PI;
            float side = Mathf.Sin(phase);
            bool isTwoHanded = IsFree(_isLeft ? HandSide.Right : HandSide.Left);

            if (_spine != null)
            {
                float turn = (Turn * side) + (isTwoHanded ? _isLeft ? -Shoulder : Shoulder : 0f);
                _spine.rotation = Quaternion.AngleAxis(Lean * weight, right) * Quaternion.AngleAxis(turn * weight, Vector3.up)
                                  * _spine.rotation;
            }

            Vector3 head = feet + forward * (Mathf.Clamp(toTile.magnitude, Nearest, Farthest) + Mathf.Sin(phase * 2f) * SweepDepth)
                           + right * (side * SweepWidth);
            head.y = _point.y;
            Vector3 upper = feet + forward * HandAhead + right * ((_isLeft ? -HandAside : HandAside) + side * HandSway)
                            + Vector3.up * HandHeight;
            float scale = _tool.Visual.lossyScale.y;
            float shaft = (_tool.Top - _tool.Head).magnitude * scale;
            Vector3 along = (upper - head).normalized;
            upper = head + along * Mathf.Min((upper - head).magnitude, shaft - 0.06f);

            Pose(_isLeft ? _left : _right, upper, right * (_isLeft ? -1f : 1f), weight);
            if (isTwoHanded)
            {
                Arm other = _isLeft ? _right : _left;
                Pose(other, upper - along * DownShaft(other, upper, along), right * (_isLeft ? 1f : -1f), weight);
            }

            Transform visual = _tool.Visual;
            Quaternion turned = Quaternion.LookRotation(Vector3.Cross(right, along), along);
            visual.SetPositionAndRotation(
                Vector3.Lerp(visual.parent.TransformPoint(_restPosition), head - turned * (_tool.Head * scale), weight),
                Quaternion.Slerp(visual.parent.rotation * _restRotation, turned, weight));
        }

        private bool IsFree(HandSide side)
        {
            foreach (Hand hand in _hands.PlayerHands)
            {
                if (hand != null && hand.Side == side)
                {
                    return hand.ItemInHand == null;
                }
            }

            return false;
        }

        // How far down the shaft from the upper hand the other arm can hold it.
        private static float DownShaft(in Arm arm, Vector3 upper, Vector3 along)
        {
            if (arm.Upper == null || arm.Lower == null || arm.Hand == null)
            {
                return HandsApart;
            }

            float reach = (arm.Lower.position - arm.Upper.position).magnitude + (arm.Hand.position - arm.Lower.position).magnitude;
            Vector3 from = upper - arm.Upper.position;
            float nearest = Vector3.Dot(from, along);
            float spare = (reach * reach) - from.sqrMagnitude + (nearest * nearest);
            return Mathf.Clamp(nearest + Mathf.Sqrt(Mathf.Max(spare, 0f)), HandsNearest, HandsApart);
        }

        // Its grip, not its wrist, goes to the shaft: that turns with the arm, so it takes a second look.
        private static void Pose(in Arm arm, Vector3 to, Vector3 outward, float weight)
        {
            if (arm.Upper == null || arm.Lower == null || arm.Hand == null)
            {
                return;
            }

            to = Vector3.Lerp(arm.Grip.position, to, weight);
            for (int look = 0; look < 2; look++)
            {
                Vector3 pole = arm.Lower.position - arm.Upper.position + (outward * 0.4f - Vector3.up * 0.3f) * 0.2f;
                HumanoidReachIk.TwoBone(arm.Upper, arm.Lower, arm.Hand, to - (arm.Grip.position - arm.Hand.position), pole);
            }
        }
    }
}
