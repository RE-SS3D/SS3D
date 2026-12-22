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
using SS3D.Systems.Inventory.Items.Generic;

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
        private const float LampVolume = 0.4f;
        private const float LampRange = 6f;
        private const float ValveVolume = 1f;
        private const float ValveMinRange = 3f;
        private const float ValveRange = 8f;

        /// <summary>
        /// Gas the jetpack burns, moles: one switching it on and one per tile it flies the body, as /tg/'s
        /// (<c>allow_thrust(0.01)</c> in <c>turn_on</c> and each thrusted move).
        /// </summary>
        public const float JetpackMolesPerTile = 0.01f;

        /// <summary>A tile, metres: the thrusted distance each <see cref="JetpackMolesPerTile"/> pays for.</summary>
        private const float JetpackTile = 1f;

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

        private readonly SyncVar<bool> _jetpackAvailable = new();

        private readonly SyncVar<bool> _jetpackOn = new();

        private readonly SyncVar<bool> _helmetLightAvailable = new();

        private readonly SyncVar<bool> _helmetLightOn = new();

        private HumanInventory _inventory;
        private Ragdoll _ragdoll;
        private HumanoidBodyStateMachine _bodyState;
        private HumanHealthController _health;

        /// <summary>Server: metres flown on the jetpack since it last paid for a tile.</summary>
        private float _jetpackFlown;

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

        public bool JetpackAvailable => _jetpackAvailable.Value;

        /// <summary>
        /// The worn suit's jetpack is switched on. Over open space it steers the wearer (<c>HumanoidLivingController.JetpackThrusts</c>);
        /// on the deck it does nothing. It burns the gas of the tank in suit storage, so it only stays on with one there.
        /// </summary>
        public bool JetpackOn => _jetpackOn.Value && _jetpackAvailable.Value;

        public bool HelmetLightAvailable => _helmetLightAvailable.Value;

        /// <summary>The lamp of the helmet on the head is switched on (<see cref="HelmetLightVisuals"/> shines it).</summary>
        public bool HelmetLightOn => _helmetLightOn.Value && _helmetLightAvailable.Value;

        /// <summary>
        /// Whether the boots catch a deck under them, floating or not: what decides if the body floats
        /// (<c>HumanoidSpaceSupport.GetSupportFor</c>). <see cref="MagbootsAnchored"/> would never let a floating body down.
        /// </summary>
        public bool MagbootsGrip => Grips(_magbootsOn.Value, _ragdoll.IsKnockedDown);

        /// <summary>Whether the boots hold right now. Built from synced state, so it reads the same on every peer.</summary>
        public bool MagbootsAnchored => MagbootsGrip && !_bodyState.Snapshot.IsFloating;

        /// <summary>The rule behind <see cref="MagbootsGrip"/>: switched on, on a body that isn't knocked off its feet.</summary>
        public static bool Grips(bool switchedOn, bool knockedDown) => switchedOn && !knockedDown;

        /// <summary>World speed and clip playback scale from worn gear: boots that hold, and a heavy suit.</summary>
        public float MovementSpeedFactor => (MagbootsAnchored ? HealthConstants.MagbootSpeedFactor : 1f) * SuitSpeedFactor;

        /// <summary>A sealed suit is worn: it covers the feet, so they step as shod ones (footstep audio). Reads the worn items.</summary>
        public bool WearsSealedSuit => _inventory != null && Wears<SealedGearItemExtension>(ContainerType.ExoSuit);

        /// <summary>The worn suit's own speed scale (<see cref="SlowdownItemExtension"/>). Reads the worn items.</summary>
        private float SuitSpeedFactor
        {
            get
            {
                if (_inventory == null || !_inventory.TryGetTypeContainer(ContainerType.ExoSuit, 0, out AttachedContainer container))
                {
                    return 1f;
                }

                foreach (Item item in container.Items)
                {
                    if (item != null && item.TryGetComponent(out SlowdownItemExtension slowdown))
                    {
                        return slowdown.SpeedFactor;
                    }
                }

                return 1f;
            }
        }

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
        public bool ServerSetHelmet(bool on, bool notifyOwner = false)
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

            // Silent: the helmet sweeps on and off the head (ClothSweep) rather than being put on (owner, 2026-12-20).
            ServerRefresh();
            return true;
        }

        public void ClientToggleJetpack() => CmdToggleJetpack();

        [ServerRpc]
        private void CmdToggleJetpack()
        {
            if (CanSwitch)
            {
                ServerSetJetpack(!_jetpackOn.Value, notifyOwner: true);
            }
        }

        /// <summary>
        /// Server: switches the worn suit's jetpack. As /tg/'s suit jetpack, it only turns on while a suit with one is worn
        /// and a tank sits in suit storage, and switching it on burns <see cref="JetpackMolesPerTile"/> of that tank's gas:
        /// one too empty for that refuses. Returns whether the jetpack is on afterwards.
        /// </summary>
        public bool ServerSetJetpack(bool on, bool notifyOwner = false)
        {
            if (!IsServerInitialized)
            {
                return false;
            }

            ServerRefresh();
            bool next = on && _jetpackAvailable.Value;
            if (next == _jetpackOn.Value)
            {
                return next;
            }

            if (next)
            {
                GasTankItemExtension fuel = FindJetpackFuel();
                string refusal = fuel == null ? "You need a tank in your suit storage!" : !ServerBurnJetpackGas(fuel) ? "You fail to turn the jetpack on." : null;
                if (refusal != null)
                {
                    if (notifyOwner && Owner != null && Owner.IsActive)
                    {
                        TargetShowNotice(Owner, refusal);
                    }

                    return false;
                }
            }

            // Silent, as /tg/'s jetpack switches (owner, 2026-12-20: parity); its pilot flames show it is on.
            _jetpackOn.Value = next;
            _jetpackFlown = 0f;
            return next;
        }

        /// <summary>
        /// Server: the jetpack flew the body <paramref name="metres"/> under thrust. Each tile of it burns
        /// <see cref="JetpackMolesPerTile"/> from the suit storage tank into the air there; a tank that can no longer pay, or
        /// is gone, switches the jetpack off (/tg/'s <c>allow_thrust</c>).
        /// </summary>
        public void ServerJetpackFlew(float metres)
        {
            if (!IsServerInitialized || !_jetpackOn.Value || metres <= 0f)
            {
                return;
            }

            _jetpackFlown += metres;
            while (_jetpackFlown >= JetpackTile)
            {
                _jetpackFlown -= JetpackTile;
                GasTankItemExtension fuel = FindJetpackFuel();
                if (fuel == null || !ServerBurnJetpackGas(fuel))
                {
                    ServerSetJetpack(false);
                    return;
                }
            }
        }

        public void ClientToggleHelmetLight() => CmdToggleHelmetLight();

        [ServerRpc]
        private void CmdToggleHelmetLight()
        {
            if (CanSwitch)
            {
                ServerSetHelmetLight(!_helmetLightOn.Value);
            }
        }

        /// <summary>Server: switches the lamp of the helmet on the head. It only turns on while such a helmet is worn.</summary>
        public void ServerSetHelmetLight(bool on)
        {
            if (!IsServerInitialized)
            {
                return;
            }

            ServerRefresh();
            bool next = on && _helmetLightAvailable.Value;
            if (next == _helmetLightOn.Value)
            {
                return;
            }

            _helmetLightOn.Value = next;
            if (SubSystems.TryGet(out AudioSubSystem audio))
            {
                audio.PlayAudioSource(
                    AudioType.Sfx, next ? HandheldLightAudioTrackIds.On : HandheldLightAudioTrackIds.Off, Transform.position,
                    NetworkObject, false, LampVolume, 1f, ValveMinRange, LampRange);
            }
        }

        [TargetRpc]
        private void TargetShowNotice(NetworkConnection owner, string message)
        {
            OwnerNotice?.Invoke(message);
        }

        /// <summary>Whether wind should leave this body alone. A lost foot takes its boot without a content change.</summary>
        public bool ServerAnchored()
        {
            if (this.RefuseOnClient()) return false;
            ServerRefresh();
            return MagbootsAnchored;
        }

        /// <summary>The tank being breathed from, or null while internals are off.</summary>
        public GasTankItemExtension ServerBreathingTank()
        {
            if (this.RefuseOnClient()) return null;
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
                ServerSetHelmet(true, notifyOwner: false);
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

        private void ServerRefresh()
        {
            if (this.RefuseOnClient()) return;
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
            _jetpackAvailable.Value = _inventory != null && Wears<JetpackItemExtension>(ContainerType.ExoSuit);
            _jetpackOn.Value = _jetpackOn.Value && _jetpackAvailable.Value && FindJetpackFuel() != null;
            _helmetLightAvailable.Value = _inventory != null && Wears<HelmetLightItemExtension>(ContainerType.Head);
            _helmetLightOn.Value = _helmetLightOn.Value && _helmetLightAvailable.Value;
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
                        if (item != null && item.TryGetComponent(out GasTankItemExtension tank))
                        {
                            return tank;
                        }
                    }
                }
            }

            return null;
        }

        /// <summary>The tank the jetpack burns: the one in suit storage, as /tg/'s suit jetpack (it ignores pockets and hands).</summary>
        private GasTankItemExtension FindJetpackFuel()
        {
            if (_inventory == null || !_inventory.TryGetTypeContainer(ContainerType.SuitStorage, 0, out AttachedContainer storage))
            {
                return null;
            }

            foreach (Item item in storage.Items)
            {
                if (item != null && item.TryGetComponent(out GasTankItemExtension tank))
                {
                    return tank;
                }
            }

            return null;
        }

        /// <summary>Burns one tile's gas into the air around the body; false when the tank holds less than that.</summary>
        private static bool ServerBurnJetpackGas(GasTankItemExtension tank)
        {
            if (tank.IsEmpty || tank.Contents.TotalMoles < JetpackMolesPerTile)
            {
                return false;
            }

            return tank.ServerVent(JetpackMolesPerTile) > 0f;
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
                if (item != null && item.TryGetComponent(out T _))
                {
                    return true;
                }
            }

            return false;
        }
    }
}
