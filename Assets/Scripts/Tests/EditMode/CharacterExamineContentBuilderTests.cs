using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SS3D.Systems.Examine;

namespace EditorTests
{
    public class CharacterExamineContentBuilderTests
    {
        [Test]
        public void BuildSlotsReturnsEverySlotOnceEmptyForNullInventory()
        {
            IReadOnlyList<CharacterExamineSlotContent> slots = CharacterExamineContentBuilder.BuildSlots(null);

            // One entry per slot, worn slots, both pockets and both hands, so a new slot doesn't need this test changed.
            CollectionAssert.AreEquivalent(Enum.GetValues(typeof(CharacterExamineSlot)), slots.Select(content => content.Slot));
            foreach (CharacterExamineSlotContent content in slots)
            {
                Assert.IsNull(content.ItemIcon);
                Assert.IsNull(content.ItemName);
            }
        }

        [Test]
        public void BuildSlotsIncludesBothHandSlots()
        {
            IReadOnlyList<CharacterExamineSlotContent> slots = CharacterExamineContentBuilder.BuildSlots(null);

            bool hasLeft = false;
            bool hasRight = false;
            foreach (CharacterExamineSlotContent content in slots)
            {
                hasLeft |= content.Slot == CharacterExamineSlot.HandLeft;
                hasRight |= content.Slot == CharacterExamineSlot.HandRight;
            }

            Assert.IsTrue(hasLeft);
            Assert.IsTrue(hasRight);
        }
    }
}
