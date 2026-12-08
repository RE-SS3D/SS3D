using Coimbra.Services.Events;
using Coimbra.Services.PlayerLoopEvents;
using FishNet.Connection;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using SS3D.Attributes;
using SS3D.Core;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Inputs;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using UnityEngine;
using UnityEngine.InputSystem;
using InputSubSystem = SS3D.Systems.Inputs.InputSubSystem;

namespace SS3D.Systems.Combat
{
    /// <summary>How a body readies a throw (throw mode on, a throwable item in hand), as the other clients are told.</summary>
    public struct ThrowReadyState
    {
        public bool Active;
        /// <summary>The throw it readies (<see cref="ThrowAnimation"/>).</summary>
        public byte Variant;
        /// <summary>How far the cursor is, 0 to 255 of the item's range: the further, the further it winds back.</summary>
        public byte Reach;
    }

    /// <summary>
    /// Throw mode (R) and the server throw (Documents/architecture/2026-11_humanoid-animation-pass.md,
    /// Phase 3). The owner toggles throw mode, and the body readies a throw toward the cursor; the next primary click throws
    /// the active hand's item at the point under it. The server checks the throw, waits for the clip's release frame, and only
    /// then launches the item, so a knockdown, stun or hand swap before release keeps it in hand.
    /// </summary>
    public sealed partial class CombatInteractionNetwork
    {
        /// <summary>Extra facing hold after the release, so the follow-through does not swing away.</summary>
        private const float FacingHoldAfterRelease = 0.15f;
        private const float ReleaseClearanceRadius = 0.08f;
        /// <summary>A cursor closer to the feet than this says nothing about the way, metres.</summary>
        private const float AimDeadZone = 0.35f;
        /// <summary>The aim's facing is asked for this long each frame of throw mode, seconds.</summary>
        private const float AimFacingSeconds = 0.1f;
        private const float AimEyeHeight = 1.5f;

        private static CombatInteractionNetwork InThrowMode;

        private bool _throwModeActive;
        private bool _throwInputSubscribed;
        private Controls.HotkeysActions _throwHotkeys;
        private ThrowReadyState _ownerReady;
        private float _ownerAimYaw;
        private float _ownerAimPitch;

        private readonly SyncVar<ThrowReadyState> _syncedThrowReady = new();

        private float _pendingThrowAt = -1f;
        private Hand _pendingThrowHand;
        private Item _pendingThrowItem;
        private Vector3 _pendingThrowTarget;
        private int _pendingThrowVariant;

        public bool ThrowModeActive => _throwModeActive;

        /// <summary>This client is in throw mode, so Escape is its to take (it leaves the mode, and must not open the menu).</summary>
        public static bool ThrowModeClaimsEscape => InThrowMode != null && InThrowMode._throwModeActive;

        /// <summary>Server: a throw is waiting for its release frame.</summary>
        public bool HasPendingThrow => _pendingThrowAt >= 0f;

        public override void OnOwnershipClient(NetworkConnection prevOwner)
        {
            base.OnOwnershipClient(prevOwner);
            if (IsOwner)
            {
                SubscribeThrowInput();
            }
            else
            {
                UnsubscribeThrowInput();
                SetThrowMode(false);
            }
        }

        protected override void OnDestroyed()
        {
            UnsubscribeThrowInput();
            base.OnDestroyed();
        }

        private void SubscribeThrowInput()
        {
            if (_throwInputSubscribed || !SubSystems.TryGet(out InputSubSystem input))
            {
                return;
            }

            _throwHotkeys = input.Inputs.Hotkeys;
            _throwHotkeys.ThrowMode.performed += HandleThrowModePressed;
            _throwInputSubscribed = true;
        }

        private void UnsubscribeThrowInput()
        {
            if (!_throwInputSubscribed)
            {
                return;
            }

            _throwHotkeys.ThrowMode.performed -= HandleThrowModePressed;
            _throwInputSubscribed = false;
        }

