#pragma warning disable SS3D0015 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
#pragma warning disable SS3D0012 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt L2)
using System.Collections.Generic;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Systems.Entities;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using UnityEngine;

namespace SS3D.Systems.Health
{
    /// <summary>
    /// A body's radiation (health.md §2): what irradiates it, how it wears off, and what it does each health tick
    /// (<see cref="RadiationSimulation"/>). It runs as an <see cref="IHealthEffectModifier"/> of the body's
    /// <see cref="HumanHealthController"/>, so it ticks on the health clock and adds its toxin there; a blister is an
    /// ordinary burn hit. Worn <see cref="RadiationProtection"/> covering all seven zones keeps radiation out.
    /// Clients learn only whether the body is irradiated, for the HUD alert.
    /// </summary>
    // No RequireComponent on the health controller: OfflineHumanoid strips a preview body's NetworkBehaviours in
    // component order, and the requirement would refuse to let the controller go first.
    public sealed class BodyRadiation : NetworkActor, IHealthEffectModifier
    {
        private static readonly HashSet<BodyRadiation> Irradiated = new();

        private readonly SyncVar<bool> _irradiated = new();
        private readonly System.Random _random = new();

        private HumanHealthController _health;
        private HumanInventory _inventory;
        private Entity _entity;
        private RadiationState _state;
        private bool _blisterPending;

        /// <summary>Whether the body the local player controls is irradiated (Main HUD radiation alert).</summary>
        public static bool LocalPlayerIrradiated
        {
            get
            {
                foreach (BodyRadiation body in Irradiated)
                {
                    if (body != null && body.IsLocalOwnerMind())
                        return true;
                }

                return false;
            }
        }

        public bool IsIrradiated => _irradiated.Value;

        /// <summary>Server: the load, 0–1.</summary>
        public float Load => _state.Load;

        protected override void OnAwake()
        {
            base.OnAwake();
            _health = GetComponent<HumanHealthController>();
            _inventory = GetComponent<HumanInventory>();
            _entity = GetComponent<Entity>();
            _irradiated.OnChange += OnIrradiatedChanged;
        }

        public override void OnStartServer()
        {
            base.OnStartServer();
            _health.RegisterModifier(this);
            SceneRegistry<BodyRadiation>.Register(this);
        }

        public override void OnStopServer()
        {
            _health.UnregisterModifier(this);
            SceneRegistry<BodyRadiation>.Unregister(this);
            base.OnStopServer();
        }

        protected override void OnDestroyed()
        {
            Irradiated.Remove(this);
            base.OnDestroyed();
        }

        /// <summary>
        /// Server: a dose reaches the body (<see cref="RadiationSimulation.PulseDose"/> for a pulse,
        /// <see cref="RadiationSimulation.FullDose"/> for a delamination). Returns false when nothing took.
        /// </summary>
        [Server]
        public bool ServerIrradiate(float dose)
        {
            if (EntityInvincibility.IsInvincible(_health) || _health.Snapshot.State == HealthState.Dead || IsProtected())
                return false;

            RadiationSimulation.Irradiate(ref _state, dose, _random);
            Publish();
            return true;
        }

        /// <summary>Server: antitoxin also flushes radiation (health.md §2).</summary>
        [Server]
        public void ServerApplyAntitoxin()
        {
            RadiationSimulation.ApplyAntitoxin(ref _state);
            Publish();
        }

        /// <summary>Server: a full heal clears it, as /tg/'s <c>remove_on_fullheal</c>.</summary>
        [Server]
        public void ServerClear()
        {
            _state = default;
            Publish();
        }

        /// <summary>Worn pieces cover every zone between them (/tg/ <c>wearing_rad_protected_clothing</c>).</summary>
        public bool IsProtected() => RadiationSimulation.IsFullyProtected(WornCoverage());

        public void ApplyTick(ref SystemicPools pools, OrganState[] organs)
        {
            if (!_state.IsIrradiated)
                return;

            if (EntityInvincibility.IsInvincible(_health))
            {
                ServerClear();
                return;
            }

            float clearance = HealthSimulation.LiverClearance(organs, pools.BloodVolumeRatio);
            pools.ToxinConcentration += RadiationSimulation.ToxinIntake(_state, clearance) * HealthConstants.TickIntervalSeconds;
            _blisterPending |= RadiationSimulation.Tick(ref _state, HealthConstants.TickIntervalSeconds, _random);
            if (!_state.IsIrradiated)
                Publish();
        }

        private void LateUpdate()
        {
            // The blister lands after the tick, outside the health controller's modifier loop.
            if (!_blisterPending || !IsServerInitialized)
                return;

            _blisterPending = false;
            BodyZone zone = RandomIntactZone();
            _health.ApplyDamage(zone, 0f, RadiationSimulation.BlisterBurn);
        }

        private BodyZone RandomIntactZone()
        {
            HealthSnapshot snapshot = _health.Snapshot;
            int start = _random.Next(HealthConstants.ZoneCount);
            for (int i = 0; i < HealthConstants.ZoneCount; i++)
            {
                var zone = (BodyZone)((start + i) % HealthConstants.ZoneCount);
                if (!snapshot.IsZoneSevered(zone))
                    return zone;
            }

            return BodyZone.Chest;
        }

        private BodyZoneMask WornCoverage()
        {
            BodyZoneMask covered = BodyZoneMask.None;
            if (_inventory == null)
                return covered;

            for (int bit = 0; bit < 32; bit++)
            {
                var slot = (ContainerType)(1 << bit);
                if (!System.Enum.IsDefined(typeof(ContainerType), slot) || !slot.IsWornSlot())
                    continue;

                for (int i = 0; _inventory.TryGetTypeContainer(slot, i, out AttachedContainer container); i++)
                {
                    foreach (Item item in container.Items)
                    {
                        if (item != null && item.TryGetComponent(out RadiationProtection protection))
                            covered |= protection.Covers;
                    }
                }
            }

            return covered;
        }

        private void Publish()
        {
            if (_irradiated.Value != _state.IsIrradiated)
                _irradiated.Value = _state.IsIrradiated;
        }

        private void OnIrradiatedChanged(bool previous, bool next, bool asServer)
        {
            if (next)
                Irradiated.Add(this);
            else
                Irradiated.Remove(this);
        }

        private bool IsLocalOwnerMind() =>
            _entity != null && _entity.Mind != null && _entity.Mind != Mind.Empty && _entity.Mind.IsOwner;
    }
}
