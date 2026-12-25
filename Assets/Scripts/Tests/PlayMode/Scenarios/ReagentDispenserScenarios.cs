using System.Collections;
using System.Linq;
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
    // Guards: a beaker put in the chem dispenser fills from its panel's taps up to libital, the ChemMaster packs that into labelled
    // pills in one bottle, and one swallowed heals a wound; the heater warms and holds a beaker on real power; the soda dispenser pours chilled cola into a glass that is then drunk
    // (liquid-transfer-foundation PR3) · Not cheaper because: the dispensers are their real prefabs on the room's APC, the vessel
    // goes in through the server interaction pipeline, the panel's presses are its ServerRpcs, and the reaction is the substances tick
    [Category(TestCategories.Scenarios)]
    [Category(TestCategories.Chemistry)]
    public class ReagentDispenserScenarios : ScenarioFixture
    {
        private static readonly Vector3 MachineCell = new(1f, 0f, -2f);
        private static readonly Vector3 OtherCell = new(-1f, 0f, -2f);

        private static TileSubSystem Tiles => SubSystems.Get<TileSubSystem>();

        private Hand Hand => Body.GetComponent<Hands>().SelectedHand;

        private InteractionController Controller => Body.GetComponent<InteractionController>();

        [UnityTest]
        public IEnumerator FromTheTaps_ToAPill_ToAHealedWound()
        {
            ChangesRoom = true;
            ReagentDispenser dispenser = Place<ReagentDispenser>("ChemicalDispenser", MachineCell);
            ChemMaster master = Place<ChemMaster>("ChemMaster", OtherCell);
            yield return WaitFor(() => dispenser.IsPowered && master.IsPowered, "the room's APC powers both");
            SubstanceContainer beaker = HoldVessel(Items.Beaker);
            yield return StandAt(dispenser);

            yield return Run(dispenser.gameObject, "PutVesselInInteraction");
            yield return WaitFor(() => dispenser.Vessel == beaker, "the beaker goes in");
            Assert.IsTrue(Hand.IsEmpty(), "out of the hand");
            Assert.AreEqual(10, beaker.TransferAmountMl, "a beaker pours 10 mL by default");
            yield return Run(dispenser.gameObject, "OpenMachineInterfaceInteraction");
            yield return Hold(0.3f);
            float charge = dispenser.ChargeMl;
            var panel = dispenser.GetComponent<ReagentDispenserInterfaceController>();
            panel.CmdSetActionControl(MachineInterfaceControlIds.Dispenser.Amount, 0);
            yield return WaitFor(() => beaker.TransferAmountMl == 5, "the amount row sets the beaker's own step");

            // Oil, then phenol from it, then libital from that.
            foreach (string tap in new string[] { "welding_fuel", "carbon", "hydrogen", "water", "chlorine", "oxygen", "nitrogen" })
            {
                float before = dispenser.ChargeMl;
                panel.CmdSetActionControl(MachineInterfaceControlIds.Dispenser.Tap, TapOf(dispenser, tap));
                yield return WaitFor(() => dispenser.ChargeMl < before - 3f, tap + " pours");
                yield return Hold(0.3f);
            }

            ushort libital = Reagent("libital");
            yield return WaitFor(() => beaker.GetVolume(libital) > 14f, "the chain ends in 15 mL of libital");
            Assert.Less(dispenser.ChargeMl, charge - 25f, "35 mL came out of its store, less the refill");
            panel.CmdSetActionControl(MachineInterfaceControlIds.Dispenser.TakeOut, 0);
            yield return WaitFor(() => Hand.ItemInHand != null && Hand.ItemInHand.gameObject == beaker.gameObject, "Take out hands it back");
            Assert.IsNull(dispenser.Vessel, "the slot is empty");

            yield return StandAt(master);
            yield return Run(master.gameObject, "PutVesselInInteraction");
            yield return WaitFor(() => master.Vessel == beaker, "the beaker goes in the ChemMaster");
            yield return Run(master.gameObject, "OpenMachineInterfaceInteraction");
            yield return Hold(0.3f);
            var packer = master.GetComponent<ChemMasterInterfaceController>();
            foreach (MixtureEntry entry in beaker.Entries.ToArray())
            {
                if (entry.Reagent != libital)
                {
                    packer.CmdSetActionControl(MachineInterfaceControlIds.ChemMaster.Pick, entry.Reagent);
                    yield return Hold(0.2f);
                }
            }

            Assert.AreEqual(1, master.Count, "15 mL makes one pill of 10");
            packer.CmdSetActionControl(MachineInterfaceControlIds.ChemMaster.Make, 0);
            Pill pill = null;
            yield return WaitFor(() => (pill = Object.FindFirstObjectByType<Pill>()) != null && !master.IsMaking, "it makes the pill");
            Assert.AreEqual(10f, pill.Dose.GetVolume(libital), 0.05f);
            Assert.AreEqual(10f, pill.Dose.CurrentVolumeMl, 0.05f, "only what was switched on");
            Item item = pill.GetComponent<Item>();
            Assert.AreEqual("Libital pill, 10 mL", item.Name);
            Item bottle = item.Container.GetComponentInParent<Item>();
            Assert.AreEqual("Libital pills, 10 mL", bottle.Name);
            yield return Hold(1f);
            Assert.Greater(bottle.transform.position.y, 0.8f, "the bottle stands on the machine's tray");

            HumanHealthController health = Body.GetComponent<HumanHealthController>();
            health.ApplyDamage(BodyZone.LeftLeg, 20f, 0f, bruteType: BruteType.Blunt);
            float brute = health.DebugDetail.GetZone(BodyZone.LeftLeg).Brute;
            item.Container.RemoveItem(item);
            Assert.IsTrue(Hand.Container.AddItem(item), "the pill goes in the hand");
            yield return Run(pill.gameObject, "SwallowPillInteraction");
            yield return WaitFor(() => pill == null, "it is gone once swallowed");
            yield return WaitFor(() => health.DebugDetail.GetZone(BodyZone.LeftLeg).Brute < brute - 1f, "the wound heals", 40f);
        }

        [UnityTest]
        public IEnumerator TheHeater_WarmsABeaker_AndHoldsIt()
        {
            ChangesRoom = true;
            ChemicalHeater heater = Place<ChemicalHeater>("ChemicalHeater", MachineCell);
            yield return WaitFor(() => heater.IsPowered, "the room's APC powers it");
            SubstanceContainer beaker = HoldVessel(Items.Beaker);
            beaker.Add(MatterAccount.Supply, Reagent("water"), 20f);
            yield return StandAt(heater);
            yield return Run(heater.gameObject, "PutVesselInInteraction");
            yield return WaitFor(() => heater.Vessel == beaker, "the beaker goes in");
            yield return Run(heater.gameObject, "OpenMachineInterfaceInteraction");
            yield return Hold(0.3f);

            var panel = heater.GetComponent<ChemicalHeaterInterfaceController>();
            int start = heater.TargetCelsius;
            for (int i = 1; heater.TargetCelsius < 40 && i <= 10; i++)
            {
                int now = heater.TargetCelsius;
                panel.CmdSetActionControl(MachineInterfaceControlIds.Heater.Step, 10);
                yield return WaitFor(() => heater.TargetCelsius > now, "the target steps up");
            }

            Assert.Greater(heater.TargetCelsius, start);
            panel.CmdSetActionControl(MachineInterfaceControlIds.Heater.Switch, 1);
            yield return WaitFor(() => Mathf.Abs(beaker.TemperatureKelvin - heater.TargetKelvin) < 1.5f, "it closes a tenth of the gap a second and reaches the target", 45f);
            yield return Hold(3f);
            Assert.AreEqual(heater.TargetKelvin, beaker.TemperatureKelvin, 2f, "and stays there");
        }

        [UnityTest]
        public IEnumerator TheDrinksDispenser_PoursChilledCola_ThatIsDrunk()
        {
            ChangesRoom = true;
            ReagentDispenser dispenser = Place<ReagentDispenser>("TableSodaDispenser", MachineCell);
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

        private static int TapOf(ReagentDispenser dispenser, string id)
        {
            ushort reagent = Reagent(id);
            for (int tap = 0; tap < dispenser.TapCount; tap++)
            {
                if (dispenser.TapReagent(tap) == reagent)
                {
                    return tap;
                }
            }

            Assert.Fail("no tap for " + id);
            return -1;
        }

        private static T Place<T>(string tile, Vector3 cell)
            where T : VesselMachine
        {
            Assert.IsTrue(Tiles.CurrentMap.PlaceTileObject((TileObjectSo)Tiles.GetAsset(tile), cell, Direction.North, true, false, false,
                out GameObject machine), tile + " places in the room");
            T placed = machine.GetComponent<T>();
            Assert.IsNotNull(placed, tile + " is a " + typeof(T).Name);
            return placed;
        }

        private IEnumerator StandAt(VesselMachine machine)
        {
            Vector3 at = machine.transform.position;
            Teleport(Body, new Vector3(at.x, Body.transform.position.y, at.z + 1f));
            Vector3 look = at - Body.transform.position;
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
            VesselMachine machine = target.GetComponent<VesselMachine>();
            Vector3 point = machine != null && machine.VesselSlot != null ? machine.VesselSlot.transform.position : target.transform.position;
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
