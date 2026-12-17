using System.Collections.Generic;
using NUnit.Framework;
using SS3D.Systems.Bots;
using UnityEngine;

namespace EditorTests.Bots
{
    /// <summary>The Cleanbot's rules (bots.md §3) against a station made of sets.</summary>
    public class BotBrainTests
    {
        private sealed class Station : IBotStation
        {
            public readonly HashSet<Vector2Int> Mess = new();
            public readonly HashSet<Vector2Int> Unreachable = new();
            public readonly List<Vector2Int> Cleaned = new();
            public Vector2Int? Patrol;

            public void FindMess(Vector2Int from, List<Vector2Int> found)
            {
                found.Clear();
                found.AddRange(Mess);
                found.Sort((a, b) => (a - from).sqrMagnitude.CompareTo((b - from).sqrMagnitude));
            }

            public bool HasMess(Vector2Int tile) => Mess.Contains(tile);

            public bool InReach(Vector2Int from, Vector2Int tile) =>
                Mathf.Abs(tile.x - from.x) <= 1 && Mathf.Abs(tile.y - from.y) <= 1;

            public BotRoute RouteTo(Vector2Int from, Vector2Int mess, out Vector2Int stand)
            {
                stand = mess;
                return Unreachable.Contains(mess) ? BotRoute.None : BotRoute.Open;
            }

            public BotRoute PatrolPoint(Vector2Int from, out Vector2Int goal)
            {
                goal = Patrol ?? from;
                return Patrol.HasValue ? BotRoute.Open : BotRoute.None;
            }

            public void Clean(Vector2Int tile)
            {
                Mess.Remove(tile);
                Cleaned.Add(tile);
            }
        }

        private static readonly Vector2Int Home = Vector2Int.zero;
        private static readonly Vector2Int Beside = new(1, 1);
        private static readonly Vector2Int Far = new(4, 0);

        private Station _station;
        private BotClaims _claims;
        private BotBrain _brain;

        [SetUp]
        public void SetUp()
        {
            _station = new Station();
            _claims = new BotClaims();
            _brain = new BotBrain(_claims, 1);
        }

        private BotOrder Think(float now, Vector2Int tile, bool patrols = false, bool pathFailed = false) =>
            _brain.Think(now, tile, patrols, pathFailed, _station);

        [Test]
        public void MessBesideIt_IsCleanedAfterTwoSeconds()
        {
            _station.Mess.Add(Beside);

            Assert.IsTrue(Think(0f, Home).Cleaning);
            Assert.IsTrue(Think(1.9f, Home).Cleaning);
            Assert.IsEmpty(_station.Cleaned);
            Think(2f, Home);
            CollectionAssert.AreEqual(new[] { Beside }, _station.Cleaned);
        }

        [Test]
        public void MessFurtherOff_IsRolledToAndThenCleaned()
        {
            _station.Mess.Add(Far);

            BotOrder order = Think(0f, Home);
            Assert.IsTrue(order.Moving);
            Assert.AreEqual(Far, order.Goal);
            Assert.IsTrue(Think(1f, new Vector2Int(3, 0)).Cleaning);
        }

        [Test]
        public void ItLooksOnlyEveryThreeSeconds()
        {
            Think(0f, Home);
            _station.Mess.Add(Far);

            Assert.IsFalse(Think(1f, Home).Moving);
            Assert.IsTrue(Think(BotBrain.LookSeconds, Home).Moving);
        }

        [Test]
        public void MessItCannotGetTo_IsLeftAloneForThreeMinutes()
        {
            _station.Mess.Add(Far);
            _station.Unreachable.Add(Far);
            Assert.IsFalse(Think(0f, Home).Moving);

            _station.Unreachable.Clear();
            Assert.IsFalse(Think(10f, Home).Moving, "still ignored");
            Assert.IsTrue(Think(BotBrain.IgnoreSeconds + 1f, Home).Moving);
        }

        [Test]
        public void AWayThatFails_IsGivenUp()
        {
            _station.Mess.Add(Far);
            Assert.IsTrue(Think(0f, Home).Moving);

            Assert.IsFalse(Think(1f, Home, pathFailed: true).Moving);
            Assert.IsNull(_brain.Target);
        }

        [Test]
        public void TwoBots_DoNotTakeTheSameTile()
        {
            _station.Mess.Add(Far);
            Assert.IsTrue(Think(0f, Home).Moving);

            BotBrain other = new(_claims, 2);
            Assert.IsFalse(other.Think(0f, Home, false, false, _station).Moving);

            _brain.Stop();
            Assert.IsTrue(other.Think(BotBrain.LookSeconds, Home, false, false, _station).Moving, "a stopped bot lets go");
        }

        [Test]
        public void MessSomeoneElseMops_IsDropped()
        {
            _station.Mess.Add(Beside);
            Assert.IsTrue(Think(0f, Home).Cleaning);

            _station.Mess.Clear();
            Assert.IsFalse(Think(1f, Home).Cleaning);
            Assert.IsNull(_brain.Target);
            Assert.IsEmpty(_station.Cleaned);
        }

        [Test]
        public void ItPatrolsOnlyWhenTold()
        {
            _station.Patrol = new Vector2Int(7, 3);

            Assert.IsFalse(Think(0f, Home).Moving);
            BotOrder order = Think(1f, Home, patrols: true);
            Assert.IsTrue(order.Moving);
            Assert.AreEqual(_station.Patrol.Value, order.Goal);
        }
    }
}
