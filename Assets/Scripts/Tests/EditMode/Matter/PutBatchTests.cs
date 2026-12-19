using NUnit.Framework;
using SS3D.Systems.Substances;

namespace SS3D.Tests.EditMode.Matter
{
    /// <summary>A container's BatchPut bookkeeping: only the last scope to close reports, with what happened in any of them.</summary>
    public sealed class PutBatchTests
    {
        [Test]
        public void NestedScopesReportOnceWhenTheLastCloses()
        {
            var batch = new PutBatch();

            Assert.That(batch.Open(), Is.True);
            Assert.That(batch.Open(), Is.False);
            batch.MarkPut();

            Assert.That(batch.Close(out _, out _), Is.False);
            Assert.That(batch.IsOpen, Is.True);

            Assert.That(batch.Close(out bool changed, out bool put), Is.True);
            Assert.That(changed, Is.True);
            Assert.That(put, Is.True);
            Assert.That(batch.IsOpen, Is.False);
        }

        [Test]
        public void ATakeChangesWithoutAPut()
        {
            var batch = new PutBatch();
            batch.Open();
            batch.MarkTaken();

            Assert.That(batch.Close(out bool changed, out bool put), Is.True);
            Assert.That(changed, Is.True);
            Assert.That(put, Is.False);
        }

        [Test]
        public void ItStartsCleanAfterClosing()
        {
            var batch = new PutBatch();
            batch.Open();
            batch.MarkPut();
            batch.Close(out _, out _);

            batch.Open();
            Assert.That(batch.Close(out bool changed, out bool put), Is.True);
            Assert.That(changed, Is.False);
            Assert.That(put, Is.False);
        }

        [Test]
        public void AnUnopenedCloseDoesNothing()
        {
            var batch = new PutBatch();

            Assert.That(batch.Close(out bool changed, out bool put), Is.False);
            Assert.That(changed, Is.False);
            Assert.That(put, Is.False);
            Assert.That(batch.IsOpen, Is.False);
        }
    }
}
