using System;
using System.Collections.Generic;
using NUnit.Framework;
using SS3D.Systems.Assembly;
using SS3D.Systems.Construction;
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
        [TestCase(10, ExpectedResult = 5)]
        public int DegradedCount_HalvesRoundedDownWithMinimumOne(int cleanCount)
        {
            return StructuralSalvageRules.DegradedCount(cleanCount);
        }

        [Test]
        public void DegradeMaterial_ShattersGlassSheetsIntoGlassShard()
        {
            Assert.AreEqual(AssemblyNames.GlassShard, StructuralSalvageRules.DegradeMaterial(AssemblyNames.GlassSheet));
            Assert.AreEqual(AssemblyNames.GlassShard, StructuralSalvageRules.DegradeMaterial(AssemblyNames.GlassReinforcedSheet));
            Assert.AreEqual(AssemblyNames.SteelSheet, StructuralSalvageRules.DegradeMaterial(AssemblyNames.SteelSheet));
            Assert.AreEqual(AssemblyNames.WoodPlank, StructuralSalvageRules.DegradeMaterial(AssemblyNames.WoodPlank));
        }

        [Test]
        public void EveryConstructibleRemoveTileRule_HasDegradedSalvageDrops()
        {
            HashSet<string> checkedNodes = new(StringComparer.Ordinal);
            List<StructuralSalvageDrop> drops = new(3);

            foreach (AssemblyStepRule rule in AssemblyRecipes.Steps)
            {
                if (rule.Outcome != AssemblyOutcomeKind.RemoveTile || string.IsNullOrEmpty(rule.FromNode))
                {
                    continue;
                }

                if (string.Equals(rule.FromNode, AssemblyNodes.FloorTurf, StringComparison.Ordinal))
                {
                    continue;
                }

                string assetName = string.Equals(rule.FromNode, AssemblyNodes.FrameEmpty, StringComparison.Ordinal)
                    ? AssemblyNames.AssemblyFrame
                    : rule.FromNode;

                if (!checkedNodes.Add(assetName))
                {
                    continue;
                }

                drops.Clear();
                bool hasDrops = StructuralSalvageRules.TryGetDropsByAssetName(assetName, drops);
                Assert.IsTrue(hasDrops, $"Expected salvage drops for constructible tile '{assetName}'.");
                Assert.Greater(drops.Count, 0, $"Expected at least one drop for '{assetName}'.");

                foreach (StructuralSalvageDrop drop in drops)
                {
                    Assert.IsFalse(string.IsNullOrEmpty(drop.AssetName), $"Empty drop asset for '{assetName}'.");
                    Assert.Greater(drop.Count, 0, $"Non-positive drop count for '{assetName}'.");
                    Assert.AreNotEqual(AssemblyNames.GlassSheet, drop.AssetName,
                        $"Destroyed tile '{assetName}' should drop GlassShard instead of intact GlassSheet.");
                    Assert.AreNotEqual(AssemblyNames.GlassReinforcedSheet, drop.AssetName,
                        $"Destroyed tile '{assetName}' should drop GlassShard instead of intact GlassReinforcedSheet.");
                }
            }

            Assert.Greater(checkedNodes.Count, 0, "Expected at least one constructible RemoveTile rule.");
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

        [Test]
        public void WallsGirdersGrillesAndWindowFrames_DropExpectedSalvage()
        {
            AssertDrops(AssemblyNames.Wall, (AssemblyNames.SteelSheet, 2));
            AssertDrops("DualGridSteelWall", (AssemblyNames.SteelSheet, 2));
            AssertDrops("SteelWallReinforced", (AssemblyNames.SteelReinforcedSheet, 1), (AssemblyNames.SteelSheet, 1));
            AssertDrops("DualGridSteelWallReinforced", (AssemblyNames.SteelReinforcedSheet, 1), (AssemblyNames.SteelSheet, 1));
            AssertDrops(AssemblyNames.Girder, (AssemblyNames.SteelSheet, 1));
            AssertDrops(AssemblyNames.GirderPlated, (AssemblyNames.SteelSheet, 2));
            AssertDrops(AssemblyNames.WindowFrame, (AssemblyNames.SteelSheet, 1));
            AssertDrops(AssemblyNames.WindowFrameReinforced, (AssemblyNames.SteelSheet, 1));
            AssertDrops(GlassPanelRules.Grille, (AssemblyNames.SteelRod, 1));
            AssertDrops(GlassPanelRules.GlassPanel, (AssemblyNames.GlassShard, 1));
            AssertDrops("DualGridShuttleWall", (AssemblyNames.SteelReinforcedSheet, 1), (AssemblyNames.SteelSheet, 1));
            AssertDrops(GlassPanelRules.ShuttleWindow, (AssemblyNames.GlassShard, 1), (AssemblyNames.SteelRod, 1),
                (AssemblyNames.SteelSheet, 1));
            Assert.IsTrue(StructuralSalvageRules.IsWallWithGirderCore("DualGridShuttleWall"));
        }

        [Test]
        public void WholeWindowDestruction_DropsGlassAndFrameSalvage()
        {
            AssertDrops(AssemblyNames.Window, (AssemblyNames.GlassShard, 1), (AssemblyNames.SteelSheet, 1));
            AssertDrops("DualGridSteelWindow", (AssemblyNames.GlassShard, 1), (AssemblyNames.SteelSheet, 1));
            AssertDrops("SteelWindowReinforced", (AssemblyNames.GlassShard, 1), (AssemblyNames.SteelRod, 1), (AssemblyNames.SteelSheet, 1));
            AssertDrops("DualGridSteelWindowReinforced", (AssemblyNames.GlassShard, 1), (AssemblyNames.SteelRod, 1), (AssemblyNames.SteelSheet, 1));
        }

        [Test]
        public void WallDowngradeToGirder_MatchesTgStationThresholdAndDropsPlatingOnly()
        {
            List<StructuralSalvageDrop> drops = new();
            TileObjectSo wall = CreateTileSo("DualGridSteelWall", TileLayer.Turf, TileObjectGenericType.Wall);
            TileObjectSo reinforcedWall = CreateTileSo("DualGridSteelWallReinforced", TileLayer.Turf, TileObjectGenericType.Wall, reinforced: true);
            reinforcedWall.structuralMaxIntegrity = 160f;
            TileObjectSo plated = CreateTileSo(AssemblyNames.GirderPlated, TileLayer.Turf, TileObjectGenericType.Wall);
            TileObjectSo girder = CreateTileSo(AssemblyNames.Girder, TileLayer.Turf, TileObjectGenericType.Wall);
            try
            {
                // Gunfire, melee, and moderate blasts strip steel walls down to a SteelGirder.
                Assert.IsTrue(StructuralSalvageRules.ShouldDowngradeWallToGirder(wall, StructuralDamageSource.Ranged, 20f));
                Assert.IsTrue(StructuralSalvageRules.ShouldDowngradeWallToGirder(wall, StructuralDamageSource.Melee, 20f));
                Assert.IsTrue(StructuralSalvageRules.ShouldDowngradeWallToGirder(wall, StructuralDamageSource.Blast, 120f));
                Assert.IsTrue(StructuralSalvageRules.ShouldDowngradeWallToGirder(plated, StructuralDamageSource.Blast, 120f));
                Assert.IsTrue(StructuralSalvageRules.ShouldDowngradeWallToGirder(reinforcedWall, StructuralDamageSource.Blast, 200f));

                // Devastating blasts (>= 1.5x max integrity) obliterate the girder too.
                Assert.IsFalse(StructuralSalvageRules.ShouldDowngradeWallToGirder(wall, StructuralDamageSource.Blast, 150f));
                Assert.IsFalse(StructuralSalvageRules.ShouldDowngradeWallToGirder(reinforcedWall, StructuralDamageSource.Blast, 240f));

                // A bare girder never downgrades to itself.
                Assert.IsFalse(StructuralSalvageRules.ShouldDowngradeWallToGirder(girder, StructuralDamageSource.Ranged, 20f));
                Assert.IsFalse(StructuralSalvageRules.ShouldDowngradeWallToGirder(null, StructuralDamageSource.Ranged, 20f));

                // Plating-only drops when stripping to a girder (remaining steel stays in the girder).
                Assert.IsTrue(StructuralSalvageRules.TryGetWallDowngradeDrops(wall, drops));
                AssertExpectedDrops(drops, (AssemblyNames.SteelSheet, 1));

                drops.Clear();
                Assert.IsTrue(StructuralSalvageRules.TryGetWallDowngradeDrops(plated, drops));
                AssertExpectedDrops(drops, (AssemblyNames.SteelSheet, 1));

                drops.Clear();
                Assert.IsTrue(StructuralSalvageRules.TryGetWallDowngradeDrops(reinforcedWall, drops));
                AssertExpectedDrops(drops, (AssemblyNames.SteelReinforcedSheet, 1));

                drops.Clear();
                Assert.IsFalse(StructuralSalvageRules.TryGetWallDowngradeDrops(girder, drops));
                Assert.IsEmpty(drops);
            }
            finally
            {
                Object.DestroyImmediate(wall);
                Object.DestroyImmediate(reinforcedWall);
                Object.DestroyImmediate(plated);
                Object.DestroyImmediate(girder);
            }
        }

        [Test]
        public void GlazedWindowGlassBreak_DropsShardAndReinforcedRod()
        {
            List<StructuralSalvageDrop> drops = new();

            TileObjectSo standard = CreateTileSo("DualGridSteelWindow", TileLayer.Turf, TileObjectGenericType.Wall, reinforced: false);
            TileObjectSo reinforced = CreateTileSo("DualGridSteelWindowReinforced", TileLayer.Turf, TileObjectGenericType.Wall, reinforced: true);
            TileObjectSo emptyFrame = CreateTileSo(WindowFrameRules.Frame, TileLayer.Turf, TileObjectGenericType.Wall, reinforced: false);
            TileObjectSo wall = CreateTileSo(AssemblyNames.Wall, TileLayer.Turf, TileObjectGenericType.Wall, reinforced: false);
            try
            {
                Assert.IsTrue(StructuralSalvageRules.TryGetGlassBreakDrops(standard, drops));
                AssertExpectedDrops(drops, (AssemblyNames.GlassShard, 1));

                drops.Clear();
                Assert.IsTrue(StructuralSalvageRules.TryGetGlassBreakDrops(reinforced, drops));
                AssertExpectedDrops(drops, (AssemblyNames.GlassShard, 1), (AssemblyNames.SteelRod, 1));

                drops.Clear();
                Assert.IsFalse(StructuralSalvageRules.TryGetGlassBreakDrops(emptyFrame, drops));
                Assert.IsEmpty(drops);

                Assert.IsFalse(StructuralSalvageRules.TryGetGlassBreakDrops(wall, drops));
                Assert.IsEmpty(drops);

                Assert.IsFalse(StructuralSalvageRules.TryGetGlassBreakDrops((TileObjectSo)null, drops));
                Assert.IsEmpty(drops);
            }
            finally
            {
                Object.DestroyImmediate(standard);
                Object.DestroyImmediate(reinforced);
                Object.DestroyImmediate(emptyFrame);
                Object.DestroyImmediate(wall);
            }
        }

        [Test]
        public void MachineFramesAndConstructibleMachines_DropDegradedStructuralMaterials()
        {
            AssertDrops(AssemblyNames.AssemblyFrame, (AssemblyNames.SteelSheet, 2));
            AssertDrops("MachineFrame", (AssemblyNames.SteelSheet, 2));
            AssertDrops(AssemblyNames.PowerCellCharger, (AssemblyNames.SteelSheet, 2), (AssemblyNames.ElectricalCable, 2));
            AssertDrops(AssemblyNames.Microwave, (AssemblyNames.SteelSheet, 2), (AssemblyNames.ElectricalCable, 3), (AssemblyNames.GlassShard, 1));
            AssertDrops(AssemblyNames.JukeboxBlueGreen, (AssemblyNames.SteelSheet, 2), (AssemblyNames.ElectricalCable, 3), (AssemblyNames.GlassShard, 1));
            AssertDrops(AssemblyNames.PacManGenerator, (AssemblyNames.SteelSheet, 5), (AssemblyNames.ElectricalCable, 5));
            AssertDrops(AssemblyNames.CargoPad, (AssemblyNames.SteelSheet, 2), (AssemblyNames.ElectricalCable, 3));

            // Violent destruction must never drop intact circuit boards or delicate stock parts.
            List<StructuralSalvageDrop> drops = new();
            foreach (AssemblyBoardRecipe board in AssemblyRecipes.Boards)
            {
                drops.Clear();
                Assert.IsTrue(StructuralSalvageRules.TryGetDropsByAssetName(board.MachineAssetName, drops),
                    $"Expected salvage drops for constructible machine '{board.MachineAssetName}'.");
                foreach (StructuralSalvageDrop drop in drops)
                {
                    Assert.IsFalse(AssemblyRecipes.IsCircuitBoard(drop.AssetName),
                        $"Destroyed machine '{board.MachineAssetName}' should not drop intact circuit board '{drop.AssetName}'.");
                    Assert.AreNotEqual(AssemblyNames.Capacitor, drop.AssetName);
                    Assert.AreNotEqual(AssemblyNames.MicroLaser, drop.AssetName);
                    Assert.AreNotEqual(AssemblyNames.MatterBin, drop.AssetName);
                }
            }
        }

        [Test]
        public void DoorsAndFirelocks_DropSteelAndGlassShardWhenGlazed()
        {
            List<StructuralSalvageDrop> drops = new();
            TileObjectSo airlock = CreateTileSo("AirlockEngineering", TileLayer.Turf, TileObjectGenericType.Door);
            TileObjectSo glassAirlock = CreateTileSo("AirlockSecurityDoubleGlass", TileLayer.Turf, TileObjectGenericType.Door);
            TileObjectSo firelock = CreateTileSo("Firelock", TileLayer.Firelock, TileObjectGenericType.Door);
            TileObjectSo glassFirelock = CreateTileSo("FirelockGlass", TileLayer.Firelock, TileObjectGenericType.Door);
            try
            {
                Assert.IsTrue(StructuralSalvageRules.TryGetDrops(airlock, drops));
                AssertExpectedDrops(drops, (AssemblyNames.SteelSheet, 2));

                drops.Clear();
                Assert.IsTrue(StructuralSalvageRules.TryGetDrops(glassAirlock, drops));
                AssertExpectedDrops(drops, (AssemblyNames.SteelSheet, 2), (AssemblyNames.GlassShard, 1));

                drops.Clear();
                Assert.IsTrue(StructuralSalvageRules.TryGetDrops(firelock, drops));
                AssertExpectedDrops(drops, (AssemblyNames.SteelSheet, 1));

                drops.Clear();
                Assert.IsTrue(StructuralSalvageRules.TryGetDrops(glassFirelock, drops));
                AssertExpectedDrops(drops, (AssemblyNames.SteelSheet, 1), (AssemblyNames.GlassShard, 1));
            }
            finally
            {
                Object.DestroyImmediate(airlock);
                Object.DestroyImmediate(glassAirlock);
                Object.DestroyImmediate(firelock);
                Object.DestroyImmediate(glassFirelock);
            }
        }

        [Test]
        public void LooseFloorTiles_DropMatchingItemForEveryPryableKindAndNothingForNonPryable()
        {
            List<StructuralSalvageDrop> drops = new();

            foreach ((string turf, string item, string _, bool _) in ConstructionFloorTiles.Kinds)
            {
                TileObjectSo floor = CreateTileSo(turf, TileLayer.Turf, TileObjectGenericType.Floor);
                try
                {
                    drops.Clear();
                    Assert.IsTrue(StructuralSalvageRules.TryGetFloorDrops(floor, drops), $"Expected loose tile drop for '{turf}'.");
                    AssertExpectedDrops(drops, (item, 1));

                    drops.Clear();
                    Assert.IsTrue(StructuralSalvageRules.TryGetDrops(floor, drops), $"Expected TryGetDrops floor match for '{turf}'.");
                    AssertExpectedDrops(drops, (item, 1));
                }
                finally
                {
                    Object.DestroyImmediate(floor);
                }
            }

            foreach ((string turf, string _) in ConstructionFloorTiles.NotPryable)
            {
                TileObjectSo nonPryable = CreateTileSo(turf, TileLayer.Turf, TileObjectGenericType.Floor);
                try
                {
                    drops.Clear();
                    Assert.IsFalse(StructuralSalvageRules.TryGetFloorDrops(nonPryable, drops), $"Expected no drop for non-pryable '{turf}'.");
                    Assert.IsFalse(StructuralSalvageRules.TryGetDrops(nonPryable, drops));
                    Assert.IsEmpty(drops);
                }
                finally
                {
                    Object.DestroyImmediate(nonPryable);
                }
            }

            TileObjectSo plenum = CreateTileSo(AssemblyNames.Plenum, TileLayer.Plenum, TileObjectGenericType.Plenum);
            try
            {
                drops.Clear();
                Assert.IsFalse(StructuralSalvageRules.TryGetFloorDrops(plenum, drops));
                Assert.IsFalse(StructuralSalvageRules.TryGetDrops(plenum, drops));
                Assert.IsEmpty(drops);
            }
            finally
            {
                Object.DestroyImmediate(plenum);
            }
        }

        [TestCase("PlantEarth")]
        [TestCase("PlantExotic")]
        [TestCase("PlasticChair")]
        [TestCase("PlasticChairWhite")]
        [TestCase("PlasticChairBlue")]
        [TestCase("UnknownFurnitureAsset")]
        [TestCase("")]
        public void NonSalvageableAssets_DropNothing(string assetName)
        {
            List<StructuralSalvageDrop> drops = new();
            Assert.IsFalse(StructuralSalvageRules.TryGetDropsByAssetName(assetName, drops));
            Assert.IsEmpty(drops);
        }

        [Test]
        public void TryGetDrops_EnforcesTileLayerAndHandlesNull()
        {
            List<StructuralSalvageDrop> drops = new();
            Assert.IsFalse(StructuralSalvageRules.TryGetDrops(null, drops));
            Assert.IsEmpty(drops);

            TileObjectSo tile = ScriptableObject.CreateInstance<TileObjectSo>();
            try
            {
                tile.name = AssemblyNames.TableSteel;
                tile.layer = TileLayer.Turf;
                Assert.IsFalse(StructuralSalvageRules.TryGetDrops(tile, drops));
                Assert.IsEmpty(drops);

                tile.layer = TileLayer.FurnitureBase;
                Assert.IsTrue(StructuralSalvageRules.TryGetDrops(tile, drops));
                Assert.AreEqual(2, drops.Count);

                drops.Clear();
                tile.name = AssemblyNames.Wall;
                tile.layer = TileLayer.FurnitureBase;
                Assert.IsFalse(StructuralSalvageRules.TryGetDrops(tile, drops));
                Assert.IsEmpty(drops);

                tile.layer = TileLayer.Turf;
                Assert.IsTrue(StructuralSalvageRules.TryGetDrops(tile, drops));
                AssertExpectedDrops(drops, (AssemblyNames.SteelSheet, 2));

                drops.Clear();
                tile.name = GlassPanelRules.Grille;
                tile.layer = TileLayer.Turf;
                Assert.IsFalse(StructuralSalvageRules.TryGetDrops(tile, drops));
                Assert.IsEmpty(drops);

                tile.layer = TileLayer.FurnitureBase;
                Assert.IsTrue(StructuralSalvageRules.TryGetDrops(tile, drops));
                AssertExpectedDrops(drops, (AssemblyNames.SteelRod, 1));
            }
            finally
            {
                Object.DestroyImmediate(tile);
            }
        }

        [Test]
        public void DevastatingBlasts_VaporizeSalvageWhileNonBlastPreservesFullDegradedYield()
        {
            List<StructuralSalvageDrop> drops = new();
            TileObjectSo wall = CreateTileSo("DualGridSteelWall", TileLayer.Turf, TileObjectGenericType.Wall);
            TileObjectSo reinforcedWall = CreateTileSo("DualGridSteelWallReinforced", TileLayer.Turf, TileObjectGenericType.Wall, reinforced: true);
            reinforcedWall.structuralMaxIntegrity = 160f;
            TileObjectSo window = CreateTileSo("DualGridSteelWindowReinforced", TileLayer.Turf, TileObjectGenericType.Wall, reinforced: true);
            TileObjectSo door = CreateTileSo("AirlockSecurityDoubleGlass", TileLayer.Turf, TileObjectGenericType.Door);
            TileObjectSo table = CreateTileSo(AssemblyNames.TableSteel, TileLayer.FurnitureBase, TileObjectGenericType.Table);
            table.specificType = TileObjectSpecificType.Steel;
            TileObjectSo machine = CreateTileSo(AssemblyNames.Microwave, TileLayer.FurnitureBase, TileObjectGenericType.None);
            machine.structuralDamageEnabled = true;
            try
            {
                // Devastating blasts (>= 1.5x max integrity) vaporize salvage at the epicenter.
                Assert.IsTrue(StructuralSalvageRules.IsDevastatingBlast(wall, StructuralDamageSource.Blast, 150f));
                Assert.IsFalse(StructuralSalvageRules.TryGetDrops(wall, StructuralDamageSource.Blast, 150f, drops));
                Assert.IsFalse(StructuralSalvageRules.TryGetWallDowngradeDrops(wall, StructuralDamageSource.Blast, 150f, drops));
                Assert.IsFalse(StructuralSalvageRules.TryGetDrops(reinforcedWall, StructuralDamageSource.Blast, 240f, drops));
                Assert.IsFalse(StructuralSalvageRules.TryGetWallDowngradeDrops(reinforcedWall, StructuralDamageSource.Blast, 240f, drops));
                Assert.IsFalse(StructuralSalvageRules.TryGetDrops(window, StructuralDamageSource.Blast, 72f, drops));
                Assert.IsFalse(StructuralSalvageRules.TryGetGlassBreakDrops(window, StructuralDamageSource.Blast, 72f, drops));
                Assert.IsFalse(StructuralSalvageRules.TryGetDrops(door, StructuralDamageSource.Blast, 120f, drops));
                Assert.IsFalse(StructuralSalvageRules.TryGetDrops(table, StructuralDamageSource.Blast, 24f, drops));
                Assert.IsFalse(StructuralSalvageRules.TryGetDrops(machine, StructuralDamageSource.Blast, 24f, drops));
                Assert.IsEmpty(drops);

                // Non-blast destruction (Melee, Ranged, Console) keeps full degraded salvage even at high force.
                foreach (StructuralDamageSource source in new[]
                {
                    StructuralDamageSource.Melee,
                    StructuralDamageSource.Ranged,
                    StructuralDamageSource.Console,
                })
                {
                    Assert.IsFalse(StructuralSalvageRules.IsDevastatingBlast(wall, source, 999f));

                    drops.Clear();
                    Assert.IsTrue(StructuralSalvageRules.TryGetDrops(table, source, 999f, drops));
                    AssertExpectedDrops(drops, (AssemblyNames.SteelSheet, 1), (AssemblyNames.SteelRod, 1));

                    drops.Clear();
                    Assert.IsTrue(StructuralSalvageRules.TryGetDrops(door, source, 999f, drops));
                    AssertExpectedDrops(drops, (AssemblyNames.SteelSheet, 2), (AssemblyNames.GlassShard, 1));

                    drops.Clear();
                    Assert.IsTrue(StructuralSalvageRules.TryGetDrops(machine, source, 999f, drops));
                    AssertExpectedDrops(drops, (AssemblyNames.SteelSheet, 2), (AssemblyNames.ElectricalCable, 3), (AssemblyNames.GlassShard, 1));

                    drops.Clear();
                    Assert.IsTrue(StructuralSalvageRules.TryGetGlassBreakDrops(window, source, 999f, drops));
                    AssertExpectedDrops(drops, (AssemblyNames.GlassShard, 1), (AssemblyNames.SteelRod, 1));
                }
            }
            finally
            {
                Object.DestroyImmediate(wall);
                Object.DestroyImmediate(reinforcedWall);
                Object.DestroyImmediate(window);
                Object.DestroyImmediate(door);
                Object.DestroyImmediate(table);
                Object.DestroyImmediate(machine);
            }
        }

        [Test]
        public void ModerateBlasts_KeepWallDowngradePlating_BoundEntitySpam_AndStripFloorsWithoutLooseTiles()
        {
            List<StructuralSalvageDrop> drops = new();
            TileObjectSo wall = CreateTileSo("DualGridSteelWall", TileLayer.Turf, TileObjectGenericType.Wall);
            TileObjectSo reinforcedWall = CreateTileSo("DualGridSteelWallReinforced", TileLayer.Turf, TileObjectGenericType.Wall, reinforced: true);
            reinforcedWall.structuralMaxIntegrity = 160f;
            TileObjectSo window = CreateTileSo("DualGridSteelWindowReinforced", TileLayer.Turf, TileObjectGenericType.Wall, reinforced: true);
            TileObjectSo door = CreateTileSo("AirlockSecurityDoubleGlass", TileLayer.Turf, TileObjectGenericType.Door);
            TileObjectSo table = CreateTileSo(AssemblyNames.TableSteel, TileLayer.FurnitureBase, TileObjectGenericType.Table);
            table.specificType = TileObjectSpecificType.Steel;
            TileObjectSo machine = CreateTileSo(AssemblyNames.Microwave, TileLayer.FurnitureBase, TileObjectGenericType.None);
            machine.structuralDamageEnabled = true;
            (string floorTurf, string floorTileItem, _, _) = ConstructionFloorTiles.Kinds[0];
            TileObjectSo floor = CreateTileSo(floorTurf, TileLayer.Turf, TileObjectGenericType.Floor);
            try
            {
                // Moderate blasts strip steel walls to a girder and drop their single plating sheet.
                Assert.IsTrue(StructuralSalvageRules.ShouldDowngradeWallToGirder(wall, StructuralDamageSource.Blast, 120f));
                Assert.IsTrue(StructuralSalvageRules.TryGetWallDowngradeDrops(wall, StructuralDamageSource.Blast, 120f, drops));
                AssertExpectedDrops(drops, (AssemblyNames.SteelSheet, 1));

                drops.Clear();
                Assert.IsTrue(StructuralSalvageRules.ShouldDowngradeWallToGirder(reinforcedWall, StructuralDamageSource.Blast, 200f));
                Assert.IsTrue(StructuralSalvageRules.TryGetWallDowngradeDrops(reinforcedWall, StructuralDamageSource.Blast, 200f, drops));
                AssertExpectedDrops(drops, (AssemblyNames.SteelReinforcedSheet, 1));

                // Moderate blasts on doors, furniture, machines, and glass break stay bounded to 1 primary item.
                drops.Clear();
                Assert.IsTrue(StructuralSalvageRules.TryGetDrops(door, StructuralDamageSource.Blast, 90f, drops));
                AssertExpectedDrops(drops, (AssemblyNames.SteelSheet, 1));

                drops.Clear();
                Assert.IsTrue(StructuralSalvageRules.TryGetDrops(table, StructuralDamageSource.Blast, 20f, drops));
                AssertExpectedDrops(drops, (AssemblyNames.SteelSheet, 1));

                drops.Clear();
                Assert.IsTrue(StructuralSalvageRules.TryGetDrops(machine, StructuralDamageSource.Blast, 20f, drops));
                AssertExpectedDrops(drops, (AssemblyNames.SteelSheet, 1));

                drops.Clear();
                Assert.IsTrue(StructuralSalvageRules.TryGetGlassBreakDrops(window, StructuralDamageSource.Blast, 60f, drops));
                AssertExpectedDrops(drops, (AssemblyNames.GlassShard, 1));

                // Blasts strip floors to plating without carpeting rooms in loose floor tiles.
                drops.Clear();
                Assert.IsFalse(StructuralSalvageRules.TryGetDrops(floor, StructuralDamageSource.Blast, 60f, drops));
                Assert.IsFalse(StructuralSalvageRules.TryGetFloorDrops(floor, StructuralDamageSource.Blast, 60f, drops));
                Assert.IsFalse(StructuralSalvageRules.TryGetDrops(floor, StructuralDamageSource.Blast, 120f, drops));
                Assert.IsEmpty(drops);

                // Non-blast floor destruction still drops the loose floor tile item.
                foreach (StructuralDamageSource source in new[]
                {
                    StructuralDamageSource.Melee,
                    StructuralDamageSource.Ranged,
                    StructuralDamageSource.Console,
                })
                {
                    drops.Clear();
                    Assert.IsTrue(StructuralSalvageRules.TryGetFloorDrops(floor, source, 60f, drops));
                    AssertExpectedDrops(drops, (floorTileItem, 1));

                    drops.Clear();
                    Assert.IsTrue(StructuralSalvageRules.TryGetDrops(floor, source, 60f, drops));
                    AssertExpectedDrops(drops, (floorTileItem, 1));
                }
            }
            finally
            {
                Object.DestroyImmediate(wall);
                Object.DestroyImmediate(reinforcedWall);
                Object.DestroyImmediate(window);
                Object.DestroyImmediate(door);
                Object.DestroyImmediate(table);
                Object.DestroyImmediate(machine);
                Object.DestroyImmediate(floor);
            }
        }

        [Test]
        public void SalvageSpawner_CapsBlastDropsAtBudgetAndResets()
        {
            List<(string asset, int count, bool logged, bool snap)> spawned = new();
            StructuralSalvageSpawner spawner = new((asset, count, _, _, logged, snap) =>
            {
                spawned.Add((asset, count, logged, snap));
                return true;
            });

            TileObjectSo table = CreateTileSo(AssemblyNames.TableSteel, TileLayer.FurnitureBase, TileObjectGenericType.Table);
            table.specificType = TileObjectSpecificType.Steel;
            try
            {
                // Spawn up to the blast budget; the 25th moderate blast drop must be skipped.
                for (int i = 0; i < StructuralSalvageSpawner.MaxBlastSalvageSpawns + 5; i++)
                {
                    spawner.SpawnDestroyed(table, Vector3.zero, 0f, StructuralDamageSource.Blast, 20f, hasSurvivingPlenum: true);
                }

                Assert.AreEqual(StructuralSalvageSpawner.MaxBlastSalvageSpawns, spawned.Count);
                foreach (var entry in spawned)
                {
                    Assert.AreEqual(AssemblyNames.SteelSheet, entry.asset);
                    Assert.AreEqual(1, entry.count);
                    Assert.IsFalse(entry.logged, "Bulk blast salvage skips per-item spawn logs.");
                    Assert.IsFalse(entry.snap, "Bulk blast salvage skips per-item Physics.SyncTransforms surface snapping.");
                }

                // Non-blast destruction remains uncapped even after the blast budget is exhausted.
                spawned.Clear();
                spawner.SpawnDestroyed(table, Vector3.zero, 0f, StructuralDamageSource.Melee, 20f, hasSurvivingPlenum: true);
                Assert.AreEqual(2, spawned.Count);
                Assert.IsTrue(spawned[0].logged && spawned[0].snap);

                // ResetBlastBudget restores the blast spawn cap for the next demolition wave.
                spawned.Clear();
                spawner.ResetBlastBudget();
                spawner.SpawnDestroyed(table, Vector3.zero, 0f, StructuralDamageSource.Blast, 20f, hasSurvivingPlenum: true);
                Assert.AreEqual(1, spawned.Count);
            }
            finally
            {
                Object.DestroyImmediate(table);
            }
        }

        private static TileObjectSo CreateTileSo(string name, TileLayer layer, TileObjectGenericType genericType, bool reinforced = false)
        {
            TileObjectSo so = ScriptableObject.CreateInstance<TileObjectSo>();
            so.name = name;
            so.layer = layer;
            so.genericType = genericType;
            so.reinforced = reinforced;
            return so;
        }

        private static void AssertDrops(string assetName, params (string asset, int count)[] expected)
        {
            List<StructuralSalvageDrop> drops = new();
            bool ok = StructuralSalvageRules.TryGetDropsByAssetName(assetName, drops);
            Assert.IsTrue(ok, $"Expected drops for '{assetName}'.");
            AssertExpectedDrops(drops, expected);
        }

        private static void AssertExpectedDrops(List<StructuralSalvageDrop> drops, params (string asset, int count)[] expected)
        {
            Assert.AreEqual(expected.Length, drops.Count, "Drop count mismatch.");
            for (int i = 0; i < expected.Length; i++)
            {
                Assert.AreEqual(expected[i].asset, drops[i].AssetName, $"Drop[{i}] asset mismatch.");
                Assert.AreEqual(expected[i].count, drops[i].Count, $"Drop[{i}] count mismatch.");
            }
        }
    }
}
