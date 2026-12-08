using System.Collections.Generic;
using System.Diagnostics;
using NUnit.Framework;
using SS3D.Systems.Entities;

namespace EditorTests
{
    public sealed class RoundStartSpawnQueueTests
    {
        private readonly List<string> _spawned = new();
        private readonly HashSet<string> _gone = new();
        private int _finished;
        private double _spawnMs;

        private RoundStartSpawnQueue<string> NewQueue() => new(
            player => !_gone.Contains(player),
            player =>
            {
                _spawned.Add(player);
                long until = Stopwatch.GetTimestamp() + (long)(_spawnMs * Stopwatch.Frequency / 1000d);
                while (Stopwatch.GetTimestamp() < until) { }
            },
            () => _finished++,
            this);

        [SetUp]
        public void SetUp()
        {
            _spawned.Clear();
            _gone.Clear();
            _finished = 0;
            _spawnMs = 0d;
        }

        [Test]
        public void Cheap_spawns_all_happen_in_the_round_start_frame()
        {
            RoundStartSpawnQueue<string> queue = NewQueue();

            queue.Begin(new[] { "a", "b", "c" });

            CollectionAssert.AreEqual(new[] { "a", "b", "c" }, _spawned);
            Assert.AreEqual(1, _finished);
            Assert.IsFalse(queue.Running);
        }

        [Test]
        public void Slow_spawns_go_one_a_frame_and_finish_once()
        {
            _spawnMs = RoundStartSpawnQueue<string>.BudgetMs + 2d;
            RoundStartSpawnQueue<string> queue = NewQueue();

            queue.Begin(new[] { "a", "b", "c" });
            CollectionAssert.AreEqual(new[] { "a" }, _spawned, "the first player spawns in the round-start frame");
            Assert.AreEqual(0, _finished);

            queue.RunFrame();
            CollectionAssert.AreEqual(new[] { "a", "b" }, _spawned);
            queue.RunFrame();
            queue.RunFrame();

            CollectionAssert.AreEqual(new[] { "a", "b", "c" }, _spawned);
            Assert.AreEqual(1, _finished);
            Assert.IsFalse(queue.Running);
        }

        [Test]
        public void A_player_who_left_while_queued_is_skipped_without_using_the_frame()
        {
            _spawnMs = RoundStartSpawnQueue<string>.BudgetMs + 2d;
            RoundStartSpawnQueue<string> queue = NewQueue();
            queue.Begin(new[] { "a", "b", "c" });

            _gone.Add("b");
            queue.RunFrame();

            CollectionAssert.AreEqual(new[] { "a", "c" }, _spawned);
            Assert.AreEqual(1, _finished);
        }

        [Test]
        public void Cancel_drops_the_rest_and_never_finishes()
        {
            _spawnMs = RoundStartSpawnQueue<string>.BudgetMs + 2d;
            RoundStartSpawnQueue<string> queue = NewQueue();
            queue.Begin(new[] { "a", "b" });

            queue.Cancel();
            queue.RunFrame();

            CollectionAssert.AreEqual(new[] { "a" }, _spawned);
            Assert.AreEqual(0, _finished);
            Assert.IsFalse(queue.Running);
        }

        [Test]
        public void No_players_finishes_at_once()
        {
            RoundStartSpawnQueue<string> queue = NewQueue();

            queue.Begin(new string[0]);

            Assert.AreEqual(1, _finished);
        }
    }
}
