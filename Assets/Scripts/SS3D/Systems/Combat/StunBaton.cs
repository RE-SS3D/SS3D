using System.Collections.Generic;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using SS3D.Core;
using SS3D.Data.Generated;
using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.ActionMessages;
using SS3D.Systems.Assembly;
using SS3D.Systems.Audio;
using SS3D.Systems.Combat.Interactions;
using SS3D.Systems.Electricity;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Examine;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using UnityEngine;
using AudioType = SS3D.Systems.Audio.AudioType;

namespace SS3D.Systems.Combat
{
    /// <summary>
    /// Security's stun baton (combat.md §5, /tg/ <c>/obj/item/melee/baton/security</c>): a club with a power cell in it.
    /// Use (E) in hand switches it on, if the cell holds a stun's charge. While it is on, a hit on a living target spends
    /// <see cref="StunBatonRules.HitCostKwh"/> and lands the swing's stamina drain and knockdown, at most once per
    /// <see cref="StunBatonRules.CooldownSeconds"/>; switched off, flat or still charging, the hit is a plain club hit. It
    /// switches itself off when the cell can't pay for another stun or is taken out. A held power cell goes in through the
    /// cell's own Insert verb (<see cref="IPowerCellSocket"/>); a screwdriver takes it out. In Help intent a click on someone
    /// stuns them without the blow (<see cref="BatonStunInteraction"/>). The light and the glowing head are
    /// <see cref="StunBatonVisuals"/>.
    /// </summary>
    public sealed class StunBaton : InteractionTargetNetworkBehaviour, IToggleable, IPowerCellSocket, IMeleeConnectModifier,
        IExamineContentProvider, IStorageAccessGate, IInteractionSourceExtension
    {
        /// <summary>Below pickup, as the flashlight's switch: a click on a baton lying about picks it up.</summary>
        private const int TogglePriority = 20;

        /// <summary>/tg/ <c>playsound(src, /datum/sound_effect/sparks, 75, TRUE, -1)</c> when it switches.</summary>
        private const float SparkVolume = 0.75f;

        [SerializeField]
        [Tooltip("The 1x1 hidden slot that holds the baton's power cell.")]
        private AttachedContainer _cellSlot;

        [SerializeField]
        [Tooltip("The cell packed into an empty slot when the baton spawns (/tg/ security/loaded: a high-capacity cell).")]
        private GameObject _startingCell;

        private readonly SyncVar<bool> _isOn = new();

        private PowerCellItem _cell;
        private Item _item;
        private float _lastStunAt = float.NegativeInfinity;
        private IInteraction[] _interactions;
        private BatonStunInteraction _helpStun;

        public bool IsOn => _isOn.Value;

        /// <summary>Server: the last stun's cooldown is still running (/tg/ <c>wait_desc</c>, "still charging!").</summary>
        public bool IsRecharging => !StunBatonRules.CooldownOver(Time.time, _lastStunAt);

        // The cell moves only through the baton's own verbs. The inventory's store path would put any small item in the
        // slot, skipping the fit rule.
        public bool AllowsStorageAccess => false;

        public Item Item => _item != null ? _item : _item = GetComponent<Item>();

        public AttachedContainer CellSlot => _cellSlot;

        /// <summary>The cell in the slot. Kept in step by the slot's change event; clients rescan until it fires.</summary>
        public PowerCellItem Cell
        {
            get
            {
                if (_cell == null && _cellSlot != null && _cellSlot.ItemCount > 0)
                {
                    _cell = SingleSlotOps.ItemIn<PowerCellItem>(_cellSlot);
                }

                return _cell;
            }
        }

        public bool AcceptsCell => _cellSlot != null && Cell == null;

        public bool ReleasesCell => Cell != null;

        public bool Fits(PowerCellItem cell) => cell != null && StunBatonRules.Fits(cell.IsMegacell, cell.MaxCapacityKwh);

        // Offline (EditMode) the object owns itself; spawned, only the server writes.
        private bool CanWriteState => NetworkObject == null || !NetworkObject.IsSpawned || IsServerInitialized;

        protected override void OnAwake()
        {
            base.OnAwake();
            if (_cellSlot != null)
            {
                _cellSlot.OnContentsChanged += HandleSlotChanged;
            }
        }

        protected override void OnDestroyed()
        {
            if (_cellSlot != null)
            {
                _cellSlot.OnContentsChanged -= HandleSlotChanged;
            }

            base.OnDestroyed();
        }

        public override void OnStartServer()
        {
            base.OnStartServer();
            PackStartingCell();
        }

        public override IInteraction[] CreateTargetInteractions(InteractionEvent interactionEvent) =>
            _interactions ??= new IInteraction[]
            {
                new ToggleInteraction
                {
                    Device = this,
                    Priority = TogglePriority,
                    RangeCheck = false,
                    CanInteractCallback = CanSwitch,
                    ToggleCallback = switching => ServerToggle(InteractionNarration.ActorOf(switching)),
                },
                new RemoveBatonCellInteraction(this),
            };

        /// <summary>Held and switched on, the baton offers Help intent's stun on anyone alive in reach.</summary>
        public void GetSourceInteractions(IInteractionTarget[] targets, List<InteractionEntry> interactions, InteractionEvent context)
        {
            if (!IsOn)
            {
                return;
            }

            _helpStun ??= new BatonStunInteraction(this);
            foreach (IInteractionTarget target in targets)
            {
                if (_helpStun.CanInteract(context.WithTarget(target)))
                {
                    interactions.Add(new InteractionEntry(target, _helpStun));
                }
            }
        }

        public bool GetState() => IsOn;

        /// <summary>Server: <see cref="ServerToggle"/> with nobody to tell why it won't come on.</summary>
        public void Toggle() => ServerToggle(null);

        public bool ServerInsertCell(Item cell)
        {
            if (!CanWriteState || !AcceptsCell || cell == null || !cell.TryGetComponent(out PowerCellItem powerCell) || !Fits(powerCell))
            {
                return false;
            }

            return SingleSlotOps.Insert(_cellSlot, cell);
        }

        public bool ServerTakeCellInto(Hand hand) => CanWriteState && ReleasesCell && SingleSlotOps.TakeInto(Cell, hand);

        /// <summary>
        /// Server: /tg/ <c>attack_self</c>. A switched-off baton with a charged cell switches on; otherwise it switches or
        /// stays off, and a baton that wouldn't come on tells <paramref name="actor"/> why.
        /// </summary>
        public void ServerToggle(NetworkObject actor)
        {
            if (!CanWriteState)
            {
                return;
            }

            PowerCellItem cell = Cell;
            float stored = cell != null ? cell.StoredEnergyKwh : 0f;
            if (StunBatonRules.NextOnState(IsOn, cell != null, stored))
            {
                ServerSetOn(true);
                return;
            }

            if (IsOn)
            {
                ServerSetOn(false);
                return;
            }

            StunBatonRefusal refusal = StunBatonRules.TurnOnRefusal(cell != null, stored);
            if (refusal != StunBatonRefusal.None && actor != null && SubSystems.TryGet(out ActionMessageSubSystem messages))
            {
                messages.Warn(refusal == StunBatonRefusal.NoCell ? ActionMessageKeys.BatonNoCell : ActionMessageKeys.BatonNoCharge,
                    actor, null, NetworkObject);
            }
        }

        /// <summary>
        /// Server: a swing with the baton lands on something alive (<see cref="IMeleeConnectModifier"/>). If it stuns, the
        /// cell pays for it, the cooldown starts and onlookers are told; otherwise the swing lands as a club.
        /// </summary>
        public MeleeWeaponProfile ServerOnLivingConnect(MeleeWeaponProfile profile, GameObject attacker, GameObject target)
        {
            if (!CanWriteState)
            {
                return StunBatonRules.AsClub(profile);
            }

            PowerCellItem cell = Cell;
            bool infinite = cell != null && cell.IsInfinite;
            float now = Time.time;
            if (!StunBatonRules.HitStuns(IsOn, cell != null, cell != null ? cell.StoredEnergyKwh : 0f, infinite, now, _lastStunAt)
                || !cell.ServerTryUse(StunBatonRules.HitCostKwh))
            {
                return StunBatonRules.AsClub(profile);
            }

            _lastStunAt = now;
            if (!StunBatonRules.StaysOnAfterStun(infinite, cell.StoredEnergyKwh))
            {
                ServerSetOn(false);
            }

            ShockBody(target, profile.KnockdownSeconds);
            NarrateStun(attacker, target);
            return profile;
        }

        /// <summary>Let go of mid-swing, the baton isn't there to stun: a club hit, with no charge spent and no cooldown.</summary>
        public MeleeWeaponProfile LetGoBeforeConnect(MeleeWeaponProfile profile) => StunBatonRules.AsClub(profile);

        public void AppendSections(IExaminable examinable, List<ExamineSection> sections)
        {
            sections.Add(new ExamineSection(IsOn
                ? ExamineText.Get(ExamineWeaponKeys.BatonOn, ExamineWeaponKeys.BatonOnFallback)
                : ExamineText.Get(ExamineWeaponKeys.BatonOff, ExamineWeaponKeys.BatonOffFallback)));
            PowerCellItem cell = Cell;
            sections.Add(new ExamineSection(cell != null
                ? ExamineText.GetAmount(ExamineWeaponKeys.BatonCharge, ExamineWeaponKeys.BatonChargeFallback, ExamineText.IsLow(cell.Percent, 100f), cell.Percent)
                : ExamineText.Get(ExamineWeaponKeys.BatonNoCell, ExamineWeaponKeys.BatonNoCellFallback)));
        }

        /// <summary>
        /// Server: switches the baton, with /tg/'s crackle either way. Switching on throws a real spark (heat that can light
        /// plasma, /tg/ <c>do_sparks</c> in <c>turn_on</c>); switching off only sounds like one.
        /// </summary>
        private void ServerSetOn(bool on)
        {
            if (_isOn.Value == on)
            {
                return;
            }

            _isOn.Value = on;
            // Off the network (EditMode) nobody sees or hears it, and IsServerInitialized would throw without a NetworkObject.
            if (NetworkObject == null || !IsServerInitialized)
            {
                return;
            }

            Vector3 position = transform.position;
            if (on)
            {
                Sparks.ServerEmit(position, this);
            }
            else if (SubSystems.TryGet(out AudioSubSystem audio))
            {
                string clip = Sparks.SoundIds[Random.Range(0, Sparks.SoundIds.Length)];
                audio.PlayAudioSource(AudioType.Sfx, clip, position, null, false, SparkVolume, Random.Range(0.92f, 1.08f), 1f, 12f);
            }
        }

        /// <summary>
        /// Server: the jolt on a body that has one. It drops where it stands, locks up and spasms under yellow arcs, then
        /// shivers on after it gets up (<see cref="Ragdoll.ServerShock"/>, the cable shock's reaction, with the baton's
        /// shorter times). The hit's own knockdown, which follows, only keeps it down as long.
        /// </summary>
        private static void ShockBody(GameObject target, float knockdownSeconds)
        {
            Ragdoll ragdoll = target != null ? target.GetComponentInParent<Ragdoll>() : null;
            if (ragdoll != null && ragdoll.IsServerInitialized)
            {
                ragdoll.ServerShock(knockdownSeconds, StunBatonRules.ShockStiffSeconds, StunBatonRules.ShockJitterSeconds);
            }
        }

        /// <summary>/tg/ <c>"[user] stuns [target] with [src]!"</c>, to everyone who can see it.</summary>
        private void NarrateStun(GameObject attacker, GameObject target)
        {
            NetworkObject actor = attacker != null ? attacker.GetComponentInParent<NetworkObject>() : null;
            NetworkObject victim = target != null ? target.GetComponentInParent<NetworkObject>() : null;
            if (actor != null && victim != null && SubSystems.TryGet(out ActionMessageSubSystem messages))
            {
                messages.Narrate(ActionMessageKeys.BatonStun, actor, victim, NetworkObject, ActionVisibility.Public);
            }
        }

        /// <summary>Server: the starting cell into an empty slot, as an APC packs its own (the slot isn't saved).</summary>
        private void PackStartingCell()
        {
            if (_cellSlot == null || !_cellSlot.Empty || _startingCell == null || !SubSystems.TryGet(out ItemSubSystem items))
            {
                return;
            }

            items.SpawnItemInContainer(_startingCell, _cellSlot, false);
            _cell = SingleSlotOps.ItemIn<PowerCellItem>(_cellSlot);
        }

        /// <summary>Server: the cell drops out where the baton is, or into the actor's free hand when one is free.</summary>
        private void ServerRemoveCell(Hand actingHand)
        {
            PowerCellItem cell = Cell;
            if (!CanWriteState || cell == null || !cell.TryGetComponent(out Item cellItem))
            {
                return;
            }

            Hand free = FreeHandOf(actingHand);
            if (free == null || !SingleSlotOps.TakeInto(cell, free))
            {
                ItemLifecycle.ServerReleaseInPlace(cellItem, true);
            }

            AssemblyToolAudio.ServerPlayScrewdriver(transform.position);
        }

        private static Hand FreeHandOf(Hand actingHand)
        {
            Hands hands = actingHand != null ? actingHand.GetComponentInParent<Hands>() : null;
            if (hands == null)
            {
                return null;
            }

            foreach (Hand hand in hands.PlayerHands)
            {
                if (hand != null && hand.IsEmpty() && hand.CanUseHand)
                {
                    return hand;
                }
            }

            return null;
        }

        // Every peer keeps the cell; the server also switches off a baton that loses it (/tg/ Exited → turn_off).
        private void HandleSlotChanged(AttachedContainer container, Item oldItem, Item newItem, ContainerChangeType type)
        {
            _cell = SingleSlotOps.ItemIn<PowerCellItem>(_cellSlot, type == ContainerChangeType.Remove ? oldItem : null);
            if (_cell == null && (NetworkObject == null || IsServerInitialized))
            {
                ServerSetOn(false);
            }
        }

        /// <summary>Use (E) in hand, or Turn on / Turn off from its menu. Only in the hand: /tg/'s <c>attack_self</c>.</summary>
        private bool CanSwitch(InteractionEvent interactionEvent) =>
            interactionEvent?.Source is Hand hand && hand.CanActNow() && HeldBy.BodyOf(hand, Item);

        /// <summary>The actor's hand acting on this baton, when the actor holds it or can reach it, and can use the hand.</summary>
        private Hand ActingHandIfReachable(InteractionEvent interactionEvent)
        {
            Hand hand = HeldItems.GetActingHand(interactionEvent);
            if (hand == null || !hand.CanActNow())
            {
                return null;
            }

            return HeldItems.IsItemInActorHands(interactionEvent.Source, Item) || InteractionExtensions.RangeCheck(interactionEvent)
                ? hand
                : null;
        }

        /// <summary>A screwdriver used on the baton takes its cell out (/tg/ <c>screwdriver_act</c> → <c>tryremovecell</c>).</summary>
        private sealed class RemoveBatonCellInteraction : IToolInteraction, IClientInteractionSource
        {
            private readonly StunBaton _baton;

            public RemoveBatonCellInteraction(StunBaton baton) => _baton = baton;

            /// <summary>Above the cell charger's Take (61), as a tool verb on an item.</summary>
            public int Priority => 62;

            public string GetName(InteractionEvent interactionEvent) => "Remove power cell";

            public Sprite GetIcon(InteractionEvent interactionEvent) => InteractionIconLookup.Take;

            public bool CanInteract(InteractionEvent interactionEvent) =>
                _baton != null && _baton.ReleasesCell && HeldItems.Holds(interactionEvent, Items.ScrewdriverBlue)
                && _baton.ActingHandIfReachable(interactionEvent) != null;

            public bool Start(InteractionEvent interactionEvent, InteractionReference reference)
            {
                Hand hand = _baton.ActingHandIfReachable(interactionEvent);
                if (hand != null)
                {
                    _baton.ServerRemoveCell(hand);
                }

                return false;
            }
        }
    }
}
