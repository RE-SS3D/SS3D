using System.Collections.Generic;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using SS3D.Core;
using SS3D.Data.Generated;
using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Audio;
using SS3D.Systems.Combat;
using SS3D.Systems.Electricity;
using SS3D.Systems.Examine;
using SS3D.Systems.IdAccess;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Tile;
using UnityEngine;
using AudioType = SS3D.Systems.Audio.AudioType;

namespace SS3D.Systems.Supermatter
{
    /// <summary>
    /// An emitter (electricity.md §2, /tg/ <c>singularity/emitter.dm</c>). Bolted with a wrench (<c>FloorBolts</c>, no
    /// weld) and switched on, it fires a hitscan beam the way it faces on <see cref="EmitterCadence"/>'s clock while its
    /// area's APC powers it on Equipment. The beam passes glass (<see cref="EmitterBeam"/>), burns whoever stands in it
    /// for 30 and feeds whatever absorbs it, the crystal above all. An Engineering ID locks the switch, on or off
    /// (plan decision 28); a running emitter can't be unbolted (<c>FloorBolts</c> reads the toggle). It starts off and
    /// unlocked.
    /// </summary>
    [RequireComponent(typeof(PlacedTileObject), typeof(GenericToggleInteractionTarget))]
    public sealed class EmitterController : InteractionTargetNetworkBehaviour, IToggleGate, IToggleLock, IExamineContentProvider
    {
        /// <summary>How far a beam reaches (m).</summary>
        public const float BeamRange = 30f;

        /// <summary>Where the beam leaves the emitter, ahead of and above its tile centre (m).</summary>
        private static readonly Vector3 MuzzleOffset = new(0f, 0.6f, 0.55f);

        private readonly SyncVar<bool> _locked = new();
        private readonly SyncVar<bool> _powered = new();

        private readonly EmitterCadence _cadence = new();
        private System.Random _random;
        private GenericToggleInteractionTarget _toggle;
        private IPowerConsumer _power;
        private bool _subscribed;
        private IInteraction[] _interactions;

        public bool IsOn => Toggle != null && Toggle.GetState();

        public bool IsLocked => _locked.Value;

        /// <summary>On, bolted and powered: it would fire when its shot is due.</summary>
        public bool IsPowered => _powered.Value;

        public bool ToggleLocked => _locked.Value;

        /// <summary>It only switches on bolted down, as /tg/'s needs welding.</summary>
        public bool MayTurnOn => !FloorAnchor.IsLoose(this);

        public EmitterCadence Cadence => _cadence;

        /// <summary>Server: beams fired since spawn.</summary>
        public int ShotsFired { get; private set; }

        private GenericToggleInteractionTarget Toggle => _toggle != null ? _toggle : _toggle = GetComponent<GenericToggleInteractionTarget>();

        public override void OnStartServer()
        {
            base.OnStartServer();
            _random = new System.Random(GetInstanceID());
            _power = GetComponent<IPowerConsumer>();
            if (Toggle != null)
                Toggle.OnToggle += HandleToggled;

            if (SubSystems.TryGet(out ElectricitySubSystem electricity))
            {
                electricity.OnTick += HandleElectricityTick;
                _subscribed = true;
            }
        }

        public override void OnStopServer()
        {
            if (Toggle != null)
                Toggle.OnToggle -= HandleToggled;

            if (_subscribed && SubSystems.TryGet(out ElectricitySubSystem electricity))
                electricity.OnTick -= HandleElectricityTick;

            _subscribed = false;
            base.OnStopServer();
        }

        public override IInteraction[] CreateTargetInteractions(InteractionEvent interactionEvent) =>
            _interactions ??= new IInteraction[] { new LockInteraction(this, true), new LockInteraction(this, false) };

        /// <summary>Server: locks or unlocks the switch for someone carrying Engineering access. False when refused.</summary>
        [Server]
        public bool ServerTrySetLocked(HumanInventory inventory, bool locked)
        {
            if (_locked.Value == locked || !HasAccess(inventory))
                return false;

            _locked.Value = locked;
            return true;
        }

        /// <summary>
        /// Server: one electricity tick of an emitter (/tg/ <c>process_early</c>). Public for EditMode, which has no
        /// subsystem to drive it.
        /// </summary>
        public void ServerTick(float seconds, bool powered)
        {
            bool on = IsOn;
            bool canFire = on && powered && !FloorAnchor.IsLoose(this);
            if (CanWrite() && _powered.Value != canFire)
                _powered.Value = canFire;

            if (on && _cadence.Advance(seconds, canFire, _random ??= new System.Random(GetInstanceID())))
                ServerFire();
        }

