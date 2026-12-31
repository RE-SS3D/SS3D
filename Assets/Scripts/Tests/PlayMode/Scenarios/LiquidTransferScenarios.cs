using System.Collections;
using NUnit.Framework;
using SS3D.Core;
using SS3D.Data.Generated;
using SS3D.Interactions;
using SS3D.Systems.Cleaning;
using SS3D.Systems.Health;
using SS3D.Systems.Interactions;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Liquids;
using SS3D.Systems.Substances;
using SS3D.Systems.Tile;
using UnityEngine;
using UnityEngine.TestTools;

namespace SS3D.Tests
{
    // Guards: a mug fills at a sink by its amount, pours that into a bucket, steps its amount on the key and by its Amount list, fills from a water tank, steps on the use key and drinks into the stomach from its menu; a sealed can opens on the use key, then drinks (liquid-transfer-foundation PR1); a falling drinking glass breaks into a puddle, one set down doesn't, a thrown bottle keeps its drink until it lands, then breaks into its broken self that no longer pours or fills, and a falling beaker survives, one thrown at a wall leaves its water at the foot of it, and an empty syringe draws up from a beaker and injects its holder at once (PR2) · Not cheaper because: every verb runs through the server interaction pipeline with the held vessel as its source, the vessels' flags and steps come from their real prefabs, and breaking is a physics impact
    [Category(TestCategories.Scenarios)]
    public class LiquidTransferScenarios : ScenarioFixture
    {
        private static readonly Vector3 SinkCell = new(-2f, 0f, 0f);
        private static readonly Vector3 TankCell = new(2f, 0f, 0f);

        private Hand Hand => Body.GetComponent<Hands>().SelectedHand;

        private InteractionController Controller => Body.GetComponent<InteractionController>();

        private BodyReagents Reagents => Body.GetComponent<BodyReagents>();

        [UnityTest]
        public IEnumerator AMug_FillsPoursStepsAndIsDrunk()
        {
            ChangesRoom = true;
            SubstanceContainer mug = HoldVessel(Items.Mug);
            yield return Hold(0.3f);
            Assert.AreEqual(300, mug.TransferAmountMl, "a mug pours its fill by default");

            GameObject sink = Place("Sink", SinkCell, Direction.East);
            Teleport(Body, new Vector3(-1f, Body.transform.position.y, 0f));
            yield return Hold(0.5f);
            yield return Run(sink, sink.transform.position + (Vector3.up * 0.9f), "FillAtSinkInteraction");
            yield return WaitFor(() => mug.CurrentVolumeMl > 299f, "the sink fills it to its amount");

            Item bucketItem = SubSystems.Get<ItemSubSystem>().SpawnItem(Items.Bucket, new Vector3(-1f, 0.1f, -1f), Quaternion.identity);
            SubstanceContainer bucket = bucketItem.GetComponent<SubstanceContainer>();
            yield return Hold(0.5f);
            float inBucket = bucket.CurrentVolumeMl;
            yield return Run(bucketItem.gameObject, bucketItem.transform.position, "PourIntoInteraction");
            yield return WaitFor(() => mug.IsEmpty && bucket.CurrentVolumeMl > inBucket + 299f, "it pours its 300 mL into the bucket");

            Assert.IsTrue(Controller.TryStepHeldAmount(-1), "the pour amount down key steps the held mug");
            yield return WaitFor(() => mug.TransferAmountMl == 100, "one step down: 100 mL");
            yield return Run(mug.gameObject, mug.transform.position, "PourAmount0");
            yield return WaitFor(() => mug.TransferAmountMl == 25, "picked from the Amount list: 25 mL");
            yield return Run(mug.gameObject, mug.transform.position, "PourAmount2");
            yield return WaitFor(() => mug.TransferAmountMl == 100, "and back to 100 mL");

            // A click lands on the tank's Body, where its vessel is.
            SubstanceContainer tankVessel = Place("WaterTank", TankCell, Direction.North).GetComponentInChildren<SubstanceContainer>();
            GameObject tank = tankVessel.gameObject;
            Teleport(Body, new Vector3(1f, Body.transform.position.y, 0f));
            yield return Hold(0.5f);
            Assert.IsNotNull(Controller.RunInteractionForTesting(tank, tank.transform.position + (Vector3.up * 0.5f), "PourIntoInteraction",
                IntentType.Help), "A tank takes nothing in");
            float inTank = tankVessel.CurrentVolumeMl;
            yield return Run(tank, tank.transform.position + (Vector3.up * 0.5f), "FillAtTankInteraction");
            yield return WaitFor(() => mug.CurrentVolumeMl > 1f, "it fills from the tank");
            yield return Hold(0.5f);
            Assert.AreEqual(100f, mug.GetVolume(CoreReagents.Water), 0.5f,
                $"it fills 100 mL from the tank: mug {mug.CurrentVolumeMl} mL at {mug.TemperatureKelvin} K, tank {inTank} → {tankVessel.CurrentVolumeMl} mL");

            Controller.UseHeldItem();
            yield return WaitFor(() => mug.TransferAmountMl == 300, "the use key steps a mug's amount, as a beaker's: 100 → 300 mL");
            Assert.AreEqual(100f, mug.CurrentVolumeMl, 0.5f, "and drinks nothing");

            Vector3 tankTop = tank.transform.position + (Vector3.up * 0.5f);
            yield return Run(tank, tankTop, "FillAtTankInteraction");
            yield return WaitFor(() => mug.RemainingVolumeMl < 1f, "a click fills it to the brim");
            Assert.AreEqual("FillAtTankInteraction", Controller.ClickForTesting(tank, tankTop), "a click with a full mug says so, and never puts it on the tank");
            mug.RemoveVolume(MatterAccount.Supply, mug.CurrentVolumeMl - 100f);

            float stomach = StomachMl();
            yield return Run(mug.gameObject, mug.transform.position, "DrinkInteraction");
            yield return WaitFor(() => StomachMl() > stomach + 24f, "Drink from its menu takes a gulp");
            Assert.AreEqual(75f, mug.CurrentVolumeMl, 0.5f, "a gulp is 25 mL");
        }

