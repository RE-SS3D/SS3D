using System;
using System.Collections.Generic;
using NUnit.Framework;
using SS3D.Systems.Engineering;

namespace SS3D.Tests.EditMode
{
    // Guards: what cutting, mending and pulsing each wire does (hacking-interface.md wire panel, after /tg/'s airlock and vending wires): power and backup, bolts, shock and when a touch shocks, timer (a mend shuts the door), safeties, open, the AI blink, the vending feed, speaker, stock and ID wires, pulses wearing off, the lamps and the state line · Not cheaper because: already the cheapest tier (plain C#, no scene)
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
        public void EitherOfAMulebotsPowerWires_SwitchesItOff_AndBothMotorsStopIt()
        {
            Build(WireKind.Mule);
            Assert.That(_board.Act(WireVerb.Cut, Wire(WireJob.Power2), "pink").Message, Does.Contain("It powers down."));
            Assert.That(_host.Powered, Is.False);
            Assert.That(_board.Act(WireVerb.Mend, Wire(WireJob.Power2), "pink").Message, Does.Contain("Its lights come back on."));

            Assert.That(_board.Act(WireVerb.Cut, Wire(WireJob.Motor1), "blue").Message, Does.Contain("Its motors speed up!"));
            Assert.That(_board.Act(WireVerb.Cut, Wire(WireJob.Motor2), "grey").Message, Does.Contain("Its motors go silent."));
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

        private void Build(WireKind kind)
        {
            _host = new FakeHost();
            _board = new WireBoard(kind, _host);
            _host.Board = _board;
        }

        private int Wire(WireJob job)
        {
            IReadOnlyList<WireSpec> wires = WireSets.For(_board.Kind);
            for (int i = 0; i < wires.Count; i++)
            {
                if (wires[i].Job == job)
                {
                    return i;
                }
            }

            throw new ArgumentOutOfRangeException(nameof(job));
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

            // As AirLockOpener.IsPowered: the APC, and for an airlock its own power wires. A MULEbot needs both of its two.
            public bool Powered => Apc && Board.Kind switch
            {
                WireKind.Airlock => Board.HasWirePower,
                WireKind.Mule => !Board.IsJobCut(WireJob.Power) && !Board.IsJobCut(WireJob.Power2),
                _ => true,
            };

            public bool DoorOpen { get; set; }

            public int Opens { get; private set; }

            public int Shuts { get; private set; }

            public int WiringChanges { get; private set; }

            public List<bool> Throwing { get; } = new();

            public int PendingTimers => _timers.Count;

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
