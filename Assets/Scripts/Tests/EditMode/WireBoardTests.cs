using System;
using System.Collections.Generic;
using NUnit.Framework;
using SS3D.Systems.Engineering;

namespace SS3D.Tests.EditMode
{
    // Guards: what cutting, mending and pulsing each wire does (hacking-interface.md wire panel, after /tg/'s airlock, vending and APC wires): power and backup, bolts, shock and when a touch shocks, timer (a mend shuts the door), safeties, open, the AI blink, the vending feed, speaker, stock and ID wires, the APC short, channel and ID wires, pulses wearing off, the lamps and the state line · Not cheaper because: already the cheapest tier (plain C#, no scene)
    public class WireBoardTests
    {
        // Airlock wire order (WireSets.For(Airlock)).
        private const int Power = 0;
        private const int Backup = 1;
        private const int Bolts = 2;
        private const int Shock = 3;
        private const int Safety = 4;
        private const int Timer = 5;
        private const int Ai = 6;
        private const int Open = 7;
        private const int Dud = 8;

        // Vending wire order (WireSets.For(Vending)).
        private const int Feed = 0;
        private const int VendShock = 1;
        private const int Speaker = 2;
        private const int Stock = 3;
        private const int IdScan = 4;

        // APC wire order (WireSets.For(Apc)); Power and Backup are its two power wires.
        private const int Equipment = 2;
        private const int Lighting = 3;
        private const int ApcId = 5;

        private FakeHost _host;
        private WireBoard _board;

        [SetUp]
        public void SetUp()
        {
            Build(WireKind.Airlock);
        }

        [Test]
        public void CuttingPowerThenBackup_LeavesTheDoorDark()
        {
            WireBoardResult first = _board.Act(WireVerb.Cut, Power, "red");
            Assert.That(first.Done, Is.True);
            Assert.That(first.Message, Is.EqualTo("You snip the red wire. The lights dip."));
            Assert.That(_board.OnBackupOnly, Is.True);
            Assert.That(_host.Powered, Is.True);

            _board.Act(WireVerb.Cut, Backup, "pink");
            Assert.That(_board.HasWirePower, Is.False);
            Assert.That(_host.Powered, Is.False);
            Assert.That(_host.WiringChanges, Is.EqualTo(2));
        }

        [Test]
        public void CuttingAPowerWire_ShocksOnlyWhilePowered()
        {
            Assert.That(_board.Act(WireVerb.Cut, Power, "red").Shocks, Is.True);

            Build(WireKind.Airlock);
            _host.Apc = false;
            Assert.That(_board.Act(WireVerb.Cut, Power, "red").Shocks, Is.False);
        }

        [Test]
        public void MendingPower_SteadiesTheLightsAndNeverShocks()
        {
            _board.Act(WireVerb.Cut, Power, "red");
            WireBoardResult mend = _board.Act(WireVerb.Mend, Power, "red");

            Assert.That(mend.Message, Is.EqualTo("You splice the red wire. The lights steady."));
            Assert.That(mend.Shocks, Is.False);
            Assert.That(_board.MainPowerOff, Is.False);
        }

        [Test]
        public void ACutWire_CantBeCutOrPulsedAgain_AndAWholeOneCantBeMended()
        {
            _board.Act(WireVerb.Cut, Dud, "white");

            WireBoardResult cutAgain = _board.Act(WireVerb.Cut, Dud, "white");
            Assert.That(cutAgain.Done, Is.False);
            Assert.That(cutAgain.Message, Is.EqualTo("The white wire is already cut."));

            WireBoardResult pulse = _board.Act(WireVerb.Pulse, Dud, "white");
            Assert.That(pulse.Done, Is.False);
            Assert.That(pulse.Message, Is.EqualTo("The white wire is cut; there's nothing to pulse."));

            Assert.That(_board.Act(WireVerb.Mend, Power, "red").Done, Is.False);
            Assert.That(_board.Act(WireVerb.Cut, 99, "none").Done, Is.False);
        }

        [Test]
        public void PulsingPower_DropsBothForTenSecondsThenMainForAMinute()
        {
            WireBoardResult pulse = _board.Act(WireVerb.Pulse, Power, "red");
            Assert.That(pulse.Message, Is.EqualTo("You pulse the red wire. The lights go out."));
            Assert.That(_board.HasWirePower, Is.False);

            _host.Elapse(WireBoard.BackupBlipSeconds);
            Assert.That(_board.OnBackupOnly, Is.True);

            _host.Elapse(WireBoard.MainPowerPulseSeconds);
            Assert.That(_board.MainPowerOff, Is.False);
            Assert.That(_board.BackupPowerOff, Is.False);
        }

