using System;
using System.Collections.Generic;

namespace SS3D.Systems.Engineering
{
    /// <summary>What a <see cref="WireBoard"/> needs from the machine it sits in.</summary>
    public interface IWireBoardHost
    {
        /// <summary>The machine has power (for an airlock this includes its own power wires).</summary>
        bool Powered { get; }

        /// <summary>An airlock's door is open (for the state line).</summary>
        bool DoorOpen { get; }

        /// <summary>Runs <paramref name="then"/> after <paramref name="seconds"/> (a pulse wearing off).</summary>
        void After(float seconds, Action then);

        /// <summary>The open wire was pulsed: opens an airlock; returns the panel line.</summary>
        string PulseOpen();

        /// <summary>The safety wire was pulsed, or the timer wire mended: an open airlock shuts; returns the panel line.</summary>
        string PulseShut();

        /// <summary>A vending machine's feed wire started (true) or stopped (false) flinging its stock.</summary>
        void ThrowingChanged(bool throwing);

        /// <summary>The derived flags (power, bolts, electrified) were recomputed.</summary>
        void WiringChanged();
    }

    /// <summary>What working one wire did. The caller adds the shock, if <see cref="Shocks"/>.</summary>
    public readonly struct WireBoardResult
    {
        public WireBoardResult(bool done, string message, bool shocks)
        {
            Done = done;
            Message = message;
            Shocks = shocks;
        }

        public bool Done { get; }

        /// <summary>"You snip the red wire. The lights dip.", or why nothing happened.</summary>
        public string Message { get; }

        /// <summary>The touch should shock (a live panel, a cut power wire, a pulsed shock wire).</summary>
        public bool Shocks { get; }
    }

    /// <summary>
    /// The rules behind <see cref="MachineWiring"/>, after /tg/'s airlock and vending wires (code/datums/wires): which
    /// wires are cut, the pulses running, and what cutting, mending and pulsing each wire does. Plain C#, so tests can
    /// drive it without a server.
    /// </summary>
    public sealed class WireBoard
    {
        /// <summary>/tg/ loseMainPower: a pulsed main power wire drops main power this long (seconds).</summary>
        public const float MainPowerPulseSeconds = 60f;

        /// <summary>/tg/ loseMainPower: losing main power also knocks backup out at least this long, so the door goes dark.</summary>
        public const float BackupBlipSeconds = 10f;

        /// <summary>/tg/ loseBackupPower: a pulsed backup wire drops backup power this long (seconds).</summary>
        public const float BackupPowerPulseSeconds = 60f;

        /// <summary>How long a pulsed shock wire electrifies the machine (/tg/ MACHINE_DEFAULT_ELECTRIFY_TIME).</summary>
        public const float ShockPulseSeconds = 30f;

        public const float AiPulseSeconds = 1.2f;

        private readonly IWireBoardHost _host;

        private int _cutMask;
        private int _mainPulses;
        private int _backupPulses;
        private int _shockPulses;
        private int _aiBlinks;

        public WireBoard(WireKind kind, IWireBoardHost host)
        {
            Kind = kind;
            _host = host;
        }

        public WireKind Kind { get; }

        public bool MainPowerOff { get; private set; }

        public bool BackupPowerOff { get; private set; }

        public bool Bolted { get; private set; }

        public bool Electrified { get; private set; }

        public bool SafetiesOn { get; private set; } = true;

        public bool AutoCloseEnabled { get; private set; } = true;

        /// <summary>The timer wire pulsed into fast mode (/tg/ <c>normalspeed</c> off): an opened door shuts almost at once.</summary>
        public bool FastClose { get; private set; }

        public bool AiLinked { get; private set; } = true;

        /// <summary>The bolt wire is whole, so the bolts can be raised or dropped from afar.</summary>
        public bool BoltsAnswer
        {
            get
            {
                IReadOnlyList<WireSpec> wires = WireSets.For(Kind);
                for (int i = 0; i < wires.Count; i++)
                {
                    if (wires[i].Job == WireJob.Bolts && IsCut(i))
                    {
                        return false;
                    }
                }

                return true;
            }
        }

