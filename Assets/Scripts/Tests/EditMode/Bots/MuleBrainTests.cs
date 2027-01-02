using NUnit.Framework;
using SS3D.Systems.Bots;
using SS3D.Systems.Tile;
using UnityEngine;

namespace EditorTests.Bots
{
    // Guards: a MULEbot's errands (bots.md, after /tg/'s mulebot.dm): out, unload or pick up, home again, and what stops it · Not cheaper because: already the cheapest tier (plain C#, no scene)
    public class MuleBrainTests
    {
        private MuleBrain _mule;

        [SetUp]
        public void SetUp() => _mule = new MuleBrain { Home = "Cargo Bay", Destination = "Medbay" };

        [Test]
        public void ADelivery_GoesOutUnloadsAndComesHome()
        {
            Assert.IsTrue(_mule.Go());
            Assert.AreEqual("Medbay", _mule.Target);
            Assert.AreEqual(MuleMode.Delivering, _mule.Mode);
            Assert.AreEqual(MuleArrival.Unload, _mule.Arrive(loaded: true));
            _mule.Leave();
            Assert.AreEqual("Cargo Bay", _mule.Target);
            Assert.AreEqual(MuleMode.Returning, _mule.Mode);
            _mule.Leave();
            Assert.AreEqual(MuleMode.Ready, _mule.Mode, "home, it waits");
        }

        [Test]
        public void WithoutAutoReturn_ItWaitsWhereItDelivered()
        {
            _mule.AutoReturn = false;
            _mule.Go();
            _mule.Leave();
            Assert.AreEqual(MuleErrand.None, _mule.Errand);
        }

        [Test]
        public void Empty_ItPicksUpOnlyWhenToldTo()
        {
            Assert.AreEqual(MuleArrival.PickUp, _mule.Arrive(loaded: false));
            _mule.AutoPickup = false;
            Assert.AreEqual(MuleArrival.Nothing, _mule.Arrive(loaded: false));
        }

        [Test]
        public void ABusyOne_TakesNoSecondDelivery_ButCanBeSentHomeOrStopped()
        {
            _mule.Go();
            _mule.Trouble = MuleMode.Blocked;
            Assert.IsFalse(_mule.Go());
            Assert.AreEqual(MuleMode.Blocked, _mule.Mode);
            Assert.IsTrue(_mule.GoHome());
            Assert.AreEqual(MuleMode.Returning, _mule.Mode, "a new errand forgets the trouble");
            _mule.Stop();
            Assert.AreEqual(MuleMode.Ready, _mule.Mode);
        }

        [Test]
        public void WithNowhereToGo_ItStays()
        {
            _mule.Destination = string.Empty;
            _mule.Home = string.Empty;
            Assert.IsFalse(_mule.Go());
            Assert.IsFalse(_mule.GoHome());
        }

        [Test]
        public void Home_IsTheNearestBeacon_OnItsTileOrTouchingIt()
        {
            DeliveryBeacon[] beacons =
            {
                new("Corner", new Vector2Int(1, 1), Direction.North),
                new("Side", new Vector2Int(-1, 0), Direction.North),
                new("Far", new Vector2Int(5, 0), Direction.North),
            };
            Assert.IsTrue(DeliveryBeacons.TryPickBeside(beacons, Vector2Int.zero, out DeliveryBeacon home));
            Assert.AreEqual("Side", home.Name);
            Assert.IsFalse(DeliveryBeacons.TryPickBeside(beacons, new Vector2Int(3, 0), out _), "two tiles away is not beside it");
        }
    }
}
