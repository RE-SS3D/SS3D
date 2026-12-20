#pragma warning disable SS3D0012 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt L2)
using System;
using FishNet.Connection;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Systems.Audio;
using SS3D.Systems.Combat;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;

namespace SS3D.Systems.Health
{
    /// <summary>
    /// The body's EVA switches (Documents/design/armor.md §3, §6). Internals need a tank plus a mask
    /// or sealed helmet, and the server turns them off the moment either goes away. Magboots need
    /// both feet, and hold only while the body is upright over a floor. Integrated suit helmets
    /// deploy into a free head slot and retract automatically when the suit leaves. Switches stay
    /// where they are once the body can no longer work them.
    /// </summary>
    public class EvaGearController : NetworkActor
    {
        /// <summary>Where a tank can feed internals from, best first. Bags do not count.</summary>
        private const float ClunkVolume = 0.7f;
        private const float ClunkPitchOn = 0.7f;
        private const float ClunkPitchOff = 0.9f;
        private const float ClunkRange = 10f;
        private const float HelmetVolume = 0.55f;
        private const float HelmetPitchOn = 1.15f;
        private const float HelmetPitchOff = 0.95f;
        private const float HelmetRange = 8f;
        private const float ValveVolume = 1f;
        private const float ValveMinRange = 3f;
        private const float ValveRange = 8f;

        private static readonly ContainerType[] TankSlots =
        {
            ContainerType.SuitStorage,
            ContainerType.Pocket,
            ContainerType.Hand,
        };

        private readonly SyncVar<bool> _internalsAvailable = new();

        private readonly SyncVar<bool> _internalsOn = new();

        private readonly SyncVar<bool> _magbootsAvailable = new();

        private readonly SyncVar<bool> _magbootsOn = new();

        private readonly SyncVar<bool> _helmetAvailable = new();

        private readonly SyncVar<bool> _helmetOn = new();

        private HumanInventory _inventory;
        private Ragdoll _ragdoll;
        private HumanoidBodyStateMachine _bodyState;
        private HumanHealthController _health;

        /// <summary>Owner-only refusal feedback (e.g. trying to deploy a hardsuit helmet while wearing a hat).</summary>
        public event Action<string> OwnerNotice;

        /// <summary>Whether this body can work its switches. <see cref="HealthSnapshot.IsConscious"/> stays true in critical, so it cannot answer this.</summary>
        public bool CanSwitch => _health != null && _health.Snapshot.CanUseArms;

        public bool InternalsAvailable => _internalsAvailable.Value;

        public bool InternalsOn => _internalsOn.Value;

        public bool MagbootsAvailable => _magbootsAvailable.Value;

        public bool MagbootsOn => _magbootsOn.Value;

        public bool HelmetAvailable => _helmetAvailable.Value;

        public bool HelmetOn => _helmetOn.Value;

        /// <summary>Whether the boots hold right now. Built from synced state, so it reads the same on every peer.</summary>
        public bool MagbootsAnchored => _magbootsOn.Value && !_ragdoll.IsKnockedDown && !_bodyState.Snapshot.IsFloating;

        /// <summary>World speed and clip playback scale while the boots hold.</summary>
        public float MovementSpeedFactor => MagbootsAnchored ? HealthConstants.MagbootSpeedFactor : 1f;

        /// <summary>A sealed suit is worn: it covers the feet, so they step as shod ones (footstep audio). Reads the worn items.</summary>
        public bool WearsSealedSuit => _inventory != null && Wears<SealedGearItemExtension>(ContainerType.ExoSuit);

        protected override void OnAwake()
        {
            base.OnAwake();
            _ragdoll = GetComponent<Ragdoll>();
            _bodyState = GetComponent<HumanoidBodyStateMachine>();
            _health = GetComponent<HumanHealthController>();
            // Every peer: WearsSealedSuit reads the worn items on clients too.
            _inventory = GetComponent<HumanInventory>();
        }

        public override void OnStartServer()
        {
            base.OnStartServer();
            _inventory.OnContainerContentChanged += HandleContainerContentChanged;
            _inventory.OnInventorySetUp += HandleInventorySetUp;
            ServerRefresh();
        }

