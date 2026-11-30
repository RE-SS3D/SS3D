using System.Collections.Generic;
using NUnit.Framework;
using SS3D.Systems.Gamemodes;
using UnityEngine;

namespace EditorTests
{
    /// <summary>
    /// The disk pinpointer's pure rules (MVP1 M14, plan <c>disk-pinpointer.plan.md</c> todo <c>pinpointer-rules</c>):
    /// planar bearing, bands, nearest disk, the either-hand chip and stale holder messages.
    /// </summary>
    public class PinpointerRulesTests
    {
        [TestCase(0f, 5f, 0f)]
        [TestCase(5f, 0f, 90f)]
        [TestCase(0f, -5f, 180f)]
        [TestCase(-5f, 0f, 270f)]
        public void PlanarYaw_IsClockwiseFromPlusZ(float x, float z, float expected)
        {
            Assert.AreEqual(expected, PinpointerRules.PlanarYaw(Vector3.zero, new Vector3(x, 0f, z)), 0.01f);
        }

        [Test]
        public void PlanarYaw_And_Distance_IgnoreHeight()
        {
            Vector3 from = new(1f, 0f, 1f);
            Vector3 above = new(1f, 30f, 4f);

            Assert.AreEqual(0f, PinpointerRules.PlanarYaw(from, above), 0.01f);
            Assert.AreEqual(3f, PinpointerRules.PlanarDistance(from, above), 0.001f);
        }

        [TestCase(0f, PinpointerBand.Reached)]
        [TestCase(PinpointerRules.ReachedMetres, PinpointerBand.Reached)]
        [TestCase(PinpointerRules.ReachedMetres + 0.01f, PinpointerBand.Close)]
        [TestCase(PinpointerRules.CloseMetres, PinpointerBand.Close)]
        [TestCase(PinpointerRules.CloseMetres + 0.01f, PinpointerBand.Medium)]
        [TestCase(PinpointerRules.MediumMetres, PinpointerBand.Medium)]
        [TestCase(PinpointerRules.MediumMetres + 0.01f, PinpointerBand.Far)]
        [TestCase(500f, PinpointerBand.Far)]
        public void Band_FollowsTheThresholds(float distance, PinpointerBand expected)
        {
            Assert.AreEqual(expected, PinpointerRules.Band(distance, carriedByHolder: false));
        }

        [Test]
        public void Band_IsReached_WhenTheHolderCarriesTheDisk_WhateverTheDistance()
        {
            Assert.AreEqual(PinpointerBand.Reached, PinpointerRules.Band(40f, carriedByHolder: true));
        }

        [Test]
        public void Nearest_PicksTheClosestOnThePlane()
        {
            Vector3 from = Vector3.zero;
            List<Vector3> disks = new() { new(10f, 0f, 0f), new(0f, 50f, 3f), new(-6f, 0f, 0f) };

            Assert.AreEqual(1, PinpointerRules.Nearest(from, disks), "Height is ignored: the disk 50 m up is 3 m away");
        }

        [Test]
        public void Nearest_IsMinusOne_WithNoDisk()
        {
            Assert.AreEqual(-1, PinpointerRules.Nearest(Vector3.zero, new List<Vector3>()));
            Assert.AreEqual(-1, PinpointerRules.Nearest(Vector3.zero, null));
        }

        [TestCase(90f, 0f, 90f)]
        [TestCase(90f, 90f, 0f)]
        [TestCase(0f, 90f, -90f)]
        [TestCase(10f, 350f, 20f)]
        [TestCase(180f, 0f, 180f)]
        public void ScreenAngle_TurnsWithTheCamera(float worldYaw, float cameraYaw, float expected)
        {
            Assert.AreEqual(expected, PinpointerRules.ScreenAngle(worldYaw, cameraYaw), 0.01f);
        }

        [Test]
        public void Accepts_DropsMessagesFromAnEarlierHold()
        {
            Assert.IsTrue(PinpointerRules.Accepts(0, 1), "A new hold starts a newer session");
            Assert.IsTrue(PinpointerRules.Accepts(3, 3), "Same hold");
            Assert.IsFalse(PinpointerRules.Accepts(3, 2), "A late stop or bearing from the last hold is dropped");
        }

        [Test]
        public void ChipReading_IsNull_WhenNeitherHandHoldsAPinpointer()
        {
            Assert.IsNull(PinpointerRules.ChipReading(new PinpointerReading?[] { null, null }));
        }

        [Test]
        public void ChipReading_IsUnknown_UntilTheFirstReading()
        {
            PinpointerReading? reading = PinpointerRules.ChipReading(new PinpointerReading?[] { null, PinpointerReading.Unknown });

            Assert.IsNotNull(reading);
            Assert.AreEqual(PinpointerBand.Unknown, reading.Value.Band);
        }

        [Test]
        public void ChipReading_ShowsOff_OnlyWhenNoHeldPinpointerIsOn()
        {
            Assert.AreEqual(PinpointerBand.Off,
                PinpointerRules.ChipReading(new PinpointerReading?[] { PinpointerReading.Off, null }).Value.Band);
            Assert.AreEqual(PinpointerBand.Unknown,
                PinpointerRules.ChipReading(new PinpointerReading?[] { PinpointerReading.Off, PinpointerReading.Unknown }).Value.Band,
                "One that is on but waiting beats one that is off");
            Assert.AreEqual(PinpointerBand.Far,
                PinpointerRules.ChipReading(new PinpointerReading?[] { PinpointerReading.Off, new PinpointerReading(PinpointerBand.Far, 3f) }).Value.Band);
        }

        [Test]
        public void ChipReading_ShowsEitherHand_PreferringOneWithASignal()
        {
            PinpointerReading close = new(PinpointerBand.Close, 45f);

            PinpointerReading? left = PinpointerRules.ChipReading(new PinpointerReading?[] { close, null });
            PinpointerReading? right = PinpointerRules.ChipReading(new PinpointerReading?[] { PinpointerReading.Unknown, close });

            Assert.AreEqual(PinpointerBand.Close, left.Value.Band);
            Assert.AreEqual(PinpointerBand.Close, right.Value.Band, "One chip for two: the hand with a signal wins");
            Assert.AreEqual(45f, right.Value.WorldYaw);
        }
    }
}