        [Test]
        public void PulsingPowerAgainWhileMainIsOut_DoesNothingMore()
        {
            _board.Act(WireVerb.Pulse, Power, "red");
            int timers = _host.PendingTimers;

            WireBoardResult again = _board.Act(WireVerb.Pulse, Power, "red");
            Assert.That(again.Message, Is.EqualTo("You pulse the red wire."));
            Assert.That(_host.PendingTimers, Is.EqualTo(timers));
        }

        [Test]
        public void PulsingBackup_DropsBackupForAMinute()
        {
            _board.Act(WireVerb.Pulse, Backup, "pink");
            Assert.That(_board.BackupPowerOff, Is.True);
            Assert.That(_board.HasWirePower, Is.True);

            _host.Elapse(WireBoard.BackupPowerPulseSeconds);
            Assert.That(_board.BackupPowerOff, Is.False);
        }

        [Test]
        public void CuttingBolts_DropsThem_AndMendingLeavesThemDown()
        {
            Assert.That(_board.Act(WireVerb.Cut, Bolts, "yellow").Message, Is.EqualTo("You snip the yellow wire. Clunk: the bolts drop."));
            Assert.That(_board.Bolted, Is.True);

            Assert.That(_board.Act(WireVerb.Mend, Bolts, "yellow").Message, Is.EqualTo("You splice the yellow wire. The bolts stay down."));
            Assert.That(_board.Bolted, Is.True);
        }

        [Test]
        public void PulsingBolts_TogglesThem_ButTheyWontRiseWithoutPower()
        {
            _board.Act(WireVerb.Pulse, Bolts, "yellow");
            Assert.That(_board.Bolted, Is.True);

            _host.Apc = false;
            Assert.That(_board.Act(WireVerb.Pulse, Bolts, "yellow").Message, Does.EndWith("The bolts won't rise without power."));
            Assert.That(_board.Bolted, Is.True);

            _host.Apc = true;
            Assert.That(_board.Act(WireVerb.Pulse, Bolts, "yellow").Message, Does.EndWith("The bolts rise."));
            Assert.That(_board.Bolted, Is.False);
        }

        [Test]
        public void AnAdminsBolts_RiseWithoutPower_AndThePulseWorksFromThere()
        {
            _board.Act(WireVerb.Cut, Bolts, "yellow");
            _host.Apc = false;
            int changes = _host.WiringChanges;

            _board.SetBolted(false);
            Assert.That(_board.Bolted, Is.False, "An admin raises them over a cut wire, with no power");
            Assert.That(_host.WiringChanges, Is.EqualTo(changes + 1), "and the machine hears of it");

            _host.Apc = true;
            _board.Act(WireVerb.Mend, Bolts, "yellow");
            _board.Act(WireVerb.Pulse, Bolts, "yellow");
            Assert.That(_board.Bolted, Is.True, "A pulse drops them again");
        }

        [Test]
        public void CuttingShock_ElectrifiesSoEveryTouchShocks_ButMendingDoesnt()
        {
            Assert.That(_board.Act(WireVerb.Cut, Shock, "blue").Shocks, Is.True);
            Assert.That(_board.IsLive, Is.True);

            Assert.That(_board.Act(WireVerb.Pulse, Dud, "white").Shocks, Is.True);

            WireBoardResult mend = _board.Act(WireVerb.Mend, Shock, "blue");
            Assert.That(mend.Shocks, Is.False);
            Assert.That(_board.Electrified, Is.False);
            Assert.That(_board.Act(WireVerb.Pulse, Dud, "white").Shocks, Is.False);
        }

        [Test]
        public void AnElectrifiedBoard_WithoutPower_IsntLive()
        {
            _board.Act(WireVerb.Cut, Shock, "blue");
            _host.Apc = false;

            Assert.That(_board.Electrified, Is.True);
            Assert.That(_board.IsLive, Is.False);
            Assert.That(_board.Act(WireVerb.Pulse, Dud, "white").Shocks, Is.False);
        }

