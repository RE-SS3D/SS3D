using System.Collections.Generic;
using SS3D.Systems.Entities.Humanoid.Procedural;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid
{
    /// <summary>
    /// A hand lets go of its item with a toss out to its side, like throwing trash away (the owner, 2026-11-29: the fingers
    /// open and go back to normal, the forearm "swing[s] outwards in comparison of the body", a bit different each time).
    /// The fingers straighten toward the open hand of the avatar's rest pose and ease back to whatever the animation poses,
    /// over <see cref="Seconds"/> (<see cref="Weight"/>). The arm swings out from the shoulder, the forearm further and a moment
    /// later, the wrist last, and all of it swings back and settles by <see cref="FlailSeconds"/> (<see cref="Sway"/>). Each
    /// toss goes a little further forward or out, and a little bigger or smaller, than the last.
    /// <para>
    /// It plays on every client from the hand's container change, so it shows when the item actually leaves the hand: a drop,
    /// a throw's release, a put-down's contact. A host hears that change twice (as the server, then as a client a frame or
    /// two later), so a second start that soon is the same release. It runs after every animation layer (the Animator, the
    /// procedural body at 10, the reach at 20), from what they posed this frame, turning about the body's own axes. A bone
    /// nothing posed again since its last write (a ragdoll) moves from the pose it had before, so the gesture never builds
    /// up. <see cref="Hands"/> adds it on clients.
    /// </para>
    /// </summary>
    [DefaultExecutionOrder(30)]
    public sealed class HumanoidHandRelease : MonoBehaviour
    {
        /// <summary>How long the hand takes to open and close again, seconds.</summary>
        public const float Seconds = 0.55f;

        /// <summary>How long the arm takes to settle, seconds.</summary>
        public const float FlailSeconds = 0.85f;

        /// <summary>How far the fingers go toward the rest pose's flat hand: open, not splayed.</summary>
        public const float OpenShare = 0.85f;

        /// <summary>How far the arm swings out from the shoulder, the forearm from the elbow and the hand from the wrist, degrees.</summary>
        public const float ShoulderOutDegrees = 22f;
        public const float ForearmOutDegrees = 38f;
        public const float WristOutDegrees = 35f;

        /// <summary>
        /// An aimed drop's arm swing, over the upper body's own (<see cref="HumanoidDropPoint"/>). Across the body the
        /// shoulder swings less, clear of the chest.
        /// </summary>
        public const float AimedShoulderDegrees = 24f;
        public const float AcrossShoulderDegrees = 12f;
        public const float AimedForearmDegrees = 24f;

        /// <summary>For an aim high up, the shoulder and forearm swing this much bigger, as shares more.</summary>
        private const float LiftShoulder = 0.8f;
        private const float LiftForearm = 0.5f;

        /// <summary>A second start this soon after the first is the same release (a host hears it twice), seconds.</summary>
        private const float SameReleaseSeconds = 0.25f;

        private const float OpenBy = 0.09f;
        private const float HoldUntil = 0.2f;
        private const float ShoulderHertz = 1.6f;
        private const float ShoulderDecaySeconds = 0.3f;
        private const float ForearmHertz = 2.2f;
        private const float ForearmDecaySeconds = 0.22f;
        private const float ForearmLagSeconds = 0.03f;
        private const float WristHertz = 2.6f;
        private const float WristDecaySeconds = 0.2f;
        private const float WristLagSeconds = 0.07f;

        /// <summary>Matches no rotation, so a bone's first frame takes what the animation posed.</summary>
        private static readonly Quaternion Unwritten = new(0f, 0f, 0f, 0f);

        private static readonly HumanBodyBones[] LeftFingers =
        {
            HumanBodyBones.LeftThumbProximal, HumanBodyBones.LeftThumbIntermediate, HumanBodyBones.LeftThumbDistal,
            HumanBodyBones.LeftIndexProximal, HumanBodyBones.LeftIndexIntermediate, HumanBodyBones.LeftIndexDistal,
            HumanBodyBones.LeftMiddleProximal, HumanBodyBones.LeftMiddleIntermediate, HumanBodyBones.LeftMiddleDistal,
            HumanBodyBones.LeftRingProximal, HumanBodyBones.LeftRingIntermediate, HumanBodyBones.LeftRingDistal,
            HumanBodyBones.LeftLittleProximal, HumanBodyBones.LeftLittleIntermediate, HumanBodyBones.LeftLittleDistal,
        };

        private static readonly HumanBodyBones[] RightFingers =
        {
            HumanBodyBones.RightThumbProximal, HumanBodyBones.RightThumbIntermediate, HumanBodyBones.RightThumbDistal,
            HumanBodyBones.RightIndexProximal, HumanBodyBones.RightIndexIntermediate, HumanBodyBones.RightIndexDistal,
            HumanBodyBones.RightMiddleProximal, HumanBodyBones.RightMiddleIntermediate, HumanBodyBones.RightMiddleDistal,
            HumanBodyBones.RightRingProximal, HumanBodyBones.RightRingIntermediate, HumanBodyBones.RightRingDistal,
            HumanBodyBones.RightLittleProximal, HumanBodyBones.RightLittleIntermediate, HumanBodyBones.RightLittleDistal,
        };

        /// <summary>One bone the gesture moves, with what the animation last posed and what the gesture last wrote.</summary>
        private sealed class Joint
        {
            public Transform Bone;
            public Quaternion Animated;
            public Quaternion Written = Unwritten;

            /// <summary>This frame's animated local rotation: the last one if nothing posed the bone since the gesture wrote it.</summary>
            public Quaternion TakeAnimated()
            {
                Quaternion now = Bone.localRotation;
                Animated = Mathf.Abs(Quaternion.Dot(now, Written)) > 0.999999f ? Animated : now;
                return Animated;
            }

            public void Write(Quaternion local)
            {
                Bone.localRotation = local;
                Written = local;
            }

            /// <summary>Writes the animated pose turned by <paramref name="degrees"/> about the world <paramref name="axis"/>.</summary>
            public void WriteTurned(float degrees, Vector3 axis)
            {
                Quaternion animated = TakeAnimated();
                Transform parent = Bone.parent;
                Quaternion parentRotation = parent != null ? parent.rotation : Quaternion.identity;
                Write(Quaternion.Inverse(parentRotation) * (Quaternion.AngleAxis(degrees, axis) * (parentRotation * animated)));
            }
        }

        private sealed class HandGesture
        {
            public readonly List<Joint> Fingers = new();
            public readonly List<Quaternion> Rest = new();
            public Joint UpperArm;
            public Joint Forearm;
            public Joint Hand;
            /// <summary>+1 for the right hand, -1 for the left: which way is out.</summary>
            public float Side = 1f;
            public float Elapsed = -1f;
            /// <summary>This toss's size, and how far it leans forward of straight out (0 out to the side, 1 as far forward).</summary>
            public float Size = 1f;
            public float Forward;
            /// <summary>Putting something away: the fingers open and close; the arm stays where the reach has it.</summary>
            public bool Tuck;
            /// <summary>The way an aimed drop is tossed, flat, in the world; zero tosses out to the side.</summary>
            public Vector3 Toward;
            /// <summary>How far up an aimed drop reaches, 0 to 1 (<see cref="DropRules.Lift"/>).</summary>
            public float Lift;

            public bool Playing => Elapsed >= 0f;
            public bool HasArm => UpperArm != null && UpperArm.Bone != null && Forearm.Bone != null && Hand.Bone != null;

            public void Restart(bool tuck, Vector3 toward)
            {
                Tuck = tuck;
                Toward = new Vector3(toward.x, 0f, toward.z);
                Lift = Toward.sqrMagnitude > 1e-4f ? DropRules.Lift(toward.y) : 0f;
                Elapsed = 0f;
                Size = Random.Range(0.8f, 1.25f);
                Forward = Random.Range(-0.15f, 0.6f);
                foreach (Joint finger in Fingers)
                {
                    finger.Written = Unwritten;
                }

                if (UpperArm != null)
                {
                    UpperArm.Written = Unwritten;
                    Forearm.Written = Unwritten;
                    Hand.Written = Unwritten;
                }
            }
        }

        private readonly HandGesture _left = new() { Side = -1f };
        private readonly HandGesture _right = new() { Side = 1f };
        /// <summary>Per side (right, left): until then, removals are the echo of a release this client already played.</summary>
        private readonly float[] _predictedUntil = { float.NegativeInfinity, float.NegativeInfinity };
        /// <summary>Per side: until then, a removal is the item being put away.</summary>
        private readonly float[] _storingUntil = { float.NegativeInfinity, float.NegativeInfinity };
        /// <summary>Items that just left a hand, judged in LateUpdate once any new holder has taken them in.</summary>
        private readonly List<(HandSide Side, Item Item)> _leaving = new();
        private Ragdoll _ragdoll;
        private readonly List<(AttachedContainer Container, AttachedContainer.ContainerContentsHandler Handler)> _subscriptions = new();

        /// <summary>
        /// How open the hand is <paramref name="seconds"/> after it let go, 0 to <see cref="OpenShare"/>: open quickly, hold a
        /// moment, ease back.
        /// </summary>
        public static float Weight(float seconds)
        {
            if (seconds < 0f || seconds >= Seconds)
            {
                return 0f;
            }

            if (seconds < OpenBy)
            {
                float t = seconds / OpenBy;
                return OpenShare * (1f - ((1f - t) * (1f - t)));
            }

            if (seconds < HoldUntil)
            {
                return OpenShare;
            }

            float back = (seconds - HoldUntil) / (Seconds - HoldUntil);
            return OpenShare * (1f - (back * back * (3f - (2f * back))));
        }

        /// <summary>The forearm's swing out <paramref name="seconds"/> after the hand let go, as a share of its size (<see cref="Sway"/>).</summary>
        public static float Flail(float seconds) => Sway(seconds, ForearmHertz, ForearmDecaySeconds);

        /// <summary>
        /// A loose swing <paramref name="seconds"/> after the hand let go, as a share of its size: out first, then smaller swings
        /// back and forth at <paramref name="hertz"/>, dying away over <paramref name="decaySeconds"/> and gone by
        /// <see cref="FlailSeconds"/>.
        /// </summary>
        public static float Sway(float seconds, float hertz, float decaySeconds)
        {
            if (seconds <= 0f || seconds >= FlailSeconds)
            {
                return 0f;
            }

            float envelope = Mathf.Exp(-seconds / decaySeconds) * (1f - (seconds / FlailSeconds));
            return envelope * Mathf.Sin(2f * Mathf.PI * hertz * seconds);
        }

        /// <summary>How long a release played ahead waits for the item to leave the hand, seconds.</summary>
        private const float PredictionSeconds = 1.5f;

        /// <summary>
        /// Lets go with that hand now, ahead of the server: the drop key. The container change that confirms it plays
        /// nothing, however long it takes within <see cref="PredictionSeconds"/>. With <paramref name="toward"/> (an aimed
        /// drop) the arm swings that way instead of out to its side.
        /// </summary>
        public void PlayPredicted(HandSide side, Vector3 toward = default)
        {
            Play(side, false, toward);
            _predictedUntil[(int)side] = Time.time + PredictionSeconds;
        }

        /// <summary>How long past a storage reach's contact its removal still counts as putting the item away, seconds.</summary>
        private const float StoreGraceSeconds = 1f;

        /// <summary>The hand is putting its item away: when it leaves, the fingers open without the toss.</summary>
        public void ExpectStore(HandSide side, float contactSeconds) => _storingUntil[(int)side] = Time.time + contactSeconds + StoreGraceSeconds;

        /// <summary>A put-away was called off: the next item to leave a hand is judged afresh.</summary>
        public void ForgetStores() => _storingUntil[0] = _storingUntil[1] = float.NegativeInfinity;

        /// <summary>An item left the hand's container: lets go, unless this is the echo of a release already played.</summary>
        private void OnReleased(HandSide side, Item item)
        {
            if (Time.time < _predictedUntil[(int)side])
            {
                // A host hears it twice: ignore the second as well, then listen again.
                _predictedUntil[(int)side] = Mathf.Min(_predictedUntil[(int)side], Time.time + SameReleaseSeconds);
                return;
            }

            _leaving.Add((side, item));
        }

        /// <summary>
        /// Into another container (equipped, stored, passed to the other hand) or used up is no toss. A deleted item leaves
        /// the hand before it despawns, so this runs in LateUpdate, by when it is despawning or gone.
        /// </summary>
        private void PlayDepartures()
        {
            foreach ((HandSide side, Item item) in _leaving)
            {
                bool putAway = Time.time < _storingUntil[(int)side] || item == null || item.IsDeinitializing || item.LocalHolder != null;
                Play(side, putAway);
            }

            _leaving.Clear();
        }

        /// <summary>Whether that hand is swinging its arm out, as for an item let go into the world.</summary>
        public bool IsTossing(HandSide side)
        {
            HandGesture gesture = side == HandSide.Left ? _left : _right;
            return gesture.Playing && !gesture.Tuck;
        }

        /// <summary>
        /// Lets go with that hand now, unless it only just did (a host hears each release twice): tossing (out to the side,
        /// or toward <paramref name="toward"/>), or putting something away (<paramref name="tuck"/>: the fingers only).
        /// </summary>
        public void Play(HandSide side, bool tuck = false, Vector3 toward = default)
        {
            HandGesture gesture = side == HandSide.Left ? _left : _right;
            if ((gesture.Fingers.Count == 0 && !gesture.HasArm) || (gesture.Playing && gesture.Elapsed < SameReleaseSeconds))
            {
                return;
            }

            gesture.Restart(tuck, toward);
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

            Dictionary<string, Quaternion> rest = new();
            foreach (SkeletonBone bone in animator.avatar.humanDescription.skeleton)
            {
                rest[bone.name] = bone.rotation;
            }

            _ragdoll = GetComponent<Ragdoll>();
            Collect(animator, true, rest, _left);
            Collect(animator, false, rest, _right);

            if (TryGetComponent(out Hands hands) && hands.PlayerHands != null)
            {
                foreach (Hand hand in hands.PlayerHands)
                {
                    if (hand == null || hand.Container == null)
                    {
                        continue;
                    }

                    HandSide side = hand.Side;
                    AttachedContainer.ContainerContentsHandler handler = (_, oldItem, _, type) =>
                    {
                        if (type == ContainerChangeType.Remove)
                        {
                            OnReleased(side, oldItem);
                        }
                    };
                    hand.Container.OnContentsChanged += handler;
                    _subscriptions.Add((hand.Container, handler));
                }
            }
        }

        private static void Collect(Animator animator, bool left, Dictionary<string, Quaternion> rest, HandGesture gesture)
        {
            foreach (HumanBodyBones id in left ? LeftFingers : RightFingers)
            {
                Transform bone = animator.GetBoneTransform(id);
                if (bone != null && rest.TryGetValue(bone.name, out Quaternion restRotation))
                {
                    gesture.Fingers.Add(new Joint { Bone = bone });
                    gesture.Rest.Add(restRotation);
                }
            }

            Transform upper = animator.GetBoneTransform(left ? HumanBodyBones.LeftUpperArm : HumanBodyBones.RightUpperArm);
            Transform lower = animator.GetBoneTransform(left ? HumanBodyBones.LeftLowerArm : HumanBodyBones.RightLowerArm);
            Transform hand = animator.GetBoneTransform(left ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand);
            if (upper != null && lower != null && hand != null)
            {
                gesture.UpperArm = new Joint { Bone = upper };
                gesture.Forearm = new Joint { Bone = lower };
                gesture.Hand = new Joint { Bone = hand };
            }
        }

        private void OnDestroy()
        {
            foreach ((AttachedContainer container, AttachedContainer.ContainerContentsHandler handler) in _subscriptions)
            {
                if (container != null)
                {
                    container.OnContentsChanged -= handler;
                }
            }

            _subscriptions.Clear();
        }

        private void LateUpdate()
        {
            using Unity.Profiling.ProfilerMarker.AutoScope profiled = ProceduralProfiling.Overlays.Auto();
            // A ragdoll's bones belong to physics: opening the hand of a body that just fell would yank its arm.
            if (_ragdoll != null && _ragdoll.IsKnockedDown)
            {
                _leaving.Clear();
                _left.Elapsed = _right.Elapsed = -1f;
                return;
            }

            PlayDepartures();
            Pose(_left, Time.deltaTime);
            Pose(_right, Time.deltaTime);
        }

        private void Pose(HandGesture gesture, float dt)
        {
            if (!gesture.Playing)
            {
                return;
            }

            gesture.Elapsed += dt;
            float elapsed = gesture.Elapsed;
            if (gesture.HasArm && !gesture.Tuck)
            {
                // The swing goes out to the hand's side, leaning forward, or toward an aimed drop's spot: about the flat axis
                // that carries a hanging arm that way. The body's own axes, not the arm's bend: those flip as the arm
                // straightens.
                bool aimed = gesture.Toward.sqrMagnitude > 1e-4f;
                Vector3 swing = aimed ? gesture.Toward : (transform.right * gesture.Side) + (transform.forward * gesture.Forward);
                Vector3 outward = Vector3.Cross(Vector3.down, swing).normalized;
                float across = aimed ? Mathf.Clamp01(-Vector3.Dot(gesture.Toward.normalized, transform.right * gesture.Side)) : 0f;
                float shoulder = aimed ? Mathf.Lerp(AimedShoulderDegrees, AcrossShoulderDegrees, across) : ShoulderOutDegrees;
                float forearm = aimed ? AimedForearmDegrees : ForearmOutDegrees;
                shoulder *= 1f + (LiftShoulder * gesture.Lift);
                forearm *= 1f + (LiftForearm * gesture.Lift);
                float size = gesture.Size;
                // Shoulder, then elbow, then wrist: each turns on top of where the one above put it.
                gesture.UpperArm.WriteTurned(size * shoulder * Sway(elapsed, ShoulderHertz, ShoulderDecaySeconds), outward);
                gesture.Forearm.WriteTurned(size * forearm * Flail(elapsed - ForearmLagSeconds), outward);
                gesture.Hand.WriteTurned(size * WristOutDegrees * Sway(elapsed - WristLagSeconds, WristHertz, WristDecaySeconds), outward);
            }

            float weight = Weight(elapsed);
            for (int i = 0; i < gesture.Fingers.Count; i++)
            {
                Joint finger = gesture.Fingers[i];
                if (finger.Bone == null)
                {
                    continue;
                }

                Quaternion animated = finger.TakeAnimated();
                finger.Write(weight > 0f ? Quaternion.Slerp(animated, gesture.Rest[i], weight) : animated);
            }

            if (elapsed >= Mathf.Max(Seconds, FlailSeconds))
            {
                gesture.Elapsed = -1f;
            }
        }
    }
}
