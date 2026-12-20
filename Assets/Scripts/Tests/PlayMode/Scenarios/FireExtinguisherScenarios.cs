using System.Collections;
using NUnit.Framework;
using SS3D.Core;
using SS3D.Interactions;
using SS3D.Data.Generated;
using SS3D.Rendering.URP;
using SS3D.Systems.Atmospherics;
using SS3D.Systems.Combat;
using SS3D.Systems.Firefighting;
using SS3D.Systems.Interactions;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Selection;
using SS3D.Systems.Substances;
using SS3D.Systems.Tile;
using UnityEngine;
using UnityEngine.TestTools;

namespace SS3D.Tests
{
    // Guards: a cabinet spawns with its extinguisher, gives it to an empty hand and takes it back through an open door; the safety stops the spray, won't come off with the other hand full, and off takes that hand for the horn until the bottle leaves the hands; a spray cools the tiles ahead and not those behind, costs water, and a water tank refills it (atmospherics.md §5); dropped across the room it can still be clicked · Not cheaper because: the cabinet fills itself after spawning on a live server, and take, safety, spray and refill run through the server interaction pipeline with the held item as their source
    [Category(TestCategories.Scenarios)]
    [Category(TestCategories.Reach)]
    public class FireExtinguisherScenarios : ScenarioFixture
    {
        private static readonly Vector3 CabinetWall = new(1f, 0f, 2f);
        private static readonly Vector3 TankCell = new(2f, 0f, 0f);

        private static AtmosSimulation Air => SubSystems.Get<AtmosSubSystem>().Simulation;

        private Hand Hand => Body.GetComponent<Hands>().SelectedHand;

        private ExtinguisherCabinet _cabinet;

        [UnityTest]
        public IEnumerator Cabinet_GivesItsExtinguisher_AndTakesItBack()
        {
            yield return TakeExtinguisher();
            Assert.IsNull(_cabinet.Stored);

            // Bottle in hand, a click on the door shuts it rather than putting the bottle back.
            Vector3 leaf = Leaf.bounds.center;
            Assert.IsNotNull(Body.GetComponent<InteractionController>().RunInteractionForTesting(_cabinet.gameObject, leaf,
                "CabinetStoreInteraction", IntentType.Help), "A click on the door doesn't store");
            yield return Run(_cabinet.gameObject, leaf, "CabinetDoorInteraction");
            yield return WaitFor(() => !_cabinet.IsOpen && DoorAngle < 1f, "the door swings shut");
            Assert.IsNotNull(Body.GetComponent<InteractionController>().RunInteractionForTesting(_cabinet.gameObject,
                _cabinet.transform.position + Vector3.up, "CabinetStoreInteraction", IntentType.Help), "A shut door takes nothing");

            yield return ClickDoor(open: true);
            yield return Run(_cabinet.gameObject, _cabinet.transform.position + Vector3.up, "CabinetStoreInteraction");
            yield return WaitFor(() => _cabinet.Stored != null && Hand.IsEmpty(), "it goes back in");

            // Full, and with an empty hand, it still shuts and opens.
            yield return ClickDoor(open: false);
            yield return ClickDoor(open: true);
            yield return Run(_cabinet.Stored.gameObject, _cabinet.Stored.transform.position, "PickupInteraction");
            yield return WaitFor(() => _cabinet.Stored == null && !Hand.IsEmpty(), "a click on the bottle takes it");
        }

