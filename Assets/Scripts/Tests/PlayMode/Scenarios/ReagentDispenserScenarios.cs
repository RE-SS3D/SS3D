using System.Collections;
using NUnit.Framework;
using SS3D.Core;
using SS3D.Data.Generated;
using SS3D.Interactions;
using SS3D.Systems.Chemistry;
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
    // Guards: a beaker put in the chem dispenser fills from its panel's taps, Precursor A and B react in it, the amount row sets the
    // beaker's step and Take out hands it back; the drinks dispenser pours chilled cola into a glass that is then drunk
    // (liquid-transfer-foundation PR3) · Not cheaper because: the dispensers are their real prefabs on the room's APC, the vessel
    // goes in through the server interaction pipeline, the panel's presses are its ServerRpcs, and the reaction is the substances tick
    [Category(TestCategories.Scenarios)]
    public class ReagentDispenserScenarios : ScenarioFixture
    {
        private static readonly Vector3 MachineCell = new(1f, 0f, -2f);

        private static TileSubSystem Tiles => SubSystems.Get<TileSubSystem>();

        private Hand Hand => Body.GetComponent<Hands>().SelectedHand;

        private InteractionController Controller => Body.GetComponent<InteractionController>();

        [UnityTest]
        public IEnumerator TheChemDispenser_FillsABeakerThatReacts_AndHandsItBack()
        {
            ChangesRoom = true;
            ReagentDispenser dispenser = Place("ChemicalDispenser");
            yield return WaitFor(() => dispenser.IsPowered, "the room's APC powers it");
            SubstanceContainer beaker = HoldVessel(Items.Beaker);
            yield return StandAt(dispenser);

            yield return Run(dispenser.gameObject, "PutVesselInInteraction");
            yield return WaitFor(() => dispenser.Vessel == beaker, "the beaker goes in");
            Assert.IsTrue(Hand.IsEmpty(), "out of the hand");
            Assert.AreEqual(10, beaker.TransferAmountMl, "a beaker pours 10 mL by default");

            yield return Run(dispenser.gameObject, "OpenMachineInterfaceInteraction");
            yield return Hold(0.3f);
            ReagentDispenserInterfaceController panel = dispenser.GetComponent<ReagentDispenserInterfaceController>();
            float charge = dispenser.ChargeMl;

            panel.CmdSetActionControl(MachineInterfaceControlIds.Dispenser.Tap, 1);
            yield return WaitFor(() => beaker.CurrentVolumeMl > 9.9f, "Precursor A pours the beaker's 10 mL");
            panel.CmdSetActionControl(MachineInterfaceControlIds.Dispenser.Tap, 2);
            ushort product = Reagent("product_c");
            yield return WaitFor(() => beaker.GetVolume(product) > 1f, "Precursor B on it reacts into Product C");
            Assert.Less(dispenser.ChargeMl, charge - 19f, "20 mL came out of its store");

            panel.CmdSetActionControl(MachineInterfaceControlIds.Dispenser.Amount, 0);
            yield return WaitFor(() => beaker.TransferAmountMl == 5, "the amount row sets the beaker's own step");

            panel.CmdSetActionControl(MachineInterfaceControlIds.Dispenser.TakeOut, 0);
            yield return WaitFor(() => Hand.ItemInHand != null && Hand.ItemInHand.gameObject == beaker.gameObject, "Take out hands it back");
            Assert.IsNull(dispenser.Vessel, "the slot is empty");
        }

        [UnityTest]
        public IEnumerator TheDrinksDispenser_PoursChilledCola_ThatIsDrunk()
        {
            ChangesRoom = true;
            ReagentDispenser dispenser = Place("TableBoozeDispenser");
            yield return WaitFor(() => dispenser.IsPowered, "the room's APC powers it");
            SubstanceContainer glass = HoldVessel(Items.DrinkingGlass);
            yield return StandAt(dispenser);

            yield return Run(dispenser.gameObject, "PutVesselInInteraction");
            yield return WaitFor(() => dispenser.Vessel == glass, "the glass goes in");
            yield return Run(dispenser.gameObject, "OpenMachineInterfaceInteraction");
            yield return Hold(0.3f);
            ReagentDispenserInterfaceController panel = dispenser.GetComponent<ReagentDispenserInterfaceController>();

            panel.CmdSetActionControl(MachineInterfaceControlIds.Dispenser.Tap, 1);
            ushort cola = Reagent("space_cola");
            yield return WaitFor(() => glass.GetVolume(cola) > 9.9f, "the cola tap pours");
            Assert.Less(glass.TemperatureKelvin, 280f, "chilled, at 274.5 K");

            panel.CmdSetActionControl(MachineInterfaceControlIds.Dispenser.TakeOut, 0);
            yield return WaitFor(() => Hand.ItemInHand != null && Hand.ItemInHand.gameObject == glass.gameObject, "Take out hands it back");

            BodyReagents reagents = Body.GetComponent<BodyReagents>();
            float stomach = MixtureOperations.TotalVolumeMl(reagents.Stomach);
            yield return Run(glass.gameObject, "DrinkInteraction");
            yield return WaitFor(() => MixtureOperations.TotalVolumeMl(reagents.Stomach) > stomach + 1f, "and is drunk");
        }

        [ReagentIdBoundary("the scenario names the reagents it checks for")]
        private static ushort Reagent(string id) => SubstancesSubSystem.CurrentRegistry.IndexOf(id);

        private static ReagentDispenser Place(string tile)
        {
            Assert.IsTrue(Tiles.CurrentMap.PlaceTileObject((TileObjectSo)Tiles.GetAsset(tile), MachineCell, Direction.North, true, false, false,
                out GameObject machine), tile + " places in the room");
            ReagentDispenser dispenser = machine.GetComponent<ReagentDispenser>();
            Assert.IsNotNull(dispenser, tile + " is a dispenser");
            return dispenser;
        }

        private IEnumerator StandAt(ReagentDispenser dispenser)
        {
            Teleport(Body, new Vector3(MachineCell.x, Body.transform.position.y, MachineCell.z + 1f));
            Vector3 look = dispenser.transform.position - Body.transform.position;
            look.y = 0f;
            Body.transform.rotation = Quaternion.LookRotation(look.normalized, Vector3.up);
            yield return Hold(0.5f);
        }

        private SubstanceContainer HoldVessel(string itemId)
        {
            EmptyHands(Body);
            Item item = SubSystems.Get<ItemSubSystem>().SpawnItem(itemId, Body.transform.position, Quaternion.identity);
            Assert.IsTrue(Hand.Container.AddItem(item), $"{itemId} goes in the hand");
            return item.GetComponentInChildren<SubstanceContainer>();
        }

        private IEnumerator Run(GameObject target, string interaction)
        {
            ReagentDispenser dispenser = target.GetComponent<ReagentDispenser>();
            Vector3 point = dispenser != null && dispenser.VesselSlot != null ? dispenser.VesselSlot.transform.position : target.transform.position;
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
