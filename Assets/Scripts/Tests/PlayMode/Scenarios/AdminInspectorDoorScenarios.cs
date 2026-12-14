using System.Collections;
using System.Linq;
using NUnit.Framework;
using SS3D.Core;
using SS3D.Systems.Admin;
using SS3D.Systems.Admin.Inspector;
using SS3D.Systems.Furniture;
using SS3D.Systems.IdAccess;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items.Generic;
using UnityEngine;
using UnityEngine.TestTools;

namespace SS3D.Tests
{
    // Guards: the admin inspector's Door kind on the test room's Security airlock: bolts dropped by an admin hold the door
    // and undo; the position opens and shuts it; a weld is refused while it is open; emergency access lets an ID without
    // the access through; an admin's access tags (add, remove, any one or all, back to the room's, and its undo) decide who
    // the door lets in (Documents/architecture/2026-12_admin-inspector.md Phase 6, DoorInspectorKind, AirLockAccessGate,
    // MachineWiring.ServerSetBolted) · Not cheaper because: needs the map's airlock with its APC power, area access and an ID
    // record bound to a card in a live round
    [Category(TestCategories.Scenarios)]
    public class AdminInspectorDoorScenarios : ScenarioFixture
    {
        private const string Admin = "scenario";

        private static AdminInspectorSubSystem Inspector => SubSystems.Get<AdminInspectorSubSystem>();

        private static AdminActionLog Log => Inspector.Engine.Log;

        [UnityTest]
        public IEnumerator Airlock_BoltsPositionAndWelds()
        {
            AirLockOpener door = Object.FindObjectsByType<AirLockOpener>(FindObjectsSortMode.None).Single();
            yield return WaitFor(() => door.IsPowered, "the door's APC powers it");
            InspectSubject subject = Resolve(door);
            InspectSnapshot snapshot = Describe(subject);
            CollectionAssert.IsSubsetOf(new[] { "Door", "Power and lights", "Access" }, snapshot.Sections.Select(s => s.Title).ToArray());
            Assert.IsTrue(snapshot.Sections.Single(s => s.Title == "Power and lights").Rows.Any(r => r.Label == "Fed by" && r.Type == InspectRowType.Link),
                "Fed by links the APC");

            Edit(subject, DoorInspectorKind.BoltedKey, new InspectValue { Bool = true });
            Assert.IsTrue(door.IsBolted, "An admin drops the bolts");
            Refused(subject, DoorInspectorKind.PositionKey, InspectValue.Of(1), "bolted");
            Undo(subject, DoorInspectorKind.BoltedKey);
            Assert.IsFalse(door.IsBolted, "and the undo raises them");

            Edit(subject, DoorInspectorKind.PositionKey, InspectValue.Of(1));
            yield return WaitFor(() => door.IsOpen, "Open opens it");
            Refused(subject, DoorInspectorKind.WeldedKey, new InspectValue { Bool = true }, "Only a shut door");
            Edit(subject, DoorInspectorKind.PositionKey, InspectValue.Of(0));
            yield return WaitFor(() => !door.IsOpen && !door.PanelsInMotion, "Closed shuts it", 5f);

            Edit(subject, DoorInspectorKind.WeldedKey, new InspectValue { Bool = true });
            Assert.IsTrue(door.IsWelded);
            Edit(subject, DoorInspectorKind.WeldedKey, new InspectValue { Bool = false });
            Assert.IsFalse(door.IsWelded);
        }