        private void HandleThrowModePressed(InputAction.CallbackContext context)
        {
            if (IsOwner)
            {
                ToggleThrowMode();
            }
        }

        [Client]
        public void ToggleThrowMode() => SetThrowMode(!_throwModeActive);

        [Client]
        public void SetThrowMode(bool active)
        {
            _throwModeActive = active;
            if (active)
            {
                InThrowMode = this;
            }
            else
            {
                PublishThrowReady(default);
            }
        }

        /// <summary>
        /// Primary click in throw mode. Returns true when the click was used (thrown, or throw mode switched off with
        /// nothing it can throw: an empty hand, too heavy an item, a two-handed one with the other hand full), so the
        /// normal interaction does not run as well. A body that only can't act just now keeps the mode.
        /// </summary>
        [Client]
        public bool TryRunThrowPrimary()
        {
            if (!_throwModeActive)
            {
                return false;
            }

            Hand hand = GetActiveHand();
            Item item = hand != null ? hand.ItemInHand : null;
            bool canAct = !TryGetComponent(out HumanoidBodyStateMachine body) || body.CanPerformAction();
            if (item == null || (canAct && !CanThrow(hand, item, out _)))
            {
                SetThrowMode(false);
                return true;
            }

            if (TryGetThrowAim(out Vector3 aimPoint) && TryThrowAt(aimPoint) && TryGetComponent(out Systems.Interactions.InteractionController interactions))
            {
                interactions.HoverCursor.Confirm(Systems.Interactions.CursorConfirm.Place); // the throw's cross presses in where it was clicked
            }

            return true;
        }

        /// <summary>
        /// Owner: throws the active hand's item at <paramref name="aimPoint"/> (clamped to its range), plays the
        /// throw at once and asks the server to launch at the release frame. Ends throw mode. Scenarios call this
        /// directly in place of a mouse click.
        /// </summary>
        [Client]
        public bool TryThrowAt(Vector3 aimPoint)
        {
            Hand hand = GetActiveHand();
            Item item = hand != null ? hand.ItemInHand : null;
            if (item == null || !CanThrow(hand, item, out float range))
            {
                return false;
            }

            int variant = ChooseThrowVariant(item, ResolveLandingPoint(aimPoint, range, out _));
            Vector3 heading = aimPoint - transform.position;
            heading.y = 0f;
            if (heading.sqrMagnitude > 0.0001f && TryGetComponent(out HumanoidController controller))
            {
                // The body turns the rest of the way as it throws, standing or strafing; every peer gets the yaw as aim.
                AimAngles(aimPoint, out float yaw, out float pitch);
                controller.FaceThrow(yaw, ThrowAnimation.ReleaseSeconds(variant) + FacingHoldAfterRelease);
                if (TryGetComponent(out HumanoidBodyStateMachine body))
                {
                    body.SubmitAim(yaw, pitch);
                }

                GetComponentInChildren<HumanoidIkController>()?.SetThrowAimYaw(yaw);
            }

            // CmdThrow first: the server must hold the pending throw when the telegraph's trigger arrives.
            CmdThrow(aimPoint);
            if (TryGetComponent(out HumanoidCombatController combat))
            {
                combat.RequestAttack(AnimationTriggerId.Throw, 0f, (byte)variant);
            }

            SetThrowMode(false);
            return true;
        }

