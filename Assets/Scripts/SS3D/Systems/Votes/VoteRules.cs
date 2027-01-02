using System;
using System.Collections.Generic;
using System.Linq;
using SS3D.Permissions;

namespace SS3D.Systems.Votes
{
    /// <summary>What a request to start a vote is judged on.</summary>
    public struct VoteRequest
    {
        public VoteKind Kind;
        public ServerRoleTypes Role;
        public bool IsOff;
        public bool IsRunning;

        /// <summary>Until the next vote may start; 0 or less when it may.</summary>
        public double SecondsToWait;

        public bool IsRoundOngoing;
        public int Maps;

        /// <summary>A map vote already picked the map after this round.</summary>
        public bool IsMapDecided;

        /// <summary>The server restarts before another round, and a new one starts on its own map.</summary>
        public bool IsLastRound;
    }

    /// <summary>The rules of votes (round-config.md §7a), with /tg/station's numbers.</summary>
    public static class VoteRules
    {
        public const float VoteSeconds = 60f;

        /// <summary>From one start to the next.</summary>
        public const float SecondsBetween = 600f;

        /// <summary>Everyone is reminded once with this long to go.</summary>
        public const float ReminderSeconds = 15f;

        /// <summary>Why the vote can't start, or null when it can. An administrator needn't wait for the last one.</summary>
        public static string Refusal(VoteRequest request)
        {
            if (request.IsOff)
            {
                return "Votes are off on this server.";
            }

            if (request.Role == ServerRoleTypes.Restricted)
            {
                return "You can't start a vote.";
            }

            if (request.IsRunning)
            {
                return "A vote is already running.";
            }

            if (request.Kind == VoteKind.Restart && !request.IsRoundOngoing)
            {
                return "No round is running.";
            }

            if (request.Kind == VoteKind.Map && request.IsLastRound)
            {
                return "The server restarts before the next round, so there is no next map to pick.";
            }

            if (request.Kind == VoteKind.Map && request.IsMapDecided)
            {
                return "The next map is already voted.";
            }

            if (request.Kind == VoteKind.Map && request.Maps < 2)
            {
                return "There is only one station to play.";
            }

            if (request.SecondsToWait > 0 && request.Role < ServerRoleTypes.Administrator)
            {
                int minutes = (int)Math.Ceiling(request.SecondsToWait / 60);
                return $"The next vote can start in {minutes} minute{(minutes == 1 ? string.Empty : "s")}.";
            }

            return null;
        }

        /// <summary>More than half of everyone connected must say yes: not voting counts as no, and a tie changes nothing.</summary>
        public static bool RestartPasses(int yes, int connected) => yes * 2 > connected;

        /// <summary>The winning option, or -1 when nobody voted. A tie goes to the current map if it is in it, else to chance.</summary>
        /// <param name="current">The option that is the current map, or -1.</param>
        /// <param name="pick">Any number from 0 up to but not including its argument.</param>
        public static int MapWinner(IReadOnlyList<int> votes, int current, Func<int, int> pick)
        {
            int most = votes.Count == 0 ? 0 : votes.Max();
            if (most == 0)
            {
                return -1;
            }

            List<int> tied = Enumerable.Range(0, votes.Count).Where(option => votes[option] == most).ToList();
            return tied.Contains(current) ? current : tied[pick(tied.Count)];
        }
    }
}