        [Test]
        public void PulsingShock_HumsAndShocksForThirtySeconds()
        {
            WireBoardResult pulse = _board.Act(WireVerb.Pulse, Shock, "blue");
            Assert.That(pulse.Message, Is.EqualTo("You pulse the blue wire. It hums."));
            Assert.That(pulse.Shocks, Is.True);
            Assert.That(_board.Electrified, Is.True);

            _host.Elapse(WireBoard.ShockPulseSeconds);
            Assert.That(_board.Electrified, Is.False);
        }

        [Test]
        public void PulsingShockWithoutPower_DoesNothing()
        {
            _host.Apc = false;
            WireBoardResult pulse = _board.Act(WireVerb.Pulse, Shock, "blue");

            Assert.That(pulse.Shocks, Is.False);
            Assert.That(_board.Electrified, Is.False);
            Assert.That(_host.PendingTimers, Is.Zero);
        }

        [Test]
        public void TheTimerWire_CutStopsAutoClose_PulseFlipsTheSpeed()
        {
            _board.Act(WireVerb.Pulse, Timer, "green");
            Assert.That(_board.FastClose, Is.True);
            _board.Act(WireVerb.Pulse, Timer, "green");
            Assert.That(_board.FastClose, Is.False);

            _board.Act(WireVerb.Cut, Timer, "green");
            Assert.That(_board.AutoCloseEnabled, Is.False);
            Assert.That(_host.Shuts, Is.Zero, "Cutting the timer leaves the door as it is");

            // /tg/: mending it turns the auto-close back on and shuts an open door.
            WireBoardResult mend = _board.Act(WireVerb.Mend, Timer, "green");
            Assert.That(_board.AutoCloseEnabled, Is.True);
            Assert.That(mend.Message, Does.EndWith(FakeHost.ShutLine));
            Assert.That(_host.Shuts, Is.EqualTo(1));
        }

        [Test]
        public void PulsingSafety_FlipsItAndShutsTheDoor_PulsingOpenOpensIt()
        {
            Assert.That(_board.Act(WireVerb.Pulse, Safety, "purple").Message, Does.EndWith(FakeHost.ShutLine));
            Assert.That(_board.SafetiesOn, Is.False);
            Assert.That(_host.Shuts, Is.EqualTo(1));

            Assert.That(_board.Act(WireVerb.Pulse, Open, "cyan").Message, Does.EndWith(FakeHost.OpenLine));
            Assert.That(_host.Opens, Is.EqualTo(1));
        }

        [Test]
        public void TheLamps_FollowTheWires()
        {
            Assert.That(_board.Lamps(), Is.EqualTo(new[] { WireLampTone.Ok, WireLampTone.Ok, WireLampTone.Off, WireLampTone.Ok, WireLampTone.Off }),
                "An untouched door: Fast close is dark");

            _board.Act(WireVerb.Pulse, Timer, "green");
            Assert.That(_board.Lamps()[4], Is.EqualTo(WireLampTone.Warn), "Fast close lights in fast mode");
            _board.Act(WireVerb.Pulse, Timer, "green");

            _board.Act(WireVerb.Cut, Power, "red");
            _board.Act(WireVerb.Cut, Safety, "purple");
            _board.Act(WireVerb.Cut, Timer, "green");
            _board.Act(WireVerb.Pulse, Ai, "orange");
            Assert.That(_board.Lamps(), Is.EqualTo(new[] { WireLampTone.Warn, WireLampTone.Off, WireLampTone.Warn, WireLampTone.Off, WireLampTone.Off }));

            _host.Elapse(WireBoard.AiPulseSeconds);
            Assert.That(_board.Lamps()[1], Is.EqualTo(WireLampTone.Ok));

            _board.Act(WireVerb.Cut, Backup, "pink");
            Assert.That(_board.Lamps(), Is.All.EqualTo(WireLampTone.Off));
        }

        [Test]
        public void TheStateLine_SaysOpenBoltedSparkingOrNoPower()
        {
            Assert.That(_board.StateLine(), Is.EqualTo("closed"));

            _host.DoorOpen = true;
            _board.Act(WireVerb.Cut, Bolts, "yellow");
            _board.Act(WireVerb.Cut, Shock, "blue");
            Assert.That(_board.StateLine(), Is.EqualTo("open · bolted · sparking"));

            _host.Apc = false;
            Assert.That(_board.StateLine(), Is.EqualTo("open · bolted · no power"));
        }

