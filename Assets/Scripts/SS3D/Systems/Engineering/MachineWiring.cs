using System;
using System.Collections;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Systems.Electricity;
using SS3D.Systems.Entities;
using SS3D.Systems.Rounds;
using UnityEngine;
using Random = UnityEngine.Random;

namespace SS3D.Systems.Engineering
{
    /// <summary>What a machine with wiring exposes to it: whether it has power (live wires only shock with power).</summary>
    public interface IWiredMachine
    {
        bool WiringPowered { get; }
    }

    /// <summary>
    /// An airlock with wiring: what its open, safety and power wires act on. Here rather than in Furniture so the
    /// wiring needn't depend on the door (Systems folders depend one way).
    /// </summary>
    public interface IWiredDoor : IWiredMachine
    {
        bool IsOpen { get; }

        /// <summary>The open wire was pulsed; returns the panel line.</summary>
        string ServerPulseOpen();

        /// <summary>The safety wire was pulsed: an open door shuts; returns the panel line.</summary>
        string ServerPulseShut();

        /// <summary>Wire power, bolts or the shock changed.</summary>
        void ServerOnWiringChanged();
    }

    /// <summary>A vending machine whose feed wire makes it fling its stock.</summary>
    public interface IWiredVendor : IWiredMachine
    {
        /// <summary>Throws one item of stock at <paramref name="target"/>; false when there's nothing left to throw.</summary>
        bool ServerFlingAt(Vector3 target);
    }

    /// <summary>An APC with wiring: its channel wires act on its switches, its power and ID wires on what it reads back.</summary>
    public interface IWiredApc : IWiredMachine
    {
        /// <summary>The channel is switched to On or Auto.</summary>
        bool IsSwitchedOn(ApcControlFlags channel);

        /// <summary>The room's lights are being fed.</summary>
        bool FeedsLights { get; }

        /// <summary>A channel wire was cut (Off), mended (Auto) or pulsed (flipped).</summary>
        void ServerSwitchChannel(ApcControlFlags channel, bool on);

        /// <summary>The short or the ID lock changed.</summary>
        void ServerOnWiringChanged();
    }

    public enum WireVerb : byte
    {
        Cut = 0,
        Mend = 1,
        Pulse = 2,
        Pluck = 3,
    }

    /// <summary>What working a wire did, for the panel's message line.</summary>
    public readonly struct WireActResult
    {
        public WireActResult(bool done, string message, ShockOutcome shock)
        {
            Done = done;
            Message = message;
            Shock = shock;
        }

        public bool Done { get; }

        public string Message { get; }

        public ShockOutcome Shock { get; }
    }