        [UnityTest]
        public IEnumerator AMop_TakesThreeDips_AndSaysWhenItIsSoaked()
        {
            ChangesRoom = true;
            Teleport(Body, new Vector3(1f, Body.transform.position.y, 0f));
            yield return Hold(0.5f);
            SubstanceContainer mop = HoldVessel(Items.Mop);
            float dip = Mop.TilesPerDip * mop.GetComponent<Mop>().TileMl;
            Item bucketItem = SubSystems.Get<ItemSubSystem>().SpawnItem(Items.Bucket, Body.transform.position + new Vector3(0.9f, 0.1f, 0f),
                Quaternion.identity);
            SubstanceContainer bucket = bucketItem.GetComponent<SubstanceContainer>();
            bucket.Add(MatterAccount.Supply, CoreReagents.Water, 2000f);
            yield return Hold(0.5f);

            for (int i = 1; i <= 3; i++)
            {
                float before = mop.CurrentVolumeMl;
                yield return Run(bucketItem.gameObject, bucketItem.transform.position, "WetMopInteraction");
                yield return WaitFor(() => mop.CurrentVolumeMl > before + 1f, $"dip {i} wets it");
                yield return Hold(0.3f);
                Assert.AreEqual(dip * i, mop.CurrentVolumeMl, 1f, $"dip {i} is good for five more tiles");
            }

            Assert.AreEqual("WetMopInteraction", Controller.ClickForTesting(bucketItem.gameObject, bucketItem.transform.position),
                "a click with a soaked mop says so, and never puts it on the bucket");
            yield return Hold(0.3f);
            Assert.AreEqual(2000f - (dip * 3f), bucket.CurrentVolumeMl, 1f, "and takes no more");
        }

        [UnityTest]
        public IEnumerator ASprayBottle_FillsFiftyAtATime_FromATank()
        {
            ChangesRoom = true;
            SubstanceContainer bottle = HoldVessel(Items.SpaceCleaner);
            bottle.Empty(MatterAccount.Supply);
            GameObject tank = Place("WaterTank", TankCell, Direction.North).GetComponentInChildren<SubstanceContainer>().gameObject;
            Teleport(Body, new Vector3(1f, Body.transform.position.y, 0f));
            yield return Hold(0.5f);

            yield return Run(tank, tank.transform.position + (Vector3.up * 0.5f), "FillAtTankInteraction");
            yield return WaitFor(() => bottle.CurrentVolumeMl > 1f, "it fills from the tank");
            Assert.AreEqual(50f, bottle.CurrentVolumeMl, 0.5f, "not the 2 mL it sprays");
        }

