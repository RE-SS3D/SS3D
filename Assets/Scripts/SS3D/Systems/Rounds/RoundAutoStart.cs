using System;
using System.Linq;
using System.Threading;
using Cysharp.Threading.Tasks;
using FishNet.Object.Synchronizing;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Logging;
using SS3D.Systems.Comms;
using SS3D.Systems.PlayerControl;
using SS3D.Systems.Rounds.Messages;
namespace SS3D.Systems.Rounds
{
    /// <summary>
    /// The lobby's self-starting countdown (<c>lobby.md</c> §7), one tick per second. While the round is idle and
    /// enough players are connected (lobby effort Decision 8), it counts down and then asks for a start; Ready only
    /// decides who spawns. A hold (an admin cancelling a countdown, or a failed station load) stops it until an admin
    /// starts a round; an admin's own also lapses (<see cref="UnattendedHold"/>).
    /// </summary>
    public sealed class AutoStartCountdown
    {
        /// <summary>Seconds until the start request; 0 when not counting.</summary>
        public int SecondsLeft { get; private set; }

        public bool Held { get; set; }

        /// <summary>Advances one second; true exactly when the round should start now.</summary>
        /// <param name="countdownSeconds">Where a fresh countdown starts (<see cref="ServerSettings.CountdownSeconds"/>).</param>
        public bool Tick(bool enabled, bool idle, int connectedCount, int minimumConnected = 1,
            int countdownSeconds = ServerSettings.DefaultCountdownSeconds)
        {
            if (!enabled || Held || !idle || connectedCount < Math.Max(1, minimumConnected))
            {
                SecondsLeft = 0;
                return false;
            }

            if (SecondsLeft == 0)
            {
                SecondsLeft = Math.Max(1, countdownSeconds);
                return false;
            }

            SecondsLeft--;
            return SecondsLeft == 0;
        }
    }

    /// <summary>Warnings before a timed round ends (<c>sandbox-server.md</c> §3).</summary>
    public static class RoundEndWarnings
    {
        /// <summary>The warning for this many seconds left, or null when none is due.</summary>
        public static string For(int secondsLeft) => secondsLeft switch
        {
            300 => "The round ends in 5 minutes.",
            60 => "The round ends in 1 minute.",
            _ => null,
        };
    }

    public sealed partial class RoundSubSystem
    {
        private readonly AutoStartCountdown _autoStart = new();
        private readonly UnattendedHold _unattendedAutoStart = new();
        /// <summary>The hold is an admin's choice, not a station that can't load: only that kind lapses.</summary>
        private bool _autoStartHeldByAdmin;
        private CancellationTokenSource _autoStartCts;

        private readonly SyncVar<bool> _autoStartEnabled = new();
        private readonly SyncVar<bool> _autoStartHeld = new();
        private readonly SyncVar<int> _autoStartSeconds = new();

        /// <summary>The server starts rounds on its own (<see cref="ServerSettings.AutoStart"/>).</summary>
        public bool AutoStartEnabled => _autoStartEnabled.Value;
        /// <summary>An admin hold or failed load paused auto-start until an admin starts a round; an admin's own hold also lapses.</summary>
        public bool AutoStartHeld => _autoStartHeld.Value;
        /// <summary>Seconds left on the lobby auto-start countdown; 0 when not counting.</summary>
        public int AutoStartSecondsLeft => _autoStartSeconds.Value;

        private void StartAutoStartLoop()
        {
            StopAutoStartLoop();
            _autoStartCts = CancellationTokenSource.CreateLinkedTokenSource(destroyCancellationToken); // A quit can skip OnStopServer.
            AutoStartLoop(_autoStartCts.Token).Forget();
        }

        private void StopAutoStartLoop()
        {
            _autoStartCts?.Cancel();
            _autoStartCts?.Dispose();
            _autoStartCts = null;
        }

        private async UniTaskVoid AutoStartLoop(CancellationToken cancellationToken)
        {
            TimeSpan second = TimeSpan.FromSeconds(1);
            while (!cancellationToken.IsCancellationRequested)
            {
                if (await UniTask.Delay(second, ignoreTimeScale: true, cancellationToken: cancellationToken)
                        .SuppressCancellationThrow())
                    return;

                TickAutoStart();
            }
        }

        private void TickAutoStart()
        {
            bool heldByAdmin = _autoStart.Held && _autoStartHeldByAdmin;
            if (_unattendedAutoStart.Tick(heldByAdmin, heldByAdmin && UnattendedHold.IsAdminOnline()))
                SetAutoStartHeld(false, UnattendedHold.Reason);

            bool idle = CurrentRoundState is RoundState.Stopped or RoundState.Ended;
            int connected = SubSystems.TryGet(out PlayerSubSystem players)
                ? players.OnlinePlayers.Count(player => player != null)
                : 0;
            bool start = _autoStart.Tick(Settings.AutoStart, idle, connected, Settings.MinimumConnected,
                Settings.CountdownSeconds);
            _autoStartEnabled.Value = Settings.AutoStart;
            _autoStartHeld.Value = _autoStart.Held;
            _autoStartSeconds.Value = _autoStart.SecondsLeft;
            if (!start)
                return;

            int ready = SubSystems.TryGet(out ReadyPlayersSubSystem readyPlayers)
                ? readyPlayers.EffectiveReadyCount(Settings.AllConnectedReady)
                : 0;
            Log.Information(this, "Auto-starting round with {connected} connected and {ready} ready players",
                Logs.ServerOnly, connected, ready);
            RequestRoundStateChange(new ChangeRoundStateMessage(true));
        }

        /// <summary>An admin start lifts a hold; an admin cancel (<paramref name="byAdmin"/>) or a failed load sets one.</summary>
        private void SetAutoStartHeld(bool held, string reason, bool byAdmin = false)
        {
            if (this.RefuseOnClient()) return;
            if (!Settings.AutoStart || _autoStart.Held == held)
                return;

            _autoStart.Held = held;
            _autoStartHeldByAdmin = held && byAdmin;
            _autoStartHeld.Value = held;
            _autoStartSeconds.Value = held ? 0 : _autoStartSeconds.Value;
            Log.Information(this, held ? "Auto-start held: {reason}" : "Auto-start resumed: {reason}", Logs.ServerOnly, reason);
            if (held && SubSystems.TryGet(out CommsSubSystem comms))
                comms.PostOocSystem(OocChannel.Admin, $"Auto-start is held ({reason}). Start a round to resume it."
                    + (byAdmin ? $" It resumes by itself after {UnattendedHold.Seconds / 60} minutes with no admin online." : ""));
        }

        /// <summary>Posts the 5- and 1-minute warnings during an Ongoing round.</summary>
        private void PostRoundEndWarning(int secondsLeft)
        {
            string warning = RoundEndWarnings.For(secondsLeft);
            if (warning == null || !SubSystems.TryGet(out CommsSubSystem comms))
                return;

            Log.Information(this, warning, Logs.ServerOnly);
            comms.SendAnnouncement(warning);
            comms.PostOocSystem(OocChannel.Ooc, warning);
            AnnounceRestartIfLastRound();
        }
    }
}
