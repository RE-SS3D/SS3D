using NUnit.Framework;
using SS3D.Core;

namespace SS3D.Tests.EditMode
{
    /// <summary>A tile batch over frames stays open until every scope closes; electricity waits on it to rebuild once.</summary>
    public sealed class TileMutationBatchTests
    {
        [SetUp]
        [TearDown]
        public void Reset() =>
            typeof(TileMutationBatch).GetMethod("ResetForNewSession",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static).Invoke(null, null);

        [Test]
        public void NestedScopes_StayOpenUntilBothClose_AndDisposingTwiceReleasesOnce()
        {
            TileMutationBatch.Scope first = TileMutationBatch.Begin("blast demolition");
            TileMutationBatch.Scope second = TileMutationBatch.Begin("blast demolition");
            second.Dispose();
            second.Dispose();
            Assert.IsTrue(TileMutationBatch.IsOpen);

            first.Dispose();
            Assert.IsFalse(TileMutationBatch.IsOpen);
        }
    }
}
