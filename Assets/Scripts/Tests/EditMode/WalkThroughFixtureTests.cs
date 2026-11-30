using System.Collections.Generic;
using NUnit.Framework;
using SS3D.Systems.Tile.Editor;
using UnityEditor;
using UnityEngine;

namespace SS3D.Tests
{
    /// <summary>
    /// People walk through floor fixtures and chairs (<see cref="WalkThroughFixtureRecipe"/>), and nothing else. Fix
    /// drift with SS3D → Rendering → Run Content Prefab Recipes.
    /// </summary>
    public class WalkThroughFixtureTests
    {
        [Test]
        public void FloorFixturesAndChairsLetCharactersThrough()
        {
            int layer = LayerMask.NameToLayer(WalkThroughFixtureRecipe.LayerName);
            Assert.GreaterOrEqual(layer, 0, "The WalkThrough layer exists");
            int characters = LayerMask.NameToLayer(WalkThroughFixtureRecipe.CharactersLayer);
            Assert.IsTrue(Physics.GetIgnoreLayerCollision(layer, characters), "Characters pass through WalkThrough");
            for (int other = 0; other < 32; other++)
            {
                if (other != characters)
                {
                    Assert.AreEqual(Physics.GetIgnoreLayerCollision(0, other), Physics.GetIgnoreLayerCollision(layer, other),
                        $"WalkThrough meets {LayerMask.LayerToName(other)} ({other}) as Default does");
                }
            }

            List<string> paths = WalkThroughFixtureRecipe.PrefabPaths();
            Assert.That(paths, Has.Some.EndsWith("/Vent.prefab"));
            Assert.That(paths, Has.Some.EndsWith("/AtmosValveManual.prefab"));
            Assert.That(paths, Has.Some.EndsWith("/OfficeChair.prefab"));
            List<string> drift = WalkThroughFixtureRecipe.Drift();
            Assert.IsEmpty(drift, "Run SS3D → Rendering → Run Content Prefab Recipes:\n" + string.Join("\n", drift));
        }

        [TestCase("Assets/Content/WorldObjects/Furniture/Generic/Seats/DinnerBooth.prefab")]
        [TestCase("Assets/Content/WorldObjects/Furniture/Generic/Surfaces/Tables/TableSteel.prefab")]
        public void OtherFurnitureStillStopsCharacters(string path)
        {
            GameObject root = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            Assume.That(root, Is.Not.Null, path);
            int layer = LayerMask.NameToLayer(WalkThroughFixtureRecipe.LayerName);
            foreach (Collider collider in root.GetComponentsInChildren<Collider>(true))
            {
                Assert.AreNotEqual(layer, collider.gameObject.layer, $"{path} ({collider.name}) still stops people");
            }
        }
    }
}
