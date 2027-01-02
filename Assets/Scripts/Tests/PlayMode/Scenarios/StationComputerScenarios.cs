using System.Collections;
using System.Linq;
using NUnit.Framework;
using SS3D.Core;
using SS3D.Data.Generated;
using SS3D.Interactions;
using SS3D.Systems.Area;
using SS3D.Systems.Comms;
using SS3D.Systems.Computers;
using SS3D.Systems.Computers.Apps;
using SS3D.Systems.Electricity;
using SS3D.Systems.IdAccess;
using SS3D.Systems.Interactions;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Tile;
using SS3D.UI.Computers;
using SS3D.UI.MachineInterface;
using UnityEngine;
using UnityEngine.TestTools;

namespace SS3D.Tests
{
    // Guards: a station computer opens for whoever stands at it, takes a card and a disk from the hand, copies apps to and from the disk, runs on the room's power, closes when they walk off, shows each card only its own messages, and starts an open app again for another card (pda.md §2–4) · Not cheaper because: reach, the hand's click, area power and the owner RPCs meet only on a placed machine in a running round
    [Category(TestCategories.Scenarios)]
    public class StationComputerScenarios : ScenarioFixture
    {
        private Hand Selected => Body.GetComponent<HumanInventory>().Hands.SelectedHand;

        [UnityTest]
        public IEnumerator Computer_OpensInReach_TakesADisk_AndGoesDarkWithTheRoom()
        {
            ChangesRoom = true;
            EmptyHands(Body);
            ComputerDevice computer = Place("StationComputer").GetComponent<ComputerDevice>();
            StationComputerController screen = computer.GetComponent<StationComputerController>();
            BasicPowerConsumer power = computer.GetComponent<BasicPowerConsumer>();
            yield return WaitFor(() => power.PowerStatus == PowerStatus.Powered, "the room powers it");
            StandAt(computer);
            yield return Hold(0.3f);

            yield return Use(computer, "OpenMachineInterfaceInteraction");
            yield return WaitFor(() => screen.IsScreenOpen && computer.IsOn, "it opens and starts");
            screen.OpenApp(NotesApp.AppId);
            yield return WaitFor(() => computer.OpenAppId == NotesApp.AppId, "an app opens");
            Assert.IsNull(computer.Charge, "it has no cell");
            Assert.IsTrue(computer.HasSignal, "it is wired");

            Item item = SubSystems.Get<ItemSubSystem>().SpawnItemInContainer(Items.DataDisk, Selected.Container);
            yield return Hold(0.3f);
            yield return Use(computer, "InsertIntoDeviceInteraction");
            yield return WaitFor(() => computer.Slots.Disk != null, "the disk goes in");
            yield return Hold(0.2f);
            CollectionAssert.IsEmpty(item.GetComponentsInChildren<Renderer>().Where(part => !part.forceRenderingOff), "and is out of sight in it");
            ComputerStorage disk = computer.Slots.Disk.Storage;
            Assert.IsTrue(ComputerAppCatalog.TryGet("atmos", out ComputerAppDefinition scan));
            Assert.IsTrue(ComputerAppCatalog.TryGet("supermatter", out ComputerAppDefinition crystal));
            Assert.AreEqual(ComputerInstallRefusal.None, computer.ServerInstall(scan));
            Assert.AreEqual(ComputerInstallRefusal.None, computer.ServerInstall(crystal));
            screen.OpenApp(HubApp.AppId);
            yield return WaitFor(() => computer.OpenAppId == HubApp.AppId, "the hub opens");
            screen.Input(HubApp.AppId, HubApp.CopyToDisk, 0, "atmos");
            screen.Input(HubApp.AppId, HubApp.CopyToDisk, 0, "settings");
            yield return WaitFor(() => disk.Has("atmos"), "it copies to the disk");
            Assert.IsFalse(disk.Has("settings"), "but nothing of the system's");
            Assert.AreEqual(scan.Size, disk.Used);

            screen.Input(HubApp.AppId, HubApp.Remove, 0, "atmos");
            yield return WaitFor(() => !computer.Storage.Has("atmos"), "it comes off the computer");
            screen.Input(HubApp.AppId, HubApp.CopyFromDisk, 0, "atmos");
            yield return WaitFor(() => computer.Storage.Has("atmos"), "and back from the disk, with no card at all");
            screen.Input(HubApp.AppId, HubApp.RemoveFromDisk, 0, "atmos");
            yield return WaitFor(() => disk.Used == 0, "the disk is empty again");
            screen.Input(HubApp.AppId, HubApp.EjectDisk, 0, string.Empty);
            yield return WaitFor(() => Selected.ItemInHand == item, "it ejects into the hand");

            Assert.IsTrue(SubSystems.Get<AreaSubSystem>().TryGetEffectiveApcForDevice(power, out _), "the room's APC feeds it");
            SetEquipmentPower(ApcChannelSetting.Off);
            yield return WaitFor(() => !computer.IsOn, "without power it goes dark", 6f);
            Assert.IsTrue(screen.IsScreenOpen, "the window stays");
            SetEquipmentPower(ApcChannelSetting.On);
            yield return WaitFor(() => computer.IsOn, "it starts again by itself for whoever still looks at it", 8f);

            Teleport(Body, Body.transform.position + (Vector3.back * 3f));
            yield return WaitFor(() => !screen.IsScreenOpen, "it closes for someone who walks off");
        }

