using NUnit.Framework;
using SS3D.Core;
using SS3D.Systems.Furniture;
using SS3D.Systems.IdAccess;
using UnityEngine;

namespace SS3D.Tests.EditMode.Furniture
{
    /// <summary>A bot in a doorway is held like a person when the door closes on it (bots.md Pitfalls).</summary>
    public class AirLockPassersTests
    {
        private const float Reach = 0.5f;

        private GameObject _door;
        private BoxCollider _volume;
        private FakePasser _first;
        private FakePasser _second;

        [SetUp]
        public void SetUp()
        {
            _door = new GameObject("Doorway");
            _volume = _door.AddComponent<BoxCollider>();
            _volume.size = new Vector3(1f, 2f, 1f);
            Physics.SyncTransforms();
            _first = new FakePasser(Vector3.zero);
            _second = new FakePasser(Vector3.zero);
            SceneRegistry<IAirLockPasser>.Register(_first);
        }

        [TearDown]
        public void TearDown()
        {
            SceneRegistry<IAirLockPasser>.Unregister(_first);
            SceneRegistry<IAirLockPasser>.Unregister(_second);
            Object.DestroyImmediate(_door);
        }

        [Test]
        public void APasserTheDoorClosedOn_IsNoNewcomer_UntilItLeavesAndComesBack()
        {
            var passers = new AirLockPassers();
            Assert.IsTrue(passers.Scan(_volume, Reach, false, null, false, false));
            Assert.IsTrue(passers.HasNewcomer, "nobody held yet");

            passers.Hold();
            Assert.IsTrue(passers.Scan(_volume, Reach, false, null, false, false));
            Assert.IsFalse(passers.HasNewcomer, "held while it stands there");

            _first.Position = new Vector3(10f, 0f, 0f);
            Assert.IsFalse(passers.Scan(_volume, Reach, false, null, false, false));
            _first.Position = Vector3.zero;
            Assert.IsTrue(passers.Scan(_volume, Reach, false, null, false, false));
            Assert.IsTrue(passers.HasNewcomer, "back after leaving");
        }

        [Test]
        public void ASecondPasser_IsANewcomer()
        {
            var passers = new AirLockPassers();
            passers.Scan(_volume, Reach, false, null, false, false);
            passers.Hold();

            SceneRegistry<IAirLockPasser>.Register(_second);
            passers.Scan(_volume, Reach, false, null, false, false);
            Assert.IsTrue(passers.HasNewcomer);
        }

        [Test]
        public void AnOpenDoor_LetsGoOfWhoeverItHeld()
        {
            var passers = new AirLockPassers();
            passers.Scan(_volume, Reach, false, null, false, false);
            passers.Hold();

            passers.Scan(_volume, Reach, false, null, true, false);
            passers.Scan(_volume, Reach, false, null, false, false);
            Assert.IsTrue(passers.HasNewcomer, "the hold ended when the door opened");
        }

        [Test]
        public void AClickCloseThatWaitsForTheDoorway_KeepsThePasserHeld()
        {
            // A Close clicked with a person and the bot in a safeties-on doorway waits, and the door stays open meanwhile: the bot
            // stays held, or it would count as a newcomer and cancel the close.
            var passers = new AirLockPassers();
            passers.Scan(_volume, Reach, false, null, true, false);
            passers.Hold();

            passers.Scan(_volume, Reach, false, null, true, true);
            passers.Scan(_volume, Reach, false, null, true, true);
            Assert.IsFalse(passers.HasNewcomer, "still held while the close waits on an open door");
        }

        private sealed class FakePasser : IAirLockPasser
        {
            public FakePasser(Vector3 position) => Position = position;

            public Vector3 Position { get; set; }

            public AccessMask Access => default;

            public bool Passing => true;
        }
    }
}
