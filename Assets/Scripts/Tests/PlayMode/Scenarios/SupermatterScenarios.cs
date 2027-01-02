using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using FishNet.Connection;
using NUnit.Framework;
using SS3D.Core;
using SS3D.Data.Generated;
using SS3D.Interactions;
using SS3D.Systems.Atmospherics.Canisters;
using SS3D.Systems.Atmospherics.Pipes;
using SS3D.Systems.Audio;
using SS3D.Systems.Electricity;
using SS3D.Systems.Furniture;
using SS3D.Systems.Health;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Supermatter;
using SS3D.Systems.Tile;
using SS3D.UI.MachineInterface;
using UnityEngine;
using UnityEngine.TestTools;

namespace SS3D.Tests
{
    /// <summary>
    /// The supermatter engine (plan <c>scenarios</c>) from its real prefabs, built on a free run of floor in the test
    /// room: an emitter firing into the crystal, a tesla coil and a SMES on their own wire beside it, and the monitor.
    /// The rig is the plan's test engine room cut to what one scenario checks: the room has no space or loop.
    /// </summary>
    [Category(TestCategories.Scenarios)]
    [Category(TestCategories.Supermatter)]
    public class SupermatterScenarios : ScenarioFixture
    {
        private const string CrystalAsset = "SupermatterCrystal";
        private const string EmitterAsset = "Emitter";
        private const string CoilAsset = "TeslaCoil";
        private const string RodAsset = "GroundingRod";
        private const string MonitorAsset = "SupermatterMonitorConsole";
        private const string SmesAsset = "SMES";
        private const string CableAsset = "Cables";

        /// <summary>Internal energy a working engine runs at (MeV), enough for steady arcs.</summary>
        private const float WorkingPower = 1500f;

        /// <summary>How far (tiles) a run keeps from a body that stays put, so it doesn't touch the crystal by accident.</summary>
        private const int MinRunDistance = 3;
        private const string PortAsset = "AtmosConnectorPort";
        private const string HeatExchangeAsset = "AtmosPipesHeatExchange";
        private const string CanisterAsset = "CanisterNitrogen";
        private const string FreezerAsset = "AtmosFreezer";
        private const string SurfacePipeAsset = "AtmosPipesSurface";

        /// <summary>A canister hot enough that the run's pull toward room temperature is plain within a minute.</summary>
        private const float HotKelvin = 600f;

        private static TileSubSystem Tiles => SubSystems.Get<TileSubSystem>();