        protected override void OnDestroyed()
        {
            if (_inventory != null)
            {
                _inventory.OnContainerContentChanged -= HandleContainerContentChanged;
                _inventory.OnInventorySetUp -= HandleInventorySetUp;
            }

            base.OnDestroyed();
        }

        public void ClientToggleInternals() => CmdToggleInternals();

        [ServerRpc]
        private void CmdToggleInternals()
        {
            if (CanSwitch)
            {
                ServerSetInternals(!_internalsOn.Value);
            }
        }

        [Server]
        public void ServerSetInternals(bool on)
        {
            if (!IsServerInitialized)
            {
                return;
            }

            ServerRefresh();
            bool next = on && _internalsAvailable.Value;
            if (next == _internalsOn.Value)
            {
                return;
            }

            _internalsOn.Value = next;
            if (next)
            {
                // Only the valve opening has a sound, as in SS13; closing it is silent.
                SubSystems.Get<AudioSubSystem>().PlayAudioSource(
                    AudioType.Sfx, AudioTrackIds.InternalsOn, Transform.position, NetworkObject, false, ValveVolume, 1f, ValveMinRange, ValveRange);
            }
        }

        public void ClientToggleMagboots() => CmdToggleMagboots();

        [ServerRpc]
        private void CmdToggleMagboots()
        {
            if (CanSwitch)
            {
                ServerSetMagboots(!_magbootsOn.Value);
            }
        }

        [Server]
        public void ServerSetMagboots(bool on)
        {
            if (!IsServerInitialized)
            {
                return;
            }

            ServerRefresh();
            bool next = on && _magbootsAvailable.Value;
            if (next == _magbootsOn.Value)
            {
                return;
            }

            _magbootsOn.Value = next;
            SubSystems.Get<AudioSubSystem>().PlayAudioSource(
                AudioType.Sfx, AudioTrackIds.MagbootClunk, Transform.position, NetworkObject, false, ClunkVolume, next ? ClunkPitchOn : ClunkPitchOff, 1f, ClunkRange);
        }

        public void ClientToggleHelmet() => CmdToggleHelmet();

        [ServerRpc]
        private void CmdToggleHelmet()
        {
            if (CanSwitch)
            {
                ServerSetHelmet(!_helmetOn.Value, notifyOwner: true);
            }
        }

        /// <summary>
        /// Server: deploys or retracts the worn suit's integrated helmet. Deploying requires an empty
        /// <see cref="ContainerType.Head"/> slot (any worn hat blocks deployment until removed).
        /// </summary>
        [Server]
        public bool ServerSetHelmet(bool on, bool notifyOwner = false, bool playAudio = true)
        {
            if (!IsServerInitialized)
            {
                return false;
            }

            ServerRefresh();
            IntegratedHelmetItemExtension suit = FindWornIntegratedHelmet();
            if (suit == null || !_inventory.TryGetTypeContainer(ContainerType.Head, 0, out AttachedContainer head))
            {
                return false;
            }

            Item deployed = FindDeployedHelmet(head);
            if (on)
            {
                if (deployed != null)
                {
                    return true;
                }

                if (!head.Empty)
                {
                    if (notifyOwner && Owner != null && Owner.IsActive)
                    {
                        TargetShowNotice(Owner, "Remove your headgear first.");
                    }

                    return false;
                }

                if (suit.HelmetAsset == null || string.IsNullOrEmpty(suit.HelmetAsset.Id))
                {
                    return false;
                }

                Item spawned = SubSystems.Get<ItemSubSystem>().SpawnItemInContainer(suit.HelmetAsset.Id, head);
                if (spawned == null)
                {
                    return false;
                }

                suit.ServerApplyState(spawned);
            }
            else
            {
                if (deployed == null)
                {
                    return true;
                }

                suit.ServerCaptureState(deployed);
                deployed.Delete();
            }

            if (playAudio && SubSystems.TryGet(out AudioSubSystem audio))
            {
                audio.PlayAudioSource(
                    AudioType.Sfx, AudioTrackIds.MagbootClunk, Transform.position, NetworkObject, false,
                    HelmetVolume, on ? HelmetPitchOn : HelmetPitchOff, 1f, HelmetRange);
            }

            ServerRefresh();
            return true;
        }

        [TargetRpc]
        private void TargetShowNotice(NetworkConnection owner, string message)
        {
            OwnerNotice?.Invoke(message);
        }

