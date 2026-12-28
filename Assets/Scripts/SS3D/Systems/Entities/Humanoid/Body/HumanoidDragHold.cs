using FishNet.Object;
using SS3D.Systems.Entities.Dragging;
using SS3D.Systems.Entities.Humanoid.Procedural;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Restraints;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid
{
    /// <summary>
    /// The dragging hand holding on to the body it drags (the owner, 2026-11-30: "make the arm hold onto the dragged person,
    /// so it looks like you're dragging them"). After the animation, the dragger turns that shoulder back toward the body,
    /// leans into the pull, gives at the knees for a body on the floor, and reaches the dragging hand to the dragged body's
    /// wrist, or for a limp one the nearer of a wrist and an ankle. A dragged body on its feet or Downed is posed from here
    /// too: the arm on the dragger's side comes up to meet the hand, and a Downed body's other limbs trail loose
    /// (<see cref="LooseLimbs"/>). A ragdoll's limb is lifted by its
    /// physics instead
    /// (<see cref="DragLimbLift"/>). Presentation only, on every client, from the replicated drag
    /// (<see cref="DragRegistry"/>). Runs after the procedural body (10) and the reach (20), and gives way to a reach.
    /// <see cref="Hands"/> adds it.
    /// <para>
    /// An item dragged by hand (<see cref="IDragTarget.ReachedByHand"/>: a rigidbody on a short rope, dragged on the
    /// floor by physics) gets the same shoulder turn, lean and give at the knees, and the dragging hand reaches for the
    /// nearest point on the item (<see cref="DragObjectGrip"/>), as far as the arm goes: the item stays on the floor, so
    /// the hand points at it rather than touching it. Furniture, which trails on the full rope, has no grip.
    /// </para>
    /// </summary>
    [DefaultExecutionOrder(22)]
    public sealed class HumanoidDragHold : MonoBehaviour
    {
        /// <summary>Into the grip and out of it, without overshoot.</summary>
        private static readonly SpringShape Ease = new(2.2f, 1f, 0f);

        /// <summary>The dragger's shoulders turn at most this far for a body behind, and this share of the way to one beside.</summary>
        private const float MaxTwist = 45f;
        private const float BesideTwistShare = 0.35f;
        /// <summary>The head turns back this share of the twist, so it keeps looking where the body goes.</summary>
        private const float HeadCounterShare = 0.7f;
        /// <summary>Leaning into the pull, degrees: a body on its feet, and one on the floor.</summary>
        private const float StandingLean = 8f;
        private const float LyingLean = 22f;
        /// <summary>Dipping the dragging shoulder for a body on the floor, degrees.</summary>
        private const float LyingRoll = 18f;
        /// <summary>The knees and hips give this many times as far as for a pickup to keep hold of a body on the floor.</summary>
        private const float LyingGive = 2.2f;
        /// <summary>A body holding out the other limb instead takes about this long, seconds.</summary>
        private const float SwapSeconds = 0.3f;
        /// <summary>A dragged body on its feet leans this far toward the hand that pulls it, degrees.</summary>
        private const float PulledLean = 12f;
        /// <summary>The hand's centre sits this far short of the held wrist or ankle, toward the dragger's shoulder.</summary>
        private const float GripDepth = 0.05f;
        /// <summary>The hand follows the held limb this closely, seconds.</summary>
        private const float FollowSeconds = 0.06f;

        private NetworkObject _self;
        private Ragdoll _ragdoll;
        private HumanoidReachIk _reach;
        private Figure _figure;
        private ReachLunge _lunge;
        private BodyDraggable _target;
        /// <summary>An item dragged by hand instead of a body: its component (for being gone) and where its meshes are.</summary>
        private IDragTarget _carried;
        private Component _carriedObject;
        private readonly DragObjectGrip _carriedGrip = new();
        private Figure _held;
        private Ragdoll _heldRagdoll;
        private BodyRestraint _heldRestraint;
        private HandSide _side;
        private int _heldLimb = -1;
        private readonly float[] _distances = new float[HumanoidLimbs.Count];
        /// <summary>How far each of the held body's limbs is held out, 0 to 1: they cross over when the held one changes.</summary>
        private readonly float[] _offered = new float[HumanoidLimbs.Count];
        private readonly LooseLimbs _loose = new();
        private readonly float[] _looseWeights = new float[HumanoidLimbs.Count];
        private SecondOrderFloat _raise;
        private float _weight;
        private Vector3 _handPoint;
        private Vector3 _handVelocity;
        private bool _hasHandPoint;

        /// <summary>How far into the grip the body is now, 0 to 1.</summary>
        public float Weight => _weight;

        private void Start()
        {
            Animator animator = GetComponent<Animator>();
            _figure = Figure.Of(animator);
            if (_figure == null)
            {
                enabled = false;
                return;
            }

            _lunge = new ReachLunge(animator);
            _self = GetComponent<NetworkObject>();
            _ragdoll = GetComponent<Ragdoll>();
            _reach = GetComponent<HumanoidReachIk>();
            _raise.Reset(0f);
        }

        private void LateUpdate()
        {
            using Unity.Profiling.ProfilerMarker.AutoScope profiled = ProceduralProfiling.Overlays.Auto();
            DragRegistry.TryGetTarget(_self, out object found);
            BodyDraggable body = found as BodyDraggable;
            IDragTarget item = body == null && found is IDragTarget { ReachedByHand: true } held ? held : null;
            bool dragging = body != null || item != null;
            if (body != null && !ReferenceEquals(body, _target))
            {
                Take(body);
            }
            else if (item != null && !ReferenceEquals(item, _carried))
            {
                TakeItem(item);
            }

            if (_target == null && _carriedObject == null)
            {
                // Nothing held, or the held body or item went away.
                ForgetCarried();
                _weight = 0f;
                _raise.Reset(0f);
                return;
            }

            if (dragging)
            {
                _side = body != null ? body.DraggerHand : item.DraggerHand;
            }

            // Down, or reaching for something: the arm is not free to hold on.
            bool blocked = (_ragdoll != null && _ragdoll.IsKnockedDown) || (_reach != null && _reach.IsReaching);
            _weight = Mathf.Clamp01(_raise.Update(dragging && !blocked ? 1f : 0f, Time.deltaTime, Ease));
            if (blocked || (!dragging && _weight < 0.01f))
            {
                Drop(!dragging);
                return;
            }

            Pose(Time.deltaTime);
        }

        private void TakeItem(IDragTarget item)
        {
            ForgetBody();
            _carried = item;
            _carriedObject = item as Component;
            _carriedGrip.Reset(item.GetGameObject());
            _hasHandPoint = false;
        }

        private void ForgetBody()
        {
            _target = null;
            _held = null;
            _heldRagdoll = null;
            _heldRestraint = null;
        }

        private void Take(BodyDraggable target)
        {
            ForgetCarried();
            _target = target;
            _held = Figure.Of(target.GetComponent<Animator>());
            _heldRagdoll = target.GetComponent<Ragdoll>();
            _heldRestraint = target.GetComponent<BodyRestraint>();
            _heldLimb = -1;
            _hasHandPoint = false;
            _loose.Reset();
        }

        private void ForgetCarried()
        {
            _carried = null;
            _carriedObject = null;
            _carriedGrip.Clear();
        }

        private void Drop(bool forget)
        {
            _weight = 0f;
            _raise.Reset(0f);
            _hasHandPoint = false;
            if (forget)
            {
                ForgetBody();
                ForgetCarried();
            }
        }

        /// <summary>
        /// The hand to the item: the point of its box nearest the grip, where a dragging arm is known to reach. An item held
        /// low (<see cref="DragRules.ItemLowGripBelow"/>) is posed like a body on the floor, a higher one like a standing body.
        /// </summary>
        private void PoseCarried(float dt)
        {
            if (!_carriedGrip.TryGetBounds(out Bounds box))
            {
                return;
            }

            bool low = box.center.y - transform.position.y < DragRules.ItemLowGripBelow;
            Vector3 grip = DragRules.GripPoint(transform.position, transform.right, box.center, _side, low);
            FollowAndPose(box.ClosestPoint(grip), grip, low, dt);
        }

        private void Pose(float dt)
        {
            if (_carriedObject != null)
            {
                PoseCarried(dt);
                return;
            }

            if (_held == null || _heldRagdoll == null)
            {
                return;
            }

            bool limp = _heldRagdoll.IsKnockedDown;
            bool lying = limp || _heldRagdoll.IsDowned;
            Vector3 grip = DragRules.GripPoint(transform.position, transform.right, _target.BodyPosition, _side, lying);
            FollowAndPose(PoseHeld(grip, limp, lying, dt), grip, lying, dt);
        }

        /// <summary>The hand goes to where the held thing's end is now, following it closely, and the dragger poses round it.</summary>
        private void FollowAndPose(Vector3 end, Vector3 grip, bool lying, float dt)
        {
            Vector3 local = transform.InverseTransformPoint(end);
            _handPoint = _hasHandPoint
                ? Vector3.SmoothDamp(_handPoint, local, ref _handVelocity, FollowSeconds, Mathf.Infinity, dt)
                : local;
            _hasHandPoint = true;
            PoseDragger(transform.TransformPoint(_handPoint), grip, lying);
        }

        /// <summary>Brings the held body's limb to the grip (unless it is limp), and returns where its end is.</summary>
        private Vector3 PoseHeld(Vector3 grip, bool limp, bool lying, float dt)
        {
            HumanoidLimbs limbs = _held.Limbs;
            // A body that can hold a limb out gives a hand; a limp one whichever wrist or ankle is nearer. A limp limb is
            // chosen by where its end lies (as the physics chooses it), a posed one by where it leaves the trunk.
            int count = limp ? HumanoidLimbs.Count : HumanoidLimbs.ArmCount;
            for (int i = 0; i < count; i++)
            {
                _distances[i] = ((limp ? limbs.End(i) : limbs.Upper(i)).position - grip).magnitude;
            }

            bool first = _heldLimb < 0;
            _heldLimb = DragRules.ChooseLimb(_distances, count, _heldLimb,
                limp ? DragRules.LimbSwitchMargin : DragRules.PosedSwitchMargin);
            for (int i = 0; i < HumanoidLimbs.Count; i++)
            {
                float held = i == _heldLimb ? 1f : 0f;
                _offered[i] = first || limp ? held : Mathf.MoveTowards(_offered[i], held, dt / SwapSeconds);
            }

            if (limp)
            {
                // Physics has these bones: hands off.
                return limbs.End(_heldLimb).position;
            }

            if (_heldRestraint != null && _heldRestraint.IsCuffed)
            {
                // The arms stay behind the back: the hand takes the prisoner by the elbow.
                return limbs.Lower(_heldLimb).position;
            }

            _held.Begin();
            if (lying)
            {
                // Everything but the arm being held trails loose.
                for (int i = 0; i < HumanoidLimbs.Count; i++)
                {
                    _looseWeights[i] = _weight * (1f - Mathf.SmoothStep(0f, 1f, _offered[i]));
                }

                _loose.Apply(limbs, _held.Hips, _held.Head, _looseWeights, _weight, dt);
            }
            else
            {
                Vector3 toward = grip - _held.Root.position;
                toward.y = 0f;
                _held.Spine.rotation = Quaternion.AngleAxis(PulledLean * _weight, Vector3.Cross(Vector3.up, toward.normalized))
                    * _held.Spine.rotation;
            }

            Vector3 ends = Vector3.zero;
            float total = 0f;
            for (int i = 0; i < HumanoidLimbs.Count; i++)
            {
                if (_offered[i] <= 0f)
                {
                    continue;
                }

                float share = Mathf.SmoothStep(0f, 1f, _offered[i]);
                Transform upper = limbs.Upper(i);
                Transform lower = limbs.Lower(i);
                Transform end = limbs.End(i);
                // The elbow drops out to the side.
                Vector3 outward = Vector3.ProjectOnPlane(upper.position - _held.Root.position, Vector3.up).normalized;
                Vector3 elbow = (outward + Vector3.down) * 0.09f;
                HumanoidReachIk.TwoBone(upper, lower, end, Vector3.Lerp(end.position, grip, _weight * share),
                    lower.position - upper.position + elbow);
                ends += end.position * share;
                total += share;
            }

            _held.End();
            return total > 0f ? ends / total : limbs.End(_heldLimb).position;
        }

        private void PoseDragger(Vector3 held, Vector3 grip, bool lying)
        {
            float side = _side == HandSide.Left ? -1f : 1f;
            int limb = _side == HandSide.Left ? 0 : 1;
            Transform upper = _figure.Limbs.Upper(limb);
            Transform lower = _figure.Limbs.Lower(limb);
            Transform hand = _figure.Limbs.End(limb);
            _figure.Begin();
            _lunge.RememberFeet();

            Vector3 flat = grip - transform.position;
            flat.y = 0f;
            float bearing = flat.sqrMagnitude > 0.001f ? Vector3.SignedAngle(transform.forward, flat, Vector3.up) : 180f;
            // Behind, the dragging shoulder goes back to it; beside or ahead, the shoulders turn toward it.
            float behind = Mathf.InverseLerp(60f, 140f, Mathf.Abs(bearing));
            float twist = Mathf.Lerp(Mathf.Clamp(bearing * BesideTwistShare, -MaxTwist, MaxTwist), side * MaxTwist, behind) * _weight;
            // Into the pull: forward when the body trails behind, toward it when it is ahead.
            float lean = (lying ? LyingLean : StandingLean) * Mathf.Lerp(0.4f, 1f, behind) * _weight;
            float roll = (lying ? LyingRoll : 0f) * side * _weight;
            _figure.Spine.rotation = Quaternion.AngleAxis(twist, Vector3.up) * Quaternion.AngleAxis(lean, transform.right)
                * Quaternion.AngleAxis(-roll, transform.forward) * _figure.Spine.rotation;
            _figure.Head.rotation = Quaternion.AngleAxis(-twist * HeadCounterShare, Vector3.up)
                * Quaternion.AngleAxis(-lean * 0.5f, transform.right) * _figure.Head.rotation;

            _lunge.Apply(transform, upper, lower, hand, held, lying ? 1f : 0f, _weight, lying ? LyingGive : 1f);
            Vector3 target = held + ((upper.position - held).normalized * GripDepth);
            Vector3 elbowOut = (Vector3.down * 0.3f) + (transform.right * (side * 0.5f));
            HumanoidReachIk.TwoBone(upper, lower, hand, Vector3.Lerp(hand.position, target, _weight),
                lower.position - upper.position + (elbowOut * 0.25f));
            _figure.End();
        }

        /// <summary>
        /// The bones of one body that the grip turns on top of the animation. Where nothing posed a bone again since the
        /// last time (a body posed less often), <see cref="Begin"/> puts the animation's pose back, so turns never build up.
        /// </summary>
        private sealed class Figure
        {
            private Transform[] _bones;
            private Pose[] _animated;
            private Pose[] _written;
            private bool _hasWritten;

            public Transform Root { get; private set; }
            public Transform Hips { get; private set; }
            public Transform Spine { get; private set; }
            public Transform Head { get; private set; }
            public HumanoidLimbs Limbs { get; private set; }

            /// <summary>The figure for <paramref name="animator"/>, or null for anything but a whole humanoid.</summary>
            public static Figure Of(Animator animator)
            {
                HumanoidLimbs limbs = HumanoidLimbs.Of(animator);
                if (limbs == null)
                {
                    return null;
                }

                Transform hips = animator.GetBoneTransform(HumanBodyBones.Hips);
                Transform spine = animator.GetBoneTransform(HumanBodyBones.Spine);
                Transform head = animator.GetBoneTransform(HumanBodyBones.Head);
                if (hips == null || spine == null || head == null)
                {
                    return null;
                }

                Transform[] bones = new Transform[3 + (HumanoidLimbs.Count * 3)];
                bones[0] = hips;
                bones[1] = spine;
                bones[2] = head;
                for (int limb = 0; limb < HumanoidLimbs.Count; limb++)
                {
                    bones[3 + (limb * 3)] = limbs.Upper(limb);
                    bones[4 + (limb * 3)] = limbs.Lower(limb);
                    bones[5 + (limb * 3)] = limbs.End(limb);
                }

                return new Figure
                {
                    Root = animator.transform,
                    Hips = hips,
                    Spine = spine,
                    Head = head,
                    Limbs = limbs,
                    _bones = bones,
                    _animated = new Pose[bones.Length],
                    _written = new Pose[bones.Length],
                };
            }

            public void Begin()
            {
                for (int i = 0; i < _bones.Length; i++)
                {
                    _bones[i].GetLocalPositionAndRotation(out Vector3 position, out Quaternion rotation);
                    if (_hasWritten && position == _written[i].position && rotation == _written[i].rotation)
                    {
                        _bones[i].SetLocalPositionAndRotation(_animated[i].position, _animated[i].rotation);
                    }
                    else
                    {
                        _animated[i] = new Pose(position, rotation);
                    }
                }
            }

            public void End()
            {
                for (int i = 0; i < _bones.Length; i++)
                {
                    _bones[i].GetLocalPositionAndRotation(out Vector3 position, out Quaternion rotation);
                    _written[i] = new Pose(position, rotation);
                }

                _hasWritten = true;
            }
        }
    }
}
