using System;
using System.Collections.Generic;
using FishNet.Object.Synchronizing;
using SS3D.Core;
using SS3D.Interactions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.ActionMessages;
using SS3D.Systems.Cleaning;
using SS3D.Systems.Examine;
using SS3D.Systems.Furniture;
using SS3D.Systems.IdAccess;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Npc;
using UnityEngine;

namespace SS3D.Systems.Bots
{
    /// <summary>
    /// A bot's state everyone sees and the controls on its body (bots.md §2): on or off, locked or not, patrolling or not,
    /// and how damaged it is. It starts on and locked. While locked only a Service or Science ID works it; a welder mends it.
    /// </summary>
    [RequireComponent(typeof(NpcActor), typeof(NpcHealth))]
    public sealed class BotControls : InteractionTargetNetworkBehaviour, IExamineContentProvider, IAirLockPasser, IUseTarget, ICustodialTool, IWeldedBot
    {
        /// <summary>What one welding gives back: /tg/'s 10 of 25, on 40.</summary>
        public const float RepairHealth = 16f;

        [Tooltip("It patrols from the start; the Patrol verb switches it either way.")]
        [SerializeField]
        private bool _patrolsAtStart = true;

        private readonly SyncVar<bool> _on = new();
        private readonly SyncVar<bool> _locked = new();
        private readonly SyncVar<bool> _patrols = new();
        private readonly SyncVar<bool> _cleaning = new();
        private readonly SyncVar<byte> _damage = new();

        private NpcActor _actor;
        private NpcHealth _health;
        private IInteraction[] _switches;

        public bool IsOn => _on.Value;

        public string LocatorName => IsOn ? "Cleanbot, on" : "Cleanbot, off";

        public Vector3 LocatorPosition => transform.position;

        public bool IsLocked => _locked.Value;

        public bool Patrols => _patrols.Value;

        public bool IsCleaning => _cleaning.Value;

        public BotDamage Damage => (BotDamage)_damage.Value;

        /// <summary>Not destroyed: its controls and a welder still do something.</summary>
        public bool IsWhole => _actor != null && !_actor.IsDead;

        Vector3 IAirLockPasser.Position => transform.position;

        AccessMask IAirLockPasser.Access => BotAccess.Doors;

        bool IAirLockPasser.Passing => IsOn && IsWhole;

        Vector3 IWeldedBot.WorkPoint => transform.position;

        bool IWeldedBot.NeedsWelding => IsWhole && Damage != BotDamage.Pristine;

        void IWeldedBot.ServerWelded() => ServerRepair();

        protected override void OnAwake()
        {
            base.OnAwake();
            _actor = GetComponent<NpcActor>();
            _health = GetComponent<NpcHealth>();
        }

        protected override void OnDisabled()
        {
            base.OnDisabled();
            SceneRegistry<IAirLockPasser>.Unregister(this);
            SceneRegistry<ICustodialTool>.Unregister(this);
        }

        public override void OnStartServer()
        {
            base.OnStartServer();
            _on.Value = true;
            _locked.Value = true;
            _patrols.Value = _patrolsAtStart;
            SceneRegistry<IAirLockPasser>.Register(this);
            SceneRegistry<ICustodialTool>.Register(this);
        }

        public override void OnStopServer()
        {
            base.OnStopServer();
            SceneRegistry<IAirLockPasser>.Unregister(this);
            SceneRegistry<ICustodialTool>.Unregister(this);
        }

        public override IInteraction[] CreateTargetInteractions(InteractionEvent interactionEvent)
        {
            if (!IsWhole)
            {
                return Array.Empty<IInteraction>();
            }

            // Kept: hover outlines ask often. The welding holds its own timer, so each asking gets a new one.
            _switches ??= new IInteraction[]
            {
                new BotControlInteraction(this, BotControl.Power), new BotControlInteraction(this, BotControl.Lock),
                new BotControlInteraction(this, BotControl.Patrol),
            };
            return Damage == BotDamage.Pristine
                ? _switches
                : new[] { _switches[0], _switches[1], _switches[2], new BotRepairInteraction(this) };
        }

        public void AppendSections(IExaminable examinable, List<ExamineSection> sections)
        {
            sections.Add(new ExamineSection(IsOn ? "It is switched on." : "It is switched off."));
            sections.Add(new ExamineSection(IsLocked ? "Its controls are locked." : "Its controls are unlocked."));
            sections.Add(new ExamineSection(BotDamageRules.Describe(Damage)));
        }

        /// <summary>
        /// Server: someone works a control with <paramref name="inventory"/>. While locked it takes an ID with access; anyone
        /// else is told so. False when refused.
        /// </summary>
        public bool ServerUse(BotControl control, HumanInventory inventory)
        {
            if (!IsServerInitialized || !IsWhole)
            {
                return false;
            }

            if (IsLocked && !BotAccess.WorksControls(inventory))
            {
                if (inventory != null && SubSystems.TryGet(out ActionMessageSubSystem messages))
                {
                    messages.Warn(ActionMessageKeys.BotLocked, inventory.NetworkObject, item: NetworkObject);
                }

                return false;
            }

            switch (control)
            {
                case BotControl.Power:
                    _on.Value = !_on.Value;
                    break;
                case BotControl.Lock:
                    _locked.Value = !_locked.Value;
                    break;
                case BotControl.Patrol:
                    _patrols.Value = !_patrols.Value;
                    break;
            }

            return true;
        }

        /// <summary>Server: told to patrol or not from afar (<see cref="BotKeeperApp"/>, which has checked the card).</summary>
        public void ServerSetPatrol(bool patrols)
        {
            if (IsServerInitialized && IsWhole)
            {
                _patrols.Value = patrols;
            }
        }

        /// <summary>Server: a welder's work is done.</summary>
        public void ServerRepair()
        {
            if (_health.ServerRepair(RepairHealth))
            {
                ServerRefreshDamage();
            }
        }

        public void ServerRefreshDamage()
        {
            if (IsServerInitialized)
            {
                _damage.Value = (byte)BotDamageRules.For(_health.ServerHealthLost);
            }
        }

        public void ServerSetCleaning(bool cleaning)
        {
            if (IsServerInitialized)
            {
                _cleaning.Value = cleaning;
            }
        }
    }
}
