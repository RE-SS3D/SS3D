using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SS3D.Systems;
using SS3D.Systems.Assembly;
using SS3D.Systems.Assembly.Editor;
using SS3D.Systems.Combat;
using SS3D.Systems.Combat.Interactions;
using SS3D.Systems.Interactions;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Supermatter;
using UnityEditor;
using UnityEngine;

namespace SS3D.Tests.EditMode
{
    /// <summary>Upgradeable machine parts (construction.md §9a): the catalog, the RPED's choices, and the prefabs behind them.</summary>
    public sealed class StockPartTests
    {
        [Test]
        public void EveryFamilyHasContiguousGrades_AndItsBasicPartIsTheBoardsSlotName()
        {
            foreach (IGrouping<StockPartFamily, StockPartInfo> family in StockPartCatalog.All.GroupBy(p => p.Family))
            {
                int[] tiers = family.Select(p => p.Tier).OrderBy(t => t).ToArray();
                CollectionAssert.AreEqual(Enumerable.Range(1, tiers.Length).ToArray(), tiers, family.Key.ToString());
                foreach (StockPartInfo part in family)
                {
                    Assert.AreEqual(StockPartCatalog.BaseAssetName(family.Key), StockPartCatalog.SlotKey(part.AssetName));
                }
            }

            Assert.AreEqual(AssemblyNames.Capacitor, StockPartCatalog.BaseAssetName(StockPartFamily.Capacitor));
            Assert.AreEqual(AssemblyNames.Manipulator, StockPartCatalog.BaseAssetName(StockPartFamily.Manipulator));
            Assert.AreEqual(AssemblyNames.Megacell, StockPartCatalog.BaseAssetName(StockPartFamily.Megacell));
            Assert.AreEqual(AssemblyNames.PowerCell, StockPartCatalog.BaseAssetName(StockPartFamily.PowerCell));
            Assert.AreEqual(AssemblyNames.GlassSheet, StockPartCatalog.SlotKey(AssemblyNames.GlassSheet), "stacks stay matched by name");
        }

        // Family and grade live on each part's prefab (StockPart), and the catalog is read from the item database, so a new
        // grade is a new prefab (TECH_DEBT §1.33).
        [Test]
        public void TheCatalog_IsReadFromEachPartsPrefab()
        {
            Assert.AreEqual(33, StockPartCatalog.All.Count, "20 stock parts, 7 power cells and 6 megacells");
            foreach (StockPartInfo part in StockPartCatalog.All)
            {
                bool cell = part.Family is StockPartFamily.PowerCell or StockPartFamily.Megacell;
                string path = (cell ? AssemblyStockPartRecipe.PowerCellsFolder : AssemblyStockPartRecipe.MachinePartsFolder)
                    + part.AssetName + ".prefab";
                StockPart onPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(path).GetComponent<StockPart>();
                Assert.IsNotNull(onPrefab, path);
                Assert.AreEqual(onPrefab.Family, part.Family, part.AssetName);
                Assert.AreEqual(onPrefab.Tier, part.Tier, part.AssetName);
                Assert.IsFalse(string.IsNullOrEmpty(part.DisplayName), part.AssetName);
            }

            Assert.AreEqual(4, StockPartCatalog.TierOf("QuadraticCapacitor"));
            Assert.AreEqual(6, StockPartCatalog.TierOf("MegacellBluespace"));
            Assert.Less(StockPartCatalog.TierOf("PowerCell"), StockPartCatalog.TierOf("PowerCellUpgraded"), "graded by capacity");
            Assert.Less(StockPartCatalog.TierOf("PowerCellUpgraded"), StockPartCatalog.TierOf("PowerCellHigh"));
            Assert.AreEqual(StockPartFamily.None, StockPartCatalog.FamilyOf(AssemblyNames.SteelSheet));
        }

        // Board examine (AssemblyNames) and machine examine (StockPartCatalog) name a part alike.
        [Test]
        public void ABoardsPartsList_AndAMachinesParts_NameAPartAlike()
        {
            Assert.AreEqual("micro manipulator", AssemblyNames.DisplayName(AssemblyNames.Manipulator));
            Assert.AreEqual(StockPartCatalog.DisplayName(AssemblyNames.Capacitor, 2), AssemblyNames.DisplayName(AssemblyNames.Capacitor, 2));
            Assert.AreEqual("steel sheets", AssemblyNames.DisplayName(AssemblyNames.SteelSheet, 2), "other materials keep their names");
        }

        // A finished frame keeps its board and every stock part and cell; whatever doesn't fit the parts container is deleted,
        // so every board's list must fit it.
        [Test]
        public void EveryBoardAndItsParts_FitTheMachinesPartsContainer()
        {
            foreach (AssemblyBoardRecipe board in AssemblyRecipes.Boards)
            {
                int kept = 1 + board.Parts.Where(part => StockPartCatalog.IsStockPart(part.AssetName)).Sum(part => part.Count);
                Assert.LessOrEqual(kept, AssemblyMachineTeardownRecipe.PartsSlots, $"{board.BoardAssetName} keeps {kept} parts");
            }
        }