        // Guards: the emitter prefab fires on its cadence from APC power into the crystal, which wakes; arcs reach a bolted coil on a wire with a SMES, the coil puts power on that wire and the SMES charges; the monitor console opens its panel (EmitterController, EmitterBeam, SupermatterCrystal, SupermatterArcWorld, TeslaCoil, SupermatterMonitorController) · Not cheaper because: beam, arcs and coil output cross physics, the tile grid and the electricity tick on spawned prefabs
        [UnityTest]
        public IEnumerator Emitter_WakesTheCrystal_AndCoilChargesASmes()
        {
            ChangesRoom = true;
            // The test room has no long clear run: emitter, crystal, coil and SMES stand in a row of four.
            Assert.IsTrue(TryFindRun(4, 2, out Vector3 start, out Vector3 step, out Direction facing), "the room has a free run of four floor tiles");
            EmitterController emitter = Place(EmitterAsset, start, facing).GetComponent<EmitterController>();
            Assert.Less(Vector3.Angle(emitter.transform.forward, step), 1f, "the emitter faces down the run");
            SupermatterCrystal crystal = Place(CrystalAsset, start + step, facing).GetComponent<SupermatterCrystal>();
            Place(CableAsset, start + (step * 2f), facing);
            TeslaCoil coil = Place(CoilAsset, start + (step * 2f), facing).GetComponent<TeslaCoil>();
            Place(CableAsset, start + (step * 3f), facing);
            SmesBattery smes = Place(SmesAsset, start + (step * 3f), facing).GetComponent<SmesBattery>();
            Assert.IsTrue(TryFindRun(1, 2, out Vector3 console, out _, out Direction consoleFacing), "the room has a tile for the monitor");
            SupermatterMonitorController monitor = Place(MonitorAsset, console, consoleFacing).GetComponent<SupermatterMonitorController>();
            // A SMES comes charged; empty it so the coil's power has somewhere to go.
            smes.StoredEnergyKwh = 0f;
            float smesBefore = smes.StoredEnergyKwh;

            emitter.GetComponent<GenericToggleInteractionTarget>().Toggle();
            yield return WaitFor(() => emitter.ShotsFired > 0, "the emitter fires its first shot", 15f);
            yield return WaitFor(() => emitter.GetComponentsInChildren<MeshRenderer>().Any(lamp => lamp.sharedMaterial.name == "AtmosRunningLampFlowing"),
                "the emitter's lamp lights green while it fires", 3f);
            EmitterBeamHit hit = emitter.ServerFire();
            Assert.AreEqual(EmitterBeamHitKind.Absorbed, hit.Kind,
                $"the beam from {emitter.transform.position} ends in the crystal at {crystal.transform.position}, not at {hit.Point}");
            yield return WaitFor(() => crystal.Model.InternalEnergy > 0f, "the beam wakes the crystal", 3f);
            Assert.AreNotEqual(SupermatterStatus.Inactive, crystal.Status);

            // A few emitter shots only reach tens of MeV; hold it at a working engine's power so arcs come within seconds.
            int arcs = 0;
            float biggestArc = 0f;
            crystal.ArcsDrawn += () => arcs++;
            ElectricitySubSystem electricity = SubSystems.Get<ElectricitySubSystem>();
            float since = Time.time;
            while (coil.OutputKw <= 0f)
            {
                if (crystal.Model.InternalEnergy < WorkingPower)
                    crystal.Model.AddExternalPower(WorkingPower - crystal.Model.InternalEnergy);
                Assert.Less(Time.time - since, 20f, $"the coil catches arcs and puts power on its wire: {arcs} arc draws, "
                    + $"power {crystal.Model.InternalEnergy:F0} MeV, coil anchored {coil.Anchored}, on grid {electricity.IsOnGrid(coil)}, "
                    + $"production {coil.PowerProduction:F2} kW, coil store {coil.Accumulator.StoredJoules:F0} J, biggest arc {biggestArc:F0} J, "
                    + $"zap rate {crystal.Model.ZapTransmissionRate:F0} W/MeV");
                biggestArc = Mathf.Max(biggestArc, crystal.Model.Zaps.NormalZapEnergy);
                yield return null;
            }

            yield return WaitFor(() => smes.StoredEnergyKwh > smesBefore, $"the SMES on the coil's wire charges (coil {coil.OutputKw:F1} kW, SMES {smes.StoredEnergyKwh:F4} kWh)", 10f);

            yield return OpenPanel(monitor, MachineInterfaceIds.SupermatterMonitor);
        }

        // Guards: a bolted grounding rod prefab beside a working crystal is found by the live arc world and catches its arcs (GroundingRod, SupermatterArcWorld.TryClassify, SupermatterArcResolver) · Not cheaper because: the resolver's ladder is EditMode; this checks the prefab's collider, bolts and classification on the real physics and tile grid
        [UnityTest]
        public IEnumerator GroundingRod_BesideTheCrystal_CatchesItsArcs()
        {
            ChangesRoom = true;
            Assert.IsTrue(TryFindRun(2, MinRunDistance, out Vector3 start, out Vector3 step, out Direction facing), "the room has a free run of two floor tiles");
            SupermatterCrystal crystal = Place(CrystalAsset, start, facing).GetComponent<SupermatterCrystal>();
            GroundingRod rod = Place(RodAsset, start + step, facing).GetComponent<GroundingRod>();
            Assert.IsTrue(rod.Anchored, "a rod comes bolted down");

            int arcs = 0;
            crystal.ArcsDrawn += () => arcs++;
            float since = Time.time;
            while (rod.ArcsCaught == 0)
            {
                if (crystal.Model.InternalEnergy < WorkingPower)
                    crystal.Model.AddExternalPower(WorkingPower - crystal.Model.InternalEnergy);
                Assert.Less(Time.time - since, 20f, $"the rod catches an arc: {arcs} arc draws, power {crystal.Model.InternalEnergy:F0} MeV");
                yield return null;
            }

            Assert.That(rod.ArcsCaught, Is.GreaterThan(0));
        }

