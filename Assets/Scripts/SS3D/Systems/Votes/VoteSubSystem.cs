using System;
using System.Collections.Generic;
using System.Linq;
using FishNet;
using SS3D.Attributes;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Data.Persistence;
using SS3D.Logging;
using SS3D.Permissions;
using SS3D.Systems.Comms;
using SS3D.Systems.Persistence;
using SS3D.Systems.PlayerControl;
using SS3D.Systems.Rounds;
using UnityEngine;

namespace SS3D.Systems.Votes
{
    /// <summary>
    /// Player votes (round-config.md §7a): <c>/vote</c> in chat restarts the round or picks the next map, one vote at a time.
    /// Process-wide and not networked: a client only knows the word, and the server holds the vote and answers in OOC.
    /// </summary>
    public sealed class VoteSubSystem : SubSystem, ISessionScoped, IChatCommand
    {
        private const string Help = "/vote restart or /vote map starts a vote.";

        private static readonly string[] YesNo = { "Yes", "No" };

        private readonly OocRateLimiter _rateLimiter = new();
        private readonly List<MapListing> _maps = new();
        private Ballot _ballot;
        private double _nextAt;
        private bool? _isOff;
        private int? _mapDecidedIn;
        private float _seconds = VoteRules.VoteSeconds;

        string IChatCommand.Word => "vote";

        StateScope ISessionScoped.Scope => StateScope.Session;

        ResetExpect ISessionScoped.Expect => ResetExpect.Empty;

        /// <summary>Server: votes are off. They start off on the sandbox server (sandbox-server.md §10).</summary>
        public bool IsOff => _isOff ?? SandboxProfile.RequestedOnCommandLine;

        /// <summary>Server: the vote that is running, or null.</summary>
        public Ballot Running => _ballot;

        protected override void OnAwake()
        {
            base.OnAwake();
            SessionScope.Register(this);
            SceneRegistry<IChatCommand>.Register(this);
        }

        protected override void OnDestroyed()
        {
            SceneRegistry<IChatCommand>.Unregister(this);
            SessionScope.Unregister(this);
            base.OnDestroyed();
        }

        /// <summary><see cref="Update"/> let go when the server stopped, frames before this.</summary>
        int ISessionScoped.ResetScopedState()
        {
            int held = _ballot != null ? 1 : 0;
            Forget();
            return held;
        }

        /// <summary>Server: a player typed <c>/vote …</c>.</summary>
        string IChatCommand.Perform(string ckey, ServerRoleTypes role, string text)
        {
            if (PeerGuard.RefuseOnClient(this)) return null;
            if (!_rateLimiter.TryConsume(ckey, Time.unscaledTime))
            {
                return "You are typing commands too quickly.";
            }

            switch (text.ToLowerInvariant())
            {
                case "restart":
                    return Open(VoteKind.Restart, ckey, role);
                case "map":
                    return Open(VoteKind.Map, ckey, role);
            }

            if (_ballot == null)
            {
                return IsOff ? "Votes are off on this server." : $"No vote is running. {Help}";
            }

            int option = _ballot.OptionOf(text);
            if (option < 0)
            {
                return $"{Question(_ballot.Kind)} {OptionList()}. {Math.Ceiling(_ballot.EndsAt - Time.unscaledTimeAsDouble)} seconds left.";
            }

            _ballot.Cast(ckey, option);
            return $"You voted {_ballot.Options[option]}. You can change it until the vote ends.";
        }

        /// <summary>Server: ends the running vote with no result; false when there is none.</summary>
        public bool Cancel()
        {
            if (_ballot == null)
            {
                return false;
            }

            _ballot = null;
            Tell("An admin has cancelled the vote.");
            return true;
        }

        /// <summary>Server: whether players may start votes, until the server stops. Turning them off cancels a running one.</summary>
        public void SetOff(bool isOff)
        {
            _isOff = isOff;
            if (isOff)
            {
                Cancel();
            }
        }

        private string Open(VoteKind kind, string ckey, ServerRoleTypes role)
        {
            if (!SubSystems.TryGet(out RoundSubSystem rounds) || !SubSystems.TryGet(out ServerSettingsService settings))
            {
                return "Votes aren't ready yet.";
            }

            List<MapListing> stations = kind != VoteKind.Map ? new List<MapListing>()
                : SubSystems.Get<PersistenceSubSystem>().ListStationMaps().Where(map => map.Class == MapClass.Station).ToList();
            double now = Time.unscaledTimeAsDouble;
            string refusal = VoteRules.Refusal(new VoteRequest
            {
                Kind = kind,
                Role = role,
                IsOff = IsOff,
                IsRunning = _ballot != null,
                SecondsToWait = _nextAt - now,
                IsRoundOngoing = rounds.CurrentRoundState == RoundState.Ongoing,
                Maps = stations.Count,
                IsMapDecided = _mapDecidedIn == rounds.RoundId,
                IsLastRound = rounds.RestartsBeforeNextRound,
            });
            if (refusal != null)
            {
                return refusal;
            }

            _maps.Clear();
            _maps.AddRange(stations);
            _ballot = new Ballot(kind, kind == VoteKind.Map ? _maps.ConvertAll(map => map.Label) : YesNo, rounds.RoundId, now + _seconds);
            _nextAt = now + VoteRules.SecondsBetween;
            Tell($"{ckey} started a vote: {Question(kind)} You have {_seconds:0} seconds.");
            Tell($"To vote, type {OptionList()}.");
            return "Your vote has started. You haven't voted yet.";
        }