        /// <summary>
        /// Owner, every frame of throw mode: the body turns toward the cursor and readies the throw it would make there (no
        /// aim UI; the body shows it). Nothing readies without a throwable item, while a drop is under way, or while the
        /// hotkeys are off (typing).
        /// </summary>
        [Client]
        private void TickThrowMode()
        {
            if (!_throwModeActive)
            {
                return;
            }

            if (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame)
            {
                SetThrowMode(false);
                return;
            }

            ThrowReadyState ready = default;
            Hand hand = GetActiveHand();
            Item item = hand != null ? hand.ItemInHand : null;
            if (item != null && _throwHotkeys.ThrowMode.enabled && !DropAim.ClaimsEscape
                && CanThrow(hand, item, out float range) && TryGetThrowAim(out Vector3 aimPoint))
            {
                Vector3 landing = ResolveLandingPoint(aimPoint, range, out _);
                Vector3 flat = aimPoint - transform.position;
                flat.y = 0f;
                // A cursor on the body's own feet says nothing about the way: the last way holds.
                if (flat.magnitude > AimDeadZone || !_ownerReady.Active)
                {
                    AimAngles(aimPoint, out _ownerAimYaw, out _ownerAimPitch);
                }

                // The reach in sixteenths, so a still cursor sends nothing.
                ready = new ThrowReadyState
                {
                    Active = true,
                    Variant = (byte)ChooseThrowVariant(item, landing),
                    Reach = (byte)(Mathf.RoundToInt(Mathf.Clamp01(flat.magnitude / range) * 15f) * 17),
                };
                if (TryGetComponent(out HumanoidController controller))
                {
                    controller.FaceThrow(_ownerAimYaw, AimFacingSeconds);
                }

                if (TryGetComponent(out HumanoidBodyStateMachine body))
                {
                    body.SubmitAim(_ownerAimYaw, _ownerAimPitch);
                }
            }

            PublishThrowReady(ready);
        }

        /// <summary>
        /// Whether the body readies a throw, on every client: <paramref name="yaw"/> and <paramref name="pitch"/> are where
        /// it aims (the owner's cursor, elsewhere the synced aim).
        /// </summary>
        public bool TryGetThrowReady(out ThrowReadyState ready, out float yaw, out float pitch)
        {
            ready = IsOwner ? _ownerReady : _syncedThrowReady.Value;
            yaw = _ownerAimYaw;
            pitch = _ownerAimPitch;
            if (!IsOwner && TryGetComponent(out HumanoidBodyStateMachine body))
            {
                yaw = body.AimYaw;
                pitch = body.AimPitch;
            }

            return ready.Active;
        }

        private void PublishThrowReady(ThrowReadyState ready)
        {
            if (ready.Active == _ownerReady.Active && ready.Variant == _ownerReady.Variant && ready.Reach == _ownerReady.Reach)
            {
                return;
            }

            _ownerReady = ready;
            if (IsOwner)
            {
                CmdSetThrowReady(ready);
            }
        }

        /// <summary>
        /// Readied only for a throw the server would allow: it poses the server's body too, so a client cannot hold a
        /// wind-up with nothing to throw.
        /// </summary>
        [ServerRpc]
        private void CmdSetThrowReady(ThrowReadyState ready)
        {
            Hand hand = GetActiveHand();
            bool allowed = ready.Active && hand != null && CanThrow(hand, hand.ItemInHand, out _);
            _syncedThrowReady.Value = allowed ? ready : default;
        }

        public override void OnOwnershipServer(NetworkConnection prevOwner)
        {
            base.OnOwnershipServer(prevOwner);
            // Whoever had the body is not readying a throw with it any more.
            _syncedThrowReady.Value = default;
        }

        /// <summary>Shared hit buffer for the wall check (no array per throw).</summary>
        private static readonly RaycastHit[] ThrowHits = new RaycastHit[32];

        private static int _defaultLayerMask = -1;

        /// <summary>Resolved on first use; <see cref="LayerMask.GetMask"/> can't run in a static initializer.</summary>
        private static int DefaultLayerMask => _defaultLayerMask >= 0 ? _defaultLayerMask : _defaultLayerMask = LayerMask.GetMask("Default");

        /// <summary>The way and the height of <paramref name="aimPoint"/> from the body's eyes, degrees.</summary>
        private void AimAngles(Vector3 aimPoint, out float yaw, out float pitch)
        {
            Vector3 toAim = aimPoint - (transform.position + (Vector3.up * AimEyeHeight));
            Vector3 flat = new(toAim.x, 0f, toAim.z);
            yaw = flat.sqrMagnitude > 0.0001f ? Quaternion.LookRotation(flat).eulerAngles.y : transform.eulerAngles.y;
            pitch = Mathf.Clamp(Mathf.Atan2(toAim.y, Mathf.Max(0.01f, flat.magnitude)) * Mathf.Rad2Deg, -60f, 60f);
        }