        // Guards: the deafened hear the crystal's own sources as dully as everything else · Not cheaper because: the sources and their volumes are the prefab's, set each frame by its live view
        [UnityTest]
        public IEnumerator Crystal_IsQuietToTheDeaf()
        {
            ChangesRoom = true;
            Assert.IsTrue(TryFindRun(1, MinRunDistance, out Vector3 at, out _, out Direction facing), "the room has a free floor tile");
            SupermatterCrystal crystal = Place(CrystalAsset, at, facing).GetComponent<SupermatterCrystal>();
            yield return Hold(0.3f);
            AudioSource[] sources = crystal.GetComponentsInChildren<AudioSource>();
            float[] volumes = sources.Select(source => source.volume).ToArray();
            Assert.That(volumes, Is.Not.Empty.And.All.GreaterThan(0f), "it hums");
            try
            {
                LocalHearing.Follow(1f, 1f);
                yield return null;
                yield return null;
                for (int i = 0; i < sources.Length; i++)
                {
                    Assert.AreEqual(volumes[i] * LocalHearing.LeftWhenDeaf, sources[i].volume, 0.03f, sources[i].name);
                }
            }
            finally
            {
                LocalHearing.Clear();
            }

            yield return null;
            yield return null;
            Assert.AreEqual(volumes[0], sources[0].volume, 0.03f, "and as loud as before to good ears");
        }

        // Guards: past the explosion point the crystal sounds its alarm, counts down, raises Delaminated, blasts and is gone (SupermatterWarnings, SupermatterCountdown, SupermatterDelamination, StructuralDamageSubSystem.ResolveBlast) · Not cheaper because: the countdown runs on the live atmos clock and the blast goes through the deferred demolition of a real map
        [UnityTest]
        public IEnumerator Neglected_Crystal_CountsDown_AndDelaminates()
        {
            ChangesRoom = true;
            Assert.IsTrue(TryFindRun(1, MinRunDistance, out Vector3 at, out _, out Direction facing), "the room has a free floor tile");
            SupermatterCrystal crystal = Place(CrystalAsset, at, facing).GetComponent<SupermatterCrystal>();
            var alarms = new List<SupermatterAlarm>();
            crystal.AlarmSounded += alarms.Add;
            bool delaminated = false;
            crystal.Delaminated += _ => delaminated = true;

            // Ghosts take no blast or dose; the scenario watches the crystal, not the body.
            MakeCritical(Body);
            // An unattended crystal keeps losing integrity; hold the damage past the explosion point, or the room's cool
            // air heals it back below and the countdown aborts.
            bool neglected = true;
            IEnumerator Neglect()
            {
                while (neglected && crystal != null)
                {
                    crystal.Model.Damage = Mathf.Max(crystal.Model.Damage, SupermatterConstants.ExplosionPoint + 1f);
                    yield return null;
                }
            }

            Body.StartCoroutine(Neglect());
            yield return WaitFor(() => crystal.CountdownRemainingSeconds > 0f, "the countdown starts", 3f);
            yield return WaitFor(() => alarms.Count > 0, "the crystal sounds an alarm on the clients", 3f);

            float worstFrame = 0f;
            float since = 0f;
            yield return WaitFor(() => delaminated, "the countdown ends in a delamination", 25f);
            neglected = false;
            while (since < 3f)
            {
                worstFrame = Mathf.Max(worstFrame, Time.unscaledDeltaTime);
                since += Time.unscaledDeltaTime;
                yield return null;
            }

            Debug.Log($"[SupermatterScenarios] worst frame in the 3 s after the delamination: {worstFrame * 1000f:F0} ms");
            Assert.IsTrue(crystal == null, "no crystal is left");
            Assert.IsFalse(HasFloor(at), "its own blast opens the hull it stood on");
        }

