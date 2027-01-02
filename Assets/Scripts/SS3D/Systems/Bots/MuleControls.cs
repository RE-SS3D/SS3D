using System;
using System.Collections.Generic;
using FishNet.Object.Synchronizing;
using SS3D.Core;
using SS3D.Interactions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.ActionMessages;
using SS3D.Systems.Bureaucracy;
using SS3D.Systems.Comms;
using SS3D.Systems.Engineering;
using SS3D.Systems.Entities;
using SS3D.Systems.Entities.Dragging;
using SS3D.Systems.Examine;
using SS3D.Systems.Furniture;
using SS3D.Systems.IdAccess;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Npc;
using UnityEngine;
using Random = UnityEngine.Random;

namespace SS3D.Systems.Bots
{
    /// <summary>Something a MULEbot is told to do, on its own screen or from afar.</summary>
    public enum MuleOrder : byte
    {
        Power = 1,
        Stop = 2,
        Go = 3,
        Home = 4,
        SetDestination = 5,
        SetHome = 6,
        Unload = 7,
        AutoReturn = 8,
        AutoPickup = 9,
        Report = 10,
        Rename = 11,
    }

    /// <summary>
    /// A MULEbot's switches and orders (bots.md, MULEbot; /tg/ <c>mulebot.dm</c>, <c>mulebot_control.dm</c>): on or off, locked
    /// or not, where it is sent. It starts on and locked; a Cargo or Science ID unlocks it. Its screen (<see cref="MulePanel"/>)
    /// and the BotKeeper app work it through <see cref="ServerOrder"/>, and <see cref="MuleMind"/> carries the orders out.
    /// </summary>
    [RequireComponent(typeof(NpcActor), typeof(NpcHealth), typeof(MuleLoad))]
    [RequireComponent(typeof(MuleCell), typeof(MachineWiring), typeof(MaintenancePanel))]
    public sealed class MuleControls : InteractionTargetNetworkBehaviour, IExamineContentProvider, IAirLockPasser, IUseTarget, IWiredMachine, IHatchLock,
        IWeldedBot
    {
        public const int MaxIdLength = 16;

        /// <summary>What one welding gives back; the hatch has to be open for it (/tg/ <c>welder_act</c>).</summary>
        public const float RepairHealth = 10f;

        private const string SupplyChannel = "Supply";

        private readonly SyncVar<bool> _on = new();
        private readonly SyncVar<bool> _locked = new();
        private readonly SyncVar<byte> _damage = new();
        private readonly SyncVar<string> _number = new(string.Empty);
        private readonly SyncVar<bool> _takesAnything = new();

        private NpcActor _actor;
        private NpcHealth _health;
        private MachineWiring _wiring;
        private MaintenancePanel _hatch;
        private MuleCell _cell;
        private MuleLoad _load;
        private IInteraction[] _verbs;

        public bool IsOn => _on.Value;

        public bool IsLocked => _locked.Value;

        public bool HatchLocked => IsLocked;

        public BotDamage Damage => (BotDamage)_damage.Value;

        /// <summary>Not destroyed: its controls and a welder still do something.</summary>
        public bool IsWhole => _actor != null && !_actor.IsDead;

        /// <summary>"MULEbot 482": its name on the radio and in lists.</summary>
        public string BotName => "MULEbot " + _number.Value;

        /// <summary>What tells it from the others.</summary>
        public string Number => _number.Value;

        /// <summary>Its load check wire is cut: it takes anything loose.</summary>
        public bool TakesAnything => _takesAnything.Value;

        /// <summary>Server: its orders.</summary>
        public MuleBrain Brain { get; } = new();

        public MuleLoad Load => _load;

        public MuleCell Cell => _cell;

        /// <summary>Server: it hears the app; its receiver wire is whole.</summary>
        public bool Receives => !_wiring.IsJobCut(WireJob.Receive);

        /// <summary>A charged cell, and both power wires whole.</summary>
        public bool WiringPowered => _cell.HasCharge && !_wiring.IsJobCut(WireJob.Power) && !_wiring.IsJobCut(WireJob.Power2);

        Vector3 IAirLockPasser.Position => transform.position;

        AccessMask IAirLockPasser.Access => MuleAccess.Doors;

        bool IAirLockPasser.Passing => IsOn && IsWhole;

        Vector3 IWeldedBot.WorkPoint => transform.position;

        bool IWeldedBot.NeedsWelding => IsWhole && _hatch.IsOpen && Damage != BotDamage.Pristine;

        protected override void OnAwake()
        {
            base.OnAwake();
            _actor = GetComponent<NpcActor>();
            _health = GetComponent<NpcHealth>();
            _wiring = GetComponent<MachineWiring>();
            _hatch = GetComponent<MaintenancePanel>();
            _cell = GetComponent<MuleCell>();
            _load = GetComponent<MuleLoad>();
        }

        protected override void OnDisabled()
        {
            base.OnDisabled();
            Forget();
        }

        public override void OnStartServer()
        {
            base.OnStartServer();
            _on.Value = true;
            _locked.Value = true;
            _number.Value = Random.Range(100, 1000).ToString();
            _wiring.ServerChanged += HandleWiringChanged;
            SceneRegistry<IAirLockPasser>.Register(this);
            SceneRegistry<MuleControls>.Register(this);
        }

        public override void OnStopServer()
        {
            base.OnStopServer();
            _wiring.ServerChanged -= HandleWiringChanged;
            Forget();
        }

        public override IInteraction[] CreateTargetInteractions(InteractionEvent interactionEvent)
        {
            if (!IsWhole)
            {
                return Array.Empty<IInteraction>();
            }

            // Kept: hover outlines ask often. The welding holds its own timer, so each asking gets a new one.
            _verbs ??= new IInteraction[] { new MuleLockInteraction(this), new MuleLoadInteraction(this) };
            return Damage == BotDamage.Pristine ? _verbs : new[] { _verbs[0], _verbs[1], new BotRepairInteraction(this) };
        }

        public void AppendSections(IExaminable examinable, List<ExamineSection> sections)
        {
            sections.Add(new ExamineSection($"It is marked {_number.Value}."));
            sections.Add(new ExamineSection(IsOn ? "It is switched on." : "It is switched off."));
            sections.Add(new ExamineSection(IsLocked ? "Its controls are locked." : "Its controls are unlocked."));
            if (_load.LoadName is { Length: > 0 } load)
            {
                sections.Add(new ExamineSection($"A load is on its platform: {load}."));
            }

            sections.Add(new ExamineSection(BotDamageRules.Describe(Damage)));
        }

        /// <summary>Server: locks or unlocks it, with its hatch shut and an ID that has access; anyone else is told why not.</summary>
        public void ServerToggleLock(HumanInventory inventory)
        {
            if (!IsServerInitialized || !IsWhole)
            {
                return;
            }

            if (!_hatch.IsOpen && MuleAccess.WorksControls(inventory))
            {
                _locked.Value = !_locked.Value;
            }
            else if (inventory != null && SubSystems.TryGet(out ActionMessageSubSystem messages))
            {
                messages.Warn(_hatch.IsOpen ? ActionMessageKeys.HatchOpen : ActionMessageKeys.BotLocked, inventory.NetworkObject, item: NetworkObject);
            }
        }

        /// <summary>
        /// Server: does what it is told, with <paramref name="word"/> for what an order names: a beacon, or its new number. The
        /// caller has checked who asks. False when it can't be done now.
        /// </summary>
        public bool ServerOrder(MuleOrder order, string word = "")
        {
            if (!IsServerInitialized || !IsWhole)
            {
                return false;
            }

            switch (order)
            {
                case MuleOrder.Power:
                    return ServerSwitch(!IsOn);
                case MuleOrder.Stop:
                    Brain.Stop();
                    return true;
                case MuleOrder.Go:
                    return IsOn && Brain.Go();
                case MuleOrder.Home:
                    return IsOn && Brain.GoHome();
                case MuleOrder.SetDestination when DeliveryBeacons.TryFind(word, out DeliveryBeacon destination):
                    Brain.Destination = destination.Name;
                    return true;
                case MuleOrder.SetHome when DeliveryBeacons.TryFind(word, out DeliveryBeacon home):
                    Brain.Home = home.Name;
                    return true;
                case MuleOrder.Unload:
                    Brain.Stop();
                    return _load.ServerPutDown();
                case MuleOrder.AutoReturn:
                    Brain.AutoReturn = !Brain.AutoReturn;
                    return true;
                case MuleOrder.AutoPickup:
                    Brain.AutoPickup = !Brain.AutoPickup;
                    return true;
                case MuleOrder.Report:
                    Brain.ReportDelivery = !Brain.ReportDelivery;
                    return true;
                case MuleOrder.Rename when HandLabeler.TryReadText(word, out string id): // it is read out over the radio
                    _number.Value = id.Length > MaxIdLength ? id[..MaxIdLength] : id;
                    return true;
                default:
                    return false;
            }
        }

        /// <summary>Server: on takes a shut hatch and power (/tg/ <c>turn_on</c>); off drops what it was doing.</summary>
        public bool ServerSwitch(bool on)
        {
            if (!IsServerInitialized || (on && (_hatch.IsOpen || !WiringPowered)))
            {
                return false;
            }

            _on.Value = on;
            if (!on)
            {
                Brain.Stop();
            }

            return true;
        }

        /// <summary>
        /// Server: <paramref name="thing"/> goes on its bed. What isn't a crate, or has somebody in it, gets a sigh; one that is
        /// busy or full takes nothing.
        /// </summary>
        public bool ServerLoad(GameObject thing)
        {
            if (!IsServerInitialized || !IsWhole || _load.IsLoaded || thing == null)
            {
                return false;
            }

            if (!MuleLoad.Takes(thing, TakesAnything))
            {
                MuleSounds.Play(MuleSounds.Sigh, transform.position);
                return false;
            }

            return _load.ServerTake(thing);
        }

        /// <summary>Server: a line on Cargo's radio, when it reports and its transmitter wire is whole.</summary>
        public void ServerReport(string text)
        {
            if (Brain.ReportDelivery && !_wiring.IsJobCut(WireJob.Transmit) && SubSystems.TryGet(out CommsSubSystem comms))
            {
                comms.SendDeviceRadio(SupplyChannel, BotName, text);
            }
        }

        /// <summary>Server: how fast its motor wires let it go, of its own slow pace; 0 with both cut.</summary>
        public float ServerPace() => (_wiring.IsJobCut(WireJob.Motor1), _wiring.IsJobCut(WireJob.Motor2)) switch
        {
            (true, true) => 0f,
            (true, false) => 1.8f,
            (false, true) => 1.3f,
            _ => 1f,
        };

        /// <summary>Server: it looks out for people; its obstacle detection wire is whole.</summary>
        public bool ServerAvoidsPeople() => !_wiring.IsJobCut(WireJob.Avoidance);

        /// <summary>Server: it hears the beacons, so it can find the one it is sent to.</summary>
        public bool ServerHearsBeacons() => !_wiring.IsJobCut(WireJob.Beacon);

        public void ServerRefreshDamage()
        {
            if (IsServerInitialized)
            {
                _damage.Value = (byte)BotDamageRules.For(_health.ServerHealthLost);
            }
        }

        void IWeldedBot.ServerWelded()
        {
            if (_health.ServerRepair(RepairHealth))
            {
                ServerRefreshDamage();
            }
        }

        private void HandleWiringChanged() => _takesAnything.Value = _wiring.IsJobCut(WireJob.LoadCheck);

        private void Forget()
        {
            SceneRegistry<IAirLockPasser>.Unregister(this);
            SceneRegistry<MuleControls>.Unregister(this);
        }
    }
}
