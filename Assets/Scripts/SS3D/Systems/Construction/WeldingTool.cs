using System.Collections.Generic;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using SS3D.Core;
using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.ActionMessages;
using SS3D.Systems.Atmospherics;
using SS3D.Systems.Audio;
using SS3D.Systems.Combat;
using SS3D.Systems.Entities;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Liquids;
using SS3D.Systems.Smoking;
using SS3D.Systems.StructuralDamage;
using SS3D.Systems.Substances;
using UnityEngine;
using AudioType = SS3D.Systems.Audio.AudioType;

namespace SS3D.Systems.Construction
{
    /// <summary>
    /// A welder's flame: Use (E) with it in hand, or Turn on / Turn off in its radial menu, lights it and puts it out.
    /// Only a lit welder welds or cuts, only a lit one burns what it hits, and its open flame lights plasma and spilled
    /// fuel where it is (construction.md §2, /tg/ <c>weldingtool.dm</c>). The server holds the state; each client shows it
    /// through <see cref="WeldingToolVisuals"/>.
    /// The flame burns its fuel, at a job or not, and goes out with the last of it; a click on a welding fuel tank with the
    /// flame out fills it again.
    /// </summary>
    public sealed class WeldingTool : InteractionTargetNetworkBehaviour, IToggleable, ISwitchedTool, IMeleeProfileSource,
        IInteractionSourceExtension, ISmokeLight
    {
        /// <summary>mL it holds: /tg/'s <c>max_fuel</c> of 20 units, at the 1 mL a unit beakers have.</summary>
        public const int FuelCapacityMl = 20;

        /// <summary>Seconds lit that burn 1 mL (/tg/ <c>TOOL_FUEL_BURN_INTERVAL</c>).</summary>
        public const float SecondsPerMl = 5f;

        /// <summary>/tg/ sound/effects/refill.ogg.</summary>
        private const string RefillSoundId = "74f7af2432798cb3787f3c0635d0b7b9";

        /// <summary>
        /// Below <see cref="Interactions.PickupInteraction"/>, so a click on a welder lying about picks it up. In hand,
        /// where pickup is not offered, the toggle is the Use verb.
        /// </summary>
        private const int TogglePriority = 20;

        /// <summary>Seconds between the lit flame's heat on its tile.</summary>
        private const float FlameSeconds = 0.5f;

        private readonly SyncVar<bool> _isLit = new();

        private readonly SyncVar<int> _fuelMl = new(FuelCapacityMl);

        private IInteraction[] _interactions;
        private Item _item;
        private float _sinceFlame;
        private float _burnt;

        public bool IsSwitchedOn => _isLit.Value;

        /// <summary>A lit welder lights a cigar as well as anything.</summary>
        public bool IsBurning => _isLit.Value;

        public bool GetState() => _isLit.Value;

        public int FuelMl => _fuelMl.Value;

        public void Toggle()
        {
            if (!IsServerInitialized)
            {
                return;
            }

            if (!_isLit.Value && _fuelMl.Value <= 0)
            {
                AttachedContainer container = HeldItem.Container;
                Entity holder = container != null ? container.GetComponentInParent<Entity>() : null;
                Warn(ActionMessageKeys.WelderNoFuel, holder != null ? holder.NetworkObject : null);
                return;
            }

            _isLit.Value = !_isLit.Value;
        }

        /// <summary>
        /// Server: fills it from <paramref name="tank"/>. With the flame lit it sets the tank off instead (/tg/'s "That was
        /// stupid of you").
        /// </summary>
        public void ServerRefuel(SubstanceContainer tank, NetworkObject actor)
        {
            if (!IsServerInitialized || tank == null)
            {
                return;
            }

            if (IsSwitchedOn)
            {
                Narrate(ActionMessageKeys.WelderRefuelledLit, actor, ActionVisibility.Public);
                BreakableDevice casing = tank.GetComponentInParent<BreakableDevice>();
                if (casing != null)
                {
                    casing.ServerTouchFlame(AtmosIgnition.OpenFlameTemperature);
                }

                return;
            }

            int room = FuelCapacityMl - _fuelMl.Value;
            if (room <= 0)
            {
                Warn(PourLines.IsFull, actor);
                return;
            }

            // A count, as an extinguisher's water is, not a reservoir: the fuel is the fire's from here on.
            int offered = Mathf.FloorToInt(Mathf.Min(room, tank.GetVolume(CoreReagents.WeldingFuel)));
            int gained = offered > 0 && tank.CanGiveOut
                ? Mathf.FloorToInt(tank.Remove(MatterAccount.Fire, CoreReagents.WeldingFuel, offered) + 0.001f)
                : 0;
            if (gained <= 0)
            {
                return;
            }

            _fuelMl.Value += gained;
            Narrate(ActionMessageKeys.WelderRefuelled, actor, ActionVisibility.TargetOnly);
            if (SubSystems.TryGet(out AudioSubSystem audio))
            {
                audio.PlayAudioSource(AudioType.Sfx, RefillSoundId, transform.position, NetworkObject, false, 0.5f, SoundPitch.Vary(), 1f, 12f);
            }
        }

        /// <summary>Server: 1 mL a hit, as /tg/'s <c>afterattack</c>.</summary>
        public void ServerHitLanded()
        {
            if (IsServerInitialized && IsSwitchedOn)
            {
                BurnFuel();
            }
        }

        public void GetSourceInteractions(IInteractionTarget[] targets, List<InteractionEntry> interactions, InteractionEvent context)
        {
            LightSmokeInteraction.AddFor(GetComponent<Item>(), targets, interactions);
            foreach (IInteractionTarget target in targets)
            {
                // Source-only: a tank's reagents can sit on a child the server's target isn't, and no id would match.
                if (PlacedTank.TryFindHolding(target, CoreReagents.WeldingFuel, out SubstanceContainer tank)
                    && InteractionExtensions.RangeCheck(context.WithTarget(tank)))
                {
                    interactions.Add(InteractionEntry.SourceOnly(new RefuelWelderInteraction(this, tank)));
                    return;
                }
            }
        }

        private void BurnFuel()
        {
            _burnt = 0f;
            _fuelMl.Value = Mathf.Max(0, _fuelMl.Value - 1);
            if (_fuelMl.Value == 0)
            {
                _isLit.Value = false;
            }
        }

        private void Warn(string key, NetworkObject actor)
        {
            if (SubSystems.TryGet(out ActionMessageSubSystem messages))
            {
                messages.Warn(key, actor, item: NetworkObject);
            }
        }

        private void Narrate(string key, NetworkObject actor, ActionVisibility visibility)
        {
            if (actor != null && SubSystems.TryGet(out ActionMessageSubSystem messages))
            {
                messages.Narrate(key, actor, null, NetworkObject, visibility);
            }
        }

        // /tg/ weldingtool process() → open_flame(): while lit it heats its tile, so plasma gathering there catches. Spilled
        // fuel or oil catches only if the flame is down at it.
        private void Update()
        {
            if (!IsServerInitialized || !IsSwitchedOn)
            {
                return;
            }

            _burnt += Time.deltaTime;
            if (_burnt >= SecondsPerMl)
            {
                BurnFuel();
            }

            _sinceFlame += Time.deltaTime;
            if (_sinceFlame < FlameSeconds)
            {
                return;
            }

            _sinceFlame = 0f;
            if (TryGetFlamePosition(out Vector3 position) && SubSystems.TryGet(out AtmosSubSystem atmos))
            {
                atmos.ServerExposeHeat(position, AtmosIgnition.OpenFlameTemperature, openFlame: true);
            }
        }

        // Where the flame is in the open: lying loose, or in a hand (on its holder's tile, at the hand's height). Put away in
        // a bag, a pocket or on a belt it lights nothing, as /tg/'s open_flame (mask and hand slots only).
        private bool TryGetFlamePosition(out Vector3 position)
        {
            position = transform.position;
            AttachedContainer container = HeldItem.Container;
            if (container == null)
            {
                return true;
            }

            Entity holder = container.GetComponentInParent<Entity>();
            if (holder != null)
            {
                Vector3 feet = holder.transform.position;
                position = new Vector3(feet.x, position.y, feet.z);
            }

            return container.Type == ContainerType.Hand;
        }

        public bool TryGetMeleeProfile(out MeleeWeaponProfile profile)
        {
            profile = MeleeWeaponProfile.LitWelder;
            return IsSwitchedOn;
        }

        /// <summary>
        /// Server: refuses welder work while the held welder's flame is out, telling its holder why (/tg/
        /// <c>tool_use_check</c>). False for a lit welder and for anything that has no switch.
        /// </summary>
        public static bool ServerRefuseUnlit(InteractionEvent interactionEvent)
        {
            if (!IsUnlit(HeldItems.GetHeldItem(interactionEvent)))
            {
                return false;
            }

            NetworkObject actor = InteractionNarration.ActorOf(interactionEvent);
            if (actor != null && actor.IsServerInitialized && SubSystems.TryGet(out ActionMessageSubSystem messages))
            {
                messages.Warn(ActionMessageKeys.WelderOff, actor);
            }

            return true;
        }

        /// <summary>Whether what is held is a tool switched off: work already under way stops.</summary>
        public static bool IsUnlit(InteractionEvent interactionEvent) => IsUnlit(HeldItems.GetHeldItem(interactionEvent));

        private static bool IsUnlit(Item item) =>
            item != null && item.TryGetComponent(out ISwitchedTool tool) && !tool.IsSwitchedOn;

        public override IInteraction[] CreateTargetInteractions(InteractionEvent interactionEvent) =>
            _interactions ??= new IInteraction[]
            {
                // The reach check can miss a held item (its colliders are off), so holding it is enough.
                new ToggleInteraction { Device = this, Priority = TogglePriority, RangeCheck = false, CanInteractCallback = CanSwitch },
            };

        private bool CanSwitch(InteractionEvent interactionEvent) =>
            HeldBy.BodyOf(interactionEvent.Source, HeldItem)
            || (!HeldBy.AnotherBodyThan(interactionEvent.Source, HeldItem) && InteractionExtensions.RangeCheck(interactionEvent));

        private Item HeldItem => _item != null ? _item : _item = GetComponent<Item>();
    }
}
