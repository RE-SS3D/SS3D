using System.Collections;
using System.Linq;
using System.Reflection;
using FishNet.Object.Synchronizing;
using NUnit.Framework;
using SS3D.Core;
using SS3D.Data.Generated;
using SS3D.Interactions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Atmospherics;
using SS3D.Systems.Atmospherics.Canisters;
using SS3D.Systems.Combat;
using SS3D.Systems.Combat.Interactions;
using SS3D.Systems.Construction;
using SS3D.Systems.Electricity;
using SS3D.Systems.Entities;
using SS3D.Systems.Furniture;
using SS3D.Systems.Health;
using SS3D.Systems.Interactions;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Liquids;
using SS3D.Systems.StructuralDamage;
using SS3D.Systems.Substances;
using SS3D.Systems.Tile;
using UnityEngine;
using UnityEngine.TestTools;

namespace SS3D.Tests
{
    /// <summary>construction.md §2: a lit welder is an open flame, for the air and floor around it and for what it strikes.</summary>
    [Category(TestCategories.Scenarios)]
    [Category(TestCategories.Atmos)]
    public class WelderFlameScenarios : ScenarioFixture
    {
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

        private static AtmosSubSystem Atmos => SubSystems.Get<AtmosSubSystem>();
        private static FloorLiquidSubSystem Liquids => SubSystems.Get<FloorLiquidSubSystem>();
        private static TileSubSystem Tiles => SubSystems.Get<TileSubSystem>();

        // Guards: a lit welder lights the plasma gathering on its tile while held or lying loose, and not while pocketed or out (WeldingTool's tick, AtmosSubSystem.ServerExposeHeat) · Not cheaper because: whether it is held, pocketed or loose, and the burn that follows, only exist on spawned objects in a live round
        [UnityTest]
        public IEnumerator LitWelder_HeldOrLeftLying_LightsGatheringPlasma_PocketedOrOutItDoesNot()
        {
            ChangesRoom = true;
            EmptyHands(Body);
            HumanInventory inventory = Body.GetComponent<HumanInventory>();
            Hand hand = SelectedHand();
            AttachedContainer pocket = inventory.Containers.First(c => c.ContainerType == ContainerType.Pocket);
            // The body spawns as this machine's saved character: an Engineer's kit fills the pocket.
            pocket.Purge();
            TileCoord own = TileAt(Body.transform.position);

            Item welder = SpawnWelder(Body.transform.position);
            Assert.IsTrue(pocket.AddItem(welder), "the welder goes in a pocket");
            LightIfWelder(welder);
            Atmos.DebugAddGas(own, AtmosConstants.Plasma, 8f);
            yield return Hold(1.2f);
            Assert.IsFalse(Burning(own), "a lit welder in a pocket lights nothing");

            pocket.RemoveItem(welder);
            Assert.IsTrue(hand.Container.AddItem(welder), "and into the hand");
            Atmos.DebugAddGas(own, AtmosConstants.Plasma, 8f);
            yield return WaitFor(() => Burning(own), "the flame in hand lights the plasma", 3f);

            yield return ReloadRoom();
            EmptyHands(Body);
            // A floor cell of the main room the body is not standing on.
            Vector3 at = new(1f, Body.transform.position.y + 0.1f, -2f);
            TileCoord floor = TileAt(at);
            Assert.AreNotEqual(TileAt(Body.transform.position), floor, "the welder lies apart from anyone");
            Item loose = SpawnWelder(at);
            yield return Hold(0.3f);
            Atmos.DebugAddGas(floor, AtmosConstants.Plasma, 8f);
            yield return Hold(1.2f);
            Assert.IsFalse(Burning(floor), "a welder that is out lights nothing");

            LightIfWelder(loose);
            Atmos.DebugAddGas(floor, AtmosConstants.Plasma, 8f);
            yield return WaitFor(() => Burning(floor), "the welder left lit on the floor sets the plasma alight", 3f);
        }