        [UnityTest]
        public IEnumerator Spray_CoolsWhatIsAhead_AndATankRefillsIt()
        {
            yield return TakeExtinguisher();
            FireExtinguisher extinguisher = Hand.ItemInHand.GetComponent<FireExtinguisher>();
            Teleport(Body, new Vector3(-2f, Body.transform.position.y, -2f));
            yield return Hold(0.5f);

            var ahead = new TileCoord(Air.MapId, 0, -2);
            Vector3 aim = new(1f, 0f, -2f);
            Assert.IsNotNull(Spray(aim), "The safety is on");

            Hands hands = Body.GetComponent<Hands>();
            Hand other = TwoHandedWeaponRules.FindOtherHand(hands, Hand);
            Item loose = SubSystems.Get<ItemSubSystem>().SpawnItem(Items.Crowbar, Body.transform.position, Quaternion.identity);
            Assert.IsTrue(other.Container.AddItem(loose), "A crowbar goes in the other hand");
            yield return Hold(0.3f);
            Body.GetComponent<InteractionController>().UseHeldItem();
            yield return Hold(0.5f);
            Assert.IsFalse(extinguisher.SafetyOff, "The other hand is full");

            other.Container.Dump();
            yield return Hold(0.3f);
            Body.GetComponent<InteractionController>().UseHeldItem();
            yield return WaitFor(() => extinguisher.SafetyOff, "Use takes the safety off", 2f);
            Assert.IsFalse(hands.CanSelectHand(other), "The other hand holds the horn");
            Assert.IsFalse(TwoHandedWeaponRules.CanPlaceInHand(loose, other, hands), "and takes nothing else");
            yield return Hold(0.5f);
            ExtinguisherHose hose = extinguisher.GetComponent<ExtinguisherHose>();
            yield return WaitFor(() => hose.Grip >= 1f, "the other hand takes the horn", 2f);
            Assert.Greater(Body.transform.InverseTransformPoint(hose.Nozzle.position).z, 0.2f, "out in front");
            Assert.Greater(Vector3.Dot(hose.Nozzle.forward, Body.transform.forward), 0.95f, "pointing ahead");

            Air.SetTemperature(ahead, 2000f);
            int water = extinguisher.Water;
            string refusal = Spray(aim);
            Assert.IsNull(refusal, refusal);
            yield return WaitFor(() => extinguisher.Water < water, "spraying costs water", 2f);
            Assert.IsTrue(Air.TryGetCellTemperature(ahead, out float cooled));
            Assert.Less(cooled, 700f, "The tile ahead is cooled");

            Spray(aim);
            yield return Hold(0.3f);
            Assert.AreEqual(water - ExtinguisherSpray.WaterPerSpray, extinguisher.Water, "Not again so soon");

            var behind = new TileCoord(Air.MapId, 1, -2);
            yield return Hold(ExtinguisherSpray.CooldownSeconds);
            Teleport(Body, new Vector3(-1f, Body.transform.position.y, -2f));
            yield return Hold(0.3f);
            Air.SetTemperature(behind, 2000f);
            Spray(new Vector3(-2f, 0f, -2f));
            yield return Hold(0.2f);
            Assert.IsTrue(Air.TryGetCellTemperature(behind, out float hot));
            Assert.Greater(hot, 800f, "What is behind stays hot");

            GameObject tank = Place("WaterTank", TankCell, Direction.North);
            yield return Hold(0.5f);
            Assert.Greater(tank.GetComponentInChildren<SubstanceContainer>().GetVolume(CoreReagents.Water), 1000f, "A water tank holds water");
            Teleport(Body, new Vector3(1f, Body.transform.position.y, 0f));
            yield return Hold(0.5f);
            yield return Run(tank, tank.transform.position + (Vector3.up * 0.5f), "ExtinguisherRefillInteraction");
            yield return WaitFor(() => extinguisher.Water == ExtinguisherSpray.MaxWater, "the tank fills it up");

            Body.GetComponent<InteractionController>().UseHeldItem();
            yield return WaitFor(() => hose.Grip <= 0f && (hose.Nozzle.localPosition - ExtinguisherHose.RestMouth).sqrMagnitude < 0.0001f,
                "the safety on, the horn hangs on the bottle again", 2f);
            Assert.IsTrue(hands.CanSelectHand(other), "and the hand is free");

            Body.GetComponent<InteractionController>().UseHeldItem();
            yield return WaitFor(() => extinguisher.SafetyOff, "the safety comes off again", 2f);
            Hand.Container.Dump();
            yield return WaitFor(() => !extinguisher.SafetyOff && hands.CanSelectHand(other), "out of the hands the safety goes on", 2f);
        }