        [UnityTest]
        public IEnumerator ASealedCan_OpensOnUse_ThenDrinks()
        {
            SubstanceContainer can = HoldVessel(Items.SodaCanCola);
            yield return Hold(0.3f);
            Assert.IsFalse(can.IsOpen, "a can starts sealed");
            float full = can.CurrentVolumeMl;
            Assert.Greater(full, 0f, "with something in it");

            Controller.UseHeldItem();
            yield return WaitFor(() => can.IsOpen, "the use key opens it");
            Assert.AreEqual(full, can.CurrentVolumeMl, 0.01f, "opening spills nothing");

            float stomach = StomachMl();
            yield return Hold(0.3f);
            Controller.UseHeldItem();
            yield return WaitFor(() => StomachMl() > stomach + 24f, "then it drinks");
            Assert.AreEqual(full - 25f, can.CurrentVolumeMl, 0.5f);
        }

        [UnityTest]
        public IEnumerator ASyringe_DrawsFromABeaker_AndInjectsYourself()
        {
            ChangesRoom = true;
            SubstanceContainer syringe = HoldVessel(Items.Syringe);
            yield return Hold(0.3f);
            Assert.AreEqual(5, syringe.TransferAmountMl, "a syringe takes 5 mL at a time by default");

            Item beakerItem = SubSystems.Get<ItemSubSystem>().SpawnItem(Items.Beaker, Body.transform.position + new Vector3(0.6f, 0.1f, 0f),
                Quaternion.identity);
            SubstanceContainer beaker = beakerItem.GetComponent<SubstanceContainer>();
            beaker.Add(MatterAccount.Supply, CoreReagents.Water, 50f);
            yield return Hold(0.5f);
            yield return Run(beakerItem.gameObject, beakerItem.transform.position, "DrawUpInteraction");
            yield return WaitFor(() => syringe.CurrentVolumeMl > 4.9f, "a plain click on the beaker draws up its 5 mL");

            float blood = BloodMl();
            yield return Run(Body.gameObject, Body.transform.position + (Vector3.up * 1.2f), "InjectInteraction");
            yield return WaitFor(() => syringe.IsEmpty, "it injects its 5 mL into you at once");
            Assert.AreEqual(5f, BloodMl() - blood, 0.5f, "into the blood");
        }

        [UnityTest]
        public IEnumerator AGlass_BreaksFallingButNotSetDown_ABeakerSurvives()
        {
            ChangesRoom = true;
            ItemSubSystem items = SubSystems.Get<ItemSubSystem>();
            Item resting = items.SpawnItemAtRest(Items.DrinkingGlass, new Vector3(1f, 0f, -1f));
            Item beaker = items.SpawnItem(Items.Beaker, new Vector3(1f, 1.2f, 1f), Quaternion.identity);
            Item falling = items.SpawnItem(Items.DrinkingGlass, new Vector3(-1f, 1.2f, -1f), Quaternion.identity);
            falling.GetComponent<SubstanceContainer>().Add(MatterAccount.Admin, CoreReagents.Water, 40f);
            Vector3 under = falling.transform.position;

            yield return WaitFor(() => falling == null, "a glass falling from a hand's height breaks on the floor");
            yield return Hold(0.5f);
            Assert.Greater(LitresAround(under), 0.02f, "and its water on the floor");

            yield return Hold(1f);
            Assert.IsTrue(resting != null, "a glass set down stays whole");
            Assert.IsTrue(beaker != null, "a beaker is lab glass and takes the fall");
        }

