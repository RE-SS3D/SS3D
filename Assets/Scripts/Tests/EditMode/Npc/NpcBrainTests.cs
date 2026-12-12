using NUnit.Framework;
using SS3D.Systems.Npc;
using System.Collections.Generic;
using UnityEngine;

namespace EditorTests.Npc
{
    public class NpcBrainTests
    {
        private static readonly NpcBrainSettings Carp = new()
        {
            VisionRange = 7f, LeashRange = 14f, WanderRadius = 6f, BiteReach = 1.3f, FleeBelow = 0.5f,
        };

        private readonly List<NpcSeenTarget> _seen = new();
        private NpcBrain _brain;
        private float _now;

        [SetUp]
        public void SetUp()
        {
            _brain = new NpcBrain(Carp, seed: 1);
            _now = 0f;
            _seen.Clear();
        }

        private NpcIntent Tick(Vector3 self, bool targetValid = true, Vector3 targetAt = default, bool pathFailed = false,
            bool stunned = false, bool dead = false, bool hit = false, Vector3 hitFrom = default, float hurt = 0f,
            bool breaking = false)
        {
            _now += 0.2f;
            return _brain.Tick(new NpcSenses
            {
                Now = _now,
                Position = self,
                Seen = _seen,
                TargetStillValid = targetValid,
                TargetPosition = targetAt,
                PathFailed = pathFailed,
                IsStunned = stunned,
                IsDead = dead,
                HealthLost = hurt,
                Breaking = breaking,
                WasHit = hit,
                HitFrom = hitFrom,
            });
        }

        [Test]
        public void PicksTheNearestPersonInSightAndGnashes()
        {
            _seen.Add(new NpcSeenTarget(1, new Vector3(5, 0, 0)));
            _seen.Add(new NpcSeenTarget(2, new Vector3(3, 0, 0)));
            NpcIntent intent = Tick(Vector3.zero);
            Assert.AreEqual(NpcBrainState.Chase, intent.State);
            Assert.AreEqual(2, intent.TargetId);
            Assert.IsTrue(intent.Aggro);
            Assert.IsTrue(intent.Hurry);
        }

        [Test]
        public void KeepsItsTargetEvenWhenSomeoneCloserShowsUp()
        {
            _seen.Add(new NpcSeenTarget(1, new Vector3(5, 0, 0)));
            Tick(Vector3.zero);
            _seen.Add(new NpcSeenTarget(2, new Vector3(1, 0, 0)));
            NpcIntent intent = Tick(Vector3.zero, targetAt: new Vector3(5, 0, 0));
            Assert.AreEqual(1, intent.TargetId);
            Assert.IsFalse(intent.Aggro);
        }

        [Test]
        public void IgnoresPeopleBeyondSight()
        {
            _seen.Add(new NpcSeenTarget(1, new Vector3(8, 0, 0)));
            Assert.AreNotEqual(NpcBrainState.Chase, Tick(Vector3.zero).State);
        }

        [Test]
        public void BitesOnlyWithinReach()
        {
            _seen.Add(new NpcSeenTarget(1, new Vector3(2, 0, 0)));
            Assert.IsFalse(Tick(Vector3.zero).WantsBite);
            _seen[0] = new NpcSeenTarget(1, new Vector3(1.2f, 0, 0));
            Assert.IsTrue(Tick(Vector3.zero, targetAt: new Vector3(1.2f, 0, 0)).WantsBite);
        }

        [Test]
        public void DropsATargetThatGoesCriticalOrLeavesTheLeash()
        {
            _seen.Add(new NpcSeenTarget(1, new Vector3(2, 0, 0)));
            Tick(Vector3.zero);
            _seen.Clear();
            Assert.AreEqual(-1, Tick(Vector3.zero, targetValid: false).TargetId);

            _seen.Add(new NpcSeenTarget(1, new Vector3(2, 0, 0)));
            Tick(Vector3.zero);
            _seen.Clear();
            Assert.AreEqual(-1, Tick(Vector3.zero, targetAt: new Vector3(15, 0, 0)).TargetId);
        }

