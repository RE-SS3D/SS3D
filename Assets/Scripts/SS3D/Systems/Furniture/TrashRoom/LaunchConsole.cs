using System;
using System.Collections.Generic;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Data.Persistence;
using SS3D.Systems.Electricity;
using SS3D.Systems.Furniture.Disposal;
using UnityEngine;

namespace SS3D.Systems.Furniture.TrashRoom
{
    /// <summary>
    /// The mass driver's controller (/tg/ <c>computer/pod</c>, design disposal.md "The trash room"): sets how hard the driver
    /// with its link number throws, works its blast doors, and launches now, as a test or at the end of a countdown. While that runs it takes nothing but Stop.
    /// </summary>
    [RequireComponent(typeof(MachineLink))]
    public sealed class LaunchConsole : NetworkActor, IMachinePanel, IEditableSetup
    {
        /// <summary>/tg/ <c>computer/pod/alarm</c>: two seconds for the doors, five more to clear them.</summary>
        private const float FireSeconds = 2f;
        private const float ShutSeconds = 7f;

        /// <summary>/tg/ limits of the timer, and how far a press moves it.</summary>
        private const int LongestTimer = 120;
        private const int TimerStep = 5;

        private const string NoDriver = "Cannot locate mass driver connector";

        [SerializeField] private BasicPowerConsumer _power;

        private const float UsualDrive = 1f;
        private const int UsualTimer = 30;

        private float _drive = UsualDrive;
        private int _timer = UsualTimer;
        private float _launchAt = float.PositiveInfinity;

        private enum Press
        {
            PowerDown,
            PowerUp,
            TimerDown,
            TimerUp,
            Countdown,
            Doors,
            TestFire,
            Launch,
        }

        public string PanelTitle => "LAUNCH CONTROL";

        string IPersistentSetup.SetupKey => "launch.console";

        string IEditableSetup.SetupTitle => "Launch control";

        string IPersistentSetup.CaptureSetup() =>
            Mathf.Approximately(_drive, UsualDrive) && _timer == UsualTimer ? null : JsonUtility.ToJson(Describe());

        void IPersistentSetup.RestoreSetup(string json) =>
            Set(string.IsNullOrEmpty(json) ? new ConsoleSetup() : JsonUtility.FromJson<ConsoleSetup>(json));

        object IEditableSetup.DescribeSetup() => Describe();

        bool IEditableSetup.ShowsSetupField(string field) => true;

        void IEditableSetup.ApplyEditedSetup(object setup) => Set((ConsoleSetup)setup);

        private ConsoleSetup Describe() => new() { power = _drive, timer = _timer };

        private void Set(ConsoleSetup setup)
        {
            _drive = Mathf.Clamp(setup.power, MassDriverRules.LowestPower, MassDriverRules.HighestPower);
            _timer = Mathf.Clamp(setup.timer, 0, LongestTimer);
        }

        private LaunchSequence Sequence => SubSystems.Get<DisposalSubSystem>().Launches.Of(GetComponent<MachineLink>());

        private bool IsCounting => !float.IsPositiveInfinity(_launchAt);

        public string DescribePanel(List<PanelRow> rows)
        {
            LaunchSequence launch = Sequence;
            launch.Find();
            if (IsCounting)
            {
                // /tg/ greys out every button but this one. First, so a count whose driver is gone can be stopped.
                rows.Add(new PanelRow("Driver power", _drive.ToString("0.##")));
                rows.Add(new PanelRow("Timer", Clock(SecondsLeft), Button("Stop", Press.Countdown)));
                return !launch.HasDriver ? NoDriver : launch.IsRunning ? "Launching" : "Counting down";
            }

            if (!launch.HasDriver)
            {
                return NoDriver;
            }

            rows.Add(new PanelRow("Driver power", _drive.ToString("0.##"), Button("-", Press.PowerDown), Button("+", Press.PowerUp)));
            rows.Add(new PanelRow("Timer", Clock(_timer), Button("-", Press.TimerDown), Button("+", Press.TimerUp),
                Button("Start", Press.Countdown)));
            if (launch.Doors.Count > 0)
            {
                rows.Add(new PanelRow("Blast doors", StateOf(launch.Doors), Button("Toggle", Press.Doors)));
            }

            rows.Add(new PanelRow("Mass driver", "Connected", Button("Test fire", Press.TestFire), Button("Launch", Press.Launch)));
            return launch.IsRunning ? "Launching" : "Ready";
        }

        public void ServerPanelAction(int action)
        {
            if (IsCounting)
            {
                if ((Press)action == Press.Countdown)
                {
                    // Stopped, it keeps what was left (/tg/).
                    _timer = SecondsLeft;
                    _launchAt = float.PositiveInfinity;
                }

                return;
            }

            switch ((Press)action)
            {
                case Press.PowerDown:
                    _drive = Mathf.Max(MassDriverRules.LowestPower, _drive / 2f);
                    break;
                case Press.PowerUp:
                    _drive = Mathf.Min(MassDriverRules.HighestPower, _drive * 2f);
                    break;
                case Press.TimerDown:
                    _timer = Mathf.Max(0, _timer - TimerStep);
                    break;
                case Press.TimerUp:
                    _timer = Mathf.Min(LongestTimer, _timer + TimerStep);
                    break;
                case Press.Countdown:
                    _launchAt = Time.time + _timer;
                    break;
                case Press.Doors when !Sequence.IsRunning:
                    Sequence.FlipDoors();
                    break;
                case Press.TestFire when !Sequence.IsRunning:
                    Sequence.Fire(_drive);
                    break;
                case Press.Launch:
                    ServerLaunch();
                    break;
            }
        }

        private int SecondsLeft => Mathf.Max(0, Mathf.CeilToInt(_launchAt - Time.time));

        private static string StateOf(IReadOnlyList<BlastDoor> doors)
        {
            int open = 0;
            foreach (BlastDoor door in doors)
            {
                open += door.IsOpen ? 1 : 0;
            }

            return open == 0 ? "Shut" : open == doors.Count ? "Open" : "Some open";
        }

        private static string Clock(int seconds) => $"{seconds / 60:00}:{seconds % 60:00}";

        private static PanelButton Button(string text, Press press) => new(text, (int)press);

        private void ServerLaunch()
        {
            LaunchSequence launch = Sequence;
            launch.Find();
            // Without a driver it opens nothing (/tg/ alarm()).
            if (!launch.IsRunning && launch.HasDriver)
            {
                launch.Begin(_drive, FireSeconds, ShutSeconds);
            }
        }

        private void Update()
        {
            if (IsServerInitialized && Time.time >= _launchAt)
            {
                _launchAt = float.PositiveInfinity;
                if (_power.PowerStatus == PowerStatus.Powered)
                {
                    ServerLaunch();
                }
            }
        }

        [Serializable]
        private sealed class ConsoleSetup
        {
            [SetupField("Driver power", Min = MassDriverRules.LowestPower, Max = MassDriverRules.HighestPower, Step = 0.25f)]
            public float power = UsualDrive;

            [SetupField("Timer", Min = 0, Max = LongestTimer, Step = TimerStep, Unit = "s")]
            public int timer = UsualTimer;
        }
    }
}
