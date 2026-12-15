using System.Collections;
using NUnit.Framework;
using SS3D.Core;
using SS3D.Data.Generated;
using SS3D.Interactions;
using SS3D.Systems.Atmospherics;
using SS3D.Systems.Electricity;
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
    /// <summary>
    /// End-to-end PlayMode scenarios for damageable handheld gas tanks and liquid dispensers (welding fuel &amp; water tanks)
    /// across atmospherics, floor liquids, structural damage, sparks/fire, and wrench interactions.
    /// </summary>
    [Category(TestCategories.Scenarios)]
    [Category(TestCategories.Atmos)]
    public class DamageableTankScenarios : ScenarioFixture
    {
        private static AtmosSubSystem Atmos => SubSystems.Get<AtmosSubSystem>();
        private static FloorLiquidSubSystem Liquids => SubSystems.Get<FloorLiquidSubSystem>();
        private static TileSubSystem Tiles => SubSystems.Get<TileSubSystem>();

        // Guards: shooting a handheld oxygen tank leaks real oxygen into live atmos while dropped and while held, and destroying a plasma tank dumps its remaining plasma into the live tile · Not cheaper because: exercises live ItemSubSystem spawning, AtmosSubSystem turf-device tick registration, container holding, and BreakableDevice damage bridge together
        [UnityTest]
        public IEnumerator HandheldGasTanks_LeakWhileDroppedAndHeld_AndPlasmaDumpOnDestroy()
        {
            ChangesRoom = true;
            EmptyHands(Body);

            Vector3 o2Pos = new(1f, 0.2f, 0f);
            Item o2Item = SubSystems.Get<ItemSubSystem>().SpawnItem(Items.OxygenTank, o2Pos, Quaternion.identity);
            Assert.IsNotNull(o2Item);
            yield return Hold(0.25f);

            GasTankItemExtension o2Tank = o2Item.GetComponent<GasTankItemExtension>();
            BreakableDevice o2Device = o2Item.GetComponent<BreakableDevice>();
            TileCoord o2Coord = Tiles.QueryService.WorldToTile(o2Pos, Atmos.Simulation.MapId);
            float roomO2Before = Atmos.Simulation.GetMoles(o2Coord, AtmosConstants.Oxygen);
            float tankO2Before = o2Tank.Contents.OxygenMoles;

            // Shoot oxygen tank -> directional puncture leaks real O2 into atmos.
            Assert.IsTrue(o2Device.ServerApplyDamage(6.8f, StructuralDamageSource.Ranged,
                o2Item.transform.position + Vector3.right * 0.1f, Vector3.right, StructuralDamageKind.Piercing));
            Assert.AreEqual(1, o2Tank.Holes.Count);

            yield return WaitFor(() => o2Tank.Contents.OxygenMoles < tankO2Before - 0.5f, "oxygen tank loses moles while leaking", 4f);
            Assert.Greater(Atmos.Simulation.GetMoles(o2Coord, AtmosConstants.Oxygen), roomO2Before,
                "leaked oxygen entered the live atmos tile");

            // Pick up the leaking tank into hand and move to another tile: continues losing gas while held.
            Hand hand = Body.GetComponent<Hands>().SelectedHand;
            Assert.IsTrue(hand.Container.AddItem(o2Item), "leaking tank can be held in hand");
            Teleport(Body, new Vector3(-1f, Body.transform.position.y, 0f));
            yield return Hold(0.2f);
            float whileHeldBefore = o2Tank.Contents.OxygenMoles;
            yield return WaitFor(() => o2Tank.Contents.OxygenMoles < whileHeldBefore - 0.2f,
                "leaking tank continues losing gas while held", 4f);

            // Spawn and destroy a plasma tank -> releases all remaining plasma into live atmos.
            Vector3 plasmaPos = new(0f, 0.2f, -1f);
            Item plasmaItem = SubSystems.Get<ItemSubSystem>().SpawnItem(Items.PlasmaTank, plasmaPos, Quaternion.identity);
            yield return Hold(0.25f);
            GasTankItemExtension plasmaTank = plasmaItem.GetComponent<GasTankItemExtension>();
            BreakableDevice plasmaDevice = plasmaItem.GetComponent<BreakableDevice>();
            TileCoord plasmaCoord = Tiles.QueryService.WorldToTile(plasmaPos, Atmos.Simulation.MapId);

            plasmaDevice.ServerApplyDamage(100f, StructuralDamageSource.Blast);
            Assert.IsTrue(plasmaTank.IsBurst);
            Assert.IsTrue(plasmaTank.IsEmpty);

            yield return WaitFor(() => Atmos.Simulation.GetMoles(plasmaCoord, AtmosConstants.Plasma) > 10f,
                "destroyed plasma tank releases its plasma into live atmos", 3f);
        }

        // Guards: damaged water tank leaks spreading floor puddles, wrench tap releases a trail while moved, and destruction splashes remaining water without duplication · Not cheaper because: requires live FloorLiquidSubSystem spreading, LiquidLeakRunner, Wrench interaction dispatch, and SubstanceContainer volume conservation
        [UnityTest]
        public IEnumerator WaterTank_WrenchTapTrail_PuncturePuddles_AndDestructionSplash()
        {
            ChangesRoom = true;
            EmptyHands(Body);
            Liquids.ServerClear();

            Vector3 startPos = new(1f, 0f, 1f);
            GameObject tank = Place("WaterTank", startPos, Direction.North);
            yield return Hold(0.25f);

            SubstanceContainer container = tank.GetComponentInChildren<SubstanceContainer>(true);
            LeakableLiquidContainer leak = tank.GetComponentInChildren<LeakableLiquidContainer>(true);
            BreakableDevice device = tank.GetComponent<BreakableDevice>();
            Assert.IsNotNull(container);
            Assert.IsNotNull(leak);
            Assert.IsNotNull(device);

            // Equip wrench and toggle tap open through the real server interaction pipeline.
            Item wrench = SubSystems.Get<ItemSubSystem>().SpawnItem(Items.Wrench, Body.transform.position, Quaternion.identity);
            Assert.IsTrue(Body.GetComponent<Hands>().SelectedHand.Container.AddItem(wrench));
            Teleport(Body, new Vector3(1f, Body.transform.position.y, 0f));
            yield return Hold(0.25f);

            string refusal = Body.GetComponent<InteractionController>().RunInteractionForTesting(
                container.gameObject, container.transform.position + Vector3.up * 0.3f, "ToggleTap", IntentType.Help);
            Assert.IsNull(refusal, $"wrench should open tank tap: {refusal}");
            yield return WaitFor(() => leak.IsTapOpen, "wrench opens water tank tap", 3f);

            // Move the tank with open tap to leave a trail of water across tiles.
            Vector3 movedPos = new(0f, 0f, 1f);
            yield return Hold(0.4f);
            tank.transform.position = movedPos;
            yield return WaitFor(() => Liquids.ServerLitresAt(movedPos) > 0.01f, "open tap leaves a real puddle trail when moved", 3f);
            Assert.Greater(Liquids.ServerLitresAt(startPos), 0.01f, "starting tile also received tap liquid");

            // Close tap, then puncture via ranged hit -> leaks real puddle at puncture landing.
            leak.ServerSetTapOpen(false);
            Liquids.ServerClear();
            float beforePuncture = container.CurrentVolumeMl;
            Assert.IsTrue(device.ServerApplyDamage(6.8f, StructuralDamageSource.Ranged,
                tank.transform.position + new Vector3(0.3f, 0.35f, 0f), Vector3.right, StructuralDamageKind.Piercing));
            Assert.AreEqual(1, leak.Holes.Count);
            yield return WaitFor(() => container.CurrentVolumeMl < beforePuncture - 80f, "punctured water tank leaks", 3f);
            Assert.Greater(Liquids.ServerLitresAt(movedPos) + Liquids.ServerLitresAt(movedPos + Vector3.right), 0.05f,
                "puncture leak deposited real floor liquid");

            // Destroy water tank -> dumps remaining contents and cannot leak further.
            device.ServerApplyDamage(200f, StructuralDamageSource.Blast);
            Assert.IsTrue(leak.IsRuptured);
            Assert.IsTrue(container.IsEmpty);
            yield return Hold(0.3f);
            float floorWater = Liquids.ServerLitresAt(movedPos)
                + Liquids.ServerLitresAt(movedPos + Vector3.right)
                + Liquids.ServerLitresAt(movedPos + Vector3.left)
                + Liquids.ServerLitresAt(movedPos + Vector3.forward)
                + Liquids.ServerLitresAt(movedPos + Vector3.back);
            Assert.Greater(floorWater, 1f, "destroyed water tank splashes remaining water onto surrounding floor tiles");
        }

        // Guards: leaked welding fuel ignites and spreads via FloorLiquidHazards, full fuel tank detonates on shot or fire, and empty fuel tank does not explode · Not cheaper because: exercises live Sparks -> AtmosIgnition -> FloorLiquidHazards burning and StructuralDamageSubSystem blast queueing together
        [UnityTest]
        public IEnumerator FuelTank_LeakedFuelBurns_AndProjectileOrFireDetonatesOnce()
        {
            ChangesRoom = true;
            Liquids.ServerClear();

            // 1. Cold melee puncture leaks flammable welding fuel; a spark lights the floor fuel pool.
            Vector3 leakPos = new(-1f, 0f, -1f);
            GameObject leakingFuel = Place("FuelTank", leakPos, Direction.North);
            yield return Hold(0.25f);

            BreakableDevice leakDevice = leakingFuel.GetComponent<BreakableDevice>();
            LeakableLiquidContainer fuelLeak = leakingFuel.GetComponentInChildren<LeakableLiquidContainer>(true);
            Assert.IsTrue(leakDevice.ServerApplyDamage(4f, StructuralDamageSource.Melee,
                leakPos + new Vector3(0.3f, 0.3f, 0f), Vector3.right, StructuralDamageKind.Slash));
            Assert.IsFalse(fuelLeak.IsRuptured, "cold slash melee hit leaks welding fuel instead of detonating");

            Vector3 puddlePos = leakPos + Vector3.right;
            yield return WaitFor(() => Liquids.ServerLitresAt(puddlePos) + Liquids.ServerLitresAt(leakPos) > 0.08f,
                "punctured fuel tank pools flammable welding fuel on the floor", 3f);

            // Move the tank out of the way so only the leaked floor fuel pool catches fire from the spark.
            leakingFuel.transform.position = new Vector3(-2f, 0f, -2f);
            Vector3 igniteAt = Liquids.ServerLitresAt(puddlePos) > Liquids.ServerLitresAt(leakPos) ? puddlePos : leakPos;
            Sparks.ServerEmit(igniteAt + Vector3.up * 0.2f, null);
            yield return WaitFor(() => FloorLiquidFlames.ServerIsInFire(igniteAt),
                "leaked welding fuel ignites through existing floor liquid fire mechanics", 3f);

            // 2. Shooting a full fuel tank detonates it cleanly once (leaving it broken & empty).
            Vector3 shotPos = new(1f, 0f, -1f);
            GameObject shotFuel = Place("FuelTank", shotPos, Direction.North);
            yield return Hold(0.25f);
            BreakableDevice shotDevice = shotFuel.GetComponent<BreakableDevice>();
            SubstanceContainer shotContainer = shotFuel.GetComponentInChildren<SubstanceContainer>(true);
            LeakableLiquidContainer shotLeak = shotFuel.GetComponentInChildren<LeakableLiquidContainer>(true);

            Assert.IsTrue(shotDevice.ServerApplyDamage(6.8f, StructuralDamageSource.Ranged,
                shotPos + new Vector3(0.3f, 0.35f, 0f), Vector3.right, StructuralDamageKind.Piercing));
            Assert.IsTrue(shotLeak.IsRuptured, "damaging projectile detonates fuel tank");
            Assert.IsTrue(shotDevice.IsBroken);
            Assert.IsTrue(shotContainer.IsEmpty, "detonation consumes/scatters fuel with no remaining contents");

            // 3. Emptying a fuel tank prevents fire-triggered or shot-triggered detonation.
            Vector3 emptyPos = new(0f, 0f, 1f);
            GameObject emptyFuel = Place("FuelTank", emptyPos, Direction.North);
            yield return Hold(0.25f);
            SubstanceContainer emptyContainer = emptyFuel.GetComponentInChildren<SubstanceContainer>(true);
            LiquidContainerDamageLink emptyLink = emptyFuel.GetComponent<LiquidContainerDamageLink>();
            LeakableLiquidContainer emptyLeak = emptyFuel.GetComponentInChildren<LeakableLiquidContainer>(true);
            emptyContainer.Empty();

            Atmos.ServerExposeHeat(emptyPos, 1000f);
            yield return Hold(0.2f);
            Assert.IsFalse(emptyLeak.IsRuptured, "empty fuel tank cannot explode when exposed to fire");
            Assert.IsFalse(emptyLink.ServerExposeHeat(1000f), "empty fuel tank returns false on heat ignition");

            // 4. Fire exposure on a filled fuel tank triggers detonation.
            Vector3 firePos = new(1f, 0f, 1f);
            GameObject fireFuel = Place("FuelTank", firePos, Direction.North);
            yield return Hold(0.25f);
            LeakableLiquidContainer fireLeak = fireFuel.GetComponentInChildren<LeakableLiquidContainer>(true);
            SubstanceContainer fireContainer = fireFuel.GetComponentInChildren<SubstanceContainer>(true);
            Atmos.ServerExposeHeat(firePos, 1000f);
            yield return WaitFor(() => fireLeak.IsRuptured && fireContainer.IsEmpty,
                "fire exposure detonates a filled welding fuel tank", 2f);
        }

        private static GameObject Place(string tile, Vector3 position, Direction direction)
        {
            PlaceResult placed = Tiles.Construction.TryPlaceTile(
                (TileObjectSo)Tiles.GetAsset(tile), position, direction, replaceExisting: false);
            Assert.IsTrue(placed.Success, $"{tile} can be placed");
            return placed.Instance;
        }
    }
}
