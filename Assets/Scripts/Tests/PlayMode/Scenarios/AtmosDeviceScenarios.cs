using System.Collections;
using System.Reflection;
using FishNet.Connection;
using NUnit.Framework;
using SS3D.Core;
using SS3D.Data.Generated;
using SS3D.Interactions;
using SS3D.Systems.Atmospherics;
using SS3D.Systems.Atmospherics.Pipes;
using SS3D.Systems.Furniture;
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
    /// <summary>
    /// Filters, mixers and meters from their real prefabs, placed on pipes in the test room, with
    /// each panel opened through the real snapshot RPC.
    /// </summary>
    [Category(TestCategories.Scenarios)]
    [Category(TestCategories.Atmos)]
    public class AtmosDeviceScenarios : ScenarioFixture
    {
        private const string SurfacePipe = "AtmosPipesSurface";
        private const string SupplyPipe = "AtmosPipesSupply";
        private const string WastePipe = "AtmosPipesWaste";
        private const float FillKpa = 300f;

        private static AtmosSubSystem Atmos => SubSystems.Get<AtmosSubSystem>();

        private static TileSubSystem Tiles => SubSystems.Get<TileSubSystem>();

        private static MachineInterfaceSubSystem Panels => SubSystems.Get<MachineInterfaceSubSystem>();

        // Guards: the machine filter's prefab wires its port lines and side, moves selected gas out of the side, and its panel opens through the generated snapshot RPC (AtmosFilterController, AtmosThreeWayDeviceBase, FilterInterfaceController, MachineUiAssetCatalog) · Not cheaper because: serialized prefab wiring and FishNet's TargetRpc only exist on a spawned object
        [UnityTest]
        public IEnumerator Filter_DividesALine_AndOpensItsPanel()
        {
            ChangesRoom = true;
            Vector3 centre = RoomTile();
            PlacedTileObject inletPipe = Place(SurfacePipe, centre + Vector3.back);
            PlacedTileObject outletPipe = Place(SurfacePipe, centre + Vector3.forward);
            PlacedTileObject sidePipe = Place(SurfacePipe, centre + Vector3.left);
            AtmosFilterController filter = PlaceDevice<AtmosFilterController>("AtmosFilterL2", centre);
            FilterInterfaceController panel = filter.GetComponent<FilterInterfaceController>();

            yield return WaitFor(() => filter.TryGetConnectedNetwork(out _), "the filter joins its three lines", 5f);
            filter.ServerToggleGas(AtmosConstants.Plasma);
            Assert.IsTrue(Atmos.PipeRegistry.TryFillNetwork(
                GasPipeSegmentKey.From(inletPipe),
                AtmosGasMix.Pure(AtmosConstants.Plasma),
                FillKpa));

            yield return WaitFor(() => Plasma(sidePipe) > 0f, "plasma leaves by the side port", 5f);
            Assert.AreEqual(0f, Plasma(outletPipe), "Selected gas doesn't carry straight on");

            yield return OpenPanel(panel, MachineInterfaceIds.Filter);
        }

        // Guards: a mixer plate finds the underfloor line at its ports, takes both inlets at its ratio, and its panel opens (AtmosMixerController, TryResolveThreeWayLine, MixerInterfaceController) · Not cheaper because: the plate's line choice runs against a live tilemap and networks built from a real prefab
        [UnityTest]
        public IEnumerator MixerPlate_CombinesTwoUnderfloorLines_AndOpensItsPanel()
        {
            ChangesRoom = true;
            Vector3 centre = RoomTile();
            PlacedTileObject inlet1 = Place(SupplyPipe, centre + Vector3.back);
            PlacedTileObject outlet = Place(SupplyPipe, centre + Vector3.forward);
            PlacedTileObject inlet2 = Place(SupplyPipe, centre + Vector3.left);
            AtmosMixerController mixer = PlaceDevice<AtmosMixerController>("AtmosMixerL", centre);

            yield return WaitFor(() => mixer.TryGetConnectedNetwork(out _), "the plate finds its line", 5f);
            Atmos.PipeRegistry.TryFillNetwork(GasPipeSegmentKey.From(inlet1), AtmosGasMix.Pure(AtmosConstants.Oxygen), FillKpa);
            Atmos.PipeRegistry.TryFillNetwork(GasPipeSegmentKey.From(inlet2), AtmosGasMix.Pure(AtmosConstants.Nitrogen), FillKpa);

            GasPipeNetworkRecord Line() => Network(outlet);
            yield return WaitFor(
                () => Line().GetPressure(AtmosConstants.DefaultGasCount) >= AtmosPortConstants.PumpDefaultTargetKpa - 1f,
                "the outlet reaches its target",
                5f);

            GasPipeNetworkRecord line = Line();
            Assert.That(
                line.Moles[AtmosConstants.Oxygen.Value],
                Is.EqualTo(line.Moles[AtmosConstants.Nitrogen.Value]).Within(0.01f),
                "An even ratio takes as much from each inlet");

            yield return OpenPanel(mixer.GetComponent<MixerInterfaceController>(), MachineInterfaceIds.Mixer);
        }

        // Guards: a meter on a pipe finds its line, needs no power, and its read-only panel opens for anyone (AtmosMeterController, MeterInterfaceController) · Not cheaper because: the panel's snapshot goes through FishNet's generated TargetRpc on a spawned object
        [UnityTest]
        public IEnumerator Meter_ReadsItsLine_AndOpensItsPanel()
        {
            ChangesRoom = true;
            Vector3 centre = RoomTile();
            PlacedTileObject pipe = Place(SupplyPipe, centre);
            AtmosMeterController meter = Place("AtmosMeter", centre).GetComponent<AtmosMeterController>();

            yield return WaitFor(() => meter.TryGetLine(out _), "the meter finds its line", 5f);
            Atmos.PipeRegistry.TryFillNetwork(GasPipeSegmentKey.From(pipe), AtmosGasMix.Air(), FillKpa);

            yield return WaitFor(() => HistoryNewest(meter) > FillKpa - 1f, "a sample lands in the history", 5f);
            yield return OpenPanel(meter.GetComponent<MeterInterfaceController>(), MachineInterfaceIds.Meter);
        }

        // Guards: a meter on Supply and Waste reads Supply first, steps to Waste from its panel, saves that choice, and reads a Waste-only tile on its own (AtmosMeterController.ServerSelectNextLine, MeterSetup, issue #280) · Not cheaper because: the line choice resolves against a live tilemap and pipe networks built from real prefabs
        [UnityTest]
        public IEnumerator Meter_OnTwoLines_SwitchesToWaste_AndSavesTheChoice()
        {
            ChangesRoom = true;
            Vector3 centre = RoomTile();
            PlacedTileObject supply = Place(SupplyPipe, centre);
            PlacedTileObject waste = Place(WastePipe, centre);
            AtmosMeterController meter = Place("AtmosMeter", centre).GetComponent<AtmosMeterController>();
            Atmos.PipeRegistry.TryFillNetwork(GasPipeSegmentKey.From(waste), AtmosGasMix.Air(), FillKpa);

            yield return WaitFor(() => meter.TryGetLine(out _), "the meter finds a line", 5f);
            Assert.AreEqual(2, meter.CountLinesOnTile());
            Assert.AreSame(Network(supply), Line(meter), "With no choice made it reads Supply first");

            meter.ServerSelectNextLine();
            Assert.AreEqual(TileLayer.PipeRight, meter.ChosenLine);
            Assert.AreSame(Network(waste), Line(meter), "It switches without waiting for a tick");
            StringAssert.Contains("PipeRight", meter.CaptureSetup());

            meter.ServerSelectNextLine();
            Assert.AreSame(Network(supply), Line(meter), "Stepping past the last line wraps around");

            meter.RestoreSetup(meter.CaptureSetup().Replace("PipeLeft", "PipeRight"));
            yield return WaitFor(() => meter.TryGetLine(out GasPipeNetworkRecord line) && line == Network(waste), "a restored choice reads Waste", 5f);

            PlacedTileObject wasteOnly = Place(WastePipe, centre + Vector3.right);
            AtmosMeterController wasteMeter = Place("AtmosMeter", centre + Vector3.right).GetComponent<AtmosMeterController>();
            yield return WaitFor(() => wasteMeter.TryGetLine(out _), "a meter on Waste alone finds it", 5f);
            Assert.AreSame(Network(wasteOnly), Line(wasteMeter));
            Assert.AreEqual(1, wasteMeter.CountLinesOnTile());
        }

        // Guards: an overheated underfloor line strains and bursts one of its real pipes, which loses its floor tile but not the plating, draws torn ends, empties into the room, and holds pressure again once a welder closed it through the interaction pipeline (PipeFaults, RupturablePipe, PipeRepair, StructuralDamageService.DestroyFloor) · Not cheaper because: the atmos tick, the synced fault list, the floor removal and the welder's interaction only meet in a live round
        [UnityTest]
        public IEnumerator OverheatedLine_BurstsUnderTheFloor_EmptiesIntoTheRoom_AndHoldsOnceWelded()
        {
            ChangesRoom = true;
            EmptyHands(Body);
            // Under the room's floor: RoomTile is in its wall, where a pipe has no air to burst into.
            Vector3 centre = new(1f, 0f, 1f);
            PlacedTileObject[] pipes = { Place(SupplyPipe, centre), Place(SupplyPipe, centre + Vector3.left) };
            yield return WaitFor(() => Network(pipes[0]) == Network(pipes[1]), "the pipes join", 5f);
            Assert.IsTrue(Atmos.PipeRegistry.TryFillNetwork(GasPipeSegmentKey.From(pipes[0]), AtmosGasMix.Air(), 4000f));
            Network(pipes[0]).Temperature *= 5f;

            RupturablePipe Torn() => System.Array.Find(pipes, pipe => pipe.GetComponent<RupturablePipe>().IsRuptured)?.GetComponent<RupturablePipe>();
            yield return WaitFor(() => System.Array.Exists(pipes, pipe => pipe.GetComponent<RupturablePipe>().Stage == PipeFaultStage.Straining),
                "it strains first", 3f);
            yield return WaitFor(() => Torn() != null, "a pipe bursts", 15f);

            RupturablePipe torn = Torn();
            PlacedTileObject tornPipe = torn.GetComponent<PlacedTileObject>();
            TileCoord tile = Tiles.QueryService.WorldToTile(torn.transform.position, Atmos.Simulation.MapId);
            yield return WaitFor(() => !Tiles.QueryService.TryGetOccupant(tile, TileLayer.Turf, Direction.North, out _), "the floor tile is gone", 3f);
            Assert.IsTrue(Tiles.QueryService.TryGetOccupant(tile, TileLayer.Plenum, Direction.North, out _), "the plating stays");
            StringAssert.Contains("Broken", torn.GetComponent<MeshFilter>().sharedMesh.name, "it draws its torn end");
            yield return WaitFor(() => LinePressure(tornPipe) < 500f, "the line empties into the room", 20f);

            Item welder = SubSystems.Get<ItemSubSystem>().SpawnItem(Items.Welder, Body.transform.position, Quaternion.identity);
            Assert.IsTrue(Body.GetComponent<Hands>().SelectedHand.Container.AddItem(welder));
            LightIfWelder(welder);
            Teleport(Body, torn.transform.position + Vector3.back + (Vector3.up * Body.transform.position.y));
            yield return Hold(0.25f);
            string refusal = Body.GetComponent<InteractionController>().RunInteractionForTesting(
                torn.gameObject, torn.transform.position + (Vector3.up * 0.1f), "WeldInteraction", IntentType.Help);
            Assert.IsNull(refusal, $"a welder closes it: {refusal}");
            yield return WaitFor(() => !torn.IsRuptured, "the weld closes the pipe", PipeRepair.WeldSeconds + 3f);
            StringAssert.DoesNotContain("Broken", torn.GetComponent<MeshFilter>().sharedMesh.name, "it is whole again");

            Assert.IsTrue(Atmos.PipeRegistry.TryFillNetwork(GasPipeSegmentKey.From(tornPipe), AtmosGasMix.Air(), 2000f));
            yield return Hold(2f);
            Assert.AreEqual(2000f, LinePressure(tornPipe), 20f, "it holds pressure");
        }

        // Guards: real heat-exchange pipes light up with hot gas in them, keep glowing on the torn ends of one that bursts, and go back to their own material once it cools (HeatGlowPublisher, HeatExchangePipe) · Not cheaper because: the glow is a SyncVar set from the atmos tick on spawned pipes and drawn by their client side
        [UnityTest]
        public IEnumerator HeatExchangePipes_GlowWithHotGas_TornEndsToo_AndGoDarkOnceCold()
        {
            ChangesRoom = true;
            Vector3 centre = new(1f, 0f, 1f);
            PlacedTileObject[] placed = { Place("AtmosPipesHeatExchange", centre), Place("AtmosPipesHeatExchange", centre + Vector3.left) };
            HeatExchangePipe[] pipes = System.Array.ConvertAll(placed, pipe => pipe.GetComponent<HeatExchangePipe>());
            Material cold = placed[0].GetComponent<MeshRenderer>().sharedMaterial;
            yield return WaitFor(() => Network(placed[0]) == Network(placed[1]), "the pipes join", 5f);
            yield return Hold(0.5f);
            Assert.IsTrue(System.Array.TrueForAll(pipes, pipe => pipe.Glow == 0), "cold pipes are dark");

            TileCoord tile = Tiles.QueryService.WorldToTile(centre, Atmos.Simulation.MapId);
            Assert.AreEqual(1, Atmos.PipeFaultSync.DebugFill(tile, AtmosConstants.Nitrogen, 4000f, 1500f));
            yield return WaitFor(() => System.Array.TrueForAll(pipes, pipe => pipe.ShownGlow > HeatGlow.MaxLevel / 4), "the whole run glows", 4f);
            Assert.That(placed[0].GetComponent<MeshRenderer>().sharedMaterial.GetColor("_EmissionColor").r, Is.GreaterThan(0f));

            Assert.IsTrue(Atmos.PipeFaultSync.Faults.Rupture(GasPipeSegmentKey.From(placed[0])));
            yield return WaitFor(() => placed[0].GetComponent<RupturablePipe>().IsRuptured, "it bursts", 3f);
            foreach (MeshRenderer end in placed[0].GetComponentsInChildren<MeshRenderer>())
                Assert.AreNotSame(cold, end.sharedMaterial, $"{end.name} glows");

            Atmos.PipeSimulation.SetKelvin(Network(placed[0]), AtmosConstants.StandardTemperature, MatterAccount.Admin);
            yield return WaitFor(() => System.Array.TrueForAll(pipes, pipe => pipe.ShownGlow == 0), "they go dark", 4f);
            foreach (PlacedTileObject pipe in placed)
            {
                foreach (MeshRenderer renderer in pipe.GetComponentsInChildren<MeshRenderer>())
                    Assert.AreSame(cold, renderer.sharedMaterial, $"{renderer.name} is its own colour again");
            }
        }

        private static float LinePressure(PlacedTileObject pipe) => Network(pipe).GetPressure(AtmosConstants.DefaultGasCount);

        private static GasPipeNetworkRecord Line(AtmosMeterController meter)
        {
            Assert.IsTrue(meter.TryGetLine(out GasPipeNetworkRecord line));
            return line;
        }

        private static float HistoryNewest(AtmosMeterController meter)
        {
            var history = new float[AtmosMeterController.HistoryLength];
            meter.CopyHistory(history);
            return history[history.Length - 1];
        }

        private static float Plasma(PlacedTileObject pipe) => Network(pipe).Moles[AtmosConstants.Plasma.Value];

        private static GasPipeNetworkRecord Network(PlacedTileObject pipe)
        {
            Assert.IsTrue(Atmos.PipeRegistry.TryGetNetworkForSegment(GasPipeSegmentKey.From(pipe), out _, out GasPipeNetworkRecord record));
            return record;
        }

        private Vector3 RoomTile()
        {
            Vector3 body = Body.transform.position;
            return new Vector3(Mathf.Round(body.x) + 2f, 0f, Mathf.Round(body.z) + 2f);
        }

        private static PlacedTileObject Place(string asset, Vector3 position)
        {
            var tile = (TileObjectSo)Tiles.GetAsset(asset);
            Assert.IsTrue(
                Tiles.CurrentMap.PlaceTileObject(tile, position, Direction.North, true, false, false, out GameObject placed),
                $"{asset} places at {position}");
            return placed.GetComponent<PlacedTileObject>();
        }

        // Power comes from an APC this room doesn't have; the wiring under test is everything else.
        private static T PlaceDevice<T>(string asset, Vector3 position) where T : AtmosPortControllerBase
        {
            T device = Place(asset, position).GetComponent<T>();
            typeof(AtmosPortControllerBase)
                .GetField("_powerConsumer", BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(device, null);
            return device;
        }

        private IEnumerator OpenPanel(MachineInterfaceBehaviour panel, string interfaceId)
        {
            typeof(MachineInterfaceBehaviour)
                .GetMethod("OpenInterfaceForViewer", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(panel, new object[] { (NetworkConnection)Host.Owner });

            yield return WaitFor(() => Panels.IsOpen, $"{interfaceId} opens on the client", 3f);
            yield return Hold(0.5f);
            Panels.Close();
            yield return WaitFor(() => !Panels.IsOpen, $"{interfaceId} closes", 3f);
        }
    }
}