        [Test]
        public void EveryBoardSlotForAPart_NamesAFamilysBasicPart()
        {
            foreach (AssemblyBoardRecipe board in AssemblyRecipes.Boards)
            {
                foreach (AssemblyPartRequirement part in board.Parts)
                {
                    if (StockPartCatalog.TryGet(part.AssetName, out StockPartInfo info))
                    {
                        Assert.AreEqual(1, info.Tier, $"{board.BoardAssetName} lists {part.AssetName}, not a basic part");
                    }
                }
            }
        }

        [Test]
        public void TheRped_SwapsEachPartForTheBestStrictlyBetterOneOfItsFamily_UsingEachOnce()
        {
            string[] installed = { "Capacitor", "MatterBin", "MatterBin", "Manipulator", "PowerCellSuper" };
            string[] carried = { "AdvancedCapacitor", "QuadraticCapacitor", "SuperMatterBin", "AdvancedMatterBin", "NanoManipulator",
                "PowerCellHigh", "HighPowerMicroLaser" };

            List<PartExchange.Swap> swaps = PartExchange.Plan(installed, carried);
            Dictionary<string, string> byInstalled = swaps.ToDictionary(s => $"{s.Installed}", s => carried[s.Available]);

            Assert.AreEqual("QuadraticCapacitor", byInstalled["0"], "the best capacitor, not the first");
            Assert.AreEqual("SuperMatterBin", byInstalled["1"]);
            Assert.AreEqual("AdvancedMatterBin", byInstalled["2"], "each carried part goes in once");
            Assert.AreEqual("NanoManipulator", byInstalled["3"]);
            Assert.IsFalse(byInstalled.ContainsKey("4"), "a worse cell is never swapped in");
            Assert.AreEqual(4, swaps.Count, "the micro laser fits no installed part");
        }

        [Test]
        public void TheRped_SwapsNothingForAnEqualGrade()
        {
            Assert.IsEmpty(PartExchange.Plan(new[] { "SuperCapacitor" }, new[] { "SuperCapacitor", "Capacitor" }));
        }

        [Test]
        public void TheRpedFillsAFrame_BestGradeFirst_OnlyWhatEachSlotLacks()
        {
            List<(string, int)> missing = new() { ("MatterBin", 2), ("Megacell", 1) };
            string[] carried = { "MatterBin", "BluespaceMatterBin", "AdvancedMatterBin", "MegacellHigh", "Megacell", "Capacitor" };

            List<int> picks = PartExchange.PlanFill(missing, carried);

            CollectionAssert.AreEquivalent(new[] { "BluespaceMatterBin", "AdvancedMatterBin", "MegacellHigh" }, picks.Select(i => carried[i]));
        }

        [Test]
        public void TheMachinePartList_CountsAndNamesEachKind()
        {
            string text = MachineComponentParts.DescribeParts(new[]
                { AssemblyNames.SmesBoard, "MegacellHigh", "MegacellHigh", "SuperCapacitor" });

            Assert.AreEqual("1 SMES circuit board, 2 high-capacity megacells and 1 super capacitor", text);
        }

        [Test]
        public void ABetterLaser_ShortensTheEmittersDelays_AsTg()
        {
            EmitterCadence cadence = new();
            Assert.AreEqual(EmitterCadence.MaximumDelay, cadence.MaxDelay, 0.001f, "grade 1 is today's emitter");
            Assert.AreEqual(EmitterCadence.MinimumDelay, cadence.MinDelay, 0.001f);

            // /tg/ emitter.dm RefreshParts, grade by grade: delays 12 - 2x and 2.4 - 0.4x seconds, draw 350 - 50x against 300.
            float[] maxDelays = { 10f, 8f, 6f, 4f };
            float[] minDelays = { 2f, 1.6f, 1.2f, 0.8f };
            float[] drawsKw = { 300f, 250f, 200f, 150f };
            for (int grade = 1; grade <= 4; grade++)
            {
                cadence.LaserTier = grade;
                Assert.AreEqual(maxDelays[grade - 1], cadence.MaxDelay, 0.001f, $"grade {grade} longest delay");
                Assert.AreEqual(minDelays[grade - 1], cadence.MinDelay, 0.001f, $"grade {grade} shortest delay");
                Assert.AreEqual(drawsKw[grade - 1] / 300f, EmitterController.EmitterDrawScale(grade), 0.001f, $"grade {grade} draw");
            }
        }

        [Test]
        public void EveryPartPrefab_ExistsAndCarriesTheTraitTheRpedTakes()
        {
            foreach (StockPartInfo part in StockPartCatalog.All)
            {
                bool cell = part.Family is StockPartFamily.PowerCell or StockPartFamily.Megacell;
                string path = (cell ? AssemblyStockPartRecipe.PowerCellsFolder : AssemblyStockPartRecipe.MachinePartsFolder)
                    + part.AssetName + ".prefab";
                GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                Assert.IsNotNull(prefab, path);
                Item item = prefab.GetComponent<Item>();
                string trait = cell ? "Powercell" : "StockPart";
                SerializedProperty traits = new SerializedObject(item).FindProperty("_startingTraits");
                bool tagged = Enumerable.Range(0, traits.arraySize)
                    .Any(i => traits.GetArrayElementAtIndex(i).objectReferenceValue is Trait t && t.name == trait);
                Assert.IsTrue(tagged, $"{part.AssetName} lacks the {trait} trait");
            }
        }

