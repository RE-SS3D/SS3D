using System.Collections.Generic;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Interactions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.ActionMessages;
using SS3D.Systems.Audio;
using SS3D.Systems.Combat.Interactions;
using SS3D.Systems.Examine;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using UnityEngine;
using AudioType = SS3D.Systems.Audio.AudioType;

namespace SS3D.Systems.Combat
{
    /// <summary>
    /// A telescopic baton (combat.md §5, /tg/ <c>/obj/item/melee/baton/telescopic</c>), which heads of staff carry. Use (E) in hand
    /// extends and collapses it. Collapsed it fits a pocket and does nothing; extended it is a normal-sized club. In Help intent a
    /// click on someone with it extended knocks them down and tires them without hurting them
    /// (<see cref="BatonStunInteraction"/>), at most once per <see cref="CooldownSeconds"/>; a Harm swing only hurts. It has no cell.
    /// </summary>
    public sealed class TelescopicBaton : InteractionTargetNetworkBehaviour, IToggleable, IStunningBaton, IMeleeProfileSource,
        IExamineContentProvider, IInteractionSourceExtension
    {
        /// <summary>/tg/ <c>cooldown = 4 SECONDS</c>.</summary>
        public const float CooldownSeconds = 4f;

        /// <summary>Below pickup, as the stun baton's switch.</summary>
        private const int TogglePriority = 20;

        private const float ExtendVolume = 0.5f;

        [SerializeField]
        private MeshFilter _body;

        [SerializeField]
        private BoxCollider _box;

        [SerializeField]
        private Mesh _collapsed;

        [SerializeField]
        private Mesh _extended;

        private readonly SyncVar<bool> _isExtended = new();

        private Item _item;
        private float _lastStunAt = float.NegativeInfinity;
        private IInteraction[] _interactions;
        private BatonStunInteraction _stun;

        public bool IsOn => _isExtended.Value;

        public bool IsRecharging => Time.time < _lastStunAt + CooldownSeconds;

        /// <summary>/tg/ <c>wait_desc = ""</c>: it says nothing.</summary>
        public string RechargingKey => null;

        public MeleeWeaponProfile StunProfile => MeleeWeaponProfile.TelescopicBatonStun;

        public Item Item => _item != null ? _item : _item = GetComponent<Item>();

        protected override void OnAwake()
        {
            base.OnAwake();
            _isExtended.OnChange += HandleExtended;
        }

        protected override void OnDestroyed()
        {
            _isExtended.OnChange -= HandleExtended;
            base.OnDestroyed();
        }

        public override IInteraction[] CreateTargetInteractions(InteractionEvent interactionEvent) =>
            _interactions ??= new IInteraction[]
            {
                new ToggleInteraction
                {
                    Device = this,
                    OnName = "Collapse",
                    OffName = "Extend",
                    Priority = TogglePriority,
                    RangeCheck = false,
                    CanInteractCallback = CanSwitch,
                },
            };

        /// <summary>Held and extended, it offers Help intent's stun on anyone in reach.</summary>
        public void GetSourceInteractions(IInteractionTarget[] targets, List<InteractionEntry> interactions, InteractionEvent context)
        {
            if (!IsOn)
            {
                return;
            }

            _stun ??= new BatonStunInteraction(this);
            foreach (IInteractionTarget target in targets)
            {
                if (_stun.CanInteract(context.WithTarget(target)))
                {
                    interactions.Add(new InteractionEntry(target, _stun));
                }
            }
        }

        public bool GetState() => IsOn;

        /// <summary>Server: extends or collapses it.</summary>
        public void Toggle()
        {
            if (!IsServerInitialized)
            {
                return;
            }

            _isExtended.Value = !_isExtended.Value;
            if (SubSystems.TryGet(out AudioSubSystem audio))
            {
                audio.PlayAudioSource(AudioType.Sfx, MeleeAudio.BatonExtend, transform.position, null, false, ExtendVolume, SoundPitch.Vary(), 1f, 12f);
            }
        }

        public MeleeWeaponProfile ServerStun(MeleeWeaponProfile stun, GameObject attacker, GameObject target)
        {
            if (this.RefuseOnClient()) return default;
            if (!IsOn || IsRecharging)
            {
                return StunBatonRules.AsClub(stun);
            }

            _lastStunAt = Time.time;
            NetworkObject actor = attacker != null ? attacker.GetComponentInParent<NetworkObject>() : null;
            NetworkObject victim = target != null ? target.GetComponentInParent<NetworkObject>() : null;
            if (actor != null && victim != null && SubSystems.TryGet(out ActionMessageSubSystem messages))
            {
                messages.Narrate(ActionMessageKeys.BatonKnock, actor, victim, NetworkObject, ActionVisibility.Public);
            }

            return stun;
        }

        public bool TryGetMeleeProfile(out MeleeWeaponProfile profile)
        {
            profile = IsOn ? MeleeWeaponProfile.TelescopicBaton : MeleeWeaponProfile.TelescopicBatonCollapsed;
            return true;
        }

        public void ServerHitLanded()
        {
        }

        public void AppendSections(IExaminable examinable, List<ExamineSection> sections) =>
            sections.Add(new ExamineSection(IsOn
                ? ExamineText.Get(ExamineWeaponKeys.BatonExtended, ExamineWeaponKeys.BatonExtendedFallback)
                : ExamineText.Get(ExamineWeaponKeys.BatonCollapsed, ExamineWeaponKeys.BatonCollapsedFallback)));

        /// <summary>Every peer: its shape, and how much room it takes up.</summary>
        private void HandleExtended(bool previous, bool extended, bool asServer)
        {
            Mesh mesh = extended ? _extended : _collapsed;
            _body.sharedMesh = mesh;
            _box.center = mesh.bounds.center;
            _box.size = mesh.bounds.size;
            Item.SizeClass = extended ? SizeClass.Normal : SizeClass.Small;
        }

        /// <summary>Only in the hand: /tg/'s <c>attack_self</c>.</summary>
        private bool CanSwitch(InteractionEvent interactionEvent) =>
            interactionEvent?.Source is Hand hand && hand.CanActNow() && HeldBy.BodyOf(hand, Item);
    }
}