        [Test]
        public void LooksWhereItLastSawThemThenGivesUp()
        {
            _seen.Add(new NpcSeenTarget(1, new Vector3(4, 0, 0)));
            Tick(Vector3.zero);
            _seen.Clear();
            NpcIntent intent = Tick(Vector3.zero, targetAt: new Vector3(6, 0, 6));
            Assert.AreEqual(NpcBrainState.Search, intent.State);
            Assert.AreEqual(new Vector3(4, 0, 0), intent.Goal);

            for (int i = 0; i < 16; i++)
            {
                intent = Tick(Vector3.zero, targetAt: new Vector3(6, 0, 6));
            }

            Assert.AreEqual(-1, intent.TargetId);
        }

        [Test]
        public void LeavesSomeoneItCantReachAloneForAWhile()
        {
            _seen.Add(new NpcSeenTarget(1, new Vector3(3, 0, 0)));
            Tick(Vector3.zero);
            NpcIntent intent = Tick(Vector3.zero, targetAt: new Vector3(3, 0, 0), pathFailed: true);
            Assert.AreEqual(-1, intent.TargetId);

            // Still in plain view behind the window: not picked again within the 10 s.
            Assert.AreEqual(-1, Tick(Vector3.zero, targetAt: new Vector3(3, 0, 0)).TargetId);
            for (int i = 0; i < 50; i++)
            {
                intent = Tick(Vector3.zero, targetAt: new Vector3(3, 0, 0));
            }

            Assert.AreEqual(1, intent.TargetId);
        }

        [Test]
        public void GoesToLookWhenHitFromOutOfSight()
        {
            NpcIntent intent = Tick(Vector3.zero, hit: true, hitFrom: new Vector3(10, 0, 0));
            Assert.AreEqual(NpcBrainState.Search, intent.State);
            Assert.AreEqual(new Vector3(10, 0, 0), intent.Goal);

            SetUp();
            Assert.AreNotEqual(NpcBrainState.Search, Tick(Vector3.zero, hit: true, hitFrom: new Vector3(20, 0, 0)).State);
        }

        [Test]
        public void StunnedHoldsStillAndKeepsItsTarget()
        {
            _seen.Add(new NpcSeenTarget(1, new Vector3(2, 0, 0)));
            Tick(Vector3.zero);
            NpcIntent intent = Tick(Vector3.zero, targetAt: new Vector3(2, 0, 0), stunned: true);
            Assert.AreEqual(NpcBrainState.Stunned, intent.State);
            Assert.IsFalse(intent.HasGoal);
            Assert.AreEqual(NpcBrainState.Chase, Tick(Vector3.zero, targetAt: new Vector3(2, 0, 0)).State);
        }

        [Test]
        public void WandersNearbyWhenNobodyIsAround()
        {
            NpcIntent intent = Tick(Vector3.zero);
            Assert.AreEqual(NpcBrainState.Wander, intent.State);
            Assert.IsTrue(intent.HasGoal);
            Assert.LessOrEqual(new Vector2(intent.Goal.x, intent.Goal.z).magnitude, Carp.WanderRadius + 0.01f);
            Assert.IsFalse(intent.Hurry);
        }

        [Test]
        public void DeadDoesNothing()
        {
            _seen.Add(new NpcSeenTarget(1, new Vector3(1, 0, 0)));
            NpcIntent intent = Tick(Vector3.zero, dead: true);
            Assert.AreEqual(NpcBrainState.Dead, intent.State);
            Assert.IsFalse(intent.HasGoal);
            Assert.IsFalse(intent.WantsBite);
        }

