using NUnit.Framework;
using SS3D.Systems.Health;
using UnityEngine;

namespace EditorTests
{
    /// <summary>
    /// Limb damage on the body (health.md §5, <see cref="LimbDamageLook"/>): bruises from the Bruised tier, cuts from the
    /// Wound tier, both full at Disabled; blunt hits cut less, and a lost limb shows nothing.
    /// </summary>
    public sealed class LimbDamageLookTests
    {
        [TestCase(0f, 0f)]
        [TestCase(10f, 0f)]
        [TestCase(42.5f, 0.5f)]
        [TestCase(75f, 1f)]
        [TestCase(120f, 1f)]
        public void Bruise_RunsFromBruisedToDisabled(float brute, float expected)
        {
            Assert.AreEqual(expected, LimbDamageLook.Bruise(Zone(brute)), 1e-5f);
        }

        [TestCase(24f, 0f)]
        [TestCase(50f, 0.5f)]
        [TestCase(75f, 1f)]
        public void Cut_RunsFromWoundToDisabled(float brute, float expected)
        {
            Assert.AreEqual(expected, LimbDamageLook.Cut(Zone(brute)), 1e-5f);
        }

        [Test]
        public void BluntCutsLess_ButBruisesTheSame()
        {
            ZoneDamageState blunt = Zone(75f, bluntShare: 1f);

            Assert.AreEqual(1f - LimbDamageLook.BluntCutDamping, LimbDamageLook.Cut(blunt), 1e-5f);
            Assert.AreEqual(1f, LimbDamageLook.Bruise(blunt), 1e-5f);
        }

        [TestCase(0f, 0f, 0f)]
        [TestCase(1f, 0f, 1f)]
        [TestCase(0.25f, 0.5f, 0.5f)]
        [TestCase(0f, 1f, 0.5f)]
        public void Slash_IsTheSlashShareOfWhatIsNotBlunt(float slashShare, float bluntShare, float expected)
        {
            Assert.AreEqual(expected, LimbDamageLook.Slash(Zone(60f, slashShare, bluntShare)), 1e-5f);
        }

        [Test]
        public void SeveredZone_ShowsNothing()
        {
            ZoneDamageState zone = Zone(75f);
            zone.IsSevered = true;

            Assert.AreEqual(0f, LimbDamageLook.Bruise(zone));
            Assert.AreEqual(0f, LimbDamageLook.Cut(zone));
        }

        [Test]
        public void Fill_PutsEachZoneInItsSlot()
        {
            var detail = new HealthDebugDetail
            {
                Head = ZoneDamageState.Default,
                Chest = ZoneDamageState.Default,
                LeftArm = ZoneDamageState.Default,
                RightArm = ZoneDamageState.Default,
                LeftLeg = Zone(75f, slashShare: 1f),
                RightLeg = ZoneDamageState.Default,
                Groin = ZoneDamageState.Default,
            };
            var levels = new Vector4[LimbDamageLook.Slots];

            Assert.IsTrue(LimbDamageLook.Fill(detail, levels));
            Assert.AreEqual(new Vector4(1f, 1f, 1f, 0f), levels[(int)BodyZone.LeftLeg]);
            Assert.AreEqual(0f, levels[(int)BodyZone.RightLeg].x);
            Assert.AreEqual(Vector4.zero, levels[LimbDamageLook.Slots - 1]);
        }

        [Test]
        public void Fill_UnhurtBody_ShowsNothing()
        {
            var detail = new HealthDebugDetail
            {
                Head = Zone(9f),
                Chest = ZoneDamageState.Default,
                LeftArm = ZoneDamageState.Default,
                RightArm = ZoneDamageState.Default,
                LeftLeg = ZoneDamageState.Default,
                RightLeg = ZoneDamageState.Default,
                Groin = ZoneDamageState.Default,
            };

            Assert.IsFalse(LimbDamageLook.Fill(detail, new Vector4[LimbDamageLook.Slots]));
        }

        private static ZoneDamageState Zone(float brute, float slashShare = 0f, float bluntShare = 0f)
        {
            ZoneDamageState zone = ZoneDamageState.Default;
            zone.Brute = brute;
            zone.SlashShare = slashShare;
            zone.BluntShare = bluntShare;
            return zone;
        }
    }
}