        // Guards: an item dropped on the crystal is consumed and feeds it, the nuke disk is moved away instead, and a body that walks into it leaves its skeleton and ash beside it (SupermatterContact, SupermatterCrystal.ServerConsume, StationBound, HumanDusting with the HumanSkeleton prefab) · Not cheaper because: the contact shell sweeps live physics colliders and the dusting runs the real death, ghost and despawn
        [UnityTest]
        public IEnumerator Touching_TheCrystal_ConsumesItems_ButNotTheDisk_AndDustsABody()
        {
            ChangesRoom = true;
            Assert.IsTrue(TryFindRun(3, MinRunDistance, out Vector3 start, out Vector3 step, out Direction facing), "the room has a free run of three floor tiles");
            SupermatterCrystal crystal = Place(CrystalAsset, start + step, facing).GetComponent<SupermatterCrystal>();
            Physics.SyncTransforms();
            Vector3 top = crystal.GetComponent<Collider>().bounds.center + (Vector3.up * 0.9f);
            ItemSubSystem items = SubSystems.Get<ItemSubSystem>();

            Item wrench = items.SpawnItem(Items.Wrench, top, Quaternion.identity);
            yield return WaitFor(() => wrench == null, "a wrench dropped on the crystal is consumed", 5f);

            Item disk = items.SpawnItem(Items.NuclearAuthenticationDisk, top, Quaternion.identity);
            // The landing tile is random and may be the one beside the crystal, so only "off the crystal's tile" holds.
            yield return WaitFor(() => disk != null && Chebyshev(disk.transform.position, crystal.transform.position) >= 1,
                "the disk lands somewhere else on the station", 5f);

            Teleport(Body, start + (Vector3.up * Body.transform.position.y));
            Vector3 into = crystal.transform.position + (Vector3.up * Body.transform.position.y);
            Teleport(Body, Vector3.MoveTowards(Body.transform.position, into, 0.6f));
            yield return WaitFor(() => Body == null || !Body.gameObject.activeInHierarchy, "the body that touched it is dusted", 5f);
            HumanSkeleton skeleton = Object.FindObjectsByType<HumanSkeleton>(FindObjectsSortMode.None).Single();
            yield return WaitFor(() => !skeleton.IsStanding, "its skeleton stands there, then drops", 3f);
            yield return Hold(1.5f);
            Assert.IsTrue(skeleton != null, "the crystal leaves the bones alone");
            Assert.IsTrue(Object.FindObjectsByType<Item>(FindObjectsSortMode.None).Any(item => item.name.StartsWith("AshPile")), "and the ash");
        }

        // Guards: a canister wrenched onto a connector port pools with the line, and a run of heat-exchange pipes sheds a hot canister's heat into the room (AtmosConnectorPort, CanisterPortFastener, AtmosPipeHeatExchange on the live pipe tick) · Not cheaper because: the port finds its line through the placed pipe network, and the exchange runs on the live atmos tick against the room's tile air
        [UnityTest]
        public IEnumerator HeatExchangeRun_CoolsAHotCanister()
        {
            ChangesRoom = true;
            Assert.IsTrue(TryFindRun(5, MinRunDistance, out Vector3 start, out Vector3 step, out Direction facing), "the room has a free run of five floor tiles");
            // A unary device's port is on its back: face it away from the run.
            Place(PortAsset, start, TileHelper.GetOpposite(facing));
            for (int i = 1; i < 5; i++)
                Place(HeatExchangeAsset, start + (step * i), facing);

            GasCanister canister = Place(CanisterAsset, start, facing).GetComponent<GasCanister>();
            Assert.IsTrue(canister.GetComponent<CanisterPortFastener>().ServerSetFastened(Tiles.CurrentMap, true),
                "the canister fastens to the port under it");
            canister.Contents.Temperature = HotKelvin;

            yield return WaitFor(() => canister.Contents.Temperature < HotKelvin - 50f,
                $"the heat-exchange run cools the canister (now {canister.Contents.Temperature:F0} K)", 60f);
        }

        // Guards: a freezer at the end of a Surface run finds the pipe behind it and cools the gas a canister puts on the line, with its beacon lit (AtmosThermomachineController, AtmosDevicePipeResolver.TryResolveUnaryNetwork) · Not cheaper because: the freezer resolves its port through the placed pipe network and runs on the live pipe tick and APC power
        [UnityTest]
        public IEnumerator Freezer_AtTheEndOfARun_CoolsTheLine()
        {
            ChangesRoom = true;
            Assert.IsTrue(TryFindRun(5, MinRunDistance, out Vector3 start, out Vector3 step, out Direction facing), "the room has a free run of five floor tiles");
            // A unary device's port is on its back: the freezer at the start faces away from the run, the port at the end too.
            AtmosThermomachineController freezer = Place(FreezerAsset, start, TileHelper.GetOpposite(facing)).GetComponent<AtmosThermomachineController>();
            for (int i = 1; i < 4; i++)
                Place(SurfacePipeAsset, start + (step * i), facing);

            Place(PortAsset, start + (step * 4f), facing);
            GasCanister canister = Place(CanisterAsset, start + (step * 4f), facing).GetComponent<GasCanister>();
            Assert.IsTrue(canister.GetComponent<CanisterPortFastener>().ServerSetFastened(Tiles.CurrentMap, true),
                "the canister fastens to the port at the far end");
            float before = canister.Contents.Temperature;

            yield return WaitFor(() => freezer.TryGetConnectedNetwork(out _), "the freezer finds the pipe behind it", 5f);
            freezer.ServerSetEnabled(true);
            yield return WaitFor(() => canister.Contents.Temperature < before - 30f,
                $"the freezer cools the line and the canister on it (now {canister.Contents.Temperature:F0} K)", 60f);

            Assert.That(freezer.GetComponent<MeshRenderer>().sharedMaterials.Any(m => m.name.StartsWith("PaletteEmission")),
                "its beacon is lit while it runs");
        }

