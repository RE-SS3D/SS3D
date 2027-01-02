using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Logging;
using SS3D.Systems.Comms;
using SS3D.Systems.Entities;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Gamemodes;
using SS3D.Systems.Roles;
using SS3D.Systems.Rounds.Events;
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
        private readonly UnattendedHold _unattendedEndBeat = new();
        /// <summary>Beat length for the next round end; only automation changes it (<c>SetEndBeatSecondsForTesting</c>).</summary>
        private int _endBeatSeconds = RoundEndBeat.Seconds;
        private RoundOutcome _pendingOutcome;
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
        public void FallBackToExtended(string notice)
        {
            if (this.RefuseOnClient()) return;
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
        public void RequestRoundEnd(RoundEndRequest request)
        {
            if (this.RefuseOnClient()) return;
            if (!IsOngoing || _pendingOutcome != null)
                return;

            _pendingOutcome = BuildOutcome(request);
            if (request.StationDestroyed)
                AnnounceDetonation();

            RequestRoundStateChange(new ChangeRoundStateMessage(false));
        }

        /// <summary>Station destroyed (Decision 19): a station-wide announcement and a white-out on every client.</summary>
        private void AnnounceDetonation()
        {
            if (this.RefuseOnClient()) return;
            if (SubSystems.TryGet(out CommsSubSystem comms))
                comms.SendAnnouncement(DetonationAnnouncement);
            RpcStationDetonated();
        }

        public const string DetonationAnnouncement = "The station's nuclear device has detonated.";

        /// <summary>Clients only (host included); a dedicated server has nothing to show.</summary>
        [ObserversRpc]
        private void RpcStationDetonated() => StationDetonationPresentation.Play();

        private RoundOutcome BuildOutcome(RoundEndRequest request)
        {
            if (this.RefuseOnClient()) return null;
            bool hasGamemodes = SubSystems.TryGet(out GamemodeSubSystem gamemodes);
            // A timer or admin end takes the mode's winner (Nuke Ops: who holds the disk) at this instant.
            if (hasGamemodes)
                request = gamemodes.ResolveEnd(request);

            string mode = hasGamemodes ? gamemodes.CurrentGamemodeName : "";
            // Objectives resolve here, at the trigger instant, like everything else on the outcome.
            IEnumerable<RoundOutcomeObjective> objectives = hasGamemodes ? gamemodes.ResolveObjectives(request) : null;
            RoundOutcome outcome = RoundOutcomeBuilder.Build(request, _roundId.Value, Settings.Mode, RoundEndSupport.ModeDisplayName(mode),
                _stationName.Value, RoundSeconds, RoundEndSupport.CollectRoster(), "Operatives", objectives);
            outcome.ServerRestarts = Lifetime.ReachesLimitThisRound;
            new RoundOutcomeBuilt(outcome).Invoke(this);
            return outcome;
        }

        /// <summary>Buffered, so a client that connects later (in the beat or the lobby) still gets the last outcome.</summary>
        [ObserversRpc(BufferLast = true)]
        private void RpcRoundOutcome(RoundOutcome outcome)
        {
            LastOutcome = outcome;
            OutcomeReceived?.Invoke(outcome);
        }

        private async UniTask RunEndBeat(CancellationToken cancellationToken)
        {
            _endBeat.Begin(_endBeatSeconds);
            SyncEndBeat();
            try
            {
                TimeSpan second = TimeSpan.FromSeconds(1);
                while (_endBeat.Running)
                {
                    await UniTask.Delay(second, ignoreTimeScale: true, cancellationToken: cancellationToken);
                    if (_unattendedEndBeat.Tick(_endBeat.Held, _endBeat.Held && UnattendedHold.IsAdminOnline()))
                        SetEndHeld(false, $"The round-end summary resumed: {UnattendedHold.Reason}.");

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

        private void SyncEndBeat()
        {
            if (this.RefuseOnClient()) return;
            _endSecondsLeft.Value = _endBeat.SecondsLeft;
            _endHeld.Value = _endBeat.Held;
        }

        /// <summary>Admin Force End while the beat runs: the rest of it is skipped, a hold included.</summary>
        private bool SkipEndBeat(string ckey)
        {
            if (this.RefuseOnClient()) return false;
            if (!_endBeat.Skip())
                return false;

            SyncEndBeat();
            RoundEndSupport.NoticeAdmins(this, $"{ckey} ended the round-end summary early.");
            return true;
        }

        /// <summary>Admin Force End on an ongoing round: Stop, then the beat is skipped (dropped if a save prompt keeps it Ongoing).</summary>
        private void ForceEndOngoingRound(FishNet.Connection.NetworkConnection sender)
        {
            if (this.RefuseOnClient()) return;
            _endBeat.SkipNext = true;
            RequestPlayerRoundStop(sender);
            _endBeat.SkipNext &= _pendingOutcome != null || !IsOngoing;
        }

        /// <summary>Holds or resumes the summary beat, telling the admins <paramref name="notice"/>; the same wedge as holding the countdown.</summary>
        private void SetEndHeld(bool held, string notice)
        {
            if (this.RefuseOnClient()) return;
            if (!_endBeat.SetHeld(held))
                return;

            SyncEndBeat();
            RoundEndSupport.NoticeAdmins(this, notice);
        }
    }
}