        [Test]
        public void AVendingMachine_HasNoPowerWiresToCut()
        {
            Build(WireKind.Vending);
            for (int i = 0; i < _board.WireCount; i++)
            {
                _board.Act(WireVerb.Cut, i, "any");
            }

            Assert.That(_board.HasWirePower, Is.True);
            Assert.That(_board.MainPowerOff, Is.False);
            Assert.That(_host.Powered, Is.True);
        }

        [Test]
        public void TheFeedWire_StartsAndStopsTheFlinging()
        {
            Build(WireKind.Vending);
            Assert.That(_board.Act(WireVerb.Cut, Feed, "green").Message, Does.EndWith("It starts flinging its stock."));
            Assert.That(_board.Throwing, Is.True);
            Assert.That(_host.Throwing, Is.EqualTo(new List<bool> { true }));

            Assert.That(_board.Act(WireVerb.Mend, Feed, "green").Message, Does.EndWith("It stops flinging its stock."));
            Assert.That(_board.Throwing, Is.False);

            _board.Act(WireVerb.Pulse, Feed, "green");
            Assert.That(_board.Throwing, Is.True);
        }

        [Test]
        public void TheVendingWires_MuteTheSpeakerShowStockAndSkipTheIdCheck()
        {
            Build(WireKind.Vending);

            _board.Act(WireVerb.Cut, Speaker, "white");
            Assert.That(_board.SpeakerMuted, Is.True);

            Assert.That(_board.Act(WireVerb.Pulse, Stock, "yellow").Message, Does.EndWith("New items light up on the menu."));
            Assert.That(_board.ExtraStock, Is.True);

            _board.Act(WireVerb.Pulse, IdScan, "blue");
            Assert.That(_board.IdScanEnabled, Is.False);
            _board.Act(WireVerb.Cut, IdScan, "blue");
            _board.Act(WireVerb.Mend, IdScan, "blue");
            Assert.That(_board.IdScanEnabled, Is.True);

            _board.Act(WireVerb.Cut, VendShock, "red");
            Assert.That(_board.IsLive, Is.True);
            Assert.That(_board.StateLine(), Is.EqualTo("extra stock showing · sparking"));
        }

        [Test]
        public void EitherApcPowerWire_ShortsIt_UntilBothAreWhole()
        {
            Build(WireKind.Apc);
            WireBoardResult cut = _board.Act(WireVerb.Cut, Backup, "pink");
            Assert.That(cut.Message, Is.EqualTo("You snip the pink wire. The lights go out."));
            Assert.That(cut.Shocks, Is.True);
            Assert.That(_board.HasWirePower, Is.False);
            Assert.That(_board.StateLine(), Is.EqualTo("shorted"));
            Assert.That(_board.Lamps()[0], Is.EqualTo(WireLampTone.Danger));

            Assert.That(_board.Act(WireVerb.Cut, Power, "red").Message, Is.EqualTo("You snip the red wire."), "the lights are out already");
            _board.Act(WireVerb.Mend, Backup, "pink");
            Assert.That(_board.HasWirePower, Is.False);
            Assert.That(_board.Act(WireVerb.Mend, Power, "red").Message, Does.EndWith("The lights come back."));
            Assert.That(_board.HasWirePower, Is.True);
        }

        [Test]
        public void PulsingAnApcPowerWire_ShortsItForTwoMinutes()
        {
            Build(WireKind.Apc);
            WireBoardResult pulse = _board.Act(WireVerb.Pulse, Power, "red");
            Assert.That(pulse.Shocks, Is.False);
            _host.Elapse(119f);
            Assert.That(_board.HasWirePower, Is.False);
            _host.Elapse(2f);
            Assert.That(_board.HasWirePower, Is.True);
        }

        [Test]
        public void ApcChannelWires_SwitchTheirOwnChannel()
        {
            Build(WireKind.Apc);
            Assert.That(_board.Act(WireVerb.Cut, Lighting, "cyan").Message, Does.EndWith("The lights go out."));
            Assert.That(_host.Off, Is.EquivalentTo(new[] { WireJob.Lighting }));
            Assert.That(_board.IsJobCut(WireJob.Lighting), Is.True);
            Assert.That(_board.IsJobCut(WireJob.Equipment), Is.False);
            _board.Act(WireVerb.Mend, Lighting, "cyan");
            Assert.That(_host.Off, Is.Empty);

            _board.Act(WireVerb.Pulse, Equipment, "yellow");
            Assert.That(_host.Off, Is.EquivalentTo(new[] { WireJob.Equipment }));
            _board.Act(WireVerb.Pulse, Equipment, "yellow");
            Assert.That(_host.Off, Is.Empty);
        }