    /// <summary>
    /// The wires behind a machine's maintenance panel and what they do, after /tg/'s airlock, vending and APC wires
    /// (code/datums/wires). Cutting, mending and pulsing run here on the server through a <see cref="WireBoard"/>, which
    /// holds the rules; the machine reads the results (<see cref="HasWirePower"/>, <see cref="Bolted"/>,
    /// <see cref="AutoCloseEnabled"/>, <see cref="IdScanEnabled"/>...). First pass: backup power, bolts, open, timer,
    /// safeties and shock act on an airlock; shock, ID check, the feed, the speaker and extra stock act on a vending
    /// machine; the power, channel and ID wires act on an APC. AI control has its wire and lamp but no effect yet.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class MachineWiring : NetworkBehaviour, IWireBoardHost
    {
        /// <summary>How far a flinging vending machine looks for someone to throw at (metres).</summary>
        public const float FlingRange = 6f;

        [SerializeField]
        private WireKind _kind;

        [SerializeField]
        [Tooltip("Machines in the same group share their wire colours each round (/tg/: every maintenance airlock alike). Set by WirePanelPrefabSetup.")]
        private string _wireGroup = WireSchemes.DefaultGroup;

        [SerializeField]
        private MaintenancePanel _panel;

        private readonly SyncVar<bool> _mainPowerOff = new();

        private readonly SyncVar<bool> _backupPowerOff = new();

        private readonly SyncVar<bool> _bolted = new();

        private readonly SyncVar<bool> _electrified = new();

        private WireBoard _board;
        private IWiredMachine _machine;
        private IWiredDoor _door;
        private Coroutine _flinging;

        /// <summary>Server: anything the panel shows changed (a wire, a pulse running out, the hatch).</summary>
        public event Action ServerChanged;

        public WireKind Kind => _kind;

        public string WireGroup => _wireGroup;

        /// <summary>Server: this round's colours and node layout for this machine's group.</summary>
        public WireScheme Scheme => WireSchemes.Get(_kind, _wireGroup, SubSystems.TryGet(out RoundSubSystem rounds) ? rounds.RoundId : 0);

        // Looked up on first use, not in Awake: the map spawns placed machines before their Awake has run.
        public MaintenancePanel Panel => _panel != null ? _panel : _panel = GetComponent<MaintenancePanel>();

        private WireBoard Board => _board ??= new WireBoard(_kind, this);

        private IWiredMachine Machine
        {
            get
            {
                if (_machine == null)
                {
                    _machine = GetComponent<IWiredMachine>();
                }

                return _machine;
            }
        }

        // TryGetComponent, not ??: a missing component can come back as Unity's fake null, which ?? keeps.
        private IWiredDoor Airlock
        {
            get
            {
                if (_door == null && TryGetComponent(out IWiredDoor door))
                {
                    _door = door;
                }

                return _door;
            }
        }

        public int WireCount => WireSets.For(_kind).Count;

        /// <summary>An airlock runs on main or backup power; cut (or pulse) both and the door is dead. An APC is dead with either out.</summary>
        public bool HasWirePower => !(_mainPowerOff.Value && _backupPowerOff.Value);

        public bool OnBackupOnly => _mainPowerOff.Value && !_backupPowerOff.Value;

        public bool Bolted => _bolted.Value;

        public bool Electrified => _electrified.Value;

        /// <summary>Server: the timer wire isn't cut, so an opened door closes by itself.</summary>
        public bool AutoCloseEnabled => Board.AutoCloseEnabled;

        /// <summary>Server: the timer wire pulsed into fast mode (/tg/ <c>normalspeed</c> off): an opened door shuts almost at once.</summary>
        public bool FastClose => Board.FastClose;

        /// <summary>Server: the safety wire is whole (or pulsed back on): a closing door waits for its doorway to clear.</summary>
        public bool SafetiesOn => Board.SafetiesOn;

        public bool IdScanEnabled => Board.IdScanEnabled;

        public bool SpeakerMuted => Board.SpeakerMuted;

        /// <summary>Server: an APC's ID wire was pulsed, so its controls answer to anyone for a while.</summary>
        public bool LockHeldOpen => Board.LockHeldOpen;

        /// <summary>A vending machine's contraband is on its menu.</summary>
        public bool ExtraStockShown => Board.ExtraStock;

        public bool Powered => Machine == null || Machine.WiringPowered;

        /// <summary>Electrified with power behind it: touching the panel, or the machine, shocks.</summary>
        public bool IsLive => _electrified.Value && Powered;

        bool IWireBoardHost.DoorOpen => Airlock != null && Airlock.IsOpen;

        public bool IsCut(int index) => Board.IsCut(index);

        /// <summary>Server: the wire that does <paramref name="job"/> is cut.</summary>
        public bool IsJobCut(WireJob job) => Board.IsJobCut(job);

        public override void OnStartServer()
        {
            base.OnStartServer();
            if (Panel != null)
            {
                Panel.ServerOpenChanged += HandlePanelChanged;
            }
        }

        public override void OnStopServer()
        {
            if (Panel != null)
            {
                Panel.ServerOpenChanged -= HandlePanelChanged;
            }

            base.OnStopServer();
        }

        /// <summary>
        /// Works wire <paramref name="index"/> for <paramref name="actor"/>. The caller has checked range and the tool in
        /// hand; this checks the hatch is open and the wire is in a state the verb applies to.
        /// </summary>
        public WireActResult ServerAct(Entity actor, WireVerb verb, int index)
        {
            if (this.RefuseOnClient()) return default;
            if (Panel == null || !Panel.IsOpen || index < 0 || index >= WireCount)
            {
                return new WireActResult(false, string.Empty, ShockOutcome.None);
            }

            WireBoardResult result = Board.Act(verb, index, WireSets.ColourName(Scheme.ColourOf(index)));
            if (!result.Done)
            {
                return new WireActResult(false, result.Message, ShockOutcome.None);
            }

            ShockOutcome shock = result.Shocks
                ? Electrocution.ServerShock(actor, Electrocution.SelectedSide(actor), NetworkObject)
                : ShockOutcome.None;

            string message = result.Message + shock switch
            {
                ShockOutcome.Insulated => " Sparks spit at your gloves; they take it.",
                ShockOutcome.Shocked => " Zap! The shock throws you back.",
                _ => string.Empty,
            };

            ServerChanged?.Invoke();
            return new WireActResult(true, message, shock);
        }

        /// <summary>The status lamps, in <see cref="WireSets.LampLabels"/> order. With no power every lamp is dark.</summary>
        public WireLampTone[] Lamps() => Board.Lamps();

        /// <summary>The state line under the machine's name: "closed · bolted · sparking".</summary>
        public string StateLine() => Board.StateLine();

        void IWireBoardHost.After(float seconds, Action then)
        {
            StartCoroutine(RunAfter(seconds, then));
        }

        string IWireBoardHost.PulseOpen() => Airlock != null ? Airlock.ServerPulseOpen() : string.Empty;

        string IWireBoardHost.PulseShut() => Airlock != null ? Airlock.ServerPulseShut() : string.Empty;

        bool IWireBoardHost.ChannelOn(WireJob channel) => Machine is IWiredApc apc && apc.IsSwitchedOn(ChannelOf(channel));

        bool IWireBoardHost.LightsFed => Machine is IWiredApc { FeedsLights: true };

        void IWireBoardHost.SetChannel(WireJob channel, bool on)
        {
            if (Machine is IWiredApc apc)
            {
                apc.ServerSwitchChannel(ChannelOf(channel), on);
            }
        }

        void IWireBoardHost.ThrowingChanged(bool throwing)
        {
            if (throwing && _flinging == null && isActiveAndEnabled)
            {
                _flinging = StartCoroutine(RunFlinging());
            }
        }

        /// <summary>
        /// Server: drops or raises the bolts directly, whatever the wires and power say: a door's map setup
        /// (<c>AirlockSetup</c>) or an admin (the admin inspector). The board tells the door like a wire change would.
        /// False when they already are.
        /// </summary>
        public bool ServerSetBolted(bool bolted)
        {
            if (this.RefuseOnClient()) return false;
            if (Board.Bolted == bolted)
            {
                return false;
            }

            Board.SetBolted(bolted);
            ServerChanged?.Invoke();
            return true;
        }

        /// <summary>Server: someone locked the APC's controls while a pulsed ID wire held them open.</summary>
        public void ServerEndUnlock()
        {
            if (this.RefuseOnClient()) return;
            Board.EndUnlock();
            ServerChanged?.Invoke();
        }

        /// <summary>Copies the board's flags into the synced ones, then tells the door.</summary>
        void IWireBoardHost.WiringChanged()
        {
            _mainPowerOff.Value = Board.MainPowerOff;
            _backupPowerOff.Value = Board.BackupPowerOff;
            _bolted.Value = Board.Bolted;
            _electrified.Value = Board.Electrified;

            if (Airlock != null)
            {
                Airlock.ServerOnWiringChanged();
            }

            if (Machine is IWiredApc apc)
            {
                apc.ServerOnWiringChanged();
            }
        }

        private static ApcControlFlags ChannelOf(WireJob job) => job switch
        {
            WireJob.Equipment => ApcControlFlags.Equipment,
            WireJob.Lighting => ApcControlFlags.Lighting,
            WireJob.Environment => ApcControlFlags.Environment,
            _ => ApcControlFlags.None,
        };

        private IEnumerator RunAfter(float seconds, Action then)
        {
            yield return new WaitForSeconds(seconds);
            then();
            ServerChanged?.Invoke();
        }

        private void HandlePanelChanged(bool open)
        {
            ServerChanged?.Invoke();
        }

        /// <summary>/tg/ <c>shoot_inventory</c>: every few seconds, while powered, throws stock at whoever is nearest.</summary>
        private IEnumerator RunFlinging()
        {
            while (Board.Throwing)
            {
                yield return new WaitForSeconds(Random.Range(3f, 6f));
                if (!Board.Throwing || !Powered || Machine is not IWiredVendor vendor || !SubSystems.TryGet(out EntitySubSystem entities))
                {
                    continue;
                }

                Entity nearest = null;
                float best = FlingRange * FlingRange;
                foreach (Entity player in entities.SpawnedPlayers)
                {
                    if (player == null)
                    {
                        continue;
                    }

                    float distance = (player.transform.position - transform.position).sqrMagnitude;
                    if (distance < best)
                    {
                        best = distance;
                        nearest = player;
                    }
                }

                if (nearest != null)
                {
                    vendor.ServerFlingAt(nearest.transform.position + (Vector3.up * 1.1f));
                }
            }

            _flinging = null;
        }
    }
}
