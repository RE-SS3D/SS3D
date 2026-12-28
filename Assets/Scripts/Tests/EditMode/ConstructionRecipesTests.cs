using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Assembly;
using SS3D.Systems.Construction;
using SS3D.Systems.Construction.Editor;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Furniture;
using SS3D.Systems.Furniture.Disposal;
using SS3D.Systems.Inventory.Interactions;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Liquids;
using SS3D.Systems.StructuralDamage;
using SS3D.Systems.Tile;
using UnityEditor;
using UnityEngine;

namespace EditorTests
{
    /// <summary>
    /// D4/D5/D12 of 2026-11_construction-mvp1: every rule in <see cref="ConstructionRecipes"/> resolves to real
    /// assets, and the committed construction items match <see cref="ConstructionItemRecipe"/>. Edit the
    /// tables and run SS3D → Construction → Run Content Prefab Recipes; do not hand-edit the prefabs.
    /// </summary>
    public class ConstructionRecipesTests
    {
        private static Dictionary<string, GenericObjectSo> LoadCatalog()
        {
            Dictionary<string, GenericObjectSo> byName = new();
            foreach (GenericObjectSo asset in Resources.LoadAll<GenericObjectSo>(""))
            {
                if (asset != null && asset.PrefabAsset != null)
                {
                    byName[asset.NameString] = asset;
                }
            }

            return byName;
        }

        [Test]
        public void Preview_IsTheStepTheClickRuns_AndRedOnlyWhenItBuildsNothing()
        {
            AssemblyStepRule girder = ConstructionRecipes.Get(ConstructionStep.PlaceGirder);
            AssemblyStepRule frame = ConstructionRecipes.Get(ConstructionStep.BuildMachineFrame);
            AssemblyStepRule clear = ConstructionRecipes.Get(ConstructionStep.ClearWreckage);

            Assert.AreSame(frame, ConstructionInteractions.PreviewStep(new AssemblyStepInteraction(null, frame), girder, out bool runs),
                "A body on the tile blocks the girder, and the click builds the frame");
            Assert.IsTrue(runs);
            Assert.AreSame(girder, ConstructionInteractions.PreviewStep(null, girder, out runs), "Nothing runs: say why the girder can't");
            Assert.IsFalse(runs);
            Assert.AreSame(girder, ConstructionInteractions.PreviewStep(new DropInteraction(), girder, out runs), "A click that only drops the sheets");
            Assert.IsFalse(runs);
            Assert.IsNull(ConstructionInteractions.PreviewStep(new AssemblyStepInteraction(null, clear), girder, out runs), "Other work shows no ghost");
            Assert.IsFalse(runs);
            AssemblyStepRule tabletop = AssemblyRecipes.Steps.First(step => step.ResultAssetName == "TableSteel");
            Assert.AreSame(tabletop, ConstructionInteractions.PreviewStep(new AssemblyStepInteraction(null, tabletop), null, out runs), "A top on its frame");
            Assert.IsTrue(runs);
        }

        [TestCase(typeof(FloorBolts), "WrenchInteraction")]
        [TestCase(typeof(PipeFitting), "FitInteraction")]
        [TestCase(typeof(PipeWrench), "TakeOutInteraction")]
        [TestCase(typeof(CanisterPortFastener), "WrenchInteraction")]
        [TestCase(typeof(DisposalConstruct), "WrenchInteraction")]
        [TestCase(typeof(LeakableLiquidContainer), "ToggleTapInteraction")]
        [TestCase(typeof(SyndicateBomb), "WrenchInteraction")]
        public void WrenchWork_LightsGreenUnderAHeldWrench(System.Type target, string interaction)
        {
            // The wrench is a ConstructionTool, and the outline counts only held-item work as viable for those.
            System.Type type = target.GetNestedType(interaction, System.Reflection.BindingFlags.NonPublic);
            Assert.IsNotNull(type, $"{target.Name}.{interaction}");
            Assert.IsTrue(typeof(IHeldItemInteraction).IsAssignableFrom(type), $"{target.Name}.{interaction}");
        }

        [Test]
        public void EveryReferencedName_ResolvesToACatalogAsset()
        {
            Dictionary<string, GenericObjectSo> catalog = LoadCatalog();
            List<string> missing = ConstructionRecipes.ReferencedNames().Distinct()
                .Where(name => !catalog.ContainsKey(name)).ToList();

            Assert.IsEmpty(missing, "Construction rules name assets that do not exist: " + string.Join(", ", missing));
        }