        [Test]
        public void TheRped_HasAFilteredStorageForFiftyParts()
        {
            GameObject rped = AssetDatabase.LoadAssetAtPath<GameObject>(AssemblyStockPartRecipe.RpedPrefab);
            Assert.IsNotNull(rped);
            PartReplacer replacer = rped.GetComponent<PartReplacer>();
            Assert.IsNotNull(replacer);
            Assert.IsNotNull(replacer.Storage);
            Assert.AreEqual(50, replacer.Storage.Size.x * replacer.Storage.Size.y);
            Filter filter = (Filter)new SerializedObject(replacer.Storage).FindProperty("_startFilter").objectReferenceValue;
            Assert.IsNotNull(filter);
            CollectionAssert.AreEquivalent(new[] { "StockPart", "Powercell" }, filter.acceptedTraits.Select(t => t.name));
        }

        // The RPED is aimed as a rifle is, through the same RangedItemExtension as a gun, and is no gun (the rapid pipe
        // dispenser's own test: RapidPipeDispenserPrefabTests).
        [Test]
        public void TheRped_IsHeldAsARifle_WithAMuzzle_AndDoesNotFire()
        {
            const WeaponHoldStyle holdStyle = WeaponHoldStyle.Rifle;
            GameObject tool = AssetDatabase.LoadAssetAtPath<GameObject>(AssemblyStockPartRecipe.RpedPrefab);
            Assert.IsNotNull(tool, AssemblyStockPartRecipe.RpedPrefab);
            Assert.IsNotNull(tool.GetComponent<IAimedTool>(), "it does something when aimed");
            RangedItemExtension ranged = tool.GetComponent<RangedItemExtension>();
            Assert.IsNotNull(ranged, "it is held and aimed as a gun is");
            Assert.IsNotInstanceOf<RangedWeaponItemExtension>(ranged, "it is no gun");
            Assert.AreEqual(holdStyle, ranged.HoldStyle);
            Assert.IsNotNull(ranged.Muzzle);
            Assert.AreNotSame(tool.transform, ranged.Muzzle, "it points from its own muzzle");
            Assert.IsTrue(SS3D.Systems.Entities.Humanoid.Procedural.Viewer.ViewerHeldItem.IsAimedTool(tool), "the viewer knows it is a tool");
            Assert.AreEqual(SS3D.Systems.Entities.Humanoid.Procedural.Viewer.ViewerItemKind.Melee, SS3D.Systems.Entities.Humanoid.Procedural.Viewer.ViewerHeldItem.LoadoutKindOf(tool), "carried with the plain items, as before it was aimed like a gun");
        }

        [Test]
        public void EveryBoardMachine_KeepsItsPartsInASavedHiddenContainer()
        {
            foreach ((string path, string machine) in AssemblyMachineTeardownRecipe.Targets)
            {
                GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                MachineComponentParts parts = prefab.GetComponentInChildren<MachineComponentParts>(true);
                Assert.IsNotNull(parts, machine);
                Assert.IsNotNull(parts.Container, machine);
                Assert.IsTrue(parts.Container.HideItems, machine);
                Assert.IsTrue(new SerializedObject(parts.Container).FindProperty("_saveContents").boolValue, $"{machine} saves its parts");
                Assert.GreaterOrEqual(parts.Container.Size.x * parts.Container.Size.y, AssemblyMachineTeardownRecipe.PartsSlots, machine);
            }
        }

        // Schema 8 saved a frame-built SMES's cells under their own key; schema 9 keeps them in the parts container and only
        // reads that key, so an older save's cells still come back (PersistenceEnvelope, 9).
        [Test]
        public void TheSmes_StillReadsASchemaEightCellList_AndNeverWritesOne()
        {
            CollectionAssert.AreEqual(new[] { "a", "b" }, SS3D.Systems.Electricity.SmesBattery.ReadLegacyCells("{\"cells\":[\"b\",\"a\"]}"));
            Assert.IsNull(SS3D.Systems.Electricity.SmesBattery.ReadLegacyCells(null), "no entry leaves its parts alone");
            Assert.IsNull(SS3D.Systems.Electricity.SmesBattery.ReadLegacyCells("{\"cells\":[]}"), "an empty list leaves its parts alone");

            GameObject smes = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Content/WorldObjects/Furniture/Machines/Engineering/SMES.prefab");
            SS3D.Systems.Electricity.SmesBattery battery = smes.GetComponentInChildren<SS3D.Systems.Electricity.SmesBattery>(true);
            Assert.IsNotNull(battery);
            Assert.AreEqual(SS3D.Systems.Electricity.SmesBattery.LegacyCellsKey, ((SS3D.Data.Persistence.IPersistentSetup)battery).SetupKey);
            Assert.IsNull(((SS3D.Data.Persistence.IPersistentSetup)battery).CaptureSetup(), "the parts container saves the cells now");
        }
    }
}