        private bool TryGetThrowAim(out Vector3 aimPoint)
        {
            aimPoint = default;
            return TryGetComponent(out HumanoidController controller) && controller.TryGetCombatAimRay(out _, out aimPoint);
        }

        [AuthorityCheck(AuthorityKind.Revalidated, "RpcInput + ThrowRules.ClampToRange")]
        [ServerRpc]
        private void CmdThrow(Vector3 aimPoint)
        {
            if (HasPendingThrow || !RpcInput.IsFinite(aimPoint))
            {
                return;
            }

            Hand hand = GetActiveHand();
            Item item = hand != null ? hand.ItemInHand : null;
            if (item == null || !CanThrow(hand, item, out float range))
            {
                return;
            }

            _pendingThrowHand = hand;
            _pendingThrowItem = item;
            _pendingThrowTarget = ResolveLandingPoint(aimPoint, range, out _);
            int variant = ChooseThrowVariant(item, _pendingThrowTarget);
            _pendingThrowVariant = variant;
            _pendingThrowAt = Time.time + ThrowAnimation.ReleaseSeconds(variant);
        }

        [Server]
        public void ClearPendingThrow()
        {
            _pendingThrowAt = -1f;
            _pendingThrowHand = null;
            _pendingThrowItem = null;
        }

        private void HandleServerThrowUpdate(ref EventContext context, in UpdateEvent updateEvent)
        {
            if (!IsServerInitialized || !HasPendingThrow || Time.time < _pendingThrowAt)
            {
                return;
            }

            Hand hand = _pendingThrowHand;
            Item item = _pendingThrowItem;
            Vector3 target = _pendingThrowTarget;
            bool underhand = _pendingThrowVariant == ThrowAnimation.Underhand;
            ClearPendingThrow();

            if (!IsThrowStillValid(hand, item))
            {
                return;
            }

            ServerLaunch(hand, item, target, underhand);
        }

        /// <summary>
        /// Decision 13: an interrupted throw keeps the item. Knocked down, stunned (arms unusable,
        /// staggered), swapped hands, or the item already left the hand: no launch.
        /// </summary>
        [Server]
        private bool IsThrowStillValid(Hand hand, Item item)
        {
            return hand != null && item != null
                && hand.ItemInHand == item
                && GetActiveHand() == hand
                && CanThrow(hand, item, out _);
        }

        [Server]
        private void ServerLaunch(Hand hand, Item item, Vector3 target, bool underhand)
        {
            Vector3 feet = transform.position;
            Vector3 heading = target - feet;
            heading.y = 0f;
            if (heading.sqrMagnitude < 0.0001f)
            {
                heading = transform.forward;
            }

            Vector3 origin = ClearReleasePoint(feet, ThrowRules.ReleasePoint(feet, heading, hand.Side == HandSide.Left, underhand));
            float thrownWeight = ThrowRules.ThrownWeight(item);
            hand.PlaceHeldItemOutOfHand(origin, ItemPlacement.WorldRotation(item, ItemPlacement.YawOf(heading)));
            ServerPushFloatingThrower(heading, thrownWeight);

            if (item.TryGetComponent(out Rigidbody body))
            {
                body.isKinematic = false;
                body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
                ThrowFlight rules = ThrowFlight.For(item);
                Vector3 gravity = body.useGravity ? Physics.gravity * rules.Gravity : Vector3.zero;
                float flight = ThrowRules.FlightSeconds(item.transform.position, target) * rules.Time;
                body.linearVelocity = ThrowRules.LaunchVelocity(item.transform.position, target, gravity, flight);
                body.angularVelocity = Vector3.Cross(Vector3.up, heading.normalized) * 6f;
            }

            foreach (IThrowReleaseHandler handler in item.GetComponents<IThrowReleaseHandler>())
            {
                handler.ServerOnThrown(SS3D.Systems.Gamemodes.GamemodeEventLog.CkeyOf(hand));
            }
        }

