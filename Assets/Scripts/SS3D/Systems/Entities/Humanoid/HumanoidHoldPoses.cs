using System.Collections.Generic;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Entities.Humanoid.Procedural;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid
{
    /// <summary>
    /// Hold positions (Eiko's hold guide, as Space Station 3D Deluxe plays them): each hand takes the pose for what
    /// it holds (<see cref="HoldStyles"/>), the hold style's pose being the preset, with the held item's own arm, wrist and fingers
    /// laid over it when it sets some (<see cref="HeldItemSituation.Carry"/>). After animation, the guide's arm and finger rotations are set on that
    /// arm's bones (mirrored for the left, <see cref="HoldGuide"/>), and its grip socket (<c>hold.r</c> /
    /// <c>hold.l</c>, the hold bones of Eiko's rig) moves to that hold's grip point, keeping its turn in the hand. The
    /// held item's grip point (its <c>AttachmentPoint</c>, the hold gizmo in Prefab mode) sits on the socket, so the
    /// item sits in the hand as the gizmo shows, in every hold.
    /// Presentation only: every peer already knows what each hand holds, so no data is sent. A throw, swing or
    /// weapon stance on the Upper Body layer, an action or readied throw of the procedural body, a reach with that
    /// hand, a full-body interaction or lying down lets go of the hold and the arm comes back to it after. A drink or a
    /// can opening takes the arms but keeps the grip points, so what is held stays where it sits in the hand. A big box
    /// (<see cref="HoldAnimation.TakesBothArms"/>) has an empty other hand go under it too, from the same data. Runs after
    /// <see cref="HumanoidTurnLean"/> and the procedural body (<see cref="ProceduralHumanoidAnimator"/>, 10), whose
    /// walking arm the hold replaces, and before <see cref="HumanoidReachIk"/>.
    /// </summary>
    [DefaultExecutionOrder(15)]
    public sealed class HumanoidHoldPoses : MonoBehaviour
    {
        [Tooltip("Eiko's hold guide data (HoldGuidePoses.json): each hold's arm pose and grip, right side.")]
        [SerializeField] private TextAsset _guide;

        private const string UpperBodyLayer = "Upper Body";

        private sealed class Arm
        {
            public HandSide Side;
            public bool Left;
            public Dictionary<string, Transform> Bones;
            /// <summary>Each pose's bones, looked up the first time the arm takes it.</summary>
            public readonly Dictionary<HoldGuide.Pose, Transform[]> PoseBones = new();
            public Transform Socket;
            public Vector3 RestPosition;
            public Quaternion RestRotation;
            public HoldStyle Playing = HoldStyle.None;
            /// <summary>What the arm holds up: the item in its hand, or the big one in the other hand that it helps with (<see cref="SharedLoad"/>).</summary>
            public Item Held;
            /// <summary><see cref="Held"/> is in this arm's own hand.</summary>
            public bool InHand;
            public ItemHoldStyle HeldOwn;
            public HoldStyle HeldOwnStyle;
            public HoldStyle HeldStyle = HoldStyle.None;
            /// <summary>The held item's own carry bones (the arm, the wrist, the fingers it sets); null when it sets none.</summary>
            public HoldGuide.Pose HeldPose;
            /// <summary>
            /// Those of the hold that plays, laid over its style's pose. They ease out with it: dropped with the item, a hand put down
            /// what it held and snapped 33 cm to the style's pose (the owner's log, 2026-12-24).
            /// </summary>
            public HoldGuide.Pose Own;
            public Transform[] OwnBones;
            public float Weight;
            public float Shown;
        }

        private readonly Arm[] _arms = { new() { Side = HandSide.Right }, new() { Side = HandSide.Left, Left = true } };
        private Animator _animator;
        private Hands _hands;
        private Ragdoll _ragdoll;
        private AnimationOrchestrator _orchestrator;
        private HumanoidReachIk _reach;
        /// <summary>Added at runtime when the body turns procedural; null while the Animator draws it.</summary>
        private ProceduralHumanoidAnimator _procedural;
        private ProceduralGameBody _gameBody;
        /// <summary>Time since the holds were last eased and posed.</summary>
        private float _waitedSeconds;
        private int _upperBodyLayer = -1;
        private Dictionary<HoldStyle, HoldGuide.Pose> _poses;
        private HeldItemPoseLibrary _itemPoses;
        private bool _itemPosesFound;

        /// <summary>Eiko's hold guide data (HoldGuidePoses.json), which the procedural animation viewer's Item holds mode reads to pose the arms.</summary>
        public TextAsset Guide => _guide;

        /// <summary>Raised once the arms and grip sockets are posed for the frame: what places a held item can follow.</summary>
        public event System.Action OnPosed;

        /// <summary>The hold a hand is playing (None when it holds nothing posed).</summary>
        public HoldStyle Playing(HandSide side) => ArmFor(side).Playing;

        /// <summary>How far the hand's arm is in its hold, 0–1, after anything that takes the arm over.</summary>
        public float Weight(HandSide side) => ArmFor(side).Shown;

        private Arm ArmFor(HandSide side) => _arms[side == HandSide.Right ? 0 : 1];

        private void Awake()
        {
            _animator = GetComponent<Animator>();
            _hands = GetComponent<Hands>();
            _ragdoll = GetComponent<Ragdoll>();
            _orchestrator = GetComponent<AnimationOrchestrator>();
            _reach = GetComponent<HumanoidReachIk>();
            if (_animator == null || !_animator.isHuman)
            {
                enabled = false;
                return;
            }

            _upperBodyLayer = _animator.GetLayerIndex(UpperBodyLayer);
            Setup(_arms[0], HumanBodyBones.RightUpperArm, HumanBodyBones.RightHand, "hold.r");
            Setup(_arms[1], HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftHand, "hold.l");
            _poses = HoldGuide.Parse(_guide != null ? _guide.text : null);
        }

        private void Setup(Arm arm, HumanBodyBones upperArm, HumanBodyBones hand, string socket)
        {
            arm.Bones = HoldGuide.ArmBones(_animator.GetBoneTransform(upperArm), arm.Left);
            Transform handBone = _animator.GetBoneTransform(hand);
            arm.Socket = handBone != null ? handBone.Find(socket) : null;
            if (arm.Socket != null)
            {
                arm.RestPosition = arm.Socket.localPosition;
                arm.RestRotation = arm.Socket.localRotation;
            }
        }

        private void LateUpdate()
        {
            if (_hands == null)
            {
                return;
            }

            if (_procedural == null)
            {
                TryGetComponent(out _procedural);
            }

            if (_gameBody == null)
            {
                TryGetComponent(out _gameBody);
            }

            bool overProcedural = _procedural != null && _procedural.isActiveAndEnabled;
            _waitedSeconds += Time.deltaTime;
            // Between its full poses a procedural body shows the last one, these holds in it (RecordPose, below).
            if (overProcedural && _procedural.HeldPoseThisFrame)
            {
                return;
            }

            // Marked without what follows OnPosed, which is counted as the bridge's.
            ProceduralProfiling.HoldPoses.Begin();
            float rate = _waitedSeconds / HoldAnimation.BlendSeconds;
            _waitedSeconds = 0f;
            bool posed = false;
            bool upright = (_ragdoll == null || _ragdoll.Presentation == BodyPresentationState.Locomotion)
                // Over a procedural body, how far the action or loop has the arm says it (ArmTaken), eased.
                && (overProcedural || _orchestrator == null || !_orchestrator.IsFullBodyInteractionPlaying);
            float upperBody = _upperBodyLayer >= 0 ? _animator.GetLayerWeight(_upperBodyLayer) : 0f;
            // A procedural body's own stance takes the arms, not the Upper Body layer under it:
            // that layer holds the melee stance in Harm, which the procedural body does not show (ShownStance).
            if (overProcedural)
            {
                upperBody = _procedural.CombatBlend;
            }

            // A readied throw is not a new action, so the last one may still be the drink: the throw's own grip wins.
            bool keepsGrip = upright && overProcedural && _gameBody != null && _gameBody.KeepsGrips && _procedural.ThrowWeight <= 0f;

            foreach (Arm arm in _arms)
            {
                // A new hold waits for the old one to ease out, then eases in (as Deluxe does).
                // Resolve only when the hand takes something new, or the item changes its own hold (a sheet crumpled
                // in the hand): resolving reads the item's name, which allocates.
                Item held = HeldBy(arm.Side);
                arm.InHand = held != null;
                if (!arm.InHand)
                {
                    held = SharedLoad(arm);
                }

                // By reference: an item used up since the last pose is destroyed, and Unity's != takes that for the empty hand (#2139).
                if (!ReferenceEquals(held, arm.Held) || (arm.HeldOwn != null && arm.HeldOwn.Style != arm.HeldOwnStyle))
                {
                    arm.Held = held;
                    arm.HeldOwn = held != null && held.TryGetComponent(out ItemHoldStyle own) ? own : null;
                    arm.HeldOwnStyle = arm.HeldOwn != null ? arm.HeldOwn.Style : HoldStyle.Auto;
                    arm.HeldStyle = Posed(HoldStyles.Resolve(held));
                    arm.HeldPose = arm.HeldStyle != HoldStyle.None ? FindOwnPose(held) : null;
                }

                HoldStyle want = arm.HeldStyle;
                bool changes = want != arm.Playing || arm.HeldPose != arm.Own;
                if (changes && arm.Playing != HoldStyle.None && arm.Weight > 0f)
                {
                    arm.Weight = Mathf.MoveTowards(arm.Weight, 0f, rate);
                }
                else
                {
                    if (changes)
                    {
                        arm.Playing = want;
                        arm.Own = arm.HeldPose;
                        arm.OwnBones = arm.Own != null ? HoldGuide.Resolve(arm.Own, arm.Bones) : null;
                    }

                    arm.Weight = Mathf.MoveTowards(arm.Weight, want != HoldStyle.None ? 1f : 0f, rate);
                }

                bool reaching = _reach != null && _reach.IsReaching && _reach.ReachesWithRightHand == !arm.Left;
                float taken = _procedural != null ? _procedural.ArmTaken(arm.Left) : 0f;
                float free = (upright ? 1f : 0f) * (1f - upperBody) * (1f - taken) * (reaching ? 1f - _reach.Weight : 1f);
                arm.Shown = arm.Playing != HoldStyle.None ? arm.Weight * free : 0f;
                HoldGuide.Pose pose = arm.Shown > 0f ? _poses[arm.Playing] : null;
                if (pose != null)
                {
                    if (!arm.PoseBones.TryGetValue(pose, out Transform[] bones))
                    {
                        arm.PoseBones[pose] = bones = HoldGuide.Resolve(pose, arm.Bones);
                    }

                    LayCarry(pose, bones, arm.Own, arm.OwnBones, arm.Left, arm.Shown);
                    posed = true;
                }

                if (arm.Socket != null)
                {
                    // An item action has the arm, not the item's place in the hand (as in the viewer's ViewerActionItem).
                    float grip = keepsGrip && taken > 0f && arm.Playing != HoldStyle.None ? arm.Weight : arm.Shown;
                    MoveSocket(arm, grip > 0f ? _poses[arm.Playing] : null, grip);
                }
            }

            if (overProcedural)
            {
                // The holds are absolute poses, so an arm still coming back from a swing settles over them.
                posed |= _procedural.SettleArmsOverHolds();
                if (posed)
                {
                    _procedural.RecordPose();
                }
            }

            ProceduralProfiling.HoldPoses.End();
            OnPosed?.Invoke();
        }

        /// <summary>
        /// Looks up the carry bones the held item sets in the held item poses asset (by its prefab's name) once, as it is taken:
        /// resolving them every frame would allocate.
        /// </summary>
        private HoldGuide.Pose FindOwnPose(Item held)
        {
            if (held == null)
            {
                return null;
            }

            if (!_itemPosesFound)
            {
                _itemPosesFound = true;
                ProceduralAnimationSettings settings = Coimbra.ScriptableSettings.GetOrFind<ProceduralAnimationSettings>();
                _itemPoses = settings != null ? settings.HeldItemPoses : null;
            }

            return FindOwnCarry(_itemPoses, held.name);
        }

        /// <summary>
        /// The held item's own carry bones in <paramref name="library"/>, found by the item's name (a spawned copy's too): its
        /// <see cref="HeldItemSituation.Carry"/> pose, which both hands take (the left mirrored), or null when it sets none.
        /// </summary>
        public static HoldGuide.Pose FindOwnCarry(HeldItemPoseLibrary library, string itemName)
        {
            HeldItemHandPose own = library != null ? library.GetHandPoseByName(itemName, HeldItemSituation.Carry, false) : null;
            return own != null && own.Bones != null && own.Bones.Length > 0 ? own.AsPose() : null;
        }

        /// <summary>
        /// Lays a carry hold on one arm: the hold style's pose (the preset), then the item's own bones over it by the same
        /// weight, so the bones the item sets land where it set them and the rest keep the preset. <paramref name="own"/> is null
        /// for an item that sets none.
        /// </summary>
        public static void LayCarry(HoldGuide.Pose preset, Transform[] presetBones, HoldGuide.Pose own, Transform[] ownBones, bool left, float weight)
        {
            HoldGuide.Apply(preset, presetBones, left, weight);
            if (own != null)
            {
                HoldGuide.Apply(own, ownBones, left, weight);
            }
        }

        /// <summary>What an arm with an empty hand helps the other one hold: a load whose hold takes both arms, else null.</summary>
        private Item SharedLoad(Arm arm)
        {
            Arm other = arm == _arms[0] ? _arms[1] : _arms[0];
            return other.InHand && HoldAnimation.TakesBothArms(other.HeldStyle) ? other.Held : null;
        }

        private Item HeldBy(HandSide side)
        {
            foreach (Hand hand in _hands.PlayerHands)
            {
                if (hand != null && hand.Side == side)
                {
                    return hand.ItemInHand;
                }
            }

            return null;
        }

        /// <summary>Holds the guide has no pose for (none, or a style it lacks) leave the arm to the animation.</summary>
        private HoldStyle Posed(HoldStyle style) => _poses != null && _poses.ContainsKey(style) ? style : HoldStyle.None;

        /// <summary>
        /// Moves the hand's grip socket <paramref name="weight"/> of the way from rest to the hold's grip point. Its turn
        /// in the hand stays the same (knuckles along -X, the left's +X; thumb along +Z), so the hold gizmo, drawn as
        /// that hand, shows how every hold takes the item; only a hold that turns its hold bone (the Pinch, where the
        /// bone sits between the thumb and index tips, squared to them) turns the socket with it. The held item's grip point sits on
        /// the socket.
        /// </summary>
        private static void MoveSocket(Arm arm, HoldGuide.Pose pose, float weight)
        {
            HoldGuide.SocketPose(pose, arm.Left, weight, arm.RestPosition, arm.RestRotation, out Vector3 position, out Quaternion rotation);
            if ((arm.Socket.localPosition - position).sqrMagnitude > 1e-10f || Quaternion.Angle(arm.Socket.localRotation, rotation) > 0.01f)
            {
                arm.Socket.SetLocalPositionAndRotation(position, rotation);
            }
        }
    }
}
