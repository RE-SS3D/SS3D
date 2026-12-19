using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using FishNet.Connection;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using SS3D.Core;
using SS3D.Logging;
using SS3D.Systems.Comms;
using SS3D.Systems.Entities;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Gamemodes;
using SS3D.Systems.Roles;
using SS3D.Systems.ScreenEffects;
using SS3D.Systems.Rounds.Messages;

namespace SS3D.Systems.Rounds
{
    /// <summary>
    /// The round-end loop (<c>round-end.md</c> §2, §5, §6; effort <c>2026-11_round-end-loop</c> P1): every
    /// trigger goes through <see cref="RequestRoundEnd"/>, which fixes a <see cref="RoundOutcome"/> on the
    /// spot. Ending shows it to everyone for <see cref="RoundEndBeat.Seconds"/> (an admin can hold the beat),
    /// then the round stops as before. Clients keep the outcome as the lobby's Last round until the next one.
    /// </summary>
    public sealed partial class RoundSubSystem
    {
        private readonly RoundEndBeat _endBeat = new();
        /// <summary>Beat length for the next round end; only automation changes it (<c>SetEndBeatSecondsForTesting</c>).</summary>
        private int _endBeatSeconds = RoundEndBeat.Seconds;
        private RoundOutcome _pendingOutcome;
        /// <summary>The next summary beat is skipped (<see cref="RoundAdminAction.ForceEnd"/> on an ongoing round).</summary>
        private bool _forceEnd;
        /// <summary>Set by the squad draw (<see cref="FallBackToExtended"/>) when Secret/Nuclear Emergency ran as Extended.</summary>
        private bool _roundFellBackToExtended;

        private readonly SyncVar<int> _endSecondsLeft = new();
        private readonly SyncVar<bool> _endHeld = new();

        /// <summary>Client: the last round's outcome, kept until the next round ends. Null before any round ended.</summary>
        public RoundOutcome LastOutcome { get; private set; }

        /// <summary>Client: a new outcome arrived (a round just ended, or on connecting after one did).</summary>
        public event Action<RoundOutcome> OutcomeReceived;

        /// <summary>Seconds left on the summary beat; frozen while <see cref="EndHeld"/>.</summary>
        public int EndSecondsLeft => _endSecondsLeft.Value;

        /// <summary>An admin is holding the summary beat.</summary>
        public bool EndHeld => _endHeld.Value;

        /// <summary>Server: this round runs without antagonists, configured as Extended or fallen back to it.</summary>
        public bool IsExtendedRound => Settings.Mode == "Extended" || _roundFellBackToExtended;

        /// <summary>
        /// The squad draw found too few opt-ins (Decision 11): the round runs as Extended, and admins hear
        /// why in Admin chat and the Server Settings status. Round start only.
        /// </summary>
        [Server]
        public void FallBackToExtended(string notice)
        {
            _roundFellBackToExtended = true;
            SettingsService.SetStatusNotice(notice);
            Log.Warning(this, notice, Logs.ServerOnly);
            if (SubSystems.TryGet(out CommsSubSystem comms))
                comms.PostOocSystem(OocChannel.Admin, notice);
        }

        /// <summary>
        /// The single entry point for every round end (gamemode condition, timer, admin). The outcome is
        /// fixed here, at the trigger instant; nothing after this changes it. Ignored unless Ongoing.
        /// </summary>
        [Server]
        public void RequestRoundEnd(RoundEndRequest request)
        {
            if (!IsOngoing || _pendingOutcome != null)
                return;

            _pendingOutcome = BuildOutcome(request);
            if (request.StationDestroyed)
                AnnounceDetonation();

            RequestRoundStateChange(new ChangeRoundStateMessage(false));
        }

        /// <summary>Station destroyed (Decision 19): a station-wide announcement and a white-out on every client.</summary>
        [Server]
        private void AnnounceDetonation()
        {
            if (SubSystems.TryGet(out CommsSubSystem comms))
                comms.SendAnnouncement(DetonationAnnouncement);
            RpcStationDetonated();
        }

        public const string DetonationAnnouncement = "The station's nuclear device has detonated.";

        /// <summary>Clients only (host included); a dedicated server has nothing to show.</summary>
        [ObserversRpc]
        private void RpcStationDetonated() => StationDetonationPresentation.Play();

        [Server]
        private RoundOutcome BuildOutcome(RoundEndRequest request)
        {
            bool hasGamemodes = SubSystems.TryGet(out GamemodeSubSystem gamemodes);
            // A timer or admin end takes the mode's winner (Nuke Ops: who holds the disk) at this instant.
            if (hasGamemodes)
                request = gamemodes.ResolveEnd(request);

            string mode = hasGamemodes ? gamemodes.CurrentGamemodeName : "";
            // Objectives resolve here, at the trigger instant, like everything else on the outcome.
            IEnumerable<RoundOutcomeObjective> objectives = hasGamemodes ? gamemodes.ResolveObjectives(request) : null;
            RoundOutcome outcome = RoundOutcomeBuilder.Build(request, _roundId.Value, Settings.Mode, ModeDisplayName(mode),
                _stationName.Value, RoundSeconds, CollectRoster(), "Operatives", objectives);
            outcome.ServerRestarts = RestartsAfterThisRound;
            return outcome;
        }

