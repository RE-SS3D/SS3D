using NUnit.Framework;
using SS3D.Core.Behaviours;
using UnityEngine;

namespace SS3D.Tests.EditMode
{
    /// <summary>A step runs until it says it is done, and again once woken (<see cref="SleepingUpdate"/>).</summary>
    public sealed class SleepingUpdateTests
    {
        private GameObject _owner;

        [TearDown]
        public void TearDown() => Object.DestroyImmediate(_owner);

        [Test]
        public void ItSleepsOnceItsStepIsDone_AndRunsAgainWhenWoken()
        {
            _owner = new GameObject("Sleeper");
            int left = 2;
            int steps = 0;
            SleepingUpdate update = SleepingUpdate.On(_owner, () =>
            {
                steps++;
                return --left > 0;
            });

            Frame(update);
            Assert.IsTrue(update.enabled, "one step left");
            Frame(update);
            Assert.IsFalse(update.enabled, "done");

            left = 1;
            update.Wake();
            Assert.IsTrue(update.enabled, "woken");
            Frame(update);
            Assert.IsFalse(update.enabled);
            Assert.AreEqual(3, steps);
        }

        [Test]
        public void WakingOneWhoseObjectIsGone_DoesNothing()
        {
            _owner = new GameObject("Sleeper");
            SleepingUpdate update = SleepingUpdate.On(_owner, () => true);
            Object.DestroyImmediate(_owner);

            Assert.DoesNotThrow(update.Wake);
        }

        private static void Frame(SleepingUpdate update) =>
            typeof(SleepingUpdate).GetMethod("Update", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).Invoke(update, null);
    }
}
