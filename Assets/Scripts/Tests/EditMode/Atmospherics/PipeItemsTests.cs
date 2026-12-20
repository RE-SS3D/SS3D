using System.Linq;
using NUnit.Framework;
using ObjectAssetReference = SS3D.Data.AssetDatabases.ObjectAssetReference;
using AssetDatabase = UnityEditor.AssetDatabase;
using SS3D.Systems.Atmospherics.Pipes;
using SS3D.Systems.Furniture;
using SS3D.Systems.Inventory.Containers.Editor;
using SS3D.Systems.Inventory.Items;
using UnityEditor;
using UnityEngine;

namespace EditorTests.Atmospherics
{
    /// <summary>Every pipe that can burst comes out as an item of its own kind and goes back as the same pipe (pipe-wrenching plan).</summary>
    public sealed class PipeItemsTests
    {
        private const string PipeFolder = "Assets/Content/WorldObjects/Structures/Pipes";

        private static GameObject[] PipePrefabs() =>
            AssetDatabase.FindAssets("t:Prefab", new[] { PipeFolder })
                .Select(guid => AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(guid)))
                .Where(prefab => prefab != null && prefab.TryGetComponent(out RupturablePipe _))
                .ToArray();

        [Test]
        public void EveryPipeThatCanBurst_IsWrenchable_OrSaysWhyNot()
        {
            GameObject[] pipes = PipePrefabs();
            Assert.That(pipes.Length, Is.EqualTo(PipeItems.Kinds.Length), "one item per burstable pipe");
            foreach (GameObject pipe in pipes)
            {
                bool listed = PipeItems.IsWrenchable(pipe.name) || PipeItems.NotWrenchable.Any(row => row.Pipe == pipe.name);
                Assert.IsTrue(listed, $"{pipe.name} is in neither PipeItems.Kinds nor PipeItems.NotWrenchable");
                Assert.IsTrue(pipe.TryGetComponent(out PipeWrench _), $"{pipe.name} has no PipeWrench: rerun PipeRuptureSetup.SetupAll");
            }
        }

        [Test]
        public void TheJunction_IsLeftAlone()
        {
            GameObject junction = PipeItemRecipe.PipePrefab(PipeItems.NotWrenchable[0].Pipe);
            Assert.IsNotNull(junction);
            Assert.IsFalse(junction.TryGetComponent(out PipeWrench _));
        }

        [Test]
        public void EachItem_FitsBackAsItsOwnPipe_InItsOwnColour()
        {
            GameObject[] items = PipeItemRecipe.Items();
            for (int i = 0; i < PipeItems.Kinds.Length; i++)
            {
                (string pipe, string itemName, string display) = PipeItems.Kinds[i];
                GameObject item = items[i];
                Assert.IsNotNull(item, $"{itemName} is not built: run PipeItemRecipe.SetupAll");
                Assert.That(PipeItems.PipeFor(itemName), Is.EqualTo(pipe));
                Assert.That(item.GetComponent<PipeFitting>().Pipe, Is.EqualTo(pipe));
                Assert.That(item.GetComponent<Item>().Name, Is.EqualTo(display));

                Mesh pipeMesh = PipeItemRecipe.PipePrefab(pipe).GetComponent<MeshFilter>().sharedMesh;
                Assert.That(item.GetComponentsInChildren<MeshFilter>().Select(filter => filter.sharedMesh), Does.Contain(pipeMesh),
                    $"{itemName} draws its pipe's own piece");
            }
        }

        [Test]
        public void EachItem_StacksWithItsOwnKindOnly()
        {
            GameObject[] items = PipeItemRecipe.Items();
            Assert.That(items.Select(item => item.GetComponent<Item>().Asset.Id).Distinct().Count(), Is.EqualTo(items.Length));
            foreach (GameObject item in items)
                Assert.That(item.GetComponent<Item>().MaxStackSize, Is.GreaterThan(1), item.name);
        }

        [Test]
        public void EachItem_IsInTheItemsDatabase()
        {
            var database = AssetDatabase.LoadAssetAtPath<SS3D.Data.AssetDatabases.AssetDatabase>("Assets/Content/Data/Databases/Items.asset");
            foreach (GameObject item in PipeItemRecipe.Items())
            {
                string guid = AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(item));
                Assert.IsTrue(database.Assets.ContainsKey(guid), $"{item.name} is not in the Items database");
                ObjectAssetReference reference = item.GetComponent<Item>().Asset;
                Assert.IsNotNull(reference, item.name);
                Assert.That(reference.Id, Is.EqualTo(guid), item.name);
            }
        }

        [Test]
        public void ATornPipe_GivesASteelRod()
        {
            Assert.That(PipeWrench.TornReturn, Is.EqualTo("SteelRod"));
        }
    }
}