        // Guards: a lit welder harms no tank it is only near, lights spilled fuel only where its flame is down at it (dropped in it, or swung at the floor, never held or swung over it), and a strike sets a fuel tank off (WeldingTool, MeleeHitInteraction's flame, FloorLiquidHazards' height rule, BreakableDevice.ServerTouchFlame) · Not cheaper because: the held welder's height, the swing's aim and reach, the puddle and the tanks' links only exist on a spawned body and placed furniture
        [UnityTest]
        public IEnumerator LitWelder_SparesTanksItIsNear_LightsOnlyFuelItsFlameReaches_AndSetsOffAFuelTankItStrikes()
        {
            ChangesRoom = true;
            Liquids.ServerClear();
            EmptyHands(Body);
            float ground = Body.transform.position.y;
            Teleport(Body, new Vector3(0f, ground, -1f));
            yield return Hold(0.3f);

            Vector3 tankAt = new(1f, 0f, -1f);
            GameObject tank = Place("FuelTank", tankAt, Direction.North);
            yield return Hold(0.3f);
            LeakableLiquidContainer fuel = tank.GetComponentInChildren<LeakableLiquidContainer>(true);

            Hands hands = Body.GetComponent<Hands>();
            Hand hand = SelectedHand();
            Item welder = SpawnWelder(Body.transform.position);
            Assert.IsTrue(hand.Container.AddItem(welder), "the welder is in hand");
            LightIfWelder(welder);

            Item carried = SubSystems.Get<ItemSubSystem>().SpawnItem(Items.OxygenTank, Body.transform.position, Quaternion.identity);
            Assert.IsTrue(hands.PlayerHands.First(h => h != hand).Container.AddItem(carried), "a gas tank in the other hand");
            GasTankItemExtension gas = carried.GetComponent<GasTankItemExtension>();
            float cold = gas.Contents.Temperature;

            Item spare = SpawnWelder(tankAt + Vector3.up * 1.2f);
            LightIfWelder(spare);
            yield return Hold(1.5f);
            Assert.IsFalse(fuel.IsRuptured, "a lit welder lying by a fuel tank does not set it off");
            Assert.AreEqual(cold, gas.Contents.Temperature, 1f, "nor does its holder's flame cook their own gas tank");
            spare.Delete();

            Vector3 underfoot = new(0f, 0f, -1f);
            SpillFuel(underfoot);
            yield return Hold(1.5f);
            Assert.IsFalse(FloorLiquidFlames.ServerIsInFire(underfoot), "a welder held upright is well over a puddle underfoot");

            hand.Container.RemoveItem(welder);
            yield return WaitFor(() => FloorLiquidFlames.ServerIsInFire(underfoot), "dropped in the fuel, its flame lights it", 4f);
            Assert.IsTrue(hand.Container.AddItem(welder), "and it is picked up again");
            Liquids.ServerClear();

            Vector3 puddle = new(0f, 0f, 0f);
            SpillFuel(puddle);
            yield return Hold(0.3f);
            Swing(puddle + Vector3.up * 1.2f);
            yield return Hold(0.6f);
            Assert.IsFalse(FloorLiquidFlames.ServerIsInFire(puddle), "a swing aimed above the fuel passes over it");
            Swing(puddle);
            yield return WaitFor(() => FloorLiquidFlames.ServerIsInFire(puddle), "swinging the lit welder over the fuel lights it", 3f);

            Liquids.ServerClear();
            yield return Hold(0.3f);
            Assert.IsFalse(fuel.IsRuptured, "the tank is still whole");
            Physics.SyncTransforms();
            Swing(tankAt + Vector3.up * 0.45f);
            yield return WaitFor(() => fuel.IsRuptured, "a lit welder put to a fuel tank sets it off", 2f);
            Assert.IsTrue(tank.GetComponent<BreakableDevice>().IsBroken);
        }

        // Guards: a lit welder's strike holes a gas canister and the plasma pouring out catches from the flame (the lit profile's structural hit, CanisterDamageLink, WeldingTool's tick) · Not cheaper because: the swing, the canister's hole, the leak into the air and the burn only meet in a live round
        [UnityTest]
        public IEnumerator LitWelder_StrikingAPlasmaCanister_HolesItAndSetsThePlasmaAlight()
        {
            ChangesRoom = true;
            EmptyHands(Body);
            Teleport(Body, new Vector3(0f, Body.transform.position.y, -1f));
            yield return Hold(0.3f);
            Vector3 at = new(1f, 0f, -1f);
            GasCanister canister = Place("CanisterPlasma", at, Direction.North).GetComponent<GasCanister>();
            yield return Hold(0.3f);
            Item welder = SpawnWelder(Body.transform.position);
            Assert.IsTrue(SelectedHand().Container.AddItem(welder), "the welder is in hand");
            LightIfWelder(welder);
            yield return Hold(0.6f);
            TileCoord tile = TileAt(at);
            Assert.IsFalse(Burning(tile), "whole, it gives the flame nothing");
            float full = canister.Contents.TotalMoles;

            Physics.SyncTransforms();
            WeldingTool tool = welder.GetComponent<WeldingTool>();
            int fuel = tool.FuelMl;
            Swing(at + Vector3.up * 0.6f);
            Assert.AreEqual(fuel - 1, tool.FuelMl, "a hit with the flame lit burns some fuel");

            yield return WaitFor(() => canister.Contents.TotalMoles < full - 1f, "the strike holes it", 3f);
            yield return WaitFor(() => Burning(tile) || Burning(TileAt(Body.transform.position)),
                "and the plasma pouring out catches", 8f);
        }

