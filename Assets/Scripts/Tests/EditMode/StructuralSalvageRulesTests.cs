using System;
using System.Collections.Generic;
using NUnit.Framework;
using SS3D.Systems.Assembly;
using SS3D.Systems.StructuralDamage;
using SS3D.Systems.Tile;
using UnityEngine;
using Object = UnityEngine.Object;

namespace EditorTests
{
    public class StructuralSalvageRulesTests
    {
        [TestCase(-1, ExpectedResult = 0)]
        [TestCase(0, ExpectedResult = 0)]
        [TestCase(1, ExpectedResult = 1)]
        [TestCase(2, ExpectedResult = 1)]
        [TestCase(3, ExpectedResult = 1)]
        [TestCase(4, ExpectedResult = 2)]
        [TestCase(5, ExpectedResult = 2)]
        public int DegradedCount_HalvesRoundedDownWithMinimumOne(int cleanCount)
        {
            return StructuralSalvageRules.DegradedCount(cleanCount);
        }

        [Test]
        public void DegradeMaterial_ShattersGlassSheetIntoGlassShard()
        {
            Assert.AreEqual(AssemblyNames.GlassShard, StructuralSalvageRules.DegradeMaterial(AssemblyNames.GlassSheet));
            Assert.AreEqual(AssemblyNames.SteelSheet, StructuralSalvageRules.DegradeMaterial(AssemblyNames.SteelSheet));
            Assert.AreEqual(AssemblyNames.WoodPlank, StructuralSalvageRules.DegradeMaterial(AssemblyNames.WoodPlank));
        }

        [Test]
        public void EveryConstructibleFurnitureRemoveRule_HasDegradedSalvageDrops()
        {
            HashSet<string> checkedNodes = new(StringComparer.Ordinal);
            List<StructuralSalvageDrop> drops = new(2);

            foreach (AssemblyStepRule rule in AssemblyFurnitureRecipes.Steps)
            {
                if (rule.Outcome != AssemblyOutcomeKind.RemoveTile
                    || rule.Layer != TileLayer.FurnitureBase
                    || string.IsNullOrEmpty(rule.FromNode)
                    || !checkedNodes.Add(rule.FromNode))
                {
                    continue;
                }

                drops.Clear();
                bool hasDrops = StructuralSalvageRules.TryGetDropsByAssetName(rule.FromNode, drops);
                Assert.IsTrue(hasDrops, $"Expected salvage drops for constructible furniture '{rule.FromNode}'.");
                Assert.Greater(drops.Count, 0, $"Expected at least one drop for '{rule.FromNode}'.");

                foreach (StructuralSalvageDrop drop in drops)
                {
                    Assert.IsFalse(string.IsNullOrEmpty(drop.AssetName), $"Empty drop asset for '{rule.FromNode}'.");
                    Assert.Greater(drop.Count, 0, $"Non-positive drop count for '{rule.FromNode}'.");
                    Assert.AreNotEqual(AssemblyNames.GlassSheet, drop.AssetName,
                        $"Destroyed furniture '{rule.FromNode}' should drop GlassShard instead of intact GlassSheet.");
                }
            }

            Assert.Greater(checkedNodes.Count, 0, "Expected at least one constructible furniture RemoveTile rule.");
        }

        [Test]
        public void SpotCheckFurnitureSalvageYields()
        {
            AssertDrops(AssemblyNames.TableFrameSteel, (AssemblyNames.SteelRod, 1));
            AssertDrops(AssemblyNames.TableSteel, (AssemblyNames.SteelSheet, 1), (AssemblyNames.SteelRod, 1));
            AssertDrops(AssemblyNames.TableGlass, (AssemblyNames.GlassShard, 1), (AssemblyNames.SteelRod, 1));
            AssertDrops(AssemblyNames.TableFrameWood, (AssemblyNames.WoodPlank, 1));
            AssertDrops(AssemblyNames.TableWood, (AssemblyNames.WoodPlank, 1));
            AssertDrops(AssemblyNames.TablePoker, (AssemblyNames.FloorTileCarpet, 1), (AssemblyNames.WoodPlank, 1));
            AssertDrops(AssemblyNames.OfficeChair, (AssemblyNames.SteelSheet, 2));
            AssertDrops("OfficeChairBlue", (AssemblyNames.SteelSheet, 2));
            AssertDrops("OfficeChairGrey", (AssemblyNames.SteelSheet, 2));
            AssertDrops("DinnerBooth", (AssemblyNames.SteelSheet, 1));
            AssertDrops("Locker", (AssemblyNames.SteelSheet, 1));
            AssertDrops("LockerWardrobeBlue", (AssemblyNames.SteelSheet, 1));
            AssertDrops("LockerReinforced", (AssemblyNames.SteelReinforcedSheet, 1));
            AssertDrops("LockerFreezerReinforced", (AssemblyNames.SteelReinforcedSheet, 1));
        }

        [TestCase("PlantEarth")]
        [TestCase("PlantExotic")]
        [TestCase("PlasticChair")]
        [TestCase("PlasticChairWhite")]
        [TestCase("PlasticChairBlue")]
        [TestCase("UnknownFurnitureAsset")]
        [TestCase("")]
        public void NonSalvageableFurniture_DropsNothing(string assetName)
        {
            List<StructuralSalvageDrop> drops = new();
            Assert.IsFalse(StructuralSalvageRules.TryGetDropsByAssetName(assetName, drops));
            Assert.IsEmpty(drops);
        }

        [Test]
        public void TryGetDrops_IgnoresNonFurnitureLayersAndNull()
        {
            List<StructuralSalvageDrop> drops = new();
            Assert.IsFalse(StructuralSalvageRules.TryGetDrops(null, drops));
            Assert.IsEmpty(drops);

            TileObjectSo nonFurniture = ScriptableObject.CreateInstance<TileObjectSo>();
            try
            {
                nonFurniture.name = AssemblyNames.TableSteel;
                nonFurniture.layer = TileLayer.Turf;
                Assert.IsFalse(StructuralSalvageRules.TryGetDrops(nonFurniture, drops));
                Assert.IsEmpty(drops);

                nonFurniture.layer = TileLayer.FurnitureBase;
                Assert.IsTrue(StructuralSalvageRules.TryGetDrops(nonFurniture, drops));
                Assert.AreEqual(2, drops.Count);
            }
            finally
            {
                Object.DestroyImmediate(nonFurniture);
            }
        }

        private static void AssertDrops(string furnitureAsset, params (string asset, int count)[] expected)
        {
            List<StructuralSalvageDrop> drops = new();
            bool ok = StructuralSalvageRules.TryGetDropsByAssetName(furnitureAsset, drops);
            Assert.IsTrue(ok, $"Expected drops for '{furnitureAsset}'.");
            Assert.AreEqual(expected.Length, drops.Count, $"Drop count mismatch for '{furnitureAsset}'.");

            for (int i = 0; i < expected.Length; i++)
            {
                Assert.AreEqual(expected[i].asset, drops[i].AssetName,
                    $"Drop[{i}] asset mismatch for '{furnitureAsset}'.");
                Assert.AreEqual(expected[i].count, drops[i].Count,
                    $"Drop[{i}] count mismatch for '{furnitureAsset}'.");
            }
        }
    }
}