        private void Update()
        {
            if (!InstanceFinder.IsServerStarted)
            {
                Forget();
                return;
            }

            if (_ballot == null || !SubSystems.TryGet(out RoundSubSystem rounds) || !SubSystems.TryGet(out PlayerSubSystem players))
            {
                return;
            }

            if (_ballot.Kind == VoteKind.Restart && (rounds.CurrentRoundState != RoundState.Ongoing || rounds.RoundId != _ballot.Round))
            {
                _ballot = null;
                Tell("The vote to restart was dropped: the round is over.");
                return;
            }

            // Started before the last round began, it would end in it.
            if (_ballot.Kind == VoteKind.Map && rounds.RestartsBeforeNextRound)
            {
                _ballot = null;
                Tell("The map vote was dropped: the server restarts before the next round.");
                return;
            }

            double left = _ballot.EndsAt - Time.unscaledTimeAsDouble;
            if (left > 0)
            {
                if (left <= VoteRules.ReminderSeconds && !_ballot.WasReminded && _seconds > VoteRules.ReminderSeconds)
                {
                    _ballot.WasReminded = true;
                    Tell($"{VoteRules.ReminderSeconds:0} seconds left to vote. {Question(_ballot.Kind)} Type {OptionList()}.");
                }

                return;
            }

            Ballot ended = _ballot;
            _ballot = null;
            string[] connected = players.OnlinePlayers.Select(player => player.Ckey).ToArray();
            if (ended.Kind == VoteKind.Restart)
            {
                FinishRestart(ended.Count(connected)[0], connected, rounds);
            }
            else
            {
                FinishMap(ended, connected, rounds.RoundId);
            }
        }

        private static void FinishRestart(int yes, string[] connected, RoundSubSystem rounds)
        {
            if (PeerGuard.RefuseOnClient(typeof(VoteSubSystem))) return;
            string count = $"{yes} of {connected.Length} said yes";
            if (!VoteRules.RestartPasses(yes, connected.Length))
            {
                Tell($"The round goes on: {count}, and it takes more than half.");
                return;
            }

            if (SubSystems.TryGet(out PermissionSubSystem permissions)
                && connected.Any(ckey => permissions.IsAtLeast(ckey, ServerRoleTypes.Administrator)))
            {
                Tell($"The vote to restart passed ({count}). An admin is online, so it is up to them.");
                Tell($"The players voted to restart ({count}). Nothing happens unless you end the round.", OocChannel.Admin);
                return;
            }

            Tell($"The vote to restart passed ({count}). The round is ending.");
            rounds.RequestRoundEnd(new RoundEndRequest(RoundEndTrigger.Admin, reason: "The players voted to restart."));
        }

        private void FinishMap(Ballot ended, string[] connected, int round)
        {
            if (PeerGuard.RefuseOnClient(this)) return;
            ServerSettingsService settings = SubSystems.Get<ServerSettingsService>();
            string current = settings.EnsureMap();
            int[] votes = ended.Count(connected);
            int winner = VoteRules.MapWinner(votes, _maps.FindIndex(map => map.Name == current), count => UnityEngine.Random.Range(0, count));
            if (winner < 0 || !settings.ServerSetVotedMap(_maps[winner].Name))
            {
                Tell($"The next map stays {StationMaps.Title(current)}: {(winner < 0 ? "nobody voted" : ended.Options[winner] + " is gone")}.");
                return;
            }

            _mapDecidedIn = round;
            Tell($"The next map is {ended.Options[winner]}, with {votes[winner]} vote{(votes[winner] == 1 ? string.Empty : "s")}.");
        }

        private static string Question(VoteKind kind) => kind == VoteKind.Restart ? "Restart the round?" : "Which map is next?";

        /// <summary>"/vote yes or /vote no"; "/vote 1 (Firststation) or /vote 2 (Classic MiniStation)".</summary>
        private string OptionList() => _ballot.Kind == VoteKind.Restart
            ? "/vote yes or /vote no"
            : string.Join(" or ", _ballot.Options.Select((name, i) => $"/vote {i + 1} ({name})"));

        private void Forget()
        {
            _ballot = null;
            _nextAt = 0;
            _isOff = null;
            _mapDecidedIn = null;
            _seconds = VoteRules.VoteSeconds;
        }

        private static void Tell(string text, OocChannel channel = OocChannel.Ooc)
        {
            Log.Information(typeof(VoteSubSystem), "{line}", Logs.ServerOnly, text);
            if (SubSystems.TryGet(out CommsSubSystem comms))
            {
                comms.PostOocSystem(channel, text);
            }
        }

#if UNITY_EDITOR
        /// <summary>Tests and films only: shorter votes, with no wait between them.</summary>
        public void SetTimesForTesting(float voteSeconds)
        {
            _seconds = voteSeconds;
            _nextAt = 0;
        }
#endif
    }
}
