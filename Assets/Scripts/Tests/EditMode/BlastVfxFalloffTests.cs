using NUnit.Framework;
using SS3D.Systems.StructuralDamage;
using UnityEngine;

namespace EditorTests
{
    public class BlastVfxFalloffTests
    {
        [Test]
        public void DistanceAttenuation_FullInsideNearRange()
        {
            Assert.AreEqual(1f, BlastVfxFalloff.DistanceAttenuation(0f, 4f, 18f));
            Assert.AreEqual(1f, BlastVfxFalloff.DistanceAttenuation(4f, 4f, 18f));
        }

        [Test]
        public void DistanceAttenuation_ZeroBeyondMax()
        {
            Assert.AreEqual(0f, BlastVfxFalloff.DistanceAttenuation(18f, 4f, 18f));
            Assert.AreEqual(0f, BlastVfxFalloff.DistanceAttenuation(40f, 4f, 18f));
        }

        [Test]
        public void DistanceAttenuation_LinearBetween()
        {
            float mid = BlastVfxFalloff.DistanceAttenuation(11f, 4f, 18f);
            Assert.AreEqual(0.5f, mid, 0.001f);
        }

        [Test]
        public void Violence_OnlyGrowsPastTheBiggestCharge()
        {
            Assert.AreEqual(1f, BlastVfxFalloff.Violence(90f), "Minibomb");
            Assert.AreEqual(1f, BlastVfxFalloff.Violence(BlastVfxFalloff.ViolentYield), "X4");
            Assert.Greater(BlastVfxFalloff.Violence(SyndicateBomb.BlastYield), 1.5f, "The Syndicate bomb hits harder than any charge");
            Assert.AreEqual(BlastVfxFalloff.MaxViolence, BlastVfxFalloff.Violence(5000f));
        }

        [Test]
        public void FarShake_ADelaminationIsFeltAcrossTheStation()
        {
            // A cool N2 crystal's blast: 272 yield, 30 falloff.
            float reach = 272f / 30f;
            Assert.AreEqual(BlastVfxFalloff.DevastatingShakeShare, BlastVfxFalloff.FarShake(60f, reach));
            Assert.AreEqual(BlastVfxFalloff.QuakeShakeShare, BlastVfxFalloff.FarShake(500f, reach));
        }

        [Test]
        public void FarShake_AChargeFadesAndIsNotFeltAcrossTheStation()
        {
            // X4: 240 yield, 60 falloff.
            float reach = 4f;
            Assert.Greater(BlastVfxFalloff.FarShake(30f, reach), BlastVfxFalloff.FarShake(60f, reach));
            Assert.Less(BlastVfxFalloff.FarShake(30f, reach), BlastVfxFalloff.FarShakeShare);
            Assert.AreEqual(0f, BlastVfxFalloff.FarShake(100f, reach));
        }

        [Test]
        public void YieldScale_ClampsAroundReference()
        {
            Assert.AreEqual(1f, BlastVfxFalloff.YieldScale(120f), 0.001f);
            Assert.AreEqual(0.35f, BlastVfxFalloff.YieldScale(1f), 0.001f);
            Assert.AreEqual(2.5f, BlastVfxFalloff.YieldScale(1000f), 0.001f);
            Assert.Greater(BlastVfxFalloff.YieldScale(60f), 0.35f);
            Assert.Less(BlastVfxFalloff.YieldScale(60f), 1f);
        }

        [Test]
        public void FireCoreColor_MatchesAtmosWarmOrange()
        {
            Color c = BlastVfxCatalog.FireCoreColor;
            Assert.AreEqual(1f, c.r, 0.001f);
            Assert.AreEqual(0.55f, c.g, 0.001f);
            Assert.AreEqual(0.15f, c.b, 0.001f);
        }
    }
}
