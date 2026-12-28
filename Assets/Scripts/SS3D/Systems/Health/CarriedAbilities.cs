using System;
using System.Collections.Generic;
using Coimbra.Services.Events;
using Coimbra.Services.PlayerLoopEvents;
using FishNet.Object;
using SS3D.Attributes;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Systems.Abilities;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Inventory.Restraints;
using UnityEngine.InputSystem;

namespace SS3D.Systems.Health
{
    /// <summary>
    /// The switches of items the body carries, on the ability bar (<c>main-hud.md</c> §8a): a T-ray scanner held,
    /// pocketed, on the belt or worn puts its slot there (<c>fov.md</c> §6b). Client side, for the body the local player
    /// controls, it follows what the body carries and draws each <see cref="ICarriedAbilityProvider"/>'s slot, locked
    /// while the arms can't work it. A press is this body's owner-only ServerRpc, which checks the item is really carried
    /// here before it switches.
    /// </summary>
    public sealed class CarriedAbilities : NetworkActor
    {
        private readonly List<Slot> _slots = new();
        private readonly List<(ICarriedAbilityProvider Provider, Item Item)> _found = new();

        private HumanInventory _inventory;
        private HumanHealthController _health;
        private AbilitySubSystem _abilities;
        private bool _dirty = true;
        private bool _wasOwner;

        /// <summary>Whether this body can work a carried item's switch: /tg/ item actions need usable hands (<c>item_action.dm</c> check_flags).</summary>
        public bool CanSwitch => _health != null && _health.Snapshot.CanUseArms && !BodyRestraint.Holds(this);

        protected override void OnAwake()
        {
            base.OnAwake();
            _inventory = GetComponent<HumanInventory>();
            _health = GetComponent<HumanHealthController>();
            AddHandle(UpdateEvent.AddListener(HandleUpdate));
        }

        public override void OnStartClient()
        {
            base.OnStartClient();
            if (_inventory == null)
                return;

            _inventory.OnContainerContentChanged += HandleContentChanged;
            _inventory.OnInventoryContainerAdded += HandleContainerChanged;
            _inventory.OnInventoryContainerRemoved += HandleContainerChanged;
            _dirty = true;
        }

        public override void OnStopClient()
        {
            UnsubscribeInventory();
            RemoveAll();
            base.OnStopClient();
        }

        protected override void OnDestroyed()
        {
            UnsubscribeInventory();
            RemoveAll();
            base.OnDestroyed();
        }

        /// <summary>
        /// Client: the slot for <paramref name="item"/> was pressed. The server checks it again (<see cref="CmdToggle"/>).
        /// </summary>
        public void ClientToggle(Item item)
        {
            if (item != null && item.NetworkObject != null)
                CmdToggle(item.NetworkObject);
        }

        [ServerRpc]
        [AuthorityCheck(AuthorityKind.OwnerOfArgument, "owner-only RPC on the body; the item must sit in one of this body's containers, and the arms must work")]
        private void CmdToggle(NetworkObject target)
        {
            if (target == null || !CanSwitch)
                return;

            Item item = target.GetComponent<Item>();
            if (item == null || !target.TryGetComponent(out ICarriedAbilityProvider provider))
                return;

            if (!TryFindCarried(item, out ContainerType type) || !provider.OffersAbilityIn(type))
                return;

            provider.ServerToggleAbility();
        }

        /// <summary>Whether <paramref name="item"/> sits directly in one of this body's containers, and in which kind.</summary>
        private bool TryFindCarried(Item item, out ContainerType type)
        {
            type = ContainerType.None;
            if (_inventory == null)
                return false;

            foreach (AttachedContainer container in _inventory.Containers)
            {
                if (container == null)
                    continue;

                foreach (Item stored in container.Items)
                {
                    if (stored == item)
                    {
                        type = container.Type;
                        return true;
                    }
                }
            }

            return false;
        }