        /// <summary>
        /// Throwing while floating pushes the thrower the other way, harder for heavier items (M15 R6, Decision 20). The
        /// server's movement step takes the push at its next tick (P4.4); the owner sees it with the reconcile.
        /// </summary>
        [Server]
        private void ServerPushFloatingThrower(Vector3 heading, float thrownWeight)
        {
            if (!Owner.IsValid || !TryGetComponent(out HumanoidBodyStateMachine body) || !body.Snapshot.IsFloating
                || !TryGetComponent(out HumanoidLivingController controller))
            {
                return;
            }

            controller.ServerAddCoastImpulse(ZeroGravityRules.ThrowRecoil(heading, thrownWeight));
        }

        /// <summary>Pulls the release point back toward the chest when a wall stands in front of the thrower.</summary>
        private Vector3 ClearReleasePoint(Vector3 feet, Vector3 release)
        {
            Vector3 chest = new(feet.x, release.y, feet.z);
            Vector3 toRelease = release - chest;
            float distance = toRelease.magnitude;
            if (distance < 0.001f)
            {
                return release;
            }

            Vector3 direction = toRelease / distance;
            int count = Physics.SphereCastNonAlloc(chest, ReleaseClearanceRadius, direction, ThrowHits, distance,
                DefaultLayerMask, QueryTriggerInteraction.Ignore);
            float clear = distance;
            for (int i = 0; i < count; i++)
            {
                RaycastHit hit = ThrowHits[i];
                if (hit.transform != null && !hit.transform.IsChildOf(transform) && hit.distance < clear)
                {
                    clear = Mathf.Max(0f, hit.distance - 0.01f);
                }
            }

            return chest + direction * clear;
        }

        /// <summary>
        /// Shared client/server check: a usable hand, a body that can act, a throwable weight, and both
        /// hands free for a two-handed item. Range is 0 when the answer is no.
        /// </summary>
        private bool CanThrow(Hand hand, Item item, out float range)
        {
            range = 0f;
            if (hand == null || item == null || !hand.CanUseHand)
            {
                return false;
            }

            if (TryGetComponent(out HumanoidBodyStateMachine body) && !body.CanPerformAction())
            {
                return false;
            }

            if (TwoHandedWeaponRules.RequiresBothHands(item, out _) && hand.HandsController is Hands hands)
            {
                foreach (Hand other in hands.PlayerHands)
                {
                    if (other != hand && !other.IsEmpty())
                    {
                        return false;
                    }
                }
            }

            range = ThrowRules.MaxRange(ThrowRules.ThrownWeight(item)) * ThrowFlight.For(item).Range;
            return range > 0f;
        }

        private Vector3 ResolveLandingPoint(Vector3 aimPoint, float range, out bool clamped)
        {
            Vector3 landing = ThrowRules.ClampToRange(transform.position, aimPoint, range, out clamped);
            if (clamped && Physics.Raycast(landing + Vector3.up * 1.5f, Vector3.down, out RaycastHit floor, 4f,
                    DefaultLayerMask, QueryTriggerInteraction.Ignore))
            {
                landing = floor.point;
            }

            return landing;
        }

        private Hand GetActiveHand()
        {
            Hands hands = GetComponent<Hands>();
            return hands != null ? hands.SelectedHand : null;
        }

        /// <summary>The throw for an item landing at <paramref name="landing"/>: from below when it is close.</summary>
        private int ChooseThrowVariant(Item item, Vector3 landing)
        {
            bool grenade = false;
            foreach (IThrowReleaseHandler handler in item.GetComponents<IThrowReleaseHandler>())
            {
                grenade |= handler.UsesGrenadeThrow;
            }

            Vector3 flat = landing - transform.position;
            flat.y = 0f;
            return ThrowAnimation.For(grenade, flat.magnitude);
        }
    }
}
