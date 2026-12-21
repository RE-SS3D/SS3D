using System.Reflection;
using System.Threading;
using Cysharp.Threading.Tasks;
using NUnit.Framework;
using SS3D.Core;
using SS3D.Core.Behaviours;

namespace SS3D.Tests.EditMode
{
    /// <summary>
    /// <see cref="SubSystems.WaitForRegistered{T}"/> and <see cref="SubSystems.WhenRegistered{T}(CancellationToken, System.Action{T})"/>
    /// (contributor-scale debt E3, E-24): answered at once or on registration, each once, and gone when cancelled or when
    /// the session ends.
    /// </summary>
    public sealed class SubSystemsWaitTests
    {
        private sealed class Probe : ISubSystem { }

        private sealed class Other : ISubSystem { }

        private Probe _probe;

        [SetUp]
        public void SetUp()
        {
            CancelWaits();
            _probe = new Probe();
        }

        [TearDown]
        public void TearDown()
        {
            SubSystems.Unregister(_probe);
            CancelWaits();
        }

        [Test]
        public void WaitForRegistered_AnswersAtOnce_WhenAlreadyRegistered()
        {
            SubSystems.Register(_probe);

            UniTask<Probe> wait = SubSystems.WaitForRegistered<Probe>(CancellationToken.None);

            Assert.AreEqual(UniTaskStatus.Succeeded, wait.Status);
            Assert.AreSame(_probe, wait.GetAwaiter().GetResult());
            Assert.AreEqual(0, SubSystems.PendingWaitCount);
        }

        [Test]
        public void WaitForRegistered_AnswersOnRegistration_AndOnlyForItsType()
        {
            UniTask<Probe> wait = SubSystems.WaitForRegistered<Probe>(CancellationToken.None);
            SubSystems.Register(new Other());
            Assert.AreEqual(UniTaskStatus.Pending, wait.Status);

            SubSystems.Register(_probe);

            Assert.AreEqual(UniTaskStatus.Succeeded, wait.Status);
            Assert.AreSame(_probe, wait.GetAwaiter().GetResult());
            Assert.AreEqual(0, SubSystems.PendingWaitCount);
        }

        [Test]
        public void WaitForRegistered_IsCancelledAndForgotten_WithItsToken()
        {
            using CancellationTokenSource cancellation = new();
            UniTask<Probe> wait = SubSystems.WaitForRegistered<Probe>(cancellation.Token);

            cancellation.Cancel();

            Assert.AreEqual(UniTaskStatus.Canceled, wait.Status);
            Assert.AreEqual(0, SubSystems.PendingWaitCount);
        }

        [Test]
        public void WhenRegistered_CallsBackOnce_EvenWhenTheTypeRegistersAgain()
        {
            int calls = 0;
            SubSystems.WhenRegistered<Probe>(CancellationToken.None, _ => calls++);

            SubSystems.Register(_probe);
            SubSystems.Unregister(_probe);
            SubSystems.Register(_probe);

            Assert.AreEqual(1, calls);
        }

        [Test]
        public void WhenRegistered_NeverCallsBack_OnceCancelled()
        {
            int calls = 0;
            using CancellationTokenSource owner = new();
            SubSystems.WhenRegistered<Probe>(owner.Token, _ => calls++);

            owner.Cancel();
            SubSystems.Register(_probe);

            Assert.AreEqual(0, calls);
            Assert.AreEqual(0, SubSystems.PendingWaitCount);
        }

        [Test]
        public void SessionReset_CancelsPendingWaits_AndCountsThem()
        {
            int calls = 0;
            UniTask<Probe> wait = SubSystems.WaitForRegistered<Probe>(CancellationToken.None);
            SubSystems.WhenRegistered<Probe>(CancellationToken.None, _ => calls++);

            Assert.AreEqual(2, CancelWaits());
            SubSystems.Register(_probe);

            Assert.AreEqual(UniTaskStatus.Canceled, wait.Status);
            Assert.AreEqual(0, calls);
        }

        /// <summary>The session reset (<c>[SessionReset(Session, Clears)]</c>), without running every other reset.</summary>
        private static int CancelWaits() =>
            (int)typeof(SubSystems).GetMethod("CancelWaits", BindingFlags.NonPublic | BindingFlags.Static).Invoke(null, null);
    }
}
