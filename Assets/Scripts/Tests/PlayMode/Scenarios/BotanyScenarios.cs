using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SS3D.Core;
using SS3D.Data.Generated;
using SS3D.Interactions;
using SS3D.Systems.Botany;
using SS3D.Systems.Health;
using SS3D.Systems.Interactions;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Substances;
using SS3D.Systems.Tile;
using SS3D.UI.MachineInterface;
using UnityEngine;
using UnityEngine.TestTools;

namespace SS3D.Tests
{
    // Guards: a tray is watered, fed and planted by hand, grows its crop and is picked; one piece goes through the seed extractor, whose panel hands out a packet with the plant's own genes, the rest through the biogenerator into fertiliser; a graft is cut, planted in an empty tray and joined to a growing plant · Not cheaper because: every verb runs through the server interaction pipeline with the held item as its source, on the real prefabs and the room's APC, and the harvest is spawned items
    [Category(TestCategories.Scenarios)]
    [Category(TestCategories.Botany)]
    public class BotanyScenarios : ScenarioFixture
    {
        private static readonly Vector3 TrayCell = new(0f, 0f, -3f);
        private static readonly Vector3 ExtractorCell = new(1f, 0f, -3f);
        private static readonly Vector3 GeneratorCell = new(2f, 0f, -3f);

        private Hand Hand => Body.GetComponent<Hands>().SelectedHand;

        private InteractionController Controller => Body.GetComponent<InteractionController>();

