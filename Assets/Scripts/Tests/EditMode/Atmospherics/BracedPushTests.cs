using NUnit.Framework;
using SS3D.Systems.Atmospherics;
using UnityEngine;

namespace SS3D.Tests.EditMode.Atmospherics
{
    /// <summary>
    /// <see cref="AtmosWind.BracedPush"/>: a body walking into the wind keeps <see cref="AtmosWind.BracedHeadwayShare"/> of
    /// its walk however hard it blows; one standing, walking across or going with it takes the whole push.
    /// </summary>
    public class BracedPushTests
    {
        private static readonly Vector3 Gale = new(7f, 0f, 0f);
        private static readonly Vector3 RunIntoIt = new(-4.5f, 0f, 0f);

        [Test]
        public void ARunIntoAGale_KeepsAQuarterOfItsSpeed()
        {
            Vector3 push = AtmosWind.BracedPush(Gale, RunIntoIt);

            Assert.AreEqual(4.5f * AtmosWind.BracedHeadwayShare, (RunIntoIt + push).magnitude, 1e-4f);
        }

        [Test]
        public void ABreezeAWalkerBeats_IsLeftAlone()
        {
            Vector3 breeze = new(1f, 0f, 0f);

            Assert.AreEqual(breeze, AtmosWind.BracedPush(breeze, RunIntoIt));
        }

        [Test]
        public void StandingOrGoingWithIt_TakesTheWholePush()
        {
            Assert.AreEqual(Gale, AtmosWind.BracedPush(Gale, Vector3.zero));
            Assert.AreEqual(Gale, AtmosWind.BracedPush(Gale, -RunIntoIt));
            Assert.IsFalse(AtmosWind.IsBraced(Gale, new Vector3(0f, 0f, 4.5f)));
        }

        [Test]
        public void TheSidewaysPart_StillPushes()
        {
            Vector3 slanted = new(7f, 0f, 2f);

            Vector3 push = AtmosWind.BracedPush(slanted, RunIntoIt);

            Assert.AreEqual(2f, push.z, 1e-4f);
            Assert.Greater(-(RunIntoIt + push).x, 0f);
        }
    }
}
