using Coimbra;
using SS3D.Core;
using SS3D.Systems.Combat;
using SS3D.Systems.Combat.Interactions;
using SS3D.Systems.Entities.Data;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Screens;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural
{
    /// <summary>
    /// The procedural body on a humanoid in the game (Phase 5 of the procedural humanoid animation effort, decisions 48–50).
    /// Added at runtime when <see cref="HumanoidBodyStateMachine.ProceduralBody"/> turns on, it puts a
    /// <see cref="ProceduralHumanoidAnimator"/> over the Animator, which keeps evaluating underneath as the game's timing source.
    /// Every frame, before that body poses, it turns the game's state into the procedural inputs: the stance and hold from the
    /// replicated snapshot, the aim from <see cref="HumanoidIkController"/> (the owner's point, else rebuilt from the synced yaw
    /// and pitch), and the held item's second-hand grip and muzzle. Out of combat a held item stays where the inventory holds
    /// it, on the hand's hold socket, and <see cref="HumanoidHoldPoses"/> poses that arm. In a combat stance an item with a
    /// grip in <see cref="HeldItemPoseLibrary"/> moves to it (the stances' arms and fingers were captured with the item
    /// there), the left hand by the mirror of the right-hand grip, as the mirrored stances expect.
    /// </summary>
    /// <remarks>
    /// Coverage: the procedural body draws every state it has (locomotion, stances and aim, actions and reactions, injured
    /// movement, dragging, Downed and the ragdoll). The few it has no clip for (floating, the jump and the quarter turns, the stab,
    /// downward and kick swings nothing calls, sitting, and the emote while not limping) show the Animator's pose, fading over
    /// <see cref="CoverFadeSeconds"/> either way. Its floor states follow <c>Ragdoll</c>, which moves the root itself.
    /// </remarks>
    [DefaultExecutionOrder(5)]
    public sealed partial class ProceduralGameBody : MonoBehaviour
    {
        private const float CoverFadeSeconds = 0.2f;

        /// <summary>The Animator states the procedural body has no clip for, per layer: Base, Upper Body, Additive, Full Body Override.</summary>
        private static readonly int[][] UncoveredStates =
        {
            Hashes("Floating", "Jump", "Turn Left 90", "Turn Right 90", "Injured Jump", "Injured Turn Left 90", "Injured Turn Right 90"),
            Hashes("Attack Stab", "Attack Downward", "Attack Kick"),
            Hashes(),
            Hashes("Sit", "Stand Up", "Emote"),
        };

        private ProceduralAnimationSettings _settings;
        private ProceduralHumanoidAnimator _procedural;
        private Animator _gameAnimator;
        private HumanoidBodyStateMachine _state;
        private HumanoidIkController _ik;
        private Ragdoll _ragdoll;
        /// <summary>The body's controller: on the owner it knows where the input means the body to go.</summary>
        private HumanoidController _controller;
        private Hands _hands;
        /// <summary>The body's hold poses, which move the hands' sockets: the held item is placed after them.</summary>
        private HumanoidHoldPoses _holds;
        private GameObject _gripItem;
        private bool _gripLeft;
        private HeldItemPose _gripPose;
        private Transform _secondaryGrip;
        private Transform _muzzle;
        private Transform _gameMuzzle;
        private Transform _heldParent;
        private Camera _view;
        private Vector3 _heldLocalPosition;
        private Quaternion _heldLocalRotation;
        private bool _heldMoved;
        /// <summary>Time since the procedural body's inputs were last read.</summary>
        private float _waitedSeconds;
        private readonly Quaternion[][] _mirroredFingers = new Quaternion[2][];
        private readonly Quaternion[][] _mirroredFingerSources = new Quaternion[2][];

        /// <summary>The procedural animator this body put over the Animator (null until it could).</summary>
        public ProceduralHumanoidAnimator Procedural => _procedural;

        /// <summary>The Animator state the procedural body draws this frame (group 2's coverage).</summary>
        public bool Covered { get; private set; }

        /// <summary>
        /// What the foot and floor probes stand on: everything but bodies, items, the ceiling and the vision occluders (the
        /// game's bodies keep their colliders, which the viewer's copies do not).
        /// </summary>
        public static int GroundMask => ~LayerMask.GetMask("Ignore Raycast", "UI", "TransparentFX", "Items", "Characters", "BodyParts", "StationCeiling",
            "VisionOccluder");

        /// <summary>Turns the procedural body on or off for <paramref name="body"/> on this peer.</summary>
        public static void Apply(GameObject body, bool on)
        {
            ProceduralGameBody existing = body.GetComponent<ProceduralGameBody>();
            if (on && existing == null)
            {
                body.AddComponent<ProceduralGameBody>();
            }
            else if (!on && existing != null)
            {
                existing.Dispose(true);
            }
        }

        private static int[] Hashes(params string[] names) => System.Array.ConvertAll(names, Animator.StringToHash);

        private void Awake()
        {
            _settings = ScriptableSettings.GetOrFind<ProceduralAnimationSettings>();
            _gameAnimator = GetComponent<Animator>();
            _state = GetComponent<HumanoidBodyStateMachine>();
            _ik = GetComponent<HumanoidIkController>();
            _ragdoll = GetComponent<Ragdoll>();
            _controller = GetComponent<HumanoidController>();
            _hands = GetComponent<Hands>();
            _holds = GetComponent<HumanoidHoldPoses>();
            if (_settings == null || _settings.KeyPoses == null || _gameAnimator == null || !_gameAnimator.isHuman)
            {
                UnityEngine.Debug.LogWarning("[ProceduralGameBody] No procedural animation settings or no humanoid Animator: the body keeps the Animator.", this);
                enabled = false;
                return;
            }

            // The rig reads its hinges from the rest pose when it wakes: put the bones there first. The Animator poses them
            // again before anything draws this frame.
            _gameAnimator.WriteDefaultValues();
            _procedural = gameObject.AddComponent<ProceduralHumanoidAnimator>();
            _procedural.RunOverAnimator();
            _procedural.UseSettings(_settings.Gait, _settings.Body);
            _procedural.Configure(_settings.KeyPoses, _settings.Actions);
            _procedural.DebugDraw = false;
            _procedural.GroundMask = GroundMask;
            _procedural.CoverWeight = 0f;
            if (_holds != null)
            {
                _holds.OnPosed += PlaceHeldItem;
            }

            SubscribeActions();
        }

        private void OnDestroy()
        {
            UnsubscribeActions();
            ReleaseGrip();
            if (_holds != null)
            {
                _holds.OnPosed -= PlaceHeldItem;
            }

            if (_procedural != null)
            {
                _procedural.Dispose(true);
            }
        }

        /// <summary>After the Animator and the IK controller, before the procedural body poses (it runs at 10).</summary>
        private void LateUpdate()
        {
            using Unity.Profiling.ProfilerMarker.AutoScope profiled = ProceduralProfiling.Bridge.Auto();
            if (_procedural == null || _procedural.Rig == null)
            {
                return;
            }

            _waitedSeconds += Time.deltaTime;
            // Between full poses the body shows its last one, so its inputs wait for the next. A knockdown does not: the
            // body must take it this frame, or it would write its held pose over the ragdoll.
            ProceduralPresentation presentation = PresentationOf(_ragdoll);
            if (!_procedural.PosesNext && presentation == _procedural.BodyState.Presentation)
            {
                return;
            }

            float waited = _waitedSeconds;
            _waitedSeconds = 0f;
            BodyAnimationSnapshot snapshot = _state != null ? _state.Snapshot : BodyAnimationSnapshot.Default;
            TrackHeldItem();
            ProceduralCombatState combat = BuildCombat(snapshot);
            FillActions(ref combat, snapshot);
            _procedural.Combat = combat;
            bool hasIntent = MovementIntent(out Vector3 intended);
            _procedural.BodyState = new ProceduralBodyState
            {
                Presentation = presentation,
                // The Animator's Speed, eased as the orchestrator sets it: what Ragdoll picks the Downed fall by.
                GaitSpeed = _gameAnimator.GetFloat(Animations.Humanoid.MovementSpeed),
                LimpSide = snapshot.LimpSide,
                InjuredLeg = snapshot.InjuredLeg,
                InjuredArmLeft = snapshot.InjuredArmLeft,
                InjuredArmRight = snapshot.InjuredArmRight,
                WaveSequence = _waveSequence,
                HasIntent = hasIntent,
                IntendedVelocity = intended,
                Dragged = snapshot.IsBeingDragged,
            };
            Covered = IsCovered(snapshot);
            _procedural.CoverWeight = Mathf.MoveTowards(_procedural.CoverWeight, Covered ? 1f : 0f, waited / CoverFadeSeconds);
            SetDetail();
        }

        /// <summary>How often this body poses and whether its fingers do, from how large it shows on this screen.</summary>
        private void SetDetail()
        {
            bool server = _state != null && _state.IsServerInitialized;
            bool dedicated = server && !_state.IsClientInitialized;
            Camera view = dedicated ? null : PlayerView();
            float share = view != null ? ProceduralDetail.ScreenShare(view, transform.position) : -1f;
            bool driven = _controller != null && _controller.IsOwner && _controller.enabled;
            ProceduralDetail.Level level = ProceduralDetail.For(driven, dedicated, server, share);
            _procedural.UpdateInterval = level.Interval;
            _procedural.Fingers = level.Fingers;
        }

        /// <summary>The gameplay camera, found once it exists.</summary>
        private Camera PlayerView()
        {
            if (_view == null)
            {
                CameraSubSystem cameras = SubSystems.GetOrNull<CameraSubSystem>();
                if (cameras == null || cameras.PlayerCamera == null || !cameras.PlayerCamera.TryGetComponent(out _view))
                {
                    _view = Camera.main;
                }
            }

            return _view;
        }

        /// <summary>The procedural pose covers the whole body, so nothing the game writes to the bones before it shows.</summary>
        public bool HidesAnimatorPose => Covered && _procedural != null && _procedural.CoverWeight >= 0.999f && isActiveAndEnabled;

        /// <summary>
        /// Where the body means to go: on its owner from the input (sent on to the other peers), elsewhere as the owner sent
        /// it. A body no one drives has none, and its feet follow the path's curve.
        /// </summary>
        private bool MovementIntent(out Vector3 intended)
        {
            if (_controller != null && _controller.IsOwner)
            {
                bool driven = _controller.enabled;
                intended = driven ? _controller.IntendedVelocity : Vector3.zero;
                if (_state != null)
                {
                    _state.SubmitMovementIntent(driven, intended);
                }

                return driven;
            }

            intended = Vector3.zero;
            return _state != null && _state.TryGetMovementIntent(out intended);
        }

        private ProceduralCombatState BuildCombat(BodyAnimationSnapshot snapshot)
        {
            // A pistol's off hand that holds something else leaves the grip (a two-handed gun's other hand is reserved).
            bool secondary = _gripPose != null && _gripPose.HasSecondary && _secondaryGrip != null
                && !(snapshot.PistolHold && snapshot.OffHandBusy);
            ProceduralCombatState state = new()
            {
                Mode = snapshot.CombatMode.ShownStance(),
                FollowsAim = snapshot.CombatMode == HumanoidCombatMode.Melee,
                ArmHold = snapshot.ArmHold,
                PistolHold = snapshot.PistolHold,
                WeaponInLeftHand = snapshot.MirrorUpperBody,
                OffHandBusy = snapshot.PistolHold && snapshot.OffHandBusy,
                Muzzle = snapshot.CombatMode == HumanoidCombatMode.Ranged ? (_gameMuzzle != null ? _gameMuzzle : _muzzle) : null,
                SecondaryGrip = secondary ? _secondaryGrip : null,
                PrimaryFingers = _gripPose?.PrimaryFingers,
                SecondaryFingers = secondary ? _gripPose.SecondaryFingers : null,
                GripBaseLeft = FingerBase(true),
                GripBaseRight = FingerBase(false),
            };
            if (_ik != null && _ik.TryGetCombatAimPoint(out Vector3 aim))
            {
                state.HasAimPoint = true;
                state.AimPoint = aim;
            }

            if (_hands != null && _hands.TryGetLookPoint(out Vector3 look))
            {
                state.HasLookPoint = true;
                state.LookPoint = look;
            }

            return state;
        }

        private static ProceduralPresentation PresentationOf(Ragdoll ragdoll)
        {
            return ragdoll == null ? ProceduralPresentation.Standing : ragdoll.Presentation switch
            {
                BodyPresentationState.Downed => ProceduralPresentation.Downed,
                BodyPresentationState.Collapsed => ProceduralPresentation.Collapsed,
                BodyPresentationState.Dead => ProceduralPresentation.Dead,
                _ => ProceduralPresentation.Standing,
            };
        }

        /// <summary>
        /// Everything but floating and sitting, and the Animator states the procedural body has no clip for. A ragdoll is
        /// covered with the Animator off: the procedural body shows the bones as the ragdoll leaves them. A dragging body is
        /// covered too: <see cref="HumanoidDragHold"/> poses its grip on top.
        /// </summary>
        private bool IsCovered(BodyAnimationSnapshot snapshot)
        {
            if (snapshot.IsFloating || snapshot.IsSeated)
            {
                return false;
            }

            if (!_gameAnimator.enabled)
            {
                return true;
            }

            for (int layer = 0; layer < UncoveredStates.Length && layer < _gameAnimator.layerCount; layer++)
            {
                if (layer > 0 && _gameAnimator.GetLayerWeight(layer) < 0.01f)
                {
                    continue;
                }

                if (Contains(UncoveredStates[layer], _gameAnimator.GetCurrentAnimatorStateInfo(layer).shortNameHash)
                    || (_gameAnimator.IsInTransition(layer) && Contains(UncoveredStates[layer], _gameAnimator.GetNextAnimatorStateInfo(layer).shortNameHash)))
                {
                    return false;
                }
            }

            return true;
        }

        private static bool Contains(int[] hashes, int hash) => System.Array.IndexOf(hashes, hash) >= 0;

        /// <summary>The active hand's item: its grip from the library, a second-hand grip marker on it and, for a gun, its muzzle.</summary>
        private void TrackHeldItem()
        {
            Hand hand = _hands != null ? _hands.SelectedHand : null;
            Item item = hand != null ? hand.ItemInHand : null;
            GameObject itemObject = item != null ? item.gameObject : null;
            bool left = hand != null && hand.Side == HandSide.Left;
            if (itemObject != _gripItem || left != _gripLeft)
            {
                ReleaseGrip();
                _gripItem = itemObject;
                _gripLeft = left;
                if (itemObject != null)
                {
                    AdoptGrip(itemObject);
                }
            }

            PlaceSecondaryGrip();
        }

        private void AdoptGrip(GameObject itemObject)
        {
            if (_settings.HeldItemPoses != null && _settings.HeldItemPoses.TryGetByName(itemObject.name, out HeldItemPose pose))
            {
                _gripPose = pose;
                if (pose.HasSecondary)
                {
                    _secondaryGrip = new GameObject("Procedural Secondary Grip").transform;
                    _secondaryGrip.SetParent(itemObject.transform, false);
                }
            }

            if (itemObject.TryGetComponent(out RangedWeaponItemExtension weapon))
            {
                // The gun's own muzzle when it has one (the procedural aim turns its forward onto the aim point); else, as
                // RangedWeaponItemExtension.GetMuzzleWorldPose, a marker 35 cm along the item's forward.
                Transform own = weapon.Muzzle;
                if (own != null && own != weapon.transform)
                {
                    _gameMuzzle = own;
                }
                else
                {
                    weapon.GetMuzzleWorldPose(out Vector3 position, out Vector3 forward);
                    _muzzle = new GameObject("Procedural Muzzle").transform;
                    _muzzle.SetParent(weapon.transform, false);
                    _muzzle.SetPositionAndRotation(position, Quaternion.LookRotation(forward));
                }
            }
        }

        private void ReleaseGrip()
        {
            RestoreHeldItem();
            _heldParent = null;
            if (_secondaryGrip != null)
            {
                _secondaryGrip.gameObject.Dispose(true);
            }

            if (_muzzle != null)
            {
                _muzzle.gameObject.Dispose(true);
            }

            _secondaryGrip = null;
            _muzzle = null;
            _gameMuzzle = null;
            _gripPose = null;
            _gripItem = null;
            _mirroredFingers[0] = _mirroredFingers[1] = null;
            _mirroredFingerSources[0] = _mirroredFingerSources[1] = null;
        }

        /// <summary>
        /// Once the arms are posed: as the body turns into a combat stance, the held item moves from the inventory's placement to
        /// where its library grip puts it in the hand (the mirrored right-hand grip for the left), and back as it leaves.
        /// </summary>
        private void PlaceHeldItem()
        {
            using Unity.Profiling.ProfilerMarker.AutoScope profiled = ProceduralProfiling.Bridge.Auto();
            RestoreHeldItem();
            if (_procedural == null || _procedural.Rig == null || _gripItem == null || _gripPose == null)
            {
                return;
            }

            float weight = _procedural.CombatBlend * _procedural.CoverWeight;
            Transform item = _gripItem.transform;
            if (weight <= 0f || item.parent == null)
            {
                return;
            }

            // Where the inventory placed it, to put back.
            _heldParent = item.parent;
            item.GetLocalPositionAndRotation(out _heldLocalPosition, out _heldLocalRotation);
            Transform hand = _gripLeft ? _procedural.Rig.ArmLeft.End : _procedural.Rig.ArmRight.End;
            _gripPose.Primary.ItemInHand(out Vector3 position, out Quaternion rotation);
            if (_gripLeft)
            {
                _procedural.Rig.MirrorInBone(hand, ref position, ref rotation);
            }

            item.SetPositionAndRotation(Vector3.Lerp(item.position, hand.position + (hand.rotation * position), weight),
                Quaternion.Slerp(item.rotation, hand.rotation * rotation, weight));
            _heldMoved = true;
        }

        /// <summary>The held item back where the inventory placed it, if it is still there.</summary>
        private void RestoreHeldItem()
        {
            if (!_heldMoved)
            {
                return;
            }

            _heldMoved = false;
            if (_gripItem != null && _gripItem.transform.parent == _heldParent)
            {
                _gripItem.transform.SetLocalPositionAndRotation(_heldLocalPosition, _heldLocalRotation);
            }
        }

        /// <summary>The second hand's grip on the item (captured right-handed; mirrored onto the right hand for a left-handed hold).</summary>
        private void PlaceSecondaryGrip()
        {
            if (_secondaryGrip == null || _gripPose == null || _gripItem == null)
            {
                return;
            }

            Vector3 position = _gripPose.Secondary.Position;
            Quaternion rotation = _gripPose.Secondary.RotationQuaternion;
            if (_gripLeft)
            {
                _procedural.Rig.MirrorHandOnItem(_procedural.Rig.ArmRight.End, ref position, ref rotation);
            }

            Vector3 scale = _gripItem.transform.lossyScale;
            _secondaryGrip.localPosition = new Vector3(position.x / scale.x, position.y / scale.y, position.z / scale.z);
            _secondaryGrip.localRotation = rotation;
        }

        /// <summary>A hand's finger base for the grip: the item's own (captured with it, mirrored for a left-handed hold) or the library's.</summary>
        private Quaternion[] FingerBase(bool left)
        {
            if (_gripPose != null)
            {
                Quaternion[] own = _gripPose.FingerBase(left == _gripLeft);
                if (own != null && own.Length > 0)
                {
                    return _gripLeft ? MirroredFingers(own, left) : own;
                }
            }

            return _settings.HeldItemPoses != null ? _settings.HeldItemPoses.GripBase(left) : null;
        }

        private Quaternion[] MirroredFingers(Quaternion[] partner, bool left)
        {
            int slot = left ? 0 : 1;
            if (_mirroredFingerSources[slot] == partner && _mirroredFingers[slot] != null)
            {
                return _mirroredFingers[slot];
            }

            ProceduralRig rig = _procedural.Rig;
            Transform[][] fingers = left ? rig.GripFingersLeft : rig.GripFingersRight;
            if (fingers == null)
            {
                return partner;
            }

            Quaternion[] mirrored = new Quaternion[partner.Length];
            for (int f = 0; f < fingers.Length; f++)
            {
                for (int j = 0; j < fingers[f].Length; j++)
                {
                    int index = (f * HumanoidBoneNames.FingerJoints) + j;
                    if (index < partner.Length)
                    {
                        mirrored[index] = rig.MirrorLocalRotation(fingers[f][j], partner[index]);
                    }
                }
            }

            _mirroredFingerSources[slot] = partner;
            _mirroredFingers[slot] = mirrored;
            return mirrored;
        }
    }
}
