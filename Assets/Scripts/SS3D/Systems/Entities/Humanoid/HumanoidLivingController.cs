using FishNet.Connection;
using SS3D.Core;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Health;
using SS3D.Systems.Stamina;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid
{
    /// <summary>
    /// Controls the movement for living biped characters that use the same armature
    /// as the human model uses.
    /// </summary>
    [RequireComponent(typeof(AnimationOrchestrator))]
    [RequireComponent(typeof(CharacterController))]
    [RequireComponent(typeof(Animator))]
    public class HumanoidLivingController : HumanoidController
    {

        [Header("Components")]
        [SerializeField] private CharacterController _characterController;
        [SerializeField] private StaminaController _staminaController;
        private EvaGearController _evaGear;
        private HumanHealthController _healthController;

        private Draggable _dragTarget;

        /// <summary>
        /// True while the object this body started dragging still exists and is still dragged. Read from the object
        /// rather than stored, so a drag that ends any other way (the object blows up, is deleted or the server lets go)
        /// frees the body to turn again (#1535).
        /// </summary>
        public bool IsDragging => _dragTarget != null && _dragTarget.Dragged;

        /// <summary>Called by <see cref="Furniture.DragInteraction"/> when this body starts (or, with null, stops) a drag.</summary>
        public void SetDragTarget(Draggable target) => _dragTarget = target;

        /// <summary>Exhausted bodies move slower; feet slow by the same factor (ExertionPenalty is a SyncVar, so remotes match).</summary>
        public override float LocomotionPlaybackRate => GearSpeedFactor * (_staminaController != null
            ? SprintExertion.MovementSpeedFactor(_staminaController.ExertionPenalty)
            : 1f);

        /// <summary>The run toggle survives, so sprinting returns when the boots let go (armor.md §3).</summary>
        public override bool IsRunning => base.IsRunning && (_evaGear == null || !_evaGear.MagbootsAnchored)
            && (_healthController == null || _healthController.Snapshot.CanSprint);

        /// <summary>World speed scale from worn gear. Reads synced state, because movement is owner-side.</summary>
        public float GearSpeedFactor => _evaGear != null ? _evaGear.MovementSpeedFactor : 1f;

        /// <summary>Planar coast while unsupported (no plenum). Used when predicted movement is disabled.</summary>
        private Vector3 _coastVelocity;

        /// <summary>
        /// Last frame's planar locomotion velocity while standing on support. A pure client never
        /// sees <see cref="HumanoidSupportState.Unsupported"/> (its AOI cannot prove open space), so
        /// when the server flips the Floating SyncVar first this is the velocity the body coasts with.
        /// </summary>
        private Vector3 _lastGroundedVelocity;

        public override void OnStartClient()
        {
            base.OnStartClient();
            _healthController = GetComponent<HumanHealthController>();
            _evaGear = GetComponent<EvaGearController>();
            ApplyCharacterControllerOwnership();
            if (!IsOwner)
            {
                return;
            }
        }

        public override void OnStartServer()
        {
            base.OnStartServer();
            ApplyCharacterControllerOwnership();
        }

        public override void OnOwnershipClient(NetworkConnection prevOwner)
        {
            base.OnOwnershipClient(prevOwner);
            ApplyCharacterControllerOwnership();
        }

        public override void OnOwnershipServer(NetworkConnection prevOwner)
        {
            base.OnOwnershipServer(prevOwner);
            ApplyCharacterControllerOwnership();
        }

        /// <summary>
        /// Only the owning peer simulates CharacterController. Remotes (including on the server)
        /// must keep it disabled so client-authoritative NetworkTransform can move the transform;
        /// an enabled CC ignores teleports and freezes server-side proximity (airlocks, etc.).
        /// </summary>
        private void ApplyCharacterControllerOwnership()
        {
            if (_characterController == null)
            {
                _characterController = GetComponent<CharacterController>();
            }

            if (_characterController == null)
            {
                return;
            }

            if (!IsOwner)
            {
                _characterController.enabled = false;
                return;
            }

            if (TryGetComponent(out Ragdoll ragdoll) && ragdoll.IsKnockedDown)
            {
                _characterController.enabled = false;
                return;
            }

            // A pure client instantiates the body at the origin and FishNet then writes the spawn
            // position to the transform. With auto sync transforms off, an already-enabled controller
            // keeps the origin, and its first Move puts the owner there (and, client-authoritative,
            // the server too). Re-enabling rebuilds it at the transform.
            _characterController.enabled = false;
            _characterController.enabled = true;
        }

        /// <summary>
        /// Server packs Floating SyncVar from full-map support so pure clients / remotes see deep space.
        /// </summary>
        protected override void ServerReconcileSpaceSupport()
        {
            if (BodyStateMachine == null)
            {
                return;
            }

            if (TryGetComponent(out Ragdoll ragdoll)
                && ragdoll.Presentation.IsRagdolled())
            {
                return;
            }

            HumanoidSupportState support = HumanoidSpaceSupport.GetSupportFor(this, transform.position);
            if (support == HumanoidSupportState.Unknown)
            {
                // Map/AOI not authoritative yet — never leave a stale Floating SyncVar packed.
                if (BodyStateMachine.Snapshot.IsFloating)
                {
                    BodyStateMachine.SetFloating(false);
                }

                return;
            }

            bool shouldFloat = support == HumanoidSupportState.Unsupported;
            if (BodyStateMachine.Snapshot.IsFloating != shouldFloat)
            {
                BodyStateMachine.SetFloating(shouldFloat);
            }
        }

        /// <summary>
        /// Executes the movement code and updates the IK targets
        /// </summary>
        protected override void ProcessCharacterMovement()
        {
            if (_healthController != null
                && BodyPresentationIntent.FromSnapshot(_healthController.Snapshot).IsRagdolled())
            {
                Input = Vector2.zero;
                TargetMovement = Vector3.zero;
                return;
            }

            if (TryGetComponent(out Ragdoll ragdoll)
                && ragdoll.Presentation.IsRagdolled())
            {
                // Collapse disables this controller; do not Move gravity/CC while down (fights ragdoll).
                return;
            }

            HumanoidSupportState support = HumanoidSpaceSupport.GetSupportFor(this, transform.position);
            bool coasting = ShouldCoast(support);
            // Avoid publishing walk Speed the same frame we enter space float (clears Floating via gait).
            ProcessPlayerInput(publishSpeed: !coasting);

            if (TryProcessSpaceFloat(support))
            {
                return;
            }

            // Gravity only snaps onto a floor collider. Tile support ignores height, so a body that
            // fell below the deck (plenum known, floor collider not mirrored yet) would otherwise
            // read as Supported and fall forever. Invincible walkers also cross open space this way.
            if (HasPhysicalFloorUnderfoot())
            {
                _characterController.Move(Physics.gravity);
            }
            else
            {
                // Stranded above the deck (e.g. recovered from a ragdoll over the station): fall back down.
                float drop = HumanoidSpaceSupport.GetDropToDeck(transform.position, -Physics.gravity.y * Time.deltaTime);
                if (drop > 0f)
                {
                    _characterController.Move(Vector3.down * drop);
                }
            }

            if (Input.magnitude != 0)
            {
                MoveMovementTarget(Input);
                if (!IsDragging)
                {
                    if (IsCombatMode())
                    {
                        RotatePlayerToCombatAim();
                    }
                    else
                    {
                        RotatePlayerToMovement();
                    }
                }

                MovePlayer();
                // Eased magnitude, not the gait target: animation and world speed ramp together (scaled to the
                // share actually moved, see MovedShare).
                PublishLocomotionVelocity(TargetMovement, TargetMovement.magnitude);
            }
            else
            {
                MovePlayer();
                MoveMovementTarget(Vector2.zero);
                if (IsCombatMode() && !IsDragging)
                {
                    RotatePlayerToCombatAim();
                }

                PublishLocomotionVelocity(TargetMovement, TargetMovement.magnitude);
            }
        }

        /// <summary>
        /// When no plenum underfoot: Floating anim, no gravity/WASD, coast last planar velocity.
        /// Unknown (client AOI lag): never enter float. Skip gravity only while no physical floor
        /// exists yet (prevents fall-through); once colliders are underfoot, walk normally even if
        /// tile occupancy is still Incomplete. Keep coasting only if SyncVar already Floating.
        /// Returns true when space float / AOI hold consumed this frame.
        /// </summary>
        private bool TryProcessSpaceFloat(HumanoidSupportState support)
        {
            bool wasFloating = BodyStateMachine != null && BodyStateMachine.Snapshot.IsFloating;

            if (support == HumanoidSupportState.Supported)
            {
                // Remember the walk/run velocity in case the server flips Floating before this
                // peer can see the open tile (remote clients never return Unsupported).
                _lastGroundedVelocity = CaptureLivingCoastVelocity();

                // Always clear: a pure client adopts a coast only while this is zero, so a value
                // kept through landing would launch its next float in the old direction.
                _coastVelocity = Vector3.zero;

                if (wasFloating)
                {
                    BodyStateMachine.SetFloating(false);
                }

                return false;
            }

            if (support == HumanoidSupportState.Unknown && !wasFloating)
            {
                // Tile knowledge incomplete (!HasPlenum / AOI miss). Do not float.
                // If floor colliders already mirrored, resume normal loco — holding forever
                // soft-locks spawn after the map is visible but occupancy still Unknown.
                if (HasPhysicalFloorUnderfoot())
                {
                    ApplyCharacterControllerOwnership();
                    return false;
                }

                // No colliders yet: no gravity (fall-through), but allow planar walk and
                // keep the owner CharacterController enabled.
                ApplyCharacterControllerOwnership();
                ProcessUnknownAoiHold();
                return true;
            }

            if (!wasFloating)
            {
                _coastVelocity = CaptureLivingCoastVelocity();
                BodyStateMachine?.SetFloating(true);
            }
            else if (_coastVelocity.sqrMagnitude <= 0.0001f)
            {
                // The server already flipped Floating while this peer still reads Unknown: the
                // local capture branch never ran. Coast with the last supported frame's velocity.
                _coastVelocity = ResolveCoastVelocity(_coastVelocity, _lastGroundedVelocity);
            }

            if (_coastVelocity.sqrMagnitude > 0.0001f)
            {
                _characterController.Move(_coastVelocity * Time.deltaTime);
            }

            MoveMovementTarget(Vector2.zero);
            if (IsCombatMode() && !IsDragging)
            {
                RotatePlayerToCombatAim();
            }

            PublishLocomotionVelocity(Vector3.zero, 0f);
            return true;
        }

        /// <summary>
        /// AOI gap with no floor colliders: skip gravity, still accept WASD so spawn is not frozen.
        /// </summary>
        private void ProcessUnknownAoiHold()
        {
            if (Input.magnitude != 0)
            {
                MoveMovementTarget(Input);
                if (!IsDragging)
                {
                    if (IsCombatMode())
                    {
                        RotatePlayerToCombatAim();
                    }
                    else
                    {
                        RotatePlayerToMovement();
                    }
                }

                MovePlayer();
                // Eased magnitude, not the gait target: animation and world speed ramp together (scaled to the
                // share actually moved, see MovedShare).
                PublishLocomotionVelocity(TargetMovement, TargetMovement.magnitude);
            }
            else
            {
                MovePlayer();
                MoveMovementTarget(Vector2.zero);
                if (IsCombatMode() && !IsDragging)
                {
                    RotatePlayerToCombatAim();
                }

                PublishLocomotionVelocity(TargetMovement, TargetMovement.magnitude);
            }
        }

        /// <summary>
        /// True when a non-trigger collider sits under the capsule (tile meshes mirrored even if
        /// <see cref="HumanoidSpaceSupport"/> is still Unknown).
        /// </summary>
        private bool HasPhysicalFloorUnderfoot()
        {
            if (_characterController == null)
            {
                return false;
            }

            float probe = (_characterController.height * 0.5f) + _characterController.skinWidth + 0.2f;
            Vector3 origin = transform.position + Vector3.up * 0.05f;
            return Physics.Raycast(origin, Vector3.down, probe, StationBounds.WithoutCeiling(Physics.DefaultRaycastLayers),
                QueryTriggerInteraction.Ignore);
        }

        private bool ShouldCoast(HumanoidSupportState support)
        {
            if (support == HumanoidSupportState.Unsupported)
            {
                return true;
            }

            return support == HumanoidSupportState.Unknown
                && BodyStateMachine != null
                && BodyStateMachine.Snapshot.IsFloating;
        }

        /// <summary>
        /// Coast velocity on entering space float: a locally captured velocity wins; otherwise the
        /// last supported-frame velocity is used (server Floating SyncVar outran local AOI).
        /// </summary>
        public static Vector3 ResolveCoastVelocity(Vector3 captured, Vector3 lastGrounded) =>
            captured.sqrMagnitude > 0.0001f ? captured : lastGrounded;

        private Vector3 CaptureLivingCoastVelocity()
        {
            if (TargetMovement.sqrMagnitude < 0.0001f)
            {
                return Vector3.zero;
            }

            float healthMultiplier = _healthController != null
                ? _healthController.Snapshot.MovementSpeedMultiplier
                : 1f;
            float exertionFactor = _staminaController != null
                ? SprintExertion.MovementSpeedFactor(_staminaController.ExertionPenalty)
                : 1f;
            float gait = FilterSpeed();
            float speed = _movementSpeed * healthMultiplier * GaitSpeedFactor() * exertionFactor * gait;
            return TargetMovement.normalized * speed;
        }

        protected override float FilterSpeed()
        {
            // Exhaustion no longer hard-blocks run (stamina.md §3); ExertionPenalty slows MovePlayer.
            return IsRunning ? RunAnimatorValue : WalkAnimatorValue;
        }

        /// <summary>
        /// Moves the player to the target movement
        /// </summary>
        protected override void MovePlayer()
        {
            // Health rewrite: MovementSpeedMultiplier subsumes the legacy per-foot FeetHealthFactor
            // (it already derives from LeftLeg/RightLeg zone damage). Combat scaling is orthogonal.
            float healthMultiplier = _healthController != null
                ? _healthController.Snapshot.MovementSpeedMultiplier
                : 1f;
            float exertionFactor = _staminaController != null
                ? SprintExertion.MovementSpeedFactor(_staminaController.ExertionPenalty)
                : 1f;

            Vector3 step = TargetMovement * (_movementSpeed * healthMultiplier * GaitSpeedFactor() * exertionFactor * GearSpeedFactor * Time.deltaTime);
            Vector3 before = transform.position;
            _characterController.Move(step);
            TrackMovedShare(step, transform.position - before);
        }

        /// <summary>
        /// World speed scale for the current stance and gait, so each matches its clips' cadence.
        /// Combat walk/run clips share a cadence across melee and ranged; peaceful walk is unscaled.
        /// </summary>
        private float GaitSpeedFactor()
        {
            if (IsCombatMode())
            {
                return IsRunning ? _combatRunSpeedFactor : _combatWalkSpeedFactor;
            }

            return IsRunning ? _peacefulRunSpeedFactor : 1f;
        }
    }

}
