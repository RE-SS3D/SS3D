using System.Collections.Generic;
using FishNet.Object;
using NUnit.Framework;
using SS3D.Systems.Gravity;
using SS3D.Systems.Rounds;
using SS3D.Systems.Tile;
using SS3D.Tests;
using UnityEngine;

namespace EditorTests.Gravity
{
    /// <summary>
    /// The station's gravity as generators turn off and go (design gravity.md §2; <see cref="GravitySubSystem.Recount"/>), and
    /// as a round ends on a map with none.
    /// </summary>
    public class GravityRecountTests
    {
        private readonly List<GravityGenerator> _generators = new();

        [TearDown]
        public void TearDown()
        {
            foreach (GravityGenerator generator in _generators)
            {
                if (generator != null)
                    Object.DestroyImmediate(generator.gameObject);
            }

            _generators.Clear();
        }

        [Test]
        public void OneOfTwoLeaving_KeepsGravity_WhileTheOtherGivesIt()
        {
            GravityGenerator leaving = Generator(on: true);
            Generator(on: true);
            Assert.That(GravitySubSystem.Recount(_generators, leaving, true), Is.True);
        }

        [Test]
        public void TheOnlyOneRunning_Leaving_DropsGravity_ThoughAnotherStands()
        {
            GravityGenerator leaving = Generator(on: true);
            Generator(on: false);
            Assert.That(GravitySubSystem.Recount(_generators, null, true), Is.True);
            Assert.That(GravitySubSystem.Recount(_generators, leaving, true), Is.False);
        }

        [Test]
        public void TheLastOneLeaving_FallsBackToAMapWithNone()
        {
            GravityGenerator leaving = Generator(on: false);
            Assert.That(GravitySubSystem.Recount(_generators, leaving, true), Is.True);
            Assert.That(GravitySubSystem.Recount(_generators, leaving, false), Is.False);
        }

        [Test]
        public void ADestroyedOne_IsNotCounted()
        {
            GravityGenerator gone = Generator(on: true);
            Generator(on: false);
            Object.DestroyImmediate(gone.gameObject);
            Assert.That(GravitySubSystem.Recount(_generators, null, true), Is.False);
        }

        /// <summary>The hub outlives the round, so an admin's `gravity off` would carry into the next one.</summary>
        [Test]
        public void GravityOff_WithNoGenerator_LastsTheRound_AndEndsWithIt()
        {
            GameObject host = new("Gravity");
            try
            {
                NetworkObject networkObject = host.AddComponent<NetworkObject>();
                GravitySubSystem gravity = host.AddComponent<GravitySubSystem>();
                PrivateFields.Set(networkObject, "<IsServerInitialized>k__BackingField", true);
                PrivateFields.Set(gravity, "_networkObjectCache", networkObject);
                PrivateFields.Set(gravity, "_gravityWithoutGenerators", false);
                PrivateFields.Set(gravity, "_stationGravity", false);

                foreach (RoundState state in new[] { RoundState.Preparing, RoundState.WarmingUp, RoundState.Ongoing, RoundState.Ending, RoundState.Ended })
                {
                    gravity.ServerHandleRoundState(state);
                    gravity.ServerRefresh(false);
                    Assert.That(gravity.StationHasGravity, Is.False, state.ToString());
                }

                gravity.ServerHandleRoundState(RoundState.Stopped);
                Assert.That(gravity.StationHasGravity, Is.True);
            }
            finally
            {
                Object.DestroyImmediate(host);
            }
        }

        private GravityGenerator Generator(bool on)
        {
            GameObject host = new("Generator");
            host.AddComponent<PlacedTileObject>();
            GravityGenerator generator = host.AddComponent<GravityGenerator>();
            PrivateFields.Set(generator, "_on", on);
            _generators.Add(generator);
            return generator;
        }
    }
}