        [UnityTest]
        public IEnumerator Computer_ShowsEachCardOnlyItsOwnMessages()
        {
            ChangesRoom = true;
            ComputerDevice computer = Place("StationComputer").GetComponent<ComputerDevice>();
            ComputerDevice theirs = SubSystems.Get<ItemSubSystem>().SpawnItem(Items.PDA, computer.transform.position + Vector3.back + Vector3.up, Quaternion.identity).GetComponent<ComputerDevice>();
            BasicPowerConsumer power = computer.GetComponent<BasicPowerConsumer>();
            yield return WaitFor(() => power.PowerStatus == PowerStatus.Powered && theirs.Slots.Cell != null, "both have power");
            CrewRecord ana = ComputerDeviceScenarios.GiveCard(computer, "Ana Lima", "Doctor");
            CrewRecord bo = ComputerDeviceScenarios.GiveCard(theirs, "Bo Reis", "Miner");
            yield return WaitFor(() => computer.Card != null && theirs.Card != null, "both have a card");
            Assert.IsTrue(computer.TryGetApp(out MessagingApp shared));
            Assert.IsTrue(theirs.TryGetApp(out MessagingApp to));
            Assert.IsTrue(computer.ServerTurnOn() && computer.ServerOpenApp(MessagingApp.AppId));
            Assert.IsTrue(theirs.ServerTurnOn() && theirs.ServerOpenApp(MessagingApp.AppId));
            void Write(ComputerDevice on, CrewRecord with, string words) =>
                on.ServerInput(MessagingApp.AppId, new ComputerInput(MessagingApp.Send, unchecked((int)with.Id.Value), words));

            Write(computer, bo, "bring plasma");
            Write(theirs, ana, "on my way");
            Assert.AreEqual(2, shared.Conversations.Single().Lines.Count);
            Assert.IsTrue(computer.HasNews(MessagingApp.AppId));

            Write(computer, bo, "hurry");
            Assert.AreEqual(MessageRefusal.TooSoon, RefusalOn(shared));
            int opening = computer.Opening;
            Item anasCard = computer.Slots.ItemIn(DeviceSlotKind.Card);
            computer.Slots.ServerTakeOut(DeviceSlotKind.Card, null);
            yield return WaitFor(() => computer.Card == null, "Ana takes her card");
            CrewRecord cy = ComputerDeviceScenarios.GiveCard(computer, "Cy Dale", "Assistant");
            yield return WaitFor(() => computer.Card != null, "the next one puts theirs in");
            Assert.IsEmpty(shared.Conversations, "and sees nothing of Ana's");
            Assert.AreEqual(MessageRefusal.None, RefusalOn(shared));
            Assert.Greater(computer.Opening, opening, "the app came up again");
            Assert.AreEqual(MessagingApp.AppId, computer.OpenAppId);
            Assert.IsFalse(computer.HasNews(MessagingApp.AppId));
            yield return Hold(1.1f);
            Write(computer, bo, "who is this?");
            Assert.AreEqual("who is this?", shared.Conversations.Single().Lines.Single().Words, "theirs begins fresh");
            CollectionAssert.AreEquivalent(new[] { ana.Id, cy.Id }, to.Conversations.Select(conversation => conversation.With));

            computer.Slots.ServerTakeOut(DeviceSlotKind.Card, null);
            yield return WaitFor(() => computer.Card == null, "they take it");
            Assert.IsTrue(computer.Slots.Slot(DeviceSlotKind.Card).AddItem(anasCard));
            Assert.AreEqual(2, shared.Conversations.Single().Lines.Count, "Ana's are there when her card is back");

            Assert.IsTrue(computer.ServerOpenApp(NotesApp.AppId));
            opening = computer.Opening;
            computer.Slots.ServerTakeOut(DeviceSlotKind.Card, null);
            yield return WaitFor(() => computer.Card == null, "she takes it with a note half written");
            Assert.AreEqual(opening, computer.Opening, "the notes are the computer's, so nothing of it is lost");
        }

        private static MessageRefusal RefusalOn(MessagingApp app)
        {
            using System.IO.BinaryReader reader = new(new System.IO.MemoryStream(ComputerSnapshots.DataOf(app)));
            return MessagingReport.Read(reader).Refusal;
        }

        private static GameObject Place(string name)
        {
            TileSubSystem tiles = SubSystems.Get<TileSubSystem>();
            TileObjectSo tile = (TileObjectSo)tiles.GetAsset(name);
            Assert.IsNotNull(tile, name);
            RectInt room = ScenarioAtmos.MainRoom;
            for (int x = room.xMin; x < room.xMax; x++)
            {
                if (tiles.CurrentMap.PlaceTileObject(tile, new Vector3(x, 0f, room.yMax - 1), Direction.South, true, false, false, out GameObject placed))
                {
                    return placed;
                }
            }

            Assert.Fail("no free tile for " + name);
            return null;
        }

        private static void SetEquipmentPower(ApcChannelSetting setting)
        {
            foreach (ApcController apc in Object.FindObjectsByType<ApcController>(FindObjectsSortMode.None))
            {
                apc.ServerSetChannel(ApcControlFlags.Equipment, setting);
            }
        }

        private void StandAt(ComputerDevice computer) =>
            Teleport(Body, new Vector3(computer.transform.position.x, Body.transform.position.y, computer.transform.position.z - 1f));

        private IEnumerator Use(ComputerDevice computer, string verb)
        {
            string refusal = Body.GetComponent<InteractionController>().RunInteractionForTesting(computer.gameObject,
                computer.transform.position + (Vector3.up * 0.6f), verb, IntentType.Help);
            Assert.IsNull(refusal, refusal);
            yield return null;
        }
    }
}