        // Guards: the flame burns the welder's fuel and goes out with the last of it, stays out while empty, fills from a fuel tank by a click, and sets the tank off when filled lit (WeldingTool, RefuelWelderInteraction, PlacedTank, the tank's ledger move) · Not cheaper because: the synced fuel, the click through the interaction system and the tank's contents only meet on spawned objects
        [UnityTest]
        public IEnumerator Welder_RunsDry_FillsAtAFuelTank_AndSetsItOffIfFilledLit()
        {
            ChangesRoom = true;
            EmptyHands(Body);
            Teleport(Body, new Vector3(0f, Body.transform.position.y, -1f));
            yield return Hold(0.3f);
            Vector3 at = new(1f, 0f, -1f);
            SubstanceContainer tank = Place("FuelTank", at, Direction.North).GetComponentInChildren<SubstanceContainer>();
            Item item = SpawnWelder(Body.transform.position);
            Assert.IsTrue(SelectedHand().Container.AddItem(item), "the welder is in hand");
            yield return Hold(0.3f);
            WeldingTool welder = item.GetComponent<WeldingTool>();
            Assert.AreEqual(WeldingTool.FuelCapacityMl, welder.FuelMl, "it spawns full");

            yield return Refuel(tank);
            yield return Hold(0.3f);
            Assert.AreEqual(WeldingTool.FuelCapacityMl, welder.FuelMl, "a full one takes no more");

            FuelOf(welder).Value = 1;
            welder.Toggle();
            Assert.IsTrue(welder.IsSwitchedOn, "it lights on its last fuel");
            yield return WaitFor(() => !welder.IsSwitchedOn, "and goes out once that is burnt", WeldingTool.SecondsPerMl + 2f);
            Assert.AreEqual(0, welder.FuelMl);
            welder.Toggle();
            Assert.IsFalse(welder.IsSwitchedOn, "an empty welder won't light");

            float held = tank.GetVolume(CoreReagents.WeldingFuel);
            yield return Refuel(tank);
            yield return WaitFor(() => welder.FuelMl == WeldingTool.FuelCapacityMl, "a click on the tank fills it");
            Assert.AreEqual(held - WeldingTool.FuelCapacityMl, tank.GetVolume(CoreReagents.WeldingFuel), 0.1f, "with the tank's fuel");
            welder.Toggle();
            Assert.IsTrue(welder.IsSwitchedOn, "and it lights again");

            LeakableLiquidContainer leak = tank.GetComponentInParent<BreakableDevice>().GetComponentInChildren<LeakableLiquidContainer>(true);
            Assert.IsFalse(leak.IsRuptured, "the tank is still whole");
            yield return Refuel(tank);
            yield return WaitFor(() => leak == null || leak.IsRuptured, "filling it lit sets the tank off", 2f);
        }

        // Guards: only the body holding a welder, or one in reach of it lying loose, can switch it (WeldingTool.CanSwitch, HeldBy) · Not cheaper because: whose hand it is in only exists on spawned bodies with inventories
        [UnityTest]
        public IEnumerator Welder_InSomeoneElsesHand_CannotBeSwitched()
        {
            ChangesRoom = true;
            EmptyHands(Body);
            Teleport(Body, new Vector3(0f, Body.transform.position.y, -1f));
            Vector3 beside = new(0.8f, Body.transform.position.y, -1f);
            Entity other = SubSystems.Get<EntitySubSystem>().ServerSpawnCombatDummy(beside, Quaternion.identity);
            yield return Hold(0.5f);
            Item item = SpawnWelder(beside);
            Hand mine = SelectedHand();
            Hand theirs = other.GetComponentInChildren<Hands>().PlayerHands.First();
            InteractionEvent byMe = new(mine, item.GetComponent<WeldingTool>());
            IInteraction toggle = item.GetComponent<WeldingTool>().CreateTargetInteractions(byMe).OfType<ToggleInteraction>().Single();
            yield return Hold(0.2f);
            Assert.IsTrue(toggle.CanInteract(byMe), "one lying in reach can be switched");

            Assert.IsTrue(theirs.Container.AddItem(item), "the other person holds it");
            yield return Hold(0.2f);
            Assert.IsFalse(toggle.CanInteract(byMe), "not out of their hand");
            Assert.IsTrue(toggle.CanInteract(new InteractionEvent(theirs, item.GetComponent<WeldingTool>())), "they can switch it");
        }

