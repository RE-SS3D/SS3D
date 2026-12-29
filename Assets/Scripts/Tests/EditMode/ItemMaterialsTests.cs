using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using SS3D.Systems.Inventory.Items;
using UnityEditor;
using UnityEngine;

namespace SS3D.Tests.EditMode
{
    /// <summary>What items are made of (<see cref="ItemMaterials"/>), as the recycler pays for them (design disposal.md "The trash room").</summary>
    public sealed class ItemMaterialsTests
    {
        private const string Root = "Assets/Content/WorldObjects/Items/";

        /// <summary>Kinds that are all of metal or glass in /tg/, by folder: a new one that says nothing would vanish in the recycler.</summary>
        private static readonly string[] AllMetal =
        {
            "Functional/Parts/CircuitBoards", "Functional/Parts/MachineParts", "Functional/Parts/Pipes", "Functional/Parts/PowerCells",
            "Functional/Parts/Robotics", "Functional/Generic/Tanks", "Functional/Generic/Stamps", "Functional/Tools/Engineering",
        };

        [Test]
        public void EveryToolAndMachinePart_SaysWhatItIsMadeOf()
        {
            string[] silent = AssetDatabase.FindAssets("t:Prefab", AllMetal.Select(folder => Root + folder).ToArray())
                .Select(AssetDatabase.GUIDToAssetPath)
                .Where(path => AssetDatabase.LoadAssetAtPath<GameObject>(path).TryGetComponent(out Item _) && AmountsOf(path).IsNothing)
                .Select(Path.GetFileNameWithoutExtension).ToArray();
            CollectionAssert.IsEmpty(silent, "without ItemMaterials: " + string.Join(", ", silent));
        }

        [TestCase("Functional/Generic/FloorTileKitchen", 0.25f, 0f)]
        [TestCase("Functional/Generic/Tanks/OxygenTank", 1f, 0f)]
        [TestCase("Functional/Tools/Kitchen/KitchenKnife", 6f, 0f)]
        [TestCase("Functional/Parts/PowerCells/PowerCell", 0.7f, 0.05f)]
        [TestCase("Functional/Parts/PowerCells/MegacellHigh", 1.2f, 0.3f)]
        [TestCase("Functional/Generic/Identification/JanitorPDA", 0.3f, 0.1f)]
        [TestCase("Functional/Generic/DataDisks/DataDiskCargo", 0f, 1f)]
        public void AVariantAndItsBase_HaveTgsAmounts(string item, float steel, float glass)
        {
            MaterialAmounts amounts = AmountsOf(Root + item + ".prefab");
            Assert.AreEqual(steel, amounts.Steel, 0.0001f);
            Assert.AreEqual(glass, amounts.Glass, 0.0001f);
        }

        private static MaterialAmounts AmountsOf(string path)
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            Assert.IsNotNull(prefab, path);
            return prefab.TryGetComponent(out ItemMaterials materials) ? materials.Amounts : default;
        }
    }
}