        [UnityTest]
        public IEnumerator FromASeed_ToAHarvest_ToMoreSeedsAndFertiliser()
        {
            ChangesRoom = true;
            PlantTray tray = Place<PlantTray>("HydroponicsTray", TrayCell);
            SeedExtractor extractor = Place<SeedExtractor>("SeedExtractor", ExtractorCell);
            Biogenerator generator = Place<Biogenerator>("Biogenerator", GeneratorCell);
            yield return WaitFor(() => tray.Lit && extractor.IsPowered && generator.IsPowered, "the room's APC powers all three");
            yield return StandAt(tray);
            Assert.AreEqual(TrayLights.None, tray.View.Lights, "a new tray is watered and fed");
            tray.Vessel.RemoveVolume(MatterAccount.Supply, tray.Vessel.CurrentVolumeMl);
            yield return WaitFor(() => tray.View.Lights == (TrayLights.Thirsty | TrayLights.Hungry), "an empty one shows it");

            SubstanceContainer bucket = Take(Items.Bucket).GetComponentInChildren<SubstanceContainer>();
            bucket.Add(MatterAccount.Supply, CoreReagents.Water, bucket.RemainingVolumeMl);
            yield return Run(tray, "PourVerb");
            yield return WaitFor(() => tray.View.Water > 10, "a bucket waters it");
            Take(Items.BottleEZNutriment);
            yield return Run(tray, "PourVerb");
            yield return WaitFor(() => tray.View.Nutriment > 2 && tray.View.Lights == TrayLights.None, "a bottle feeds it");

            SeedPacket seeds = Take(Items.SeedsWheat).GetComponent<SeedPacket>();
            yield return WaitFor(() => !seeds.Genome.IsNone, "a new packet has its crop's genes");
            ushort wheat = seeds.Genome.Species;
            yield return Run(tray, "PlantVerb");
            yield return WaitFor(() => tray.View.Species == wheat && Hand.IsEmpty(), "the seeds go in the tray");
            // Wheat drifts as it grows: a steady one bears enough for all that follows.
            tray.State.Plant.Instability = 0f;
            TrayGreenery greenery = tray.GetComponent<TrayGreenery>();
            Assert.Less(greenery.PlantScale, 1f, "it sprouts");
            yield return WaitFor(() => greenery.PlantScale >= 1f && !greenery.enabled, "and then stands still");

            tray.State.Weeds = 5f;
            tray.ServerStep();
            yield return WaitFor(() => greenery.TuftsShown >= 5, "weeds come up");
            Take(Items.Cultivator);
            yield return Run(tray, "WeedVerb");
            yield return WaitFor(() => tray.View.Weeds == 0 && greenery.TuftsShown == 0, "and a cultivator clears them");

            int steps = 0;
            while (!tray.View.Ready && steps++ < 60)
            {
                Assert.IsTrue(tray.View.Alive, "a tended plant lives, step " + steps);
                tray.Vessel.Add(MatterAccount.Supply, CoreReagents.Water, TrayState.MaxWater - tray.View.Water);
                tray.ServerStep();
            }

            Assert.IsTrue(tray.View.Ready, "it is ripe");
            SeedGenome grown = tray.State.Plant;
            PlantBag bag = Take(Items.PlantBag).GetComponent<PlantBag>();
            yield return Run(tray, "HarvestVerb");
            List<Produce> picked = null;
            yield return WaitFor(() => (picked = bag.Held<Produce>()).Count > 2, "a harvest, into the bag in the hand");
            Assert.IsFalse(tray.View.HasPlant, "wheat bears once");
            Assert.That(picked.Select(piece => piece.Genome.Species), Is.All.EqualTo(wheat));

            Produce glowing = picked[2];
            SeedGenome bright = glowing.Genome;
            bright.Potency = 100;
            bright.Traits |= PlantTrait.GreenGlow;
            glowing.ServerSet(bright);
            yield return Hold(0.2f);
            Assert.IsFalse(glowing.GetComponentInChildren<Light>().enabled, "it doesn't shine out of the bag");
            PutDown(bag);
            Hand.Pickup(glowing.GetComponent<Item>());
            yield return WaitFor(() => glowing.GetComponentInChildren<Light>().enabled, "in the hand it shines");
            PutDown(glowing);
            yield return Hold(0.2f);
            Assert.AreEqual(GenomeRules.ProduceScale(100), glowing.transform.lossyScale.x, 0.01f, "it is as big as before it was picked up");
            Assert.IsTrue(bag.Contents.AddItem(glowing.GetComponent<Item>()));

            yield return StandAt(extractor);
            Hand.Pickup(picked[0].GetComponent<Item>());
            yield return Run(extractor, "ExtractSeedsVerb");
            yield return WaitFor(() => extractor.Store.Count > 0 && Hand.IsEmpty(), "it keeps the seeds");
            yield return Run(extractor, "OpenMachineInterfaceInteraction");
            yield return Hold(0.3f);
            int kept = extractor.Store.Count;
            extractor.GetComponent<SeedExtractorInterfaceController>()
                .CmdSetActionControl(MachineInterfaceControlIds.SeedExtractor.Take, extractor.Store.Piles[0].Id);
            SeedPacket packet = null;
            yield return WaitFor(() => Hand.ItemInHand != null && Hand.ItemInHand.TryGetComponent(out packet), "a press puts a packet in the hand");
            Assert.AreEqual(kept - 1, extractor.Store.Count);
            Assert.AreEqual(wheat, packet.Genome.Species);
            Assert.That(packet.Genome.Potency, Is.EqualTo(grown.Potency).Within(10), "bred from the plant, not the shop's");
            yield return Run(extractor, "StoreSeedsVerb");
            yield return WaitFor(() => extractor.Store.Count == kept && Hand.IsEmpty(), "and it goes back in");

            yield return StandAt(generator);
            Hand.Pickup(picked[1].GetComponent<Item>());
            yield return Run(generator, "LoadProduceVerb");
            yield return WaitFor(() => generator.Biomass > 0f, "it grinds the wheat");
            Hold(bag.GetComponent<Item>());
            yield return Run(generator, "LoadProduceVerb");
            yield return WaitFor(() => bag.Contents.Empty, "the rest goes in straight from the bag");
            SubstanceContainer beaker = Take(Items.Beaker).GetComponentInChildren<SubstanceContainer>();
            yield return Run(generator, "PutVesselInInteraction");
            yield return WaitFor(() => generator.Vessel == beaker, "the beaker goes in");
            yield return Run(generator, "OpenMachineInterfaceInteraction");
            yield return Hold(0.3f);
            generator.GetComponent<BiogeneratorInterfaceController>().CmdSetActionControl(MachineInterfaceControlIds.Biogenerator.Pour, 0);
            yield return WaitFor(() => beaker.GetVolume(generator.ReagentOf(0)) > 0f, "and fertiliser comes out");
        }