        [UnityTest]
        public IEnumerator Airlock_AccessTags_DecideWhoGetsIn()
        {
            AirLockOpener door = Object.FindObjectsByType<AirLockOpener>(FindObjectsSortMode.None).Single();
            AirLockAccessGate gate = door.GetComponent<AirLockAccessGate>();
            InspectSubject subject = Resolve(door);
            HumanInventory inventory = Body.GetComponent<HumanInventory>();
            yield return CarryAnId(inventory, AccessMask.FromLevels(AccessLevel.Engineering));
            string security = DoorInspectorKind.AccessKeyPrefix + AccessLevel.Security;
            Assert.IsTrue(Rows(subject).Any(r => r.Type == InspectRowType.Tag && r.Key == security), "The room asks for Security");
            Assert.IsFalse(gate.TryAuthorizeInventory(inventory, out _), "An Engineering ID is refused");

            Edit(subject, DoorInspectorKind.EmergencyKey, new InspectValue { Bool = true });
            Assert.IsTrue(gate.TryAuthorizeInventory(inventory, out _), "Emergency access lets anyone through");
            Edit(subject, DoorInspectorKind.EmergencyKey, new InspectValue { Bool = false });

            Edit(subject, DoorInspectorKind.AddAccessKey, InspectValue.Of(AccessLevel.Engineering.ToString()));
            Assert.IsFalse(gate.TryAuthorizeInventory(inventory, out _), "Security and Engineering, both needed");
            Edit(subject, DoorInspectorKind.NeedsKey, InspectValue.Of(0));
            Assert.IsTrue(gate.TryAuthorizeInventory(inventory, out _), "Any one will do");

            Edit(subject, DoorInspectorKind.NeedsKey, InspectValue.Of(1));
            Edit(subject, security, default);
            Assert.IsTrue(gate.TryAuthorizeInventory(inventory, out _), "Security's tag removed: Engineering alone is enough");
            Refused(subject, DoorInspectorKind.AddAccessKey, InspectValue.Of("Engineering"), "already");
            Refused(subject, DoorInspectorKind.AddAccessKey, InspectValue.Of("4"), "No access level");

            Edit(subject, DoorInspectorKind.RoomAccessKey, default);
            Assert.IsFalse(gate.HasAccessOverride, "Back to the room's access");
            Assert.IsFalse(gate.TryAuthorizeInventory(inventory, out _));
            Undo(subject, DoorInspectorKind.RoomAccessKey);
            Assert.IsTrue(gate.TryAuthorizeInventory(inventory, out _), "Its undo puts the admin's access back");

            gate.ServerClearRequiredAccess();
        }

        /// <summary>Puts an ID bound to a new record with <paramref name="access"/> in the body's hand, in place of any other.</summary>
        private IEnumerator CarryAnId(HumanInventory inventory, AccessMask access)
        {
            while (AccessCredentialResolver.TryResolveBoundRecord(inventory, out _, out IDCard old))
            {
                old.Delete();
            }

            yield return null;
            yield return Console.Expect("spawn IDCard hand", "spawned in hand");
            IDCard card = inventory.Hands.SelectedHand.ItemInHand.GetComponent<IDCard>();
            IdAccessSubSystem idAccess = SubSystems.Get<IdAccessSubSystem>();
            idAccess.BindIdCard(card, idAccess.CreateCrewRecord("Scenario", "Engineer", Department.Engineering, access).Id);
        }

        private static InspectSubject Resolve(Component door)
        {
            InspectTarget target = InspectTarget.ForObject(AdminInspectorSubSystem.RootOf(door.GetComponentInParent<FishNet.Object.NetworkObject>()).ObjectId);
            Assert.IsTrue(Inspector.TryResolve(target, Admin, out InspectSubject subject), "The door resolves");
            return subject;
        }

        private static InspectSnapshot Describe(InspectSubject subject) => Inspector.Engine.Snapshot(subject, InspectTab.Overview);

        private static InspectRow[] Rows(InspectSubject subject) => Describe(subject).Sections.SelectMany(s => s.Rows).ToArray();

        private static void Edit(InspectSubject subject, string key, InspectValue value)
        {
            Assert.IsTrue(Inspector.Engine.TryEdit(subject, key, value, out InspectRefusal refusal, out string detail),
                $"{key} goes through ({refusal}: {detail})");
        }

        /// <summary>Undoes the newest line of <paramref name="key"/>, as the Log tab's arrow does.</summary>
        private static void Undo(InspectSubject subject, string key)
        {
            AdminLogEntry entry = Log.For(subject.Target.LogKey).First(line => line.Key == key && line.UndoOf == 0 && !line.Undone);
            Assert.IsTrue(Inspector.Engine.TryUndo(subject, entry.Id, out InspectRefusal refusal, out string detail),
                $"Undo of {key} goes through ({refusal}: {detail})");
        }

        private static void Refused(InspectSubject subject, string key, InspectValue value, string because)
        {
            Assert.IsFalse(Inspector.Engine.TryEdit(subject, key, value, out _, out string detail), $"{key} is refused");
            StringAssert.Contains(because, detail, "with the reason");
        }
    }
}
