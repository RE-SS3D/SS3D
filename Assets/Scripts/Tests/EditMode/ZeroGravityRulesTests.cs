using NUnit.Framework;
using SS3D.Core;
using SS3D.Systems.Atmospherics;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Entities.Humanoid.Body;
using UnityEngine;

namespace EditorTests
{
    /// <summary>
    /// Moving in zero-g: throw-to-propel, impulses into the coast, traction within reach, and what counts as
    /// reach (Documents/archive/plans/drag-and-zero-g.plan.md R4–R6, Decisions 4–6; owner question 4's first-guess numbers).
    /// </summary>
    public sealed class ZeroGravityRulesTests
    {
        private const float Walk = 1.5f;
        private const float Run = 4f;
        private const float WalkAcceleration = 50f;

        [TestCase(0f, 1f)]
        [TestCase(0.2f, 1.3f)]
        [TestCase(0.5f, 1.75f)]
        [TestCase(1f, 2.5f)]
        [TestCase(5f, 2.5f)]
        public void ThrowDeltaV_GrowsWithWeightBetweenOneAndTwoAndAHalf(float kilograms, float expected)
        {
            Assert.AreEqual(expected, ZeroGravityRules.ThrowDeltaV(kilograms), 1e-4f);
        }

        [Test]
        public void ThrowDeltaV_NegativeOrNonFiniteWeightIsTheMinimum()
        {
            Assert.AreEqual(1f, ZeroGravityRules.ThrowDeltaV(-3f), 1e-4f);
            Assert.AreEqual(1f, ZeroGravityRules.ThrowDeltaV(float.NaN), 1e-4f);
        }

        [Test]
        public void Recoil_PushesTheThrowerTheOtherWayOnThePlane()
        {
            Vector3 recoil = ZeroGravityRules.ThrowRecoil(new Vector3(0f, 2f, 3f), 1f);

            Assert.AreEqual(0f, recoil.y, 1e-4f);
            Assert.AreEqual(-2.5f, recoil.z, 1e-4f);
            Assert.AreEqual(0f, recoil.x, 1e-4f);
        }

        [Test]
        public void Recoil_StraightUpOrDownGivesNothing()
        {
            Assert.AreEqual(Vector3.zero, ZeroGravityRules.ThrowRecoil(Vector3.up, 1f));
        }

        [Test]
        public void Impulse_AddsToTheCoast()
        {
            Vector3 coast = ZeroGravityRules.AddImpulse(new Vector3(1f, 0f, 0f), new Vector3(0f, 0f, 1f), Run);

            Assert.AreEqual(new Vector3(1f, 0f, 1f), coast);
        }

        [Test]
        public void Impulse_IsCappedAtRunSpeed()
        {
            Vector3 coast = ZeroGravityRules.AddImpulse(new Vector3(3.5f, 0f, 0f), new Vector3(2.5f, 0f, 0f), Run);

            Assert.AreEqual(Run, coast.magnitude, 1e-4f);
        }

        [Test]
        public void Impulse_DropsHeight_TheCoastStaysOnTheDeckPlane()
        {
            Vector3 coast = ZeroGravityRules.AddImpulse(Vector3.zero, new Vector3(1f, 5f, 0f), Run);

            Assert.AreEqual(0f, coast.y);
        }

        [Test]
        public void Impulse_NonFiniteIsIgnored()
        {
            Vector3 coast = new(1f, 0f, 0f);
            Assert.AreEqual(coast, ZeroGravityRules.AddImpulse(coast, new Vector3(float.NaN, 0f, 0f), Run));
        }

        [Test]
        public void Traction_OutOfReachChangesNothing()
        {
            Vector3 coast = new(0.7f, 0f, 0f);
            Vector3 next = ZeroGravityRules.TractionStep(coast, Vector3.forward, inReach: false, Walk, WalkAcceleration, 0.1f);

            Assert.AreEqual(coast, next);
        }

        [Test]
        public void Traction_InReachAcceleratesAtAQuarterOfWalking()
        {
            Vector3 next = ZeroGravityRules.TractionStep(Vector3.zero, Vector3.forward, inReach: true, Walk, WalkAcceleration, 0.01f);

            Assert.AreEqual(0.125f, next.z, 1e-4f); // 50 m/s² × 0.25 × 0.01 s
        }

