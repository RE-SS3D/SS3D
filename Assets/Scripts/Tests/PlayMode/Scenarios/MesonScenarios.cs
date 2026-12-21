using System.Collections;
using System.Linq;
using NUnit.Framework;
using SS3D.Core;
using SS3D.Data.Generated;
using SS3D.Interactions;
using SS3D.Rendering.URP;
using SS3D.Systems.Abilities;
using SS3D.Systems.Health;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Inventory.Items.Generic;
using SS3D.Systems.Interactions;
using UnityEngine;
using UnityEngine.TestTools;

namespace SS3D.Tests
{
    // Guards: meson goggles worn over the eyes turn meson vision on with no ability slot, and taking them off ends it; a T-ray scanner carried on the body puts an off switch on the ability bar, the switch and use in hand go through the server, and the slot leaves when the scanner goes into a bag (fov.md §6a, §6b; main-hud.md §8a; VisionAids, CarriedAbilities, TRayScanner) · Not cheaper because: crosses worn containers, the scanner's SyncVar, an owner-only RPC, the ability bar and the vision subsystem in one host
    [Category(TestCategories.Scenarios)]
    [Category(TestCategories.Meson)]
    public class MesonScenarios : ScenarioFixture
    {
        // Prefab GUID, the key of the Items database (not yet in the generated Items constants).
        private const string TRayScanner = "0c0ad4d6c46f53b4ca6672595da64fa5";

        [UnityTest]
        public IEnumerator MesonGoggles_OnWhileWornOverTheEyes_WithNoSlot()
        {
            AbilitySubSystem abilities = SubSystems.Get<AbilitySubSystem>();
            Clear(ContainerType.Glasses);
            yield return WaitFor(() => !VisionAidsRenderContext.MesonActive, "no goggles, no meson view");
            int slots = abilities.Slots.Count;

            Item goggles = Wear(Items.GogglesMeson, ContainerType.Glasses);
            Assert.IsNotNull(goggles.GetComponent<MesonGoggles>(), "GogglesMeson carries the marker (MesonVisionPrefabSetup)");
            yield return WaitFor(() => VisionAidsRenderContext.MesonActive, "wearing mesons turns the view on");
            yield return WaitFor(() => VisionAidsRenderContext.Meson.InstanceCount > 0, "the test room's walls and floors are gathered");
            Assert.AreEqual(slots, abilities.Slots.Count, "Mesons have no switch: always on while worn");

            ItemLifecycle.ServerReleaseInPlace(goggles);
            yield return WaitFor(() => !VisionAidsRenderContext.MesonActive, "taking them off ends the view");

            // Held in a hand they do nothing.
            Item held = Wear(Items.GogglesMeson, ContainerType.Hand);
            yield return Hold(0.3f);
            Assert.IsFalse(VisionAidsRenderContext.MesonActive, "Goggles in a hand are not over the eyes");
            held.Delete();
        }

        [UnityTest]
        public IEnumerator TRayScanner_SwitchesFromTheBarWhileCarried_NotFromABag()
        {
            AbilitySubSystem abilities = SubSystems.Get<AbilitySubSystem>();
            CarriedAbilities carried = Body.GetComponent<CarriedAbilities>();
            Assert.IsNotNull(carried, "Human.prefab carries CarriedAbilities (CarriedAbilitiesPrefabSetup)");

            Item item = Wear(TRayScanner, ContainerType.Pocket);
            TRayScanner scanner = item.GetComponent<TRayScanner>();
            Assert.IsNotNull(scanner.AbilityDefinition, "The scanner's slot has its definition");
            yield return WaitFor(() => Slot(abilities) != null, "a pocketed scanner puts its switch on the bar");
            Assert.IsFalse(scanner.IsOn, "A scanner starts off (/tg/ t_scanner)");
            Assert.IsFalse(Slot(abilities).IsActive);
            Assert.IsFalse(VisionAidsRenderContext.TRayActive);

            Slot(abilities).Activate();
            yield return WaitFor(() => scanner.IsOn, "the slot switches it through the server");
            yield return WaitFor(() => Slot(abilities).IsActive, "the slot draws on");
            yield return WaitFor(() => VisionAidsRenderContext.TRayActive, "the T-ray view turns on");

            // Into a bag: the scanner stays on but shows nothing, and its slot leaves.
            Item backpack = SubSystems.Get<ItemSubSystem>().SpawnItem(Items.Backpack, Body.transform.position + Vector3.right, Quaternion.identity);
            Assert.IsTrue(ItemStorage.TryGetStorageOn(backpack, out AttachedContainer storage), "the backpack has storage");
            yield return Hold(0.3f);
            Assert.IsTrue(storage.TryFindPositionFor(item, out Vector2Int cell), "the scanner fits the backpack");
            Assert.IsTrue(item.Container.TransferItemToOther(item, cell, storage), "the scanner moves from the pocket to the bag");
            yield return WaitFor(() => Slot(abilities) == null, "a bagged scanner offers no switch");
            yield return WaitFor(() => !VisionAidsRenderContext.TRayActive, "nor any view");
            Assert.IsTrue(scanner.IsOn, "Bagging it doesn't switch it off");
            backpack.Delete();
        }

        [UnityTest]
        public IEnumerator TRayScanner_UseInHandSwitchesIt()
        {
            EmptyHands(Body);
            Item item = Wear(TRayScanner, ContainerType.Hand);
            TRayScanner scanner = item.GetComponent<TRayScanner>();
            yield return Hold(0.3f);

            string refusal = Body.GetComponent<InteractionController>()
                .RunInteractionForTesting(item.gameObject, item.transform.position, "ToggleInteraction", IntentType.Help);
            Assert.IsNull(refusal, refusal);
            yield return WaitFor(() => scanner.IsOn, "use in hand switches it on");
            yield return WaitFor(() => VisionAidsRenderContext.TRayActive, "and the view follows");
        }

        private static IAbilitySource Slot(AbilitySubSystem abilities) =>
            abilities.Slots.Sources.FirstOrDefault(source => source.Definition != null && source.Definition.Id == "t-ray");

        private AttachedContainer Worn(ContainerType slot) =>
            Body.GetComponent<HumanInventory>().Containers.First(worn => worn.ContainerType == slot);

        private void Clear(ContainerType slot)
        {
            foreach (Item worn in Worn(slot).Items.ToList())
                worn.Delete();
        }

        // Clears the slot first: the job follows the host's saved character, so it may already be full.
        private Item Wear(string item, ContainerType slot)
        {
            Clear(slot);
            return SubSystems.Get<ItemSubSystem>().SpawnItemInContainer(item, Worn(slot));
        }
    }
}
