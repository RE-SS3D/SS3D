using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SS3D.Systems.Assembly;
using SS3D.Systems.Construction;
using SS3D.Systems.Construction.Editor;
using SS3D.Systems.StructuralDamage;
using SS3D.Systems.Tile;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace EditorTests
{
    /// <summary>
    /// S5 of 2026-11_construction-mvp1: deconstruction runs the ladder backwards from Intact only, takes
    /// about twice the build time, gives material back, and never touches reinforced structures (§9, D10).
    /// </summary>
    public class ConstructionDeconstructionTests
    {
        private static readonly ConstructionStep[] Deconstruction =
        {
            ConstructionStep.CutSeams, ConstructionStep.PullPlate, ConstructionStep.LiftPane, ConstructionStep.DismantleGirder,
        };

        private readonly List<GameObject> _objects = new();

        [TearDown]
        public void Cleanup()
        {
            foreach (GameObject go in _objects) if (go != null) Object.DestroyImmediate(go);
            _objects.Clear();
        }

        private static AssemblyStepRule Rule(ConstructionStep step) => ConstructionRecipes.Get(step);

        private static PlacedTileObject Wall(TileMapTestUtilities.MapContext context, string name, Vector3 position, bool reinforced = false)
        {
            TileMapTestUtilities.PlacePlenum(context, position);
            TileObjectSo so = TileMapTestUtilities.CreateTileSo(TileLayer.Turf, name);
            so.genericType = TileObjectGenericType.Wall;
            so.specificType = TileObjectSpecificType.Steel;
            so.reinforced = reinforced;
            Assert.True(context.Map.PlaceTileObject(so, position, Direction.North, true, false, false, out GameObject go));
            return go.GetComponent<PlacedTileObject>();
        }

        [Test]
        public void ReverseLadder_SealedPlatedGirderOpen_AndWindowGirder()
        {
            Assert.AreEqual((ConstructionNames.Wall, ConstructionNames.GirderPlated),
                (Rule(ConstructionStep.CutSeams).FromNode, Rule(ConstructionStep.CutSeams).ResultAssetName));
            Assert.AreEqual((ConstructionNames.GirderPlated, ConstructionNames.Girder),
                (Rule(ConstructionStep.PullPlate).FromNode, Rule(ConstructionStep.PullPlate).ResultAssetName));
            Assert.AreEqual((ConstructionNames.Window, ConstructionNames.Girder),
                (Rule(ConstructionStep.LiftPane).FromNode, Rule(ConstructionStep.LiftPane).ResultAssetName));
            Assert.AreEqual(ConstructionNames.Girder, Rule(ConstructionStep.DismantleGirder).FromNode);
            Assert.AreEqual(AssemblyOutcomeKind.RemoveTile, Rule(ConstructionStep.DismantleGirder).Outcome, "A cut girder leaves open floor");

            Assert.AreEqual(ConstructionInput.Welder, ConstructionInputs.InputOf(Rule(ConstructionStep.CutSeams)));
            Assert.AreEqual(ConstructionInput.Crowbar, ConstructionInputs.InputOf(Rule(ConstructionStep.PullPlate)));
            Assert.AreEqual(ConstructionInput.Crowbar, ConstructionInputs.InputOf(Rule(ConstructionStep.LiftPane)));
            Assert.AreEqual(ConstructionInput.Welder, ConstructionInputs.InputOf(Rule(ConstructionStep.DismantleGirder)));
        }

        [TestCase(ConstructionStep.CutSeams, ConstructionStep.WeldPlated)]
        [TestCase(ConstructionStep.PullPlate, ConstructionStep.PlateGirder)]
        [TestCase(ConstructionStep.LiftPane, ConstructionStep.GlazeGirder)]
        [TestCase(ConstructionStep.DismantleGirder, ConstructionStep.PlaceGirder)]
        public void Deconstructing_TakesAboutTwiceTheBuild(ConstructionStep undo, ConstructionStep build)
        {
            Assert.That(Rule(undo).Seconds, Is.EqualTo(Rule(build).Seconds * 2f).Within(Rule(build).Seconds * 0.25f));
        }

        [Test]
        public void Returns_GiveBackWhatTheStageCost()
        {
            Assert.IsNull(Rule(ConstructionStep.CutSeams).ReturnAssetName, "Cutting seams returns nothing");
            Assert.AreEqual(ConstructionNames.SteelSheetItem, Rule(ConstructionStep.PullPlate).ReturnAssetName);
            Assert.AreEqual(Rule(ConstructionStep.PlateGirder).Count, Rule(ConstructionStep.PullPlate).ReturnCount);
            Assert.AreEqual(ConstructionNames.GlassSheetItem, Rule(ConstructionStep.LiftPane).ReturnAssetName);
            Assert.AreEqual(Rule(ConstructionStep.GlazeGirder).Count, Rule(ConstructionStep.LiftPane).ReturnCount);
            Assert.AreEqual(ConstructionNames.SteelSheetItem, Rule(ConstructionStep.DismantleGirder).ReturnAssetName);
            Assert.AreEqual(Rule(ConstructionStep.PlaceGirder).Count, Rule(ConstructionStep.DismantleGirder).ReturnCount);
        }

        [Test]
        public void Deconstruction_IsRefusedOnDamagedStructures()
        {
            TileMapTestUtilities.MapContext context = TileMapTestUtilities.CreateContext(_objects);
            PlacedTileObject wall = Wall(context, ConstructionNames.Wall, new Vector3(2, 0, 2));
            AssemblyStepRule cut = Rule(ConstructionStep.CutSeams);

            Assert.True(ConstructionObjectRules.Matches(cut, wall), "Intact wall can be cut");
            wall.ServerSetIntegrity(70f, StructuralIntegrityStage.Damaged);
            Assert.False(ConstructionObjectRules.Matches(cut, wall), "Repair first (§9)");
            Assert.True(ConstructionObjectRules.Matches(Rule(ConstructionStep.RepairStructure), wall));
        }

        [Test]
        public void Deconstruction_IsRefusedOnReinforced_RepairIsNot()
        {
            TileMapTestUtilities.MapContext context = TileMapTestUtilities.CreateContext(_objects);
            // Named like a plain wall so only the flag can refuse it.
            PlacedTileObject vault = Wall(context, ConstructionNames.Wall, new Vector3(2, 0, 2), reinforced: true);

            foreach (ConstructionStep step in Deconstruction)
            {
                Assert.True(Rule(step).RefusesReinforced, step.ToString());
            }

            Assert.False(ConstructionObjectRules.Matches(Rule(ConstructionStep.CutSeams), vault));
            vault.ServerSetIntegrity(30f, StructuralIntegrityStage.Cracked);
            Assert.True(ConstructionObjectRules.Matches(Rule(ConstructionStep.RepairStructure), vault), "Reinforced walls can be repaired");
        }

        // Guards: a dual-grid map's wall and window come apart like the classic ones they stand in for
        [TestCase("DualGridSteelWall", ConstructionStep.CutSeams)]
        [TestCase("DualGridSteelWindow", ConstructionStep.LiftPane)]
        public void DualGridWall_TakesTheClassicDeconstructionStep(string name, ConstructionStep step)
        {
            TileMapTestUtilities.MapContext context = TileMapTestUtilities.CreateContext(_objects);
            PlacedTileObject wall = Wall(context, name, new Vector3(2, 0, 2));

            Assert.True(ConstructionObjectRules.Matches(Rule(step), wall));
        }

        // Guards: the reinforced dual-grid walls stay refused, and the glass panel takes no classic step
        [TestCase("DualGridSteelWallReinforced", true)]
        [TestCase("DualGridSteelWindowReinforced", true)]
        [TestCase(GlassPanelRules.GlassPanel, false)]
        [TestCase("DualGridShuttleWall", true)]
        [TestCase(GlassPanelRules.ShuttleWindow, true)]
        public void DualGridPiecesOffTheLadder_TakeNoDeconstructionStep(string name, bool reinforced)
        {
            TileMapTestUtilities.MapContext context = TileMapTestUtilities.CreateContext(_objects);
            PlacedTileObject wall = Wall(context, name, new Vector3(2, 0, 2), reinforced);

            foreach (ConstructionStep step in Deconstruction)
            {
                Assert.False(ConstructionObjectRules.Matches(Rule(step), wall), step.ToString());
            }
        }

        [Test]
        public void ReinforcedEmptyFrame_IsCutAwayByWelder_NotGlazed()
        {
            TileMapTestUtilities.MapContext context = TileMapTestUtilities.CreateContext(_objects);
            PlacedTileObject frame = Wall(context, WindowFrameRules.FrameReinforced, new Vector3(2, 0, 2), reinforced: true);
            AssemblyStepRule cut = Rule(ConstructionStep.DismantleFrameReinforced);

            Assert.True(ConstructionObjectRules.Matches(cut, frame), "The breach a shot-out reinforced window leaves can be cleared");
            Assert.AreEqual((ConstructionInput.Welder, AssemblyOutcomeKind.RemoveTile), (ConstructionInputs.InputOf(cut), cut.Outcome));
            Assert.Greater(cut.Seconds, Rule(ConstructionStep.DismantleFrame).Seconds, "Slower than the plain frame");
            Assert.False(ConstructionObjectRules.Matches(Rule(ConstructionStep.GlazeFrame), frame), "No step builds a reinforced window");
            Assert.False(ConstructionObjectRules.Matches(Rule(ConstructionStep.DismantleFrame), frame));

            frame.ServerSetIntegrity(30f, StructuralIntegrityStage.Cracked);
            Assert.False(ConstructionObjectRules.Matches(cut, frame), "Repair first (§9)");
            Assert.True(ConstructionObjectRules.Matches(Rule(ConstructionStep.RepairStructure), frame));
        }

        [Test]
        public void ReinforcedFrameStep_TakesOnlyTheReinforcedFrame()
        {
            TileMapTestUtilities.MapContext context = TileMapTestUtilities.CreateContext(_objects);
            AssemblyStepRule cut = Rule(ConstructionStep.DismantleFrameReinforced);

            Assert.False(ConstructionObjectRules.Matches(cut, Wall(context, "DualGridSteelWindowReinforced", new Vector3(2, 0, 2), true)));
            Assert.False(ConstructionObjectRules.Matches(cut, Wall(context, "DualGridSteelWallReinforced", new Vector3(4, 0, 2), true)));
        }

        // Guards: each dual-grid window prefab leaves its own frame, and the frame lets air through (the breach)
        [TestCase("DualGridSteelWindow", WindowFrameRules.Frame, false)]
        [TestCase("DualGridSteelWindowReinforced", WindowFrameRules.FrameReinforced, true)]
        public void DualGridWindowPrefab_IsWiredToItsNonAirtightFrame(string window, string frame, bool reinforced)
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/Content/WorldObjects/Structures/Walls/{window}.prefab");
            Assert.NotNull(prefab, window);
            WindowFrameIntegrity integrity = prefab.GetComponent<WindowFrameIntegrity>();
            Assert.NotNull(integrity, $"{window} has no WindowFrameIntegrity");
            Assert.NotNull(integrity.EmptyFrame, $"{window} leaves no frame");
            Assert.AreEqual(frame, integrity.EmptyFrame.NameString);
            Assert.AreEqual(reinforced, integrity.EmptyFrame.reinforced);
            Assert.False(integrity.EmptyFrame.airtight, $"{frame} must let air through");
        }

        [Test]
        public void NoRule_BuildsAReinforcedStructure()
        {
            HashSet<string> results = new(ConstructionRecipes.Rules.Where(r => r.ResultAssetName != null).Select(r => r.ResultAssetName));
            Assert.False(results.Contains("SteelWallReinforced"));
            Assert.False(results.Contains("SteelWindowReinforced"));
        }

        [Test]
        public void ReinforcedAssets_MatchTheRecipe()
        {
            foreach ((string path, float maxIntegrity) in ConstructionReinforcedRecipe.Targets)
            {
                TileObjectSo tile = AssetDatabase.LoadAssetAtPath<TileObjectSo>(path);
                Assert.IsNotNull(tile, path);
                Assert.IsTrue(tile.reinforced, $"{path}: run SS3D → Construction → Run Content Prefab Recipes");
                if (maxIntegrity > 0f)
                {
                    Assert.AreEqual(maxIntegrity, StructuralIntegrityRules.ResolveMaxIntegrity(tile), 0.01f, path);
                    Assert.Greater(maxIntegrity, StructuralIntegrityRules.ResolveMaxIntegrity(
                        AssetDatabase.LoadAssetAtPath<TileObjectSo>("Assets/Content/Data/TileMap/Resources/Structures/Walls/SteelWall.asset")),
                        "The vault wall outlasts a plain wall (D10)");
                }
            }
        }
    }
}