        [Test]
        public void Traction_TopsOutAtWalkSpeed()
        {
            Vector3 v = Vector3.zero;
            for (int i = 0; i < 100; i++)
            {
                v = ZeroGravityRules.TractionStep(v, Vector3.forward, inReach: true, Walk, WalkAcceleration, 0.02f);
            }

            Assert.AreEqual(Walk, v.magnitude, 1e-3f);
        }

        [Test]
        public void Traction_DoesNotCutAFasterCoastInTheSameDirection()
        {
            Vector3 fast = new(0f, 0f, 3f);
            Vector3 next = ZeroGravityRules.TractionStep(fast, Vector3.forward, inReach: true, Walk, WalkAcceleration, 0.1f);

            Assert.AreEqual(3f, next.magnitude, 1e-4f);
        }

        [Test]
        public void Traction_CanTurnAFasterCoastAside()
        {
            Vector3 fast = new(0f, 0f, 3f);
            Vector3 next = ZeroGravityRules.TractionStep(fast, Vector3.right, inReach: true, Walk, WalkAcceleration, 0.1f);

            Assert.Greater(next.x, 0f);
            Assert.LessOrEqual(next.magnitude, 3f + 1e-4f);
        }

        [Test]
        public void NoKeys_TheCoastCarriesOn_EvenByAWall()
        {
            Vector3 v = new(0f, 0f, Walk);
            Assert.AreEqual(v, ZeroGravityRules.TractionStep(v, Vector3.zero, inReach: true, Walk, WalkAcceleration, 0.25f));
            Assert.AreEqual(v, ZeroGravityRules.TractionStep(v, Vector3.zero, inReach: false, Walk, WalkAcceleration, 0.25f));
        }

        [Test]
        public void KeysAgainstTheCoast_SlowIt()
        {
            Vector3 v = new(0f, 0f, Walk);
            Vector3 next = ZeroGravityRules.TractionStep(v, Vector3.back, inReach: true, Walk, WalkAcceleration, 0.1f);
            Assert.Less(next.z, v.z);
        }

        [Test]
        public void Coast_ThatGotThrough_IsKept()
        {
            Vector3 coast = new(0f, 0f, 2f);
            Assert.AreEqual(coast, ZeroGravityRules.CoastAfterBlock(coast, coast * 0.02f, coast * 0.02f));
        }

        [Test]
        public void Coast_StoppedHeadOn_StopsTheBody()
        {
            Vector3 coast = new(0f, 0f, 2f);
            Assert.AreEqual(Vector3.zero, ZeroGravityRules.CoastAfterBlock(coast, coast * 0.02f, Vector3.zero));
        }

        [Test]
        public void Coast_GrazingAWall_SlidesAlongIt()
        {
            Vector3 coast = new(1f, 0f, 1f);
            Vector3 next = ZeroGravityRules.CoastAfterBlock(coast, coast * 0.02f, new Vector3(0.02f, 0f, 0f));
            Assert.AreEqual(1f, next.x, 1e-4f);
            Assert.AreEqual(0f, next.z, 1e-4f);
        }

        [Test]
        public void Shot_PushesBackAlongTheDeck_ShotgunHarder()
        {
            Vector3 shot = new Vector3(0f, 0.5f, 1f);
            Vector3 push = ZeroGravityRules.ShotRecoil(shot, shotgun: false);
            Assert.AreEqual(0f, push.y);
            Assert.AreEqual(-ZeroGravityRules.ShotDeltaV, push.z, 1e-4f);
            Assert.AreEqual(ZeroGravityRules.ShotDeltaV * ZeroGravityRules.ShotgunShotForce,
                ZeroGravityRules.ShotRecoil(shot, shotgun: true).magnitude, 1e-4f);
        }

        [Test]
        public void Drift_IsFacedAboveACrawl_AlongTheDeckOnly()
        {
            Assert.IsTrue(ZeroGravityRules.FacesDrift(new Vector3(0.1f, 0f, 0f)));
            Assert.IsFalse(ZeroGravityRules.FacesDrift(new Vector3(0.01f, 0f, 0.01f)));
            Assert.IsFalse(ZeroGravityRules.FacesDrift(new Vector3(0f, 2f, 0f)));
        }