        /// <summary>The gamemode asset name, as players know the mode.</summary>
        private static string ModeDisplayName(string gamemodeName) =>
            gamemodeName switch
            {
                null or "" or "unknown" => "",
                "Extended" => "Extended",
                _ when gamemodeName.IndexOf("nuke", StringComparison.OrdinalIgnoreCase) >= 0 => "Nuclear Emergency",
                _ => gamemodeName,
            };

        /// <summary>Everyone who took a body, as their current body stands: a ghost counts as dead; observers are left out.</summary>
        [Server]
        private List<RoundOutcomePlayer> CollectRoster()
        {
            List<RoundOutcomePlayer> roster = new();
            if (!SubSystems.TryGet(out EntitySubSystem entities))
                return roster;

            SubSystems.TryGet(out RoleSubSystem roles);
            foreach (Entity entity in entities.SpawnedPlayers)
            {
                Player player = entity != null && entity.Mind != null ? entity.Mind.player.Value : null;
                // Observers never took a body; the summary shows them as not having played.
                if (player == null || entities.IsObserver(player))
                    continue;

                roster.Add(new RoundOutcomePlayer
                {
                    Ckey = player.Ckey,
                    Name = entity.Mind.DisplayName,
                    Job = roles != null && roles.TryGetRole(player, out RoleData role) ? role.Name : "",
                    Alive = entity.GetComponent<HumanoidGhostController>() == null,
                    Antagonist = roles != null && roles.IsOperative(player),
                });
            }

            return roster;
        }

        [Server]
        private void PublishOutcome(RoundOutcome outcome) => RpcRoundOutcome(outcome);

        /// <summary>Buffered, so a client that connects later (in the beat or the lobby) still gets the last outcome.</summary>
        [ObserversRpc(BufferLast = true)]
        private void RpcRoundOutcome(RoundOutcome outcome)
        {
            LastOutcome = outcome;
            OutcomeReceived?.Invoke(outcome);
        }

        [Server]
        private async UniTask RunEndBeat(CancellationToken cancellationToken)
        {
            _endBeat.Begin(_endBeatSeconds);
            // An admin's Force End on the ongoing round: the summary still goes out, but the wait is skipped.
            if (_forceEnd)
            {
                _forceEnd = false;
                _endBeat.Skip();
            }

            SyncEndBeat();
            try
            {
                TimeSpan second = TimeSpan.FromSeconds(1);
                // Not running any more means an admin skipped it (Force End), which also ends a held beat.
                while (_endBeat.Running)
                {
                    await UniTask.Delay(second, ignoreTimeScale: true, cancellationToken: cancellationToken);
                    if (_endBeat.Tick())
                        break;

                    SyncEndBeat();
                }
            }
            finally
            {
                _endBeat.Reset();
                SyncEndBeat();
            }
        }

        [Server]
        private void SyncEndBeat()
        {
            _endSecondsLeft.Value = _endBeat.SecondsLeft;
            _endHeld.Value = _endBeat.Held;
        }

        /// <summary>
        /// Admin Force End while the beat runs: the rest of it is skipped, a hold included (the admin chose to end
        /// the round now), and the round goes on to Stopped.
        /// </summary>
        [Server]
        private bool SkipEndBeat(string ckey)
        {
            if (!_endBeat.Skip())
                return false;

            SyncEndBeat();
            string notice = $"{ckey} ended the round-end summary early.";
            Log.Information(this, notice, Logs.ServerOnly);
            if (SubSystems.TryGet(out CommsSubSystem comms))
                comms.PostOocSystem(OocChannel.Admin, notice);
            return true;
        }

        /// <summary>
        /// Admin Force End while the round is ongoing: the stop of an admin's Stop (map-editor save prompt included),
        /// whose summary beat is then skipped. The flag is dropped again when the stop only opened that prompt, so a
        /// later timer end keeps its full beat.
        /// </summary>
        [Server]
        private void ForceEndOngoingRound(NetworkConnection sender)
        {
            _forceEnd = true;
            RequestPlayerRoundStop(sender);
            // A started end holds its outcome until Ending begins; an unanswered prompt leaves the round Ongoing with none.
            if (_pendingOutcome == null && IsOngoing)
                _forceEnd = false;
        }

        /// <summary>Admin hold/resume of the summary beat; the same wedge as holding the countdown.</summary>
        [Server]
        private void SetEndHeld(bool held, string ckey)
        {
            if (!_endBeat.SetHeld(held))
                return;

            SyncEndBeat();
            string notice = held
                ? $"{ckey} is holding the round-end summary."
                : $"{ckey} resumed the round-end summary.";
            Log.Information(this, notice, Logs.ServerOnly);
            if (SubSystems.TryGet(out CommsSubSystem comms))
                comms.PostOocSystem(OocChannel.Admin, notice);
        }
    }
}