        /// <summary>Server: fires one beam now.</summary>
        public EmitterBeamHit ServerFire()
        {
            Vector3 direction = transform.forward;
            Vector3 origin = transform.TransformPoint(MuzzleOffset);
            EmitterBeamHit hit = EmitterBeam.Resolve(origin, direction, BeamRange, transform);
            ShotsFired++;
            switch (hit.Kind)
            {
                case EmitterBeamHitKind.Absorbed:
                    hit.Absorber.ServerAbsorbHitscan(RangedWeaponProfile.EmitterBeam.BurnDamage, false);
                    break;
                case EmitterBeamHitKind.Living:
                    RangedHitEffects.ServerApplyLivingHit(RangedWeaponProfile.EmitterBeam, hit.Health, hit.Zone);
                    break;
            }

            if (NetworkObject != null && NetworkObject.IsSpawned)
            {
                // /tg/'s emitter.ogg isn't imported yet (plan art-sound); the laser rifle's report stands in.
                if (SubSystems.TryGet(out AudioSubSystem audio))
                    audio.PlayAudioSource(AudioType.Sfx, CombatAudioTrackIds.LaserFire[0], origin, null, false, 0.5f, 1f, 4f, 20f);

                RpcBeam(origin, hit.Point, hit.Kind != EmitterBeamHitKind.None, hit.Normal);
            }

            return hit;
        }

        public void AppendSections(IExaminable examinable, List<ExamineSection> sections)
        {
            if (!IsOn)
                sections.Add(new ExamineSection(ExamineText.Get(ExamineSupermatterKeys.EmitterOff, ExamineSupermatterKeys.EmitterOffFallback)));
            else if (_powered.Value)
                sections.Add(new ExamineSection(ExamineText.Get(ExamineSupermatterKeys.EmitterOn, ExamineSupermatterKeys.EmitterOnFallback)));
            else
                sections.Add(new ExamineSection(ExamineText.Get(ExamineSupermatterKeys.EmitterUnpowered, ExamineSupermatterKeys.EmitterUnpoweredFallback)));

            if (_locked.Value)
                sections.Add(new ExamineSection(ExamineText.Get(ExamineSupermatterKeys.EmitterLocked, ExamineSupermatterKeys.EmitterLockedFallback)));
        }

        private void HandleToggled(bool on)
        {
            // /tg/ set_on: switching on restarts the long first wait and the burst count.
            if (on)
                _cadence.Reset();
        }

        private void HandleElectricityTick()
        {
            if (!IsServerInitialized || !SubSystems.TryGet(out ElectricitySubSystem electricity))
                return;

            ServerTick(electricity.TickSeconds, PowerGate.IsPowered(_power, NullConsumerPolicy.Deny));
        }

        [ObserversRpc]
        private void RpcBeam(Vector3 origin, Vector3 end, bool hasImpact, Vector3 normal)
        {
            EnergyWeaponVfx.Play(RangedVisualStyle.Emitter, null, origin, end, hasImpact, normal);
        }

        private bool HasAccess(HumanInventory inventory) =>
            inventory != null && SubSystems.TryGet(out IdAccessSubSystem idAccess)
            && idAccess.CheckAccess(inventory, new AccessMask(AccessLevel.Engineering), GetComponent<IAuthLogDevice>()).Passed;

        // Never write SyncVars on a pure client, but allow EditMode / unspawned.
        private bool CanWrite() => NetworkObject == null || !NetworkObject.IsSpawned || IsServerInitialized;

        /// <summary>/tg/ <c>togglelock</c>: swipe an ID with engine access.</summary>
        private sealed class LockInteraction : IUseInteraction
        {
            private readonly EmitterController _emitter;
            private readonly bool _lock;

            public LockInteraction(EmitterController emitter, bool locks)
            {
                _emitter = emitter;
                _lock = locks;
            }

            public int Priority => 15;

            public string GetName(InteractionEvent e) => _lock ? "Lock controls" : "Unlock controls";

            public string GetGenericName() => _lock ? "EmitterLock" : "EmitterUnlock";

            public Sprite GetIcon(InteractionEvent e) => InteractionIconLookup.Get(_lock ? InteractionIcons.Lock : InteractionIcons.Unlock);

            public bool CanInteract(InteractionEvent e) =>
                _emitter != null && _emitter.IsLocked != _lock
                && e.Source.GetComponentInParent<HumanInventory>() != null
                && InteractionExtensions.RangeCheck(e);

            public bool Start(InteractionEvent e, InteractionReference reference)
            {
                if (CanInteract(e))
                    _emitter.ServerTrySetLocked(e.Source.GetComponentInParent<HumanInventory>(), _lock);

                return false;
            }
        }
    }
}
