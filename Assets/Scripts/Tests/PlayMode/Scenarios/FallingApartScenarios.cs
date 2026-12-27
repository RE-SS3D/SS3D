using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using SS3D.Core;
using SS3D.Data.Generated;
using SS3D.Systems.Hunger;
using SS3D.Systems.Inventory.Items;
using UnityEngine;
using UnityEngine.TestTools;

namespace SS3D.Tests
{
    // Guards: a burger that is thrown or let fall becomes its ingredients where it hit, one bitten into drops only its share, and one set down stays whole (hunger.md §3) · Not cheaper because: crosses a real throw and fall, the collision, and item spawning
    [Category(TestCategories.Scenarios)]
    [Category(TestCategories.Hunger)]
    public class FallingApartScenarios : ScenarioFixture
    {
        private static readonly string[] Ingredients =
        {
            "BurgerBeefPatty", "BurgerBunBottom", "BurgerBunTop", "BurgerCheese", "BurgerLettuce", "BurgerTomato", "BurgerTomato", "BurgerTomato",
        };

        [UnityTest]
        public IEnumerator ABurger_FallsApartOnAHardKnock_AndStaysWholeSetDown()
        {
            ChangesRoom = true;
            ItemSubSystem items = SubSystems.Get<ItemSubSystem>();
            Item resting = items.SpawnItemAtRest(Items.Burger, new Vector3(1f, 0f, -1f));
            HashSet<Item> before = new(Loose());

            // Gently: only being thrown does it.
            Item thrown = items.SpawnItem(Items.Burger, new Vector3(-1f, 0.5f, -1f), Quaternion.identity);
            yield return null;
            Assert.IsTrue(thrown.ServerLaunch(new Vector3(0f, 0.5f, 0.5f), new Vector3(3f, 0f, 0f), continuous: true));
            foreach (IThrowReleaseHandler handler in thrown.GetComponents<IThrowReleaseHandler>())
            {
                handler.ServerOnThrown(null);
            }

            Vector3 at = thrown.transform.position;
            for (float waited = 0f; waited < 3f && thrown != null; waited += Time.deltaTime)
            {
                at = thrown.transform.position;
                yield return null;
            }

            Assert.IsTrue(thrown == null, "it comes apart where it lands");
            Item[] parts = Loose().Except(before).ToArray();
            CollectionAssert.AreEqual(Ingredients, parts.Select(NameOf).OrderBy(part => part, System.StringComparer.Ordinal), "into all it was stacked from");
            yield return Hold(1.5f);
            foreach (Item part in parts)
            {
                Assert.Less(Vector3.Distance(part.transform.position, at), 1.5f, $"{part.name} lies nearby");
                Assert.Greater(part.transform.position.y, -0.1f, $"{part.name} lies on the floor");
            }

            before.UnionWith(parts);
            Item dropped = items.SpawnItem(Items.RatBurger, new Vector3(0f, 1.4f, -1f), Quaternion.identity);
            yield return null;
            EdibleItemExtension food = dropped.GetComponent<EdibleItemExtension>();
            PrivateFields.Set(food, "_bites", 8);
            MethodInfo takeBite = typeof(EdibleItemExtension).GetMethod("ServerTakeBite", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.IsFalse((bool)takeBite.Invoke(food, new object[] { null }), "a bite leaves some");
            yield return WaitFor(() => dropped == null, "one falling from a hand's height does too");
            string[] left = Loose().Except(before).Select(NameOf).ToArray();
            Assert.AreEqual(7, left.Length, "less what was eaten");
            CollectionAssert.Contains(left, "RatBurgerRatPatty");
            CollectionAssert.DoesNotContain(left, "BurgerBunTop", "which was the top");

            Assert.IsTrue(resting != null, "one set down stays whole");
        }

        private static IEnumerable<Item> Loose() =>
            Object.FindObjectsByType<Item>(FindObjectsSortMode.None).Where(item => item.name.StartsWith("Burger") || item.name.StartsWith("RatBurger"));

        private static string NameOf(Item item) => item.name.Replace("(Clone)", string.Empty);
    }
}
