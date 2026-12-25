using System.IO;
using System.Linq;
using NUnit.Framework;
using SS3D.UI.MachineInterface.Components;
using UnityEngine;

namespace EditorTests
{
    public class SlotShadowTests
    {
        [Test]
        public void SlotStylesUseNoFilter_ItIsBlurredAgainEveryFrame()
        {
            string styles = Path.Combine(UnityEngine.Application.dataPath, "Content/Systems/UI/MachineInterface/Components/InventorySlot.uss");

            Assert.That(File.ReadLines(styles).Where(line => line.TrimStart().StartsWith("filter:")), Is.Empty);
        }

        [Test]
        public void ItemShadowCopiesSurroundTheSprite()
        {
            Vector2[] offsets = Enumerable.Range(0, 20).Select(SlotItemShadow.Offset).ToArray();
            Vector2 middle = offsets.Aggregate(Vector2.zero, (sum, offset) => sum + offset) / offsets.Length;

            Assert.That(middle.magnitude, Is.LessThan(0.5f), "the shadow is not shifted to one side");
            Assert.That(offsets.Max(offset => offset.magnitude), Is.InRange(5f, 8f), "about three times the blur's 2.5 px");
        }

        [Test]
        public void ItemShadowFitsTheSpriteAsTheIconDoes()
        {
            Rect fitted = SlotItemShadow.Fit(new Vector2(200f, 100f), new Rect(0f, 0f, 50f, 50f));

            Assert.That(fitted, Is.EqualTo(new Rect(0f, 12.5f, 50f, 25f)));
        }

        // Icons with a transparent margin had their shadow stretched over the whole icon (owner, 2026-12-25).
        [Test]
        public void ItemShadowKeepsATrimmedSpritesMargins()
        {
            Rect part = SlotItemShadow.Trimmed(new Rect(10f, 20f, 50f, 50f), new Vector2(100f, 100f), new Rect(20f, 10f, 40f, 60f));

            Assert.That(part, Is.EqualTo(new Rect(20f, 35f, 20f, 30f)));
        }
    }
}