        [Test]
        public void PlacedResults_AreTileObjectsOnTheRuleLayer()
        {
            Dictionary<string, GenericObjectSo> catalog = LoadCatalog();
            foreach (AssemblyStepRule rule in ConstructionRecipes.Rules.Where(r =>
                         r.Outcome is AssemblyOutcomeKind.PlaceTile or AssemblyOutcomeKind.ReplaceTile))
            {
                Assert.IsTrue(catalog.TryGetValue(rule.ResultAssetName, out GenericObjectSo asset), rule.GenericName);
                TileObjectSo tile = asset as TileObjectSo;
                Assert.IsNotNull(tile, $"{rule.GenericName}: {rule.ResultAssetName} is not a tile object");
                Assert.AreEqual(rule.Layer, tile.layer, $"{rule.GenericName}: result layer");
            }
        }

        [Test]
        public void Returns_AreItems()
        {
            Dictionary<string, GenericObjectSo> catalog = LoadCatalog();
            foreach (AssemblyStepRule rule in ConstructionRecipes.Rules.Where(r => r.ReturnAssetName != null))
            {
                Assert.IsInstanceOf<ItemObjectSo>(catalog[rule.ReturnAssetName], rule.GenericName);
                Assert.Greater(rule.ReturnCount, 0, rule.GenericName);
            }
        }

        [Test]
        public void Rules_HaveUniqueIdsAndSaneCosts()
        {
            Assert.AreEqual(ConstructionRecipes.Rules.Count,
                ConstructionRecipes.Rules.Select(r => r.GenericName).Distinct().Count(), "duplicate GenericName");

            foreach (AssemblyStepRule rule in ConstructionRecipes.Rules)
            {
                Assert.Greater(rule.Seconds, 0f, rule.GenericName);
                if (rule.ConsumesMaterial)
                {
                    Assert.Greater(rule.Count, 0, $"{rule.GenericName}: a material step must cost something");
                }
                else
                {
                    Assert.AreEqual(0, rule.Count, $"{rule.GenericName}: tools are not spent");
                }
            }
        }

        [Test]
        public void EveryRule_HasABodyAnimation()
        {
            foreach (AssemblyStepRule rule in ConstructionRecipes.Rules)
            {
                int clip = InteractionAnimation.ChooseClip(rule.Clip);
                int expected = rule.Layer is TileLayer.Plenum or TileLayer.Wire || rule.FromNode is AssemblyNodes.FloorTurf
                    or AssemblyNodes.BarePlating or AssemblyNodes.Wreckage or AssemblyNodes.ReinforcedFloor
                    ? InteractionAnimation.Kneel
                    : InteractionAnimation.WallWork;
                Assert.AreEqual(expected, clip, $"{rule.GenericName}: floor work kneels, wall work holds the wall-work loop");
            }
        }

        [Test]
        public void MaterialPrefabs_MatchTheRecipe()
        {
            foreach ((string path, ConstructionMaterialKind kind, int maxStack, int initial) in ConstructionItemRecipe.Materials)
            {
                GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                Assert.IsNotNull(prefab, path);
                Item item = prefab.GetComponent<Item>();
                Assert.AreEqual(maxStack, item.MaxStackSize, $"{path} stack limit");
                Assert.AreEqual(initial, item.InitialStackCount, $"{path} initial count");
                Assert.IsTrue(prefab.TryGetComponent(out ConstructionMaterial material), $"{path} has no ConstructionMaterial");
                Assert.AreEqual(kind, material.Kind, path);
            }
        }

        [Test]
        public void ToolPrefabs_MatchTheRecipe()
        {
            foreach ((string path, ConstructionToolKind kind) in ConstructionItemRecipe.Tools)
            {
                GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                Assert.IsNotNull(prefab, path);
                Assert.IsTrue(ConstructionTool.Is(prefab.GetComponent<Item>(), kind), $"{path} is not a {kind}");
            }
        }

        [Test]
        public void WrenchPrefab_IsAConstructionTool()
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Content/WorldObjects/Items/Functional/Tools/Engineering/Wrench.prefab");
            Assert.IsTrue(ConstructionTool.Is(prefab.GetComponent<Item>(), ConstructionToolKind.Wrench));
        }

        [Test]
        public void WelderPrefab_HasItsSwitchAndFlameWired()
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(ConstructionItemRecipe.WelderPath);
            Assert.IsTrue(prefab.TryGetComponent(out WeldingTool _), "no switch");
            Assert.IsTrue(prefab.TryGetComponent(out WeldingToolVisuals visuals), "no flame");
            SerializedObject serialized = new(visuals);
            Assert.IsNotNull(serialized.FindProperty("_nozzle").objectReferenceValue, "nozzle");
            Assert.IsNotNull(serialized.FindProperty("_body").objectReferenceValue, "body");
        }
    }
}
