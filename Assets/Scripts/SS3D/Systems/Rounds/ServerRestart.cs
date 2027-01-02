using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using FishNet.Connection;
using FishNet.Object.Synchronizing;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Logging;
using SS3D.Systems.Comms;
using SS3D.Systems.PlayerControl;

namespace SS3D.Systems.Rounds
{
    /// <summary>The restart of the server process an admin asked for (<c>admin-tools.md</c> §6).</summary>
    public enum ServerRestart : byte
    {
        None = 0,
        AfterRound = 1,
        Now = 2,
    }

    /// <summary>Which restart requests apply when. Plain rules, no scene needed.</summary>
    public static class ServerRestartRules
    {
        /// <summary>How long players are warned before <see cref="ServerRestart.Now"/> takes the server down.</summary>
        public const int WarningSeconds = 15;

        /// <summary>
        /// What <paramref name="action"/> turns <paramref name="current"/> into; false when it doesn't apply. "After this round"
        /// needs a round, from its loading to its summary. "Now" works in any state, so a round that is stuck can't block it.
        /// </summary>
        public static bool TryApply(RoundAdminAction action, ServerRestart current, RoundState state, out ServerRestart next)
        {
            next = action switch
            {
                RoundAdminAction.RestartServerAfterRound when current == ServerRestart.None && IsRoundOn(state) => ServerRestart.AfterRound,
                RoundAdminAction.RestartServerNow => ServerRestart.Now,
                RoundAdminAction.CancelServerRestart => ServerRestart.None,
                _ => current,
            };
            return next != current;
        }

        public static bool IsRoundOn(RoundState state) => state is not (RoundState.Stopped or RoundState.Ended);
    }

    /// <summary>
    /// An admin's restart of the server process, for a bug that outlives its round: after the round, or after a short
    /// warning. Only where something starts the process again (<see cref="ServerLifetimeOptions.IsSupervised"/>).
    /// </summary>
    public sealed partial class RoundSubSystem
    {
        private readonly SyncVar<bool> _canRestartServer = new();
        private readonly SyncVar<ServerRestart> _serverRestart = new();
        private CancellationTokenSource _restartCts;
        /// <summary>The clients were told and the process is about to quit: too late to cancel.</summary>
        private bool _exiting;

        /// <summary>This server comes back by itself after a restart, so admins are offered one.</summary>
        public bool CanRestartServer => _canRestartServer.Value;

        /// <summary>The restart an admin asked for; the round limit's own isn't one.</summary>
        public ServerRestart PlannedRestart => _serverRestart.Value;

        private void ResetServerRestart()
        {
            if (this.RefuseOnClient()) return;
            _exiting = false;
            _serverRestart.Value = ServerRestart.None;
            _canRestartServer.Value = _lifetime.IsSupervised;
        }

        private void StopRestartCountdown()
        {
            _restartCts?.Cancel();
            _restartCts?.Dispose();
            _restartCts = null;
        }

        private bool TryApplyRestart(RoundAdminAction action, NetworkConnection sender)
        {
            if (this.RefuseOnClient()) return false;
            if (!_lifetime.IsSupervised || _exiting
                || !ServerRestartRules.TryApply(action, _serverRestart.Value, RoundState, out ServerRestart next))
                return false;

            string ckey = SubSystems.Get<PlayerSubSystem>().GetCkey(sender);
            StopRestartCountdown();
            _serverRestart.Value = next;
            switch (next)
            {
                case ServerRestart.AfterRound:
                    RoundEndSupport.NoticeAdmins(this, $"{ckey} is restarting the server after this round.");
                    AnnounceRestartIfLastRound();
                    break;
                case ServerRestart.Now:
                    RoundEndSupport.NoticeAdmins(this, $"{ckey} is restarting the server now.");
                    PostRestartNotice($"The server restarts in {ServerRestartRules.WarningSeconds} seconds.");
                    _restartCts = CancellationTokenSource.CreateLinkedTokenSource(destroyCancellationToken);
                    RestartAfterWarning(_restartCts.Token).Forget();
                    break;
                default:
                    RoundEndSupport.NoticeAdmins(this, $"{ckey} cancelled the server restart.");
                    PostRestartNotice("The server restart was cancelled.");
                    AnnounceRestartIfLastRound(); // The round limit can still make this round the last.
                    break;
            }

            return true;
        }

        private void PostRestartNotice(string notice)
        {
            if (SubSystems.TryGet(out CommsSubSystem comms))
                comms.PostOocSystem(OocChannel.Ooc, notice);
        }

        /// <summary>Skips the round's own end on purpose: it may be what is broken.</summary>
        private async UniTaskVoid RestartAfterWarning(CancellationToken cancellationToken)
        {
            TimeSpan warning = TimeSpan.FromSeconds(ServerRestartRules.WarningSeconds);
            if (await UniTask.Delay(warning, ignoreTimeScale: true, cancellationToken: cancellationToken).SuppressCancellationThrow())
                return;

            try
            {
                if (SubSystems.TryGet(out MapEditorStopFlow stopFlow))
                    stopFlow.HandleUnsavedMapEditsBeforeUnload();
            }
            catch (Exception exception)
            {
                Log.Error(this, exception, "Keeping map edits before the restart failed: {error}", Logs.ServerOnly, exception.Message);
            }

            ExitForFreshProcess("an admin asked for it now");
        }
    }
}
