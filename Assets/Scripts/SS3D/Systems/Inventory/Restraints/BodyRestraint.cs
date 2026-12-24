using FishNet.Connection;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using SS3D.Attributes;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Data.Generated;
using SS3D.Interactions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Audio;
using SS3D.Systems.Entities;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Health;
using SS3D.Systems.Inputs;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using UnityEngine;
using UnityEngine.InputSystem;
using AudioType = SS3D.Systems.Audio.AudioType;
using ItemIds = SS3D.Data.Generated.Items;

namespace SS3D.Systems.Inventory.Restraints
{
    /// <summary>
    /// Whether a body wears handcuffs (main-hud.md §7, /tg/ <c>handcuffs.dm</c>). The server decides and every peer reads it:
    /// a cuffed body's hands do nothing (<see cref="Hand.CanUseHand"/>), it can't walk out of a drag, and it is drawn with its
    /// arms behind its back (<see cref="HumanoidCuffedPose"/>). The cuffs are used up when they go on and come back as an item
    /// when they come off. The resist key (<see cref="InputSubSystem.Resist"/>) or the menu starts working them off.
    /// </summary>
    public sealed class BodyRestraint : InteractionTargetNetworkBehaviour
    {
        private const int MaxRequestsPerSecond = 4;
        private const float SoundVolume = 0.5f;
        private const float SoundRange = 10f;

        [SessionScoped]
        private static BodyRestraint LocalBody;

        [SerializeField]
        [Tooltip("The ring worn on the left wrist, its hole along Z.")]
        private Mesh _leftCuff;

        [SerializeField]
        [Tooltip("The ring worn on the right wrist, its hole along Z.")]
        private Mesh _rightCuff;

        [SerializeField]
        private Material _cuffMaterial;

        private readonly SyncVar<bool> _cuffed = new();
        private readonly SyncVar<bool> _struggling = new();
        private readonly RequestLimiter _limiter = new(MaxRequestsPerSecond);

        private IInteraction[] _interactions;
        private HumanHealthController _health;
        private Ragdoll _ragdoll;
        private InputAction _key;

        /// <summary>The local player's cuffs went on or came off, or the local player took or left a body (the HUD's alert listens).</summary>
        [SessionScoped]
        public static event System.Action LocalChanged;

        /// <summary>Server: somebody was cuffed. A round may end on it: an operative in cuffs is out of the fight (antagonist-content.md §6).</summary>
        [SessionScoped]
        public static event System.Action ServerCuffed;

        /// <summary>Whether the body the local player drives is cuffed (the Restrained alert).</summary>
        public static bool IsLocalPlayerCuffed => LocalBody != null && LocalBody.IsCuffed;

        public bool IsCuffed => _cuffed.Value;

        /// <summary>The body is working at its cuffs, for everyone to see.</summary>
        public bool IsStruggling => _struggling.Value;

        /// <summary>Awake and in charge of its body: it takes no hands to work at cuffs, but it does take trying.</summary>
        public bool CanStruggle => IsCuffed && (_health == null || (_health.Snapshot.State != HealthState.Dead && _health.Snapshot.IsConscious))
            && (_ragdoll == null || !_ragdoll.IsKnockedDown);

        /// <summary>Whether <paramref name="body"/>, a component on a body's root, is cuffed.</summary>
        public static bool Holds(Component body) => body != null && body.TryGetComponent(out BodyRestraint restraint) && restraint.IsCuffed;

        /// <summary>/tg/ <c>canBeHandcuffed</c>: it takes two wrists.</summary>
        public static bool HasBothArms(HealthSnapshot snapshot) =>
            !snapshot.IsZoneSevered(BodyZone.LeftArm) && !snapshot.IsZoneSevered(BodyZone.RightArm);

        public bool CanBeCuffed => !IsCuffed && (_health == null || HasBothArms(_health.Snapshot));

        public override IInteraction[] CreateTargetInteractions(InteractionEvent interactionEvent)
        {
            // Asked at the hover rate for every body: nothing to offer on the ones that wear none.
            return IsCuffed
                ? _interactions ??= new IInteraction[] { new UncuffInteraction(this), new StruggleInteraction(this) }
                : System.Array.Empty<IInteraction>();
        }

        public override void OnStartServer()
        {
            base.OnStartServer();
            if (_health != null)
            {
                _health.SnapshotChanged += HandleHealthChanged;
            }
        }

        public override void OnStopServer()
        {
            if (_health != null)
            {
                _health.SnapshotChanged -= HandleHealthChanged;
            }

            _limiter.Clear();
            base.OnStopServer();
        }

        public override void OnStartClient()
        {
            base.OnStartClient();
            HumanoidCuffedPose pose = gameObject.GetComponent<HumanoidCuffedPose>();
            if (pose == null)
            {
                pose = gameObject.AddComponent<HumanoidCuffedPose>();
            }

            pose.SetLook(_leftCuff, _rightCuff, _cuffMaterial);
            FollowOwner();
        }

        public override void OnOwnershipClient(NetworkConnection prevOwner)
        {
            base.OnOwnershipClient(prevOwner);
            FollowOwner();
        }

        public override void OnStopClient()
        {
            Forget();
            base.OnStopClient();
        }

        /// <summary>Server: the cuffs go on. What the hands held falls; a drag they had ends by itself. False when they don't fit.</summary>
        public bool ServerCuff()
        {
            if (this.RefuseOnClient()) return false;
            if (!CanBeCuffed)
            {
                return false;
            }

            HealthBodyPresentation.DropHeldItems(this, true, 0);
            _cuffed.Value = true;
            ServerPlay(Sounds.HandcuffsLock);
            ServerCuffed?.Invoke();
            return true;
        }