        [Test]
        public void Reach_StaticTileGeometryCounts()
        {
            Assert.IsTrue(ZeroGravityRules.CountsAsReach(isTileObject: true, isDraggable: false, isItem: false, isBody: false));
        }

        [TestCase(true, true, false, false)] // a locker is a tile object but you can drag it
        [TestCase(false, false, true, false)] // a loose item
        [TestCase(false, false, false, true)] // another body
        [TestCase(false, false, false, false)] // something that isn't station geometry at all
        public void Reach_LockersItemsAndBodiesDoNot(bool tile, bool draggable, bool item, bool body)
        {
            Assert.IsFalse(ZeroGravityRules.CountsAsReach(tile, draggable, item, body));
        }

        [Test]
        public void KnockdownRecovery_OnTheDeckStandsUp()
        {
            Assert.AreEqual(KnockdownRecovery.StandUp, ZeroGravityRules.WindKnockdownRecovery(HumanoidSupportState.Supported));
        }

        [Test]
        public void KnockdownRecovery_OverOpenSpaceFloatsInsteadOfStayingDownForever()
        {
            Assert.AreEqual(KnockdownRecovery.Float, ZeroGravityRules.WindKnockdownRecovery(HumanoidSupportState.Unsupported));
        }

        [Test]
        public void KnockdownRecovery_WaitsWhileTheMapIsUnknown()
        {
            Assert.AreEqual(KnockdownRecovery.Wait, ZeroGravityRules.WindKnockdownRecovery(HumanoidSupportState.Unknown));
        }

        [Test]
        public void Wind_StrongGustKnocksDownAStandingBody()
        {
            Assert.IsTrue(ZeroGravityRules.WindKnocksDown(AtmosWind.KnockdownSpeed, knockedDown: false, floating: false));
        }

        [Test]
        public void Wind_NeverKnocksDownAFloatingBody()
        {
            Assert.IsFalse(ZeroGravityRules.WindKnocksDown(AtmosWind.MaxSpeed, knockedDown: false, floating: true));
        }

        [Test]
        public void Wind_WeakGustOrAlreadyDownDoesNotKnockDown()
        {
            Assert.IsFalse(ZeroGravityRules.WindKnocksDown(AtmosWind.KnockdownSpeed - 0.1f, knockedDown: false, floating: false));
            Assert.IsFalse(ZeroGravityRules.WindKnocksDown(AtmosWind.MaxSpeed, knockedDown: true, floating: false));
        }

        [Test]
        public void Wind_HoldsADownedBodyDownOnlyNearTheHole()
        {
            Assert.IsTrue(ZeroGravityRules.WindHoldsDown(AtmosWind.HoldDownSpeed));
            Assert.IsFalse(ZeroGravityRules.WindHoldsDown(1f), "the mid-room tug lets a body get up");
        }

        [Test]
        public void FloatingWind_PushesAStillBodyAlongTheWind()
        {
            Vector3 impulse = ZeroGravityRules.FloatingWindImpulse(new Vector3(3f, 0f, 0f), Vector3.zero, 0.1f);

            Assert.Greater(impulse.x, 0f);
            Assert.AreEqual(0f, impulse.z, 1e-4f);
        }

        [Test]
        public void FloatingWind_NeverBrakesABodyOutrunningTheAir()
        {
            Vector3 impulse = ZeroGravityRules.FloatingWindImpulse(new Vector3(1f, 0f, 0f), new Vector3(3f, 0f, 0f), 0.1f);

            Assert.GreaterOrEqual(impulse.x, 0f);
        }

        private const float Tick = 1f / 30f;