        private void HandleUpdate(ref EventContext context, in UpdateEvent updateEvent)
        {
            // Only the body the local player controls: a corpse loses its owner when the ghost takes the mind.
            bool owner = IsClientInitialized && IsOwner && _inventory != null;
            if (!owner)
            {
                _wasOwner = false;
                RemoveAll();
                return;
            }

            if (!_wasOwner)
            {
                _wasOwner = true;
                _dirty = true;
            }

            if (_abilities == null && !SubSystems.TryGet(out _abilities))
                return;

            if (_dirty)
            {
                _dirty = false;
                Rebuild();
            }

            bool locked = !CanSwitch;
            for (int i = 0; i < _slots.Count; i++)
                _slots[i].Show(_abilities, locked);
        }

        /// <summary>Finds the providers carried now and keeps one slot each, in the order they were first carried.</summary>
        private void Rebuild()
        {
            _found.Clear();
            foreach (AttachedContainer container in _inventory.Containers)
            {
                if (container == null)
                    continue;

                foreach (Item item in container.Items)
                {
                    if (item != null && item.TryGetComponent(out ICarriedAbilityProvider provider) && provider.OffersAbilityIn(container.Type))
                        _found.Add((provider, item));
                }
            }

            for (int i = _slots.Count - 1; i >= 0; i--)
            {
                if (!Contains(_found, _slots[i].Provider))
                {
                    _slots[i].Remove(_abilities);
                    _slots.RemoveAt(i);
                }
            }

            for (int i = 0; i < _found.Count; i++)
            {
                (ICarriedAbilityProvider provider, Item item) = _found[i];
                if (FindSlot(provider) < 0)
                    _slots.Add(new Slot(provider, () => ClientToggle(item)));
            }
        }

        private static bool Contains(List<(ICarriedAbilityProvider Provider, Item Item)> found, ICarriedAbilityProvider provider)
        {
            for (int i = 0; i < found.Count; i++)
            {
                if (ReferenceEquals(found[i].Provider, provider))
                    return true;
            }

            return false;
        }

        private int FindSlot(ICarriedAbilityProvider provider)
        {
            for (int i = 0; i < _slots.Count; i++)
            {
                if (ReferenceEquals(_slots[i].Provider, provider))
                    return i;
            }

            return -1;
        }

        private void HandleContentChanged(AttachedContainer container, Item oldItem, Item newItem, ContainerChangeType type) => _dirty = true;

        private void HandleContainerChanged(AttachedContainer container) => _dirty = true;

        private void UnsubscribeInventory()
        {
            if (_inventory == null)
                return;

            _inventory.OnContainerContentChanged -= HandleContentChanged;
            _inventory.OnInventoryContainerAdded -= HandleContainerChanged;
            _inventory.OnInventoryContainerRemoved -= HandleContainerChanged;
        }

        private void RemoveAll()
        {
            if (_abilities != null)
            {
                for (int i = 0; i < _slots.Count; i++)
                    _slots[i].Remove(_abilities);
            }

            _slots.Clear();
            _dirty = true;
        }

        /// <summary>One carried item's switch as an ability: green on the bar while on.</summary>
        private sealed class Slot : IAbilitySwitch
        {
            private readonly Action _toggle;
            private bool _registered;

            public Slot(ICarriedAbilityProvider provider, Action toggle)
            {
                Provider = provider;
                _toggle = toggle;
            }

            public ICarriedAbilityProvider Provider { get; }

            public AbilityDefinition Definition => Provider.AbilityDefinition;

            public InputAction Hotkey => null;

            public bool IsActive { get; private set; }

            public bool IsLocked { get; private set; }

            public event Action StateChanged;

            public void Activate()
            {
                if (!IsLocked)
                    _toggle();
            }

            /// <summary>Puts the slot on the bar, drawn as the switch stands.</summary>
            public void Show(AbilitySubSystem abilities, bool locked)
            {
                bool on = Provider.IsAbilityOn;
                bool changed = IsActive != on || IsLocked != locked;
                IsActive = on;
                IsLocked = locked;

                if (Definition == null)
                {
                    Remove(abilities);
                }
                else if (!_registered)
                {
                    _registered = true;
                    abilities.Register(this);
                }
                else if (changed)
                {
                    StateChanged?.Invoke();
                }
            }

            public void Remove(AbilitySubSystem abilities)
            {
                if (!_registered)
                    return;

                _registered = false;
                abilities.Unregister(this);
            }
        }
    }
}
