using System;
using System.Collections.Generic;
using System.Linq;
using SS3D.Data.Generated;

namespace SS3D.Systems.Cargo.Mail
{
    /// <summary>
    /// What is in a letter (/tg/ <c>mail.dm</c> <c>generic_goodies</c> and each job's <c>mail_goodies</c>, with its weights): what
    /// anybody gets, and what the job adds. Only what the game has is listed.
    /// </summary>
    public static class MailGoodies
    {
        private static readonly Goody[] Anybody =
        {
            new(25, Items.SpaceCash),
            new(10, Items.SodaCanCola, Items.SodaCanBeepsSoda, Items.SodaCanBeepyLime, Items.SodaCanDukePurpleTea, Items.SodaCanTonic, Items.SpaceBeer),
            new(5, Items.Chips, Items.ChocolateBar, Items.SpaceTwinkie, Items.FourNoRaisins),
            new(5, Items.DonkPocket),
        };

        private static readonly Dictionary<string, Goody[]> ByJob = new()
        {
            ["Assistant"] = new Goody[] { new(10, Items.DonkPocket), new(10, Items.FacewearGasMask), new(7, Items.GloveYellow), new(1, Items.Crowbar) },
            ["Bartender"] = new Goody[] { new(10, Items.PlasmaSheet) },
            ["Captain"] = new Goody[] { new(20, Items.Cigar) },
            ["Doctor"] = new Goody[]
            {
                new(15, Items.HealthScanner), new(5, Items.HumanHeart, Items.HumanLiver, Items.HumanLungLeft, Items.HumanLungRight, Items.HumanStomach),
            },
            ["Engineer"] = new Goody[] { new(20, Items.LightBoxMixed), new(10, Items.LightReplacer), new(8, Items.Wrench) },
            ["Janitor"] = new Goody[] { new(30, Items.CleanerGrenade), new(20, Items.LightBoxMixed), new(10, Items.LightReplacer) },
            ["Quartermaster"] = new Goody[] { new(3, Items.CircuitBoardEmitter) },
        };

        /// <summary>What a bill in the post is worth, and how often (/tg/ <c>money_medium</c>).</summary>
        private static readonly (int Weight, int Credits)[] Bills = { (25, 100), (15, 200), (10, 50), (5, 500), (1, 1000) };

        /// <summary>The id of a thing for somebody with this job.</summary>
        /// <param name="roll">A number from 0 up to but not including the one it is given.</param>
        public static string Draw(string job, Func<int, int> roll)
        {
            IEnumerable<Goody> all = ByJob.TryGetValue(job ?? string.Empty, out Goody[] own) ? Anybody.Concat(own) : Anybody;
            Goody drawn = Pick(all.ToArray(), goody => goody.Weight, roll);
            return drawn.Items[roll(drawn.Items.Length)];
        }

        public static int DrawBill(Func<int, int> roll) => Pick(Bills, bill => bill.Weight, roll).Credits;

        private static T Pick<T>(IReadOnlyList<T> all, Func<T, int> weightOf, Func<int, int> roll)
        {
            int at = roll(all.Sum(weightOf));
            foreach (T each in all)
            {
                at -= weightOf(each);
                if (at < 0)
                {
                    return each;
                }
            }

            return all[^1];
        }

        /// <summary>One line of a list: a thing, or any of a few alike.</summary>
        private readonly struct Goody
        {
            public Goody(int weight, params string[] items)
            {
                Weight = weight;
                Items = items;
            }

            public int Weight { get; }

            public string[] Items { get; }
        }
    }
}
