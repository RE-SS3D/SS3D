using NUnit.Framework;
using SS3D.Systems.Inventory.Containers.Editor;
using UnityEngine;

namespace SS3D.Tests.EditMode
{
    /// <summary>
    /// The item icon baker's export (Documents/architecture/systems/inventory.md): supersampled icons are averaged down
    /// without a dark fringe, file names come from prefab names, prefabs fall into the window's tabs by folder, and
    /// smoothing never asks for a render past the cap.
    /// </summary>
    public class ItemIconBakeTests
    {
        private static readonly Color32 Clear = new(0, 0, 0, 0);
        private static readonly Color32 Red = new(240, 20, 10, 255);

        [Test]
        public void Downsample_HalfCoveredBlock_KeepsTheColourAndHalvesTheAlpha()
        {
            Color32[] source = { Red, Clear, Red, Clear };

            Color32[] result = ItemIconBake.Downsample(source, 2, 2, 2);

            Assert.AreEqual(1, result.Length);
            Assert.AreEqual(Red.r, result[0].r, "a plain average would mix in the background's black");
            Assert.AreEqual(Red.g, result[0].g);
            Assert.AreEqual(Red.b, result[0].b);
            Assert.AreEqual(128, result[0].a);
        }

        [Test]
        public void Downsample_EmptyBlock_StaysTransparent()
        {
            Color32[] result = ItemIconBake.Downsample(new[] { Clear, Clear, Clear, Clear }, 2, 2, 2);

            Assert.AreEqual(Clear, result[0]);
        }

        [Test]
        public void Downsample_AveragesEachBlockInRowOrder()
        {
            Color32 blue = new(0, 0, 200, 255);
            // 4 × 2: left block red, right block blue; Unity's pixel order is rows from the bottom.
            Color32[] source = { Red, Red, blue, blue, Red, Red, blue, blue };

            Color32[] result = ItemIconBake.Downsample(source, 4, 2, 2);

            Assert.AreEqual(2, result.Length);
            Assert.AreEqual(Red, result[0]);
            Assert.AreEqual(blue, result[1]);
        }

        [Test]
        public void Downsample_FactorOne_ReturnsACopy()
        {
            Color32[] source = { Red };

            Color32[] result = ItemIconBake.Downsample(source, 1, 1, 1);

            Assert.AreNotSame(source, result);
            Assert.AreEqual(Red, result[0]);
        }

        [TestCase("ScrewdriverBlue", "screwdriver-blue")]
        [TestCase("PDA", "pda")]
        [TestCase("C20r", "c20r")]
        [TestCase("C20R", "c20r")]
        [TestCase("PDAHolder", "pda-holder")]
        [TestCase("Jumpsuit Engineer (old)", "jumpsuit-engineer-old")]
        [TestCase("Stamp_Captain2", "stamp-captain2")]
        [TestCase("Tank3Oxygen", "tank3-oxygen")]
        [TestCase("___", "item")]
        public void FileStem_LowerCaseWordsJoinedByHyphens(string prefabName, string expected)
        {
            Assert.AreEqual(expected, ItemIconBake.FileStem(prefabName));
        }

        [TestCase("Assets/Content/WorldObjects/Items/Clothing/JumpsuitGrey.prefab", "Clothing")]
        [TestCase("Assets/Content/WorldObjects/Items/Functional/Tools/Engineering/Crowbar.prefab", "Functional")]
        [TestCase("Assets/Content/WorldObjects/Entities/Humanoids/Human/HumanOrgans/Heart.prefab", "Entities")]
        [TestCase("Assets/Content/WorldObjects/Items/Loose.prefab", ItemIconCatalog.Other)]
        [TestCase("Assets/Content/Somewhere/Else.prefab", ItemIconCatalog.Other)]
        public void CategoryOf_IsTheFolderUnderItemsOrWorldObjects(string path, string expected)
        {
            Assert.AreEqual(expected, ItemIconCatalog.CategoryOf(path));
        }

        [TestCase(128, 4, 4)]
        [TestCase(512, 4, 4)]
        [TestCase(1024, 4, 2)]
        [TestCase(1024, 2, 2)]
        [TestCase(256, 1, 1)]
        public void EffectiveSmoothing_KeepsTheRenderUnderTheCap(int size, int smoothing, int expected)
        {
            ItemIconBakeSettings settings = new() { Size = size, Smoothing = smoothing };

            Assert.AreEqual(expected, settings.EffectiveSmoothing);
            Assert.LessOrEqual(size * settings.EffectiveSmoothing, ItemIconBakeSettings.MaxRenderSize);
        }
    }
}
