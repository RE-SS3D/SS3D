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

        /// <summary>A hand this close to its grip on a placed item holds it there (the item is at its place); further and the item stays in the hand.</summary>
        private const float HandReachedMetres = 0.03f;

        /// <summary>A hand this far from its grip on a placed item has the item hang from it.</summary>
        private const float HandFarMetres = 0.2f;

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
        /// <summary>The held gun's own hold for the one-handed aim from the hip, when the library has one (else its aim grip holds it there).</summary>
        private HeldItemPose _hipPose;
        /// <summary>The held item's grip while it is thrown, when the library has one for it (the hold socket's pose in the item's frame).</summary>
        private HandGrip _throwGrip;
        private bool _hasThrowGrip;
        /// <summary>The held item's grip while it is thrown from below the waist: its own, else the throw grip (so there is one whenever either is).</summary>
        private HandGrip _throwUnderGrip;
        private bool _hasThrowUnderGrip;
        /// <summary>The held item's grip while the arm points, when the library has one for it (as <see cref="_throwGrip"/> is measured).</summary>
        private HandGrip _pointGrip;
        private bool _hasPointGrip;
        private HumanoidPointGesture _pointGesture;
        private Transform _secondaryGrip;
        private Transform _muzzle;
        private Transform _gameMuzzle;
        /// <summary>
        /// The bone or root the held item is placed in when its library entry places it from the body (chest or body anchor)
        /// instead of hanging it from the hand; null when it hangs from the hand.
        /// </summary>
        private Transform _placedFrame;
        /// <summary>The holding hand's grip, as a marker in <see cref="_placedFrame"/> (so it turns with the chest before the arms read it).</summary>
        private Transform _primaryGrip;
        /// <summary>The gun's muzzle as a marker in <see cref="_placedFrame"/>: the item itself is placed after the pose, the aim needs the muzzle in it.</summary>
        private Transform _placedMuzzle;
        private Vector3 _muzzleInItemPosition;
        private Quaternion _muzzleInItemRotation;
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
            RestoreSwitchedItems();
            ReleaseGrip();
            ReleaseOffHandGun();
            if (_holds != null)
            {
                _holds.OnPosed -= PlaceHeldItem;
            }

            if (_pointGesture != null)
            {
                _pointGesture.ArmTurned -= PointArmTurned;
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
            RestoreSwitchedItems();
            TrackHeldItem();
            TrackOffHandGun();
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
            // A gun aimed with one hand from the hip (any gun that is not a pistol) is held from there; a pistol held out with the other
            // hand busy is held out on the aim line, in the standing stance.
            bool ranged = snapshot.CombatMode == HumanoidCombatMode.Ranged;
            bool hip = ranged && snapshot.OneHandedAim;
            // A gun in one hand, either way, hangs from that hand by its own one-handed hold (its aim grip's hand until it has one), and
            // the other hand is not on it.
            bool pistolBusy = snapshot.PistolHold && snapshot.OffHandBusy;
            bool oneHand = hip || (ranged && pistolBusy);
            HeldItemPose hold = oneHand && _hipPose != null ? _hipPose : _gripPose;
            // Two guns aimed at once hang from their hands (neither is reached by both, nor placed from the chest).
            bool dual = DualWielding(snapshot);
            // A pistol's off hand that holds something else leaves the grip (a two-handed gun's other hand is reserved).
            bool secondary = !oneHand && !dual && _gripPose != null && _gripPose.HasSecondary && _secondaryGrip != null && !pistolBusy;
            // An item placed from the body is reached by both hands, and its muzzle aims the torso from where it will sit.
            bool placed = !oneHand && !dual && _placedFrame != null && _primaryGrip != null;
            Transform gunMuzzle = placed && _placedMuzzle != null ? _placedMuzzle : (_gameMuzzle != null ? _gameMuzzle : _muzzle);
            ProceduralCombatState state = new()
            {
                Mode = snapshot.CombatMode.ShownStance(),
                FollowsAim = snapshot.CombatMode == HumanoidCombatMode.Melee,
                WieldsGun = _hands != null && TwoHandedWeaponRules.TryGetWieldedRangedWeapon(_hands, out _, out _),
                ArmHold = snapshot.ArmHold,
                PistolHold = snapshot.PistolHold,
                WeaponInLeftHand = snapshot.MirrorUpperBody,
                OffHandBusy = snapshot.PistolHold && snapshot.OffHandBusy,
                OneHanded = hip,
                Muzzle = snapshot.CombatMode == HumanoidCombatMode.Ranged ? gunMuzzle : null,
                OffHandMuzzle = dual ? _offMuzzle : null,
                DualOffset = dual ? _dualOffset : Vector3.zero,
                PrimaryGrip = placed ? _primaryGrip : null,
                SecondaryGrip = secondary ? _secondaryGrip : null,
                PrimaryFingers = hold?.PrimaryFingers,
                SecondaryFingers = secondary ? _gripPose.SecondaryFingers : null,
                // The second gun of a dual wield is held as the first, mirrored: its hand takes the first's finger base too.
                GripBaseLeft = FingerBase(true, hold, dual && !snapshot.MirrorUpperBody),
                GripBaseRight = FingerBase(false, hold, dual && snapshot.MirrorUpperBody),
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
            _hasThrowGrip = _settings.HeldItemPoses != null && _settings.HeldItemPoses.TryGetThrowGripByName(itemObject.name, out _throwGrip);
            _hasThrowUnderGrip = _settings.HeldItemPoses != null && _settings.HeldItemPoses.TryGetThrowGripByName(itemObject.name, true, out _throwUnderGrip);
            AdoptHandPoses(itemObject.name);
            _hasPointGrip = _settings.HeldItemPoses != null && _settings.HeldItemPoses.TryGetPointGripByName(itemObject.name, out _pointGrip);
            if (_settings.HeldItemPoses != null)
            {
                _settings.HeldItemPoses.TryGetOneHandedByName(itemObject.name, out _hipPose);
            }

            if (_settings.HeldItemPoses != null && _settings.HeldItemPoses.TryGetByName(itemObject.name, out HeldItemPose pose))
            {
                _gripPose = pose;
                Transform placed = pose.Anchor != HeldItemAnchor.PrimaryHand && _procedural != null ? HeldItemPlacement.FrameOf(pose.Anchor, _procedural.Rig) : null;
                if (placed != null)
                {
                    _placedFrame = placed;
                    _primaryGrip = new GameObject("Procedural Primary Grip").transform;
                    _primaryGrip.SetParent(placed, false);
                }

                if (pose.HasSecondary)
                {
                    _secondaryGrip = new GameObject("Procedural Secondary Grip").transform;
                    _secondaryGrip.SetParent(_placedFrame != null ? _placedFrame : itemObject.transform, false);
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

                Transform realMuzzle = _gameMuzzle != null ? _gameMuzzle : _muzzle;
                if (_placedFrame != null && realMuzzle != null)
                {
                    // The muzzle's pose in the item, in metres: it moves with the item wherever the item is placed.
                    Transform itemTransform = itemObject.transform;
                    Quaternion inverse = Quaternion.Inverse(itemTransform.rotation);
                    _muzzleInItemPosition = inverse * (realMuzzle.position - itemTransform.position);
                    _muzzleInItemRotation = inverse * realMuzzle.rotation;
                    _placedMuzzle = new GameObject("Procedural Placed Muzzle").transform;
                    _placedMuzzle.SetParent(_placedFrame, false);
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

            if (_primaryGrip != null)
            {
                _primaryGrip.gameObject.Dispose(true);
            }

            if (_placedMuzzle != null)
            {
                _placedMuzzle.gameObject.Dispose(true);
            }

            _secondaryGrip = null;
            _primaryGrip = null;
            _placedMuzzle = null;
            _placedFrame = null;
            _muzzle = null;
            _gameMuzzle = null;
            _gripPose = null;
            _hipPose = null;
            _hasThrowGrip = false;
            _hasThrowUnderGrip = false;
            _hasPointGrip = false;
            ReleaseHandPoses();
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
            RestoreOffHandGun();
            // The arm that holds the item turns first (the item's arm turns), the item hangs from it, then the other hand reaches
            // its grip on the item where it is now and has its own turns on top: not in one go, or the other hand would reach
            // for where the grip was before the arm turned.
            bool posed = PoseSituationHands(HandsPosed.Holding);
            bool hung = HangHeldItem();
            HangOffHandGun();
            ReaimHeldGuns();
            if (hung && posed && _placedFrame == null && _procedural != null)
            {
                _procedural.ReachSecondaryGrip();
            }

            posed |= PoseSituationHands(HandsPosed.Other);
            posed |= _procedural != null && _procedural.PoseReloadHand(_hands);
            // Last: a change of which gun is aimed, or a second one, eases in from the pose shown before it.
            posed |= BlendGunSwitch();
            if (posed && _procedural != null)
            {
                _procedural.RecordPose();
            }
        }

        /// <summary>Hangs the held item by the grip the body is in (see <see cref="PlaceHeldItem"/>); false when it has none.</summary>
        private bool HangHeldItem()
        {
            if (_procedural == null || _procedural.Rig == null || _gripItem == null || (_gripPose == null && _hipPose == null && !_hasThrowGrip && !_hasThrowUnderGrip && !_hasPointGrip))
            {
                return false;
            }

            // A gun held in one hand (from the hip, or a pistol held out with the other hand busy) hangs from that hand, by its own
            // one-handed hold or else its aim grip's hand, whatever its aim placement is; lowered, by the hold it was aimed in.
            bool oneHand = _procedural.GunHold.GunInOneHand;
            HeldItemPose hold = oneHand && _hipPose != null ? _hipPose : _gripPose;
            float weight = hold != null ? _procedural.CombatBlend * _procedural.CoverWeight : 0f;
            float throwWeight = _hasThrowGrip || _hasThrowUnderGrip ? _procedural.ThrowWeight : 0f;
            float pointWeight = _hasPointGrip ? PointingWeight() : 0f;
            Transform item = _gripItem.transform;
            if ((weight <= 0f && throwWeight <= 0f && pointWeight <= 0f) || item.parent == null)
            {
                return false;
            }

            // Where the inventory placed it, to put back.
            _heldParent = item.parent;
            item.GetLocalPositionAndRotation(out _heldLocalPosition, out _heldLocalRotation);
            if (weight > 0f && _placedFrame != null && !oneHand && !_procedural.GunHold.DualWield)
            {
                // Placed from the body: the item sits at its placement in the chest's (or the root's) frame and both hands reach it.
                HeldItemPlacement.ItemInFrame(_gripPose, _procedural.Rig, _placedFrame, _gripLeft, out Vector3 placedPosition, out Quaternion placedRotation);
                Vector3 placed = _placedFrame.position + (_placedFrame.rotation * placedPosition);
                Quaternion placedTurn = _placedFrame.rotation * placedRotation;
                // A shot's kick moves the hand, not the chest the item sits on: the item and its grip kick with the hand.
                _procedural.CarryByShotKick(ref placed, ref placedTurn);
                // The hand eases onto its grip (a hold that just changed has it far off): until it is there the item stays in the
                // hand, or it would float at its place and the hand would chase it. On the grip the two are the same pose.
                Transform gripHand = _gripLeft ? _procedural.Rig.ArmLeft.End : _procedural.Rig.ArmRight.End;
                float reached = 1f;
                if (_primaryGrip != null)
                {
                    Vector3 grip = _primaryGrip.position;
                    Quaternion gripTurn = _primaryGrip.rotation;
                    _procedural.CarryByShotKick(ref grip, ref gripTurn);
                    reached = 1f - ProceduralMath.SmoothStep(HandReachedMetres, HandFarMetres, Vector3.Distance(gripHand.position, grip));
                }

                if (reached < 1f)
                {
                    HandHangTarget(hold, gripHand, out Vector3 handPlace, out Quaternion handTurn);
                    placed = Vector3.Lerp(handPlace, placed, reached);
                    placedTurn = Quaternion.Slerp(handTurn, placedTurn, reached);
                }

                item.SetPositionAndRotation(Vector3.Lerp(item.position, placed, weight), Quaternion.Slerp(item.rotation, placedTurn, weight));
            }
            else if (weight > 0f)
            {
                Transform hand = _gripLeft ? _procedural.Rig.ArmLeft.End : _procedural.Rig.ArmRight.End;
                HandHangTarget(hold, hand, out Vector3 handPlace, out Quaternion handTurn);
                item.SetPositionAndRotation(Vector3.Lerp(item.position, handPlace, weight), Quaternion.Slerp(item.rotation, handTurn, weight));
            }

            if (throwWeight > 0f)
            {
                BlendToThrowGrips(item, throwWeight);
            }

            if (pointWeight > 0f)
            {
                BlendToGrip(item, _pointGrip, pointWeight);
            }

            _heldMoved = true;
            return true;
        }

        /// <summary>Where <paramref name="hold"/>'s primary grip puts the item when it hangs from <paramref name="hand"/> (the left hand takes the mirrored grip).</summary>
        private void HandHangTarget(HeldItemPose hold, Transform hand, out Vector3 position, out Quaternion rotation)
        {
            hold.Primary.ItemInHand(out Vector3 inHand, out Quaternion turnInHand);
            if (_gripLeft)
            {
                _procedural.Rig.MirrorInBone(hand, ref inHand, ref turnInHand);
            }

            position = hand.position + (hand.rotation * inHand);
            rotation = hand.rotation * turnInHand;
        }

        /// <summary>How far the arm of the hand that holds the item is into a point, 0 to 1.</summary>
        private float PointingWeight()
        {
            if (_pointGesture == null)
            {
                _pointGesture = GetComponent<HumanoidPointGesture>();
                if (_pointGesture != null)
                {
                    _pointGesture.ArmTurned += PointArmTurned;
                }
            }

            if (_pointGesture == null || (_pointGesture.Side == HandSide.Left) != _gripLeft)
            {
                return 0f;
            }

            return Mathf.Clamp01(_pointGesture.Weight);
        }

        /// <summary>
        /// The held item by <paramref name="weight"/> toward where <paramref name="grip"/> puts it. A throw grip and a point grip
        /// are the hold socket's pose in the item, as a carry grip is, and the inventory hangs the item the same way
        /// (<c>ContainerItemDisplay.PlaceAtPoint</c>): a pivot at the display turned by the inverse of the grip, the item at minus
        /// the grip's place, unturned.
        /// </summary>
        private void BlendToGrip(Transform item, HandGrip grip, float weight)
        {
            GripTarget(item, grip, out Vector3 target, out Quaternion rotation);
            item.SetPositionAndRotation(Vector3.Lerp(item.position, target, weight), Quaternion.Slerp(item.rotation, rotation, weight));
        }

        /// <summary>
        /// The held item by <paramref name="weight"/> toward where a throw holds it: from above the head by the throw grip, from
        /// below the waist by the underhand grip (the throw grip when it has none of its own), the two mixed while the ready
        /// moves between them. An item with neither for one of them stays where it was placed for that one.
        /// </summary>
        private void BlendToThrowGrips(Transform item, float weight)
        {
            Vector3 over = item.position;
            Quaternion overRotation = item.rotation;
            if (_hasThrowGrip)
            {
                GripTarget(item, _throwGrip, out over, out overRotation);
            }

            Vector3 under = item.position;
            Quaternion underRotation = item.rotation;
            if (_hasThrowUnderGrip)
            {
                GripTarget(item, _throwUnderGrip, out under, out underRotation);
            }

            float above = Mathf.Clamp01(_procedural.ThrowOverFraction);
            item.SetPositionAndRotation(Vector3.Lerp(item.position, Vector3.Lerp(under, over, above), weight),
                Quaternion.Slerp(item.rotation, Quaternion.Slerp(underRotation, overRotation, above), weight));
        }

        /// <summary>Where <paramref name="grip"/> puts the held item (see <see cref="BlendToGrip"/>).</summary>
        private void GripTarget(Transform item, HandGrip grip, out Vector3 target, out Quaternion rotation)
        {
            Vector3 gripPosition = grip.Position;
            Quaternion gripRotation = grip.RotationQuaternion;
            if (_gripLeft)
            {
                gripPosition = HoldGuide.MirrorPosition(gripPosition);
                gripRotation = HoldGuide.MirrorRotation(gripRotation);
            }

            bool pivoted = _gripItem.TryGetComponent(out Item held) && ContainerItemDisplay.TryGetPivot(held, out Transform pivot) && pivot.parent != null;
            Transform display = pivoted ? item.parent.parent : item.parent;
            Quaternion turned = Quaternion.Inverse(gripRotation);
            target = display.TransformPoint(turned * -Vector3.Scale(gripPosition, item.localScale));
            rotation = display.rotation * turned;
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
            if (_gripPose != null && _gripItem != null && _placedFrame != null)
            {
                PlacePlacedMarkers();
                return;
            }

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

        /// <summary>
        /// For an item placed from the body: both hands' grips and the muzzle, as markers in the placement's frame (the pose
        /// they will have on the item once it is placed there), so the arms and the torso aim read them where the chest is
        /// this frame. A left-handed hold mirrors the right-handed placement and grips.
        /// </summary>
        private void PlacePlacedMarkers()
        {
            ProceduralRig rig = _procedural.Rig;
            HeldItemPlacement.ItemInFrame(_gripPose, rig, _placedFrame, _gripLeft, out Vector3 itemPosition, out Quaternion itemRotation);
            Transform primaryHand = _gripLeft ? rig.ArmLeft.End : rig.ArmRight.End;
            Transform otherHand = _gripLeft ? rig.ArmRight.End : rig.ArmLeft.End;
            PlaceMarker(_primaryGrip, _gripPose.Primary, _gripLeft ? primaryHand : null, itemPosition, itemRotation);
            if (_secondaryGrip != null)
            {
                PlaceMarker(_secondaryGrip, _gripPose.Secondary, _gripLeft ? otherHand : null, itemPosition, itemRotation);
            }

            if (_placedMuzzle != null)
            {
                HeldItemPlacement.OnItemInFrame(itemPosition, itemRotation, _muzzleInItemPosition, _muzzleInItemRotation, out Vector3 muzzlePosition, out Quaternion muzzleRotation);
                HeldItemPlacement.SetLocalPose(_placedMuzzle, _placedFrame, muzzlePosition, muzzleRotation);
            }
        }

        private void PlaceMarker(Transform marker, HandGrip grip, Transform mirroredHand, Vector3 itemPosition, Quaternion itemRotation)
        {
            HeldItemPlacement.GripInItem(grip, _procedural.Rig, mirroredHand, out Vector3 gripPosition, out Quaternion gripRotation);
            HeldItemPlacement.OnItemInFrame(itemPosition, itemRotation, gripPosition, gripRotation, out Vector3 position, out Quaternion rotation);
            HeldItemPlacement.SetLocalPose(marker, _placedFrame, position, rotation);
        }

        /// <summary>
        /// A hand's finger base for the grip: the item's own (captured with it, mirrored for a left-handed hold) or the library's.
        /// <paramref name="asPrimary"/>: the hand holds a second gun as the first, so it takes the base of the hand that holds the
        /// item (captured right-handed, mirrored onto the left hand), not the other hand's.
        /// </summary>
        private Quaternion[] FingerBase(bool left, HeldItemPose hold, bool asPrimary = false)
        {
            if (hold != null)
            {
                Quaternion[] own = hold.FingerBase(asPrimary || left == _gripLeft);
                if (own != null && own.Length > 0)
                {
                    return (asPrimary ? left : _gripLeft) ? MirroredFingers(own, left) : own;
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
