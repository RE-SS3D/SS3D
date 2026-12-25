using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using FishNet;
using NUnit.Framework;
using SS3D.Core;
using SS3D.Data.Generated;
using SS3D.Interactions;
using SS3D.Systems.Area;
using SS3D.Systems.Combat;
using SS3D.Systems.Construction;
using SS3D.Systems.Electricity;
using SS3D.Systems.Furniture;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.StructuralDamage;
using SS3D.Systems.Tile;
using SS3D.UI.MachineInterface;
using SS3D.UI.MachineInterface.Components;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace SS3D.Tests
{
    // Guards: an APC's power cell is a real item behind a crowbar-pried cover, its panel goes dark without it, and the charger takes and gives one · Not cheaper because: the slot, the cover and the cell are networked prefabs wired by recipes, and the room's lights read the cell through the live APC, area registry and electricity tick
    [Category(TestCategories.Scenarios)]
    [Category(TestCategories.Power)]
    public class PowerCellScenarios : ScenarioFixture
    {
        private static TileSubSystem Tiles => SubSystems.Get<TileSubSystem>();

        [UnityTest]
        public IEnumerator EveryApc_StartsWithACellAt90Percent_AndItsRoomIsLit()
        {
            ApcController[] apcs = Object.FindObjectsByType<ApcController>(FindObjectsSortMode.None);
            Assert.IsNotEmpty(apcs, "The test room has an APC");
            foreach (ApcController apc in apcs)
            {
                Assert.IsTrue(apc.CellPresent, "An APC spawns with its cell");
                Assert.That(apc.Cell.Percent, Is.InRange(90, 100), "it started at 90% and charges from the grid");
                Assert.AreNotEqual(ApcControlFlags.None, apc.Channels, "so every channel is on");
                Assert.IsFalse(apc.GetComponent<ApcCover>().IsOpen, "behind a shut cover");
            }

            // Pack one again and read it before the grid has had a tick to charge it.
            ChangesRoom = true;
            ApcController first = apcs[0];
            ItemLifecycle.ServerDeleteContents(first.gameObject);
            yield return Hold(0.3f);
            typeof(ApcController).GetMethod("PackStartingCell", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(first, null);
            Assert.AreEqual(90, first.Cell.Percent, "a placed APC's cell starts at 90%");
        }

        // ItemLifecycle.ServerDelete skips an item Unity is already destroying; mid-round it must still despawn one.
        [UnityTest]
        public IEnumerator DespawningAnApc_DespawnsItsCellWithIt()
        {
            ChangesRoom = true;
            ApcController apc = Object.FindObjectsByType<ApcController>(FindObjectsSortMode.None).First();
            Item cell = apc.Cell.GetComponent<Item>();

            InstanceFinder.ServerManager.Despawn(apc.gameObject);

            // Read at once: a cell left in the slot would only be destroyed with its parent at the end of the frame.
            Assert.IsFalse(cell.IsSpawned, "the cell is despawned as its APC goes");
            yield return Hold(0.3f);
            Assert.IsTrue(cell == null, "and destroyed");
        }

        [UnityTest]
        public IEnumerator PanelSwitches_OnOutlastsALowCell_AndTheBreakersStopPowerAndCharging()
        {
            ChangesRoom = true;
            ApcController apc = Object.FindObjectsByType<ApcController>(FindObjectsSortMode.None).First();
            LightPower[] lights = LightsOf(apc);
            Hand hand = StandBeside(apc, out Hands _);
            apc.ServerHandleOpenRequest(new InteractionEvent(hand, apc));
            yield return WaitFor(() => OpenDevice() is { ScreenOff: false }, "the panel opens", 3f);
            PrivateFields.Set(apc, "_accessGranted", true);
            yield return Hold(0.3f);

            ChannelRow equipment = OpenDevice().Q<ChannelRow>("channel-equipment");
            Press(equipment.Q<Button>("mode-on"));
            yield return WaitFor(() => apc.SettingOf(ApcControlFlags.Equipment) == ApcChannelSetting.On, "the ON button reaches the APC", 3f);

            Flip(OpenDevice().Q<ToggleSwitch>("charge-mode"));
            yield return WaitFor(() => !apc.ChargeModeOn, "the charge switch reaches the APC", 3f);
            apc.Cell.ServerSetStoredEnergyKwh(apc.Cell.MaxCapacityKwh * 0.1f);
            float held = apc.Cell.StoredEnergyKwh;
            yield return WaitFor(() => apc.Channels == (ApcControlFlags.Equipment | ApcControlFlags.Environment),
                "at 10% the lights on Auto are cut and equipment forced On stays", 3f);
            yield return Hold(1f);
            Assert.LessOrEqual(apc.Cell.StoredEnergyKwh, held, "with charging off the grid doesn't refill it");
            Assert.AreNotEqual("CHARGED", OpenDevice().Q<Label>(className: "battery-bar__state").text, "a flat cell is not charged");

            apc.Cell.ServerSetStoredEnergyKwh(0f);
            yield return WaitFor(() => apc.SettingOf(ApcControlFlags.Equipment) == ApcChannelSetting.Off, "an empty cell drops On to Off", 3f);
            Assert.AreEqual(ApcControlFlags.None, apc.Channels);

            apc.Cell.ServerSetStoredEnergyKwh(apc.Cell.MaxCapacityKwh * 0.5f);
            yield return WaitFor(() => apc.Channels == (ApcControlFlags.Lighting | ApcControlFlags.Environment), "Auto channels come back", 3f);
            yield return WaitFor(() => lights.All(light => light.Visual == LightPower.FixtureVisual.Normal), "and the lights", 5f);

            float before = apc.Cell.StoredEnergyKwh;
            Flip(OpenDevice().Q<ToggleSwitch>("main-breaker"));
            yield return WaitFor(() => !apc.MainBreakerOn, "the main breaker reaches the APC", 3f);
            Assert.AreEqual(ApcControlFlags.None, apc.Channels, "off, it feeds nothing");
            yield return WaitFor(() => lights.All(light => light.Visual != LightPower.FixtureVisual.Normal), "the room loses its APC lighting", 3f);
            yield return Hold(1f);
            Assert.AreEqual(before, apc.Cell.StoredEnergyKwh, 0.001f, "and nothing drains the cell");

            Flip(OpenDevice().Q<ToggleSwitch>("main-breaker"));
            yield return WaitFor(() => lights.All(light => light.Visual == LightPower.FixtureVisual.Normal), "back on, the lights return", 5f);
            apc.RequestClose();
            yield return WaitFor(() => OpenDevice() == null, "the panel closes", 3f);
        }

        [UnityTest]
        public IEnumerator MovingAnAirlock_SpendsEnergyOnTopOfItsStandingDraw()
        {
            ChangesRoom = true;
            AirLockOpener airlock = Object.FindObjectsByType<AirLockOpener>(FindObjectsSortMode.None).First();
            BasicPowerConsumer consumer = airlock.GetComponent<BasicPowerConsumer>();
            yield return WaitFor(() => !airlock.IsOpen && airlock.IsPowered, "a shut, powered airlock", 10f);
            Assert.AreEqual(0.01f, consumer.PowerNeeded, 0.0001f, "standing still it draws 10 W");

            airlock.ServerPulseOpen();
            Assert.IsTrue(airlock.IsOpen);
            Assert.AreEqual(0.26f, consumer.PowerNeeded, 0.001f, "opening spends 50 J within one tick");
            yield return WaitFor(() => consumer.PowerNeeded < 0.02f, "then it is back to standing draw", 2f);
        }

        [UnityTest]
        public IEnumerator SwapLoop_PryTakeAndInsert_DarkensThenRelightsTheRoom()
        {
            ChangesRoom = true;
            ApcController apc = Object.FindObjectsByType<ApcController>(FindObjectsSortMode.None).First();
            ApcCover cover = apc.GetComponent<ApcCover>();
            LightPower[] lights = LightsOf(apc);
            Assert.IsNotEmpty(lights, "The APC's room has light fixtures");
            yield return WaitFor(() => lights.All(light => light.Visual == LightPower.FixtureVisual.Normal), "the room is lit from its APC", 10f);

            Hand hand = StandBeside(apc, out Hands _);
            Assert.IsFalse(cover.ReleasesCell, "a shut cover keeps the cell out of reach");

            // A crowbar pries the cover, and a 2 s pry runs to its end while the engineer stands still.
            ItemSubSystem items = SubSystems.Get<ItemSubSystem>();
            Assert.IsTrue(hand.Container.AddItem(items.SpawnItem(Items.Crowbar, Body.transform.position, Quaternion.identity)));
            InteractionEvent withCrowbar = new(hand.GetActiveTool(), cover);
            PryApcCoverInteraction pry = new(cover);
            Assert.IsTrue(pry.CanInteract(withCrowbar), "A crowbar can pry a shut cover. " + Why(withCrowbar, cover));
            Assert.IsTrue(pry.Start(withCrowbar, null), "the pry takes time");
            float started = Time.time;
            while (pry.Update(withCrowbar, null))
            {
                yield return null;
            }

            Assert.GreaterOrEqual(Time.time - started, PryApcCoverInteraction.PrySeconds - 0.1f);
            Assert.IsTrue(cover.IsOpen, "the cover is open");

            // An empty hand takes the cell: the room loses its APC and falls back to the fixtures' own cells.
            EmptyHands(Body);
            yield return Hold(0.2f);
            TakePowerCellInteraction take = new();
            InteractionEvent bare = new(hand, cover);
            Assert.IsTrue(take.CanInteract(bare), "An empty hand can take the cell");
            take.Start(bare, null);
            Assert.IsFalse(apc.CellPresent, "the slot is empty");
            Assert.IsTrue(hand.ItemInHand != null && hand.ItemInHand.TryGetComponent(out PowerCellItem held) && held != null, "the cell is in the hand");
            Assert.IsTrue(hand.ItemInHand.GetComponent<PowerCellItem>().IsMegacell, "an APC runs on a megacell");
            Assert.AreEqual(ApcControlFlags.None, apc.Channels, "no cell, no channels");
            yield return WaitFor(() => lights.All(light => light.Visual != LightPower.FixtureVisual.Normal), "the room loses its APC lighting", 3f);

            // With no cell the panel opens dark.
            Assert.IsFalse(apc.ScreenPowered, "no cell, no panel");
            apc.ServerHandleOpenRequest(new InteractionEvent(hand, apc));
            yield return WaitFor(() => OpenDevice() is { ScreenOff: true }, "the open panel is dark", 3f);
            Assert.IsFalse(OpenDevice().ScreenScroll.enabledSelf, "nothing on it can be used");

            // The same cell goes back in.
            yield return Hold(0.2f);
            InsertPowerCellInteraction insert = new();
            InteractionEvent withCell = new(hand.GetActiveTool(), cover);
            Assert.IsTrue(insert.CanInteract(withCell), "A held cell goes into the open, empty slot");
            insert.Start(withCell, null);
            Assert.IsTrue(apc.CellPresent, "the APC has its cell back");
            Assert.IsTrue(hand.IsEmpty(), "the hand is empty again");
            yield return WaitFor(() => lights.All(light => light.Visual == LightPower.FixtureVisual.Normal), "the lights return", 5f);
            yield return WaitFor(() => OpenDevice() is { ScreenOff: false }, "the panel lights up again with its cell", 3f);
            apc.RequestClose();
            yield return WaitFor(() => OpenDevice() == null, "and closes", 3f);

            // A second cell is refused while the slot is taken.
            Item spare = items.SpawnItem(Items.PowerCell, Body.transform.position, Quaternion.identity);
            Assert.IsTrue(hand.Container.AddItem(spare));
            Assert.IsFalse(insert.CanInteract(new InteractionEvent(hand.GetActiveTool(), cover)), "the slot is taken");
            EmptyHands(Body);

            // An empty hand shuts the cover.
            yield return Hold(0.2f);
            CloseApcCoverInteraction close = new(cover, withCrowbar: false);
            InteractionEvent shut = new(hand, cover);
            Assert.IsTrue(close.CanInteract(shut));
            close.Start(shut, null);
            Assert.IsFalse(cover.IsOpen);
        }

        [UnityTest]
        public IEnumerator ContainerCommands_CannotOpenAShutApcsCellSlot()
        {
            ApcController apc = Object.FindObjectsByType<ApcController>(FindObjectsSortMode.None).First();
            AttachedContainer slot = apc.GetComponent<ApcCover>().CellSlot;
            Hand hand = StandBeside(apc, out Hands _);
            yield return Hold(0.3f);
            Assert.IsTrue(hand.CanInteract(slot.gameObject), "the slot is in reach, so only the APC refuses");

            ContainerViewer viewer = Body.GetComponent<ContainerViewer>();
            viewer.CmdShowContainerUI(slot);
            yield return Hold(0.5f);

            Assert.IsFalse(viewer.CanModifyContainer(slot), "or an inventory command takes the cell past the cover and the pry");
        }

        [UnityTest]
        public IEnumerator ShotUpApc_KeepsItsCell_AndAnyoneCanTakeIt()
        {
            ChangesRoom = true;
            ApcController apc = Object.FindObjectsByType<ApcController>(FindObjectsSortMode.None).First();
            ApcCover cover = apc.GetComponent<ApcCover>();
            BreakableDevice casing = apc.GetComponent<BreakableDevice>();
            Hand hand = StandBeside(apc, out Hands _);
            EmptyHands(Body);

            while (!casing.IsBroken)
            {
                Assert.IsTrue(casing.ServerApplyDamage(12f, StructuralDamageSource.Melee));
            }

            yield return Hold(0.3f);
            Assert.IsTrue(cover.IsOpen, "a smashed APC's cover is knocked off");
            Assert.IsTrue(apc.CellPresent, "the cell is still in it");
            Assert.IsFalse(cover.AcceptsCell, "it takes no new one");

            TakePowerCellInteraction take = new();
            InteractionEvent bare = new(hand, cover);
            Assert.IsTrue(take.CanInteract(bare), "anyone can take the cell. " + Why(bare, cover));
            take.Start(bare, null);
            Assert.IsFalse(apc.CellPresent);
            Assert.IsTrue(hand.ItemInHand != null && hand.ItemInHand.GetComponent<PowerCellItem>() != null);
        }

        [UnityTest]
        public IEnumerator BlownWall_TakesTheApcAndItsCell()
        {
            ChangesRoom = true;
            ApcController apc = Object.FindObjectsByType<ApcController>(FindObjectsSortMode.None).First();
            PowerCellItem cell = apc.Cell;
            Assert.IsNotNull(cell);

            PlacedTileObject mount = apc.GetComponent<PlacedTileObject>();
            TileCoord coord = new(Tiles.CurrentMap.MapId, mount.WorldOrigin.x, mount.WorldOrigin.y);
            Assert.IsTrue(SubSystems.Get<StructuralDamageSubSystem>().TryApplyStructuralDamage(coord, 1000f, StructuralDamageSource.Blast));
            yield return WaitFor(() => apc == null, "the APC goes with its wall");
            yield return WaitFor(() => cell == null, "and the cell inside it", 3f);
        }

        [UnityTest]
        public IEnumerator Charger_TakesACellWithoutPower_AndGivesItBack()
        {
            ChangesRoom = true;
            var chargerSo = (TileObjectSo)Tiles.GetAsset("PowerCellCharger");
            Assert.IsTrue(Tiles.CurrentMap.PlaceTileObject(chargerSo, new Vector3(1f, 0f, -2f), Direction.North, true, false, false,
                out GameObject placed), "A charger places in the room");
            PowerCellCharger charger = placed.GetComponent<PowerCellCharger>();
            Assert.IsNotNull(charger, "its prefab carries the charger");
            Assert.IsNotNull(charger.CellSlot, "and a slot");
            Assert.IsFalse(charger.CellSlot.GetComponentInParent<IStorageAccessGate>().AllowsStorageAccess,
                "which inventory commands can't open");
            yield return Hold(0.4f);

            Teleport(Body, new Vector3(1f, Body.transform.position.y, -1f));
            Body.transform.rotation = Quaternion.LookRotation(Vector3.back);
            yield return Hold(0.3f);
            Physics.SyncTransforms();
            EmptyHands(Body);
            Hands hands = Body.GetComponent<Hands>();
            Hand hand = TwoHandedWeaponRules.FindHand(hands, HandSide.Right);
            hands.ServerSelectHand(hand);

            // A megacell doesn't fit a cell charger.
            ItemSubSystem items = SubSystems.Get<ItemSubSystem>();
            Item megacell = items.SpawnItem(Items.MegacellUpgraded, Body.transform.position, Quaternion.identity);
            Assert.IsTrue(hand.Container.AddItem(megacell));
            yield return Hold(0.2f);
            Assert.IsFalse(new InsertPowerCellInteraction().CanInteract(new InteractionEvent(hand.GetActiveTool(), charger)),
                "a megacell is refused");
            EmptyHands(Body);
            yield return Hold(0.2f);

            Item spare = items.SpawnItem(Items.PowerCell, Body.transform.position, Quaternion.identity);
            PowerCellItem cell = spare.GetComponent<PowerCellItem>();
            float half = cell.MaxCapacityKwh * 0.5f;
            cell.ServerSetStoredEnergyKwh(half);
            Assert.IsTrue(hand.Container.AddItem(spare));
            yield return Hold(0.2f);

            InsertPowerCellInteraction insert = new();
            InteractionEvent withCell = new(hand.GetActiveTool(), charger);
            GameObject leads = (GameObject)PrivateFields.Get(charger, "_leads");
            Assert.IsFalse(leads.activeSelf, "an empty charger shows no leads");

            Assert.IsTrue(SubSystems.Get<AreaSubSystem>().TryGetEffectiveApcForDevice(charger, out IApcChannelSource source),
                "the charger stands in a room with an APC");
            ApcController apc = (ApcController)source;
            yield return Hold(0.5f);
            Assert.AreEqual(PowerStatus.Powered, charger.PowerStatus, "an empty charger on a live grid draws its trickle");

            // Its channel off: the charger takes the cell anyway, and it gains nothing.
            apc.ServerSetChannel(ApcControlFlags.Equipment, ApcChannelSetting.Off);
            yield return Hold(0.5f);
            Assert.AreEqual(PowerStatus.Inactive, charger.PowerStatus, "the Equipment channel is off");
            Assert.IsTrue(insert.CanInteract(withCell), "an unpowered charger takes a cell. " + Why(withCell, charger));
            insert.Start(withCell, null);
            Assert.AreSame(cell, charger.Cell, "the cell sits in the slot");
            Assert.IsTrue(hand.IsEmpty());
            Assert.IsFalse(charger.isIdle, "a part-charged cell asks for the full rate");
            Assert.IsFalse(charger.AcceptsCell, "the slot is taken");
            yield return Hold(1.5f);
            Assert.AreEqual(half, cell.StoredEnergyKwh, 0.000001f, "unpowered, it charges nothing");

            // The cell is seen standing on the charger, not hidden away or tilted as the hand held it.
            Assert.IsTrue(spare.GetComponentInChildren<MeshRenderer>().enabled, "the cell is visible");
            Assert.IsTrue(leads.activeInHierarchy, "with its leads clipped on");
            Assert.Less(Vector3.Distance(charger.CellSlot.transform.position, spare.transform.position), 0.01f);
            Assert.Less(Quaternion.Angle(charger.transform.rotation, spare.transform.rotation), 1f, "upright");

            // Powered again, it fills an empty standard cell in /tg/'s time: 10 kJ at 2.5 kW.
            cell.ServerSetStoredEnergyKwh(0f);
            apc.ServerSetChannel(ApcControlFlags.Equipment, ApcChannelSetting.Auto);
            float restored = Time.time;
            yield return WaitFor(() => cell.IsFull, "powered again, it fills the cell", 10f);
            float fillSeconds = Time.time - restored;
            Debug.Log($"[PowerCellScenarios] standard cell, empty to full: {fillSeconds:0.00} s");
            Assert.That(fillSeconds, Is.InRange(3.5f, 7f), "about 4 seconds");
            Assert.AreEqual(PowerStatus.Powered, charger.PowerStatus);

            // Taking it out sends the charger idle.
            TakePowerCellInteraction take = new();
            InteractionEvent bare = new(hand, charger);
            Assert.IsTrue(take.CanInteract(bare), "a cell can always come out");
            take.Start(bare, null);
            Assert.IsNull(charger.Cell);
            Assert.IsFalse(leads.activeSelf, "the leads come off with the cell");
            Assert.IsTrue(charger.isIdle);
            Assert.IsTrue(hand.ItemInHand != null && hand.ItemInHand.GetComponent<PowerCellItem>() == cell);
        }

        [UnityTest]
        public IEnumerator Smes_HoldsWhatItsFiveMegacellsAddUpTo()
        {
            ChangesRoom = true;
            var smesSo = (TileObjectSo)Tiles.GetAsset("SMES");
            Assert.IsTrue(Tiles.CurrentMap.PlaceTileObject(smesSo, new Vector3(1f, 0f, -2f), Direction.North, true, false, false,
                out GameObject placed), "An SMES places in the room");
            yield return Hold(0.5f);

            SmesBattery smes = placed.GetComponent<SmesBattery>();
            AttachedContainer bank = placed.GetComponentInChildren<AttachedContainer>();
            // The bank is the machine's parts container: its board and capacitor sit beside the cells.
            List<PowerCellItem> cells = bank.Items.Select(item => item.GetComponent<PowerCellItem>()).Where(cell => cell != null).ToList();

            Assert.AreEqual(SmesBattery.CellCount, cells.Count);
            Assert.IsTrue(cells.All(cell => cell.IsMegacell));
            Assert.IsFalse(bank.GetComponentInParent<IStorageAccessGate>().AllowsStorageAccess, "no inventory command takes one out");
            Assert.That(smes.MaxCapacityKwh, Is.EqualTo(cells.Sum(cell => cell.MaxCapacityKwh)).Within(0.001f));
            Assert.That(smes.StoredEnergyKwh, Is.EqualTo(smes.MaxCapacityKwh).Within(0.001f), "it starts full");

            // No cable reaches it, so nothing but the test moves its charge.
            smes.StoredEnergyKwh = 4f;
            Assert.That(cells.Sum(cell => cell.StoredEnergyKwh), Is.EqualTo(4f).Within(0.001f), "the cells hold it");
            Assert.That(cells[0].StoredEnergyKwh, Is.EqualTo(cells[0].MaxCapacityKwh).Within(0.001f), "one fills after another");
            Assert.AreEqual(0f, cells[4].StoredEnergyKwh);

            smes.RemovePowerKw(1f, 3600f);
            Assert.That(cells.Sum(cell => cell.StoredEnergyKwh), Is.EqualTo(3f).Within(0.001f));

            // The panel goes to 200 kW, and down to 0 without its output lights erring (an error log fails the test).
            SmesController panel = placed.GetComponent<SmesController>();
            PrivateFields.Set(panel, "_outputMaxKw", 200f);
            yield return Hold(0.3f);
            Assert.AreEqual(200f, smes.MaxDischargeRateKw, 0.001f, "the panel's setting is the battery's");
            PrivateFields.Set(panel, "_outputMaxKw", 0f);
            yield return Hold(1.5f);
            Assert.AreEqual(0f, smes.MaxDeliverableKw(0.2f), 0.001f);
        }

        [UnityTest]
        public IEnumerator Console_SetsTheChargeOfTheCellInHand()
        {
            ChangesRoom = true;
            EmptyHands(Body);
            yield return Console.Expect("cellcharge 50", "hold a power cell");

            // Every small cell is called "PowerCell", the never-draining Admin one too: the name has to mean the plain cell.
            yield return Console.Expect("spawn PowerCell hand", "spawned in hand");
            PowerCellItem cell = Body.GetComponent<Hands>().SelectedHand.ItemInHand.GetComponent<PowerCellItem>();
            Assert.IsFalse(cell.IsInfinite, "not the Admin cell");

            yield return Console.Expect("cellcharge 25", "set to 25%");
            Assert.That(cell.StoredEnergyKwh, Is.EqualTo(cell.MaxCapacityKwh * 0.25f).Within(0.000001f));
            yield return Console.Expect("cellcharge 0", "set to 0%");
            Assert.AreEqual(0f, cell.StoredEnergyKwh);
            EmptyHands(Body);
        }

        [UnityTest]
        public IEnumerator Outage_RoomStaysWhiteOnItsCell_ThenTheApcCutsChannels_AndAnSmesRefillsIt()
        {
            ChangesRoom = true;
            ApcController apc = Object.FindObjectsByType<ApcController>(FindObjectsSortMode.None).First();
            LightPower[] lights = LightsOf(apc);
            yield return WaitFor(() => lights.All(light => light.Visual == LightPower.FixtureVisual.Normal && light.EmergencyCell.Armed),
                "the room is lit from mains and the fixture cells are armed", 10f);

            // The outage: every generator and SMES leaves the grid, so the APC has only its cell.
            ElectricitySubSystem electricity = SubSystems.Get<ElectricitySubSystem>();
            List<IElectricDevice> sources = Object.FindObjectsByType<MonoBehaviour>(FindObjectsSortMode.None)
                .Where(source => source is IPowerProducer || (source is IPowerStorage && source is not ApcController))
                .OfType<IElectricDevice>()
                .ToList();
            SmesBattery smes = sources.OfType<SmesBattery>().First();
            foreach (IElectricDevice source in sources)
            {
                electricity.RemoveElectricalElement(source);
            }

            yield return Hold(1f);
            Assert.AreEqual(ApcControlFlags.All, apc.Channels, "a charged cell carries everything");
            Assert.IsTrue(lights.All(light => light.Visual == LightPower.FixtureVisual.Normal), "and the room stays white");

            apc.Cell.ServerSetStoredEnergyKwh(apc.Cell.MaxCapacityKwh * 0.2f);
            yield return WaitFor(() => apc.Channels == (ApcControlFlags.Lighting | ApcControlFlags.Environment), "equipment is cut below 30%", 3f);
            Assert.IsTrue(lights.All(light => light.Visual == LightPower.FixtureVisual.Normal), "the lights are still white");
            Assert.AreEqual(ApcChannelSetting.Auto, apc.SettingOf(ApcControlFlags.Equipment), "its switch stays on Auto");

            apc.Cell.ServerSetStoredEnergyKwh(apc.Cell.MaxCapacityKwh * 0.14f);
            yield return WaitFor(() => lights.All(light => light.Visual == LightPower.FixtureVisual.Emergency && light.IsOnEmergencyCell),
                "below 15% the fixtures fall back to their own cells", 3f);
            Assert.AreEqual(ApcControlFlags.Environment, apc.Channels);

            // The SMES alone comes back: it refills the cell by 1% a second, and the lights return at 20%.
            float low = apc.Cell.StoredEnergyKwh;
            electricity.AddElectricalElement(smes);
            yield return WaitFor(() => apc.Cell.StoredEnergyKwh > low, "the SMES refills the APC's cell", 3f);
            yield return WaitFor(() => lights.All(light => light.Visual == LightPower.FixtureVisual.Normal), "and the lights come back", 15f);

            apc.Cell.ServerSetStoredEnergyKwh(apc.Cell.MaxCapacityKwh);
            yield return WaitFor(() => apc.Channels == ApcControlFlags.All, "a charged cell brings it all back", 3f);
        }

        private static void Press(Button button)
        {
            using NavigationSubmitEvent submit = NavigationSubmitEvent.GetPooled();
            submit.target = button;
            button.SendEvent(submit);
        }

        private static void Flip(ToggleSwitch toggle)
        {
            VisualElement track = toggle.Q(className: "toggle-switch__track");
            using ClickEvent click = ClickEvent.GetPooled();
            click.target = track;
            track.SendEvent(click);
        }

        /// <summary>The device panel open on the host's screen, or null.</summary>
        private static DiegeticDeviceShell OpenDevice() =>
            Object.FindObjectsByType<UIDocument>(FindObjectsSortMode.None)
                .Select(document => document.rootVisualElement?.Q<DiegeticDeviceShell>())
                .FirstOrDefault(shell => shell != null);

        private static string Why(InteractionEvent ev, IPowerCellSocket socket)
        {
            Hand hand = PowerCellInteractionContext.HandOf(ev);
            return $"actorCanAct={PowerCellInteractionContext.ActorCanAct(ev)} hand={(hand != null)} canActNow={hand != null && hand.CanActNow()} "
                   + $"range={SS3D.Interactions.Extensions.InteractionExtensions.RangeCheck(ev)} accepts={socket.AcceptsCell} releases={socket.ReleasesCell} "
                   + $"source={ev.Source?.GetType().Name} crowbar={ConstructionTool.Is(ev.Source as Item, ConstructionToolKind.Crowbar)}";
        }

        private static LightPower[] LightsOf(ApcController apc)
        {
            AreaSubSystem areas = SubSystems.Get<AreaSubSystem>();
            Assert.IsTrue(areas.TryResolveAreaIdForDevice(apc.GetComponent<PlacedTileObject>(), out AreaId apcArea));
            return Object.FindObjectsByType<LightPower>(FindObjectsSortMode.None)
                .Where(light => areas.TryResolveAreaIdForDevice(light.GetComponent<PlacedTileObject>(), out AreaId id) && id == apcArea)
                .ToArray();
        }

        /// <summary>Puts the body a step in front of the APC, facing it, with an empty selected right hand.</summary>
        private Hand StandBeside(ApcController apc, out Hands hands)
        {
            Vector3 facing = apc.transform.forward;
            Vector3 stand = apc.transform.position + (facing * 1.0f);
            Teleport(Body, new Vector3(stand.x, Body.transform.position.y, stand.z));
            Body.transform.rotation = Quaternion.LookRotation(-facing);
            Physics.SyncTransforms();
            EmptyHands(Body);
            hands = Body.GetComponent<Hands>();
            Hand hand = TwoHandedWeaponRules.FindHand(hands, HandSide.Right);
            hands.ServerSelectHand(hand);
            return hand;
        }
    }
}
