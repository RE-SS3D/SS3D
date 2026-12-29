using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SS3D.Systems.Assembly;
using SS3D.Systems.Construction;
using SS3D.Systems.Furniture.TrashRoom;
using SS3D.Systems.Tile;
using UnityEditor;
using UnityEngine;

namespace SS3D.Tests.EditMode
{
    /// <summary>The conveyor belt, lever, door button and glass pane as the crew builds them (construction.md §7, disposal.md "The trash room").</summary>
    public sealed class AssemblyFixtureTests
    {
        // Guards: what goes into each of them comes back out, so building is no way to make or lose sheets
        [Test]
        public void EveryFixture_GivesBackWhatItTook()
        {
            foreach (AssemblyStepRule build in AssemblyFixtureRecipes.Steps.Where(step => step.Outcome == AssemblyOutcomeKind.PlaceTile))
            {
                AssemblyStepRule apart = AssemblyFixtureRecipes.Steps.Single(step => step.FromNode == build.ResultAssetName);
                Assert.AreEqual((build.ItemAssetName, build.Count, build.Layer), (apart.ReturnAssetName, apart.ReturnCount, apart.Layer), build.GenericName);
                List<(string, int)> extras = build.NearbyItems?.Select(part => (part.AssetName, part.Count)).ToList() ?? new();
                List<(string, int)> second = apart.SecondaryReturnCount > 0
                    ? new() { (apart.SecondaryReturnAssetName, apart.SecondaryReturnCount) }
                    : new();
                CollectionAssert.AreEqual(extras, second, build.GenericName);
                Assert.IsNotNull(PrefabNamed(build.ResultAssetName).GetComponent<FurnitureAssembly>(), $"{build.ResultAssetName} can't be taken apart");
            }

            Assert.IsNotNull(PrefabNamed("Multitool").GetComponent<LinkMemory>(), "the multitool can't save a link");
        }

        // Guards: a lever set slower moves things in the seconds it says, on a bend too, and at the least a belt runs as it always did
        [TestCase(0.5f, 1f)]
        [TestCase(1f, 0.5f)]
        [TestCase(20f, 0.025f)]
        public void LeverSeconds_SlowTheBelt(float seconds, float part)
        {
            float pace = ConveyorLever.Fastest / seconds;
            Vector2 full = ConveyorRules.Flow(ConveyorBend.FromLeft, new Vector2(0f, 0.1f), 1, centred: false);
            Vector2 slowed = ConveyorRules.Flow(ConveyorBend.FromLeft, new Vector2(0f, 0.1f), pace, centred: false);
            Assert.AreEqual(full.magnitude * part, slowed.magnitude, 1e-4f);
            Assert.AreEqual(ConveyorRules.Turn(ConveyorBend.FromLeft, 1) * part, ConveyorRules.Turn(ConveyorBend.FromLeft, pace), 1e-4f);
        }

        // Guards: a pane stands on the side of the tile that was clicked
        [TestCase(0.4f, 0.1f, Direction.East)]
        [TestCase(-0.3f, 0.2f, Direction.West)]
        [TestCase(0.2f, 0.45f, Direction.North)]
        [TestCase(-0.1f, -0.2f, Direction.South)]
        public void SideNearest_IsTheEdgeClicked(float x, float z, Direction side)
        {
            Vector3 cell = new(5f, 0f, -3f);
            Assert.AreEqual(side, ConstructionApply.SideNearest(cell, cell + new Vector3(x, 0.05f, z)));
        }

        private static GameObject PrefabNamed(string name) => AssetDatabase.FindAssets($"{name} t:Prefab")
            .Select(AssetDatabase.GUIDToAssetPath).Where(path => path.EndsWith($"/{name}.prefab"))
            .Select(AssetDatabase.LoadAssetAtPath<GameObject>).Single();
    }
}
