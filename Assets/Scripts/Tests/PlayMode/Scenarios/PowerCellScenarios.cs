using System.Collections;
using System.Linq;
using NUnit.Framework;
using SS3D.Core;
using SS3D.Data.Generated;
using SS3D.Interactions;
using SS3D.Systems.Area;
using SS3D.Systems.Combat;
using SS3D.Systems.Construction;
using SS3D.Systems.Electricity;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.StructuralDamage;
using SS3D.Systems.Tile;
using SS3D.UI.MachineInterface;
using UnityEngine;
using UnityEngine.TestTools;

namespace SS3D.Tests
{
    // Guards: an APC's power cell is a real item behind a crowbar-pried cover, and the charger takes and gives one · Not cheaper because: the slot, the cover and the cell are networked prefabs wired by recipes, and the room's lights read the cell through the live APC, area registry and electricity tick
    [Category(TestCategories.Scenarios)]
    public class PowerCellScenarios : ScenarioFixture
    {
        private static TileSubSystem Tiles => SubSystems.Get<TileSubSystem>();

        [UnityTest]
        public IEnumerator EveryApc_StartsWithAFullCell_AndItsRoomIsLit()
        {
            ApcController[] apcs = Object.FindObjectsByType<ApcController>(FindObjectsSortMode.None);
            Assert.IsNotEmpty(apcs, "The test room has an APC");
            foreach (ApcController apc in apcs)
            {
                Assert.IsTrue(apc.CellPresent, "An APC spawns with its cell");
                Assert.AreEqual(100, apc.Cell.Percent, "the cell is full");
                Assert.AreNotEqual(ApcControlFlags.None, apc.Channels, "so every channel is on");
                Assert.IsFalse(apc.GetComponent<ApcCover>().IsOpen, "behind a shut cover");
            }

            yield return null;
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
            Assert.AreEqual(ApcControlFlags.None, apc.Channels, "no cell, no channels");
            yield return WaitFor(() => lights.All(light => light.Visual != LightPower.FixtureVisual.Normal), "the room loses its APC lighting", 3f);

            // The same cell goes back in.
            yield return Hold(0.2f);
            InsertPowerCellInteraction insert = new();
            InteractionEvent withCell = new(hand.GetActiveTool(), cover);
            Assert.IsTrue(insert.CanInteract(withCell), "A held cell goes into the open, empty slot");
            insert.Start(withCell, null);
            Assert.IsTrue(apc.CellPresent, "the APC has its cell back");
            Assert.IsTrue(hand.IsEmpty(), "the hand is empty again");
            yield return WaitFor(() => lights.All(light => light.Visual == LightPower.FixtureVisual.Normal), "the lights return", 5f);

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
        public IEnumerator Charger_RefusesAnUnpoweredSlot_ThenTakesAndGivesACell()
        {
            ChangesRoom = true;
            var chargerSo = (TileObjectSo)Tiles.GetAsset("PowerCellCharger");
            Assert.IsTrue(Tiles.CurrentMap.PlaceTileObject(chargerSo, new Vector3(1f, 0f, -2f), Direction.North, true, false, false,
                out GameObject placed), "A charger places in the room");
            PowerCellCharger charger = placed.GetComponent<PowerCellCharger>();
            Assert.IsNotNull(charger, "its prefab carries the charger");
            Assert.IsNotNull(charger.CellSlot, "and a slot");
            yield return Hold(0.4f);

            Teleport(Body, new Vector3(1f, Body.transform.position.y, -1f));
            Body.transform.rotation = Quaternion.LookRotation(Vector3.back);
            yield return Hold(0.3f);
            Physics.SyncTransforms();
            EmptyHands(Body);
            Hands hands = Body.GetComponent<Hands>();
            Hand hand = TwoHandedWeaponRules.FindHand(hands, HandSide.Right);
            hands.ServerSelectHand(hand);

            Item spare = SubSystems.Get<ItemSubSystem>().SpawnItem(Items.PowerCell, Body.transform.position, Quaternion.identity);
            PowerCellItem cell = spare.GetComponent<PowerCellItem>();
            cell.ServerSetStoredEnergyKwh(1f);
            Assert.IsTrue(hand.Container.AddItem(spare));
            yield return Hold(0.2f);

            InsertPowerCellInteraction insert = new();
            InteractionEvent withCell = new(hand.GetActiveTool(), charger);

            // The test room has no grid: an unfunded charger blinks red.
            charger.PowerStatus = PowerStatus.Inactive;
            Assert.IsFalse(insert.CanInteract(withCell), "an unpowered charger refuses a cell");

            charger.PowerStatus = PowerStatus.Powered;
            Assert.IsTrue(insert.CanInteract(withCell), "a funded one takes it. " + Why(withCell, charger));
            insert.Start(withCell, null);
            Assert.AreSame(cell, charger.Cell, "the cell sits in the slot");
            Assert.IsTrue(hand.IsEmpty());
            Assert.IsFalse(charger.isIdle, "a part-charged cell draws the full rate");
            Assert.IsFalse(charger.AcceptsCell, "the slot is taken");

            // Taking it out is allowed whatever the power, and sends the charger idle.
            charger.PowerStatus = PowerStatus.Inactive;
            yield return Hold(0.2f);
            TakePowerCellInteraction take = new();
            InteractionEvent bare = new(hand, charger);
            Assert.IsTrue(take.CanInteract(bare), "a cell can always come out");
            take.Start(bare, null);
            Assert.IsNull(charger.Cell);
            Assert.IsTrue(charger.isIdle);
            Assert.IsTrue(hand.ItemInHand != null && hand.ItemInHand.GetComponent<PowerCellItem>() == cell);
        }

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