        [UnityTest]
        public IEnumerator ABottle_ThrownBreaksWhereItLands_AndStaysBroken()
        {
            ChangesRoom = true;
            ItemSubSystem items = SubSystems.Get<ItemSubSystem>();
            Item resting = items.SpawnItemAtRest(Items.OriginalFrenchWine, new Vector3(1f, 0f, -1f));
            Item thrown = items.SpawnItem(Items.SpaceBeer, new Vector3(-1f, 1.4f, -1f), Quaternion.identity);
            SubstanceContainer beer = thrown.GetComponent<SubstanceContainer>();
            BreakableBottle bottle = thrown.GetComponent<BreakableBottle>();
            yield return null;
            Assert.AreEqual(330f, beer.CurrentVolumeMl, 0.5f, "it comes full");
            Collider whole = thrown.transform.Find("Whole").GetComponent<Collider>();
            Collider broken = thrown.transform.Find("Broken").GetComponent<Collider>();

            // As CombatInteractionNetwork launches a throw, spin and all.
            Assert.IsTrue(thrown.ServerLaunch(new Vector3(0f, 2.5f, 1.5f), new Vector3(6f, 0f, 0f), continuous: true));
            foreach (IThrowReleaseHandler handler in thrown.GetComponents<IThrowReleaseHandler>())
            {
                handler.ServerOnThrown(null);
            }

            bool spun = false;
            for (float waited = 0f; waited < 3f && !bottle.IsBroken; waited += Time.deltaTime)
            {
                spun |= Vector3.Angle(thrown.transform.up, Vector3.up) > 65f;
                Assert.IsTrue(bottle.IsBroken || !beer.IsEmpty, "it spills nothing in the air");
                yield return null;
            }

            Assert.IsTrue(bottle.IsBroken, "it breaks where it lands");
            Assert.IsTrue(spun, "after turning over on the way");
            Assert.IsTrue(beer.IsEmpty, "empty");
            Assert.IsFalse(whole.gameObject.activeInHierarchy, "the whole bottle is gone");
            Assert.IsTrue(broken.gameObject.activeInHierarchy && broken.enabled, "the broken one lies there");
            StringAssert.Contains("broken", thrown.Name);
            Vector3 at = thrown.transform.position;
            yield return Hold(0.5f);
            Assert.Greater(LitresAround(at), 0.2f, "its beer is on the floor");

            Assert.IsTrue(thrown != null, "and it stays");
            Assert.Greater(thrown.transform.position.y, -0.1f, "on the floor, not through it");
            Assert.AreEqual(0f, beer.Add(MatterAccount.Admin, CoreReagents.Water, 50f), "it holds nothing any more");
            EmptyHands(Body);
            Assert.IsTrue(Hand.Container.AddItem(thrown), "it is picked up as any item");
            yield return Hold(0.3f);
            Assert.IsTrue(beer.Locked, "breaking locks it for good");

            SubstanceContainer wine = resting.GetComponent<SubstanceContainer>();
            Assert.IsFalse(resting.GetComponent<BreakableBottle>().IsBroken, "one set down stays whole");
            Assert.AreEqual(750f, wine.CurrentVolumeMl, 0.5f, "and full");

            // The broken one is empty as well, which alone stops a drink: so the lock is tried on the full one.
            EmptyHands(Body);
            Assert.IsTrue(Hand.Container.AddItem(resting));
            yield return Hold(0.3f);
            string refusal = Controller.RunInteractionForTesting(resting.gameObject, resting.transform.position, "DrinkInteraction", IntentType.Help);
            Assert.IsNull(refusal, "the whole one is drunk from: " + refusal);
            yield return WaitFor(() => wine.CurrentVolumeMl < 749f, "and a gulp of it goes down");
            Assert.IsFalse(wine.IsEmpty, "with drink left in it");
            PrivateFields.Set(wine, "_locked", true);
            refusal = Controller.RunInteractionForTesting(resting.gameObject, resting.transform.position, "DrinkInteraction", IntentType.Help);
            StringAssert.StartsWith("No viable", refusal ?? "it was drunk from", "once locked, a drink isn't offered at all");
        }

        [UnityTest]
        public IEnumerator AHotDrink_StandsFull_AndSpillsWhenThrown([Values(Items.HotCocoa, Items.RobustCoffee)] string id)
        {
            ChangesRoom = true;
            ItemSubSystem items = SubSystems.Get<ItemSubSystem>();
            SubstanceContainer standing = items.SpawnItemAtRest(id, new Vector3(1f, 0f, -1f)).GetComponent<SubstanceContainer>();
            Item thrown = items.SpawnItem(id, new Vector3(-1f, 1.4f, -1f), Quaternion.identity);
            SubstanceContainer cup = thrown.GetComponent<SubstanceContainer>();
            yield return null;
            Assert.IsFalse(cup.IsEmpty, "it comes full");

            Assert.IsTrue(thrown.ServerLaunch(new Vector3(0f, 2.5f, 1.5f), new Vector3(6f, 0f, 0f), continuous: true));
            foreach (IThrowReleaseHandler handler in thrown.GetComponents<IThrowReleaseHandler>())
            {
                handler.ServerOnThrown(null);
            }

            yield return WaitFor(() => cup.IsEmpty, "it spills in the air or where it lands");
            Vector3 at = thrown.transform.position;
            yield return Hold(1f);
            Assert.Greater(LitresAround(at) + LitresAround(thrown.transform.position), 0.1f, "its drink is on the floor");
            Assert.IsTrue(thrown != null, "the cup is whole");
            Assert.AreEqual(standing.CapacityMl, standing.CurrentVolumeMl, 0.5f, "one set down keeps its drink");
        }

