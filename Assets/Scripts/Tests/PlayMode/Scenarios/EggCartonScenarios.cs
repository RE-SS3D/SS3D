using System.Collections;
using System.Linq;
using NUnit.Framework;
using SS3D.Core;
using SS3D.Data.Generated;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using UnityEngine;
using UnityEngine.TestTools;

namespace SS3D.Tests
{
    // Guards: a spawned egg carton holds an egg in every cup, refuses other food, takes an egg back into the cup it left, and swings its lid with its open state (hunger.md §3) · Not cheaper because: crosses starting contents, item placement on a spawned container and the synced animator
    [Category(TestCategories.Scenarios)]
    [Category(TestCategories.Hunger)]
    public class EggCartonScenarios : ScenarioFixture
    {
        [UnityTest]
        public IEnumerator ACartonComesFull_TakesOnlyEggs_AndOpens()
        {
            ItemSubSystem items = SubSystems.Get<ItemSubSystem>();
            Vector3 beside = Body.transform.position + Vector3.right;
            Item carton = items.SpawnItem(Items.EggCarton, beside, Quaternion.identity);
            AttachedContainer cups = carton.GetComponentInChildren<AttachedContainer>();
            yield return WaitFor(() => cups.Items.Count() == 12, "it comes with a dozen eggs");
            yield return null;

            Assert.AreEqual(12, cups.Displays.Count(cup => EggIn(cup) != null), "each egg has a cup of its own");
            foreach (Transform cup in cups.Displays)
            {
                Transform point = EggIn(cup).transform.Find("CartonPoint");
                Assert.Less(Vector3.Distance(point.position, cup.position), 0.005f, $"the egg in {cup.name} stands in it");
            }

            Item taken = EggIn(cups.Displays[4]);
            cups.RemoveItem(taken);
            yield return null;
            Assert.IsNull(EggIn(cups.Displays[4]), "and leaves its cup empty");
            Item cherry = items.SpawnItem(Items.Cherry, beside, Quaternion.identity);
            Assert.IsFalse(cups.AddItem(cherry), "a cherry is no egg");
            Assert.IsTrue(cups.AddItem(taken), "the egg goes back");
            yield return null;
            Assert.AreEqual(taken, EggIn(cups.Displays[4]), "in the empty cup");

            Transform lid = carton.transform.Find("Lid");
            Assert.Less(Quaternion.Angle(lid.localRotation, Quaternion.identity), 1f, "shut until someone looks inside");
            carton.GetComponent<ContainerInteractive>().SetOpenState(true);
            yield return WaitFor(() => (lid.localRotation * Vector3.forward).y > 0.9f, "the lid swings up");
        }

        private static Item EggIn(Transform cup) => cup.GetComponentInChildren<Item>();
    }
}
