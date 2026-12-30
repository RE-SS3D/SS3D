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
            MinIdleSeconds = NpcBrainSettings.DefaultMinIdleSeconds, MaxIdleSeconds = NpcBrainSettings.DefaultMaxIdleSeconds,
        };

        /// <summary>Ian, with every idle chance certain unless a test lowers it.</summary>
        private static NpcBrainSettings Pet(float step = 1f, float spin = 0f, float bark = 0f) => new()
        {
            Temperament = NpcTemperament.Pet, VisionRange = 9f, LeashRange = 14f, WanderRadius = 1f, BiteReach = 1.3f,
            StepChancePerSecond = step, SpinChancePerSecond = spin, BarkChancePerSecond = bark,
        };

        /// <summary>Floor from (minX, minY) to (maxX, maxY) inclusive, with some tiles blocked and some doors.</summary>
        private sealed class Room : INpcArea
        {
            private readonly RectInt _floor;

            public Room(int minX, int minY, int maxX, int maxY) => _floor = new RectInt(minX, minY, maxX - minX + 1, maxY - minY + 1);

            public HashSet<Vector2Int> Blocked { get; } = new();

            public HashSet<Vector2Int> Doors { get; } = new();

            public bool CanStand(Vector2Int cell) => (_floor.Contains(cell) || Doors.Contains(cell)) && !Blocked.Contains(cell);

            public bool IsDoor(Vector2Int cell) => Doors.Contains(cell);
        }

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
            bool breaking = false, INpcArea area = null)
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
                Area = area,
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
    
        /// <summary>A rat, with pottering off unless a test turns it on.</summary>
        private static NpcBrainSettings Timid(float step = 0f) => new()
        {
            Temperament = NpcTemperament.Timid, VisionRange = 3f, LeashRange = 14f, WanderRadius = 1f, BiteReach = 0.9f,
            StepChancePerSecond = step,
        };

        [Test]
        public void AMigratingCarp_SwimsForItsGoal_ThenLivesAsAnyOther()
        {
            Vector3 window = new(0, 0, 30);
            _brain.Migrate(window, 100f);
            NpcIntent intent = Tick(Vector3.zero);
            Assert.AreEqual(NpcBrainState.Migrate, intent.State);
            Assert.AreEqual(window, intent.Goal);
            Assert.IsTrue(_brain.IsMigrating, "which keeps it awake");
            Tick(new Vector3(0, 0, 29));
            Assert.IsFalse(_brain.IsMigrating, "there");
            Assert.AreNotEqual(NpcBrainState.Migrate, _brain.State);
        }

        [Test]
        public void AMigration_EndsEarly_WhenItSeesSomeone_FindsNoWay_OrTakesTooLong()
        {
            _brain.Migrate(new Vector3(0, 0, 30), 100f);
            Tick(Vector3.zero, pathFailed: true);
            Assert.IsTrue(_brain.IsMigrating, "stuck behind another for a moment");
            for (int i = 1; i < NpcBrainSettings.MigrationTries; i++)
            {
                Tick(Vector3.zero, pathFailed: true);
            }

            Assert.IsFalse(_brain.IsMigrating, "no way");

            _brain.Migrate(new Vector3(0, 0, 30), _now + 1f);
            for (int i = 0; i < 6; i++)
            {
                Tick(Vector3.zero);
            }

            Assert.IsFalse(_brain.IsMigrating, "too long");

            _brain.Migrate(new Vector3(0, 0, 30), 100f);
            _seen.Add(new NpcSeenTarget(1, new Vector3(3, 0, 0)));
            Assert.AreEqual(NpcBrainState.Chase, Tick(Vector3.zero).State);
            Assert.IsFalse(_brain.IsMigrating, "prey");
        }

        [Test]
        public void ARatRunsFromTheNearestPersonWithinThreeTiles()
        {
            _brain = new NpcBrain(Timid(), seed: 1);
            Room room = new(-10, -5, 10, 5);
            _seen.Add(new NpcSeenTarget(1, new Vector3(-2.5f, 0, 0)));
            _seen.Add(new NpcSeenTarget(2, new Vector3(1.5f, 0, 0)));
            NpcIntent intent = Tick(Vector3.zero, area: room);
            Assert.AreEqual(NpcBrainState.Scurry, intent.State);
            Assert.IsTrue(intent.Hurry && intent.Local && intent.AwayFromDanger);
            Assert.AreEqual(1.5f, intent.Danger.x, 0.01f, "from the nearer one");
            Assert.Less(intent.Goal.x, 0f);
            Assert.AreEqual(-1, intent.TargetId);
            Assert.IsFalse(intent.WantsBite);

            _brain = new NpcBrain(Timid(), seed: 1);
            _seen.Clear();
            _seen.Add(new NpcSeenTarget(1, new Vector3(3.5f, 0, 0)));
            Assert.AreNotEqual(NpcBrainState.Scurry, Tick(Vector3.zero, area: room).State, "further than 3 tiles: no bother");
        }

        [Test]
        public void ARatRunsFromAHit_AndStopsASecondAfterNobodyIsClose()
        {
            _brain = new NpcBrain(Timid(), seed: 1);
            Room room = new(-10, -5, 10, 5);
            NpcIntent hit = Tick(Vector3.zero, hit: true, hitFrom: new Vector3(6, 0, 0), area: room);
            Assert.AreEqual(NpcBrainState.Scurry, hit.State, "a shot from afar still sends it off");
            Assert.AreEqual(6f, hit.Danger.x, 0.01f);
            Assert.Less(hit.Goal.x, 0f);

            // 0.2 s a think: still running at 0.8 s, released after 1 s.
            int running = 1;
            while (running < 20 && Tick(new Vector3(-1, 0, 0), area: room).State == NpcBrainState.Scurry)
            {
                running++;
            }

            Assert.That(running, Is.InRange(4, 6));

            _seen.Add(new NpcSeenTarget(1, new Vector3(1, 0, 0)));
            for (int i = 0; i < 20; i++)
            {
                Assert.AreEqual(NpcBrainState.Scurry, Tick(Vector3.zero, area: room).State, "someone stays close: it keeps running");
            }

            _seen.Clear();
            Tick(Vector3.zero, area: room);
            Tick(Vector3.zero, area: room);
            Tick(Vector3.zero, area: room);
            Assert.AreEqual(NpcBrainState.Scurry, Tick(Vector3.zero, area: room).State, "0.8 s after they left");
            Tick(Vector3.zero, area: room); // 1 s: either side of the line.
            Assert.AreNotEqual(NpcBrainState.Scurry, Tick(Vector3.zero, area: room).State, "1.2 s after they left");
        }

        [Test]
        public void ARatCorneredStaysAndFacesThem()
        {
            _brain = new NpcBrain(Timid(), seed: 1);
            Room corner = new(0, 0, 0, 0);
            _seen.Add(new NpcSeenTarget(1, new Vector3(1, 0, 1)));
            NpcIntent intent = Tick(Vector3.zero, area: corner);
            Assert.AreEqual(NpcBrainState.Scurry, intent.State);
            Assert.IsFalse(intent.HasGoal);
            Assert.AreEqual(new Vector3(1, 0, 1), intent.Danger);
        }

        [Test]
        public void ARatPottersBySingleStepsWhenNobodyIsNear()
        {
            Room room = new(-3, -3, 3, 3);
            int stepped = 0;
            for (int seed = 0; seed < 50; seed++)
            {
                _brain = new NpcBrain(Timid(step: 1f), seed: seed);
                Tick(Vector3.zero, area: room);
                NpcIntent intent = Tick(Vector3.zero, area: room);
                Assert.AreNotEqual(NpcBrainState.Scurry, intent.State);
                if (intent.HasGoal)
                {
                    stepped++;
                    Assert.IsTrue(intent.Local && !intent.Hurry, "a stroll, not a path search");
                    Assert.LessOrEqual((NpcLocalStep.Cell(intent.Goal) - Vector2Int.zero).sqrMagnitude, 2);
                }
            }

            Assert.Greater(stepped, 0);
        }

        [Test]
        public void APetNeverHuntsOrBites()
        {
            _brain = new NpcBrain(Pet(step: 0f), seed: 1);
            Room room = new(-5, -5, 5, 5);
            _seen.Add(new NpcSeenTarget(1, new Vector3(1, 0, 0)));
            for (int i = 0; i < 50; i++)
            {
                NpcIntent intent = Tick(Vector3.zero, area: room);
                Assert.AreEqual(-1, intent.TargetId, "tick " + i);
                Assert.IsFalse(intent.WantsBite);
                Assert.IsFalse(intent.Aggro);
                Assert.AreNotEqual(NpcBrainState.Chase, intent.State);
            }

            NpcIntent hit = Tick(Vector3.zero, hit: true, hitFrom: new Vector3(1, 0, 0), area: room);
            Assert.AreEqual(NpcBrainState.Scurry, hit.State, "a pet runs off, it doesn't search");
            Assert.AreEqual(-1, hit.TargetId);
            Assert.IsFalse(hit.WantsBite);
        }

        [Test]
        public void HurtAPetRunsFromItsAttackerToNineTilesThenStops()
        {
            _brain = new NpcBrain(Pet(step: 0f), seed: 1);
            Room room = new(-20, -5, 20, 5);
            Vector3 attacker = new(1, 0, 0);
            _seen.Add(new NpcSeenTarget(7, attacker));
            NpcIntent first = Tick(Vector3.zero, hit: true, hitFrom: attacker + new Vector3(-0.3f, 0, 0), area: room);
            Assert.AreEqual(NpcBrainState.Scurry, first.State);
            Assert.IsTrue(first.Hurry && first.Local && first.AwayFromDanger);
            Assert.Less(first.Goal.x, 0f, "away from the attacker");

            // The attacker follows: the danger is where they are now, not where the hit came from.
            _seen.Clear();
            _seen.Add(new NpcSeenTarget(7, new Vector3(-4, 0, 0)));
            NpcIntent followed = Tick(new Vector3(-3, 0, 0), area: room);
            Assert.AreEqual(NpcBrainState.Scurry, followed.State);
            Assert.AreEqual(-4f, followed.Danger.x, 0.01f);
            Assert.Greater(followed.Goal.x, -3f, "away from where the attacker is now");

            Assert.AreEqual(NpcBrainState.Scurry, Tick(new Vector3(4, 0, 0), area: room).State, "8 tiles off: still running");
            Assert.AreNotEqual(NpcBrainState.Scurry, Tick(new Vector3(5.1f, 0, 0), area: room).State, "9 tiles off: stops");
        }

        [Test]
        public void APetStopsRunningOnceItHasntSeenItsAttackerForThreeSeconds()
        {
            _brain = new NpcBrain(Pet(step: 0f), seed: 1);
            Room room = new(-20, -5, 20, 5);
            _seen.Add(new NpcSeenTarget(7, new Vector3(1, 0, 0)));
            Tick(Vector3.zero, hit: true, hitFrom: new Vector3(1, 0, 0), area: room);
            _seen.Clear();
            int running = 0;
            while (running < 30 && Tick(Vector3.zero, area: room).State == NpcBrainState.Scurry)
            {
                running++;
            }

            // Five thinks a second: three seconds is 15 of them, give or take the clock's rounding.
            Assert.That(running, Is.InRange(13, 15));
        }

        [Test]
        public void APetCorneredStaysAndFacesTheDanger()
        {
            _brain = new NpcBrain(Pet(step: 0f), seed: 1);
            Room corner = new(0, 0, 0, 0);
            NpcIntent intent = Tick(Vector3.zero, hit: true, hitFrom: new Vector3(1, 0, 1), area: corner);
            Assert.AreEqual(NpcBrainState.Scurry, intent.State);
            Assert.IsFalse(intent.HasGoal);
            Assert.AreEqual(new Vector3(1, 0, 1), intent.Danger);
        }

        [Test]
        public void APetsStepsNeverLandOnOrBesideADoor()
        {
            Room room = new(-2, -2, 2, 2);
            room.Doors.Add(new Vector2Int(3, 0));
            room.Doors.Add(new Vector2Int(0, -3));
            for (int i = 0; i < 200; i++)
            {
                // A fresh pet each time, so each picks its own first step.
                _brain = new NpcBrain(Pet(), seed: i);
                Tick(Vector3.zero, area: room);
                NpcIntent intent = Tick(Vector3.zero, area: room);
                if (intent.HasGoal)
                {
                    Vector2Int goal = NpcLocalStep.Cell(intent.Goal);
                    Assert.IsTrue(intent.Local, "a pet never searches a path");
                    Assert.IsFalse(NpcLocalStep.IsByDoor(room, goal), $"tick {i}: stepped to {goal}");
                    Assert.LessOrEqual((goal - Vector2Int.zero).sqrMagnitude, 2, "one tile at a time");
                }
            }
        }

        [Test]
        public void APetInADoorwayStepsOutOfIt()
        {
            _brain = new NpcBrain(Pet(step: 0f), seed: 1);
            Room corridor = new(0, -3, 0, 3);
            Vector2Int door = new(0, 0);
            corridor.Doors.Add(door);
            NpcIntent off = Tick(Vector3.zero, area: corridor);
            Assert.IsTrue(off.HasGoal && off.Local);
            Assert.AreNotEqual(door, NpcLocalStep.Cell(off.Goal));

            // Beside the door, next think: one more step away.
            _brain = new NpcBrain(Pet(step: 0f), seed: 1);
            NpcIntent away = Tick(new Vector3(0, 0, 1), area: corridor);
            Assert.AreEqual(new Vector2Int(0, 2), NpcLocalStep.Cell(away.Goal));
        }

        [Test]
        public void APetBoxedInBesideADoorStaysPut()
        {
            _brain = new NpcBrain(Pet(), seed: 1);
            Room box = new(0, 0, 0, 0);
            box.Doors.Add(new Vector2Int(1, 0));
            box.Blocked.Add(new Vector2Int(1, 0)); // Shut.
            for (int i = 0; i < 20; i++)
            {
                Assert.IsFalse(Tick(Vector3.zero, area: box).HasGoal, "tick " + i);
            }
        }
}
}
