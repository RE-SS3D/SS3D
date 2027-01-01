using System;
using System.Collections.Generic;

namespace SS3D.Systems.Votes
{
    public enum VoteKind
    {
        Restart,
        Map,
    }

    /// <summary>One running vote: what can be chosen, and each player's last choice.</summary>
    public sealed class Ballot
    {
        private readonly Dictionary<string, int> _choices = new();

        public Ballot(VoteKind kind, IReadOnlyList<string> options, int round, double endsAt)
        {
            Kind = kind;
            Options = options;
            Round = round;
            EndsAt = endsAt;
        }

        public VoteKind Kind { get; }

        public IReadOnlyList<string> Options { get; }

        /// <summary>The round it started in.</summary>
        public int Round { get; }

        public double EndsAt { get; }

        public bool WasReminded { get; set; }

        /// <summary>A second vote replaces the first.</summary>
        public void Cast(string ckey, int option) => _choices[ckey] = option;

        /// <summary>
        /// Votes for each option, of the players in <paramref name="connected"/> only: someone who votes, leaves and comes
        /// back under another name has one vote.
        /// </summary>
        public int[] Count(IEnumerable<string> connected)
        {
            int[] votes = new int[Options.Count];
            foreach (string ckey in new HashSet<string>(connected))
            {
                if (_choices.TryGetValue(ckey, out int option))
                {
                    votes[option]++;
                }
            }

            return votes;
        }

        /// <summary>The option <paramref name="text"/> means, its number or its name; -1 for neither.</summary>
        public int OptionOf(string text)
        {
            if (int.TryParse(text, out int number))
            {
                return number >= 1 && number <= Options.Count ? number - 1 : -1;
            }

            for (int i = 0; i < Options.Count; i++)
            {
                if (string.Equals(Options[i], text, StringComparison.OrdinalIgnoreCase))
                {
                    return i;
                }
            }

            return -1;
        }
    }
}