        // Guards: a job outside the assembly graph is refused with the flame out, stops when it goes out partway, and is done with it lit (WelderInteraction) · Not cheaper because: the refusal, the delay's re-check and the door's weld only run on a live server
        [UnityTest]
        public IEnumerator Airlock_IsWeldedOnlyWhileTheFlameIsLit()
        {
            ChangesRoom = true;
            EmptyHands(Body);
            AirLockOpener door = Object.FindObjectsByType<AirLockOpener>(FindObjectsSortMode.None).Single();
            Vector3 at = door.transform.position;
            Teleport(Body, new Vector3(at.x - 1f, Body.transform.position.y, at.z));
            yield return Hold(0.3f);
            Item item = SpawnWelder(Body.transform.position);
            Assert.IsTrue(SelectedHand().Container.AddItem(item), "the welder is in hand");
            yield return Hold(0.3f);
            WeldingTool welder = item.GetComponent<WeldingTool>();

            yield return Click(door.gameObject, at + Vector3.up, nameof(AirLockWeldInteraction));
            yield return Hold(AirLockWeldInteraction.WeldSeconds + 0.5f);
            Assert.IsFalse(door.IsWelded, "a welder that is off welds nothing");

            welder.Toggle();
            yield return Click(door.gameObject, at + Vector3.up, nameof(AirLockWeldInteraction));
            yield return Hold(1f);
            welder.Toggle();
            yield return Hold(AirLockWeldInteraction.WeldSeconds);
            Assert.IsFalse(door.IsWelded, "putting it out partway stops the weld");

            welder.Toggle();
            yield return Click(door.gameObject, at + Vector3.up, nameof(AirLockWeldInteraction));
            yield return WaitFor(() => door.IsWelded, "lit throughout, it welds the door", AirLockWeldInteraction.WeldSeconds + 2f);
        }

        private static SyncVar<int> FuelOf(WeldingTool welder) =>
            (SyncVar<int>)typeof(WeldingTool).GetField("_fuelMl", Private | BindingFlags.Public).GetValue(welder); // FishNet makes a SyncVar public

        private IEnumerator Refuel(SubstanceContainer tank) =>
            Click(tank.gameObject, tank.transform.position + (Vector3.up * 0.5f), nameof(RefuelWelderInteraction));

        // A Help click, retried while the body settles.
        private IEnumerator Click(GameObject target, Vector3 at, string interaction)
        {
            InteractionController controller = Body.GetComponent<InteractionController>();
            string refusal = null;
            for (float waited = 0f; waited < 3f; waited += Time.deltaTime)
            {
                refusal = controller.RunInteractionForTesting(target, at, interaction, IntentType.Help);
                if (refusal == null)
                {
                    yield break;
                }

                yield return null;
            }

            Assert.Fail(refusal);
        }

        private Hand SelectedHand()
        {
            Hands hands = Body.GetComponent<Hands>();
            Hand hand = hands.PlayerHands.First();
            hands.ServerSelectHand(hand);
            return hand;
        }

        private static void SpillFuel(Vector3 at) =>
            Assert.IsTrue(Liquids.Moves.Pour(at, MatterSite.External(MatterAccount.Admin),
                SubstancesSubSystem.IndexOf(ReagentIds.WeldingFuel), 1f), "fuel is spilled");

        private static Item SpawnWelder(Vector3 at) =>
            SubSystems.Get<ItemSubSystem>().SpawnItem(Items.Welder, at, Quaternion.identity);

        private static TileCoord TileAt(Vector3 position) => Tiles.QueryService.WorldToTile(position, Atmos.Simulation.MapId);

        private static bool Burning(TileCoord tile) =>
            Atmos.Simulation.TryGetCellTemperature(tile, out float kelvin) && kelvin > AtmosIgnition.IgnitionTemperature;

        private static GameObject Place(string tile, Vector3 position, Direction direction)
        {
            PlaceResult placed = Tiles.Construction.TryPlaceTile(
                (TileObjectSo)Tiles.GetAsset(tile), position, direction, replaceExisting: false);
            Assert.IsTrue(placed.Success, $"{tile} can be placed");
            return placed.Instance;
        }

        // The server's swing as the click reaches it: the held item gives the profile, the aim point the ray from the eye.
        private void Swing(Vector3 target)
        {
            CombatInteractionNetwork combat = Body.GetComponent<CombatInteractionNetwork>();
            typeof(CombatInteractionNetwork).GetField("_meleeAimPoint", Private).SetValue(combat, SS3D.Systems.Shuttles.GridPoint.At(target));
            typeof(CombatInteractionNetwork).GetField("_hasMeleeAimRay", Private).SetValue(combat, true);
            object[] swing = { null, null };
            Assert.IsTrue((bool)typeof(CombatInteractionNetwork).GetMethod("TryCreateMeleeHitInteraction", Private)
                .Invoke(combat, swing), "the held welder can swing");
            MeleeHitInteraction hit = (MeleeHitInteraction)swing[0];
            Hand hand = (Hand)swing[1];
            hit.ServerBeginSwing(hand);
            hit.ServerApplyConnect(hand, combat);
        }
    }
}
