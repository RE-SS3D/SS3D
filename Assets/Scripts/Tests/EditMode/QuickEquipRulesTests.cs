using System;
using System.Linq;
using NUnit.Framework;
using SS3D.Systems.Inventory.Containers;

namespace SS3D.Tests.EditMode
{
    /// <summary>The order the quick equip key tries slots in (inventory-storage.md §9).</summary>
    public class QuickEquipRulesTests
    {
        [Test]
        public void EverySlotButTheHands_IsTriedOnce()
        {
            ContainerType[] slots = Enum.GetValues(typeof(ContainerType)).Cast<ContainerType>()
                .Where(type => type is not (ContainerType.None or ContainerType.Hand)).ToArray();
            CollectionAssert.AreEquivalent(slots, QuickEquipRules.SlotOrder);
        }

        [Test]
        public void PocketsComeLast_AndTheLeftSideOfAPairFirst()
        {
            Assert.AreEqual(ContainerType.Pocket, QuickEquipRules.SlotOrder[^1], "An ID or a mask is worn, not pocketed");
            Assert.Less(IndexOf(ContainerType.ShoeLeft), IndexOf(ContainerType.ShoeRight));
            Assert.Less(IndexOf(ContainerType.GloveLeft), IndexOf(ContainerType.GloveRight));
            Assert.Less(IndexOf(ContainerType.EarLeft), IndexOf(ContainerType.EarRight));
        }

        private static int IndexOf(ContainerType type) => QuickEquipRules.SlotOrder.ToList().IndexOf(type);
    }
}
