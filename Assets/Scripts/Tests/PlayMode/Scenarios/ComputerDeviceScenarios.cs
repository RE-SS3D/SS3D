using System.Collections;
using System.Linq;
using NUnit.Framework;
using SS3D.Core;
using SS3D.Data.Generated;
using SS3D.Systems.Comms;
using SS3D.Systems.Computers;
using SS3D.Systems.Computers.Apps;
using SS3D.Systems.IdAccess;
using SS3D.Systems.Interactions;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Inventory.Items.Generic;
using SS3D.Systems.Roles;
using SS3D.UI.Computers;
using SS3D.UI.MachineInterface;
using UnityEngine;
using UnityEngine.TestTools;

namespace SS3D.Tests
{
    // Guards: a PDA's screen opens from the hand and the ID slot, stays as it was left, closes when the PDA leaves the body, and goes dark with its cell (pda.md §2) · Not cheaper because: who may open and work it is decided from a spawned body's hands and slots behind owner RPCs, and the cell drains on the electricity clock
    [Category(TestCategories.Scenarios)]
    public class ComputerDeviceScenarios : ScenarioFixture
    {
        private HumanInventory Inventory => Body.GetComponent<HumanInventory>();

        private Hand Selected => Inventory.Hands.SelectedHand;

        private static MachineInterfaceSubSystem Windows => SubSystems.Get<MachineInterfaceSubSystem>();

        [UnityTest]
        public IEnumerator Screen_OpensFromTheSlotAndTheHand_KeepsItsPage_AndClosesWhenThePdaLeaves()
        {
            ComputerDevice pda = WearPda();
            PdaInterfaceController screen = pda.GetComponent<PdaInterfaceController>();
            yield return WaitFor(() => pda.Slots.Cell != null && pda.NetworkObject.IsClientInitialized, "it is there, with its cell");
            Assert.IsFalse(pda.IsOn, "off until someone uses it");

            screen.ClientToggleScreen();
            yield return WaitFor(() => screen.IsScreenOpen, "the button on the ID slot opens it");
            Assert.IsTrue(pda.IsOn);
            screen.OpenApp(NotesApp.AppId);
            yield return WaitFor(() => pda.OpenAppId == NotesApp.AppId, "an app opens");
            screen.Input(NotesApp.AppId, NotesApp.Save, 0, "hidden stash");
            screen.Input(NotesApp.AppId, NotesApp.Save, 9, new string('x', NotesApp.NoteLength + 1));
            yield return WaitFor(() => pda.TryGetApp(out NotesApp notes) && notes.Notes.Count == 1, "the note is saved");
            yield return Hold(0.3f);
            Assert.IsTrue(pda.TryGetApp(out NotesApp kept) && kept.Notes.Single().Text == "hidden stash", "and one too long is dropped");

            // Taken off and put down: the window goes, the PDA stays as it was.
            Item item = pda.GetComponent<Item>();
            item.Container.RemoveItem(item);
            yield return WaitFor(() => !screen.IsScreenOpen, "it closes when the PDA leaves the body");
            screen.ClientToggleScreen();
            screen.Input(NotesApp.AppId, NotesApp.Delete, 1, string.Empty);
            yield return Hold(0.6f);
            Assert.IsFalse(screen.IsScreenOpen, "nobody without the PDA opens it");
            Assert.AreEqual(1, kept.Notes.Count, "or works it");

            Selected.Container.AddItem(item);
            yield return Hold(0.3f);
            Assert.IsTrue(Body.GetComponent<InteractionController>().InteractInHand(item.gameObject, Selected.gameObject, includeSourceOnly: false));
            yield return WaitFor(() => screen.IsScreenOpen, "using it in the hand opens it");
            Assert.AreEqual(NotesApp.AppId, pda.OpenAppId, "on the page it was left on");

            screen.OpenApp(SettingsApp.AppId);
            yield return WaitFor(() => pda.OpenAppId == SettingsApp.AppId, "settings open");
            screen.Input(SettingsApp.AppId, SettingsApp.ShutDown, 0, string.Empty);
            yield return WaitFor(() => !screen.IsScreenOpen && !pda.IsOn, "shutting down closes the window");
        }

