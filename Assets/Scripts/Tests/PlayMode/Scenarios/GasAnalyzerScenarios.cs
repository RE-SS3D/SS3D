using System.Collections;
using System.Linq;
using NUnit.Framework;
using SS3D.Core;
using SS3D.Data.Generated;
using SS3D.Interactions;
using SS3D.Systems.Atmospherics;
using SS3D.Systems.Atmospherics.Canisters;
using SS3D.Systems.Atmospherics.Pipes;
using SS3D.Systems.Health;
using SS3D.Systems.Interactions;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Tile;
using SS3D.UI.MachineInterface;
using SS3D.UI.MachineInterface.Components;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace SS3D.Tests
{
    // Guards: a held gas analyzer reads the air, a canister, a tank, a pipe line and a half-piped pump by a plain click, follows the gas live and freezes when the holder leaves · Not cheaper because: the click goes through the live interaction pipeline and floor colliders, and the readings come from the running atmos simulation over a TargetRpc
    [Category(TestCategories.Scenarios)]
    [Category(TestCategories.GasAnalyzer)]
    public sealed class GasAnalyzerScenarios : ScenarioFixture
    {
        private static readonly Vector3 Cell = new(0f, 0f, -2f);

        protected override string Job => "Engineer";

        private static TileSubSystem Tiles => SubSystems.Get<TileSubSystem>();

        [UnityTest]
        public IEnumerator Reads_TheAir_ACanister_ATank_APipe_AndAPump()
        {
            ChangesRoom = true;
            yield return HoldAnalyzer();

            Scan(FloorAt(Cell), Cell);
            yield return WaitFor(() => Text("pressure") != null, "the screen opens on the air", 3f);
            Assert.AreEqual("Breathable", Chip().Headline);
            Assert.That(float.Parse(Text("pressure")), Is.EqualTo(101.3f).Within(3f));

            GasCanister canister = Place("CanisterPlasma").GetComponent<GasCanister>();
            yield return Hold(0.5f);
            Scan(canister.gameObject, Cell + Vector3.up * 0.5f);
            yield return WaitFor(() => Chip()?.Headline == "Plasma", "a canister shows what is in it", 3f);
            Assert.That(float.Parse(Text("pressure")), Is.EqualTo(canister.Contents.PressureKpa).Within(canister.Contents.PressureKpa * 0.01f));

            canister.Contents.Temperature *= 0.5f;
            yield return WaitFor(() => Text("temperature").Contains($"{canister.Contents.Temperature:F0} K"), "and follows it live", 3f);

            Teleport(Body, new Vector3(3f, Body.transform.position.y, 3f));
            yield return WaitFor(() => Text("live-text") == "Last reading", "walking off freezes it", 3f);
            Assert.AreEqual("Plasma", Chip().Headline, "but keeps the reading");
            StandAtCell();
            yield return WaitFor(() => Text("live-text") == "Live", "coming back wakes it", 3f);

            Assert.IsTrue(Tiles.Construction.TryClearTile(Cell, canister.GetComponent<PlacedTileObject>().Layer, Direction.North).Success);
            yield return Hold(0.5f);
            Item tank = SubSystems.Get<ItemSubSystem>().SpawnItemAtRest(Items.OxygenTank, Cell, 0f);
            yield return Hold(0.5f);
            Scan(tank.gameObject, tank.transform.position);
            yield return WaitFor(() => Chip()?.Headline == "Oxygen", "a tank shows what is in it", 3f);
            Assert.That(float.Parse(Text("pressure")), Is.EqualTo(tank.GetComponent<GasTankItemExtension>().PressureKpa).Within(5f));

            PlacedTileObject pipe = Place("AtmosPipesSurface").GetComponent<PlacedTileObject>();
            yield return Hold(0.5f);
            Assert.IsTrue(SubSystems.Get<AtmosSubSystem>().PipeRegistry.TryFillNetwork(
                GasPipeSegmentKey.From(pipe), AtmosGasMix.Pure(AtmosConstants.Nitrogen), 300f));
            Scan(pipe.gameObject, pipe.transform.position);
            yield return WaitFor(() => Chip()?.Headline == "Nitrogen", "a pipe shows its line", 3f);
            Assert.That(float.Parse(Text("pressure")), Is.EqualTo(300f).Within(3f));

            // Its back to the pipe and nothing in front: only the inlet has a line.
            AtmosPumpController pump = Place("GasPump", Cell + Vector3.right, Direction.East).GetComponent<AtmosPumpController>();
            yield return WaitFor(() => pump.InletJoined, "the pump joins the pipe behind it", 3f);
            Assert.IsFalse(pump.OutletJoined, "its other side is loose");
            Vector3 beside = Cell + Vector3.right + Vector3.forward;
            Scan(FloorAt(beside), beside);
            yield return WaitFor(() => Chip()?.Headline == "Breathable", "back to the air first", 3f);
            Scan(pump.gameObject, pump.transform.position);
            yield return WaitFor(() => Chip()?.Headline == "Nitrogen", "a pump with a loose side shows the line it has", 3f);
            Assert.That(float.Parse(Text("pressure")), Is.EqualTo(300f).Within(3f));
        }

        private IEnumerator HoldAnalyzer()
        {
            StandAtCell();
            EmptyHands(Body);
            Item analyzer = Body.GetComponentsInChildren<AttachedContainer>()
                .Where(container => container.Type == ContainerType.Pocket).SelectMany(container => container.Items)
                .SingleOrDefault(item => item.Asset.Id == Items.GasAnalyzer);
            Assert.IsNotNull(analyzer, "an engineer spawns with one in a pocket");
            analyzer.Container.RemoveItem(analyzer);
            Assert.IsTrue(Body.GetComponent<Hands>().SelectedHand.Container.AddItem(analyzer));
            yield return Hold(0.5f);
        }

        private void StandAtCell()
        {
            Teleport(Body, new Vector3(0f, Body.transform.position.y, -1f));
            Body.transform.rotation = Quaternion.LookRotation(Vector3.back);
            Physics.SyncTransforms();
        }

        /// <summary>A plain help click must be the scan, and nothing the target offers itself.</summary>
        private void Scan(GameObject target, Vector3 point)
        {
            InteractionController interactions = Body.GetComponent<InteractionController>();
            string refusal = interactions.RunInteractionForTesting(target, point, nameof(GasScanInteraction), IntentType.Help);
            Assert.IsNull(refusal, refusal);
            Assert.AreEqual(nameof(GasScanInteraction), interactions.ClickForTesting(target, point));
        }

        private static GameObject FloorAt(Vector3 position)
        {
            Assert.IsTrue(Physics.Raycast(position + Vector3.up, Vector3.down, out RaycastHit hit, 2f));
            return hit.collider.gameObject;
        }

        private static GameObject Place(string asset) => Place(asset, Cell, Direction.North);

        private static GameObject Place(string asset, Vector3 cell, Direction facing)
        {
            Assert.IsTrue(Tiles.CurrentMap.PlaceTileObject((TileObjectSo)Tiles.GetAsset(asset), cell, facing, true, false, false, out GameObject placed));
            Physics.SyncTransforms();
            return placed;
        }

        private static DiegeticDeviceShell Shell() =>
            Object.FindObjectsByType<UIDocument>(FindObjectsSortMode.None)
                .Select(document => document.rootVisualElement?.Q<DiegeticDeviceShell>())
                .FirstOrDefault(shell => shell != null && shell.ClassListContains("gas-analyzer-interface"));

        private static GlanceableStatusChip Chip() => Shell()?.Q<GlanceableStatusChip>("status-chip");

        private static string Text(string name) => Shell()?.Q<Label>(name)?.text;
    }
}