        /// <summary>Server: the cuffs come off, into <paramref name="taker"/> when that hand is free, else onto the floor.</summary>
        public void ServerRelease(Hand taker = null)
        {
            if (this.RefuseOnClient()) return;
            if (!IsCuffed)
            {
                return;
            }

            _cuffed.Value = false;
            _struggling.Value = false;
            ServerPlay(Sounds.HandcuffsLock);
            if (!SubSystems.TryGet(out ItemSubSystem items))
            {
                return;
            }

            if (taker != null && taker.IsEmpty())
            {
                items.SpawnItemInContainer(ItemIds.Handcuffs, taker.Container);
            }
            else
            {
                Item cuffs = items.SpawnItemAtRest(ItemIds.Handcuffs, transform.position, transform.eulerAngles.y);
                ItemLifecycle.ServerTrack(cuffs);
            }
        }

        /// <summary>Server: starts a new pair going on, for its ratchet to be heard by whoever is near.</summary>
        public void ServerPlayRatchet() => ServerPlay(Sounds.HandcuffsRatchet);

        public void ServerSetStruggling(bool struggling)
        {
            if (this.RefuseOnClient()) return;
            _struggling.Value = struggling && IsCuffed;
        }

        /// <summary>Server: the body starts working at its cuffs, as a step of one of its own hands.</summary>
        public bool ServerStartStruggle()
        {
            if (this.RefuseOnClient()) return false;
            if (IsStruggling || !CanStruggle || !TryGetHand(out Hand hand))
            {
                return false;
            }

            InteractionReference reference = hand.Interact(new InteractionEvent(hand, this), new StruggleInteraction(this));
            if (Owner.IsValid)
            {
                TargetShowStruggle(Owner, reference.Id);
            }

            return true;
        }

        protected override void OnAwake()
        {
            base.OnAwake();
            _health = GetComponent<HumanHealthController>();
            _ragdoll = GetComponent<Ragdoll>();
            _cuffed.OnChange += HandleCuffedChanged;
        }

        protected override void OnDestroyed()
        {
            Forget();
            base.OnDestroyed();
        }

        /// <summary>The subscribers are the session's HUD and gamemode, which take their handlers off when they let go of the player and the round.</summary>
        [SessionReset(StateScope.Session)]
        private static int DropSessionState()
        {
            int found = (LocalChanged?.GetInvocationList().Length ?? 0) + (ServerCuffed?.GetInvocationList().Length ?? 0)
                + (LocalBody != null ? 1 : 0);
            LocalChanged = null;
            ServerCuffed = null;
            LocalBody = null;
            return found;
        }

        /// <summary>The ring over the owner's body, as a click on Struggle in the menu gives.</summary>
        [TargetRpc]
        private void TargetShowStruggle(NetworkConnection conn, int reference)
        {
            if (TryGetHand(out Hand hand))
            {
                hand.ClientInteract(new InteractionEvent(hand, this), new StruggleInteraction(this), new InteractionReference(reference));
            }
        }

        // Owner-only (RequireOwnership); the server decides from its own state whether there is anything to struggle against.
        [ServerRpc]
        private void CmdResist(NetworkConnection conn = null)
        {
            if (conn != null && _limiter.TryTake(conn.ClientId, Time.realtimeSinceStartupAsDouble))
            {
                ServerStartStruggle();
            }
        }

        private bool TryGetHand(out Hand found)
        {
            found = null;
            if (TryGetComponent(out Hands hands))
            {
                foreach (Hand hand in hands.PlayerHands)
                {
                    if (hand != null)
                    {
                        found = hand;
                        return true;
                    }
                }
            }

            return false;
        }

        /// <summary>Server: an arm came off, and the cuffs with it.</summary>
        private void HandleHealthChanged(HealthSnapshot snapshot)
        {
            if (IsServerInitialized && IsCuffed && !HasBothArms(snapshot))
            {
                ServerRelease();
            }
        }

        private void ServerPlay(string sound)
        {
            if (SubSystems.TryGet(out AudioSubSystem audio))
            {
                audio.PlayAudioSource(AudioType.Sfx, sound, transform.position + Vector3.up, null, false, SoundVolume,
                    Random.Range(0.95f, 1.05f), 1f, SoundRange);
            }
        }

        private void HandleCuffedChanged(bool previous, bool next, bool asServer)
        {
            if (LocalBody == this)
            {
                LocalChanged?.Invoke();
            }
        }

        /// <summary>The player's own body, or no longer it: its key and what the HUD reads.</summary>
        private void FollowOwner()
        {
            if (!IsOwner)
            {
                Forget();
                return;
            }

            LocalBody = this;
            if (_key == null && SubSystems.TryGet(out InputSubSystem input) && input != null)
            {
                _key = input.Resist;
                _key.performed += HandleKey;
            }

            LocalChanged?.Invoke();
        }

        private void Forget()
        {
            if (_key != null)
            {
                _key.performed -= HandleKey;
                _key = null;
            }

            if (LocalBody == this)
            {
                LocalBody = null;
                LocalChanged?.Invoke();
            }
        }

        private void HandleKey(InputAction.CallbackContext context)
        {
            if (IsOwner && IsCuffed && !InputInterface.IsCapturingText)
            {
                CmdResist();
            }
        }
    }
}