        [UnityTest]
        public IEnumerator FlatCell_LeavesItDark_AndAFreshOneBringsItBack()
        {
            ComputerDevice pda = WearPda();
            PdaInterfaceController screen = pda.GetComponent<PdaInterfaceController>();
            Light lamp = pda.GetComponentInChildren<ComputerLight>(true).GetComponentInChildren<Light>(true);
            yield return WaitFor(() => pda.Slots.Cell != null && pda.NetworkObject.IsClientInitialized, "it is there, with its cell");
            screen.ClientToggleScreen();
            yield return WaitFor(() => screen.IsScreenOpen, "it opens");
            pda.ServerSetLight(true, 3);
            yield return WaitFor(() => lamp.isActiveAndEnabled, "its light shines from the ID slot");

            float before = pda.Slots.Cell.StoredEnergyKwh;
            yield return WaitFor(() => pda.Slots.Cell.StoredEnergyKwh < before, "it draws on its cell by itself", 4f);
            pda.Slots.Cell.ServerSetStoredEnergyKwh(0f);
            yield return WaitFor(() => !pda.IsOn, "flat, it goes off", 4f);
            yield return WaitFor(() => !lamp.isActiveAndEnabled, "and its light with it");
            Assert.IsTrue(screen.IsScreenOpen, "the window stays, dark");
            Assert.IsFalse(screen.ScreenPowered);
            screen.OpenApp(NotesApp.AppId);
            yield return Hold(0.4f);
            Assert.IsEmpty(pda.OpenAppId, "a dark screen does nothing");

            pda.Slots.ItemIn(DeviceSlotKind.Cell).Delete();
            yield return WaitFor(() => pda.Slots.Cell == null, "the cell is out");
            SubSystems.Get<ItemSubSystem>().SpawnItemInContainer(Items.PowerCell, pda.Slots.Slot(DeviceSlotKind.Cell));
            screen.RequestClose();
            yield return WaitFor(() => !screen.IsScreenOpen, "it closes");
            screen.ClientToggleScreen();
            yield return WaitFor(() => screen.IsScreenOpen && pda.IsOn, "with a fresh cell it starts again");
            yield return WaitFor(() => lamp.isActiveAndEnabled, "its light still on");
        }

        [UnityTest]
        public IEnumerator Manifest_ShowsWhoJoined()
        {
            ComputerDevice pda = WearPda();
            yield return Hold(0.3f);
            Assert.IsTrue(pda.TryGetApp(out CrewManifestApp manifest));
            using System.IO.BinaryReader reader = new(new System.IO.MemoryStream(ComputerSnapshots.DataOf(manifest)));
            CollectionAssert.AreEqual(SubSystems.Get<RoleSubSystem>().Manifest.Select(entry => (entry.Name, entry.Job)),
                CrewManifestApp.Read(reader).Select(entry => (entry.Name, entry.Job)));
        }

        [UnityTest]
        public IEnumerator Hub_DownloadsAnApp_LosesItInTheDark_AndRemovesIt()
        {
            ComputerDevice pda = WearPda();
            yield return WaitFor(() => pda.Slots.Cell != null && pda.NetworkObject.IsClientInitialized, "it is there, with its cell");
            Assert.IsTrue(pda.TryGetApp(out HubApp hub));
            Assert.IsTrue(ComputerAppCatalog.TryGet("atmos", out ComputerAppDefinition scan));
            Assert.IsTrue(pda.ServerTurnOn() && pda.ServerOpenApp(HubApp.AppId));
            void Ask(byte action, string app) => pda.ServerInput(HubApp.AppId, new ComputerInput(action, 0, app));

            Ask(HubApp.Download, "atmos");
            Assert.AreEqual(HubState.Downloading, hub.StateOf(scan));
            pda.ServerShutDown();
            Assert.AreEqual(HubState.Available, hub.StateOf(scan), "lost with the power");

            Assert.IsTrue(pda.ServerTurnOn() && pda.ServerOpenApp(HubApp.AppId));
            Ask(HubApp.Download, "atmos");
            pda.ServerGoHome();
            yield return WaitFor(() => pda.Storage.Has("atmos"), "it downloads with the hub closed", 16f);
            Assert.IsTrue(pda.ServerOpenApp("atmos"));
            pda.ServerOpenApp(HubApp.AppId);
            Ask(HubApp.Remove, "atmos");
            Assert.AreEqual(HubState.Available, hub.StateOf(scan));
        }