        /// <summary>
        /// A straight run of <paramref name="length"/> tiles a machine can stand on, along +Z or +X, every tile at least
        /// <paramref name="minDistance"/> from the body, and the facing that points a placed machine down it.
        /// </summary>
        private bool TryFindRun(int length, int minDistance, out Vector3 start, out Vector3 step, out Direction facing)
        {
            var probe = (TileObjectSo)Tiles.GetAsset(EmitterAsset);
            Vector3 body = Body.transform.position;
            (Vector3 Step, Direction Facing)[] ways = { (Vector3.forward, Direction.North), (Vector3.right, Direction.East) };
            for (int radius = minDistance; radius <= 12; radius++)
            {
                for (int dx = -radius; dx <= radius; dx++)
                {
                    for (int dz = -radius; dz <= radius; dz++)
                    {
                        if (Mathf.Max(Mathf.Abs(dx), Mathf.Abs(dz)) != radius)
                            continue;

                        var origin = new Vector3(Mathf.Round(body.x) + dx, 0f, Mathf.Round(body.z) + dz);
                        foreach ((Vector3 way, Direction dir) in ways)
                        {
                            bool free = true;
                            for (int i = 0; i < length && free; i++)
                            {
                                Vector3 tile = origin + (way * i);
                                free = Chebyshev(tile, body) >= minDistance && Tiles.CurrentMap.CanBuild(probe, tile, dir, false)
                                    && HasFloor(tile);
                            }

                            if (free)
                            {
                                start = origin;
                                step = way;
                                facing = dir;
                                return true;
                            }
                        }
                    }
                }
            }

            start = default;
            step = default;
            facing = default;
            return false;
        }

        private static int Chebyshev(Vector3 a, Vector3 b) =>
            Mathf.RoundToInt(Mathf.Max(Mathf.Abs(a.x - b.x), Mathf.Abs(a.z - b.z)));

        // CanBuild lets furniture onto a doorway; a run through a shut airlock would block the beam and the walk.
        private static bool HasFloor(Vector3 tile) =>
            Tiles.QueryService.TryGetOccupancy(Tiles.QueryService.WorldToTile(tile, Tiles.CurrentMap.MapId), out TileOccupancy occupancy)
            && occupancy.HasPlenum && !occupancy.HasWall && !occupancy.IsDoor;

        private static PlacedTileObject Place(string asset, Vector3 position, Direction facing)
        {
            var tile = (TileObjectSo)Tiles.GetAsset(asset);
            Assert.IsNotNull(tile, $"{asset} has a tile asset");
            Assert.IsTrue(
                Tiles.CurrentMap.PlaceTileObject(tile, position, facing, true, false, false, out GameObject placed),
                $"{asset} places at {position}");
            return placed.GetComponent<PlacedTileObject>();
        }

        private IEnumerator OpenPanel(MachineInterfaceBehaviour panel, string interfaceId)
        {
            MachineInterfaceSubSystem panels = SubSystems.Get<MachineInterfaceSubSystem>();
            typeof(MachineInterfaceBehaviour)
                .GetMethod("OpenInterfaceForViewer", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(panel, new object[] { (NetworkConnection)Host.Owner });

            yield return WaitFor(() => panels.IsOpen, $"{interfaceId} opens on the client", 3f);
            yield return Hold(0.5f);
            panels.Close();
            yield return WaitFor(() => !panels.IsOpen, $"{interfaceId} closes", 3f);
        }
    }
}