        [UnityTest]
        public IEnumerator AGraft_GrowsInAnEmptyTray_AndJoinsAGrowingPlant()
        {
            ChangesRoom = true;
            PlantTray mother = Place<PlantTray>("HydroponicsTray", TrayCell);
            PlantTray other = Place<PlantTray>("HydroponicsTray", GeneratorCell);
            yield return WaitFor(() => mother.Lit && other.Lit, "the room's APC powers both");
            SeedGenome cannabis = default;
            SeedPacket seeds = Take(Items.SeedsCannabis).GetComponent<SeedPacket>();
            yield return WaitFor(() => !(cannabis = seeds.Genome).IsNone, "a new packet has its crop's genes");
            cannabis.Instability = 0;
            Assert.IsTrue(mother.ServerPlant(cannabis));
            for (int step = 0; step < 60 && !mother.View.Ready; step++)
            {
                mother.Vessel.Add(MatterAccount.Supply, CoreReagents.Water, TrayState.MaxWater - mother.View.Water);
                mother.ServerStep();
            }

            Assert.IsTrue(mother.View.Ready, "it is ripe");
            yield return StandAt(mother);
            Take(Items.Secateurs);
            yield return Run(mother, "CutGraftVerb");
            PlantGraft graft = null;
            yield return WaitFor(() => (graft = Object.FindFirstObjectByType<PlantGraft>()) != null, "secateurs cut a graft");
            EmptyHands(Body);
            Hold(graft.GetComponent<Item>());

            yield return StandAt(other);
            yield return Run(other, "PlantVerb");
            yield return WaitFor(() => other.View.Species == cannabis.Species && Hand.IsEmpty(), "the graft grows in an empty tray");

            other.ServerUproot();
            SeedPacket wheat = Take(Items.SeedsWheat).GetComponent<SeedPacket>();
            yield return WaitFor(() => other.ServerPlant(wheat.Genome), "wheat goes in instead");
            Assert.IsFalse(other.State.Plant.Has(PlantTrait.PerennialGrowth), "wheat bears once");
            Take(Items.PlantGraft).GetComponent<PlantGraft>().ServerSet(cannabis);
            yield return Run(other, "JoinGraftVerb");
            yield return WaitFor(() => other.State.Plant.Has(PlantTrait.PerennialGrowth) && Hand.IsEmpty(), "and passes its gene to a growing plant");
        }

        private static T Place<T>(string tile, Vector3 cell)
            where T : Component
        {
            TileSubSystem tiles = SubSystems.Get<TileSubSystem>();
            PlaceResult placed = tiles.Construction.TryPlaceTile((TileObjectSo)tiles.GetAsset(tile), cell, Direction.North, replaceExisting: false);
            Assert.IsTrue(placed.Success, tile + " can be placed");
            Physics.SyncTransforms();
            return placed.Instance.GetComponent<T>();
        }

        private IEnumerator StandAt(Component machine)
        {
            Vector3 at = machine.transform.position;
            Teleport(Body, new Vector3(at.x, Body.transform.position.y, at.z + 1f));
            Body.transform.rotation = Quaternion.LookRotation(Vector3.back);
            yield return Hold(0.5f);
        }

        private Item Take(string id)
        {
            EmptyHands(Body);
            return Hold(SubSystems.Get<ItemSubSystem>().SpawnItem(id, Body.transform.position, Quaternion.identity));
        }

        private Item Hold(Item item)
        {
            Assert.IsTrue(Hand.Container.AddItem(item), item.name + " goes in the hand");
            return item;
        }

        private static void PutDown(Component held) =>
            ItemLifecycle.ServerReleaseInPlace(held.GetComponent<Item>(), ignoreConditions: true);

        private IEnumerator Run(Component target, string interaction)
        {
            string refusal = null;
            for (float waited = 0f; waited < 3f; waited += Time.deltaTime)
            {
                Vector3 point = target.transform.position + (Vector3.up * 0.6f);
                refusal = Controller.RunInteractionForTesting(target.gameObject, point, interaction, IntentType.Help);
                if (refusal == null)
                    yield break;

                yield return null;
            }

            Assert.Fail(refusal);
        }
    }
}