        [Test]
        public void AtHalfHealthItSwimsAwayFromItsTargetAndStopsBiting()
        {
            Vector3 person = new(1, 0, 0);
            _seen.Add(new NpcSeenTarget(1, person));
            Assert.IsTrue(Tick(Vector3.zero, targetAt: person, hurt: 0.4f).WantsBite);

            NpcIntent intent = Tick(Vector3.zero, targetAt: person, hurt: 0.5f);
            Assert.AreEqual(NpcBrainState.Flee, intent.State);
            Assert.IsFalse(intent.WantsBite);
            Assert.IsTrue(intent.Hurry);
            Assert.AreEqual(-1, intent.TargetId, "A fleeing carp doesn't break through doors or stop short of anyone");
            Assert.Less(intent.Goal.x, -7f, "It heads away from the person, about nine tiles off");
        }

        [Test]
        public void ItKeepsFleeingWhileItHealsAndHuntsAgainOnlyWhenWhole()
        {
            Vector3 person = new(1, 0, 0);
            _seen.Add(new NpcSeenTarget(1, person));
            Tick(Vector3.zero, targetAt: person);
            Assert.AreEqual(NpcBrainState.Flee, Tick(Vector3.zero, targetAt: person, hurt: 0.6f).State);
            Assert.AreEqual(NpcBrainState.Flee, Tick(Vector3.zero, targetAt: person, hurt: 0.1f).State, "Healing, not healed");

            NpcIntent intent = Tick(Vector3.zero, targetAt: person, hurt: 0f, pathFailed: true);
            Assert.AreEqual(NpcBrainState.Chase, intent.State,
                "Whole again, it goes back for the same person; being cornered while it fled doesn't count against them");
            Assert.AreEqual(1, intent.TargetId);
        }

        [Test]
        public void FarEnoughAwayItDriftsAboutAndPicksNoNewTarget()
        {
            Vector3 self = new(-10, 0, 0);
            _seen.Add(new NpcSeenTarget(2, new Vector3(-12, 0, 0)));
            NpcIntent intent = Tick(self, hurt: 0.7f, hit: true, hitFrom: Vector3.zero);
            Assert.AreNotEqual(NpcBrainState.Flee, intent.State);
            Assert.AreNotEqual(NpcBrainState.Chase, intent.State);
            Assert.AreEqual(-1, intent.TargetId);
        }

        [Test]
        public void HitWithNoTargetItFleesFromWhereTheHitCameFrom()
        {
            NpcIntent intent = Tick(Vector3.zero, hurt: 0.6f, hit: true, hitFrom: new Vector3(0, 0, 3));
            Assert.AreEqual(NpcBrainState.Flee, intent.State);
            Assert.Less(intent.Goal.z, 0f);
        }

        [Test]
        public void ItKeepsLookingWhileItBitesThroughADoor()
        {
            Vector3 person = new(4, 0, 0);
            _seen.Add(new NpcSeenTarget(1, person));
            Tick(Vector3.zero, targetAt: person);
            _seen.Clear(); // The door shut between them.
            for (int i = 0; i < 100; i++)
            {
                Assert.AreEqual(NpcBrainState.Search, Tick(Vector3.zero, targetAt: person, breaking: true).State, "tick " + i);
            }
        }

        [Test]
        public void CorneredWhileFleeing_ItTriesNearerSpotsStraightAwayFirst()
        {
            Vector3 hitFrom = new(-1, 0, 0);
            float first = Tick(Vector3.zero, hurt: 0.6f, hit: true, hitFrom: hitFrom).Goal.x;
            float second = Tick(Vector3.zero, hurt: 0.6f, pathFailed: true).Goal.x;
            float third = Tick(Vector3.zero, hurt: 0.6f, pathFailed: true).Goal.x;
            Assert.AreEqual(8f, first, 0.01f, "Nine tiles from what hit it");
            Assert.Less(second, first);
            Assert.Less(third, second);
            Assert.Greater(third, 2.5f, "Still well away from it");
            NpcIntent sideways = Tick(Vector3.zero, hurt: 0.6f, pathFailed: true);
            Assert.Greater(Mathf.Abs(sideways.Goal.z), 1f, "Then off to one side");
        }
    }
}
