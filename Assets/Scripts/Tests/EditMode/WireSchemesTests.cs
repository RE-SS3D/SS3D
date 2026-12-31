using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SS3D.Systems.Engineering;

namespace SS3D.Tests.EditMode
{
    // Guards: the wire sets and how a round deals them out (hacking-interface.md, /tg/ wire_color_directory): every machine in a group shares one colouring per round, colours never repeat within a set, the node rows are true shuffles, groups and rounds deal differently, and a blank group falls back to the generic one · Not cheaper because: already the cheapest tier (plain C#, no scene)
    public class WireSchemesTests
    {
        private static readonly WireKind[] Kinds = { WireKind.Airlock, WireKind.Vending, WireKind.Mule };

        [Test]
        public void EachWireSet_HasOneWirePerJob_AndFitsThePanel([ValueSource(nameof(Kinds))] WireKind kind)
        {
            IReadOnlyList<WireSpec> wires = WireSets.For(kind);

            Assert.That(wires.Count, Is.LessThanOrEqualTo(WireSets.MaxWires));
            Assert.That(wires.Select(w => w.Job), Is.Unique);
            Assert.That(wires.Count(w => w.Job == WireJob.Dud), Is.EqualTo(kind == WireKind.Mule ? 0 : 1), "/tg/'s MULEbot has no dud");
            Assert.That(wires.Where(w => w.Job == WireJob.Dud).Select(w => w.Name), Is.All.Empty, "A dud has no name, as in /tg/");
            Assert.That(WireSets.LampLabels(kind).Count, Is.EqualTo(5));
        }

        [Test]
        public void OneGroupInOneRound_SharesOneScheme([ValueSource(nameof(Kinds))] WireKind kind)
        {
            WireScheme first = WireSchemes.Get(kind, "maintenance", 101);
            WireScheme second = WireSchemes.Get(kind, "maintenance", 101);

            Assert.That(second.Colours, Is.EqualTo(first.Colours));
            Assert.That(second.Top, Is.EqualTo(first.Top));
            Assert.That(second.Bottom, Is.EqualTo(first.Bottom));
        }

        [Test]
        public void ASchemesColours_AreAllDifferent_AndItsRowsAreShuffles([ValueSource(nameof(Kinds))] WireKind kind)
        {
            int count = WireSets.For(kind).Count;
            int[] slots = Enumerable.Range(0, count).ToArray();
            for (int round = 0; round < 20; round++)
            {
                WireScheme scheme = WireSchemes.Get(kind, "command", round);

                Assert.That(scheme.Colours.Length, Is.EqualTo(count));
                Assert.That(scheme.Colours, Is.Unique);
                Assert.That(scheme.Top.Select(b => (int)b), Is.EquivalentTo(slots));
                Assert.That(scheme.Bottom.Select(b => (int)b), Is.EquivalentTo(slots));
            }
        }

        [Test]
        public void GroupsAndRounds_DealDifferently()
        {
            string Key(WireScheme s) => string.Join(",", s.Colours);

            HashSet<string> byRound = new(Enumerable.Range(0, 20).Select(r => Key(WireSchemes.Get(WireKind.Airlock, "security", 1000 + r))));
            Assert.That(byRound.Count, Is.GreaterThan(1), "Twenty rounds all dealt the same colours");

            string[] groups = { "maintenance", "command", "security", "engineering", "medbay", "science", "cargo", "service" };
            HashSet<string> byGroup = new(groups.Select(g => Key(WireSchemes.Get(WireKind.Airlock, g, 2000))));
            Assert.That(byGroup.Count, Is.GreaterThan(1), "Every group dealt the same colours");
        }

        [Test]
        public void ABlankGroup_IsTheGenericGroup()
        {
            WireScheme generic = WireSchemes.Get(WireKind.Airlock, WireSchemes.DefaultGroup, 3000);

            Assert.That(WireSchemes.Get(WireKind.Airlock, string.Empty, 3000).Colours, Is.EqualTo(generic.Colours));
            Assert.That(WireSchemes.Get(WireKind.Airlock, null, 3000).Colours, Is.EqualTo(generic.Colours));
        }
    }
}