        /// <summary>
        /// Taken from its cabinet and dropped across the room, it couldn't be clicked: it had joined the click pick's index inside
        /// the cabinet, as a tile object that never moves, so the pick only looked for it at the wall.
        /// </summary>
        [UnityTest]
        public IEnumerator Dropped_AwayFromTheCabinet_PicksUpAgain()
        {
            yield return PlaceCabinet();
            Item bottle = _cabinet.Stored;
            Assert.IsNotNull(bottle.GetComponentInParent<PlacedTileObject>(), "It starts inside the cabinet's tile object");

            yield return TakeFromCabinet();
            Teleport(Body, new Vector3(-2f, Body.transform.position.y, -2f));
            yield return Hold(0.5f);
            Hand.CmdDropHeldItem();
            yield return WaitFor(() => Hand.IsEmpty(), "it leaves the hand");
            yield return Hold(1f);

            Assert.AreNotEqual(SelectionPickContext.GetPickCell(CabinetWall), SelectionPickContext.GetPickCell(bottle.transform.position),
                "It lies in another pick cell than the cabinet's");
            Assert.IsTrue(bottle.GetComponent<Selectable>().CanMove, "The click pick follows it out of the cabinet");
            yield return Run(bottle.gameObject, bottle.transform.position, "PickupInteraction");
            yield return WaitFor(() => Hand.ItemInHand == bottle, "a click on the dropped bottle takes it");
        }

        private static GameObject Place(string tile, Vector3 position, Direction direction)
        {
            TileSubSystem tiles = SubSystems.Get<TileSubSystem>();
            PlaceResult placed = tiles.Construction.TryPlaceTile((TileObjectSo)tiles.GetAsset(tile), position, direction, replaceExisting: false);
            Assert.IsTrue(placed.Success, $"{tile} can be placed");
            return placed.Instance;
        }

        private IEnumerator TakeExtinguisher()
        {
            yield return PlaceCabinet();
            yield return TakeFromCabinet();
        }

        private IEnumerator PlaceCabinet()
        {
            ChangesRoom = true;
            EmptyHands(Body);
            _cabinet = Place("FireExtinguisherCabinet", CabinetWall, Direction.South).GetComponent<ExtinguisherCabinet>();
            yield return WaitFor(() => _cabinet.Stored != null, "the cabinet comes with an extinguisher");
        }

        private IEnumerator TakeFromCabinet()
        {
            Teleport(Body, new Vector3(CabinetWall.x, Body.transform.position.y, CabinetWall.z - 1f));
            yield return Hold(0.5f);
            yield return ClickDoor(open: true);
            yield return Run(_cabinet.Stored.gameObject, _cabinet.Stored.transform.position, "PickupInteraction");
            yield return WaitFor(() => !Hand.IsEmpty(), "the extinguisher comes to hand");
            yield return Hold(0.5f);
        }

        private Collider Leaf => _cabinet.transform.Find("Model/FireExtinguisherCabinetDoor/Leaf").GetComponent<Collider>();

        private float DoorAngle => Quaternion.Angle(Leaf.transform.parent.localRotation, Quaternion.identity);

        private IEnumerator ClickDoor(bool open)
        {
            yield return Run(_cabinet.gameObject, _cabinet.transform.position + Vector3.up, "CabinetDoorInteraction");
            yield return WaitFor(() => _cabinet.IsOpen == open && DoorAngle > 90f == open, open ? "the door opens" : "the door shuts");
        }

        /// <summary>Through the held bottle itself, as a click on open space goes.</summary>
        private string Spray(Vector3 at) => Body.GetComponent<InteractionController>().RunInteractionForTesting(
            Hand.ItemInHand.gameObject, at, "ExtinguisherSprayInteraction", IntentType.Help);

        private IEnumerator Run(GameObject target, Vector3 point, string interaction)
        {
            string refusal = null;
            for (float waited = 0f; waited < 3f; waited += Time.deltaTime)
            {
                refusal = Body.GetComponent<InteractionController>().RunInteractionForTesting(target, point, interaction, IntentType.Help);
                if (refusal == null)
                    yield break;

                yield return null;
            }

            Assert.Fail(refusal);
        }
    }
}
