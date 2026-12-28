using System.Collections;
using System.Reflection;
using NUnit.Framework;
using SS3D.Core;
using SS3D.Data.Generated;
using SS3D.Interactions;
using SS3D.Systems.Atmospherics;
using SS3D.Systems.Atmospherics.Canisters;
using SS3D.Systems.Combat;
using SS3D.Systems.Combat.Interactions;
using SS3D.Systems.Electricity;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Firefighting;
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
using UnityEngine.Rendering.Universal;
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
            float roomO2Before = OxygenAround(o2Coord);
            float tankO2Before = o2Tank.Contents.OxygenMoles;

            // Shoot oxygen tank -> directional puncture leaks real O2 into atmos.
            Assert.IsTrue(o2Device.ServerApplyDamage(6.8f, StructuralDamageSource.Ranged,
                o2Item.transform.position + Vector3.right * 0.1f, Vector3.right, StructuralDamageKind.Piercing));
            Assert.AreEqual(1, o2Tank.Holes.Count);

            yield return WaitFor(() => o2Tank.Contents.OxygenMoles < tankO2Before - 0.5f, "oxygen tank loses moles while leaking", 4f);
            // Its jet flies it off the tile it was shot on, so the whole room is counted.
            Assert.Greater(OxygenAround(o2Coord), roomO2Before + 0.25f, "leaked oxygen entered the live atmos room");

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

        // Guards: a blast strong enough to take a canister's wreck off the map still lets its gas into the room · Not cheaper because: the gas moves in OnStopServer, on a live despawn, through the live atmos ledger
        [UnityTest]
        public IEnumerator BlastedCanister_IsGone_ButItsGasIsNot()
        {
            ChangesRoom = true;
            MakeCritical(Body);
            Vector3 at = new(1f, 0f, 1f);
            GameObject canister = Place("CanisterNitrogen", at, Direction.North);
            yield return Hold(0.25f);
            TileCoord tile = Tiles.QueryService.WorldToTile(at, Atmos.Simulation.MapId);
            float before = Atmos.Simulation.GetMoles(tile, AtmosConstants.Nitrogen);

            // Over twice the casing, under the hull.
            SubSystems.Get<StructuralDamageSubSystem>().ResolveBlast(tile, 120f, 120f);
            // Off the map before an atmos tick can let the gas out.
            SubSystems.Get<StructuralDamageSubSystem>().FlushBlastDemolition();

            yield return WaitFor(() => canister == null, "the wreck goes", 5f);
            yield return WaitFor(() => Atmos.Simulation.GetMoles(tile, AtmosConstants.Nitrogen) > before * 2f,
                "its gas is in the room", 2f);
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
                container.gameObject, container.transform.position + Vector3.up * 0.3f, "ToggleTapInteraction", IntentType.Help);
            Assert.IsNull(refusal, $"wrench should open tank tap: {refusal}");
            yield return WaitFor(() => leak.IsTapOpen, "wrench opens water tank tap", 3f);

            // Move the tank with open tap to leave a trail of water across tiles.
            Vector3 movedPos = new(0f, 0f, 1f);
            yield return Hold(0.4f);
            tank.transform.position = movedPos;
            yield return WaitFor(() => Liquids.ServerLitresAt(movedPos) > 0.01f, "open tap leaves a real puddle trail when moved", 3f);
            Assert.Greater(Liquids.ServerLitresAt(startPos), 0.01f, "starting tile also received tap liquid");

            refusal = Body.GetComponent<InteractionController>().RunInteractionForTesting(
                container.gameObject, container.transform.position + Vector3.up * 0.3f, "ToggleTapInteraction", IntentType.Help);
            Assert.IsNull(refusal, $"wrench should close tank tap: {refusal}");
            yield return WaitFor(() => !leak.IsTapOpen, "wrench closes water tank tap", 3f);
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
            emptyContainer.Empty(MatterAccount.Admin);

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

        // Guards: damaging projectiles hitting spilled welding fuel or oil ignite floor fire without a structural explosion, Tasers do not ignite puddles, ordinary bullets never ignite airborne plasma (plasma-ignition.plan.md), and shooting a fuel tank still detonates it · Not cheaper because: exercises live RangedShotResolver hitscan raycasts, FloorLiquidHazards projectile listener, AtmosSubSystem plasma cell, and BreakableDevice fuel tank detonation together
        [UnityTest]
        public IEnumerator ProjectileFloorFuelIgnition_LightsFuelAndOil_NeverIgnitesAirbornePlasma_AndPreservesTankBlast()
        {
            ChangesRoom = true;
            Liquids.ServerClear();
            EmptyHands(Body);

            Hands hands = Body.GetComponent<Hands>();
            Hand rightHand = TwoHandedWeaponRules.FindHand(hands, HandSide.Right);
            hands.ServerSelectHand(rightHand);
            ItemSubSystem itemSystem = SubSystems.Get<ItemSubSystem>();

            Vector3 bodyPos = Body.transform.position;
            Vector3 shooterPos = new(0f, bodyPos.y, -1f);
            Teleport(Body, shooterPos);
            yield return Hold(0.25f);
            Physics.SyncTransforms();

            // 1. Equip M4 rifle and verify ordinary bullets NEVER ignite airborne plasma + O2 on a dry tile.
            Item rifle = itemSystem.SpawnItem(Items.M4, shooterPos, Quaternion.identity);
            Assert.IsTrue(rightHand.Container.AddItem(rifle), "equip M4 rifle");
            yield return Hold(0.15f);

            Vector3 plasmaFloorPos = new(0f, 0f, 1f);
            TileCoord plasmaCoord = Tiles.QueryService.WorldToTile(plasmaFloorPos, Atmos.Simulation.MapId);
            Assert.AreEqual(0f, Liquids.ServerLitresAt(plasmaFloorPos), "plasma test tile is completely dry");
            Atmos.DebugAddGas(plasmaCoord, AtmosConstants.Plasma, 5f);
            Assert.IsTrue(Atmos.Simulation.TryGetCellTemperature(plasmaCoord, out float plasmaTempBefore));
            Assert.Less(plasmaTempBefore, AtmosIgnition.IgnitionTemperature, "room starts below plasma ignition");

            yield return Fire(plasmaFloorPos);
            yield return Hold(0.4f);

            Assert.IsTrue(Atmos.Simulation.TryGetCellTemperature(plasmaCoord, out float plasmaTempAfter));
            Assert.Less(plasmaTempAfter, AtmosIgnition.IgnitionTemperature,
                "ordinary bullets must NEVER ignite airborne plasma (plasma-ignition.plan.md)");
            Assert.IsTrue(Atmos.Simulation.TryGetCellDebugInfo(plasmaCoord, out AtmosCellDebugInfo plasmaInfo));
            Assert.AreEqual(0f, plasmaInfo.BurnIntensity, 0.001f, "airborne plasma cell stays unlit after bullet impact");
            Assert.AreEqual(plasmaTempBefore, plasmaTempAfter, 25f, "bullet impact does not expose airborne plasma to heat");

            // 2. Taser (non-damaging) shooting a welding fuel puddle does NOT ignite it.
            Vector3 fuelPuddlePos = new(-1f, 0f, 1f);
            Assert.IsTrue(PourPuddle(fuelPuddlePos, ReagentIds.WeldingFuel), "pour welding fuel puddle");
            yield return Hold(0.25f);

            EmptyHands(Body);
            Item taser = itemSystem.SpawnItem(Items.Taser, shooterPos, Quaternion.identity);
            Assert.IsTrue(rightHand.Container.AddItem(taser), "equip taser");
            yield return Hold(0.15f);
            yield return Fire(fuelPuddlePos);
            yield return Hold(0.35f);
            Assert.IsFalse(FloorLiquidFlames.ServerIsInFire(fuelPuddlePos),
                "non-damaging Taser shot must not ignite welding fuel puddle");

            // 3. Damaging rifle shot (M4) into the welding fuel puddle starts floor liquid fire (no structural blast).
            EmptyHands(Body);
            rifle = itemSystem.SpawnItem(Items.M4, shooterPos, Quaternion.identity);
            Assert.IsTrue(rightHand.Container.AddItem(rifle), "re-equip M4 rifle");
            yield return Hold(0.15f);

            for (int shot = 0; shot < 3 && !FloorLiquidFlames.ServerIsInFire(fuelPuddlePos); shot++)
            {
                yield return Fire(fuelPuddlePos);
                yield return Hold(0.15f);
            }

            Assert.IsTrue(FloorLiquidFlames.ServerIsInFire(fuelPuddlePos),
                "damaging projectile hitting welding fuel puddle ignites floor fire (/tg/ fuel_pool/bullet_act)");
            TileCoord fuelCoord = Tiles.QueryService.WorldToTile(fuelPuddlePos, Atmos.Simulation.MapId);
            Assert.IsTrue(Tiles.QueryService.TryGetOccupant(fuelCoord, TileLayer.Plenum, Direction.North, out _),
                "projectile fuel puddle ignition starts a floor fire rather than a structural explosion");

            // 4. Damaging rifle shot into an oil puddle also ignites floor liquid fire (explicit SS3D /tg/ fuel_pool parity).
            Vector3 oilPuddlePos = new(1f, 0f, 1f);
            Assert.IsTrue(PourPuddle(oilPuddlePos, ReagentIds.Oil), "pour oil puddle");
            yield return Hold(0.25f);

            for (int shot = 0; shot < 3 && !FloorLiquidFlames.ServerIsInFire(oilPuddlePos); shot++)
            {
                yield return Fire(oilPuddlePos);
                yield return Hold(0.15f);
            }

            Assert.IsTrue(FloorLiquidFlames.ServerIsInFire(oilPuddlePos),
                "damaging projectile hitting spilled oil ignites floor fire");

            // 5. Shooting a fuel tank directly with the same rifle still detonates the tank.
            Liquids.ServerClear();
            Vector3 tankPos = new(0f, 0f, 1f);
            GameObject fuelTank = Place("FuelTank", tankPos, Direction.North);
            yield return Hold(0.25f);
            Physics.SyncTransforms();
            LeakableLiquidContainer tankLeak = fuelTank.GetComponentInChildren<LeakableLiquidContainer>(true);
            Assert.IsFalse(tankLeak.IsRuptured, "fuel tank starts intact before being shot");

            for (int shot = 0; shot < 3 && fuelTank != null; shot++)
            {
                yield return Fire(tankPos + Vector3.up * 0.45f);
                yield return Hold(0.15f);
            }

            // Only its own blast can take the tank off the map: bullets leave a wreck.
            Assert.IsTrue(fuelTank == null, "shooting a fuel tank directly still detonates it, and the blast takes its wreck");
        }

        // Guards: a full canister standing in hot air warms through the live atmos tick, strains, wears its casing until it bursts into its tile, and a burst canister lets go of its connector port (GasCanister, CanisterStress, CanisterDamageLink, CanisterPortFastener) · Not cheaper because: the stress rides the registered turf device, the damage bridge and the fastener's server-start hook on spawned prefabs
        [UnityTest]
        public IEnumerator FullCanister_InAHotRoom_StrainsThenBursts_AndABurstOneLeavesItsPort()
        {
            ChangesRoom = true;
            MakeCritical(Body);
            Vector3 at = new(1f, 0f, 1f);
            Place("AtmosConnectorPort", at, Direction.North);
            GasCanister canister = Place("CanisterNitrogen", at, Direction.North).GetComponent<GasCanister>();
            CanisterPortFastener fastener = canister.GetComponent<CanisterPortFastener>();
            yield return Hold(0.25f);
            TileCoord tile = Tiles.QueryService.WorldToTile(at, Atmos.Simulation.MapId);
            // Most of the way there already: the last stretch is the room's.
            canister.Contents.Temperature = 642f;

            bool strained = false;
            float since = Time.time;
            while (!canister.IsBurst)
            {
                Assert.Less(Time.time - since, 60f, $"it bursts ({canister.Contents.Temperature:F0} K, {canister.Contents.PressureKpa:F0} of {canister.ServerLimitKpa:F0} kPa)");
                Atmos.LedgerSite.SetKelvinNow(tile, 1200f, MatterAccount.Admin);
                if (canister.IsStraining && !strained)
                {
                    strained = true;
                    Assert.IsTrue(fastener.ServerSetFastened(Tiles.CurrentMap, true), "it fastens to the port under it");
                }

                yield return null;
            }

            Assert.IsTrue(strained, "it strains before it bursts");
            yield return WaitFor(() => GameObject.Find("GasBurst") != null, "the burst shows", 1f);
            yield return WaitFor(() => !canister.GetComponent<CanisterLeakVfx>().enabled, "and nothing runs after it", 1f);
            Assert.IsFalse(fastener.Fastened, "/tg/: a burst canister is off its port");
            yield return WaitFor(() => canister.Contents.TotalMoles < 0.01f, "everything left goes into the room", 2f);
        }

        // Guards: a holed gas tank and a holed extinguisher fly and turn while loose and hold still in a hand; a holed canister slides away from its hole and stays inside the walls, one on a port and a large tank don't move (PunctureJets, FurnitureShove, CanisterDamageLink, ExtinguisherLeak) · Not cheaper because: the push is server physics on spawned items, fed by the live atmos tick, and the slide is Draggable's own update
        [UnityTest]
        public IEnumerator HoledVessels_ArePushedByTheirGas()
        {
            ChangesRoom = true;
            EmptyHands(Body);
            MakeCritical(Body);

            // Off to one side of the middle, so it turns as well.
            foreach (var asset in new[] { Items.OxygenTank, Items.PlasmaTank, Items.EmergencyOxygenTank, Items.FireExtinguisher })
            {
                Item item = SubSystems.Get<ItemSubSystem>().SpawnItem(asset, new Vector3(1f, 0.4f, 1f), Quaternion.identity);
                yield return Hold(0.6f);
                Rigidbody body = item.GetComponent<Rigidbody>();
                Vector3 rest = item.transform.position;
                Assert.Less(body.linearVelocity.magnitude, 0.5f, $"{item.Name} rests while whole");
                Pierce(item.gameObject, body.worldCenterOfMass + new Vector3(0.1f, 0f, 0.06f), Vector3.right);

                IPunctureJet jet = item.GetComponent<IPunctureJet>();
                float farthest = 0f;
                float turning = 0f;
                float still = 0f;
                float stillest = 0f;
                for (float since = Time.time; Time.time - since < 4f;)
                {
                    farthest = Mathf.Max(farthest, Vector3.Distance(item.transform.position, rest));
                    turning = Mathf.Max(turning, body.angularVelocity.magnitude);
                    // It empties in seconds: once its jet no longer lifts it, it may lie still.
                    bool lifts = PunctureThrust.Acceleration(jet.GaugeKpa, 1, jet.JetKilograms) > -Physics.gravity.y;
                    still = lifts && body.linearVelocity.magnitude < 0.3f ? still + Time.deltaTime : 0f;
                    stillest = Mathf.Max(stillest, still);
                    yield return null;
                }

                Assert.Greater(farthest, 0.4f, $"{item.Name} is pushed along");
                Assert.Greater(turning, 0.3f, $"{item.Name} turns");
                Assert.Less(stillest, 0.5f, $"{item.Name} doesn't hang on a wall under pressure");
                item.Delete();
                yield return null;
            }

            Item bottle = SubSystems.Get<ItemSubSystem>().SpawnItem(Items.FireExtinguisher, new Vector3(1f, 0.4f, 1f), Quaternion.identity);
            yield return Hold(0.2f);
            FireExtinguisher extinguisher = bottle.GetComponent<FireExtinguisher>();
            Assert.IsTrue(Body.GetComponent<Hands>().SelectedHand.Container.AddItem(bottle));
            Pierce(bottle.gameObject, bottle.transform.position + Vector3.right * 0.1f, Vector3.right);
            int water = extinguisher.Water;
            yield return WaitFor(() => extinguisher.Water < water, "it leaks in the hand", 3f);
            Assert.IsNotNull(bottle.Container, "and stays in it");
            bottle.GetComponent<BreakableDevice>().ServerForceBreak();
            Assert.AreEqual(0, extinguisher.Water, "a burst one is empty");
        }

        // Guards: as above, for canisters; and their jets are drawn while the valve or a hole lets gas out, their component off otherwise (CanisterLeakVfx)
        [UnityTest]
        public IEnumerator HoledCanister_SlidesUntilAWall_ButNotFastenedOrLarge()
        {
            ChangesRoom = true;
            MakeCritical(Body);
            Vector3 at = new(1f, 0f, 1f);
            Place("AtmosConnectorPort", at, Direction.North);
            GasCanister canister = Place("CanisterNitrogen", at, Direction.North).GetComponent<GasCanister>();
            yield return Hold(0.25f);
            CanisterLeakVfx jets = canister.GetComponent<CanisterLeakVfx>();
            Assert.IsFalse(jets.enabled, "a whole canister runs nothing each frame");
            canister.ServerSetReleasePressure(500f);
            canister.ServerSetValveOpen(true);
            yield return WaitFor(() => jets.enabled && IsJetting(canister), "the open valve jets", 3f);
            canister.ServerSetValveOpen(false);
            yield return WaitFor(() => !jets.enabled && !IsJetting(canister), "shut, it stops", 3f);

            CanisterPortFastener fastener = canister.GetComponent<CanisterPortFastener>();
            Assert.IsTrue(fastener.ServerSetFastened(Tiles.CurrentMap, true));
            Pierce(canister.gameObject, at + new Vector3(0.3f, 0.5f, 0f), Vector3.right);
            yield return Hold(1f);
            Assert.IsTrue(jets.enabled && IsJetting(canister), "the hole jets");
            Assert.Less(Vector3.Distance(canister.transform.position, at + (Vector3.up * PortSeat.PlateHeight)), 0.01f, "fastened, it stays on the port");

            Assert.IsTrue(fastener.ServerSetFastened(Tiles.CurrentMap, false));
            yield return WaitFor(() => canister.transform.position.x < at.x - 0.8f, "loose, it slides away from its hole, off the port", 5f);
            Assert.AreEqual(at.y, canister.transform.position.y, 0.01f, "along the floor");
            yield return Hold(5f);
            Vector3 stopped = canister.transform.position;
            yield return Hold(0.5f);
            Assert.Less(Vector3.Distance(stopped, canister.transform.position), 0.05f, "a wall stops it");
            TileCoord tile = Tiles.QueryService.WorldToTile(stopped, Atmos.Simulation.MapId);
            Assert.AreEqual(tile, VesselAir.TileFor(Atmos.Simulation, tile, stopped), "inside the room, not over a wall");

            Vector3 corner = new(2f, 0f, -1f);
            GameObject large = Place("LargeTankAir", corner, Direction.North);
            yield return Hold(0.25f);
            Vector3 stood = large.transform.position;
            Pierce(large, stood + new Vector3(0.4f, 0.8f, 0f), Vector3.right);
            yield return WaitFor(() => large.GetComponent<GasCanister>().LeakFlow > 0f, "the large tank leaks", 3f);
            yield return Hold(1f);
            Assert.Less(Vector3.Distance(large.transform.position, stood), 0.001f, "and doesn't move");
        }

        // Guards: a bullet hole and its dent stay on a gas tank that flies off and a canister that slides, also when the notice comes after it moved (BulletHoleMark, BulletHoleDecalSpawner, BulletHoleDent) · Not cheaper because: the dent is placed by a GPU readback some frames after the shot, while the live server moves the vessel
        [UnityTest]
        public IEnumerator BulletHoles_StayOnVesselsThatMove()
        {
            Assert.IsTrue(BulletHoleDecalSpawner.IsSupported, "holes are drawn here");
            ChangesRoom = true;
            EmptyHands(Body);
            MakeCritical(Body);
            RangedWeaponItemExtension gun = SubSystems.Get<ItemSubSystem>()
                .SpawnItem(Items.M4, new Vector3(-2f, 0.3f, 2f), Quaternion.identity).GetComponent<RangedWeaponItemExtension>();

            Vector3 at = new(1f, 0f, 1f);
            GameObject tank = SubSystems.Get<ItemSubSystem>().SpawnItem(Items.OxygenTank, at + (Vector3.up * 0.1f), Quaternion.identity).gameObject;
            yield return Hold(0.6f);
            yield return ShootAndFollow(tank, gun);

            GameObject canister = Place("CanisterNitrogen", at, Direction.North);
            yield return Hold(0.25f);
            yield return ShootAndFollow(canister, gun);
        }

        private static IEnumerator ShootAndFollow(GameObject vessel, RangedWeaponItemExtension gun)
        {
            Physics.SyncTransforms();
            Vector3 middle = vessel.GetComponentInChildren<Renderer>().bounds.center;
            Assert.IsTrue(Physics.Raycast(middle + Vector3.right, Vector3.left, out RaycastHit hit, 1.2f, ~0, QueryTriggerInteraction.Ignore));
            Assert.IsTrue(hit.collider.transform.IsChildOf(vessel.transform), $"the shot hits {vessel.name}, not {hit.collider.name}");
            BulletHoleMark mark = BulletHoleMark.At(hit.point, hit.normal);
            Assert.AreEqual(vessel.transform, mark.Surface != null ? mark.Surface.transform : null, "it knows what it hit");
            Vector3 from = vessel.transform.position;
            Pierce(vessel, hit.point, hit.normal);

            // The notice reaches a client late, with the vessel already on its way.
            yield return WaitFor(() => Vector3.Distance(vessel.transform.position, from) > 0.1f, $"{vessel.name} moves off", 3f);
            BulletHoleDecalSpawner.Spawn(mark, gun);
            DecalProjector hole = vessel.GetComponentInChildren<DecalProjector>();
            Assert.IsNotNull(hole, "the hole is on the vessel");
            Transform dent = null;
            yield return WaitFor(() => (dent = hole.transform.Find("Dent")) != null, "the dent stands on it", 3f);
            Vector3 there = vessel.transform.InverseTransformPoint(dent.position);
            Assert.Less(Vector3.Distance(dent.position, vessel.transform.TransformPoint(mark.Point)), 0.12f, "where the shot went in");

            yield return Hold(1f);
            Assert.Greater(Vector3.Distance(vessel.transform.position, from), 0.5f, $"{vessel.name} went some way");
            Assert.IsTrue(dent != null && dent.gameObject.activeInHierarchy && dent.GetComponent<Renderer>().enabled, "the dent is still drawn");
            Assert.Less(Vector3.Distance(vessel.transform.InverseTransformPoint(dent.position), there), 0.001f, "and rides along");
        }

        private static float OxygenAround(TileCoord middle)
        {
            float moles = 0f;
            for (int x = -5; x <= 5; x++)
                for (int z = -5; z <= 5; z++)
                    moles += Atmos.Simulation.GetMoles(new TileCoord(middle.MapId, middle.Grid + new Vector2Int(x, z)), AtmosConstants.Oxygen);

            return moles;
        }

        private static bool IsJetting(GasCanister canister)
        {
            foreach (ParticleSystem jet in canister.GetComponentsInChildren<ParticleSystem>())
            {
                if (jet.name == "GasJet" && jet.isEmitting)
                    return true;
            }

            return false;
        }

        private static void Pierce(GameObject vessel, Vector3 point, Vector3 normal) =>
            Assert.IsTrue(vessel.GetComponent<BreakableDevice>().ServerApplyDamage(6.8f, StructuralDamageSource.Ranged, point, normal,
                StructuralDamageKind.Piercing));

        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

        private static bool PourPuddle(Vector3 at, string reagentId) =>
            Liquids.Moves.Pour(at, MatterSite.External(MatterAccount.Admin), SubstancesSubSystem.IndexOf(reagentId), 1.5f);

        private static GameObject Place(string tile, Vector3 position, Direction direction)
        {
            PlaceResult placed = Tiles.Construction.TryPlaceTile(
                (TileObjectSo)Tiles.GetAsset(tile), position, direction, replaceExisting: false);
            Assert.IsTrue(placed.Success, $"{tile} can be placed");
            return placed.Instance;
        }

        private IEnumerator Fire(Vector3 target)
        {
            InteractionController controller = Body.GetComponent<InteractionController>();
            if (controller.CurrentIntent != IntentType.Harm)
            {
                controller.RequestToggleIntent();
            }

            Body.GetComponent<HumanoidBodyStateMachine>().CmdSetCombatMode(HumanoidCombatMode.Ranged);
            CombatInteractionNetwork combat = Body.GetComponent<CombatInteractionNetwork>();
            typeof(CombatInteractionNetwork).GetField("_meleeAimPoint", Private).SetValue(combat, SS3D.Systems.Shuttles.GridPoint.At(target));
            typeof(CombatInteractionNetwork).GetField("_hasMeleeAimRay", Private).SetValue(combat, true);
            typeof(CombatInteractionNetwork).GetMethod("CmdRunRangedFire", Private).Invoke(combat, null);
            yield return Hold(0.5f);
        }
    }
}