        public bool Throwing { get; private set; }

        public bool ExtraStock { get; private set; }

        public bool IdScanEnabled { get; private set; } = true;

        public bool SpeakerMuted { get; private set; }

        /// <summary>An airlock runs on main or backup power; cut (or pulse) both and the door is dead.</summary>
        public bool HasWirePower => !(MainPowerOff && BackupPowerOff);

        public bool OnBackupOnly => MainPowerOff && !BackupPowerOff;

        /// <summary>Electrified with power behind it: touching the panel, or the machine, shocks.</summary>
        public bool IsLive => Electrified && _host.Powered;

        public int WireCount => WireSets.For(Kind).Count;

        public bool IsCut(int index) => index >= 0 && index < 32 && (_cutMask & (1 << index)) != 0;

        /// <summary>
        /// Works wire <paramref name="index"/> (<paramref name="colour"/> is its name this round). The caller has checked
        /// the hatch is open; this checks the wire is in a state the verb applies to.
        /// </summary>
        public WireBoardResult Act(WireVerb verb, int index, string colour)
        {
            IReadOnlyList<WireSpec> wires = WireSets.For(Kind);
            if (index < 0 || index >= wires.Count)
            {
                return new WireBoardResult(false, string.Empty, false);
            }

            WireSpec wire = wires[index];
            bool cut = IsCut(index);
            bool wasPowered = _host.Powered;
            bool shocksAnyway = false;
            string said;
            string did;

            switch (verb)
            {
                case WireVerb.Cut:
                    if (cut)
                    {
                        return new WireBoardResult(false, $"The {colour} wire is already cut.", false);
                    }

                    _cutMask |= 1 << index;
                    said = OnCut(wire.Job, wasPowered, out shocksAnyway);
                    did = "You snip";
                    break;
                case WireVerb.Mend:
                    if (!cut)
                    {
                        return new WireBoardResult(false, string.Empty, false);
                    }

                    _cutMask &= ~(1 << index);
                    said = OnMend(wire.Job, wasPowered);
                    did = "You splice";
                    break;
                case WireVerb.Pulse:
                    if (cut)
                    {
                        return new WireBoardResult(false, $"The {colour} wire is cut; there's nothing to pulse.", false);
                    }

                    said = OnPulse(wire.Job, out shocksAnyway);
                    did = "You pulse";
                    break;
                default:
                    said = string.Empty;
                    did = "You pluck";
                    break;
            }

            Recompute();
            if (Kind == WireKind.Airlock && verb == WireVerb.Mend && wire.Job == WireJob.Power && !MainPowerOff && _host.Powered)
            {
                said = "The lights steady.";
            }

            // /tg/: any touch of a live panel shocks, and cutting a power wire, or pulsing the shock wire, shocks on its
            // own while there's power. Mending never does here (a call on the bible card).
            bool shocks = verb != WireVerb.Mend && ((shocksAnyway && wasPowered) || IsLive);

            string message = $"{did} the {colour} wire.";
            if (!string.IsNullOrEmpty(said))
            {
                message += " " + said;
            }

            return new WireBoardResult(true, message, shocks);
        }

