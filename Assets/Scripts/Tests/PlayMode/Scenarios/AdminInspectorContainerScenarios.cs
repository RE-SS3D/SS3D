using System.Collections;
using System.Linq;
using NUnit.Framework;
using SS3D.Core;
using SS3D.Data.Generated;
using SS3D.Systems.Admin.Inspector;
using SS3D.Systems.Entities;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using UnityEngine;
using UnityEngine.TestTools;

namespace SS3D.Tests
{
    // Guards: the admin inspector's Container kind on a toolbox: Add item spawns a count of a searched id into it, an item
    // that doesn't fit and an unknown id are refused with a reason, a cell's × deletes that item, Tip out empties it onto the
    // floor and Delete all on an empty one says so; the Character kind's Put on wears an item in the slot that takes it,
    // replacing what was there (Documents/architecture/2026-12_admin-inspector.md Phase 4, ContainerInspectorKind,
    // InspectItems) · Not cheaper because: needs spawned items and containers, the item database and a spawned body in a
    // live round
    [Category(TestCategories.Scenarios)]
    public class AdminInspectorContainerScenarios : ScenarioFixture
    {
        private const string Admin = "scenario";
        private const string Add = "container.0.add";

        private static AdminInspectorSubSystem Inspector => SubSystems.Get<AdminInspectorSubSystem>();

        [UnityTest]
        public IEnumerator Toolbox_AddRemoveTipOut_AndRefusals()
        {
            Item toolbox = SubSystems.Get<ItemSubSystem>().SpawnItemAtRest(Items.ToolboxBlue, Body.transform.position + Body.transform.forward, 0f);
            yield return WaitFor(() => toolbox.NetworkObject.IsClientInitialized, "the toolbox spawns");
            InspectSubject subject = Resolve(toolbox.NetworkObject);
            AttachedContainer storage = ContainerInspectorKind.StorageOf(subject).Single();
            if (!storage.Empty)
            {
                Edit(subject, "container.0.purge", default);
            }

            InspectSnapshot snapshot = Describe(subject);
            Assert.IsTrue(snapshot.Sections.Any(section => section.Title == "Item"), "A storage item keeps its Item section");
            Assert.IsTrue(snapshot.Sections.Any(section => section.Title == "Contents"));

            Edit(subject, Add, new InspectValue { Text = Items.Wrench, Int = 3 });
            Assert.AreEqual(3, storage.ItemCount, "Add item spawns the count asked for");
            InspectRow[] cells = Describe(subject).Sections.SelectMany(section => section.Rows).Where(row => row.Type == InspectRowType.Cell).ToArray();
            Assert.AreEqual(3, cells.Length, "Each item is a cell");
            Assert.IsTrue(cells.All(cell => cell.Link.IsValid), "that inspects it");

            Edit(subject, cells[0].Key, default);
            Assert.AreEqual(2, storage.ItemCount, "A cell's × deletes that item");

            Refused(subject, Add, new InspectValue { Text = Items.Backpack, Int = 1 }, "doesn't fit");
            Refused(subject, Add, new InspectValue { Text = "no-such-item", Int = 1 }, "No item");
            Assert.AreEqual(2, storage.ItemCount, "A refusal adds nothing");

            Item[] wrenches = storage.Items.ToArray();
            Edit(subject, "container.0.tip", default);
            Assert.IsTrue(storage.Empty, "Tip out empties it");
            Assert.IsTrue(wrenches.All(wrench => wrench != null && wrench.Container == null), "onto the floor");
            Refused(subject, "container.0.purge", default, "It is empty");
        }

        [UnityTest]
        public IEnumerator Dummy_PutOn_WearsInTheSlotThatTakesIt_ReplacingTheOld()
        {
            Entity dummy = SubSystems.Get<EntitySubSystem>().ServerSpawnCombatDummy(Body.transform.position + Body.transform.right * 2f, Quaternion.identity);
            yield return WaitFor(() => dummy.NetworkObject.IsClientInitialized, "the dummy spawns");
            InspectSubject subject = Resolve(dummy.NetworkObject);
            HumanInventory inventory = dummy.GetComponent<HumanInventory>();
            Edit(subject, CharacterInspectorKind.StripKey, default);

            Edit(subject, CharacterInspectorKind.PutOnKey, InspectValue.Of(Items.JumpsuitGrey));
            AttachedContainer jumpsuit = inventory.Containers.Single(container => container.ContainerType == ContainerType.Jumpsuit);
            Assert.AreEqual(Items.JumpsuitGrey, Worn(jumpsuit), "Put on wears a jumpsuit in the jumpsuit slot");

            Edit(subject, CharacterInspectorKind.PutOnKey, InspectValue.Of(Items.JumpsuitEngineer));
            Assert.AreEqual(1, jumpsuit.ItemCount, "A second one replaces the first");
            Assert.AreEqual(Items.JumpsuitEngineer, Worn(jumpsuit));

            // Both hang on the jumpsuit: a swap keeps them, and Strip deletes them instead of leaving them on the floor.
            AttachedContainer pocket = inventory.Containers.First(container => container.ContainerType == ContainerType.Pocket);
            Item pocketed = SubSystems.Get<ItemSubSystem>().SpawnItem(Items.Wirecutters, dummy.transform.position, Quaternion.identity);
            Assert.IsTrue(pocket.AddItem(pocketed), "A pocket takes the wirecutters");
            Edit(subject, CharacterInspectorKind.PutOnKey, InspectValue.Of(Items.JumpsuitGrey));
            Assert.AreEqual(Items.JumpsuitGrey, Worn(jumpsuit));
            Assert.AreEqual(pocket, pocketed.Container, "Swapping the jumpsuit keeps what is in the pocket");
            Edit(subject, CharacterInspectorKind.StripKey, default);
            yield return null;
            Assert.IsTrue(pocketed == null || !pocketed.IsSpawned, "Strip deletes what was in the pocket");

            Edit(subject, CharacterInspectorKind.PutOnKey, InspectValue.Of(Items.Crowbar));
            Assert.IsTrue(inventory.Containers.Any(container => container.ContainerType == ContainerType.Hand && Worn(container) == Items.Crowbar),
                "What no slot wears goes in an empty hand");
        }

        private static string Worn(AttachedContainer container)
        {
            Item item = container.Items.FirstOrDefault();
            return item != null && item.Asset != null ? item.Asset.Id : null;
        }

        private static InspectSubject Resolve(FishNet.Object.NetworkObject networkObject)
        {
            InspectTarget target = InspectTarget.ForObject(AdminInspectorSubSystem.RootOf(networkObject).ObjectId);
            Assert.IsTrue(Inspector.TryResolve(target, Admin, out InspectSubject subject), "The target resolves");
            return subject;
        }

        private static InspectSnapshot Describe(InspectSubject subject) => Inspector.Engine.Snapshot(subject, InspectTab.Overview);

        private static void Edit(InspectSubject subject, string key, InspectValue value)
        {
            Assert.IsTrue(Inspector.Engine.TryEdit(subject, key, value, out InspectRefusal refusal, out string detail),
                $"{key} goes through ({refusal}: {detail})");
        }

        private static void Refused(InspectSubject subject, string key, InspectValue value, string because)
        {
            Assert.IsFalse(Inspector.Engine.TryEdit(subject, key, value, out _, out string detail), $"{key} is refused");
            StringAssert.Contains(because, detail, "with the reason");
        }
    }
}