        /// <summary>Whether wind should leave this body alone. A lost foot takes its boot without a content change.</summary>
        [Server]
        public bool ServerAnchored()
        {
            ServerRefresh();
            return MagbootsAnchored;
        }

        /// <summary>The tank being breathed from, or null while internals are off.</summary>
        [Server]
        public GasTankItemExtension ServerBreathingTank()
        {
            // A severed hand removes its container without a content change, so check every breath.
            ServerRefresh();
            return _internalsOn.Value ? FindTank() : null;
        }

        private void HandleInventorySetUp()
        {
            if (!IsServerInitialized)
            {
                return;
            }

            if (FindWornIntegratedHelmet() is { StartsDeployedOnLoadout: true })
            {
                ServerSetHelmet(true, notifyOwner: false, playAudio: false);
            }
        }

        private void HandleContainerContentChanged(AttachedContainer container, Item oldItem, Item newItem, ContainerChangeType type)
        {
            if (type == ContainerChangeType.Remove
                && container != null
                && container.Type == ContainerType.ExoSuit
                && oldItem != null
                && oldItem.TryGetComponent(out IntegratedHelmetItemExtension removedSuit)
                && _inventory.TryGetTypeContainer(ContainerType.Head, 0, out AttachedContainer head)
                && FindDeployedHelmet(head) is { } deployed)
            {
                removedSuit.ServerCaptureState(deployed);
                deployed.Delete();
            }

            ServerRefresh();
        }

        [Server]
        private void ServerRefresh()
        {
            IntegratedHelmetItemExtension suit = FindWornIntegratedHelmet();
            AttachedContainer head = null;
            bool hasHead = _inventory != null && _inventory.TryGetTypeContainer(ContainerType.Head, 0, out head);
            Item deployed = hasHead ? FindDeployedHelmet(head) : null;
            if (suit == null && deployed != null)
            {
                deployed.Delete();
                deployed = null;
            }

            _helmetAvailable.Value = suit != null && hasHead;
            _helmetOn.Value = _helmetAvailable.Value && deployed != null;
            _internalsAvailable.Value = FindTank() != null && HasBreathingGear();
            _internalsOn.Value = _internalsOn.Value && _internalsAvailable.Value;
            _magbootsAvailable.Value = Wears<MagbootItemExtension>(ContainerType.ShoeLeft) && _inventory.TryGetTypeContainer(ContainerType.ShoeRight, 0, out _);
            _magbootsOn.Value = _magbootsOn.Value && _magbootsAvailable.Value;
        }

        private static Item FindDeployedHelmet(AttachedContainer head)
        {
            if (head == null)
            {
                return null;
            }

            foreach (Item item in head.Items)
            {
                if (SuitBoundItem.IsBound(item))
                {
                    return item;
                }
            }

            return null;
        }

        private IntegratedHelmetItemExtension FindWornIntegratedHelmet()
        {
            if (_inventory == null || !_inventory.TryGetTypeContainer(ContainerType.ExoSuit, 0, out AttachedContainer container))
            {
                return null;
            }

            foreach (Item item in container.Items)
            {
                if (item.TryGetComponent(out IntegratedHelmetItemExtension integrated))
                {
                    return integrated;
                }
            }

            return null;
        }

        private GasTankItemExtension FindTank()
        {
            foreach (ContainerType slot in TankSlots)
            {
                for (int i = 0; _inventory.TryGetTypeContainer(slot, i, out AttachedContainer container); i++)
                {
                    foreach (Item item in container.Items)
                    {
                        if (item.TryGetComponent(out GasTankItemExtension tank))
                        {
                            return tank;
                        }
                    }
                }
            }

            return null;
        }

        /// <summary>A sealed helmet counts as a mask even when breached (armor.md §3).</summary>
        private bool HasBreathingGear()
        {
            return Wears<BreathMaskItemExtension>(ContainerType.Mask) || Wears<SealedGearItemExtension>(ContainerType.Head);
        }

        private bool Wears<T>(ContainerType slot)
        {
            if (!_inventory.TryGetTypeContainer(slot, 0, out AttachedContainer container))
            {
                return false;
            }

            foreach (Item item in container.Items)
            {
                if (item.TryGetComponent(out T _))
                {
                    return true;
                }
            }

            return false;
        }
    }
}