        // Liquid that meets a wall is over the wall's own tile, which has no floor: it was lost to space. The
        // stations' walls collide at their thin face, well inside the tile; testroom's own fill theirs. Spinning, as a throw
        // does, the beaker tips in the air and flings its water at the wall; upright, it spills where it hits.
        [UnityTest]
        public IEnumerator ABeakerThrownAtAWall_LeavesItsWaterAtTheFoot([Values(0f, -9f)] float spin)
        {
            ChangesRoom = true;
            Teleport(Body, new Vector3(2f, Body.transform.position.y, 1f));
            TileSubSystem tiles = SubSystems.Get<TileSubSystem>();
            for (int x = -1; x <= 1; x++)
            {
                Assert.IsTrue(tiles.CurrentMap.PlaceTileObject((TileObjectSo)tiles.GetAsset("DualGridSteelWall"), new Vector3(x, 0f, -2f),
                    Direction.North, true, true, false, out _), "a wall goes up across the room");
            }

            yield return Hold(0.5f);
            Item thrown = SubSystems.Get<ItemSubSystem>().SpawnItem(Items.BeakerLarge, new Vector3(0f, 1.3f, -0.2f), Quaternion.identity);
            SubstanceContainer beaker = thrown.GetComponent<SubstanceContainer>();
            beaker.Add(MatterAccount.Admin, CoreReagents.Water, 200f);
            yield return null;
            Assert.IsTrue(thrown.ServerLaunch(new Vector3(0f, 1.5f, -7f), new Vector3(spin, 0f, 0f), continuous: true));
            foreach (IThrowReleaseHandler handler in thrown.GetComponents<IThrowReleaseHandler>())
            {
                handler.ServerOnThrown(null);
            }

            yield return WaitFor(() => beaker.IsEmpty, "it spills in the air or where it hits");
            yield return Hold(0.5f);
            Assert.Greater(LitresAround(new Vector3(0f, 0f, -1f)), 0.15f, "and its water lies on this side of the wall");
        }

        // The spill flies a little from the mouth, so it may come down on a neighbouring tile.
        private static float LitresAround(Vector3 point)
        {
            FloorLiquidSubSystem liquids = SubSystems.Get<FloorLiquidSubSystem>();
            float litres = 0f;
            for (int x = -1; x <= 1; x++)
            {
                for (int z = -1; z <= 1; z++)
                {
                    litres += liquids.ServerLitresAt(new Vector3(point.x + x, 0f, point.z + z));
                }
            }

            return litres;
        }

        private SubstanceContainer HoldVessel(string itemId)
        {
            EmptyHands(Body);
            Item item = SubSystems.Get<ItemSubSystem>().SpawnItem(itemId, Body.transform.position, Quaternion.identity);
            Assert.IsTrue(Hand.Container.AddItem(item), $"{itemId} goes in the hand");
            SubstanceContainer container = item.GetComponentInChildren<SubstanceContainer>();
            Assert.IsNotNull(container, $"{itemId} is a vessel");
            return container;
        }

        private float StomachMl() => MixtureOperations.TotalVolumeMl(Reagents.Stomach);

        private float BloodMl() => MixtureOperations.TotalVolumeMl(Reagents.Blood);

        private static GameObject Place(string tile, Vector3 position, Direction direction)
        {
            TileSubSystem tiles = SubSystems.Get<TileSubSystem>();
            PlaceResult placed = tiles.Construction.TryPlaceTile((TileObjectSo)tiles.GetAsset(tile), position, direction, replaceExisting: false);
            Assert.IsTrue(placed.Success, $"{tile} can be placed");
            return placed.Instance;
        }

        private IEnumerator Run(GameObject target, Vector3 point, string interaction)
        {
            string refusal = null;
            for (float waited = 0f; waited < 3f; waited += Time.deltaTime)
            {
                refusal = Controller.RunInteractionForTesting(target, point, interaction, IntentType.Help);
                if (refusal == null)
                    yield break;

                yield return null;
            }

            Assert.Fail(refusal);
        }
    }
}