        [Test]
        public void JetpackStep_HeldKeys_BuildSpeedAtTheThrust_NotAtOnce()
        {
            Vector3 coast = Vector3.zero;
            Vector3 keys = new(1f, 0f, 0f);
            int half = Mathf.RoundToInt(0.25f / Tick);
            for (int i = 0; i < half; i++)
            {
                coast = ZeroGravityRules.JetpackStep(coast, keys, Run, ZeroGravityRules.JetpackThrust, Tick);
            }

            Assert.That(coast.x, Is.EqualTo(ZeroGravityRules.JetpackThrust * half * Tick).Within(1e-3f), "a quarter second of thrust, no more");
            Assert.That(coast.x, Is.LessThan(Walk), "a jetpack does not snap to walking pace");

            for (int i = 0; i < 300; i++)
            {
                coast = ZeroGravityRules.JetpackStep(coast, keys, Run, ZeroGravityRules.JetpackThrust, Tick);
            }

            Assert.That(coast, Is.EqualTo(new Vector3(Run, 0f, 0f)).Within(1e-4f), "and tops out at the top speed");
        }

        [Test]
        public void JetpackStep_NoKeys_GlideToAStopOverSeconds()
        {
            Vector3 coast = new(0f, 0f, Run);

            float seconds = 0f;
            while (coast.sqrMagnitude > 0f && seconds < 10f)
            {
                coast = ZeroGravityRules.JetpackStep(coast, Vector3.zero, Run, ZeroGravityRules.JetpackThrust, Tick);
                seconds += Tick;
            }

            Assert.That(coast, Is.EqualTo(Vector3.zero), "the stabilizers bring it to rest, not toward it");
            Assert.That(seconds, Is.EqualTo(Run / ZeroGravityRules.JetpackStabilize).Within(Tick + 1e-3f), "bled off at the stabilizers' rate");
            Assert.That(seconds, Is.GreaterThan(1f), "a glide, not a stop on the spot");
        }

        [Test]
        public void JetpackStep_AKeyTheOtherWay_SwingsTheCoastRoundThroughRest()
        {
            Vector3 coast = new(Walk, 0f, 0f);
            Vector3 keys = new(-1f, 0f, 0f);

            float atRest = -1f;
            for (int i = 1; i <= 600; i++)
            {
                coast = ZeroGravityRules.JetpackStep(coast, keys, Run, ZeroGravityRules.JetpackThrust, Tick);
                if (atRest < 0f && coast.x <= 0f)
                {
                    atRest = i * Tick;
                }
            }

            Assert.That(atRest, Is.EqualTo(Walk / ZeroGravityRules.JetpackThrust).Within(Tick + 1e-3f), "it has to burn its way back through rest");
            Assert.That(coast, Is.EqualTo(new Vector3(-Run, 0f, 0f)).Within(1e-4f));
        }

        [Test]
        public void JetpackStep_DriftSidewaysToTheThrust_IsBledOffAtTheStabilizersRate()
        {
            Vector3 coast = new(0f, 0f, 1f);
            Vector3 keys = new(1f, 0f, 0f);

            coast = ZeroGravityRules.JetpackStep(coast, keys, Run, ZeroGravityRules.JetpackThrust, 0.5f);

            Assert.That(coast.z, Is.EqualTo(1f - ZeroGravityRules.JetpackStabilize * 0.5f).Within(1e-4f), "the old way fades, so a turn is an arc");
            Assert.That(coast.x, Is.EqualTo(ZeroGravityRules.JetpackThrust * 0.5f).Within(1e-4f));
        }

        [Test]
        public void JetpackStep_ATouchOfTheKeys_CapsLower_AndAFasterCoastIsBledDownToIt()
        {
            Vector3 coast = new(0f, 0f, 3f * Run);
            Vector3 halfKeys = new(0f, 0f, 0.5f);
            for (int i = 0; i < 600; i++)
            {
                coast = ZeroGravityRules.JetpackStep(coast, halfKeys, Run, ZeroGravityRules.JetpackThrust, Tick);
            }

            Assert.That(coast, Is.EqualTo(new Vector3(0f, 0f, 0.5f * Run)).Within(1e-4f));
        }

