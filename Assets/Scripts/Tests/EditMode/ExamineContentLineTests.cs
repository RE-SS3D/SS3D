using System.Collections.Generic;
using NUnit.Framework;
using SS3D.Systems.Combat;
using SS3D.Systems.Electricity;
using SS3D.Systems.Examine;
using UnityEngine;

namespace EditorTests
{
    /// <summary>Phase 3 content lines (examine.md §7): bands and wording of the new providers.</summary>
    public class ExamineContentLineTests
    {
        [Test]
        public void GunLinesCountRoundsOrChargesAndFlagEmpty()
        {
            Assert.AreEqual("Rounds: 12.", ExamineKeywordFormatter.StripTags(RangedWeaponRoundsReadout.Line(energy: false, 12, 30)));
            Assert.AreEqual("Charge: 3 shots.", ExamineKeywordFormatter.StripTags(RangedWeaponRoundsReadout.Line(energy: true, 3, 3)));
            Assert.AreEqual("Magazine empty.", ExamineKeywordFormatter.StripTags(RangedWeaponRoundsReadout.Line(false, 0, 30)));
            StringAssert.Contains("<k=warn>empty</k>", RangedWeaponRoundsReadout.Line(true, 0, 20));
        }

        [TestCase(true, 4, "warn")]
        [TestCase(true, 5, "amount")]
        [TestCase(false, 1, "amount")]
        public void AChargeBelowAQuarterWarns_RoundsDoNot(bool energy, int rounds, string tag)
        {
            StringAssert.Contains($"<k={tag}>{rounds}", RangedWeaponRoundsReadout.Line(energy, rounds, 20));
        }

        [TestCase(0, "<k=warn>0 cr</k>")]
        [TestCase(120, "<k=amount>120 cr</k>")]
        public void NoMoneyWarns(int credits, string expected)
        {
            Assert.AreEqual(expected, IdentificationCardExaminable.MoneyAmount(credits));
        }

        [Test]
        public void PowerConsumerSaysPoweredOrUnpoweredAtAnyRange()
        {
            GameObject host = new("Consumer");
            try
            {
                BasicPowerConsumer consumer = host.AddComponent<BasicPowerConsumer>();
                List<ExamineSection> sections = new();

                consumer.PowerStatus = PowerStatus.Inactive;
                consumer.AppendSections(null, sections);
                consumer.PowerStatus = PowerStatus.Powered;
                consumer.AppendSections(null, sections);

                Assert.AreEqual(2, sections.Count);
                Assert.AreEqual("<k=warn>Unpowered</k>.", sections[0].Text);
                Assert.AreEqual("<k=good>Powered</k>.", sections[1].Text);
                Assert.AreEqual(ExamineBand.Any, sections[0].Band);
            }
            finally
            {
                Object.DestroyImmediate(host);
            }
        }
    }
}