        /// <summary>The wire that does <paramref name="job"/> is cut.</summary>
        public bool IsJobCut(WireJob job)
        {
            IReadOnlyList<WireSpec> wires = WireSets.For(Kind);
            for (int i = 0; i < wires.Count; i++)
            {
                if (wires[i].Job == job && IsCut(i))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>The status lamps, in <see cref="WireSets.LampLabels"/> order. With no power every lamp is dark.</summary>
        public WireLampTone[] Lamps()
        {
            WireLampTone[] lamps = new WireLampTone[WireSets.LampLabels(Kind).Count];
            if (!_host.Powered)
            {
                return lamps;
            }

            if (Kind == WireKind.Vending)
            {
                lamps[0] = IsLive ? WireLampTone.Warn : WireLampTone.Off;
                lamps[1] = Throwing ? WireLampTone.Danger : WireLampTone.Off;
                lamps[2] = ExtraStock ? WireLampTone.Ok : WireLampTone.Off;
                lamps[3] = IdScanEnabled ? WireLampTone.Ok : WireLampTone.Off;
                lamps[4] = SpeakerMuted ? WireLampTone.Off : WireLampTone.Ok;
                return lamps;
            }

            if (Kind == WireKind.Mule)
            {
                lamps[0] = WireLampTone.Ok;
                lamps[1] = IsJobCut(WireJob.Avoidance) ? WireLampTone.Danger : WireLampTone.Ok;
                lamps[2] = IsJobCut(WireJob.LoadCheck) ? WireLampTone.Warn : WireLampTone.Ok;
                lamps[3] = MotorsDead ? WireLampTone.Off
                    : IsJobCut(WireJob.Motor1) || IsJobCut(WireJob.Motor2) ? WireLampTone.Warn : WireLampTone.Ok;
                lamps[4] = IsJobCut(WireJob.Receive) || IsJobCut(WireJob.Transmit) ? WireLampTone.Off : WireLampTone.Ok;
                return lamps;
            }

            // /tg/'s airlock lights (get_status): test, AI connection, check wiring, timer, speed. The bolts aren't a light:
            // they're mechanical, so the state line says whether they're down, power or not. /tg/'s speed light is on at
            // normal speed; here it reads "Fast close" and lights only in fast mode, like Check wiring for safeties off,
            // because a lit "Speed" lamp on an untouched door read as already sped up (owner, 2026-12-08).
            lamps[0] = OnBackupOnly ? WireLampTone.Warn : WireLampTone.Ok;
            lamps[1] = AiLinked && _aiBlinks == 0 ? WireLampTone.Ok : WireLampTone.Off;
            lamps[2] = SafetiesOn ? WireLampTone.Off : WireLampTone.Warn;
            lamps[3] = AutoCloseEnabled ? WireLampTone.Ok : WireLampTone.Off;
            lamps[4] = FastClose ? WireLampTone.Warn : WireLampTone.Off;
            return lamps;
        }

        /// <summary>The state line under the machine's name: "closed · bolted · sparking".</summary>
        public string StateLine()
        {
            List<string> parts = new();
            if (Kind == WireKind.Airlock)
            {
                parts.Add(_host.DoorOpen ? "open" : "closed");
                if (Bolted)
                {
                    parts.Add("bolted");
                }
            }
            else if (Kind == WireKind.Vending)
            {
                if (Throwing)
                {
                    parts.Add("flinging stock");
                }

                if (ExtraStock)
                {
                    parts.Add("extra stock showing");
                }
            }

            if (!_host.Powered)
            {
                parts.Add("no power");
            }
            else if (IsLive)
            {
                parts.Add("sparking");
            }

            return string.Join(" · ", parts);
        }

        /// <summary>A MULEbot with both motor wires cut.</summary>
        private bool MotorsDead => IsJobCut(WireJob.Motor1) && IsJobCut(WireJob.Motor2);

        /// <summary>What a MULEbot does about a wire just cut or mended (/tg/ <c>on_cut</c>).</summary>
        private string MuleWireChanged(WireJob job, bool cut, bool wasPowered) => job switch
        {
            WireJob.Power or WireJob.Power2 => wasPowered != _host.Powered ? (cut ? "It powers down." : "Its lights come back on.") : string.Empty,
            WireJob.Avoidance => "Something inside it clicks ominously!",
            WireJob.Motor1 or WireJob.Motor2 when MotorsDead => "Its motors go silent.",
            WireJob.Motor1 or WireJob.Motor2 when !cut && IsJobCut(job == WireJob.Motor1 ? WireJob.Motor2 : WireJob.Motor1) => "Its motors whir to life!",
            WireJob.Motor1 or WireJob.Motor2 when IsJobCut(WireJob.Motor1) => "Its motors speed up!",
            WireJob.Motor1 or WireJob.Motor2 when IsJobCut(WireJob.Motor2) => "Its motors whir.",
            WireJob.Motor1 or WireJob.Motor2 => "Its motors move gently.",
            _ => string.Empty,
        };

        /// <summary>What pulsing a MULEbot's wire shows (/tg/ <c>on_pulse</c>); nothing without power.</summary>
        private string PulseMule(WireJob job) => !_host.Powered ? string.Empty : job switch
        {
            WireJob.Power or WireJob.Power2 => "The charge light flickers.",
            WireJob.Avoidance => "The external warning lights flash briefly.",
            WireJob.LoadCheck => "The load platform clunks.",
            WireJob.Motor1 or WireJob.Motor2 => "The drive motor whines briefly.",
            _ => "You hear a radio crackle.",
        };

        private string OnCut(WireJob job, bool wasPowered, out bool shocksAnyway)
        {
            shocksAnyway = false;
            if (Kind == WireKind.Mule)
            {
                return MuleWireChanged(job, cut: true, wasPowered);
            }

            switch (job)
            {
                case WireJob.Power:
                case WireJob.Backup:
                    shocksAnyway = true;
                    return job == WireJob.Power && wasPowered ? "The lights dip." : string.Empty;
                case WireJob.Bolts:
                    if (Bolted)
                    {
                        return string.Empty;
                    }

                    Bolted = true;
                    return "Clunk: the bolts drop.";
                case WireJob.Shock:
                    shocksAnyway = true;
                    return string.Empty;
                case WireJob.Safety:
                    SafetiesOn = false;
                    return string.Empty;
                case WireJob.Timer:
                    AutoCloseEnabled = false;
                    return string.Empty;
                case WireJob.Ai:
                    AiLinked = false;
                    return string.Empty;
                case WireJob.Throw:
                    SetThrowing(true);
                    return "It starts flinging its stock.";
                case WireJob.Speaker:
                    SpeakerMuted = true;
                    return "The jingle cuts out.";
                case WireJob.Contraband:
                    ExtraStock = false;
                    return string.Empty;
                case WireJob.IdScan:
                    IdScanEnabled = false;
                    return string.Empty;
                default:
                    return string.Empty;
            }
        }

        private string OnMend(WireJob job, bool wasPowered)
        {
            if (Kind == WireKind.Mule)
            {
                return MuleWireChanged(job, cut: false, wasPowered);
            }

            switch (job)
            {
                case WireJob.Bolts:
                    return Bolted ? "The bolts stay down." : string.Empty;
                case WireJob.Safety:
                    SafetiesOn = true;
                    return string.Empty;
                case WireJob.Timer:
                    // /tg/: mending the timer turns the auto-close back on, and an open door shuts.
                    AutoCloseEnabled = true;
                    return _host.PulseShut();
                case WireJob.Ai:
                    AiLinked = true;
                    return string.Empty;
                case WireJob.Throw:
                    SetThrowing(false);
                    return "It stops flinging its stock.";
                case WireJob.Speaker:
                    SpeakerMuted = false;
                    return string.Empty;
                case WireJob.IdScan:
                    IdScanEnabled = true;
                    return string.Empty;
                default:
                    return string.Empty;
            }
        }

        private string OnPulse(WireJob job, out bool shocksAnyway)
        {
            shocksAnyway = false;
            if (Kind == WireKind.Mule)
            {
                return PulseMule(job);
            }

            switch (job)
            {
                case WireJob.Power:
                    // /tg/ loseMainPower: only if main isn't already out. Main drops for a minute and backup for the
                    // first ten seconds of it, so the door goes dark, comes back on backup, then on main.
                    if (_mainPulses > 0)
                    {
                        return string.Empty;
                    }

                    bool wasLit = _host.Powered;
                    _mainPulses++;
                    After(MainPowerPulseSeconds, () => _mainPulses--);
                    _backupPulses++;
                    After(BackupBlipSeconds, () => _backupPulses--);
                    return wasLit ? "The lights go out." : string.Empty;
                case WireJob.Backup:
                    _backupPulses++;
                    After(BackupPowerPulseSeconds, () => _backupPulses--);
                    return string.Empty;
                case WireJob.Bolts:
                    if (!Bolted)
                    {
                        Bolted = true;
                        return "Clunk: the bolts drop.";
                    }

                    if (!_host.Powered)
                    {
                        return "The bolts won't rise without power.";
                    }

                    Bolted = false;
                    return "The bolts rise.";
                case WireJob.Shock:
                    if (!_host.Powered)
                    {
                        return string.Empty;
                    }

                    _shockPulses++;
                    After(ShockPulseSeconds, () => _shockPulses--);
                    shocksAnyway = true;
                    return "It hums.";
                case WireJob.Safety:
                    // /tg/: the safeties flip, and an open door shuts.
                    SafetiesOn = !SafetiesOn;
                    return _host.PulseShut();
                case WireJob.Timer:
                    // /tg/: pulsing the timer flips the door's speed; cutting it is what stops the auto-close.
                    FastClose = !FastClose;
                    return string.Empty;
                case WireJob.Ai:
                    _aiBlinks++;
                    After(AiPulseSeconds, () => _aiBlinks--);
                    return string.Empty;
                case WireJob.Open:
                    return _host.PulseOpen();
                case WireJob.Throw:
                    SetThrowing(!Throwing);
                    return Throwing ? "It starts flinging its stock." : "It stops flinging its stock.";
                case WireJob.Speaker:
                    return SpeakerMuted ? string.Empty : "The speaker crackles something in another language.";
                case WireJob.Contraband:
                    ExtraStock = !ExtraStock;
                    return ExtraStock ? "New items light up on the menu." : "Some items go dark on the menu.";
                case WireJob.IdScan:
                    IdScanEnabled = !IdScanEnabled;
                    return string.Empty;
                default:
                    return string.Empty;
            }
        }

        /// <summary>
        /// Drops or raises the bolts with no wire touched, whatever the wires and power say: a map's setup or an admin (the
        /// admin inspector), not a hack. A cut bolt wire stays cut, and the next pulse works on what this left.
        /// </summary>
        public void SetBolted(bool bolted)
        {
            Bolted = bolted;
            Recompute();
        }

        /// <summary>Re-derives the power and shock flags from the cut wires and running pulses, and tells the host.</summary>
        private void Recompute()
        {
            IReadOnlyList<WireSpec> wires = WireSets.For(Kind);
            bool powerCut = false;
            bool backupCut = false;
            bool shockCut = false;
            for (int i = 0; i < wires.Count; i++)
            {
                if (!IsCut(i))
                {
                    continue;
                }

                powerCut |= wires[i].Job == WireJob.Power;
                backupCut |= wires[i].Job == WireJob.Backup;
                shockCut |= wires[i].Job == WireJob.Shock;
            }

            // A vending machine has no power wires: it is always fed while its APC channel is. A MULEbot minds its own.
            bool hasPowerWires = Kind == WireKind.Airlock;
            MainPowerOff = hasPowerWires && (powerCut || _mainPulses > 0);
            BackupPowerOff = hasPowerWires && (backupCut || _backupPulses > 0);
            Electrified = shockCut || _shockPulses > 0;
            _host.WiringChanged();
        }

        /// <summary>A pulse that wears off: undoes it, then recomputes.</summary>
        private void After(float seconds, Action undo)
        {
            _host.After(seconds, () =>
            {
                undo();
                Recompute();
            });
        }

        private void SetThrowing(bool throwing)
        {
            Throwing = throwing;
            _host.ThrowingChanged(throwing);
        }
    }
}