        [Test]
        public void JetpackStep_StaysOnThePlane_AndIgnoresNonsense()
        {
            Vector3 lifted = ZeroGravityRules.JetpackStep(new Vector3(1f, 5f, 0f), new Vector3(1f, 5f, 0f), Run, ZeroGravityRules.JetpackThrust, Tick);
            Assert.AreEqual(0f, lifted.y, "thrust never lifts a body off the deck plane");

            Vector3 kept = ZeroGravityRules.JetpackStep(new Vector3(2f, 0f, 0f), new Vector3(float.NaN, 0f, 0f), Run, ZeroGravityRules.JetpackThrust, Tick);
            Assert.That(kept, Is.EqualTo(new Vector3(2f, 0f, 0f)), "a bad ask leaves the coast alone");

            Vector3 reset = ZeroGravityRules.JetpackStep(new Vector3(float.NaN, 0f, 0f), Vector3.zero, Run, ZeroGravityRules.JetpackThrust, Tick);
            Assert.That(reset, Is.EqualTo(Vector3.zero), "a bad coast is dropped, not carried on");

            Vector3 frozen = ZeroGravityRules.JetpackStep(new Vector3(1f, 0f, 0f), new Vector3(1f, 0f, 0f), 0f, ZeroGravityRules.JetpackThrust, Tick);
            Assert.That(frozen, Is.EqualTo(new Vector3(1f, 0f, 0f)), "no top speed to thrust to, no change");
        }

        [TestCase(0.3f)]
        [TestCase(2f)]
        [TestCase(-0.4f)]
        public void SettleToDeck_BringsAFloatBackToTheDecksHeight_AndHoldsItThere(float offDeck)
        {
            float height = StationBounds.DeckHeight + offDeck;
            float first = ZeroGravityRules.SettleToDeck(height, Tick);
            Assert.AreEqual(-Mathf.Sign(offDeck) * ZeroGravityRules.SettleSpeed * Tick, first, 1e-4f, "It eases back, it doesn't snap");
            for (float time = 0f; time < 1f; time += Tick)
            {
                height += ZeroGravityRules.SettleToDeck(height, Tick);
            }

            Assert.AreEqual(StationBounds.DeckHeight, height, 1e-4f, "Within a second it is back");
            Assert.AreEqual(0f, ZeroGravityRules.SettleToDeck(StationBounds.DeckHeight, Tick), "and stays");
        }

        // Knocked up off the deck, as hard as it gets on foot; lifted by a shove; thrown down; and lifted while it tumbles.
        [TestCase(0.3f, 3f, 0f)]
        [TestCase(1.3f, 0.5f, 0f)]
        [TestCase(1f, -3f, 0f)]
        [TestCase(1.3f, 0.5f, 6f)]
        public void RagdollSink_KeepsAWeightlessRagdollBetweenTheDeckAndTheWallTops_OverOpenSpace(float height, float speed, float tumble)
        {
            const float HipsOffCentre = 0.2f;
            float lowest = float.MaxValue;
            float highest = float.MinValue;
            float hips = height;
            for (float time = 0f; time < 15f; time += Tick)
            {
                speed += ZeroGravityRules.RagdollSink(hips, speed, false, Tick);
                height += speed * Tick;
                hips = height + (HipsOffCentre * Mathf.Sin(tumble * time));
                lowest = Mathf.Min(lowest, hips);
                highest = Mathf.Max(highest, hips);
            }

            Assert.Less(highest, StationBounds.LowWallTop, "Every wall still stops it");
            Assert.Greater(lowest, StationBounds.DeckHeight, "With no floor there it still stays above the deck's height");
            Assert.AreEqual(0f, speed, 0.05f, "It comes to rest there and doesn't bob");
            Assert.Less(hips, ZeroGravityRules.RagdollFloatHeight, "low down");
        }

        [Test]
        public void RagdollSink_LeavesALowRagdollToTheFloor_AndToRise()
        {
            Assert.AreEqual(0f, ZeroGravityRules.RagdollSink(0.2f, -2f, true, Tick), "Over the deck the floor stops it");
            Assert.Greater(ZeroGravityRules.RagdollSink(0.2f, -2f, false, Tick), 0f, "Over open space nothing else does");
            Assert.AreEqual(0f, ZeroGravityRules.RagdollSink(0.5f, 1f, false, Tick), "Low down it rises as it likes");
        }

        [TestCase(true, false, true)]
        [TestCase(true, true, false)]
        [TestCase(false, false, false)]
        [TestCase(false, true, false)]
        public void ThrowPushesThrower_OnlyWhileFloatingWithNoJetpack(bool floating, bool jetpack, bool pushed)
        {
            Assert.AreEqual(pushed, ZeroGravityRules.ThrowPushesThrower(floating, jetpack));
        }
    }
}
