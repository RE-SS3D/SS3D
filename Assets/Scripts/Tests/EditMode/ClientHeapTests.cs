using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SS3D.Systems.PlayerControl;

namespace SS3D.Tests.EditMode
{
    /// <summary>The leak tripwire on heaps from the 2026-12 playtests, and the heap census on a small object graph.</summary>
    public sealed class ClientHeapTests
    {
        // ClientHealth heapMb, one a minute, from the 2026-12-16 server log.
        private static readonly float[] GoatLeaking = { 349, 319, 413, 266, 384, 279, 343, 841, 1023, 1333, 1422, 1790 };
        private static readonly float[] JohnHealthy = { 163, 151, 139, 149, 176, 193, 228, 225, 237, 245, 279, 344, 365, 239, 253 };

        private sealed class Leaky
        {
            public readonly List<string> Lines = new();
            public readonly HashSet<int> Seen = new();
            public readonly Inner Held = new();
            public Leaky Loop;
            public event Action Changed;

            public void Subscribe(int handlers)
            {
                for (int i = 0; i < handlers; i++)
                {
                    Changed += () => { };
                }
            }
        }

        private sealed class Inner
        {
            public readonly Dictionary<int, string> Cache = new();
        }

        private static class Statics
        {
            public static readonly Queue<int> Pending = new();
        }

        [Test]
        public void Tripwire_TripsOnGoatsLeak_AtItsThirdMinute_Once()
        {
            HeapTripwire tripwire = new();
            int tripped = -1;
            for (int i = 0; i < GoatLeaking.Length; i++)
            {
                if (tripwire.Feed(GoatLeaking[i], out string reason))
                {
                    Assert.AreEqual(-1, tripped, "it trips once");
                    StringAssert.Contains("floor rose", reason);
                    tripped = i;
                }
            }

            Assert.AreEqual(9, tripped, "the third minute after the jump (841, 1023, 1333 over 279)");
        }

        [Test]
        public void Tripwire_LeavesAHealthyClientAlone()
        {
            HeapTripwire tripwire = new();
            Assert.IsFalse(JohnHealthy.Any(heap => tripwire.Feed(heap, out _)), "a heap the GC gets back does not trip");
        }

        [Test]
        public void Tripwire_TripsOverTheAlertHeap_WithoutHistory()
        {
            HeapTripwire tripwire = new();
            Assert.IsTrue(tripwire.Feed(HeapTripwire.AlertMb, out string reason));
            StringAssert.Contains("over", reason);
            tripwire.Reset();
            Assert.IsFalse(tripwire.Tripped, "a new session starts untripped");
        }

        [Test]
        public void Census_CountsCollectionsHandlersAndStatics_ByField()
        {
            Leaky leaky = new();
            leaky.Lines.AddRange(new[] { "a", "b" });
            leaky.Seen.Add(1);
            leaky.Held.Cache[1] = "x";
            leaky.Loop = leaky;
            leaky.Subscribe(3);
            Statics.Pending.Enqueue(1);

            HeapCensus census = HeapCensus.Of(new object[] { leaky }, new[] { typeof(Statics) }, IsTestType);

            Assert.AreEqual(2, census.Counts["Leaky.Lines"]);
            Assert.AreEqual(1, census.Counts["Leaky.Seen"], "a HashSet, which is not an ICollection, still counts");
            Assert.AreEqual(1, census.Counts["Inner.Cache"], "the walk goes into the plain objects a root holds");
            Assert.AreEqual(3, census.Counts["Leaky.Changed handlers"]);
            Assert.AreEqual(1, census.Counts["Statics.Pending"]);
            Assert.AreEqual(2, census.ObjectsVisited, "the root and its Inner, once each despite the loop back to itself");
        }

        [Test]
        public void Growth_PutsWhatGrewMostFirst()
        {
            Leaky leaky = new();
            leaky.Seen.Add(1);
            HeapCensus before = HeapCensus.Of(new object[] { leaky }, Type.EmptyTypes, IsTestType);

            leaky.Lines.AddRange(Enumerable.Repeat("line", 500));
            leaky.Seen.Add(2);
            HeapCensus after = HeapCensus.Of(new object[] { leaky }, Type.EmptyTypes, IsTestType);

            string growth = HeapCensus.Growth(before, after, 5);
            StringAssert.StartsWith("Leaky.Lines +500 (0->500)", growth);
            StringAssert.Contains("Leaky.Seen +1 (1->2)", growth);
            StringAssert.DoesNotContain("Cache", growth, "what didn't grow is left out");
        }

        private static bool IsTestType(Type type) => type.DeclaringType == typeof(ClientHeapTests);
    }
}
