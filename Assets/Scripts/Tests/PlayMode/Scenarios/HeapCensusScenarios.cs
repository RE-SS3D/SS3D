using System.Collections;
using NUnit.Framework;
using SS3D.Systems.PlayerControl;
using UnityEngine;
using UnityEngine.TestTools;

namespace SS3D.Tests
{
    // Guards: the leak census a tripped client sends (HeapCensus.TakeLive, logging.md ClientHeap) runs on a live round without throwing, finds the game's collections, UI documents and Unity objects, and stays a hitch of seconds, not a freeze · Not cheaper because: it walks the live scene, UI documents and the game assemblies' statics, which EditMode doesn't have
    [Category(TestCategories.Scenarios)]
    public class HeapCensusScenarios : ScenarioFixture
    {
        private const double MaxCensusMs = 5000;

        [UnityTest]
        public IEnumerator Census_OfALiveRound_CountsTheGame_InSeconds()
        {
            yield return null;
            HeapCensus census = HeapCensus.TakeLive();
            Debug.Log($"[Scenario] census {census.Milliseconds:F0} ms over {census.ObjectsVisited} objects, truncated {census.Truncated}: {census.Top(30)}");

            Assert.Less(census.Milliseconds, MaxCensusMs, "one census is a hitch, not a freeze");
            Assert.IsFalse(census.Truncated, "a round's objects fit under the cap");
            Assert.That(census.Counts.Keys, Has.Some.StartsWith("Unity GameObject"), "Unity objects are counted by type");
            Assert.That(census.Counts.Keys, Has.Some.StartsWith("UIDocument "), "the UI documents' elements are counted");
            Assert.That(census.Counts.Keys, Has.Some.StartsWith("PlayerSubSystem."), "the game's own fields are counted");
        }
    }
}