        [UnityTest]
        public IEnumerator Message_ReachesTheDeviceWithThatPersonsCard_AndOnlyWhileItHoldsIt()
        {
            ComputerDevice mine = WearPda();
            ComputerDevice theirs = SubSystems.Get<ItemSubSystem>().SpawnItem(Items.PDA, Body.transform.position + Vector3.up, Quaternion.identity).GetComponent<ComputerDevice>();
            yield return WaitFor(() => mine.Slots.Cell != null && theirs.Slots.Cell != null, "both have their cells");
            CrewRecord ana = GiveCard(mine, "Ana Lima", "Doctor");
            CrewRecord bo = GiveCard(theirs, "Bo Reis", "Miner");
            yield return WaitFor(() => mine.Card != null && theirs.Card != null, "both have a card");
            Assert.IsTrue(mine.TryGetApp(out MessagingApp from));
            Assert.IsTrue(theirs.TryGetApp(out MessagingApp to));
            Assert.IsTrue(mine.ServerTurnOn() && mine.ServerOpenApp(MessagingApp.AppId));

            mine.ServerInput(MessagingApp.AppId, new ComputerInput(MessagingApp.Send, unchecked((int)bo.Id.Value), "bring plasma"));
            Conversation arrived = to.Conversations.Single();
            Assert.AreEqual((ana.Id, "Ana Lima", "Doctor", true), (arrived.With, arrived.Name, arrived.Job, arrived.Unread), "switched off, it still collects");
            Assert.IsTrue(theirs.HasNews(MessagingApp.AppId));
            Assert.AreEqual((false, "bring plasma"), (arrived.Lines.Single().Mine, arrived.Lines.Single().Words));
            Assert.IsTrue(from.Conversations.Single().Lines.Single().Mine);

            theirs.ServerTurnOn();
            theirs.ServerOpenApp(MessagingApp.AppId);
            theirs.ServerInput(MessagingApp.AppId, new ComputerInput(MessagingApp.MarkRead, unchecked((int)ana.Id.Value)));
            Assert.IsFalse(theirs.HasNews(MessagingApp.AppId));

            theirs.Slots.ServerTakeOut(DeviceSlotKind.Card, null);
            yield return Hold(1.1f);
            mine.ServerInput(MessagingApp.AppId, new ComputerInput(MessagingApp.Send, unchecked((int)bo.Id.Value), "hello?"));
            Assert.AreEqual(1, to.Conversations.Single().Lines.Count, "without the card nobody is there");
            Assert.AreEqual(1, from.Conversations.Single().Lines.Count);
        }

        [UnityTest]
        public IEnumerator AnOperative_IsNotListed_NorFound_UntilTheyWrite()
        {
            ComputerDevice mine = WearPda();
            ComputerDevice theirs = SubSystems.Get<ItemSubSystem>().SpawnItem(Items.SyndicatePDA, Body.transform.position + Vector3.up, Quaternion.identity).GetComponent<ComputerDevice>();
            yield return WaitFor(() => mine.Slots.Cell != null && theirs.Slots.Cell != null, "both have their cells");
            CrewRecord ana = GiveCard(mine, "Ana Lima", "Doctor");
            CrewRecord bo = GiveCard(theirs, "Bo Reis", "Operative");
            yield return WaitFor(() => mine.Card != null && theirs.Card != null, "both have a card");
            Assert.IsTrue(mine.TryGetApp(out MessagingApp from));
            Assert.IsTrue(theirs.TryGetApp(out MessagingApp to));
            Assert.IsTrue(mine.ServerTurnOn() && mine.ServerOpenApp(MessagingApp.AppId));
            Assert.IsTrue(theirs.ServerTurnOn() && theirs.ServerOpenApp(MessagingApp.AppId));

            CollectionAssert.DoesNotContain(PeopleOn(from), bo.Id);
            CollectionAssert.Contains(PeopleOn(to), ana.Id, "they see the crew");
            mine.ServerInput(MessagingApp.AppId, new ComputerInput(MessagingApp.Send, unchecked((int)bo.Id.Value), "who are you?"));
            Assert.IsEmpty(from.Conversations, "a guessed number finds nobody");
            Assert.IsEmpty(to.Conversations);

            theirs.ServerInput(MessagingApp.AppId, new ComputerInput(MessagingApp.Send, unchecked((int)ana.Id.Value), "hand it over"));
            mine.ServerInput(MessagingApp.AppId, new ComputerInput(MessagingApp.Send, unchecked((int)bo.Id.Value), "never"));
            Assert.AreEqual(2, to.Conversations.Single().Lines.Count, "whoever they wrote to can answer");
            CollectionAssert.DoesNotContain(PeopleOn(from), bo.Id, "and still doesn't see them listed");
        }

        private static CrewRecordId[] PeopleOn(MessagingApp app)
        {
            using System.IO.BinaryReader reader = new(new System.IO.MemoryStream(ComputerSnapshots.DataOf(app)));
            return MessagingReport.Read(reader).People.Select(person => person.Id).ToArray();
        }

        internal static CrewRecord GiveCard(ComputerDevice device, string name, string job, AccessLevel access = AccessLevel.None)
        {
            IdAccessSubSystem ids = SubSystems.Get<IdAccessSubSystem>();
            CrewRecord record = ids.CreateCrewRecord(name, job, IdAccessSubSystem.DepartmentForRole(job), AccessMask.FromLevels(access));
            Item card = SubSystems.Get<ItemSubSystem>().SpawnItemInContainer(Items.IDCard, device.Slots.Slot(DeviceSlotKind.Card));
            ids.BindIdCard((IDCard)card, record.Id);
            return record;
        }

        private ComputerDevice WearPda()
        {
            EmptyHands(Body);
            Assert.IsTrue(Inventory.TryGetTypeContainer(ContainerType.Identification, 0, out AttachedContainer slot));
            slot.Purge();
            return SubSystems.Get<ItemSubSystem>().SpawnItemInContainer(Items.PDA, slot).GetComponent<ComputerDevice>();
        }
    }
}