        [Test]
        public void TheApcIdWire_PulsedUnlocksForHalfAMinute_CutKillsTheReader()
        {
            Build(WireKind.Apc);
            _board.Act(WireVerb.Pulse, ApcId, "blue");
            Assert.That(_board.LockHeldOpen, Is.True);
            Assert.That(_board.Lamps()[4], Is.EqualTo(WireLampTone.Warn));
            _host.Elapse(31f);
            Assert.That(_board.LockHeldOpen, Is.False);

            _board.Act(WireVerb.Pulse, ApcId, "blue");
            _board.Act(WireVerb.Cut, ApcId, "blue");
            Assert.That(_board.LockHeldOpen, Is.False);
            Assert.That(_board.IdScanEnabled, Is.False);
            _board.Act(WireVerb.Mend, ApcId, "blue");
            Assert.That(_board.IdScanEnabled, Is.True);
            Assert.That(_board.LockHeldOpen, Is.False, "the pulse from before the cut is gone");

            _host.Elapse(20f);
            _board.Act(WireVerb.Pulse, ApcId, "blue");
            _host.Elapse(15f);
            Assert.That(_board.LockHeldOpen, Is.True, "and its wearing off doesn't shorten a new one");
            _board.EndUnlock();
            Assert.That(_board.LockHeldOpen, Is.False, "locked by hand");
        }

        [Test]
        public void AnApcFeedingNoLights_SaysNothingAboutThem()
        {
            Build(WireKind.Apc);
            _host.BreakerClosed = false;
            Assert.That(_board.Act(WireVerb.Cut, Power, "red").Message, Is.EqualTo("You snip the red wire."));
            Assert.That(_board.Act(WireVerb.Mend, Power, "red").Message, Is.EqualTo("You splice the red wire."));
            Assert.That(_board.Act(WireVerb.Cut, Lighting, "cyan").Message, Is.EqualTo("You snip the cyan wire."));
        }

        private void Build(WireKind kind)
        {
            _host = new FakeHost();
            _board = new WireBoard(kind, _host);
            _host.Board = _board;
        }

        private sealed class FakeHost : IWireBoardHost
        {
            public const string OpenLine = "The door slides open.";
            public const string ShutLine = "The door slams shut.";

            private readonly List<(float Seconds, Action Then)> _timers = new();
            private float _now;

            public WireBoard Board { get; set; }

            /// <summary>The APC side of the machine's power.</summary>
            public bool Apc { get; set; } = true;

            // As AirLockOpener.IsPowered: the APC, and for an airlock its own power wires.
            public bool Powered => Apc && (Board.Kind != WireKind.Airlock || Board.HasWirePower);

            public bool DoorOpen { get; set; }

            public int Opens { get; private set; }

            public int Shuts { get; private set; }

            public int WiringChanges { get; private set; }

            public List<bool> Throwing { get; } = new();

            public int PendingTimers => _timers.Count;

            /// <summary>The APC channels switched off.</summary>
            public HashSet<WireJob> Off { get; } = new();

            /// <summary>The APC's main breaker.</summary>
            public bool BreakerClosed { get; set; } = true;

            public bool LightsFed => BreakerClosed && ChannelOn(WireJob.Lighting);

            public bool ChannelOn(WireJob channel) => !Off.Contains(channel);

            public void SetChannel(WireJob channel, bool on)
            {
                if (on)
                {
                    Off.Remove(channel);
                }
                else
                {
                    Off.Add(channel);
                }
            }

            public void After(float seconds, Action then) => _timers.Add((_now + seconds, then));

            public string PulseOpen()
            {
                Opens++;
                return OpenLine;
            }

            public string PulseShut()
            {
                Shuts++;
                return ShutLine;
            }

            public void ThrowingChanged(bool throwing) => Throwing.Add(throwing);

            public void WiringChanged() => WiringChanges++;

            /// <summary>Moves the clock on and runs the timers that came due, oldest first.</summary>
            public void Elapse(float seconds)
            {
                _now += seconds;
                _timers.Sort((a, b) => a.Seconds.CompareTo(b.Seconds));
                while (_timers.Count > 0 && _timers[0].Seconds <= _now)
                {
                    Action then = _timers[0].Then;
                    _timers.RemoveAt(0);
                    then();
                }
            }
        }
    }
}
