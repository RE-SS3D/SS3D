using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SS3D.Core;
using SS3D.Data.Generated;
using SS3D.Interactions;
using SS3D.Systems.Cleaning;
using SS3D.Systems.Entities;
using SS3D.Systems.Entities.Humanoid.Body;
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
    // Guards: a spray of space cleaner washes the soot and a gib's blood off the person and the loose garment it comes down on, and off who squeezes it only when they aim at their own floor; a sink washes the hands alone, then what they hold (cleaning.md §3) · Not cheaper because: who is washed comes from physics overlaps with a spawned body, the clothes it shows are its networked inventory's, and the sink's wash runs through the server interaction pipeline
    [Category(TestCategories.Scenarios)]
    public class WashingScenarios : ScenarioFixture
    {
        private Hand Hand => Body.GetComponent<Hands>().SelectedHand;

        [UnityTest]
        public IEnumerator ASprayOfCleaner_WashesWhoAndWhatItComesDownOn_ButNotWhoSqueezesIt()
        {
            ChangesRoom = true;
            SprayBottle bottle = HoldItem(Items.SpaceCleaner).GetComponent<SprayBottle>();
            float y = Body.transform.position.y;
            Teleport(Body, new Vector3(1f, y, 1f));
            Entity dummy = SubSystems.Get<EntitySubSystem>().ServerSpawnCombatDummy(new Vector3(1f, y, -1f), Quaternion.identity);
            Item lying = SubSystems.Get<ItemSubSystem>().SpawnItem(Items.JumpsuitJanitor, new Vector3(1f, y + 0.1f, 0f), Quaternion.identity);
            yield return Hold(1f);

            List<ClothSoot> own = Dirty(Body);
            List<ClothSoot> worn = Dirty(dummy);
            ClothSoot folded = Soot(lying.GetComponent<ClothSoot>());
            Assert.IsNotEmpty(worn, "The dummy wears something that takes soot");

            Assert.IsTrue(bottle.ServerSpray(Body, dummy.transform.position + (Vector3.up * 1.2f)), "It sprays");
            Assert.AreNotEqual(0UL, folded.Packed, "Nothing is clean before the drops come down");
            yield return WaitFor(() => folded.Packed == 0UL, "the garment on the floor on the way is washed", 3f);
            yield return WaitFor(() => worn.All(cloth => cloth.Packed == 0UL), "the dummy's clothes are washed", 3f);
            yield return WaitFor(() => !Bloodied(dummy), "and the blood is off them", 3f);
            Assert.IsTrue(Bloodied(Body), "Not off who squeezed it");
            Assert.IsTrue(own.All(cloth => cloth.Packed != 0UL), "Nor their clothes");

            yield return Hold(SprayBottleRules.Cooldown + 0.1f);
            Assert.IsTrue(bottle.ServerSpray(Body, Body.transform.position), "It sprays at their own feet");
            yield return WaitFor(() => !Bloodied(Body) && own.All(cloth => cloth.Packed == 0UL), "which washes them", 3f);
        }

        [UnityTest]
        public IEnumerator ASprayBottle_Aimed_SpraysOverASink_WhereAClickElseFillsIt()
        {
            ChangesRoom = true;
            SubstanceContainer bottle = HoldItem(Items.SpaceCleaner).GetComponent<SubstanceContainer>();
            GameObject sink = PlaceSink();
            Teleport(Body, new Vector3(-1f, Body.transform.position.y, 0f));
            yield return Hold(0.5f);

            float full = bottle.CurrentVolumeMl;
            InteractionController controller = Body.GetComponent<InteractionController>();
            Vector3 basin = sink.transform.position + (Vector3.up * 0.9f);
            Assert.IsNotNull(controller.RunInteractionForTesting(sink, basin, "SprayInteraction", IntentType.Help), "Not raised, a click on a sink isn't a spray");
            Body.GetComponent<HumanoidBodyStateMachine>().CmdSetCombatMode(HumanoidCombatMode.Ranged);
            yield return Run(sink, "SprayInteraction");
            yield return WaitFor(() => bottle.CurrentVolumeMl < full, "raised, it is", 3f);
            Body.GetComponent<HumanoidBodyStateMachine>().CmdSetCombatMode(HumanoidCombatMode.Peaceful);
        }

        [UnityTest]
        public IEnumerator ASprayOfLube_MakesEveryTileItCrossesSlick([Values(1, 5)] int tiles)
        {
            ChangesRoom = true;
            SubstanceContainer bottle = HoldItem(Items.SpaceCleaner).GetComponent<SubstanceContainer>();
            bottle.Empty(MatterAccount.Admin);
            bottle.Add(MatterAccount.Admin, SubstancesSubSystem.IndexOf("lube"), 50f);
            float y = Body.transform.position.y;
            Teleport(Body, new Vector3(1f, y, 2f));
            yield return Hold(0.5f);

            Assert.IsTrue(bottle.GetComponent<SprayBottle>().ServerSpray(Body, new Vector3(1f, y, 2f - tiles)), "It sprays");
            yield return WaitFor(() => bottle.CurrentVolumeMl < 48.1f, "it lands", 3f);
            FloorLiquidSubSystem liquids = SubSystems.Get<FloorLiquidSubSystem>();
            for (int i = 1; i <= tiles; i++)
            {
                bool slick = liquids.ServerTryFilm(new Vector3(1f, y, 2f - i), out FloorLiquidMix mix)
                    && WetFloor.SlipOf(FloorLiquidKinds.Current.Traits, mix, 0f) == FloorLiquidSlip.Lube;
                Assert.AreEqual(bottle.TransferAmountMl / tiles >= SprayBottleRules.LubeFilmMl, slick, $"Tile {i} of {tiles}");
            }
        }

        [UnityTest]
        public IEnumerator ASpray_AimedAtAWallAhead_GoesOnAlongItToThere()
        {
            ChangesRoom = true;
            SubstanceContainer bottle = HoldItem(Items.SpaceCleaner).GetComponent<SubstanceContainer>();
            bottle.Empty(MatterAccount.Admin);
            bottle.Add(MatterAccount.Admin, SubstancesSubSystem.IndexOf("lube"), 50f);
            bottle.ServerSetStep(1);
            Assert.AreEqual(5, bottle.TransferAmountMl, "Enough for five tiles");
            float y = Body.transform.position.y;
            Teleport(Body, new Vector3(-2f, y, 1f));
            yield return Hold(0.5f);

            // The room's wall runs along z = 2.
            Assert.IsTrue(bottle.GetComponent<SprayBottle>().ServerSpray(Body, new Vector3(1f, y + 0.2f, 1.5f + 0.01f)), "It sprays");
            FloorLiquidSubSystem liquids = SubSystems.Get<FloorLiquidSubSystem>();
            for (int x = -1; x <= 1; x++)
            {
                Vector3 tile = new(x, y, 1f);
                yield return WaitFor(() => liquids.ServerTryFilm(tile, out _), $"the floor beside the wall is slick at {x}", 3f);
            }
        }

        [UnityTest]
        public IEnumerator ASink_WashesTheHands_ThenWhatTheyHold()
        {
            ChangesRoom = true;
            EmptyHands(Body);
            foreach (Item glove in Body.GetComponent<HumanInventory>().Containers
                         .Where(slot => slot.ContainerType is ContainerType.GloveLeft or ContainerType.GloveRight)
                         .SelectMany(slot => slot.Items).ToList())
            {
                glove.Delete();
            }

            GameObject sink = PlaceSink();
            Teleport(Body, new Vector3(-1f, Body.transform.position.y, 0f));
            yield return Hold(0.5f);

            Transform fingers = Body.GetComponentsInChildren<Transform>().First(bone => bone.name == "c_middle1_l");
            Body.GetComponent<CharacterSoot>().AddBlood(fingers.position, 0.05f);
            Assert.IsTrue(Bloodied(Body), "There is blood on their fingers");
            yield return Run(sink, "WashAtSinkInteraction");
            yield return WaitFor(() => !Bloodied(Body), "washing takes it off", 8f);

            Body.GetComponent<CharacterSoot>().AddBlood(Body.transform.position + (Vector3.up * 1.2f), 1.5f);
            ClothSoot held = Soot(HoldItem(Items.JumpsuitJanitor).GetComponent<ClothSoot>());
            yield return Hold(0.5f);
            yield return Run(sink, "WashAtSinkInteraction");
            yield return WaitFor(() => held.Packed == 0UL, "what they hold is washed", 8f);
            Assert.IsTrue(Bloodied(Body), "and the rest of them isn't");
        }

        private static GameObject PlaceSink()
        {
            TileSubSystem tiles = SubSystems.Get<TileSubSystem>();
            PlaceResult placed = tiles.Construction.TryPlaceTile((TileObjectSo)tiles.GetAsset("Sink"), new Vector3(-2f, 0f, 0f), Direction.East, replaceExisting: false);
            Assert.IsTrue(placed.Success, "The sink can be placed");
            return placed.Instance;
        }

        private static bool Bloodied(Entity person) => person.GetComponent<CharacterSoot>().Bloodied;

        /// <summary>Blood all over a person, and soot on all they show; gives that.</summary>
        private static List<ClothSoot> Dirty(Entity person)
        {
            person.GetComponent<CharacterSoot>().AddBlood(person.transform.position + new Vector3(0.4f, 1f, 0f), 1.5f);
            return person.GetComponent<ClothesDisplayer>().ServerShownClothes().Select(shown => shown.Item)
                .Where(item => item != null && item.TryGetComponent(out ClothSoot _)).Distinct()
                .Select(item => Soot(item.GetComponent<ClothSoot>())).ToList();
        }

        private static ClothSoot Soot(ClothSoot cloth)
        {
            for (int zone = 0; zone < cloth.ServerLevels.Length; zone++)
            {
                cloth.ServerLevels[zone] = 0.8f;
            }

            cloth.ServerPublish(CharacterSootRules.Pack(cloth.ServerLevels));
            Assert.AreNotEqual(0UL, cloth.Packed, "It is sooted");
            return cloth;
        }

        private Item HoldItem(string itemId)
        {
            EmptyHands(Body);
            Item item = SubSystems.Get<ItemSubSystem>().SpawnItem(itemId, Body.transform.position, Quaternion.identity);
            Assert.IsTrue(Hand.Container.AddItem(item), $"{itemId} goes in the hand");
            return item;
        }

        private IEnumerator Run(GameObject target, string interaction)
        {
            string refusal = null;
            for (float waited = 0f; waited < 3f; waited += Time.deltaTime)
            {
                refusal = Body.GetComponent<InteractionController>().RunInteractionForTesting(target, target.transform.position + (Vector3.up * 0.9f),
                    interaction, IntentType.Help);
                if (refusal == null)
                {
                    yield break;
                }

                yield return null;
            }

            Assert.Fail(refusal);
        }
    }
}
