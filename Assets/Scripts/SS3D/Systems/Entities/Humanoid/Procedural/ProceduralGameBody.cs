using Coimbra;
using SS3D.Core;
using SS3D.Systems.Combat;
using SS3D.Systems.Entities.Data;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Inventory.Containers;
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
    /// there), the left hand by the mirror of the right-hand grip, as the mirrored stances expect. The item is
    /// <see cref="GameBodyHeldItem"/>'s, a second gun <see cref="GameBodyOffHandGun"/>'s and the fade between the two
    /// <see cref="GameBodyGunSwitch"/>'s; this class feeds them and keeps their order (<see cref="PlaceHeldItem"/>).
    /// </summary>
    /// <remarks>
    /// Coverage: the procedural body draws every state it has (locomotion, stances and aim, actions and reactions, injured
    /// movement, dragging, sitting (<see cref="SeatLayer"/>), Downed and the ragdoll). The few it has no clip for (floating, the jump and
    /// the quarter turns, the stab, downward and kick swings nothing calls, and the emote while not limping) show the Animator's pose, fading over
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
            Hashes("Emote"),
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
        /// <summary>The active hand's item, the second gun of a dual wield, and the fade when what they aim changes.</summary>
        private GameBodyHeldItem _held;
        private GameBodyOffHandGun _offHand;
        private GameBodyGunSwitch _gunSwitch;
        private Camera _view;
        /// <summary>Time since the procedural body's inputs were last read.</summary>
        private float _waitedSeconds;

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
            _held = new GameBodyHeldItem(gameObject, _procedural, _hands, _settings);
            _offHand = new GameBodyOffHandGun(_procedural, _hands, _settings);
            _gunSwitch = new GameBodyGunSwitch(_procedural, _hands, _settings);
            if (_holds != null)
            {
                _holds.OnPosed += PlaceHeldItem;
            }

            SubscribeActions();
        }

        private void OnDestroy()
        {
            UnsubscribeActions();
            _gunSwitch?.RestoreItems();
            _held?.ReleaseAll();
            _offHand?.Release();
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
            _gunSwitch.RestoreItems();
            _held.Track();
            _offHand.Track();
            ProceduralCombatState combat = BuildCombat(snapshot);
            FillActions(ref combat, snapshot);
            _procedural.Combat = combat;
            bool hasIntent = MovementIntent(out Vector3 intended);
            _procedural.BodyState = new ProceduralBodyState
            {
                Presentation = presentation,
                LimpSide = snapshot.LimpSide,
                InjuredLeg = snapshot.InjuredLeg,
                InjuredArmLeft = snapshot.InjuredArmLeft,
                InjuredArmRight = snapshot.InjuredArmRight,
                WaveSequence = _waveSequence,
                HasIntent = hasIntent,
                IntendedVelocity = intended,
                Dragged = snapshot.IsBeingDragged,
                Hovering = snapshot.IsHovering,
            };
            ReadSeat();
            Covered = IsCovered(snapshot);
            _procedural.CoverWeight = Mathf.MoveTowards(_procedural.CoverWeight, Covered ? 1f : 0f, waited / CoverFadeSeconds);
            SetDetail();
        }

        /// <summary>The seat this body sits in, or is getting in or out of, as this peer sees it (<see cref="SeatRegistry"/>).</summary>
        private void ReadSeat()
        {
            ProceduralBodyState state = _procedural.BodyState;
            if (SeatRegistry.TryGetSeatOf(gameObject, out ISeat seat) && seat.Exists)
            {
                state.HasSeat = true;
                state.Seated = seat.Phase is SeatPhase.SittingDown or SeatPhase.Seated;
                state.SeatHips = seat.HipsPosition;
                state.SeatFacing = seat.Facing;
                state.SeatSpot = seat.SitTransform.position;
                state.SeatPose = _settings.SeatPoses != null && _settings.SeatPoses.TryGet(seat.PoseId, out HumanoidKeyPose pose) ? pose : null;
            }

            _procedural.BodyState = state;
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
            bool dual = _offHand.IsAimed(snapshot);
            ProceduralCombatState state = new()
            {
                Mode = snapshot.CombatMode.ShownStance(),
                FollowsAim = snapshot.CombatMode == HumanoidCombatMode.Melee,
                WieldsGun = _hands != null && TwoHandedWeaponRules.TryGetWieldedRangedWeapon(_hands, out _, out _),
                ArmHold = snapshot.ArmHold,
                PistolHold = snapshot.PistolHold,
                WeaponInLeftHand = snapshot.MirrorUpperBody,
                OffHandBusy = snapshot.PistolHold && snapshot.OffHandBusy,
                // A gun aimed with one hand from the hip (any gun that is not a pistol) is held from there; a pistol held out with the other
                // hand busy is held out on the aim line, in the standing stance.
                OneHanded = snapshot.CombatMode == HumanoidCombatMode.Ranged && snapshot.OneHandedAim,
                OffHandMuzzle = dual ? _offHand.Muzzle : null,
            };
            _held.FillState(ref state, snapshot, dual);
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
        /// Everything but floating (a body hovering on a jetpack is covered: it is upright and in control), and the Animator states the procedural body has no clip for. A ragdoll is
        /// covered with the Animator off: the procedural body shows the bones as the ragdoll leaves them. A dragging body is
        /// covered too: <see cref="HumanoidDragHold"/> poses its grip on top.
        /// </summary>
        private bool IsCovered(BodyAnimationSnapshot snapshot)
        {
            if (snapshot.IsHovering)
            {
                // The Animator plays its floating clip underneath, and the procedural body takes only its legs.
                return _gameAnimator.enabled;
            }

            if (snapshot.IsFloating)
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

        /// <summary>
        /// Once the arms are posed: the held item's fingers and arm turns for what the body does, then the item moved to the grip
        /// for it (<see cref="GameBodyHeldItem.Hang"/>) and a second gun to its hand, the other hand to its grip on the item, the
        /// free hand of a pistol reload, and the fade when what is aimed changes. Recorded into the pose a body that poses less
        /// often shows again between its full ones.
        /// </summary>
        private void PlaceHeldItem()
        {
            using Unity.Profiling.ProfilerMarker.AutoScope profiled = ProceduralProfiling.Bridge.Auto();
            _held.Restore();
            _offHand.Restore();
            // The arm that holds the item turns first (the item's arm turns), the item hangs from it, then the other hand reaches
            // its grip on the item where it is now and has its own turns on top: not in one go, or the other hand would reach
            // for where the grip was before the arm turned.
            bool posed = _held.PoseHands(GameBodyHandPoses.HandsPosed.Holding);
            bool hung = _held.Hang();
            _offHand.Hang();
            ReaimHeldGuns();
            if (hung && posed && !_held.IsPlaced && _procedural != null)
            {
                _procedural.ReachSecondaryGrip();
            }

            posed |= _held.PoseHands(GameBodyHandPoses.HandsPosed.Other);
            posed |= _procedural != null && _procedural.PoseReloadHand(_hands);
            // Last: a change of which gun is aimed, or a second one, eases in from the pose shown before it.
            posed |= _gunSwitch.Blend();
            if (posed && _procedural != null)
            {
                _procedural.RecordPose();
            }
        }

        /// <summary>
        /// After the guns hang from their hands and the hand poses' arm turns are on the arms: each hand that aims a gun alone (two
        /// guns, or a pistol held out in one hand) turns until its gun's muzzle points at the aim, so a pose authored at another aim,
        /// or for a gun held on its own, does not leave it aimed up or down.
        /// </summary>
        private void ReaimHeldGuns()
        {
            ProceduralCombatState gun = _procedural != null ? _procedural.GunHold : default;
            if (_procedural == null || _procedural.Rig == null || !(gun.DualWield || gun.PistolOneHanded))
            {
                return;
            }

            float weight = _procedural.CombatBlend * _procedural.CoverWeight;
            _held.Reaim(gun.Muzzle, weight);
            if (gun.DualWield)
            {
                _offHand.Reaim(weight);
            }
        }
    }
}
